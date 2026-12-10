using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GraveyardShift.EditorTools
{
    /// <summary>
    /// The Old Mine's greybox (map rework, piece 5, 2026-12-09; spec 2026-12-09-old-mine-greybox-design.md): the quarry's
    /// mountain carried on south round an outdoor mine yard, and a tunnel under the reaper's scythe into one big cavern,
    /// its far half a burial chamber. All plain blocks until the art pass. The reaper and the peaks are drawn by
    /// <see cref="MapBuilder.Silhouettes"/>.
    /// </summary>
    public static class MineGreybox
    {
        public const float YardWest = 120f, YardEast = 148f, YardNorth = 8f, YardSouth = -28f;
        public const float TunnelHalf = 4f, TunnelEnd = 160f, TunnelHeight = 8f;
        /// <summary>The cavern's ceiling (the lower rock's top) and the mountain's top.</summary>
        public const float Ceiling = 12f, Top = 22f;
        public static readonly Vector2 CavernCentre = new(179f, -3f), CavernRadius = new(20f, 19f);

        /// <summary>The burial chamber: pillars up to the roof, coffins along the far wall, a small reaper between them.</summary>
        public static readonly Vector2[] Pillars = { new(174f, -13f), new(174f, 7f), new(184f, -13f), new(184f, 7f) };
        public static readonly Vector2 Statue = new(190f, -3f);

        /// <summary>
        /// The rock's inner edge, from the yard's north-east corner into the tunnel, round the cavern and back out to its
        /// south-east corner; <paramref name="grow"/> metres further into the rock (the district's outline is this at 1 m,
        /// so its fence and blockers are inside the rock, like the quarry's).
        /// </summary>
        public static List<Vector2> InnerEdge(float grow)
        {
            var o = new List<Vector2>
            {
                new(YardEast + grow, YardNorth + grow), new(YardEast + grow, TunnelHalf + grow), new(TunnelEnd - grow, TunnelHalf + grow),
            };
            for (int k = 0; k < 18; k++)
            {
                float a = (150f - 18f * k) * Mathf.Deg2Rad;
                o.Add(CavernCentre + new Vector2(Mathf.Cos(a) * (CavernRadius.x + grow), Mathf.Sin(a) * (CavernRadius.y + grow)));
            }
            o.Add(new(TunnelEnd - grow, -TunnelHalf - grow));
            o.Add(new(YardEast + grow, -TunnelHalf - grow));
            o.Add(new(YardEast + grow, YardSouth - grow));
            return o;
        }

        /// <summary>The district's outline: the yard (its fence shows on the west side only) and everything inside the rock.</summary>
        public static List<Vector2> DistrictOutline()
        {
            var o = InnerEdge(1f);
            o.Add(new(126f, YardSouth - 1f));
            o.Add(new(YardWest, -20f));
            o.Add(new(YardWest, YardNorth + 1f));
            return o;
        }

        /// <summary>The rock up to the cavern's ceiling, with the yard, tunnel and cavern cut out of its west side.</summary>
        public static List<Vector2> LowerRock(float grow = 0f)
        {
            var o = new List<Vector2> { new(128f, YardNorth + grow) };
            o.AddRange(InnerEdge(grow));
            o.AddRange(new Vector2[] { new(124f, YardSouth - grow), new(130f, -46f), new(212f, -46f), new(212f, 92f), new(128f, 92f) });
            return o;
        }

        /// <summary>The rock above the ceiling, set back 5 m round the yard: the ledge the reaper leans off.</summary>
        static List<Vector2> UpperRock() => new()
        {
            new(133f, 92f), new(133f, YardNorth + 5f), new(YardEast + 5f, YardNorth + 5f), new(YardEast + 5f, YardSouth - 5f),
            new(133f, YardSouth - 5f), new(136f, -42f), new(212f, -42f), new(212f, 92f),
        };

        /// <summary>The peaks on the mountain's top: x, z, radius, height above it.</summary>
        public static readonly (float x, float z, float r, float h)[] Peaks =
        {
            (174, 6, 18, 22), (168, 38, 22, 32), (188, -20, 18, 18), (192, 24, 18, 26), (160, -24, 7, 9), (190, 64, 20, 30),
        };

        /// <summary>The mine's mountain under <paramref name="map"/>: the rock round the yard, the tunnel's roof and the rock over it all, kept off the NavMesh.</summary>
        public static void Mountain(Transform map, Material rock, Material rockFar)
        {
            var root = new GameObject("MineMountain").transform;
            root.SetParent(map, false);
            var mod = root.gameObject.AddComponent<Unity.AI.Navigation.NavMeshModifier>();
            mod.overrideArea = true;
            mod.area = 1; // Not Walkable
            Rock(root, "MineRock", QuarryGreybox.Prism("SM_MineRock", LowerRock(), -0.5f, Ceiling), rock);
            Rock(root, "MineTunnelRoof", QuarryGreybox.Prism("SM_MineTunnelRoof",
                new List<Vector2> { new(YardEast, TunnelHalf), new(TunnelEnd, TunnelHalf), new(TunnelEnd, -TunnelHalf), new(YardEast, -TunnelHalf) }, TunnelHeight, Ceiling, true), rock);
            // Over the ceiling: solid and shadowing on the ordinary layer, drawn on the skyline's (seen from down the road).
            var upper = QuarryGreybox.Prism("SM_MineRockUpper", UpperRock(), Ceiling, Top, true);
            var solid = Rock(root, "MineRockUpper", upper, rock);
            solid.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.ShadowsOnly;
            Far(root, "Silhouette_MineRock", upper, rockFar);
            // And the rock under it, a hand's depth inside the real face: what shows once that is past the 68 m cull.
            Far(root, "Silhouette_MineRockLower", QuarryGreybox.Prism("SM_MineRockFar", LowerRock(0.3f), -0.5f, Ceiling), rockFar);
        }

        static void Far(Transform root, string name, Mesh mesh, Material mat)
        {
            var drawn = new GameObject(name) { layer = Gameplay.Rendering.LayerCullDistances.SilhouetteLayer };
            drawn.transform.SetParent(root, false);
            drawn.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = drawn.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        static GameObject Rock(Transform root, string name, Mesh mesh, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            return go;
        }

        /// <summary>A warm pool of fake light on the floor (no lights: the budget is two).</summary>
        internal static void Pool(Transform parent, Vector3 at, float width)
        {
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "GlowPool";
            Object.DestroyImmediate(quad.GetComponent<Collider>());
            quad.transform.SetParent(parent, false);
            quad.transform.localPosition = at;
            quad.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            quad.transform.localScale = Vector3.one * width;
            var r = quad.GetComponent<MeshRenderer>();
            r.sharedMaterial = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Art/Atmosphere/M_GlowPool_Warm.mat");
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        /// <summary>The tunnel's timbers and lanterns, and the burial chamber's pillars, coffins and statue, under the mine's Greybox root.</summary>
        public static void Build(Transform root)
        {
            var stone = DistrictGreybox.Mat("M_Greybox_Headstone", new Color(0.62f, 0.60f, 0.72f));
            var wood = DistrictGreybox.Mat("M_Greybox_CraneWood", new Color(0.50f, 0.34f, 0.20f));
            var lantern = DistrictKit.Materials().lanternGlow;

            for (int k = 0; k < 2; k++)
            {
                var frame = QuarryGreybox.Child(root, "MineTimber_" + (k + 1), new Vector3(YardEast + 3f + 6f * k, 0f, 0f), 0f);
                foreach (float z in new[] { -3.6f, 3.6f })
                {
                    QuarryGreybox.Box(frame, "Post", new Vector3(0f, 3.6f, z), new Vector3(0.7f, 7.2f, 0.7f), wood, true);
                    QuarryGreybox.Box(frame, "Lantern", new Vector3(-0.4f, 4.2f, z * 0.85f), new Vector3(0.35f, 0.5f, 0.35f), lantern, false);
                }
                Pool(frame, new Vector3(0f, 0.04f, 0f), 7f);
                QuarryGreybox.Box(frame, "Beam", new Vector3(0f, 7.4f, 0f), new Vector3(0.8f, 0.7f, 7.9f), wood, false);
            }
            for (int i = 0; i < Pillars.Length; i++)
            {
                var pillar = QuarryGreybox.Child(root, "BurialPillar_" + (i + 1), new Vector3(Pillars[i].x, 0f, Pillars[i].y), 0f);
                QuarryGreybox.Box(pillar, "Shaft", new Vector3(0f, Ceiling * 0.5f, 0f), new Vector3(1.5f, Ceiling, 1.5f), stone, true);
                QuarryGreybox.Box(pillar, "Base", new Vector3(0f, 0.4f, 0f), new Vector3(2.2f, 0.8f, 2.2f), stone, true);
                QuarryGreybox.Box(pillar, "Lantern", new Vector3(-0.95f, 3f, 0f), new Vector3(0.45f, 0.7f, 0.45f), lantern, false);
                Pool(pillar, new Vector3(-1.6f, 0.04f, 0f), 8f);
            }
            // Coffins stood in two rows along the far wall, each facing the middle.
            var coffins = QuarryGreybox.Child(root, "BurialCoffins", Vector3.zero, 0f);
            for (int row = 0; row < 2; row++)
                for (int k = -3; k <= 3; k++)
                {
                    float a = k * 18f * Mathf.Deg2Rad;
                    var at = CavernCentre + new Vector2(Mathf.Cos(a) * (CavernRadius.x - 0.7f), Mathf.Sin(a) * (CavernRadius.y - 0.7f));
                    QuarryGreybox.Box(coffins, "WallCoffin", new Vector3(at.x, 1.6f + 3.6f * row, at.y), new Vector3(0.8f, 2.8f, 1.5f), stone, false, Quaternion.Euler(0f, -k * 18f, 0f));
                }
            var statue = QuarryGreybox.Child(root, "SmallReaper", new Vector3(Statue.x, 0f, Statue.y), 0f);
            QuarryGreybox.Box(statue, "Plinth", new Vector3(0f, 0.6f, 0f), new Vector3(2.2f, 1.2f, 2.2f), stone, true);
            QuarryGreybox.Box(statue, "Robe", new Vector3(0f, 2.5f, 0f), new Vector3(1.2f, 2.6f, 1.4f), stone, false);
            QuarryGreybox.Box(statue, "Hood", new Vector3(-0.1f, 4.2f, 0f), new Vector3(0.9f, 1f, 0.9f), stone, false, Quaternion.Euler(45f, 0f, 0f));
            QuarryGreybox.Box(statue, "Scythe", new Vector3(-0.6f, 3f, 1f), new Vector3(0.15f, 4f, 0.15f), wood, false);
            QuarryGreybox.Box(statue, "Blade", new Vector3(-0.6f, 4.9f, 0.3f), new Vector3(0.12f, 0.4f, 1.6f), stone, false, Quaternion.Euler(-12f, 0f, 0f));
        }
    }
}
