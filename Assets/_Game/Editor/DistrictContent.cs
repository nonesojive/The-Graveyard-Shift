using System.Collections.Generic;
using GraveyardShift.Data;
using UnityEditor;
using UnityEngine;

namespace GraveyardShift.EditorTools
{
    /// <summary>
    /// Writes the 15 district defs (<c>Data/Districts/District_&lt;id&gt;.asset</c>) of the map (spec
    /// 2026-12-06-map-design, "Districts and the unlock order") and lists them in <see cref="GameConfig.districts"/>
    /// in unlock order. It is the only writer of those assets (<see cref="DistrictKit"/> only sets a def's prefab and
    /// footprint) and deletes any <c>District_*.asset</c> it did not write. Existing assets are updated in place, so the
    /// prefabs that point at them keep their reference.
    /// </summary>
    public static class DistrictContent
    {
        const string Folder = "Assets/_Game/Data/Districts";
        const string GraveFolder = "Assets/_Game/Data/Graves";
        const string NodeFolder = "Assets/_Game/Data/Nodes";

        /// <summary>The numbers of the spec's table; the plot counts are each district's maximum.</summary>
        struct Row
        {
            public string id, display;
            public DistrictKind kind;
            public string baseGrave, liftedGrave;
            public int plots, nodes, openRank;
            public (string node, float weight)[] nodeWeights;
        }

        static readonly (string node, float weight)[] NoNodes = System.Array.Empty<(string, float)>();

        static readonly Row[] Rows =
        {
            R("StartYard", "The Start Yard", DistrictKind.Start, "Shallow", null, 6, 0, 0),
            R("PottersField", "Potter's Field", DistrictKind.Graves, "Shallow", "Plain", 40, 0, 0),
            R("SouthField", "South Field", DistrictKind.Graves, "Shallow", "Plain", 40, 0, 1),
            N("DeadwoodThicket", "Deadwood Thicket", DistrictKind.Forest, 1, new[] { ("DeadSapling", 3f), ("DeadTreeMedium", 2f), ("DeadTree", 1f), ("AutumnPine", 1f) }, MapLayoutDefaults.ThicketTrees),
            N("OpenQuarry", "Open Quarry", DistrictKind.Mine, 1, new[] { ("IronVein", 1f) }, MapLayoutDefaults.QuarryVeins),
            R("DrownedAcre", "Drowned Acre", DistrictKind.Graves, "Plain", "FamilyPlot", 28, 0, 1),
            R("ProductionYard", "Production Yard", DistrictKind.Stations, null, null, 0, 0, 2),
            N("HollowGrove", "Hollow Grove", DistrictKind.Forest, 2, new[] { ("GreatDeadTree", 4f), ("DeadTree", 1f), ("AutumnPine", 1f) }, MapLayoutDefaults.GroveTrees),
            N("OldMineEntrance", "Old Mine Entrance", DistrictKind.Mine, 2, new[] { ("IronVein", 1f) }, MapLayoutDefaults.MineYardVeins + MapLayoutDefaults.MineCavernVeins),
            R("ChapelRuin", "Chapel Ruin", DistrictKind.Graves, "Plain", "FamilyPlot", 32, 0, 2),
            R("OssuaryGarden", "Ossuary Garden", DistrictKind.Graves, "Plain", "FamilyPlot", 28, 0, 3),
            R("FamilyTerraces", "Family Terraces", DistrictKind.Graves, "FamilyPlot", null, 24, 0, 3),
            R("WorkshopRow", "Workshop Row", DistrictKind.Stations, null, null, 0, 0, 4),
            R("Crypts", "Crypts", DistrictKind.Row, "Crypt", null, 24, 0, 4),
            R("Mausoleums", "Mausoleums", DistrictKind.Row, "Mausoleum", null, 10, 0, 5),
        };

        // Graves rows: id, name, kind, base, lifted, plots, (unused), open rank.
        static Row R(string id, string display, DistrictKind kind, string baseGrave, string lifted, int plots, int nodes, int rank) => new Row
        {
            id = id, display = display, kind = kind, baseGrave = baseGrave, liftedGrave = lifted,
            plots = plots, nodes = nodes, openRank = rank, nodeWeights = NoNodes,
        };

        // Forest and mine rows: nine nodes at most (6 on unlock + 3 from More Trees / Richer Veins), unless the district's
        // own round gave it more (the thicket's 40, the Grove's 24 the quarry's 40 and the mine's 32, map rework pieces 2 to 5).
        static Row N(string id, string display, DistrictKind kind, int rank, (string, float)[] weights, int nodes = 9) => new Row
        {
            id = id, display = display, kind = kind, nodes = nodes, openRank = rank, nodeWeights = weights,
        };

        /// <summary>The district ids in unlock order (the spec's list).</summary>
        public static IReadOnlyList<string> Ids
        {
            get
            {
                var ids = new string[Rows.Length];
                for (int i = 0; i < Rows.Length; i++) ids[i] = Rows[i].id;
                return ids;
            }
        }

        public static void Create(GameConfig config)
        {
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/_Game/Data", "Districts");
            var written = new List<DistrictDef>();
            var keep = new HashSet<string>();
            foreach (var row in Rows)
            {
                var def = Make(row);
                written.Add(def);
                keep.Add(AssetDatabase.GetAssetPath(def));
            }
            config.districts = written.ToArray();
            // The browser demo's district list keeps only districts that still exist.
            if (config.demoDistricts != null)
            {
                var demo = new List<DistrictDef>();
                foreach (var d in config.demoDistricts) if (d != null && keep.Contains(AssetDatabase.GetAssetPath(d))) demo.Add(d);
                config.demoDistricts = demo.ToArray();
            }
            EditorUtility.SetDirty(config);

            foreach (var guid in AssetDatabase.FindAssets("t:DistrictDef", new[] { Folder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (keep.Contains(path)) continue;
                Debug.Log($"[DistrictContent] {path} is not in the map's district list: deleted."); // loc-ok
                AssetDatabase.DeleteAsset(path);
            }
        }

        static DistrictDef Make(Row r)
        {
            string path = $"{Folder}/District_{r.id}.asset";
            var def = AssetDatabase.LoadAssetAtPath<DistrictDef>(path);
            if (def == null)
            {
                def = ScriptableObject.CreateInstance<DistrictDef>();
                AssetDatabase.CreateAsset(def, path);
            }
            def.displayName = r.display;
            def.nameKey = $"district.{r.id}.name";
            def.kind = r.kind;
            def.openRank = r.openRank;
            def.plotCount = r.plots;
            def.baseGrave = Grave(r.baseGrave);
            def.liftedGrave = Grave(r.liftedGrave);
            def.nodeCount = r.nodes;
            var entries = new ResourceNodeEntry[r.nodeWeights.Length];
            for (int i = 0; i < entries.Length; i++)
            {
                var node = AssetDatabase.LoadAssetAtPath<ResourceNodeDef>($"{NodeFolder}/Node_{r.nodeWeights[i].node}.asset");
                if (node == null) Debug.LogError($"[DistrictContent] {r.id}: Node_{r.nodeWeights[i].node} is missing (build the district kit)"); // loc-ok
                entries[i] = new ResourceNodeEntry { node = node, weight = r.nodeWeights[i].weight };
            }
            def.nodes = entries;
            // The mine's cavern (its spots past the yard's, nearest the gate first) holds the rich veins.
            bool mine = r.id == "OldMineEntrance";
            def.deepNode = mine ? AssetDatabase.LoadAssetAtPath<ResourceNodeDef>($"{NodeFolder}/Node_RichIronVein.asset") : null;
            def.deepFrom = mine ? MapLayoutDefaults.MineYardVeins : 0;
            EditorUtility.SetDirty(def);
            return def;
        }

        static GraveTypeDef Grave(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            var g = AssetDatabase.LoadAssetAtPath<GraveTypeDef>($"{GraveFolder}/Grave_{name}.asset");
            if (g == null) Debug.LogError($"[DistrictContent] Grave_{name}.asset is missing (run Create Default Content)"); // loc-ok
            return g;
        }
    }
}
