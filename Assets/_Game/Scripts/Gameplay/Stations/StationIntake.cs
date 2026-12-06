using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Orders;
using GraveyardShift.Data;

namespace GraveyardShift.Gameplay.Stations
{
    /// <summary>What a crafting station sees in a piece of loot: the material it is made of (its <c>LootDef.material</c>).</summary>
    public static class StationIntake
    {
        /// <summary>
        /// The loot's material, or <see cref="MaterialKind.None"/> for remains (they pay Power, never feed a station) and
        /// for a piece worth no units (the coffin crate, whose units are set when the portal swallows it).
        /// </summary>
        public static MaterialKind Classify(LootDef def)
        {
            if (def == null || def.kind == LootKind.Remains) return MaterialKind.None;
            if (def.materialUnits <= 0) return MaterialKind.None;
            return def.material;
        }
    }
}
