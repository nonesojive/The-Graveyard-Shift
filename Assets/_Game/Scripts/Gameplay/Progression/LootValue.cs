using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;

namespace GraveyardShift.Gameplay.Progression
{
    /// <summary>
    /// What the portal pays for one item: each yield × that resource's multiplier.
    /// Power × PowerMult_All, and remains' Power also × PowerMult_Bones; Metal × MetalMult; Wood × WoodMult.
    /// </summary>
    public static class LootValue
    {
        public static ResourceSet Evaluate(in LootItem item, StatSheet stats)
        {
            var result = default(ResourceSet);
            var def = item.Def;
            if (def == null || def.yields == null) return result;
            foreach (var y in def.yields)
                result.Add(y.resource, y.amount * Multiplier(y.resource, def.kind, stats));
            return result;
        }

        public static double Multiplier(Resource r, LootKind kind, StatSheet stats) => r switch
        {
            Resource.Power => stats.Get(StatId.PowerMult_All) * (kind == LootKind.Remains ? stats.Get(StatId.PowerMult_Bones) : 1f),
            Resource.Metal => stats.Get(StatId.MetalMult),
            Resource.Wood => stats.Get(StatId.WoodMult),
            _ => 1,
        };
    }
}
