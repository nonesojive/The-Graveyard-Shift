using System.Collections.Generic;
using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Orders;
using GraveyardShift.Core.Stations;
using GraveyardShift.Core.Stats;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Coffins;
using GraveyardShift.Gameplay.Minions;
using NUnit.Framework;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// Who does what (owner, 2026-11-18): the intern does every job and carries; diggers, loggers and miners
    /// only their own job and carry nothing; zombies only carry.
    /// </summary>
    public class MinionJobTests
    {
        [Test]
        public void Intern_DoesEverything_AndCarries()
        {
            // Every kind of work, the stations' crafting included (piece 3: it crafts last, see Intern_CraftsOnlyWhenNothingElseIsFree).
            foreach (WorkKind k in System.Enum.GetValues(typeof(WorkKind)))
                Assert.IsTrue(MinionJobs.Works(MinionRole.Intern, k), k.ToString());
            Assert.IsTrue(MinionJobs.Carries(MinionRole.Intern));
        }

        /// <summary>
        /// Review fix, 2026-11-27: a headstone stands at its grave's portal end, so an intern walking back from the portal
        /// reached the stone first and broke nearly every one before digging. Interns (and miners) leave grave markers
        /// for when nothing else they work is free; loggers, diggers and the rest are unchanged.
        /// </summary>
        [Test]
        public void Intern_LeavesGraveMarkersForLast()
        {
            Assert.IsTrue(MinionJobs.MarkersLast(MinionRole.Intern));
            Assert.IsTrue(MinionJobs.MarkersLast(MinionRole.Miner));
            foreach (var r in MinionJobs.All)
                if (r is not (MinionRole.Intern or MinionRole.Miner)) Assert.IsFalse(MinionJobs.MarkersLast(r), r.ToString());
        }

        [Test]
        public void OnlyTheCraftersAndTheIntern_Craft()
        {
            foreach (var r in (MinionRole[])System.Enum.GetValues(typeof(MinionRole)))
            {
                bool crafts = r is MinionRole.Carpenter or MinionRole.Sawyer or MinionRole.Smith or MinionRole.Intern;
                Assert.AreEqual(crafts, MinionJobs.Works(r, WorkKind.Craft), $"{r} on Craft");
                Assert.AreEqual(crafts, MinionJobs.StationFor(r) != null, $"{r} has a station");
            }
            Assert.AreEqual(6, (int)MinionRole.Sawyer, "append-only enum");
            Assert.AreEqual(7, (int)MinionRole.Smith, "append-only enum");
        }

        /// <summary>The Skeleton Sawyer (piece 3): only the sawmill, carries nothing, its own walk and work stats, ignores the grace.</summary>
        [Test]
        public void Sawyer_WorksOnlyTheSawmill()
        {
            Assert.AreEqual("sawmill", MinionJobs.StationFor(MinionRole.Sawyer));
            Assert.IsTrue(MinionJobs.WorksStation(MinionRole.Sawyer, "sawmill"));
            foreach (var id in new[] { "kiln", "smelter", "nailpress", "bench" })
                Assert.IsFalse(MinionJobs.WorksStation(MinionRole.Sawyer, id), id);
            AssertCrafter(MinionRole.Sawyer, StatId.SawyerMoveSpeed, StatId.SawyerWorkSpeed, "Skeleton Sawyer");
        }

        /// <summary>The Skeleton Smith (piece 3): only the nail press, same shape as the sawyer.</summary>
        [Test]
        public void Smith_WorksOnlyTheNailPress()
        {
            Assert.AreEqual("nailpress", MinionJobs.StationFor(MinionRole.Smith));
            Assert.IsTrue(MinionJobs.WorksStation(MinionRole.Smith, "nailpress"));
            foreach (var id in new[] { "kiln", "smelter", "sawmill", "bench" })
                Assert.IsFalse(MinionJobs.WorksStation(MinionRole.Smith, id), id);
            AssertCrafter(MinionRole.Smith, StatId.SmithMoveSpeed, StatId.SmithWorkSpeed, "Skeleton Smith");
        }

        static void AssertCrafter(MinionRole role, StatId move, StatId work, string title)
        {
            Assert.IsTrue(MinionJobs.IsCrafter(role));
            foreach (WorkKind k in System.Enum.GetValues(typeof(WorkKind)))
                Assert.AreEqual(k == WorkKind.Craft, MinionJobs.Works(role, k), $"{role} on {k}");
            Assert.IsFalse(MinionJobs.WorksAnything(role), "no grave or breakable search");
            Assert.IsFalse(MinionJobs.Carries(role));
            Assert.IsFalse(MinionJobs.CraftsLast(role), "a crafter's station is its first and only work");
            Assert.IsTrue(MinionJobs.WorksThroughOvertime(role));
            var stats = new StatSheet();
            stats.SetBase(StatId.MinionCarryCapacity, 3);
            stats.SetBase(StatId.InternCarryCapacity, 2);
            Assert.AreEqual(0, MinionJobs.Capacity(role, stats));
            Assert.AreEqual(move, MinionJobs.MoveStat(role));
            Assert.AreEqual(work, MinionJobs.WorkStat(role));
            Assert.AreEqual(title, MinionJobs.Title(role));
            Assert.AreNotEqual(MinionJobs.CountStat(MinionRole.Carpenter), MinionJobs.CountStat(role));
        }

        /// <summary>The Intern works every station, but only when no grave, tree or ore is free for it (like MarkersLast).</summary>
        [Test]
        public void Intern_CraftsOnlyWhenNothingElseIsFree()
        {
            Assert.AreEqual(MinionJobs.AnyStation, MinionJobs.StationFor(MinionRole.Intern));
            foreach (var id in new[] { "kiln", "smelter", "sawmill", "nailpress", "bench" })
                Assert.IsTrue(MinionJobs.WorksStation(MinionRole.Intern, id), id);
            Assert.IsTrue(MinionJobs.CraftsLast(MinionRole.Intern));
            Assert.IsTrue(MinionJobs.WorksAnything(MinionRole.Intern), "it still looks for graves and breakables first");
            Assert.IsTrue(MinionJobs.Carries(MinionRole.Intern));
            Assert.IsFalse(MinionJobs.WorksThroughOvertime(MinionRole.Intern), "it clocks out at the grace");
            foreach (var r in (MinionRole[])System.Enum.GetValues(typeof(MinionRole)))
                if (r != MinionRole.Intern) Assert.IsFalse(MinionJobs.CraftsLast(r), r.ToString());
            Assert.IsNull(MinionJobs.StationFor(MinionRole.Hauler));
            Assert.IsNull(MinionJobs.StationFor(MinionRole.Digger));
            Assert.AreEqual("bench", MinionJobs.StationFor(MinionRole.Carpenter));
        }

        /// <summary>
        /// Skeleton Carpenters (Coffin Contract, Task 4): only the Coffin Bench, carry nothing, their own count / walk /
        /// craft stats, and (like zombie haulers) they ignore the overtime grace.
        /// </summary>
        [Test]
        public void Carpenter_OnlyCrafts_CarriesNothing_WorksThroughOvertime()
        {
            Assert.AreEqual(5, (int)MinionRole.Carpenter, "append-only enum");
            Assert.Contains(MinionRole.Carpenter, MinionJobs.All);
            foreach (WorkKind k in System.Enum.GetValues(typeof(WorkKind)))
                Assert.AreEqual(k == WorkKind.Craft, MinionJobs.Works(MinionRole.Carpenter, k), $"carpenter on {k}");
            Assert.IsFalse(MinionJobs.WorksAnything(MinionRole.Carpenter), "no grave or breakable search: the bench only");
            Assert.IsFalse(MinionJobs.Carries(MinionRole.Carpenter));
            var stats = new StatSheet();
            stats.SetBase(StatId.MinionCarryCapacity, 3);
            stats.SetBase(StatId.InternCarryCapacity, 2);
            Assert.AreEqual(0, MinionJobs.Capacity(MinionRole.Carpenter, stats));
            Assert.AreEqual(StatId.MinionCarpenters, MinionJobs.CountStat(MinionRole.Carpenter));
            Assert.AreEqual(StatId.CarpenterMoveSpeed, MinionJobs.MoveStat(MinionRole.Carpenter));
            Assert.AreEqual(StatId.CarpenterWorkSpeed, MinionJobs.WorkStat(MinionRole.Carpenter));
            Assert.AreEqual("Skeleton Carpenter", MinionJobs.Title(MinionRole.Carpenter));

            Assert.IsTrue(MinionJobs.WorksThroughOvertime(MinionRole.Carpenter));
            Assert.IsTrue(MinionJobs.WorksThroughOvertime(MinionRole.Hauler));
            foreach (var r in new[] { MinionRole.Intern, MinionRole.Digger, MinionRole.Logger, MinionRole.Miner })
                Assert.IsFalse(MinionJobs.WorksThroughOvertime(r), $"{r} clocks out at the grace");
        }

        [Test]
        public void Specialists_OnlyDoTheirOwnJob_AndCarryNothing()
        {
            var own = new Dictionary<MinionRole, WorkKind>
            {
                [MinionRole.Digger] = WorkKind.Grave, [MinionRole.Logger] = WorkKind.Wood, [MinionRole.Miner] = WorkKind.Metal,
            };
            var stats = new StatSheet();
            stats.SetBase(StatId.MinionCarryCapacity, 3);
            stats.SetBase(StatId.InternCarryCapacity, 2);
            foreach (var (role, job) in own)
            {
                foreach (WorkKind k in System.Enum.GetValues(typeof(WorkKind)))
                    Assert.AreEqual(k == job, MinionJobs.Works(role, k), $"{role} on {k}");
                Assert.IsFalse(MinionJobs.Carries(role), role.ToString());
                Assert.AreEqual(0, MinionJobs.Capacity(role, stats), role.ToString());
            }
        }

        [Test]
        public void Zombies_OnlyCarry()
        {
            Assert.IsFalse(MinionJobs.WorksAnything(MinionRole.Hauler));
            foreach (WorkKind k in System.Enum.GetValues(typeof(WorkKind)))
                Assert.IsFalse(MinionJobs.Works(MinionRole.Hauler, k));
            Assert.IsTrue(MinionJobs.Carries(MinionRole.Hauler));
            var stats = new StatSheet();
            stats.SetBase(StatId.MinionCarryCapacity, 3);
            Assert.AreEqual(3, MinionJobs.Capacity(MinionRole.Hauler, stats));
        }

        [Test]
        public void EveryRole_HasItsOwnCountAndWalkingSpeed()
        {
            var counts = new HashSet<StatId>();
            var walks = new HashSet<StatId>();
            foreach (var r in MinionJobs.All)
            {
                Assert.IsTrue(counts.Add(MinionJobs.CountStat(r)), $"{r} shares a count stat");
                Assert.IsTrue(walks.Add(MinionJobs.MoveStat(r)), $"{r} shares a walking-speed stat");
            }
            Assert.AreEqual(6, MinionJobs.All.Length);
        }

        [Test]
        public void SmelterTakesDeliveries_InOvertimeOnlyWithBankedCoals()
        {
            Assert.IsTrue(DeliveryRules.SmelterTakesDeliveries(true, false, false), "running");
            Assert.IsTrue(DeliveryRules.SmelterTakesDeliveries(true, false, true), "running, Banked Coals");
            Assert.IsFalse(DeliveryRules.SmelterTakesDeliveries(true, true, false), "overtime without Banked Coals");
            Assert.IsTrue(DeliveryRules.SmelterTakesDeliveries(true, true, true), "overtime with Banked Coals");
            Assert.IsFalse(DeliveryRules.SmelterTakesDeliveries(false, false, true), "not accepting");
            Assert.IsFalse(DeliveryRules.SmelterTakesDeliveries(false, true, true), "not accepting");
        }

        // ───────────── routing across the station chain (piece 3, Task 7) ─────────────
        // Views in this order: kiln 0, smelter 1, sawmill 2, nail press 3, bench 4. Room is in station units.
        const int Kiln = 0, Smelter = 1, Sawmill = 2, Press = 3, Bench = 4, Portal = DeliveryRules.Portal;

        /// <summary>Every station open with room to spare; the smelter not short of fuel.</summary>
        static StationView[] Chain(bool open = true) => new[]
        {
            StationView.Of(StationRecipes.Kiln, open, 8),
            StationView.Of(StationRecipes.Smelter, open, 8, 8),
            StationView.Of(StationRecipes.Sawmill, open, 8),
            StationView.Of(StationRecipes.NailPress, open, 4),
            StationView.Of(StationRecipes.Bench, open, 12, 12),
        };

        static int[] Plan(ShiftOrder order, StationView[] stations, params (MaterialKind m, double units)[] load)
        {
            var kinds = new List<MaterialKind>();
            var units = new List<double>();
            foreach (var (m, u) in load) { kinds.Add(m); units.Add(u); }
            return DeliveryRules.Plan(kinds, units, order, stations);
        }

        static readonly (MaterialKind, double) Branch = (MaterialKind.Wood, 2), Stick = (MaterialKind.Wood, 1),
            OreLump = (MaterialKind.Ore, 1), Charcoal = (MaterialKind.Charcoal, 1), Ingot = (MaterialKind.Ingot, 1),
            PlankBundle = (MaterialKind.Planks, 3), NailBundle = (MaterialKind.Nails, 4), Crate = (MaterialKind.Coffin, 0),
            Bones = (MaterialKind.None, 0);

        [Test]
        public void Routing_ShortOrderLine_BeatsTheStation()
        {
            var order = new ShiftOrder(1, 100, new OrderLine(MaterialKind.Planks, 6));
            var stops = Plan(order, Chain(), PlankBundle, PlankBundle, PlankBundle);
            Assert.AreEqual(Portal, stops[0], "the order is short 6 planks: the bundle goes to the portal, not the open bench");
            Assert.AreEqual(Portal, stops[1], "3 still short after the first: the second too");
            Assert.AreEqual(Bench, stops[2], "the line is covered by what this load already sends: the third feeds the bench");

            // What other carriers hold counts first.
            var elsewhere = new double[16];
            elsewhere[(int)MaterialKind.Planks] = 6;
            var withOthers = DeliveryRules.Plan(new List<MaterialKind> { MaterialKind.Planks }, new List<double> { 3 }, order, Chain(), elsewhere);
            Assert.AreEqual(Bench, withOthers[0], "6 planks already on other heads: the line is covered, the bundle feeds the bench");

            // A stand-in fills a line too: charcoal for a short Wood line goes to the portal, not the smelter.
            var wood = new ShiftOrder(1, 100, new OrderLine(MaterialKind.Wood, 4));
            Assert.AreEqual(Portal, Plan(wood, Chain(), Charcoal)[0]);
            Assert.AreEqual(Portal, Plan(wood, Chain(), Branch)[0], "wood for a short Wood line goes to the portal, not the sawmill");
        }

        [Test]
        public void Routing_WoodGoesToTheKilnOnlyWhileTheSmelterIsShortOfFuel()
        {
            var st = Chain();
            st[Smelter].fuelShortForOre = 2; // 2 fuel units short = one charcoal = one Wood unit at the kiln
            var stops = Plan(null, st, Stick, Stick);
            Assert.AreEqual(Kiln, stops[0], "the smelter is short: the wood goes to the kiln");
            Assert.AreEqual(Sawmill, stops[1], "one Wood unit makes the 2 fuel units it lacked: the next goes to the sawmill");

            st = Chain();
            Assert.AreEqual(Sawmill, Plan(null, st, Stick)[0], "no fuel short: never the kiln");

            // Ore routed in the same load raises the need, even listed after the wood.
            st = Chain();
            stops = Plan(null, st, Stick, Stick, OreLump, OreLump);
            Assert.AreEqual(Kiln, stops[0], "two ore need two fuel units: one Wood unit's charcoal");
            Assert.AreEqual(Sawmill, stops[1]);
            Assert.AreEqual(Smelter, stops[2]);
            Assert.AreEqual(Smelter, stops[3]);

            // Charcoal in the load is counted before the wood.
            st = Chain();
            st[Smelter].fuelShortForOre = 2;
            stops = Plan(null, st, Stick, Charcoal);
            Assert.AreEqual(Sawmill, stops[0], "the charcoal carried covers the shortfall: the wood goes to the sawmill");
            Assert.AreEqual(Smelter, stops[1]);

            // A closed smelter: no fuel is wanted, whatever its view says.
            st = Chain();
            st[Smelter].open = false;
            st[Smelter].fuelShortForOre = 6;
            Assert.AreEqual(Sawmill, Plan(null, st, Stick)[0]);
        }

        /// <summary>
        /// Final review I1: a short Charcoal order line is fed through the kiln even with no ore on the smelter's hearth
        /// (it used to take wood only for the smelter's fuel, so the line was never met and haulers carried wood that the
        /// priority ranked first to the sawmill). Charcoal already coming counts first; routing agrees with the priority.
        /// </summary>
        [Test]
        public void Routing_ShortCharcoalLine_FeedsTheKiln_EvenWithNoOre()
        {
            var order = new ShiftOrder(1, 100, new OrderLine(MaterialKind.Charcoal, 2));
            var st = Chain(); // the smelter is not short of fuel: no ore on its hearth
            Assert.AreEqual(0, HaulPriority.Of(LootKind.Goods, MaterialKind.Wood, order, true, 0, st), "the priority picks wood for the Charcoal line");
            var stops = Plan(order, st, Stick, Stick, Stick);
            Assert.AreEqual(Kiln, stops[0], "the line is short 2 charcoal: the wood goes to the kiln");
            Assert.AreEqual(Kiln, stops[1], "one Wood unit makes one charcoal: the second goes there too");
            Assert.AreEqual(Sawmill, stops[2], "the kiln will make the 2 the line lacks: the third goes to the sawmill");

            // Charcoal still to come from the kiln (or lying by it) counts first.
            st = Chain();
            st[Kiln].madeToCome = 2;
            Assert.AreEqual(Sawmill, Plan(order, st, Stick)[0], "2 charcoal coming covers the line");
            st = Chain();
            st[Kiln].madeToCome = 1;
            stops = Plan(order, st, Stick, Stick);
            Assert.AreEqual(Kiln, stops[0], "1 coming, 1 still short");
            Assert.AreEqual(Sawmill, stops[1]);

            // Charcoal on other heads and in this load (sent to the portal for the line) counts too.
            var elsewhere = new double[16];
            elsewhere[(int)MaterialKind.Charcoal] = 2;
            var withOthers = DeliveryRules.Plan(new List<MaterialKind> { MaterialKind.Wood }, new List<double> { 1 }, order, Chain(), elsewhere);
            Assert.AreEqual(Sawmill, withOthers[0], "2 charcoal on other heads cover the line");
            stops = Plan(order, Chain(), Stick, Charcoal, Charcoal);
            Assert.AreEqual(Sawmill, stops[0], "the load's own 2 charcoal go to the portal and cover the line, even listed after the wood");
            Assert.AreEqual(Portal, stops[1]);
            Assert.AreEqual(Portal, stops[2]);

            // A closed kiln: the wood goes on to the sawmill as before.
            st = Chain();
            st[Kiln].open = false;
            Assert.AreEqual(Sawmill, Plan(order, st, Stick)[0]);

            // The line first, then the smelter's fuel: 1 charcoal short on the line and 2 fuel units (one charcoal) for ore.
            order = new ShiftOrder(1, 100, new OrderLine(MaterialKind.Charcoal, 1));
            st = Chain();
            st[Smelter].fuelShortForOre = 2;
            stops = Plan(order, st, Stick, Stick, Stick);
            Assert.AreEqual(Kiln, stops[0], "for the line");
            Assert.AreEqual(Kiln, stops[1], "for the smelter's fuel");
            Assert.AreEqual(Sawmill, stops[2], "both covered");
        }

        /// <summary>
        /// Final review I1 / Minor 2: charcoal lying free (by the kiln, not on a station's intake) counts toward the smelter's
        /// fuel, so the next wood goes to the sawmill; charcoal the order's short line will take is not fuel.
        /// </summary>
        [Test]
        public void Routing_LooseCharcoal_CountsTowardTheSmelterFuel()
        {
            // 2 ore on the hearth, no fuel: 2 fuel units short, one charcoal (2 units each).
            Assert.AreEqual(2, DeliveryRules.FuelShortForOre(2, 0, 2, 0, 0), 1e-9, "nothing coming");
            double withLoose = DeliveryRules.FuelShortForOre(2, 0, 2, 1, 0);
            Assert.AreEqual(0, withLoose, 1e-9, "one loose charcoal covers the 2 ore");
            Assert.AreEqual(-2, DeliveryRules.FuelShortForOre(2, 0, 2, 2, 0), 1e-9, "spare charcoal makes it negative");
            Assert.AreEqual(2, DeliveryRules.FuelShortForOre(2, 0, 2, 1, 1), 1e-9, "the one charcoal goes to a short Charcoal line, not the smelter");
            Assert.AreEqual(0, DeliveryRules.FuelShortForOre(2, 0, 2, 2, 1), 1e-9, "one for the line, one for the fuel");

            var st = Chain();
            st[Smelter].fuelShortForOre = DeliveryRules.FuelShortForOre(2, 0, 2, 0, 0);
            Assert.AreEqual(Kiln, Plan(null, st, Stick)[0], "no charcoal anywhere: the wood goes to the kiln");
            st = Chain();
            st[Smelter].fuelShortForOre = withLoose;
            Assert.AreEqual(Sawmill, Plan(null, st, Stick)[0], "the loose charcoal covers it: the wood goes to the sawmill");
        }

        [Test]
        public void Routing_SpareWoodGoesToTheSawmill_ThenThePortal()
        {
            var st = Chain();
            st[Sawmill].room[0] = 3;
            var stops = Plan(null, st, Branch, Branch, Stick);
            Assert.AreEqual(Sawmill, stops[0]);
            Assert.AreEqual(Portal, stops[1], "1 unit of room left: a 2-unit branch would be refused, so it goes to the portal");
            Assert.AreEqual(Sawmill, stops[2], "a 1-unit stick still fits");

            st = Chain();
            st[Sawmill].open = false;
            Assert.AreEqual(Portal, Plan(null, st, Branch)[0], "no sawmill: the portal");
            st = Chain();
            st[Smelter].fuelShortForOre = 4;
            st[Kiln].room[0] = 0;
            Assert.AreEqual(Sawmill, Plan(null, st, Stick)[0], "a full kiln: the sawmill even while fuel is short");
        }

        [Test]
        public void Routing_ChargesAreCountedPerItem_InAMixedLoad()
        {
            var st = Chain();
            st[Smelter].room[0] = 1; // ore
            st[Smelter].room[1] = 3; // fuel units: one charcoal (2) fits, a second does not
            st[Press].room[0] = 1;
            st[Bench].room[0] = 3;
            st[Bench].room[1] = 4;
            var stops = Plan(null, st, Charcoal, OreLump, OreLump, Charcoal, Ingot, Ingot, PlankBundle, NailBundle, PlankBundle, Crate, Bones);
            Assert.AreEqual(Smelter, stops[0], "charcoal: 2 fuel units of 3");
            Assert.AreEqual(Smelter, stops[1], "the one ore of room");
            Assert.AreEqual(Portal, stops[2], "no ore room left");
            Assert.AreEqual(Portal, stops[3], "1 fuel unit left: the second charcoal would be refused");
            Assert.AreEqual(Press, stops[4]);
            Assert.AreEqual(Portal, stops[5], "the press's one ingot of room is taken");
            Assert.AreEqual(Bench, stops[6], "3 planks of room");
            Assert.AreEqual(Bench, stops[7], "4 nails of room");
            Assert.AreEqual(Portal, stops[8], "the planks' room is used up");
            Assert.AreEqual(Portal, stops[9], "crates go to the portal");
            Assert.AreEqual(Portal, stops[10], "remains go to the portal");
            foreach (var s in Plan(null, Chain(), Ingot, Ingot)) Assert.AreNotEqual(Smelter, s, "ingots never go to the smelter");
        }

        [Test]
        public void Routing_ClosedStationOrNoFeederNode_GoesToThePortal()
        {
            // Closed: unbuilt, not taking deliveries (overtime without the keep node) or its feeder node not owned.
            foreach (var s in Plan(null, Chain(open: false), OreLump, Charcoal, Branch, Ingot, PlankBundle, NailBundle))
                Assert.AreEqual(Portal, s);
            foreach (var s in Plan(null, new StationView[0], OreLump, Charcoal, Branch, Ingot, PlankBundle, NailBundle))
                Assert.AreEqual(Portal, s, "no stations at all");

            // Stoker without Workshop Supply: the kiln and smelter are open, the sawmill, press and bench are not.
            var st = Chain();
            st[Sawmill].open = st[Press].open = st[Bench].open = false;
            st[Smelter].fuelShortForOre = 2;
            var stops = Plan(null, st, OreLump, Stick, Stick, Ingot, PlankBundle);
            Assert.AreEqual(Smelter, stops[0]);
            Assert.AreEqual(Kiln, stops[1]);
            Assert.AreEqual(Kiln, stops[2], "3 fuel units short with the ore: the second stick goes to the kiln too");
            Assert.AreEqual(Portal, stops[3]);
            Assert.AreEqual(Portal, stops[4]);
        }

        [Test]
        public void Priority_WoodFeedsAShortCoffinLine_ThroughSawmillAndBench()
        {
            var coffins = new ShiftOrder(1, 100, new OrderLine(MaterialKind.Coffin, 3));
            var st = Chain(open: false);
            st[Sawmill].open = st[Bench].open = true;
            Assert.AreEqual(0, HaulPriority.Of(LootKind.Goods, MaterialKind.Wood, coffins, true, 0, st), "wood -> sawmill -> planks -> bench -> coffins");
            Assert.AreEqual(0, HaulPriority.Of(LootKind.Goods, MaterialKind.Planks, coffins, true, 0, st));
            Assert.AreEqual(HaulPriority.Leave, HaulPriority.Of(LootKind.Goods, MaterialKind.Ore, coffins, true, 0, st), "the smelter and press are closed");

            st[Bench].open = false;
            Assert.AreEqual(HaulPriority.Leave, HaulPriority.Of(LootKind.Goods, MaterialKind.Wood, coffins, true, 0, st), "the chain stops at a closed bench");

            // The long way: wood -> kiln -> charcoal -> smelter -> ingot -> press -> nails -> bench.
            st = Chain();
            st[Sawmill].open = false;
            Assert.AreEqual(0, HaulPriority.Of(LootKind.Goods, MaterialKind.Wood, coffins, true, 0, st));
            Assert.AreEqual(0, HaulPriority.Of(LootKind.Goods, MaterialKind.Ore, coffins, true, 0, st));
            Assert.AreEqual(0, HaulPriority.Of(LootKind.Goods, MaterialKind.Ingot, coffins, true, 0, st));

            // A met line feeds nothing.
            coffins.Deliver(MaterialKind.Coffin, 3);
            Assert.AreEqual(2, HaulPriority.Of(LootKind.Goods, MaterialKind.Wood, coffins, false, 0, Chain()));
        }

        [Test]
        public void Priority_NoOrder_AsBefore()
        {
            var st = Chain();
            Assert.AreEqual(1, HaulPriority.Of(LootKind.Remains, MaterialKind.None, null, true, 0, st));
            Assert.AreEqual(1, HaulPriority.Of(LootKind.Goods, MaterialKind.Coffin, null, true, 0, st));
            foreach (var m in new[] { MaterialKind.Wood, MaterialKind.Ore, MaterialKind.Charcoal, MaterialKind.Ingot, MaterialKind.Planks, MaterialKind.Nails })
            {
                Assert.AreEqual(2, HaulPriority.Of(LootKind.Goods, m, null, true, 0, st), $"{m} with every station open");
                Assert.AreEqual(2, HaulPriority.Of(LootKind.Goods, m, null, true, 0), $"{m} with none");
            }
        }
    }
}
