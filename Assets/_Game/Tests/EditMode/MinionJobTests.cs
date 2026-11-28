using System.Collections.Generic;
using GraveyardShift.Core.Stats;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Coffins;
using GraveyardShift.Gameplay.Minions;
using GraveyardShift.Gameplay.Smelting;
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
            // Everything but the coffin bench (Coffin Contract: only carpenters craft).
            foreach (WorkKind k in System.Enum.GetValues(typeof(WorkKind)))
                if (k != WorkKind.Craft) Assert.IsTrue(MinionJobs.Works(MinionRole.Intern, k), k.ToString());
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
        public void Intern_DoesNotCraft()
        {
            Assert.IsFalse(MinionJobs.Works(MinionRole.Intern, WorkKind.Craft), "the intern doesn't craft");
            foreach (var r in MinionJobs.All)
                if (r != MinionRole.Carpenter) Assert.IsFalse(MinionJobs.Works(r, WorkKind.Craft), $"{r} doesn't craft");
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

        // Delivery rules (the Stoker upgrade).
        static DeliveryStop Stop(SmeltRole role, int charges, bool stoker, bool open, ref int oreRoom, ref int fuelBudget)
            => DeliveryRules.For(role, charges, stoker, open, ref oreRoom, ref fuelBudget);

        [Test]
        public void WithoutStokerEverythingGoesToPortal()
        {
            int room = 8, fuel = 8;
            Assert.AreEqual(DeliveryStop.Portal, Stop(SmeltRole.Ore, 0, false, true, ref room, ref fuel));
            Assert.AreEqual(DeliveryStop.Portal, Stop(SmeltRole.Fuel, 2, false, true, ref room, ref fuel));
            Assert.AreEqual(DeliveryStop.Portal, Stop(SmeltRole.None, 0, false, true, ref room, ref fuel));
            Assert.AreEqual(8, room);
            Assert.AreEqual(8, fuel);
        }

        [Test]
        public void StokerSendsOreWhileThereIsRoom()
        {
            int room = 1, fuel = 0;
            Assert.AreEqual(DeliveryStop.Smelter, Stop(SmeltRole.Ore, 0, true, true, ref room, ref fuel));
            Assert.AreEqual(0, room);
            Assert.AreEqual(DeliveryStop.Portal, Stop(SmeltRole.Ore, 0, true, true, ref room, ref fuel));
        }

        [Test]
        public void StokerSendsFuelOnlyWhenShort()
        {
            int room = 0, fuel = 0;
            Assert.AreEqual(DeliveryStop.Portal, Stop(SmeltRole.Fuel, 2, true, true, ref room, ref fuel));
            fuel = 2;
            Assert.AreEqual(DeliveryStop.Smelter, Stop(SmeltRole.Fuel, 2, true, true, ref room, ref fuel));
            Assert.AreEqual(0, fuel);
        }

        /// <summary>
        /// Overtime (owner's playtest, 2026-11-27): the hearth still accepts, but carriers take ore and fuel there only
        /// with Banked Coals (else it would be lost at dawn); while Running Banked Coals makes no difference.
        /// </summary>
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

        [Test]
        public void ClosedSmelterSendsEverythingToPortal()
        {
            int room = 8, fuel = 8;
            Assert.AreEqual(DeliveryStop.Portal, Stop(SmeltRole.Ore, 0, true, false, ref room, ref fuel));
            Assert.AreEqual(DeliveryStop.Portal, Stop(SmeltRole.Fuel, 2, true, false, ref room, ref fuel));
            Assert.AreEqual(8, room);
            Assert.AreEqual(8, fuel);
        }

        [Test]
        public void MixedLoadSplits()
        {
            int room = 1, fuel = 2;
            Assert.AreEqual(DeliveryStop.Smelter, Stop(SmeltRole.Ore, 0, true, true, ref room, ref fuel));
            Assert.AreEqual(DeliveryStop.Portal, Stop(SmeltRole.None, 0, true, true, ref room, ref fuel));
            Assert.AreEqual(DeliveryStop.Smelter, Stop(SmeltRole.Fuel, 2, true, true, ref room, ref fuel));
        }

        [Test]
        public void OreRaisesTheFuelBudgetSoItsBranchFollows()
        {
            int room = 8, fuel = 0;
            Assert.AreEqual(DeliveryStop.Smelter, Stop(SmeltRole.Ore, 0, true, true, ref room, ref fuel));
            Assert.AreEqual(DeliveryStop.Smelter, Stop(SmeltRole.Fuel, 2, true, true, ref room, ref fuel));
        }

        [Test]
        public void PlanSendsABranchListedBeforeItsOre()
        {
            var load = new List<(SmeltRole, int)> { (SmeltRole.Fuel, 2), (SmeltRole.None, 0), (SmeltRole.Ore, 0) };
            var stops = DeliveryRules.Plan(load, true, true, 8, 0);
            Assert.AreEqual(DeliveryStop.Smelter, stops[0]);
            Assert.AreEqual(DeliveryStop.Portal, stops[1]);
            Assert.AreEqual(DeliveryStop.Smelter, stops[2]);
        }

        [Test]
        public void PlanSendsEverythingToPortalWithoutStokerOrWhenClosed()
        {
            var load = new List<(SmeltRole, int)> { (SmeltRole.Ore, 0), (SmeltRole.Fuel, 2) };
            foreach (var s in DeliveryRules.Plan(load, false, true, 8, 8)) Assert.AreEqual(DeliveryStop.Portal, s);
            foreach (var s in DeliveryRules.Plan(load, true, false, 8, 8)) Assert.AreEqual(DeliveryStop.Portal, s);
        }

        [Test]
        public void FuelBudgetIsNotClamped()
        {
            // One charge short, a two-charge branch: it goes, and the budget is one charge over (negative).
            int room = 0, fuel = 1;
            Assert.AreEqual(DeliveryStop.Smelter, Stop(SmeltRole.Fuel, 2, true, true, ref room, ref fuel));
            Assert.AreEqual(-1, fuel);
        }

        [Test]
        public void SpareFuelOnTheHearthSendsTheBranchToThePortal()
        {
            // The hearth holds fuel 5 and no ore (budget ore - fuel = -5). A load of one ore and a branch: the ore
            // goes to the smelter (budget -4), the branch isn't needed and goes on to the portal.
            var hearth = new GraveyardShift.Core.Smelting.SmelterCore { Accepting = true };
            Assert.IsTrue(hearth.TryAddFuel(5));
            Assert.AreEqual(-5, hearth.FuelBudget, "the budget the brain plans against is not clamped");
            var load = new List<(SmeltRole, int)> { (SmeltRole.Ore, 0), (SmeltRole.Fuel, 2) };
            var stops = DeliveryRules.Plan(load, true, true, hearth.OreRoom, hearth.FuelBudget);
            Assert.AreEqual(DeliveryStop.Smelter, stops[0], "the ore goes to the smelter");
            Assert.AreEqual(DeliveryStop.Portal, stops[1], "spare fuel on the hearth: the branch goes to the portal");
        }

        // Bench Supply (Coffin Contract, Task 5): wood and ingots go to the coffin bench after the smelter's share.
        static List<(SmeltRole, int)> Smelt(params (SmeltRole, int)[] items) => new List<(SmeltRole, int)>(items);
        static List<(BenchRole, int)> Bench(params (BenchRole, int)[] items) => new List<(BenchRole, int)>(items);
        static readonly (SmeltRole, int) Fuel2 = (SmeltRole.Fuel, 2), Fuel1 = (SmeltRole.Fuel, 1), Nothing = (SmeltRole.None, 0), Ore = (SmeltRole.Ore, 0);
        static readonly (BenchRole, int) Wood2 = (BenchRole.Wood, 2), Wood1 = (BenchRole.Wood, 1), Ingot = (BenchRole.Ingot, 0), NoBench = (BenchRole.None, 0);

        [Test]
        public void Routing_WoodFeedsTheSmelterFirst_ThenTheBench()
        {
            // The hearth wants one branch (budget 2), the table has room for two charges: the first branch fuels the
            // smelter, the second goes to the bench, the third has nowhere to go but the portal.
            var stops = DeliveryRules.Plan(Smelt(Fuel2, Fuel2, Fuel2), Bench(Wood2, Wood2, Wood2), true, true, 0, 2, true, 2, 0);
            Assert.AreEqual(DeliveryStop.Smelter, stops[0]);
            Assert.AreEqual(DeliveryStop.Bench, stops[1]);
            Assert.AreEqual(DeliveryStop.Portal, stops[2]);
        }

        [Test]
        public void Routing_WoodWithoutStoker_GoesStraightToTheBench()
        {
            var stops = DeliveryRules.Plan(Smelt(Fuel2), Bench(Wood2), false, true, 0, 8, true, 8, 0);
            Assert.AreEqual(DeliveryStop.Bench, stops[0]);
            stops = DeliveryRules.Plan(Smelt(Fuel2), Bench(Wood2), true, false, 0, 8, true, 8, 0);
            Assert.AreEqual(DeliveryStop.Bench, stops[0], "a closed smelter: the bench takes it");
        }

        [Test]
        public void Routing_WoodThatDoesNotFitWhole_GoesToThePortal()
        {
            // One charge of room and a two-charge branch: all or nothing, so the branch goes on to the portal and a
            // one-charge cross behind it still fits.
            var stops = DeliveryRules.Plan(Smelt(Fuel2, Fuel1), Bench(Wood2, Wood1), false, false, 0, 0, true, 1, 0);
            Assert.AreEqual(DeliveryStop.Portal, stops[0]);
            Assert.AreEqual(DeliveryStop.Bench, stops[1]);
        }

        [Test]
        public void Routing_IngotsToTheBench_WhileRoom_ElsePortal()
        {
            var stops = DeliveryRules.Plan(Smelt(Nothing, Nothing, Nothing), Bench(Ingot, Ingot, Ingot), true, true, 8, 8, true, 0, 2);
            Assert.AreEqual(DeliveryStop.Bench, stops[0]);
            Assert.AreEqual(DeliveryStop.Bench, stops[1]);
            Assert.AreEqual(DeliveryStop.Portal, stops[2], "the table's ingot room ran out");
            foreach (var s in stops) Assert.AreNotEqual(DeliveryStop.Smelter, s, "ingots never go to the smelter");
        }

        [Test]
        public void Routing_NoBenchSupply_NothingToTheBench()
        {
            // Rooms are wide open but the stat is off: the Stoker's plan is exactly as it was.
            var smelt = Smelt(Ore, Fuel2, Nothing);
            var withBench = DeliveryRules.Plan(smelt, Bench(NoBench, Wood2, Ingot), true, true, 8, 0, false, 8, 8);
            var without = DeliveryRules.Plan(smelt, true, true, 8, 0);
            CollectionAssert.AreEqual(without, withBench);
            foreach (var s in withBench) Assert.AreNotEqual(DeliveryStop.Bench, s);
        }

        [Test]
        public void Routing_Overtime_AllToPortal()
        {
            // Overtime: the smelter is closed and the bench has no room (it takes nothing): everything to the portal.
            var stops = DeliveryRules.Plan(Smelt(Ore, Fuel2, Nothing), Bench(NoBench, Wood2, Ingot), true, false, 0, 0, true, 0, 0);
            foreach (var s in stops) Assert.AreEqual(DeliveryStop.Portal, s);
        }

        [Test]
        public void Routing_MixedLoad_CountsItself()
        {
            // An ore (smelter, raising its budget to 1), a branch (the smelter), a branch (the bench, 3 -> 1 room),
            // a third branch (1 charge of room is not enough), two ingots (one room), a bone.
            var smelt = Smelt(Fuel2, Ore, Fuel2, Fuel2, Nothing, Nothing, Nothing);
            var bench = Bench(Wood2, NoBench, Wood2, Wood2, Ingot, Ingot, NoBench);
            var stops = DeliveryRules.Plan(smelt, bench, true, true, 1, 0, true, 3, 1);
            Assert.AreEqual(DeliveryStop.Smelter, stops[0], "the branch follows its ore");
            Assert.AreEqual(DeliveryStop.Smelter, stops[1]);
            Assert.AreEqual(DeliveryStop.Bench, stops[2]);
            Assert.AreEqual(DeliveryStop.Portal, stops[3], "one charge left on the table");
            Assert.AreEqual(DeliveryStop.Bench, stops[4]);
            Assert.AreEqual(DeliveryStop.Portal, stops[5], "one ingot of room");
            Assert.AreEqual(DeliveryStop.Portal, stops[6]);
        }
    }
}
