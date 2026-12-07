using System.Collections.Generic;
using System.IO;
using GraveyardShift.Core.Rng;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Coffins;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace GraveyardShift.EditorTools
{
    /// <summary>
    /// The Coffin Bench in the yard (Coffin Contract, Task 3), built the smelter's way by the scene builder under the
    /// yard's Decor root:
    ///   CoffinBenchPad  the build site in the yard's south-west (west of the lantern avenue, south of the open plots,
    ///                   beside the coffin by the crypt), with the <see cref="CoffinBench"/> and a box collider over the
    ///                   whole site, so the plot grid skips its cells from night 1, built or not (grave spots never
    ///                   move when it is bought). What you see is PadSlab: the workshop's KayKit floor tile, flattened.
    ///   Bench           hidden until Build the Coffin Bench: the workshop's long KayKit table (the counter's model,
    ///                   wrapped: forge prefabs are instantiated, never edited), a candle (its flame glows through the
    ///                   palette's emission, no light), the coffins taking shape per spot, and its collider (inside
    ///                   the pad's). Wood and ingot stock piles at the bench's ends.
    ///   anchors         on the pad (so the summon's scaling never moves them): Table (where wood and ingots are set
    ///                   down, in front of the bench), Stock (the bench top), Output (the crate drop, off the pad's
    ///                   east edge), WorkSpot0/1 (where carpenters stand).
    /// Placement (measured 2026-11-26 from the built scene, task-3-report.md): the pad covers x -7.7..-4.1, z
    /// -7.45..-4.75. The nearest pinned plots are (-9.9, -6/-10/-14), footprint east edge x -8.85, and (-6.6, -2),
    /// footprint south edge z -3.65: the pad grown by decorClearance (0.9 m) stops at x -8.6 and z -3.85, so the grid is
    /// unchanged (YardPlotsArePinned). The crypt-side coffin (Decor/Coffin, z max -7.73) and the lantern post at
    /// (-2.6, -4.0) stay clear; the passages are at the yard's edges.
    /// </summary>
    public static class CoffinBenchSetup
    {
        public static readonly Vector3 PadSize = new(3.6f, 0.16f, 2.7f);
        const float PadTop = 0.12f;
        const float TableRadius = 0.95f;
        const float TossSnapMargin = 0.4f; // a toss aimed this far past the table's edge still lands on it (small: the plots are close)
        const float BenchLength = 2.0f;   // the table model along the pad's x (2.0 x 1.0 x 0.5 m: the long table at 0.87)
        const float BenchBackGap = 0.08f; // its back this far inside the pad's south edge
        const float OutputGap = 0.55f;    // the crate drop, out from the pad's east edge
        const float PieceLength = 0.85f;  // each spot's coffin taking shape (two fit end to end on the bench)
        const int PlankPieces = 12;       // one log per plank on the table (the bench holds 12)
        const int NailPieces = 3;         // one bar per 4 nails (the bench holds 12)
        const string DefPath = "Assets/_Game/Data/Stations/Station_Bench.asset";
        const int Pieces = 2;             // spots with a coffin on the bench (Second Workbench is the second)

        const string TableModel = "PF_Dungeon_Table_Long";
        const string FloorModel = "PF_Dungeon_Floor_Tile_Large";
        const string CoffinModel = "PF_Coffin";
        const string CandleModel = "PF_Dungeon_Candle_Lit";
        const string LogModel = "PF_Res_WoodLog";
        const string IngotModel = "PF_IronIngot";

        /// <summary>The bench's pad on its layout spot (piece 4 map, Task 9: the workshop row, facing the road), world <paramref name="position"/>, its front facing <paramref name="yaw"/>.</summary>
        public static CoffinBench Build(Vector3 position, float yaw, Transform parent)
        {
            var pad = new GameObject("CoffinBenchPad");
            pad.transform.SetParent(parent, false);
            pad.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            var col = pad.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, PadTop - PadSize.y * 0.5f, 0f);
            col.size = PadSize;
            BuildPadSlab(pad.transform);

            var bench = new GameObject("Bench");
            bench.transform.SetParent(pad.transform, false);
            var visual = new GameObject("Visual").transform;
            visual.SetParent(bench.transform, false);
            var table = YardDressing.Nest(TableModel, visual, Vector3.zero, 0f, Vector3.one, "Table");
            foreach (var c in table.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
            var tb = YardDressing.LocalBounds(bench, table);
            if (tb.size.z > tb.size.x) { table.transform.localRotation = Quaternion.Euler(0f, 90f, 0f); tb = YardDressing.LocalBounds(bench, table); }
            table.transform.localScale = Vector3.one * (BenchLength / tb.size.x);
            tb = YardDressing.LocalBounds(bench, table);
            table.transform.localPosition -= new Vector3(tb.center.x, tb.min.y, tb.center.z);
            tb = YardDressing.LocalBounds(bench, table);
            float depth = tb.size.z, height = tb.size.y;
            // The bench's back just inside the pad's south edge; it faces north, into the yard.
            float benchZ = -PadSize.z * 0.5f + depth * 0.5f + BenchBackGap;
            bench.transform.localPosition = new Vector3(0f, PadTop, benchZ);
            var body = bench.AddComponent<BoxCollider>();
            body.center = new Vector3(0f, height * 0.5f, 0f);
            body.size = new Vector3(tb.size.x, height, depth);

            // A candle at the bench's back corner: its flame glows through the palette's emission (no light).
            var candle = YardDressing.Nest(CandleModel, visual, Vector3.zero, 0f, Vector3.one, "Candle");
            foreach (var c in candle.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
            var cb = YardDressing.LocalBounds(bench, candle);
            candle.transform.localPosition += new Vector3(tb.max.x - 0.18f - cb.center.x, height - cb.min.y, tb.min.z + 0.15f - cb.center.z);

            // Each spot's coffin taking shape on the bench top (CoffinBench scales it up with the craft's progress).
            var pieces = new Transform[Pieces];
            for (int i = 0; i < Pieces; i++)
            {
                var piece = new GameObject($"Piece{i}").transform;
                piece.SetParent(visual, false);
                piece.localPosition = new Vector3((i == 0 ? -1f : 1f) * BenchLength * 0.24f, height, 0f);
                var coffin = YardDressing.Nest(CoffinModel, piece, Vector3.zero, 0f, Vector3.one, "Coffin");
                foreach (var c in coffin.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
                var b = YardDressing.LocalBounds(piece.gameObject, coffin);
                if (b.size.z > b.size.x) { coffin.transform.localRotation = Quaternion.Euler(0f, 90f, 0f); b = YardDressing.LocalBounds(piece.gameObject, coffin); }
                coffin.transform.localScale = Vector3.one * (PieceLength / b.size.x);
                b = YardDressing.LocalBounds(piece.gameObject, coffin);
                coffin.transform.localPosition -= new Vector3(b.center.x, b.min.y, b.center.z);
                piece.gameObject.SetActive(false);
                pieces[i] = piece;
            }

            // Stock: logs piled on the pad at the bench's west end, ingots stacked at its east end. On the pad, inside
            // its box, no colliders (CoffinBench shows one per wood charge and one per ingot).
            float endGap = (PadSize.x - tb.size.x) * 0.25f;
            var wood = StockPile(bench.transform, LogModel, PlankPieces, new Vector3(tb.min.x - endGap, 0f, 0f), 0.42f, 3, true);
            var ingots = StockPile(bench.transform, IngotModel, NailPieces, new Vector3(tb.max.x + endGap, 0f, 0f), 0.4f, 2, false);

            // The anchors hang off the pad, not the bench: the summon scales the bench up from nothing, and they must
            // stay put (and exist while it is hidden). Pad-local.
            float front = benchZ + depth * 0.5f;
            var tableAnchor = Anchor(pad.transform, "Table", new Vector3(0f, PadTop, front + 0.65f));
            var stock = Anchor(pad.transform, "Stock", new Vector3(0f, PadTop + height + 0.08f, benchZ));
            var output = Anchor(pad.transform, "Output", new Vector3(PadSize.x * 0.5f + OutputGap, 0f, benchZ + 0.2f));
            var spot0 = Anchor(pad.transform, "WorkSpot0", new Vector3(-BenchLength * 0.24f, PadTop, front + 0.45f));
            var spot1 = Anchor(pad.transform, "WorkSpot1", new Vector3(BenchLength * 0.24f, PadTop, front + 0.45f));

            var vfx = NecroVfx.Bench(bench.transform, stock.position, new Vector2(tb.size.x, depth));

            var cbench = pad.AddComponent<CoffinBench>();
            var so = new SerializedObject(cbench);
            so.FindProperty("def").objectReferenceValue = AssetDatabase.LoadAssetAtPath<StationDef>(DefPath);
            so.FindProperty("body").objectReferenceValue = bench;
            so.FindProperty("intake").objectReferenceValue = tableAnchor;
            so.FindProperty("mouth").objectReferenceValue = stock;
            so.FindProperty("output").objectReferenceValue = output;
            so.FindProperty("intakeRadius").floatValue = TableRadius;
            so.FindProperty("tossSnapMargin").floatValue = TossSnapMargin;
            SetArray(so.FindProperty("workSpots"), new Object[] { spot0, spot1 });
            SetArray(so.FindProperty("workPieces"), pieces);
            SetArray(so.FindProperty("stockPlanks"), wood.ToArray());
            SetArray(so.FindProperty("stockNails"), ingots.ToArray());
            so.FindProperty("smoke").objectReferenceValue = vfx.Dust; // the sawdust runs while someone works
            so.FindProperty("burst").objectReferenceValue = vfx.Puff;
            so.FindProperty("summonMaterial").objectReferenceValue = GreyboxSetup.SummonMaterial();
            so.ApplyModifiedPropertiesWithoutUndo();
            if (so.FindProperty("def").objectReferenceValue == null)
                Debug.LogWarning("[CoffinBenchSetup] Station_Bench is missing: run Create Default Content.");

            bench.SetActive(false); // until Build the Coffin Bench (CoffinBench summons it)
            return cbench;
        }

        static void SetArray(SerializedProperty p, IReadOnlyList<Object> items)
        {
            p.arraySize = items.Count;
            for (int i = 0; i < items.Count; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = items[i];
        }

        /// <summary>
        /// <paramref name="count"/> copies of a forge model in a small pile centred on <paramref name="at"/> (bench-local,
        /// on the pad): <paramref name="perRow"/> to a row, rows stacked. Each copy is scaled so its long side is
        /// <paramref name="length"/>, laid along the pad's z. Each starts hidden.
        /// </summary>
        static List<GameObject> StockPile(Transform bench, string model, int count, Vector3 at, float length, int perRow, bool logs)
        {
            var list = new List<GameObject>(count);
            var root = new GameObject(logs ? "StockWood" : "StockIngots").transform;
            root.SetParent(bench, false);
            root.localPosition = new Vector3(at.x, 0f, at.z);
            for (int i = 0; i < count; i++)
            {
                var go = YardDressing.Nest(model, root, Vector3.zero, 0f, Vector3.one, $"{(logs ? "Wood" : "Ingot")}{i}");
                foreach (var c in go.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
                var b = YardDressing.LocalBounds(root.gameObject, go);
                if (b.size.x > b.size.z) { go.transform.localRotation = Quaternion.Euler(0f, 90f, 0f); b = YardDressing.LocalBounds(root.gameObject, go); }
                go.transform.localScale = Vector3.one * (length / Mathf.Max(0.01f, b.size.z));
                b = YardDressing.LocalBounds(root.gameObject, go);
                int row = i / perRow, col = i % perRow;
                float w = b.size.x * 1.05f;
                // Rows stacked straight up (logs settle a little into the row below).
                float x = (col - (perRow - 1) * 0.5f) * w;
                float y = row * b.size.y * (logs ? 0.85f : 1f);
                go.transform.localPosition -= new Vector3(b.center.x - x, b.min.y - y, b.center.z);
                go.SetActive(false);
                list.Add(go);
            }
            return list;
        }

        /// <summary>The pad you see: the workshop's KayKit floor tile, scaled to the pad's footprint and flattened, its top at PadTop. No collider.</summary>
        static void BuildPadSlab(Transform pad)
        {
            var slab = YardDressing.Nest(FloorModel, pad, Vector3.zero, 0f, Vector3.one, "PadSlab");
            foreach (var c in slab.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
            var b = YardDressing.LocalBounds(pad.gameObject, slab);
            slab.transform.localScale = new Vector3(PadSize.x / b.size.x, Mathf.Min(1f, 0.2f / Mathf.Max(0.01f, b.size.y)), PadSize.z / b.size.z);
            b = YardDressing.LocalBounds(pad.gameObject, slab);
            slab.transform.localPosition -= new Vector3(b.center.x, b.max.y - PadTop, b.center.z);
        }

        static Transform Anchor(Transform parent, string name, Vector3 local)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = local;
            return t;
        }

        // ───────────────────────────── review ─────────────────────────────

        /// <summary>
        /// No editor open: Unity.exe -batchmode -projectPath &lt;game&gt; -executeMethod
        /// GraveyardShift.EditorTools.CoffinBenchSetup.BatchCapture [-reviewOut &lt;folder&gt;] -quit renders the bench in
        /// the yard (default Review/coffins): idle (the pad only), built (cold, all Day) and working (stock on it, a coffin
        /// taking shape, sawdust, a crate at the drop), on night 1 generated in edit mode. Nothing is saved.
        /// </summary>
        public static void BatchCapture()
        {
            string dir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Review", "coffins");
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == "-reviewOut") dir = args[i + 1];
            CaptureInto(dir);
        }

        public static void CaptureInto(string dir)
        {
            Directory.CreateDirectory(dir);
            EditorSceneManager.OpenScene("Assets/_Game/Scenes/Graveyard.unity", OpenSceneMode.Single);
            var config = AssetDatabase.LoadAssetAtPath<GameConfig>("Assets/_Game/Data/GameConfig.asset");
            var stats = new StatSheet();
            foreach (var b in config.baseStats) stats.SetBase(b.stat, b.value);
            var generator = Object.FindFirstObjectByType<GraveyardGenerator>();
            generator.Generate(config, stats, new RunRng(12345).ForNight(1));

            var bench = Object.FindFirstObjectByType<CoffinBench>();
            var playerCam = Object.FindFirstObjectByType<Gameplay.Player.FirstPersonMotor>().GetComponentInChildren<Camera>();
            var cam = Object.Instantiate(playerCam.gameObject).GetComponent<Camera>();
            foreach (var c in cam.GetComponentsInChildren<Transform>(true))
                if (c != cam.transform) c.gameObject.SetActive(false);
            cam.transform.SetParent(null);
            cam.farClipPlane = 400f;

            var t = bench.TableCentre;
            // From the stair top's side (north-east), a few steps away at eye height, and a wider one from the lawn.
            var near = t + new Vector3(3.4f, 1.65f, 3.2f);
            var at = t + new Vector3(0f, 0.6f, -0.6f);
            var wide = t + new Vector3(6.5f, 3.4f, 8.5f);
            Shot(cam, Path.Combine(dir, "bench_warmup.png"), near, at); // the first render comes out washed out
            File.Delete(Path.Combine(dir, "bench_warmup.png"));
            Shot(cam, Path.Combine(dir, "bench_idle.png"), near, at);
            Shot(cam, Path.Combine(dir, "bench_idle_wide.png"), wide, t);

            var so = new SerializedObject(bench);
            var body = (GameObject)so.FindProperty("body").objectReferenceValue;
            body.SetActive(true);
            Shot(cam, Path.Combine(dir, "bench_built.png"), near, at);
            Shot(cam, Path.Combine(dir, "bench_built_wide.png"), wide, t);

            // Working: stock on it, the first spot's coffin two-thirds made, sawdust, a crate of coffins at the drop.
            void Show(string array, int n)
            {
                var p = so.FindProperty(array);
                for (int i = 0; i < p.arraySize; i++) ((GameObject)p.GetArrayElementAtIndex(i).objectReferenceValue).SetActive(i < n);
            }
            Show("stockPlanks", 8);
            Show("stockNails", 2);
            var piece = (Transform)so.FindProperty("workPieces").GetArrayElementAtIndex(0).objectReferenceValue;
            piece.gameObject.SetActive(true);
            piece.localScale = new Vector3(1f, 0.7f, 1f);
            var dust = (ParticleSystem)so.FindProperty("smoke").objectReferenceValue;
            dust.Simulate(1.5f, true, true);
            var puff = (ParticleSystem)so.FindProperty("burst").objectReferenceValue;
            puff.Emit(18);
            puff.Simulate(0.3f, true, false);
            var crate = config.coffinCrate != null
                ? LootPickup.SpawnBuried(new Gameplay.Progression.LootItem(config.coffinCrate), bench.OutputPoint, Quaternion.Euler(0f, 20f, 0f))
                : null;
            Shot(cam, Path.Combine(dir, "bench_working.png"), near, at);
            Shot(cam, Path.Combine(dir, "bench_working_wide.png"), wide, t);
            if (crate != null)
            {
                var o = bench.OutputPoint;
                Shot(cam, Path.Combine(dir, "bench_crate.png"), o + new Vector3(1.4f, 1.3f, 1.2f), o + Vector3.up * 0.2f);
                LootPickup.Release(crate); // not left in LootPickup's lists for the next capture's scene
            }

            Object.DestroyImmediate(cam.gameObject);
            EditorSceneManager.OpenScene("Assets/_Game/Scenes/Graveyard.unity", OpenSceneMode.Single); // drop the changes
            Debug.Log($"[CoffinBenchSetup] shots in {Path.GetFullPath(dir)}");
        }

        static void Shot(Camera cam, string file, Vector3 pos, Vector3 at, int width = 1600, int height = 900)
        {
            cam.transform.position = pos;
            cam.transform.LookAt(at);
            var rt = new RenderTexture(width, height, 24);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            tex.Apply();
            File.WriteAllBytes(file, tex.EncodeToPNG());
            RenderTexture.active = null;
            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
        }
    }
}
