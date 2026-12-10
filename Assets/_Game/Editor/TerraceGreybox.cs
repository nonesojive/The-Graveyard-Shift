using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace GraveyardShift.EditorTools
{
    /// <summary>
    /// The Family Terraces' greybox (map rework, piece 10, 2026-12-10): a hill cut into three ledges, each 3 m above the
    /// last, behind crumbling walls with coffins poking out of them; a ramp up each wall; and at the top a huge stone face
    /// over the family vault's door, carved in a cliff. World XZ throughout.
    /// </summary>
    public static class TerraceGreybox
    {
        public const float Bottom = 3f, Middle = 6f, Top = 9f, CliffTop = 20f;
        public static readonly Vector3 Vault = new(-122f, Top, -58f);
        /// <summary>The ramps (a Rect's y is z): the first climbs north to the middle ledge, the second south to the top.</summary>
        public static readonly Rect RampUp = Rect.MinMaxRect(-93.4f, -59f, -89.1f, -46f), RampTop = Rect.MinMaxRect(-107f, -63f, -102.7f, -50f);

        static List<Vector2> P(params float[] xz)
        {
            var list = new List<Vector2>(xz.Length / 2);
            for (int i = 0; i + 1 < xz.Length; i += 2) list.Add(new Vector2(xz[i], xz[i + 1]));
            return list;
        }

        public static List<Vector2> Outline() => P(-80, -38, -78, -58, -83, -79, -96, -84, -109, -86, -122, -79, -129, -58, -119, -37, -109, -32, -94, -29);

        public static List<Vector2> BottomFloor() => P(-80, -38, -78, -58, -83, -79, -96, -84, -95, -70, -93.4f, -60, -93.4f, -46, -89.1f, -46, -89.1f, -41.6f, -93.4f, -41.6f, -94, -29);
        public static List<Vector2> MiddleFloor() => P(-94, -29, -109, -32, -107.3f, -42, -107, -50, -107, -63, -102.7f, -63, -102.7f, -67.4f, -107, -67.4f, -108.5f, -76, -109, -86,
            -96, -84, -95, -70, -93.4f, -60, -93.4f, -46, -89.1f, -46, -89.1f, -41.6f, -93.4f, -41.6f);
        static readonly List<Vector2> s_cliffFoot = P(-118, -36.5f, -120, -46, -122, -52, -122, -64, -120, -70, -120, -80.08f);
        static readonly List<Vector2> s_topWall = P(-109, -86, -108.5f, -76, -107, -67.4f, -102.7f, -67.4f, -102.7f, -63, -107, -63, -107, -50, -107.3f, -42);

        /// <summary>The top ledge's floor, up to the cliff's foot.</summary>
        public static List<Vector2> TopFloor()
        {
            var p = P(-109, -32);
            p.AddRange(s_cliffFoot);
            p.AddRange(s_topWall);
            return p;
        }

        /// <summary>The top ledge with the cliff behind it: to the district's outline.</summary>
        public static List<Vector2> TopLedge()
        {
            var p = P(-109, -32, -119, -37, -129, -58, -122, -79);
            p.AddRange(s_topWall);
            return p;
        }

        /// <summary>The cliff: from its foot on the top ledge back past the outline (so the fence there stands inside the rock).</summary>
        static List<Vector2> Cliff(float back)
        {
            var p = new List<Vector2>();
            foreach (var f in s_cliffFoot) p.Add(f + Vector2.left * back);
            p.AddRange(P(-120, -81.2f, -122.6f, -80.2f, -130.2f, -58, -119.8f, -35.9f));
            return p;
        }

        static List<Vector2> CliffCrown() => P(-122, -43, -123.4f, -52, -123.4f, -64, -122, -75, -124.5f, -74.5f, -130.2f, -58, -123.8f, -44.5f);

        public static void Build(Transform root)
        {
            var stone = DistrictGreybox.Mat("M_Greybox_ChapelStone", new Color(0.43f, 0.41f, 0.55f));
            var pale = DistrictGreybox.Mat("M_Greybox_Headstone", new Color(0.62f, 0.60f, 0.72f));
            var dirt = DistrictGreybox.Mat("M_Greybox_BrokenEarth", new Color(0.25f, 0.17f, 0.13f));
            var wood = DistrictGreybox.Mat("M_Greybox_CraneWood", new Color(0.50f, 0.34f, 0.20f));

            LedgeWalls(root, stone);
            Wedge(root, "LedgeRamp_Middle", RampUp, Bottom, Middle, true, stone);
            Wedge(root, "LedgeRamp_Top", RampTop, Middle, Top, false, stone);
            Coping(ChapelSolid(root, "BrokenWalls"), stone);

            var t = QuarryGreybox.Child(root, "WallCoffins", Vector3.zero, 0f);
            foreach (var (x, z, floor, tilt) in new[] { (-93.6f, -36.2f, Middle, 14f), (-95.4f, -75f, Middle, -10f), (-108f, -38f, Top, -12f), (-108f, -73f, Top, 12f) })
            {
                QuarryGreybox.Box(t, "BrokenEarth", new Vector3(x, floor - 1.2f, z), new Vector3(0.7f, 2f, 2.6f), dirt, false, Quaternion.Euler(0f, 0f, tilt));
                QuarryGreybox.Box(t, "CoffinPokingOut", new Vector3(x + 0.5f, floor - 1.1f, z), new Vector3(2.2f, 0.6f, 0.9f), wood, false, Quaternion.Euler(0f, tilt, -12f));
                foreach (float s in new[] { -1f, 0.2f, 1.3f })
                    QuarryGreybox.Box(t, "Rubble", new Vector3(x + 0.8f, floor - 2.9f, z + s), new Vector3(0.6f, 0.35f, 0.5f), stone, false, Quaternion.Euler(0f, 40f * s, 8f));
            }

            foreach (var (x, z) in new[] { (-97.5f, -40f), (-97f, -66.5f) })
            {
                var s = ChapelSolid(root, "MourningStatue");
                s.SetPositionAndRotation(new Vector3(x, Middle, z), Quaternion.Euler(0f, 90f, 0f)); // local +Z faces east, down the hill
                QuarryGreybox.Box(s, "Plinth", new Vector3(0f, 0.5f, 0f), new Vector3(1.3f, 1f, 1.3f), stone, true);
                QuarryGreybox.Box(s, "Robe", new Vector3(0f, 1.9f, 0f), new Vector3(1f, 1.9f, 0.8f), pale, true);
                QuarryGreybox.Box(s, "Hood", new Vector3(0f, 3f, 0.25f), new Vector3(0.7f, 0.8f, 0.8f), pale, false, Quaternion.Euler(25f, 0f, 0f));
            }

            // What you bump into at the cliff (the rock itself is drawn on the skyline).
            var cliff = ChapelSolid(root, "CliffRock");
            Collide(cliff, QuarryGreybox.Prism("SM_TerraceCliff", Cliff(0f), Bottom - 0.1f, Top + 6f));
            VaultDoor(ChapelSolid(root, "FamilyVault"), pale, dirt);
        }

        internal static Transform ChapelSolid(Transform root, string name)
        {
            var t = QuarryGreybox.Child(root, name, Vector3.zero, 0f);
            var mod = t.gameObject.AddComponent<Unity.AI.Navigation.NavMeshModifier>(); // no NavMesh on top of any of it
            mod.overrideArea = true;
            mod.area = UnityEngine.AI.NavMesh.GetAreaFromName("Not Walkable");
            return t;
        }

        static void Collide(Transform parent, Mesh mesh)
        {
            var go = new GameObject("Rock");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
        }

        /// <summary>The faces of the two upper ledges, from each ledge's floor down to the bottom one's, facing out, solid.</summary>
        static void LedgeWalls(Transform root, Material stone)
        {
            var verts = new List<Vector3>();
            var tris = new List<int>();
            foreach (var (o, y) in new[] { (MiddleFloor(), Middle), (TopLedge(), Top) })
            {
                float area = 0f;
                for (int i = 0; i < o.Count; i++) { var p = o[i]; var q = o[(i + 1) % o.Count]; area += p.x * q.y - q.x * p.y; }
                for (int i = 0; i < o.Count; i++)
                {
                    Vector2 a = o[i], b = o[(i + 1) % o.Count];
                    int v = verts.Count;
                    verts.Add(new Vector3(a.x, y, a.y));
                    verts.Add(new Vector3(b.x, y, b.y));
                    verts.Add(new Vector3(b.x, Bottom - 0.1f, b.y));
                    verts.Add(new Vector3(a.x, Bottom - 0.1f, a.y));
                    var outward = new Vector3(b.y - a.y, 0f, a.x - b.x) * Mathf.Sign(area);
                    if (Vector3.Dot(Vector3.Cross(verts[v + 1] - verts[v], verts[v + 2] - verts[v]), outward) >= 0f) tris.AddRange(new[] { v, v + 1, v + 2, v, v + 2, v + 3 });
                    else tris.AddRange(new[] { v, v + 2, v + 1, v, v + 3, v + 2 });
                }
            }
            Solid(root, "LedgeWalls", "SM_TerraceLedgeWalls", verts, tris, stone);
        }

        /// <summary>A solid wedge over <paramref name="r"/>: up from <paramref name="y0"/> to <paramref name="y1"/>, to the north or the south.</summary>
        static void Wedge(Transform root, string name, Rect r, float y0, float y1, bool north, Material mat)
        {
            float zf = north ? r.yMin : r.yMax, zt = north ? r.yMax : r.yMin, down = y0 - 0.1f;
            var v = new List<Vector3>();
            var t = new List<int>();
            var centre = new Vector3(r.center.x, y0 + 0.3f, Mathf.Lerp(zf, zt, 0.6f));
            void Face(params Vector3[] p)
            {
                int k = v.Count;
                v.AddRange(p);
                for (int i = 1; i + 1 < p.Length; i++)
                    if (Vector3.Dot(Vector3.Cross(p[i] - p[0], p[i + 1] - p[0]), (p[0] + p[i] + p[i + 1]) / 3f - centre) >= 0f) t.AddRange(new[] { k, k + i, k + i + 1 });
                    else t.AddRange(new[] { k, k + i + 1, k + i });
            }
            Vector3 fa = new(r.xMin, y0, zf), fb = new(r.xMax, y0, zf), ta = new(r.xMin, y1, zt), tb = new(r.xMax, y1, zt);
            Vector3 fa0 = new(r.xMin, down, zf), fb0 = new(r.xMax, down, zf), ta0 = new(r.xMin, down, zt), tb0 = new(r.xMax, down, zt);
            Face(fa, fb, tb, ta);
            Face(fa, ta, ta0, fa0);
            Face(fb, tb, tb0, fb0);
            Face(ta, tb, tb0, ta0);
            Solid(root, name, "SM_" + name, v, t, mat);
        }

        static void Solid(Transform root, string name, string meshName, List<Vector3> v, List<int> t, Material mat)
        {
            var mesh = new Mesh { name = meshName };
            mesh.SetVertices(v);
            mesh.SetTriangles(t, 0);
            mesh.SetUVs(0, new Vector2[v.Count]);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            mesh = MapBuilder.SaveMesh(mesh);
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
        }

        /// <summary>What is left of the walls' tops: uneven stones with gaps, low enough to hop.</summary>
        static void Coping(Transform t, Material stone)
        {
            var runs = new (List<Vector2> line, float y)[]
            {
                (P(-94, -30, -93.4f, -41.6f, -89.1f, -41.6f, -89.1f, -46), Middle), (P(-93.4f, -60, -95, -70, -96, -83), Middle),
                (P(-109, -33.5f, -107.3f, -42, -107, -50), Top), (P(-102.7f, -63, -102.7f, -67.4f, -107, -67.4f, -108.5f, -76, -109, -85), Top),
            };
            int n = 0;
            foreach (var (line, y) in runs)
                for (int i = 1; i < line.Count; i++)
                {
                    Vector2 a = line[i - 1], b = line[i], d = b - a;
                    int count = Mathf.Max(1, Mathf.RoundToInt(d.magnitude / 1.9f));
                    for (int k = 0; k < count; k++, n++)
                    {
                        if (n * 7 % 5 == 1) continue; // fallen
                        var at = Vector2.Lerp(a, b, (k + 0.5f) / count);
                        float h = 0.35f + 0.15f * (n * 5 % 4);
                        QuarryGreybox.Box(t, "BrokenWall", new Vector3(at.x, y + h * 0.5f - 0.1f, at.y), new Vector3(0.6f, h + 0.2f, d.magnitude / count - 0.1f), stone, true,
                            Quaternion.LookRotation(new Vector3(d.x, 0f, d.y)) * Quaternion.Euler(0f, n * 3 % 7 - 3f, 0f));
                    }
                }
        }

        static void VaultDoor(Transform t, Material pale, Material dark)
        {
            t.position = Vault; // local +X out of the cliff
            QuarryGreybox.Box(t, "VaultDoor", new Vector3(0.2f, 1.9f, 0f), new Vector3(0.6f, 3.8f, 3f), dark, true);
            foreach (float s in new[] { -1f, 1f })
            {
                QuarryGreybox.Box(t, "DoorPost", new Vector3(0.3f, 2f, s * 1.9f), new Vector3(1.2f, 4f, 0.8f), pale, true);
                QuarryGreybox.Box(t, "Lantern", new Vector3(1f, 2.6f, s * 2.7f), new Vector3(0.35f, 0.5f, 0.35f), DistrictKit.Materials().lanternGlow, false);
                MineGreybox.Pool(t, new Vector3(1.4f, 0.04f, s * 2.7f), 4f);
            }
            QuarryGreybox.Box(t, "DoorLintel", new Vector3(0.35f, 4.2f, 0f), new Vector3(1.4f, 0.7f, 5f), pale, false);
        }

        /// <summary>The cliff and the stone face, drawn past the fog.</summary>
        internal static void Skyline(Transform root, Material rock, Material face)
        {
            var cliff = new[] { QuarryGreybox.Prism("SM_Silhouette_TerraceCliff", Cliff(0f), Bottom - 0.1f, Top + 6f), QuarryGreybox.Prism("SM_Silhouette_TerraceCrown", CliffCrown(), Top + 5.9f, CliffTop) };
            foreach (var mesh in cliff)
            {
                var go = new GameObject(mesh.name.Substring(3));
                go.transform.SetParent(root, false);
                go.layer = Gameplay.Rendering.LayerCullDistances.SilhouetteLayer;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = rock;
                r.shadowCastingMode = ShadowCastingMode.Off;
            }

            // Local +X is out of the cliff; the chin just over the door's lintel.
            var p = new MapBuilder.Parts();
            void Box(float x, float y, float z, float sx, float sy, float sz, Quaternion? turn = null) => p.Box(new Vector3(x, y, z), new Vector3(sx, sy, sz), turn ?? Quaternion.identity);
            p.Lathe(new[] { (0.9f, 0f), (1.9f, 1f), (2.5f, 3f), (2.5f, 4.2f), (1.8f, 5.8f), (0f, 6.6f) }, 12, Matrix4x4.TRS(new Vector3(-0.3f, 4.3f, 0f), Quaternion.identity, new Vector3(0.75f, 1f, 1f)));
            Box(1.75f, 7.2f, 0f, 0.7f, 2.1f, 0.6f, Quaternion.Euler(0f, 0f, 12f)); // nose
            Box(1.35f, 5.75f, 0f, 0.6f, 0.4f, 1.3f);                              // lips
            foreach (float s in new[] { -1f, 1f })
            {
                Box(1.3f, 8.5f, s * 1.1f, 0.7f, 0.35f, 1.7f, Quaternion.Euler(s * 12f, -s * 18f, 0f)); // brow, sorrowful
                Box(1.25f, 7.8f, s * 1.1f, 0.6f, 0.55f, 1.2f, Quaternion.Euler(s * 6f, -s * 18f, 0f)); // shut eye
                Box(0f, 6.6f, s * 2.9f, 1.9f, 8f, 0.9f, Quaternion.Euler(s * 5f, 0f, 0f));              // hair
                Box(-0.2f, 5.8f, s * 3.8f, 1.5f, 7f, 0.8f, Quaternion.Euler(s * 9f, 0f, 0f));
                Box(0.1f, 10.4f, s * 1.5f, 2.2f, 0.9f, 2.8f, Quaternion.Euler(s * 24f, 0f, 0f));
            }
            p.Build(root, "Silhouette_StoneFace", Vault, Quaternion.identity, face);
        }
    }
}
