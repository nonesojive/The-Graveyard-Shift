using System.Collections;
using System.IO;
using GraveyardShift.Core.Onboarding;
using GraveyardShift.Core.Save;
using GraveyardShift.Data;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Progression;
using GraveyardShift.Gameplay.Save;
using GraveyardShift.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// Linda's dialogue in the real scene (intro/onboarding Task 7): a speech bubble over her head when the player is
    /// near and she is on screen, the bottom box with her name otherwise (5 m in, 6 m out); lines type at 40 a second and
    /// E (or a click) finishes them; E on a finished line that waits for it moves the director on and does nothing else;
    /// the "HELLO my name is" sticker sanitizes the name into the session and holds the player while it is up.
    /// </summary>
    [Ignore("redone after the map and core loop are stable")]
    public class OnboardingUiTests
    {
        string _folder;

        [SetUp]
        public void SetUp()
        {
            ForgetLoot();
            _folder = Path.Combine(Path.GetTempPath(), "gs_onboarding_ui_" + System.Guid.NewGuid().ToString("N"));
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

        static void ForgetLoot()
        {
            var reset = typeof(LootPickup).GetMethod("ResetStatics", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Assert.IsNotNull(reset, "LootPickup.ResetStatics was renamed or removed");
            reset.Invoke(null, null);
        }

        // ───────────────────────────── helpers ─────────────────────────────

        static OnboardingDirector Director => Object.FindFirstObjectByType<OnboardingDirector>();
        /// <summary>Linda's box (the scene also has Gary's, the same component named "Gary", since 2026-11-22).</summary>
        internal static LindaDialogue Dialogue => DialogueOf("Linda");

        internal static LindaDialogue DialogueOf(string speaker)
        {
            foreach (var d in Object.FindObjectsByType<LindaDialogue>(FindObjectsSortMode.None))
                if (d.SpeakerName == speaker) return d;
            return null;
        }
        static NameSticker Sticker => Object.FindFirstObjectByType<NameSticker>();
        static FirstPersonMotor Player => Object.FindFirstObjectByType<FirstPersonMotor>();
        static PlayerInputAdapter Adapter => Player.GetComponent<PlayerInputAdapter>();

        /// <summary>Night 0 from a New Shift with the onboarding; the player's own input is off; Linda is at the stair top.</summary>
        static IEnumerator Ready()
        {
            RunRequest.StartNew(seed: 7, onboard: true);
            yield return ClockOffTests.LoadScene();
            var night = Object.FindFirstObjectByType<NightController>();
            Assert.IsTrue(night.IsOnboardingNight);
            yield return night.UntilNightReady();
            Assert.IsNotNull(Dialogue, "the scene has Linda's dialogue");
            Assert.IsNotNull(Sticker, "the scene has the name sticker");
            Assert.AreSame(Dialogue, Director.Speaker, "the director speaks through the real dialogue from the start (no silent fallback)");
            Adapter.enabled = false; // the tests move the player themselves
            for (int i = 0; i < 3; i++) yield return null; // her teleport in
            Assert.IsTrue(Director.Linda.gameObject.activeSelf, "Linda is at the stair top");
            Assert.AreEqual(OnboardingLines.NameStickerAfter, Dialogue.CurrentId, "she opens with the nametag line");
        }

        /// <summary>Stands <paramref name="distance"/> m east of Linda, facing her (or facing away).</summary>
        static IEnumerator StandAt(float distance, bool facing = true)
        {
            var linda = Director.Linda;
            var pos = linda.position + Vector3.right * distance + Vector3.up * 0.05f;
            Player.Teleport(pos, Quaternion.LookRotation(facing ? Vector3.left : Vector3.right));
            yield return null;
            yield return null;
        }

        static void TickFor(LindaDialogue d, float seconds, float dt = 0.01f)
        {
            for (float t = 0f; t < seconds; t += dt) d.Tick(dt);
        }

        // ───────────────────────────── tests ─────────────────────────────

        [UnityTest]
        public IEnumerator Near_ShowsBubble_Away_ShowsBox_WithHysteresis()
        {
            yield return Ready();
            var d = OnboardingUiTests.Dialogue;
            yield return StandAt(4f);
            Assert.AreEqual(DialogueMode.Bubble, d.Mode, $"4 m and on screen: the bubble ({d.Distance:F2} m)");
            yield return StandAt(5.5f);
            Assert.AreEqual(DialogueMode.Bubble, d.Mode, $"5.5 m after being near stays the bubble ({d.Distance:F2} m)");
            yield return StandAt(6.5f);
            Assert.AreEqual(DialogueMode.Box, d.Mode, $"past 6 m: the box ({d.Distance:F2} m)");
            yield return StandAt(5.5f);
            Assert.AreEqual(DialogueMode.Box, d.Mode, $"5.5 m coming back in stays the box ({d.Distance:F2} m)");
            yield return StandAt(4f);
            Assert.AreEqual(DialogueMode.Bubble, d.Mode, $"back within 5 m: the bubble ({d.Distance:F2} m)");
            Assert.AreEqual(DisplayStyle.Flex, d.Bubble.resolvedStyle.display);
            Assert.AreEqual(DisplayStyle.None, d.Box.resolvedStyle.display);
            Assert.AreEqual("Linda", d.NameLabel.text, "the box carries her name");
        }

        [UnityTest]
        public IEnumerator OffScreen_ShowsBox()
        {
            yield return Ready();
            var d = OnboardingUiTests.Dialogue;
            yield return StandAt(3f, facing: false);
            Assert.AreEqual(DialogueMode.Box, d.Mode, "near but behind the player: the box");
            yield return StandAt(3f, facing: true);
            Assert.AreEqual(DialogueMode.Bubble, d.Mode, "turned to face her: the bubble");
        }

        [UnityTest]
        public IEnumerator Typing_Finishes_OnE()
        {
            yield return Ready();
            var d = OnboardingUiTests.Dialogue;
            var dir = Director;
            var carry = Object.FindFirstObjectByType<NightController>().PlayerStack;
            // Something in the player's hands: E with nothing aimed at would toss it.
            var boneDef = UnityEditor.AssetDatabase.LoadAssetAtPath<LootDef>("Assets/_Game/Data/Loot/Loot_Bones.asset");
            var at = Player.transform.position + Vector3.left * 3f;
            var bone = LootPickup.Spawn(new LootItem(boneDef), at, at);
            for (float t = 0f; t < 2f && !bone.IsCollectable; t += Time.deltaTime) yield return null;
            Assert.IsTrue(carry.TryAdd(bone), "the player holds a bone");

            d.Say(OnboardingLines.For(Core.Onboarding.OnboardingStep.Arrival)[0], "Ada"); // the line types again
            Assert.IsTrue(d.Typing, "the line types out");
            Assert.IsFalse(dir.WaitingForE, "not waiting while it types");
            Adapter.PressInteract();
            Assert.IsFalse(d.Typing, "E finished the typing");
            Assert.AreEqual(d.FullText, d.BubbleLabel.text, "the whole line shows");
            Assert.IsTrue(dir.WaitingForE, "now it waits for E");
            Assert.IsFalse(Sticker.IsOpen, "the first E only finished the line");
            Assert.AreEqual(1, carry.Count, "E on her line tossed nothing");

            Adapter.PressInteract();
            Assert.IsTrue(Sticker.IsOpen, "the second E moves on: the name sticker after the nametag line");
            Assert.AreEqual(1, carry.Count, "E that advances Linda's line does nothing else");
            Assert.IsTrue(dir.ConsumedEThisFrame, "the HUD is told E was Linda's this frame");

            // A click also finishes a typing line (and still works the target: it is not eaten).
            d.Say(new DialogueLine("test.click", "A line long enough to still be typing."), "Ada");
            Assert.IsTrue(d.Typing);
            dir.SkipTyping();
            Assert.IsFalse(d.Typing, "a click finished the typing");
        }

        /// <summary>
        /// Fix round 1: during an E-step (Arrival), an interjection that has finished typing waits for nothing, so E is
        /// the player's as always: it picks up the loot in front of them, and Linda's flow does not move.
        /// </summary>
        [UnityTest]
        public IEnumerator E_AfterAnInterjectionHasTyped_IsThePlayers()
        {
            yield return Ready();
            var d = OnboardingUiTests.Dialogue;
            var dir = Director;
            var carry = Object.FindFirstObjectByType<NightController>().PlayerStack;
            var boneDef = UnityEditor.AssetDatabase.LoadAssetAtPath<LootDef>("Assets/_Game/Data/Loot/Loot_Bones.asset");
            var fwd = Player.transform.forward;
            fwd.y = 0f;
            var at = Player.transform.position + fwd.normalized * 1.5f;
            at.y = Player.transform.position.y;
            var bone = LootPickup.Spawn(new LootItem(boneDef), at, at);
            for (float t = 0f; t < 2f && !bone.IsCollectable; t += Time.deltaTime) yield return null;
            Assert.IsTrue(bone.IsCollectable, "the bone has landed");

            d.SayOnce(OnboardingLines.NotYet, "Ada");
            d.FinishTyping();
            Assert.AreEqual(OnboardingLines.NotYet.Id, d.CurrentId, "the interjection is up, typed");
            Assert.IsFalse(d.Typing);
            Assert.IsFalse(dir.WaitingForE, "nothing waits for E");
            Assert.AreEqual(0, carry.Count);

            Player.Camera.transform.LookAt(bone.transform.position + Vector3.up * 0.1f);
            Adapter.PressInteract();
            Assert.IsTrue(System.Linq.Enumerable.Contains(carry.Carried, bone), "E picked the bone up, as it would without Linda");
            Assert.IsFalse(dir.ConsumedEThisFrame, "Linda did not take E");
            Assert.IsFalse(Sticker.IsOpen, "her flow did not move");
            Assert.AreEqual(Core.Onboarding.OnboardingStep.Arrival, dir.Flow.Current);
        }

        [UnityTest]
        public IEnumerator NameSticker_Field_TakesOnlyNameCharacters()
        {
            yield return Ready();
            var sticker = Sticker;
            string got = null;
            sticker.Open(n => got = n);
            sticker.Field.value = "Zoë Иван 7";
            Assert.AreEqual("Zo  7", sticker.Field.value, "accented and non-Latin letters never show in the field");
            sticker.Confirm();
            Assert.AreEqual("Zo  7", got);
            Assert.AreEqual("Zo 7", GameSession.Current.PlayerName);
            Assert.AreEqual("Sam", NameSticker.Filter("Sam"));
            Assert.AreEqual("bSam", NameSticker.Filter("<b>Sam"));
        }

        [UnityTest]
        public IEnumerator StepLine_AutoAdvances()
        {
            yield return Ready();
            var d = OnboardingUiTests.Dialogue;
            var step = new DialogueLine("test.step", "Short line.");
            d.Say(step, "Ada");
            TickFor(d, step.Text.Length / LindaDialogue.CharsPerSecond + 0.05f);
            Assert.IsFalse(d.Typing, "typed at 40 a second");
            Assert.IsFalse(d.Settled);
            Assert.IsFalse(d.WaitingForE, "a step line never waits for E");
            TickFor(d, LindaDialogue.AutoAdvanceAfter);
            Assert.IsTrue(d.Settled, "it advanced by itself after its hold");
            Assert.IsFalse(d.WaitingForE);
            Assert.AreEqual("test.step", d.CurrentId, "a step's line stays up until the step changes");

            // An interjection plays, then the step line comes back whole.
            d.SayOnce(OnboardingLines.NotYet, "Ada");
            Assert.AreEqual(OnboardingLines.NotYet.Id, d.CurrentId);
            Assert.IsFalse(d.WaitingForE);
            TickFor(d, OnboardingLines.NotYet.Text.Length / LindaDialogue.CharsPerSecond + LindaDialogue.AutoAdvanceAfter + 0.1f);
            Assert.AreEqual("test.step", d.CurrentId, "the step's line came back after the interjection");
            Assert.IsFalse(d.Typing, "whole, not typed again");

            // A line that waits for E does not advance by itself.
            var eLine = new DialogueLine("test.e", "Press E.", true);
            d.Say(eLine, "Ada");
            TickFor(d, 6f);
            Assert.AreEqual("test.e", d.CurrentId);
            Assert.IsTrue(d.WaitingForE, "it waits for E");
        }

        [UnityTest]
        public IEnumerator NameSticker_SanitizesAndSetsTheName()
        {
            yield return Ready();
            var d = OnboardingUiTests.Dialogue;
            var dir = Director;
            d.FinishTyping();
            Assert.IsTrue(dir.WaitingForE);
            Adapter.PressInteract();
            var sticker = Sticker;
            Assert.IsTrue(sticker.IsOpen, "the sticker is up after the nametag line");
            Assert.AreEqual(PlayerName.MaxLength, sticker.Field.maxLength, "up to 16 characters");
            Assert.AreEqual("HELLO", sticker.HelloLabel.text);
            yield return null;
            Assert.IsTrue(InputGate.Blocked, "the player is held and the cursor free while it is up");
            sticker.Field.value = "  <b>Sam  ";
            sticker.Confirm();
            Assert.IsFalse(sticker.IsOpen);
            Assert.AreEqual("bSam", GameSession.Current.PlayerName, "the sanitized name is the run's");
            yield return null;
            yield return null;
            Assert.IsFalse(InputGate.Blocked, "released (and the cursor re-locked) once it is down");
            Assert.AreEqual(Core.Onboarding.OnboardingStep.Terms, dir.Flow.Current, "the director moved on");
            StringAssert.Contains("bSam", d.FullText, "her next line uses the name");
        }

        static bool FieldFocused(NameSticker sticker)
        {
            var f = sticker.Field.panel?.focusController?.focusedElement as VisualElement;
            return f != null && (f == sticker.Field || sticker.Field.Contains(f));
        }

        /// <summary>Final review 6: Esc over the sticker, then Resume: typing goes into the field again without a click.</summary>
        [UnityTest]
        public IEnumerator NameSticker_RefocusesAfterThePauseMenu()
        {
            yield return Ready();
            Dialogue.FinishTyping();
            Adapter.PressInteract();
            var sticker = Sticker;
            Assert.IsTrue(sticker.IsOpen);
            for (int i = 0; i < 3; i++) yield return null;
            Assert.IsTrue(FieldFocused(sticker), "the field has focus when the sticker opens");

            var menu = PauseMenu.Active;
            Assert.IsNotNull(menu, "the scene has the Esc menu");
            menu.Open();
            for (int i = 0; i < 3; i++) yield return null;
            Assert.IsFalse(FieldFocused(sticker), "the Esc menu has focus while it is up (no refocus while paused)");
            menu.Resume();
            for (int i = 0; i < 3; i++) yield return null;
            Assert.IsTrue(sticker.IsOpen, "the sticker is still up");
            Assert.IsTrue(FieldFocused(sticker), "the field has focus again after Resume");
        }

        [UnityTest]
        public IEnumerator NameSticker_Blank_GivesDefault()
        {
            yield return Ready();
            GameSession.Current.PlayerName = "Zed";
            var sticker = Sticker;
            string got = null;
            sticker.Open(n => got = n);
            Assert.IsTrue(sticker.IsOpen);
            sticker.Field.value = "   ";
            Assert.IsNotNull(sticker.Field.panel, "the sticker is on a panel");
            // Enter confirms.
            using (var e = KeyDownEvent.GetPooled('\n', KeyCode.Return, EventModifiers.None))
            {
                e.target = sticker.Field;
                sticker.Field.SendEvent(e);
            }
            for (int i = 0; i < 3 && sticker.IsOpen; i++) yield return null;
            Assert.IsFalse(sticker.IsOpen, "Enter confirmed");
            Assert.AreEqual("   ", got, "the callback gets what was typed");
            Assert.AreEqual(PlayerName.Default, GameSession.Current.PlayerName, "blank confirms the default");
        }

        [UnityTest]
        public IEnumerator Text_IsSetOnlyOnChange_NoAllocPerFrame()
        {
            yield return Ready();
            var d = OnboardingUiTests.Dialogue;
            yield return StandAt(4f);
            Assert.AreEqual(DialogueMode.Bubble, d.Mode);
            var line = new DialogueLine("test.alloc", "Forty characters of text, give or take.");
            d.Say(line, "Ada");
            d.Tick(0f); // warm up
            int sets0 = d.TextSets;
            long typing0 = System.GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 200; i++) d.Tick(0.005f); // 1 s: the 39 letters, a letter every 5 frames
            long typingBytes = System.GC.GetAllocatedBytesForCurrentThread() - typing0;
            int typingSets = d.TextSets - sets0;
            Assert.IsFalse(d.Typing);
            Assert.Greater(typingSets, 0);
            Assert.LessOrEqual(typingSets, line.Text.Length, "the text is set when a letter appears, not every frame");
            Assert.AreEqual(0, typingBytes, "typing allocates nothing per frame (the steps are made when the line changes)");

            for (int i = 0; i < 10; i++) d.Tick(1f / 60f);
            int sets1 = d.TextSets;
            long before = System.GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 120; i++) d.Tick(1f / 60f);
            long bytes = System.GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.AreEqual(sets1, d.TextSets, "a steady line sets no text");
            Assert.AreEqual(0, bytes, "a steady line (bubble placement included) allocates nothing");

            yield return StandAt(9f);
            Assert.AreEqual(DialogueMode.Box, d.Mode);
            for (int i = 0; i < 10; i++) d.Tick(1f / 60f);
            before = System.GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 120; i++) d.Tick(1f / 60f);
            Assert.AreEqual(0, System.GC.GetAllocatedBytesForCurrentThread() - before, "the box allocates nothing either");
        }
    }

    /// <summary>
    /// Review shots (Explicit; writes Review/onboarding/): the bubble near Linda, the box away from her, the name sticker.
    /// The dialogue's panel is drawn into a RenderTexture over a render of the player camera (batch mode draws no game
    /// view). Run with -testFilter OnboardingUiShotTests.
    /// </summary>
    [Explicit]
    public class OnboardingUiShotTests
    {
        [UnityTest]
        public IEnumerator ReviewShots()
        {
            RunRequest.StartNew(seed: 7, onboard: true);
            yield return ClockOffTests.LoadScene();
            var night = Object.FindFirstObjectByType<NightController>();
            yield return night.UntilNightReady();
            var dir = Object.FindFirstObjectByType<OnboardingDirector>();
            var d = OnboardingUiTests.Dialogue;
            var sticker = Object.FindFirstObjectByType<NameSticker>();
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            player.GetComponent<PlayerInputAdapter>().enabled = false;
            var cam = player.Camera;
            for (int i = 0; i < 3; i++) yield return null;
            string folder = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Review", "onboarding");
            Directory.CreateDirectory(folder);

            const int W = 1280, H = 720;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
            var docs = new[] { d.GetComponent<UIDocument>(), sticker.GetComponent<UIDocument>() };
            var original = docs[0].panelSettings;
            var settings = Object.Instantiate(original);
            settings.targetTexture = rt;
            settings.clearColor = true;
            settings.colorClearValue = Color.clear;
            foreach (var doc in docs) doc.panelSettings = settings;
            for (int i = 0; i < 4; i++) yield return null;

            var linda = dir.Linda;
            // Her summon-in (GraveSummon.Appear) plays out first: 3 s of game time at a fixed step.
            Time.captureDeltaTime = 1f / 30f;
            for (int i = 0; i < 90; i++) yield return null;
            Time.captureDeltaTime = 0f;
            Assert.Greater(linda.localScale.y, 0.5f, "Linda has finished appearing");
            var line = OnboardingLines.For(Core.Onboarding.OnboardingStep.Terms)[2];
            // The bubble: 3.5 m off, a little to the side, looking at her.
            var toward = Quaternion.Euler(0f, 25f, 0f) * Vector3.right;
            player.Teleport(linda.position + toward * 3.5f + Vector3.up * 0.05f, Quaternion.LookRotation(-toward));
            d.Say(line, "Sam");
            d.FinishTyping();
            for (int i = 0; i < 4; i++) yield return null;
            Assert.AreEqual(DialogueMode.Bubble, d.Mode);
            Shot(cam, rt, Path.Combine(folder, "bubble.png"));

            // The box: well away from her.
            player.Teleport(linda.position + toward * 11f + Vector3.up * 0.05f, Quaternion.LookRotation(Vector3.forward));
            d.Say(line, "Sam");
            d.FinishTyping();
            for (int i = 0; i < 4; i++) yield return null;
            Assert.AreEqual(DialogueMode.Box, d.Mode);
            Shot(cam, rt, Path.Combine(folder, "box.png"));

            // The sticker, over the nametag line in the bubble.
            player.Teleport(linda.position + toward * 3.5f + Vector3.up * 0.05f, Quaternion.LookRotation(-toward));
            d.Say(OnboardingLines.For(Core.Onboarding.OnboardingStep.Arrival)[0], "Sam");
            d.FinishTyping();
            sticker.Open(_ => { });
            sticker.Field.value = "Sam";
            for (int i = 0; i < 4; i++) yield return null;
            Shot(cam, rt, Path.Combine(folder, "sticker.png"));
            sticker.Confirm();

            foreach (var doc in docs) doc.panelSettings = original;
            Object.Destroy(settings);
            rt.Release();
            Object.Destroy(rt);
            Debug.Log($"[OnboardingUiShotTests] shots in {folder}");
        }

        static void Shot(Camera cam, RenderTexture ui, string path)
        {
            int w = ui.width, h = ui.height;
            var back = ClockOffTests.RenderCamera(cam, w, h);
            var prev = RenderTexture.active;
            RenderTexture.active = ui;
            var u = new Texture2D(w, h, TextureFormat.RGBA32, false);
            u.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            u.Apply();
            RenderTexture.active = prev;
            var b = back.GetPixels32();
            var p = u.GetPixels32();
            for (int i = 0; i < b.Length; i++)
            {
                float a = p[i].a / 255f;
                b[i] = new Color32((byte)Mathf.Clamp(p[i].r * a + b[i].r * (1f - a), 0, 255),
                    (byte)Mathf.Clamp(p[i].g * a + b[i].g * (1f - a), 0, 255),
                    (byte)Mathf.Clamp(p[i].b * a + b[i].b * (1f - a), 0, 255), 255);
            }
            back.SetPixels32(b);
            back.Apply();
            File.WriteAllBytes(path, back.EncodeToPNG());
            Object.Destroy(u);
            Object.Destroy(back);
        }
    }
}
