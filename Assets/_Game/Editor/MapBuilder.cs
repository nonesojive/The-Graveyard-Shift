using System.Collections.Generic;
using GraveyardShift.Core.Map;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Districts;
using GraveyardShift.Gameplay.Rendering;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace GraveyardShift.EditorTools
{
    /// <summary>
    /// Builds the piece 4 map round the yard core from the <see cref="MapLayout"/> (Task 9), under <c>Graveyard/Map</c>
    /// (baked into the NavMesh, since the surface collects the Graveyard's children):
    /// <list type="bullet">
    /// <item><c>Ground</c>: a slab per district (its outline, ear-clipped, at its floor height; forest and mine floors in
    /// their own materials) and the walkways (the forecourt behind the portal, the east road and its spur), every renderer
    /// through <see cref="GroundCutout"/>;</item>
    /// <item><c>Terraces</c>: the stone sides of the raised districts and a ramp down from each raised gate;</item>
    /// <item><c>Districts/District_&lt;id&gt;</c>: the <see cref="District"/> (plots in layout order, node spots nearest the gate
    /// first) and its landmark under <c>Dressing</c>;</item>
    /// <item>the depot and east drop pads (the <see cref="Gameplay.Carts.Depot"/> on the depot's), the cart rails (no
    /// colliders; one merged mesh per set of stops sharing it, so a stop's rails can be greyed while it is locked), a
    /// <see cref="Gameplay.Carts.CartStop"/> and its <see cref="Gameplay.Carts.GhostCart"/> per layout stop under
    /// <c>Carts</c> (no colliders, no lights), the mountain east of the mine and the map's edge blockers.</item>
    /// </list>
    /// Outside <c>Graveyard</c> (never baked): <c>OuterGround</c>, bare earth round everything, and the instanced forest
    /// backdrop (<see cref="InstancedBackdrop"/>). The yard core is posed by <see cref="CoreRotation"/> and
    /// <see cref="CorePosition"/>: turned -90 degrees about Y, so its local +Z (toward the portal) points west.
    /// </summary>
    public static class MapBuilder
    {
        /// <summary>The yard core's turn: local +Z (the portal) to world -X (west), local +X to world +Z.</summary>
        public static readonly Quaternion CoreRotation = Quaternion.Euler(0f, -90f, 0f);

        /// <summary>Where the core goes so its deposit point (local z <paramref name="portalLocalZ"/>) lands on the layout's Portal site.</summary>
        public static Vector3 CorePosition(MapLayout layout, float portalLocalZ)
        {
            var site = layout != null ? layout.Site("Portal") : null;
            var portal = site != null ? site.position : new Vector3(-15f, 0f, 0f);
            return portal - CoreRotation * new Vector3(0f, 0f, portalLocalZ);
        }

        /// <summary>The crypt's half-length argument for <see cref="CryptWorkshop"/> that puts its door on the layout's Crypt site.</summary>
        public static float CryptHalfLength(MapLayout layout, Vector3 corePosition)
        {
            var site = layout != null ? layout.Site("Crypt") : null;
            var crypt = site != null ? site.position : new Vector3(17f, 0f, 0f);
            float frontLocal = (Quaternion.Inverse(CoreRotation) * (crypt - corePosition)).z;
            return CryptWorkshop.CryptFrontZ(0f) - frontLocal;
        }

        // ───────────────────────────── geometry ─────────────────────────────

        public static Rect BoundsOf(IReadOnlyList<Vector2> o)
        {
            if (o == null || o.Count == 0) return default;
            float x0 = o[0].x, x1 = o[0].x, z0 = o[0].y, z1 = o[0].y;
            foreach (var p in o) { x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x); z0 = Mathf.Min(z0, p.y); z1 = Mathf.Max(z1, p.y); }
            return Rect.MinMaxRect(x0, z0, x1, z1);
        }

        /// <summary>The axis-aligned bounds of a box <paramref name="size"/> (x across, y along +Z) turned by <paramref name="yaw"/>.</summary>
        public static Rect BoxBounds(Vector3 centre, Vector2 size, float yaw)
        {
            float r = yaw * Mathf.Deg2Rad, c = Mathf.Abs(Mathf.Cos(r)), s = Mathf.Abs(Mathf.Sin(r));
            float hx = (size.x * c + size.y * s) * 0.5f, hz = (size.x * s + size.y * c) * 0.5f;
            return Rect.MinMaxRect(centre.x - hx, centre.z - hz, centre.x + hx, centre.z + hz);
        }

        public static float Area(IReadOnlyList<Vector2> o) => Mathf.Abs(SignedArea(o));

        static float SignedArea(IReadOnlyList<Vector2> o)
        {
            float a = 0f;
            for (int i = 0; i < o.Count; i++)
            {
                Vector2 p = o[i], q = o[(i + 1) % o.Count];
                a += p.x * q.y - q.x * p.y;
            }
            return a * 0.5f;
        }

        public static float Perimeter(IReadOnlyList<Vector2> o)
        {
            float l = 0f;
            for (int i = 0; i < o.Count; i++) l += Vector2.Distance(o[i], o[(i + 1) % o.Count]);
            return l;
        }

        /// <summary>The world-space bounds of a rect in a transform's local XZ.</summary>
        public static Rect WorldRect(Matrix4x4 m, Rect local)
        {
            float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue;
            foreach (var c in new[] { new Vector3(local.xMin, 0f, local.yMin), new Vector3(local.xMax, 0f, local.yMin),
                         new Vector3(local.xMin, 0f, local.yMax), new Vector3(local.xMax, 0f, local.yMax) })
            {
                var w = m.MultiplyPoint3x4(c);
                x0 = Mathf.Min(x0, w.x); x1 = Mathf.Max(x1, w.x); z0 = Mathf.Min(z0, w.z); z1 = Mathf.Max(z1, w.z);
            }
            return Rect.MinMaxRect(x0, z0, x1, z1);
        }

        /// <summary>Everything the layout covers: every outline, site and track.</summary>
        public static Rect LayoutBounds(MapLayout layout)
        {
            if (layout == null) return Rect.MinMaxRect(-170f, -100f, 180f, 100f);
            var r = Rect.MinMaxRect(-20f, -16f, 20f, 16f);
            void Add(float x, float z) => r = Rect.MinMaxRect(Mathf.Min(r.xMin, x), Mathf.Min(r.yMin, z), Mathf.Max(r.xMax, x), Mathf.Max(r.yMax, z));
            foreach (var e in layout.districts) foreach (var p in e.outline) Add(p.x, p.y);
            foreach (var s in layout.stops) foreach (var p in s.track) Add(p.x, p.z);
            foreach (var s in layout.sites) Add(s.position.x, s.position.z);
            return r;
        }

        /// <summary>
        /// The walkways at y 0 outside every district: the forecourt round the portal's tomb (to the yard's west edge), the east road from the yard to the mine, its spur north to the thicket's gate (as far as the Hollow Grove), and
        /// the row's lane (painted as path only: the row's own slabs are its ground).
        /// </summary>
        public static List<(string name, Rect rect, bool path, bool slab)> Walkways(MapLayout layout)
        {
            var list = new List<(string, Rect, bool, bool)>();
            var fore = layout != null ? layout.Site("Forecourt") : null;
            var foreRect = fore != null ? BoxBounds(fore.position, fore.size, fore.yaw) : Rect.MinMaxRect(-40f, -15f, -19.5f, 15f);
            // On to the yard core's ground (its west end is at x -18.5).
            list.Add(("Forecourt", Rect.MinMaxRect(foreRect.xMin, foreRect.yMin, YardEastWestEdge.x, foreRect.yMax), true, true));
            var mine = layout != null ? layout.District("OldMineEntrance") : null;
            float roadEnd = mine != null ? BoundsOf(mine.outline).xMin : 128f;
            list.Add(("Road", Rect.MinMaxRect(YardEastWestEdge.y, -4f, roadEnd, 4f), true, true));
            var grove = layout != null ? layout.District("HollowGrove") : null;
            float spurEnd = grove != null ? BoundsOf(grove.outline).xMin : 30f;
            list.Add(("Spur", Rect.MinMaxRect(YardEastWestEdge.y, 4f, spurEnd, 20f), false, true));
            var lane = layout != null ? layout.Site("RowLane") : null;
            if (lane != null) list.Add(("Lane", BoxBounds(lane.position, lane.size, lane.yaw), true, false));
            return list;
        }

        /// <summary>
        /// The forecourt's own fences, its two west corners: from the neighbours' fence corners (the Drowned Acre's and the
        /// South Field's) to the crypt street's. Its long sides are those neighbours' own fences (the south's as far as the South Field's corner).
        /// </summary>
        public static List<(Vector2 a, Vector2 b)> ForecourtFences(MapLayout layout)
        {
            var list = new List<(Vector2, Vector2)>();
            var fore = layout != null ? layout.Site("Forecourt") : null;
            if (fore == null) return list;
            var r = BoxBounds(fore.position, fore.size, fore.yaw);
            Vector2 north = new(-38f, r.yMax), south = new(-20f, r.yMin); // where the Potter's Field's and the South Field's yard-side fences end
            const float lane = 7f, cut = 3f;                              // the crypt street's fence stands this far either side of its gate
            list.Add((north, new Vector2(r.xMin, r.yMax - cut)));
            list.Add((new Vector2(r.xMin, r.yMax - cut), new Vector2(r.xMin, lane)));
            list.Add((south, new Vector2(r.xMin + 2f, r.yMin)));
            list.Add((new Vector2(r.xMin + 2f, r.yMin), new Vector2(r.xMin, r.yMin + cut)));
            list.Add((new Vector2(r.xMin, r.yMin + cut), new Vector2(r.xMin, -lane)));
            return list;
        }

        /// <summary>The yard core's ground in world x: its west end (behind the portal) and its east end (the crypt side).</summary>
        static Vector2 YardEastWestEdge = new(-18.5f, 17.5f);

        // ───────────────────────────── the build ─────────────────────────────

        public sealed class Result
        {
            public Transform Map;
            public Transform Districts;
            public readonly Dictionary<string, District> ById = new();
        }

        /// <summary>Builds the map under <paramref name="graveyard"/> (identity transform). <paramref name="yardWorld"/> is the yard core's ground in world XZ.</summary>
        public static Result Build(Transform graveyard, MapLayout layout, Rect yardWorld)
        {
            YardEastWestEdge = new Vector2(yardWorld.xMin, yardWorld.xMax);
            var result = new Result();
            var map = new GameObject("Map").transform;
            map.SetParent(graveyard, false);
            result.Map = map;
            var ground = Child(map, "Ground");
            var terraces = Child(map, "Terraces");
            var districts = Child(map, "Districts");
            result.Districts = districts;

            var mats = DistrictKit.Materials();
            var toonGround = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Art/Materials/M_Toon_Ground.mat");
            GroundCutout.MarkGround(toonGround);
            GroundCutout.MarkGround(mats.forest);
            GroundCutout.MarkGround(mats.mine);
            var terraceStone = Atmosphere.StoneMaterial("M_Toon_TerraceStone", "#3D3B55");

            for (int i = 0; i < layout.districts.Count; i++)
            {
                var e = layout.districts[i];
                if (e.id == "StartYard" || e.outline == null || e.outline.Count < 3) continue;
                var mat = e.kind == DistrictKind.Forest ? mats.forest : e.kind == DistrictKind.Mine ? mats.mine : toonGround;
                if (e.id == "ChapelRuin")
                {
                    Slab(ground, "Slab_" + e.id, ChapelGreybox.FloorPieces(e.outline), e.floorY, GroundCutout.FloorGround(mat, e.floorY));
                    var c = ChapelGreybox.Crypt;
                    var crypt = new List<Vector2> { new(c.xMin, c.yMin), new(ChapelGreybox.Stairs.xMin, c.yMin), new(ChapelGreybox.Stairs.xMin, c.yMax), new(c.xMin, c.yMax) };
                    Slab(ground, "Slab_ChapelCrypt", crypt, ChapelGreybox.CryptFloor, GroundCutout.FloorGround(mat, ChapelGreybox.CryptFloor));
                }
                else if (e.id == "FamilyTerraces")
                {
                    Slab(ground, "Slab_" + e.id, TerraceGreybox.BottomFloor(), e.floorY, GroundCutout.FloorGround(mat, e.floorY));
                    Slab(ground, "Slab_TerraceMiddle", TerraceGreybox.MiddleFloor(), TerraceGreybox.Middle, GroundCutout.FloorGround(mat, TerraceGreybox.Middle));
                    Slab(ground, "Slab_TerraceTop", TerraceGreybox.TopFloor(), TerraceGreybox.Top, GroundCutout.FloorGround(mat, TerraceGreybox.Top));
                }
                else Slab(ground, "Slab_" + e.id, e.outline, e.floorY, GroundCutout.FloorGround(mat, e.floorY));
                if (e.floorY > 0.01f) TerraceSides(terraces, layout, e, terraceStone);
                if (e.floorY > 0.01f) Ramp(terraces, layout, e, terraceStone);
                if (e.floorY < -0.01f) Banks(terraces, layout, e, terraceStone);
                if (e.id == "ProductionYard") ProductionGreybox.DockAndRamps(terraces, e, terraceStone);
                else if (e.floorY < -0.01f && e.gate.y > e.floorY + 0.05f) SunkenRamp(terraces, e, terraceStone);
                result.ById[e.id] = DistrictRoot(districts, layout, e);
            }
            foreach (var (name, rect, _, slab) in Walkways(layout))
                if (slab) Slab(ground, "Walk_" + name, new List<Vector2> { new(rect.xMin, rect.yMin), new(rect.xMax, rect.yMin), new(rect.xMax, rect.yMax), new(rect.xMin, rect.yMax) }, 0f, toonGround);

            var props = Child(map, "Props");
            Pads(props, layout, mats);
            var rails = Rails(map, layout, mats, out var lockedRail);
            Carts(map, layout, rails, mats.metal, lockedRail);
            AddDepot(props, layout);
            Mountain(map, layout, mats);
            QuarryGreybox.Mountain(map, mats.rock, mats.rockDark);
            MineGreybox.Mountain(map, mats.rock, SilhouetteMaterial("M_Toon_Silhouette_MineRock", "#3F3C58"));
            Edges(map, layout);
            OuterGround(layout, yardWorld, toonGround);
            Backdrop(layout, yardWorld);
            return result;
        }

        static Transform Child(Transform parent, string name)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            return t;
        }

        // ── Ground

        /// <summary>A flat, upward-facing slab over a simple polygon (ear clipping), with a mesh collider; UVs in world XZ.</summary>
        static GameObject Slab(Transform parent, string name, IReadOnlyList<Vector2> outline, float y, Material mat) => Slab(parent, name, new[] { outline }, y, mat);

        /// <summary>As above, one mesh over several pieces (a floor with a hole in it).</summary>
        static GameObject Slab(Transform parent, string name, IEnumerable<IReadOnlyList<Vector2>> pieces, float y, Material mat)
        {
            var mesh = new Mesh { name = "SM_" + name };
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            foreach (var outline in pieces)
            {
                int first = verts.Count;
                foreach (var p in outline) { verts.Add(new Vector3(p.x, y, p.y)); uvs.Add(p); }
                foreach (int t in Triangulate(outline)) tris.Add(first + t);
            }
            // Face up: Unity's front face has cross(b - a, c - a) pointing at the viewer.
            for (int t = 0; t < tris.Count; t += 3)
            {
                var n = Vector3.Cross(verts[tris[t + 1]] - verts[tris[t]], verts[tris[t + 2]] - verts[tris[t]]);
                if (n.y < 0f) (tris[t + 1], tris[t + 2]) = (tris[t + 2], tris[t + 1]);
            }
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            mesh = SaveMesh(mesh);
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            GroundCutout.MarkGround(go);
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
            return go;
        }

        const string MeshDir = "Assets/_Game/Art/Map";

        internal static Mesh SaveMesh(Mesh mesh)
        {
            GreyboxSetup.EnsureFolder(MeshDir);
            string path = $"{MeshDir}/{mesh.name}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null)
            {
                EditorUtility.CopySerialized(mesh, existing);
                Object.DestroyImmediate(mesh);
                EditorUtility.SetDirty(existing);
                return existing;
            }
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        /// <summary>Ear clipping of a simple polygon (either winding); returns vertex index triples.</summary>
        public static List<int> Triangulate(IReadOnlyList<Vector2> poly)
        {
            var result = new List<int>();
            var idx = new List<int>();
            for (int i = 0; i < poly.Count; i++) idx.Add(i);
            float sign = SignedArea(poly) >= 0f ? 1f : -1f;
            int guard = 0;
            while (idx.Count > 3 && guard++ < 10000)
            {
                bool clipped = false;
                for (int k = 0; k < idx.Count; k++)
                {
                    int ia = idx[(k + idx.Count - 1) % idx.Count], ib = idx[k], ic = idx[(k + 1) % idx.Count];
                    Vector2 a = poly[ia], b = poly[ib], c = poly[ic];
                    float cross = (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
                    if (cross * sign <= 1e-6f) continue; // reflex or flat
                    bool inside = false;
                    foreach (int j in idx)
                    {
                        if (j == ia || j == ib || j == ic) continue;
                        if (InTriangle(poly[j], a, b, c)) { inside = true; break; }
                    }
                    if (inside) continue;
                    result.Add(ia); result.Add(ib); result.Add(ic);
                    idx.RemoveAt(k);
                    clipped = true;
                    break;
                }
                if (!clipped) break;
            }
            if (idx.Count == 3) { result.Add(idx[0]); result.Add(idx[1]); result.Add(idx[2]); }
            return result;
        }

        static bool InTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = (p.x - b.x) * (a.y - b.y) - (a.x - b.x) * (p.y - b.y);
            float d2 = (p.x - c.x) * (b.y - c.y) - (b.x - c.x) * (p.y - c.y);
            float d3 = (p.x - a.x) * (c.y - a.y) - (c.x - a.x) * (p.y - a.y);
            bool neg = d1 < 0 || d2 < 0 || d3 < 0, pos = d1 > 0 || d2 > 0 || d3 > 0;
            return !(neg && pos);
        }

        /// <summary>The stone sides of a raised district, from its floor down below the land round it (one solid mesh; the fence's blockers stand on its edge).</summary>
        static void TerraceSides(Transform parent, MapLayout layout, MapLayout.DistrictEntry e, Material stone)
        {
            var o = e.outline;
            // Down to below the lowest floor beside it (a sunken neighbour's too), so no gap shows under the stone.
            float bottom = LowestNeighbourFloor(layout, e) - 0.3f;
            var verts = new List<Vector3>();
            var tris = new List<int>();
            var centre = Vector2.zero;
            foreach (var p in o) centre += p;
            centre /= o.Count;
            for (int i = 0; i < o.Count; i++)
            {
                Vector2 a = o[i], b = o[(i + 1) % o.Count];
                int v = verts.Count;
                verts.Add(new Vector3(a.x, e.floorY, a.y));
                verts.Add(new Vector3(b.x, e.floorY, b.y));
                verts.Add(new Vector3(b.x, bottom, b.y));
                verts.Add(new Vector3(a.x, bottom, a.y));
                // Face away from the district's inside.
                var mid = (a + b) * 0.5f;
                var n = new Vector2(b.y - a.y, -(b.x - a.x));
                bool outward = !Outline.Contains(o, mid + n.normalized * 0.2f) ? true : false;
                var faceN = Vector3.Cross(verts[v + 1] - verts[v], verts[v + 2] - verts[v]);
                var want = new Vector3(n.x, 0f, n.y) * (outward ? 1f : -1f);
                if (Vector3.Dot(faceN, want) >= 0f) { tris.AddRange(new[] { v, v + 1, v + 2, v, v + 2, v + 3 }); }
                else { tris.AddRange(new[] { v, v + 2, v + 1, v, v + 3, v + 2 }); }
            }
            var mesh = new Mesh { name = "SM_Terrace_" + e.id };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            mesh = SaveMesh(mesh);
            var go = new GameObject("Terrace_" + e.id);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = stone;
            go.AddComponent<MeshCollider>().sharedMesh = mesh; // solid: from a floor well below, the fence's blocker starts over the player's head
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
        }

        /// <summary>The lowest floor among the districts that share an edge with <paramref name="e"/>, and the land (0).</summary>
        static float LowestNeighbourFloor(MapLayout layout, MapLayout.DistrictEntry e)
        {
            float lowest = 0f;
            foreach (var d in layout.districts)
                if (d != e && d.outline != null && d.outline.Count >= 3 && OutlineFences.SharedEdges(e.outline, d.outline).Count > 0)
                    lowest = Mathf.Min(lowest, d.floorY);
            return lowest;
        }

        /// <summary>The gate's gap in a sunken district's bank: the ramp's width, centred on the gate.</summary>
        static float GateGap => DistrictGate.Width + 0.4f;

        /// <summary>
        /// A sunken district's stone banks (map rework, piece 1): a face from its floor up to the land (y 0) along every
        /// outline edge, facing in, with a mesh collider. It skips the gate's gap (the ramp comes down there), any edge a
        /// neighbour on the same sunken floor shares (the Drowned Acre and the Potter's Field) and any a raised neighbour shares (that neighbour's terrace side already reaches down past this floor).
        /// </summary>
        static void Banks(Transform parent, MapLayout layout, MapLayout.DistrictEntry e, Material stone)
        {
            var o = e.outline;
            var verts = new List<Vector3>();
            var tris = new List<int>();
            var gate = new Vector2(e.gate.x, e.gate.z);
            for (int i = 0; i < o.Count; i++)
            {
                Vector2 a = o[i], b = o[(i + 1) % o.Count];
                if (SharedWithNoBank(layout, e, (a + b) * 0.5f)) continue;
                var ab = b - a;
                float len = ab.magnitude;
                if (len < 1e-3f) continue;
                var dir = ab / len;
                float t = Vector2.Dot(gate - a, dir);
                bool gateHere = Mathf.Abs(dir.x * (gate.y - a.y) - dir.y * (gate.x - a.x)) < 0.5f && t > -0.5f && t < len + 0.5f;
                if (gateHere)
                {
                    float g0 = Mathf.Clamp(t - GateGap * 0.5f, 0f, len), g1 = Mathf.Clamp(t + GateGap * 0.5f, 0f, len);
                    BankQuad(a, a + dir * g0);
                    BankQuad(a + dir * g1, b);
                }
                else BankQuad(a, b);
            }
            var mesh = new Mesh { name = "SM_Bank_" + e.id };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            mesh = SaveMesh(mesh);
            var go = new GameObject("Bank_" + e.id);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = stone;
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);

            void BankQuad(Vector2 a, Vector2 b)
            {
                if ((b - a).sqrMagnitude < 1e-4f) return;
                int v = verts.Count;
                verts.Add(new Vector3(a.x, 0f, a.y));
                verts.Add(new Vector3(b.x, 0f, b.y));
                verts.Add(new Vector3(b.x, e.floorY - 0.05f, b.y));
                verts.Add(new Vector3(a.x, e.floorY - 0.05f, a.y));
                var n = new Vector2(b.y - a.y, -(b.x - a.x)).normalized;
                if (!Outline.Contains(o, (a + b) * 0.5f + n * 0.2f)) n = -n; // face into the district
                var faceN = Vector3.Cross(verts[v + 1] - verts[v], verts[v + 2] - verts[v]);
                if (Vector3.Dot(faceN, new Vector3(n.x, 0f, n.y)) >= 0f) tris.AddRange(new[] { v, v + 1, v + 2, v, v + 2, v + 3 });
                else tris.AddRange(new[] { v, v + 2, v + 1, v, v + 3, v + 2 });
            }
        }

        static bool SharedWithNoBank(MapLayout layout, MapLayout.DistrictEntry e, Vector2 mid)
        {
            foreach (var d in layout.districts)
            {
                if (d == e || (d.floorY <= 0.01f && Mathf.Abs(d.floorY - e.floorY) > 0.05f) || d.outline == null || d.outline.Count < 3) continue;
                for (int i = 0, j = d.outline.Count - 1; i < d.outline.Count; j = i++)
                {
                    var ab = d.outline[i] - d.outline[j];
                    float t = Mathf.Clamp01(Vector2.Dot(mid - d.outline[j], ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
                    if (Vector2.Distance(mid, d.outline[j] + ab * t) < 0.3f) return true;
                }
            }
            return false;
        }

        /// <summary>
        /// A sunken district's ramp: a solid stone wedge from its gate (at the land's height, y 0) down into the district
        /// to its floor, <see cref="MapLayoutDefaults.SunkenRampRun"/> long (about 8 degrees for a metre), as wide as the
        /// gate's gap, with a mesh collider; a landing across the gate as a raised district's has.
        /// </summary>
        static void SunkenRamp(Transform parent, MapLayout.DistrictEntry e, Material stone)
        {
            var rot = Quaternion.Euler(0f, e.gateYaw, 0f);
            var inward = rot * Vector3.back;
            var right = rot * Vector3.right;
            var top = new Vector3(e.gate.x, 0f, e.gate.z) + inward * 0.5f;
            var foot = new Vector3(top.x, e.floorY, top.z) + inward * MapLayoutDefaults.SunkenRampRun;
            float hw = GateGap * 0.5f;
            Vector3 tl = top - right * hw, tr = top + right * hw, bl = foot - right * hw, br = foot + right * hw;
            Vector3 sl = new(tl.x, e.floorY, tl.z), sr = new(tr.x, e.floorY, tr.z);
            var verts = new List<Vector3>();
            var tris = new List<int>();
            void Face(params Vector3[] p)
            {
                int v = verts.Count;
                verts.AddRange(p);
                for (int k = 1; k + 1 < p.Length; k++) tris.AddRange(new[] { v, v + k, v + k + 1 });
            }
            Face(tl, tr, br, bl);  // the slope (wound to face up)
            Face(tl, bl, sl);      // the sides
            Face(tr, sr, br);
            Face(tl, sl, sr, tr);  // the front, under the landing
            // Wind every face outward: away from the wedge's centre.
            var centre = (tl + tr + bl + br + sl + sr) / 6f;
            for (int t = 0; t < tris.Count; t += 3)
            {
                Vector3 a = verts[tris[t]], b = verts[tris[t + 1]], c = verts[tris[t + 2]];
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), (a + b + c) / 3f - centre) < 0f) (tris[t + 1], tris[t + 2]) = (tris[t + 2], tris[t + 1]);
            }
            var mesh = new Mesh { name = "SM_Ramp_" + e.id };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            mesh = SaveMesh(mesh);
            var go = new GameObject("Ramp_" + e.id);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = stone;
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);

            const float thick = 0.3f;
            var landing = GameObject.CreatePrimitive(PrimitiveType.Cube);
            landing.name = "RampLanding_" + e.id;
            landing.transform.SetParent(parent, false);
            landing.transform.SetPositionAndRotation(new Vector3(e.gate.x, -thick * 0.5f, e.gate.z), rot);
            landing.transform.localScale = new Vector3(GateGap, thick, 1.2f);
            landing.GetComponent<MeshRenderer>().sharedMaterial = stone;
        }

        /// <summary>The floor height just outside a raised district's gate: the district it opens into, else the land (0).</summary>
        static float OutsideFloor(MapLayout layout, MapLayout.DistrictEntry e, Vector3 at)
        {
            float best = 0f;
            foreach (var d in layout.districts)
                if (d != e && d.outline != null && d.outline.Count >= 3 && Outline.Contains(d.outline, new Vector2(at.x, at.z))) best = d.floorY;
            return best;
        }

        /// <summary>A stone ramp (20 degrees) from a raised gate down to the floor outside it, as wide as the gate.</summary>
        static void Ramp(Transform parent, MapLayout layout, MapLayout.DistrictEntry e, Material stone)
        {
            var outward = Quaternion.Euler(0f, e.gateYaw, 0f) * Vector3.forward;
            var top = new Vector3(e.gate.x, e.floorY, e.gate.z) + outward * 0.45f;
            float below = OutsideFloor(layout, e, top + outward * 1.5f);
            float dy = e.floorY - below;
            if (dy < 0.05f) return;
            float run = dy / Mathf.Tan(20f * Mathf.Deg2Rad);
            var bottom = new Vector3(top.x, below, top.z) + outward * run;
            var along = bottom - top;
            const float thick = 0.3f;
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "Ramp_" + e.id;
            go.transform.SetParent(parent, false);
            var rot = Quaternion.LookRotation(along.normalized, Vector3.up);
            go.transform.SetPositionAndRotation((top + bottom) * 0.5f - rot * Vector3.up * (thick * 0.5f), rot);
            go.transform.localScale = new Vector3(DistrictGate.Width + 0.4f, thick, along.magnitude + 0.6f);
            go.GetComponent<MeshRenderer>().sharedMaterial = stone;
            // A landing at the top, across the gate (the slab's edge and the ramp meet under the leaves).
            var landing = GameObject.CreatePrimitive(PrimitiveType.Cube);
            landing.name = "RampLanding_" + e.id;
            landing.transform.SetParent(parent, false);
            landing.transform.SetPositionAndRotation(new Vector3(e.gate.x, e.floorY - thick * 0.5f, e.gate.z), Quaternion.Euler(0f, e.gateYaw, 0f));
            landing.transform.localScale = new Vector3(DistrictGate.Width + 0.4f, thick, 1.2f);
            landing.GetComponent<MeshRenderer>().sharedMaterial = stone;
        }

        // ── Districts

        static District DistrictRoot(Transform parent, MapLayout layout, MapLayout.DistrictEntry e)
        {
            var go = new GameObject("District_" + e.id);
            go.transform.SetParent(parent, false);
            var d = go.AddComponent<District>();
            d.def = AssetDatabase.LoadAssetAtPath<DistrictDef>($"Assets/_Game/Data/Districts/District_{e.id}.asset");
            d.plots = new List<MapLayout.PlotSpot>(e.plots);
            var nodes = new List<Vector3>(e.nodeSpots);
            var gate = e.gate;
            nodes.Sort((a, b) => (a - gate).sqrMagnitude.CompareTo((b - gate).sqrMagnitude));
            d.nodeSpots = nodes;
            var dressing = new GameObject("Dressing").transform;
            dressing.SetParent(go.transform, false);
            d.dressing = dressing;
            if (e.id == "PottersField") FieldDressing.Dress(dressing, e); // its tree on a rise, lanterns, puddles, urns
            else if (e.id == "DrownedAcre" || e.id == "OssuaryGarden" || e.id == "Crypts" || e.id == "Mausoleums" || e.id == "FamilyTerraces" || e.id == "ChapelRuin" || e.id == "SouthField" || e.id == "DeadwoodThicket" || e.id == "HollowGrove" || e.id == "OpenQuarry" || e.id == "OldMineEntrance" || e.id == "WorkshopRow" || e.id == "ProductionYard") DistrictGreybox.Build(dressing, layout, e); // greybox stand-ins until its art pass
            return d;
        }

        static float Hash(string s)
        {
            unchecked
            {
                uint h = 2166136261u;
                foreach (char c in s) { h ^= c; h *= 16777619u; }
                return (h & 0xFFFF) / 65536f;
            }
        }

        // ── Props

        /// <summary>The depot pad (the forests' and mines' carts unload there) and the east drop pad beside the yard's east gate.</summary>
        static void Pads(Transform parent, MapLayout layout, (Material ground, Material mud, Material forest, Material mine, Material pathDirt,
            Material pathStone, Material plaza, Material stone, Material stoneLight, Material rock, Material rockDark, Material wood, Material metal,
            Material lanternGlow) mats)
        {
            foreach (var id in new[] { "Depot", "EastDrop" })
            {
                var s = layout.Site(id);
                if (s == null) continue;
                var pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
                pad.name = id + "Pad";
                pad.transform.SetParent(parent, false);
                pad.transform.SetPositionAndRotation(s.position + Vector3.up * 0.06f, Quaternion.Euler(0f, s.yaw, 0f));
                pad.transform.localScale = new Vector3(s.size.x, 0.12f, s.size.y);
                pad.GetComponent<MeshRenderer>().sharedMaterial = mats.plaza != null ? mats.plaza : mats.stone;
                GroundCutout.MarkGround(pad);
            }
        }

        /// <summary>
        /// Two thin rails along every cart track (early and full), no colliders and no shadows. Segments are grouped by the
        /// set of stops whose tracks use them (the forest and mine stops share the road) and each group is one merged mesh
        /// under <c>Rails/Rails_&lt;stops&gt;</c>, so <see cref="Gameplay.Carts.CartStop"/> can swap its rails between the
        /// metal and the dark locked material. Returns each stop's rail renderers; every rail starts locked.
        /// </summary>
        static Dictionary<string, List<Renderer>> Rails(Transform map, MapLayout layout, (Material ground, Material mud, Material forest, Material mine, Material pathDirt,
            Material pathStone, Material plaza, Material stone, Material stoneLight, Material rock, Material rockDark, Material wood, Material metal,
            Material lanternGlow) mats, out Material lockedRail)
        {
            lockedRail = Atmosphere.StoneMaterial("M_Toon_RailLocked", "#24222C");
            var root = Child(map, "Rails");
            // Each segment (rounded ends, either direction) and the stops that run it, in first-seen order.
            var segments = new List<(Vector3 a, Vector3 b)>();
            var users = new List<SortedSet<string>>();
            var index = new Dictionary<(int, int, int, int), int>();
            foreach (var stop in layout.stops)
                foreach (var track in new[] { stop.track, stop.earlyTrack })
                    for (int i = 0; i + 1 < track.Count; i++)
                    {
                        Vector3 a = track[i], b = track[i + 1];
                        if ((b - a).sqrMagnitude < 0.01f) continue;
                        var key = (Mathf.RoundToInt(a.x), Mathf.RoundToInt(a.z), Mathf.RoundToInt(b.x), Mathf.RoundToInt(b.z));
                        var back = (key.Item3, key.Item4, key.Item1, key.Item2);
                        if (!index.TryGetValue(key, out int k) && !index.TryGetValue(back, out k))
                        {
                            k = segments.Count;
                            index[key] = k;
                            segments.Add((a, b));
                            users.Add(new SortedSet<string>());
                        }
                        users[k].Add(stop.id);
                    }

            var byStop = new Dictionary<string, List<Renderer>>();
            var groups = new Dictionary<string, List<int>>();
            var order = new List<string>();
            for (int k = 0; k < segments.Count; k++)
            {
                string g = string.Join("+", users[k]);
                if (!groups.TryGetValue(g, out var list)) { groups[g] = list = new List<int>(); order.Add(g); }
                list.Add(k);
            }
            var cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            foreach (var g in order)
            {
                var combine = new List<CombineInstance>();
                foreach (int k in groups[g])
                {
                    var (a, b) = segments[k];
                    var d = b - a;
                    var rot = Quaternion.LookRotation(d, Vector3.up); // along the slope where it climbs a ramp
                    foreach (float side in new[] { -0.55f, 0.55f })
                        combine.Add(new CombineInstance
                        {
                            mesh = cube,
                            transform = Matrix4x4.TRS((a + b) * 0.5f + rot * new Vector3(side, 0.05f, 0f), rot, new Vector3(0.07f, 0.08f, d.magnitude + 0.1f)),
                        });
                }
                var mesh = new Mesh { name = "SM_Rails_" + g.Replace("+", "_") };
                mesh.CombineMeshes(combine.ToArray(), true, true);
                mesh.RecalculateBounds();
                mesh = SaveMesh(mesh);
                var go = new GameObject("Rails_" + g);
                go.transform.SetParent(root, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = lockedRail;
                r.shadowCastingMode = ShadowCastingMode.Off;
                foreach (var id in g.Split('+'))
                {
                    if (!byStop.TryGetValue(id, out var mine)) byStop[id] = mine = new List<Renderer>();
                    mine.Add(r);
                }
            }
            return byStop;
        }

        /// <summary>
        /// The ghost minecarts (piece 4, Task 10): under <c>Carts</c>, a <see cref="Gameplay.Carts.CartStop"/> per layout stop
        /// (<c>CartStop_&lt;id&gt;</c> at its bin) and its <see cref="Gameplay.Carts.GhostCart"/>: a see-through green box on four
        /// wheels in the additive ghost material (no colliders, so the NavMesh bake never sees it; no light).
        /// </summary>
        static void Carts(Transform map, MapLayout layout, Dictionary<string, List<Renderer>> rails, Material openRail, Material lockedRail)
        {
            var root = Child(map, "Carts");
            var ghost = GhostCartMaterial();
            foreach (var e in layout.stops)
            {
                if (e.track == null || e.track.Count < 2) continue;
                var stopGo = new GameObject("CartStop_" + e.id);
                stopGo.transform.SetParent(root, false);
                stopGo.transform.position = e.track[0];
                var stop = stopGo.AddComponent<Gameplay.Carts.CartStop>();

                var cartGo = new GameObject("GhostCart");
                cartGo.transform.SetParent(stopGo.transform, false);
                var glow = new List<Renderer>();
                Part(cartGo.transform, PrimitiveType.Cube, new Vector3(0f, 0.75f, 0f), new Vector3(1.2f, 0.8f, 1.8f), Quaternion.identity, ghost, glow);
                foreach (var (x, z) in new[] { (-0.62f, -0.6f), (0.62f, -0.6f), (-0.62f, 0.6f), (0.62f, 0.6f) })
                    Part(cartGo.transform, PrimitiveType.Cylinder, new Vector3(x, 0.25f, z), new Vector3(0.45f, 0.05f, 0.45f), Quaternion.Euler(0f, 0f, 90f), ghost, glow);
                var cart = cartGo.AddComponent<Gameplay.Carts.GhostCart>();
                cart.Configure(stop, glow.ToArray());
                // Posed at its stop, facing along the track.
                var d = e.track[1] - e.track[0];
                d.y = 0f;
                cartGo.transform.SetPositionAndRotation(e.track[0], d.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(d) : Quaternion.identity);

                rails.TryGetValue(e.id, out var mine);
                stop.Configure(e.id, e.destination, e.serves, e.track, e.earlyTrack, cart, mine ?? new List<Renderer>(), openRail, lockedRail);
            }
        }

        static void Part(Transform parent, PrimitiveType type, Vector3 at, Vector3 scale, Quaternion rot, Material mat, List<Renderer> into)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = type == PrimitiveType.Cube ? "Body" : "Wheel";
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            into.Add(r);
        }

        /// <summary>The ghost cart's see-through green (the summon magic's recipe: URP Particles/Unlit, additive); its fill tints it per cart.</summary>
        static Material GhostCartMaterial()
        {
            const string path = "Assets/_Game/Art/Materials/M_GhostCart.mat";
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(shader);
                AssetDatabase.CreateAsset(m, path);
            }
            m.shader = shader;
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 2f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.One);
            m.SetFloat("_ZWrite", 0f);
            m.SetFloat("_Cull", 2f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
            m.SetColor("_BaseColor", new Color(0.35f, 1f, 0.55f, 0.22f));
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>
        /// The production depot (piece 4, Task 10) on the depot pad: its frame is the Depot site's, its quarter (the stations
        /// it serves) the Production Yard's bounds. Not
        /// Workshop Row's: a depot cart on the way there would carry its pieces back west (review, 2026-12-09).
        /// </summary>
        static void AddDepot(Transform props, MapLayout layout)
        {
            var site = layout.Site("Depot");
            if (site == null) return;
            var go = new GameObject("Depot");
            go.transform.SetParent(props, false);
            go.transform.SetPositionAndRotation(site.position, Quaternion.Euler(0f, site.yaw, 0f));
            var yard = layout.District("ProductionYard");
            var quarter = yard != null ? BoundsOf(yard.outline) : default;
            go.AddComponent<Gameplay.Carts.Depot>().Configure(site.size, quarter);
        }

        /// <summary>A rocky rise east of the mines (no colliders; the map's edge blockers stop the player first).</summary>
        static void Mountain(Transform map, MapLayout layout, (Material ground, Material mud, Material forest, Material mine, Material pathDirt,
            Material pathStone, Material plaza, Material stone, Material stoneLight, Material rock, Material rockDark, Material wood, Material metal,
            Material lanternGlow) mats)
        {
            var root = Child(map, "Mountain");
            var b = LayoutBounds(layout);
            var rng = new System.Random(4401);
            float R(float lo, float hi) => lo + (float)rng.NextDouble() * (hi - lo);
            for (int i = 0; i < 26; i++)
            {
                var rock = GameObject.CreatePrimitive(PrimitiveType.Cube);
                rock.name = "MountainRock";
                Object.DestroyImmediate(rock.GetComponent<Collider>());
                rock.transform.SetParent(root, false);
                float x = b.xMax + R(6f, 40f), z = R(b.yMin, b.yMax);
                float h = R(8f, 26f) * Mathf.InverseLerp(b.xMax, b.xMax + 46f, x + 6f) + 4f;
                rock.transform.SetPositionAndRotation(new Vector3(x, h * 0.4f, z), Quaternion.Euler(R(-12f, 12f), R(0f, 360f), R(-12f, 12f)));
                rock.transform.localScale = new Vector3(R(10f, 22f), h, R(10f, 22f));
                if (Outline.Contains(MineGreybox.LowerRock(), new Vector2(x, z)) || Outline.Contains(MineGreybox.LowerRock(), new Vector2(x - 16f, z))) rock.SetActive(false); // inside the mine's mountain, or through its cavern's wall
                rock.GetComponent<MeshRenderer>().sharedMaterial = i % 3 == 0 ? mats.rockDark : mats.rock;
            }
        }

        /// <summary>Invisible walls round the whole map, a little outside the layout.</summary>
        static void Edges(Transform map, MapLayout layout)
        {
            var root = Child(map, "MapEdge");
            var b = LayoutBounds(layout);
            const float pad = 6f, h = 12f, t = 1f;
            float x0 = b.xMin - pad, x1 = b.xMax + pad, z0 = b.yMin - pad, z1 = b.yMax + pad;
            void Wall(string name, Vector3 c, Vector3 size)
            {
                var go = new GameObject(name);
                go.transform.SetParent(root, false);
                go.transform.localPosition = c;
                go.AddComponent<BoxCollider>().size = size;
                // Not walkable on top: leave it out of the NavMesh.
                var mod = go.AddComponent<Unity.AI.Navigation.NavMeshModifier>();
                mod.ignoreFromBuild = true;
            }
            Wall("EdgeNorth", new Vector3((x0 + x1) * 0.5f, h * 0.5f, z1), new Vector3(x1 - x0, h, t));
            Wall("EdgeSouth", new Vector3((x0 + x1) * 0.5f, h * 0.5f, z0), new Vector3(x1 - x0, h, t));
            Wall("EdgeWest", new Vector3(x0, h * 0.5f, (z0 + z1) * 0.5f), new Vector3(t, h, z1 - z0));
            Wall("EdgeEast", new Vector3(x1, h * 0.5f, (z0 + z1) * 0.5f), new Vector3(t, h, z1 - z0));
        }

        /// <summary>Bare earth under the whole map plus a margin, outside the Graveyard (never baked), framing the yard core's ground.</summary>
        static void OuterGround(MapLayout layout, Rect yard, Material toonGround)
        {
            var old = GameObject.Find("OuterGround");
            if (old != null) Object.DestroyImmediate(old);
            var outer = new GameObject("OuterGround").transform;
            var b = LayoutBounds(layout);
            const float margin = 40f;
            float mx0 = b.xMin - margin, mx1 = b.xMax + margin, mz0 = b.yMin - margin, mz1 = b.yMax + margin;
            void Outer(string name, float ax, float bx, float az, float bz)
            {
                var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
                g.name = name;
                g.transform.SetParent(outer, false);
                g.transform.localPosition = new Vector3((ax + bx) * 0.5f, -0.13f, (az + bz) * 0.5f);
                g.transform.localScale = new Vector3(bx - ax, 0.2f, bz - az);
                g.GetComponent<Renderer>().sharedMaterial = toonGround;
                GroundCutout.MarkGround(g);
            }
            // Four slabs framing the yard core, never one under it (it would roof the crypt stair), each cut round every
            // sunken district (it would roof its floor): the slab is split round the district's bounds, and the land
            // between those bounds and its outline is filled with a flat mesh.
            var holes = new List<(Rect box, List<Vector2> outline, string id)>();
            foreach (var e in layout.districts)
                if (e.floorY < -0.01f && e.outline != null && e.outline.Count >= 3) holes.Add((BoundsOf(e.outline), e.outline, e.id));
            void Cut(string name, float ax, float bx, float az, float bz)
            {
                var pieces = new List<Rect> { Rect.MinMaxRect(ax, az, bx, bz) };
                foreach (var (box, _, _) in holes)
                {
                    var next = new List<Rect>();
                    foreach (var r in pieces) next.AddRange(Subtract(r, box));
                    pieces = next;
                }
                if (layout.District("ChapelRuin") != null) // its crypt is dug below the land (hidden under its raised floor, so no fill)
                {
                    var next = new List<Rect>();
                    foreach (var r in pieces) next.AddRange(Subtract(r, ChapelGreybox.Dug));
                    pieces = next;
                }
                for (int k = 0; k < pieces.Count; k++)
                    Outer(k == 0 ? name : name + "_" + k, pieces[k].xMin, pieces[k].xMax, pieces[k].yMin, pieces[k].yMax);
            }
            Cut("OuterNorth", mx0, mx1, yard.yMax, mz1);
            Cut("OuterSouth", mx0, mx1, mz0, yard.yMin);
            Cut("OuterWest", mx0, yard.xMin, yard.yMin, yard.yMax);
            Cut("OuterEast", yard.xMax, mx1, yard.yMin, yard.yMax);
            var outlines = holes.ConvertAll(h => (IReadOnlyList<Vector2>)h.outline);
            for (int k = 0; k < holes.Count; k++)
            {
                // Two holes' bounds may overlap: the earlier one's fill has the land they share.
                var pieces = new List<Rect> { holes[k].box };
                for (int e = 0; e < k; e++)
                {
                    var next = new List<Rect>();
                    foreach (var r in pieces) next.AddRange(Subtract(r, holes[e].box));
                    pieces = next;
                }
                OuterFill(outer, "OuterFill_" + holes[k].id, pieces, outlines, toonGround);
            }
        }

        /// <summary><paramref name="r"/> less <paramref name="hole"/>, as up to four rectangles (south, north, then west and east between them).</summary>
        public static List<Rect> Subtract(Rect r, Rect hole)
        {
            var result = new List<Rect>();
            if (!r.Overlaps(hole)) { result.Add(r); return result; }
            float hx0 = Mathf.Max(r.xMin, hole.xMin), hx1 = Mathf.Min(r.xMax, hole.xMax);
            float hz0 = Mathf.Max(r.yMin, hole.yMin), hz1 = Mathf.Min(r.yMax, hole.yMax);
            void Add(float x0, float z0, float x1, float z1) { if (x1 - x0 > 1e-3f && z1 - z0 > 1e-3f) result.Add(Rect.MinMaxRect(x0, z0, x1, z1)); }
            Add(r.xMin, r.yMin, r.xMax, hz0);
            Add(r.xMin, hz1, r.xMax, r.yMax);
            Add(r.xMin, hz0, hx0, hz1);
            Add(hx1, hz0, r.xMax, hz1);
            return result;
        }

        /// <summary>
        /// The part of <paramref name="box"/> outside every one of <paramref name="outlines"/> (simple polygons that share
        /// sides at most), as quads: the box is cut into vertical strips at every vertex's x and wherever a side crosses the
        /// box's top or bottom; inside a strip no two sides cross, so what lies between the polygons' spans is outside.
        /// </summary>
        public static List<Vector2[]> OutsideOf(Rect box, IReadOnlyList<IReadOnlyList<Vector2>> outlines)
        {
            var xs = new List<float> { box.xMin, box.xMax };
            void Cut(float x) { if (x > box.xMin && x < box.xMax) xs.Add(x); }
            foreach (var o in outlines)
                for (int i = 0, j = o.Count - 1; i < o.Count; j = i++)
                {
                    Cut(o[i].x);
                    foreach (float z in new[] { box.yMin, box.yMax })
                        if ((o[i].y - z) * (o[j].y - z) < 0f) Cut(Mathf.Lerp(o[i].x, o[j].x, (z - o[i].y) / (o[j].y - o[i].y)));
                }
            xs.Sort();
            var quads = new List<Vector2[]>();
            var cross = new List<(float z0, float z1)>();
            var spans = new List<(float a0, float a1, float b0, float b1)>(); // inside an outline, from a to b, at each side of the strip
            for (int s = 0; s + 1 < xs.Count; s++)
            {
                float x0 = xs[s], x1 = xs[s + 1];
                if (x1 - x0 < 1e-4f) continue;
                spans.Clear();
                foreach (var outline in outlines)
                {
                    cross.Clear();
                    for (int i = 0, j = outline.Count - 1; i < outline.Count; j = i++)
                    {
                        Vector2 a = outline[j], b = outline[i];
                        if (Mathf.Min(a.x, b.x) > x0 + 1e-4f || Mathf.Max(a.x, b.x) < x1 - 1e-4f || Mathf.Abs(b.x - a.x) < 1e-5f) continue;
                        float ZAt(float x) => Mathf.Clamp(a.y + (b.y - a.y) * (x - a.x) / (b.x - a.x), box.yMin, box.yMax);
                        cross.Add((ZAt(x0), ZAt(x1)));
                    }
                    cross.Sort((p, q) => (p.z0 + p.z1).CompareTo(q.z0 + q.z1));
                    for (int k = 0; k + 1 < cross.Count; k += 2) spans.Add((cross[k].z0, cross[k].z1, cross[k + 1].z0, cross[k + 1].z1));
                }
                spans.Sort((p, q) => (p.a0 + p.a1).CompareTo(q.a0 + q.a1));
                float lo0 = box.yMin, lo1 = box.yMin;
                void Quad(float hi0, float hi1)
                {
                    if (hi0 - lo0 > 1e-3f || hi1 - lo1 > 1e-3f)
                        quads.Add(new[] { new Vector2(x0, lo0), new Vector2(x1, lo1), new Vector2(x1, hi1), new Vector2(x0, hi0) });
                }
                foreach (var (a0, a1, b0, b1) in spans) { Quad(a0, a1); lo0 = Mathf.Max(lo0, b0); lo1 = Mathf.Max(lo1, b1); }
                Quad(box.yMax, box.yMax);
            }
            return quads;
        }

        /// <summary>The outer ground over <paramref name="pieces"/> outside every sunken outline: one flat mesh at the outer slabs' top, marked ground, with a collider.</summary>
        static void OuterFill(Transform parent, string name, IEnumerable<Rect> pieces, IReadOnlyList<IReadOnlyList<Vector2>> outlines, Material toonGround)
        {
            const float y = -0.03f; // the outer slabs' top (-0.13 + 0.2 / 2)
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            foreach (var box in pieces) foreach (var q in OutsideOf(box, outlines))
            {
                int v = verts.Count;
                foreach (var p in q) { verts.Add(new Vector3(p.x, y, p.y)); uvs.Add(p); }
                // Counter-clockwise in XZ seen from above faces down in Unity: wind 0, 2, 1 to face up.
                tris.AddRange(new[] { v, v + 2, v + 1, v, v + 3, v + 2 });
            }
            var mesh = new Mesh { name = "SM_" + name };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            mesh = SaveMesh(mesh);
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = toonGround;
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            GroundCutout.MarkGround(go);
        }

        // ── The forest backdrop

        /// <summary>
        /// Dead trees on a jittered 7 m grid round the map, out to 30 m past the layout, off every outline, walkway, track
        /// and the yard, drawn by one <see cref="InstancedBackdrop"/> (GPU instancing; no GameObjects, colliders or shadows).
        /// </summary>
        static void Backdrop(MapLayout layout, Rect yard)
        {
            var old = GameObject.Find("ForestBackdrop");
            if (old != null) Object.DestroyImmediate(old);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Art/Prefabs/PF_Dressing_ForestTree.prefab");
            if (prefab == null) { Debug.LogWarning("[MapBuilder] no PF_Dressing_ForestTree: no forest backdrop."); return; } // loc-ok
            var parts = new List<InstancedBackdrop.Part>();
            var rootInv = prefab.transform.worldToLocalMatrix;
            var extent = Vector3.one;
            foreach (var mf in prefab.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null || !mf.TryGetComponent<MeshRenderer>(out var mr)) continue;
                var mats = mr.sharedMaterials;
                foreach (var m in mats)
                    if (m != null && !m.enableInstancing) { m.enableInstancing = true; EditorUtility.SetDirty(m); }
                parts.Add(new InstancedBackdrop.Part { mesh = mf.sharedMesh, materials = mats, local = rootInv * mf.transform.localToWorldMatrix });
                extent = Vector3.Max(extent, mf.sharedMesh.bounds.extents * 2f);
            }
            if (parts.Count == 0) return;

            var b = LayoutBounds(layout);
            const float pad = 30f, step = 7f;
            var walk = Walkways(layout);
            var cliff = QuarryGreybox.Cliff(0);
            var mineRock = MineGreybox.LowerRock();
            var rng = new System.Random(7177);
            float R(float lo, float hi) => lo + (float)rng.NextDouble() * (hi - lo);
            bool Clear(Vector2 p)
            {
                var yardPad = new Rect(yard.xMin - 4f, yard.yMin - 4f, yard.width + 8f, yard.height + 8f);
                if (yardPad.Contains(p)) return false;
                if (Outline.Contains(cliff, p)) return false; // inside the quarry's mountain
                if (Outline.Contains(mineRock, p)) return false; // or the mine's
                foreach (var e in layout.districts)
                {
                    if (e.outline == null || e.outline.Count < 3) continue;
                    var bb = BoundsOf(e.outline);
                    if (!new Rect(bb.xMin - 4f, bb.yMin - 4f, bb.width + 8f, bb.height + 8f).Contains(p)) continue;
                    if (Outline.Contains(e.outline, p) || DistanceToOutline(e.outline, p) < 3.5f) return false;
                }
                foreach (var w in walk)
                    if (new Rect(w.rect.xMin - 3f, w.rect.yMin - 3f, w.rect.width + 6f, w.rect.height + 6f).Contains(p)) return false;
                foreach (var s in layout.stops)
                    for (int i = 0; i + 1 < s.track.Count; i++)
                        if (DistanceToSegment(p, new Vector2(s.track[i].x, s.track[i].z), new Vector2(s.track[i + 1].x, s.track[i + 1].z)) < 3f) return false;
                return true;
            }
            var instances = new List<Matrix4x4>();
            for (float x = b.xMin - pad; x <= b.xMax + pad; x += step)
                for (float z = b.yMin - pad; z <= b.yMax + pad; z += step)
                {
                    var p = new Vector2(x + R(-2.5f, 2.5f), z + R(-2.5f, 2.5f));
                    float s = R(1.1f, 1.7f), yaw = R(0f, 360f);
                    if (!Clear(p)) continue;
                    instances.Add(Matrix4x4.TRS(new Vector3(p.x, 0f, p.y), Quaternion.Euler(0f, yaw, 0f), Vector3.one * s));
                }
            var go = new GameObject("ForestBackdrop");
            var backdrop = go.AddComponent<InstancedBackdrop>();
            backdrop.Fill(parts, instances, 40f, extent * 1.7f);
            Debug.Log($"[MapBuilder] forest backdrop: {instances.Count} trees, {parts.Count} part(s)"); // loc-ok
        }

        // ── Silhouettes (piece 4, Task 13: "silhouettes far, fog near")

        /// <summary>The skyline's stand-ins by name (SightLineTests.TheSkylineHasItsSilhouettes looks each one up).</summary>
        public const string Headframe = "Silhouette_Headframe", KilnChimney = "Silhouette_KilnChimney",
            SmelterChimney = "Silhouette_SmelterChimney", BellTower = "Silhouette_BellTower",
            MountainRidge = "Silhouette_MountainRidge", QuarryPeaks = "Silhouette_QuarryPeaks", MinePeaks = "Silhouette_MinePeaks", Reaper = "Silhouette_Reaper", Windmill = "Silhouette_Windmill", BarnTree = "Silhouette_BarnTree", ForestCrowns = "Silhouette_ForestCrowns";

        /// <summary>
        /// The skyline (Task 13), under <c>Map/Silhouettes</c>: low-detail stand-ins of the map's tall landmarks, each one
        /// combined mesh of toon boxes and cones (well under 2,000 triangles) on the <c>Silhouette</c> layer, the only layer
        /// the player camera draws past the fog's end (<see cref="LayerCullDistances"/>), in a <c>_SILHOUETTE</c> copy of the
        /// toon material (fog capped, so the shape reads against the sky), casting no shadow. None of these landmarks has a
        /// full model yet, so each stand-in is the landmark, near and far:
        /// <list type="bullet">
        /// <item>the mine headframe in the Old Mine Entrance and the bell tower in the Chapel Ruin, each on the clear spot nearest the layout's landmark in its district or on the open land beside it
        /// (<see cref="ClearSpot"/>), with box colliders at its foot;</item>
        /// <item>the kiln's and the smelter's chimneys, tall stacks rising from each station's own chimney (inside its body
        /// collider); the chimney smoke moves up to the stack's top;</item>
        /// <item>a dome over every Mausoleums plot, on the roof of the mausoleum the generator spawns there each night,
        /// drawn only while the Mausoleums district is open (<paramref name="districts"/>' <c>shownWhenOpen</c>; the
        /// generator spawns a mausoleum on every open plot);</item>
        /// <item>a mountain ridge behind the mountain's rocks east of the mines, and one ring of pine crowns round the whole
        /// map just past the forest backdrop.</item>
        /// </list>
        /// Run after the stations are built and the sky is set (the material's horizon colour is the sky's).
        /// </summary>
        public static Transform Silhouettes(Transform map, MapLayout layout, DistrictMap districts = null)
        {
            var old = map.Find("Silhouettes");
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var root = Child(map, "Silhouettes");
            var stations = map.Find("Stations");

            var wood = SilhouetteMaterial("M_Toon_Silhouette_Wood", "#3A302C");
            var brick = SilhouetteMaterial("M_Toon_Silhouette_Brick", "#4A3634");
            var stone = SilhouetteMaterial("M_Toon_Silhouette_Stone", "#3D3B55");
            var rock = SilhouetteMaterial("M_Toon_Silhouette_Rock", "#2A2842");
            var pine = SilhouetteMaterial("M_Toon_Silhouette_Pine", "#1C2626");

            // The mine headframe: two raking legs, cross beams, a sheave at the top, a back strut. 13 m.
            var mine = layout.District("OldMineEntrance");
            if (mine != null)
            {
                var at = ClearSpot(layout, mine, 3.5f, mine.landmark, true);
                var p = new Parts();
                for (int s = -1; s <= 1; s += 2)
                    p.Box(new Vector3(s * 1.5f, 6.25f, 0f), new Vector3(0.45f, 12.6f, 0.45f), Quaternion.Euler(0f, 0f, s * 4f));
                for (float y = 3f; y < 12f; y += 3.5f) p.Box(new Vector3(0f, y, 0f), new Vector3(3.6f - y * 0.08f, 0.3f, 0.3f), Quaternion.identity);
                p.Box(new Vector3(0f, 12.6f, 0f), new Vector3(3.2f, 0.35f, 1.6f), Quaternion.identity);
                p.Lathe(new[] { (1.3f, -0.15f), (1.3f, 0.15f) }, 8, Matrix4x4.TRS(new Vector3(0f, 13.6f, 0f), Quaternion.Euler(90f, 0f, 0f), Vector3.one));
                // The back strut, from the ground 5 m behind up to the sheave platform.
                p.Box(new Vector3(0f, 6.3f, -2.5f), new Vector3(0.4f, 13.6f, 0.4f), Quaternion.Euler(21.6f, 0f, 0f));
                var go = p.Build(root, Headframe, at, Quaternion.Euler(0f, Hash("Headframe") * 360f, 0f), wood);
                Foot(go, new Vector3(-1.5f, 1.5f, 0f), new Vector3(0.8f, 3f, 0.8f));
                Foot(go, new Vector3(1.5f, 1.5f, 0f), new Vector3(0.8f, 3f, 0.8f));
                Foot(go, new Vector3(0f, 1.5f, -4.5f), new Vector3(0.9f, 3f, 1.4f));
            }

            // The chimneys: tall brick stacks rising from the kiln's and the smelter's own chimney.
            Chimney(root, layout, stations, "kiln", KilnChimney, 9f, 0.42f, brick);
            Chimney(root, layout, stations, "smelter", SmelterChimney, 11f, 0.55f, brick);

            ChapelGreybox.Skyline(root, SilhouetteMaterial("M_Toon_Silhouette_Chapel", "#7C7898")); // the leaning bell tower
            TerraceGreybox.Skyline(root, SilhouetteMaterial("M_Toon_Silhouette_TerraceRock", "#4C4966"), SilhouetteMaterial("M_Toon_Silhouette_StoneFace", "#A8A0C8"));
            AcreGreybox.Skyline(root, SilhouetteMaterial("M_Toon_Silhouette_StoneFace", "#A8A0C8"));
            OssuaryGreybox.Skyline(root, SilhouetteMaterial("M_Toon_Silhouette_StoneFace", "#A8A0C8"));
            LaneGreybox.Skyline(root, SilhouetteMaterial("M_Toon_Silhouette_DomedTomb", "#8E89B4"));
            PortalTomb.Skyline(root, layout, SilhouetteMaterial("M_Toon_Silhouette_PortalTomb", "#55517A"), SilhouetteMaterial("M_Toon_Silhouette_PortalTombRoof", "#68648A"), SilhouetteMaterial("M_Toon_Silhouette_Mourners", "#9A94BC"));
            FarmGreybox.Skyline(root, SilhouetteMaterial("M_Toon_Silhouette_Farm", "#A59CC4")); // pale, to show on the night sky

            var b = LayoutBounds(layout);
            // The mountain ridge: broad low-poly peaks behind the mountain's rocks, east of the mines.
            {
                var rng = new System.Random(4407);
                float R(float lo, float hi) => lo + (float)rng.NextDouble() * (hi - lo);
                var p = new Parts();
                var origin = new Vector3(b.xMax + 50f, 0f, b.center.y);
                for (float z = b.yMin - 40f; z <= b.yMax + 40f; z += R(18f, 28f))
                {
                    float h = R(24f, 48f), r = R(18f, 30f);
                    var peak = new Vector3(b.xMax + R(32f, 70f), -2f, z) - origin;
                    p.Lathe(new[] { (r, 0f), (r * 0.45f, h * 0.7f), (0f, h) }, 5, Matrix4x4.TRS(peak, Quaternion.Euler(0f, R(0f, 72f), 0f), new Vector3(1f, 1f, R(0.8f, 1.3f))));
                }
                p.Build(root, MountainRidge, origin, Quaternion.identity, rock);
            }

            // The quarry's mountain: peaks rising behind its cut walls, north and east (the mine's round carries it south).
            {
                var p = new Parts();
                var origin = new Vector3(128f, 0f, 76f);
                foreach (var (x, z, r, h) in QuarryGreybox.Peaks)
                    p.Lathe(new[] { (r, 0f), (r * 0.5f, h * 0.65f), (0f, h) }, 6, Matrix4x4.TRS(new Vector3(x, -1f, z) - origin, Quaternion.Euler(0f, x * 7f + z, 0f), Vector3.one));
                p.Build(root, QuarryPeaks, origin, Quaternion.identity, rock);
            }

            // The mine's mountain: peaks standing on its top, and the reaper over the mine's entrance, straight ahead down the road.
            {
                var p = new Parts();
                var origin = new Vector3(180f, MineGreybox.Top - 1f, 10f);
                foreach (var (x, z, r, h) in MineGreybox.Peaks)
                    p.Lathe(new[] { (r, 0f), (r * 0.5f, h * 0.65f), (0f, h) }, 6, Matrix4x4.TRS(new Vector3(x, origin.y, z) - origin, Quaternion.Euler(0f, x * 7f + z, 0f), Vector3.one));
                p.Build(root, MinePeaks, origin, Quaternion.identity, rock);
                ReaperStandIn(root, SilhouetteMaterial("M_Toon_Silhouette_Reaper", "#D8D2F0"));
            }

            // The forest's crown line: one ring of pine crowns round the whole map, just past the forest backdrop (30 m).
            {
                var rng = new System.Random(7181);
                float R(float lo, float hi) => lo + (float)rng.NextDouble() * (hi - lo);
                const float pad = 36f, step = 6.5f;
                float x0 = b.xMin - pad, x1 = b.xMax + pad, z0 = b.yMin - pad, z1 = b.yMax + pad;
                var ring = new List<Vector2>();
                for (float x = x0; x < x1; x += step) ring.Add(new Vector2(x, z0));
                for (float z = z0; z < z1; z += step) ring.Add(new Vector2(x1, z));
                for (float x = x1; x > x0; x -= step) ring.Add(new Vector2(x, z1));
                for (float z = z1; z > z0; z -= step) ring.Add(new Vector2(x0, z));
                var origin = new Vector3(b.center.x, 0f, b.center.y);
                var p = new Parts();
                int n = 0;
                foreach (var q in ring)
                {
                    var at = new Vector3(q.x + R(-2f, 2f), R(0.2f, 1.2f), q.y + R(-2f, 2f)) - origin;
                    float h = R(9f, 15f), r = R(2.6f, 3.8f);
                    var spin = Quaternion.Euler(0f, R(0f, 72f), 0f);
                    p.Lathe(new[] { (r, 0f), (0f, h) }, 5, Matrix4x4.TRS(at, spin, Vector3.one));
                    if (n++ % 2 == 0) p.Lathe(new[] { (r * 0.8f, 0f), (0f, h * 0.55f) }, 5, Matrix4x4.TRS(at + Vector3.up * h * 0.45f, spin, Vector3.one));
                }
                p.Build(root, ForestCrowns, origin, Quaternion.identity, pine);
            }
            return root;
        }

        /// <summary>
        /// The reaper (greybox): leaning out off the ledge over the mine's entrance (local -X is out over the yard), both hands
        /// on a scythe whose blade is the arch round the tunnel's mouth, its tip on the ground to the south.
        /// </summary>
        static void ReaperStandIn(Transform root, Material stone)
        {
            var p = new Parts();
            // The blade: boxes along an arch clear of the 8 x 8 m mouth, thin at the tip, heavy at the shaft.
            const int n = 12;
            Vector3 Arc(float t) { float a = Mathf.Lerp(186f, 28f, t) * Mathf.Deg2Rad; return new Vector3(-1.1f, 1.2f + 9.6f * Mathf.Sin(a), 8f * Mathf.Cos(a)); }
            for (int k = 0; k < n; k++)
            {
                Vector3 a = Arc(k / (float)n), b = Arc((k + 1) / (float)n);
                float deep = Mathf.Lerp(0.4f, 1.9f, Mathf.Sqrt((k + 0.5f) / n));
                p.Box((a + b) * 0.5f, new Vector3(0.7f, deep, (b - a).magnitude + 0.25f), Quaternion.LookRotation(b - a, Vector3.Cross(b - a, Vector3.right)));
            }
            void Limb(Vector3 a, Vector3 b, float w) => p.Box((a + b) * 0.5f, new Vector3(w, w, (b - a).magnitude + w * 0.5f), Quaternion.LookRotation(b - a, Vector3.right));
            Limb(Arc(1f) + new Vector3(0f, 1.5f, -1f), new Vector3(-1.4f, 0.5f, 10.5f), 0.7f); // the shaft, down to the ground on the north side
            // The robe on the ledge, the shoulders out over the edge, the hood out further still.
            p.Lathe(new[] { (4.6f, 0f), (3.6f, 4f), (2.6f, 6.5f) }, 7, Matrix4x4.TRS(new Vector3(2.4f, 11.5f, 4.5f), Quaternion.identity, new Vector3(0.75f, 1f, 1.15f)));
            p.Box(new Vector3(0.6f, 16.6f, 4.5f), new Vector3(3.6f, 3.2f, 8.4f), Quaternion.Euler(0f, 0f, 18f));
            p.Lathe(new[] { (1.9f, 0f), (2.3f, 1.6f), (1.5f, 3.4f), (0f, 4.8f) }, 6, Matrix4x4.TRS(new Vector3(-0.6f, 17.4f, 4.5f), Quaternion.Euler(0f, 0f, 22f), Vector3.one));
            p.Box(new Vector3(-2.9f, 18.6f, 4.5f), new Vector3(1.2f, 2f, 1.5f), Quaternion.Euler(0f, 0f, 22f)); // the face under the hood
            Limb(new Vector3(0.2f, 16.8f, 8f), new Vector3(-1.2f, 9f, 8.6f), 1.5f);
            Limb(new Vector3(0.2f, 16.8f, 1.2f), new Vector3(-1.3f, 11.6f, 0.5f), 1.5f);
            p.Build(root, Reaper, new Vector3(MineGreybox.YardEast, 0f, 0f), Quaternion.identity, stone);
        }

        /// <summary>A toon material copy in silhouette mode, its horizon colour the night sky's.</summary>
        static Material SilhouetteMaterial(string name, string hex)
        {
            var m = Atmosphere.StoneMaterial(name, hex);
            var sky = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Art/Atmosphere/M_NightSky.mat");
            var horizon = sky != null && sky.HasProperty("_Horizon") ? sky.GetColor("_Horizon") : Atmosphere.FogColor;
            m.SetFloat("_Silhouette", 1f);
            m.EnableKeyword("_SILHOUETTE");
            m.SetColor("_SkyHorizon", horizon);
            m.SetFloat("_SilhouetteBase", 8f);
            m.SetFloat("_SilhouetteFade", 16f);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>A tall stack from the station's own chimney top (its ChimneyTop anchor); the chimney smoke moves to its top.</summary>
        static void Chimney(Transform root, MapLayout layout, Transform stations, string stationId, string name, float height, float width, Material mat)
        {
            var district = layout.District("ProductionYard");
            if (district == null || stations == null) return;
            Vector3? spot = null;
            foreach (var st in district.stations) if (st.stationId == stationId) spot = st.position;
            if (spot == null) return;
            Transform top = null;
            foreach (var t in stations.GetComponentsInChildren<Transform>(true))
                if (t.name == "ChimneyTop" && Flat(t.position - spot.Value) < 4f && (top == null || Flat(t.position - spot.Value) < Flat(top.position - spot.Value))) top = t;
            if (top == null) { Debug.LogWarning($"[MapBuilder] no ChimneyTop near the {stationId}: no chimney silhouette."); return; } // loc-ok
            var foot = top.position - Vector3.up * 0.3f;
            float h = height - foot.y;
            var p = new Parts();
            p.Lathe(new[] { (width * 0.75f, 0f), (width * 0.62f, h), (width * 0.8f, h), (width * 0.8f, h + 0.35f), (width * 0.55f, h + 0.35f) }, 4,
                Matrix4x4.Rotate(Quaternion.Euler(0f, 45f, 0f)));
            p.Build(root, name, foot, Quaternion.identity, mat);
            foreach (var ps in stations.GetComponentsInChildren<ParticleSystem>(true))
                if (ps.name == "ChimneySmoke" && Flat(ps.transform.position - top.position) < 0.5f)
                    ps.transform.position = foot + Vector3.up * (h + 0.4f);
        }

        static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;

        /// <summary>A box collider at a stand-in's foot (a child, so the renderer's object stays one mesh).</summary>
        internal static void Foot(GameObject go, Vector3 centre, Vector3 size)
        {
            var c = new GameObject("Foot").AddComponent<BoxCollider>();
            c.transform.SetParent(go.transform, false);
            c.center = centre;
            c.size = size;
        }

        /// <summary>
        /// The clear spot nearest <paramref name="prefer"/> for a stand-in of footprint radius <paramref name="radius"/> in or
        /// beside district <paramref name="e"/>: either inside its outline (a metre in from the edge) or out on the open land
        /// within 12 m of it (clear of every district outline, walkway and cart track, inside the map's edge); in both cases
        /// clear of the district's plots (by footprint), node spots, stations and gate, and of the landmark prop unless
        /// <paramref name="onLandmark"/>. The mine's node spots fill its floor, so its headframe stands just outside.
        /// </summary>
        static Vector3 ClearSpot(MapLayout layout, MapLayout.DistrictEntry e, float radius, Vector3 prefer, bool onLandmark)
        {
            var avoid = new List<(Vector2 at, float r)>();
            float plotR = Footprints.Of(e.footprint).magnitude * 0.5f;
            foreach (var p in e.plots) avoid.Add((new Vector2(p.position.x, p.position.z), plotR));
            foreach (var n in e.nodeSpots) avoid.Add((new Vector2(n.x, n.z), 1.8f));
            foreach (var s in e.stations) avoid.Add((new Vector2(s.position.x, s.position.z), 3f));
            avoid.Add((new Vector2(e.gate.x, e.gate.z), 6f));
            if (!onLandmark) avoid.Add((new Vector2(e.landmark.x, e.landmark.z), 2.5f));
            var walk = Walkways(layout);
            var mapRect = LayoutBounds(layout);
            bool OpenLand(Vector2 q)
            {
                if (!mapRect.Contains(q)) return false;
                if (DistanceToOutline(e.outline, q) > 12f) return false;
                foreach (var d in layout.districts)
                {
                    if (d.outline == null || d.outline.Count < 3) continue;
                    if (Outline.Contains(d.outline, q) || DistanceToOutline(d.outline, q) < radius + 1.5f) return false;
                }
                foreach (var w in walk)
                    if (new Rect(w.rect.xMin - radius - 1f, w.rect.yMin - radius - 1f, w.rect.width + radius * 2f + 2f, w.rect.height + radius * 2f + 2f).Contains(q)) return false;
                foreach (var st in layout.stops)
                {
                    if (Vector2.Distance(q, new Vector2(st.position.x, st.position.z)) < radius + 4f) return false;
                    foreach (var track in new[] { st.track, st.earlyTrack })
                        for (int i = 0; i + 1 < track.Count; i++)
                            if (DistanceToSegment(q, new Vector2(track[i].x, track[i].z), new Vector2(track[i + 1].x, track[i + 1].z)) < radius + 2f) return false;
                }
                return true;
            }
            var bb = BoundsOf(e.outline);
            var want = new Vector2(prefer.x, prefer.z);
            Vector2 best = want;
            bool bestInside = true;
            float bestScore = float.MaxValue;
            for (float x = Mathf.Floor(bb.xMin) - 12f; x <= bb.xMax + 12f; x += 0.5f)
                for (float z = Mathf.Floor(bb.yMin) - 12f; z <= bb.yMax + 12f; z += 0.5f)
                {
                    var q = new Vector2(x, z);
                    bool inside = Outline.Contains(e.outline, q);
                    if (inside ? DistanceToOutline(e.outline, q) < radius + 1f : !OpenLand(q)) continue;
                    float clear = float.MaxValue;
                    foreach (var a in avoid) clear = Mathf.Min(clear, Vector2.Distance(q, a.at) - a.r - radius);
                    if (clear < 1f) continue;
                    float score = Vector2.Distance(q, want);
                    if (score < bestScore) { bestScore = score; best = q; bestInside = inside; }
                }
            if (bestScore == float.MaxValue) Debug.LogWarning($"[MapBuilder] no clear spot in or beside {e.id} for a silhouette; using {want}."); // loc-ok
            return new Vector3(best.x, bestInside ? e.floorY : 0f, best.y);
        }

        /// <summary>Low-poly parts (toon boxes and lathed cones) gathered into one flat-shaded mesh.</summary>
        internal sealed class Parts
        {
            readonly List<Vector3> _v = new();
            readonly List<int> _t = new();
            static readonly Vector3[] CubeCorners =
            {
                new(-0.5f, -0.5f, -0.5f), new(0.5f, -0.5f, -0.5f), new(0.5f, 0.5f, -0.5f), new(-0.5f, 0.5f, -0.5f),
                new(-0.5f, -0.5f, 0.5f), new(0.5f, -0.5f, 0.5f), new(0.5f, 0.5f, 0.5f), new(-0.5f, 0.5f, 0.5f),
            };
            static readonly int[] CubeQuads = { 0, 3, 2, 1, 4, 5, 6, 7, 0, 4, 7, 3, 1, 2, 6, 5, 3, 7, 6, 2, 0, 1, 5, 4 };

            /// <summary>A box of <paramref name="size"/> at <paramref name="centre"/>, turned by <paramref name="rot"/>.</summary>
            public void Box(Vector3 centre, Vector3 size, Quaternion rot)
            {
                var m = Matrix4x4.TRS(centre, rot, size);
                for (int f = 0; f < 6; f++)
                    Quad(m.MultiplyPoint3x4(CubeCorners[CubeQuads[f * 4]]), m.MultiplyPoint3x4(CubeCorners[CubeQuads[f * 4 + 1]]),
                        m.MultiplyPoint3x4(CubeCorners[CubeQuads[f * 4 + 2]]), m.MultiplyPoint3x4(CubeCorners[CubeQuads[f * 4 + 3]]));
            }

            /// <summary>A solid of revolution round local +Y: <paramref name="profile"/> is (radius, height) bottom to top, open at the bottom.</summary>
            public void Lathe((float r, float y)[] profile, int sides, Matrix4x4 m)
            {
                for (int k = 0; k + 1 < profile.Length; k++)
                    for (int s = 0; s < sides; s++)
                    {
                        float a0 = s * Mathf.PI * 2f / sides, a1 = (s + 1) * Mathf.PI * 2f / sides;
                        Vector3 P(float r, float y, float a) => m.MultiplyPoint3x4(new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r));
                        var (r0, y0) = profile[k];
                        var (r1, y1) = profile[k + 1];
                        if (r1 < 1e-4f) Tri(P(r0, y0, a0), P(0f, y1, 0f), P(r0, y0, a1));
                        else if (r0 < 1e-4f) Tri(P(0f, y0, 0f), P(r1, y1, a0), P(r1, y1, a1));
                        else Quad(P(r0, y0, a0), P(r1, y1, a0), P(r1, y1, a1), P(r0, y0, a1));
                    }
            }

            /// <summary>The triangle a, b, c drawn out along <paramref name="along"/>, closed at both ends (its faces turned outward whichever way it is wound).</summary>
            public void Prism(Vector3 a, Vector3 b, Vector3 c, Vector3 along)
            {
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), along) > 0f) (b, c) = (c, b); // the near end faces back along it
                Tri(a, b, c);
                Tri(a + along, c + along, b + along);
                Quad(a, a + along, b + along, b);
                Quad(b, b + along, c + along, c);
                Quad(c, c + along, a + along, a);
            }

            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d) { Tri(a, b, c); Tri(a, c, d); }

            void Tri(Vector3 a, Vector3 b, Vector3 c)
            {
                int i = _v.Count;
                _v.Add(a); _v.Add(b); _v.Add(c);
                _t.Add(i); _t.Add(i + 1); _t.Add(i + 2);
            }

            /// <summary>The mesh (saved under Art/Map) on a new object <paramref name="name"/> at <paramref name="at"/>, layer Silhouette, no shadows.</summary>
            public GameObject Build(Transform parent, string name, Vector3 at, Quaternion rot, Material mat)
            {
                var mesh = new Mesh { name = "SM_" + name };
                mesh.SetVertices(_v);
                mesh.SetTriangles(_t, 0);
                mesh.SetUVs(0, new Vector2[_v.Count]);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                mesh = SaveMesh(mesh);
                var go = new GameObject(name);
                go.transform.SetParent(parent, false);
                go.transform.SetPositionAndRotation(at, rot);
                go.layer = LayerCullDistances.SilhouetteLayer;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = mat;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                return go;
            }
        }

        static float DistanceToOutline(IReadOnlyList<Vector2> o, Vector2 p)
        {
            float best = float.MaxValue;
            for (int i = 0; i < o.Count; i++) best = Mathf.Min(best, DistanceToSegment(p, o[i], o[(i + 1) % o.Count]));
            return best;
        }

        static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
            return Vector2.Distance(p, a + ab * t);
        }
    }
}
