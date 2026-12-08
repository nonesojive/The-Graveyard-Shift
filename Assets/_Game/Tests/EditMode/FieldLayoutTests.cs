using System.Collections.Generic;
using GraveyardShift.Core.Map;
using GraveyardShift.Data;
using GraveyardShift.EditorTools;
using NUnit.Framework;
using UnityEngine;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The Potter's Field's generator (map rework, piece 1): winding mud paths and a scatter of graves in the patches
    /// between them, spaced for the plain footprint.
    /// </summary>
    public class FieldLayoutTests
    {
        const float Gap = 0.8f;
        static readonly Vector2 Plain = Footprints.Of(Footprint.Plain);

        MapLayout _layout;
        MapLayout.DistrictEntry _field;

        [SetUp]
        public void SetUp()
        {
            _layout = MapLayoutDefaults.Generate();
            _field = _layout.District("PottersField");
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_layout);

        List<(Vector2 a, Vector2 b, float halfWidth)> PathSegments()
        {
            var segs = new List<(Vector2, Vector2, float)>();
            foreach (var p in _field.paths)
                for (int i = 1; i < p.points.Count; i++) segs.Add((p.points[i - 1], p.points[i], p.width * 0.5f));
            return segs;
        }

        List<(Vector2 c, float r)> Discs()
        {
            var discs = new List<(Vector2, float)> { (_field.rise, _field.riseRadius) };
            foreach (var p in _field.puddles) discs.Add((new Vector2(p.x, p.z), p.w));
            return discs;
        }

        List<(Vector2 at, float yaw)> ScatterTheField(uint seed = 11) =>
            FieldLayout.Scatter(_field.outline, Plain, Gap, 40, PathSegments(), Discs(), seed);

        [Test]
        public void Scatter_IsDeterministic()
        {
            var a = ScatterTheField();
            var b = ScatterTheField();
            Assert.AreEqual(a.Count, b.Count);
            for (int i = 0; i < a.Count; i++)
            {
                Assert.AreEqual(a[i].at, b[i].at, $"spot {i}");
                Assert.AreEqual(a[i].yaw, b[i].yaw, $"spot {i}'s yaw");
            }
        }

        [Test]
        public void Scatter_Returns40_InTheFieldOutline_NoOverlapAtThePlainFootprint()
        {
            var spots = ScatterTheField();
            Assert.AreEqual(40, spots.Count, "the field holds 40 plain graves");
            var grown = Plain + Vector2.one * Gap;
            for (int i = 0; i < spots.Count; i++)
            {
                Assert.IsTrue(Outline.BoxInside(_field.outline, spots[i].at, Plain + Vector2.one * 2f, spots[i].yaw), $"spot {i} sits 1 m inside the outline");
                for (int j = i + 1; j < spots.Count; j++)
                    Assert.IsFalse(Outline.BoxesOverlap(spots[i].at, grown, spots[i].yaw, spots[j].at, grown, spots[j].yaw),
                        $"spots {i} and {j} keep a {Gap} m gap");
            }
        }

        [Test]
        public void Scatter_KeepsOffPathsAndDiscs()
        {
            var segs = PathSegments();
            var discs = Discs();
            foreach (var (at, yaw) in ScatterTheField())
            {
                foreach (var (a, b, hw) in segs)
                    for (int k = 0; k <= 20; k++)
                        Assert.GreaterOrEqual(FieldLayout.DistanceToBox(Vector2.Lerp(a, b, k / 20f), at, Plain, yaw), hw + 0.5f - 1e-3f,
                            $"the grave at {at} keeps off the path");
                foreach (var (c, r) in discs)
                    Assert.GreaterOrEqual(FieldLayout.DistanceToBox(c, at, Plain, yaw), r - 1e-3f, $"the grave at {at} keeps off the disc at {c}");
            }
        }

        [Test]
        public void Paths_StayInsideTheOutline_AndReachTheirEnds()
        {
            var from = new Vector2(-9, 22.5f);
            var ends = new List<Vector2> { new(-17, 66), new(4, 56), new(-34, 52) };
            var paths = FieldLayout.Paths(_field.outline, from, ends, 7);
            Assert.AreEqual(ends.Count, paths.Count);
            for (int i = 0; i < paths.Count; i++)
            {
                var p = paths[i];
                Assert.Less(Vector2.Distance(p[0], from), 0.01f, $"path {i} starts at the ramp foot");
                Assert.Less(Vector2.Distance(p[p.Count - 1], ends[i]), 0.01f, $"path {i} reaches its end");
                foreach (var q in p) Assert.IsTrue(Outline.Contains(_field.outline, q), $"path {i}'s point {q} is inside the field");
                for (int k = 1; k < p.Count; k++) Assert.Less(Vector2.Distance(p[k - 1], p[k]), 3f, $"path {i} has a point every ~2 m");
                bool winds = false;
                foreach (var q in p)
                    if (DistanceToLine(q, from, ends[i]) > 0.5f) winds = true;
                Assert.IsTrue(winds, $"path {i} winds");
            }
        }

        static float DistanceToLine(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return Vector2.Distance(p, a + ab * t);
        }
    }
}
