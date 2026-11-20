using System.Collections.Generic;
using GraveyardShift.Core.Stats;
using GraveyardShift.Gameplay;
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
            foreach (WorkKind k in System.Enum.GetValues(typeof(WorkKind)))
                Assert.IsTrue(MinionJobs.Works(MinionRole.Intern, k), k.ToString());
            Assert.IsTrue(MinionJobs.Carries(MinionRole.Intern));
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
            Assert.AreEqual(5, MinionJobs.All.Length);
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
    }
}
