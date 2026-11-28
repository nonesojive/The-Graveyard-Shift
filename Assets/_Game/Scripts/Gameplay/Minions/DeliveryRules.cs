using System.Collections.Generic;
using GraveyardShift.Gameplay.Coffins;
using GraveyardShift.Gameplay.Smelting;

namespace GraveyardShift.Gameplay.Minions
{
    public enum DeliveryStop { Portal, Smelter, Bench }

    /// <summary>
    /// Where a carrier takes one piece of loot (the Stoker upgrade): to the smelter while it is open and still has
    /// room for it, otherwise to the portal. Plain C#, tested; the brain calls it once per carried item with a shared budget.
    /// </summary>
    public static class DeliveryRules
    {
        /// <summary>
        /// Whether carriers take ore and fuel to the hearth at all (pass the result as <c>smelterOpen</c>). The hearth
        /// accepts in Running and Overtime, but in overtime it starts no new smelt, so what goes in waits for tomorrow:
        /// carriers take it there only with Banked Coals (<paramref name="bankedCoals"/>), else everything goes to the
        /// portal as before (owner's playtest, 2026-11-27).
        /// </summary>
        public static bool SmelterTakesDeliveries(bool accepting, bool overtime, bool bankedCoals)
            => accepting && (!overtime || bankedCoals);

        /// <summary>
        /// Stops for a whole load, in the load's order. Two passes (ore first, then the rest) so a branch listed before
        /// the ore it will feed still goes to the smelter. <paramref name="fuelBudget"/> is the hearth's ore minus its
        /// fuel charges, unclamped (see <see cref="For"/>).
        /// </summary>
        public static DeliveryStop[] Plan(IReadOnlyList<(SmeltRole role, int charges)> load, bool stoker, bool smelterOpen, int oreRoom, int fuelBudget)
            => Plan(load, null, stoker, smelterOpen, oreRoom, fuelBudget, false, 0, 0);

        /// <summary>
        /// Bench Supply (Coffin Contract): the same plan with the coffin bench as a third stop. <paramref name="benchLoad"/>
        /// holds each item's <see cref="BenchRole"/> and charges, in the load's order (null = nothing for the bench).
        /// Order: the smelter takes ore, then fuel while its budget wants it (Stoker); wood it does not take goes to the
        /// bench while <paramref name="woodRoom"/> covers its charges (all or nothing), else the portal; ingots go to the
        /// bench while <paramref name="ingotRoom"/> &gt; 0 (never the smelter). Room is counted off per item, so a mixed
        /// load counts itself. Pass 0 room (or <paramref name="benchSupply"/> false) in overtime or when the bench is closed.
        /// </summary>
        public static DeliveryStop[] Plan(IReadOnlyList<(SmeltRole role, int charges)> load,
            IReadOnlyList<(BenchRole role, int charges)> benchLoad, bool stoker, bool smelterOpen, int oreRoom, int fuelBudget,
            bool benchSupply, int woodRoom, int ingotRoom)
        {
            var stops = new DeliveryStop[load.Count];
            for (int i = 0; i < load.Count; i++)
                if (load[i].role == SmeltRole.Ore)
                    stops[i] = For(load[i].role, load[i].charges, stoker, smelterOpen, ref oreRoom, ref fuelBudget);
            for (int i = 0; i < load.Count; i++)
            {
                if (load[i].role == SmeltRole.Ore) continue;
                var stop = For(load[i].role, load[i].charges, stoker, smelterOpen, ref oreRoom, ref fuelBudget);
                if (stop == DeliveryStop.Portal && benchLoad != null && i < benchLoad.Count)
                    stop = ForBench(benchLoad[i].role, benchLoad[i].charges, benchSupply, ref woodRoom, ref ingotRoom);
                stops[i] = stop;
            }
            return stops;
        }

        /// <summary>
        /// Bench or portal for one piece the smelter did not take. Wood needs room for all its charges (a Dead Branch is
        /// 2) and takes them off <paramref name="woodRoom"/>; an ingot takes one off <paramref name="ingotRoom"/>.
        /// </summary>
        public static DeliveryStop ForBench(BenchRole role, int charges, bool benchSupply, ref int woodRoom, ref int ingotRoom)
        {
            if (!benchSupply) return DeliveryStop.Portal;
            switch (role)
            {
                case BenchRole.Wood when charges > 0 && charges <= woodRoom:
                    woodRoom -= charges;
                    return DeliveryStop.Bench;
                case BenchRole.Ingot when ingotRoom > 0:
                    ingotRoom--;
                    return DeliveryStop.Bench;
                default:
                    return DeliveryStop.Portal;
            }
        }

        /// <summary>
        /// <paramref name="smelterOpen"/> = built and <see cref="SmelterTakesDeliveries"/> (so overtime is false unless
        /// Banked Coals is owned). Ore goes while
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
