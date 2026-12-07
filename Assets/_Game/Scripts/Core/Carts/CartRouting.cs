using System.Collections.Generic;
using GraveyardShift.Data;

namespace GraveyardShift.Core.Carts
{
    /// <summary>Stop choice and clock-off settling for ghost carts (plain C#).</summary>
    public static class CartRouting
    {
        /// <summary>How a cart's load is settled at clock-off.</summary>
        public enum Settle { PayNow, ToDepot }

        /// <summary>
        /// The index of the shortest usable stop walk, if it is shorter than <paramref name="walkToDestination"/>;
        /// otherwise -1 (carry it all the way).
        /// </summary>
        public static int ChooseStop(float walkToDestination, IReadOnlyList<float> walkToStops, IReadOnlyList<bool> stopUsable)
        {
            int best = -1;
            float bestWalk = walkToDestination;
            for (int i = 0; i < walkToStops.Count; i++)
            {
                if (i < stopUsable.Count && !stopUsable[i]) continue;
                if (walkToStops[i] < bestWalk)
                {
                    bestWalk = walkToStops[i];
                    best = i;
                }
            }
            return best;
        }

        /// <summary>Portal loads are paid at once; depot loads go to the depot once the Production Yard is open, else are paid at once.</summary>
        public static Settle ClockOff(CartDestination dest, bool productionYardOpen) =>
            dest == CartDestination.Depot && productionYardOpen ? Settle.ToDepot : Settle.PayNow;
    }
}
