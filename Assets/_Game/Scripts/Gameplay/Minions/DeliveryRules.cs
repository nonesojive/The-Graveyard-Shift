using System.Collections.Generic;
using GraveyardShift.Gameplay.Smelting;

namespace GraveyardShift.Gameplay.Minions
{
    public enum DeliveryStop { Portal, Smelter }

    /// <summary>
    /// Where a carrier takes one piece of loot (the Stoker upgrade): to the smelter while it is open and still has
    /// room for it, otherwise to the portal. Plain C#, tested; the brain calls it once per carried item with a shared budget.
    /// </summary>
    public static class DeliveryRules
    {
        /// <summary>
        /// Stops for a whole load, in the load's order. Two passes (ore first, then the rest) so a branch listed before
        /// the ore it will feed still goes to the smelter. <paramref name="fuelBudget"/> is the hearth's ore minus its
        /// fuel charges, unclamped (see <see cref="For"/>).
        /// </summary>
        public static DeliveryStop[] Plan(IReadOnlyList<(SmeltRole role, int charges)> load, bool stoker, bool smelterOpen, int oreRoom, int fuelBudget)
        {
            var stops = new DeliveryStop[load.Count];
            for (int i = 0; i < load.Count; i++)
                if (load[i].role == SmeltRole.Ore)
                    stops[i] = For(load[i].role, load[i].charges, stoker, smelterOpen, ref oreRoom, ref fuelBudget);
            for (int i = 0; i < load.Count; i++)
                if (load[i].role != SmeltRole.Ore)
                    stops[i] = For(load[i].role, load[i].charges, stoker, smelterOpen, ref oreRoom, ref fuelBudget);
            return stops;
        }

        /// <summary>
        /// <paramref name="smelterOpen"/> = built and accepting (so overtime is false). Ore goes while
        /// <paramref name="oreRoom"/> &gt; 0 (takes one, and raises the fuel budget by one). <paramref name="fuelBudget"/>
        /// is the hearth's ore minus its fuel charges, unclamped: spare fuel makes it start negative. Fuel goes while it
        /// is &gt; 0 and takes its charges off (one branch may overshoot by a charge, leaving it negative).
        /// </summary>
        public static DeliveryStop For(SmeltRole role, int charges, bool stoker, bool smelterOpen, ref int oreRoom, ref int fuelBudget)
        {
            if (!stoker || !smelterOpen) return DeliveryStop.Portal;
            switch (role)
            {
                case SmeltRole.Ore when oreRoom > 0:
                    oreRoom--;
                    fuelBudget++; // each ore routed in needs a charge of its own
                    return DeliveryStop.Smelter;
                case SmeltRole.Fuel when fuelBudget > 0:
                    fuelBudget -= charges;
                    return DeliveryStop.Smelter;
                default:
                    return DeliveryStop.Portal;
            }
        }
    }
}
