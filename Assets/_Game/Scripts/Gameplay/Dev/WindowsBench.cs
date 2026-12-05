#if GS_BENCH && UNITY_STANDALONE
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Perf;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Minions;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Progression;
using GraveyardShift.Gameplay.Smelting;
using Unity.Profiling;
using UnityEngine;

namespace GraveyardShift.Gameplay.Dev
{
    /// <summary>
    /// The Windows bench (Task 4, spec Part D: the 60 fps floor in the late full game, on this PC). Only in the bench
    /// build (ReleaseBuilds.BuildWindowsBench: the full game, not a Development build, plus GS_BENCH); the shipping
    /// builds never contain it. It always runs: sets up the late full game through LateGameSetup (everything bought, a
    /// long night, half the graves dug and half the breakables broken, the smelter fed like the stress test), turns
    /// vsync and the frame cap off (true frame cost), then for each of the stress test's three views measures
    /// <see cref="WarmupFrames"/> + <see cref="MeasuredFrames"/> frames: Time.unscaledDeltaTime, FrameTimingManager
    /// CPU (whole, main, render thread) and GPU times, GC allocated per frame, draw and SetPass calls. Last, it skips
    /// the night to overtime (graves banished, the NavMesh rebaked: the night's one big transition) and measures that.
    /// Writes bench_windows.txt next to the exe (the folder above TheGraveyardShift_Data), logs it, and quits.
    /// </summary>
    public sealed class WindowsBench : MonoBehaviour
    {
        /// <summary>Frames after each teleport the budget skips (same reasoning as the stress test's warm-up).</summary>
        public const int WarmupFrames = 60;
        public const int MeasuredFrames = 900;
        /// <summary>Frames measured from a transition's first frame (no warm-up: the transition is the point).</summary>
        public const int TransitionFrames = 300;
        const float FeedSeconds = 1.5f;
        const float GiveUpSeconds = 600f;

        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        ProfilerRecorder _draws, _setPass, _tris, _gc;
        readonly FrameTiming[] _timing = new FrameTiming[1];
        LateGameSetup.Result _setup;
        LootDef _ore, _branch;
        float _nextFeed;
        int _fed, _benchFed;
        System.Action _countFrames;
        NightController _night;
        readonly StringBuilder _out = new StringBuilder(8192);
        readonly StringBuilder _sb = new StringBuilder(256);
        readonly List<double> _allFrames = new List<double>(4096);

        sealed class Window
        {
            public string Name;
            public readonly List<double> Frame = new List<double>(1024), Cpu = new List<double>(1024), Main = new List<double>(1024),
                Render = new List<double>(1024), Gpu = new List<double>(1024), GcKb = new List<double>(1024);
            public long Draws, SetPass, Tris;
            public int Samples, GcFrames, Collections;
            // Per measured frame, aligned with Frame (fix round 1, I-3): FrameTimingManager's main / render thread (0 = none yet) and whether a GC collection ended in it.
            public readonly List<double> MainAt = new List<double>(1024), RenderAt = new List<double>(1024);
            public readonly List<bool> Collected = new List<bool>(1024);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            foreach (var a in System.Environment.GetCommandLineArgs()) if (a == "-nobench" || a == "-introbench") return; // -introbench: IntroBench runs instead
            var go = new GameObject("WindowsBench");
            DontDestroyOnLoad(go);
            go.AddComponent<WindowsBench>();
            // Title is build scene 0 in every build now. The bench plays the Graveyard scene directly: a request-less load
            // never saves, so the bench's everything-bought run can't overwrite a real save (it waits for a GameSession,
            // which the Title never makes).
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == "Title")
            {
                GraveyardShift.Gameplay.Save.RunRequest.Clear();
                UnityEngine.SceneManagement.SceneManager.LoadScene("Graveyard");
            }
        }

        void OnEnable()
        {
            _draws = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            _setPass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            _tris = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            _gc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
        }

        void OnDisable()
        {
            _draws.Dispose(); _setPass.Dispose(); _tris.Dispose(); _gc.Dispose();
        }

        void Start() => StartCoroutine(Run());

        void Update()
        {
            var nc = _night;
            if (_setup != null && nc != null && nc.IsNightReady && Time.unscaledTime >= _nextFeed)
            {
                _nextFeed = Time.unscaledTime + FeedSeconds;
                if (LateGameSetup.FeedSmelter(_ore, _branch)) _fed++;
                if (LateGameSetup.FeedBench(_branch, GameSession.Current != null ? GameSession.Current.Config.smelterIngot : null)) _benchFed++;
            }
            if (Time.realtimeSinceStartup > GiveUpSeconds) { Write("gave up after " + GiveUpSeconds + " s"); Quit(); }
        }

        /// <summary>
        /// Diagnostic switches (optimization pass, 2026-11-24: find what added the ~10 ms render-thread spikes since 11-22).
        /// -off-audio pauses every sound; -off-overlay disables the view model's overlay camera; -off-crypt hides the
        /// portal crypt; -off-transparent turns off every renderer drawn in the transparent queue (glow decals, washes,
        /// grime, particles); -off-particles stops every particle system. Returns the list applied, for the report.
        /// </summary>
        static string ApplyOffSwitches()
        {
            var args = new HashSet<string>(System.Environment.GetCommandLineArgs());
            var sb = new StringBuilder();
            if (args.Contains("-off-audio"))
            {
                AudioListener.pause = true;
                foreach (var a in FindObjectsByType<AudioSource>(FindObjectsInactive.Include, FindObjectsSortMode.None)) a.enabled = false;
                sb.Append(" audio");
            }
            if (args.Contains("-off-overlay"))
            {
                foreach (var c in FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    if (c.name == "ViewModelCamera") c.enabled = false;
                sb.Append(" overlay-camera");
            }
            if (args.Contains("-off-crypt"))
            {
                var crypt = GameObject.Find("PortalCrypt");
                if (crypt != null) crypt.SetActive(false);
                sb.Append(crypt != null ? " crypt" : " crypt(not found)");
            }
            if (args.Contains("-off-particles"))
            {
                foreach (var p in FindObjectsByType<ParticleSystem>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    p.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    if (p.TryGetComponent(out ParticleSystemRenderer pr)) pr.enabled = false;
                }
                sb.Append(" particles");
            }
            if (args.Contains("-off-ui"))
            {
                int n = 0;
                foreach (var d in FindObjectsByType<UnityEngine.UIElements.UIDocument>(FindObjectsInactive.Include, FindObjectsSortMode.None)) { d.enabled = false; n++; }
                sb.Append(" ui-documents(" + n + ")");
            }
            if (args.Contains("-off-tree"))
            {
                var tree = FindFirstObjectByType<GraveyardShift.UI.UpgradeTreeView>(FindObjectsInactive.Include);
                if (tree != null) tree.enabled = false;
                sb.Append(tree != null ? " tree-view" : " tree-view(not found)");
            }
            if (args.Contains("-off-transparent"))
            {
                int n = 0;
                foreach (var r in FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    var m = r.sharedMaterial;
                    if (m != null && m.renderQueue >= 2500) { r.enabled = false; n++; }
                }
                sb.Append(" transparent(" + n + ")");
            }
            return sb.ToString();
        }

        IEnumerator Run()
        {
            while (GameSession.Current == null || FindFirstObjectByType<NightController>() == null) yield return null;
            for (int i = 0; i < 10; i++) yield return null; // let every Start run
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            var s = GameSession.Current;
            var night = FindFirstObjectByType<NightController>();
            _night = night;
            var player = FindFirstObjectByType<FirstPersonMotor>();
            var spawner = FindFirstObjectByType<MinionSpawner>();
            _ore = LateGameSetup.FindLoot(SmelterIntake.OreAsset);
            _branch = LateGameSetup.FindLoot("Loot_DeadBranch");

            var setup = new LateGameSetup.Result();
            LateGameSetup.BuyEverything(s, setup);
            LateGameSetup.LongNight(s);
            yield return LateGameSetup.NightWithLoot(night, setup);
            _setup = setup;
            string off = ApplyOffSwitches();

            _out.AppendLine("The Graveyard Shift - Windows bench (GS_BENCH, non-development, full edition)");
            if (off.Length > 0) _out.AppendLine("diagnostic: turned off" + off);
            _out.AppendLine($"date {System.DateTime.Now:yyyy-MM-dd HH:mm}, {SystemInfo.processorType}, {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType}), " +
                            $"screen {Screen.width}x{Screen.height} {Screen.fullScreenMode} @ {Screen.currentResolution.refreshRateRatio.value:0} Hz, quality {QualitySettings.names[QualitySettings.GetQualityLevel()]}, " +
                            $"vSyncCount {QualitySettings.vSyncCount}, targetFrameRate {Application.targetFrameRate}");
            _out.AppendLine($"edition {Edition.Current}, bought {setup.Bought} of {s.Config.upgrades.Length} ({setup.BuyMs} ms), BeginNight {setup.BeginNightMs} ms, dug {setup.Dug}, broke {setup.Broken}");
            _out.AppendLine($"graves {Grave.All.Count}, loose loot {LootPickup.Loose.Count}, minions {(spawner != null ? spawner.Active.Count : -1)}, smelter built {Smelter.Active != null && Smelter.Active.Built}");
            _out.AppendLine($"GC per frame from {(_gc.Valid ? "ProfilerRecorder GC Allocated In Frame" : "GC.GetTotalMemory growth over the frame (no release counter)")}; FrameTimingManager {(FrameTimingManager.IsFeatureEnabled() ? "on" : "off")}; incremental GC {UnityEngine.Scripting.GarbageCollector.isIncremental}, slice {UnityEngine.Scripting.GarbageCollector.incrementalTimeSliceNanoseconds / 1e6:0.0} ms");
            _out.AppendLine($"warm-up {WarmupFrames} frames per view (skipped by the budget, its max shown), then {MeasuredFrames} measured");
            _out.AppendLine();
            _out.AppendLine("view | frame ms (unscaledDeltaTime) p50 / p95 / p99 / max | warm-up max | FTM cpu p50/p99/max | main p50/p99/max | render thread p50/p99/max | gpu p50/p99/max | GC KB/frame avg / max (frames allocating) | GC collections | draws | setpass | tris | budget");

            var views = LateGameSetup.Views();
            var results = new List<Window>();
            foreach (var v in views)
            {
                if (player != null) player.Teleport(v.pos, Quaternion.LookRotation(v.look));
                var w = new Window { Name = v.name };
                yield return Measure(w);
                results.Add(w);
            }

            // The powers in use (final review I1, 2026-12-05), in the budget line like the views: from the first view, after
            // the warm-up, each spectral tool cast at full charge, Raise Dead through Raise to the cap, then the Grasp held
            // (LateGameSetup.UsePowers, run beside the measurement).
            {
                if (player != null) player.Teleport(views[0].pos, Quaternion.LookRotation(views[0].look));
                var powers = new LateGameSetup.PowersReport();
                StartCoroutine(LateGameSetup.UsePowers(s, WarmupFrames, MeasuredFrames - 5, powers, LateGameSetup.FindLoot("Loot_Bones")));
                var pw = new Window { Name = "powers_in_use (" + views[0].name + ")" };
                yield return Measure(pw);
                results.Add(pw);
                _out.AppendLine("(powers: " + powers + ")");
            }

            // Diagnostic (not in the budget line): the first view again with the IMGUI HUD switched off, to see the
            // HUD's own share of the garbage per frame.
            var hud = FindFirstObjectByType<UI.GreyboxHud>();
            if (hud != null)
            {
                if (player != null) player.Teleport(views[0].pos, Quaternion.LookRotation(views[0].look));
                hud.enabled = false;
                var nh = new Window { Name = "stairtop_north, HUD off (diagnostic)" };
                yield return Measure(nh, warmup: 30, frames: 600, inBudget: false);
                hud.enabled = true;
            }

            // The night's transitions, measured apart (not in the views' budget line): the timer running out (graves and
            // nodes banished, the NavMesh rebaked 0.7 s after the wave), then a whole second night: clock-off, the next
            // nightfall (graves, nodes, the bake, minions) and its overtime. The first overtime of a session is cold
            // (Mono JIT of its code, the prompt's font glyphs); the late game's are warm, like the second ones here.
            if (player != null) player.Teleport(views[0].pos, Quaternion.LookRotation(views[0].look));
            for (int i = 0; i < WarmupFrames; i++) yield return null;
            if (s.Clock.Phase == NightPhase.Running) s.Clock.Tick(s.Clock.Remaining + 1f);
            var ot = new Window { Name = "overtime_first (cold)" };
            yield return Measure(ot, warmup: 0, frames: TransitionFrames);
            for (float t0 = Time.time; Time.time - t0 < 3f;) yield return null; // the rebake
            night.EndNight();
            night.ContinueToDay();
            for (int i = 0; i < 30; i++) yield return null;
            // The second nightfall, spread over frames behind NightController.IsNightReady: its first sample is the frame
            // BeginNight is called in (Measure's first sample is that frame's unscaledDeltaTime).
            int readyAt = -1, frameNo = 0;
            void OnReady() => readyAt = frameNo;
            night.NightReady += OnReady;
            _countFrames = () => frameNo++;
            night.BeginNight();
            // The late crew rises again once the second night has started (final review I1: Raise Dead retired the nightly
            // crew, so the second night's windows had no minions and were lighter than the earlier baselines).
            var recrew = new LateGameSetup.Result();
            StartCoroutine(LateGameSetup.RaiseLateCrewWhenStarted(night, s, recrew));
            var ns = new Window { Name = "nightfall (second night)" };
            yield return Measure(ns, warmup: 0, frames: TransitionFrames);
            _countFrames = null;
            night.NightReady -= OnReady;
            _out.AppendLine("(second nightfall: ready after " + readyAt + " frames; " + (night.IsNightReady ? "ready" : "NOT READY") +
                            "; the window also holds the stair top's " + NightController.OrientationSeconds + " s orientation countdown, " +
                            (night.IsNightStarted ? "over" : "still running") + " at its end)");
            for (float t0 = Time.time; Time.time - t0 < 2f;) yield return null;
            var again = new LateGameSetup.Result();
            LateGameSetup.BreakHalf(again);
            for (float t0 = Time.time; Time.time - t0 < 2f;) yield return null;
            _out.AppendLine($"(second night: graves {Grave.All.Count}, dug {again.Dug}, broke {again.Broken}, loose loot {LootPickup.Loose.Count}, late crew raised again {recrew.Raised})");
            if (s.Clock.Phase == NightPhase.Running) s.Clock.Tick(s.Clock.Remaining + 1f);
            var ot2 = new Window { Name = "overtime (second night)" };
            yield return Measure(ot2, warmup: 0, frames: TransitionFrames);


            var (p50, p95, p99, max) = FrameBudget.Summary(_allFrames);
            _out.AppendLine();
            _out.AppendLine($"all three views after the warm-up: p50 {p50:0.00} p95 {p95:0.00} p99 {p99:0.00} max {max:0.00} ms -> {(FrameBudget.Check(_allFrames, 0) ?? "within 16.67 ms")}");
            _out.AppendLine($"after the run: loose loot {LootPickup.Loose.Count}, smelter hand-fed {_fed} rounds, coffin bench hand-fed {_benchFed} rounds (built {GraveyardShift.Gameplay.Coffins.CoffinBench.Active != null && GraveyardShift.Gameplay.Coffins.CoffinBench.Active.Built}, contract {s.Contract})");
            Write(null);
            Quit();
        }

        IEnumerator Measure(Window w, int warmup = WarmupFrames, int frames = MeasuredFrames, bool inBudget = true)
        {
            double warmMax = 0;
            int collections = System.GC.CollectionCount(0);
            for (int i = 0; i < warmup + frames; i++)
            {
                long before = System.GC.GetTotalMemory(false);
                int gcBefore = System.GC.CollectionCount(0);
                yield return null;
                double ms = Time.unscaledDeltaTime * 1000.0;
                _countFrames?.Invoke();
                if (i < warmup) { if (ms > warmMax) warmMax = ms; continue; }
                w.Frame.Add(ms);
                w.Collected.Add(System.GC.CollectionCount(0) != gcBefore);
                double mainAt = 0, renderAt = 0;
                if (warmup > 0 && inBudget) _allFrames.Add(ms); // the views; transitions and diagnostics are reported on their own lines
                FrameTimingManager.CaptureFrameTimings();
                if (FrameTimingManager.GetLatestTimings(1, _timing) > 0)
                {
                    if (_timing[0].cpuFrameTime > 0) w.Cpu.Add(_timing[0].cpuFrameTime);
                    if (_timing[0].cpuMainThreadFrameTime > 0) w.Main.Add(_timing[0].cpuMainThreadFrameTime);
                    if (_timing[0].cpuRenderThreadFrameTime > 0) w.Render.Add(_timing[0].cpuRenderThreadFrameTime);
                    mainAt = _timing[0].cpuMainThreadFrameTime; renderAt = _timing[0].cpuRenderThreadFrameTime;
                    if (_timing[0].gpuFrameTime > 0) w.Gpu.Add(_timing[0].gpuFrameTime);
                }
                w.MainAt.Add(mainAt); w.RenderAt.Add(renderAt);
                // A release player has no "GC Allocated In Frame" counter: the managed heap's growth over the frame stands in (a frame that collects shrinks it and counts 0; the collections are counted apart).
                double kb = _gc.Valid ? _gc.LastValue / 1024.0 : System.Math.Max(0L, System.GC.GetTotalMemory(false) - before) / 1024.0;
                w.GcKb.Add(kb);
                if (kb > 0) w.GcFrames++;
                if (_draws.Valid && _draws.LastValue > 0)
                {
                    w.Draws += _draws.LastValue; w.SetPass += _setPass.Valid ? _setPass.LastValue : 0; w.Tris += _tris.Valid ? _tris.LastValue : 0; w.Samples++;
                }
            }
            w.Collections = System.GC.CollectionCount(0) - collections;
            // -raw: every measured frame of this window to bench_frames_<view>.csv (optimization pass: find the spikes' pattern).
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-raw") >= 0)
            {
                var csv = new StringBuilder("frame,ms,main,render\n");
                for (int k = 0; k < w.Frame.Count; k++)
                    csv.Append(k).Append(',').Append(w.Frame[k].ToString("0.000", Inv)).Append(',').Append(w.MainAt[k].ToString("0.000", Inv)).Append(',').Append(w.RenderAt[k].ToString("0.000", Inv)).Append('\n');
                string safe = w.Name.Split(' ')[0].Replace(',', '_');
                try { File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "bench_frames_" + safe + ".csv"), csv.ToString()); } catch { }
            }
            int n = Mathf.Max(1, w.Samples);
            double gcSum = 0, gcMax = 0;
            foreach (var k in w.GcKb) { gcSum += k; if (k > gcMax) gcMax = k; }
            string budget = FrameBudget.Check(w.Frame, 0) ?? "ok";
            _out.AppendLine($"{w.Name} | {P4(w.Frame)} | {warmMax.ToString("0.0", Inv)} | {P3(w.Cpu)} | {P3(w.Main)} | {P3(w.Render)} | {P3(w.Gpu)} | " +
                            $"{(gcSum / Mathf.Max(1, w.GcKb.Count)).ToString("0.000", Inv)} / {gcMax.ToString("0.0", Inv)} ({w.GcFrames} of {w.GcKb.Count}) | {w.Collections} | " +
                            $"{w.Draws / n} | {w.SetPass / n} | {w.Tris / n} | {budget}");
            // Fix round 1 (I-3): the worst frame, and what came with it. FrameTimingManager reports a frame a few frames
            // late, so its main and render thread times are shown for the worst frame and the four after it.
            int worst = 0;
            for (int k = 1; k < w.Frame.Count; k++) if (w.Frame[k] > w.Frame[worst]) worst = k;
            if (w.Frame.Count > 0)
            {
                _sb.Clear();
                _sb.Append("  worst frame ").Append(worst).Append(": ").Append(w.Frame[worst].ToString("0.00", Inv)).Append(" ms, GC collection ")
                   .Append(w.Collected[worst] ? "YES" : "no").Append(", GC KB ").Append(w.GcKb[worst].ToString("0.0", Inv)).Append("; FTM main/render, frames +0..+4:");
                for (int k = worst; k < Mathf.Min(worst + 5, w.Frame.Count); k++)
                    _sb.Append(' ').Append(w.MainAt[k].ToString("0.0", Inv)).Append('/').Append(w.RenderAt[k].ToString("0.0", Inv));
                int collectedFrames = 0; double collectedMax = 0;
                for (int k = 0; k < w.Frame.Count; k++) if (w.Collected[k]) { collectedFrames++; collectedMax = System.Math.Max(collectedMax, w.Frame[k]); }
                _sb.Append("; frames with a collection: ").Append(collectedFrames).Append(", their max ").Append(collectedMax.ToString("0.00", Inv)).Append(" ms");
                _out.AppendLine(_sb.ToString());
            }        }

        static string P4(List<double> l)
        {
            if (l.Count == 0) return "-";
            var (a, b, c, d) = FrameBudget.Summary(l);
            return string.Format(Inv, "{0:0.00} / {1:0.00} / {2:0.00} / {3:0.00}", a, b, c, d);
        }

        static string P3(List<double> l)
        {
            if (l.Count == 0) return "-";
            var (a, _, c, d) = FrameBudget.Summary(l);
            return string.Format(Inv, "{0:0.00}/{1:0.00}/{2:0.00}", a, c, d);
        }

        void Write(string note)
        {
            if (note != null) _out.AppendLine(note);
            string path = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "bench_windows.txt");
            try { File.WriteAllText(path, _out.ToString()); } catch (System.Exception e) { Debug.LogError("[Bench] could not write " + path + ": " + e.Message); }
            Debug.Log("[Bench] wrote " + path + "\n" + _out);
        }

        static void Quit()
        {
            Application.Quit();
        }
    }
}
#endif
