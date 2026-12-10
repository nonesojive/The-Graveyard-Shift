using UnityEngine;

namespace GraveyardShift.EditorTools
{
    /// <summary>
    /// The South Field's greybox (map rework, piece 8, 2026-12-10): a farm everyone forgot. The hooded scarecrow in the
    /// middle, the barn at the back (walk-in) with a dead tree grown out through its roof, and the broken windmill beside
    /// it. The tree's crown and the windmill are on the skyline (<see cref="Skyline"/>): the fog would hide them from the yard.
    /// </summary>
    public static class FarmGreybox
    {
        public const float ScarecrowHeight = 8f;
        const float Hub = 11f, Sail = 4.6f;
        static readonly Vector3 TreeFoot = new(1.5f, 0f, -2f); // in the barn's frame

        public static void Build(Transform root)
        {
            var wood = DistrictGreybox.Mat("M_Greybox_BarnWood", new Color(0.36f, 0.31f, 0.36f));
            var roof = DistrictGreybox.Mat("M_Greybox_BarnRoof", new Color(0.25f, 0.23f, 0.32f));
            var bark = DistrictGreybox.Mat("M_Greybox_HollowTree", new Color(0.30f, 0.20f, 0.36f));
            var rags = DistrictGreybox.Mat("M_Greybox_Rags", new Color(0.46f, 0.36f, 0.52f));
            var dark = DistrictGreybox.Mat("M_Greybox_HoodDark", new Color(0.05f, 0.04f, 0.08f));
            var stone = DistrictGreybox.Mat("M_Greybox_Headstone", new Color(0.62f, 0.60f, 0.72f));

            // Local +Z is its front: it faces the gate, up the field.
            var crow = QuarryGreybox.Child(root, "Scarecrow", MapLayoutDefaults.Scarecrow, 325f);
            QuarryGreybox.Box(crow, "Post", new Vector3(0f, 3.2f, 0f), new Vector3(0.7f, 6.4f, 0.7f), wood, true);
            QuarryGreybox.Box(crow, "Arms", new Vector3(0f, 5.8f, 0f), new Vector3(7f, 0.45f, 0.45f), wood, false, Quaternion.Euler(0f, 0f, 4f));
            QuarryGreybox.Box(crow, "Coat", new Vector3(0f, 4.3f, 0f), new Vector3(1.9f, 3.4f, 1.1f), rags, false);
            QuarryGreybox.Box(crow, "Hood", new Vector3(0f, 7.1f, 0f), new Vector3(1.5f, 1.8f, 1.4f), rags, false);
            QuarryGreybox.Box(crow, "Face", new Vector3(0f, 6.95f, 0.62f), new Vector3(0.9f, 1.1f, 0.3f), dark, false);
            for (int i = 0; i < 6; i++)
            {
                float x = -3f + 1.2f * i;
                QuarryGreybox.Box(crow, "Rag", new Vector3(x, 5f + 0.07f * x, 0f), new Vector3(0.5f, i % 2 == 0 ? 2.2f : 1.5f, 0.12f), rags, false, Quaternion.Euler(0f, 0f, 8f));
            }
            foreach (float x in new[] { -2.8f, -2f, 2.6f }) QuarryGreybox.Box(crow, "Crow", new Vector3(x, 6.2f + 0.07f * x, 0f), new Vector3(0.3f, 0.45f, 0.6f), dark, false);

            // The barn: 14 x 8 m, its door (4 m) and its gable to the north; nothing lands on its roof (no colliders).
            var barn = QuarryGreybox.Child(root, "Barn", MapLayoutDefaults.Barn, 0f);
            QuarryGreybox.Box(barn, "BackWall", new Vector3(0f, 2f, -3.8f), new Vector3(14f, 4f, 0.4f), wood, true);
            foreach (float side in new[] { -1f, 1f })
            {
                QuarryGreybox.Box(barn, "SideWall", new Vector3(side * 6.8f, 2f, 0f), new Vector3(0.4f, 4f, 8f), wood, true);
                QuarryGreybox.Box(barn, "FrontWall", new Vector3(side * 4.5f, 2f, 3.8f), new Vector3(5f, 4f, 0.4f), wood, true);
            }
            QuarryGreybox.Box(barn, "Lintel", new Vector3(0f, 3.6f, 3.8f), new Vector3(4f, 0.8f, 0.4f), wood, false);
            for (int i = 0; i < 3; i++) // the gable, stepped
                foreach (float z in new[] { -3.8f, 3.8f })
                    QuarryGreybox.Box(barn, "Gable", new Vector3(0f, 4.5f + i, z), new Vector3(11.5f - 4f * i, 1f, 0.3f), wood, false);
            WorkshopGreybox.Roof(barn, 15f, 9f, 4f, roof);
            QuarryGreybox.Box(barn, "BarnTrunk", TreeFoot + Vector3.up * 4.5f, new Vector3(1.8f, 9f, 1.8f), bark, true);

            var well = GameObject.CreatePrimitive(PrimitiveType.Cylinder); // 2 m tall at scale 1; a capsule collider
            well.name = "DryWell";
            well.transform.SetParent(root, false);
            well.transform.position = MapLayoutDefaults.Well + Vector3.up * 0.5f;
            well.transform.localScale = new Vector3(2.2f, 0.5f, 2.2f);
            well.GetComponent<MeshRenderer>().sharedMaterial = stone;
            Object.DestroyImmediate(well.GetComponent<Collider>());
            well.AddComponent<BoxCollider>();
            var top = well.AddComponent<Unity.AI.Navigation.NavMeshModifier>(); // no island of NavMesh on its top
            top.overrideArea = true;
            top.area = UnityEngine.AI.NavMesh.GetAreaFromName("Not Walkable");

            var plough = QuarryGreybox.Child(root, "OldPlough", MapLayoutDefaults.Plough, 25f);
            QuarryGreybox.Box(plough, "Frame", new Vector3(0f, 0.5f, 0f), new Vector3(0.6f, 1f, 3f), wood, true);
            QuarryGreybox.Box(plough, "Handles", new Vector3(0f, 1.1f, -1.4f), new Vector3(1f, 0.2f, 1.2f), wood, false, Quaternion.Euler(25f, 0f, 0f));
        }

        /// <summary>The windmill and the barn tree's crown, drawn past the fog (the Silhouette layer).</summary>
        internal static void Skyline(Transform root, Material wood)
        {
            var mill = new MapBuilder.Parts();
            mill.Box(new Vector3(0f, 0.4f, 0f), new Vector3(4f, 0.8f, 4f), Quaternion.identity);
            mill.Lathe(new[] { (2.5f, 0f), (1.3f, Hub - 1f), (1.6f, Hub - 1f), (0f, Hub + 1.8f) }, 4, Matrix4x4.Rotate(Quaternion.Euler(0f, 45f, 0f)));
            // Three sails left of four, bare, facing the field.
            var hub = new Vector3(0f, Hub, 1.9f);
            mill.Box(hub - Vector3.forward * 0.5f, new Vector3(0.6f, 0.6f, 1.4f), Quaternion.identity);
            foreach (float turn in new[] { 25f, 115f, 295f })
            {
                var q = Quaternion.Euler(0f, 0f, turn);
                mill.Box(hub + q * new Vector3(0f, Sail * 0.5f, 0f), new Vector3(0.28f, Sail, 0.2f), q);
                for (int i = 0; i < 4; i++) mill.Box(hub + q * new Vector3(0.6f, 1.5f + 0.9f * i, 0f), new Vector3(1.4f, 0.14f, 0.12f), q);
            }
            var go = mill.Build(root, MapBuilder.Windmill, MapLayoutDefaults.Windmill, Quaternion.identity, wood);
            MapBuilder.Foot(go, new Vector3(0f, 2f, 0f), new Vector3(4f, 4f, 4f));

            var tree = new MapBuilder.Parts();
            var foot = MapLayoutDefaults.Barn + TreeFoot;
            tree.Box(new Vector3(0f, 7f, 0f), new Vector3(1.5f, 5f, 1.5f), Quaternion.identity);
            foreach (var (yaw, lean, from, length) in new[] { (20f, 25f, 8.5f, 4f), (90f, 60f, 7.8f, 6f), (150f, 40f, 8.8f, 4.5f), (215f, 55f, 8f, 5.5f), (275f, 62f, 7.8f, 6.5f), (330f, 40f, 9f, 4f) })
            {
                var q = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(lean, 0f, 0f);
                var at = new Vector3(0f, from, 0f);
                tree.Box(at + q * new Vector3(0f, length * 0.5f, 0f), new Vector3(0.55f, length, 0.55f), q);
                foreach (float twist in new[] { -35f, 35f })
                {
                    var t = q * Quaternion.Euler(0f, 0f, twist);
                    tree.Box(at + q * new Vector3(0f, length * 0.7f, 0f) + t * new Vector3(0f, 1f, 0f), new Vector3(0.28f, 2f, 0.28f), t);
                }
            }
            tree.Build(root, MapBuilder.BarnTree, foot, Quaternion.identity, wood);
        }
    }
}
