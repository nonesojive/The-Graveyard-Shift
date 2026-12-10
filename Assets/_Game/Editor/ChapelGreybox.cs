using System.Collections.Generic;
using UnityEngine;

namespace GraveyardShift.EditorTools
{
    /// <summary>
    /// The Chapel Ruin's greybox (map rework, piece 9, 2026-12-10): a roofless chapel on the raised churchyard, its door to
    /// the east and a round window over the altar to the west; stairs down before the altar, under the window, into a
    /// vaulted crypt dug below the churchyard; a bell tower leaning on timber props. The crypt's roof stands out of the
    /// ground behind the chapel as a stone block nobody walks on, so nobody works a crypt grave from on top of it.
    /// </summary>
    public static class ChapelGreybox
    {
        /// <summary>The churchyard, and the crypt's floor under it: not below -2.5, where the game takes the player for being in the breakroom (<c>NightController.BreakroomBelowY</c>).</summary>
        public const float Floor = 1.5f, CryptFloor = -2.3f;
        const float RoofUnder = 2.3f, RoofTop = 2.9f;
        const float WallThick = 0.8f, West = -58f, East = -34f, South = -47.5f, North = -34.5f, Mid = -41f;
        /// <summary>The crypt's room and the stairs (world XZ; a Rect's y is z). Between them a passage runs under the altar.</summary>
        public static readonly Rect Crypt = Rect.MinMaxRect(-72f, -47f, West, -35f), Stairs = Rect.MinMaxRect(-56f, -43f, -48.5f, -39f);
        public static readonly Vector3 Tower = new(-37f, Floor, -22.2f);
        public const float TowerLean = 7f;

        /// <summary>Everything dug out, with its walls: no land may lie over it.</summary>
        public static Rect Dug => Rect.MinMaxRect(Crypt.xMin - 1f, Crypt.yMin - 1f, Stairs.xMax + 0.5f, Crypt.yMax + 1f);

        /// <summary>The district's floor less the crypt and its stairs: the (convex) outline cut into convex pieces.</summary>
        public static List<List<Vector2>> FloorPieces(IReadOnlyList<Vector2> outline)
        {
            var pieces = new List<List<Vector2>>();
            void Add(float x0, float z0, float x1, float z1)
            {
                var p = Clip(Clip(Clip(Clip(outline, 1, 0, x0), -1, 0, -x1), 0, 1, z0), 0, -1, -z1);
                if (p.Count >= 3) pieces.Add(p);
            }
            const float far = 1000f;
            Add(-far, -far, Crypt.xMin, far);
            Add(Crypt.xMin, -far, Crypt.xMax, Crypt.yMin);
            Add(Crypt.xMin, Crypt.yMax, Crypt.xMax, far);
            Add(Crypt.xMax, -far, Stairs.xMin, far);
            Add(Stairs.xMin, -far, Stairs.xMax, Stairs.yMin);
            Add(Stairs.xMin, Stairs.yMax, Stairs.xMax, far);
            Add(Stairs.xMax, -far, far, far);
            return pieces;
        }

        /// <summary>The part of a convex polygon where nx*x + nz*z is at least <paramref name="min"/>.</summary>
        static List<Vector2> Clip(IReadOnlyList<Vector2> poly, float nx, float nz, float min)
        {
            var o = new List<Vector2>();
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                float a = poly[j].x * nx + poly[j].y * nz - min, b = poly[i].x * nx + poly[i].y * nz - min;
                if (a >= 0f != b >= 0f) o.Add(Vector2.Lerp(poly[j], poly[i], a / (a - b)));
                if (b >= 0f) o.Add(poly[i]);
            }
            for (int i = o.Count - 1; i > 0; i--) if (Vector2.Distance(o[i], o[i - 1]) < 1e-3f) o.RemoveAt(i); // a corner on the cut comes out twice
            if (o.Count > 1 && Vector2.Distance(o[0], o[^1]) < 1e-3f) o.RemoveAt(o.Count - 1);
            return o;
        }

        public static void Build(Transform root)
        {
            var stone = DistrictGreybox.Mat("M_Greybox_ChapelStone", new Color(0.43f, 0.41f, 0.55f));
            var dark = DistrictGreybox.Mat("M_Greybox_CryptStone", new Color(0.33f, 0.31f, 0.44f));
            var pale = DistrictGreybox.Mat("M_Greybox_Headstone", new Color(0.62f, 0.60f, 0.72f));
            var candle = DistrictKit.Materials().lanternGlow;

            var chapel = Solid(root, "Chapel");
            Walls(chapel, stone, dark);
            var altar = Solid(root, "Altar");
            QuarryGreybox.Box(altar, "Block", new Vector3(-57f, Floor + 0.6f, Mid), new Vector3(1f, 1.2f, 3f), pale, true);
            foreach (float z in new[] { -1.2f, 1.2f }) QuarryGreybox.Box(altar, "Candle", new Vector3(-57f, Floor + 1.4f, Mid + z), new Vector3(0.2f, 0.4f, 0.2f), candle, false);

            CryptRoom(Solid(root, "Crypt"), dark, pale, candle);
            StairsDown(root, stone);
        }

        static Transform Solid(Transform root, string name)
        {
            var t = QuarryGreybox.Child(root, name, Vector3.zero, 0f);
            var mod = t.gameObject.AddComponent<Unity.AI.Navigation.NavMeshModifier>(); // no NavMesh on top of any of it
            mod.overrideArea = true;
            mod.area = UnityEngine.AI.NavMesh.GetAreaFromName("Not Walkable");
            return t;
        }

        /// <summary>A box between two corners.</summary>
        static void Span(Transform t, string name, float x0, float y0, float z0, float x1, float y1, float z1, Material mat, bool solid = true) =>
            QuarryGreybox.Box(t, name, new Vector3(x0 + x1, y0 + y1, z0 + z1) * 0.5f, new Vector3(x1 - x0, y1 - y0, z1 - z0), mat, solid);

        static void Walls(Transform t, Material stone, Material dark)
        {
            const float h = WallThick * 0.5f;
            // The long sides: a sill, and broken piers between the window holes.
            float[] tops = { 6f, 4.6f, 5.6f, 3.4f, 5f, 4.2f, 5.8f }, topsB = { 5.4f, 5.9f, 3.8f, 5f, 2.8f, 4.8f, 5.2f };
            foreach (bool north in new[] { false, true })
            {
                float z = north ? North : South;
                Span(t, "Sill", West, Floor - 0.3f, z - h, East, Floor + 1.4f, z + h, stone);
                for (int i = 0; i < 7; i++)
                {
                    float x = West + 0.9f + i * (East - West - 1.8f) / 6f;
                    Span(t, "Pier", x - 0.9f, Floor + 1.4f, z - h, x + 0.9f, Floor + (north ? tops : topsB)[i], z + h, stone);
                }
            }
            // The door's wall, its gable broken off on one side.
            foreach (float s in new[] { -1f, 1f })
            {
                Span(t, "DoorWall", East - h, Floor - 0.3f, s < 0 ? South : Mid + 2.2f, East + h, Floor + (s < 0 ? 4.6f : 6.2f), s < 0 ? Mid - 2.2f : North, stone);
                QuarryGreybox.Box(t, "DoorArch", new Vector3(East, Floor + 5f, Mid + s * 1.3f), new Vector3(WallThick, 0.8f, 3.2f), stone, false, Quaternion.Euler(s * 35f, 0f, 0f));
            }
            // The altar's wall: whole low down, round the window above.
            Span(t, "WindowSill", West - h, Floor - 0.3f, South, West + h, Floor + 1.6f, North, stone);
            foreach (float s in new[] { -1f, 1f })
                Span(t, "WindowSide", West - h, Floor + 1.6f, s < 0 ? South : Mid + 2.9f, West + h, Floor + (s < 0 ? 5.6f : 6.8f), s < 0 ? Mid - 2.9f : North, stone);
            const int stones = 16;
            var centre = new Vector3(West, Floor + 4.6f, Mid);
            for (int i = 0; i < stones; i++)
            {
                var q = Quaternion.Euler(i * 360f / stones, 0f, 0f);
                QuarryGreybox.Box(t, "WindowRing", centre + q * Vector3.up * 2.9f, new Vector3(1f, 0.6f, 1.2f), stone, false, q);
                if (i % 2 == 0 && i != 2) QuarryGreybox.Box(t, "WindowSpoke", centre + q * Vector3.up * 1.7f, new Vector3(0.25f, 2.1f, 0.2f), dark, false, q);
            }
            QuarryGreybox.Box(t, "WindowHub", centre, new Vector3(0.3f, 0.9f, 0.9f), dark, false, Quaternion.Euler(45f, 0f, 0f));
            // Two roof ribs left against the sky, one whole and one broken.
            foreach (var (x, both) in new[] { (-53f, true), (-43f, false) })
                foreach (float s in both ? new[] { -1f, 1f } : new[] { 1f })
                {
                    Rod(t, "Rib", new Vector3(x, Floor + 4.6f, Mid + s * 6.4f), new Vector3(x, Floor + 7f, Mid + s * 4.4f), 0.6f, stone);
                    Rod(t, "Rib", new Vector3(x, Floor + 7f, Mid + s * 4.4f), new Vector3(x, Floor + 8.4f, Mid + s * (both ? 0f : 2f)), 0.55f, stone);
                }
        }

        static void Rod(Transform t, string name, Vector3 a, Vector3 b, float width, Material mat) =>
            QuarryGreybox.Box(t, name, (a + b) * 0.5f, new Vector3(width, width, Vector3.Distance(a, b) + width * 0.5f), mat, false, Quaternion.LookRotation(b - a));

        /// <summary>The vaulted room under the ground behind the chapel, and the passage to it under the altar.</summary>
        static void CryptRoom(Transform t, Material dark, Material pale, Material candle)
        {
            float x0 = Crypt.xMin, x1 = Crypt.xMax, z0 = Crypt.yMin, z1 = Crypt.yMax, y0 = CryptFloor - 0.5f, s0 = Stairs.yMin, s1 = Stairs.yMax;
            const float w = 0.6f;
            Span(t, "Wall", x0 - w, y0, z0 - w, x0, RoofUnder, z1 + w, dark);
            Span(t, "Wall", x0, y0, z0 - w, x1, RoofUnder, z0, dark);
            Span(t, "Wall", x0, y0, z1, x1, RoofUnder, z1 + w, dark);
            Span(t, "Wall", x1 - w, y0, z0, x1, RoofUnder, s0, dark);
            Span(t, "Wall", x1 - w, y0, s1, x1, RoofUnder, z1, dark);
            Span(t, "WallOverDoor", x1 - w, 1.1f, s0, x1, RoofUnder, s1, dark);
            Span(t, "Roof", x0 - w, RoofUnder, z0 - w, x1, RoofTop, z1 + w, dark);
            // The passage and the stairwell.
            Span(t, "PassageRoof", x1, 1.1f, s0, Stairs.xMin, Floor - 0.1f, s1, dark);
            foreach (bool north in new[] { false, true })
            {
                float a = north ? s1 : s0 - 0.4f;
                Span(t, "StairWall", x1, y0, a, Stairs.xMax, Floor - 0.02f, a + 0.4f, dark);
                Span(t, "Parapet", Stairs.xMin, Floor, a, Stairs.xMax - 0.5f, Floor + 0.9f, a + 0.4f, dark);
            }
            Span(t, "Parapet", Stairs.xMin - 0.4f, Floor, s0 - 0.4f, Stairs.xMin, Floor + 0.9f, s1 + 0.4f, dark);

            // Pillars against the walls between the graves (out in the aisle they shut the lanes beside them), low ribs up from them, candles along the aisle.
            foreach (float x in new[] { -67.5f, -63.1f })
                foreach (float s in new[] { -1f, 1f })
                {
                    float z = Mid + s * 5.5f, c = Mid + s * 2.1f;
                    QuarryGreybox.Box(t, "CryptPillar", new Vector3(x, (y0 + RoofUnder) * 0.5f, z), new Vector3(0.8f, RoofUnder - y0, 1f), pale, true);
                    Rod(t, "VaultRib", new Vector3(x, RoofUnder - 1.6f, z), new Vector3(x, RoofUnder - 0.5f, z - s * 2.6f), 0.45f, pale);
                    Rod(t, "VaultRib", new Vector3(x, RoofUnder - 0.5f, z - s * 2.6f), new Vector3(x, RoofUnder - 0.2f, Mid), 0.45f, pale);
                    QuarryGreybox.Box(t, "Candle", new Vector3(x, CryptFloor + 0.25f, c), new Vector3(0.2f, 0.5f, 0.2f), candle, false);
                    MineGreybox.Pool(t, new Vector3(x, CryptFloor + 0.04f, c), 4.5f);
                }
            // Coffins on shelves along the far wall.
            for (int row = 0; row < 2; row++)
                foreach (float z in new[] { -2.4f, 0f, 2.4f })
                    QuarryGreybox.Box(t, "WallCoffin", new Vector3(x0 + 0.4f, CryptFloor + 0.9f + 1.4f * row, Mid + z), new Vector3(0.8f, 0.7f, 1.9f), pale, true);
        }

        /// <summary>The stairs: one smooth ramp to walk on under steps that only show.</summary>
        static void StairsDown(Transform root, Material stone)
        {
            var t = QuarryGreybox.Child(root, "CryptStairs", Vector3.zero, 0f);
            Vector3 top = new(Stairs.xMax, Floor, Mid), foot = new(Stairs.xMin, CryptFloor, Mid);
            const float thick = 0.4f;
            var rot = Quaternion.LookRotation(foot - top);
            QuarryGreybox.Box(t, "StairRamp", (top + foot) * 0.5f - rot * Vector3.up * (thick * 0.5f), new Vector3(Stairs.height, thick, Vector3.Distance(top, foot) + 0.2f), stone, true, rot);
            const int steps = 15;
            for (int i = 0; i < steps; i++)
            {
                var at = Vector3.Lerp(top, foot, (i + 0.5f) / steps);
                QuarryGreybox.Box(t, "Step", at + Vector3.down * 0.1f, new Vector3(Stairs.width / steps, 0.25f, Stairs.height), stone, false);
            }
        }

        /// <summary>The leaning bell tower, 16 m, drawn past the fog (the Silhouette layer), on its three timber props.</summary>
        internal static void Skyline(Transform root, Material stone)
        {
            var p = new MapBuilder.Parts();
            var lean = Quaternion.Euler(-TowerLean, 0f, 0f); // its top to the south, over the chapel
            void Box(Vector3 at, Vector3 size) => p.Box(lean * at, size, lean);
            Box(new Vector3(0f, 0.2f, 0f), new Vector3(4f, 1.6f, 4f));
            Box(new Vector3(0f, 5.6f, 0f), new Vector3(3.3f, 10f, 3.3f));
            Box(new Vector3(0f, 10.6f, 0f), new Vector3(3.8f, 0.4f, 3.8f));
            foreach (float x in new[] { -1.4f, 1.4f })
                foreach (float z in new[] { -1.4f, 1.4f }) Box(new Vector3(x, 12.2f, z), new Vector3(0.6f, 3f, 0.6f));
            Box(new Vector3(0f, 12.6f, 0f), new Vector3(1.3f, 1.5f, 1.3f)); // the bell
            Box(new Vector3(0f, 13.9f, 0f), new Vector3(3.8f, 0.4f, 3.8f));
            p.Lathe(new[] { (2.5f, 0f), (0.8f, 2.2f), (0f, 2.3f) }, 4, Matrix4x4.TRS(lean * new Vector3(0f, 14.1f, 0f), lean * Quaternion.Euler(0f, 45f, 0f), Vector3.one));
            foreach (var (foot, high) in Props)
            {
                var head = lean * new Vector3(Mathf.Sign(foot.x) * (Mathf.Abs(foot.x) > 1f ? 1.2f : 0f), high, -1.5f);
                p.Box((foot + head) * 0.5f, new Vector3(0.5f, 0.5f, Vector3.Distance(foot, head)), Quaternion.LookRotation(head - foot));
            }
            var go = p.Build(root, MapBuilder.BellTower, Tower, Quaternion.identity, stone);
            MapBuilder.Foot(go, new Vector3(0f, 2f, -0.2f), new Vector3(4f, 4f, 4.2f));
            foreach (var (foot, _) in Props) MapBuilder.Foot(go, foot + new Vector3(0f, 1f, 0.2f), new Vector3(0.7f, 2f, 0.9f));
        }

        static readonly (Vector3 foot, float high)[] Props = { (new Vector3(-2.6f, 0f, -3.8f), 7.5f), (new Vector3(0f, 0f, -4f), 9f), (new Vector3(2.6f, 0f, -3.8f), 6.5f) };
    }
}
