using System.Collections;
using System.Collections.Generic;
using System.IO;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Onboarding;
using GraveyardShift.Core.Save;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Save;
using GraveyardShift.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// Night 0's playtest polish (owner, 2026-11-22; spec onboarding-playtest-fixes items 2-5): the marker arrow is
    /// bone-white in a green rim (it vanished into the portal's green), 1.5x bigger with a stronger bob and a scale and
    /// glow pulse; an edge chevron points at the objective when it is off screen or behind; a big centre 5-4-3-2-1 then
    /// "DAWN" at "Now watch this" (<see cref="OnboardingDirector.CountingDown"/>). Shots: <see cref="OnboardingPolishShotTests"/>.
    /// </summary>
    [Ignore("redone after the map and core loop are stable")]
    public class OnboardingPolishTests
    {
        string _folder;

        [SetUp]
        public void SetUp()
        {
            ForgetLoot();
            _folder = Path.Combine(Path.GetTempPath(), "gs_onboarding_polish_" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_folder);
            SaveStore.PathOverride = _folder;
            RunRequest.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            Time.captureDeltaTime = 0f;
            RunRequest.Clear();
            SaveStore.PathOverride = null;
            try { if (Directory.Exists(_folder)) Directory.Delete(_folder, true); } catch (IOException) { }
            ForgetLoot();
        }

        internal static void ForgetLoot()
        {
            var reset = typeof(LootPickup).GetMethod("ResetStatics", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Assert.IsNotNull(reset, "LootPickup.ResetStatics was renamed or removed");
            reset.Invoke(null, null);
        }

        // ───────────────────────────── helpers ─────────────────────────────

        internal static OnboardingDirector Director => Object.FindFirstObjectByType<OnboardingDirector>();
        internal static FirstPersonMotor Player => Object.FindFirstObjectByType<FirstPersonMotor>();

        internal static OnboardingMarker[] Markers()
        {
            var all = Object.FindObjectsByType<OnboardingMarker>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            System.Array.Sort(all, (a, b) => string.CompareOrdinal(a.name, b.name));
            return all;
        }

        /// <summary>Night 0 from a New Shift with the onboarding, the player's own input off.</summary>
        internal static IEnumerator NightZero()
        {
            RunRequest.StartNew(seed: 7, onboard: true);
            yield return ClockOffTests.LoadScene();
            var night = Object.FindFirstObjectByType<NightController>();
            Assert.IsTrue(night.IsOnboardingNight);
            yield return night.UntilNightReady();
            var input = Player.GetComponent<PlayerInputAdapter>();
            if (input != null) input.enabled = false;
            yield return null;
        }

        /// <summary>The director stopped (so it no longer hides the markers) and marker 0 shown at <paramref name="point"/>.</summary>
        internal static OnboardingMarker MarkerAt(Vector3 point, float height)
        {
            Director.enabled = false;
            var m = Markers()[0];
            m.ShowAt(point, height);
            return m;
        }

        /// <summary>Stands at <paramref name="from"/> (feet) with the camera looking at <paramref name="at"/>.</summary>
        internal static void Look(Vector3 from, Vector3 at)
        {
            var flat = at - from;
            flat.y = 0f;
            Player.Teleport(from, Quaternion.LookRotation(flat.sqrMagnitude > 1e-4f ? flat.normalized : Vector3.forward));
            Player.Camera.transform.LookAt(at);
        }

        static IEnumerator Settle()
        {
            yield return null;
            yield return null;
        }

        // ───────────────────────────── items 2-3: the arrow ─────────────────────────────

        /// <summary>Rendered over the portal's base, the arrow's head reads bone-white, not green (the old one was #5CFF7A on the portal's green).</summary>
        [UnityTest]
        public IEnumerator Arrow_ReadsBoneWhiteOverThePortalBase()
        {
            yield return NightZero();
            var basePoint = Portal.Active.BaseCentre;
            var m = MarkerAt(basePoint, 1.7f);
            Assert.IsNotNull(m.Body, "the marker knows its body renderer");
            Assert.IsNotNull(m.Rim, "and its green rim");
            Assert.IsTrue(m.Rim.transform.IsChildOf(m.Body.transform), "the rim moves with the arrow");
            var c = m.RimColour;
            Assert.That(c.g, Is.GreaterThan(1.5f * Mathf.Max(c.r, c.b)), "the rim is green");
            var b = m.BodyColour;
            Assert.That(Mathf.Min(b.r, Mathf.Min(b.g, b.b)), Is.GreaterThan(0.75f), "the body is pale");
            Assert.That(Mathf.Max(b.r, Mathf.Max(b.g, b.b)) - Mathf.Min(b.r, Mathf.Min(b.g, b.b)), Is.LessThan(0.15f), "and close to neutral (bone)");

            Look(basePoint + new Vector3(0f, -basePoint.y + 0.05f, -7f), basePoint + Vector3.up * 1.9f);
            m.Tick(0f);
            yield return Settle();
            var cam = Player.Camera;
            var tex = ClockOffTests.RenderCamera(cam, 640, 360);
            try
            {
                // The middle of the head (its widest part), over the portal's swirl and glow.
                var mid = m.ArrowPosition + Vector3.up * 0.4f * m.Pulse;
                var sp = cam.WorldToViewportPoint(mid);
                Assert.That(sp.z, Is.GreaterThan(0f));
                var col = Patch(tex, sp.x, sp.y, 2);
                float lum = 0.2126f * col.r + 0.7152f * col.g + 0.0722f * col.b;
                Assert.That(lum, Is.GreaterThan(0.55f), $"bright ({col})");
                Assert.That(col.r, Is.GreaterThan(0.78f * col.g), $"not green: red keeps up with green ({col})");
                Assert.That(col.b, Is.GreaterThan(0.6f * col.g), $"not green: blue keeps up with green ({col})");
            }
            finally { Object.Destroy(tex); }
        }

        static Color Patch(Texture2D tex, float vx, float vy, int r)
        {
            int cx = Mathf.RoundToInt(vx * tex.width), cy = Mathf.RoundToInt(vy * tex.height);
            Color sum = Color.clear;
            int n = 0;
            for (int y = cy - r; y <= cy + r; y++)
            for (int x = cx - r; x <= cx + r; x++)
            {
                if (x < 0 || y < 0 || x >= tex.width || y >= tex.height) continue;
                sum += tex.GetPixel(x, y);
                n++;
            }
            return n > 0 ? sum / n : Color.clear;
        }

        [UnityTest]
        public IEnumerator Arrow_IsBigger_BobsMore_AndPulses()
        {
            yield return NightZero();
            var m = MarkerAt(Portal.Active.BaseCentre, 1.7f);
            var mesh = m.Body.GetComponent<MeshFilter>().sharedMesh;
            Assert.That(mesh.bounds.size.y, Is.GreaterThan(0.82f * 1.4f), $"about 1.5x the old 0.82 m arrow (is {mesh.bounds.size.y:0.00} m)");
            Assert.That(mesh.bounds.size.x, Is.GreaterThan(0.48f * 1.4f), "and as much wider");
            Assert.That(m.BobHeight, Is.GreaterThanOrEqualTo(0.27f), "a stronger bob than the old 0.18 m");

            var arrow = m.Body.transform;
            float yMin = float.MaxValue, yMax = float.MinValue, sMin = float.MaxValue, sMax = float.MinValue, gMin = float.MaxValue, gMax = float.MinValue;
            var block = new MaterialPropertyBlock();
            int emission = Shader.PropertyToID("_EmissionColor");
            for (int i = 0; i < 180; i++) // 3 s
            {
                m.Tick(1f / 60f);
                yMin = Mathf.Min(yMin, arrow.localPosition.y); yMax = Mathf.Max(yMax, arrow.localPosition.y);
                sMin = Mathf.Min(sMin, arrow.localScale.x); sMax = Mathf.Max(sMax, arrow.localScale.x);
                m.Body.GetPropertyBlock(block);
                float g = block.GetColor(emission).maxColorComponent;
                gMin = Mathf.Min(gMin, g); gMax = Mathf.Max(gMax, g);
            }
            Assert.That(yMax - yMin, Is.GreaterThan(0.5f), "bobs over half a metre, top to bottom");
            Assert.That(sMax / sMin, Is.GreaterThan(1.2f), $"its scale pulses ({sMin:0.00}-{sMax:0.00})");
            Assert.That(gMax / Mathf.Max(0.01f, gMin), Is.GreaterThan(2f), $"its glow pulses ({gMin:0.00}-{gMax:0.00})");
            Assert.IsNotNull(m.transform.Find("GlowPool"), "the glow pool stays");
            yield return null;
        }

        // ───────────────────────────── item 4: the edge chevron ─────────────────────────────

        [Test]
        public void ChevronPlace_OnScreen_None_OffScreen_OnTheEdge_Behind_ToTheSide()
        {
            var size = new Vector2(1920f, 1080f);
            Assert.IsFalse(ObjectiveChevron.Place(new Vector3(0f, 0f, 5f), new Vector3(0.5f, 0.5f, 5f), size, 40f, out _, out _), "on screen: none");

            // In front, far to the left of the view.
            Assert.IsTrue(ObjectiveChevron.Place(new Vector3(-8f, 0f, 2f), new Vector3(-1.2f, 0.5f, 2f), size, 40f, out var c, out float deg));
            Assert.AreEqual(40f, c.x, 0.5f, "on the left edge");
            Assert.AreEqual(540f, c.y, 1f, "level with the target");
            Assert.AreEqual(180f, Mathf.Abs(deg), 1f, "pointing left");

            // In front, above the view.
            Assert.IsTrue(ObjectiveChevron.Place(new Vector3(0f, 6f, 2f), new Vector3(0.5f, 2.5f, 2f), size, 40f, out c, out deg));
            Assert.AreEqual(40f, c.y, 0.5f, "on the top edge");
            Assert.AreEqual(-90f, deg, 1f, "pointing up (screen y is down)");

            // Behind and to the right: the right edge, pointing right (not mirrored by the projection).
            Assert.IsTrue(ObjectiveChevron.Place(new Vector3(3f, 0f, -4f), new Vector3(0.2f, 0.5f, -4f), size, 40f, out c, out deg));
            Assert.AreEqual(1880f, c.x, 0.5f, "on the right edge");
            Assert.AreEqual(0f, deg, 1f, "pointing right");

            // Straight behind: down.
            Assert.IsTrue(ObjectiveChevron.Place(new Vector3(0f, 0f, -4f), new Vector3(0.5f, 0.5f, -4f), size, 40f, out c, out deg));
            Assert.AreEqual(1040f, c.y, 0.5f, "on the bottom edge");
            Assert.AreEqual(90f, deg, 1f, "pointing down");
        }

        [UnityTest]
        public IEnumerator Chevron_ShowsOnTheEdgeTowardAnOffScreenTarget_HiddenOnScreenOrWithout()
        {
            yield return NightZero();
            var chev = Object.FindFirstObjectByType<ObjectiveChevron>();
            Assert.IsNotNull(chev, "the scene has the objective chevron");
            var doc = chev.GetComponent<UIDocument>();
            Assert.IsNotNull(doc.panelSettings, "on a panel");
            Director.enabled = false;
            foreach (var mk in Markers()) mk.Hide();
            chev.Tick(0.016f);
            Assert.IsFalse(chev.Showing, "no objective target: no chevron");

            var target = Portal.Active.BaseCentre;
            var m = MarkerAt(target, 1.7f);
            var at = target + new Vector3(0f, -target.y + 0.05f, -9f);
            Look(at, target + Vector3.up * 1.5f);
            chev.Tick(0.016f);
            Assert.IsFalse(chev.Showing, "the target on screen: no chevron");

            // Turned 90 degrees right: the target is off to the left.
            Look(at, at + Vector3.right * 10f + Vector3.up * 1.6f);
            chev.Tick(0.016f);
            Assert.IsTrue(chev.Showing, "the target off screen: the chevron");
            Assert.That(chev.ScreenPoint.x, Is.LessThan(chev.PanelSize.x * 0.1f), "on the left edge");
            Assert.AreEqual(180f, Mathf.Abs(chev.Degrees), 25f, "pointing left");

            // Turned round: the target behind, a little to the right of straight back once we turn slightly left.
            Look(at, at + new Vector3(-2f, 1.6f, -10f));
            chev.Tick(0.016f);
            Assert.IsTrue(chev.Showing, "the target behind: the chevron");
            var p = chev.ScreenPoint;
            var size = chev.PanelSize;
            Assert.IsTrue(p.x < size.x * 0.1f || p.x > size.x * 0.9f || p.y < size.y * 0.1f || p.y > size.y * 0.9f, $"on an edge ({p} of {size})");

            m.Hide();
            chev.Tick(0.016f);
            Assert.IsFalse(chev.Showing, "the marker gone: no chevron");
        }

        /// <summary>Review follow-up (2026-11-22): no chevron while the big Dawn countdown is up; it comes back after.</summary>
        [UnityTest]
        public IEnumerator Chevron_HiddenWhileTheDawnCountdownIsUp()
        {
            yield return NightZero();
            var d = Director;
            var chev = Object.FindFirstObjectByType<ObjectiveChevron>();
            ToDawn(d);
            Assert.IsTrue(d.CountingDown);
            var target = Portal.Active.BaseCentre;
            var at = target + new Vector3(0f, -target.y + 0.05f, -9f);
            MarkerAt(target, 1.7f); // the director stops (CountingDown stays as it was)
            Look(at, at + Vector3.right * 10f + Vector3.up * 1.6f); // the target off to the left
            chev.Tick(0.016f);
            Assert.IsFalse(chev.Showing, "the countdown is the thing to watch: no chevron");

            // The countdown runs out and DAWN fades; then the same off-screen target gets its chevron.
            d.enabled = true;
            Time.captureDeltaTime = 0.1f;
            for (int i = 0; i < 200 && (d.CountingDown || GameSession.Current.Clock.Phase != NightPhase.Overtime); i++) yield return null;
            Time.captureDeltaTime = 0f;
            Assert.IsFalse(d.CountingDown, "the countdown is over");
            MarkerAt(target, 1.7f);
            Look(at, at + Vector3.right * 10f + Vector3.up * 1.6f);
            chev.Tick(0.016f);
            Assert.IsTrue(chev.Showing, "after the countdown the chevron is back");
        }

        // ───────────────────────────── item 5: the Dawn countdown ─────────────────────────────

        [Test]
        public void CountdownBeat_FivePops_ThenDawnHoldsAndFades()
        {
            var seen = new List<int>();
            for (float r = 5f; r > 0f; r -= 0.05f)
            {
                Assert.IsTrue(DawnCountdownBeat.Frame(false, r, 0f, out int text, out float scale, out float alpha));
                if (seen.Count == 0 || seen[seen.Count - 1] != text) seen.Add(text);
                Assert.That(alpha, Is.InRange(0.6f, 1f));
                Assert.That(scale, Is.InRange(1f, DawnCountdownBeat.PopScale + 1e-4f));
            }
            CollectionAssert.AreEqual(new[] { 4, 3, 2, 1, 0 }, seen, "5, 4, 3, 2, 1");
            DawnCountdownBeat.Frame(false, 3f, 0f, out _, out float atStart, out _);
            DawnCountdownBeat.Frame(false, 2.5f, 0f, out _, out float later, out _);
            Assert.That(atStart, Is.GreaterThan(1.3f), "each number pops in big (3.0 is the start of the 3)");
            Assert.AreEqual(1f, later, 1e-3f, "and settles within the second");

            Assert.IsTrue(DawnCountdownBeat.Frame(true, 0f, 0.1f, out int t, out _, out float a0));
            Assert.AreEqual(DawnCountdownBeat.Dawn, t);
            Assert.AreEqual("DAWN", DawnCountdownBeat.Texts[t]);
            Assert.AreEqual(1f, a0, 1e-4f);
            Assert.IsTrue(DawnCountdownBeat.Frame(true, 0f, DawnCountdownBeat.DawnHold + DawnCountdownBeat.DawnFade * 0.5f, out _, out _, out float half));
            Assert.AreEqual(0.5f, half, 0.01f, "fading");
            Assert.IsFalse(DawnCountdownBeat.Frame(true, 0f, DawnCountdownBeat.DawnHold + DawnCountdownBeat.DawnFade + 0.01f, out _, out _, out _), "gone");
            foreach (var s in DawnCountdownBeat.Texts)
                foreach (char ch in s) Assert.That((int)ch, Is.InRange(32, 126), "ASCII (Creepster's static atlas)");
        }

        /// <summary>Walks the director to the Dawn step the way its own steps complete (the condition-free path).</summary>
        internal static void ToDawn(OnboardingDirector d)
        {
            for (int guard = 0; guard < 16 && d.Flow.Current < OnboardingStep.Dawn; guard++) d.Flow.Complete(d.Flow.Current);
            Assert.AreEqual(OnboardingStep.Dawn, d.Flow.Current);
        }

        [UnityTest]
        public IEnumerator DawnCountdown_BigCentre_FiveToOne_ThenDawn_WhileTheGravesSink()
        {
            yield return NightZero();
            var d = Director;
            var view = Object.FindFirstObjectByType<DawnCountdownView>();
            Assert.IsNotNull(view, "the scene has the Dawn countdown");
            Assert.IsFalse(d.CountingDown, "nothing before Dawn");
            view.Tick();
            Assert.IsFalse(view.Showing);

            ToDawn(d);
            Assert.IsTrue(d.CountingDown, "Now watch this: the countdown is on");
            view.Tick();
            Assert.IsTrue(view.Showing);
            Assert.AreEqual("5", view.Label.text);
            Assert.That(view.Label.style.fontSize.value.value, Is.GreaterThanOrEqualTo(120f), "big");

            var s = GameSession.Current;
            var texts = new List<string>();
            var pops = new List<float>();
            bool dawnWhileOvertime = false, overtimeSeen = false;
            Time.captureDeltaTime = 0.05f;
            for (int i = 0; i < 400 && (d.CountingDown || !overtimeSeen); i++)
            {
                yield return null;
                if (!d.CountingDown) continue;
                view.Tick();
                string txt = view.Text;
                if (texts.Count == 0 || texts[texts.Count - 1] != txt) { texts.Add(txt); pops.Add(view.CurrentScale); }
                if (s.Clock.Phase == NightPhase.Overtime)
                {
                    overtimeSeen = true;
                    if (txt == "DAWN" && view.Showing) dawnWhileOvertime = true;
                }
            }
            Time.captureDeltaTime = 0f;
            CollectionAssert.AreEqual(new[] { "5", "4", "3", "2", "1", "DAWN" }, texts, "5-4-3-2-1, then DAWN");
            for (int i = 1; i < pops.Count; i++) Assert.That(pops[i], Is.GreaterThan(1.15f), $"{texts[i]} pops in");
            Assert.IsTrue(dawnWhileOvertime, "DAWN shows while the graves sink (overtime)");
            Assert.IsFalse(d.CountingDown, "and goes once it has faded");
            view.Tick();
            Assert.IsFalse(view.Showing);
            Assert.AreEqual(NightPhase.Overtime, s.Clock.Phase);
        }

        [UnityTest]
        public IEnumerator Marker_Chevron_Countdown_AllocateNothingPerFrame()
        {
            yield return NightZero();
            var d = Director;
            var chev = Object.FindFirstObjectByType<ObjectiveChevron>();
            var view = Object.FindFirstObjectByType<DawnCountdownView>();
            ToDawn(d);
            d.enabled = false;
            var target = Portal.Active.BaseCentre;
            var m = MarkerAt(target, 1.7f);
            var at = target + new Vector3(0f, -target.y + 0.05f, -9f);
            Look(at, at + Vector3.right * 10f + Vector3.up * 1.6f);
            for (int i = 0; i < 10; i++) { m.Tick(1f / 60f); chev.Tick(1f / 60f); view.Tick(); }
            // The chevron stands down while the countdown is up (review follow-up, 2026-11-22): measured hidden here, shown below.
            Assert.IsTrue(view.Showing && !chev.Showing, "the countdown up, the chevron hidden for it");
            long before = System.GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 120; i++)
            {
                m.Tick(1f / 60f);
                chev.Tick(1f / 60f);
                view.Tick();
            }
            Assert.AreEqual(0, System.GC.GetAllocatedBytesForCurrentThread() - before, "the marker, chevron and countdown allocate nothing per frame (the director's own Tick: OnboardingSceneTests)");

            // After the countdown: the chevron up, pointing at the same off-screen target.
            d.enabled = true;
            Time.captureDeltaTime = 0.1f;
            for (int i = 0; i < 200 && (d.CountingDown || GameSession.Current.Clock.Phase != NightPhase.Overtime); i++) yield return null;
            Time.captureDeltaTime = 0f;
            m = MarkerAt(target, 1.7f);
            Look(at, at + Vector3.right * 10f + Vector3.up * 1.6f);
            for (int i = 0; i < 10; i++) { m.Tick(1f / 60f); chev.Tick(1f / 60f); }
            Assert.IsTrue(chev.Showing, "the chevron up while measured");
            before = System.GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 120; i++)
            {
                m.Tick(1f / 60f);
                chev.Tick(1f / 60f);
            }
            Assert.AreEqual(0, System.GC.GetAllocatedBytesForCurrentThread() - before, "the marker and a showing chevron allocate nothing per frame");
        }
    }

    /// <summary>
    /// Review shots for Night 0's polish (Explicit; <c>-testFilter OnboardingPolishShotTests</c>): the arrow over the
    /// portal's base and over the grass, the edge chevron, the Dawn countdown's 5 and its DAWN, in
    /// <c>Review/onboarding/</c>.
    /// </summary>
    [Explicit]
    public class OnboardingPolishShotTests
    {
        string _folder;

        [SetUp]
        public void SetUp()
        {
            OnboardingPolishTests.ForgetLoot();
            _folder = Path.Combine(Path.GetTempPath(), "gs_onboarding_shots_" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_folder);
            SaveStore.PathOverride = _folder;
            RunRequest.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            Time.captureDeltaTime = 0f;
            RunRequest.Clear();
            SaveStore.PathOverride = null;
            try { if (Directory.Exists(_folder)) Directory.Delete(_folder, true); } catch (IOException) { }
            OnboardingPolishTests.ForgetLoot();
        }

        static string Dir
        {
            get
            {
                string d = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Review", "onboarding");
                Directory.CreateDirectory(d);
                return d;
            }
        }

        [UnityTest]
        public IEnumerator CaptureOnboardingPolishShots()
        {
            yield return OnboardingPolishTests.NightZero();
            var d = OnboardingPolishTests.Director;
            var cam = OnboardingPolishTests.Player.Camera;
            const int W = 1280, H = 720;

            // The arrow over the portal's base, from the walk in.
            var basePoint = Portal.Active.BaseCentre;
            var m = OnboardingPolishTests.MarkerAt(basePoint, 1.7f);
            var at = basePoint + new Vector3(-1.2f, -basePoint.y + 0.05f, -7.5f);
            OnboardingPolishTests.Look(at, basePoint + Vector3.up * 1.7f);
            m.Tick(0.3f);
            yield return null;
            Save(ClockOffTests.RenderCamera(cam, W, H), "arrow_over_portal_base.png");

            // Over the grass: the Night 0 grave on the lawn.
            var grave = Object.FindFirstObjectByType<GraveyardGenerator>().Spawned[0].transform.position;
            m.ShowAt(grave, 1.5f);
            OnboardingPolishTests.Look(grave + new Vector3(2.5f, 0.05f, -5.5f), grave + Vector3.up * 1.3f);
            m.Tick(0.3f);
            yield return null;
            Save(ClockOffTests.RenderCamera(cam, W, H), "arrow_over_grass.png");

            // UI shots: the chevron's and the countdown's documents drawn into a texture over the camera.
            var chev = Object.FindFirstObjectByType<ObjectiveChevron>();
            var view = Object.FindFirstObjectByType<DawnCountdownView>();
            var chevDoc = chev.GetComponent<UIDocument>();
            var viewDoc = view.GetComponent<UIDocument>();
            var original = chevDoc.panelSettings;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
            var settings = Object.Instantiate(original);
            settings.targetTexture = rt;
            settings.clearColor = true;
            settings.colorClearValue = Color.clear;
            chevDoc.panelSettings = settings;
            viewDoc.panelSettings = settings;
            try
            {
                for (int i = 0; i < 3; i++) yield return null;
                // The grave off to the left.
                var stand = grave + new Vector3(0f, 0.05f, -6f);
                OnboardingPolishTests.Look(stand, stand + new Vector3(10f, 1.4f, 1f));
                for (int i = 0; i < 4; i++) { chev.Tick(0.016f); yield return null; }
                yield return Composite(ClockOffTests.RenderCamera(cam, W, H), rt, "chevron_offscreen_left.png");
                // Behind.
                OnboardingPolishTests.Look(stand, stand + new Vector3(-3f, 1.4f, -10f));
                for (int i = 0; i < 4; i++) { chev.Tick(0.016f); yield return null; }
                yield return Composite(ClockOffTests.RenderCamera(cam, W, H), rt, "chevron_behind.png");
                m.Hide();
                chev.Tick(0.016f);

                // The countdown: 5 as it pops, then DAWN.
                d.enabled = true;
                OnboardingPolishTests.ToDawn(d);
                OnboardingPolishTests.Look(stand + new Vector3(0f, 0f, -2f), grave + Vector3.up * 0.6f);
                Time.captureDeltaTime = 0.05f;
                yield return null;
                view.Tick();
                yield return null;
                yield return Composite(ClockOffTests.RenderCamera(cam, W, H), rt, "dawn_countdown_5.png");
                var s = GameSession.Current;
                for (int i = 0; i < 400 && s.Clock.Phase != NightPhase.Overtime; i++) yield return null;
                for (int i = 0; i < 10; i++) yield return null; // 0.5 s into DAWN, the graves sinking
                view.Tick();
                yield return null;
                yield return Composite(ClockOffTests.RenderCamera(cam, W, H), rt, "dawn_countdown_dawn.png");
                Time.captureDeltaTime = 0f;
            }
            finally
            {
                chevDoc.panelSettings = original;
                viewDoc.panelSettings = original;
                Object.Destroy(settings);
                rt.Release();
                Object.Destroy(rt);
            }
            Debug.Log("[OnboardingPolishShotTests] shots in " + Dir);
        }

        static void Save(Texture2D tex, string file)
        {
            File.WriteAllBytes(Path.Combine(Dir, file), tex.EncodeToPNG());
            Object.Destroy(tex);
        }

        static IEnumerator Composite(Texture2D back, RenderTexture rt, string file)
        {
            yield return null; // the panel repaints into rt
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var ui = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            ui.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            ui.Apply();
            RenderTexture.active = prev;
            var b = back.GetPixels32();
            var u = ui.GetPixels32();
            for (int i = 0; i < b.Length && i < u.Length; i++)
            {
                float a = u[i].a / 255f;
                b[i] = new Color32(
                    (byte)Mathf.Clamp(u[i].r * a + b[i].r * (1f - a), 0, 255),
                    (byte)Mathf.Clamp(u[i].g * a + b[i].g * (1f - a), 0, 255),
                    (byte)Mathf.Clamp(u[i].b * a + b[i].b * (1f - a), 0, 255), 255);
            }
            back.SetPixels32(b);
            back.Apply();
            Save(back, file);
            Object.Destroy(ui);
        }
    }
}
