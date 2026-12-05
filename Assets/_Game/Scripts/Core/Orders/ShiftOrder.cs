using System;

namespace GraveyardShift.Core.Orders
{
    /// <summary>One line of an order: this much of a material, and how much has come in so far.</summary>
    public struct OrderLine
    {
        public MaterialKind material;
        public double wanted;
        public double delivered;

        public OrderLine(MaterialKind material, double wanted)
        {
            this.material = material;
            this.wanted = wanted;
            delivered = 0;
        }
    }

    /// <summary>A day's shift order: a few material lines, a bonus, and the rank it was rolled for. Plain C#.</summary>
    public sealed class ShiftOrder
    {
        /// <summary>Over-delivery adds at most this fraction of the bonus.</summary>
        public const double OverAsymptote = 0.5;

        public readonly OrderLine[] Lines;
        public readonly double Bonus;
        public readonly int Rank;

        /// <summary>What was handed in beyond every applicable line, in the item's own units.</summary>
        public double Over { get; private set; }

        public ShiftOrder(int rank, double bonus, params OrderLine[] lines)
        {
            Rank = rank;
            Bonus = bonus;
            Lines = lines ?? new OrderLine[0];
        }

        public double TotalWanted
        {
            get
            {
                double sum = 0;
                for (int i = 0; i < Lines.Length; i++) sum += Lines[i].wanted;
                return sum;
            }
        }

        public bool Met
        {
            get
            {
                for (int i = 0; i < Lines.Length; i++)
                    if (Lines[i].delivered < Lines[i].wanted) return false;
                return true;
            }
        }

        /// <summary>True while some line this item can stand in for is still short.</summary>
        public bool StillNeeds(MaterialKind item)
        {
            var chain = Materials.StandsInOrder(item);
            for (int c = 0; c < chain.Length; c++)
                for (int i = 0; i < Lines.Length; i++)
                    if (Lines[i].material == chain[c] && Lines[i].delivered < Lines[i].wanted) return true;
            return false;
        }

        /// <summary>
        /// Hands in items. The most specific line takes units first, the rest carries on down the chain; what no
        /// line can take counts as <see cref="Over"/>. Returns the units (of the item) credited to lines.
        /// </summary>
        public double Deliver(MaterialKind item, double units)
        {
            if (units <= 0) return 0;
            double left = units;
            var chain = Materials.StandsInOrder(item);
            for (int c = 0; c < chain.Length && left > 0; c++)
            {
                if (!Materials.CountsFor(item, chain[c], out double perItem) || perItem <= 0) continue;
                for (int i = 0; i < Lines.Length && left > 0; i++)
                {
                    if (Lines[i].material != chain[c]) continue;
                    double need = Lines[i].wanted - Lines[i].delivered;
                    if (need <= 0) continue;
                    double take = Math.Min(left, need / perItem);
                    Lines[i].delivered += take * perItem;
                    left -= take;
                }
            }
            double credited = units - left;
            Over += left;
            return credited;
        }

        /// <summary>0 if missed; else the bonus plus up to half again for over-delivery, with diminishing returns.</summary>
        public double Payout()
        {
            if (!Met) return 0;
            double total = TotalWanted;
            if (total <= 0) return Bonus;
            return Bonus + Bonus * OverAsymptote * (1 - Math.Exp(-Over / total));
        }
    }
}
