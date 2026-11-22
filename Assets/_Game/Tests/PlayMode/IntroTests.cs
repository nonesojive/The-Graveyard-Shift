using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using GraveyardShift.Core.Perf;
using GraveyardShift.Core.Save;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Save;
using GraveyardShift.Intro;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The intro (intro/onboarding Task 10): the car ride, the crash, the wormhole that hides the Graveyard's load, and
    /// hold-E to skip. The beat table and the hold are plain logic; the scene tests load the built <c>Intro.unity</c>.
    /// Every test but the first scene test replaces the scene change with <see cref="IntroSequence.SceneLoader"/>.
    /// </summary>
    public class IntroTests
    {
        const string IntroPath = "Assets/_Game/Scenes/Intro.unity";

        string _folder;
        string _loaded;
        Keyboard _kb;
        InputSettings.BackgroundBehavior _background;
#if UNITY_EDITOR
        InputSettings.EditorInputBehaviorInPlayMode _editorInput;
#endif

        [SetUp]
        public void SetUp()
        {
            _folder = Path.Combine(Path.GetTempPath(), "gs_intro_" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_folder);
            SaveStore.PathOverride = _folder;
            RunRequest.Clear();
            _loaded = null;
            IntroSequence.SceneLoader = name => _loaded = name;
            IntroSequence.LoadProgress = null;
            // Batch runs have no focus: let the fake keyboard's events through (as RebindTests do).
            _background = InputSystem.settings.backgroundBehavior;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
            _editorInput = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
        }

        [TearDown]
        public void TearDown()
        {
            IntroSequence.SceneLoader = null;
            IntroSequence.ForceStandIn = false;
            IntroSequence.LoadProgress = null;
            if (_kb != null) { InputSystem.QueueStateEvent(_kb, new KeyboardState()); InputSystem.RemoveDevice(_kb); _kb = null; }
            InputSystem.settings.backgroundBehavior = _background;
#if UNITY_EDITOR
            InputSystem.settings.editorInputBehaviorInPlayMode = _editorInput;
#endif
            foreach (var f in Object.FindObjectsByType<IntroFade>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                Object.Destroy(f.gameObject); // the hand-off overlay lives in DontDestroyOnLoad
            Time.captureDeltaTime = 0f;
            RunRequest.Clear();
            SaveStore.PathOverride = null;
            try { if (Directory.Exists(_folder)) Directory.Delete(_folder, true); } catch (IOException) { }
        }

        // ───────────────────────── helpers ─────────────────────────

        static IEnumerator LoadIntro()
        {
#if UNITY_EDITOR
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(IntroPath, new LoadSceneParameters(LoadSceneMode.Single));
#else
            yield return SceneManager.LoadSceneAsync("Intro");
#endif
            yield return null; // Start
            yield return null;
            Assert.IsNotNull(IntroSequence.Active, "the Intro scene has the IntroSequence");
        }

        static IEnumerator WaitRealtime(float seconds, System.Func<bool> until)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end && !until()) yield return null;
        }

        void HoldE(bool down)
        {
            if (_kb == null) _kb = InputSystem.AddDevice<Keyboard>("introtest");
            InputSystem.QueueStateEvent(_kb, down ? new KeyboardState(Key.E) : new KeyboardState());
        }

        // ───────────────────────── the beats (plain logic) ─────────────────────────

        [Test]
        public void Beats_FollowTheSpecTable()
        {
            Assert.That(IntroSequence.Length, Is.InRange(24f, 26f), "about 25 s");
            Assert.AreEqual(IntroBeat.FadeIn, IntroBeats.At(1f));
            Assert.AreEqual(IntroBeat.Radio, IntroBeats.At(5f));
            Assert.AreEqual(IntroBeat.Squirrel, IntroBeats.At(9f));
            Assert.AreEqual(IntroBeat.Surprise, IntroBeats.At(10.5f));
            Assert.AreEqual(IntroBeat.Swerve, IntroBeats.At(12f));
            Assert.AreEqual(IntroBeat.Black, IntroBeats.At(13f));
            Assert.AreEqual(IntroBeat.Pinpoint, IntroBeats.At(17f));
            Assert.AreEqual(IntroBeat.Tunnel, IntroBeats.At(21f));
            Assert.AreEqual(IntroBeat.Flash, IntroBeats.At(24f));
            Assert.AreEqual(12.5f, IntroBeats.CutTime, "the load starts at the black cut");

            Assert.AreEqual(1f, IntroBeats.Black(0f), 1e-4, "fades in from black");
            Assert.AreEqual(0f, IntroBeats.Black(5f), 1e-4, "the drive is clear");
            Assert.AreEqual(1f, IntroBeats.Black(13f), 1e-4, "cut to black at the crash");
            Assert.AreEqual(0f, IntroBeats.LightRadius(14f), 1e-4, "no light in the black hold");
            Assert.That(IntroBeats.LightRadius(15.2f), Is.InRange(0.001f, 0.02f), "a pinpoint");
            Assert.That(IntroBeats.LightRadius(19f), Is.GreaterThan(1.05f), "the light fills a 16:9 screen by 19 s");
            Assert.AreEqual(1f, IntroBeats.Tunnel(21f), 1e-4);
            Assert.AreEqual(0f, IntroBeats.Flash(22f), 1e-4);
            Assert.AreEqual(1f, IntroBeats.Flash(IntroBeats.ActivateAt), 1e-4, "full white when the yard activates");
        }

        [Test]
        public void Radio_FlipsThroughTheStations_InOrder()
        {
            CollectionAssert.AreEqual(new[] { "SMOOTH JAZZ 88.1", "STATIC", "SQUIRREL FACTS FM", "STATIC" }, RadioDisplay.Stations);
            var seen = new List<int>();
            for (float t = 2f; t < 8f; t += 0.05f)
            {
                int s = IntroBeats.StationAt(t);
                if (seen.Count == 0 || seen[seen.Count - 1] != s) seen.Add(s);
            }
            CollectionAssert.AreEqual(new[] { 0, 1, 2, 3 }, seen, "every station, in order, between 2 and 8 s");
            foreach (var st in RadioDisplay.Stations)
                foreach (char c in st) Assert.IsTrue(RadioDisplay.HasGlyph(c), $"the LCD font draws '{c}'");
        }

        [Test]
        public void Tunnel_LoopsUntilTheLoadIsReady_ThenFlashes()
        {
            float t = IntroBeats.TunnelStart;
            bool activate = false;
            for (int i = 0; i < 400; i++) // 20 s of tunnel at 20 fps, the load never ready
            {
                t = IntroBeats.Advance(t, 0.05f, false, out activate);
                Assert.IsFalse(activate, "never activates before the load is ready");
                Assert.AreEqual(IntroBeat.Tunnel, IntroBeats.At(t), $"still in the tunnel at step {i} (t {t})");
            }
            int steps = 0;
            while (!activate && steps++ < 200) t = IntroBeats.Advance(t, 0.05f, true, out activate);
            Assert.IsTrue(activate, "activates once the load is ready");
            Assert.That(t, Is.GreaterThanOrEqualTo(IntroBeats.ActivateAt));

            // A fast load still plays the tunnel's whole length.
            t = IntroBeats.TunnelStart;
            float played = 0f;
            while (true)
            {
                t = IntroBeats.Advance(t, 0.05f, true, out activate);
                if (IntroBeats.At(t) != IntroBeat.Tunnel) break;
                played += 0.05f;
            }
            Assert.That(played, Is.GreaterThanOrEqualTo(IntroBeats.FlashStart - IntroBeats.TunnelStart - 0.06f), "at least its own length");
        }

        [Test]
        public void HoldToSkip_NeedsAFullSecond_ATapDrains()
        {
            var h = new HoldToSkip();
            for (int i = 0; i < 10; i++) Assert.IsFalse(h.Tick(true, 0.05f)); // 0.5 s
            Assert.That(h.Fill, Is.InRange(0.45f, 0.55f));
            for (int i = 0; i < 20; i++) Assert.IsFalse(h.Tick(false, 0.05f));
            Assert.AreEqual(0f, h.Fill, 1e-4, "letting go drains the ring");
            int fired = 0;
            for (int i = 0; i < 30; i++) if (h.Tick(true, 0.05f)) fired++;
            Assert.AreEqual(1, fired, "a full second fires once");
            Assert.AreEqual(1f, HoldToSkip.Seconds, 1e-4);
        }

        // ───────────────────────── the scene ─────────────────────────

        [UnityTest]
        public IEnumerator Intro_LoadsGraveyard_WithOnboarding()
        {
            IntroSequence.SceneLoader = null; // the real async load and activation
            RunRequest.StartNew(seed: 7, onboard: true);
            yield return LoadIntro();
            var s = IntroSequence.Active;
            Assert.AreEqual(RunRequest.Kind.New, RunRequest.Pending, "the intro leaves the title's request alone");
            Assert.IsTrue(RunRequest.Onboard);

            s.Seek(IntroBeats.CutTime - 0.05f);
            yield return WaitRealtime(90f, () => GameSession.Current != null);
            Assert.IsNotNull(GameSession.Current, "the Graveyard loaded after the tunnel");
            Assert.IsTrue(GameSession.Current.Onboarding, "GameSession.Awake took the onboarding request");
            var night = Object.FindFirstObjectByType<NightController>();
            Assert.IsTrue(night.IsOnboardingNight, "Night 0");
            Assert.IsNull(IntroSequence.Active, "the intro scene is gone");

            yield return WaitRealtime(20f, () => Object.FindFirstObjectByType<IntroFade>() == null);
            Assert.IsNull(Object.FindFirstObjectByType<IntroFade>(), "the white flash faded into the yard and went");
            Assert.IsTrue(night.IsNightReady, "the flash held until Night 0 had fallen");
        }

        /// <summary>
        /// Final review 3: a fade whose Build returned early (no document root, so no white layer) must not strand the
        /// player on the tunnel: the hand-off still activates the Graveyard, and nothing throws then or after.
        /// </summary>
        [UnityTest]
        public IEnumerator HandOff_WithAFadeThatNeverBuilt_StillActivates()
        {
            yield return LoadIntro();
            var s = IntroSequence.Active;
            var fadeField = typeof(IntroSequence).GetField("fade", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            Assert.IsNotNull(fadeField, "IntroSequence.fade was renamed");
            var fade = (IntroFade)fadeField.GetValue(s);
            Assert.IsNotNull(fade, "the built intro wires its fade");
            // As if Build had returned early: no document, no white layer.
            foreach (var name in new[] { "_doc", "_flash" })
            {
                var f = typeof(IntroFade).GetField(name, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                Assert.IsNotNull(f, $"IntroFade.{name} was renamed");
                f.SetValue(fade, null);
            }
            s.Skip();
            yield return WaitRealtime(5f, () => _loaded != null);
            Assert.AreEqual("Graveyard", _loaded, "the hand-off activated the next scene");
            Assert.IsTrue(fade.HandedOff);
            for (int i = 0; i < 5; i++) yield return null; // its Update runs without a white layer
        }

        /// <summary>Final review 4: one long frame (a WebGL hitch) does not skip the white's fade-out.</summary>
        [UnityTest]
        public IEnumerator Fade_OneLongFrame_DoesNotSkipTheFadeOut()
        {
            var go = new GameObject("FadeProbe");
            var fade = go.AddComponent<IntroFade>();
            yield return null;
            fade.HandOff(false);
            fade.Tick(5f);
            yield return null;
            Assert.IsTrue(fade != null, "a 5 s frame advanced the fade by at most a clamped step, so the white is still fading");
            Assert.That(fade.FadeElapsed, Is.LessThan(IntroFade.FadeSeconds * 0.5f));
        }

        [UnityTest]
        public IEnumerator HoldE_Skips_ToGraveyard()
        {
            yield return LoadIntro();
            var s = IntroSequence.Active;
            yield return WaitRealtime(0.5f, () => false);
            Assert.That(s.Time, Is.LessThan(IntroBeats.CutTime));
            float pressed = Time.realtimeSinceStartup;
            HoldE(true);
            yield return WaitRealtime(3f, () => s.Skipped);
            Assert.IsTrue(s.Skipped, "holding E skips");
            Assert.That(Time.realtimeSinceStartup - pressed, Is.InRange(0.9f, 1.6f), "after about a second");
            yield return WaitRealtime(3f, () => _loaded != null);
            HoldE(false);
            Assert.AreEqual("Graveyard", _loaded, "the skip goes straight to the load and activation");
            Assert.That(Time.realtimeSinceStartup - pressed, Is.LessThan(3f), "not the rest of the ride");
        }

        [UnityTest]
        public IEnumerator ShortTap_DoesNotSkip()
        {
            yield return LoadIntro();
            var s = IntroSequence.Active;
            yield return null;
            HoldE(true);
            float peak = 0f;
            yield return WaitRealtime(0.25f, () => { peak = Mathf.Max(peak, s.SkipFill); return false; });
            HoldE(false);
            Assert.That(peak, Is.GreaterThan(0.05f), "the tap reached the hold (the ring started to fill)");
            yield return WaitRealtime(1.5f, () => false);
            Assert.IsFalse(s.Skipped, "a tap is not a hold");
            Assert.IsNull(_loaded);
            Assert.That(s.Time, Is.InRange(1.5f, IntroBeats.CutTime), "the ride goes on");
            Assert.AreEqual(0f, s.SkipFill, 0.05f, "the ring drained");
        }

        [UnityTest]
        public IEnumerator Intro_HasAtMostTwoRealtimeLights()
        {
            yield return LoadIntro();
            var s = IntroSequence.Active;
            var all = Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Assert.That(all.Length, Is.InRange(1, 2), "one or two Light components in the whole scene");
            foreach (float t in new[] { 0.5f, 5f, 9.5f, 12f, 14f, 17f, 21f })
            {
                s.Seek(t);
                yield return null;
                int on = 0;
                foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                    if (l.isActiveAndEnabled) on++;
                Assert.That(on, Is.LessThanOrEqualTo(2), $"at {t} s");
            }
        }

        [UnityTest]
        public IEnumerator SlowLoad_TunnelLoops()
        {
            yield return LoadIntro();
            var s = IntroSequence.Active;
            float startedAt = -1f;
            IntroSequence.LoadProgress = () =>
            {
                if (startedAt < 0f) startedAt = Time.realtimeSinceStartup;
                return Time.realtimeSinceStartup - startedAt >= 10f ? 0.9f : 0.4f;
            };
            int vsync = QualitySettings.vSyncCount, target = Application.targetFrameRate;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            var cam = s.Camera;
            var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
            var frames = new List<double>(8192);
            try
            {
                s.Seek(IntroBeats.TunnelStart); // the load starts now (past the cut) and takes 10 s
                yield return null;
                var sw = Stopwatch.StartNew();
                float t0 = Time.realtimeSinceStartup;
                while (Time.realtimeSinceStartup - t0 < 9.5f)
                {
                    var prev = cam.targetTexture; cam.targetTexture = rt; cam.Render(); cam.targetTexture = prev;
                    yield return null;
                    frames.Add(sw.Elapsed.TotalMilliseconds);
                    sw.Restart();
                    float since = Time.realtimeSinceStartup - t0;
                    if (since > 4.5f)
                    {
                        Assert.AreEqual(IntroBeat.Tunnel, s.Beat, $"still in the tunnel {since:0.0} s into a 10 s load (t {s.Time:0.00})");
                        Assert.IsNull(_loaded, "nothing activates before the load is ready");
                    }
                }
                Assert.IsTrue(s.TunnelLooped, "the tunnel looped while it waited");
                yield return WaitRealtime(4f, () => _loaded != null);
                Assert.AreEqual("Graveyard", _loaded, "activates once the slow load is ready");
            }
            finally
            {
                QualitySettings.vSyncCount = vsync;
                Application.targetFrameRate = target;
                rt.Release();
                Object.Destroy(rt);
            }
            string why = FrameBudget.Check(frames, 30);
            Assert.IsNull(why, "the tunnel's own frames keep 60 fps: " + why);
        }

        // ───────────────────────── the squirrel ─────────────────────────

        [UnityTest]
        public IEnumerator Squirrel_FallsBackToTheStandIn_WhenThePackIsMissing()
        {
            IntroSequence.ForceStandIn = true; // as on a clone without the git-ignored Zenthrall pack
            yield return LoadIntro();
            var s = IntroSequence.Active;
            Assert.IsTrue(s.UsesStandIn, "no real squirrel: the stand-in plays");
            Assert.IsNotNull(s.Squirrel, "the scene always has the stand-in");
            Assert.IsTrue(s.Squirrel.gameObject.activeInHierarchy, "and it shows");
            Assert.IsNotNull(s.Squirrel.GetComponent<MeshRenderer>(), "the palette stand-in");
            foreach (var a in s.Squirrel.parent.GetComponentsInChildren<Animator>(false))
                Assert.Fail("no real squirrel model may show beside the stand-in: " + a.name);

            s.Seek(IntroSequence.HopTimes[0] - 0.05f);
            float peak = 0f;
            yield return WaitRealtime(3f, () => { peak = Mathf.Max(peak, s.StandInLift); return s.Time > IntroSequence.HopTimes[0] + 0.3f; });
            Assert.That(peak, Is.GreaterThan(0.05f), "the stand-in hops in code");
        }

        [UnityTest]
        public IEnumerator Squirrel_UsesTheRealModel_WhenThePackIsThere()
        {
            yield return LoadIntro();
            var s = IntroSequence.Active;
            if (s.UsesStandIn) Assert.Ignore("this machine has no Zenthrall pack: the scene was built with the stand-in only");
            Assert.IsFalse(s.Squirrel.parent.Find("StandIn").gameObject.activeSelf, "the stand-in stays hidden");
            Assert.IsNotNull(s.Squirrel.GetComponentInChildren<Animator>(), "the real squirrel with its Animator");
        }

        [UnityTest]
        public IEnumerator Squirrel_FreezesInTheHeadlights_ReadableWithTheBangOverItsHead()
        {
            Time.captureDeltaTime = 1f / 30f; // the clips and the Timeline play through at a fixed rate
            yield return LoadIntro();
            var s = IntroSequence.Active;
            s.Seek(IntroBeats.SquirrelStart);
            while (s.Time < IntroBeats.SurpriseStart + 0.4f) yield return null;

            var cam = s.Camera;
            var sq = Bounds(s.Squirrel);
            float top = cam.WorldToViewportPoint(new Vector3(sq.center.x, sq.max.y, sq.center.z)).y;
            float bottom = cam.WorldToViewportPoint(new Vector3(sq.center.x, sq.min.y, sq.center.z)).y;
            Assert.That(top - bottom, Is.GreaterThan(0.08f), $"readable: about a tenth of the screen tall (is {top - bottom:0.000})");
            var vp = cam.WorldToViewportPoint(sq.center);
            Assert.That(vp.x, Is.InRange(0.3f, 0.7f), "in the middle of the view");
            Assert.That(vp.y, Is.InRange(0.15f, 0.85f));

            Light beam = null;
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.type == LightType.Spot) beam = l;
            Assert.IsNotNull(beam, "the headlight");
            var to = sq.center - beam.transform.position;
            Assert.That(Vector3.Angle(beam.transform.forward, to), Is.LessThan(beam.spotAngle * 0.5f), "inside the headlight's cone");
            Assert.That(to.magnitude, Is.LessThan(beam.range * 0.5f), "close enough for the beam to light it");
            var pool = GameObject.Find("HeadlightPool");
            Assert.IsNotNull(pool, "the beam's pool on the road");
            var poolBounds = pool.GetComponent<Renderer>().bounds;
            Assert.IsTrue(poolBounds.min.z <= sq.center.z && sq.center.z <= poolBounds.max.z, "the squirrel stands in the pool");

            var bang = Bounds(s.SquirrelBang);
            Assert.That(bang.min.y - sq.max.y, Is.InRange(-0.06f, 0.2f), "the \"!\" sits just over its head");
        }

        static Bounds Bounds(Transform t)
        {
            var rs = t.GetComponentsInChildren<Renderer>();
            Assert.That(rs.Length, Is.GreaterThan(0), t.name + " has renderers");
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        [UnityTest]
        public IEnumerator SkipPrompt_ReadsHoldEToSkip_InTheMenuFont()
        {
            yield return LoadIntro();
            yield return WaitRealtime(1.5f, () => false);
            var skip = Object.FindFirstObjectByType<IntroSkip>();
            Assert.IsNotNull(skip, "the scene has the skip");
            var label = skip.Label;
            Assert.AreEqual("Hold E to skip", label.text);
            foreach (char c in label.text) Assert.That((int)c, Is.InRange(32, 126), "ASCII only: the static atlas draws it");
            Assert.AreEqual(PauseMenuTests.MenuFontName, PauseMenuTests.FontOf(label), "the static menu font");
            Assert.AreNotEqual(DisplayStyle.None, skip.Prompt.resolvedStyle.display, "shown during the ride");
        }
    }
}
