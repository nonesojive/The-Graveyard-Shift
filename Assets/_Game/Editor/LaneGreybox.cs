using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace GraveyardShift.EditorTools
{
    /// <summary>
    /// The west lane's greybox (map rework, piece 11, 2026-12-10): the house walls and chimneys between the crypts of the
    /// street, so it reads as a terrace of little houses whichever crypts stand; and, in the plaza, the dry fountain and
    /// the domed tomb that closes the view down the street. World XZ throughout.
    /// </summary>
    public static class LaneGreybox
    {
        public static readonly Vector3 Fountain = new(-134f, 0f, 0f), Tomb = new(-161f, 0f, 0f);
        public const float FountainRadius = 5f, TombRadius = 8f;

        /// <summary>The street: from one house wall to the next, in from each crypt's middle (the crypts stand 4.9 m apart).</summary>
        const float WallWidth = 1.9f, WallHeight = 2.8f, WallFront = 4.45f, WallBack = 6.8f;

        static Material Stone => DistrictGreybox.Mat("M_Greybox_ChapelStone", new Color(0.43f, 0.41f, 0.55f));
        static Material Pale => DistrictGreybox.Mat("M_Greybox_Headstone", new Color(0.62f, 0.60f, 0.72f));
        static Material Dark => DistrictGreybox.Mat("M_Greybox_BrokenEarth", new Color(0.25f, 0.17f, 0.13f));

        public static void BuildStreet(Transform root)
        {
            var t = TerraceGreybox.ChapelSolid(root, "HouseWalls");
            var roof = DistrictGreybox.Mat("M_Greybox_HouseRoof", new Color(0.27f, 0.26f, 0.37f));
            for (int i = 0; i + 1 < MapLayoutDefaults.CryptXs.Length; i++)
                foreach (float s in new[] { -1f, 1f })
                {
                    float x = (MapLayoutDefaults.CryptXs[i] + MapLayoutDefaults.CryptXs[i + 1]) * 0.5f, z = s * (WallFront + WallBack) * 0.5f;
                    QuarryGreybox.Box(t, "HouseWall", new Vector3(x, WallHeight * 0.5f, z), new Vector3(WallWidth, WallHeight, WallBack - WallFront), Stone, true);
                    QuarryGreybox.Box(t, "HouseRoof", new Vector3(x, WallHeight + 0.1f, z), new Vector3(WallWidth + 0.2f, 0.2f, WallBack - WallFront + 0.2f), roof, false);
                    QuarryGreybox.Box(t, "Chimney", new Vector3(x + 0.35f * s, 3.7f, s * 5.9f), new Vector3(0.6f, 1.9f, 0.6f), Stone, true, Quaternion.Euler(0f, 0f, i * 5 % 9 - 4f));
                }
        }

        public static void BuildPlaza(Transform root)
        {
            var f = TerraceGreybox.ChapelSolid(root, "DryFountain");
            f.position = Fountain;
            const int n = 16;
            for (int k = 0; k < n; k++)
            {
                float a = 360f / n * k;
                bool fallen = k == 3 || k == 10;
                QuarryGreybox.Box(f, "BasinWall", Quaternion.Euler(0f, a, 0f) * new Vector3(0f, fallen ? 0.2f : 0.45f, FountainRadius - 0.35f), new Vector3(1.95f, fallen ? 0.4f : 0.9f, 0.7f), Stone, false,
                    Quaternion.Euler(fallen ? 8f : 0f, a, 0f));
            }
            QuarryGreybox.Box(f, "Plinth", new Vector3(0f, 0.6f, 0f), new Vector3(1.8f, 1.2f, 1.8f), Stone, false);
            QuarryGreybox.Box(f, "WeepingRobe", new Vector3(0f, 2.3f, 0f), new Vector3(1.3f, 2.4f, 1.1f), Pale, false);
            QuarryGreybox.Box(f, "WeepingHood", new Vector3(0.35f, 3.7f, 0f), new Vector3(0.95f, 0.95f, 0.9f), Pale, false, Quaternion.Euler(0f, 0f, -28f));
            Collide(f, QuarryGreybox.Prism("SM_FountainBlocker", Ring(FountainRadius, n), 0f, 3.5f)); // whole, so nothing lands in the basin

            var t = TerraceGreybox.ChapelSolid(root, "DomedTomb");
            t.position = Tomb; // local +X faces the plaza
            Collide(t, QuarryGreybox.Prism("SM_TombDrum", Ring(TombRadius, n), -0.1f, 9f));
            for (int k = 0; k < 3; k++)
                QuarryGreybox.Box(t, "Step", new Vector3(TombRadius + 0.9f - 0.5f * k, 0.15f + 0.3f * k, 0f), new Vector3(2f, 0.3f, 6.4f - 0.6f * k), Stone, true);
            QuarryGreybox.Box(t, "TombDoor", new Vector3(TombRadius, 2.9f, 0f), new Vector3(0.6f, 4f, 3f), Dark, true);
            QuarryGreybox.Box(t, "DoorLintel", new Vector3(TombRadius + 0.1f, 5.2f, 0f), new Vector3(1.1f, 0.7f, 4.8f), Pale, false);
            foreach (float s in new[] { -1f, 1f })
            {
                QuarryGreybox.Box(t, "DoorPost", new Vector3(TombRadius + 0.1f, 2.6f, s * 1.95f), new Vector3(0.9f, 5.2f, 0.8f), Pale, true);
                QuarryGreybox.Box(t, "Lantern", new Vector3(TombRadius + 0.6f, 3.2f, s * 2.7f), new Vector3(0.35f, 0.5f, 0.35f), DistrictKit.Materials().lanternGlow, false);
                MineGreybox.Pool(t, new Vector3(TombRadius + 2.6f, 0.04f, s * 3.4f), 4f);
                foreach (float a in new[] { 30f, 52f, 74f })
                {
                    var turn = Quaternion.Euler(0f, s * a, 0f);
                    var at = turn * new Vector3(TombRadius + 0.9f, 0f, 0f);
                    QuarryGreybox.Box(t, "StatuePlinth", at + Vector3.up * 0.6f, new Vector3(1.4f, 1.2f, 1.4f), Stone, true, turn);
                    QuarryGreybox.Box(t, "StatueRobe", at + Vector3.up * 2.4f, new Vector3(0.9f, 2.4f, 1.1f), Pale, true, turn);
                    QuarryGreybox.Box(t, "StatueHood", at + turn * new Vector3(0.25f, 3.8f, 0f), new Vector3(0.9f, 0.9f, 0.8f), Pale, false, turn * Quaternion.Euler(0f, 0f, -25f));
                }
            }
        }

        /// <summary>The tomb's drum and dome, drawn past the fog.</summary>
        internal static void Skyline(Transform root, Material stone)
        {
            var p = new MapBuilder.Parts();
            p.Lathe(new[] { (8f, 0f), (8f, 8.4f), (8.7f, 8.4f), (8.7f, 9.3f), (7.6f, 9.3f), (7.2f, 11.4f), (5.8f, 13.6f), (3.6f, 15.3f), (1.4f, 16f), (1.4f, 16.7f), (0f, 17f) }, 16, Matrix4x4.identity);
            p.Build(root, "Silhouette_DomedTomb", Tomb, Quaternion.identity, stone);
        }

        static List<Vector2> Ring(float r, int n)
        {
            var p = new List<Vector2>();
            for (int k = 0; k < n; k++) p.Add(new Vector2(Mathf.Cos(k * 2f * Mathf.PI / n), Mathf.Sin(k * 2f * Mathf.PI / n)) * r);
            return p;
        }

        static void Collide(Transform parent, Mesh mesh)
        {
            var go = new GameObject("Blocker");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
        }
    }
}
