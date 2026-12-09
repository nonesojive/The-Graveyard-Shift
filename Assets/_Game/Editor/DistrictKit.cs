using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GraveyardShift.Core.Economy;
using GraveyardShift.Data;
using GraveyardShift.Gameplay;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace GraveyardShift.EditorTools
{
    /// <summary>
    /// The district kit's surviving half (piece 4 map, 2026-12-06): the resource-node defs and prefabs the forests and
    /// mines spawn (dead trees, iron veins) and the iron ore loot, with the kit's toon materials. The jam-era dressed
    /// 30 x 20 m district prefabs, their grid specs and the preview scene are gone: <see cref="MapBuilder"/> builds the
    /// districts from the MapLayout.
    ///
    /// No Light components anywhere; glow is palette / material emission.
    /// Primitive pieces use flat toon colours (outline off: a cube's split normals break the inverted hull).
    /// </summary>
    public static class DistrictKit
    {
        const string PrefabDir = "Assets/_Game/Art/Prefabs/Districts";
        const string NodePrefabDir = PrefabDir + "/Nodes";
        const string MatDir = "Assets/_Game/Art/Materials/Districts";
        const string DataRoot = "Assets/_Game/Data";
        const string NodeDataDir = DataRoot + "/Nodes";
        const string PaletteMaterial = "Assets/_Game/Art/Materials/M_Toon_Palette.mat";
        const string GroundMaterial = "Assets/_Game/Art/Materials/M_Toon_Ground.mat";
        // ───────────────────────────── Nodes and ore ─────────────────────────────

        /// <summary>
        /// Makes sure the seven <c>Node_*.asset</c> exist (run by <c>CreateDefaultContent</c> before <see cref="DistrictContent"/>,
        /// which lists them in the forests' and mines' defs, so a clean project needs one pass, not two). Builds them
        /// with the kit's materials and prefabs only when one is missing.
        /// </summary>
        public static void EnsureNodeAssets()
        {
            bool missing = false;
            foreach (var n in new[] { "DeadSapling", "DeadTreeMedium", "DeadTree", "GreatDeadTree", "AutumnPine", "IronVein", "RichIronVein" })
                if (AssetDatabase.LoadAssetAtPath<ResourceNodeDef>($"{NodeDataDir}/Node_{n}.asset") == null) missing = true;
            if (missing)
            {
                EnsureFolder(PrefabDir);
                EnsureFolder(NodePrefabDir);
                EnsureFolder(MatDir);
                EnsureFolder(NodeDataDir);
                CreateMaterials();
                BuildNodes();
            }
            MarkNodesNotWalkable();
            AssetDatabase.SaveAssets();
        }

        /// <summary>
        /// Piece 4 (Task 9): every node prefab's colliders bake Not Walkable, like the grave sets. A Rich Iron Vein's top
        /// (2.4 x 2 m) was big enough to bake an island of its own on the night's NavMesh, nearer the node's pivot than the
        /// ground round it and joined to nothing; minions stand beside a node to work it. Idempotent, run on every build.
        /// </summary>
        static void MarkNodesNotWalkable()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { NodePrefabDir }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var root = PrefabUtility.LoadPrefabContents(path);
                var mod = root.GetComponent<Unity.AI.Navigation.NavMeshModifier>();
                bool changed = false;
                if (mod == null) { mod = root.AddComponent<Unity.AI.Navigation.NavMeshModifier>(); changed = true; }
                if (!mod.overrideArea || mod.area != NotWalkableArea || !mod.applyToChildren)
                {
                    mod.overrideArea = true;
                    mod.area = NotWalkableArea;
                    mod.applyToChildren = true;
                    changed = true;
                }
                if (changed) PrefabUtility.SaveAsPrefabAsset(root, path);
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        const int NotWalkableArea = 1; // the built-in "Not Walkable" area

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
            // The Hollow Grove's great tree (map rework, piece 3, 2026-12-09): the dead tree at 1.6x, twice the work and the wood.
            d["GreatDeadTree"] = NodeDef("GreatDeadTree", "Great Dead Tree", WorkKind.Wood, 12f, 2f, new[] { branch, branch, branch, branch, branch, branch },
                TreeNode("PF_Node_GreatDeadTree", "PF_Tree_Dead_Large", 1.7f * 1.6f, 0.2f * 1.6f));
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

        // ───────────────────────────── Materials ─────────────────────────────

        static Material mGround, mMud, mForest, mMine, mPathDirt, mPathMud, mPathStone, mPathGravel, mPlaza, mStone, mStoneLight,
            mRock, mRockDark, mRockMoss, mOreRock, mRust, mGlintIron, mGlintGold, mWood, mWoodDark, mMetal, mVoid, mMoss, mTerracotta,
            mBronze, mShroom, mEyes, mPuddle, mBone, mTreeDark, mPalette, mLanternGlow;

        /// <summary>The kit's toon materials for <see cref="MapBuilder"/>: ground (marked as ground: graves cut it) and stone and rock.</summary>
        internal static (Material ground, Material mud, Material forest, Material mine, Material pathDirt, Material pathStone, Material plaza,
            Material stone, Material stoneLight, Material rock, Material rockDark, Material wood, Material metal, Material lanternGlow) Materials()
        {
            CreateMaterials();
            return (mGround, mMud, mForest, mMine, mPathDirt, mPathStone, mPlaza, mStone, mStoneLight, mRock, mRockDark, mWood, mMetal, mLanternGlow);
        }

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
