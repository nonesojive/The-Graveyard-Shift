using GraveyardShift.Core.Orders;

namespace GraveyardShift.Core.Stations
{
    /// <summary>
    /// The five stations' recipes (first cut). Kiln: 1 Wood unit makes 1 charcoal. Smelter: 1 Ore and 1 fuel unit
    /// make 1 ingot, and 1 charcoal is 2 fuel units. Sawmill (worked): 2 Wood units make a plank bundle. Nail press
    /// (worked): 1 Ingot makes a nail bundle. Bench (worked): 4 Planks and 4 Nails make a crate. Output amounts per
    /// item (a bundle's units, a crate's coffins) are the scene's business, not the rules'.
    /// </summary>
    public static class StationRecipes
    {
        const int MaxSlots = 4;

        public static readonly StationRecipe Kiln = new StationRecipe("kiln", StationMode.Timed,
            new[] { new StationInput(MaterialKind.Wood, 8, 1) }, MaterialKind.Charcoal, 5f, MaxSlots);

        public static readonly StationRecipe Smelter = new StationRecipe("smelter", StationMode.Timed,
            new[] { new StationInput(MaterialKind.Ore, 8, 1), new StationInput(MaterialKind.Charcoal, 8, 1, 2) },
            MaterialKind.Ingot, 6f, MaxSlots);

        public static readonly StationRecipe Sawmill = new StationRecipe("sawmill", StationMode.Worked,
            new[] { new StationInput(MaterialKind.Wood, 8, 2) }, MaterialKind.Planks, 6f, MaxSlots);

        public static readonly StationRecipe NailPress = new StationRecipe("nailpress", StationMode.Worked,
            new[] { new StationInput(MaterialKind.Ingot, 4, 1) }, MaterialKind.Nails, 6f, MaxSlots);

        public static readonly StationRecipe Bench = new StationRecipe("bench", StationMode.Worked,
            new[] { new StationInput(MaterialKind.Planks, 12, 4), new StationInput(MaterialKind.Nails, 12, 4) },
            MaterialKind.Coffin, 10f, MaxSlots);

        public static readonly StationRecipe[] All = { Kiln, Smelter, Sawmill, NailPress, Bench };
    }
}
