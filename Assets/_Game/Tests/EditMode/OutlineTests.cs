using GraveyardShift.Core.Map;
using NUnit.Framework;
using UnityEngine;

namespace GraveyardShift.Tests
{
    /// <summary>The map's plain geometry helpers: polygon containment, box fit, box overlap and polyline walking.</summary>
    public class OutlineTests
    {
        static readonly Vector2[] Square = { new(0, 0), new(10, 0), new(10, 10), new(0, 10) };
        // An L: a 10 x 10 square with the top-right 5 x 5 corner cut away.
        static readonly Vector2[] L = { new(0, 0), new(10, 0), new(10, 5), new(5, 5), new(5, 10), new(0, 10) };

        [Test]
        public void Contains_SquareAndConcaveL()
        {
            Assert.IsTrue(Outline.Contains(Square, new Vector2(5, 5)));
            Assert.IsFalse(Outline.Contains(Square, new Vector2(11, 5)));
            Assert.IsTrue(Outline.Contains(L, new Vector2(2, 8)));
            Assert.IsTrue(Outline.Contains(L, new Vector2(8, 2)));
            Assert.IsFalse(Outline.Contains(L, new Vector2(8, 8)), "the notch of the L is outside");
        }

        [Test]
        public void BoxInside_RotatedBoxNearAnEdge()
        {
            // A 2 wide x 4 long box centred 1.5 m from the south edge: its short half (1) fits at yaw 0, its long half (2) does not at yaw 90.
            var c = new Vector2(5, 1.5f);
            Assert.IsTrue(Outline.BoxInside(Square, new Vector2(5, 3), new Vector2(2, 4), 0f), "fits well inside");
            // Along-axis is Z at yaw 0, so the box spans z 1.5 +- 2 and crosses; turned 90 degrees it spans z 1.5 +- 1.
            Assert.IsFalse(Outline.BoxInside(Square, c, new Vector2(2, 4), 0f), "length along Z reaches below the edge");
            Assert.IsTrue(Outline.BoxInside(Square, c, new Vector2(2, 4), 90f), "turned, the short side faces the edge");
            Assert.IsFalse(Outline.BoxInside(Square, new Vector2(5, 0.5f), new Vector2(2, 4), 90f), "too close to the edge");
        }

        [Test]
        public void BoxInside_AnEdgeCrossingTheBoxWithAllCornersInside_IsRejected()
        {
            // A polygon with a thin spike notch poking into the box between its corners.
            var poly = new Vector2[] { new(0, 0), new(10, 0), new(10, 10), new(5.1f, 10), new(5, 5), new(4.9f, 10), new(0, 10) };
            Assert.IsFalse(Outline.BoxInside(poly, new Vector2(5, 7), new Vector2(6, 4), 0f));
        }

        [Test]
        public void BoxesOverlap_TouchingIsNotOverlap_RotatedIs()
        {
            var size = new Vector2(2, 2);
            Assert.IsFalse(Outline.BoxesOverlap(Vector2.zero, size, 0f, new Vector2(2, 0), size, 0f), "edge to edge only touches");
            Assert.IsTrue(Outline.BoxesOverlap(Vector2.zero, size, 0f, new Vector2(1.9f, 0), size, 0f));
            // A 1 x 6 bar centred on the origin, then a small box at (2, 2): clear at yaw 0, hit when the bar turns 45 degrees.
            var bar = new Vector2(1, 6);
            var small = new Vector2(1, 1);
            Assert.IsFalse(Outline.BoxesOverlap(Vector2.zero, bar, 0f, new Vector2(2, 2), small, 0f));
            Assert.IsTrue(Outline.BoxesOverlap(Vector2.zero, bar, 45f, new Vector2(2, 2), small, 0f));
        }

        [Test]
        public void PointAt_WalksThePolyline()
        {
            var l = new[] { new Vector3(0, 0, 0), new Vector3(10, 0, 0), new Vector3(10, 0, 10) };
            Assert.AreEqual(20f, Outline.Length(l), 1e-4f);
            var p = Outline.PointAt(l, 15f);
            Assert.AreEqual(10f, p.x, 1e-4f);
            Assert.AreEqual(5f, p.z, 1e-4f);
            var end = Outline.PointAt(l, 99f);
            Assert.AreEqual(10f, end.x, 1e-4f);
            Assert.AreEqual(10f, end.z, 1e-4f);
            Assert.AreEqual(l[0], Outline.PointAt(l, -3f));
        }
    }
}
