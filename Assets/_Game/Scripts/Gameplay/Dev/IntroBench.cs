#if GS_BENCH && UNITY_STANDALONE
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using GraveyardShift.Gameplay.Save;
using GraveyardShift.Intro;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GraveyardShift.Gameplay.Dev
{
    /// <summary>
    /// The intro + Night 0 frame log (intro/onboarding Task 12). Only in the bench build, and only with
    /// <c>-introbench</c> on the command line (WindowsBench stands down then). It starts a New Shift with the onboarding
    /// (seed 7) the way the title does, saving into a temp folder so a real save is never touched, plays the intro
    /// untouched (no skip), and logs every frame's unscaledDeltaTime and FrameTimingManager main/render/GPU times
    /// through the intro, the hand-off and the first seconds of Night 0. Vsync and the frame cap are off. Writes
    /// bench_intro.txt next to the exe and quits.
    /// </summary>
    public sealed class IntroBench : MonoBehaviour
    {
        const float AfterReadySeconds = 6f;
        const float GiveUpSeconds = 120f;
        const double Budget = 1000.0 / 60.0;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        struct Sample { public float T, IntroT; public double Ms, Main, Render, Gpu; public string Tag; }

        readonly List<Sample> _frames = new List<Sample>(8192);
        readonly FrameTiming[] _timing = new FrameTiming[1];
        float _t0, _activatedAt = -1f, _readyAt = -1f;

        public static bool Requested
        {
            get
            {
                foreach (var a in System.Environment.GetCommandLineArgs()) if (a == "-introbench") return true;
                return false;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!Requested) return;
            var go = new GameObject("IntroBench");
            DontDestroyOnLoad(go);
            go.AddComponent<IntroBench>();
        }

        IEnumerator Start()
        {
            var folder = Path.Combine(Path.GetTempPath(), "gs_introbench_" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            GraveyardShift.Core.Save.SaveStore.PathOverride = folder;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            yield return null;
            RunRequest.StartNew(7, onboard: true);
            SceneManager.LoadScene("Intro");
            yield return null;
            _t0 = Time.realtimeSinceStartup;
            NightController night = null;
            float readyFor = 0f;
            while (Time.realtimeSinceStartup - _t0 < GiveUpSeconds)
            {
                QualitySettings.vSyncCount = 0; // SettingsApplier re-applies the player's choice on scene load
                Application.targetFrameRate = -1;
                yield return null;
                var intro = IntroSequence.Active;
                string scene = SceneManager.GetActiveScene().name;
                if (night == null && scene == "Graveyard") night = FindFirstObjectByType<NightController>();
                if (_activatedAt < 0f && scene == "Graveyard") _activatedAt = Time.realtimeSinceStartup - _t0;
                bool ready = night != null && night.IsNightReady;
                if (ready && _readyAt < 0f) _readyAt = Time.realtimeSinceStartup - _t0;
                Record(intro != null ? intro.Time : -1f, scene, ready);
                if (ready && (readyFor += Time.unscaledDeltaTime) > AfterReadySeconds) break;
            }
            Write(folder);
            Application.Quit();
        }

        void Record(float introT, string scene, bool ready)
        {
            var s = new Sample { T = Time.realtimeSinceStartup - _t0, IntroT = introT, Ms = Time.unscaledDeltaTime * 1000.0 };
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, _timing) > 0)
            {
                s.Main = _timing[0].cpuMainThreadFrameTime;
                s.Render = _timing[0].cpuRenderThreadFrameTime;
                s.Gpu = _timing[0].gpuFrameTime;
            }
            if (scene == "Intro" || scene == "Title")
                s.Tag = introT < 0f ? "intro_load" : introT < IntroBeats.CutTime ? "intro_0_cut" : introT < IntroBeats.FlashStart ? "intro_cut_flash_async_load" : "intro_flash_end";
            else s.Tag = ready ? "night0_after_ready" : "night0_nightfall";
            _frames.Add(s);
        }

        void Write(string folder)
        {
            var sb = new StringBuilder(16384);
            sb.AppendLine("The Graveyard Shift - intro + Night 0 frame log (GS_BENCH, -introbench, non-development, full edition)");
            sb.AppendLine(string.Format(Inv, "date {0:yyyy-MM-dd HH:mm}, {1}, {2} ({3}), screen {4}x{5} {6}, quality {7}, vSyncCount {8}",
                System.DateTime.Now, SystemInfo.processorType, SystemInfo.graphicsDeviceName, SystemInfo.graphicsDeviceType,
                Screen.width, Screen.height, Screen.fullScreenMode, QualitySettings.names[QualitySettings.GetQualityLevel()], QualitySettings.vSyncCount));
            sb.AppendLine(string.Format(Inv, "frames {0}; Graveyard active at {1:F2} s; Night 0 ready at {2:F2} s (wall clock from the Intro load)", _frames.Count, _activatedAt, _readyAt));
            sb.AppendLine("window | frames | p50 / p95 / p99 / max ms | frames over 16.67 ms | worst: t s (intro t) main/render/gpu");
            foreach (var tag in new[] { "intro_load", "intro_0_cut", "intro_cut_flash_async_load", "intro_flash_end", "night0_nightfall", "night0_after_ready" })
            {
                var ms = new List<double>();
                int over = 0, worst = -1;
                for (int i = 0; i < _frames.Count; i++)
                {
                    if (_frames[i].Tag != tag) continue;
                    ms.Add(_frames[i].Ms);
                    if (_frames[i].Ms > Budget) over++;
                    if (worst < 0 || _frames[i].Ms > _frames[worst].Ms) worst = i;
                }
                if (ms.Count == 0) { sb.AppendLine(tag + " | 0"); continue; }
                ms.Sort();
                var w = _frames[worst];
                sb.AppendLine(string.Format(Inv, "{0} | {1} | {2:F2} / {3:F2} / {4:F2} / {5:F2} | {6} | {7:F2} s ({8:F2}) {9:F2}/{10:F2}/{11:F2}",
                    tag, ms.Count, P(ms, 0.5), P(ms, 0.95), P(ms, 0.99), ms[ms.Count - 1], over, w.T, w.IntroT, w.Main, w.Render, w.Gpu));
            }
            sb.AppendLine("every frame over 16.67 ms: t s | intro t | window | ms | main/render/gpu");
            foreach (var f in _frames)
                if (f.Ms > Budget)
                    sb.AppendLine(string.Format(Inv, "{0:F3} | {1:F2} | {2} | {3:F2} | {4:F2}/{5:F2}/{6:F2}", f.T, f.IntroT, f.Tag, f.Ms, f.Main, f.Render, f.Gpu));
            string path = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "bench_intro.txt");
            File.WriteAllText(path, sb.ToString());
            Debug.Log("[IntroBench] wrote " + path + "\n" + sb);
            try { Directory.Delete(folder, true); } catch (IOException) { }
        }

        static double P(List<double> sorted, double q) => sorted[System.Math.Min(sorted.Count - 1, (int)System.Math.Floor(q * (sorted.Count - 1) + 0.5))];
    }
}
#endif
