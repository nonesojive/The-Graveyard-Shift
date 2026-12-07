using System.Collections.Generic;
using GraveyardShift.Data;
using UnityEngine;

namespace GraveyardShift.Core.Map
{
    /// <summary>
    /// Checks on a map layout (piece 4). Each returns one human-readable line per problem and an empty list when the
    /// layout is clean. They take plain lists of entries, so they run without the asset; each has a
    /// <see cref="MapLayout"/> overload. Geometry is 2D on XZ (<see cref="Outline"/>).
    /// </summary>
    public static class LayoutChecks
    {
        /// <summary>A track's first point must be this close to its stop.</summary>
        public const float TrackStartReach = 0.5f;
        /// <summary>No track segment may be longer than this (a longer one is a missing point, not a straight run).</summary>
        public const float MaxSegment = 60f;

        /// <summary>Every plot whose footprint (its district's <see cref="Footprint"/>) does not lie wholly inside its district's outline.</summary>
        public static List<string> PlotsOutsideOutline(IReadOnlyList<MapLayout.DistrictEntry> districts)
        {
            var problems = new List<string>();
            foreach (var d in districts)
            {
                var size = Footprints.Of(d.footprint);
                for (int i = 0; i < d.plots.Count; i++)
                    if (!Outline.BoxInside(d.outline, Flat(d.plots[i].position), size, d.plots[i].yaw))
                        problems.Add($"{d.id} plot {i} at {Flat(d.plots[i].position)} does not fit inside its outline"); // loc-ok
            }
            return problems;
        }

        public static List<string> PlotsOutsideOutline(MapLayout layout) => PlotsOutsideOutline(layout.districts);

        /// <summary>Every pair of plots, across all districts (the yard included), whose footprints share area.</summary>
        public static List<string> OverlappingPlots(IReadOnlyList<MapLayout.DistrictEntry> districts)
        {
            var all = new List<(string name, Vector2 centre, Vector2 size, float yaw)>();
            foreach (var d in districts)
            {
                var size = Footprints.Of(d.footprint);
                for (int i = 0; i < d.plots.Count; i++)
                    all.Add(($"{d.id} plot {i}", Flat(d.plots[i].position), size, d.plots[i].yaw));
            }
            var problems = new List<string>();
            for (int i = 0; i < all.Count; i++)
                for (int j = i + 1; j < all.Count; j++)
                    if (Outline.BoxesOverlap(all[i].centre, all[i].size, all[i].yaw, all[j].centre, all[j].size, all[j].yaw))
                        problems.Add($"{all[i].name} overlaps {all[j].name}"); // loc-ok
            return problems;
        }

        public static List<string> OverlappingPlots(MapLayout layout) => OverlappingPlots(layout.districts);

        /// <summary>Every pair of district outlines that share area. Touching (a shared edge, a later passage) is fine.</summary>
        public static List<string> OverlappingOutlines(IReadOnlyList<MapLayout.DistrictEntry> districts)
        {
            var problems = new List<string>();
            for (int i = 0; i < districts.Count; i++)
                for (int j = i + 1; j < districts.Count; j++)
                    if (PolygonsOverlap(districts[i].outline, districts[j].outline))
                        problems.Add($"{districts[i].id} overlaps {districts[j].id}"); // loc-ok
            return problems;
        }

        public static List<string> OverlappingOutlines(MapLayout layout) => OverlappingOutlines(layout.districts);

        /// <summary>Every node spot and station spot that is not inside its district's outline.</summary>
        public static List<string> SpotsOutsideOutline(IReadOnlyList<MapLayout.DistrictEntry> districts)
        {
            var problems = new List<string>();
            foreach (var d in districts)
            {
                for (int i = 0; i < d.nodeSpots.Count; i++)
                    if (!Outline.Contains(d.outline, Flat(d.nodeSpots[i])))
                        problems.Add($"{d.id} node spot {i} at {Flat(d.nodeSpots[i])} is outside its outline"); // loc-ok
                foreach (var s in d.stations)
                    if (!Outline.Contains(d.outline, Flat(s.position)))
                        problems.Add($"{d.id} station {s.stationId} at {Flat(s.position)} is outside its outline"); // loc-ok
            }
            return problems;
        }

        public static List<string> SpotsOutsideOutline(MapLayout layout) => SpotsOutsideOutline(layout.districts);

        /// <summary>
        /// Every track (and early branch, when a stop has one) that has fewer than 2 points, does not start within
        /// <see cref="TrackStartReach"/> of its stop, or has a segment longer than <see cref="MaxSegment"/>.
        /// </summary>
        public static List<string> BrokenTracks(IReadOnlyList<MapLayout.StopEntry> stops)
        {
            var problems = new List<string>();
            foreach (var s in stops)
            {
                CheckTrack(s, s.track, "track", problems);
                if (s.earlyTrack != null && s.earlyTrack.Count > 0) CheckTrack(s, s.earlyTrack, "early track", problems);
            }
            return problems;
        }

        public static List<string> BrokenTracks(MapLayout layout) => BrokenTracks(layout.stops);

        /// <summary>Every district whose gate is not on its outline (within <see cref="GateOnEdge"/>).</summary>
        public static List<string> GatesOffOutline(IReadOnlyList<MapLayout.DistrictEntry> districts)
        {
            var problems = new List<string>();
            foreach (var d in districts)
            {
                float best = float.MaxValue;
                var g = Flat(d.gate);
                for (int i = 0, j = d.outline.Count - 1; i < d.outline.Count; j = i++)
                    best = Mathf.Min(best, DistanceToSegment(g, d.outline[j], d.outline[i]));
                if (best > GateOnEdge) problems.Add($"{d.id}'s gate at {g} is {best:0.00} m off its outline"); // loc-ok
            }
            return problems;
        }

        public static List<string> GatesOffOutline(MapLayout layout) => GatesOffOutline(layout.districts);

        /// <summary>Every district gate inside the site's box (for the portal frame: nobody can walk there).</summary>
        public static List<string> GatesInside(IReadOnlyList<MapLayout.DistrictEntry> districts, MapLayout.SiteEntry site)
        {
            var problems = new List<string>();
            foreach (var d in districts)
                if (SiteContains(site, d.gate)) problems.Add($"{d.id}'s gate is inside {site.id}"); // loc-ok
            return problems;
        }

        /// <summary>
        /// Every plot whose footprint comes within <paramref name="clearance"/> of a cart track or early branch (the track
        /// is walked in 0.25 m steps against the footprint grown by the clearance).
        /// </summary>
        public static List<string> PlotsOnTracks(IReadOnlyList<MapLayout.DistrictEntry> districts, IReadOnlyList<MapLayout.StopEntry> stops, float clearance = 1f)
        {
            var problems = new List<string>();
            foreach (var d in districts)
            {
                var size = Footprints.Of(d.footprint) + Vector2.one * (2f * clearance);
                for (int i = 0; i < d.plots.Count; i++)
                    foreach (var s in stops)
                        if (TrackHitsBox(s.track, d.plots[i], size) || TrackHitsBox(s.earlyTrack, d.plots[i], size))
                        {
                            problems.Add($"{d.id} plot {i} is within {clearance} m of {s.id}'s track"); // loc-ok
                            break;
                        }
            }
            return problems;
        }

        public static List<string> PlotsOnTracks(MapLayout layout, float clearance = 1f) => PlotsOnTracks(layout.districts, layout.stops, clearance);

        /// <summary>True when <paramref name="p"/> (on XZ) is inside the site's box (size = across, along, turned by its yaw).</summary>
        public static bool SiteContains(MapLayout.SiteEntry site, Vector3 p) => InBox(Flat(site.position), site.size, site.yaw, Flat(p));

        const float GateOnEdge = 0.05f;

        static bool TrackHitsBox(List<Vector3> track, MapLayout.PlotSpot plot, Vector2 size)
        {
            if (track == null) return false;
            var c = Flat(plot.position);
            for (int i = 1; i < track.Count; i++)
            {
                Vector2 a = Flat(track[i - 1]), b = Flat(track[i]);
                int steps = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(a, b) / 0.25f));
                for (int k = 0; k <= steps; k++)
                    if (InBox(c, size, plot.yaw, Vector2.Lerp(a, b, k / (float)steps))) return true;
            }
            return false;
        }

        static bool InBox(Vector2 centre, Vector2 size, float yawDeg, Vector2 p)
        {
            float r = yawDeg * Mathf.Deg2Rad;
            var along = new Vector2(Mathf.Sin(r), Mathf.Cos(r));
            var across = new Vector2(Mathf.Cos(r), -Mathf.Sin(r));
            var d = p - centre;
            return Mathf.Abs(Vector2.Dot(d, across)) < size.x * 0.5f && Mathf.Abs(Vector2.Dot(d, along)) < size.y * 0.5f;
        }

        static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
            return Vector2.Distance(p, a + ab * t);
        }

        static void CheckTrack(MapLayout.StopEntry s, List<Vector3> track, string what, List<string> problems)
        {
            if (track == null || track.Count < 2)
            {
                problems.Add($"{s.id}'s {what} has fewer than 2 points"); // loc-ok
                return;
            }
            float away = Vector3.Distance(track[0], s.position);
            if (away > TrackStartReach) problems.Add($"{s.id}'s {what} starts {away:0.0} m from its stop"); // loc-ok
            for (int i = 1; i < track.Count; i++)
            {
                float seg = Vector3.Distance(track[i - 1], track[i]);
                if (seg > MaxSegment) problems.Add($"{s.id}'s {what} segment {i} is {seg:0.0} m long"); // loc-ok
            }
        }

        // ───────────── polygon overlap ─────────────

        const float Nudge = 0.01f;

        /// <summary>
        /// True when the polygons share area: an edge of one properly crosses an edge of the other, or a point just
        /// inside one polygon (each edge's midpoint and each corner, nudged inward) lies inside the other.
        /// </summary>
        static bool PolygonsOverlap(IReadOnlyList<Vector2> a, IReadOnlyList<Vector2> b)
        {
            if (a.Count < 3 || b.Count < 3) return false;
            for (int i = 0, pi = a.Count - 1; i < a.Count; pi = i++)
                for (int j = 0, pj = b.Count - 1; j < b.Count; pj = j++)
                    if (ProperlyCross(a[pi], a[i], b[pj], b[j])) return true;
            return InsidePointsHit(a, b) || InsidePointsHit(b, a);
        }

        static bool InsidePointsHit(IReadOnlyList<Vector2> from, IReadOnlyList<Vector2> into)
        {
            float sign = SignedArea(from) >= 0f ? 1f : -1f; // counter-clockwise: the inside is on the left of each edge
            for (int i = 0, p = from.Count - 1; i < from.Count; p = i++)
            {
                var d = (from[i] - from[p]).normalized;
                var inward = new Vector2(-d.y, d.x) * sign;
                if (Outline.Contains(into, (from[p] + from[i]) * 0.5f + inward * Nudge)) return true;
                var next = from[(i + 1) % from.Count];
                var d2 = (next - from[i]).normalized;
                var corner = from[i] + (inward + new Vector2(-d2.y, d2.x) * sign).normalized * Nudge;
                if (Outline.Contains(from, corner) && Outline.Contains(into, corner)) return true;
            }
            return false;
        }

        static float SignedArea(IReadOnlyList<Vector2> poly)
        {
            float area = 0f;
            for (int i = 0, p = poly.Count - 1; i < poly.Count; p = i++) area += poly[p].x * poly[i].y - poly[i].x * poly[p].y;
            return area * 0.5f;
        }

        static bool ProperlyCross(Vector2 p1, Vector2 p2, Vector2 q1, Vector2 q2)
        {
            float d1 = Cross(q2 - q1, p1 - q1), d2 = Cross(q2 - q1, p2 - q1);
            float d3 = Cross(p2 - p1, q1 - p1), d4 = Cross(p2 - p1, q2 - p1);
            const float e = 1e-4f;
            return ((d1 > e && d2 < -e) || (d1 < -e && d2 > e)) && ((d3 > e && d4 < -e) || (d3 < -e && d4 > e));
        }

        static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        static Vector2 Flat(Vector3 v) => new(v.x, v.z);
    }
}
