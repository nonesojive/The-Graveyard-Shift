using System;

namespace GraveyardShift.Core.Coffins
{
    /// <summary>
    /// The coffin bench's rules (plain C#): wood charges and iron ingots go in, coffins come out. A craft at one
    /// spot takes <see cref="WoodPerCraft"/> wood and <see cref="IngotsPerCraft"/> ingot when it starts and needs
    /// <see cref="CraftWork"/> work-seconds (at speed 1). Wood is counted in charges (a Dead Branch is two), like
    /// the smelter's fuel; a load that doesn't fit is refused whole. While not <see cref="Accepting"/> (overtime)
    /// it takes nothing, but a craft under way can still be finished.
    /// </summary>
    public sealed class CoffinCore
    {
        public const int MaxWood = 8, MaxIngots = 4;
        public const int WoodPerCraft = 2, IngotsPerCraft = 1;
        public const float CraftWork = 10f;
        public const int MaxSpots = 4;

        const float Idle = -1f;

        // Fixed, so Work allocates nothing: each spot's work-seconds done (as 0..1), or Idle.
        readonly float[] _spot = { Idle, Idle, Idle, Idle };
        int _spots = 1;

        public int Wood { get; private set; }
        public int Ingots { get; private set; }
        public bool Accepting { get; set; }

        /// <summary>Crafting spots in use, clamped to 1..<see cref="MaxSpots"/>.</summary>
        public int Spots
        {
            get => _spots;
            set => _spots = Math.Max(1, Math.Min(MaxSpots, value));
        }

        public int WoodRoom => Accepting ? MaxWood - Wood : 0;
        public int IngotRoom => Accepting ? MaxIngots - Ingots : 0;

        /// <summary>Adds wood charges, all or nothing.</summary>
        public bool TryAddWood(int charges)
        {
            if (!Accepting || charges <= 0 || Wood + charges > MaxWood) return false;
            Wood += charges;
            return true;
        }

        public bool TryAddIngot()
        {
            if (!Accepting || Ingots >= MaxIngots) return false;
            Ingots++;
            return true;
        }

        /// <summary>0..1 of the craft at <paramref name="spot"/> (0 when idle or the spot does not exist).</summary>
        public float SpotProgress(int spot) => spot < 0 || spot >= _spots || _spot[spot] < 0f ? 0f : _spot[spot];

        /// <summary>Crafts under way on the spots in use, plus the crafts the table's inputs could still start (no allocation).</summary>
        public int CraftsToCome
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _spots; i++) if (_spot[i] >= 0f) n++;
                return n + Math.Min(Wood / WoodPerCraft, Ingots / IngotsPerCraft);
            }
        }

        /// <summary>True if the spot has a craft under way, or the table holds the inputs to start one.</summary>
        public bool CanWork(int spot)
        {
            if (spot < 0 || spot >= _spots) return false;
            return _spot[spot] >= 0f || (Wood >= WoodPerCraft && Ingots >= IngotsPerCraft);
        }

        /// <summary>
        /// Works the craft at <paramref name="spot"/>: starts one (taking its inputs) when idle and the inputs are
        /// there, advances it by seconds x speed / <see cref="CraftWork"/>, and returns the coffins finished this call
        /// (0, or <paramref name="perCraft"/>). Ignores <see cref="Accepting"/>.
        /// </summary>
        public int Work(int spot, float seconds, float speed, int perCraft)
        {
            if (!CanWork(spot)) return 0;
            if (_spot[spot] < 0f)
            {
                Wood -= WoodPerCraft;
                Ingots -= IngotsPerCraft;
                _spot[spot] = 0f;
            }
            _spot[spot] += seconds * speed / CraftWork;
            if (_spot[spot] < 1f - 1e-5f) return 0;
            _spot[spot] = Idle;
            return Math.Max(0, perCraft);
        }

        /// <summary>End of the night: without <paramref name="keep"/> (Lumber Stockpile) the table loses everything.</summary>
        public void EndNight(bool keep)
        {
            if (keep) return;
            Wood = 0;
            Ingots = 0;
            for (int i = 0; i < _spot.Length; i++) _spot[i] = Idle;
        }

        /// <summary>The table's contents for the save (each spot's craft is <see cref="CaptureProgress"/>).</summary>
        public (int wood, int ingots) Capture() => (Wood, Ingots);

        /// <summary>
        /// Each spot's craft for the save (Lumber Stockpile keeps half-made crafts over the Day, Task 3): one entry per
        /// possible spot (<see cref="MaxSpots"/>), 0..1 for a craft under way, negative for an idle spot. Allocates:
        /// call it when saving, never per frame.
        /// </summary>
        public float[] CaptureProgress() => (float[])_spot.Clone();

        /// <summary>
        /// Puts saved crafts back (after <see cref="Restore"/>, which clears every spot): a negative entry is idle, the
        /// rest are clamped short of finished (a restored craft is under way, so it needs no inputs). Null or a short
        /// array leaves the missing spots as they are (an old save has none).
        /// </summary>
        public void RestoreProgress(float[] progress)
        {
            if (progress == null) return;
            for (int i = 0; i < _spot.Length && i < progress.Length; i++)
            {
                float p = progress[i];
                _spot[i] = float.IsNaN(p) || p < 0f ? Idle : Math.Min(p, 1f - 1e-4f);
            }
        }

        /// <summary>Loads a saved table, clamped to its size; every spot goes idle.</summary>
        public void Restore(int wood, int ingots)
        {
            Wood = Math.Max(0, Math.Min(MaxWood, wood));
            Ingots = Math.Max(0, Math.Min(MaxIngots, ingots));
            for (int i = 0; i < _spot.Length; i++) _spot[i] = Idle;
        }
    }
}
