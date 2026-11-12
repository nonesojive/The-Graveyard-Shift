using System;
using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Rng;
using GraveyardShift.Core.Stats;
using NUnit.Framework;

namespace GraveyardShift.Tests
{
    public class StatSheetTests
    {
        [Test]
        public void Get_CombinesAddPercentAndMultiply()
        {
            var s = new StatSheet();
            s.SetBase(StatId.DigSpeed, 1f);
            var src = new object();
            s.AddModifier(new StatModifier(StatId.DigSpeed, StatOp.Add, 1f, src));        // 2
            s.AddModifier(new StatModifier(StatId.DigSpeed, StatOp.PercentAdd, 0.5f, src)); // ×1.5 = 3
            s.AddModifier(new StatModifier(StatId.DigSpeed, StatOp.Multiply, 2f, src));     // ×2 = 6
            Assert.AreEqual(6f, s.Get(StatId.DigSpeed), 1e-5f);
        }

        [Test]
        public void RemoveModifiersFromSource_RestoresBaseAndInvalidatesCache()
        {
            var s = new StatSheet();
            s.SetBase(StatId.CarryCapacity, 3f);
            var src = new object();
            s.AddModifier(new StatModifier(StatId.CarryCapacity, StatOp.Add, 2f, src));
            Assert.AreEqual(5, s.GetInt(StatId.CarryCapacity));
            Assert.AreEqual(1, s.RemoveModifiersFromSource(src));
            Assert.AreEqual(3, s.GetInt(StatId.CarryCapacity));
        }

        [Test]
        public void Changed_FiresForAffectedStat()
        {
            var s = new StatSheet();
            StatId? last = null;
            s.Changed += id => last = id;
            s.AddModifier(new StatModifier(StatId.PlotCount, StatOp.Add, 4f, this));
            Assert.AreEqual(StatId.PlotCount, last);
        }

        [Test]
        public void GetInt_ToleratesFloatError()
        {
            var s = new StatSheet();
            s.SetBase(StatId.PlotCount, 0.1f);
            for (int i = 0; i < 9; i++) s.AddModifier(new StatModifier(StatId.PlotCount, StatOp.Add, 0.1f, this));
            Assert.AreEqual(1, s.GetInt(StatId.PlotCount));
        }
    }

    public class NumberFormatTests
    {
        [TestCase(0, "0")]
        [TestCase(999.9, "999")]
        [TestCase(1000, "1K")]
        [TestCase(1250, "1.2K")]
        [TestCase(12345, "12.3K")]
        [TestCase(123456, "123K")]
        [TestCase(999999, "999K")]
        [TestCase(1_000_000, "1M")]
        [TestCase(3_400_000_000, "3.4B")]
        [TestCase(-1500, "-1.5K")]
        public void Short_FormatsIncrementalStyle(double value, string expected)
        {
            Assert.AreEqual(expected, NumberFormat.Short(value));
        }

        [Test]
        public void Clock_FormatsMinutesSeconds()
        {
            Assert.AreEqual("1:00", NumberFormat.Clock(60f));
            Assert.AreEqual("0:05", NumberFormat.Clock(4.2f));
            Assert.AreEqual("0:00", NumberFormat.Clock(-3f));
        }
    }

    public class RngTests
    {
        [Test]
        public void SameSeed_SameSequence()
        {
            var a = new RunRng(42).Loot;
            var b = new RunRng(42).Loot;
            for (int i = 0; i < 100; i++) Assert.AreEqual(a.NextULong(), b.NextULong());
        }

        [Test]
        public void NamedStreams_AreIndependent()
        {
            var r = new RunRng(42);
            Assert.AreNotEqual(r.Map.NextULong(), r.Loot.NextULong());
        }

        [Test]
        public void ForNight_IsStableAndDistinct()
        {
            var run = new RunRng(7);
            Assert.AreEqual(run.ForNight(3).Seed, new RunRng(7).ForNight(3).Seed);
            Assert.AreNotEqual(run.ForNight(3).Seed, run.ForNight(4).Seed);
        }

        [Test]
        public void Range_StaysInBounds()
        {
            var rng = new RngStream(1);
            for (int i = 0; i < 10_000; i++)
            {
                int v = rng.Range(2, 5);
                Assert.That(v, Is.InRange(2, 4));
                double d = rng.NextDouble();
                Assert.That(d, Is.GreaterThanOrEqualTo(0.0).And.LessThan(1.0));
            }
        }

        [Test]
        public void WeightedPicker_RespectsZeroWeightsAndRoughProportions()
        {
            var rng = new RngStream(99);
            var weights = new[] { 0f, 1f, 3f };
            var counts = new int[3];
            for (int i = 0; i < 20_000; i++) counts[WeightedPicker.PickIndex(weights, w => w, rng)]++;
            Assert.AreEqual(0, counts[0]);
            Assert.AreEqual(3.0, counts[2] / (double)counts[1], 0.2);
            Assert.AreEqual(-1, WeightedPicker.PickIndex(new[] { 0f, 0f }, w => w, rng));
        }

        [Test]
        public void PityRoll_GrowsOnMissResetsOnHit()
        {
            var pity = new PityRoll(0f, 0.25f, 1f);
            var rng = new RngStream(5);
            Assert.IsFalse(pity.Roll(rng)); // 0%
            Assert.AreEqual(0.25f, pity.CurrentChance, 1e-6f);
            int guard = 0;
            while (!pity.Roll(rng) && guard++ < 10) { }
            Assert.Less(guard, 10, "must hit by the time chance reaches 100%");
            Assert.AreEqual(0f, pity.CurrentChance);
        }
    }

    public class NightClockTests
    {
        [Test]
        public void FullCycle_TransitionsInOrder()
        {
            var c = new NightClock();
            c.EnterDay();
            Assert.AreEqual(NightPhase.Day, c.Phase);
            Assert.IsFalse(c.IsNight);
            c.BeginNight(10f);
            Assert.AreEqual(NightPhase.Generate, c.Phase);
            Assert.AreEqual(1, c.NightIndex);
            c.StartRunning();
            c.Tick(4f);
            Assert.AreEqual(NightPhase.Running, c.Phase);
            Assert.AreEqual(6f, c.Remaining, 1e-5f);
            c.Tick(7f);
            Assert.AreEqual(NightPhase.Overtime, c.Phase);
            Assert.IsTrue(c.IsNight);
            Assert.AreEqual(0f, c.Remaining);
            c.Tick(5f); // overtime has no timer
            Assert.AreEqual(NightPhase.Overtime, c.Phase);
            c.EndNight();
            Assert.AreEqual(NightPhase.Report, c.Phase);
            c.EnterDay();
            c.BeginNight(10f);
            Assert.AreEqual(2, c.NightIndex);
        }

        [Test]
        public void EndNight_AllowedBeforeTheTimerRunsOut()
        {
            var c = new NightClock();
            c.EnterDay();
            c.BeginNight(10f);
            c.StartRunning();
            c.Tick(3f);
            c.EndNight();
            Assert.AreEqual(NightPhase.Report, c.Phase);
        }

        [Test]
        public void IllegalTransition_Throws()
        {
            var c = new NightClock();
            Assert.Throws<InvalidOperationException>(() => c.StartRunning());
            Assert.Throws<InvalidOperationException>(() => c.BeginNight(5f)); // must be day first
            c.EnterDay();
            Assert.Throws<InvalidOperationException>(() => c.EndNight());
            c.BeginNight(5f);
            Assert.Throws<InvalidOperationException>(() => c.EndNight()); // still generating
            Assert.Throws<InvalidOperationException>(() => c.EnterDay());
        }

        [Test]
        public void Tick_IgnoredOutsideRunning()
        {
            var c = new NightClock();
            c.EnterDay();
            c.BeginNight(5f);
            c.Tick(10f);
            Assert.AreEqual(NightPhase.Generate, c.Phase);
        }
    }

    public class WalletTests
    {
        [Test]
        public void SpendAndNightTracking_PerResource()
        {
            var w = new Wallet();
            w.Add(Resource.Power, 10);
            w.Add(Resource.Metal, 4);
            Assert.IsFalse(w.TrySpend(Resource.Power, 11));
            Assert.IsFalse(w.TrySpend(Resource.Wood, 1), "wood is its own purse");
            Assert.IsTrue(w.TrySpend(Resource.Power, 4));
            Assert.IsTrue(w.TrySpend(Resource.Metal, 4));
            Assert.AreEqual(6, w.Get(Resource.Power));
            Assert.AreEqual(0, w.Get(Resource.Metal));
            Assert.AreEqual(10, w.LifetimeEarned(Resource.Power));
            Assert.AreEqual(4, w.EarnedThisNight.metal);
            w.BeginNight();
            Assert.IsTrue(w.EarnedThisNight.IsZero);
            Assert.AreEqual(6, w.Get(Resource.Power));
        }

        [Test]
        public void ResourceSet_SumsAndFormats()
        {
            var a = new ResourceSet(2, 0, 1) + new ResourceSet(1, 3, 0);
            Assert.AreEqual(3, a.power);
            Assert.AreEqual(3, a[Resource.Metal]);
            Assert.AreEqual("+3 Power  +3 Metal  +1 Wood", a.ToGainString());
        }
    }
}
