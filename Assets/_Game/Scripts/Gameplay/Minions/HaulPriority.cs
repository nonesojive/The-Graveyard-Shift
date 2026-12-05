using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Orders;

namespace GraveyardShift.Gameplay.Minions
{
    /// <summary>
    /// What a hauler picks up first (core-loop rebuild). Lower is sooner:
    /// 0 = a material the day's shift order still needs (counting what others already carry),
    /// 1 = remains and coffins (they pay Power),
    /// 2 = any other material, once the order is met and no remains lie free,
    /// <see cref="Leave"/> = leave it lying (a material the order does not need while it is short, or while remains lie free).
    /// With no order (Nights 0 and 1) remains are 1 and materials 2. A material that feeds a machine making a still-short
    /// line also ranks 0, but only while that machine's supply is owned and the machine is open (the carriers' Stoker and
    /// Bench Supply rules only route what a hauler already carries, so nobody else would ever bring it).
    /// Today: the smelter takes ore and wood (fuel) for ingots; the bench takes wood and ingots for coffins.
    /// Plain C#, no allocation.
    /// </summary>
    public static class HaulPriority
    {
        public const int Leave = int.MaxValue;

        /// <param name="alreadyCarriedFor">Units of <paramref name="m"/> (or stand-ins) already on carriers' heads.</param>
        /// <param name="smelterFeeds">The Stoker is owned and the smelter is open: carriers feed it ore and fuel.</param>
        /// <param name="benchFeeds">Bench Supply is owned and the bench is open: carriers feed it wood and ingots.</param>
        public static int Of(LootKind kind, MaterialKind m, ShiftOrder order, bool anyRemainsFree, double alreadyCarriedFor,
            bool smelterFeeds = false, bool benchFeeds = false)
        {
            if (order != null && m != MaterialKind.None)
            {
                if (StillShort(order, m) > alreadyCarriedFor + 1e-9) return 0;
                if (FeedsAShortLine(m, order, smelterFeeds, benchFeeds)) return 0;
            }

            // Remains, pure-Power goods and coffins pay Power at the portal.
            if (kind == LootKind.Remains || m == MaterialKind.None || m == MaterialKind.Coffin) return 1;

            if (order == null) return 2;
            if (!order.Met || anyRemainsFree) return Leave;
            return 2;
        }

        static bool FeedsAShortLine(MaterialKind m, ShiftOrder order, bool smelterFeeds, bool benchFeeds)
        {
            bool ingotShort = false, coffinShort = false;
            if (smelterFeeds && (m == MaterialKind.Ore || m == MaterialKind.Wood))
            {
                ingotShort = StillShort(order, MaterialKind.Ingot) > 0;
                if (ingotShort) return true;
                if (benchFeeds && StillShort(order, MaterialKind.Coffin) > 0) return true; // ingots for the bench's coffins
            }
            if (benchFeeds && (m == MaterialKind.Wood || m == MaterialKind.Ingot))
                coffinShort = StillShort(order, MaterialKind.Coffin) > 0;
            return coffinShort;
        }

        /// <summary>How many units of <paramref name="item"/> the order's short lines still want (stand-ins counted).</summary>
        public static double StillShort(ShiftOrder order, MaterialKind item)
        {
            double units = 0;
            var chain = Materials.StandsInOrder(item);
            for (int c = 0; c < chain.Length; c++)
            {
                if (!Materials.CountsFor(item, chain[c], out double perItem) || perItem <= 0) continue;
                for (int i = 0; i < order.Lines.Length; i++)
                {
                    if (order.Lines[i].material != chain[c]) continue;
                    double need = order.Lines[i].wanted - order.Lines[i].delivered;
                    if (need > 0) units += need / perItem;
                }
            }
            return units;
        }
    }
}
