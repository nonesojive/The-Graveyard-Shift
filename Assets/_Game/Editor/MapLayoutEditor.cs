using System.Collections.Generic;
using GraveyardShift.Core.Map;
using GraveyardShift.Data;
using UnityEditor;
using UnityEngine;

namespace GraveyardShift.EditorTools
{
    /// <summary>What a map marker is.</summary>
    public enum MarkerKind
    {
        OutlineVertex, Plot, NodeSpot, Station, Gate, Landmark,
        StopPosition, TrackPoint, EarlyTrackPoint, Site,
    }

    /// <summary>One movable marker: the entry's id (district, stop or site) and an index into its list (-1 where it has none).</summary>
    public readonly struct MarkerRef
    {
        public readonly MarkerKind kind;
        public readonly string entryId;
        public readonly int index;

        public MarkerRef(MarkerKind kind, string entryId, int index)
        {
            this.kind = kind;
            this.entryId = entryId;
            this.index = index;
        }
    }

    /// <summary>
    /// Scene-view editing of a <see cref="MapLayout"/> (piece 4): every marker gets a position handle, and moving one pins its
    /// entry so the next content build keeps it. <see cref="MoveMarker"/> is the pure part and is unit-tested; the drawing is not.
    /// </summary>
    [CustomEditor(typeof(MapLayout))]
    public sealed class MapLayoutEditor : Editor
    {
        [MenuItem("Graveyard Shift/Map/Edit Layout In Scene")]
        static void SelectLayout()
        {
            var layout = AssetDatabase.LoadAssetAtPath<MapLayout>(GreyboxSetup.MapLayoutPath);
            if (layout == null) layout = MapLayoutDefaults.Write();
            Selection.activeObject = layout;
            EditorGUIUtility.PingObject(layout);
            SceneView.RepaintAll();
        }

        /// <summary>
        /// Two outline vertices this close (on XZ) are one shared corner: dragging one moves the other. The same tolerance as
        /// <see cref="OutlineFences.SharedEdges"/>, so a border the fences treat as shared stays shared after a drag.
        /// </summary>
        public const float SharedVertexReach = 0.5f;

        /// <summary>
        /// Moves one marker to <paramref name="to"/> and pins its entry. Outline vertices take x and z only, and every other
        /// district's vertex within <see cref="SharedVertexReach"/> of the dragged one's old place moves by the same amount
        /// (its district is pinned too), so a border two districts share is not torn open. Nothing else changes.
        /// </summary>
        public static void MoveMarker(MapLayout layout, MarkerRef marker, Vector3 to)
        {
            switch (marker.kind)
            {
                case MarkerKind.Site:
                {
                    var s = layout.Site(marker.entryId);
                    s.position = to;
                    s.pinned = true;
                    return;
                }
                case MarkerKind.StopPosition:
                case MarkerKind.TrackPoint:
                case MarkerKind.EarlyTrackPoint:
                {
                    var s = layout.Stop(marker.entryId);
                    if (marker.kind == MarkerKind.StopPosition) s.position = to;
                    else if (marker.kind == MarkerKind.TrackPoint) s.track[marker.index] = to;
                    else s.earlyTrack[marker.index] = to;
                    s.pinned = true;
                    return;
                }
            }

            var d = layout.District(marker.entryId);
            switch (marker.kind)
            {
                case MarkerKind.OutlineVertex:
                {
                    var from = d.outline[marker.index];
                    var delta = new Vector2(to.x, to.z) - from;
                    d.outline[marker.index] = from + delta;
                    foreach (var other in layout.districts)
                    {
                        if (other == d) continue;
                        for (var i = 0; i < other.outline.Count; i++)
                        {
                            if (Vector2.Distance(other.outline[i], from) > SharedVertexReach) continue;
                            other.outline[i] += delta;
                            other.pinned = true;
                        }
                    }
                    break;
                }
                case MarkerKind.Plot:
                {
                    var p = d.plots[marker.index];
                    p.position = to;
                    d.plots[marker.index] = p;
                    break;
                }
                case MarkerKind.NodeSpot: d.nodeSpots[marker.index] = to; break;
                case MarkerKind.Station:
                {
                    var st = d.stations[marker.index];
                    st.position = to;
                    d.stations[marker.index] = st;
                    break;
                }
                case MarkerKind.Gate: d.gate = to; break;
                case MarkerKind.Landmark: d.landmark = to; break;
            }
            d.pinned = true;
        }

        // One colour per kind.
        static readonly Color OutlineColour = new(0.9f, 0.9f, 0.9f), PlotColour = new(0.4f, 0.8f, 0.4f),
            NodeColour = new(0.9f, 0.7f, 0.3f), StationColour = new(0.9f, 0.5f, 0.2f), GateColour = new(0.3f, 0.7f, 1f),
            LandmarkColour = new(0.8f, 0.4f, 0.9f), StopColour = new(1f, 0.9f, 0.2f), TrackColour = new(0.9f, 0.8f, 0.5f),
            EarlyTrackColour = new(0.6f, 0.9f, 0.9f), SiteColour = new(1f, 0.4f, 0.4f);

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            EditorGUILayout.Space();
            EditorGUILayout.HelpBox("Select this asset and drag the handles in the Scene view. A moved marker pins its district, stop or site, so a content rebuild keeps it. Dragging a corner two districts share moves both; problems after an edit are logged as warnings.", MessageType.Info);
            if (GUILayout.Button("Rebuild scene from layout")) GreyboxSetup.BuildGreyboxScene();
        }

        void OnSceneGUI()
        {
            var layout = (MapLayout)target;
            foreach (var d in layout.districts)
            {
                DrawOutline(d);
                Handles.color = OutlineColour;
                Handles.Label(Centre(d) + Vector3.up * 2f, d.id);
                for (var i = 0; i < d.outline.Count; i++)
                    Move(layout, new MarkerRef(MarkerKind.OutlineVertex, d.id, i), new Vector3(d.outline[i].x, d.floorY, d.outline[i].y), OutlineColour);
                var box = Footprints.Of(d.footprint);
                for (var i = 0; i < d.plots.Count; i++)
                {
                    DrawPlot(d.plots[i], box);
                    Move(layout, new MarkerRef(MarkerKind.Plot, d.id, i), d.plots[i].position, PlotColour);
                }
                for (var i = 0; i < d.nodeSpots.Count; i++) Move(layout, new MarkerRef(MarkerKind.NodeSpot, d.id, i), d.nodeSpots[i], NodeColour);
                for (var i = 0; i < d.stations.Count; i++) Move(layout, new MarkerRef(MarkerKind.Station, d.id, i), d.stations[i].position, StationColour);
                Move(layout, new MarkerRef(MarkerKind.Gate, d.id, -1), d.gate, GateColour);
                Move(layout, new MarkerRef(MarkerKind.Landmark, d.id, -1), d.landmark, LandmarkColour);
            }
            foreach (var s in layout.stops)
            {
                Handles.color = StopColour;
                Handles.Label(s.position + Vector3.up * 2f, s.id);
                Handles.color = TrackColour;
                Handles.DrawAAPolyLine(3f, s.track.ToArray());
                Handles.color = EarlyTrackColour;
                if (s.earlyTrack.Count > 1) Handles.DrawAAPolyLine(3f, s.earlyTrack.ToArray());
                Move(layout, new MarkerRef(MarkerKind.StopPosition, s.id, -1), s.position, StopColour);
                for (var i = 0; i < s.track.Count; i++) Move(layout, new MarkerRef(MarkerKind.TrackPoint, s.id, i), s.track[i], TrackColour);
                for (var i = 0; i < s.earlyTrack.Count; i++) Move(layout, new MarkerRef(MarkerKind.EarlyTrackPoint, s.id, i), s.earlyTrack[i], EarlyTrackColour);
            }
            foreach (var s in layout.sites)
            {
                Handles.color = SiteColour;
                Handles.matrix = Matrix4x4.TRS(s.position, Quaternion.Euler(0f, s.yaw, 0f), Vector3.one);
                Handles.DrawWireCube(Vector3.zero, new Vector3(s.size.x, 0.2f, s.size.y));
                Handles.matrix = Matrix4x4.identity;
                Handles.Label(s.position + Vector3.up * 2f, s.id);
                Move(layout, new MarkerRef(MarkerKind.Site, s.id, -1), s.position, SiteColour);
            }
        }

        static void DrawOutline(MapLayout.DistrictEntry d)
        {
            if (d.outline.Count < 2) return;
            var pts = new List<Vector3>(d.outline.Count + 1);
            foreach (var v in d.outline) pts.Add(new Vector3(v.x, d.floorY, v.y));
            pts.Add(pts[0]);
            Handles.color = OutlineColour;
            Handles.DrawAAPolyLine(3f, pts.ToArray());
        }

        static void DrawPlot(MapLayout.PlotSpot p, Vector2 size)
        {
            Handles.color = PlotColour;
            Handles.matrix = Matrix4x4.TRS(p.position, Quaternion.Euler(0f, p.yaw, 0f), Vector3.one);
            Handles.DrawWireCube(Vector3.zero, new Vector3(size.x, 0.1f, size.y));
            Handles.matrix = Matrix4x4.identity;
        }

        static Vector3 Centre(MapLayout.DistrictEntry d)
        {
            if (d.outline.Count == 0) return d.gate;
            var sum = Vector2.zero;
            foreach (var v in d.outline) sum += v;
            sum /= d.outline.Count;
            return new Vector3(sum.x, d.floorY, sum.y);
        }

        /// <summary>One position handle; a drag records an undo, moves the marker (pinning its entry) and marks the asset dirty.</summary>
        static void Move(MapLayout layout, MarkerRef marker, Vector3 at, Color colour)
        {
            Handles.color = colour;
            Handles.DrawSolidDisc(at, Vector3.up, HandleUtility.GetHandleSize(at) * 0.08f);
            EditorGUI.BeginChangeCheck();
            var to = Handles.PositionHandle(at, Quaternion.identity);
            if (!EditorGUI.EndChangeCheck()) return;
            Undo.RecordObject(layout, "Move map marker");
            MoveMarker(layout, marker, to);
            EditorUtility.SetDirty(layout);
            foreach (var problem in Problems(layout))
                Debug.LogWarning($"[MapLayout] after moving {marker.kind} of {marker.entryId}: {problem}", layout); // loc-ok
        }

        /// <summary>
        /// Every <see cref="LayoutChecks"/> problem with the layout (empty when clean): run after each edit, so a drag that
        /// puts a plot outside its outline, overlaps two outlines or moves a gate off its edge says so at once.
        /// </summary>
        public static List<string> Problems(MapLayout layout)
        {
            var all = new List<string>();
            all.AddRange(LayoutChecks.PlotsOutsideOutline(layout));
            all.AddRange(LayoutChecks.OverlappingPlots(layout));
            all.AddRange(LayoutChecks.OverlappingOutlines(layout));
            all.AddRange(LayoutChecks.SpotsOutsideOutline(layout));
            all.AddRange(LayoutChecks.BrokenTracks(layout));
            all.AddRange(LayoutChecks.GatesOffOutline(layout));
            all.AddRange(LayoutChecks.PlotsOnTracks(layout));
            var frame = layout.Site("PortalFrame");
            if (frame != null) all.AddRange(LayoutChecks.GatesInside(layout.districts, frame));
            return all;
        }
    }
}
