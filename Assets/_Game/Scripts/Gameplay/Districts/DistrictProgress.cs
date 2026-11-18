using System.Collections.Generic;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Progression;

namespace GraveyardShift.Gameplay.Districts
{
    /// <summary>
    /// How far each district has been bought up the district branch (owner, 2026-11-17): an unlock node opens the
    /// district with a few plots (3), plot nodes open more (3 each, up to its plotCount of 15), and a tier node
    /// deeper in makes its graves a tier better. Read straight from the owned upgrade nodes, so it can't drift
    /// from what was bought. Plain C# for the generator, the map and the progression sim.
    /// </summary>
    public sealed class DistrictProgress
    {
        readonly UpgradeService _upgrades;
        readonly IReadOnlyList<UpgradeDef> _nodes;

        public DistrictProgress(UpgradeService upgrades, IReadOnlyList<UpgradeDef> nodes)
        {
            _upgrades = upgrades;
            _nodes = nodes ?? new List<UpgradeDef>();
        }

        /// <summary>True if some node in the branch opens this district (else it is only opened by dev keys).</summary>
        public bool Governs(DistrictDef def)
        {
            foreach (var n in _nodes)
                if (n != null && n.district == def && n.districtEffect == DistrictUpgrade.Unlock) return true;
            return false;
        }

        public bool IsUnlocked(DistrictDef def) => Sum(def, DistrictUpgrade.Unlock, true) > 0;

        /// <summary>Plots open tonight: the unlock's plots plus every owned plot node's, at most the district's plotCount.</summary>
        public int OpenPlots(DistrictDef def)
        {
            if (def == null || !IsUnlocked(def)) return 0;
            int open = Sum(def, DistrictUpgrade.Unlock, false) + Sum(def, DistrictUpgrade.Plots, false);
            return System.Math.Min(def.plotCount, open);
        }

        /// <summary>Grave tiers this district's own tier nodes add (on top of the global GraveTier).</summary>
        public int TierBonus(DistrictDef def) => IsUnlocked(def) ? Sum(def, DistrictUpgrade.Tier, false) : 0;

        int Sum(DistrictDef def, DistrictUpgrade effect, bool countNodes)
        {
            int total = 0;
            if (def == null) return 0;
            foreach (var n in _nodes)
                if (n != null && n.district == def && n.districtEffect == effect && _upgrades.LevelOf(n) > 0)
                    total += countNodes ? 1 : n.districtAmount;
            return total;
        }

        /// <summary>
        /// The grave types a district can spawn at <paramref name="tier"/> (global GraveTier + its bonus): those at or
        /// below the tier, or, if none are, the lowest-tier ones it has, so an early district is never empty.
        /// </summary>
        public static void Eligible(DistrictDef def, int tier, List<GraveTypeEntry> into)
        {
            into.Clear();
            if (def == null || def.graveTypes == null) return;
            int lowest = int.MaxValue;
            foreach (var e in def.graveTypes)
            {
                if (e.type == null || e.weight <= 0f) continue;
                if (e.type.tier <= tier) into.Add(e);
                if (e.type.tier < lowest) lowest = e.type.tier;
            }
            if (into.Count > 0) return;
            foreach (var e in def.graveTypes)
                if (e.type != null && e.weight > 0f && e.type.tier == lowest) into.Add(e);
        }
    }
}
