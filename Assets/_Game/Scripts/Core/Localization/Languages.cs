using System;
using System.Collections.Generic;
using UnityEngine;

namespace GraveyardShift.Core.Localization
{
    /// <summary>Which static font atlas covers a language's glyphs.</summary>
    public enum FontSet { Latin, LatinExtended, Cyrillic, SimplifiedChinese, Japanese, Korean }

    /// <summary>One shipped language. <see cref="Steam"/> is Steam's API language name, empty for the pseudo-language.</summary>
    public readonly struct LanguageInfo
    {
        public readonly string Code;
        public readonly string NativeName;
        public readonly SystemLanguage System;
        public readonly string Steam;
        public readonly FontSet Fonts;

        public LanguageInfo(string code, string nativeName, SystemLanguage system, string steam, FontSet fonts)
        {
            Code = code; NativeName = nativeName; System = system; Steam = steam; Fonts = fonts;
        }
    }

    /// <summary>The languages the game ships, in the order the Options screen lists them.</summary>
    public static class Languages
    {
        public const string English = "en";
        public const string Pseudo = "qps";

        static readonly LanguageInfo[] _all =
        {
            new LanguageInfo("en", "English", SystemLanguage.English, "english", FontSet.Latin),
            new LanguageInfo("zh-Hans", "简体中文", SystemLanguage.ChineseSimplified, "schinese", FontSet.SimplifiedChinese),
            new LanguageInfo("ru", "Русский", SystemLanguage.Russian, "russian", FontSet.Cyrillic),
            new LanguageInfo("de", "Deutsch", SystemLanguage.German, "german", FontSet.Latin),
            new LanguageInfo("fr", "Français", SystemLanguage.French, "french", FontSet.Latin),
            new LanguageInfo("es", "Español", SystemLanguage.Spanish, "spanish", FontSet.Latin),
            new LanguageInfo("ko", "한국어", SystemLanguage.Korean, "koreana", FontSet.Korean),
            new LanguageInfo("ja", "日本語", SystemLanguage.Japanese, "japanese", FontSet.Japanese),
            new LanguageInfo("pt-BR", "Português (Brasil)", SystemLanguage.Portuguese, "brazilian", FontSet.Latin),
            new LanguageInfo("pl", "Polski", SystemLanguage.Polish, "polish", FontSet.LatinExtended),
            new LanguageInfo("qps", "[Ṕšéúðó]", SystemLanguage.Unknown, string.Empty, FontSet.Latin),
        };

        public static IReadOnlyList<LanguageInfo> All => _all;

        public static bool TryGet(string code, out LanguageInfo info)
        {
            for (int i = 0; i < _all.Length; i++)
                if (string.Equals(_all[i].Code, code, StringComparison.Ordinal)) { info = _all[i]; return true; }
            info = default;
            return false;
        }
    }
}
