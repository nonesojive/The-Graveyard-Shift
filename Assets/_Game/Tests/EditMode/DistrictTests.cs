using System.Collections.Generic;
using GraveyardShift.Core.Map;
using GraveyardShift.Core.Rng;
using NUnit.Framework;

namespace GraveyardShift.Tests
{
    public class DistrictGridTests
    {
        [TestCase(0, 2)]
        [TestCase(1, 10)]
        [TestCase(2, 18)]
        [TestCase(3, 26)]
        public void Ring_HasExpectedSize_AndEveryCellIsInThatRing(int ring, int size)
        {
            var cells = DistrictGrid.Ring(ring);
            Assert.AreEqual(size, cells.Count);
            Assert.AreEqual(size, new HashSet<Cell>(cells).Count, "no duplicates");
            foreach (var c in cells)
            {
                Assert.AreEqual(ring, DistrictGrid.RingOf(c), c.ToString());
                Assert.IsTrue(DistrictGrid.IsOnMap(c));
            }
        }

        [Test]
        public void AllRings_Cover56DistinctCells()
        {
            var all = new HashSet<Cell>();
            for (int r = 0; r <= DistrictGrid.MaxRing; r++) all.UnionWith(DistrictGrid.Ring(r));
            Assert.AreEqual(56, all.Count);
        }

        [Test]
        public void RingOf_YardCellsAreZero_AndSouthCountsFromTheYard()
        {
            Assert.AreEqual(0, DistrictGrid.RingOf(new Cell(0, 0)));
            Assert.AreEqual(0, DistrictGrid.RingOf(new Cell(0, -1)));
            Assert.AreEqual(1, DistrictGrid.RingOf(new Cell(0, 1)));
            Assert.AreEqual(1, DistrictGrid.RingOf(new Cell(0, -2)));
            Assert.AreEqual(1, DistrictGrid.RingOf(new Cell(-1, 0)));
            Assert.AreEqual(3, DistrictGrid.RingOf(new Cell(3, -4)));
        }

        [Test]
        public void IsOnMap_StopsAfterRingThree()
        {
            Assert.IsTrue(DistrictGrid.IsOnMap(new Cell(3, 3)));
            Assert.IsTrue(DistrictGrid.IsOnMap(new Cell(-3, -4)));
            Assert.IsFalse(DistrictGrid.IsOnMap(new Cell(4, 0)));
            Assert.IsFalse(DistrictGrid.IsOnMap(new Cell(0, 4)));
            Assert.IsFalse(DistrictGrid.IsOnMap(new Cell(0, -5)));
        }

        [Test]
        public void CellAt_RoundTripsCentreAndBounds()
        {
            for (int r = 0; r <= DistrictGrid.MaxRing; r++)
            foreach (var c in DistrictGrid.Ring(r))
            {
                var (cx, cz) = DistrictGrid.Centre(c);
                Assert.AreEqual(c, DistrictGrid.CellAt(cx, cz));
                var (minX, minZ, maxX, maxZ) = DistrictGrid.Bounds(c);
                Assert.AreEqual(DistrictGrid.CellWidth, maxX - minX, 1e-4f);
                Assert.AreEqual(DistrictGrid.CellDepth, maxZ - minZ, 1e-4f);
                Assert.AreEqual(c, DistrictGrid.CellAt(minX + 0.01f, minZ + 0.01f));
                Assert.AreEqual(c, DistrictGrid.CellAt(maxX - 0.01f, maxZ - 0.01f));
            }
        }

        [Test]
        public void Yard_IsCentredOnTheOrigin()
        {
            // The 30 x 40 m yard spans X -15..15 and Z -20..20 in the generator's frame.
            Assert.AreEqual(new Cell(0, 0), DistrictGrid.CellAt(0f, 0.5f));
            Assert.AreEqual(new Cell(0, -1), DistrictGrid.CellAt(0f, -0.5f));
            Assert.AreEqual(new Cell(0, -1), DistrictGrid.CellAt(-14.9f, -19.9f));
            Assert.AreEqual(new Cell(1, 0), DistrictGrid.CellAt(15.1f, 1f));
        }
    }

    public class DistrictBoundaryTests
    {
        static readonly Cell YardN = new(0, 0), YardS = new(0, -1), PortalSide = new(0, 1);

        static HashSet<Cell> Yard() => new(DistrictGrid.Ring(0));

        [Test]
        public void YardAlone_HasSixEdges()
        {
            var edges = DistrictBoundary.Edges(Yard(), null);
            Assert.AreEqual(6, edges.Count);
            foreach (var e in edges) Assert.IsFalse(e.Outside.Equals(YardN) || e.Outside.Equals(YardS), "no fence between the yard's own cells");
        }

        [Test]
        public void PermanentEdge_IsNeverFenced_InEitherOrder()
        {
            var perm = new HashSet<(Cell, Cell)> { (YardN, PortalSide) };
            var edges = DistrictBoundary.Edges(Yard(), perm);
            Assert.AreEqual(5, edges.Count);
            foreach (var e in edges) Assert.IsFalse(e.Open.Equals(YardN) && e.Outside.Equals(PortalSide));

            var reversed = new HashSet<(Cell, Cell)> { (PortalSide, YardN) };
            Assert.AreEqual(5, DistrictBoundary.Edges(Yard(), reversed).Count);
        }

        [Test]
        public void YardPlusOneRingOneCell_OpensTheSharedSide()
        {
            var open = Yard();
            var east = new Cell(1, 0);
            open.Add(east);
            var perm = new HashSet<(Cell, Cell)> { (YardN, PortalSide) };
            var edges = DistrictBoundary.Edges(open, perm);
            // Yard 6 - 1 shared - 1 permanent, plus the new cell's 3 outer sides.
            Assert.AreEqual(7, edges.Count);
            foreach (var e in edges)
            {
                Assert.IsFalse(e.Open.Equals(YardN) && e.Outside.Equals(east), "shared side stays open");
                Assert.IsFalse(e.Open.Equals(east) && e.Outside.Equals(YardN), "shared side stays open");
            }
        }

        [Test]
        public void OffMapNeighbours_AreFenced()
        {
            var open = Yard();
            var corner = new Cell(3, 3);
            open.Add(corner);
            var edges = DistrictBoundary.Edges(open, null);
            int cornerEdges = 0;
            foreach (var e in edges) if (e.Open.Equals(corner)) cornerEdges++;
            Assert.AreEqual(4, cornerEdges);
        }

        [Test]
        public void Segment_IsTheSharedSideInYardMetres()
        {
            Assert.AreEqual((-15f, 20f, 15f, 20f), DistrictBoundary.Segment(YardN, PortalSide));
            Assert.AreEqual((-15f, -20f, 15f, -20f), DistrictBoundary.Segment(YardS, new Cell(0, -2)));
            Assert.AreEqual((15f, 0f, 15f, 20f), DistrictBoundary.Segment(YardN, new Cell(1, 0)));
            Assert.AreEqual((-15f, -20f, -15f, 0f), DistrictBoundary.Segment(YardS, new Cell(-1, -1)));
        }

        [Test]
        public void Edges_AreInAStableOrder()
        {
            var a = DistrictBoundary.Edges(Yard(), null);
            var reordered = new HashSet<Cell> { YardS, YardN };
            var b = DistrictBoundary.Edges(reordered, null);
            Assert.AreEqual(a.Count, b.Count);
            for (int i = 0; i < a.Count; i++) Assert.AreEqual(a[i].ToString(), b[i].ToString());
        }
    }

    public class SpawnLayoutTests
    {
        static readonly AreaXZ[] TwoRects = { new(-12f, -8f, 0f, 8f), new(0f, -8f, 12f, 8f) };

        [Test]
        public void Grid_IsDeterministicPerSeed()
        {
            var a = SpawnLayout.Grid(TwoRects, 12, 3f, 0.15f, new RngStream(7));
            var b = SpawnLayout.Grid(TwoRects, 12, 3f, 0.15f, new RngStream(7));
            var c = SpawnLayout.Grid(TwoRects, 12, 3f, 0.15f, new RngStream(8));
            Assert.AreEqual(a.Count, b.Count);
            bool differs = false;
            for (int i = 0; i < a.Count; i++)
            {
                Assert.AreEqual(a[i].X, b[i].X);
                Assert.AreEqual(a[i].Z, b[i].Z);
                if (i < c.Count && (a[i].X != c[i].X || a[i].Z != c[i].Z)) differs = true;
            }
            Assert.IsTrue(differs, "another seed lays it out differently");
        }

        [Test]
        public void Grid_StaysInsideRects_RespectsSpacingAndCount()
        {
            for (ulong seed = 1; seed <= 20; seed++)
            {
                var pts = SpawnLayout.Grid(TwoRects, 20, 3f, 0.15f, new RngStream(seed));
                Assert.AreEqual(20, pts.Count);
                AssertInside(pts, TwoRects, 0f);
                AssertSpacing(pts, _ => 3f * 0.7f * 0.5f);
            }
        }

        [Test]
        public void Grid_ReturnsWhatFits_AndSkipsBlockedPoints()
        {
            var one = new[] { new AreaXZ(0f, 0f, 9f, 6f) }; // 3 x 2 cells
            Assert.AreEqual(6, SpawnLayout.Grid(one, 50, 3f, 0.15f, new RngStream(3)).Count);
            var pts = SpawnLayout.Grid(one, 50, 3f, 0.15f, new RngStream(3), (x, z) => x < 3f);
            Assert.AreEqual(4, pts.Count);
            foreach (var p in pts) Assert.GreaterOrEqual(p.X, 3f);
            Assert.AreEqual(0, SpawnLayout.Grid(new[] { new AreaXZ(0f, 0f, 2f, 2f) }, 5, 3f, 0.15f, new RngStream(3)).Count);
        }

        [Test]
        public void Scatter_IsDeterministic_InsideRects_AndKeepsNodesApart()
        {
            var weights = new[] { 1f, 2f, 0f };
            var radii = new[] { 1f, 2f, 5f };
            for (ulong seed = 1; seed <= 20; seed++)
            {
                var a = SpawnLayout.Scatter(TwoRects, 10, weights, radii, new RngStream(seed));
                var b = SpawnLayout.Scatter(TwoRects, 10, weights, radii, new RngStream(seed));
                Assert.AreEqual(a.Count, b.Count);
                for (int i = 0; i < a.Count; i++)
                {
                    Assert.AreEqual(a[i].X, b[i].X);
                    Assert.AreEqual(a[i].Kind, b[i].Kind);
                    Assert.AreNotEqual(2, a[i].Kind, "zero weight never spawns");
                }
                Assert.Greater(a.Count, 0);
                AssertInside(a, TwoRects, 0f);
                AssertSpacing(a, p => radii[p.Kind]);
            }
        }

        [Test]
        public void Scatter_RespectsBlocked()
        {
            var pts = SpawnLayout.Scatter(TwoRects, 8, new[] { 1f }, new[] { 1f }, new RngStream(11),
                (x, z, r) => x - r < 0f);
            Assert.Greater(pts.Count, 0);
            foreach (var p in pts) Assert.GreaterOrEqual(p.X, 1f);
        }

        static void AssertInside(List<SpawnPoint> pts, AreaXZ[] rects, float slack)
        {
            foreach (var p in pts)
            {
                bool inside = false;
                foreach (var r in rects)
                    if (p.X >= r.MinX - slack && p.X <= r.MaxX + slack && p.Z >= r.MinZ - slack && p.Z <= r.MaxZ + slack) inside = true;
                Assert.IsTrue(inside, $"({p.X}, {p.Z}) is outside every rect");
            }
        }

        static void AssertSpacing(List<SpawnPoint> pts, System.Func<SpawnPoint, float> radius)
        {
            for (int i = 0; i < pts.Count; i++)
            for (int j = i + 1; j < pts.Count; j++)
            {
                float dx = pts[i].X - pts[j].X, dz = pts[i].Z - pts[j].Z;
                float min = radius(pts[i]) + radius(pts[j]);
                Assert.GreaterOrEqual(System.Math.Sqrt(dx * dx + dz * dz), min - 1e-4, $"points {i} and {j} too close");
            }
        }
    }
}
