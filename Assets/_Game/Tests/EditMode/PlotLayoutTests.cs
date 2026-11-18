using System;
using System.Linq;
using GraveyardShift.Core.Map;
using NUnit.Framework;

namespace GraveyardShift.Tests
{
    /// <summary>Fixed plots (owner, 2026-11-17): the same every night, each big enough for the biggest grave.</summary>
    public class PlotLayoutTests
    {
        static readonly AreaXZ Yard = new(-12.5f, -17.5f, 12.5f, 17.5f);

        [Test]
        public void SamePlots_EveryTime()
        {
            var a = PlotLayout.Grid(Yard, 3.3f, 4f, 0f, 17f);
            var b = PlotLayout.Grid(Yard, 3.3f, 4f, 0f, 17f);
            Assert.AreEqual(a.Count, b.Count);
            for (int i = 0; i < a.Count; i++) { Assert.AreEqual(a[i].X, b[i].X); Assert.AreEqual(a[i].Z, b[i].Z); }
        }

        [Test]
        public void PlotsAreWholeCells_InsideTheArea_NeverOverlapping()
        {
            var plots = PlotLayout.Grid(Yard, 3.3f, 4f, 0f, 17f);
            Assert.AreEqual(7 * 8, plots.Count);
            foreach (var p in plots)
            {
                Assert.That(p.X - 1.65f >= Yard.MinX - 1e-3f && p.X + 1.65f <= Yard.MaxX + 1e-3f);
                Assert.That(p.Z - 2f >= Yard.MinZ - 1e-3f && p.Z + 2f <= Yard.MaxZ + 1e-3f);
            }
            for (int i = 0; i < plots.Count; i++)
            for (int j = i + 1; j < plots.Count; j++)
                Assert.IsTrue(Math.Abs(plots[i].X - plots[j].X) >= 3.3f - 1e-3f || Math.Abs(plots[i].Z - plots[j].Z) >= 4f - 1e-3f);
        }

        [Test]
        public void NearestThePortalOpenFirst_AndBlockedPlotsAreSkipped()
        {
            var plots = PlotLayout.Grid(Yard, 3.3f, 4f, 0f, 17f, (x, z) => z < -10f);
            Assert.IsTrue(plots.All(p => p.Z >= -10f));
            for (int i = 1; i < plots.Count; i++)
            {
                float d0 = plots[i - 1].X * plots[i - 1].X + (plots[i - 1].Z - 17f) * (plots[i - 1].Z - 17f);
                float d1 = plots[i].X * plots[i].X + (plots[i].Z - 17f) * (plots[i].Z - 17f);
                Assert.LessOrEqual(d0, d1 + 1e-3f);
            }
        }
    }
}
