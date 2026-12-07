using System;
using System.Collections.Generic;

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
        /// <summary>
        /// Fills <paramref name="into"/> (cleared first) with the materials the day's order may ask for: raw Wood, Metal
        /// and Ore always; Ingot, Planks and Charcoal once the Production Yard is open; Nails and Coffin once Workshop
        /// Row is open. Nothing is allocated when the list has room.
        /// </summary>
        public static void Buildable(bool productionYardOpen, bool workshopRowOpen, List<MaterialKind> into)
        {
            into.Clear();
            into.Add(MaterialKind.Wood);
            into.Add(MaterialKind.Metal);
            into.Add(MaterialKind.Ore);
            if (productionYardOpen)
            {
                into.Add(MaterialKind.Ingot);
                into.Add(MaterialKind.Planks);
                into.Add(MaterialKind.Charcoal);
            }
            if (workshopRowOpen)
            {
                into.Add(MaterialKind.Nails);
                into.Add(MaterialKind.Coffin);
            }
        }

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
        /// Line units one unit of <paramref name="item"/> fills on a <paramref name="line"/> line (0 if it can't):
        /// itself 1, a plank 2/3 Wood, charcoal 1 Wood, an ingot 1 Metal, a nail 1/4 Ingot or 1/4 Metal. Coffins stand
        /// in for nothing.
        /// </summary>
        public static double StandIn(MaterialKind item, MaterialKind line)
        {
            if (line == MaterialKind.None || item == MaterialKind.None) return 0;
            if (item == line) return 1;
            switch (item)
            {
                case MaterialKind.Planks: return line == MaterialKind.Wood ? 2.0 / 3.0 : 0;
                case MaterialKind.Charcoal: return line == MaterialKind.Wood ? 1 : 0;
                case MaterialKind.Ingot: return line == MaterialKind.Metal ? 1 : 0;
                case MaterialKind.Nails: return line == MaterialKind.Ingot || line == MaterialKind.Metal ? 0.25 : 0;
                default: return 0;
            }
        }

        /// <summary>
        /// True when <paramref name="item"/> can fill a <paramref name="line"/> line; <paramref name="unitsPerItem"/>
        /// is how many line units one item is worth (<see cref="StandIn"/>).
        /// </summary>
        public static bool CountsFor(MaterialKind item, MaterialKind line, out double unitsPerItem)
        {
            unitsPerItem = StandIn(item, line);
            return unitsPerItem > 0;
        }
    }
}
