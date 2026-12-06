using System;
using System.Collections.Generic;
using GraveyardShift.Core.Orders;
using GraveyardShift.Core.Stations;

namespace GraveyardShift.Gameplay.Minions
{
    /// <summary>
    /// What a carrier knows about one crafting station when it plans a load (piece 3): built per plan from
    /// <c>Station.All</c> by the brain (its arrays are the brain's, reused: no allocation per frame), or by hand in tests
    /// (<see cref="Of"/>). Room is in the station's own units (the smelter counts charcoal as 2 fuel units each).
    /// </summary>
    public struct StationView
    {
        /// <summary>kiln, smelter, sawmill, nailpress or bench (the <see cref="StationRecipes"/> ids).</summary>
        public string id;
        /// <summary>Carriers bring it input now: built, taking deliveries (overtime: its keep node), its feeder node owned.</summary>
        public bool open;
        /// <summary>Each input's material, in the recipe's order.</summary>
        public MaterialKind[] takes;
        /// <summary>Each input's room left, in station units.</summary>
        public int[] room;
        /// <summary>Station units one material unit of each input is worth (1, except charcoal at the smelter: 2).</summary>
        public int[] unitsPer;
        /// <summary>What a job makes (walked by <see cref="HaulPriority"/> to find a short order line down the chain).</summary>
        public MaterialKind makes;
        /// <summary>
        /// The smelter only: fuel units it is short of for the ore on its hearth, counting charcoal on hand, charcoal the
        /// kiln will make and charcoal on carriers (unclamped: spare fuel makes it negative). The kiln is fed only while
        /// this is above zero.
        /// </summary>
        public double fuelShortForOre;
        /// <summary>
        /// Units of its output still to come: the jobs under way and queued, plus that output already lying free (not
        /// held on a station's intake). Read for the kiln, so a short Charcoal order line is fed only while it lacks charcoal.
        /// </summary>
        public double madeToCome;

        /// <summary>The input taking <paramref name="m"/>, or -1.</summary>
        public int InputOf(MaterialKind m)
        {
            if (takes == null || m == MaterialKind.None) return -1;
            for (int i = 0; i < takes.Length; i++) if (takes[i] == m) return i;
            return -1;
        }

        /// <summary>A view of a recipe (tests): <paramref name="room"/> per input in the recipe's order (missing = 0).</summary>
        public static StationView Of(StationRecipe recipe, bool open, params int[] room)
        {
            var v = new StationView
            {
                id = recipe.id,
                open = open,
                takes = new MaterialKind[recipe.inputs.Length],
                room = new int[recipe.inputs.Length],
                unitsPer = new int[recipe.inputs.Length],
                makes = recipe.output,
            };
            for (int i = 0; i < recipe.inputs.Length; i++)
            {
                v.takes[i] = recipe.inputs[i].material;
                v.unitsPer[i] = Math.Max(1, recipe.inputs[i].unitsPerMaterialUnit);
                v.room[i] = room != null && i < room.Length ? room[i] : 0;
            }
            return v;
        }
    }

    /// <summary>
    /// Where a carrier takes each piece of its load (piece 3, the whole station chain). Per item, in this order:
    /// <list type="number">
    /// <item>an item that fills a still-short order line (counting what other carriers hold and what this load already
    /// sends to the portal) goes to the portal: the order comes first;</item>
    /// <item>ore to the smelter while it has ore room;</item>
    /// <item>wood to the kiln while the order's Charcoal line is still short (after the charcoal on other heads, sent to the
    /// portal in this load, still to come from the kiln and lying free: <see cref="StationView.madeToCome"/>), or while the
    /// smelter is short of fuel for its ore (<see cref="StationView.fuelShortForOre"/>); else to the sawmill while its wood
    /// room covers the item, else the portal;</item>
    /// <item>charcoal to the smelter while it has fuel room;</item>
    /// <item>ingots to the nail press while it has room;</item>
    /// <item>planks and nails to the bench while it has room;</item>
    /// <item>everything else, crates included, to the portal.</item>
    /// </list>
    /// A station that would refuse the item (room under its units) is never a stop for it. Room is counted off per item,
    /// so a mixed load counts itself; ore is planned first, then charcoal, then the rest, so wood and charcoal listed
    /// before the ore they would fuel still see its need. Plain C#, tested (<c>MinionJobTests</c>).
    /// </summary>
    public static class DeliveryRules
    {
        /// <summary>The portal, in a plan.</summary>
        public const int Portal = -1;

        /// <summary>
        /// Whether a station takes carriers' deliveries in this phase: accepting, and in overtime only with its keep node
        /// (the timed ones start no job in overtime, so what goes in waits for tomorrow).
        /// </summary>
        public static bool SmelterTakesDeliveries(bool accepting, bool overtime, bool bankedCoals)
            => accepting && (!overtime || bankedCoals);

        /// <summary>
        /// Stops for a whole load: each entry a station index into <paramref name="stations"/>, or <see cref="Portal"/>.
        /// <paramref name="units"/> holds each item's material units.
        /// </summary>
        public static int[] Plan(IReadOnlyList<MaterialKind> load, IReadOnlyList<double> units, ShiftOrder order, StationView[] stations)
            => Plan(load, units, order, stations, null);

        /// <summary>
        /// As above; <paramref name="carriedElsewhere"/> holds the material units on other carriers' heads, indexed by
        /// <see cref="MaterialKind"/> (null = none), which count toward the order first.
        /// </summary>
        public static int[] Plan(IReadOnlyList<MaterialKind> load, IReadOnlyList<double> units, ShiftOrder order,
            StationView[] stations, IReadOnlyList<double> carriedElsewhere)
        {
            var stops = new List<int>(load.Count);
            PlanInto(load, units, order, stations, stations != null ? stations.Length : 0, carriedElsewhere, stops);
            return stops.ToArray();
        }

        const int Kinds = 16;

        /// <summary>
        /// The plan written into <paramref name="stops"/> (cleared first), for callers that reuse their buffers. Only
        /// the first <paramref name="stationCount"/> views are read. Allocates nothing.
        /// </summary>
        public static void PlanInto(IReadOnlyList<MaterialKind> load, IReadOnlyList<double> units, ShiftOrder order,
            StationView[] stations, int stationCount, IReadOnlyList<double> carriedElsewhere, List<int> stops)
        {
            stops.Clear();
            int n = load.Count;
            for (int i = 0; i < n; i++) stops.Add(Portal);
            if (n == 0) return;

            // Room per station input, counted off as items are planned (the views are left as they are).
            int slots = 0;
            for (int s = 0; s < stationCount; s++) slots += stations[s].room != null ? stations[s].room.Length : 0;
            Span<int> room = stackalloc int[Math.Max(1, slots)];
            Span<int> first = stackalloc int[Math.Max(1, stationCount)];
            int at = 0;
            for (int s = 0; s < stationCount; s++)
            {
                first[s] = at;
                var r = stations[s].room;
                if (r == null) continue;
                for (int k = 0; k < r.Length; k++) room[at++] = r[k];
            }

            // Units this load already sends to the portal, by material (they count toward the order).
            Span<double> toPortal = stackalloc double[Kinds];
            toPortal.Clear();

            int kiln = Find(stations, stationCount, StationRecipes.Kiln.id);
            int smelter = Find(stations, stationCount, StationRecipes.Smelter.id);
            int sawmill = Find(stations, stationCount, StationRecipes.Sawmill.id);
            int press = Find(stations, stationCount, StationRecipes.NailPress.id);
            int bench = Find(stations, stationCount, StationRecipes.Bench.id);
            double fuelShort = smelter >= 0 && stations[smelter].open ? stations[smelter].fuelShortForOre : 0;
            // Charcoal one Wood unit becomes at the kiln (one charcoal unit per job), and the fuel units that is at the smelter.
            double charcoalPerWood = 1.0 / Math.Max(1, StationRecipes.Kiln.inputs[0].perJob);
            double fuelPerCharcoal = 0;
            if (smelter >= 0)
            {
                int c = stations[smelter].InputOf(MaterialKind.Charcoal);
                fuelPerCharcoal = c >= 0 && stations[smelter].unitsPer != null ? stations[smelter].unitsPer[c] : 1;
            }
            // Charcoal the order's own Charcoal line still lacks, after what other carriers hold and the kiln will make or
            // has made (this load's charcoal sent to the portal is counted off as it is planned, in the charcoal pass).
            double charcoalShort = 0;
            if (order != null && kiln >= 0 && stations[kiln].open)
            {
                double elsewhere = carriedElsewhere != null && (int)MaterialKind.Charcoal < carriedElsewhere.Count
                    ? carriedElsewhere[(int)MaterialKind.Charcoal] : 0;
                charcoalShort = HaulPriority.LineShort(order, MaterialKind.Charcoal) - elsewhere - stations[kiln].madeToCome;
            }

            // Three passes: ore, then charcoal, then the rest.
            for (int pass = 0; pass < 3; pass++)
            {
                for (int i = 0; i < n; i++)
                {
                    var m = load[i];
                    int itemPass = m == MaterialKind.Ore ? 0 : m == MaterialKind.Charcoal ? 1 : 2;
                    if (itemPass != pass) continue;
                    double u = units[i];

                    int stop = Portal;
                    if (!FillsAShortLine(order, m, carriedElsewhere, toPortal))
                    {
                        switch (m)
                        {
                            case MaterialKind.Ore:
                                if (Take(stations, smelter, room, first, m, u, out int oreIn))
                                {
                                    stop = smelter;
                                    fuelShort += oreIn; // each ore needs a fuel unit of its own
                                }
                                break;
                            case MaterialKind.Wood:
                                if ((charcoalShort > 1e-9 || fuelShort > 0) && Take(stations, kiln, room, first, m, u, out _))
                                {
                                    stop = kiln;
                                    // The order's line first, then the smelter's fuel.
                                    double made = u * charcoalPerWood;
                                    double forOrder = Math.Min(made, Math.Max(0, charcoalShort));
                                    charcoalShort -= forOrder;
                                    fuelShort -= (made - forOrder) * fuelPerCharcoal;
                                }
                                else if (Take(stations, sawmill, room, first, m, u, out _)) stop = sawmill;
                                break;
                            case MaterialKind.Charcoal:
                                if (Take(stations, smelter, room, first, m, u, out int fuelIn))
                                {
                                    stop = smelter;
                                    fuelShort -= fuelIn;
                                }
                                break;
                            case MaterialKind.Ingot:
                                if (Take(stations, press, room, first, m, u, out _)) stop = press;
                                break;
                            case MaterialKind.Planks:
                            case MaterialKind.Nails:
                                if (Take(stations, bench, room, first, m, u, out _)) stop = bench;
                                break;
                        }
                    }
                    stops[i] = stop;
                    if (stop == Portal && (int)m > 0 && (int)m < Kinds) toPortal[(int)m] += u;
                    if (stop == Portal && m == MaterialKind.Charcoal) charcoalShort -= u;
                }
            }
        }

        /// <summary>
        /// The smelter's fuel units short of the ore on its hearth (unclamped: spare fuel makes it negative).
        /// <paramref name="charcoalComing"/> is the charcoal on other carriers' heads, still to come from the kiln and lying
        /// free; <paramref name="charcoalForOrder"/> of it goes to the order first (<see cref="HaulPriority.StillShort"/> of
        /// Charcoal, as rule 1 sends it), so only the rest is fuel.
        /// </summary>
        public static double FuelShortForOre(int oreUnits, int fuelUnits, int fuelPerCharcoal, double charcoalComing, double charcoalForOrder)
            => oreUnits - fuelUnits - Math.Max(0, charcoalComing - Math.Max(0, charcoalForOrder)) * Math.Max(1, fuelPerCharcoal);

        /// <summary>Whether <paramref name="m"/> still fills a short order line, counting what other carriers and this load's portal share hold.</summary>
        static bool FillsAShortLine(ShiftOrder order, MaterialKind m, IReadOnlyList<double> elsewhere, Span<double> toPortal)
        {
            if (order == null || m == MaterialKind.None) return false;
            double carried = 0;
            for (int k = 1; k < Kinds; k++)
            {
                double have = toPortal[k] + (elsewhere != null && k < elsewhere.Count ? elsewhere[k] : 0);
                if (have <= 0) continue;
                if (Materials.CountsFor((MaterialKind)k, m, out double per)) carried += have * per;
            }
            return HaulPriority.StillShort(order, m) > carried + 1e-9;
        }

        static int Find(StationView[] stations, int count, string id)
        {
            for (int s = 0; s < count; s++) if (stations[s].id == id) return s;
            return -1;
        }

        /// <summary>
        /// Station <paramref name="s"/> takes the item if it is open, takes <paramref name="m"/> and has room for all its
        /// units (a station that would refuse it is no stop); the room is counted off and <paramref name="stationUnits"/> set.
        /// </summary>
        static bool Take(StationView[] stations, int s, Span<int> room, Span<int> first, MaterialKind m, double units, out int stationUnits)
        {
            stationUnits = 0;
            if (s < 0 || !stations[s].open) return false;
            int input = stations[s].InputOf(m);
            if (input < 0 || stations[s].room == null || input >= stations[s].room.Length) return false;
            int per = stations[s].unitsPer != null && input < stations[s].unitsPer.Length ? Math.Max(1, stations[s].unitsPer[input]) : 1;
            stationUnits = (int)Math.Floor(units * per + 1e-9);
            int slot = first[s] + input;
            if (stationUnits <= 0 || stationUnits > room[slot]) { stationUnits = 0; return false; }
            room[slot] -= stationUnits;
            return true;
        }
    }
}
