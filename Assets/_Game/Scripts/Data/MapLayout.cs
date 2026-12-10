using System;
using System.Collections.Generic;
using UnityEngine;

namespace GraveyardShift.Data
{
    /// <summary>The size class of a grave plot (also what a district's plots are laid out for).</summary>
    public enum Footprint { Shallow, Plain, Family, Crypt, Mausoleum }

    /// <summary>Plot footprints in metres: x is across the grave, y along it, including the dug pile and a lane.</summary>
    public static class Footprints
    {
        public static Vector2 Of(Footprint f) => f switch
        {
            Footprint.Shallow => new Vector2(2.6f, 3.0f),
            Footprint.Plain => new Vector2(2.8f, 4.0f),
            Footprint.Family => new Vector2(3.3f, 4.0f),
            Footprint.Crypt => new Vector2(3f, 4f),
            Footprint.Mausoleum => new Vector2(6f, 7f),
            _ => new Vector2(2.6f, 3.0f),
        };
    }

    /// <summary>Where a cart stop's load goes.</summary>
    public enum CartDestination { Portal, Depot }

    /// <summary>
    /// The map's saved layout (piece 4): district outlines, plots, node spots, stations, cart stops and tracks, and the
    /// fixed sites. The content build writes it; the owner can hand-edit it and tick <c>pinned</c> on an entry to keep it
    /// through the next build. <see cref="Merge"/> is plain C# (no AssetDatabase) so it can be tested.
    /// Axes: +X east, +Z north, the yard's centre at the origin.
    /// </summary>
    public sealed class MapLayout : ScriptableObject
    {
        [Serializable]
        public struct PlotSpot
        {
            public Vector3 position;
            public float yaw;
        }

        [Serializable]
        public struct StationSpot
        {
            public string stationId;
            public Vector3 position;
            public float yaw;
        }

        /// <summary>A mud path through a grave field: a polyline on its floor and its width.</summary>
        [Serializable]
        public class PathEntry
        {
            public List<Vector2> points = new();
            public float width;
        }

        /// <summary>A part of a district on a higher floor of its own (the Family Terraces' ledges).</summary>
        [Serializable]
        public class LedgeEntry
        {
            public float floorY;
            public List<Vector2> outline = new();
        }

        [Serializable]
        public class DistrictEntry
        {
            public string id;
            public DistrictKind kind;
            public Footprint footprint;
            public List<Vector2> outline = new();
            public float floorY;
            public Vector3 gate;
            public float gateYaw;
            public Vector3 landmark;
            public List<PlotSpot> plots = new();
            public List<Vector3> nodeSpots = new();
            public List<StationSpot> stations = new();
            public string cartStop;
            /// <summary>Mud paths (grave fields; painted into the ground map).</summary>
            public List<PathEntry> paths = new();
            /// <summary>Puddles: (x, floor y, z, radius).</summary>
            public List<Vector4> puddles = new();
            /// <summary>Points on shared sides where a passage opens once both districts are, even between floors (a ramp stands there).</summary>
            public List<Vector2> backWays = new();
            /// <summary>A raised mound for the landmark (x, z) and its radius; 0 = none.</summary>
            public Vector2 rise;
            public float riseRadius;
            /// <summary>Higher floors inside the outline; where one meets the outline, both have a vertex.</summary>
            public List<LedgeEntry> ledges = new();
            public bool pinned;

            /// <summary>The floor height at (x, z): its ledge's, else the district's.</summary>
            public float FloorAt(Vector2 at)
            {
                foreach (var l in ledges) if (Core.Map.Outline.Contains(l.outline, at)) return l.floorY;
                return floorY;
            }

            /// <summary>The floor height along the outline at <paramref name="at"/> (a point on it).</summary>
            public float EdgeFloor(Vector2 at)
            {
                foreach (var l in ledges)
                    for (int i = 0, j = l.outline.Count - 1; i < l.outline.Count; j = i++)
                    {
                        var ab = l.outline[i] - l.outline[j];
                        float t = Mathf.Clamp01(Vector2.Dot(at - l.outline[j], ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
                        if (Vector2.Distance(at, l.outline[j] + ab * t) < 0.1f) return l.floorY;
                    }
                return floorY;
            }
        }

        /// <summary><c>track[0]</c> is the stop; the last point is where it tips. <c>earlyTrack</c> (Depot stops only) runs from the stop to the EastDrop site.</summary>
        [Serializable]
        public class StopEntry
        {
            public string id;
            public Vector3 position;
            public float yaw;
            public CartDestination destination;
            public List<Vector3> track = new();
            public List<Vector3> earlyTrack = new();
            public List<string> serves = new();
            public bool pinned;
        }

        /// <summary>Fixed places: Portal, Crypt, Depot, EastDrop, RowLane, YardTree.</summary>
        [Serializable]
        public class SiteEntry
        {
            public string id;
            public Vector3 position;
            public float yaw;
            public Vector2 size;
            public bool pinned;
        }

        public List<DistrictEntry> districts = new();
        public List<StopEntry> stops = new();
        public List<SiteEntry> sites = new();

        public DistrictEntry District(string id) => Find(districts, id, e => e.id);
        public StopEntry Stop(string id) => Find(stops, id, e => e.id);
        public SiteEntry Site(string id) => Find(sites, id, e => e.id);

        static T Find<T>(List<T> list, string id, Func<T, string> idOf) where T : class
        {
            foreach (var e in list)
                if (idOf(e) == id) return e;
            return null;
        }

        /// <summary>
        /// Replaces every unpinned entry with the generated one and keeps the pinned ones whose id is generated. A pinned
        /// entry whose id is not generated is dropped and listed in <paramref name="orphans"/>. Districts, stops and sites merge
        /// separately, each by id, and the order follows <paramref name="generated"/>.
        /// </summary>
        public void Merge(MapLayout generated, out List<string> orphans)
        {
            orphans = new List<string>();
            districts = MergeList(districts, generated.districts, e => e.id, e => e.pinned, orphans);
            stops = MergeList(stops, generated.stops, e => e.id, e => e.pinned, orphans);
            sites = MergeList(sites, generated.sites, e => e.id, e => e.pinned, orphans);
        }

        static List<T> MergeList<T>(List<T> current, List<T> generated, Func<T, string> idOf, Func<T, bool> pinnedOf, List<string> orphans)
            where T : class
        {
            var pinned = new Dictionary<string, T>();
            foreach (var e in current)
                if (pinnedOf(e) && !pinned.ContainsKey(idOf(e))) pinned[idOf(e)] = e;

            var generatedIds = new HashSet<string>();
            foreach (var g in generated) generatedIds.Add(idOf(g));
            foreach (var kv in pinned)
                if (!generatedIds.Contains(kv.Key)) orphans.Add(kv.Key);

            var result = new List<T>(generated.Count);
            foreach (var g in generated)
                result.Add(pinned.TryGetValue(idOf(g), out var keep) ? keep : g);
            return result;
        }
    }
}
