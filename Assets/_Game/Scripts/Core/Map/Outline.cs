using System;
using System.Collections.Generic;
using UnityEngine;

namespace GraveyardShift.Core.Map
{
    /// <summary>
    /// Plain geometry for the map layout: polygon containment, oriented-box fit and overlap, and walking a polyline.
    /// Everything is 2D on the XZ plane (a <see cref="Vector2"/> is (x, z)). A box has <c>size.x</c> across and <c>size.y</c>
    /// along; its yaw is degrees about +Y (Unity), so at yaw 0 "along" is +Z and at yaw 90 it is +X.
    /// </summary>
    public static class Outline
    {
        const float Eps = 1e-4f;

        /// <summary>True when <paramref name="p"/> is inside the polygon (even-odd rule, so concave shapes work).</summary>
        public static bool Contains(IReadOnlyList<Vector2> poly, Vector2 p)
        {
            bool inside = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                Vector2 a = poly[i], b = poly[j];
                if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x)
                    inside = !inside;
            }
            return inside;
        }

        /// <summary>True when all four corners are inside the polygon and no polygon edge cuts through the box.</summary>
        public static bool BoxInside(IReadOnlyList<Vector2> poly, Vector2 centre, Vector2 size, float yawDeg)
        {
            Axes(yawDeg, out var across, out var along);
            var h = size * 0.5f;
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sy = -1; sy <= 1; sy += 2)
                    if (!Contains(poly, centre + across * (sx * h.x) + along * (sy * h.y))) return false;

            // Every corner is in, but a concave notch can still poke into the box: test each edge against the box interior.
            var hi = new Vector2(Mathf.Max(0f, h.x - Eps), Mathf.Max(0f, h.y - Eps));
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                var a = ToLocal(poly[j] - centre, across, along);
                var b = ToLocal(poly[i] - centre, across, along);
                if (SegmentHitsBox(a, b, hi)) return false;
            }
            return true;
        }

        /// <summary>True when the two oriented boxes share area (separating axis test; touching edges do not count).</summary>
        public static bool BoxesOverlap(Vector2 ca, Vector2 sa, float yawA, Vector2 cb, Vector2 sb, float yawB)
        {
            Axes(yawA, out var aAcross, out var aAlong);
            Axes(yawB, out var bAcross, out var bAlong);
            var ha = sa * 0.5f;
            var hb = sb * 0.5f;
            var d = cb - ca;
            return !Separated(aAcross) && !Separated(aAlong) && !Separated(bAcross) && !Separated(bAlong);

            bool Separated(Vector2 axis)
            {
                float ra = ha.x * Mathf.Abs(Vector2.Dot(aAcross, axis)) + ha.y * Mathf.Abs(Vector2.Dot(aAlong, axis));
                float rb = hb.x * Mathf.Abs(Vector2.Dot(bAcross, axis)) + hb.y * Mathf.Abs(Vector2.Dot(bAlong, axis));
                return Mathf.Abs(Vector2.Dot(d, axis)) >= ra + rb - Eps;
            }
        }

        /// <summary>The summed length of the polyline's segments.</summary>
        public static float Length(IReadOnlyList<Vector3> polyline)
        {
            float total = 0f;
            for (int i = 1; i < polyline.Count; i++) total += Vector3.Distance(polyline[i - 1], polyline[i]);
            return total;
        }

        /// <summary>The point <paramref name="distance"/> metres along the polyline, clamped to its start and end.</summary>
        public static Vector3 PointAt(IReadOnlyList<Vector3> polyline, float distance)
        {
            if (polyline.Count == 0) return Vector3.zero;
            if (distance <= 0f) return polyline[0];
            for (int i = 1; i < polyline.Count; i++)
            {
                float seg = Vector3.Distance(polyline[i - 1], polyline[i]);
                if (distance <= seg) return seg <= 0f ? polyline[i] : Vector3.Lerp(polyline[i - 1], polyline[i], distance / seg);
                distance -= seg;
            }
            return polyline[polyline.Count - 1];
        }

        static void Axes(float yawDeg, out Vector2 across, out Vector2 along)
        {
            float r = yawDeg * Mathf.Deg2Rad;
            float s = Mathf.Sin(r), c = Mathf.Cos(r);
            along = new Vector2(s, c);   // local +Z (the grave's length) in (x, z)
            across = new Vector2(c, -s); // local +X (the grave's width)
        }

        static Vector2 ToLocal(Vector2 v, Vector2 across, Vector2 along) => new(Vector2.Dot(v, across), Vector2.Dot(v, along));

        /// <summary>Liang-Barsky: does the segment pass through the box [-h, h]?</summary>
        static bool SegmentHitsBox(Vector2 a, Vector2 b, Vector2 h)
        {
            float t0 = 0f, t1 = 1f;
            var d = b - a;
            return Clip(-d.x, a.x + h.x) && Clip(d.x, h.x - a.x) && Clip(-d.y, a.y + h.y) && Clip(d.y, h.y - a.y);

            bool Clip(float p, float q)
            {
                if (Mathf.Abs(p) < 1e-9f) return q >= 0f;
                float t = q / p;
                if (p < 0f) { if (t > t1) return false; if (t > t0) t0 = t; }
                else { if (t < t0) return false; if (t < t1) t1 = t; }
                return true;
            }
        }
    }
}
