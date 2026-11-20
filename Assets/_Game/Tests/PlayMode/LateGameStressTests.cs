using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Stats;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Districts;
using GraveyardShift.Gameplay.Minions;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Progression;
using GraveyardShift.Gameplay.Smelting;
using GraveyardShift.Data;
using NUnit.Framework;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Debug = UnityEngine.Debug;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// Late game, measured (owner, 2026-11-19): every upgrade bought (all districts open with every plot, every
    /// minion hired), a night started, half the graves dug out and half the trees and ore broken so loot lies
    /// about, then the minions left to work while the player camera looks across the map from three spots.
    /// Writes frame-time percentiles, draw calls, triangles and GC per frame to Review/perf/lategame.txt, plus a
    /// shot from each spot. Explicit: run it on its own (batch: -runTests -testPlatform PlayMode
    /// -testFilter LateGameStress).
    /// </summary>
    public class LateGameStressTests
    {
        const string Scene = "Assets/_Game/Scenes/Graveyard.unity";
        const float Step = 1f / 30f;

        /// <summary>The Windows build: the whole tree, the PC quality level.</summary>
        [UnityTest, Explicit("Performance run; minutes long")]
        public IEnumerator LateGameStress_EverythingUnlocked() => Run(EditionKind.Full, "PC", "full");

        /// <summary>The browser demo at its cap: everything the demo sells, the Browser quality level.</summary>
        [UnityTest, Explicit("Performance run; minutes long")]
        public IEnumerator LateGameStress_DemoCap() => Run(EditionKind.Demo, "Browser", "demo");

        static IEnumerator Run(EditionKind edition, string qualityName, string tag)
        {
            s_fed = 0;
            var before = Edition.Current;
            Edition.Current = edition; // before the scene loads: GameSession picks its cap in Awake
            int q = System.Array.IndexOf(QualitySettings.names, qualityName);
            if (q >= 0) QualitySettings.SetQualityLevel(q, true);
            var pipelineBefore = QualitySettings.renderPipeline;
#if UNITY_EDITOR
            // The editor plays as Windows, whose only level is PC: draw with the Browser pipeline asset itself.
            if (q < 0)
                QualitySettings.renderPipeline = UnityEditor.AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>($"Assets/Settings/{qualityName}_RPAsset.asset");
#endif
#if UNITY_EDITOR
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(Scene, new LoadSceneParameters(LoadSceneMode.Single));
#else
            yield return SceneManager.LoadSceneAsync("Graveyard");
#endif
            yield return null;
            var s = GameSession.Current;
            var night = Object.FindFirstObjectByType<NightController>();
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            Time.captureDeltaTime = Step; // the simulation advances a fixed step; frame cost is measured in wall time
            var log = new StringBuilder();
            var dir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Review", "perf");
            Directory.CreateDirectory(dir);

            // Buy everything: rich wallet, buy whatever is buyable until nothing more is.
            foreach (Resource r in System.Enum.GetValues(typeof(Resource))) s.Wallet.Add(r, 1e12);
            var setup = Stopwatch.StartNew();
            int bought = 0;
            for (bool any = true; any;)
            {
                any = false;
                foreach (var u in s.Config.upgrades)
                    if (u != null && s.Upgrades.TryPurchase(u)) { any = true; bought++; }
            }
            log.AppendLine($"edition {edition}, quality {QualitySettings.names[QualitySettings.GetQualityLevel()]} (asked {qualityName} = {q} of [{string.Join(", ", QualitySettings.names)}]), " +
                           $"pipeline {GraphicsSettings.currentRenderPipeline?.name}");
            log.AppendLine($"upgrades bought: {bought} of {s.Config.upgrades.Length} ({setup.ElapsedMilliseconds} ms incl. fence rebuilds)");
            // The smelter: GS_STRESS_NO_SMELTER=1 turns it off (a baseline run); otherwise it is built (both editions sell Build the Smelter, so buying everything built it already; the add is a guard).
            bool noSmelter = System.Environment.GetEnvironmentVariable("GS_STRESS_NO_SMELTER") == "1";
            if (noSmelter) tag += "_nosmelter";
            if (noSmelter) s.Stats.AddModifier(new StatModifier(StatId.SmelterBuilt, StatOp.Add, -1000, s));
            else if (s.Stats.GetInt(StatId.SmelterBuilt) < 1) s.Stats.AddModifier(new StatModifier(StatId.SmelterBuilt, StatOp.Add, 1, s));
            log.AppendLine($"smelter: {(noSmelter ? "off (baseline)" : "built")}, stoker {s.Stats.GetInt(StatId.SmelterStoker) >= 1}, bellows speed x{s.Stats.Get(StatId.SmeltSpeed):0.00}, crucibles {s.Stats.GetInt(StatId.SmelterCrucibles)}");
            // A long night so overtime never clears the graves during the run.
            s.Stats.AddModifier(new StatModifier(StatId.NightLength, StatOp.Add, 100000, s));

            setup.Restart();
            night.BeginNight();
            log.AppendLine($"BeginNight (generate, NavMesh bake, spawn): {setup.ElapsedMilliseconds} ms");
            // Let the summon wave finish and the minions rise.
            for (int i = 0; i < 120; i++) yield return null;

            // Loot lying about: dig out every other grave, break every other tree, cross and ore vein.
            int dug = 0, broken = 0;
            var graves = Grave.All.ToList();
            for (int i = 0; i < graves.Count; i += 2)
                if (graves[i] != null && graves[i].IsDiggable) { for (int k = 0; k < 50 && graves[i].IsDiggable; k++) graves[i].ApplyWork(10f, 1f); dug++; }
            var breakables = WorkRegistry.Breakables.ToList();
            for (int i = 0; i < breakables.Count; i += 2)
                if (breakables[i] != null) { for (int k = 0; k < 50 && breakables[i] != null && breakables[i].isActiveAndEnabled; k++) breakables[i].ApplyWork(10f, 1f); broken++; }
            for (int i = 0; i < 60; i++) yield return null; // loot lands

            int minions = Object.FindObjectsByType<MinionBrain>(FindObjectsSortMode.None).Length;
            int agents = Object.FindObjectsByType<NavMeshAgent>(FindObjectsSortMode.None).Length;
            log.AppendLine($"graves {Grave.All.Count} (dug out {dug}), breakables {WorkRegistry.Breakables.Count} (broke {broken}), loose loot {LootPickup.Loose.Count}, minions {minions} (agents {agents})");
            var map = Object.FindFirstObjectByType<DistrictMap>();
            if (map != null) log.AppendLine($"districts open: {map.Placements.Count(p => p != null && map.IsOpen(new Core.Map.Cell(p.cell.x, p.cell.y)))} of {map.Placements.Count}");
            log.AppendLine($"renderers active: {Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None).Count(r => r.enabled && r.gameObject.activeInHierarchy)}");
            log.AppendLine();

            var stairTop = GameObject.Find("StairTop").transform.position;
            var portal = Object.FindFirstObjectByType<Portal>().transform.position;
            var views = new (string name, Vector3 pos, Vector3 look)[]
            {
                ("stairtop_north", stairTop + Vector3.up * 0.1f, Vector3.forward),
                ("yard_west_into_districts", new Vector3(-6f, 0.1f, 0f), Vector3.left),
                ("portal_south_over_map", portal + new Vector3(0f, 0.6f, -2f), new Vector3(0.3f, 0f, -1f)),
            };
            log.AppendLine("view | frames | wall ms p50 / p95 / p99 / max (sim + our render) | main thread ms p50 / p95 | draw calls | setpass | tris | GC KB/frame avg | render | in view");
            foreach (var v in views)
            {
                player.Teleport(v.pos, Quaternion.LookRotation(v.look));
                for (int i = 0; i < 30; i++) yield return null; // settle
                yield return Measure(v.name, 300, log, player.Camera);
                Shot(player.Camera, Path.Combine(dir, $"lategame_{tag}_{v.name}.png"));
            }
            log.AppendLine();
            yield return Breakdown(player.Camera, log);
            log.AppendLine();
            if (Smelter.Active != null)
                log.AppendLine($"smelter at the end: built {Smelter.Active.Built}, hand-fed {s_fed} rounds of 2 ore + 1 branch, hearth ore {Smelter.Active.Core.Ore}, fuel {Smelter.Active.Core.Fuel}, smelting {Smelter.Active.Core.Smelting}, ingots lying about {IngotsLoose()}");
            log.AppendLine($"after the run: loose loot {LootPickup.Loose.Count}, power earned this night {s.Wallet.Get(Resource.Power):0}");
            log.AppendLine("Editor Play mode on this PC, not WebGL: read it as relative cost (what dominates), not the browser's frame rate.");

            File.WriteAllText(Path.Combine(dir, $"lategame_{tag}.txt"), log.ToString());
            Debug.Log($"[LateGame {tag}]\n" + log);
            Time.captureDeltaTime = 0f;
            Edition.Current = before;
            QualitySettings.renderPipeline = pipelineBefore;
            Assert.Greater(Grave.All.Count, 12, "late game has more than the starting yard's graves");
        }

        static int s_fed;

        /// <summary>
        /// Keeps the smelter busy the way a player would: while it has room, set ore and a branch on the hearth
        /// (the demo has no Stoker; in the full run the haulers feed it too, on top of this).
        /// </summary>
        static void FeedSmelter()
        {
#if UNITY_EDITOR
            var sm = Smelter.Active;
            if (sm == null || !sm.Built || sm.Core.Ore >= 6) return;
            var ore = UnityEditor.AssetDatabase.LoadAssetAtPath<LootDef>("Assets/_Game/Data/Loot/Loot_IronOre.asset");
            var branch = UnityEditor.AssetDatabase.LoadAssetAtPath<LootDef>("Assets/_Game/Data/Loot/Loot_DeadBranch.asset");
            for (int k = 0; k < 2; k++)
            {
                var at = sm.HearthCentre + new Vector3(k * 0.3f - 0.15f, 0f, 0f);
                LootPickup.Spawn(new LootItem(ore), at + Vector3.up * 0.5f, at);
            }
            var b = sm.HearthCentre + new Vector3(0f, 0f, 0.3f);
            LootPickup.Spawn(new LootItem(branch), b + Vector3.up * 0.5f, b);
            s_fed++;
#endif
        }

        static int IngotsLoose() => LootPickup.Loose.Count(p => p != null && p.Item.Def != null && p.Item.Def.name == "Loot_IronIngot");

        static IEnumerator Measure(string name, int frames, StringBuilder log, Camera cam)
        {
            // Batch mode runs no player-loop rendering, so render the player camera ourselves each frame (the CPU side
            // of culling and submitting; the GPU's own time isn't measured) and count what is in view.
            var rt = new RenderTexture(1600, 900, 24);
            var renderMs = new List<double>(frames);
            var rsw = new Stopwatch();
            var (inView, triView) = InView(cam);
            var main = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", frames);
            var draws = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count", frames);
            var setpass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count", frames);
            var tris = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count", frames);
            var gc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", frames);
            var wall = new List<double>(frames);
            var mainMs = new List<double>(frames);
            long drawSum = 0, setSum = 0, triSum = 0, gcSum = 0;
            int samples = 0;
            var sw = Stopwatch.StartNew();
            for (int i = 0; i < frames; i++)
            {
                if (i % 45 == 0) FeedSmelter();
                sw.Restart();
                yield return null;
                wall.Add(sw.Elapsed.TotalMilliseconds);
                if (cam != null)
                {
                    var prev = cam.targetTexture;
                    cam.targetTexture = rt;
                    rsw.Restart();
                    cam.Render();
                    renderMs.Add(rsw.Elapsed.TotalMilliseconds);
                    cam.targetTexture = prev;
                }
                if (main.Valid && main.LastValue > 0) mainMs.Add(main.LastValue / 1e6);
                if (draws.Valid) { drawSum += draws.LastValue; setSum += setpass.LastValue; triSum += tris.LastValue; gcSum += gc.LastValue; samples++; }
            }
            main.Dispose(); draws.Dispose(); setpass.Dispose(); tris.Dispose(); gc.Dispose();
            Object.Destroy(rt);
            string P(List<double> l, double q) { if (l.Count == 0) return "-"; var o = l.OrderBy(x => x).ToList(); return o[Mathf.Clamp((int)(q * (o.Count - 1)), 0, o.Count - 1)].ToString("0.0"); }
            int n = Mathf.Max(1, samples);
            log.AppendLine($"{name} | {frames} | {P(wall, 0.5)} / {P(wall, 0.95)} / {P(wall, 0.99)} / {P(wall, 1)} | {P(mainMs, 0.5)} / {P(mainMs, 0.95)} | {drawSum / n} | {setSum / n} | {triSum / n} | {gcSum / n / 1024.0:0.0} | render ms p50 {P(renderMs, 0.5)} p95 {P(renderMs, 0.95)} | in view {inView} renderers, {triView / 1000}k tris");
        }

        /// <summary>
        /// Where the draw calls come from, from the last view: the same frame rendered with shadows, the toon
        /// outline pass and SSAO each switched off in turn.
        /// </summary>
        static IEnumerator Breakdown(Camera cam, StringBuilder log)
        {
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            var toon = Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None).SelectMany(r => r.sharedMaterials)
                .Where(m => m != null && m.shader != null && m.shader.name.Contains("Toon")).Distinct().ToList();
            var features = urp != null && urp.rendererDataList.Length > 0 && urp.rendererDataList[0] is UniversalRendererData d
                ? d.rendererFeatures : new List<ScriptableRendererFeature>();
            float shadowDist = urp != null ? urp.shadowDistance : 0f;
            var rt = new RenderTexture(1600, 900, 24);
            var draws = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count", 4);
            var setpass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count", 4);
            var shadowCasters = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Shadow Casters Count", 4);
            var results = new List<string>();
            IEnumerator Sample(string label)
            {
                long sum = 0, sp = 0, sc = 0; double ms = 0;
                for (int i = 0; i < 4; i++)
                {
                    yield return null;
                    var sw = Stopwatch.StartNew();
                    var prev = cam.targetTexture; cam.targetTexture = rt; cam.Render(); cam.targetTexture = prev;
                    ms += sw.Elapsed.TotalMilliseconds;
                    yield return null; // the recorders read the frame just finished
                    sum += draws.LastValue; sp += setpass.LastValue; sc += shadowCasters.LastValue;
                }
                results.Add($"  {label}: draw calls {sum / 4}, setpass {sp / 4}, shadow casters {sc / 4}, render {ms / 4:0.0} ms");
            }
            yield return Sample("as shipped");
            if (urp != null) { urp.shadowDistance = 0f; yield return Sample("no shadows"); urp.shadowDistance = shadowDist; }
            foreach (var m in toon) m.SetShaderPassEnabled("ToonOutline", false);
            yield return Sample("no toon outline");
            foreach (var m in toon) m.SetShaderPassEnabled("ToonOutline", true);
            foreach (var f in features) if (f != null) f.SetActive(false);
            yield return Sample("no renderer features (SSAO)");
            foreach (var f in features) if (f != null) f.SetActive(true);
            draws.Dispose(); setpass.Dispose(); shadowCasters.Dispose();
            Object.Destroy(rt);
            log.AppendLine($"breakdown (last view; {toon.Count} toon materials; the editor's own frame adds its share to each line):");
            foreach (var r in results) log.AppendLine(r);
        }

        /// <summary>Renderers inside the camera's frustum and their triangles (a cull-only estimate of the draw load).</summary>
        static (int, long) InView(Camera cam)
        {
            if (cam == null) return (0, 0);
            var planes = GeometryUtility.CalculateFrustumPlanes(cam);
            int n = 0; long tris = 0;
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy || !GeometryUtility.TestPlanesAABB(planes, r.bounds)) continue;
                if (Vector3.Distance(cam.transform.position, r.bounds.ClosestPoint(cam.transform.position)) > cam.farClipPlane) continue;
                n++;
                var mf = r.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null)
                    for (int i = 0; i < mf.sharedMesh.subMeshCount; i++) tris += mf.sharedMesh.GetIndexCount(i) / 3;
            }
            foreach (var r in Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsSortMode.None))
                if (r.enabled && r.gameObject.activeInHierarchy && GeometryUtility.TestPlanesAABB(planes, r.bounds) && r.sharedMesh != null)
                { n++; for (int i = 0; i < r.sharedMesh.subMeshCount; i++) tris += r.sharedMesh.GetIndexCount(i) / 3; }
            return (n, tris);
        }

        static void Shot(Camera cam, string path)
        {
            if (cam == null) return;
            var rt = new RenderTexture(1280, 720, 24);
            var prev = cam.targetTexture;
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            RenderTexture.active = null;
            cam.targetTexture = prev;
            Object.Destroy(rt);
            Object.Destroy(tex);
        }
    }
}
