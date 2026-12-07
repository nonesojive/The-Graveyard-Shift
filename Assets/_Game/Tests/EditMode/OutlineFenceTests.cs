using System.Collections.Generic;
using GraveyardShift.Core.Map;
using GraveyardShift.Data;
using GraveyardShift.EditorTools;
using GraveyardShift.Gameplay.Districts;
using NUnit.Framework;
using UnityEngine;

namespace GraveyardShift.Tests
{
    /// <summary>Fence runs along district outlines (gate and passage gaps), shared sides, and the ground shader's 32 slots.</summary>
    public class OutlineFenceTests
    {
        static readonly Vector2[] Square =
        {
            new(0, 0), new(20, 0), new(20, 20), new(0, 20),
        };

        static float Perimeter(IReadOnlyList<Vector2> p)
        {
            float t = 0f;
            for (int i = 0; i < p.Count; i++) t += Vector2.Distance(p[i], p[(i + 1) % p.Count]);
            return t;
        }

        static float Total(List<(Vector2 a, Vector2 b, bool gap)> runs, bool gaps)
        {
            float t = 0f;
            foreach (var r in runs) if (r.gap == gaps) t += Vector2.Distance(r.a, r.b);
            return t;
        }

        [Test]
        public void Runs_LeaveAGapAtTheGate_AndAtEachPassage()
        {
            var passage = (a: new Vector2(20, 5), b: new Vector2(20, 15));
            var runs = OutlineFences.Runs(Square, new Vector2(10, 0), 5f, new[] { passage });
            // One gate gap of 5 m on the south side and one passage gap on the east side (its midpoint, 4 m wide).
            int gaps = 0;
            foreach (var r in runs) if (r.gap) gaps++;
            Assert.AreEqual(2, gaps);
            Assert.AreEqual(5f + 4f, Total(runs, true), 0.05f, "gap lengths: the gate and one 4 m passage");
            foreach (var r in runs)
            {
                if (!r.gap) continue;
                var mid = (r.a + r.b) * 0.5f;
                bool atGate = Vector2.Distance(mid, new Vector2(10, 0)) < 0.05f;
                bool atPassage = Vector2.Distance(mid, new Vector2(20, 10)) < 0.05f;
                Assert.IsTrue(atGate || atPassage, $"gap centred at {mid}");
            }
        }

        [Test]
        public void Runs_CoverTheWholeOutline()
        {
            var passage = (a: new Vector2(20, 5), b: new Vector2(20, 15));
            var runs = OutlineFences.Runs(Square, new Vector2(10, 0), 5f, new[] { passage });
            Assert.AreEqual(Perimeter(Square), Total(runs, false) + Total(runs, true), 0.01f);
        }

        [Test]
        public void Runs_WithNoGateOrPassage_AreAllFence()
        {
            var runs = OutlineFences.Runs(Square, new Vector2(500, 500), 5f, null);
            Assert.AreEqual(0f, Total(runs, true), 1e-4f);
            Assert.AreEqual(Perimeter(Square), Total(runs, false), 0.01f);
        }

        [Test]
        public void SharedEdges_FindsTheCommonSide_OfTwoTouchingOutlines()
        {
            var east = new[] { new Vector2(20, 5), new Vector2(40, 5), new Vector2(40, 25), new Vector2(20, 25) };
            var shared = OutlineFences.SharedEdges(Square, east);
            Assert.AreEqual(1, shared.Count);
            var s = shared[0];
            float lo = Mathf.Min(s.a.y, s.b.y), hi = Mathf.Max(s.a.y, s.b.y);
            Assert.AreEqual(5f, lo, 0.01f);
            Assert.AreEqual(20f, hi, 0.01f);
            Assert.AreEqual(20f, s.a.x, 0.01f);
            Assert.AreEqual(20f, s.b.x, 0.01f);
            Assert.AreEqual(new Vector2(20f, 12.5f).x, OutlineFences.PassageOn(s).x, 0.01f);
            Assert.AreEqual(12.5f, OutlineFences.PassageOn(s).y, 0.01f);
        }

        [Test]
        public void SharedEdges_AreEmpty_ForOutlinesThatOnlyTouchAtACorner_OrApart()
        {
            var corner = new[] { new Vector2(20, 20), new Vector2(40, 20), new Vector2(40, 40), new Vector2(20, 40) };
            var apart = new[] { new Vector2(30, 0), new Vector2(50, 0), new Vector2(50, 20), new Vector2(30, 20) };
            Assert.AreEqual(0, OutlineFences.SharedEdges(Square, corner).Count);
            Assert.AreEqual(0, OutlineFences.SharedEdges(Square, apart).Count);
        }

        [Test]
        public void MaxTrackedDistricts_Is32_AndTheLayoutFits()
        {
            Assert.AreEqual(32, DistrictMap.MaxTrackedDistricts);
            var layout = MapLayoutDefaults.Generate();
            try { Assert.LessOrEqual(layout.districts.Count, DistrictMap.MaxTrackedDistricts); }
            finally { Object.DestroyImmediate(layout); }
        }

        [TestCase(0f)]
        [TestCase(90f)]
        [TestCase(180f)]
        [TestCase(270f)]
        [TestCase(37f)]
        public void ClosedGate_PutsTheChainsAndSealOnTheOutwardSide(float yaw)
        {
            // A 20 m square district; its gate at the middle of the side whose outward direction is yaw.
            var outline = new[] { new Vector2(-10, -10), new Vector2(10, -10), new Vector2(10, 10), new Vector2(-10, 10) };
            var outward = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            // Put the gate on the boundary along the outward ray from the centre.
            var at = new Vector3(outward.x, 0f, outward.z) * 10f / Mathf.Max(Mathf.Abs(outward.x), Mathf.Abs(outward.z));
            var go = new GameObject("Gate");
            try
            {
                go.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f));
                var gate = go.AddComponent<DistrictGate>();
                gate.SetOpen(false, false);
                var leaf = go.transform.Find("LeafLeft/Plank");
                Assert.IsNotNull(leaf);
                foreach (var name in new[] { DistrictGate.ChainsName + "/Link", DistrictGate.SealName })
                {
                    var t = go.transform.Find(name);
                    Assert.IsNotNull(t, name);
                    var p = t.position;
                    // On the outward side of the leaf plane: its offset from the leaf, along the outward direction, is positive.
                    float off = Vector3.Dot(p - leaf.position, outward);
                    Assert.Greater(off, 0f, $"{name} sits {off:0.00} m on the outward side of the leaves at yaw {yaw}");
                    // And it is outside the outline further than the leaves are (or equal on the boundary, never inside by more).
                    Assert.IsFalse(Outline.Contains(outline, new Vector2(p.x, p.z) + new Vector2(outward.x, outward.z) * 0.3f),
                        $"{name} is beyond the fence line at yaw {yaw}");
                }
            }
            finally { Object.DestroyImmediate(go); }
        }
    }
}
