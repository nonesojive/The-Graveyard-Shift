using System.Collections;
using System.Collections.Generic;
using System.IO;
using GraveyardShift.Core.Localization;
using GraveyardShift.Gameplay.Localization;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The Options screen reads its text from the language tables (localization Task 6): English from the table, every
    /// label following a language change while the screen is open, and the Language row setting and saving the choice.
    /// </summary>
    public class LocalizedOptionsTests
    {
        /// <summary>A source that has a table for exactly en, de and qps (each is English's text), so the Language row lists those and no others.</summary>
        sealed class AnyLanguage : ILocSource
        {
            static readonly HashSet<string> Codes = new HashSet<string> { "en", "de", "qps" };
            readonly string _english = File.ReadAllText(Path.Combine(Application.streamingAssetsPath, "Localization", "en.csv"));
            public bool Has(string code) => Codes.Contains(code);
            public bool TryRead(string code, out string csv) { csv = Has(code) ? _english : null; return csv != null; }
        }

        string _savedLanguage;

        [SetUp]
        public void SetUp()
        {
            _savedLanguage = GameSettings.Language;
            Loc.Init(new StreamingLocSource(), Languages.English);
            GameSettings.Language = "";
        }

        [TearDown]
        public void TearDown()
        {
            Loc.Init(new StreamingLocSource(), Languages.English); // the real tables, English
            GameSettings.Language = _savedLanguage;
        }

        static void Press(VisualElement button)
        {
            using var e = NavigationSubmitEvent.GetPooled();
            e.target = button;
            button.SendEvent(e);
        }

        static IEnumerator OpenOptions()
        {
            yield return ClockOffTests.LoadScene();
            var menu = PauseMenu.Active;
            menu.Open();
            menu.OpenOptions();
            yield return null;
        }

        /// <summary>Presses the Language row until it shows <paramref name="text"/>.</summary>
        static void StepLanguageTo(OptionsView options, string text)
        {
            var button = options.Root.Q<Button>("Opt_Language");
            Assert.IsNotNull(button, "the Controls tab has the Language row");
            for (int i = 0; i < 20 && button.text != text; i++) Press(button);
            Assert.AreEqual(text, button.text, "the Language row lists " + text);
        }

        /// <summary>Text that is allowed not to start with "[" in the pseudo-language: key caps, native language names (not Auto) and numbers.</summary>
        static bool Exempt(TextElement e)
        {
            if (e.name != null && e.name.StartsWith("Opt_Bind_")) return true;
            if (e.name == "Opt_Language") { foreach (var l in Languages.All) if (l.NativeName == e.text) return true; }
            foreach (char c in e.text) if (char.IsLetter(c)) return false;
            return true; // "1.00", "90°", "100%", "1920 × 1080"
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

        [UnityTest]
        public IEnumerator Options_ShowsEnglishFromTheTable()
        {
            yield return OpenOptions();
            var options = PauseMenu.Active.Options;
            var title = options.Root.Q<Label>(className: "gs-title");
            Assert.IsNotNull(title);
            Assert.AreEqual(Loc.Get("options.title"), title.text);
            Assert.AreEqual("OPTIONS", title.text, "the English table says OPTIONS");
            Assert.AreEqual(Loc.Get("options.tab.controls"), options.Root.Q<Button>("Opt_Tab_Controls").text);
            Assert.AreEqual(Loc.Get("options.reset"), options.Root.Q<Button>("Opt_Reset").text);
            Assert.AreEqual(Loc.Get("options.back"), options.Root.Q<Button>("Opt_Back").text);
            Assert.AreEqual(Loc.Get("options.language.auto"), options.Root.Q<Button>("Opt_Language").text, "no saved language: Auto");
            PauseMenu.Active.Close();
        }

        [UnityTest]
        public IEnumerator SwitchingLanguage_RefreshesTheOpenOptions()
        {
            yield return OpenOptions();
            var menu = PauseMenu.Active;
            var options = menu.Options;
            var title = options.Root.Q<Label>(className: "gs-title");
            Assert.AreEqual("OPTIONS", title.text);
            int before = options.Root.Query<Label>().ToList().Count + options.Root.Query<Button>().ToList().Count;

            Loc.SetLanguage(Languages.Pseudo);
            yield return null;
            Assert.AreEqual(Loc.Get("options.title"), title.text, "the title follows the language");
            Assert.IsTrue(title.text.StartsWith("["), title.text);
            var stale = NotPseudo(options.Root);
            Assert.IsEmpty(stale, "labels still in English after the switch (every tab):\n  " + string.Join("\n  ", stale));
            Assert.AreEqual(before, options.Root.Query<Label>().ToList().Count + options.Root.Query<Button>().ToList().Count, "nothing doubled");

            Loc.SetLanguage(Languages.English);
            yield return null;
            Assert.AreEqual("OPTIONS", title.text, "and back");
            Assert.AreEqual(Loc.Get("options.back"), options.Root.Q<Button>("Opt_Back").text);
            menu.Close();
        }

        [UnityTest]
        public IEnumerator SwitchingLanguage_WhileClosed_ShowsOnTheNextOpen()
        {
            yield return OpenOptions();
            var menu = PauseMenu.Active;
            menu.Options.Close();
            Loc.SetLanguage(Languages.Pseudo);
            menu.OpenOptions();
            yield return null;
            Assert.IsTrue(menu.Options.Root.Q<Label>(className: "gs-title").text.StartsWith("["));
            Assert.IsEmpty(NotPseudo(menu.Options.Root));
            menu.Close();
        }

        [UnityTest]
        public IEnumerator LanguageRow_SetsAndSavesTheSetting()
        {
            Loc.Init(new AnyLanguage(), Languages.English);
            yield return OpenOptions();
            var options = PauseMenu.Active.Options;
            StepLanguageTo(options, "Deutsch");
            Assert.AreEqual("de", GameSettings.Language);
            Assert.AreEqual("de", Loc.Language);
            Assert.AreEqual("de", PlayerPrefs.GetString("gs.opt.language", "?"), "saved at once");
            PauseMenu.Active.Close();
        }

        [UnityTest]
        public IEnumerator LanguageRow_Auto_UsesTheSystem()
        {
            Loc.Init(new AnyLanguage(), Languages.English);
            yield return OpenOptions();
            var options = PauseMenu.Active.Options;
            StepLanguageTo(options, "Deutsch");
            Assert.AreEqual("de", Loc.Language);
            StepLanguageTo(options, Loc.Get("options.language.auto"));
            Assert.AreEqual("", GameSettings.Language, "Auto is saved as an empty choice");
            Assert.AreEqual(LanguagePick.Resolve("", Application.systemLanguage, Loc.HasTable), Loc.Language);
            PauseMenu.Active.Close();
        }

        [UnityTest]
        public IEnumerator LanguageRow_ListsOnlyLanguagesWithATable()
        {
            Loc.Init(new AnyLanguage(), Languages.English);
            yield return OpenOptions();
            var options = PauseMenu.Active.Options;
            var seen = new List<string>();
            var button = options.Root.Q<Button>("Opt_Language");
            for (int i = 0; i < 20; i++)
            {
                seen.Add(button.text);
                Press(button);
                if (button.text == seen[0]) break;
            }
            CollectionAssert.AreEqual(new[] { Loc.Get("options.language.auto"), "English", "Deutsch", "[Pšéúðó]" }, seen,
                "Auto, then English, Deutsch and the pseudo-language (editor): the source has en, de and qps only");
            CollectionAssert.DoesNotContain(seen, "日本語", "a language without a table is not offered");
            Assert.AreEqual("", GameSettings.Language, "the loop ended back on Auto");
            PauseMenu.Active.Close();
        }

        [UnityTest]
        public IEnumerator LanguageRow_WithTheShippedTables_OffersNoLanguageThatIsMissing()
        {
            yield return OpenOptions();
            var button = PauseMenu.Active.Options.Root.Q<Button>("Opt_Language");
            var seen = new List<string>();
            for (int i = 0; i < 20; i++)
            {
                seen.Add(button.text);
                Press(button);
                if (button.text == seen[0]) break;
            }
            foreach (var info in Languages.All)
                Assert.AreEqual(File.Exists(Path.Combine(Application.streamingAssetsPath, "Localization", info.Code + ".csv")),
                    seen.Contains(info.NativeName) || info.Code == "en" && seen.Contains("English"), info.Code);
            PauseMenu.Active.Close();
        }
    }
}