using System.Collections.Generic;
using GraveyardShift.Core.Localization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GraveyardShift.Tests
{
    public class LocTests
    {
        sealed class FakeSource : ILocSource
        {
            public readonly Dictionary<string, string> Files = new Dictionary<string, string>();
            public bool TryRead(string code, out string csv) => Files.TryGetValue(code, out csv);
        }

        static string Csv(params string[] rows) => "key,text,context\n" + string.Join("\n", rows) + "\n";

        [SetUp] public void SetUp() => Loc.ResetForTests();
        [TearDown] public void TearDown() => Loc.ResetForTests();

        static FakeSource Source(string en, string ru = null)
        {
            var s = new FakeSource();
            s.Files["en"] = en;
            if (ru != null) s.Files["ru"] = ru;
            return s;
        }

        [Test] public void Get_CurrentLanguage()
        {
            Loc.Init(Source(Csv("a,Hello,"), Csv("a,Privet,")), "ru");
            Assert.AreEqual("ru", Loc.Language);
            Assert.AreEqual("Privet", Loc.Get("a"));
        }

        [Test] public void Get_FallsBackToEnglish()
        {
            Loc.Init(Source(Csv("a,Hello,", "b,Only English,"), Csv("a,Privet,", "b,,")), "ru");
            Assert.AreEqual("Only English", Loc.Get("b")); // missing and empty both count as missing
        }

        [Test] public void Get_MissingEverywhere_ShowsBracketedKey_AndWarnsOnce()
        {
            Loc.Init(Source(Csv("a,Hello,")), "en");
            int warnings = 0;
            void Count(string msg, string stack, LogType t) { if (t == LogType.Warning) warnings++; }
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("nope\\.key"));
            Application.logMessageReceived += Count;
            try
            {
                Assert.AreEqual("[nope.key]", Loc.Get("nope.key"));
                Assert.AreEqual("[nope.key]", Loc.Get("nope.key"));
            }
            finally { Application.logMessageReceived -= Count; }
            Assert.AreEqual(1, warnings);
            Assert.IsFalse(Loc.Has("nope.key"));
            Assert.IsTrue(Loc.Has("a"));
        }

        [Test] public void Format_NamedPlaceholders_AnyOrder()
        {
            Loc.Init(Source(Csv("k,{b} then {a},")), "en");
            Assert.AreEqual("2 then 1", Loc.Format("k", ("a", 1), ("b", 2)));
        }

        [Test] public void Format_UnknownPlaceholder_IsLeftAsIs()
        {
            Loc.Init(Source(Csv("k,Hi {name} {x},")), "en");
            Assert.AreEqual("Hi Gary {x}", Loc.Format("k", ("name", "Gary")));
        }

        [Test] public void Format_Numbers_UseThousandsSeparatorsInvariantly()
        {
            Loc.Init(Source(Csv("k,{n} coffins {f},")), "en");
            Assert.AreEqual("6,969 coffins 1.5", Loc.Format("k", ("n", 6969), ("f", 1.5)));
        }

        [Test] public void Plural_PicksCategoryVariant_AndFillsCount()
        {
            var ru = Csv("k#one,{count} grob,", "k#few,{count} groba,", "k#many,{count} grobov,");
            Loc.Init(Source(Csv("k#one,{count} coffin,", "k#other,{count} coffins,"), ru), "ru");
            Assert.AreEqual("1 grob", Loc.Plural("k", 1));
            Assert.AreEqual("3 groba", Loc.Plural("k", 3));
            Assert.AreEqual("5 grobov", Loc.Plural("k", 5));
        }

        [Test] public void Plural_MissingVariant_UsesOther_ThenBareKey()
        {
            Loc.Init(Source(Csv("k#other,{count} things,", "bare,Just {count},")), "en");
            Assert.AreEqual("1 things", Loc.Plural("k", 1));
            Assert.AreEqual("Just 4", Loc.Plural("bare", 4));
        }

        [Test] public void SetLanguage_RaisesChangedOnce_AndNotForTheSameLanguage()
        {
            Loc.Init(Source(Csv("a,Hello,"), Csv("a,Privet,")), "en");
            int n = 0;
            void On() => n++;
            Loc.Changed += On;
            try
            {
                Loc.SetLanguage("en");
                Assert.AreEqual(0, n);
                Loc.SetLanguage("ru");
                Assert.AreEqual(1, n);
                Assert.AreEqual("Privet", Loc.Get("a"));
                Loc.SetLanguage("ru");
                Assert.AreEqual(1, n);
            }
            finally { Loc.Changed -= On; }
        }

        [Test] public void Load_MissingFile_FallsBackToEnglish()
        {
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("ru"));
            Loc.Init(Source(Csv("a,Hello,")), "ru");
            Assert.AreEqual("en", Loc.Language);
            Assert.AreEqual("Hello", Loc.Get("a"));
        }

        [Test] public void Init_NeverCalled_ReadsTheShippedEnglishTable()
        {
            // No Init: the first use loads StreamingAssets/Localization/en.csv itself (EditMode and editor tools never run LocBoot).
            Assert.AreEqual("en", Loc.Language);
            Assert.AreEqual("[no.such.key.anywhere]", WarnGet("no.such.key.anywhere"));
        }

        static string WarnGet(string key)
        {
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex(key));
            return Loc.Get(key);
        }

        [Test] public void FromSystem_Maps()
        {
            Assert.AreEqual("ru", LanguagePick.FromSystem(SystemLanguage.Russian));
            Assert.AreEqual("pt-BR", LanguagePick.FromSystem(SystemLanguage.Portuguese));
            Assert.AreEqual("zh-Hans", LanguagePick.FromSystem(SystemLanguage.ChineseSimplified));
        }

        [Test] public void FromSystem_Unsupported_IsEnglish() => Assert.AreEqual("en", LanguagePick.FromSystem(SystemLanguage.Italian));

        [Test] public void FromSystem_ChineseTraditional_IsEnglish()
        {
            Assert.AreEqual("en", LanguagePick.FromSystem(SystemLanguage.ChineseTraditional));
            Assert.AreEqual("en", LanguagePick.FromSystem(SystemLanguage.Chinese));
            Assert.AreEqual("en", LanguagePick.FromSystem(SystemLanguage.Unknown));
        }

        [Test] public void Resolve_SavedWins_ThenSteam_ThenSystem()
        {
            try
            {
                LanguagePick.SteamLanguage = () => "german";
                Assert.AreEqual("fr", LanguagePick.Resolve("fr", SystemLanguage.Russian));
                Assert.AreEqual("de", LanguagePick.Resolve("", SystemLanguage.Russian));
                LanguagePick.SteamLanguage = () => "klingon";
                Assert.AreEqual("ru", LanguagePick.Resolve("", SystemLanguage.Russian));
                LanguagePick.SteamLanguage = null;
                Assert.AreEqual("ru", LanguagePick.Resolve("", SystemLanguage.Russian));
            }
            finally { LanguagePick.SteamLanguage = null; }
        }

        [Test] public void Resolve_UnknownSaved_IsIgnored()
        {
            LanguagePick.SteamLanguage = null;
            Assert.AreEqual("ru", LanguagePick.Resolve("tlh", SystemLanguage.Russian));
        }

        [Test] public void Resolve_SystemLanguageWithoutATable_IsEnglish()
        {
            LanguagePick.SteamLanguage = null;
            Assert.AreEqual("en", LanguagePick.Resolve("", SystemLanguage.Russian, code => code == "en"));
            Assert.AreEqual("ru", LanguagePick.Resolve("", SystemLanguage.Russian, code => true));
        }

        [Test] public void Resolve_SavedCodeWithoutATable_FallsThroughToAuto()
        {
            LanguagePick.SteamLanguage = null;
            Assert.AreEqual("de", LanguagePick.Resolve("ru", SystemLanguage.German, code => code == "de" || code == "en"));
            Assert.AreEqual("en", LanguagePick.Resolve("ru", SystemLanguage.Russian, code => code == "en"));
        }

        [Test] public void Boot_ACodeWithNoTable_StartsInEnglish_WithAWarningNotAnError()
        {
            LanguagePick.SteamLanguage = null;
            var src = Source(Csv("a,Hello,"));
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("saved language 'ru'"));
            GraveyardShift.Gameplay.Localization.LocBoot.Start(src, "ru", SystemLanguage.English);
            Assert.AreEqual("en", Loc.Language);
            Assert.AreEqual("Hello", Loc.Get("a"));
            LogAssert.NoUnexpectedReceived();
        }

        [Test] public void Boot_ASystemLanguageWithNoTable_StartsInEnglish_Silently()
        {
            LanguagePick.SteamLanguage = null;
            GraveyardShift.Gameplay.Localization.LocBoot.Start(Source(Csv("a,Hello,")), "", SystemLanguage.Russian);
            Assert.AreEqual("en", Loc.Language);
            LogAssert.NoUnexpectedReceived();
        }

        [Test] public void Resolve_SavedPseudo_IsRejectedInAReleaseBuild()
        {
            var before = LanguagePick.PseudoAllowed;
            try
            {
                LanguagePick.SteamLanguage = null;
                LanguagePick.PseudoAllowed = () => false;
                Assert.AreEqual("en", LanguagePick.Resolve("qps", SystemLanguage.English));
                LanguagePick.PseudoAllowed = () => true;
                Assert.AreEqual("qps", LanguagePick.Resolve("qps", SystemLanguage.English));
            }
            finally { LanguagePick.PseudoAllowed = before; }
        }

        [Test] public void ResetStatics_ClearsHandlersAndTables()
        {
            Loc.Init(Source(Csv("a,Hello,"), Csv("a,Privet,")), "ru");
            int calls = 0;
            Loc.Changed += () => calls++;
            var reset = typeof(Loc).GetMethod("ResetStatics", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Assert.IsNotNull(reset, "Loc needs a [RuntimeInitializeOnLoadMethod] reset (CLAUDE.md rule 6)");
            Assert.IsNotNull(System.Attribute.GetCustomAttribute(reset, typeof(RuntimeInitializeOnLoadMethodAttribute)));
            reset.Invoke(null, null);
            Assert.IsFalse(Loc.IsReady);
            Loc.Init(Source(Csv("a,Hello,"), Csv("a,Privet,")), "en");
            Loc.SetLanguage("ru");
            Assert.AreEqual(0, calls, "the old handler was dropped");
        }
    }
}
