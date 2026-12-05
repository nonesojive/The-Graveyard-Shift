using System;

namespace GraveyardShift.Core.Orders
{
    /// <summary>What a piece of the night's work is made of. Append only.</summary>
    public enum MaterialKind
    {
        None = 0,
        Wood = 1,
        Metal = 2,
        Ore = 3,
        Ingot = 4,
        Planks = 5,
        Charcoal = 6,
        Nails = 7,
        Coffin = 8,
    }

    /// <summary>
    /// Which materials an item can stand in for on an order line. An item counts for itself first, then for
    /// what it was made from, nearest first (nails come from ingots, ingots from metal).
    /// </summary>
    public static class Materials
    {
        /// <summary>Units of the next material down that one step of making gives (piece 3 swaps in recipe amounts).</summary>
        public const double StepUnits = 1;

        /// <summary>The materials the stations that exist now can make (piece 3 adds to it).</summary>
        public static readonly MaterialKind[] BuildableToday =
            { MaterialKind.Wood, MaterialKind.Metal, MaterialKind.Ore, MaterialKind.Ingot, MaterialKind.Coffin };

        static readonly MaterialKind[] None = { MaterialKind.None };
        static readonly MaterialKind[] WoodOnly = { MaterialKind.Wood };
        static readonly MaterialKind[] MetalOnly = { MaterialKind.Metal };
        static readonly MaterialKind[] OreOnly = { MaterialKind.Ore };
        static readonly MaterialKind[] IngotChain = { MaterialKind.Ingot, MaterialKind.Metal };
        static readonly MaterialKind[] NailsChain = { MaterialKind.Nails, MaterialKind.Ingot, MaterialKind.Metal };
        static readonly MaterialKind[] PlanksChain = { MaterialKind.Planks, MaterialKind.Wood };
        static readonly MaterialKind[] CharcoalChain = { MaterialKind.Charcoal, MaterialKind.Wood };
        static readonly MaterialKind[] CoffinOnly = { MaterialKind.Coffin };

        /// <summary>The item itself, then what it was made from, nearest first. Shared arrays: do not change them.</summary>
        public static MaterialKind[] StandsInOrder(MaterialKind item)
        {
            switch (item)
            {
                case MaterialKind.Wood: return WoodOnly;
                case MaterialKind.Metal: return MetalOnly;
                case MaterialKind.Ore: return OreOnly;
                case MaterialKind.Ingot: return IngotChain;
                case MaterialKind.Nails: return NailsChain;
                case MaterialKind.Planks: return PlanksChain;
                case MaterialKind.Charcoal: return CharcoalChain;
                case MaterialKind.Coffin: return CoffinOnly; // coffins never stand in
                default: return None;
            }
        }

        /// <summary>
        /// True when <paramref name="item"/> can fill a <paramref name="line"/> line; <paramref name="unitsPerItem"/>
        /// is how many line units one item is worth (StepUnits for each step down the chain).
        /// </summary>
        public static bool CountsFor(MaterialKind item, MaterialKind line, out double unitsPerItem)
        {
            unitsPerItem = 0;
            if (line == MaterialKind.None) return false;
            var chain = StandsInOrder(item);
            double units = 1;
            for (int i = 0; i < chain.Length; i++)
            {
                if (chain[i] == line) { unitsPerItem = units; return true; }
                units *= StepUnits;
            }
            return false;
        }
    }
}
