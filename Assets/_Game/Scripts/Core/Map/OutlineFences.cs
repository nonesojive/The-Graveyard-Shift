using System.Collections.Generic;
using UnityEngine;

namespace GraveyardShift.Core.Map
{
    /// <summary>
    /// Plain geometry for fencing district outlines (piece 4): an outline's edges split into fence runs with a gap at the
    /// district's gate and at each passage it shares with an open neighbour, and the sides two outlines share.
    /// A <see cref="Vector2"/> is (x, z).
    /// </summary>
    public static class OutlineFences
    {
        /// <summary>The clear width of a gate (the same 5 m as the district kit's gate).</summary>
        public const float GateWidth = 5f;
        /// <summary>The clear width of a passage between two open areas.</summary>
        public const float PassageWidth = 4f;

        const float OnEdge = 0.5f;
        const float MinShared = 0.1f;

        /// <summary>
        /// Every edge of the closed <paramref name="outline"/>, split into runs, in order; a run with <c>gap</c> is the clear
        /// stretch (the gate, <paramref name="gateWidth"/> long, centred on the point of the edge nearest <paramref name="gate"/>
        /// when that is within half a metre of it; a passage, <paramref name="passageWidth"/> long, centred on the midpoint of
        /// each <paramref name="openPassages"/> segment lying on the edge; the whole of each <paramref name="skips"/> segment
        /// lying on the edge, a side the neighbour fences). The runs add up to the perimeter.
        /// </summary>
        public static List<(Vector2 a, Vector2 b, bool gap)> Runs(IReadOnlyList<Vector2> outline, Vector2 gate, float gateWidth,
            IReadOnlyList<(Vector2 a, Vector2 b)> openPassages, float passageWidth = PassageWidth,
            IReadOnlyList<(Vector2 a, Vector2 b)> skips = null)
        {
            var runs = new List<(Vector2, Vector2, bool)>();
            var gaps = new List<(float lo, float hi)>(4);
            for (int i = 0; i < outline.Count; i++)
            {
                Vector2 a = outline[i], b = outline[(i + 1) % outline.Count];
                float len = Vector2.Distance(a, b);
                if (len < 1e-4f) continue;
                var dir = (b - a) / len;
                gaps.Clear();

                float t = Vector2.Dot(gate - a, dir);
                if (DistanceToLine(gate, a, dir) <= OnEdge && t >= -OnEdge && t <= len + OnEdge) AddGap(gaps, t, gateWidth, len);
                if (openPassages != null)
                    foreach (var p in openPassages)
                    {
                        var mid = PassageOn(p);
                        float pt = Vector2.Dot(mid - a, dir);
                        if (DistanceToLine(mid, a, dir) <= OnEdge && pt >= 0f && pt <= len) AddGap(gaps, pt, passageWidth, len);
                    }
                if (skips != null)
                    foreach (var k in skips)
                    {
                        if (DistanceToLine(k.a, a, dir) > OnEdge || DistanceToLine(k.b, a, dir) > OnEdge) continue;
                        float t0 = Vector2.Dot(k.a - a, dir), t1 = Vector2.Dot(k.b - a, dir);
                        float lo = Mathf.Max(0f, Mathf.Min(t0, t1)), hi = Mathf.Min(len, Mathf.Max(t0, t1));
                        if (hi - lo > MinShared) gaps.Add((lo, hi));
                    }
                gaps.Sort((x, y) => x.lo.CompareTo(y.lo));

                float at = 0f;
                foreach (var (lo, hi) in gaps)
                {
                    float from = Mathf.Max(lo, at);
                    if (hi <= from) continue;
                    if (from > at) runs.Add((a + dir * at, a + dir * from, false));
                    runs.Add((a + dir * from, a + dir * hi, true));
                    at = hi;
                }
                if (at < len) runs.Add((a + dir * at, b, false));
            }
            return runs;
        }

        /// <summary>The collinear stretches that polygon <paramref name="p"/>'s sides share with polygon <paramref name="q"/>'s, on p's sides.</summary>
        public static List<(Vector2 a, Vector2 b)> SharedEdges(IReadOnlyList<Vector2> p, IReadOnlyList<Vector2> q, float tolerance = 0.5f)
        {
            var shared = new List<(Vector2, Vector2)>();
            for (int i = 0; i < p.Count; i++)
            {
                Vector2 a = p[i], b = p[(i + 1) % p.Count];
                float len = Vector2.Distance(a, b);
                if (len < 1e-4f) continue;
                var dir = (b - a) / len;
                for (int j = 0; j < q.Count; j++)
                {
                    Vector2 c = q[j], d = q[(j + 1) % q.Count];
                    if (DistanceToLine(c, a, dir) > tolerance || DistanceToLine(d, a, dir) > tolerance) continue;
                    float t0 = Vector2.Dot(c - a, dir), t1 = Vector2.Dot(d - a, dir);
                    float lo = Mathf.Max(0f, Mathf.Min(t0, t1)), hi = Mathf.Min(len, Mathf.Max(t0, t1));
                    if (hi - lo > MinShared) shared.Add((a + dir * lo, a + dir * hi));
                }
            }
            return shared;
        }

        /// <summary>Where a passage goes on a shared side: its midpoint.</summary>
        public static Vector2 PassageOn((Vector2 a, Vector2 b) shared) => (shared.a + shared.b) * 0.5f;

        static void AddGap(List<(float lo, float hi)> gaps, float centre, float width, float len)
            => gaps.Add((Mathf.Max(0f, centre - width * 0.5f), Mathf.Min(len, centre + width * 0.5f)));

        static float DistanceToLine(Vector2 p, Vector2 a, Vector2 dir)
        {
            var d = p - a;
            return Mathf.Abs(d.x * dir.y - d.y * dir.x);
        }
    }
}
