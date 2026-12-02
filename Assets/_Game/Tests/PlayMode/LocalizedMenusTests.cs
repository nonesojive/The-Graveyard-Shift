using System.Collections;
using System.Collections.Generic;
using System.IO;
using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Localization;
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

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The title, the Esc menu, the confirm dialog, the feedback form and the intro question read their text from the
    /// language tables (localization Task 7): English from the table, the Continue line formatted, and every visible
    /// text following a language change while the screen (or the question over it) is open.
    /// </summary>
    public class LocalizedMenusTests
    {
        const string TitleScene = "Assets/_Game/Scenes/Title.unity";

        string _folder;
        string _loaded;
        EditionKind _edition;

        [SetUp]
        public void SetUp()
        {
            Loc.SetLanguage(Languages.English);
            _folder = Path.Combine(Path.GetTempPath(), "gs_locmenus_" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_folder);
            SaveStore.PathOverride = _folder;
            RunRequest.Clear();
            _loaded = null;
            _edition = Edition.Current;
            Edition.Current = EditionKind.Full;
            TitleScreen.ForceWebGL = null;
            TitleScreen.SceneLoader = name => _loaded = name;
            PauseMenu.SceneLoader = name => _loaded = name;
        }

        [TearDown]
        public void TearDown()
        {
            Loc.SetLanguage(Languages.English);
            TitleScreen.SceneLoader = null;
            TitleScreen.ForceWebGL = null;
            PauseMenu.SceneLoader = null;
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
            yield return null;
            yield return null;
            yield return null;
        }

        static void WriteSave(int nextNight, double playSeconds)
        {
            var d = new SaveData
            {
                edition = Edition.Current.ToString(),
                nextNight = nextNight,
                playSeconds = playSeconds,
                walletCurrent = new double[ResourceSet.Count],
                walletLifetime = new double[ResourceSet.Count],
            };
            d.Seed = 12345;
            Assert.IsTrue(SaveStore.Write(d), "the test save was written");
        }

        static void Press(VisualElement button)
        {
            using var e = NavigationSubmitEvent.GetPooled();
            e.target = button;
            button.SendEvent(e);
        }

        /// <summary>The text of a title item (its label child; the button's own text is empty).</summary>
        static string ItemText(Button b) => b.Q<Label>(className: "gs-title-item-text").text;

        /// <summary>Text that may stay as it is in the pseudo-language: nothing to translate (no letters), or the game's logo, which is a name and not table text.</summary>
        static bool Exempt(TextElement e)
        {
            if (e.ClassListContains("gs-title-logo-line")) return true;
            foreach (char c in e.text) if (char.IsLetter(c)) return false;
            return true;
        }

        static List<string> NotPseudo(VisualElement root)
        {
            var bad = new List<string>();
            foreach (var l in root.Query<Label>().ToList())
                if (!string.IsNullOrEmpty(l.text) && !l.text.StartsWith("[") && !Exempt(l)) bad.Add("Label " + (l.name ?? "") + " \"" + l.text + "\"");
            foreach (var b in root.Query<Button>().ToList())
                if (!string.IsNullOrEmpty(b.text) && !b.text.StartsWith("[") && !Exempt(b)) bad.Add("Button " + b.name + " \"" + b.text + "\"");
            return bad;
        }

        // ───────────────────────── the title ─────────────────────────

        [UnityTest]
        public IEnumerator Title_ButtonsComeFromTheTable()
        {
            WriteSave(2, 600);
            yield return LoadTitle();
            var t = TitleScreen.Active;
            Assert.AreEqual(Loc.Get("menu.title.continue"), ItemText(t.ContinueButton));
            Assert.AreEqual(Loc.Get("menu.title.newShift"), ItemText(t.NewShiftButton));
            Assert.AreEqual(Loc.Get("menu.title.options"), ItemText(t.OptionsButton));
            Assert.AreEqual(Loc.Get("menu.title.feedback"), ItemText(t.FeedbackButton));
            Assert.AreEqual(Loc.Get("menu.title.quit"), ItemText(t.QuitButton));
            Assert.AreEqual("New Shift", ItemText(t.NewShiftButton), "the English table says New Shift");
            Assert.AreEqual(Loc.Get("menu.title.tagline"), t.Root.Q<Label>(className: "gs-title-tagline").text);
        }

        [UnityTest]
        public IEnumerator Title_ContinueInfo_IsFormatted()
        {
            WriteSave(3, 1 * 3600 + 5 * 60);
            yield return LoadTitle();
            var t = TitleScreen.Active;
            Assert.AreEqual("Night 3 · 1 h 5 m", t.ContinueLine.text);
            Assert.AreEqual(Loc.Format("menu.title.continueInfo", ("night", 3), ("hours", 1), ("minutes", 5)), t.ContinueLine.text);
            Loc.SetLanguage(Languages.Pseudo);
            yield return null;
            Assert.IsTrue(t.ContinueLine.text.StartsWith("["), t.ContinueLine.text);
            Assert.AreEqual(Loc.Format("menu.title.continueInfo", ("night", 3), ("hours", 1), ("minutes", 5)), t.ContinueLine.text, "it follows the language");
        }

        [UnityTest]
        public IEnumerator Title_SwitchingLanguage_RefreshesTheTitleAndTheQuestion()
        {
            WriteSave(2, 600);
            yield return LoadTitle();
            var t = TitleScreen.Active;
            Press(t.NewShiftButton); // a run to lose: the overwrite question
            yield return null;
            Assert.IsTrue(ConfirmDialog.IsShowing(t.Root));
            Assert.AreEqual(Loc.Get("menu.title.newShift.confirm"), ConfirmDialog.Text(t.Root));

            Loc.SetLanguage(Languages.Pseudo);
            yield return null;
            Assert.AreEqual(Loc.Get("menu.title.newShift.confirm"), ConfirmDialog.Text(t.Root), "the open question follows");
            var stale = NotPseudo(t.Root);
            Assert.IsEmpty(stale, "texts still in English after the switch:\n  " + string.Join("\n  ", stale));

            // The second question (intro and onboarding) is made in the new language.
            Press(t.Root.Q<Button>(ConfirmDialog.YesName));
            yield return null;
            Assert.AreEqual(Loc.Get("menu.title.onboard.question"), ConfirmDialog.Text(t.Root));
            Assert.IsTrue(ConfirmDialog.Text(t.Root).StartsWith("["));
            Assert.AreEqual(Loc.Get("menu.title.onboard.yes"), t.Root.Q<Button>(ConfirmDialog.YesName).text);
            Assert.AreEqual(Loc.Get("menu.title.onboard.skip"), t.Root.Q<Button>(ConfirmDialog.NoName).text);
            Loc.SetLanguage(Languages.English);
            yield return null;
            Assert.AreEqual("Start with the intro and onboarding?", ConfirmDialog.Text(t.Root), "and back");
            Assert.AreEqual("Yes, onboard me", t.Root.Q<Button>(ConfirmDialog.YesName).text);
        }

        // ───────────────────────── the Esc menu ─────────────────────────

        [UnityTest]
        public IEnumerator PauseMenu_SwitchingLanguage_RefreshesThePauseMenu()
        {
            RunRequest.StartNew(4242);
            yield return ClockOffTests.LoadScene();
            var night = Object.FindFirstObjectByType<NightController>();
            var menu = PauseMenu.Active;
            night.BeginNight();
            yield return night.UntilNightReady();
            yield return null;
            menu.Open();
            yield return null;

            var card = menu.Root.Q("PauseMenu");
            Assert.AreEqual(Loc.Get("menu.pause.resume"), menu.ResumeButton.text);
            Assert.AreEqual("Resume", menu.ResumeButton.text);
            Assert.AreEqual(Loc.Get("menu.pause.title"), card.Q<Label>(className: "gs-title").text);
            menu.ReturnToMenu(); // mid-night: asks first
            yield return null;
            Assert.IsTrue(ConfirmDialog.IsShowing(menu.Root));
            Assert.AreEqual(Loc.Get("menu.pause.leave"), ConfirmDialog.Text(menu.Root));

            Loc.SetLanguage(Languages.Pseudo);
            yield return null;
            Assert.AreEqual(Loc.Get("menu.pause.leave"), ConfirmDialog.Text(menu.Root), "the open question follows");
            var stale = NotPseudo(card);
            Assert.IsEmpty(stale, "menu texts still in English:\n  " + string.Join("\n  ", stale));
            stale = NotPseudo(menu.Root.Q(ConfirmDialog.RootName));
            Assert.IsEmpty(stale, "question texts still in English:\n  " + string.Join("\n  ", stale));
            int count = card.Query<Label>().ToList().Count + card.Query<Button>().ToList().Count;

            Loc.SetLanguage(Languages.English);
            yield return null;
            Assert.AreEqual("Resume", menu.ResumeButton.text, "and back");
            Assert.AreEqual("Leave now? Tonight's work is lost.", ConfirmDialog.Text(menu.Root));
            Assert.AreEqual(count, card.Query<Label>().ToList().Count + card.Query<Button>().ToList().Count, "nothing doubled");
            menu.Close();
        }

        [UnityTest]
        public IEnumerator PauseMenu_SwitchedWhileClosed_ShowsOnTheNextOpen()
        {
            yield return ClockOffTests.LoadScene();
            var menu = PauseMenu.Active;
            menu.Open();
            menu.Close();
            Loc.SetLanguage(Languages.Pseudo);
            menu.Open();
            yield return null;
            Assert.IsEmpty(NotPseudo(menu.Root.Q("PauseMenu")));
            menu.Close();
        }

        // ───────────────────────── the confirm dialog ─────────────────────────

        [UnityTest]
        public IEnumerator ConfirmDialog_ShowKeys_RefreshesOnChange()
        {
            var host = new VisualElement();
            ConfirmDialog.ShowKeys(host, "menu.pause.leave", "menu.pause.leave.yes", "menu.pause.leave.no", null);
            yield return null;
            Assert.AreEqual("Leave now? Tonight's work is lost.", ConfirmDialog.Text(host));
            Assert.AreEqual("Leave", host.Q<Button>(ConfirmDialog.YesName).text);
            Assert.AreEqual("Stay", host.Q<Button>(ConfirmDialog.NoName).text);

            Loc.SetLanguage(Languages.Pseudo);
            Assert.AreEqual(Loc.Get("menu.pause.leave"), ConfirmDialog.Text(host));
            Assert.AreEqual(Loc.Get("menu.pause.leave.yes"), host.Q<Button>(ConfirmDialog.YesName).text);
            Assert.AreEqual(Loc.Get("menu.pause.leave.no"), host.Q<Button>(ConfirmDialog.NoName).text);
            Assert.IsTrue(ConfirmDialog.Text(host).StartsWith("["));

            // Closed, it stops listening (nothing left to refresh, and no error from a dead dialog).
            ConfirmDialog.Dismiss(host);
            Loc.SetLanguage(Languages.English);
            Assert.IsFalse(ConfirmDialog.IsShowing(host));

            // The plain Show keeps the text it was given.
            ConfirmDialog.Show(host, "Plain question?", "Yes", "No", null);
            Loc.SetLanguage(Languages.Pseudo);
            Assert.AreEqual("Plain question?", ConfirmDialog.Text(host));
            ConfirmDialog.Dismiss(host);
        }

        // ───────────────────────── the feedback form ─────────────────────────

        [UnityTest]
        public IEnumerator Feedback_LabelsComeFromTheTable()
        {
            var host = new VisualElement();
            var view = new FeedbackView(host);
            view.Open(null, new byte[] { 1 });
            yield return null;

            Assert.AreEqual(Loc.Get("feedback.title"), view.Root.Q<Label>(className: "gs-title").text);
            Assert.AreEqual("FEEDBACK", view.Root.Q<Label>(className: "gs-title").text);
            Assert.AreEqual(Loc.Get("feedback.send"), view.Root.Q<Button>("Feedback_Send").text);
            Assert.AreEqual(Loc.Get("feedback.cancel"), view.Root.Q<Button>("Feedback_Cancel").text);
            Assert.AreEqual(Loc.Get("feedback.rating.3"), view.Root.Q<Button>("Feedback_Rate3").text);
            Assert.AreEqual(Loc.Get("feedback.category.balance"), view.Root.Q<Button>("Feedback_Cat_Balance").text);
            Assert.AreEqual(Loc.Get("feedback.screenshot"), view.Root.Q<Toggle>("Feedback_Shot").label);

            Loc.SetLanguage(Languages.Pseudo);
            yield return null;
            var stale = NotPseudo(view.Root);
            Assert.IsEmpty(stale, "feedback texts still in English after the switch:\n  " + string.Join("\n  ", stale));
            Assert.AreEqual(Loc.Get("feedback.send"), view.Root.Q<Button>("Feedback_Send").text);

            // The status line follows too, and the payload's category stays the English data word.
            Assert.AreEqual("Balance", FeedbackView.Categories[1]);
            view.Send(); // empty form: refused with the "pick a rating" line
            Assert.AreEqual(Loc.Get("feedback.status.empty"), view.Status.text);
            Loc.SetLanguage(Languages.English);
            yield return null;
            Assert.AreEqual("Pick a rating or write a few words first.", view.Status.text, "the status line follows the language");
            Assert.AreEqual("Send", view.Root.Q<Button>("Feedback_Send").text);
            view.Close();
        }
    }
}
