using System.Collections.Generic;
using GraveyardShift.Core.Powers;
using GraveyardShift.Core.Stats;
using GraveyardShift.Gameplay.Minions;
using NUnit.Framework;

namespace GraveyardShift.Tests
{
    /// <summary>The minion types Raise Dead raises (piece 2, Task 6): which are owned, in what order Q cycles them.</summary>
    public class MinionTypesTests
    {
        [Test]
        public void OwnedInOrder_CycleWraps_HaulerFirst()
        {
            var s = new StatSheet();
            var owned = new List<MinionRole>();

            // Nothing bought: nothing owned, and the cycle stays on the Hauler.
            MinionTypes.Owned(s, owned);
            CollectionAssert.IsEmpty(owned);
            Assert.AreEqual(MinionRole.Hauler, MinionTypes.Next(s, MinionRole.Hauler));
            Assert.AreEqual(MinionRole.Hauler, MinionTypes.Valid(s, MinionRole.Miner), "an unowned pick falls back to the Hauler");

            // Raise Dead alone: the Hauler only; Q keeps it.
            s.SetBase(StatId.RaiseDead, 1);
            MinionTypes.Owned(s, owned);
            CollectionAssert.AreEqual(new[] { MinionRole.Hauler }, owned);
            Assert.AreEqual(MinionRole.Hauler, MinionTypes.Next(s, MinionRole.Hauler));

            // Every type, bought out of order: listed in the cycle order, the Hauler first.
            s.SetBase(StatId.RaiseInterns, 1);
            s.SetBase(StatId.RaiseMiners, 1);
            s.SetBase(StatId.RaiseDiggers, 1);
            s.SetBase(StatId.RaiseCarpenters, 1);
            s.SetBase(StatId.RaiseLoggers, 1);
            MinionTypes.Owned(s, owned);
            CollectionAssert.AreEqual(new[]
            {
                MinionRole.Hauler, MinionRole.Digger, MinionRole.Logger, MinionRole.Miner, MinionRole.Carpenter, MinionRole.Intern,
            }, owned);

            // The cycle visits each once and wraps back to the Hauler.
            var seen = new List<MinionRole>();
            var t = MinionRole.Hauler;
            for (int i = 0; i < 6; i++) { t = MinionTypes.Next(s, t); seen.Add(t); }
            CollectionAssert.AreEqual(new[]
            {
                MinionRole.Digger, MinionRole.Logger, MinionRole.Miner, MinionRole.Carpenter, MinionRole.Intern, MinionRole.Hauler,
            }, seen);

            // Only some owned: the cycle skips the rest.
            var some = new StatSheet();
            some.SetBase(StatId.RaiseDead, 1);
            some.SetBase(StatId.RaiseMiners, 1);
            Assert.AreEqual(MinionRole.Miner, MinionTypes.Next(some, MinionRole.Hauler));
            Assert.AreEqual(MinionRole.Hauler, MinionTypes.Next(some, MinionRole.Miner));
            Assert.AreEqual(MinionRole.Miner, MinionTypes.Next(some, MinionRole.Digger), "from an unowned type: the next owned one after it");
            Assert.AreEqual(MinionRole.Miner, MinionTypes.Valid(some, MinionRole.Miner));
            Assert.AreEqual(MinionRole.Hauler, MinionTypes.Valid(some, MinionRole.Intern));
        }

        [Test]
        public void EveryTypeHasAFlagAndANameKey()
        {
            var flags = new HashSet<StatId>();
            var keys = new HashSet<string>();
            foreach (var r in MinionTypes.Order)
            {
                Assert.IsTrue(flags.Add(MinionTypes.FlagOf(r)), "one flag per type: " + r);
                Assert.IsTrue(keys.Add(MinionTypes.NameKey(r)), "one name per type: " + r);
            }
            Assert.AreEqual(System.Enum.GetValues(typeof(MinionRole)).Length, MinionTypes.Order.Length, "every minion role can be raised");
        }
    }
}
