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
using GraveyardShift.Gameplay.Stations;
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

        /// <summary>
        /// The real night: the stair top's orientation countdown on (2026-11-27; the other PlayMode tests run without it),
        /// so the second nightfall's measured frames include its 3-2-1 and GO. <c>LateGameSetup.NightWithLoot</c> waits it out.
        /// </summary>
        [SetUp]
        public void OrientationOn() => NightController.OrientationSeconds = NightController.DefaultOrientationSeconds;

        [TearDown]
        public void OrientationOff() => NightController.OrientationSeconds = 0f;

        /// <summary>The Windows build: the whole tree, the PC quality level.</summary>
        [UnityTest, Explicit("Performance run; minutes long")]
        public IEnumerator LateGameStress_EverythingUnlocked() => Run(EditionKind.Full, "PC", "full", lockBudget: true);

        /// <summary>The browser demo at its cap: everything the demo sells, the Browser quality level (measured, not locked:
        /// the browser's own floor is the WebGL bench's).</summary>
        [UnityTest, Explicit("Performance run; minutes long")]
        public IEnumerator LateGameStress_DemoCap() => Run(EditionKind.Demo, "Browser", "demo", lockBudget: false);

        static IEnumerator Run(EditionKind edition, string qualityName, string tag, bool lockBudget)
        {
            s_fed = 0; s_checks = 0; s_working.Clear(); s_feedLoot = null; s_powers = null; s_recrew = 0;
            bool mcpWas = PauseMcpBridge();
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

            // Buy everything: rich wallet, buy whatever is buyable until nothing more is (shared with the browser bench).
            var setup = new LateGameSetup.Result();
            int bought = LateGameSetup.BuyEverything(s, setup);
            log.AppendLine($"edition {edition}, quality {QualitySettings.names[QualitySettings.GetQualityLevel()]} (asked {qualityName} = {q} of [{string.Join(", ", QualitySettings.names)}]), " +
                           $"pipeline {GraphicsSettings.currentRenderPipeline?.name}");
            log.AppendLine($"upgrades bought: {bought} of {s.Config.upgrades.Length} ({setup.BuyMs} ms incl. fence rebuilds)");
            // The smelter: GS_STRESS_NO_SMELTER=1 turns it off (a baseline run); otherwise it is built (both editions sell Build the Smelter, so buying everything built it already; the add is a guard).
            bool noSmelter = System.Environment.GetEnvironmentVariable("GS_STRESS_NO_SMELTER") == "1";
            if (noSmelter) tag += "_nosmelter";
            if (noSmelter) s.Stats.AddModifier(new StatModifier(StatId.SmelterBuilt, StatOp.Add, -1000, s));
            else if (s.Stats.GetInt(StatId.SmelterBuilt) < 1) s.Stats.AddModifier(new StatModifier(StatId.SmelterBuilt, StatOp.Add, 1, s));
            log.AppendLine($"smelter: {(noSmelter ? "off (baseline)" : "built")}, stoker {s.Stats.GetInt(StatId.SmelterStoker) >= 1}, bellows speed x{s.Stats.Get(StatId.SmeltSpeed):0.00}, crucibles {s.Stats.GetInt(StatId.SmelterCrucibles)}");
            // The Coffin Bench (Coffin Contract, Task 9): the full game sells it, so buying everything built it, hired the
            // carpenters and bought Bench Supply; the stress views keep its table fed (FeedBench) so carpenters craft and
            // crates drop for the haulers all through the measurement. The demo sells none of it.
            if (edition == EditionKind.Full && s.Stats.GetInt(StatId.CoffinBenchBuilt) < 1)
                s.Stats.AddModifier(new StatModifier(StatId.CoffinBenchBuilt, StatOp.Add, 1, s));
            int contractAtStart = (int)s.Contract;
            log.AppendLine($"coffin bench: built {s.Stats.GetInt(StatId.CoffinBenchBuilt) >= 1}, carpenters (raised after nightfall, counted below), spots {s.Stats.GetInt(StatId.CoffinSpots)}, " +
                           $"coffins a craft {s.Stats.GetInt(StatId.CoffinsPerCraft)}, craft speed x{s.Stats.Get(StatId.CraftSpeed):0.00}, bench supply {s.Stats.GetInt(StatId.BenchSupply) >= 1}");
            // A long night so overtime never clears the graves during the run.
            LateGameSetup.LongNight(s);

            // Start the night, raise the late crew, dig out every other grave and break every other tree, cross and
            // ore vein, and let the loot land.
            yield return LateGameSetup.NightWithLoot(night, setup);
            log.AppendLine($"BeginNight (generate, NavMesh bake, spawn): {setup.BeginNightMs} ms");
            int dug = setup.Dug, broken = setup.Broken;

            int minions = Object.FindObjectsByType<MinionBrain>(FindObjectsSortMode.None).Length;
            int agents = Object.FindObjectsByType<NavMeshAgent>(FindObjectsSortMode.None).Length;
            log.AppendLine($"graves {Grave.All.Count} (dug out {dug}), breakables {WorkRegistry.Breakables.Count} (broke {broken}), loose loot {LootPickup.Loose.Count}, minions {minions} (late crew raised {setup.Raised}, agents {agents})");
            var map = Object.FindFirstObjectByType<DistrictMap>();
            if (map != null) log.AppendLine($"districts open: {map.Placements.Count(p => p != null && map.IsOpen(new Core.Map.Cell(p.cell.x, p.cell.y)))} of {map.Placements.Count}");
            log.AppendLine($"renderers active: {Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None).Count(r => r.enabled && r.gameObject.activeInHierarchy)}");
            log.AppendLine();

            // True frame cost (ruling 1): no vsync, no frame cap.
            int vsyncWas = QualitySettings.vSyncCount, targetWas = Application.targetFrameRate;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            s_samples.Clear();
            var views = LateGameSetup.Views();
            log.AppendLine("view | warm-up+measured | frame ms p50 / p95 / p99 / max (whole frame: player loop, editor loop, our render; after the warm-up) | warm-up max | " +
                           "unscaledDeltaTime p50/p95/p99/max | main thread (ProfilerRecorder) | FrameTimingManager cpu main / gpu | draw calls | setpass | tris | GC | render | in view");
            mcpWas |= PauseMcpBridge(); // again: entering Play mode may have restarted it
            Application.logMessageReceivedThreaded += WatchEditorNoise;
            foreach (var v in views)
            {
                player.Teleport(v.pos, Quaternion.LookRotation(v.look));
                // The one tolerance (Review Focus 4): a view measured while the editor's MCP bridge validated a client
                // (it logs from Unity.AI.MCP while it reads executables: GB of garbage, 0.4-1.5 s frames) is measured
                // again, up to MaxNoiseRetries times, and the retry is logged. Nothing of the game's can trigger it, so
                // a real spike still fails on the first pass.
                for (int attempt = 0; ; attempt++)
                {
                    s_noise = 0;
                    yield return Measure(v.name, WarmupFrames, MeasuredFrames, log, player.Camera);
                    // The bridge logs after it has read the executable: give a late log 60 frames to arrive.
                    for (int i = 0; i < 60 && s_noise == 0; i++) yield return null;
                    if (s_noise == 0 || attempt >= MaxNoiseRetries) break;
                    log.AppendLine($"  ({v.name}: the editor's MCP bridge logged {s_noise} client checks during it; measured again)");
                    s_samples.RemoveAt(s_samples.Count - 1);
                    player.Teleport(v.pos, Quaternion.LookRotation(v.look));
                }
                Shot(player.Camera, Path.Combine(dir, $"lategame_{tag}_{v.name}.png"));
            }
            // The powers in use (final review I1, 2026-12-05), a fourth view in the lock: from the stair top, after the
            // warm-up, each spectral tool cast at full charge on fresh targets (its whole MaxTargets of ghost tools), Raise
            // Dead cast through Raise to the cap (the climb-out and pit glows), then the Grasp held for the rest
            // (LateGameSetup.UsePowers). Measured again, like the other views, if the editor's MCP bridge logged.
            if (lockBudget || tag.StartsWith("demo"))
            {
                var pv = views[0];
                var bones = LateGameSetup.FindLoot("Loot_Bones");
                for (int attempt = 0; ; attempt++)
                {
                    player.Teleport(pv.pos, Quaternion.LookRotation(pv.look));
                    s_noise = 0;
                    var powers = new LateGameSetup.PowersReport();
                    yield return MeasureWith(LateGameSetup.UsePowers(s, WarmupFrames, MeasuredFrames - 5, powers, bones),
                        Measure("powers_in_use (" + pv.name + ")", WarmupFrames, MeasuredFrames, log, player.Camera));
                    for (int i = 0; i < 60 && s_noise == 0; i++) yield return null;
                    log.AppendLine("  (powers: " + powers + ")");
                    s_powers = powers;
                    if (s_noise == 0 || attempt >= MaxNoiseRetries) break;
                    log.AppendLine($"  (powers_in_use: the editor's MCP bridge logged {s_noise} client checks during it; measured again)");
                    s_samples.RemoveAt(s_samples.Count - 1);
                }
                Shot(player.Camera, Path.Combine(dir, $"lategame_{tag}_powers_in_use.png"));
            }
            // Nightfall in the late game (coordinator's ruling, Task 4: the floor includes it). The timer runs out
            // (graves banished, the NavMesh rebaked; not locked: reported), the player clocks off and comes back up the
            // stairs: a second, warm nightfall (the first one, at set-up, also JIT-compiles the code). Measured from the
            // BeginNight call, every frame until the night is ready and 60 after, with no warm-up.
            s_nightfallReady = false;
            if (lockBudget || tag.StartsWith("demo"))
            {
                player.Teleport(views[0].pos, Quaternion.LookRotation(views[0].look));
                for (int i = 0; i < 30; i++) yield return null;
                if (s.Clock.Phase == Core.Night.NightPhase.Running) s.Clock.Tick(s.Clock.Remaining + 1f);
                yield return Measure("overtime (reported, not locked)", 0, 150, log, player.Camera, feed: false);
                s_samples.RemoveAt(s_samples.Count - 1);
                night.EndNight();
                night.ContinueToDay();
                for (int i = 0; i < 30; i++) yield return null;
                player.Teleport(views[0].pos, Quaternion.LookRotation(views[0].look));
                int readyAt = -1, frameNo = 0;
                void OnReady() => readyAt = frameNo;
                night.NightReady += OnReady;
                for (int attempt = 0; ; attempt++)
                {
                    s_noise = 0;
                    var countFrames = CountFrames(() => frameNo++);
                    // The late crew rises again once the second night has started (final review I1: Raise Dead retired the
                    // nightly crew, so the second night had no minions and the window was lighter than its baselines).
                    var recrew = new LateGameSetup.Result();
                    var raiseAgain = LateGameSetup.RaiseLateCrewWhenStarted(night, s, recrew);
                    yield return MeasureWith(Together(countFrames, raiseAgain), Measure("nightfall (second night)", 0, NightfallFrames, log, player.Camera, () => night.BeginNight(), feed: false));
                    while (raiseAgain.MoveNext()) yield return null; // the rest of the crew, if the window ended first
                    log.AppendLine($"  (second night: the late crew raised again, {recrew.Raised} minions)");
                    s_recrew = recrew.Raised;
                    if (s_noise == 0 || attempt >= MaxNoiseRetries || !night.IsNightReady) break;
                    // Editor noise during it: clock off again and fall again.
                    log.AppendLine($"  (nightfall: the editor's MCP bridge logged {s_noise} client checks during it; measured again)");
                    s_samples.RemoveAt(s_samples.Count - 1);
                    s.Clock.Tick(s.Clock.Remaining + 1f);
                    for (int i = 0; i < 120; i++) yield return null;
                    night.EndNight();
                    night.ContinueToDay();
                    for (int i = 0; i < 30; i++) yield return null;
                    readyAt = -1; frameNo = 0;
                }
                night.NightReady -= OnReady;
                s_nightfallReady = night.IsNightReady;
                log.AppendLine($"  (nightfall ready after {readyAt} frames)");
            }
            Application.logMessageReceivedThreaded -= WatchEditorNoise;
            QualitySettings.vSyncCount = vsyncWas;
            Application.targetFrameRate = targetWas;
            var all = new List<double>();
            foreach (var sv in s_samples) if (!sv.Name.StartsWith("nightfall")) all.AddRange(sv.FrameMs.Skip(sv.Warmup));
            var (a50, a95, a99, aMax) = Core.Perf.FrameBudget.Summary(all);
            var allGc = s_samples.SelectMany(sv => sv.GcKb).ToList();
            log.AppendLine($"all views after the warm-up: frame ms p50 {a50:0.00} p95 {a95:0.00} p99 {a99:0.00} max {aMax:0.00}; GC KB/frame avg {(allGc.Count > 0 ? allGc.Average() : 0):0.00} max {(allGc.Count > 0 ? allGc.Max() : 0):0.0}");
            log.AppendLine();
            yield return Breakdown(player.Camera, log);
            log.AppendLine();
            log.AppendLine($"stations hand-fed {s_fed} items (every {FeedEveryFrames} frames: wood, ore, charcoal, an ingot, planks and nails, wherever a built station had room); contract shipped during the run {(int)s.Contract - contractAtStart}");
            foreach (var st in Station.All)
            {
                if (st == null) continue;
                s_working.TryGetValue(st.Def.id, out int w);
                log.AppendLine($"  {st.Def.id}: built {st.Built}, a job under way at {w} of {s_checks} checks, stock [{string.Join(" ", Enumerable.Range(0, st.Core.Recipe.inputs.Length).Select(k => st.Core.Units(k)))}]");
            }
            log.AppendLine($"crates lying about {CratesLoose(s)}, ingots lying about {IngotsLoose()}");
            log.AppendLine($"after the run: loose loot {LootPickup.Loose.Count}, power earned this night {s.Wallet.Get(Resource.Power):0}");
            log.AppendLine((mcpWas ? "The editor's MCP bridge was stopped for the run (its client validation is editor noise) and started again." : "The editor's MCP bridge was not running.") +
                           (System.Environment.GetEnvironmentVariable("UNITY_MCP_DISABLE_BATCH") is { Length: > 0 } ? " UNITY_MCP_DISABLE_BATCH is set." : " Set UNITY_MCP_DISABLE_BATCH=1 for batch perf runs (CLAUDE.md)."));
            log.AppendLine("Editor Play mode on this PC: the 60 fps lock reads the whole frame here; the Windows bench (ReleaseBuilds.BuildWindowsBench) is the player's own proof.");

            File.WriteAllText(Path.Combine(dir, $"lategame_{tag}.txt"), log.ToString());
            Debug.Log($"[LateGame {tag}]\n" + log);
            Time.captureDeltaTime = 0f;
            Edition.Current = before;
            QualitySettings.renderPipeline = pipelineBefore;
            ResumeMcpBridge(mcpWas);
            Assert.Greater(Grave.All.Count, 12, "late game has more than the starting yard's graves");
            if (edition == EditionKind.Full && !noSmelter) // the no-smelter baseline starves the press and the bench on purpose
            {
                // The whole chain: every station is built (buying everything built them) and had a job under way during the views.
                foreach (var id in new[] { "kiln", "smelter", "sawmill", "nailpress", "bench" })
                {
                    var st = Station.Find(id);
                    Assert.IsNotNull(st, $"a {id} station in the scene");
                    Assert.IsTrue(st.Built, $"the {id} is built");
                    s_working.TryGetValue(id, out int w);
                    Assert.Greater(w, 0, $"the {id} was fed and worked during the stress views");
                }
            }
            if (lockBudget)
            {
                // The 60 fps floor (spec Part D): every view, after its warm-up, and the late game's nightfall (no warm-up:
                // the transition is the point), p99 and max within 16.7 ms.
                Assert.IsTrue(s_nightfallReady, "the second nightfall was ready inside its measured frames");
                Assert.IsNotNull(s_powers, "the powers view ran");
                Assert.AreEqual(3, s_powers.ToolCasts, "each spectral tool was cast: " + s_powers);
                Assert.Greater(s_powers.ToolTargets, 3, "the casts took their targets: " + s_powers);
                Assert.Greater(s_powers.Raised, 0, "minions rose through Raise: " + s_powers);
                Assert.Greater(s_powers.GraspFrames, 30, "the Grasp was held: " + s_powers);
                Assert.Greater(s_recrew, 20, "the late crew rose again on the second night");
                var overBudget = s_samples.Select(sv => (sv.Name, why: Core.Perf.FrameBudget.Check(sv.FrameMs, sv.Warmup)))
                    .Where(x => x.why != null).Select(x => $"{x.Name}: {x.why}").ToList();
                Assert.IsEmpty(overBudget, "late full game over the 60 fps budget:\n" + string.Join("\n", overBudget));
            }
        }

        /// <summary>
        /// Where the frame goes (Task 4 method, batch mode, no live editor): the same late-game setup, then the editor's
        /// Profiler records 120 frames per view with allocation call stacks on; every GC.Alloc sample is credited to the
        /// marker path above it and the main thread's self time is summed per marker. Writes
        /// Review/perf/profile_full.txt (top allocators, top self time) and the capture as Review/perf/profile_full.raw
        /// (open it in the Profiler window). Explicit, like the stress run.
        /// </summary>
        const int ProfileFrames = 300;

        [UnityTest, Explicit("Profiler capture; minutes long")]
        public IEnumerator LateGameProfile_EverythingUnlocked()
        {
#if UNITY_EDITOR
            bool mcpWas = PauseMcpBridge();
            var before = Edition.Current;
            Edition.Current = EditionKind.Full;
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(Scene, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            var s = GameSession.Current;
            var night = Object.FindFirstObjectByType<NightController>();
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            Time.captureDeltaTime = Step;
            var setup = new LateGameSetup.Result();
            LateGameSetup.BuyEverything(s, setup);
            LateGameSetup.LongNight(s);
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            var dir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Review", "perf");
            Directory.CreateDirectory(dir);
            var rt = new RenderTexture(1600, 900, 24);
            var gcBy = new Dictionary<string, double>();
            var gcCount = new Dictionary<string, int>();
            var selfBy = new Dictionary<string, double>();
            int framesRead = 0;
            var spikes = new List<string>();
            var slow = new List<string>();
            var transitions = new List<string>();
            UnityEditorInternal.ProfilerDriver.ClearAllFrames();
            UnityEditorInternal.ProfilerDriver.profileEditor = false;
            UnityEngine.Profiling.Profiler.enableAllocationCallstacks = true;
            UnityEditorInternal.ProfilerDriver.enabled = true;
            // The night's two transitions are frames too: the night starting (graves, nodes, the bake, minions) ...
            void ReadTransition(string label, int from, double overMs = Core.Perf.FrameBudget.BudgetMs)
            {
                for (int f = Mathf.Max(from, UnityEditorInternal.ProfilerDriver.firstFrameIndex); f <= UnityEditorInternal.ProfilerDriver.lastFrameIndex; f++)
                {
                    var oneSelf = new Dictionary<string, double>();
                    var oneTotal = new Dictionary<string, double>();
                    double ms = ReadFrame(f, new Dictionary<string, double>(), new Dictionary<string, int>(), oneTotal, new Dictionary<string, double>(), oneSelf);
                    if (ms > overMs)
                        transitions.Add($"{label} frame {f}: {ms:0.0} ms: " + string.Join(" | ", oneSelf.OrderByDescending(k => k.Value).Take(10).Select(k => $"{k.Value:0.0} {k.Key}")));
                }
            }
            for (int i = 0; i < 5; i++) yield return null; // the profiler records from the frame after it is enabled
            {
                int from = UnityEditorInternal.ProfilerDriver.lastFrameIndex + 1;
                var e = LateGameSetup.NightWithLoot(night, setup);
                for (int k = 0; e.MoveNext(); k++)
                {
                    yield return e.Current;
                    if (k == 5) { ReadTransition("begin_night", from); from = int.MaxValue; }
                }
            }
            foreach (var v in LateGameSetup.Views())
            {
                player.Teleport(v.pos, Quaternion.LookRotation(v.look));
                int readFrom = int.MaxValue;
                for (int i = 0; i < WarmupFrames + ProfileFrames; i++)
                {
                    if (i % FeedEveryFrames == 0) FeedStations();
                    yield return null;
                    var prev = player.Camera.targetTexture; player.Camera.targetTexture = rt; player.Camera.Render(); player.Camera.targetTexture = prev;
                    if (i == WarmupFrames) readFrom = UnityEditorInternal.ProfilerDriver.lastFrameIndex + 1;
                    // Read in chunks of 100: the profiler keeps a ring of the last ~300 frames.
                    bool lastOne = i == WarmupFrames + ProfileFrames - 1;
                    if (!lastOne && (i <= WarmupFrames || (i - WarmupFrames) % 100 != 0)) continue;
                    int last = UnityEditorInternal.ProfilerDriver.lastFrameIndex;
                    for (int f = Mathf.Max(readFrom, UnityEditorInternal.ProfilerDriver.firstFrameIndex); f <= last; f++)
                    {
                        var oneGc = new Dictionary<string, double>();
                        var oneSelf = new Dictionary<string, double>();
                        double frameMs = ReadFrame(f, gcBy, gcCount, selfBy, oneGc, oneSelf);
                        framesRead++;
                        double frameGc = oneGc.Values.Sum();
                        if (frameGc > 64 * 1024)
                            spikes.Add($"{v.name} frame {f}: {frameGc / 1024.0:0} KB: " + string.Join(" | ", oneGc.OrderByDescending(k => k.Value).Take(3).Select(k => $"{k.Value / 1024.0:0} KB {k.Key}")));
                        if (frameMs > Core.Perf.FrameBudget.BudgetMs)
                            slow.Add($"{v.name} frame {f}: {frameMs:0.0} ms: " + string.Join(" | ", oneSelf.OrderByDescending(k => k.Value).Take(6).Select(k => $"{k.Value:0.0} {k.Key}")));
                    }
                    readFrom = last + 1;
                }
            }
            // ... and the timer running out (graves and nodes banished, the NavMesh rebaked 0.7 s after the wave).
            {
                int from = UnityEditorInternal.ProfilerDriver.lastFrameIndex + 1;
                if (s.Clock.Phase == Core.Night.NightPhase.Running) s.Clock.Tick(s.Clock.Remaining + 1f);
                for (int i = 0; i < 120; i++)
                {
                    yield return null;
                    var prev = player.Camera.targetTexture; player.Camera.targetTexture = rt; player.Camera.Render(); player.Camera.targetTexture = prev;
                }
                ReadTransition("overtime", from);
            }
            // ... and a warm nightfall: clock off, the next night (what every late-game night start costs).
            {
                night.EndNight();
                night.ContinueToDay();
                for (int i = 0; i < 10; i++) yield return null;
                int from = UnityEditorInternal.ProfilerDriver.lastFrameIndex + 1;
                night.BeginNight();
                yield return night.UntilNightReady();
                for (int i = 0; i < 80; i++) yield return null; // the summons finish in here (nightfall raises no crew now; the minions come from Raise Dead)
                ReadTransition("begin_night_2", from, 6.0);
            }
            UnityEditorInternal.ProfilerDriver.enabled = false;
            UnityEngine.Profiling.Profiler.enableAllocationCallstacks = false;
            UnityEditorInternal.ProfilerDriver.SaveProfile(Path.Combine(dir, "profile_full.raw"));
            Object.Destroy(rt);
            var log = new StringBuilder();
            log.AppendLine($"frames read {framesRead} (main thread, 3 views x {ProfileFrames} after a {WarmupFrames}-frame warm-up); graves {Grave.All.Count}, loose loot {LootPickup.Loose.Count}");
            log.AppendLine();
            log.AppendLine("top allocators (GC.Alloc credited to the marker path above it): KB per frame | allocs per frame | path");
            foreach (var kv in gcBy.OrderByDescending(k => k.Value).Take(40))
                log.AppendLine($"  {kv.Value / 1024.0 / Mathf.Max(1, framesRead):0.000} | {gcCount[kv.Key] / (double)Mathf.Max(1, framesRead):0.00} | {kv.Key}");
            log.AppendLine();
            log.AppendLine($"frames allocating over 64 KB ({spikes.Count}):");
            foreach (var sp in spikes.Take(40)) log.AppendLine("  " + sp);
            log.AppendLine();
            log.AppendLine($"frames over 16.7 ms on the main thread, profiler on ({slow.Count}), top self times:");
            foreach (var sp in slow.Take(60)) log.AppendLine("  " + sp);
            log.AppendLine();
            log.AppendLine($"transition frames over 16.7 ms ({transitions.Count}), top self times:");
            foreach (var sp in transitions) log.AppendLine("  " + sp);
            log.AppendLine();
            log.AppendLine("top main-thread self time: ms per frame | marker");
            foreach (var kv in selfBy.OrderByDescending(k => k.Value).Take(50))
                log.AppendLine($"  {kv.Value / Mathf.Max(1, framesRead):0.000} | {kv.Key}");
            File.WriteAllText(Path.Combine(dir, "profile_full.txt"), log.ToString());
            Debug.Log("[LateGame profile]\n" + log);
            Time.captureDeltaTime = 0f;
            Edition.Current = before;
            ResumeMcpBridge(mcpWas);
            Assert.Greater(framesRead, 0, "the profiler recorded no frames");
#else
            yield break;
#endif
        }

#if UNITY_EDITOR
        /// <summary>Adds one profiled frame's main thread to the totals; returns its time in ms.</summary>
        static double ReadFrame(int frame, Dictionary<string, double> gcBy, Dictionary<string, int> gcCount, Dictionary<string, double> selfBy,
                                Dictionary<string, double> frameGc, Dictionary<string, double> frameSelf)
        {
            using (var view = UnityEditorInternal.ProfilerDriver.GetHierarchyFrameDataView(frame, 0,
                       UnityEditor.Profiling.HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName,
                       UnityEditor.Profiling.HierarchyFrameDataView.columnGcMemory, false))
            {
                if (view == null || !view.valid) return 0;
                var kids = new List<int>();
                void Walk(int id, string path, int depth)
                {
                    kids.Clear();
                    view.GetItemChildren(id, kids);
                    var mine = kids.ToArray();
                    foreach (var c in mine)
                    {
                        string name = view.GetItemName(c);
                        float self = view.GetItemColumnDataAsFloat(c, UnityEditor.Profiling.HierarchyFrameDataView.columnSelfTime);
                        if (self > 0)
                        {
                            selfBy[name] = (selfBy.TryGetValue(name, out var t) ? t : 0) + self;
                            frameSelf[name] = (frameSelf.TryGetValue(name, out var ft) ? ft : 0) + self;
                        }
                        if (name == "GC.Alloc")
                        {
                            float bytes = view.GetItemColumnDataAsFloat(c, UnityEditor.Profiling.HierarchyFrameDataView.columnGcMemory);
                            float calls = view.GetItemColumnDataAsFloat(c, UnityEditor.Profiling.HierarchyFrameDataView.columnCalls);
                            gcBy[path] = (gcBy.TryGetValue(path, out var b) ? b : 0) + bytes;
                            frameGc[path] = (frameGc.TryGetValue(path, out var fb) ? fb : 0) + bytes;
                            gcCount[path] = (gcCount.TryGetValue(path, out var n) ? n : 0) + (int)calls;
                            continue;
                        }
                        float gcHere = view.GetItemColumnDataAsFloat(c, UnityEditor.Profiling.HierarchyFrameDataView.columnGcMemory);
                        float total = view.GetItemColumnDataAsFloat(c, UnityEditor.Profiling.HierarchyFrameDataView.columnTotalTime);
                        // Our own phase markers (GS.*: nightfall's parts) by their whole time, not their self time.
                        if (name.StartsWith("GS.")) frameSelf["[total] " + name] = (frameSelf.TryGetValue("[total] " + name, out var tt) ? tt : 0) + total;
                        // Only descend where there is garbage or real time: keeps the walk cheap on a 6,000-draw frame.
                        if ((gcHere > 0 || total > 0.05f) && depth < 40) Walk(c, path.Length == 0 ? name : path + " > " + name, depth + 1);
                    }
                }
                Walk(view.GetRootItemID(), "", 0);
                return view.frameTimeMs;
            }
        }
#endif

        /// <summary>
        /// Editor noise, found in the Task 4 baseline (2026-11-21): the Unity AI Assistant's MCP bridge (com.unity.ai.assistant)
        /// also runs in a batch editor, and every MCP client on this PC that connects to it (Claude Code sessions, Cursor)
        /// is validated by reading and signature-checking its executable on a worker thread: up to 2.2 GB of garbage in
        /// one frame and 0.7-1.5 s frames, nothing to do with the game. The measurement stops the bridge while it runs
        /// (UnityMCPBridge.Stop does not change its settings) and starts it again afterwards; batch runs can also set
        /// UNITY_MCP_DISABLE_BATCH=1 so it never starts. Returns true if it was running.
        /// </summary>
        static bool PauseMcpBridge()
        {
#if UNITY_EDITOR
            var t = System.Type.GetType("Unity.AI.MCP.Editor.UnityMCPBridge, Unity.AI.MCP.Editor");
            if (t == null) return false;
            bool running = t.GetProperty("IsRunning")?.GetValue(null) is bool b && b;
            if (running) t.GetMethod("Stop")?.Invoke(null, null);
            return running;
#else
            return false;
#endif
        }

        static void ResumeMcpBridge(bool wasRunning)
        {
#if UNITY_EDITOR
            if (!wasRunning) return;
            System.Type.GetType("Unity.AI.MCP.Editor.UnityMCPBridge, Unity.AI.MCP.Editor")?.GetMethod("Start")?.Invoke(null, null);
#endif
        }

        const int MaxNoiseRetries = 2;
        /// <summary>Frames measured from the nightfall call (it is ready in about 20; at 1/30 s a frame that is 4 s of game time).</summary>
        const int NightfallFrames = 120;
        static bool s_nightfallReady;

        /// <summary>Runs <paramref name="body"/> and, every frame alongside it, <paramref name="each"/>.</summary>
        static IEnumerator MeasureWith(IEnumerator each, IEnumerator body)
        {
            while (body.MoveNext())
            {
                each.MoveNext();
                yield return body.Current;
            }
        }

        /// <summary>Steps both, one frame each per frame (for <see cref="MeasureWith"/>); ends when both have.</summary>
        static IEnumerator Together(IEnumerator a, IEnumerator b)
        {
            bool aa = true, bb = true;
            while (aa || bb)
            {
                if (aa) aa = a.MoveNext();
                if (bb) bb = b.MoveNext();
                yield return null;
            }
        }

        static LateGameSetup.PowersReport s_powers;
        static int s_recrew;

        static IEnumerator CountFrames(System.Action tick)
        {
            while (true) { tick(); yield return null; }
        }
        static volatile int s_noise;

        static void WatchEditorNoise(string message, string stack, LogType type)
        {
            if ((message != null && (message.Contains("Windows signature") || message.Contains("collect process info"))) ||
                (stack != null && stack.Contains("Unity.AI.MCP"))) s_noise++;
        }

        static int s_fed, s_checks;
        static readonly Dictionary<string, int> s_working = new Dictionary<string, int>();
        static LateGameSetup.FeedLoot s_feedLoot;
        const int FeedEveryFrames = 45; // 1.5 s at the stress test's 1/30 s step

        /// <summary>
        /// Keeps every built station busy the way a player would (<see cref="LateGameSetup.FeedStations"/>: wood on the kiln
        /// and sawmill, ore and charcoal on the smelter, an ingot on the press, planks and nails on the bench; the haulers
        /// feed them too, on top of this), and notes which stations had a job under way since the last feed.
        /// </summary>
        static void FeedStations()
        {
            s_feedLoot ??= LateGameSetup.FindFeedLoot();
            s_checks++;
            foreach (var st in Station.All)
            {
                if (st == null || !st.Built || st.Core == null) continue;
                for (int slot = 0; slot < st.Core.Slots; slot++)
                    if (st.Core.SlotProgress(slot) > 0f)
                    {
                        s_working.TryGetValue(st.Def.id, out int w);
                        s_working[st.Def.id] = w + 1;
                        break;
                    }
            }
            s_fed += LateGameSetup.FeedStations(s_feedLoot);
        }

        static int CratesLoose(GameSession s) =>
            LootPickup.Loose.Count(p => p != null && p.Item.Def != null && p.Item.Def == s.Config.coffinCrate);

        static int IngotsLoose() => LootPickup.Loose.Count(p => p != null && p.Item.Def != null && p.Item.Def.name == "Loot_IronIngot");

        /// <summary>
        /// The warm-up after each teleport, in frames, that the budget skips (spec Part D, Review Focus 4): the first
        /// frames after the camera jumps across the map bring in what it had never drawn (shader variants compiled by
        /// the editor, shadow and culling buffers grown). Walking never jumps like that. 30 frames = 1 s at 30 fps.
        /// </summary>
        public const int WarmupFrames = 30;

        /// <summary>Measured frames per view after the warm-up.</summary>
        public const int MeasuredFrames = 300;

        /// <summary>One view's samples, kept for the budget assert.</summary>
        sealed class ViewSamples
        {
            public string Name;
            public int Warmup;
            public readonly List<double> FrameMs = new List<double>();  // full frame, warm-up included
            public readonly List<double> CpuMs = new List<double>();    // FrameTimingManager main thread, where valid
            public readonly List<double> GpuMs = new List<double>();
            public readonly List<double> GcKb = new List<double>();
        }

        static readonly List<ViewSamples> s_samples = new List<ViewSamples>();

        /// <summary>A transition frame slower than this gets its markers printed.</summary>
        const double SlowTransitionMs = 10.0;

        /// <summary>The markers a transition window records per frame (ms, the frame's total for each).</summary>
        static readonly (ProfilerCategory cat, string name)[] TransitionMarkers =
        {
            (ProfilerCategory.Scripts, "GS.BeginNight.Generate"), (ProfilerCategory.Scripts, "GS.Generate.Districts"),
            (ProfilerCategory.Scripts, "GS.Generate.Bake"), (ProfilerCategory.Scripts, "GS.Generate.Summons"),
            (ProfilerCategory.Scripts, "GS.BeginNight.RestoreKept"), (ProfilerCategory.Scripts, "GS.BeginNight.Minions"),
            (ProfilerCategory.Scripts, "GS.BeginNight.Clock"), (ProfilerCategory.Scripts, "BehaviourUpdate"),
            (ProfilerCategory.Scripts, "CoroutinesDelayedCalls"), (ProfilerCategory.Internal, "Destroy"),
            (ProfilerCategory.Internal, "GC.Collect"), (ProfilerCategory.Scripts, "LateBehaviourUpdate"),
            (ProfilerCategory.Internal, "PreLateUpdate.DirectorUpdateAnimationBegin"), (ProfilerCategory.Internal, "PreLateUpdate.DirectorUpdateAnimationEnd"),
            (ProfilerCategory.Ai, "NavMeshManager"), (ProfilerCategory.Physics, "Physics.Simulate"),
            (ProfilerCategory.Internal, "EditorLoop"), (ProfilerCategory.Internal, "GetComponentNullErrorMessage"),
            (ProfilerCategory.Internal, "PlayerLoop"), (ProfilerCategory.Internal, "Update.ScriptRunBehaviourUpdate"),
            (ProfilerCategory.Internal, "Update.ScriptRunDelayedDynamicFrameRate"), (ProfilerCategory.Internal, "FixedUpdate.PhysicsFixedUpdate"),
            (ProfilerCategory.Internal, "PreLateUpdate.ScriptRunBehaviourLateUpdate"), (ProfilerCategory.Internal, "PostLateUpdate.FinishFrameRendering"),
            (ProfilerCategory.Internal, "PostLateUpdate.UpdateAllRenderers"), (ProfilerCategory.Internal, "PostLateUpdate.UpdateAllSkinnedMeshes"),
            (ProfilerCategory.Internal, "PreUpdate.AIUpdatePostScript"), (ProfilerCategory.Internal, "PreLateUpdate.AIUpdatePostScript"),
            (ProfilerCategory.Internal, "EarlyUpdate.UpdatePreloading"), (ProfilerCategory.Internal, "PostLateUpdate.UpdateCustomRenderTextures"),
            (ProfilerCategory.Internal, "PreLateUpdate.ParticleSystemBeginUpdateAll"), (ProfilerCategory.Internal, "PostLateUpdate.ParticleSystemEndUpdateAll"),
            (ProfilerCategory.Internal, "PostLateUpdate.UpdateRectTransform"), (ProfilerCategory.Internal, "PostLateUpdate.PlayerUpdateCanvases"),
            (ProfilerCategory.Internal, "PreLateUpdate.UIElementsUpdatePanels"), (ProfilerCategory.Internal, "PostLateUpdate.UIElementsRepaintPanels"),
            (ProfilerCategory.Internal, "FixedUpdate.ScriptRunBehaviourFixedUpdate"), (ProfilerCategory.Internal, "Initialization.PlayerUpdateTime"),
            (ProfilerCategory.Internal, "EarlyUpdate.PhysicsResetInterpFrameUpdate"), (ProfilerCategory.Internal, "PreUpdate.PhysicsUpdate"),
            (ProfilerCategory.Internal, "PostLateUpdate.UpdateAudio"),
            (ProfilerCategory.Internal, "Gfx.WaitForPresentOnGfxThread"), (ProfilerCategory.Internal, "NavMesh.AddTile"),
        };

        static IEnumerator Measure(string name, int warmup, int frames, StringBuilder log, Camera cam, System.Action atStart = null, bool feed = true)
        {
            // Batch mode runs no player-loop rendering, so render the player camera ourselves each frame (the CPU side
            // of culling and submitting) and count what is in view. A frame is timed from one frame's end of our render
            // to the next one's (a continuous stopwatch, lapped once a frame), so it holds the whole player loop, the
            // editor's own loop and the camera render: the true cost of a frame here (ruling 1). GPU time comes from
            // FrameTimingManager where the platform reports it.
            var rt = new RenderTexture(1600, 900, 24);
            var renderMs = new List<double>(frames);
            var rsw = new Stopwatch();
            var (inView, triView) = InView(cam);
            int total = warmup + frames;
            var main = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", total);
            var draws = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count", total);
            var setpass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count", total);
            var tris = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count", total);
            var gc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", total);
            var v = new ViewSamples { Name = name, Warmup = warmup };
            // A transition window (no warm-up) also records where each frame went (piece 3 fix wave, I2: the second
            // nightfall's frame-13 spike), printed for every frame over SlowTransitionMs.
            var marks = warmup == 0 ? new ProfilerRecorder[TransitionMarkers.Length] : null;
            var markMs = warmup == 0 ? new double[TransitionMarkers.Length, total] : null;
            var frameRenderMs = new double[total];
            if (marks != null)
                for (int k = 0; k < marks.Length; k++)
                    marks[k] = ProfilerRecorder.StartNew(TransitionMarkers[k].cat, TransitionMarkers[k].name, total);
            var unscaled = new List<double>(total);
            var mainMs = new List<double>(total);
            var timing = new FrameTiming[1];
            long drawSum = 0, setSum = 0, triSum = 0;
            int samples = 0, gcFrames = 0;
            bool spike = System.Environment.GetEnvironmentVariable("GS_STRESS_INJECT_SPIKE") == "1";
            var sw = Stopwatch.StartNew();
            atStart?.Invoke(); // a transition's own call (nightfall) lands in the first measured frame
            for (int i = 0; i < total; i++)
            {
                if (feed && i % FeedEveryFrames == 0) FeedStations();
                yield return null;
                if (cam != null)
                {
                    var prev = cam.targetTexture;
                    cam.targetTexture = rt;
                    rsw.Restart();
                    cam.Render();
                    frameRenderMs[i] = rsw.Elapsed.TotalMilliseconds;
                    if (i >= warmup) renderMs.Add(rsw.Elapsed.TotalMilliseconds);
                    cam.targetTexture = prev;
                }
                // The lock's self-check (GS_STRESS_INJECT_SPIKE=1): one known 25 ms stall mid-run must fail the test.
                // Fix round 1 (M-1): and, in a transition window (no warm-up), at frame 5: inside the staged nightfall.
                if (spike && (i == warmup + frames / 2 || (warmup == 0 && i == 5))) System.Threading.Thread.Sleep(25);
                v.FrameMs.Add(sw.Elapsed.TotalMilliseconds);
                sw.Restart();
                unscaled.Add(Time.unscaledDeltaTime * 1000.0);
                if (marks != null)
                    for (int k = 0; k < marks.Length; k++) markMs[k, i] = marks[k].Valid ? marks[k].LastValue / 1e6 : -1;
                FrameTimingManager.CaptureFrameTimings();
                if (FrameTimingManager.GetLatestTimings(1, timing) > 0)
                {
                    if (timing[0].cpuMainThreadFrameTime > 0) v.CpuMs.Add(timing[0].cpuMainThreadFrameTime);
                    if (timing[0].gpuFrameTime > 0) v.GpuMs.Add(timing[0].gpuFrameTime);
                }
                if (i < warmup) continue;
                if (main.Valid && main.LastValue > 0) mainMs.Add(main.LastValue / 1e6);
                if (gc.Valid) { v.GcKb.Add(gc.LastValue / 1024.0); if (gc.LastValue > 0) gcFrames++; }
                if (draws.Valid) { drawSum += draws.LastValue; setSum += setpass.LastValue; triSum += tris.LastValue; samples++; }
            }
            main.Dispose(); draws.Dispose(); setpass.Dispose(); tris.Dispose(); gc.Dispose();
            if (marks != null)
            {
                foreach (var m in marks) m.Dispose();
                for (int i = 0; i < total; i++)
                {
                    // Every frame over the line, and nightfall frames 10-16 whatever they cost (the frame-13 spike's window).
                    if (v.FrameMs[i] <= SlowTransitionMs && !(name.StartsWith("nightfall") && i >= 10 && i <= 16)) continue;
                    var parts = new List<string> { $"render {frameRenderMs[i]:0.0}" };
                    for (int k = 0; k < marks.Length; k++)
                        if (markMs[k, i] >= 0.3) parts.Add($"{TransitionMarkers[k].name} {markMs[k, i]:0.0}");
                    log.AppendLine($"  {name} frame {i}: {v.FrameMs[i]:0.0} ms: " + string.Join(" | ", parts));
                }
            }
            Object.Destroy(rt);
            s_samples.Add(v);
            if (warmup == 0) log.AppendLine($"  {name}, frame by frame (ms): " + string.Join(" ", v.FrameMs.Take(40).Select(x => x.ToString("0.0"))));
            var over = Enumerable.Range(warmup, v.FrameMs.Count - warmup).Where(k => v.FrameMs[k] > Core.Perf.FrameBudget.BudgetMs).ToList();
            if (over.Count > 0) log.AppendLine($"  {name}: frames over 16.67 ms: " + string.Join(", ", over.Select(k => $"{k} ({v.FrameMs[k]:0.0})")));
            string P(List<double> l, int skip = 0)
            {
                if (l.Count - skip <= 0) return "-";
                var (a, b, c, d) = Core.Perf.FrameBudget.Summary(l, skip);
                return $"{a:0.0} / {b:0.0} / {c:0.0} / {d:0.0}";
            }
            int n = Mathf.Max(1, samples);
            double gcAvg = v.GcKb.Count > 0 ? v.GcKb.Average() : 0, gcMax = v.GcKb.Count > 0 ? v.GcKb.Max() : 0;
            log.AppendLine($"{name} | {warmup}+{frames} | {P(v.FrameMs, warmup)} | warm-up max {(warmup > 0 ? v.FrameMs.Take(warmup).Max() : 0):0.0} | unscaledDelta {P(unscaled, warmup)} | " +
                           $"main thread {P(mainMs)} | FTM cpu {P(v.CpuMs)} gpu {P(v.GpuMs)} | {drawSum / n} | {setSum / n} | {triSum / n} | " +
                           $"GC KB/frame avg {gcAvg:0.00} max {gcMax:0.0} ({gcFrames} of {frames} frames allocate) | render ms {P(renderMs)} | in view {inView} renderers, {triView / 1000}k tris");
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
            // These are shared assets: put back exactly what each had (ground materials keep the outline pass off,
            // SSAO stays off), or the measurement re-enables them on disk and brings the black pits back.
            var outlineWas = toon.Select(m => m.GetShaderPassEnabled("ToonOutline")).ToList();
            foreach (var m in toon) m.SetShaderPassEnabled("ToonOutline", false);
            yield return Sample("no toon outline");
            for (int i = 0; i < toon.Count; i++) toon[i].SetShaderPassEnabled("ToonOutline", outlineWas[i]);
            var activeWas = features.Select(f => f != null && f.isActive).ToList();
            foreach (var f in features) if (f != null) f.SetActive(false);
            yield return Sample("no renderer features");
            for (int i = 0; i < features.Count; i++) if (features[i] != null) features[i].SetActive(activeWas[i]);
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
