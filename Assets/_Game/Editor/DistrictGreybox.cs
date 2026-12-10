using GraveyardShift.Data;
using UnityEditor;
using UnityEngine;

namespace GraveyardShift.EditorTools
{
    /// <summary>
    /// Greybox stand-ins for a district laid out before its art pass (map rework, from piece 2, 2026-12-08): plain
    /// flat-coloured blocks, each named for what it stands in for (the survey build's crosshair says the name), solid so the
    /// NavMesh walks round them. No dressing, no lights, no imports: the owner signs the layout off first.
    /// </summary>
    public static class DistrictGreybox
    {
        const string MatDir = "Assets/_Game/Art/Materials/Greybox";

        /// <summary>Builds <paramref name="e"/>'s blocks under a <c>Greybox</c> child of <paramref name="dressing"/> (the Deadwood Thicket's, the Hollow Grove's and the Open Quarry's the Old Mine's and Workshop Row's today).</summary>
        public static void Build(Transform dressing, MapLayout layout, MapLayout.DistrictEntry e)
        {
            if (e.id != "DrownedAcre" && e.id != "OssuaryGarden" && e.id != "Crypts" && e.id != "Mausoleums" && e.id != "FamilyTerraces" && e.id != "ChapelRuin" && e.id != "SouthField" && e.id != "DeadwoodThicket" && e.id != "HollowGrove" && e.id != "OpenQuarry" && e.id != "OldMineEntrance" && e.id != "WorkshopRow" && e.id != "ProductionYard") return;
            var root = new GameObject("Greybox").transform;
            root.SetParent(dressing, false);
            if (e.id == "DrownedAcre")
            {
                AcreGreybox.Build(root);
                return;
            }
            if (e.id == "OssuaryGarden")
            {
                OssuaryGreybox.Build(root);
                return;
            }
            if (e.id == "Crypts")
            {
                LaneGreybox.BuildStreet(root);
                return;
            }
            if (e.id == "Mausoleums")
            {
                LaneGreybox.BuildPlaza(root);
                return;
            }
            if (e.id == "FamilyTerraces")
            {
                TerraceGreybox.Build(root);
                return;
            }
            if (e.id == "ChapelRuin")
            {
                ChapelGreybox.Build(root);
                return;
            }
            if (e.id == "SouthField")
            {
                FarmGreybox.Build(root);
                return;
            }
            if (e.id == "OpenQuarry")
            {
                QuarryGreybox.Build(root, layout);
                return;
            }
            if (e.id == "WorkshopRow")
            {
                WorkshopGreybox.Build(root, e);
                return;
            }
            if (e.id == "ProductionYard")
            {
                ProductionGreybox.Build(root, e);
                return;
            }
            if (e.id == "OldMineEntrance")
            {
                MineGreybox.Build(root);
                return;
            }
            var hollow = Mat("M_Greybox_HollowTree", new Color(0.30f, 0.20f, 0.36f));
            if (e.id == "HollowGrove")
            {
                foreach (var letter in new[] { "A", "B", "C" })
                {
                    var site = layout.Site("GroveGiant" + letter);
                    Trunk(root, "GiantTree_" + letter, site.position, site.size.x, 14f, hollow);
                }
                return;
            }
            var wood = Mat("M_Greybox_ShackWood", new Color(0.42f, 0.30f, 0.20f));
            var logs = Mat("M_Greybox_LogStack", new Color(0.62f, 0.45f, 0.28f));

            Block(root, "Shack_A", layout.Site("ThicketShackA"), 3f, wood);
            Block(root, "Shack_B", layout.Site("ThicketShackB"), 3f, wood);
            Block(root, "LogStack_A", layout.Site("ThicketLogsA"), 1.2f, logs);
            Block(root, "LogStack_B", layout.Site("ThicketLogsB"), 1.2f, logs);

            Trunk(root, "HollowTree", e.landmark, 2f * MapLayoutDefaults.HollowTreeRadius, 12f, hollow);
        }

        /// <summary>A giant tree's stand-in: an upright cylinder on the ground.</summary>
        static void Trunk(Transform root, string name, Vector3 foot, float width, float height, Material mat)
        {
            var tree = GameObject.CreatePrimitive(PrimitiveType.Cylinder); // a capsule collider, height 2 x scale y
            tree.name = name;
            tree.transform.SetParent(root, false);
            tree.transform.position = foot + Vector3.up * (height * 0.5f);
            tree.transform.localScale = new Vector3(width, height * 0.5f, width);
            tree.GetComponent<MeshRenderer>().sharedMaterial = mat;
            GameObjectUtility.SetStaticEditorFlags(tree, StaticEditorFlags.BatchingStatic | StaticEditorFlags.NavigationStatic);
        }

        /// <summary>A box of the site's footprint (size = across, along; yaw as the site), <paramref name="height"/> tall, standing on the ground.</summary>
        static void Block(Transform root, string name, MapLayout.SiteEntry site, float height, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(root, false);
            go.transform.SetPositionAndRotation(site.position + Vector3.up * (height * 0.5f), Quaternion.Euler(0f, site.yaw, 0f));
            go.transform.localScale = new Vector3(site.size.x, height, site.size.y);
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.NavigationStatic);
        }

        /// <summary>A flat-coloured copy of the greybox wall material (one per name, rewritten each build).</summary>
        internal static Material Mat(string name, Color colour)
        {
            string path = $"{MatDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/M_Greybox_Wall.mat"));
                AssetDatabase.CreateAsset(m, path);
            }
            m.SetColor("_BaseColor", colour);
            EditorUtility.SetDirty(m);
            return m;
        }
    }
}
