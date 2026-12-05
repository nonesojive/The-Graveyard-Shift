using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GraveyardShift.Core.Economy;
using GraveyardShift.Data;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Districts;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace GraveyardShift.EditorTools
{
    /// <summary>
    /// The modular district kit (owner, 2026-11-17): a dozen-odd dressed 30 x 20 m districts (Graves, Forest,
    /// Mine) for the ringed map, built as prefabs with their DistrictDef data, plus the resource-node defs and
    /// prefabs they spawn (dead trees, iron veins) and a preview scene laying them all out.
    ///
    /// Every district prefab: root at the footprint centre, ground slab top at y = 0 exactly the footprint,
    /// Ground/Paths (no colliders) linking the midpoint of every cell edge, a Dressing child with all static
    /// set dressing (with colliders), and the District component with graveAreas / nodeAreas. The spawn areas
    /// are worked out here: the footprint minus a 1.5 m border (boundary fences go on cell edges), minus the
    /// 5 m gate clearings at edge midpoints, minus the paths, minus everything under Dressing (padded); pieces
    /// under 3 x 3 m (one plot at the 3 m spacing) are dropped. plotCount / nodeCount are capped to what fits.
    ///
    /// No Light components anywhere (WebGL budget: two realtime lights); glow is palette / material emission.
    /// Primitive pieces use flat toon colours (outline off: a cube's split normals break the inverted hull).
    /// Rebuilt idempotently by the menu or BatchBuildAndCapture; tweak the numbers here, not the assets.
    /// </summary>
    public static class DistrictKit
    {
        const string PrefabDir = "Assets/_Game/Art/Prefabs/Districts";
        const string NodePrefabDir = PrefabDir + "/Nodes";
        const string MatDir = "Assets/_Game/Art/Materials/Districts";
        const string DataRoot = "Assets/_Game/Data";
        const string DistrictDataDir = DataRoot + "/Districts";
        const string NodeDataDir = DataRoot + "/Nodes";
        const string PreviewScenePath = "Assets/_Game/Scenes/DistrictKit_Preview.unity";
        const string MoundModel = "Assets/_Game/Art/Models/StyleTest/SM_Mound_A.fbx";
        const string PaletteMaterial = "Assets/_Game/Art/Materials/M_Toon_Palette.mat";
        const string GroundMaterial = "Assets/_Game/Art/Materials/M_Toon_Ground.mat";

        const float CellW = Core.Map.DistrictGrid.CellWidth, CellD = Core.Map.DistrictGrid.CellDepth;
        public const float Border = 1.5f;      // clear strip inside every edge (boundary fences)
        public const float GateWidth = 5f;     // clear at the midpoint of every cell edge
        public const float GateDepth = 2.5f;  // border + 1 m
        // A district plot (owner, 2026-11-17: fixed plots, each big enough for the biggest grave). Graves in districts
        // lie along X, headstones toward the centre path, so a cell is GameConfig.plotCell turned: 4.0 along X, 3.3 in Z.
        public const float PlotX = DistrictPlots.CellX, PlotZ = DistrictPlots.CellZ;
        public const int MaxPlots = 15; // owner: 3 open with the district, +3 per plot node, up to 15
        const float PropPad = 0.5f;            // spawn areas keep this far from dressing (runtime adds its own clearance)

        // ───────────────────────────── Entry points ─────────────────────────────

        [MenuItem("Graveyard Shift/Map/Build District Kit", priority = 40)]
        public static void BuildMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            BuildAll();
            BuildPreviewScene();
        }

        [MenuItem("Graveyard Shift/Map/Capture District Review Shots", priority = 41)]
        static void CaptureMenu()
        {
            EditorSceneManager.OpenScene(PreviewScenePath, OpenSceneMode.Single);
            Capture(OutDir());
        }

        /// <summary>
        /// Unity.exe -batchmode -projectPath &lt;game&gt; -executeMethod GraveyardShift.EditorTools.DistrictKit.BatchBuildAndCapture
        /// -reviewOut &lt;folder outside the project&gt; -quit. Builds everything and renders review shots there.
        /// </summary>
        public static void BatchBuildAndCapture()
        {
            BuildAll();
            BuildPreviewScene();
            Capture(OutDir());
        }

        static string OutDir()
        {
            string outDir = "Temp";
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "-reviewOut") outDir = args[i + 1];
            Directory.CreateDirectory(outDir);
            return outDir;
        }

        // ───────────────────────────── Specs ─────────────────────────────

        sealed class Spec
        {
            public string id, display, description;
            public DistrictKind kind;
            public int ring, fx = 1, fz = 1, seed, plots, nodes;
            public (string grave, float weight)[] graves = Array.Empty<(string, float)>();
            public (string node, float weight)[] nodeWeights = Array.Empty<(string, float)>();
            public Material ground;
            public Action<Site> build;
        }

        static List<Spec> Specs() => new()
        {
            // ── Graves
            new Spec { id = "OverflowRows", display = "Overflow Rows", kind = DistrictKind.Graves, ring = 1, fz = 2, seed = 101, plots = MaxPlots,
                description = "When the yard ran out of room, somebody just kept digging. Neat rows, cheap plots, no refunds.",
                graves = new[] { ("Shallow", 6f), ("Plain", 3f), ("FamilyPlot", 0.5f) }, ground = mGround, build = OverflowRows },
            new Spec { id = "PottersField", display = "The Potter's Field", kind = DistrictKind.Graves, ring = 1, fx = 2, seed = 202, plots = MaxPlots,
                description = "Unmarked, unloved and extremely diggable. Mind the puddles and the pots.",
                graves = new[] { ("Shallow", 8f), ("Plain", 2f) }, ground = mMud, build = PottersField },
            new Spec { id = "WaitingList", display = "The Waiting List", kind = DistrictKind.Graves, ring = 1, fx = 2, seed = 707, plots = MaxPlots,
                description = "Reserved plots for people who aren't dead yet. Yet. Please take a number.",
                graves = new[] { ("Shallow", 2f), ("Plain", 5f), ("FamilyPlot", 1f) }, ground = mGround, build = WaitingList },
            new Spec { id = "ChapelRuin", display = "Chapel Ruin", kind = DistrictKind.Graves, ring = 2, fz = 2, seed = 404, plots = MaxPlots,
                description = "Services cancelled indefinitely. The congregation is still here, mostly underneath.",
                graves = new[] { ("Shallow", 1f), ("Plain", 4f), ("FamilyPlot", 2f) }, ground = mGround, build = ChapelRuin },
            new Spec { id = "MausoleumLane", display = "Mausoleum Lane", kind = DistrictKind.Graves, ring = 2, fx = 2, seed = 303, plots = MaxPlots,
                description = "Old money, old bones, new management. Wipe your feet.",
                graves = new[] { ("Shallow", 1f), ("Plain", 4f), ("FamilyPlot", 3f) }, ground = mGround, build = MausoleumLane },
            new Spec { id = "FamilyTerraces", display = "Family Crypt Terraces", kind = DistrictKind.Graves, ring = 3, fz = 2, seed = 505, plots = MaxPlots,
                description = "Three generations, one mortgage. The family beds are kerbed so nobody gets mixed up.",
                graves = new[] { ("Plain", 2f), ("FamilyPlot", 6f) }, ground = mGround, build = FamilyTerraces },
            new Spec { id = "OssuaryGarden", display = "The Ossuary Garden", kind = DistrictKind.Graves, ring = 2, fz = 2, seed = 606, plots = MaxPlots,
                description = "Every bone in its place, and a place for every bone. The skulls on the walls are decor. Please stop.",
                graves = new[] { ("Plain", 3f), ("FamilyPlot", 4f) }, ground = mGround, build = OssuaryGarden },
            // ── Forest
            new Spec { id = "DeadwoodThicket", display = "Deadwood Thicket", kind = DistrictKind.Forest, ring = 1, seed = 808, nodes = 9,
                description = "The trees died years ago. Nobody has had the heart to tell them. They grow back every night out of spite.",
                nodeWeights = new[] { ("DeadSapling", 3f), ("DeadTreeMedium", 2f), ("DeadTree", 1f) }, ground = mForest, build = DeadwoodThicket },
            new Spec { id = "HollowGrove", display = "The Hollow Grove", kind = DistrictKind.Forest, ring = 1, seed = 909, nodes = 7,
                description = "Something lived in the hollow. It moved out. Probably. Don't knock.",
                nodeWeights = new[] { ("DeadSapling", 1f), ("DeadTreeMedium", 2f), ("DeadTree", 2f), ("AutumnPine", 1f) }, ground = mForest, build = HollowGrove },
            new Spec { id = "LanternOrchard", display = "The Lantern Orchard", kind = DistrictKind.Forest, ring = 2, fx = 2, seed = 1010, nodes = 18,
                description = "Gnarled trees under strings of lanterns. Nobody planted the lanterns either.",
                nodeWeights = new[] { ("DeadTreeMedium", 1f), ("DeadTree", 2f), ("AutumnPine", 3f) }, ground = mForest, build = LanternOrchard },
            // ── Mine
            new Spec { id = "OpenQuarry", display = "The Open Quarry", kind = DistrictKind.Mine, ring = 1, seed = 1111, nodes = 8,
                description = "Dig down. Not for bodies this time. The iron grows back overnight; geology is not our department.",
                nodeWeights = new[] { ("IronVein", 3f), ("RichIronVein", 1f) }, ground = mMine, build = OpenQuarry },
            new Spec { id = "OldMineEntrance", display = "The Old Mine", kind = DistrictKind.Mine, ring = 1, seed = 1212, nodes = 8,
                description = "Closed after the miners dug into a cemetery from below. They work for us now.",
                nodeWeights = new[] { ("IronVein", 2f), ("RichIronVein", 1f) }, ground = mMine, build = OldMineEntrance },
            new Spec { id = "CollapsedVault", display = "The Collapsed Vault", kind = DistrictKind.Mine, ring = 2, seed = 1313, nodes = 8,
                description = "The dead kept their savings in the walls. The walls disagreed. Rich veins, loose ceiling.",
                nodeWeights = new[] { ("IronVein", 1f), ("RichIronVein", 2f) }, ground = mMine, build = CollapsedVault },
        };

        // ───────────────────────────── Honest node counts ─────────────────────────────

        /// <summary>Seeds the fit is checked on (each is a fresh night's dart throw).</summary>
        public const int FitSeeds = 500;

        /// <summary>
        /// Post-playtest fix (2026-11-21; the playtest's spawner warnings: Deadwood Thicket got 9-11 of 16, Hollow Grove
        /// 7-8 of 12, ...): every forest's and mine's <c>nodeCount</c> becomes the largest count that the runtime
        /// spawner (<see cref="ResourceNodeSpawner.Plan"/>, the same darts, the scene's decor clearance) lands in full
        /// on every one of <see cref="FitSeeds"/> seeds, capped at the spec's number. The spec numbers are set to these
        /// fits too, so a kit rebuild agrees; this guards a dressing change. Run by <see cref="BuildAll"/> and by the
        /// scene build. Returns one line per district.
        /// </summary>
        public static List<string> FitNodeCounts()
        {
            var lines = new List<string>();
            var shortfalls = new List<string>();
            var blockers = new List<Bounds>();
            foreach (var spec in Specs())
            {
                if (spec.kind == DistrictKind.Graves) continue;
                var def = AssetDatabase.LoadAssetAtPath<DistrictDef>($"{DistrictDataDir}/District_{spec.id}.asset");
                if (def == null || def.prefab == null) { lines.Add($"  {spec.id}: no def/prefab"); continue; }
                var go = (GameObject)PrefabUtility.InstantiatePrefab(def.prefab);
                try
                {
                    go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                    var district = go.GetComponent<District>();
                    ResourceNodeSpawner.DressingBlockers(district.dressing, GraveyardGenerator.DefaultDecorClearance, blockers);
                    int fit = FitAll(district, spec.nodes, blockers);
                    if (fit < spec.nodes)
                    {
                        // What a night lands at the spec's count, for the warning.
                        var got = new List<int>();
                        for (ulong seed = 1; seed <= 100; seed++)
                            got.Add(ResourceNodeSpawner.Plan(district, spec.nodes, new Core.Rng.RngStream(seed * 104729UL), blockers, null).Count);
                        got.Sort();
                        shortfalls.Add($"  {spec.id}: spec {spec.nodes}, only {fit} land on every seed (asking {spec.nodes} lands {got[0]}-{got[got.Count - 1]}, median {got[got.Count / 2]})");
                    }
                    if (def.nodeCount != fit)
                    {
                        lines.Add($"  {spec.id}: nodeCount {def.nodeCount} -> {fit} (spec {spec.nodes})");
                        def.nodeCount = fit;
                        EditorUtility.SetDirty(def);
                    }
                    else lines.Add($"  {spec.id}: nodeCount {fit} (spec {spec.nodes}) fits");
                }
                finally { Object.DestroyImmediate(go); }
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[DistrictKit] node counts:\n" + string.Join("\n", lines));
            // The dressing (or a node's radius) no longer leaves room for the spec: the count was lowered to what fits.
            // Widen the node areas or move dressing, or lower the spec on purpose (and rerun the balance).
            if (shortfalls.Count > 0)
                Debug.LogWarning($"[DistrictKit] {shortfalls.Count} district(s) fit fewer nodes than their spec; nodeCount lowered:\n" + string.Join("\n", shortfalls));
            lines.AddRange(shortfalls);
            return lines;
        }

        /// <summary>Batch: -executeMethod GraveyardShift.EditorTools.DistrictKit.BatchFitNodeCounts -quit.</summary>
        public static void BatchFitNodeCounts() => FitNodeCounts();

        /// <summary>The largest n &lt;= want that lands in full on every seed 1..FitSeeds.</summary>
        public static int FitAll(District district, int want, IReadOnlyList<Bounds> blockers)
        {
            int n = want;
            for (ulong seed = 1; seed <= FitSeeds && n > 0; seed++)
            {
                // The spare darts scale with the count, so a smaller count is checked again from the first seed.
                int got = ResourceNodeSpawner.Plan(district, n, new Core.Rng.RngStream(seed * 7919UL), blockers, null).Count;
                if (got < n) { n = got; seed = 0; }
            }
            return n;
        }

        // ───────────────────────────── Build ─────────────────────────────

        public static void BuildAll()
        {
            EnsureFolder(PrefabDir);
            EnsureFolder(NodePrefabDir);
            EnsureFolder(MatDir);
            EnsureFolder(DistrictDataDir);
            EnsureFolder(NodeDataDir);

            CreateMaterials();
            var nodes = BuildNodes();

            var built = new List<string>();
            foreach (var spec in Specs())
                built.Add(BuildDistrict(spec, nodes));
            AssetDatabase.SaveAssets();
            FitNodeCounts();
            Debug.Log("[DistrictKit] Built " + built.Count + " districts:\n" + string.Join("\n", built));
        }

        static string BuildDistrict(Spec spec, Dictionary<string, ResourceNodeDef> nodes)
        {
            var def = LoadOrCreate<DistrictDef>($"{DistrictDataDir}/District_{spec.id}.asset");
            s_graveSite = spec.kind == DistrictKind.Graves; // the builders' Subtract calls count plots the same way
            var site = new Site("PF_District_" + spec.id, spec.fx, spec.fz, spec.ground, spec.seed);
            spec.build(site);
            bool graves = spec.kind == DistrictKind.Graves;
            s_graveSite = graves;
            var free = site.FreeAreas(graves);
            int capacity = free.Sum(Capacity);

            var district = site.Root.AddComponent<District>();
            district.def = def;
            district.dressing = site.Dressing;
            district.graveAreas = graves ? free : new List<Rect>();
            district.nodeAreas = graves ? new List<Rect>() : free;
            Physics.SyncTransforms();
            site.Validate();
            // Draw-call pass (2026-11-24): the dressing's static pieces merged per material and area, small ones without
            // shadows and on the SmallProps layer. After Validate and the area fit, which read the pieces as placed.
            var merge = StaticMerge.Optimize(site.Dressing, "District_" + spec.id);
            Debug.Log($"[DistrictKit] {spec.id}: {merge}");

            int tris = 0;
            foreach (var mf in site.Root.GetComponentsInChildren<MeshFilter>())
                if (mf.sharedMesh != null) tris += (int)(mf.sharedMesh.GetIndexCount(0) / 3);
            foreach (var l in site.Root.GetComponentsInChildren<Light>(true))
                Debug.LogError($"[DistrictKit] {site.Root.name}: Light on {l.name}; districts must be emissive only");

            var prefab = PrefabUtility.SaveAsPrefabAsset(site.Root, $"{PrefabDir}/{site.Root.name}.prefab");
            Object.DestroyImmediate(site.Root);

            def.displayName = spec.display;
            def.kind = spec.kind;
            def.description = spec.description;
            def.footprint = new Vector2Int(spec.fx, spec.fz);
            def.ring = spec.ring;
            def.prefab = prefab;
            int want = graves ? spec.plots : spec.nodes;
            int count = Mathf.Min(want, capacity);
            if (count < want) Debug.LogWarning($"[DistrictKit] {spec.id}: wanted {want} but only {capacity} fit; capped");
            def.plotCount = graves ? count : 0;
            def.nodeCount = graves ? 0 : count;
            def.graveTypes = spec.graves.Select(g => new GraveTypeEntry
            {
                type = AssetDatabase.LoadAssetAtPath<GraveTypeDef>($"{DataRoot}/Graves/Grave_{g.grave}.asset"),
                weight = g.weight,
            }).ToArray();
            foreach (var g in def.graveTypes)
                if (g.type == null) Debug.LogError($"[DistrictKit] {spec.id}: missing grave type (run Create Default Content)");
            def.nodes = spec.nodeWeights.Select(n => new ResourceNodeEntry { node = nodes[n.node], weight = n.weight }).ToArray();
            EditorUtility.SetDirty(def);

            string warn = site.Warnings.Count > 0 ? "\n    ! " + string.Join("\n    ! ", site.Warnings) : "";
            return $"  {spec.id}: {spec.kind} ring {spec.ring} {spec.fx}x{spec.fz}, {(graves ? "plots" : "nodes")} {count}/{want} (fits {capacity} in {free.Count} areas), {tris} tris{warn}";
        }

        // Grave districts count 4.0 x 3.3 m plots; forests and mines keep the 3 m node grid.
        static bool s_graveSite;
        static int Capacity(Rect r) => s_graveSite
            ? Mathf.FloorToInt(r.width / PlotX + 0.001f) * Mathf.FloorToInt(r.height / PlotZ + 0.001f)
            : Mathf.FloorToInt(r.width / 3f + 0.001f) * Mathf.FloorToInt(r.height / 3f + 0.001f);

        // ───────────────────────────── Nodes and ore ─────────────────────────────

        static Dictionary<string, ResourceNodeDef> BuildNodes()
        {
            var branch = AssetDatabase.LoadAssetAtPath<LootDef>($"{DataRoot}/Loot/Loot_DeadBranch.asset");
            if (branch == null) Debug.LogError("[DistrictKit] Loot_DeadBranch missing (run Create Default Content)");
            var ore = IronOreLoot();

            var d = new Dictionary<string, ResourceNodeDef>();
            // Same trees, work and drops as the yard's (YardDressing: 4 / 6 work at hands 0.5 = 8 / 12 s).
            d["DeadSapling"] = NodeDef("DeadSapling", "Dead Sapling", WorkKind.Wood, 4f, 1.2f, new[] { branch, branch },
                TreeNode("PF_Node_DeadSapling", "PF_Tree_Dead_Small", 1.8f, 0.16f));
            d["DeadTree"] = NodeDef("DeadTree", "Dead Tree", WorkKind.Wood, 6f, 1.5f, new[] { branch, branch, branch },
                TreeNode("PF_Node_DeadTree", "PF_Tree_Dead_Large", 1.7f, 0.2f));
            // KayKit forest wave (2026-11-17): a middle dead tree, and a living autumn pine for the outer forests
            // (more wood, more work).
            d["DeadTreeMedium"] = NodeDef("DeadTreeMedium", "Dead Tree", WorkKind.Wood, 5f, 1.4f, new[] { branch, branch },
                TreeNode("PF_Node_DeadTreeMedium", "PF_Tree_Dead_Medium", 1.75f, 0.18f));
            d["AutumnPine"] = NodeDef("AutumnPine", "Autumn Pine", WorkKind.Wood, 8f, 1.6f, new[] { branch, branch, branch, branch },
                TreeNode("PF_Node_AutumnPine", "PF_Tree_Pine_Orange_Medium", 1.3f, 0.22f));
            // Iron veins: 7 s / 10 s at speed 1 (14 / 20 s bare-handed; a pickaxe later).
            // Ore wave 1 (2026-11-27, owner-approved): KayKit Dungeon EXTRA rock piles (forge batch kaykit-ore-wave1);
            // the greybox blocks stay as the fallback until the forge prefabs are imported.
            d["IronVein"] = NodeDef("IronVein", "Iron Vein", WorkKind.Metal, 7f, 1.3f, new[] { ore, ore },
                KayKitVein("PF_Node_IronVein", OreRocks, 1f, 4, 4141) ?? VeinNode("PF_Node_IronVein", 1f, 4, mGlintIron, 4141));
            d["RichIronVein"] = NodeDef("RichIronVein", "Rich Iron Vein", WorkKind.Metal, 10f, 1.6f, new[] { ore, ore, ore, ore },
                KayKitVein("PF_Node_RichIronVein", OreRocksGold, 1.4f, 0, 5151) ?? VeinNode("PF_Node_RichIronVein", 1.4f, 7, mGlintGold, 5151));
            return d;
        }

        static ResourceNodeDef NodeDef(string file, string display, WorkKind kind, float work, float radius, LootDef[] drops, GameObject prefab)
        {
            var def = LoadOrCreate<ResourceNodeDef>($"{NodeDataDir}/Node_{file}.asset");
            def.displayName = display;
            def.workKind = kind;
            def.work = work;
            def.radius = radius;
            def.drops = drops;
            def.prefab = prefab;
            // Pre-configure the prefab's Breakable the same way, so it works even if the runtime only GetComponents it.
            var root = PrefabUtility.LoadPrefabContents(AssetDatabase.GetAssetPath(prefab));
            root.GetComponent<Breakable>().Configure(display, kind, work, drops);
            PrefabUtility.SaveAsPrefabAsset(root, AssetDatabase.GetAssetPath(prefab));
            PrefabUtility.UnloadPrefabContents(root);
            EditorUtility.SetDirty(def);
            return def;
        }

        /// <summary>Root (Breakable + trunk capsule) → Visual (the yard's dead tree).</summary>
        static GameObject TreeNode(string name, string forge, float scale, float trunk)
        {
            var root = new GameObject(name);
            var tree = YardDressing.Nest(forge, root.transform, Vector3.zero, 0f, Vector3.one * scale, "Visual");
            var b = WorldBounds(tree);
            var cap = root.AddComponent<CapsuleCollider>();
            cap.direction = 1;
            cap.height = b.max.y;
            cap.center = new Vector3(0f, b.max.y * 0.5f, 0f);
            cap.radius = trunk;
            root.AddComponent<Breakable>();
            return SavePrefab(root, $"{NodePrefabDir}/{name}.prefab");
        }

        // Forge prefabs of the ore wave (ArtPipeline/batches/kaykit-ore-wave1.toml). AssetForge replaces them wholesale
        // on every import, so these wrappers only nest them.
        public const string OreRocks = "PF_Ore_Rocks", OreRocksGold = "PF_Ore_RocksGold",
            OreNuggetMedium = "PF_Ore_NuggetMedium", OreNuggetLarge = "PF_Ore_NuggetLarge";
        const string ForgePrefabDir = "Assets/_Game/Art/Prefabs";

        /// <summary>The node's collider footprint at size 1 (x, z); unchanged from the greybox vein.</summary>
        static readonly Vector2 VeinFootprint = new Vector2(1.7f, 1.4f);
        /// <summary>How far past the collider's Z edge the pile may reach (m at size 1): the pile is nearly square.</summary>
        const float VeinOverhangZ = 0.1f;
        /// <summary>The ore drop's height (m).</summary>
        public const float OreDropHeight = 0.3f;

        static bool ForgeHas(string prefab) => AssetDatabase.LoadAssetAtPath<GameObject>($"{ForgePrefabDir}/{prefab}.prefab") != null;

        /// <summary>
        /// The KayKit rock pile under <c>Visual</c>, scaled uniformly to the node's footprint
        /// (<see cref="VeinFootprint"/> x <paramref name="size"/>, Z may overhang <see cref="VeinOverhangZ"/>), centred, on the
        /// ground; <paramref name="nuggets"/> medium iron nuggets set into its faces (found by rays at a temporary mesh
        /// collider, so they sit on the surface). The root keeps the greybox vein's box collider and <see cref="Breakable"/>,
        /// so node counts, reach and the summon are unchanged. Null while the forge prefabs aren't imported.
        /// </summary>
        static GameObject KayKitVein(string name, string pile, float size, int nuggets, int seed)
        {
            if (!ForgeHas(pile) || (nuggets > 0 && !ForgeHas(OreNuggetMedium)))
            {
                Debug.LogWarning($"[DistrictKit] {pile}/{OreNuggetMedium} not imported yet; {name} stays greybox");
                return null;
            }
            var rng = new System.Random(seed);
            var root = new GameObject(name);
            var visual = new GameObject("Visual").transform;
            visual.SetParent(root.transform, false);
            var rocks = YardDressing.Nest(pile, visual, Vector3.zero, 0f, Vector3.one, "Rocks");
            var b = WorldBounds(rocks);
            float s = size * Mathf.Min(VeinFootprint.x / b.size.x, (VeinFootprint.y + 2f * VeinOverhangZ) / b.size.z);
            rocks.transform.localScale = Vector3.one * s;
            b = WorldBounds(rocks);
            rocks.transform.localPosition -= new Vector3(b.center.x, b.min.y, b.center.z);
            b = WorldBounds(rocks);

            if (nuggets > 0)
            {
                // A temporary collider on the pile's meshes to find its faces; removed before saving.
                var temp = new List<MeshCollider>();
                foreach (var mf in rocks.GetComponentsInChildren<MeshFilter>())
                {
                    var mc = mf.gameObject.AddComponent<MeshCollider>();
                    mc.sharedMesh = mf.sharedMesh;
                    temp.Add(mc);
                }
                Physics.SyncTransforms();
                for (int i = 0; i < nuggets; i++)
                {
                    // Round the pile, on its front half's faces, at a third to two thirds of its height.
                    float a = (i + 0.5f) * Mathf.PI * 2f / nuggets + Range(rng, -0.35f, 0.35f);
                    var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    float h = b.min.y + b.size.y * Range(rng, 0.3f, 0.65f);
                    var from = new Vector3(b.center.x, h, b.center.z) + dir * (b.extents.magnitude + 1f);
                    bool hit = false;
                    foreach (var mc in temp)
                    {
                        if (!mc.Raycast(new Ray(from, -dir), out var rh, 10f)) continue;
                        // 0.28-0.36 m: at 0.2 m they vanished on a 0.9 m pile in the first kit shots.
                        float n = Range(rng, 1.4f, 1.8f) * size;
                        var nug = YardDressing.Nest(OreNuggetMedium, visual, Vector3.zero, 0f, Vector3.one * n, "Nugget");
                        // Up along the face's normal, sunk partly into it so it reads as set in the rock.
                        nug.transform.rotation = Quaternion.FromToRotation(Vector3.up, rh.normal) * Quaternion.Euler(0f, Range(rng, 0f, 360f), 0f);
                        var nb = WorldBounds(nug);
                        nug.transform.position = rh.point - rh.normal * (nb.extents.y * 0.4f);
                        hit = true;
                        break;
                    }
                    if (!hit) Debug.LogWarning($"[DistrictKit] {name}: nugget {i} found no face");
                }
                foreach (var mc in temp) Object.DestroyImmediate(mc);
            }

            var box = root.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, 0.5f * size, 0f);
            box.size = new Vector3(VeinFootprint.x, 1f, VeinFootprint.y) * size;
            root.AddComponent<Breakable>();
            int tris = 0;
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
                if (mf.sharedMesh != null) tris += (int)(mf.sharedMesh.GetIndexCount(0) / 3);
            var all = WorldBounds(root);
            Debug.Log($"[DistrictKit] {name}: pile x{s:0.000}, {all.size.x:0.00} x {all.size.y:0.00} x {all.size.z:0.00} m, {tris} tris");
            return SavePrefab(root, $"{NodePrefabDir}/{name}.prefab");
        }

        /// <summary>A stylised cluster of ore rocks (tilted toon blocks) with glinting metal crystals.</summary>
        static GameObject VeinNode(string name, float size, int glints, Material glint, int seed)
        {
            var rng = new System.Random(seed);
            var root = new GameObject(name);
            var visual = new GameObject("Visual").transform;
            visual.SetParent(root.transform, false);
            var rocks = new (Vector3 pos, Vector3 scale)[]
            {
                (new Vector3(0f, 0.42f, 0f), new Vector3(1.1f, 0.95f, 0.95f)),
                (new Vector3(0.55f, 0.28f, 0.25f), new Vector3(0.7f, 0.6f, 0.75f)),
                (new Vector3(-0.5f, 0.24f, -0.2f), new Vector3(0.65f, 0.5f, 0.6f)),
            };
            foreach (var r in rocks)
            {
                var go = Prim(PrimitiveType.Cube, "Rock", visual, r.pos * size, r.scale * size,
                    new Vector3(Range(rng, -18f, 18f), Range(rng, 0f, 90f), Range(rng, -18f, 18f)), mOreRock);
                Object.DestroyImmediate(go.GetComponent<Collider>());
            }
            // Rust streak on the big rock, then the glints poking out of the faces.
            var rust = Prim(PrimitiveType.Cube, "Rust", visual, new Vector3(0.1f, 0.62f, -0.2f) * size, new Vector3(0.7f, 0.5f, 0.75f) * size,
                new Vector3(20f, 35f, -10f), mRust);
            Object.DestroyImmediate(rust.GetComponent<Collider>());
            for (int i = 0; i < glints; i++)
            {
                float a = i * Mathf.PI * 2f / glints + Range(rng, -0.3f, 0.3f);
                float rad = Range(rng, 0.35f, 0.55f) * size;
                var p = new Vector3(Mathf.Cos(a) * rad, Range(rng, 0.35f, 0.85f) * size, Mathf.Sin(a) * rad);
                float s = Range(rng, 0.7f, 1.2f) * size;
                var g = Prim(PrimitiveType.Cube, "Glint", visual, p, new Vector3(0.13f, 0.32f, 0.13f) * s,
                    new Vector3(Range(rng, -40f, 40f), Range(rng, 0f, 90f), Range(rng, -40f, 40f)), glint);
                Object.DestroyImmediate(g.GetComponent<Collider>());
            }
            var box = root.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, 0.5f * size, 0f);
            box.size = new Vector3(1.7f, 1f, 1.4f) * size;
            root.AddComponent<Breakable>();
            return SavePrefab(root, $"{NodePrefabDir}/{name}.prefab");
        }

        /// <summary>Loot_IronOre: Goods, 1 slot, 1 Metal for now (placeholder until the smelting path).</summary>
        static LootDef IronOreLoot()
        {
            var def = LoadOrCreate<LootDef>($"{DataRoot}/Loot/Loot_IronOre.asset");
            def.displayName = "Iron Ore";
            def.kind = LootKind.Goods;
            def.slots = 1;
            def.stackHeight = 0.25f;
            def.greyboxColor = new Color(0.55f, 0.33f, 0.24f);
            def.yields = new[] { new ResourceAmount(Resource.Metal, 1) };
            def.material = GraveyardShift.Core.Orders.MaterialKind.Ore; def.materialUnits = 1; // counts as one Ore on a shift order

            // Ore wave 1: the KayKit large iron nugget at OreDropHeight, a chunky blue-grey lump (the ingot is a long bar).
            // Its palette material is the Toon shader, so the loot cue's rim works on it.
            if (ForgeHas(OreNuggetLarge))
            {
                var lump = new GameObject("PF_LootSet_IronOre");
                var nug = YardDressing.Nest(OreNuggetLarge, lump.transform, Vector3.zero, 25f, Vector3.one, "Nugget");
                // Laid on its side (owner, 2026-11-27: upright it read as an egg); OreDropHeight is now its long side.
                nug.transform.localRotation = Quaternion.Euler(0f, 25f, 0f) * Quaternion.Euler(0f, 0f, 90f);
                var nb = WorldBounds(nug);
                nug.transform.localScale *= OreDropHeight / Mathf.Max(nb.size.x, nb.size.z);
                nb = WorldBounds(nug);
                nug.transform.localPosition -= new Vector3(nb.center.x, nb.min.y, nb.center.z);
                def.stackHeight = nb.size.y;
                def.prefab = SavePrefab(lump, $"{PrefabDir}/Loot/PF_LootSet_IronOre.prefab");
                EditorUtility.SetDirty(def);
                return def;
            }
            Debug.LogWarning($"[DistrictKit] {OreNuggetLarge} not imported yet; PF_LootSet_IronOre stays greybox");
            var root = new GameObject("PF_LootSet_IronOre");
            var chunk = Prim(PrimitiveType.Cube, "Chunk", root.transform, new Vector3(0f, 0.12f, 0f), new Vector3(0.3f, 0.22f, 0.26f),
                new Vector3(12f, 25f, -8f), mOreRock);
            Object.DestroyImmediate(chunk.GetComponent<Collider>());
            foreach (var (p, e) in new[] { (new Vector3(0.08f, 0.22f, 0.02f), new Vector3(30f, 10f, 40f)), (new Vector3(-0.09f, 0.18f, -0.06f), new Vector3(-35f, 60f, -20f)) })
            {
                var g = Prim(PrimitiveType.Cube, "Glint", root.transform, p, new Vector3(0.07f, 0.16f, 0.07f), e, mGlintIron);
                Object.DestroyImmediate(g.GetComponent<Collider>());
            }
            def.prefab = SavePrefab(root, $"{PrefabDir}/Loot/PF_LootSet_IronOre.prefab");
            EditorUtility.SetDirty(def);
            return def;
        }

        // ───────────────────────────── Districts ─────────────────────────────
        //
        // Layout rules for a 30 x 20 cell (local X -15..15, Z -10..10): paths down x = 0 and along z = 0 leave four
        // quarters of 12 x 7 m (|x| 1.5..13.5, |z| 1.5..8.5), each 4 columns x 2 rows of 3 m plots with 1 m spare in Z.
        // So dressing goes (a) in a quarter's OUTER column (|x| > 10.5: costs 2 plots), (b) in the 1 m Z slack
        // along the paths or the outer edge (costs nothing if thin: use a small pad), or (c) takes a quarter on purpose.

        static void OverflowRows(Site s)
        {
            s.GridPaths(1.2f, 1.2f, mPathDirt);
            // Two cells (owner, 2026-11-17: every grave district has room for 15 fixed plots and its dressing):
            // the dressing below is the one-cell layout, built in one cell; the other is plots round its own crossing.
            s.DressIn(0f, 10f);
            s.LanternPost(-1.45f, 1.6f, 0f);
            s.LanternPost(1.45f, -1.6f, 180f);
            // "Plots available" by the crossing, a crate of spare markers, a fresh pit with its shovel, a coffin waiting.
            s.Pad = 0.2f;
            s.Put("PF_Goods_Grave_Sign", 5.5f, -1.75f, 180f, 2.0f);
            s.Pad = PropPad;
            s.Put("PF_Dungeon_Crates_Stacked", -12.4f, -7.0f, 0f, 0.75f);
            for (int i = 0; i < 4; i++)
            {
                var m = s.Put(i % 2 == 0 ? "PF_GraveMarker_A" : "PF_GraveMarker_B", -12.9f + i * 0.27f, -5.6f + (i % 2) * 0.12f, 6f * i - 8f, 1.25f, Col.None);
                m.transform.localRotation *= Quaternion.Euler(-16f - i * 3f, 0f, 0f);
            }
            s.Mound(12.2f, 6.6f, new Vector3(1.3f, 1.1f, 1.2f), 0f);
            var shovel = s.Put("PF_Shovel", 12.0f, 5.2f, 0f, 1f, Col.None);
            shovel.transform.localRotation *= Quaternion.Euler(-14f, 0f, 16f);
            s.Put("PF_Coffin", -12.3f, 6.8f, 0f);
            s.Put("PF_Dungeon_Barrel_Large", 12.4f, -7.2f, 0f, 0.6f);
            s.Put("PF_Dungeon_Barrel_Large", 12.6f, -6.0f, 30f, 0.45f);
            // Critic pass 19: the dressing cell's inner quarters were bare lawn. An open trench being dug in the north-west
            // quarter (dark cut, spoil heaps, planks across, a stack of fresh markers), and a tall leaning "plots
            // available" signpost in the north-east one: a landmark over the fence.
            Trench(s, -6.5f, 4.6f);
            s.Block("SignPost", new Vector3(6.4f, 2.25f, 4.8f), new Vector3(0.24f, 4.5f, 0.24f), mWood, new Vector3(0f, 0f, 6f));
            var big = s.Put("PF_Goods_Grave_Sign", 6.6f, 4.65f, 180f, 2.6f, Col.None);
            big.transform.localPosition += Vector3.up * 2.4f;
            big.transform.localRotation *= Quaternion.Euler(0f, 0f, 6f);
            s.LanternPost(4.6f, 6.6f, 0f);
            OverflowRowsSouth(s);
        }

        /// <summary>The vault floor's palette material, tinted down to worn slate (#4A4760 over its colours).</summary>
        static Material WornTile()
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Art/Prefabs/PF_Dungeon_Floor_Tile_Large.prefab");
            var r = src != null ? src.GetComponentInChildren<Renderer>() : null;
            if (r == null || r.sharedMaterial == null) return null;
            const string path = "Assets/_Game/Art/Atmosphere/M_Toon_VaultTileWorn.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(r.sharedMaterial); AssetDatabase.CreateAsset(m, path); }
            m.CopyPropertiesFromMaterial(r.sharedMaterial);
            m.SetColor("_BaseColor", Atmosphere.H("#8A86A8"));
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>An open trench line: a dark cut, three spoil heaps along it, planks across and a stack of new markers.</summary>
        static void Trench(Site s, float x, float z)
        {
            // Critic re-check 2: the black cut read as a void. Earth now: a dark loose-earth bed between two low banks of
            // turned soil (the ground can't be cut here, so the trench is the dug earth, not a hole).
            var bed = Atmosphere.StoneMaterial("M_Toon_TrenchBed", "#2E2219");
            bed.SetFloat("_ShadowFloor", 1f);
            bed.SetFloat("_OutlineWidth", 0f);
            var bank = Atmosphere.StoneMaterial("M_Toon_TrenchBank", "#4A3324");
            bank.SetFloat("_ShadowFloor", 1f);
            s.Block("TrenchBed", new Vector3(x, 0.02f, z), new Vector3(5.6f, 0.04f, 1.0f), bed, collide: false);
            foreach (float side in new[] { -1f, 1f })
                s.Block("TrenchBank", new Vector3(x, 0.12f, z + side * 0.62f), new Vector3(5.8f, 0.24f, 0.3f), bank, new Vector3(side * 8f, 0f, 0f), collide: false);
            foreach (float end in new[] { -1f, 1f })
                s.Block("TrenchEnd", new Vector3(x + end * 2.92f, 0.1f, z), new Vector3(0.3f, 0.2f, 1.5f), bank, collide: false);
            for (int i = 0; i < 3; i++) s.Mound(x - 1.9f + i * 1.9f, z + 1.15f, new Vector3(1.1f, 0.9f + 0.15f * i, 1.0f), 10f * i);
            for (int i = 0; i < 3; i++)
                s.Block("Plank", new Vector3(x - 1.6f + i * 1.6f, 0.27f, z), new Vector3(0.3f, 0.05f, 1.7f), mWood, new Vector3(0f, 4f - 4f * i, 0f), collide: false);
            // The shovel stuck upright in the bed, mid-dig.
            var shovel = s.Put("PF_Shovel", x + 2.1f, z + 0.1f, 25f, 1f, Col.None);
            shovel.transform.localRotation *= Quaternion.Euler(-6f, 0f, 5f);
            shovel.transform.localPosition += Vector3.down * 0.15f;
            for (int i = 0; i < 6; i++)
            {
                var m = s.Put(i % 2 == 0 ? "PF_GraveMarker_A" : "PF_GraveMarker_B", x - 2.8f + i * 0.22f, z - 1.2f, 4f * i, 1.2f, Col.None);
                m.transform.localRotation *= Quaternion.Euler(-14f - i * 2f, 0f, 0f);
            }
        }

        static void PottersField(Site s)
        {
            s.GridPaths(1.0f, 1.0f, mPathMud);
            // The yard's south side (this district's east cell's north edge, local x 0..30) has the crypt in its middle, so
            // its passages are either side of it (DistrictMap.passagesBeside, owner's playtest 2026-11-27): a mud path from
            // each down to the row path, keeping the plots off the way in.
            foreach (float side in new[] { -1f, 1f })
            {
                float px = 15f + side * GraveyardShift.Gameplay.Districts.DistrictMap.DefaultBesideOffset;
                s.PathStrip(Rect.MinMaxRect(px - 1.0f, 0f, px + 1.0f, s.Hz), mPathMud, 0.015f);
            }
            // Two cells (owner, 2026-11-17: every grave district has room for 15 fixed plots and its dressing):
            // the dressing below is the one-cell layout, built in one cell; the other is plots round its own crossing.
            s.DressIn(-15f, 0f);
            // Puddles on the mud lanes (no keep-out: they're on the path).
            s.Puddle(0f, -5.2f, 1.7f, 1.3f, 15f);
            s.Puddle(-7.5f, 0.1f, 2.2f, 1.2f, -10f);
            s.Puddle(8.8f, -0.2f, 1.4f, 0.9f, 35f);
            s.Puddle(0.2f, 6.0f, 1.2f, 0.9f, 60f);
            // A tired lantern, a bit of broken fence along the top, coffins awaiting assignment, the clay pots.
            var post = s.LanternPost(-1.35f, -1.5f, 0f);
            post.transform.localRotation *= Quaternion.Euler(6f, 0f, -5f);
            s.Put("PF_Fence_Broken", -13.1f, 4.6f, 90f);
            s.Put("PF_Fence", -13.1f, 6.82f, 90f);
            s.Put("PF_Fence_Pillar", -13.1f, 3.49f, 0f, 1f, Col.None);
            s.Put("PF_Fence_Pillar", -13.1f, 7.93f, 0f, 1f, Col.None);
            s.Put("PF_Coffin", 12.3f, -6.9f, 0f);
            var top = s.Put("PF_Coffin", 12.2f, -6.8f, 7f, 1f, Col.None);
            top.transform.localPosition += Vector3.up * 0.72f;
            s.Mound(-12.2f, -6.6f, new Vector3(1.2f, 1f, 1.1f), 0f);
            var fork = s.Put("PF_Goods_Pitchfork", -12.0f, -5.3f, 20f, 1.3f, Col.None);
            fork.transform.localRotation *= Quaternion.Euler(-12f, 0f, 8f);
            s.Pot(12.0f, 3.4f, 0.5f, false);
            s.Pot(12.7f, 4.2f, 0.4f, false);
            s.Pot(12.0f, 5.0f, 0.45f, true);
            s.Pot(-12.4f, 3.2f, 0.45f, false);
            s.Pot(-12.6f, 4.0f, 0.35f, true);
            // Critic pass 19: the emptiest district. A great decorated dead tree over a heap of the potters' urns and a
            // tipped pauper's coffin, in the north-east quarter: its landmark and its story.
            s.Put("PF_Tree_Dead_Large_Decorated", 6.5f, 5.0f, 20f, 1.6f, Col.Trunk, 0.35f);
            var sizes = new[] { 0.9f, 0.75f, 0.6f, 0.85f, 0.5f, 0.7f, 0.55f, 0.8f, 0.65f };
            for (int i = 0; i < sizes.Length; i++)
            {
                float a = i * 2.39996f, r = 1.6f + 0.35f * (i % 3);
                s.Pot(6.5f + Mathf.Cos(a) * r, 5.0f + Mathf.Sin(a) * r * 0.7f, sizes[i], i == 2 || i == 6);
            }
            var tipped = s.Put("PF_Coffin", 3.6f, 3.4f, 35f, 1f, Col.None);
            tipped.transform.localRotation *= Quaternion.Euler(0f, 0f, 70f);
            s.SitOnGround(tipped);
            s.Refresh(tipped);

            // Critic re-check 3: the dressing cell's south quarter was empty. A potter's wheel (a wooden disc on a stand,
            // a lump of clay on it, a stool) beside a drying board of four pots.
            s.Block("WheelStand", new Vector3(-6.0f, 0.3f, -4.6f), new Vector3(0.25f, 0.6f, 0.25f), mWoodDark);
            s.Block("WheelBase", new Vector3(-6.0f, 0.04f, -4.6f), new Vector3(0.7f, 0.04f, 0.7f), mWoodDark, collide: false, shape: PrimitiveType.Cylinder);
            s.Block("Wheel", new Vector3(-6.0f, 0.63f, -4.6f), new Vector3(0.9f, 0.03f, 0.9f), mWood, collide: false, shape: PrimitiveType.Cylinder);
            s.Block("WheelClay", new Vector3(-6.0f, 0.74f, -4.6f), new Vector3(0.3f, 0.08f, 0.3f), mTerracotta, collide: false, shape: PrimitiveType.Cylinder);
            s.Block("WheelStool", new Vector3(-6.0f, 0.22f, -5.5f), new Vector3(0.4f, 0.44f, 0.4f), mWood);
            s.Block("DryingBoard", new Vector3(-3.8f, 0.35f, -5.2f), new Vector3(0.6f, 0.06f, 2.0f), mWood, collide: false);
            foreach (float bz in new[] { -6.0f, -4.4f })
                s.Block("DryingTrestle", new Vector3(-3.8f, 0.16f, bz), new Vector3(0.6f, 0.32f, 0.08f), mWoodDark);
            for (int i = 0; i < 4; i++)
            {
                s.Pot(-3.8f, -5.9f + i * 0.47f, 0.32f + 0.05f * (i % 2), false);
                s.Dressing.GetChild(s.Dressing.childCount - 1).localPosition += Vector3.up * 0.38f;
            }

            // Critic re-check 2: the plot cell's south quarter was empty. The potters' kiln, still warm: a stacked clay
            // dome with a glowing mouth toward the lane and a warm pool on the ground, and a rack of pots beside it.
            // (The plot cell is centred at dressing-local x 30: DressIn(-15, 0).)
            // Re-check 3: near the crossing (it sat in the far corner, out of sight of the paths), mouth to the lane.
            float kx = 34.3f, kz = -4.1f;
            var clay = Atmosphere.StoneMaterial("M_Toon_Kiln", "#6B4A3A");
            s.Block("KilnBase", new Vector3(kx, 0.5f, kz), new Vector3(2.0f, 0.5f, 2.0f), clay, shape: PrimitiveType.Cylinder);
            s.Block("KilnBody", new Vector3(kx, 1.35f, kz), new Vector3(1.5f, 0.35f, 1.5f), clay, collide: false, shape: PrimitiveType.Cylinder);
            s.Block("KilnTop", new Vector3(kx, 1.9f, kz), new Vector3(0.8f, 0.2f, 0.8f), clay, collide: false, shape: PrimitiveType.Cylinder);
            s.Block("KilnFlue", new Vector3(kx, 2.25f, kz), new Vector3(0.36f, 0.25f, 0.36f), mWoodDark, collide: false, shape: PrimitiveType.Cylinder);
            var hot = Atmosphere.StoneMaterial("M_Toon_KilnMouth", "#FF9A2E");
            hot.SetTexture("_EmissionMap", Texture2D.whiteTexture);
            hot.SetColor("_EmissionColor", new Color(2.4f, 0.85f, 0.2f));
            hot.SetFloat("_OutlineWidth", 0f);
            EditorUtility.SetDirty(hot);
            s.Block("KilnMouth", new Vector3(kx, 0.45f, kz + 0.99f), new Vector3(0.7f, 0.6f, 0.06f), hot, collide: false);
            s.Block("KilnMouthArch", new Vector3(kx, 0.78f, kz + 0.99f), new Vector3(0.5f, 0.12f, 0.06f), hot, collide: false);
            var forge = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Art/Materials/Smelter/M_GlowPool_Forge.mat");
            if (forge != null)
            {
                var pool = Prim(PrimitiveType.Quad, "KilnGlow", s.Dressing, new Vector3(kx, 0.03f, kz + 2.0f), new Vector3(3.5f, 3.5f, 1f), new Vector3(90f, 0f, 0f), forge);
                Object.DestroyImmediate(pool.GetComponent<Collider>());
                pool.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            // The rack: three shelves on four posts, pots on each (the bottom shelf's straight on the ground).
            float rx = kx + 2.6f;
            foreach (var (dx, dz) in new[] { (-0.8f, -0.3f), (0.8f, -0.3f), (-0.8f, 0.3f), (0.8f, 0.3f) })
                s.Block("RackPost", new Vector3(rx + dx, 0.75f, kz + dz), new Vector3(0.08f, 1.5f, 0.08f), mWood);
            for (int shelf = 0; shelf < 3; shelf++)
            {
                float y = 0.1f + shelf * 0.6f;
                s.Block("RackShelf", new Vector3(rx, y, kz), new Vector3(1.8f, 0.05f, 0.7f), mWood, collide: false);
                for (int i = 0; i < 3; i++)
                {
                    s.Pot(rx - 0.55f + i * 0.55f, kz, 0.38f + 0.06f * ((i + shelf) % 2), false);
                    s.Dressing.GetChild(s.Dressing.childCount - 1).localPosition += Vector3.up * (y + 0.03f);
                }
            }
        }

        static void WaitingList(Site s)
        {
            s.GridPaths(1.2f, 1.2f, mPathDirt);
            // The crypt behind the portal wall (CryptFacade, playtest 2026-11-23) stands in the east cell's south edge:
            // keep plots and dressing off it. The site is centred on world (-15, 30) (cells (-1,1) and (0,1)).
            var crypt = CryptFacade.Footprint(40f);
            s.Reserve(Rect.MinMaxRect(crypt.xMin + 15f, crypt.yMin - 30f, crypt.xMax + 15f, crypt.yMax - 30f));
            // Two cells (owner, 2026-11-17: every grave district has room for 15 fixed plots and its dressing):
            // the dressing below is the one-cell layout, built in one cell; the other is plots round its own crossing.
            s.DressIn(-15f, 0f);
            // Admissions, in the inner column by the crossing: a desk, the clerk's chair, a candle and "take a number".
            s.Pad = 0.25f;
            s.Put("PF_Dungeon_Table_Long", -3.0f, -4.0f, 0f);
            s.Put("PF_Dungeon_Chair", -1.75f, -4.0f, -90f);
            s.Put("PF_Dungeon_Candle_Lit", -3.2f, -3.0f, 0f, 1f, Col.None).transform.localPosition += Vector3.up * 0.75f;
            s.Put("PF_Hand_Lantern", -2.8f, -4.9f, 0f, 1f, Col.None).transform.localPosition += Vector3.up * 0.75f;
            s.Put("PF_Goods_Grave_Sign", -3.0f, -6.6f, 180f, 1.4f);
            s.Pad = PropPad;
            // The queue: coffins stood on end in the outer column, waiting their turn.
            for (int i = 0; i < 4; i++)
            {
                var c = s.Put("PF_Coffin", -12.3f, 3.5f + i * 1.4f, i % 2 == 0 ? 3f : -4f, 1f, Col.Box);
                c.transform.localRotation *= Quaternion.Euler(-90f + (i == 3 ? 10f : 0f), 0f, 0f);
                s.SitOnGround(c);
                s.Refresh(c);
            }
            // "Reserved" signs in the outer columns and a pallet of pre-engraved headstones.
            s.Put("PF_Goods_Grave_Sign", 12.6f, 6.2f, 90f, 1.5f);
            s.Put("PF_Goods_Grave_Sign", -12.6f, -6.2f, -90f, 1.5f);
            s.Block("Pallet", new Vector3(12.2f, 0.08f, -6.8f), new Vector3(1.3f, 0.16f, 1.9f), mWood);
            for (int i = 0; i < 3; i++)
            {
                var h = s.Put(i == 1 ? "PF_Grave_B" : "PF_Grave_A", 12.2f, -7.4f + i * 0.6f, 0f, 1f, Col.None);
                h.transform.localPosition += Vector3.up * 0.16f;
                h.transform.localRotation *= Quaternion.Euler(-10f, 0f, 0f);
            }
            s.LanternPost(1.45f, 1.6f, 0f);
            // Critic pass 19: the queue goes on (and on): coffins stood on end along the north edge toward the crossing,
            // and a tall "now serving" ticket pole with a hanging lantern in the empty north-east quarter.
            for (int i = 0; i < 6; i++)
            {
                var c = s.Put("PF_Coffin", -10.6f + i * 1.25f, 7.7f - 0.25f * Mathf.Sin(i * 1.3f), i % 2 == 0 ? 85f : 95f, 1f, Col.Box);
                c.transform.localRotation *= Quaternion.Euler(-90f + (i == 4 ? 8f : 0f), 0f, 0f);
                s.SitOnGround(c);
                s.Refresh(c);
            }
            s.Block("TicketPole", new Vector3(6.5f, 2f, 4.5f), new Vector3(0.2f, 4f, 0.2f), mWoodDark);
            s.Block("TicketArm", new Vector3(6.9f, 3.85f, 4.5f), new Vector3(1.0f, 0.12f, 0.12f), mWoodDark, collide: false);
            var lamp = s.Put("PF_Lantern_Hanging", 7.3f, 4.5f, 0f, 1.2f, Col.None);
            lamp.transform.localPosition += Vector3.up * 2.95f;
            var ticket = s.Put("PF_Goods_Grave_Sign", 6.5f, 4.4f, 180f, 1.6f, Col.None);
            ticket.transform.localPosition += Vector3.up * 2.2f;

            // Critic re-check 2: the plot cell's north-east quarter (dressing-local x 30-43: DressIn(-15, 0)) was bare lawn,
            // beside the crypt. The waiting room: a big "now serving" board on a post at the east end, two benches facing
            // it with three coffins "seated" upright on them, a lantern on the board.
            // Re-check 3: pulled in toward the crossing (it sat in the far corner), with a second lantern at the path's edge.
            float wx = 37.6f, wz = 4.0f;
            s.LanternPost(31.75f, 1.75f, 0f);
            s.Block("ServingPost", new Vector3(wx, 2f, wz), new Vector3(0.2f, 4f, 0.2f), mWood);
            var board = s.Put("PF_Goods_Grave_Sign", wx - 0.12f, wz, -90f, 2.5f, Col.None);
            board.transform.localPosition += Vector3.up * 1.9f;
            var servingLamp = s.Put("PF_Lantern_Hanging", wx - 0.5f, wz + 0.9f, 0f, 1.1f, Col.None);
            servingLamp.transform.localPosition += Vector3.up * 2.95f;
            s.Block("ServingArm", new Vector3(wx - 0.25f, 3.85f, wz + 0.45f), new Vector3(0.1f, 0.1f, 0.9f), mWoodDark, collide: false);
            for (int row = 0; row < 2; row++)
            {
                float bx = wx - 3.2f - row * 1.7f;
                s.Put("PF_Bench", bx, wz, 90f);
                for (int i = 0; i < (row == 0 ? 2 : 1); i++)
                {
                    var c = s.Put("PF_Coffin", bx - 0.15f, wz - 0.5f + i * 1.0f + row * 0.4f, 90f + (i == 1 ? 6f : -4f), 0.8f, Col.None);
                    c.transform.localRotation *= Quaternion.Euler(-82f, 0f, 0f);
                    s.SitOnGround(c);
                    c.transform.localPosition += Vector3.up * 0.35f; // sat on the bench
                    s.Refresh(c, Col.None);
                }
            }
        }

        // The south quarters of the plot cell (critic re-check: the 15 plots fill the middle band, so these were bare lawn).
        // Positions are in the dressing cell's frame (DressIn(0, 10)): world z = local z + 10, the quarters' centres at
        // world (±7.3, -14.8).
        const float SouthZ = -24.8f;

        /// <summary>The overflow, waiting: coffins stacked crosswise on a pallet under a lantern, a "plots available" board.</summary>
        static void CoffinStack(Site s, float x, float z)
        {
            s.Block("CoffinPallet", new Vector3(x, 0.08f, z), new Vector3(2.6f, 0.16f, 2.6f), mWood);
            var layers = new[] { (-0.6f, 0f, 0f), (0.6f, 0f, 2f), (0f, 0.72f, 88f), (0.1f, 1.44f, -4f) };
            foreach (var (dx, dy, yaw) in layers)
            {
                bool across = Mathf.Abs(yaw) > 45f;
                var c = s.Put("PF_Coffin", x + (across ? 0f : dx), z + (across ? dx : 0f), yaw, 1f, Col.None);
                c.transform.localPosition += Vector3.up * (0.16f + dy);
            }
            s.Block("CoffinTarp", new Vector3(x + 0.2f, 0.9f, z - 0.95f), new Vector3(1.9f, 1.4f, 0.06f), mWoodDark, new Vector3(-8f, 0f, 3f), collide: false);
            s.LanternPost(x - 1.9f, z + 1.4f, 90f);
            s.Put("PF_Goods_Grave_Sign", x + 1.9f, z + 1.3f, 200f, 1.6f);
        }

        static void OverflowRowsSouth(Site s)
        {
            CoffinStack(s, -7.3f, SouthZ);
            Trench(s, 7.3f, SouthZ);
        }

        static void ChapelRuin(Site s)
        {
            s.GridPaths(1.2f, 1.2f, mPathDirt);
            // Two cells (owner, 2026-11-17: every grave district has room for 15 fixed plots and its dressing):
            // the dressing below is the one-cell layout, built in one cell; the other is plots round its own crossing.
            s.DressIn(0f, 10f);
            // The chapel, roofless, takes the north-east quarter: doorway to the lane, walls broken to odd heights.
            s.Reserve(Rect.MinMaxRect(3.8f, 2.4f, 13.5f, 8.5f));
            s.Put("PF_Dungeon_Wall", 6.6f, 7.6f, 0f, 1f).transform.localScale = new Vector3(1f, 0.72f, 1f);
            s.Put("PF_Dungeon_Wall", 10.8f, 7.6f, 0f, 1f).transform.localScale = new Vector3(1f, 0.45f, 1f);
            s.Put("PF_Dungeon_Wall", 12.85f, 5.4f, 90f, 1f).transform.localScale = new Vector3(1f, 0.58f, 1f);
            s.Put("PF_Dungeon_Wall_Doorway", 4.4f, 5.4f, 90f);
            s.Put("PF_Dungeon_Pillar", 4.4f, 7.6f, 0f, 1f).transform.localScale = new Vector3(0.6f, 0.85f, 0.6f);
            s.Put("PF_Dungeon_Pillar", 12.85f, 7.6f, 0f, 1f).transform.localScale = new Vector3(0.6f, 0.66f, 0.6f);
            s.Put("PF_Dungeon_Pillar", 4.4f, 3.2f, 0f, 1f).transform.localScale = new Vector3(0.6f, 0.4f, 0.6f);
            foreach (var go in s.Dressing.Cast<Transform>().Where(t => t.name.StartsWith("PF_Dungeon_")).Select(t => t.gameObject).ToList())
                s.Refresh(go);
            // The fourth pillar fell over, long ago.
            var fallen = s.Put("PF_Dungeon_Pillar", 12.2f, 3.0f, 0f, 0.6f, Col.None);
            fallen.transform.localRotation = Quaternion.Euler(0f, 8f, 90f);
            fallen.transform.localPosition = new Vector3(12.2f, 0.5f, 3.0f);
            s.Refresh(fallen);
            // Inside: the altar with candles, a banner, a few pews (one knocked over).
            s.Put("PF_Dungeon_Table_Long", 8.6f, 6.4f, 90f);
            s.Put("PF_Dungeon_Candle_Triple", 8.0f, 6.4f, 0f, 1f, Col.None).transform.localPosition += Vector3.up * 0.75f;
            s.Put("PF_Dungeon_Candle_Triple", 9.3f, 6.3f, 30f, 1f, Col.None).transform.localPosition += Vector3.up * 0.75f;
            s.Put("PF_Dungeon_Banner_Green", 6.6f, 7.18f, 0f, 1f, Col.None).transform.localPosition += Vector3.up * 0.35f;
            s.Put("PF_Dungeon_Chair", 7.3f, 4.3f, 180f);
            s.Put("PF_Dungeon_Chair", 8.6f, 4.2f, 172f);
            var pew = s.Put("PF_Dungeon_Chair", 10.1f, 4.1f, 150f, 1f, Col.None);
            pew.transform.localRotation *= Quaternion.Euler(-90f, 0f, 0f);
            s.SitOnGround(pew);
            s.Put("PF_Dungeon_Candle_Lit", 5.2f, 4.6f, 0f, 1f, Col.None);
            s.Put("PF_Dungeon_Candle_Lit", 5.2f, 6.2f, 0f, 1f, Col.None);
            // The chapel's stone cross, toppled and broken in two, and the rubble of its bell tower.
            s.FallenCross(-12.3f, -6.4f);
            s.Rocks(12.0f, -6.6f, 1.0f, 5, mStone, 0.9f);
            s.LanternPost(-1.45f, -1.6f, 0f);
            // Critic pass 19: what's left of the bell tower, tall enough to carry over the fence (the chapel walls are low),
            // in the north-west quarter: a stone stump with a jagged top, a dark belfry opening and its lantern still lit;
            // two pews still facing the altar in the south-west quarter.
            s.Block("BellTower", new Vector3(-6.5f, 3.25f, 5.2f), new Vector3(2.4f, 6.5f, 2.4f), mStone);
            s.Block("BellTowerJag", new Vector3(-7.1f, 6.7f, 5.5f), new Vector3(0.9f, 0.9f, 0.9f), mStone, new Vector3(12f, 20f, 8f), collide: false);
            s.Block("BellTowerJag", new Vector3(-5.9f, 6.85f, 4.8f), new Vector3(0.8f, 1.1f, 0.8f), mStone, new Vector3(-8f, 35f, -10f), collide: false);
            s.Block("BellTowerJag", new Vector3(-6.3f, 6.55f, 6.1f), new Vector3(0.7f, 0.6f, 0.7f), mStoneLight, new Vector3(5f, 10f, 15f), collide: false);
            s.Block("Belfry", new Vector3(-6.5f, 4.9f, 3.98f), new Vector3(1.0f, 1.5f, 0.06f), mVoid, collide: false);
            var bell = s.Put("PF_Lantern_Hanging", -6.5f, 3.95f, 0f, 1.1f, Col.None);
            bell.transform.localPosition += Vector3.up * 4.4f;
            s.Put("PF_Bench", -6.6f, -4.0f, 90f);
            s.Put("PF_Bench", -6.6f, -6.0f, 90f);

            // Critic re-check, the bare south quarters: the churchyard's old lych-gate, its fence run broken either side,
            // in the south-west; in the south-east the oldest yew (a great dead tree) over leaning headstones and candles.
            float gx = -7.3f, gz = SouthZ;
            var gate = s.Put("PF_Arch_Gate", gx, gz, 0f, 1.3f, Col.None);
            gate.transform.localRotation *= Quaternion.Euler(0f, 0f, 3f);
            s.Refresh(gate);
            s.Put("PF_Fence", gx - 2.6f, gz, 0f);
            s.Put("PF_Fence_Broken", gx + 2.6f, gz, 0f);
            s.Put("PF_Fence_Pillar", gx - 3.75f, gz, 0f, 1f, Col.None);
            var leaning = s.Put("PF_Fence", gx - 4.95f, gz + 0.15f, 0f, 1f, Col.None);
            leaning.transform.localRotation *= Quaternion.Euler(-14f, 0f, 0f);
            s.Put("PF_Dungeon_Candle_Lit", gx - 0.9f, gz - 0.8f, 0f, 1f, Col.None);
            s.Put("PF_Dungeon_Candle_Lit", gx + 0.9f, gz - 0.8f, 0f, 1f, Col.None);

            float tx = 7.3f, tz = SouthZ;
            // Critic re-check 2: the lantern tree repeated the Potter's centrepiece. The tower's fallen bell instead, tipped
            // over and half sunk among the stones, a broken beam of its frame across it.
            // Re-check 3: a bell's silhouette (it read as a barrel). Bell-local +Y runs from the mouth (y 0) to the crown
            // (y 1.2): a frustum of stepped rings from 1.4 m to 0.8 m, a flared 0.12 m lip, a crown loop. Laid fully on its
            // side, mouth to the lane (north, local +Z), a little sunk; brighter bronze with verdigris streaks on top.
            var bellRoot = new GameObject("FallenBell").transform;
            bellRoot.SetParent(s.Dressing, false);
            bellRoot.localPosition = new Vector3(tx, 0.62f, tz - 0.2f);
            bellRoot.localRotation = Quaternion.Euler(0f, 15f, 0f) * Quaternion.Euler(-90f, 0f, 0f); // mouth (-Y) to +Z, top (+Z) up
            var bronze = Atmosphere.StoneMaterial("M_Toon_BellBronze", "#8A7A50");
            var inside = Atmosphere.StoneMaterial("M_Toon_BellInside", "#1E1D27");
            var verdigris = Atmosphere.StoneMaterial("M_Toon_Verdigris", "#4E7A62");
            verdigris.SetFloat("_OutlineWidth", 0f);
            s.Block("BellLip", new Vector3(0f, 0.06f, 0f), new Vector3(1.55f, 0.06f, 1.55f), bronze, shape: PrimitiveType.Cylinder, parent: bellRoot);
            foreach (var (dia, y, h) in new[] { (1.4f, 0.27f, 0.3f), (1.2f, 0.56f, 0.3f), (1.0f, 0.83f, 0.25f), (0.8f, 1.07f, 0.25f) })
                s.Block("BellBody", new Vector3(0f, y, 0f), new Vector3(dia, h * 0.5f, dia), bronze, collide: false, shape: PrimitiveType.Cylinder, parent: bellRoot);
            s.Block("BellMouth", new Vector3(0f, -0.006f, 0f), new Vector3(1.28f, 0.005f, 1.28f), inside, collide: false, shape: PrimitiveType.Cylinder, parent: bellRoot);
            foreach (float cx in new[] { -0.13f, 0.13f })
                s.Block("BellCrownPost", new Vector3(cx, 1.32f, 0f), new Vector3(0.08f, 0.25f, 0.12f), bronze, collide: false, parent: bellRoot);
            s.Block("BellCrownTop", new Vector3(0f, 1.46f, 0f), new Vector3(0.34f, 0.08f, 0.12f), bronze, collide: false, parent: bellRoot);
            s.Block("BellVerdigris", new Vector3(0.18f, 0.5f, 0.64f), new Vector3(0.1f, 0.55f, 0.04f), verdigris, collide: false, parent: bellRoot);
            s.Block("BellVerdigris", new Vector3(-0.22f, 0.78f, 0.5f), new Vector3(0.08f, 0.4f, 0.04f), verdigris, collide: false, parent: bellRoot);
            s.Block("BellBeam", new Vector3(tx + 0.3f, 0.5f, tz - 0.4f), new Vector3(2f, 0.25f, 0.25f), mWoodDark, new Vector3(0f, -30f, 14f), collide: false);
            var stones = new[] { (-2.0f, -1.1f, 12f, -9f), (-1.2f, 1.6f, -20f, 7f), (1.9f, -1.3f, 35f, 12f), (2.2f, 1.0f, -5f, -14f) };
            for (int i = 0; i < stones.Length; i++)
            {
                var (dx, dz, yaw, lean) = stones[i];
                var h = s.Put(i % 2 == 0 ? "PF_Grave_A" : "PF_Grave_B", tx + dx, tz + dz, 180f + yaw, 1.1f, Col.None);
                h.transform.localRotation *= Quaternion.Euler(lean, 0f, lean * 0.5f);
                s.Refresh(h);
            }
            s.Put("PF_Dungeon_Candle_Triple", tx - 0.9f, tz - 1.6f, 0f, 1f, Col.None);
            s.Put("PF_Dungeon_Candle_Lit", tx + 0.6f, tz - 1.9f, 0f, 1f, Col.None);
        }

        static void MausoleumLane(Site s)
        {
            s.GridPaths(1.0f, 1.5f, mPathStone);
            // Old money: four mausoleums along the north side facing the lane, two on the south side.
            // Critic pass 19: five copies of one crypt in a row. Alternate sizes and a little yaw, and dress two of them.
            var lane = new[] { (-24f, 1.0f, -3f), (-6.5f, 1.3f, 2f), (6.5f, 1.15f, -2f), (24f, 1.3f, 3f) };
            foreach (var (x, scale, jitter) in lane) Mausoleum(s, x, 5.75f, 180f + jitter, scale);
            Mausoleum(s, 0f, -6.1f, 0f, 1.0f); // one on the south side (owner, 2026-11-17: room for 15 plots)
            s.Pad = 0.15f;
            var flag = s.Put("PF_Dungeon_Banner_Green", -6.5f, 5.75f - 2.21f * 1.3f - 0.05f, 0f, 1.2f, Col.None); // KayKit banners face -Z: toward the lane
            flag.transform.localPosition += Vector3.up * 1.2f;
            s.Put("PF_Pumpkin_Orange_Jackolantern", 5.6f, 5.75f - 2.21f * 1.15f - 0.6f, 160f, 0.9f, Col.None);
            s.Put("PF_Pumpkin_Yellow_Jackolantern", 7.4f, 5.75f - 2.21f * 1.15f - 0.55f, 200f, 0.8f, Col.None);
            s.Pad = PropPad;
            foreach (float x in new[] { -25f, -4f, 4f, 25f }) s.LanternPost(x, 1.85f, -90f);
            foreach (float x in new[] { -21f, 0f, 21f }) s.LanternPost(x, -1.85f, 90f);
        }

        static void Mausoleum(Site s, float x, float z, float yaw, float scale)
        {
            var crypt = s.Put("PF_Crypt", x, z, yaw, scale);
            // The slate roof straight away (critic re-check: the kit preview showed rust roofs, since the slate palette was
            // only patched onto the prefabs by the scene build's Atmosphere.CryptRoof, which still swaps the coursed mesh in).
            var slate = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Art/Atmosphere/M_Toon_Palette_Crypt.mat");
            if (slate != null)
                foreach (var r in crypt.GetComponentsInChildren<MeshRenderer>())
                    if (r.TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null && mf.sharedMesh.name.Contains("Crypt")) r.sharedMaterial = slate;
            float door = (yaw == 0f ? 1f : -1f) * (2.21f * scale + 0.3f);
            s.Pad = 0.15f;
            s.Put("PF_Dungeon_Candle_Lit", x - 0.9f, z + door, 0f, 1f, Col.None);
            s.Put("PF_Dungeon_Candle_Triple", x + 0.9f, z + door, 0f, 1f, Col.None);
            s.Pad = PropPad;
        }

        static void FamilyTerraces(Site s)
        {
            s.GridPaths(1.2f, 1.2f, mPathStone);
            // Two family crypts at the top of the hill (north band), doors down the slope.
            foreach (float x in new[] { -8f, 8f })
            {
                // Critic pass 19: the "hill" was flat. Each family crypt stands on a raised terrace with steps down to the lane.
                s.Block("TerracePlatform", new Vector3(x, 0.3f, 15.6f), new Vector3(6.8f, 0.6f, 7.2f), mStone);
                s.Block("TerracePlatformTop", new Vector3(x, 0.62f, 15.6f), new Vector3(7.0f, 0.05f, 7.4f), mStoneLight, collide: false);
                for (int i = 0; i < 3; i++)
                    s.Block("TerraceStep", new Vector3(x, 0.1f + 0.2f * i, 11.65f + 0.35f * i), new Vector3(2.8f, 0.2f * (i + 1), 0.4f), mStoneLight);
                int before = s.Dressing.childCount;
                Mausoleum(s, x, 15.4f, 180f, 1.3f);
                for (int c = before; c < s.Dressing.childCount; c++)
                {
                    var t = s.Dressing.GetChild(c);
                    if (t.name.StartsWith("Terrace")) continue;
                    t.localPosition += Vector3.up * 0.6f;
                }
            }
            // Terrace walls along both cross paths (low on the downhill side, taller uphill), clear of the gates.
            s.Pad = 0.3f;
            foreach (float zc in new[] { -10f, 10f })
                foreach (float side in new[] { -1f, 1f })
                {
                    float cx = side * 6.7f;
                    s.Block("TerraceWallUp", new Vector3(cx, 0.4f, zc + 1.45f), new Vector3(8.6f, 0.8f, 0.4f), mStone);
                    s.Block("TerraceCopingUp", new Vector3(cx, 0.84f, zc + 1.45f), new Vector3(8.8f, 0.1f, 0.55f), mStoneLight, collide: false);
                    s.Block("TerraceWallDown", new Vector3(cx, 0.22f, zc - 1.45f), new Vector3(8.6f, 0.44f, 0.4f), mStone);
                    s.Block("TerraceCopingDown", new Vector3(cx, 0.47f, zc - 1.45f), new Vector3(8.8f, 0.08f, 0.55f), mStoneLight, collide: false);
                }
            s.Pad = PropPad;
            // Kerbed family beds in the middle band (kerbs are ankle-high, no collider: graves go inside them).
            foreach (float side in new[] { -1f, 1f })
                foreach (var (z0, z1) in new[] { (0.35f, 7.55f), (-7.55f, -0.35f) })
                {
                    float x0 = side > 0 ? 2.6f : -13.3f, x1 = side > 0 ? 13.3f : -2.6f;
                    s.Kerb(Rect.MinMaxRect(x0, z0, x1, z1), side > 0 ? 0 : 1);
                }
            // Obelisks at the bottom of the hill ("Est. 1666").
            s.Obelisk(-12.4f, -17.4f);
            s.Obelisk(12.4f, -17.4f);
            s.LanternPost(-1.45f, 7.0f, 0f);
            s.LanternPost(1.45f, -11.9f, 180f);

            // Critic re-check, the bare south quarters (this district is not shifted: world coordinates): a stone pergola
            // over a bench in the south-west, and in the south-east a raised planter round an old tree, benches either side.
            float px = -7.3f, pz = -14.8f;
            foreach (var (dx, dz) in new[] { (-1.4f, -1.0f), (1.4f, -1.0f), (-1.4f, 1.0f), (1.4f, 1.0f) })
            {
                s.Block("PergolaPillar", new Vector3(px + dx, 1.25f, pz + dz), new Vector3(0.36f, 2.5f, 0.36f), mStoneLight);
                s.Block("PergolaBase", new Vector3(px + dx, 0.12f, pz + dz), new Vector3(0.55f, 0.24f, 0.55f), mStone, collide: false);
            }
            for (int i = 0; i < 2; i++)
                s.Block("PergolaBeam", new Vector3(px, 2.6f, pz + (i == 0 ? -1.0f : 1.0f)), new Vector3(3.4f, 0.22f, 0.3f), mStone, collide: false);
            for (int i = 0; i < 5; i++)
                s.Block("PergolaRafter", new Vector3(px - 1.4f + i * 0.7f, 2.78f, pz), new Vector3(0.14f, 0.14f, 2.6f), mStone, collide: false);
            // Re-check 2: it read as a bare scaffold. Wooden slats over the rafters and ivy hanging off the beams.
            for (int i = 0; i < 6; i++)
                s.Block("PergolaSlat", new Vector3(px - 1.5f + i * 0.6f, 2.89f, pz), new Vector3(0.12f, 0.08f, 2.6f), mWood, collide: false);
            var ivy = Atmosphere.StoneMaterial("M_Toon_Ivy", "#3E5A3A");
            ivy.SetFloat("_OutlineWidth", 0f);
            foreach (var (dx, dz, len) in new[] { (-1.1f, -1.0f, 1.2f), (0.4f, -1.0f, 0.8f), (-0.3f, 1.0f, 1.0f), (1.2f, 1.0f, 1.3f) })
                s.Block("PergolaIvy", new Vector3(px + dx, 2.6f - len * 0.5f, pz + dz + (dz < 0 ? -0.17f : 0.17f)), new Vector3(0.3f, len, 0.03f), ivy, collide: false);
            s.Put("PF_Bench_Decorated", px, pz + 0.55f, 180f);
            s.Put("PF_Dungeon_Candle_Lit", px - 1.4f, pz - 1.0f, 0f, 1f, Col.None).transform.localPosition += Vector3.up * 0.24f;

            float qx = 7.3f, qz = -14.8f;
            s.Block("Planter", new Vector3(qx, 0.3f, qz), new Vector3(3.2f, 0.6f, 2.4f), mStone);
            s.Block("PlanterCoping", new Vector3(qx, 0.63f, qz), new Vector3(3.4f, 0.08f, 2.6f), mStoneLight, collide: false);
            s.Block("PlanterSoil", new Vector3(qx, 0.62f, qz), new Vector3(3.0f, 0.06f, 2.2f), mPathMud, collide: false);
            var tree = s.Put("PF_Tree_Dead_Large_Decorated", qx, qz, 60f, 1.9f, Col.Trunk, 0.3f);
            tree.transform.localPosition += Vector3.up * 0.62f;
            s.Put("PF_Bench", qx - 2.5f, qz, 90f);
            s.Put("PF_Bench", qx + 2.5f, qz, -90f);
        }

        static void OssuaryGarden(Site s)
        {
            s.GridPaths(1.2f, 1.2f, mPathStone);
            // Two cells (owner, 2026-11-17: every grave district has room for 15 fixed plots and its dressing):
            // the dressing below is the one-cell layout, built in one cell; the other is plots round its own crossing.
            s.DressIn(0f, -10f);
            s.Plaza(new Rect(-2.2f, -2.2f, 4.4f, 4.4f), mPlaza);
            // The centrepiece: a plinth with a skull pyramid and candles. You walk round it.
            s.Block("Plinth", new Vector3(0f, 0.4f, 0f), new Vector3(1.4f, 0.8f, 1.4f), mStone);
            s.Block("PlinthCap", new Vector3(0f, 0.84f, 0f), new Vector3(1.6f, 0.08f, 1.6f), mStoneLight, collide: false);
            foreach (var (x, z, yaw) in new[] { (-0.4f, -0.4f, 200f), (0.4f, -0.4f, 160f), (-0.4f, 0.4f, 20f), (0.4f, 0.4f, -20f) })
                s.Put("PF_Loot_Skull", x, z, yaw, 1.3f, Col.None).transform.localPosition += Vector3.up * 0.88f;
            s.Put("PF_Loot_Skull", 0f, 0f, 180f, 1.5f, Col.None).transform.localPosition += Vector3.up * 1.2f;
            s.Put("PF_Dungeon_Candle_Triple", 0f, -0.68f, 0f, 1f, Col.None).transform.localPosition += Vector3.up * 0.88f;
            s.Put("PF_Dungeon_Candle_Triple", 0f, 0.68f, 0f, 1f, Col.None).transform.localPosition += Vector3.up * 0.88f;
            // Arches over all four paths.
            s.Arch(0f, -5.6f, 0f);
            s.Arch(0f, 5.6f, 0f);
            s.Arch(-8.5f, 0f, 90f);
            s.Arch(8.5f, 0f, 90f);
            // Ossuary walls in the outer columns: skulls in a row on top, a candle in the middle.
            foreach (float sx in new[] { -1f, 1f })
                foreach (float sz in new[] { -1f, 1f })
                    s.SkullWall(sx, sz);
        }

        static void DeadwoodThicket(Site s)
        {
            s.GridPaths(1.0f, 1.0f, mPathDirt);
            // Old dead trees (not choppable, darker) in the outer columns and along the outer edges.
            foreach (var (x, z) in new[] { (-12.4f, 6.9f), (-12.6f, 3.6f), (12.3f, 7.0f), (11.8f, 4.0f), (12.4f, -6.9f), (12.0f, -3.9f), (-12.4f, -6.8f), (-11.9f, -4.0f) })
                s.DarkTree(x, z);
            foreach (var (x, z) in new[] { (4.8f, 8.0f), (-5.2f, -8.0f), (7.6f, 8.05f), (-8.2f, -8.05f) })
                s.DarkTree(x, z, 0.45f);
            s.Log(11.3f, -5.4f, 3.0f, 90f);
            s.Pad = 0.2f;
            s.Log(-6.5f, 8.05f, 3.0f, 0f);
            s.Pad = PropPad;
            s.Stump(-11.4f, 5.3f, 0.7f, 0.5f);
            s.Stump(11.2f, 5.7f, 0.6f, 0.4f);
            s.Rocks(-11.6f, -5.2f, 0.8f, 3, mRockMoss, 0.7f);
            s.Rocks(11.5f, 3.2f, 0.6f, 3, mRockMoss, 0.7f);
            s.Pad = 0.05f;
            s.Bush(6.0f, 1.8f, 0.9f);
            s.Bush(-7.5f, -1.8f, 0.9f);
            s.Bush(8.5f, -7.95f, 0.9f);
            s.Bush(-3.0f, 7.95f, 0.8f);
            s.Pad = PropPad;
            ForestMass(s, 0);
        }

        /// <summary>
        /// Critic pass 19 (forests were "an orchard of dead posts"): a second, taller ring of dark trees just inside the
        /// edges (clear of the gates on the paths), pine clusters in two opposite corners, undergrowth, felled stumps and
        /// logs, and one giant tree as the district's landmark. Dressing only: nothing here is choppable.
        /// </summary>
        static void ForestMass(Site s, int variant)
        {
            // Edges and corners only: the middle is where the choppable trees spawn (nodes need the room; a first try
            // that also filled the middle left Deadwood with 3 of its 9 trees).
            float keep = s.Pad;
            s.Pad = 0.05f;
            foreach (float x in new[] { -10.5f, -5.5f, 5.5f, 10.5f })
                foreach (float zs in new[] { -1f, 1f })
                    s.DarkTree(x + (float)(s.Rng.NextDouble() - 0.5) * 0.6f, zs * 8.7f, 0.6f);
            foreach (float z in new[] { -5.5f, 5.5f })
                foreach (float xs in new[] { -1f, 1f })
                    s.DarkTree(xs * 13.6f, z + (float)(s.Rng.NextDouble() - 0.5) * 0.6f, 0.6f);
            // Corner thickets (NE and SW: clear of the Hollow Grove's stump and fairy ring): three dark trees and a bush.
            foreach (float c in new[] { 1f, -1f })
            {
                s.DarkTree(c * 12.9f, c * 8.0f);
                s.DarkTree(c * 11.7f, c * 8.4f, 0.7f);
                s.DarkTree(c * 13.4f, c * 6.9f, 0.7f);
                s.Bush(c * 12.0f, c * 7.2f, 0.9f);
            }
            // The landmark: one giant tree in the free corner (NW for the Thicket, SE for the Grove).
            s.Put("PF_Dressing_ForestTree", variant == 0 ? -12.6f : 12.6f, variant == 0 ? 7.4f : -7.4f, 40f, 2.4f, Col.Trunk, 0.5f);
            s.Pad = keep;
        }
        static void HollowGrove(Site s)
        {
            s.GridPaths(1.0f, 1.0f, mPathDirt);
            // The hollow: a huge dead stump with a door-shaped dark hole and something's eyes in it.
            s.HollowStump(-10.6f, 5.0f);
            // A fairy ring of glowing toadstools in a clearing (kept clear of trees).
            const float fx = 10.6f, fz = -5.0f;
            s.Reserve(new Rect(fx - 2.4f, fz - 2.4f, 4.8f, 4.8f));
            for (int i = 0; i < 9; i++)
            {
                float a = i * Mathf.PI * 2f / 9f;
                s.Toadstool(fx + Mathf.Cos(a) * 1.8f, fz + Mathf.Sin(a) * 1.8f, 0.8f + 0.4f * (float)s.Rng.NextDouble());
            }
            s.Rocks(fx, fz, 0.4f, 2, mRockMoss, 0.4f);
            foreach (var (x, z) in new[] { (12.3f, 7.0f), (12.0f, 3.8f), (-12.4f, -6.9f), (-12.0f, -3.8f) })
                s.DarkTree(x, z);
            foreach (var (x, z) in new[] { (4.5f, 8.0f), (-4.5f, -8.0f), (6.8f, -8.05f) })
                s.DarkTree(x, z, 0.45f);
            s.Pad = 0.2f;
            s.Log(-5.0f, 8.05f, 2.8f, 0f);
            s.Pad = 0.05f;
            s.Bush(5.5f, 1.8f, 0.9f);
            s.Bush(-6.5f, -1.8f, 0.8f);
            s.Bush(7.5f, 7.95f, 0.8f);
            s.Pad = PropPad;
            ForestMass(s, 1);
        }

        static void LanternOrchard(Site s)
        {
            s.GridPaths(1.0f, 1.2f, mPathDirt);
            // Strings of lanterns on posts, in rows between the orchard beds.
            foreach (float x in new[] { -23f, -7f, 7f, 23f })
            {
                s.LanternLine(x, 2.7f, 8.2f);
                s.LanternLine(x, -8.2f, -2.7f);
            }
            s.Arch(-25.5f, 0f, 90f);
            s.Arch(25.5f, 0f, 90f);
            s.LanternPost(-13.55f, 1.6f, 0f);
            s.LanternPost(13.55f, -1.6f, 180f);
            // The lamplighter's supplies by the west gate, a few old trees on the outer edges.
            s.Pad = 0.15f;
            s.Put("PF_Dungeon_Barrel_Large", -27.6f, -8.0f, 0f, 0.55f);
            s.Put("PF_Dungeon_Barrel_Large", -26.6f, -8.05f, 40f, 0.45f);
            s.Put("PF_Dungeon_Barrel_Stack", 27.2f, 8.05f, 0f, 0.8f);
            s.Pad = PropPad;
            s.DarkTree(-28.0f, 7.3f);
            s.DarkTree(28.0f, -7.3f);
            s.DarkTree(-15f + 4.0f, 8.0f, 0.45f);
            s.DarkTree(15f - 4.0f, -8.0f, 0.45f);
        }

        static void OpenQuarry(Site s)
        {
            s.GridPaths(1.2f, 1.2f, mPathGravel);
            // Quarry faces along the east and west sides (outer columns), clear of the side gates.
            s.Outcrop(-12.2f, 5.4f, 1.8f, 5.0f, 3.2f);
            s.Outcrop(12.2f, 5.6f, 1.8f, 4.4f, 2.6f);
            s.Outcrop(-12.2f, -5.4f, 1.8f, 4.6f, 2.4f);
            s.Outcrop(12.2f, -5.3f, 1.8f, 5.0f, 3.4f);
            // Workings along the outer edges: barrels, a squared block waiting for a mason, a bucket and a shovel.
            s.Pad = 0.1f;
            s.Put("PF_Dungeon_Barrel_Large", 5.4f, 8.05f, 0f, 0.5f);
            s.Put("PF_Dungeon_Barrel_Large", 6.4f, 8.1f, 0f, 0.45f);
            s.Block("CutBlock", new Vector3(-4.6f, 0.45f, 8.1f), new Vector3(1.4f, 0.9f, 0.7f), mStoneLight);
            s.Block("CutBlock", new Vector3(-6.2f, 0.3f, 8.12f), new Vector3(1.0f, 0.6f, 0.6f), mStoneLight, new Vector3(0f, 6f, 0f));
            s.Put("PF_Goods_Bucket_Metal", -3.4f, 8.0f, 0f, 1.3f, Col.None);
            var shovel = s.Put("PF_Shovel", -5.0f, 7.55f, 0f, 1f, Col.None);
            shovel.transform.localRotation *= Quaternion.Euler(-24f, 0f, 0f);
            s.Put("PF_Dungeon_Barrel_Stack", -5.5f, -8.05f, 0f, 0.85f);
            s.Pad = PropPad;
            s.LanternPost(1.45f, 1.6f, 0f);
            s.LanternPost(-1.45f, -1.6f, 180f);
            // Critic pass 19: "nothing has been quarried". Worked ledges stepping down from each face, a hoist over the
            // south-west workings, and a pit headframe in the north-east quarter as the district's landmark.
            // (Worked ledges were tried here and cut: they cost an ore node and didn't read, critic re-check.)

            Headframe(s, 9.2f, 7.4f); // on the north edge: the middle is where the ore spawns

        }

        /// <summary>Two cut steps stepping down from a quarry face toward the lane, with lighter worked tops.</summary>
        static void Ledges(Site s, float x, float z, float depth)
        {
            float keep = s.Pad;
            s.Pad = 0.02f; // tight: the ore spawns right up to the faces
            float inward = -Mathf.Sign(x);
            s.Block("Ledge", new Vector3(x + inward * 1.35f, 0.5f, z), new Vector3(0.9f, 1.0f, depth * 0.8f), mRockDark);
            s.Block("LedgeTop", new Vector3(x + inward * 1.35f, 1.02f, z), new Vector3(0.95f, 0.05f, depth * 0.8f + 0.05f), Atmosphere.StoneMaterial("M_Toon_CutStone", "#7A7488"), collide: false);
            s.Pad = keep;
        }

        /// <summary>A timber pit headframe about 5 m tall with a sheave wheel: a mine landmark that shows over the fence.</summary>
        static void Headframe(Site s, float x, float z)
        {
            float keep = s.Pad;
            s.Pad = 0.02f;
            foreach (var (dx, dz) in new[] { (-1f, -1f), (1f, -1f), (-1f, 1f), (1f, 1f) })
                s.Block("HeadframeLeg", new Vector3(x + dx * 1.0f, 2.5f, z + dz * 1.0f), new Vector3(0.24f, 5.0f, 0.24f), mWood, new Vector3(dz * 4f, 0f, -dx * 4f));
            s.Block("HeadframeTop", new Vector3(x, 4.9f, z), new Vector3(1.8f, 0.24f, 1.8f), mWood, collide: false);
            s.Block("HeadframeBrace", new Vector3(x, 2.4f, z - 1.0f), new Vector3(2.1f, 0.16f, 0.16f), mWood, collide: false);
            s.Block("HeadframeBrace", new Vector3(x, 2.4f, z + 1.0f), new Vector3(2.1f, 0.16f, 0.16f), mWood, collide: false);
            s.Block("SheaveWheel", new Vector3(x, 5.6f, z), new Vector3(1.6f, 0.08f, 1.6f), mWoodDark, new Vector3(90f, 0f, 0f), collide: false, shape: PrimitiveType.Cylinder);
            s.Block("SheaveHub", new Vector3(x, 5.6f, z), new Vector3(0.3f, 0.2f, 0.3f), mMetal, new Vector3(90f, 0f, 0f), collide: false, shape: PrimitiveType.Cylinder);
            s.Block("PitCollar", new Vector3(x, 0.15f, z), new Vector3(1.6f, 0.3f, 1.6f), mStone);
            s.Block("PitDark", new Vector3(x, 0.31f, z), new Vector3(1.2f, 0.02f, 1.2f), mVoid, collide: false);
            s.Pad = keep;
        }

        static void OldMineEntrance(Site s)
        {
            s.GridPaths(1.2f, 1.2f, mPathGravel);
            // The hill and the adit, north-west, facing the lane.
            s.MineEntrance(-11.0f, 4.0f);
            // Rails from the adit across the lane to the spoil heap, a loaded cart and one that tipped over.
            s.Rails(-11.0f, -7.6f, 3.9f);
            s.Cart(-11.0f, -3.6f, 0f, false);
            s.Cart(-11.6f, -7.3f, 100f, true);
            s.Pad = 0.05f;
            s.TimberFrame(-11.0f, -5.5f, 1.9f, 2.4f);
            s.Pad = 0.1f;
            s.Rocks(-8.6f, -8.0f, 0.5f, 4, mRock, 0.5f);
            s.Pad = 0.2f;
            s.Put("PF_Goods_Grave_Sign", -7.6f, 2.0f, 180f, 1.4f);
            s.Put("PF_Dungeon_Barrel_Stack", -5.8f, 8.05f, 0f, 0.8f);
            s.Pad = PropPad;
            s.LanternPost(-1.45f, 1.6f, 0f);
            s.Outcrop(12.2f, 5.6f, 1.8f, 4.4f, 2.4f);
            s.Outcrop(12.2f, -5.4f, 1.8f, 4.0f, 2.0f);
            // Critic pass 19: the east half was two boxes. A pit headframe (the landmark), worked ledges on the outcrops.
            // (A headframe was tried here too and cut: it cost an ore node. The adit and carts are this district's landmark.)
        }

        static void CollapsedVault(Site s)
        {
            s.GridPaths(1.2f, 1.2f, mPathGravel);
            // What's left of the vault floor, at the crossing.
            // Critic pass 19: the pristine lavender tiles read as a new patio. Darker, two tilted and sunk where the floor
            // gave way, rubble along their edges (off the path's centreline).
            var worn = WornTile();
            foreach (var (x, z, tiltX, tiltZ, sink) in new[] { (0f, 0f, 0f, 0f, 0f), (-4.4f, 0f, 6f, -3f, 0.12f), (4.4f, 0f, 0f, 0f, 0f), (0f, -4.4f, -4f, 7f, 0.1f), (0f, 4.4f, 0f, 0f, 0f) })
            {
                var tile = YardDressing.Nest("PF_Dungeon_Floor_Tile_Large", s.Paths, new Vector3(x, -0.13f - sink, z), 0f, Vector3.one, "VaultFloor");
                tile.transform.localRotation = Quaternion.Euler(tiltX, 0f, tiltZ);
                if (worn != null)
                    foreach (var r in tile.GetComponentsInChildren<Renderer>())
                    {
                        var mats = r.sharedMaterials;
                        for (int i = 0; i < mats.Length; i++) mats[i] = worn;
                        r.sharedMaterials = mats;
                    }
            }
            s.Rocks(-2.0f, 1.9f, 0.35f, 2, mStone, 0.4f); // rubble on the tiles' edges, by the path
            // Critic re-check: dark crack strips across the flat tiles (thin void slivers, zig-zagging), and three more
            // small rubble heaps at the tiles' corners, off the paths' centrelines.
            float keepPad = s.Pad;
            s.Pad = 0f;
            foreach (var (cx, cz, yaw) in new[] { (0.3f, -0.6f, 28f), (4.6f, 0.4f, -35f), (-0.4f, 4.2f, 62f), (1.1f, 0.9f, -70f) })
            {
                float a = yaw;
                var p = new Vector2(cx, cz);
                for (int k = 0; k < 3; k++)
                {
                    float len = 0.9f - 0.2f * k;
                    var dir = new Vector2(Mathf.Sin(a * Mathf.Deg2Rad), Mathf.Cos(a * Mathf.Deg2Rad));
                    var c = p + dir * len * 0.5f;
                    // Flat decals, not obstacles: built without a keep-out, so they cost no node room.
                    var crack = Prim(PrimitiveType.Cube, "VaultCrack", s.Dressing, new Vector3(c.x, 0.075f, c.y), new Vector3(0.05f, 0.012f, len), new Vector3(0f, a, 0f), mVoid);
                    Object.DestroyImmediate(crack.GetComponent<Collider>());
                    p += dir * len;
                    a += k % 2 == 0 ? 32f : -38f;
                }
            }
            // The heaps sit on the paths' edges with no pad (at the tiles' corners they cost an ore node: 8 -> 7).
            s.Rocks(0.85f, -3.2f, 0.3f, 3, mStone, 0.45f);
            s.Rocks(-3.3f, -0.85f, 0.28f, 2, mRockDark, 0.4f);
            s.Rocks(3.4f, 0.85f, 0.28f, 3, mStone, 0.4f);
            s.Pad = keepPad;

            // A collapsed arch, half-buried and leaning, in the north-west quarter: the vault's landmark.
            var arch = s.Put("PF_Arch_Gate", -7.5f, 8.0f, 8f, 1.3f, Col.None);
            arch.transform.localRotation *= Quaternion.Euler(0f, 0f, 12f);
            arch.transform.localPosition += Vector3.down * 0.6f;
            s.Refresh(arch);
            // Broken walls in the outer columns, rubble, a fallen column, a strongbox that has seen better days.
            s.Put("PF_Dungeon_Wall", -12.85f, 5.6f, 90f).transform.localScale = new Vector3(1f, 0.55f, 1f);
            var w = s.Put("PF_Dungeon_Wall_Pillar", 12.6f, 5.4f, 90f);
            w.transform.localScale = new Vector3(1f, 0.38f, 1f);
            w.transform.localRotation *= Quaternion.Euler(0f, 0f, 4f);
            s.Put("PF_Dungeon_Wall", 12.85f, -5.6f, 90f).transform.localScale = new Vector3(1f, 0.5f, 1f);
            s.Put("PF_Dungeon_Wall", -12.85f, -4.8f, 90f).transform.localScale = new Vector3(1f, 0.3f, 1f);
            foreach (var go in s.Dressing.Cast<Transform>().Where(t => t.name.StartsWith("PF_Dungeon_")).Select(t => t.gameObject).ToList())
                s.Refresh(go);
            s.Pad = 0.1f;
            var col = s.Put("PF_Dungeon_Pillar", 0f, 0f, 0f, 0.45f, Col.None);
            col.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            col.transform.localPosition = new Vector3(6.6f, 0.37f, 8.05f);
            s.Refresh(col);
            s.Pad = PropPad;
            s.Rocks(-11.9f, 7.6f, 0.6f, 4, mStone, 0.7f);
            s.Rocks(11.9f, 7.6f, 0.6f, 3, mStone, 0.6f);
            s.Rocks(12.0f, -2.9f - 0.9f, 0.5f, 3, mRockDark, 0.6f);
            s.Rocks(-11.9f, -2.9f - 0.9f, 0.5f, 3, mStone, 0.6f);
            s.Put("PF_Dungeon_Chest", -12.2f, -7.95f, 10f);
            s.Put("PF_Dungeon_Candle_Lit", -11.4f, -7.6f, 0f, 1f, Col.None);
            s.Put("PF_Dungeon_Banner_Green", -12.43f, 5.6f, -90f, 1f, Col.None).transform.localRotation *= Quaternion.Euler(0f, 0f, 7f);
            s.LanternPost(1.45f, 1.6f, 0f);
        }

        // ───────────────────────────── Site: one district under construction ─────────────────────────────

        enum Col { None, Box, Trunk }

        sealed class Site
        {
            public readonly GameObject Root;
            public readonly Transform Ground, Paths, Dressing;
            public readonly int Fx, Fz;
            public readonly float Hx, Hz;
            public readonly System.Random Rng;
            public readonly List<string> Warnings = new();
            readonly List<Rect> keepOut = new();
            readonly List<Rect> pathStrips = new();
            readonly List<Rect> pathClear = new();
            readonly Dictionary<GameObject, Rect> registered = new();
            /// <summary>Keep-out pad for the next pieces placed (reset to PropPad after thin props in the slack).</summary>
            public float Pad = PropPad;

            public Site(string name, int fx, int fz, Material ground, int seed)
            {
                Fx = fx; Fz = fz;
                Hx = fx * CellW * 0.5f; Hz = fz * CellD * 0.5f;
                Rng = new System.Random(seed);
                Root = new GameObject(name);
                Ground = new GameObject("Ground").transform;
                Ground.SetParent(Root.transform, false);
                var slab = Prim(PrimitiveType.Cube, "Slab", Ground, new Vector3(0f, -0.1f, 0f), new Vector3(Hx * 2f, 0.2f, Hz * 2f), Vector3.zero, ground);
                slab.isStatic = true;
                GroundCutout.MarkGround(slab);
                Paths = new GameObject("Paths").transform;
                Paths.SetParent(Ground, false);
                Dressing = new GameObject("Dressing").transform;
                Dressing.SetParent(Root.transform, false);
            }

            public Rect Interior => Rect.MinMaxRect(-Hx + Border, -Hz + Border, Hx - Border, Hz - Border);

            public IEnumerable<float> ColumnCentres() { for (int i = 0; i < Fx; i++) yield return -Hx + CellW * (i + 0.5f); }
            public IEnumerable<float> RowCentres() { for (int j = 0; j < Fz; j++) yield return -Hz + CellD * (j + 0.5f); }

            /// <summary>Clear zones at the midpoint of every outer cell edge (future gates / walk-throughs).</summary>
            public IEnumerable<Rect> Gates()
            {
                float g = GateWidth * 0.5f;
                foreach (float x in ColumnCentres())
                {
                    yield return Rect.MinMaxRect(x - g, Hz - GateDepth, x + g, Hz);
                    yield return Rect.MinMaxRect(x - g, -Hz, x + g, -Hz + GateDepth);
                }
                foreach (float z in RowCentres())
                {
                    yield return Rect.MinMaxRect(Hx - GateDepth, z - g, Hx, z + g);
                    yield return Rect.MinMaxRect(-Hx, z - g, -Hx + GateDepth, z + g);
                }
            }

            /// <summary>A path down every cell column and along every cell row: links all the edge midpoints.</summary>
            public void GridPaths(float colHalf, float rowHalf, Material m)
            {
                foreach (float x in ColumnCentres()) PathStrip(Rect.MinMaxRect(x - colHalf, -Hz, x + colHalf, Hz), m, 0.015f);
                foreach (float z in RowCentres()) PathStrip(Rect.MinMaxRect(-Hx, z - rowHalf, Hx, z + rowHalf), m, 0.02f);
            }

            public void PathStrip(Rect r, Material m, float top)
            {
                var go = Prim(PrimitiveType.Cube, "Path", Paths, new Vector3(r.center.x, top - 0.05f, r.center.y), new Vector3(r.width, 0.1f, r.height), Vector3.zero, m);
                Object.DestroyImmediate(go.GetComponent<Collider>());
                GroundCutout.MarkGround(go);
                pathStrips.Add(r);
                pathClear.Add(Rect.MinMaxRect(r.xMin - 0.3f, r.yMin - 0.3f, r.xMax + 0.3f, r.yMax + 0.3f));
            }

            public void Plaza(Rect r, Material m)
            {
                r = Shifted(r);
                var go = Prim(PrimitiveType.Cube, "Plaza", Paths, new Vector3(r.center.x, -0.02f, r.center.y), new Vector3(r.width, 0.1f, r.height), Vector3.zero, m);
                Object.DestroyImmediate(go.GetComponent<Collider>());
                GroundCutout.MarkGround(go);
                pathClear.Add(Rect.MinMaxRect(r.xMin - 0.3f, r.yMin - 0.3f, r.xMax + 0.3f, r.yMax + 0.3f));
            }

            public void Reserve(Rect r) => keepOut.Add(Shifted(r));

            /// <summary>Where the dressing is being built (DressIn): added to positions that don't go under Dressing.</summary>
            public Vector2 Off { get; private set; }

            /// <summary>
            /// Build the following dressing in the cell centred at (<paramref name="x"/>, <paramref name="z"/>): it moves
            /// Dressing there, so a one-cell layout (paths crossing at 0,0) lands on that cell's own crossing.
            /// </summary>
            public void DressIn(float x, float z)
            {
                Off = new Vector2(x, z);
                Dressing.localPosition = new Vector3(x, 0f, z);
            }

            Rect Shifted(Rect r) => new(r.x + Off.x, r.y + Off.y, r.width, r.height);

            /// <summary>Nest a forge prefab under Dressing with a collider, and keep spawn areas clear of it.</summary>
            public GameObject Put(string forge, float x, float z, float yaw = 0f, float scale = 1f, Col col = Col.Box, float trunk = 0.15f)
            {
                var go = YardDressing.Nest(forge, Dressing, new Vector3(x, 0f, z), yaw, Vector3.one * scale, forge);
                AddCollider(go, col, trunk);
                Register(go);
                return go;
            }

            /// <summary>Re-fit the collider and keep-out after moving / rotating / scaling a placed piece.</summary>
            public void Refresh(GameObject go, Col col = Col.Box)
            {
                foreach (var c in go.GetComponents<Collider>()) Object.DestroyImmediate(c);
                AddCollider(go, col, 0.15f);
                Register(go);
            }

            static void AddCollider(GameObject go, Col col, float trunk)
            {
                if (col == Col.Box) YardDressing.AddBox(go);
                else if (col == Col.Trunk) YardDressing.AddTrunk(go, trunk);
            }

            public void Register(GameObject go, float pad = -1f)
            {
                if (pad < 0f) pad = Pad;
                var b = WorldBounds(go);
                registered[go] = Rect.MinMaxRect(b.min.x - pad, b.min.z - pad, b.max.x + pad, b.max.z + pad);
            }

            /// <summary>Slide a piece back inside the border strip if its bounds poke out.</summary>
            public void KeepInside(GameObject go)
            {
                var b = WorldBounds(go);
                var i = Interior;
                float dx = 0f, dz = 0f;
                if (b.min.x < i.xMin) dx = i.xMin - b.min.x + 0.05f; else if (b.max.x > i.xMax) dx = i.xMax - b.max.x - 0.05f;
                if (b.min.z < i.yMin) dz = i.yMin - b.min.z + 0.05f; else if (b.max.z > i.yMax) dz = i.yMax - b.max.z - 0.05f;
                go.transform.localPosition += new Vector3(dx, 0f, dz);
            }

            public void SitOnGround(GameObject go)
            {
                var b = WorldBounds(go);
                go.transform.localPosition += Vector3.up * -b.min.y;
            }

            public GameObject Block(string name, Vector3 pos, Vector3 size, Material m, Vector3 euler = default, bool collide = true,
                PrimitiveType shape = PrimitiveType.Cube, Transform parent = null)
            {
                var go = Prim(shape, name, parent != null ? parent : Dressing, pos, size, euler, m);
                if (!collide) Object.DestroyImmediate(go.GetComponent<Collider>());
                Register(go, collide ? Pad : Mathf.Min(Pad, 0.2f));
                return go;
            }

            // ── Composite props

            /// <summary>Lantern post (arm along its local Z); placed at a path edge with a small pad.</summary>
            public GameObject LanternPost(float x, float z, float yaw)
            {
                float keep = Pad;
                Pad = 0.15f;
                var go = Put("PF_Post_Lantern", x, z, yaw, 1f, Col.Trunk, 0.12f);
                Pad = keep;
                // Critic pass 19: the yard's lifted post palette (Atmosphere.LanternPosts), so district posts aren't black sticks.
                var lifted = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Art/Atmosphere/M_Toon_Palette_Post.mat");
                if (lifted != null)
                    foreach (var r in go.GetComponentsInChildren<Renderer>())
                    {
                        var mats = r.sharedMaterials;
                        for (int i = 0; i < mats.Length; i++) if (mats[i] == mPalette || (mats[i] != null && mats[i].name.StartsWith("M_Toon_Palette"))) mats[i] = lifted;
                        r.sharedMaterials = mats;
                    }
                return go;
            }

            public void Mound(float x, float z, Vector3 scale, float yaw)
            {
                var src = AssetDatabase.LoadAssetAtPath<GameObject>(MoundModel);
                var go = (GameObject)PrefabUtility.InstantiatePrefab(src, Dressing);
                go.name = "DirtPile";
                go.transform.localPosition = new Vector3(x, 0f, z);
                go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
                go.transform.localScale = scale;
                foreach (var r in go.GetComponentsInChildren<Renderer>()) r.sharedMaterial = mPalette;
                YardDressing.AddBox(go);
                Register(go);
            }

            public void Puddle(float x, float z, float w, float d, float yaw)
            {
                // Critic re-check 3: an even ellipse with a pale rim read as a manhole. Three overlapping squashed discs
                // (an irregular edge), no rim, and one thin moonlit glint on the moon's side.
                var water = Atmosphere.StoneMaterial("M_Toon_PuddleWater", "#2A3450");
                water.SetFloat("_OutlineWidth", 0f);
                var rot = Quaternion.Euler(0f, yaw, 0f);
                var lobes = new[] { (0f, 0f, 1f), (0.32f, 0.18f, 0.7f), (-0.3f, -0.15f, 0.65f) };
                foreach (var (lx, lz, k) in lobes)
                {
                    float sx = w * k * (0.85f + 0.15f * (float)Rng.NextDouble()), sz = d * k * (0.6f + 0.4f * (float)Rng.NextDouble());
                    var off = rot * new Vector3(lx * w, 0f, lz * d);
                    var lobe = Prim(PrimitiveType.Cylinder, "Puddle", Paths, new Vector3(x + Off.x + off.x, 0.012f, z + Off.y + off.z), new Vector3(sx, 0.01f, sz),
                        new Vector3(0f, yaw + (float)Rng.NextDouble() * 40f - 20f, 0f), water);
                    Object.DestroyImmediate(lobe.GetComponent<Collider>());
                }
                var glintAt = rot * new Vector3(-0.2f * w, 0f, 0.15f * d);
                var glint = Prim(PrimitiveType.Cube, "PuddleGlint", Paths, new Vector3(x + Off.x + glintAt.x, 0.02f, z + Off.y + glintAt.z), new Vector3(0.5f, 0.005f, 0.08f),
                    new Vector3(0f, yaw - 25f, 0f), Atmosphere.StoneMaterial("M_Toon_PuddleGlint", "#4C5A82"));
                Object.DestroyImmediate(glint.GetComponent<Collider>());
                Reserve(Rect.MinMaxRect(x - w * 0.6f, z - d * 0.6f, x + w * 0.6f, z + d * 0.6f));
            }

            /// <summary>A clay pot (the potters' field): a squat cylinder with a round belly, sometimes tipped over.</summary>
            public void Pot(float x, float z, float size, bool tipped)
            {
                var pot = new GameObject("ClayPot");
                pot.transform.SetParent(Dressing, false);
                Prim(PrimitiveType.Cylinder, "Foot", pot.transform, new Vector3(0f, size * 0.15f, 0f), new Vector3(0.75f, 0.15f, 0.75f) * size, Vector3.zero, mTerracotta);
                Prim(PrimitiveType.Cylinder, "Belly", pot.transform, new Vector3(0f, size * 0.55f, 0f), new Vector3(1f, 0.28f, 1f) * size, Vector3.zero, mTerracotta);
                Prim(PrimitiveType.Cylinder, "Neck", pot.transform, new Vector3(0f, size * 0.95f, 0f), new Vector3(0.55f, 0.15f, 0.55f) * size, Vector3.zero, mTerracotta);
                Prim(PrimitiveType.Cylinder, "Lip", pot.transform, new Vector3(0f, size * 1.12f, 0f), new Vector3(0.7f, 0.04f, 0.7f) * size, Vector3.zero, mTerracotta);
                foreach (var c in pot.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
                pot.transform.localPosition = new Vector3(x, 0f, z);
                if (tipped) { pot.transform.localRotation = Quaternion.Euler(0f, 40f, 80f); SitOnGround(pot); }
                KeepInside(pot);
                YardDressing.AddBox(pot);
                Register(pot);
            }

            /// <summary>A heap of tilted blocks: rubble, mossy stones, ore-less rock.</summary>
            public void Rocks(float x, float z, float size, int count, Material m, float height)
            {
                var heap = new GameObject("Rocks");
                heap.transform.SetParent(Dressing, false);
                heap.transform.localPosition = new Vector3(x, 0f, z);
                for (int i = 0; i < count; i++)
                {
                    float a = (float)Rng.NextDouble() * Mathf.PI * 2f, r = i == 0 ? 0f : size * Range(Rng, 0.4f, 0.9f);
                    float s = size * (i == 0 ? 1f : Range(Rng, 0.45f, 0.8f));
                    var p = new Vector3(Mathf.Cos(a) * r, s * height * 0.35f, Mathf.Sin(a) * r);
                    Prim(PrimitiveType.Cube, "Rock", heap.transform, p, new Vector3(s, s * height, s * Range(Rng, 0.7f, 1f)),
                        new Vector3(Range(Rng, -20f, 20f), Range(Rng, 0f, 90f), Range(Rng, -20f, 20f)), m);
                }
                KeepInside(heap);
                Register(heap);
            }

            /// <summary>A big rock face: a cluster of large tilted blocks, dark at the base, lighter on top.</summary>
            public void Outcrop(float x, float z, float w, float d, float h)
            {
                var heap = new GameObject("Outcrop");
                heap.transform.SetParent(Dressing, false);
                heap.transform.localPosition = new Vector3(x, 0f, z);
                // Two tall slabs, three mid blocks, then faceted caps and chips turned off-axis so it reads as rock.
                for (int i = 0; i < 8; i++)
                {
                    bool cap = i >= 5;
                    float px = Range(Rng, -0.25f, 0.25f) * w, pz = Range(Rng, -0.32f, 0.32f) * d;
                    float sx = w * (cap ? Range(Rng, 0.3f, 0.45f) : Range(Rng, 0.45f, 0.65f));
                    float sz = d * (cap ? Range(Rng, 0.2f, 0.3f) : Range(Rng, 0.35f, 0.6f));
                    float sy = cap ? sx : h * (i < 2 ? Range(Rng, 0.85f, 1f) : Range(Rng, 0.4f, 0.7f));
                    float py = cap ? h * Range(Rng, 0.35f, 0.75f) : sy * 0.42f;
                    var e = cap ? new Vector3(Range(Rng, 25f, 45f), Range(Rng, 20f, 70f), Range(Rng, 20f, 40f))
                                : new Vector3(Range(Rng, -9f, 9f), Range(Rng, -18f, 18f), Range(Rng, -9f, 9f));
                    Prim(PrimitiveType.Cube, "Rock", heap.transform, new Vector3(px, py, pz), new Vector3(sx, sy, sz), e,
                        cap ? mRock : (i % 2 == 0 ? mRock : mRockDark));
                }
                // Scree at the foot.
                for (int i = 0; i < 3; i++)
                {
                    float s = Range(Rng, 0.25f, 0.45f);
                    Prim(PrimitiveType.Cube, "Scree", heap.transform, new Vector3(Range(Rng, -0.5f, 0.5f) * w, s * 0.3f, Range(Rng, -0.55f, 0.55f) * d),
                        Vector3.one * s, new Vector3(Range(Rng, 0f, 40f), Range(Rng, 0f, 90f), Range(Rng, 0f, 40f)), mRockDark);
                }
                KeepInside(heap);
                Register(heap);
            }

            public void DarkTree(float x, float z, float keep = 0.9f)
            {
                // Playtest 3: dressing trees wear a model no choppable node uses (the sprawling bare KayKit tree, in
                // its own colours, orange-gold tips), so they can't be mistaken for work. Scale and yaw come from a
                // hash of the position, not the site's Rng. Note: the old DarkTree drew 2-3 Rng values, so dropping them
                // shifted every later Rng draw in the forest sites (rocks, stumps, scree, toadstool sizes re-rolled once,
                // night-6 pass). Node and grave spawns (runtime NightRng, fixed plots) and nodeCount are unaffected.
                uint h = (uint)(Mathf.RoundToInt(x * 100f) * 73856093) ^ (uint)(Mathf.RoundToInt(z * 100f) * 19349663);
                h ^= h >> 13; h *= 0x5bd1e995u; h ^= h >> 15;
                float scale = 1.1f + (h & 0xFF) / 255f * 0.5f;
                float yaw = ((h >> 8) & 0xFF) / 255f * 360f;
                var go = YardDressing.Nest("PF_Dressing_ForestTree", Dressing, new Vector3(x, 0f, z), yaw, Vector3.one * scale, "OldTree");
                YardDressing.AddTrunk(go, 0.3f);
                // Keep spawns off the trunk only (the crown is up in the air).
                registered[go] = Rect.MinMaxRect(x - keep, z - keep, x + keep, z + keep);
            }

            public void Log(float x, float z, float length, float yaw)
            {
                Block("FallenLog", new Vector3(x, 0.26f, z), new Vector3(0.55f, length * 0.5f, 0.55f), mWoodDark, new Vector3(0f, yaw, 90f),
                    true, PrimitiveType.Cylinder);
            }

            public void Stump(float x, float z, float dia, float h)
            {
                Block("Stump", new Vector3(x, h * 0.5f, z), new Vector3(dia, h * 0.5f, dia), mWoodDark, default, true, PrimitiveType.Cylinder);
                Block("StumpTop", new Vector3(x, h + 0.005f, z), new Vector3(dia * 0.8f, 0.01f, dia * 0.8f), mWood, default, false, PrimitiveType.Cylinder);
            }

            public void Bush(float x, float z, float size)
            {
                float yaw = Range(Rng, 0f, 90f);
                Block("Bush", new Vector3(x, size * 0.3f, z), new Vector3(size * 0.8f, size * 0.6f, size * 0.8f), mMoss, new Vector3(0f, yaw, 0f));
                Block("BushTop", new Vector3(x, size * 0.55f, z), new Vector3(size * 0.55f, size * 0.55f, size * 0.55f), mMoss, new Vector3(35f, yaw + 45f, 20f), false);
            }

            public void Hedge(Vector3 pos, Vector3 size)
            {
                Block("Hedge", pos + Vector3.up * size.y * 0.5f, size, mMoss);
            }

            public void Toadstool(float x, float z, float size)
            {
                var t = new GameObject("Toadstool");
                t.transform.SetParent(Dressing, false);
                t.transform.localPosition = new Vector3(x, 0f, z);
                Prim(PrimitiveType.Cylinder, "Stem", t.transform, new Vector3(0f, 0.15f * size, 0f), new Vector3(0.12f, 0.15f, 0.12f) * size, Vector3.zero, mBone);
                Prim(PrimitiveType.Cylinder, "Cap", t.transform, new Vector3(0f, 0.31f * size, 0f), new Vector3(0.44f, 0.04f, 0.44f) * size, Vector3.zero, mShroom);
                Prim(PrimitiveType.Cylinder, "CapTop", t.transform, new Vector3(0f, 0.37f * size, 0f), new Vector3(0.28f, 0.035f, 0.28f) * size, Vector3.zero, mShroom);
                foreach (var c in t.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
            }

            public void HollowStump(float x, float z)
            {
                var root = new GameObject("HollowStump");
                root.transform.SetParent(Dressing, false);
                root.transform.localPosition = new Vector3(x, 0f, z);
                const float r = 1.25f, h = 1.7f;
                Prim(PrimitiveType.Cylinder, "Trunk", root.transform, new Vector3(0f, h * 0.5f, 0f), new Vector3(r * 2f, h * 0.5f, r * 2f), Vector3.zero, mWoodDark);
                Prim(PrimitiveType.Cylinder, "Rim", root.transform, new Vector3(0f, h + 0.01f, 0f), new Vector3(r * 1.6f, 0.02f, r * 1.6f), Vector3.zero, mVoid);
                // Jagged broken top: splinters of uneven height leaning outward, pointed (turned 45° on their face).
                for (int i = 0; i < 8; i++)
                {
                    float a = i * Mathf.PI / 4f + Range(Rng, -0.2f, 0.2f);
                    float sh = Range(Rng, 0.35f, 1.1f);
                    var sp = Prim(PrimitiveType.Cube, "Splinter", root.transform, new Vector3(Mathf.Cos(a) * r * 0.88f, h + sh * 0.25f, Mathf.Sin(a) * r * 0.88f),
                        new Vector3(0.32f, sh, 0.22f), Vector3.zero, mWoodDark);
                    sp.transform.localRotation = Quaternion.LookRotation(new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a))) * Quaternion.Euler(Range(Rng, 8f, 22f), 0f, 45f * (i % 2 == 0 ? 1f : 0.6f));
                }
                // Roots.
                for (int i = 0; i < 5; i++)
                {
                    float a = i * Mathf.PI * 2f / 5f + 0.9f;
                    Prim(PrimitiveType.Cube, "Root", root.transform, new Vector3(Mathf.Cos(a) * (r + 0.3f), 0.14f, Mathf.Sin(a) * (r + 0.3f)),
                        new Vector3(0.9f, 0.28f, 0.32f), new Vector3(0f, -a * Mathf.Rad2Deg, 16f), mWoodDark);
                }
                // The door-shaped hole facing the lane, and someone's eyes.
                Prim(PrimitiveType.Cube, "Hollow", root.transform, new Vector3(0f, 0.55f, -r + 0.02f), new Vector3(0.85f, 1.1f, 0.2f), Vector3.zero, mVoid);
                Prim(PrimitiveType.Cylinder, "HollowArch", root.transform, new Vector3(0f, 1.1f, -r + 0.02f), new Vector3(0.85f, 0.1f, 0.85f), new Vector3(90f, 0f, 0f), mVoid);
                Prim(PrimitiveType.Cube, "EyeL", root.transform, new Vector3(-0.15f, 0.9f, -r - 0.09f), new Vector3(0.12f, 0.07f, 0.02f), new Vector3(0f, 0f, -12f), mEyes);
                Prim(PrimitiveType.Cube, "EyeR", root.transform, new Vector3(0.15f, 0.9f, -r - 0.09f), new Vector3(0.12f, 0.07f, 0.02f), new Vector3(0f, 0f, 12f), mEyes);
                foreach (var c in root.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
                var cap = root.AddComponent<CapsuleCollider>();
                cap.radius = r + 0.1f;
                cap.height = h + 0.6f;
                cap.center = new Vector3(0f, (h + 0.6f) * 0.5f, 0f);
                KeepInside(root);
                Register(root);
            }

            /// <summary>KayKit arch over a path (scaled 1.4) with a collider on each pillar only.</summary>
            public void Arch(float x, float z, float yaw)
            {
                var go = YardDressing.Nest("PF_Arch_Gate", Dressing, new Vector3(x, 0f, z), yaw, Vector3.one * 1.25f, "Arch");
                foreach (float side in new[] { -1f, 1f })
                {
                    var box = go.AddComponent<BoxCollider>();
                    box.center = new Vector3(side * 1.0f, 1.2f, 0f);
                    box.size = new Vector3(0.3f, 2.4f, 0.4f);
                }
                Register(go, 0.05f);
            }

            /// <summary>Ankle-high kerb round a family bed (no collider), open on one side (0 = west, 1 = east) toward the path.</summary>
            public void Kerb(Rect r, int openSide)
            {
                const float t = 0.25f, h = 0.16f;
                void K(float x0, float z0, float x1, float z1)
                {
                    var go = Prim(PrimitiveType.Cube, "Kerb", Paths, new Vector3((x0 + x1) * 0.5f, h * 0.5f, (z0 + z1) * 0.5f),
                        new Vector3(Mathf.Max(t, x1 - x0), h, Mathf.Max(t, z1 - z0)), Vector3.zero, mStoneLight);
                    Object.DestroyImmediate(go.GetComponent<Collider>());
                    keepOut.Add(Rect.MinMaxRect(Mathf.Min(x0, x1) - 0.3f, Mathf.Min(z0, z1) - 0.3f, Mathf.Max(x0, x1) + 0.3f, Mathf.Max(z0, z1) + 0.3f));
                }
                K(r.xMin, r.yMax, r.xMax, r.yMax);
                K(r.xMin, r.yMin, r.xMax, r.yMin);
                float gap = 1.6f, mid = r.center.y;
                float openX = openSide == 0 ? r.xMin : r.xMax, closedX = openSide == 0 ? r.xMax : r.xMin;
                K(closedX, r.yMin, closedX, r.yMax);
                K(openX, r.yMin, openX, mid - gap * 0.5f);
                K(openX, mid + gap * 0.5f, openX, r.yMax);
            }

            public void Obelisk(float x, float z)
            {
                Block("ObeliskBase", new Vector3(x, 0.25f, z), new Vector3(1.2f, 0.5f, 1.2f), mStone);
                Block("Obelisk", new Vector3(x, 1.85f, z), new Vector3(0.6f, 2.7f, 0.6f), mStoneLight);
                Block("ObeliskTip", new Vector3(x, 3.3f, z), new Vector3(0.42f, 0.42f, 0.42f), mStoneLight, new Vector3(45f, 0f, 45f), false);
            }

            /// <summary>Low ossuary wall in a quarter's outer column (sx, sz = ±1) with skulls along the top, plus a short return on the edge.</summary>
            public void SkullWall(float sx, float sz)
            {
                float x = sx * 12.85f, z = sz * 5.4f;
                Block("OssuaryWall", new Vector3(x, 0.5f, z), new Vector3(0.6f, 1.0f, 4.6f), mStone);
                Block("OssuaryCoping", new Vector3(x, 1.04f, z), new Vector3(0.75f, 0.08f, 4.8f), mStoneLight, collide: false);
                float keep = Pad;
                Pad = 0.2f;
                Block("OssuaryWall", new Vector3(sx * 12.55f, 0.4f, sz * 8.0f), new Vector3(1.2f, 0.8f, 0.5f), mStone);
                Pad = 0f;
                for (int i = 0; i < 5; i++)
                {
                    float zi = z - 1.8f + i * 0.9f;
                    if (i == 2) { Put("PF_Dungeon_Candle_Lit", x, zi, 0f, 1f, Col.None).transform.localPosition += Vector3.up * 1.08f; continue; }
                    var sk = Put("PF_Loot_Skull", x, zi, sx > 0 ? -90f : 90f, 1.25f, Col.None);
                    sk.transform.localPosition += Vector3.up * 1.08f;
                    CryptFacade.StoneTint(sk); // critic pass 19: carved stone, so bone white still means loot
                }
                Pad = keep;
            }

            /// <summary>The chapel's stone cross, fallen and broken: shaft, crossbar and the stump on its base.</summary>
            public void FallenCross(float x, float z)
            {
                Block("CrossBase", new Vector3(x, 0.3f, z + 1.6f), new Vector3(1.0f, 0.6f, 0.8f), mStone);
                Block("CrossStump", new Vector3(x, 0.85f, z + 1.6f), new Vector3(0.4f, 0.5f, 0.35f), mStoneLight, new Vector3(0f, 0f, 6f));
                Block("CrossShaft", new Vector3(x + 0.1f, 0.2f, z - 0.2f), new Vector3(0.4f, 0.35f, 2.2f), mStoneLight, new Vector3(0f, 8f, 0f));
                Block("CrossArm", new Vector3(x + 0.05f, 0.2f, z - 0.6f), new Vector3(1.4f, 0.35f, 0.4f), mStoneLight, new Vector3(0f, 8f, 0f));
                Block("CrossChip", new Vector3(x - 0.5f, 0.12f, z + 0.9f), new Vector3(0.3f, 0.24f, 0.3f), mStoneLight, new Vector3(20f, 35f, 10f));
            }

            /// <summary>Posts at each end of a N-S row, a rope between, lanterns hanging off it.</summary>
            public void LanternLine(float x, float z0, float z1)
            {
                const float top = 2.6f;
                Block("LinePost", new Vector3(x, top * 0.5f, z0), new Vector3(0.18f, top, 0.18f), mWood);
                Block("LinePost", new Vector3(x, top * 0.5f, z1), new Vector3(0.18f, top, 0.18f), mWood);
                Block("Rope", new Vector3(x, top - 0.12f, (z0 + z1) * 0.5f), new Vector3(0.04f, 0.04f, z1 - z0), mWoodDark, collide: false);
                int n = 3;
                for (int i = 0; i < n; i++)
                {
                    float z = Mathf.Lerp(z0, z1, (i + 1f) / (n + 1f));
                    float sag = 0.12f + 0.1f * Mathf.Sin((i + 1f) / (n + 1f) * Mathf.PI);
                    Block("Chain", new Vector3(x, top - 0.12f - sag * 0.5f - 0.1f, z), new Vector3(0.02f, sag + 0.2f, 0.02f), mWoodDark, collide: false);
                    // KayKit lantern at 1.5x (0.6 m) with a warm emissive bulb so the strings read from afar (no Light).
                    float ly = top - 0.12f - sag - 0.2f - 0.6f;
                    var l = YardDressing.Nest("PF_Lantern", Dressing, new Vector3(x, ly, z), Range(Rng, 0f, 90f), Vector3.one * 1.5f, "HangingLantern");
                    // Critic pass 19: a 0.07 m bulb read as a pin-prick; 0.16 m fills the lantern's glass.
                    var bulb = Prim(PrimitiveType.Cube, "Glow", l.transform, new Vector3(0f, 0.17f, 0f), Vector3.one * 0.16f, new Vector3(45f, 45f, 0f), mLanternGlow);
                    Object.DestroyImmediate(bulb.GetComponent<Collider>());
                    Register(l, 0.2f);
                }
                Reserve(Rect.MinMaxRect(x - 0.6f, z0 - 0.4f, x + 0.6f, z1 + 0.4f));
            }

            public void MineEntrance(float x, float z)
            {
                // The hill around the adit.
                Outcrop(x - 2.2f, z + 2.4f, 2.4f, 3.6f, 3.6f);
                Outcrop(x + 2.9f, z + 2.3f, 3.0f, 3.4f, 3.2f);
                Outcrop(x + 0.2f, z + 3.4f, 3.4f, 2.0f, 4.2f);
                Block("Adit", new Vector3(x, 1.2f, z + 0.55f), new Vector3(2.0f, 2.4f, 0.9f), mVoid);
                TimberFrame(x, z + 0.05f, 2.4f, 2.6f);
            }

            public void TimberFrame(float x, float z, float width, float height)
            {
                Block("Prop", new Vector3(x - width * 0.5f, height * 0.5f, z), new Vector3(0.28f, height, 0.28f), mWood);
                Block("Prop", new Vector3(x + width * 0.5f, height * 0.5f, z), new Vector3(0.28f, height, 0.28f), mWood);
                Block("Lintel", new Vector3(x, height + 0.15f, z), new Vector3(width + 0.5f, 0.3f, 0.32f), mWood);
            }

            /// <summary>N-S mine rails at x from z0 to z1 (no colliders: you walk over them).</summary>
            public void Rails(float x, float z0, float z1)
            {
                foreach (float side in new[] { -0.45f, 0.45f })
                {
                    var r = Prim(PrimitiveType.Cube, "Rail", Paths, new Vector3(x + side, 0.08f, (z0 + z1) * 0.5f), new Vector3(0.07f, 0.07f, z1 - z0), Vector3.zero, mMetal);
                    Object.DestroyImmediate(r.GetComponent<Collider>());
                }
                for (float z = z0 + 0.3f; z < z1; z += 0.8f)
                {
                    var t = Prim(PrimitiveType.Cube, "Sleeper", Paths, new Vector3(x, 0.03f, z), new Vector3(1.3f, 0.06f, 0.24f), Vector3.zero, mWood);
                    Object.DestroyImmediate(t.GetComponent<Collider>());
                }
                Reserve(Rect.MinMaxRect(x - 0.9f, z0, x + 0.9f, z1));
            }

            /// <summary>A greybox mine cart: plank box on four wheels, loaded with glinting ore, or tipped and spilled.</summary>
            public void Cart(float x, float z, float yaw, bool tipped)
            {
                var cart = new GameObject("MineCart");
                cart.transform.SetParent(Dressing, false);
                var t = cart.transform;
                Prim(PrimitiveType.Cube, "Bed", t, new Vector3(0f, 0.32f, 0f), new Vector3(0.95f, 0.1f, 1.4f), Vector3.zero, mWood);
                foreach (float s in new[] { -1f, 1f })
                {
                    Prim(PrimitiveType.Cube, "Side", t, new Vector3(s * 0.45f, 0.62f, 0f), new Vector3(0.08f, 0.55f, 1.4f), Vector3.zero, mWood);
                    Prim(PrimitiveType.Cube, "End", t, new Vector3(0f, 0.62f, s * 0.68f), new Vector3(0.95f, 0.55f, 0.08f), Vector3.zero, mWood);
                    Prim(PrimitiveType.Cube, "Band", t, new Vector3(0f, 0.86f, s * 0.71f), new Vector3(1.0f, 0.07f, 0.03f), Vector3.zero, mMetal);
                    foreach (float w in new[] { -0.45f, 0.45f })
                        Prim(PrimitiveType.Cylinder, "Wheel", t, new Vector3(s * 0.45f, 0.18f, w), new Vector3(0.34f, 0.04f, 0.34f), new Vector3(0f, 0f, 90f), mMetal);
                }
                if (!tipped)
                {
                    Prim(PrimitiveType.Cube, "Load", t, new Vector3(0f, 0.85f, 0f), new Vector3(0.75f, 0.3f, 1.1f), new Vector3(0f, 0f, 4f), mOreRock);
                    Prim(PrimitiveType.Cube, "Glint", t, new Vector3(0.15f, 1.02f, 0.2f), new Vector3(0.1f, 0.22f, 0.1f), new Vector3(30f, 20f, 40f), mGlintIron);
                    Prim(PrimitiveType.Cube, "Glint", t, new Vector3(-0.2f, 1.0f, -0.3f), new Vector3(0.1f, 0.2f, 0.1f), new Vector3(-30f, 50f, -35f), mGlintIron);
                }
                foreach (var c in cart.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
                t.localPosition = new Vector3(x, 0f, z);
                t.localRotation = tipped ? Quaternion.Euler(0f, yaw, 95f) : Quaternion.Euler(0f, yaw, 0f);
                if (tipped) SitOnGround(cart);
                KeepInside(cart);
                YardDressing.AddBox(cart);
                Register(cart);
            }

            /// <summary>Spawn areas: interior minus gates, paths and every registered / reserved rect.</summary>
            public List<Rect> FreeAreas(bool graves)
            {
                var areas = new List<Rect> { Interior };
                foreach (var g in Gates()) areas = Subtract(areas, g);
                foreach (var p in pathClear) areas = Subtract(areas, p);
                foreach (var k in keepOut) areas = Subtract(areas, k);
                foreach (var k in registered.Values) areas = Subtract(areas, k);
                return areas.Where(r => graves ? r.width >= PlotX - 0.001f && r.height >= PlotZ - 0.001f
                                               : r.width >= 3f - 0.001f && r.height >= 3f - 0.001f)
                    .Select(r => Rect.MinMaxRect(Round(r.xMin), Round(r.yMin), Round(r.xMax), Round(r.yMax)))
                    .OrderBy(r => r.y).ThenBy(r => r.x).ToList();
            }

            static float Round(float v) => Mathf.Round(v * 100f) / 100f;

            /// <summary>Warn about any dressing collider in the border strip, a gate clearing or on a path.</summary>
            public void Validate()
            {
                var interior = Interior;
                var gates = Gates().ToList();
                foreach (var c in Dressing.GetComponentsInChildren<Collider>())
                {
                    var b = c.bounds;
                    var r = Rect.MinMaxRect(b.min.x, b.min.z, b.max.x, b.max.z);
                    string who = c.gameObject.name;
                    if (r.xMin < interior.xMin - 0.01f || r.xMax > interior.xMax + 0.01f || r.yMin < interior.yMin - 0.01f || r.yMax > interior.yMax + 0.01f)
                        Warnings.Add($"{who} at ({r.center.x:F1},{r.center.y:F1}) pokes into the {Border} m border ({r.xMin:F1}..{r.xMax:F1}, {r.yMin:F1}..{r.yMax:F1})");
                    if (gates.Any(g => g.Overlaps(r)))
                        Warnings.Add($"{who} at ({r.center.x:F1},{r.center.y:F1}) is in a gate clearing");
                    bool pathOk = who == "Arch" || who == "Plinth";
                    if (!pathOk && pathStrips.Any(p => p.Overlaps(r)))
                        Warnings.Add($"{who} at ({r.center.x:F1},{r.center.y:F1}) is on a path");
                }
            }
        }

        /// <summary>Rect minus a hole: up to four pieces, splitting whichever way keeps more 3 m plots.</summary>
        static List<Rect> Subtract(List<Rect> src, Rect hole)
        {
            var result = new List<Rect>();
            foreach (var r in src)
            {
                if (!r.Overlaps(hole)) { result.Add(r); continue; }
                var a = Split(r, hole, true);
                var b = Split(r, hole, false);
                int ca = a.Sum(Capacity), cb = b.Sum(Capacity);
                result.AddRange(ca > cb || (ca == cb && a.Count <= b.Count) ? a : b);
            }
            return result;
        }

        static List<Rect> Split(Rect r, Rect h, bool bandsFirst)
        {
            var o = new List<Rect>();
            float x0 = Mathf.Max(r.xMin, h.xMin), x1 = Mathf.Min(r.xMax, h.xMax);
            float z0 = Mathf.Max(r.yMin, h.yMin), z1 = Mathf.Min(r.yMax, h.yMax);
            void Add(float a, float b, float c, float d) { if (c - a > 0.05f && d - b > 0.05f) o.Add(Rect.MinMaxRect(a, b, c, d)); }
            if (bandsFirst)
            {
                Add(r.xMin, r.yMin, r.xMax, z0);
                Add(r.xMin, z1, r.xMax, r.yMax);
                Add(r.xMin, z0, x0, z1);
                Add(x1, z0, r.xMax, z1);
            }
            else
            {
                Add(r.xMin, r.yMin, x0, r.yMax);
                Add(x1, r.yMin, r.xMax, r.yMax);
                Add(x0, r.yMin, x1, z0);
                Add(x0, z1, x1, r.yMax);
            }
            return o;
        }

        // ───────────────────────────── Materials ─────────────────────────────

        static Material mGround, mMud, mForest, mMine, mPathDirt, mPathMud, mPathStone, mPathGravel, mPlaza, mStone, mStoneLight,
            mRock, mRockDark, mRockMoss, mOreRock, mRust, mGlintIron, mGlintGold, mWood, mWoodDark, mMetal, mVoid, mMoss, mTerracotta,
            mBronze, mShroom, mEyes, mPuddle, mBone, mTreeDark, mPalette, mLanternGlow;

        static void CreateMaterials()
        {
            mGround = AssetDatabase.LoadAssetAtPath<Material>(GroundMaterial);
            mPalette = AssetDatabase.LoadAssetAtPath<Material>(PaletteMaterial);
            mMud = Toon("M_District_Ground_Mud", new Color(0.27f, 0.32f, 0.19f));
            mForest = Toon("M_District_Ground_Forest", new Color(0.17f, 0.3f, 0.19f));
            mMine = Toon("M_District_Ground_Mine", new Color(0.36f, 0.33f, 0.33f));
            mPathDirt = Toon("M_District_Path_Dirt", new Color(0.42f, 0.31f, 0.22f));
            mPathMud = Toon("M_District_Path_Mud", new Color(0.3f, 0.22f, 0.16f));
            mPathStone = Toon("M_District_Path_Stone", new Color(0.46f, 0.45f, 0.5f));
            mPathGravel = Toon("M_District_Path_Gravel", new Color(0.5f, 0.46f, 0.41f));
            mPlaza = Toon("M_District_Plaza", new Color(0.54f, 0.52f, 0.56f));
            // Open graves cut real holes in every ground surface a grave can stand on.
            foreach (var g in new[] { mGround, mMud, mForest, mMine, mPathDirt, mPathMud, mPathStone, mPathGravel, mPlaza })
                GroundCutout.MarkGround(g);
            mStone = Toon("M_District_Stone", new Color(0.34f, 0.33f, 0.4f));
            mStoneLight = Toon("M_District_StoneLight", new Color(0.48f, 0.46f, 0.53f));
            mRock = Toon("M_District_Rock", new Color(0.42f, 0.4f, 0.44f));
            mRockDark = Toon("M_District_RockDark", new Color(0.28f, 0.27f, 0.31f));
            mRockMoss = Toon("M_District_RockMoss", new Color(0.3f, 0.38f, 0.28f));
            mOreRock = Toon("M_District_OreRock", new Color(0.4f, 0.34f, 0.33f));
            mRust = Toon("M_District_Rust", new Color(0.6f, 0.32f, 0.18f));
            mGlintIron = Toon("M_District_Glint_Iron", new Color(0.78f, 0.86f, 1f), new Color(0.35f, 0.5f, 0.75f));
            mGlintGold = Toon("M_District_Glint_Rich", new Color(1f, 0.82f, 0.4f), new Color(0.6f, 0.4f, 0.08f));
            mWood = Toon("M_District_Wood", new Color(0.45f, 0.33f, 0.23f));
            mWoodDark = Toon("M_District_WoodDark", new Color(0.29f, 0.22f, 0.17f));
            mMetal = Toon("M_District_Metal", new Color(0.36f, 0.38f, 0.44f));
            mVoid = Toon("M_District_Void", new Color(0.02f, 0.02f, 0.03f));
            mMoss = Toon("M_District_Hedge", new Color(0.16f, 0.27f, 0.17f));
            mTerracotta = Toon("M_District_Terracotta", new Color(0.62f, 0.34f, 0.24f));
            mBronze = Toon("M_District_Bronze", new Color(0.5f, 0.38f, 0.2f));
            mShroom = Toon("M_District_Toadstool", new Color(0.7f, 0.5f, 1f), new Color(0.35f, 0.18f, 0.6f));
            mEyes = Toon("M_District_Eyes", new Color(1f, 0.9f, 0.4f), new Color(1.6f, 1.3f, 0.3f));
            mPuddle = Toon("M_District_Puddle", new Color(0.12f, 0.14f, 0.22f));
            mBone = Toon("M_District_Bone", new Color(0.86f, 0.82f, 0.72f));
            mLanternGlow = Toon("M_District_LanternGlow", new Color(1f, 0.8f, 0.45f), new Color(2.2f, 1.4f, 0.5f));
            // Dressing trees (not choppable) are older and darker than the node trees: same palette model, tinted down.
            mTreeDark = PaletteTint("M_District_Tree_Old", new Color(0.52f, 0.5f, 0.62f));
        }

        static Material Toon(string name, Color c, Color? glow = null)
        {
            string path = $"{MatDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(Shader.Find("GraveyardShift/Toon"));
                AssetDatabase.CreateAsset(m, path);
            }
            m.SetTexture("_BaseMap", null);
            m.SetColor("_BaseColor", c);
            m.SetFloat("_OutlineWidth", 0f);
            if (glow.HasValue)
            {
                // Texture2D.whiteTexture doesn't serialize, so a tiny white texture lives inside the material asset.
                m.SetTexture("_EmissionMap", WhiteSubTexture(m));
                m.SetColor("_EmissionColor", glow.Value);
            }
            else
            {
                m.SetTexture("_EmissionMap", null);
                m.SetColor("_EmissionColor", Color.black);
            }
            EditorUtility.SetDirty(m);
            return m;
        }

        static Texture2D WhiteSubTexture(Material owner)
        {
            string path = AssetDatabase.GetAssetPath(owner);
            var existing = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Texture2D>().FirstOrDefault();
            if (existing != null) return existing;
            var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false) { name = "White", filterMode = FilterMode.Point };
            var px = new Color32[16];
            for (int i = 0; i < px.Length; i++) px[i] = new Color32(255, 255, 255, 255);
            tex.SetPixels32(px);
            tex.Apply();
            AssetDatabase.AddObjectToAsset(tex, owner);
            return tex;
        }

        static Material PaletteTint(string name, Color tint)
        {
            string path = $"{MatDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(mPalette);
                AssetDatabase.CreateAsset(m, path);
            }
            else m.CopyPropertiesFromMaterial(mPalette);
            m.SetColor("_BaseColor", tint);
            EditorUtility.SetDirty(m);
            return m;
        }

        // ───────────────────────────── Preview scene ─────────────────────────────

        const float PreviewGap = 10f, PreviewRowWidth = 140f;
        static readonly Color FogColor = new(0.07f, 0.07f, 0.13f);

        public static void BuildPreviewScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            // Night setup as GreyboxSetup.BuildGreyboxScene: trilight ambient, exp² fog, one moonlight.
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.16f, 0.17f, 0.3f);
            RenderSettings.ambientEquatorColor = new Color(0.1f, 0.1f, 0.18f);
            RenderSettings.ambientGroundColor = new Color(0.04f, 0.04f, 0.06f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.022f;
            RenderSettings.fogColor = FogColor;
            RenderSettings.skybox = null;
            var moon = new GameObject("Moonlight").AddComponent<Light>();
            moon.type = LightType.Directional;
            moon.color = new Color(0.85f, 0.88f, 1f);
            moon.intensity = 0.9f;
            moon.shadows = LightShadows.Soft;
            moon.transform.rotation = Quaternion.Euler(40f, -35f, 0f);

            var kit = new GameObject("DistrictKit").transform;
            var defs = AssetDatabase.FindAssets("t:DistrictDef", new[] { DistrictDataDir })
                .Select(g => AssetDatabase.LoadAssetAtPath<DistrictDef>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(d => d != null && d.prefab != null)
                .OrderBy(d => d.kind).ThenBy(d => d.ring).ThenBy(d => d.name).ToList();

            // Shelf-pack in rows, one kind after another.
            float x = 0f, z = 0f, rowDepth = 0f, maxX = 0f;
            DistrictKind? lastKind = null;
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            int seed = 1;
            foreach (var def in defs)
            {
                float w = def.footprint.x * CellW, d = def.footprint.y * CellD;
                if ((x > 0f && x + w > PreviewRowWidth) || (lastKind.HasValue && lastKind != def.kind && x > 0f))
                {
                    z -= rowDepth + PreviewGap + 4f;
                    x = 0f;
                    rowDepth = 0f;
                }
                lastKind = def.kind;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(def.prefab, kit);
                go.transform.position = new Vector3(x + w * 0.5f, 0f, z - d * 0.5f);
                x += w + PreviewGap;
                maxX = Mathf.Max(maxX, x);
                rowDepth = Mathf.Max(rowDepth, d);

                var label = new GameObject("Label_" + def.name).AddComponent<TextMesh>();
                label.transform.SetParent(go.transform, false);
                label.transform.localPosition = new Vector3(0f, 0.05f, -d * 0.5f - 2.2f);
                label.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                label.text = $"{def.displayName}  ·  {def.kind} r{def.ring}  ·  {(def.kind == DistrictKind.Graves ? def.plotCount + " plots" : def.nodeCount + " nodes")}";
                label.font = font;
                label.fontSize = 48;
                label.characterSize = 0.09f;
                label.anchor = TextAnchor.MiddleCenter;
                label.color = new Color(0.85f, 0.85f, 0.95f);
                label.GetComponent<MeshRenderer>().sharedMaterial = font.material;

                PreviewSpawns(go, def, seed++);
            }
            // A dark floor under the gaps so the layout doesn't float in the fog.
            var under = GameObject.CreatePrimitive(PrimitiveType.Cube);
            under.name = "Underlay";
            Object.DestroyImmediate(under.GetComponent<Collider>());
            under.transform.SetParent(kit, false);
            under.transform.position = new Vector3(maxX * 0.5f, -0.3f, (z - rowDepth) * 0.5f);
            under.transform.localScale = new Vector3(maxX + 40f, 0.1f, -(z - rowDepth) + 40f);
            var underMat = Toon("M_District_PreviewUnderlay", new Color(0.05f, 0.05f, 0.08f));
            under.GetComponent<Renderer>().sharedMaterial = underMat;

            EditorSceneManager.SaveScene(scene, PreviewScenePath);
            Debug.Log("[DistrictKit] Preview scene saved at " + PreviewScenePath);
        }

        /// <summary>
        /// Preview only (saved in the preview scene, never in the prefabs): fill the spawn areas like a night would,
        /// on the 3 m grid, skipping cells that touch dressing colliders, so the fit and the look can be judged.
        /// </summary>
        static void PreviewSpawns(GameObject districtGo, DistrictDef def, int seed)
        {
            var district = districtGo.GetComponent<District>();
            var rng = new System.Random(seed * 7919);
            var holder = new GameObject("PreviewSpawns (not in prefab)").transform;
            holder.SetParent(districtGo.transform, false);
            Physics.SyncTransforms();
            bool graves = def.kind == DistrictKind.Graves;
            int want = graves ? def.plotCount : def.nodeCount, placed = 0, blocked = 0;
            if (graves)
            {
                // The district's fixed plots, as a fully upgraded district opens them (DistrictPlots).
                var plots = DistrictPlots.Of(district.graveAreas);
                for (int i = 0; i < plots.Count && placed < want; i++)
                {
                    var t = Pick(rng, def.graveTypes.Select(g => (g.type, g.weight)).ToArray());
                    if (t == null || t.prefab == null) continue;
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(t.prefab, holder);
                    go.transform.localPosition = plots[i].Position;
                    go.transform.localRotation = Quaternion.Euler(0f, plots[i].Yaw, 0f);
                    placed++;
                }
                Debug.Log($"[DistrictKit] preview {def.name}: {placed}/{want} plots placed ({plots.Count} fit)");
                return;
            }
            var cells = new List<Vector2>();
            const float NodeCell = 3f;
            foreach (var r in district.nodeAreas)
            {
                int nx = Mathf.FloorToInt(r.width / NodeCell + 0.001f), nz = Mathf.FloorToInt(r.height / NodeCell + 0.001f);
                float ox = r.xMin + (r.width - nx * NodeCell) * 0.5f + NodeCell * 0.5f;
                float oz = r.yMin + (r.height - nz * NodeCell) * 0.5f + NodeCell * 0.5f;
                for (int i = 0; i < nx; i++)
                    for (int j = 0; j < nz; j++)
                        cells.Add(new Vector2(ox + i * NodeCell, oz + j * NodeCell));
            }
            // Deterministic shuffle.
            for (int i = cells.Count - 1; i > 0; i--) { int k = rng.Next(i + 1); (cells[i], cells[k]) = (cells[k], cells[i]); }
            foreach (var c in cells)
            {
                if (placed >= want) break;
                var world = districtGo.transform.TransformPoint(new Vector3(c.x, 0f, c.y));
                var half = new Vector3(1.2f, 1f, 1.2f);
                bool hit = Physics.OverlapBox(world + Vector3.up * 1.05f, half, Quaternion.identity)
                    .Any(col => col.transform.IsChildOf(district.dressing));
                if (hit) { blocked++; continue; }
                var n = Pick(rng, def.nodes.Select(g => (g.node, g.weight)).ToArray());
                var prefab = n != null ? n.prefab : null;
                float yaw = (float)rng.NextDouble() * 360f;
                world += new Vector3(Range(rng, -0.4f, 0.4f), 0f, Range(rng, -0.4f, 0.4f));
                if (prefab == null) continue;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, holder);
                go.transform.SetPositionAndRotation(world, Quaternion.Euler(0f, yaw, 0f));
                placed++;
            }
            Debug.Log($"[DistrictKit] preview {def.name}: {placed}/{want} nodes placed ({cells.Count} cells, {blocked} blocked by dressing)");
        }

        static T Pick<T>(System.Random rng, (T item, float weight)[] rows) where T : class
        {
            float total = rows.Sum(r => r.weight);
            if (total <= 0f) return null;
            float roll = (float)rng.NextDouble() * total;
            foreach (var r in rows) { roll -= r.weight; if (roll <= 0f) return r.item; }
            return rows[^1].item;
        }

        // ───────────────────────────── Review shots ─────────────────────────────

        static void Capture(string outDir)
        {
            var cam = new GameObject("ReviewCam").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = FogColor;
            cam.fieldOfView = 50f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 600f;
            float fog = RenderSettings.fogDensity;

            void Shot(string file, Vector3 pos, Vector3 lookAt)
            {
                cam.transform.position = pos;
                cam.transform.LookAt(lookAt);
                var rt = new RenderTexture(1280, 720, 24) { antiAliasing = 4 };
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
                tex.Apply();
                File.WriteAllBytes(Path.Combine(outDir, $"district_{file}.png"), tex.EncodeToPNG());
                cam.targetTexture = null;
                RenderTexture.active = null;
                Object.DestroyImmediate(rt);
                Object.DestroyImmediate(tex);
            }

            var districts = Object.FindObjectsByType<District>(FindObjectsSortMode.None).OrderBy(d => d.transform.position.z * -1000f + d.transform.position.x).ToList();
            if (districts.Count == 0) { Debug.LogError("[DistrictKit] no districts in the preview scene"); return; }
            var all = new Bounds(districts[0].transform.position, Vector3.zero);
            foreach (var d in districts) all.Encapsulate(d.transform.position);

            // Overview: thin the fog so the whole kit shows (the game's fog would hide anything past ~40 m).
            // Overview only: thin fog and a brighter ambient so the layout reads (the game's night is darker).
            RenderSettings.fogDensity = 0.002f;
            var sky = RenderSettings.ambientSkyColor;
            RenderSettings.ambientSkyColor = sky * 2.2f;
            Shot("overview", all.center + new Vector3(0f, 150f, -all.extents.z - 70f), all.center + new Vector3(0f, 0f, -4f));
            RenderSettings.ambientSkyColor = sky;
            // Each district: a 3/4 view from the south-west and an eye-level view along its lane.
            RenderSettings.fogDensity = 0.012f;
            foreach (var d in districts)
            {
                float w = d.def.footprint.x * CellW, dep = d.def.footprint.y * CellD;
                var c = d.transform.position;
                float big = Mathf.Max(w, dep);
                Shot(d.def.name.Replace("District_", "") + "_34", c + new Vector3(-w * 0.42f, 9f + big * 0.32f, -dep * 0.5f - 7f - big * 0.25f), c + new Vector3(0f, 0f, dep * 0.06f));
            }
            RenderSettings.fogDensity = 0.022f;
            foreach (var d in districts)
            {
                float dep = d.def.footprint.y * CellD;
                var c = d.transform.position;
                // Eye level from the south gate, looking up the N-S path (the game's own fog).
                float gx = c.x - d.def.footprint.x * CellW * 0.5f + CellW * 0.5f;
                Shot(d.def.name.Replace("District_", "") + "_eye", new Vector3(gx + 0.8f, 1.6f, c.z - dep * 0.5f + 0.8f), new Vector3(gx + 2.5f, 1.0f, c.z + dep * 0.15f));
            }
            RenderSettings.fogDensity = fog;
            Object.DestroyImmediate(cam.gameObject);
            Debug.Log($"[DistrictKit] Review shots written to {outDir}/district_*.png");
        }

        // ───────────────────────────── Helpers ─────────────────────────────

        static GameObject Prim(PrimitiveType type, string name, Transform parent, Vector3 localPos, Vector3 scale, Vector3 euler, Material m)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(euler);
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = m;
            return go;
        }

        static Bounds WorldBounds(GameObject go)
        {
            bool any = false;
            var b = new Bounds(go.transform.position, Vector3.zero);
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                if (r.GetComponent<TextMesh>() != null) continue;
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            return b;
        }

        static float Range(System.Random rng, float a, float b) => a + (float)rng.NextDouble() * (b - a);

        static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            var existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (existing != null) return existing;
            var asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        static GameObject SavePrefab(GameObject root, string path)
        {
            EnsureFolder(Path.GetDirectoryName(path)?.Replace('\\', '/'));
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            return prefab;
        }

        static void EnsureFolder(string path)
        {
            if (string.IsNullOrEmpty(path) || AssetDatabase.IsValidFolder(path)) return;
            var parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
