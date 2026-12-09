using System.Collections.Generic;
using GraveyardShift.Data;
using UnityEditor;
using UnityEngine;

namespace GraveyardShift.EditorTools
{
    /// <summary>
    /// The Open Quarry's greybox (map rework, piece 4, 2026-12-09; spec 2026-12-09-open-quarry-greybox-design.md): the
    /// mountain's three cut steps round its north and east, the headstone wall and the gallows crane, all plain blocks
    /// until the art pass. The mine's mountain (MineGreybox) carries it on south.
    /// </summary>
    public static class QuarryGreybox
    {
        public const int Steps = 3;
        public const float StepHeight = 5f, StepDepth = 5f;

        /// <summary>The peaks behind the steps: x, z, radius, height (MapBuilder.Silhouettes draws them on the skyline layer; no colliders, so within the steps' x 72..154).</summary>
        public static readonly (float x, float z, float r, float h)[] Peaks =
        {
            (90, 84, 17, 24), (104, 88, 22, 36), (128, 82, 24, 44), (138, 60, 16, 34), (140, 37, 13, 25),
        };

        /// <summary>
        /// Step <paramref name="k"/>'s footprint: its cut face along the quarry's north and east sides, each step set back
        /// behind the one below, and the mountain's far side. The lowest face stands a metre inside the quarry's outline,
        /// so the district's fence and its blockers are inside the rock.
        /// </summary>
        public static List<Vector2> Cliff(int k)
        {
            float d = k * StepDepth;
            return new List<Vector2>
            {
                new(72f + 2f * k, 45f + d), new(78f, 51f + d), new(108.5f + d, 51f + d), new(114f + d, 45.5f + d), new(114f + d, MineGreybox.YardNorth),
                new(134f, MineGreybox.YardNorth + 0.5f), new(134f, 22f), new(154f, 22f), new(154f, 92f), new(72f + 2f * k, 92f),
            };
        }

        /// <summary>The mountain under <paramref name="map"/>: three solid steps, kept off the NavMesh.</summary>
        public static void Mountain(Transform map, Material rock, Material rockDark)
        {
            var root = new GameObject("QuarryMountain").transform;
            root.SetParent(map, false);
            var mod = root.gameObject.AddComponent<Unity.AI.Navigation.NavMeshModifier>();
            mod.overrideArea = true;
            mod.area = 1; // Not Walkable: nothing paths along the steps
            for (int k = 0; k < Steps; k++)
            {
                var mesh = Prism("SM_QuarryCliff_" + (k + 1), Cliff(k), k * StepHeight - 0.5f, (k + 1) * StepHeight);
                var go = new GameObject("QuarryCliff_" + (k + 1));
                go.transform.SetParent(root, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = k % 2 == 0 ? rock : rockDark;
                go.AddComponent<MeshCollider>().sharedMesh = mesh;
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
            }
        }

        /// <summary>A flat-shaded upright prism (sides and top, and its underside when asked) over a simple polygon.</summary>
        internal static Mesh Prism(string name, List<Vector2> poly, float y0, float y1, bool bottom = false)
        {
            var v = new List<Vector3>();
            var t = new List<int>();
            void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 facing)
            {
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), facing) < 0f) (b, c) = (c, b);
                t.Add(v.Count); t.Add(v.Count + 1); t.Add(v.Count + 2);
                v.Add(a); v.Add(b); v.Add(c);
            }
            float area = 0f;
            for (int i = 0; i < poly.Count; i++)
            {
                var p = poly[i];
                var q = poly[(i + 1) % poly.Count];
                area += p.x * q.y - q.x * p.y;
            }
            for (int i = 0; i < poly.Count; i++)
            {
                Vector2 p = poly[i], q = poly[(i + 1) % poly.Count];
                var outward = new Vector3(q.y - p.y, 0f, p.x - q.x) * Mathf.Sign(area); // right of the edge, for a counterclockwise outline
                Vector3 a = new(p.x, y0, p.y), b = new(q.x, y0, q.y), c = new(q.x, y1, q.y), d = new(p.x, y1, p.y);
                Tri(a, b, c, outward);
                Tri(a, c, d, outward);
            }
            var tris = MapBuilder.Triangulate(poly);
            Vector3 Top(int i) => new(poly[i].x, y1, poly[i].y);
            for (int k = 0; k < tris.Count; k += 3) Tri(Top(tris[k]), Top(tris[k + 1]), Top(tris[k + 2]), Vector3.up);
            Vector3 Under(int i) => new(poly[i].x, y0, poly[i].y);
            if (bottom)
                for (int k = 0; k < tris.Count; k += 3) Tri(Under(tris[k]), Under(tris[k + 1]), Under(tris[k + 2]), Vector3.down);
            var mesh = new Mesh { name = name };
            mesh.SetVertices(v);
            mesh.SetTriangles(t, 0);
            mesh.SetUVs(0, new Vector2[v.Count]);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return MapBuilder.SaveMesh(mesh);
        }

        /// <summary>The headstone wall, the crane and two piles of cut blocks under the quarry's Greybox root.</summary>
        public static void Build(Transform root, MapLayout layout)
        {
            var stone = DistrictGreybox.Mat("M_Greybox_Headstone", new Color(0.62f, 0.60f, 0.72f));
            var wood = DistrictGreybox.Mat("M_Greybox_CraneWood", new Color(0.50f, 0.34f, 0.20f));

            // Two rows of blank headstones cut out of the lowest face and a third, coffins among them, out of the next step's.
            var site = layout.Site("QuarryHeadstones");
            var wall = Child(root, "HeadstoneWall", site.position, 180f);
            const int across = 10;
            float pitch = site.size.x / across;
            for (int row = 0; row < 3; row++)
                for (int i = 0; i < across; i++)
                {
                    // Local +Z is out of the wall (south); the third row stands on the first step, against the second's face.
                    float y = row == 0 ? 1.1f : row == 1 ? 3.5f : StepHeight + 1.4f, z = row == 2 ? -StepDepth : 0f;
                    bool coffin = row == 2 && i % 3 == 1;
                    Box(wall, (coffin ? "CarvedCoffin_" : "CarvedHeadstone_") + (char)('A' + row) + (i + 1),
                        new Vector3((i - (across - 1) * 0.5f) * pitch, y, z + 0.1f), new Vector3(coffin ? 1.1f : 1.3f, coffin ? 2.4f : 1.8f, 0.6f), stone, false);
                }

            // The gallows crane: two posts, a beam, a treadwheel between them, a long jib out over the floor, a headstone on its hook.
            var at = layout.Site("QuarryCrane");
            var crane = Child(root, "GallowsCrane", at.position, at.yaw); // local +Z is the jib's way
            foreach (float x in new[] { -2.2f, 2.2f })
            {
                Box(crane, "CranePost", new Vector3(x, 4.5f, 0f), new Vector3(0.9f, 9f, 0.9f), wood, true);
                Box(crane, "CraneFoot", new Vector3(x, 0.5f, 0f), new Vector3(1.6f, 1f, 3f), stone, true);
            }
            Box(crane, "CraneBeam", new Vector3(0f, 9.2f, 0f), new Vector3(6f, 0.9f, 0.9f), wood, false);
            Box(crane, "CraneJib", new Vector3(0f, 10.4f, 4f), new Vector3(0.8f, 0.8f, 11f), wood, false, Quaternion.Euler(-10f, 0f, 0f));
            var wheel = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            wheel.name = "CraneTreadwheel";
            wheel.transform.SetParent(crane, false);
            wheel.transform.localPosition = new Vector3(0f, 2.2f, 0f);
            wheel.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            wheel.transform.localScale = new Vector3(4.2f, 1.1f, 4.2f);
            wheel.GetComponent<MeshRenderer>().sharedMaterial = wood;
            Box(crane, "CraneChain", new Vector3(0f, 8.6f, 8.6f), new Vector3(0.15f, 5f, 0.15f), wood, false);
            Box(crane, "CraneHeadstone", new Vector3(0f, 4.8f, 8.6f), new Vector3(2.2f, 2.8f, 0.6f), stone, false);

            foreach (var letter in new[] { "A", "B" })
            {
                var pile = layout.Site("QuarryBlocks" + letter);
                var t = Child(root, "CutBlocks_" + letter, pile.position, pile.yaw);
                Box(t, "CutBlock", new Vector3(0f, 0.5f, 0f), new Vector3(pile.size.x, 1f, pile.size.y), stone, true);
                Box(t, "CutBlock", new Vector3(-0.5f, 1.4f, 0f), new Vector3(pile.size.x * 0.6f, 0.8f, pile.size.y * 0.8f), stone, true);
            }
        }

        internal static Transform Child(Transform parent, string name, Vector3 at, float yaw)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f));
            return t;
        }

        internal static void Box(Transform parent, string name, Vector3 at, Vector3 size, Material mat, bool solid, Quaternion? turn = null)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            go.transform.localRotation = turn ?? Quaternion.identity;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            if (!solid) Object.DestroyImmediate(go.GetComponent<Collider>());
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
        }
    }
}
