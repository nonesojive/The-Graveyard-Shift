using System.Collections.Generic;
using GraveyardShift.Data;
using UnityEditor;
using UnityEngine;

namespace GraveyardShift.EditorTools
{
    /// <summary>
    /// The Production Yard's greybox (map rework, piece 7, 2026-12-09): the yard is sunk 2 m; a stone dock inside its gate
    /// stays level with the road, the carts tip down chutes onto the cart drop below. A ramp curves down from the dock's
    /// west end round the kiln, a second one up to the gap into Workshop Row. The kiln is a burial mound, the smelter a
    /// crematorium, the sawmill a shed with a guillotine frame, each in its station's own frame (local +Z is the open front).
    /// </summary>
    public static class ProductionGreybox
    {
        const float RampHalf = 2.1f;
        /// <summary>The dock and the back way's landing on XZ.</summary>
        public static readonly Rect Dock = Rect.MinMaxRect(45f, -10f, 66f, -4f);
        public static readonly Rect Landing = Rect.MinMaxRect(71.6f, MapLayoutDefaults.BackWayZ - RampHalf, 76f, MapLayoutDefaults.BackWayZ + RampHalf);

        /// <summary>The stone ground works, under Terraces.</summary>
        public static void DockAndRamps(Transform parent, MapLayout.DistrictEntry e, Material stone)
        {
            Block(parent, "Dock_" + e.id, Dock, e.floorY, stone);
            Block(parent, "RampLanding_" + e.id, Landing, e.floorY, stone);
            var r = new Rect(e.outline[0], Vector2.zero);
            foreach (var p in e.outline) r = Rect.MinMaxRect(Mathf.Min(r.xMin, p.x), Mathf.Min(r.yMin, p.y), Mathf.Max(r.xMax, p.x), Mathf.Max(r.yMax, p.y));
            // Both with the yard's wall on their outer side: going down the west one, coming up the east one, on the right.
            CurvedRamp(parent, "RampWest_" + e.id, MapLayoutDefaults.WestRamp(), 1f, r, e.floorY, stone);
            CurvedRamp(parent, "RampEast_" + e.id, MapLayoutDefaults.EastRamp(), 1f, r, e.floorY, stone);
        }

        static void Block(Transform parent, string name, Rect r, float floor, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(r.center.x, floor * 0.5f, r.center.y);
            go.transform.localScale = new Vector3(r.width, -floor, r.height);
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
        }

        /// <summary>
        /// A solid ramp along <paramref name="line"/>: RampHalf wide on the inside, and on the outside (the side of the way
        /// walked: +1 right) as far as the yard's wall, so no pit is left behind it that a player could not climb out of.
        /// </summary>
        static void CurvedRamp(Transform parent, string name, List<Vector3> line, float outerSide, Rect yard, float floor, Material mat)
        {
            var v = new List<Vector3>();
            var t = new List<int>();
            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 facing)
            {
                int k = v.Count;
                v.AddRange(new[] { a, b, c, d });
                bool flip = Vector3.Dot(Vector3.Cross(b - a, c - a) + Vector3.Cross(c - a, d - a), facing) < 0f;
                t.AddRange(flip ? new[] { k, k + 2, k + 1, k, k + 3, k + 2 } : new[] { k, k + 1, k + 2, k, k + 2, k + 3 });
            }
            Vector3 Down(Vector3 p) => new(p.x, floor - 0.05f, p.z);
            var inner = new List<Vector3>();
            var outer = new List<Vector3>();
            for (int i = 0; i < line.Count; i++)
            {
                var along = line[Mathf.Min(i + 1, line.Count - 1)] - line[Mathf.Max(i - 1, 0)];
                var side = new Vector3(along.z, 0f, -along.x).normalized * outerSide;
                float reach = Mathf.Min(
                    side.x > 1e-4f ? (yard.xMax - line[i].x) / side.x : side.x < -1e-4f ? (yard.xMin - line[i].x) / side.x : 99f,
                    side.z > 1e-4f ? (yard.yMax - line[i].z) / side.z : side.z < -1e-4f ? (yard.yMin - line[i].z) / side.z : 99f);
                inner.Add(line[i] - side * RampHalf);
                outer.Add(line[i] + side * reach);
            }
            for (int i = 0; i + 1 < line.Count; i++)
            {
                Quad(inner[i], outer[i], outer[i + 1], inner[i + 1], Vector3.up);
                Quad(inner[i], inner[i + 1], Down(inner[i + 1]), Down(inner[i]), inner[i] - outer[i]);
            }
            int last = line.Count - 1;
            Quad(inner[0], outer[0], Down(outer[0]), Down(inner[0]), line[0] - line[1]);
            Quad(inner[last], outer[last], Down(outer[last]), Down(inner[last]), line[last] - line[last - 1]);
            var mesh = new Mesh { name = "SM_" + name };
            mesh.SetVertices(v);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            mesh = MapBuilder.SaveMesh(mesh);
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
        }

        /// <summary>The buildings and the chutes, under the district's Dressing/Greybox.</summary>
        public static void Build(Transform root, MapLayout.DistrictEntry e)
        {
            var stone = DistrictGreybox.Mat("M_Greybox_Headstone", new Color(0.62f, 0.60f, 0.72f));
            var wood = DistrictGreybox.Mat("M_Greybox_CraneWood", new Color(0.50f, 0.34f, 0.20f));
            var logs = DistrictGreybox.Mat("M_Greybox_LogStack", new Color(0.62f, 0.45f, 0.28f));
            var roof = DistrictGreybox.Mat("M_Greybox_WorkshopRoof", new Color(0.24f, 0.25f, 0.40f));
            var mound = DistrictGreybox.Mat("M_Greybox_Mound", new Color(0.18f, 0.32f, 0.26f));
            var lantern = DistrictKit.Materials().lanternGlow;

            foreach (var st in e.stations)
            {
                string name = st.stationId == "kiln" ? "BurialMound" : st.stationId == "smelter" ? "Crematorium" : "SawShed";
                var t = QuarryGreybox.Child(root, name, st.position, st.yaw);
                float lamp = 3.3f;
                if (st.stationId == "kiln") { Mound(t, mound, stone); lamp = 2.2f; }
                else if (st.stationId == "smelter") Crematorium(t, stone, roof, lantern);
                else SawShed(t, wood, logs, stone, roof);
                foreach (float x in new[] { -lamp, lamp }) QuarryGreybox.Box(t, "Lantern", new Vector3(x, 2.4f, st.stationId == "sawmill" ? 2.8f : st.stationId == "kiln" ? -0.9f : 1.5f), new Vector3(0.35f, 0.5f, 0.35f), lantern, false);
                MineGreybox.Pool(t, new Vector3(0f, 0.04f, 3.4f), 8f);
            }

            // From the dock's edge (z -10) down to the cart drop's pad (z -13).
            var chutes = QuarryGreybox.Child(root, "Chutes", Vector3.zero, 0f);
            foreach (float x in new[] { 53.6f, 56.4f })
                QuarryGreybox.Box(chutes, "Chute", new Vector3(x, e.floorY * 0.5f + 0.1f, -11.5f), new Vector3(1.2f, 0.15f, 3.5f), wood, true, Quaternion.Euler(-30f, 0f, 0f));
            // Lanterns on posts along the dock's front and the ramps' inner sides, so the edges show at night.
            var posts = QuarryGreybox.Child(root, "EdgeLanterns", Vector3.zero, 0f);
            foreach (float x in new[] { 46f, 51f, 59f, 65.4f }) Post(posts, new Vector3(x, 0f, -9.6f), wood, lantern);
            Post(posts, new Vector3(72f, 0f, -22.2f), wood, lantern);
            Post(posts, new Vector3(72f, 0f, -18.8f), wood, lantern);
        }

        static void Post(Transform t, Vector3 at, Material wood, Material lantern)
        {
            QuarryGreybox.Box(t, "Post", at + Vector3.up * 0.6f, new Vector3(0.2f, 1.2f, 0.2f), wood, true);
            QuarryGreybox.Box(t, "Lantern", at + Vector3.up * 1.4f, new Vector3(0.35f, 0.45f, 0.35f), lantern, false);
        }

        static void Mound(Transform t, Material earth, Material stone)
        {
            var hump = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            hump.name = "Mound";
            hump.transform.SetParent(t, false);
            hump.transform.localPosition = new Vector3(0f, 0f, -4.2f);
            hump.transform.localScale = new Vector3(9f, 5.4f, 6f);
            hump.GetComponent<MeshRenderer>().sharedMaterial = earth;
            Object.DestroyImmediate(hump.GetComponent<Collider>()); // a sphere collider would be as wide as the mound is long, all round
            // A block a toss can't come to rest on (its top is out of PlayerVerbs.MaxLandingRise from the dock), off the NavMesh.
            hump.AddComponent<BoxCollider>().size = new Vector3(0.8f, 1.2f, 0.8f);
            var mod = hump.AddComponent<Unity.AI.Navigation.NavMeshModifier>();
            mod.overrideArea = true;
            mod.area = 1;
            GameObjectUtility.SetStaticEditorFlags(hump, StaticEditorFlags.BatchingStatic | StaticEditorFlags.NavigationStatic);
            foreach (float x in new[] { -2f, 2f }) QuarryGreybox.Box(t, "DoorJamb", new Vector3(x, 1.2f, -1.7f), new Vector3(0.7f, 2.4f, 0.7f), stone, true);
            QuarryGreybox.Box(t, "DoorLintel", new Vector3(0f, 2.6f, -1.7f), new Vector3(4.9f, 0.5f, 0.8f), stone, false);
            QuarryGreybox.Box(t, "ChimneyStone", new Vector3(0f, 3.4f, -4.2f), new Vector3(1.4f, 2.2f, 0.5f), stone, false, Quaternion.Euler(6f, 0f, -5f));
            QuarryGreybox.Box(t, "ChimneyStone", new Vector3(-2.3f, 2.8f, -4.4f), new Vector3(1.1f, 1.7f, 0.45f), stone, false, Quaternion.Euler(-4f, 12f, 12f));
            QuarryGreybox.Box(t, "ChimneyStone", new Vector3(2.3f, 2.8f, -4.0f), new Vector3(1.1f, 1.6f, 0.45f), stone, false, Quaternion.Euler(5f, -10f, -14f));
        }

        static void Crematorium(Transform t, Material stone, Material roof, Material glow)
        {
            QuarryGreybox.Box(t, "BackWall", new Vector3(0f, 2f, -2.7f), new Vector3(7.2f, 4f, 0.5f), stone, true);
            foreach (float x in new[] { -3.4f, 3.4f })
            {
                QuarryGreybox.Box(t, "SideWall", new Vector3(x, 2f, -0.7f), new Vector3(0.5f, 4f, 4f), stone, true);
                QuarryGreybox.Box(t, "Buttress", new Vector3(x, 2.6f, 1.2f), new Vector3(0.9f, 5.2f, 0.9f), stone, true);
            }
            QuarryGreybox.Box(t, "Lintel", new Vector3(0f, 3.9f, 1.2f), new Vector3(6.6f, 0.5f, 0.5f), stone, false);
            QuarryGreybox.Box(t, "Window", new Vector3(0f, 5.2f, 1.25f), new Vector3(0.9f, 1.6f, 0.2f), glow, false);
            QuarryGreybox.Box(t, "BellTower", new Vector3(0f, 4f, -4f), new Vector3(2.2f, 8f, 2.2f), stone, true);
            QuarryGreybox.Box(t, "BellTowerTop", new Vector3(0f, 8.2f, -4f), new Vector3(2.7f, 0.5f, 2.7f), roof, false);
            WorkshopGreybox.Roof(t, 7.8f, 4.4f, 4f, roof, 45f);
        }

        static void SawShed(Transform t, Material wood, Material logs, Material steel, Material roof)
        {
            foreach (float x in new[] { -3.8f, 3.8f })
                foreach (float z in new[] { -2.2f, 2.5f }) QuarryGreybox.Box(t, "Post", new Vector3(x, 1.9f, z), new Vector3(0.35f, 3.8f, 0.35f), wood, true);
            foreach (float x in new[] { -1.2f, 1.2f }) QuarryGreybox.Box(t, "GuillotinePost", new Vector3(x, 2.2f, -1.6f), new Vector3(0.35f, 4.4f, 0.35f), wood, true);
            QuarryGreybox.Box(t, "GuillotineBeam", new Vector3(0f, 4.3f, -1.6f), new Vector3(2.9f, 0.4f, 0.5f), wood, false);
            QuarryGreybox.Box(t, "GuillotineBlade", new Vector3(0f, 2.9f, -1.6f), new Vector3(2f, 1f, 0.12f), steel, false);
            QuarryGreybox.Box(t, "LogPile", new Vector3(-5.4f, 0.7f, -0.6f), new Vector3(1.8f, 1.4f, 3f), logs, true);
            QuarryGreybox.Box(t, "PlankStack", new Vector3(4.8f, 0.5f, -0.8f), new Vector3(1.1f, 1f, 2.6f), logs, true);
            WorkshopGreybox.Roof(t, 8.6f, 5.6f, 3.8f, roof);
        }
    }
}
