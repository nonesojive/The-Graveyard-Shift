using GraveyardShift.Core.Stats;
using GraveyardShift.Data;

namespace GraveyardShift.Gameplay.Progression
{
    /// <summary>
    /// What the progression sim still needs from the old smelter: the ore's asset name and the smelter-node test. The
    /// sim's smelter and bench model is switched off (piece 3, Task 10: the stations are scene objects, not modelled).
    /// </summary>
    public static class SimSmelterRules
    {
        /// <summary>The asset name of the ore (not its display name): the loot the mine veins drop.</summary>
        public const string OreAsset = "Loot_IronOre";

        /// <summary>True if any of the upgrade's stat modifiers targets one of the smelter stats (58-62).</summary>
        public static bool IsSmelterNode(UpgradeDef def)
        {
            if (def == null || def.modifiersPerLevel == null) return false;
            foreach (var m in def.modifiersPerLevel)
                if (m.stat >= StatId.SmelterBuilt && m.stat <= StatId.SmelterStoker) return true;
            return false;
        }
    }
}
