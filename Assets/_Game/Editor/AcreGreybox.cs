using System.Collections.Generic;
using GraveyardShift.Data;
using UnityEngine;

namespace GraveyardShift.EditorTools
{
    /// <summary>
    /// The Drowned Acre's greybox (map rework, piece 13, 2026-12-10; it was the Waiting List): a soggy field level with the
    /// Potter's Field, a few ankle-deep black pools anyone can wade through (no colliders), plank crossings, graves
    /// slumping into the water at the banks (scenery), the drowned angel in the middle pool, and the solid underside of the
    /// Ossuary Garden's ramp. World XZ throughout.
    /// </summary>
    public static class AcreGreybox
    {
        public const float Floor = -1f;
        public static readonly Vector3 Angel = new(-56, Floor, 49);
        /// <summary>The garden's ramp: where it leaves the gate, and its foot on the acre's floor.</summary>
        public const float RampTop = OssuaryGreybox.East + 0.45f, RampFoot = -65.56f;

        /// <summary>The pools (x, floor, z, radius), the angel's first.</summary>
        public static readonly Vector4[] Pools = { new(-56, Floor, 49, 7), new(-45.8f, Floor, 63.5f, 2.8f), new(-71.5f, Floor, 40.5f, 3), new(-70, Floor, 65.5f, 3.2f) };
        /// <summary>The slow water between pools.</summary>
        public static readonly Vector2[][] Channels =
        {
            new Vector2[] { new(-52, 54.7f), new(-49.6f, 57.2f), new(-45.8f, 63.5f) },
            new Vector2[] { new(-61, 45), new(-64, 42.5f), new(-71.5f, 40.5f) },
        };
        public const float ChannelWidth = 2f;
        /// <summary>The slumped graves on the banks: (x, z) and the pool each slides into.</summary>
        public static readonly (Vector2 at, int pool)[] Slumps =
        {
            (new(-60.8f, 55.2f), 0), (new(-51.2f, 43.6f), 0), (new(-57.6f, 41.8f), 0), (new(-49.2f, 65.4f), 1), (new(-68.8f, 38.2f), 2), (new(-66.4f, 66.4f), 3),
        };

        public static List<Vector2> Outline() => new()
        {
            new(-38, 15), new(-40, 28), new(-36, 42), new(-42, 58), new(-42, 71), new(-57, 75), new(OssuaryGreybox.East, 70), new(OssuaryGreybox.East, 56), new(OssuaryGreybox.East, 34), new(OssuaryGreybox.East, 25), new(-66, 16),
        };

        /// <summary>The ramp's surface at <paramref name="x"/>.</summary>
        public static float RampAt(float x) => Mathf.Lerp(OssuaryGreybox.Floor, Floor, Mathf.InverseLerp(RampTop, RampFoot, x));

        public static void Build(Transform root)
        {
            var stone = DistrictGreybox.Mat("M_Greybox_ChapelStone", new Color(0.43f, 0.41f, 0.55f));
            var pale = DistrictGreybox.Mat("M_Greybox_Headstone", new Color(0.62f, 0.60f, 0.72f));
            var dark = DistrictGreybox.Mat("M_Greybox_BrokenEarth", new Color(0.25f, 0.17f, 0.13f));
            var wood = DistrictGreybox.Mat("M_Greybox_LogStack", new Color(0.62f, 0.45f, 0.28f));
            var coffin = DistrictGreybox.Mat("M_Greybox_ShackWood", new Color(0.42f, 0.30f, 0.20f));

            Water(TerraceGreybox.ChapelSolid(root, "Water"), DistrictGreybox.Mat("M_Greybox_Water", new Color(0.05f, 0.10f, 0.16f)), pale);

            var planks = TerraceGreybox.ChapelSolid(root, "Planks");
            Crossing(planks, new Vector2(-49.6f, 57.2f), -32f, wood);
            Crossing(planks, new Vector2(-63.4f, 42.9f), -47f, wood);

            var slumps = TerraceGreybox.ChapelSolid(root, "SlumpedGraves");
            foreach (var (at, pool) in Slumps)
            {
                var to = new Vector2(Pools[pool].x, Pools[pool].z) - at;
                var t = QuarryGreybox.Child(slumps, "SlumpedGrave", new Vector3(at.x, Floor, at.y), Mathf.Atan2(to.x, to.y) * Mathf.Rad2Deg);
                var tilt = Quaternion.Euler(16f, 0f, 0f); // its front sinking toward the water
                QuarryGreybox.Box(t, "Bank", new Vector3(0f, 0.1f, 0f), new Vector3(1.9f, 0.7f, 2.6f), dark, true, tilt);
                QuarryGreybox.Box(t, "Headstone", new Vector3(0.1f, 0.9f, -0.9f), new Vector3(0.8f, 1f, 0.2f), pale, false, Quaternion.Euler(24f, 0f, 9f));
                QuarryGreybox.Box(t, "CoffinCorner", new Vector3(-0.2f, 0.05f, 1.2f), new Vector3(0.8f, 0.4f, 0.9f), coffin, false, Quaternion.Euler(22f, 14f, 0f));
            }

            // Solid ground under the garden's ramp, so nobody walks (and nothing rolls) beneath it.
            var ramp = TerraceGreybox.ChapelSolid(root, "RampBody");
            const int steps = 12;
            for (int i = 0; i < steps; i++)
            {
                float x0 = Mathf.Lerp(RampTop, RampFoot, i / (float)steps), x1 = Mathf.Lerp(RampTop, RampFoot, (i + 1f) / steps);
                float top = RampAt(x1) - 0.1f;
                if (top < Floor + 0.1f) break;
                QuarryGreybox.Box(ramp, "RampBody", new Vector3((x0 + x1) * 0.5f, (top + Floor) * 0.5f, OssuaryGreybox.Axis), new Vector3(x1 - x0, top - Floor, 4.7f), stone, true);
            }

            var angel = TerraceGreybox.ChapelSolid(root, "DrownedAngel"); // the figure itself is on the skyline
            angel.position = Angel;
            var ring = new List<Vector2>();
            for (int k = 0; k < 10; k++) ring.Add(new Vector2(Mathf.Cos(k * 0.2f * Mathf.PI), Mathf.Sin(k * 0.2f * Mathf.PI)) * 3.3f);
            var go = new GameObject("Blocker");
            go.transform.SetParent(angel, false);
            go.AddComponent<MeshCollider>().sharedMesh = QuarryGreybox.Prism("SM_DrownedAngelBlocker", ring, -0.1f, 9f);
        }

        static void Water(Transform t, Material water, Material pale)
        {
            for (int i = 0; i < Pools.Length; i++)
            {
                var pool = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                pool.name = "Pool";
                Object.DestroyImmediate(pool.GetComponent<Collider>());
                pool.transform.SetParent(t, false);
                pool.transform.position = new Vector3(Pools[i].x, Floor + 0.02f, Pools[i].z);
                pool.transform.localScale = new Vector3(Pools[i].w * 2f, 0.01f, Pools[i].w * 2f);
                pool.GetComponent<MeshRenderer>().sharedMaterial = water;
            }
            foreach (var line in Channels)
                for (int k = 1; k < line.Length; k++)
                {
                    Vector2 a = line[k - 1], b = line[k], mid = (a + b) * 0.5f;
                    QuarryGreybox.Box(t, "Channel", new Vector3(mid.x, Floor + 0.012f, mid.y), new Vector3(ChannelWidth, 0.02f, Vector2.Distance(a, b) + 0.6f), water, false,
                        Quaternion.LookRotation(new Vector3(b.x - a.x, 0f, b.y - a.y)));
                }
            // Old stones standing in the water.
            foreach (var (x, z, yaw) in new[] { (-52.2f, 51.5f, 40f), (-59.9f, 46.6f, -20f), (-53.8f, 44.9f, 10f), (-71.8f, 41.6f, 70f), (-70.4f, 66.4f, -35f) })
                QuarryGreybox.Box(t, "DrownedStone", new Vector3(x, Floor + 0.3f, z), new Vector3(0.8f, 0.9f, 0.2f), pale, false, Quaternion.Euler(14f, yaw, 9f));
        }

        /// <summary>A plank crossing laid flush with the ground (no collider: there is firm mud under it), the path running along its yaw.</summary>
        static void Crossing(Transform parent, Vector2 at, float yaw, Material wood)
        {
            var t = QuarryGreybox.Child(parent, "PlankBridge", new Vector3(at.x, Floor, at.y), yaw);
            for (int k = 0; k < 9; k++)
                QuarryGreybox.Box(t, "Plank", new Vector3(k % 2 * 0.15f, 0.04f, -2f + k * 0.5f), new Vector3(3.2f, 0.05f, 0.42f), wood, false);
            foreach (float x in new[] { -1.7f, 1.8f })
                foreach (float z in new[] { -2f, 2f })
                    QuarryGreybox.Box(t, "Post", new Vector3(x, 0.4f, z), new Vector3(0.28f, 0.8f, 0.28f), wood, false);
        }

        /// <summary>The drowned angel, drawn past the fog: bowed over a tomb, wings broken, turned toward the gate.</summary>
        internal static void Skyline(Transform root, Material stone)
        {
            var p = new MapBuilder.Parts();
            void Limb(Vector3 a, Vector3 b, float width, float depth) =>
                p.Box((a + b) * 0.5f, new Vector3(width, Vector3.Distance(a, b) + width * 0.5f, depth), Quaternion.FromToRotation(Vector3.up, b - a));
            // The gown, spreading into the water, the back bowed forward over the pillar.
            p.Lathe(new[] { (2.8f, -0.1f), (2.3f, 1f), (1.5f, 2.8f), (1.2f, 4f), (1.35f, 4.9f), (0.7f, 5.5f), (0f, 5.6f) }, 10, Matrix4x4.TRS(new Vector3(0f, 0f, -0.9f), Quaternion.Euler(15f, 0f, 0f), Vector3.one));
            // The broken pillar it weeps on.
            p.Box(new Vector3(0.3f, 0.3f, 2f), new Vector3(2f, 0.8f, 1.8f), Quaternion.identity);
            p.Box(new Vector3(0.3f, 2f, 2f), new Vector3(1.4f, 3.2f, 1.3f), Quaternion.Euler(0f, 0f, 3f));
            p.Box(new Vector3(0.3f, 3.7f, 2f), new Vector3(1.9f, 0.4f, 1.7f), Quaternion.identity);
            // The arms folded on it and the face hidden in them.
            Limb(new Vector3(-1.3f, 4.8f, 0.4f), new Vector3(-1.2f, 4f, 1.9f), 0.8f, 0.8f);
            Limb(new Vector3(1.3f, 4.8f, 0.4f), new Vector3(1.6f, 4f, 1.9f), 0.8f, 0.8f);
            Limb(new Vector3(-1.2f, 4.1f, 2.2f), new Vector3(1.5f, 4.1f, 2.2f), 0.7f, 0.7f);
            p.Lathe(new[] { (0.6f, 0f), (1f, 0.5f), (1.05f, 1f), (0.7f, 1.6f), (0f, 1.8f) }, 8, Matrix4x4.TRS(new Vector3(0.1f, 4.4f, 0.9f), Quaternion.Euler(35f, 0f, 0f), Vector3.one));
            // The wings: up and out from the back to a wrist, the long feathers hanging from them. The right one is broken short.
            foreach (float side in new[] { -1f, 1f })
            {
                bool broken = side > 0f;
                var root0 = new Vector3(side * 0.7f, 4.6f, -0.9f);
                var wrist = new Vector3(side * 2.4f, broken ? 6.6f : 8f, -1.5f);
                var tip = new Vector3(side * (broken ? 3.1f : 4.2f), broken ? 5.8f : 6.6f, -1.8f);
                Limb(root0, wrist, 0.7f, 0.6f);
                Limb(wrist, tip, 0.6f, 0.5f);
                int n = broken ? 4 : 6;
                for (int k = 0; k < n; k++)
                {
                    float f = (k + 0.5f) / n;
                    var top = f < 0.5f ? Vector3.Lerp(root0, wrist, f * 2f) : Vector3.Lerp(wrist, tip, f * 2f - 1f);
                    float length = (broken ? 2.6f : 4.2f) * (0.65f + 0.35f * f) * (k % 2 == 0 ? 1f : 0.86f);
                    Limb(top, top + new Vector3(side * (0.1f + 0.25f * f), -length, -0.25f), 1.1f, 0.3f);
                }
            }
            p.Build(root, "Silhouette_DrownedAngel", Angel, Quaternion.Euler(0f, 128f, 0f), stone);
        }
    }
}
