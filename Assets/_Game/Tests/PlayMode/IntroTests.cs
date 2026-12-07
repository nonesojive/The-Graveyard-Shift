using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using GraveyardShift.Core.Perf;
using GraveyardShift.Core.Save;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Audio;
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
    [Ignore("redone after the map and core loop are stable")]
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
            Assert.That(IntroSequence.Length, Is.InRange(24f, 25f), "about 25 s, or a little shorter");
            Assert.AreEqual(IntroBeat.FadeIn, IntroBeats.At(1f));
            Assert.AreEqual(IntroBeat.Radio, IntroBeats.At(5f));
            Assert.AreEqual(IntroBeat.Radio, IntroBeats.At(9.9f), "the squirrel comes out late, so its beats are quick");
            Assert.AreEqual(IntroBeat.Squirrel, IntroBeats.At(10.2f));
            Assert.AreEqual(IntroBeat.Surprise, IntroBeats.At(10.5f));
            // Owner playtest 2026-11-27: seen, alert, swerve, quick and natural.
            Assert.That(IntroBeats.SurpriseStart - IntroBeats.SquirrelStart, Is.InRange(0.3f, 0.5f), "the alert comes 0.3-0.5 s after it is seen");
            Assert.That(IntroBeats.SwerveStart - IntroBeats.SurpriseStart, Is.InRange(0.3f, 0.6f), "the swerve 0.3-0.6 s after the alert");
            Assert.AreEqual(IntroBeats.SurpriseStart, IntroSequence.AlertTime, "the alert sound with the \"!\"");
            foreach (float hop in IntroSequence.HopTimes)
                Assert.That(hop, Is.InRange(IntroBeats.SquirrelStart, IntroBeats.SwerveStart), "every hop inside the squirrel's beats");
            Assert.AreEqual(IntroBeat.Swerve, IntroBeats.At(11.5f));
            Assert.AreEqual(IntroBeat.Black, IntroBeats.At(12.5f));
            Assert.AreEqual(IntroBeat.Pinpoint, IntroBeats.At(16.5f));
            Assert.AreEqual(IntroBeat.Tunnel, IntroBeats.At(20.5f));
            Assert.AreEqual(IntroBeat.Flash, IntroBeats.At(23.5f));
            Assert.AreEqual(12f, IntroBeats.CutTime, "the cut (and the load) on the impact frame, a second after the swerve starts");

            Assert.AreEqual(1f, IntroBeats.Black(0f), 1e-4, "fades in from black");
            Assert.AreEqual(0f, IntroBeats.Black(5f), 1e-4, "the drive is clear");
            Assert.AreEqual(0f, IntroBeats.Black(IntroBeats.CutTime - 0.01f), 1e-4, "no black before the impact");
            Assert.AreEqual(1f, IntroBeats.Black(IntroBeats.CutTime), 1e-4, "cut to black at the crash");
            Assert.AreEqual(0f, IntroBeats.LightRadius(13.5f), 1e-4, "no light in the black hold");
            Assert.That(IntroBeats.LightRadius(14.7f), Is.InRange(0.001f, 0.02f), "a pinpoint");
            Assert.That(IntroBeats.LightRadius(18.5f), Is.GreaterThan(1.05f), "the light fills a 16:9 screen by 18.5 s");
            Assert.AreEqual(1f, IntroBeats.Tunnel(20.5f), 1e-4);
            Assert.AreEqual(0f, IntroBeats.Flash(21.5f), 1e-4);
            Assert.AreEqual(1f, IntroBeats.Flash(IntroBeats.ActivateAt), 1e-4, "full white when the yard activates");

            // Only the beat after the impact went: the black hold, the light, the tunnel and the flash keep their lengths.
            Assert.AreEqual(2.5f, IntroBeats.PinpointStart - IntroBeats.CutTime, 1e-4, "the black hold");
            Assert.AreEqual(4f, IntroBeats.TunnelStart - IntroBeats.PinpointStart, 1e-4, "the light grows");
            Assert.AreEqual(1f, IntroBeats.TunnelLoopStart - IntroBeats.TunnelStart, 1e-4);
            Assert.AreEqual(4f, IntroBeats.FlashStart - IntroBeats.TunnelStart, 1e-4, "the tunnel");
            Assert.AreEqual(0.4f, IntroBeats.ActivateAt - IntroBeats.FlashStart, 1e-4, "the flash");
            Assert.AreEqual(2f, IntroBeats.Length - IntroBeats.FlashStart, 1e-4, "the tail after the flash");
        }

        [Test]
        public void Radio_FlipsThroughTheStations_InOrder()
        {
            CollectionAssert.AreEqual(new[] { "SMOOTH JAZZ 88.1", "STATIC", "SQUIRREL FACTS FM", "COFFEE HOUSE 94.3", "FUNK 101.5", "EASY 99.9", "8-BIT FM" }, RadioDisplay.Stations);
            var seen = new List<int>();
            for (float t = 2f; t < IntroBeats.CutTime; t += 0.01f)
            {
                int s = IntroBeats.StationAt(t);
                if (seen.Count == 0 || seen[seen.Count - 1] != s) seen.Add(s);
            }
            CollectionAssert.AreEqual(new[] { 0, 1, 3, 1, 4, 1, 5, 1, 6, 1, 0, 1, 2, 1 }, seen, "jazz, four new stations with static between, jazz again, then Squirrel Facts up to the crash");
            for (float t = IntroBeats.SquirrelStart - 0.3f; t < IntroBeats.CutTime - 0.2f; t += 0.01f)
                Assert.AreEqual(2, IntroBeats.StationAt(t), $"Squirrel Facts is on from just before the squirrel appears, through the alert and the swerve (t {t:0.00})");
            for (int i = 0; i < IntroBeats.Flips.Length; i++)
            {
                if (IntroBeats.FlipStations[i] != 1) continue;
                float end = i + 1 < IntroBeats.Flips.Length ? IntroBeats.Flips[i + 1] : IntroBeats.CutTime;
                Assert.LessOrEqual(end - IntroBeats.Flips[i], 0.4f + 1e-4f, "every static is short");
            }
            Assert.LessOrEqual(IntroBeats.CutTime - IntroBeats.Flips[IntroBeats.Flips.Length - 1], 0.4f, "no long static before the crash");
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

        /// <summary>
        /// Owner playtest 2026-11-22 ("takes a beat and feels off"): the screen cuts to black on the frame the car's nose
        /// meets the trunk, with the crash cue on that frame. Before it the car is still closing fast (no creep up to the
        /// tree in the dark) and the headlight is still on (it no longer dies a beat early).
        /// </summary>
        [UnityTest]
        public IEnumerator Crash_CutsToBlackOnTheImpactFrame()
        {
            Time.captureDeltaTime = 1f / 30f;
            yield return LoadIntro();
            var s = IntroSequence.Active;
            var car = GameObject.Find("Car");
            var tree = GameObject.Find("CrashTree");
            Assert.IsNotNull(car, "the intro's car");
            Assert.IsNotNull(tree, "the crash tree");
            Light beam = null;
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.type == LightType.Spot) beam = l;
            Assert.IsNotNull(beam, "the headlight");

            // The nose: the front edge of the hood (SM_Intro_Cabin), against the trunk's axis at that height.
            float Gap()
            {
                var nose = car.transform.TransformPoint(new Vector3(0f, 0.64f, 1.78f));
                var trunk = tree.transform.TransformPoint(TrunkCentre);
                return Vector2.Distance(new Vector2(nose.x, nose.z), new Vector2(trunk.x, trunk.z));
            }

            s.Seek(IntroBeats.CutTime - 0.3f);
            float on = beam.intensity;
            s.Seek(IntroBeats.CutTime - 0.25f);
            float early = Gap();
            s.Seek(IntroBeats.CutTime - 1f / 30f);
            float last = Gap();
            Assert.That(on, Is.GreaterThan(35f), "the headlight is still on 0.3 s before the impact");
            Assert.That(early, Is.GreaterThan(TrunkRadius + 0.75f), $"0.25 s out the car is still well short of the tree (gap {early:0.00} m)");
            Assert.That(last, Is.LessThan(TrunkRadius + 0.3f), $"the frame before the cut the nose is at the trunk (gap {last:0.00} m)");
            Assert.That(last, Is.GreaterThan(TrunkRadius - 0.25f), $"and not inside it (gap {last:0.00} m)");
            Assert.AreEqual(IntroBeat.Swerve, s.Beat, "still the ride on the last frame before the impact");

            s.Seek(IntroBeats.CutTime - 0.02f);
            int before = s.Cues.Count;
            yield return null; // one 1/30 s frame: over the impact
            Assert.That(s.Time, Is.GreaterThanOrEqualTo(IntroBeats.CutTime));
            Assert.AreEqual(IntroBeat.Black, s.Beat, "black on the impact frame");
            Assert.That(s.Cues.Count, Is.GreaterThan(before));
            Assert.AreEqual(IntroCue.Crash, s.Cues.Last, "the crash cue on that frame");
        }

        /// <summary>PF_City_Tree's trunk axis in the model's own units (it is off the pivot), and its radius at hood height once scaled 1.8x (IntroSetup).</summary>
        static readonly Vector3 TrunkCentre = new(-0.18f, 0.3f, 0.26f);
        const float TrunkRadius = 0.58f;

        [Test]
        public void TunnelRush_RunsFromThePinpointToTheFlash()
        {
            Assert.IsFalse(IntroBeats.RushOn(IntroBeats.CutTime + 1f), "silent in the black hold");
            Assert.IsTrue(IntroBeats.RushOn(IntroBeats.PinpointStart), "starts as the pinpoint grows (14.5 s)");
            Assert.AreEqual(14.5f, IntroBeats.PinpointStart, 1e-4);
            Assert.IsTrue(IntroBeats.RushOn(IntroBeats.TunnelLoopStart), "through the tunnel's loop");
            Assert.IsTrue(IntroBeats.RushOn(IntroBeats.FlashStart - 0.01f));
            Assert.IsFalse(IntroBeats.RushOn(IntroBeats.FlashStart), "ends at the flash");
        }

        /// <summary>Owner playtest 2026-11-27: "there should be some kind of sound for the light tunnel".</summary>
        [UnityTest]
        public IEnumerator TunnelRush_PlaysThroughTheLightAndTheLoop()
        {
            yield return LoadIntro();
            var s = IntroSequence.Active;
            IntroSequence.LoadProgress = () => 0.4f; // never ready: the tunnel loops
            s.Seek(IntroBeats.PinpointStart - 0.4f);
            int bank0 = GameAudio.Requests(Core.Audio.SoundId.IntroTunnelRush);
            yield return WaitRealtime(3f, () => s.Time >= IntroBeats.PinpointStart - 0.05f);
            Assert.AreEqual(0, s.Cues.RushRequests, "no rush in the black hold");
            yield return WaitRealtime(3f, () => s.Time >= IntroBeats.PinpointStart + 1f);
            int first = s.Cues.RushRequests;
            Assert.That(first, Is.GreaterThanOrEqualTo(3), "the rush starts with the pinpoint and re-triggers");
            Assert.AreEqual(first, GameAudio.Requests(Core.Audio.SoundId.IntroTunnelRush) - bank0, "each a request for the bank's tunnel rush");

            s.Seek(IntroBeats.FlashStart - 0.2f); // reaches the tunnel's end unready, so it loops back
            yield return WaitRealtime(3f, () => s.TunnelLooped);
            Assert.IsTrue(s.TunnelLooped);
            int looped = s.Cues.RushRequests;
            yield return WaitRealtime(1f, () => false);
            Assert.That(s.Cues.RushRequests, Is.GreaterThan(looped), "and keeps going while the tunnel loops");
            Assert.IsTrue(s.Cues.RushPlaying);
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
            foreach (float t in new[] { 0.5f, 5f, 9.5f, 11.8f, 13.5f, 16.5f, 20.5f })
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
