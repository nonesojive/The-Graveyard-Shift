using System.Collections.Generic;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Progression;

namespace GraveyardShift.Gameplay.Districts
{
    /// <summary>
    /// How far each district has been bought up its nodes in the Land area (piece 4): its Open node opens the
    /// district with its first plots, More Plots nodes open more (up to its plotCount, from the layout), and a tier node
    /// lifts its graves to the district's liftedGrave (Older Dead). Read straight from the owned upgrade nodes, so it can't drift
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

        /// <summary>
        /// The grave a district digs tonight (map spec, "What a district digs"): its lifted grave once one of its Tier
        /// nodes is owned and it has one, else its base grave. Null for a district that digs no graves.
        /// </summary>
        public GraveTypeDef GraveFor(DistrictDef def)
        {
            if (def == null) return null;
            if (def.liftedGrave != null && Sum(def, DistrictUpgrade.Tier, true) > 0) return def.liftedGrave;
            return def.baseGrave;
        }

        /// <summary>Trees or veins open tonight in a forest or mine: the unlock's and every Nodes node's, at most its nodeCount. 0 while locked.</summary>
        public int OpenNodes(DistrictDef def)
        {
            if (def == null || !IsUnlocked(def)) return 0;
            int open = Sum(def, DistrictUpgrade.Unlock, false) + Sum(def, DistrictUpgrade.Nodes, false);
            return System.Math.Min(def.nodeCount, open);
        }

        /// <summary>True once the Open node of the district named <c>District_&lt;id&gt;</c> is owned.</summary>
        public bool IsUnlocked(string districtId)
        {
            string name = "District_" + districtId;
            foreach (var n in _nodes)
                if (n != null && n.district != null && n.district.name == name
                    && n.districtEffect == DistrictUpgrade.Unlock && _upgrades.LevelOf(n) > 0)
                    return true;
            return false;
        }

        int Sum(DistrictDef def, DistrictUpgrade effect, bool countNodes)
        {
            int total = 0;
            if (def == null) return 0;
            foreach (var n in _nodes)
                if (n != null && n.district == def && n.districtEffect == effect && _upgrades.LevelOf(n) > 0)
                    total += countNodes ? 1 : n.districtAmount;
            return total;
        }
    }
}
