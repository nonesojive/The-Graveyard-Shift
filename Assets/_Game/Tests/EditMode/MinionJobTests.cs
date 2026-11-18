using System.Collections.Generic;
using GraveyardShift.Core.Stats;
using GraveyardShift.Gameplay;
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
    }
}
