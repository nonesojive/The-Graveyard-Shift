using GraveyardShift.Core.Economy;
using GraveyardShift.Data;

namespace GraveyardShift.Gameplay.Coffins
{
    public enum BenchRole { None, Wood, Ingot }

    /// <summary>What the coffin bench does with a piece of loot: wood is a craft input, an iron ingot is a craft input, anything else it ignores.</summary>
    public static class CoffinIntake
    {
        /// <summary>
        /// Wood: the def has at least one yield and every yield is Wood; <paramref name="charges"/> is the whole Wood
        /// total (a Dead Branch is 2). Ingot: the def is <see cref="GameConfig.smelterIngot"/>. The coffin crate, a mix
        /// and anything else is None.
        /// </summary>
        public static BenchRole Classify(LootDef def, GameConfig cfg, out int charges)
        {
            charges = 0;
            if (def == null) return BenchRole.None;
            if (cfg != null)
            {
                if (def == cfg.coffinCrate) return BenchRole.None;
                if (def == cfg.smelterIngot) return BenchRole.Ingot;
            }
            if (def.yields == null || def.yields.Length == 0) return BenchRole.None;
            double wood = 0;
            foreach (var y in def.yields)
            {
                if (y.resource != Resource.Wood) return BenchRole.None;
                wood += y.amount;
            }
            int n = (int)wood;
            if (n <= 0) return BenchRole.None;
            charges = n;
            return BenchRole.Wood;
        }
    }
}
