using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;

namespace GraveyardShift.Gameplay.Smelting
{
    public enum SmeltRole { None, Ore, Fuel }

    /// <summary>What the smelter does with a piece of loot: iron ore is smelted, wood is fuel, anything else it ignores.</summary>
    public static class SmelterIntake
    {
        /// <summary>The asset name of the ore (not its display name): the loot the mine veins drop.</summary>
        public const string OreAsset = "Loot_IronOre";

        /// <summary>
        /// Ore is the asset named Loot_IronOre. Fuel is loot whose yields are only Wood (total above 0); one Wood is one
        /// charge, so <paramref name="charges"/> is the whole Wood total. Anything else, including a mix, is None.
        /// </summary>
        public static SmeltRole Classify(LootDef def, out int charges)
        {
            charges = 0;
            if (def == null) return SmeltRole.None;
            if (def.name == OreAsset) return SmeltRole.Ore;
            if (def.yields == null || def.yields.Length == 0) return SmeltRole.None; // empty yields (the coffin crate) are None
            double wood = 0;
            foreach (var y in def.yields)
            {
                if (y.resource != Resource.Wood) return SmeltRole.None;
                wood += y.amount;
            }
            charges = (int)wood;
            return charges > 0 ? SmeltRole.Fuel : SmeltRole.None;
        }

        /// <summary>True if any of the upgrade stat modifiers targets one of the smelter stats (58-62).</summary>
        public static bool IsSmelterNode(UpgradeDef def)
        {
            if (def == null || def.modifiersPerLevel == null) return false;
            foreach (var m in def.modifiersPerLevel)
                if (m.stat >= StatId.SmelterBuilt && m.stat <= StatId.SmelterStoker) return true;
            return false;
        }
    }
}
