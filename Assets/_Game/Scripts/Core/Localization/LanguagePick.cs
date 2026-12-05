using System;
using UnityEngine;

namespace GraveyardShift.Core.Localization
{
    /// <summary>Which language the game starts in: the saved choice, else Steam's, else the operating system's, else English.</summary>
    public static class LanguagePick
    {
        /// <summary>Set by a Steam integration to return Steam's API language name ("schinese"); null when there is none.</summary>
        public static Func<string> SteamLanguage;

        /// <summary>The shipped language for a system language. Unlisted languages, Traditional Chinese and the ambiguous
        /// plain Chinese are English, never a guess.</summary>
        public static string FromSystem(SystemLanguage lang)
        {
            if (lang == SystemLanguage.Unknown) return Languages.English;
            var all = Languages.All;
            for (int i = 0; i < all.Count; i++)
                if (all[i].System == lang) return all[i].Code;
            return Languages.English;
        }

        /// <summary>The pseudo-language is a development aid: a release build ignores a saved <c>qps</c>. Tests set this to check both.</summary>
        public static Func<bool> PseudoAllowed = () => Debug.isDebugBuild || Application.isEditor;

        /// <summary>
        /// The code to start in. <paramref name="saved"/> is <c>GameSettings.Language</c> ("" = Auto). A saved code must be a known
        /// language (the pseudo-language only where <see cref="PseudoAllowed"/>) and, when <paramref name="hasTable"/> is given,
        /// have a table; otherwise the choice falls through to Auto. Steam's and the system's language likewise fall back to
        /// English when they have no table, so the game never starts in a language it cannot show. Null <paramref name="hasTable"/>
        /// means "assume every shipped language has one" (the WebGL preload, before anything is fetched).
        /// </summary>
        public static string Resolve(string saved, SystemLanguage system, Func<string, bool> hasTable = null)
        {
            if (!string.IsNullOrEmpty(saved) && Languages.TryGet(saved, out _)
                && (saved != Languages.Pseudo || PseudoAllowed()) && (hasTable == null || hasTable(saved)))
                return saved;

            string auto = Auto(system);
            return hasTable == null || hasTable(auto) ? auto : Languages.English;
        }

        static string Auto(SystemLanguage system)
        {
            var steam = SteamLanguage;
            if (steam != null)
            {
                string name = steam();
                if (!string.IsNullOrEmpty(name))
                {
                    var all = Languages.All;
                    for (int i = 0; i < all.Count; i++)
                        if (all[i].Steam.Length > 0 && string.Equals(all[i].Steam, name, StringComparison.Ordinal))
                            return all[i].Code;
                }
            }
            return FromSystem(system);
        }
    }
}