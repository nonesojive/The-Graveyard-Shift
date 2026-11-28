using System;
using System.Collections.Generic;

namespace GraveyardShift.Core.Smelting
{
    /// <summary>
    /// The smelter's rules (plain C#): raw ore and wood fuel go in, iron ingots come out. Each crucible
    /// smelts one ore on one fuel charge in <see cref="BaseSmeltSeconds"/> (scaled by speed). The hearth
    /// holds at most <see cref="MaxOre"/> ore and <see cref="MaxFuel"/> fuel; a load that doesn't fit is
    /// refused whole. While not <see cref="Accepting"/> it takes nothing but keeps smelting. While not
    /// <see cref="StartsSmelts"/> (overtime, owner's playtest 2026-11-27) an idle crucible starts nothing: the hearth
    /// still takes loads (when accepting) and a smelt already under way finishes.
    /// </summary>
    public sealed class SmelterCore
    {
        public const int MaxOre = 8, MaxFuel = 8;
        public const float BaseSmeltSeconds = 6f;

        const float Idle = -1f;

        // One entry per crucible: elapsed smelt seconds, or Idle.
        readonly List<float> _crucibles = new List<float>();

        public int Ore { get; private set; }
        public int Fuel { get; private set; }
        public bool Accepting { get; set; }

        /// <summary>
        /// Whether an idle crucible may start its next smelt (true by default). False in overtime: what goes in waits
        /// for tomorrow (the scene's hearth only accepts in overtime with Banked Coals, which keeps it).
        /// </summary>
        public bool StartsSmelts { get; set; } = true;

        /// <summary>Whether one more ore would go in now.</summary>
        public bool CanAddOre => Accepting && Ore < MaxOre;

        /// <summary>Whether a fuel load of <paramref name="charges"/> would go in now, whole.</summary>
        public bool CanAddFuel(int charges) => Accepting && charges > 0 && Fuel + charges <= MaxFuel;

        /// <summary>Crucibles busy with a smelt.</summary>
        public int Smelting
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _crucibles.Count; i++)
                    if (_crucibles[i] >= 0f) n++;
                return n;
            }
        }

        /// <summary>Ore waiting with no fuel to burn it.</summary>
        public int FuelShort => Math.Max(0, Ore - Fuel);

        /// <summary>
        /// Ore minus fuel charges, unclamped: negative when there is spare fuel. What a Stoker carrier plans its
        /// fuel against (DeliveryRules), so a hearth with spare fuel is sent no more.
        /// </summary>
        public int FuelBudget => Ore - Fuel;

        public int OreRoom => MaxOre - Ore;

        /// <summary>
        /// Ingots still to come out: the smelts under way plus (while new smelts start) the ore that has fuel to burn it.
        /// </summary>
        public int IngotsToCome => Smelting + (StartsSmelts ? Math.Min(Ore, Fuel) : 0);

        public bool TryAddOre()
        {
            if (!CanAddOre) return false;
            Ore++;
            return true;
        }

        /// <summary>Adds fuel charges, all or nothing.</summary>
        public bool TryAddFuel(int charges)
        {
            if (!CanAddFuel(charges)) return false;
            Fuel += charges;
            return true;
        }

        /// <summary>
        /// Advances the smelter and returns the ingots finished this tick. A crucible that finishes goes
        /// idle and may start its next smelt on the next call (only while <see cref="StartsSmelts"/>). Ignores
        /// <see cref="Accepting"/>.
        /// </summary>
        public int Tick(float dt, float speed, int crucibles)
        {
            crucibles = Math.Max(0, crucibles);
            while (_crucibles.Count < crucibles) _crucibles.Add(Idle);

            int done = 0;
            // Crucibles past the current count (a lost upgrade) keep their smelt so nothing vanishes.
            for (int i = 0; i < _crucibles.Count; i++)
            {
                if (_crucibles[i] < 0f)
                {
                    if (!StartsSmelts || i >= crucibles || Ore <= 0 || Fuel <= 0) continue;
                    Ore--;
                    Fuel--;
                    _crucibles[i] = 0f; // a smelt that starts this tick also gets this tick's time
                }

                _crucibles[i] += dt * speed;
                if (_crucibles[i] >= BaseSmeltSeconds)
                {
                    done++;
                    _crucibles[i] = Idle;
                }
            }
            return done;
        }

        /// <summary>The hearth's contents for the save: ore, fuel and each crucible's progress (negative = idle).</summary>
        public (int ore, int fuel, float[] crucibles) Capture() => (Ore, Fuel, _crucibles.ToArray());

        /// <summary>Loads a saved hearth. Ore and fuel are clamped to the hearth's size.</summary>
        public void Restore(int ore, int fuel, float[] crucibles)
        {
            Ore = Math.Max(0, Math.Min(MaxOre, ore));
            Fuel = Math.Max(0, Math.Min(MaxFuel, fuel));
            _crucibles.Clear();
            if (crucibles != null)
                for (int i = 0; i < crucibles.Length; i++)
                    _crucibles.Add(crucibles[i] < 0f ? Idle : crucibles[i]);
        }

        /// <summary>End of the night: without <paramref name="keep"/> (Banked Coals) the hearth loses everything.</summary>
        public void EndNight(bool keep)
        {
            if (keep) return;
            Ore = 0;
            Fuel = 0;
            for (int i = 0; i < _crucibles.Count; i++) _crucibles[i] = Idle;
        }
    }
}
