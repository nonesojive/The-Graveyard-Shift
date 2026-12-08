using System.Collections.Generic;
using UnityEngine;

namespace GraveyardShift.Core.Map
{
    /// <summary>
    /// A grave field's layout (map rework, piece 1: the Potter's Field): winding mud paths out from the way in, then
    /// graves scattered in the patches between them, lining the paths first and filling in behind. Plain C#, deterministic
    /// for a seed (a hash, no RNG stream). 2D on XZ like <see cref="Outline"/>: a <see cref="Vector2"/> is (x, z); a box's
    /// size is (across, along) and its yaw is degrees about +Y.
    /// </summary>
    public static class FieldLayout
    {
        /// <summary>A path point every this many metres.</summary>
        public const float PathStep = 2f;
        /// <summary>How far a path wanders off its straight line at most.</summary>
        public const float Wander = 2.5f;
        /// <summary>A grave's box stays this far inside the outline.</summary>
        public const float EdgeMargin = 1f;
        /// <summary>A grave keeps this much further off a path than the path's half-width.</summary>
        public const float PathClearance = 0.5f;
        /// <summary>The most a grave turns away from square to its nearest path.</summary>
        public const float YawJitter = 12f;

        /// <summary>
        /// One winding polyline from <paramref name="from"/> to each end: a point every ~<see cref="PathStep"/> m, wandering
        /// up to <see cref="Wander"/> m sideways (two hashed sine waves, none at either end), each point pulled back toward
        /// the straight line until it is inside the outline.
        /// </summary>
        public static List<List<Vector2>> Paths(IReadOnlyList<Vector2> outline, Vector2 from, IReadOnlyList<Vector2> ends, uint seed)
        {
            var result = new List<List<Vector2>>(ends.Count);
            for (int k = 0; k < ends.Count; k++)
            {
                var end = ends[k];
                float length = Vector2.Distance(from, end);
                int n = Mathf.Max(2, Mathf.CeilToInt(length / PathStep));
                var dir = (end - from) / Mathf.Max(length, 1e-4f);
                var side = new Vector2(-dir.y, dir.x);
                float f1 = 0.7f + 0.8f * Hash01(seed, k, 1), f2 = 1.6f + 1.4f * Hash01(seed, k, 2);
                float p1 = 2f * Mathf.PI * Hash01(seed, k, 3), p2 = 2f * Mathf.PI * Hash01(seed, k, 4);
                var points = new List<Vector2>(n + 1);
                for (int i = 0; i <= n; i++)
                {
                    float t = i / (float)n;
                    float w = Wander * Mathf.Sin(Mathf.PI * t) *
                              (0.65f * Mathf.Sin(f1 * 2f * Mathf.PI * t + p1) + 0.35f * Mathf.Sin(f2 * 2f * Mathf.PI * t + p2));
                    var straight = Vector2.Lerp(from, end, t);
                    var q = straight + side * w;
                    while (!Outline.Contains(outline, q) && Mathf.Abs(w) > 0.01f)
                    {
                        w *= 0.5f;
                        q = straight + side * w;
                    }
                    points.Add(i == 0 ? from : i == n ? end : q);
                }
                result.Add(points);
            }
            return result;
        }

        /// <summary>
        /// Up to <paramref name="count"/> grave spots (fewer only if the land is full). Candidates are a jittered 1 m
        /// grid over the outline, taken nearest a keep-off segment first (with a little hashed noise), so graves line the
        /// paths and fill in behind them. A spot is kept when its <paramref name="footprint"/> box, turned to face the
        /// nearest keep-off segment (plus up to <see cref="YawJitter"/> degrees), lies <see cref="EdgeMargin"/> inside the
        /// outline, keeps each segment's half-width + <see cref="PathClearance"/> clear, stays out of every disc, and keeps
        /// <paramref name="gap"/> from every spot kept before it.
        /// </summary>
        public static List<(Vector2 at, float yaw)> Scatter(IReadOnlyList<Vector2> outline, Vector2 footprint, float gap, int count,
            IReadOnlyList<(Vector2 a, Vector2 b, float halfWidth)> keepOff, IReadOnlyList<(Vector2 c, float r)> discsOff, uint seed)
        {
            var result = new List<(Vector2 at, float yaw)>();
            if (outline == null || outline.Count < 3 || count <= 0) return result;
            var min = outline[0];
            var max = outline[0];
            foreach (var v in outline) { min = Vector2.Min(min, v); max = Vector2.Max(max, v); }

            var candidates = new List<(float key, int n, Vector2 at)>();
            int index = 0;
            for (int gx = Mathf.FloorToInt(min.x); gx < Mathf.CeilToInt(max.x); gx++)
                for (int gz = Mathf.FloorToInt(min.y); gz < Mathf.CeilToInt(max.y); gz++)
                {
                    index++;
                    var at = new Vector2(gx + Hash01(seed, index, 1), gz + Hash01(seed, index, 2));
                    if (!Outline.Contains(outline, at)) continue;
                    float near = keepOff.Count == 0 ? 0f : float.MaxValue;
                    foreach (var (a, b, hw) in keepOff) near = Mathf.Min(near, DistanceToSegment(at, a, b) - hw);
                    candidates.Add((near + 1.5f * Hash01(seed, index, 7), index, at));
                }
            candidates.Sort((x, y) => x.key != y.key ? x.key.CompareTo(y.key) : x.n.CompareTo(y.n));

            var inside = footprint + Vector2.one * (2f * EdgeMargin);
            var grown = footprint + Vector2.one * gap;
            foreach (var (_, n, at) in candidates)
            {
                if (result.Count >= count) break;
                float yaw = FacingNearest(at, keepOff) + (Hash01(seed, n, 5) * 2f - 1f) * YawJitter;
                if (!Outline.BoxInside(outline, at, inside, yaw)) continue;
                if (!ClearOf(at, footprint, yaw, keepOff, discsOff)) continue;
                bool overlaps = false;
                foreach (var (other, otherYaw) in result)
                    if (Outline.BoxesOverlap(at, grown, yaw, other, grown, otherYaw)) { overlaps = true; break; }
                if (overlaps) continue;
                result.Add((at, Mathf.Repeat(yaw, 360f)));
            }
            return result;
        }

        /// <summary>The distance from <paramref name="p"/> to the box (0 inside it).</summary>
        public static float DistanceToBox(Vector2 p, Vector2 centre, Vector2 size, float yawDeg)
        {
            float r = yawDeg * Mathf.Deg2Rad;
            var across = new Vector2(Mathf.Cos(r), -Mathf.Sin(r));
            var along = new Vector2(Mathf.Sin(r), Mathf.Cos(r));
            var d = p - centre;
            float u = Mathf.Max(Mathf.Abs(Vector2.Dot(d, across)) - size.x * 0.5f, 0f);
            float v = Mathf.Max(Mathf.Abs(Vector2.Dot(d, along)) - size.y * 0.5f, 0f);
            return Mathf.Sqrt(u * u + v * v);
        }

        /// <summary>The shortest distance from <paramref name="p"/> to the segment a-b.</summary>
        public static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
            return Vector2.Distance(p, a + ab * t);
        }

        /// <summary>The box keeps every segment's half-width + <see cref="PathClearance"/> clear (the segment walked every 0.25 m and at both ends) and stays out of every disc.</summary>
        static bool ClearOf(Vector2 at, Vector2 size, float yaw, IReadOnlyList<(Vector2 a, Vector2 b, float halfWidth)> keepOff,
            IReadOnlyList<(Vector2 c, float r)> discsOff)
        {
            float reach = 0.5f * size.magnitude;
            foreach (var (a, b, hw) in keepOff)
            {
                float need = hw + PathClearance;
                if (DistanceToSegment(at, a, b) > reach + need) continue; // too far to touch
                int steps = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(a, b) / 0.25f));
                for (int k = 0; k <= steps; k++)
                    if (DistanceToBox(Vector2.Lerp(a, b, k / (float)steps), at, size, yaw) < need) return false;
            }
            foreach (var (c, r) in discsOff)
                if (DistanceToBox(c, at, size, yaw) < r) return false;
            return true;
        }

        /// <summary>The yaw that points a box's along axis at the nearest point of the nearest segment (0 with none).</summary>
        static float FacingNearest(Vector2 at, IReadOnlyList<(Vector2 a, Vector2 b, float halfWidth)> keepOff)
        {
            float best = float.MaxValue;
            var target = at + Vector2.up;
            foreach (var (a, b, hw) in keepOff)
            {
                var ab = b - a;
                float t = Mathf.Clamp01(Vector2.Dot(at - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
                var q = a + ab * t;
                float d = Vector2.Distance(at, q) - hw;
                if (d < best) { best = d; target = q; }
            }
            var dir = target - at;
            return dir.sqrMagnitude < 1e-8f ? 0f : Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;
        }

        /// <summary>A hash of the seed and two indices to [0, 1).</summary>
        public static float Hash01(uint seed, int a, int b)
        {
            uint x = 0x811C9DC5u;
            x = Mix(x, seed);
            x = Mix(x, (uint)a);
            x = Mix(x, (uint)b);
            return (x >> 8) * (1f / 16777216f);
        }

        static uint Mix(uint x, uint v)
        {
            x ^= v;
            x *= 0x01000193u;
            x ^= x >> 15;
            x *= 0x2C1B3C6Du;
            x ^= x >> 12;
            return x;
        }
    }
}
