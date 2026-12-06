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
            s.SetBase(StatId.RaiseSmiths, 1);
            s.SetBase(StatId.RaiseSawyers, 1);
            s.SetBase(StatId.RaiseLoggers, 1);
            MinionTypes.Owned(s, owned);
            CollectionAssert.AreEqual(new[]
            {
                MinionRole.Hauler, MinionRole.Digger, MinionRole.Logger, MinionRole.Miner, MinionRole.Carpenter,
                MinionRole.Sawyer, MinionRole.Smith, MinionRole.Intern,
            }, owned);

            // The cycle visits each once and wraps back to the Hauler.
            var seen = new List<MinionRole>();
            var t = MinionRole.Hauler;
            for (int i = 0; i < 8; i++) { t = MinionTypes.Next(s, t); seen.Add(t); }
            CollectionAssert.AreEqual(new[]
            {
                MinionRole.Digger, MinionRole.Logger, MinionRole.Miner, MinionRole.Carpenter, MinionRole.Sawyer, MinionRole.Smith,
                MinionRole.Intern, MinionRole.Hauler,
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

        /// <summary>The Sawyer and the Smith join the cycle between the Carpenter and the Intern, each only once its own flag is owned.</summary>
        [Test]
        public void Types_CycleIncludesSawyerAndSmithOnceOwned()
        {
            var s = new StatSheet();
            s.SetBase(StatId.RaiseDead, 1);
            s.SetBase(StatId.RaiseCarpenters, 1);
            s.SetBase(StatId.RaiseInterns, 1);
            var owned = new List<MinionRole>();

            // Neither owned: the cycle skips them.
            MinionTypes.Owned(s, owned);
            CollectionAssert.AreEqual(new[] { MinionRole.Hauler, MinionRole.Carpenter, MinionRole.Intern }, owned);
            Assert.AreEqual(MinionRole.Intern, MinionTypes.Next(s, MinionRole.Carpenter));
            Assert.AreEqual(MinionRole.Hauler, MinionTypes.Valid(s, MinionRole.Sawyer), "an unowned pick falls back to the Hauler");

            // The Sawyer alone, then the Smith too.
            s.SetBase(StatId.RaiseSawyers, 1);
            Assert.AreEqual(MinionRole.Sawyer, MinionTypes.Next(s, MinionRole.Carpenter));
            Assert.AreEqual(MinionRole.Intern, MinionTypes.Next(s, MinionRole.Sawyer));
            Assert.AreEqual(MinionRole.Sawyer, MinionTypes.Valid(s, MinionRole.Sawyer));
            s.SetBase(StatId.RaiseSmiths, 1);
            Assert.AreEqual(MinionRole.Smith, MinionTypes.Next(s, MinionRole.Sawyer));
            Assert.AreEqual(MinionRole.Intern, MinionTypes.Next(s, MinionRole.Smith));
            MinionTypes.Owned(s, owned);
            CollectionAssert.AreEqual(new[]
            {
                MinionRole.Hauler, MinionRole.Carpenter, MinionRole.Sawyer, MinionRole.Smith, MinionRole.Intern,
            }, owned);
            Assert.AreEqual(StatId.RaiseSawyers, MinionTypes.FlagOf(MinionRole.Sawyer));
            Assert.AreEqual(StatId.RaiseSmiths, MinionTypes.FlagOf(MinionRole.Smith));
            Assert.AreEqual("minion.type.sawyer", MinionTypes.NameKey(MinionRole.Sawyer));
            Assert.AreEqual("minion.type.smith", MinionTypes.NameKey(MinionRole.Smith));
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
