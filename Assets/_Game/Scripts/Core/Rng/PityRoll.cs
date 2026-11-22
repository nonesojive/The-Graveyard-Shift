using System;

namespace GraveyardShift.Core.Rng
{
    /// <summary>
    /// Chance that grows on every miss and resets on a hit. Reuse for rare graves,
    /// "Portal Craves" events, rare loot — never write bespoke streak logic.
    /// </summary>
    public sealed class PityRoll
    {
        public float BaseChance { get; }
        public float IncrementOnMiss { get; }
        public float MaxChance { get; }
        public float CurrentChance { get; private set; }

        public PityRoll(float baseChance, float incrementOnMiss, float maxChance = 1f)
        {
            BaseChance = baseChance;
            IncrementOnMiss = incrementOnMiss;
            MaxChance = maxChance;
            CurrentChance = baseChance;
        }

        public bool Roll(RngStream rng)
        {
            bool hit = rng.NextDouble() < CurrentChance;
            CurrentChance = hit ? BaseChance : Math.Min(MaxChance, CurrentChance + IncrementOnMiss);
            return hit;
        }

        /// <summary>Loads a saved chance, clamped to [BaseChance, MaxChance].</summary>
        public void SetChance(float chance) => CurrentChance = Math.Max(BaseChance, Math.Min(MaxChance, chance));

        public void Reset() => CurrentChance = BaseChance;
    }
}
