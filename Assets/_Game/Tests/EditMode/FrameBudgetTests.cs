using System.Collections.Generic;
using GraveyardShift.Core.Perf;
using NUnit.Framework;

namespace GraveyardShift.Tests
{
    /// <summary>The 60 fps lock's arithmetic (spec Part D): the stress test and the Windows bench assert through it.</summary>
    public class FrameBudgetTests
    {
        static List<double> Steady(int n, double ms)
        {
            var l = new List<double>(n);
            for (int i = 0; i < n; i++) l.Add(ms);
            return l;
        }

        [Test]
        public void SteadyFramesUnderBudget_Pass()
        {
            Assert.IsNull(FrameBudget.Check(Steady(300, 8.0), 0));
        }

        [Test]
        public void OneSpikeAfterTheWarmup_Fails()
        {
            // A single 25 ms frame in 300 is under the p99 rank but is the max: the max catches it.
            var f = Steady(300, 8.0);
            f[200] = 25.0;
            var why = FrameBudget.Check(f, 10);
            Assert.IsNotNull(why);
            StringAssert.Contains("frame 200", why);
        }

        [Test]
        public void ASpikeInsideTheWarmup_IsSkipped()
        {
            var f = Steady(300, 8.0);
            f[3] = 90.0; // first frames after a teleport: shaders and buffers come in
            Assert.IsNull(FrameBudget.Check(f, 10));
            Assert.IsNotNull(FrameBudget.Check(f, 0));
        }

        [Test]
        public void JustOverTheBudget_Fails()
        {
            var f = Steady(300, 8.0);
            f[150] = 16.8;
            Assert.IsNotNull(FrameBudget.Check(f, 0));
            f[150] = 16.6;
            Assert.IsNull(FrameBudget.Check(f, 0));
        }

        [Test]
        public void Percentiles_AreNearestRank()
        {
            var f = new List<double>();
            for (int i = 1; i <= 100; i++) f.Add(i);
            var (p50, p95, p99, max) = FrameBudget.Summary(f);
            Assert.AreEqual(50, p50);
            Assert.AreEqual(95, p95);
            Assert.AreEqual(99, p99);
            Assert.AreEqual(100, max);
        }
    }
}
