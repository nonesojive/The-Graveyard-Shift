using System.Collections.Generic;
using GraveyardShift.Data;
using UnityEditor;
using UnityEngine;

namespace GraveyardShift.EditorTools
{
    /// <summary>
    /// The Ossuary Garden's greybox (map rework, piece 12, 2026-12-10): hedged beds of graves either side of a straight
    /// path, bone arches over it, the mana fountain at its far end under a great stone skull, and a wall of skull niches
    /// round it all. World XZ throughout. Standing by the fountain refills mana (<see cref="Gameplay.Powers.ManaFountain"/>).
    /// </summary>
    public static class OssuaryGreybox
    {
        public const float Floor = 3f, Axis = 52f, PoolRadius = 6f, East = -77f;
        public static readonly Vector3 Pool = new(-117.5f, Floor, Axis), Skull = new(-124f, Floor, Axis);

        /// <summary>The space a grave takes along its bed; each row's beds as (east end's x, graves).</summary>
        const float Pitch = 3.4f, EndHedge = 0.4f;
        static readonly (float x, int graves)[] s_beds = { (-82f, 4), (-99.7f, 3) };
        /// <summary>Each row's middle, from the axis: an inner row by the main path and an outer one by the side path.</summary>
        static readonly float[] s_rows = { 5f, 13f, -5f, -13f };

        public static List<Vector2> Outline() => new()
        {
            new(East, 34), new(East, 56), new(East, 70), new(-123, 70), new(-130, 62), new(-130, 42), new(-123, 34),
        };

        /// <summary>Every grave, its bed's open side (toward the axis) ahead of it.</summary>
        public static List<MapLayout.PlotSpot> Plots()
        {
            var list = new List<MapLayout.PlotSpot>();
            foreach (float row in s_rows)
                foreach (var (x, n) in s_beds)
                    for (int i = 0; i < n; i++)
                        list.Add(new MapLayout.PlotSpot { position = new Vector3(x - EndHedge - Pitch * (i + 0.5f), Floor, Axis + row), yaw = row > 0f ? 180f : 0f });
            return list;
        }

        public static void Build(Transform root)
        {
            var stone = DistrictGreybox.Mat("M_Greybox_ChapelStone", new Color(0.43f, 0.41f, 0.55f));
            var pale = DistrictGreybox.Mat("M_Greybox_Headstone", new Color(0.62f, 0.60f, 0.72f));
            var dark = DistrictGreybox.Mat("M_Greybox_BrokenEarth", new Color(0.25f, 0.17f, 0.13f));
            Hedges(TerraceGreybox.ChapelSolid(root, "Hedges"), DistrictGreybox.Mat("M_Greybox_Hedge", new Color(0.17f, 0.29f, 0.22f)));
            Wall(TerraceGreybox.ChapelSolid(root, "SkullWall"), stone, pale, dark);

            var arches = TerraceGreybox.ChapelSolid(root, "BoneArches");
            var bone = DistrictGreybox.Mat("M_Greybox_Bone", new Color(0.78f, 0.74f, 0.66f));
            foreach (float x in new[] { -80.3f, -96.2f }) Arch(arches, new Vector3(x, Floor, Axis), 90f, 2.3f, bone);
            foreach (float s in new[] { -5f, 5f }) Arch(arches, new Vector3(-98.05f, Floor, Axis + s), 0f, 1.5f, bone);

            Fountain(TerraceGreybox.ChapelSolid(root, "ManaFountain"), stone, dark);
        }

        static void Hedges(Transform t, Material hedge)
        {
            const float h = 1f;
            foreach (float row in s_rows)
                foreach (var (x, n) in s_beds)
                {
                    float w = n * Pitch + EndHedge * 2f, back = Mathf.Sign(row);
                    QuarryGreybox.Box(t, "Hedge", new Vector3(x - w * 0.5f, Floor + h * 0.5f, Axis + row + back * 2.3f), new Vector3(w, h, 0.5f), hedge, true);
                    foreach (float end in new[] { x - EndHedge * 0.5f, x - w + EndHedge * 0.5f })
                        QuarryGreybox.Box(t, "Hedge", new Vector3(end, Floor + h * 0.5f, Axis + row + back * 0.2f), new Vector3(EndHedge, h, 4.2f), hedge, true);
                }
        }

        /// <summary>A stone wall just inside the fence, all round but the gate's side, a skull niche every few metres.</summary>
        static void Wall(Transform t, Material stone, Material pale, Material dark)
        {
            var o = Outline();
            var middle = new Vector2(-104f, Axis);
            for (int i = 0; i < o.Count; i++)
            {
                Vector2 a = o[i], b = o[(i + 1) % o.Count];
                if (Mathf.Approximately(a.x, East) && Mathf.Approximately(b.x, East)) continue;
                var dir = (b - a).normalized;
                var inward = new Vector2(-dir.y, dir.x);
                if (Vector2.Dot(middle - a, inward) < 0f) inward = -inward;
                float len = Vector2.Distance(a, b);
                var mid = (a + b) * 0.5f + inward * 0.7f;
                var turn = Quaternion.LookRotation(new Vector3(inward.x, 0f, inward.y));
                QuarryGreybox.Box(t, "Wall", new Vector3(mid.x, Floor + 1.5f, mid.y), new Vector3(len, 3f, 0.6f), stone, true, turn);
                int n = Mathf.Max(1, Mathf.FloorToInt(len / 5f));
                for (int k = 0; k < n; k++)
                {
                    var p = Vector2.Lerp(a, b, (k + 0.5f) / n) + inward * 1f;
                    QuarryGreybox.Box(t, "Niche", new Vector3(p.x, Floor + 1.7f, p.y), new Vector3(1.4f, 1.5f, 0.1f), dark, false, turn);
                    QuarryGreybox.Box(t, "NicheSkull", new Vector3(p.x, Floor + 1.7f, p.y), new Vector3(0.7f, 0.8f, 0.4f), pale, false, turn);
                }
            }
        }

        /// <summary>A bone arch: two posts <paramref name="half"/> m either side of <paramref name="at"/>, and a bent bone over them.</summary>
        static void Arch(Transform parent, Vector3 at, float yaw, float half, Material bone)
        {
            var t = QuarryGreybox.Child(parent, "BoneArch", at, yaw);
            foreach (float s in new[] { -1f, 1f })
            {
                QuarryGreybox.Box(t, "Post", new Vector3(s * half, 1.4f, 0f), new Vector3(0.5f, 2.8f, 0.5f), bone, true);
                QuarryGreybox.Box(t, "Knuckle", new Vector3(s * half, 2.9f, 0f), new Vector3(0.9f, 0.5f, 0.7f), bone, false);
                var lean = new Vector3(-s * half, 1f, 0f);
                QuarryGreybox.Box(t, "Rib", new Vector3(s * half * 0.5f, 3.5f, 0f), new Vector3(lean.magnitude + 0.2f, 0.45f, 0.45f), bone, false,
                    Quaternion.Euler(0f, 0f, -s * Mathf.Atan2(1f, half) * Mathf.Rad2Deg));
            }
            QuarryGreybox.Box(t, "Skull", new Vector3(0f, 4.1f, 0f), new Vector3(0.8f, 0.9f, 0.7f), bone, false);
        }

        static void Fountain(Transform t, Material stone, Material dark)
        {
            t.position = Pool; // local +X faces the gate
            t.gameObject.AddComponent<Gameplay.Powers.ManaFountain>().reach = PoolRadius + 2.5f;
            var mana = Mana();
            const int n = 20;
            for (int k = 0; k < n; k++)
            {
                float a = 360f / n * k;
                QuarryGreybox.Box(t, "PoolRim", Quaternion.Euler(0f, a, 0f) * new Vector3(0f, 0.35f, PoolRadius - 0.3f), new Vector3(1.95f, 0.7f, 0.6f), stone, false, Quaternion.Euler(0f, a, 0f));
            }
            var pool = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pool.name = "ManaPool";
            Object.DestroyImmediate(pool.GetComponent<Collider>());
            pool.transform.SetParent(t, false);
            pool.transform.localPosition = new Vector3(0f, 0.25f, 0f);
            pool.transform.localScale = new Vector3(PoolRadius * 2f - 0.8f, 0.2f, PoolRadius * 2f - 0.8f);
            pool.GetComponent<MeshRenderer>().sharedMaterial = mana;

            // Broken steps down from the skull's mouth, the mana running over them.
            foreach (var (x, top, w) in new[] { (-4.1f, 3f, 5f), (-2.9f, 2.1f, 6f), (-1.7f, 1.2f, 7f) })
            {
                QuarryGreybox.Box(t, "Step", new Vector3(x, top * 0.5f, 0f), new Vector3(1.6f, top, w), stone, false);
                QuarryGreybox.Box(t, "ManaStep", new Vector3(x + 0.45f, top * 0.5f + 0.05f, 0f), new Vector3(0.8f, top, w * 0.4f), mana, false);
            }
            QuarryGreybox.Box(t, "ManaFall", new Vector3(-3.5f, 3.7f, 0f), new Vector3(0.5f, 1.5f, 1.4f), mana, false);

            // The skull's eyes, nose and mouth (the head itself is on the skyline).
            foreach (float s in new[] { -1f, 1f })
                QuarryGreybox.Box(t, "EyeSocket", new Vector3(-3.4f, 7f, s * 1.35f), new Vector3(0.6f, 1.5f, 1.4f), dark, false, Quaternion.Euler(s * 10f, 0f, 0f));
            QuarryGreybox.Box(t, "Nose", new Vector3(-3.35f, 5.7f, 0f), new Vector3(0.6f, 0.9f, 0.6f), dark, false);
            QuarryGreybox.Box(t, "Mouth", new Vector3(-3.6f, 4.3f, 0f), new Vector3(0.6f, 0.8f, 2.2f), dark, false);

            MineGreybox.Pool(t, new Vector3(1f, 0.04f, 0f), 19f);
            var green = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Art/Atmosphere/M_GlowPool_Portal.mat");
            if (green != null) t.GetChild(t.childCount - 1).GetComponent<MeshRenderer>().sharedMaterial = green;

            // Whole, so nothing lands in the pool and nobody climbs the skull; pools are drawn up to, not into.
            Collide(t, Ring(PoolRadius, n), "SM_ManaPoolBlocker", 3.5f);
            Collide(t, new List<Vector2> { new(-2.6f, -4f), new(-2.6f, 4f), new(-10f, 4f), new(-10f, -4f) }, "SM_GreatSkullBlocker", 9f);
        }

        /// <summary>The great skull, drawn past the fog: a mound, the jaw, cheeks and cranium.</summary>
        internal static void Skyline(Transform root, Material bone)
        {
            var p = new MapBuilder.Parts();
            p.Box(new Vector3(-0.6f, 1.6f, 0f), new Vector3(5f, 3.2f, 7.4f), Quaternion.identity);
            p.Box(new Vector3(1.2f, 3.6f, 0f), new Vector3(3.2f, 1f, 3.4f), Quaternion.identity); // the lower jaw
            p.Box(new Vector3(1.3f, 5.2f, 0f), new Vector3(3.2f, 1.2f, 3.2f), Quaternion.identity); // the upper
            foreach (float s in new[] { -1f, 1f })
            {
                p.Box(new Vector3(1.4f, 6f, s * 2.4f), new Vector3(2.6f, 0.9f, 1.2f), Quaternion.Euler(s * 15f, 0f, 0f)); // the cheeks
                p.Box(new Vector3(2f, 8.1f, s * 1.3f), new Vector3(2.4f, 0.8f, 2.2f), Quaternion.Euler(s * 14f, 0f, 0f)); // the sad brows
            }
            p.Lathe(new[] { (2f, 3.1f), (2.6f, 5f), (3.3f, 6.6f), (3.5f, 8f), (3f, 9.4f), (1.9f, 10.3f), (0f, 10.7f) }, 12, Matrix4x4.TRS(new Vector3(-0.4f, 0f, 0f), Quaternion.identity, new Vector3(0.95f, 1f, 1f)));
            p.Build(root, "Silhouette_GreatSkull", Skull, Quaternion.identity, bone);
        }

        /// <summary>The mana: unlit and over-bright, so bloom catches it (no light).</summary>
        internal static Material Mana()
        {
            const string path = "Assets/_Game/Art/Materials/Greybox/M_Greybox_Mana.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                AssetDatabase.CreateAsset(m, path);
            }
            m.SetColor("_BaseColor", new Color(0.28f, 1.35f, 0.48f));
            EditorUtility.SetDirty(m);
            return m;
        }

        static List<Vector2> Ring(float r, int n)
        {
            var p = new List<Vector2>();
            for (int k = 0; k < n; k++) p.Add(new Vector2(Mathf.Cos(k * 2f * Mathf.PI / n), Mathf.Sin(k * 2f * Mathf.PI / n)) * r);
            return p;
        }

        static void Collide(Transform parent, List<Vector2> outline, string mesh, float height)
        {
            var go = new GameObject("Blocker");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshCollider>().sharedMesh = QuarryGreybox.Prism(mesh, outline, -0.1f, height);
        }
    }
}
