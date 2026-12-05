using System.Collections;
using System.IO;
using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Localization;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Save;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Progression;
using GraveyardShift.Gameplay.Save;
using GraveyardShift.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using UnityEngine.Video;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The title screen (title/save/options Task 6): which menu items show for no save, a readable save, a corrupt one
    /// and one from the other edition; New Shift asks before it overwrites a run; Continue loads the Graveyard in the Day;
    /// the demo shows the painted still and the full game the drift video.
    /// </summary>
    public class TitleTests
    {
        const string TitleScene = "Assets/_Game/Scenes/Title.unity";

        string _folder;
        string _loaded;
        EditionKind _edition;

        [SetUp]
        public void SetUp()
        {
            _folder = Path.Combine(Path.GetTempPath(), "gs_title_" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_folder);
            SaveStore.PathOverride = _folder;
            RunRequest.Clear();
            _loaded = null;
            _edition = Edition.Current;
            Edition.Current = EditionKind.Full;
            TitleScreen.ForceWebGL = null;
            TitleScreen.SceneLoader = name => _loaded = name; // no real scene change unless a test clears it
        }

        [TearDown]
        public void TearDown()
        {
            TitleScreen.SceneLoader = null;
            TitleScreen.ForceWebGL = null;
            Edition.Current = _edition;
            RunRequest.Clear();
            SaveStore.PathOverride = null;
            Time.timeScale = 1f;
            try { if (Directory.Exists(_folder)) Directory.Delete(_folder, true); } catch (IOException) { }
        }

        // ───────────────────────── helpers ─────────────────────────

        static IEnumerator LoadTitle()
        {
#if UNITY_EDITOR
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(TitleScene, new LoadSceneParameters(LoadSceneMode.Single));
#else
            yield return SceneManager.LoadSceneAsync("Title");
#endif
            yield return null; // Start(): the menu is built
            yield return null; // the scheduled focus
            yield return null;
        }

        static void WriteSave(int nextNight, double playSeconds, ulong seed = 12345, string edition = null)
        {
            var d = new SaveData
            {
                edition = edition ?? Edition.Current.ToString(),
                nextNight = nextNight,
                playSeconds = playSeconds,
                walletCurrent = new double[ResourceSet.Count],
                walletLifetime = new double[ResourceSet.Count],
            };
            d.Seed = seed;
            Assert.IsTrue(SaveStore.Write(d), "the test save was written");
        }

        static bool Shown(VisualElement e)
        {
            for (var x = e; x != null; x = x.parent)
                if (x.style.display == DisplayStyle.None || x.resolvedStyle.display == DisplayStyle.None) return false;
            return e != null;
        }

        static void Press(VisualElement button)
        {
            using var e = NavigationSubmitEvent.GetPooled();
            e.target = button;
            button.SendEvent(e);
        }

        /// <summary>Answers the onboarding question the title asks after New Shift: yes (intro) or the "no" button (skip).</summary>
        static void AnswerOnboard(TitleScreen t, bool yes)
        {
            Assert.IsTrue(ConfirmDialog.IsShowing(t.Root), "the onboarding question is up");
            Assert.AreEqual(TitleScreen.OnboardQuestion, ConfirmDialog.Text(t.Root));
            Press(t.Root.Q<Button>(yes ? ConfirmDialog.YesName : ConfirmDialog.NoName));
        }

        static Focusable Focused(TitleScreen t) => t.Root?.panel?.focusController?.focusedElement;

        static IEnumerator WaitRealtime(float seconds, System.Func<bool> until)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end && !until()) yield return null;
        }

        // ───────────────────────── the menu ─────────────────────────

        [UnityTest]
        public IEnumerator NoSave_ShowsNewShiftOnly()
        {
            Assert.IsFalse(SaveStore.Exists);
            yield return LoadTitle();
            var t = TitleScreen.Active;
            Assert.IsNotNull(t, "the Title scene has the title screen");
            Assert.IsFalse(t.HasSave);
            Assert.IsFalse(Shown(t.ContinueButton), "no Continue without a save");
            Assert.IsFalse(Shown(t.ContinueLine), "no Continue line without a save");
            Assert.IsTrue(Shown(t.NewShiftButton));
            Assert.IsTrue(Shown(t.OptionsButton));
            Assert.IsTrue(Shown(t.QuitButton), "Quit shows outside the browser");
            Assert.AreSame(t.NewShiftButton, Focused(t), "the first item, New Shift, has the focus");

            // No run to lose: New Shift goes straight to the onboarding question.
            Press(t.NewShiftButton);
            Assert.AreEqual(TitleScreen.OnboardQuestion, ConfirmDialog.Text(t.Root), "nothing to lose, so the first question is the onboarding one");
            Assert.AreEqual(RunRequest.Kind.None, RunRequest.Pending);
            AnswerOnboard(t, false);
            Assert.AreEqual(RunRequest.Kind.New, RunRequest.Pending);
            Assert.IsTrue(t.IsLeaving);
            yield return WaitRealtime(3f, () => _loaded != null);
            Assert.AreEqual("Graveyard", _loaded, "after the fade the Graveyard loads");
        }

        [UnityTest]
        public IEnumerator Save_ShowsContinueWithNightAndTime()
        {
            WriteSave(4, 1 * 3600 + 12 * 60 + 35);
            yield return LoadTitle();
            var t = TitleScreen.Active;
            Assert.IsTrue(t.HasSave);
            Assert.IsTrue(Shown(t.ContinueButton), "Continue shows with a readable save");
            Assert.IsTrue(Shown(t.ContinueLine));
            Assert.AreEqual(Loc.Format("menu.title.continueInfo", ("night", 4), ("hours", 1), ("minutes", 12)), t.ContinueLine.text);
            Assert.IsTrue(Shown(t.NewShiftButton));
            Assert.AreSame(t.ContinueButton, Focused(t), "the first item, Continue, has the focus");
            Assert.AreEqual(Visibility.Visible, t.ContinueButton.Q(className: "gs-title-mark").resolvedStyle.visibility, "the focused item shows its markers");
            Assert.AreEqual(Visibility.Hidden, t.NewShiftButton.Q(className: "gs-title-mark").resolvedStyle.visibility, "the others don't");
        }

        [UnityTest]
        public IEnumerator OldVersionSave_HidesContinue_AndShowsTheOldSaveLine()
        {
            var d = new SaveData
            {
                edition = Edition.Current.ToString(), nextNight = 4, playSeconds = 600,
                walletCurrent = new double[ResourceSet.Count], walletLifetime = new double[ResourceSet.Count],
            };
            d.Seed = 12345;
            SaveStore.Write(d);
            string path = Path.Combine(_folder, "save.json");
            File.WriteAllText(path, File.ReadAllText(path).Replace("\"version\":2", "\"version\":1"));
            Assert.IsTrue(File.ReadAllText(path).Contains("\"version\":1"), "the file on disk is a version 1 save");

            yield return LoadTitle();
            var t = TitleScreen.Active;
            Assert.IsFalse(t.HasSave);
            Assert.IsTrue(t.HasOldSave);
            Assert.IsFalse(Shown(t.ContinueButton), "no Continue for an old save");
            Assert.IsTrue(Shown(t.OldSaveLine), "the old-save line shows");
            Assert.AreEqual(Loc.Get("title.old_save"), t.OldSaveLine.text);
            Assert.IsTrue(Shown(t.NewShiftButton));
            Assert.IsTrue(SaveStore.Exists, "the old file is left alone");
        }

        [UnityTest]
        public IEnumerator NoSave_ShowsNoOldSaveLine()
        {
            yield return LoadTitle();
            var t = TitleScreen.Active;
            Assert.IsFalse(t.HasOldSave);
            Assert.IsFalse(Shown(t.OldSaveLine));
        }

        [UnityTest]
        public IEnumerator GoodSave_ShowsNoOldSaveLine()
        {
            WriteSave(4, 600);
            yield return LoadTitle();
            var t = TitleScreen.Active;
            Assert.IsTrue(t.HasSave);
            Assert.IsFalse(t.HasOldSave);
            Assert.IsFalse(Shown(t.OldSaveLine));
        }

        /// <summary>Review Focus 2: a corrupt save is set aside, the title shows New Shift only, and New Shift works.</summary>
        [UnityTest]
        public IEnumerator CorruptSave_ShowsNewShiftOnly()
        {
            File.WriteAllBytes(Path.Combine(_folder, "save.json"), new byte[] { 0x7B, 0x22, 0x76, 0xFF, 0x00, 0x13, 0x7D, 0x7D });
            yield return LoadTitle();
            var t = TitleScreen.Active;
            Assert.IsFalse(t.HasSave);
            Assert.IsFalse(Shown(t.ContinueButton), "no Continue for a corrupt save");
            Assert.IsTrue(Shown(t.NewShiftButton));
            Assert.IsFalse(SaveStore.Exists, "the bad save is no longer the slot");
            Assert.AreEqual(1, Directory.GetFiles(_folder, "save.bad-*.json").Length, "the bad save is kept aside, not deleted");

            Press(t.NewShiftButton);
            Assert.AreNotEqual(TitleScreen.NewShiftQuestion, ConfirmDialog.Text(t.Root), "no run to lose");
            AnswerOnboard(t, false);
            Assert.AreEqual(RunRequest.Kind.New, RunRequest.Pending);
            yield return WaitRealtime(3f, () => _loaded != null);
            Assert.AreEqual("Graveyard", _loaded);
        }

        /// <summary>A save from the other edition counts as no save on the title (RunSaver.Matches).</summary>
        [UnityTest]
        public IEnumerator OtherEditionSave_ShowsNewShiftOnly()
        {
            WriteSave(6, 900, edition: EditionKind.Demo.ToString());
            yield return LoadTitle();
            var t = TitleScreen.Active;
            Assert.IsFalse(t.HasSave);
            Assert.IsFalse(Shown(t.ContinueButton));
            Press(t.NewShiftButton);
            Assert.AreNotEqual(TitleScreen.NewShiftQuestion, ConfirmDialog.Text(t.Root), "the other edition's save is overwritten without asking");
            AnswerOnboard(t, false);
            Assert.AreEqual(RunRequest.Kind.New, RunRequest.Pending);
        }

        [UnityTest]
        public IEnumerator NewShift_WithSave_AsksFirst()
        {
            WriteSave(4, 600);
            yield return LoadTitle();
            var t = TitleScreen.Active;

            Press(t.NewShiftButton);
            Assert.IsTrue(ConfirmDialog.IsShowing(t.Root), "New Shift asks before it overwrites the run");
            Assert.AreEqual(TitleScreen.NewShiftQuestion, ConfirmDialog.Text(t.Root));
            Assert.AreEqual(RunRequest.Kind.None, RunRequest.Pending, "nothing happens until the answer");

            // No: nothing happens.
            Press(t.Root.Q<Button>(ConfirmDialog.NoName));
            Assert.IsFalse(ConfirmDialog.IsShowing(t.Root));
            Assert.AreEqual(RunRequest.Kind.None, RunRequest.Pending);
            Assert.IsFalse(t.IsLeaving);
            yield return null;

            // Yes: then the onboarding question, then a new shift.
            Press(t.NewShiftButton);
            Press(t.Root.Q<Button>(ConfirmDialog.YesName));
            Assert.AreEqual(RunRequest.Kind.None, RunRequest.Pending, "the overwrite answer alone starts nothing");
            AnswerOnboard(t, false);
            Assert.AreEqual(RunRequest.Kind.New, RunRequest.Pending);
            Assert.IsTrue(t.IsLeaving);
            yield return WaitRealtime(3f, () => _loaded != null);
            Assert.AreEqual("Graveyard", _loaded);
        }

        [UnityTest]
        public IEnumerator NewShift_AsksToOnboard_AfterTheOverwriteConfirm()
        {
            WriteSave(4, 600);
            yield return LoadTitle();
            var t = TitleScreen.Active;
            Press(t.NewShiftButton);
            Assert.AreEqual(TitleScreen.NewShiftQuestion, ConfirmDialog.Text(t.Root), "the overwrite confirm comes first");
            Press(t.Root.Q<Button>(ConfirmDialog.YesName));
            Assert.AreEqual(Loc.Get("menu.title.onboard.question"), ConfirmDialog.Text(t.Root));
            Assert.AreEqual("Yes, onboard me", t.Root.Q<Button>(ConfirmDialog.YesName).text);
            Assert.AreEqual("Skip it", t.Root.Q<Button>(ConfirmDialog.NoName).text);
            Assert.AreEqual(RunRequest.Kind.None, RunRequest.Pending, "nothing started yet");
        }

        [UnityTest]
        public IEnumerator Skip_RequestsANewRunWithoutOnboarding_LoadsGraveyard()
        {
            yield return LoadTitle();
            var t = TitleScreen.Active;
            Press(t.NewShiftButton);
            AnswerOnboard(t, false);
            Assert.AreEqual(RunRequest.Kind.New, RunRequest.Pending);
            Assert.IsFalse(RunRequest.Onboard);
            yield return WaitRealtime(3f, () => _loaded != null);
            Assert.AreEqual("Graveyard", _loaded);
        }

        [UnityTest]
        public IEnumerator Yes_RequestsOnboarding_LoadsIntro()
        {
            yield return LoadTitle();
            var t = TitleScreen.Active;
            Press(t.NewShiftButton);
            AnswerOnboard(t, true);
            Assert.AreEqual(RunRequest.Kind.New, RunRequest.Pending);
            Assert.IsTrue(RunRequest.Onboard);
            yield return WaitRealtime(3f, () => _loaded != null);
            Assert.AreEqual("Intro", _loaded);
        }

        [UnityTest]
        public IEnumerator Dismiss_StartsNothing()
        {
            yield return LoadTitle();
            var t = TitleScreen.Active;
            Press(t.NewShiftButton);
            Assert.IsTrue(ConfirmDialog.IsShowing(t.Root));
            yield return null;
            PressEsc(Focused(t) as VisualElement); // the real cancel event
            Assert.IsFalse(ConfirmDialog.IsShowing(t.Root));
            Assert.AreEqual(RunRequest.Kind.None, RunRequest.Pending);
            Assert.IsFalse(t.IsLeaving);
            yield return WaitRealtime(1f, () => _loaded != null);
            Assert.IsNull(_loaded, "no scene was loaded");
        }

        static void PressEsc(VisualElement target)
        {
            using var e = NavigationCancelEvent.GetPooled();
            e.target = target;
            target.SendEvent(e); // what Esc / gamepad B send to the focused element
        }

        [UnityTest]
        public IEnumerator Esc_OnTheOnboardingQuestion_StartsNothing_MenuStaysUsable()
        {
            yield return LoadTitle();
            var t = TitleScreen.Active;
            Press(t.NewShiftButton);
            yield return null;
            PressEsc(Focused(t) as VisualElement);
            Assert.IsFalse(ConfirmDialog.IsShowing(t.Root), "Esc closes the question");
            Assert.AreEqual(RunRequest.Kind.None, RunRequest.Pending);
            Assert.IsFalse(t.IsLeaving);
            Assert.IsTrue(t.NewShiftButton.enabledInHierarchy, "the menu is enabled again");
            Press(t.NewShiftButton); // and it still works
            Assert.AreEqual(TitleScreen.OnboardQuestion, ConfirmDialog.Text(t.Root));
            yield return WaitRealtime(1f, () => _loaded != null);
            Assert.IsNull(_loaded);
        }

        [UnityTest]
        public IEnumerator Esc_OnTheOnboardingQuestion_AfterTheOverwriteConfirm_StartsNothing()
        {
            WriteSave(4, 600);
            yield return LoadTitle();
            var t = TitleScreen.Active;
            Press(t.NewShiftButton);
            Press(t.Root.Q<Button>(ConfirmDialog.YesName));
            Assert.AreEqual(TitleScreen.OnboardQuestion, ConfirmDialog.Text(t.Root));
            yield return null;
            PressEsc(Focused(t) as VisualElement);
            Assert.IsFalse(ConfirmDialog.IsShowing(t.Root));
            Assert.AreEqual(RunRequest.Kind.None, RunRequest.Pending, "the overwrite answer was not enough to start");
            Assert.IsFalse(t.IsLeaving);
            Assert.IsTrue(t.NewShiftButton.enabledInHierarchy);
            Assert.IsTrue(SaveStore.Exists, "the save is untouched");
            yield return WaitRealtime(1f, () => _loaded != null);
            Assert.IsNull(_loaded);
        }

        [UnityTest]
        public IEnumerator OnboardingQuestion_FocusesYes_NotDanger_OverwriteStillFocusesKeepIt()
        {
            WriteSave(4, 600);
            yield return LoadTitle();
            var t = TitleScreen.Active;
            Press(t.NewShiftButton);
            yield return null;
            Assert.AreSame(t.Root.Q<Button>(ConfirmDialog.NoName), Focused(t), "the overwrite confirm still focuses Keep It");
            Assert.IsTrue(t.Root.Q<Button>(ConfirmDialog.YesName).ClassListContains("gs-btn-danger"), "and its yes is still danger");
            Press(t.Root.Q<Button>(ConfirmDialog.YesName));
            yield return null;
            var yes = t.Root.Q<Button>(ConfirmDialog.YesName);
            Assert.AreEqual(TitleScreen.OnboardQuestion, ConfirmDialog.Text(t.Root));
            Assert.AreSame(yes, Focused(t), "the onboarding question focuses Yes, onboard me");
            Assert.IsFalse(yes.ClassListContains("gs-btn-danger"), "yes is a normal button here");
        }

        [UnityTest]
        public IEnumerator Continue_LoadsGraveyardInTheDay()
        {
            WriteSave(4, 4335, 12345);
            TitleScreen.SceneLoader = null; // the real load
            yield return LoadTitle();
            var t = TitleScreen.Active;
            Press(t.ContinueButton);
            Assert.AreEqual(RunRequest.Kind.Continue, RunRequest.Pending);
            Assert.IsTrue(t.IsLeaving);
            yield return WaitRealtime(30f, () => SceneManager.GetActiveScene().name == "Graveyard" && Object.FindFirstObjectByType<NightController>() != null);
            Assert.AreEqual("Graveyard", SceneManager.GetActiveScene().name, "Continue loads the Graveyard");
            yield return null; // NightController.Start: the Day begins
            var s = GameSession.Current;
            Assert.IsNotNull(s);
            Assert.AreEqual(NightPhase.Day, s.Clock.Phase, "Continue starts in the Day");
            Assert.AreEqual(3, s.Clock.NightIndex, "three nights done, night 4 next");
            Assert.AreEqual(12345UL, s.Run.Seed);
            Assert.AreEqual(4335.0, s.PlaySeconds, 1.0);
            Assert.IsNull(Object.FindFirstObjectByType<Mailman>(), "no mailman on Continue");
            Assert.AreEqual(1f, Time.timeScale);
        }

        [UnityTest]
        public IEnumerator Browser_HidesQuit()
        {
            TitleScreen.ForceWebGL = true;
            yield return LoadTitle();
            var t = TitleScreen.Active;
            Assert.IsFalse(Shown(t.QuitButton), "no Quit in the browser");
            Assert.IsTrue(Shown(t.OptionsButton));
        }

        /// <summary>Task 6 fix round 1: the menu, Options and the question are all in IM Fell English; the title in Creepster.</summary>
        [UnityTest]
        public IEnumerator Menu_Options_AndConfirm_UseTheMenuFont()
        {
            WriteSave(4, 600);
            yield return LoadTitle();
            var t = TitleScreen.Active;
            string fell = PauseMenuTests.MenuFontName;
            Assert.AreEqual(fell, PauseMenuTests.FontOf(t.NewShiftButton.Q<Label>()), "a menu item");
            Assert.AreEqual(fell, PauseMenuTests.FontOf(t.ContinueLine), "the Continue line");
            Assert.AreEqual("FA_Creepster", PauseMenuTests.FontOf(t.Root.Q<Label>(className: "gs-title-logo-big")), "the title");

            t.OpenOptions();
            yield return null;
            Assert.AreEqual(fell, PauseMenuTests.FontOf(t.Options.Root.Q<Label>()), "an Options label");
            Assert.AreEqual(fell, PauseMenuTests.FontOf(t.Options.Root.Q<Button>()), "an Options tab");
            t.Options.Close();
            yield return null;

            t.NewShift();
            yield return null;
            Assert.AreEqual(fell, PauseMenuTests.FontOf(t.Root.Q<Label>(ConfirmDialog.TextName)), "the question");
            Assert.AreEqual(fell, PauseMenuTests.FontOf(t.Root.Q<Button>(ConfirmDialog.YesName)), "its buttons");
            ConfirmDialog.Dismiss(t.Root);
        }

        // ───────────────────────── the backdrop ─────────────────────────

        [UnityTest]
        public IEnumerator Demo_UsesTheStill_FullUsesTheVideo()
        {
            Edition.Current = EditionKind.Demo;
            yield return LoadTitle();
            var t = TitleScreen.Active;
            Assert.IsFalse(t.UsesVideo, "the demo shows the painted still");
            Assert.AreEqual(0, Object.FindObjectsByType<VideoPlayer>(FindObjectsSortMode.None).Length, "no video player in the demo");
            Assert.IsNotNull(t.StillTexture, "the still is wired");
            Assert.AreSame(t.StillTexture, t.Backdrop.style.backgroundImage.value.texture, "the still fills the backdrop");

            Edition.Current = EditionKind.Full;
            yield return LoadTitle();
            t = TitleScreen.Active;
            Assert.IsTrue(t.UsesVideo, "the full game plays the drift");
            var v = t.Video;
            Assert.IsNotNull(v);
            StringAssert.EndsWith(TitleScreen.VideoFile, v.url);
            Assert.IsTrue(v.isLooping);
            Assert.AreEqual(VideoAudioOutputMode.None, v.audioOutputMode);
            Assert.AreSame(t.StillTexture, t.Backdrop.style.backgroundImage.value.texture, "the still stays under the video as its fallback");
            yield return WaitRealtime(15f, () => t.VideoShowing);
            Assert.IsTrue(t.VideoShowing, "the video's first frame replaces the still");
            Assert.IsTrue(v.isPlaying);
        }
    }
}
