using System.Collections.Generic;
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
    /// With no order (Nights 0 and 1) remains are 1 and materials 2. A material that feeds an open station on the way to
    /// a still-short line also ranks 0 (piece 3: the recipe graph is walked through the open stations, so wood feeds a
    /// short Coffin line through the sawmill and the bench, or the kiln, smelter, press and bench); only open stations
    /// count, since carriers route only what they already carry and nobody else would ever bring it.
    /// Plain C#, no allocation.
    /// </summary>
    public static class HaulPriority
    {
        public const int Leave = int.MaxValue;

        /// <summary>How deep the station chain is walked (wood to coffins is four stations).</summary>
        const int MaxChain = 6;

        /// <param name="alreadyCarriedFor">Units of <paramref name="m"/> (or stand-ins) already on carriers' heads.</param>
        /// <param name="stations">The stations as carriers see them now (null or empty = none open).</param>
        public static int Of(LootKind kind, MaterialKind m, ShiftOrder order, bool anyRemainsFree, double alreadyCarriedFor,
            StationView[] stations = null)
            => Of(kind, m, order, anyRemainsFree, alreadyCarriedFor, stations, stations != null ? stations.Length : 0);

        /// <summary>As above, reading only the first <paramref name="stationCount"/> views (callers reuse a buffer).</summary>
        public static int Of(LootKind kind, MaterialKind m, ShiftOrder order, bool anyRemainsFree, double alreadyCarriedFor,
            StationView[] stations, int stationCount)
        {
            if (order != null && m != MaterialKind.None)
            {
                if (StillShort(order, m) > alreadyCarriedFor + 1e-9) return 0;
                if (FeedsAShortLine(m, order, stations, stationCount, MaxChain)) return 0;
            }

            // Remains, pure-Power goods and coffins pay Power at the portal.
            if (kind == LootKind.Remains || m == MaterialKind.None || m == MaterialKind.Coffin) return 1;

            if (order == null) return 2;
            if (!order.Met || anyRemainsFree) return Leave;
            return 2;
        }

        /// <summary>
        /// Whether an open station takes <paramref name="m"/> and what it makes fills a short line, or feeds another open
        /// station whose output does, down the chain.
        /// </summary>
        static bool FeedsAShortLine(MaterialKind m, ShiftOrder order, StationView[] stations, int count, int depth)
        {
            if (stations == null || depth <= 0) return false;
            for (int s = 0; s < count; s++)
            {
                var v = stations[s];
                if (!v.open || v.makes == MaterialKind.None || v.makes == m || v.InputOf(m) < 0) continue;
                if (StillShort(order, v.makes) > 1e-9) return true;
                if (FeedsAShortLine(v.makes, order, stations, count, depth - 1)) return true;
            }
            return false;
        }

        /// <summary>
        /// Units on heads that would fill a line of <paramref name="m"/>, in <paramref name="m"/> units, from material
        /// units carried by kind (indexed by <see cref="MaterialKind"/>).
        /// </summary>
        public static double CarriedFor(IReadOnlyList<double> carriedByKind, MaterialKind m)
        {
            if (m == MaterialKind.None || carriedByKind == null) return 0;
            double sum = 0;
            for (int k = 1; k < carriedByKind.Count; k++)
            {
                if (carriedByKind[k] <= 0) continue;
                if (Materials.CountsFor((MaterialKind)k, m, out double per)) sum += carriedByKind[k] * per;
            }
            return sum;
        }

        /// <summary>Units the order's own <paramref name="line"/> lines still want (no stand-ins; 0 with no order).</summary>
        public static double LineShort(ShiftOrder order, MaterialKind line)
        {
            if (order == null) return 0;
            double units = 0;
            for (int i = 0; i < order.Lines.Length; i++)
            {
                if (order.Lines[i].material != line) continue;
                double need = order.Lines[i].wanted - order.Lines[i].delivered;
                if (need > 0) units += need;
            }
            return units;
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
