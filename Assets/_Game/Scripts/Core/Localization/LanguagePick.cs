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

        /// <summary>The code to start in. <paramref name="saved"/> is <c>GameSettings.Language</c> ("" = Auto).</summary>
        public static string Resolve(string saved, SystemLanguage system)
        {
            if (!string.IsNullOrEmpty(saved) && Languages.TryGet(saved, out _)) return saved;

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
