using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using GraveyardShift.Core.Perf;
using GraveyardShift.Intro;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// Review shots and a frame-time pass of the intro (intro/onboarding Task 10). Explicit, its own class:
    /// <c>-testFilter IntroShotTests</c>. Shots in <c>Review/intro/</c> at 1920x1080 on a fixed 30 fps clock (the
    /// squirrel's clips play through, so its "!" frame shows the Alert pose); the skip prompt is drawn by pointing
    /// <c>PS_Intro</c> at the shot's RenderTexture for the run. <see cref="IntroFrames_AtTheBrowserQuality"/> plays the
    /// ride at the Browser quality level, renders the camera every frame (batch mode draws no game view) and writes
    /// <c>Review/intro/perf.txt</c>.
    /// </summary>
    [Explicit]
    [Ignore("redone after the map and core loop are stable")]
    public class IntroShotTests
    {
        const string IntroPath = "Assets/_Game/Scenes/Intro.unity";
        const string PanelPath = "Assets/_Game/Data/UI/PS_Intro.asset";

        static string Dir
        {
            get
            {
                string d = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Review", "intro");
                Directory.CreateDirectory(d);
                return d;
            }
        }

        [TearDown]
        public void TearDown()
        {
            IntroSequence.SceneLoader = null;
            IntroSequence.ForceStandIn = false;
            IntroSequence.LoadProgress = null;
            Time.captureDeltaTime = 0f;
            foreach (var f in Object.FindObjectsByType<IntroFade>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                Object.Destroy(f.gameObject);
        }

        static IEnumerator LoadIntro()
        {
#if UNITY_EDITOR
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(IntroPath, new LoadSceneParameters(LoadSceneMode.Single));
#endif
            yield return null;
            yield return null;
        }

        static void Save(RenderTexture rt, string name)
        {
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            File.WriteAllBytes(Path.Combine(Dir, name + ".png"), tex.EncodeToPNG());
            Object.Destroy(tex);
        }

        [UnityTest]
        public IEnumerator CaptureKeyFrames()
        {
            bool ready = false;
            IntroSequence.SceneLoader = _ => { };
            IntroSequence.LoadProgress = () => ready ? 0.9f : 0.4f;
            yield return LoadIntro();
            var s = IntroSequence.Active;
            Assert.IsNotNull(s);
            var cam = s.Camera;
            var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32);
            Time.captureDeltaTime = 1f / 30f;
#if UNITY_EDITOR
            var panel = UnityEditor.AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelPath);
            var oldTarget = panel.targetTexture;
            bool oldClear = panel.clearColor;
#endif
            try
            {
                (string name, float t, float from)[] shots =
                {
                    ("01_fadein", 1.0f, 0f), ("02_drive", 2.4f, 1.6f), ("03_dashboard_radio", 4.8f, 4.0f),
                    ("04_static", 6.8f, 6.2f), ("05_squirrel_runs", 8.5f, 7.6f), ("06_squirrel_frozen", 9.8f, 8.0f),
                    ("07_squirrel_bang", 10.4f, 8.0f), ("08_swerve", 11.45f, 10.5f),
                    // The impact frame: the last frame before the cut (playtest 2026-11-22: no beat after it).
                    ("09_tree", IntroBeats.CutTime - 1f / 30f, 11.0f),
                    ("10_black", IntroBeats.CutTime + 1f, IntroBeats.CutTime + 0.5f),
                    ("11_pinpoint", IntroBeats.PinpointStart + 1f, IntroBeats.PinpointStart),
                    ("12_pinpoint_grows", IntroBeats.PinpointStart + 2.8f, IntroBeats.PinpointStart),
                    ("13_light_fills", IntroBeats.TunnelStart - 0.1f, IntroBeats.PinpointStart),
                    ("14_tunnel", IntroBeats.TunnelStart + 1.6f, IntroBeats.TunnelStart),
                    ("15_tunnel_late", IntroBeats.TunnelStart + 3.4f, IntroBeats.TunnelStart),
                    ("16_flash", IntroBeats.FlashStart + 0.25f, IntroBeats.FlashStart - 0.2f),
                };
                foreach (var (name, t, from) in shots)
                {
                    if (t >= IntroBeats.FlashStart) ready = true;
                    s.Seek(from);
                    while (s.Time < t - 0.001f && !s.Activated) yield return null;
                    var prev = cam.targetTexture; cam.targetTexture = rt; cam.Render(); cam.targetTexture = prev;
                    Save(rt, name);
                }

                // The skip prompt over the ride: the panel draws into the same texture after the camera.
                yield return LoadIntro();
                s = IntroSequence.Active;
                cam = s.Camera;
                s.Seek(3.4f);
#if UNITY_EDITOR
                panel.targetTexture = rt;
                panel.clearColor = false;
#endif
                for (int i = 0; i < 6; i++) yield return null;
                {
                    var prev = cam.targetTexture; cam.targetTexture = rt; cam.Render(); cam.targetTexture = prev;
                }
                yield return null;
                Save(rt, "17_skip_prompt");
#if UNITY_EDITOR
                panel.targetTexture = oldTarget;
                panel.clearColor = oldClear;
#endif

                // The stand-in squirrel (a clone without the Zenthrall pack).
                IntroSequence.ForceStandIn = true;
                yield return LoadIntro();
                s = IntroSequence.Active;
                cam = s.Camera;
                Assert.IsTrue(s.UsesStandIn);
                s.Seek(IntroBeats.SquirrelStart - 0.1f);
                foreach (var (name, t) in new[] { ("18_standin_hop", 8.17f), ("19_standin_frozen", 9.8f), ("20_standin_bang", 10.4f) })
                {
                    while (s.Time < t) yield return null;
                    var prev = cam.targetTexture; cam.targetTexture = rt; cam.Render(); cam.targetTexture = prev;
                    Save(rt, name);
                }
            }
            finally
            {
#if UNITY_EDITOR
                panel.targetTexture = oldTarget;
                panel.clearColor = oldClear;
#endif
                rt.Release();
                Object.Destroy(rt);
            }
        }

        [UnityTest]
        public IEnumerator IntroFrames_AtTheBrowserQuality()
        {
            int quality = QualitySettings.GetQualityLevel();
            int vsync = QualitySettings.vSyncCount, target = Application.targetFrameRate;
            IntroSequence.SceneLoader = _ => { };
            int browser = System.Array.IndexOf(QualitySettings.names, "Browser");
            if (browser >= 0) QualitySettings.SetQualityLevel(browser, true);
            var pipelineBefore = QualitySettings.renderPipeline;
#if UNITY_EDITOR
            // The editor plays as Windows, whose only level is PC: draw with the Browser pipeline asset itself (as LateGameStressTests).
            if (browser < 0)
                QualitySettings.renderPipeline = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.RenderPipelineAsset>("Assets/Settings/Browser_RPAsset.asset");
#endif
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32);
            var report = new StringBuilder();
            try
            {
                // Warm-up pass: one frame at every beat, so the editor has compiled the Browser pipeline's variants
                // (a build ships them compiled); then a fresh load is measured from its first frame.
                yield return LoadIntro();
                var s = IntroSequence.Active;
                foreach (float t in new[] { 0.5f, 3f, 9.5f, 10.5f, 11.8f, 12.5f, 15.5f, 18f, 20.5f, 22.7f })
                {
                    s.Seek(t);
                    var c0 = s.Camera; var p0 = c0.targetTexture; c0.targetTexture = rt; c0.Render(); c0.targetTexture = p0;
                    yield return null;
                }
                yield return LoadIntro();
                s = IntroSequence.Active;
                var cam = s.Camera;
                var frames = new List<double>(4096);
                var beats = new List<IntroBeat>(4096);
                var gcs = new List<int>(4096);
                var sw = Stopwatch.StartNew();
                while (!s.Activated)
                {
                    var prev = cam.targetTexture; cam.targetTexture = rt; cam.Render(); cam.targetTexture = prev;
                    yield return null;
                    frames.Add(sw.Elapsed.TotalMilliseconds);
                    beats.Add(s.Beat);
                    gcs.Add(System.GC.CollectionCount(0));
                    sw.Restart();
                }
                var (p50, p95, p99, max) = FrameBudget.Summary(frames, 30);
                report.AppendLine($"Intro frame times, pipeline '{(QualitySettings.renderPipeline != null ? QualitySettings.renderPipeline.name : "default")}', 1920x1080 RT, editor, vsync off: {frames.Count} frames");
                report.AppendLine($"all after 30 warm-up: p50 {p50:0.00} p95 {p95:0.00} p99 {p99:0.00} max {max:0.00} ms");
                int worst = 30;
                for (int i = 30; i < frames.Count; i++) if (frames[i] > frames[worst]) worst = i;
                report.AppendLine($"worst frame {worst} ({beats[worst]}): {frames[worst]:0.00} ms, gen-0 collections {(worst > 0 ? gcs[worst] - gcs[worst - 1] : 0)}");
                foreach (IntroBeat b in System.Enum.GetValues(typeof(IntroBeat)))
                {
                    var part = new List<double>();
                    for (int i = 30; i < frames.Count; i++) if (beats[i] == b) part.Add(frames[i]);
                    if (part.Count == 0) continue;
                    var (a, _, c, d) = FrameBudget.Summary(part);
                    report.AppendLine($"  {b,-9} {part.Count,5} frames  p50 {a:0.00}  p99 {c:0.00}  max {d:0.00}");
                }
                File.WriteAllText(Path.Combine(Dir, "perf.txt"), report.ToString());
                UnityEngine.Debug.Log(report.ToString());
                string why = FrameBudget.Check(frames, 30);
                Assert.IsNull(why, "the intro keeps 60 fps at the Browser quality: " + why);
            }
            finally
            {
                QualitySettings.SetQualityLevel(quality, true);
                QualitySettings.renderPipeline = pipelineBefore;
                QualitySettings.vSyncCount = vsync;
                Application.targetFrameRate = target;
                rt.Release();
                Object.Destroy(rt);
            }
        }
    }
}
