using System;
using GraveyardShift.Core.Orders;

namespace GraveyardShift.Core.Stations
{
    /// <summary>
    /// One station's rules (plain C#), driven by a <see cref="StationRecipe"/>. Stock is counted in units and
    /// leftovers stay (a 3-plank bundle into a 4-plank job leaves 2 planks); an item is refused whole when its units
    /// don't fit the room left. A job takes its inputs when it starts. Timed recipes advance in <see cref="Tick"/>;
    /// worked ones only in <see cref="Work"/>. While not <see cref="Accepting"/> it takes nothing but jobs go on.
    /// While not <see cref="StartsJobs"/> (overtime) a timed station starts nothing new and finishes what is under way.
    /// Nothing allocates in Tick or Work.
    /// </summary>
    public sealed class StationCore
    {
        const float Idle = -1f;
        const float Done = 1f - 1e-5f;

        readonly StationRecipe _recipe;
        readonly int[] _units;
        // Each slot's job as 0..1, or Idle. Fixed size, so Tick and Work allocate nothing.
        readonly float[] _slot;
        int _slots = 1;

        public StationCore(StationRecipe recipe)
        {
            _recipe = recipe ?? throw new ArgumentNullException(nameof(recipe));
            _units = new int[recipe.inputs.Length];
            _slot = new float[recipe.maxSlots];
            for (int i = 0; i < _slot.Length; i++) _slot[i] = Idle;
        }

        public StationRecipe Recipe => _recipe;
        public bool Accepting { get; set; }

        /// <summary>Whether an idle slot of a timed station may start its next job (true by default).</summary>
        public bool StartsJobs { get; set; } = true;

        /// <summary>Slots in use, clamped to 1..the recipe's maxSlots.</summary>
        public int Slots
        {
            get => _slots;
            set => _slots = Math.Max(1, Math.Min(_recipe.maxSlots, value));
        }

        /// <summary>Units of input <paramref name="input"/> in stock (0 for no such input).</summary>
        public int Units(int input) => input < 0 || input >= _units.Length ? 0 : _units[input];

        /// <summary>Units of input <paramref name="input"/> that would still go in now (0 while not accepting).</summary>
        public int Room(int input)
        {
            if (!Accepting || input < 0 || input >= _units.Length) return 0;
            return _recipe.inputs[input].capacity - _units[input];
        }

        /// <summary>The input slot that takes <paramref name="m"/>, or -1 if the station takes none.</summary>
        public int InputFor(MaterialKind m)
        {
            for (int i = 0; i < _recipe.inputs.Length; i++)
                if (_recipe.inputs[i].material == m) return i;
            return -1;
        }

        /// <summary>
        /// Adds an item worth <paramref name="materialUnits"/> material units, all or nothing. The units it adds are
        /// that times the input's unitsPerMaterialUnit, rounded down.
        /// </summary>
        public bool TryAdd(MaterialKind m, double materialUnits)
        {
            int input = InputFor(m);
            if (!Accepting || input < 0) return false;
            int add = (int)Math.Floor(materialUnits * _recipe.inputs[input].unitsPerMaterialUnit + 1e-9);
            if (add <= 0 || add > Room(input)) return false;
            _units[input] += add;
            return true;
        }

        /// <summary>Slots with a job under way (all of them, so a lost slot upgrade never loses a job).</summary>
        public int Busy
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _slot.Length; i++) if (_slot[i] >= 0f) n++;
                return n;
            }
        }

        /// <summary>
        /// Outputs still to come: jobs under way plus the jobs the stock could start. Stock only counts while new jobs
        /// start (always, for a worked station: it is worked in overtime too). No allocation.
        /// </summary>
        public int JobsToCome
        {
            get
            {
                int n = Busy;
                if (_recipe.mode == StationMode.Timed && !StartsJobs) return n;
                return n + StockJobs();
            }
        }

        /// <summary>0..1 of the job in <paramref name="slot"/> (0 when idle or the slot is not in use).</summary>
        public float SlotProgress(int slot) => slot < 0 || slot >= _slots || _slot[slot] < 0f ? 0f : _slot[slot];

        /// <summary>
        /// Advances a timed station and returns the jobs finished this tick. An idle slot starts a job (taking its
        /// inputs) when the stock is there and <see cref="StartsJobs"/>; a job that starts also gets this tick's time.
        /// Slots past <see cref="Slots"/> keep a job they have. Does nothing for a worked recipe. Ignores Accepting.
        /// </summary>
        public int Tick(float dt, float speed)
        {
            if (_recipe.mode != StationMode.Timed) return 0;
            int done = 0;
            for (int i = 0; i < _slot.Length; i++)
            {
                if (_slot[i] < 0f)
                {
                    if (!StartsJobs || i >= _slots || !HasStock()) continue;
                    TakeStock();
                    _slot[i] = 0f;
                }
                done += Advance(i, dt * speed);
            }
            return done;
        }

        /// <summary>True if the slot has a job under way, or the stock could start one (worked recipes).</summary>
        public bool CanWork(int slot)
        {
            if (_recipe.mode != StationMode.Worked || slot < 0 || slot >= _slots) return false;
            return _slot[slot] >= 0f || HasStock();
        }

        /// <summary>
        /// Works the job in <paramref name="slot"/>: starts one (taking its inputs) when idle and the stock is there,
        /// advances it by seconds x speed, and returns the jobs finished (0 or 1). Ignores Accepting and StartsJobs.
        /// </summary>
        public int Work(int slot, float seconds, float speed)
        {
            if (!CanWork(slot)) return 0;
            if (_slot[slot] < 0f)
            {
                TakeStock();
                _slot[slot] = 0f;
            }
            return Advance(slot, seconds * speed);
        }

        /// <summary>End of the night: without <paramref name="keep"/> the station loses its stock and every job.</summary>
        public void EndNight(bool keep)
        {
            if (keep) return;
            for (int i = 0; i < _units.Length; i++) _units[i] = 0;
            for (int i = 0; i < _slot.Length; i++) _slot[i] = Idle;
        }

        /// <summary>The station for the save: units per input and each slot's progress (negative = idle). Allocates: save time only.</summary>
        public (int[] units, float[] progress) Capture() => ((int[])_units.Clone(), (float[])_slot.Clone());

        /// <summary>
        /// Loads a saved station. Units are clamped to each input's capacity; a negative or missing progress is idle,
        /// the rest are clamped short of finished (a restored job is under way, so it needs no inputs). Null or short
        /// arrays leave the rest empty.
        /// </summary>
        public void Restore(int[] units, float[] progress)
        {
            for (int i = 0; i < _units.Length; i++)
            {
                int u = units != null && i < units.Length ? units[i] : 0;
                _units[i] = Math.Max(0, Math.Min(_recipe.inputs[i].capacity, u));
            }
            for (int i = 0; i < _slot.Length; i++)
            {
                float p = progress != null && i < progress.Length ? progress[i] : Idle;
                _slot[i] = float.IsNaN(p) || p < 0f ? Idle : Math.Min(p, 1f - 1e-4f);
            }
        }

        int Advance(int slot, float seconds)
        {
            _slot[slot] += seconds / _recipe.jobSeconds;
            if (_slot[slot] < Done) return 0;
            _slot[slot] = Idle;
            return 1;
        }

        bool HasStock()
        {
            for (int i = 0; i < _units.Length; i++)
                if (_units[i] < _recipe.inputs[i].perJob) return false;
            return true;
        }

        void TakeStock()
        {
            for (int i = 0; i < _units.Length; i++) _units[i] -= _recipe.inputs[i].perJob;
        }

        int StockJobs()
        {
            int jobs = int.MaxValue;
            for (int i = 0; i < _units.Length; i++)
                jobs = Math.Min(jobs, _units[i] / _recipe.inputs[i].perJob);
            return jobs == int.MaxValue ? 0 : jobs;
        }
    }
}
