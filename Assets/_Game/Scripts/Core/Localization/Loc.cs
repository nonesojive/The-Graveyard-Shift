using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using GraveyardShift.Core.Economy;
using GraveyardShift.Gameplay.Localization;
using UnityEngine;

namespace GraveyardShift.Core.Localization
{
    /// <summary>
    /// Looks text up by key. A line missing from the current language (or empty there) comes from English, else it is
    /// shown as <c>[key]</c> with one warning per key per session. <see cref="Get"/> allocates nothing for a present
    /// key; <see cref="Format"/> and <see cref="Plural"/> allocate, so callers cache the result and rebuild on input
    /// or on <see cref="Changed"/>. Works without <see cref="Init"/> (edit mode, editor tools): the first use reads
    /// English from <see cref="StreamingLocSource"/>.
    /// </summary>
    public static class Loc
    {
        static ILocSource s_source;
        static LocTable s_current, s_english;
        static string s_language = Languages.English;
        static bool s_ready, s_deferred;
        static readonly HashSet<string> s_warned = new HashSet<string>();
        static readonly StringBuilder s_sb = new StringBuilder(128);

        /// <summary>Raised after the language changed (not when it was set to the language already current).</summary>
        public static event Action Changed;

        public static string Language { get { EnsureReady(); return s_language; } }

        /// <summary>Bumps whenever the tables behind <see cref="Get"/> may have changed (Init, SetLanguage, ResetForTests).
        /// Reading it never initialises Loc, so caches can compare it cheaply and refresh when it moves.</summary>
        public static int Generation { get; private set; }

        /// <summary>Loads English and <paramref name="code"/> from <paramref name="src"/>. Does not raise <see cref="Changed"/>.</summary>
        public static void Init(ILocSource src, string code)
        {
            s_deferred = false;
            s_source = src;
            s_warned.Clear();
            s_english = LoadTable(Languages.English, true);
            LoadCurrent(code);
            s_ready = true;
            Generation++;
        }

        /// <summary>True once tables are loaded (by <see cref="Init"/> or the first lookup).</summary>
        public static bool IsReady => s_ready;

        /// <summary>The tables are on their way (WebGL preload): until <see cref="Init"/>, lookups show <c>[key]</c> instead of
        /// self-initialising from a source that can't read anything there.</summary>
        public static void Defer()
        {
            s_deferred = true;
            s_ready = false;
            Generation++;
        }

        public static void SetLanguage(string code)
        {
            EnsureReady();
            if (string.IsNullOrEmpty(code) || string.Equals(code, s_language, StringComparison.Ordinal)) return;
            string before = s_language;
            LoadCurrent(code);
            Generation++;
            if (!string.Equals(before, s_language, StringComparison.Ordinal)) Changed?.Invoke();
        }

        public static string Get(string key)
        {
            EnsureReady();
            if (TryFind(key, out string text, out _)) return text;
            return Missing(key);
        }

        /// <summary>True when a table exists for language <paramref name="code"/> (English always). For lists of choosable languages.</summary>
        public static bool HasTable(string code)
        {
            EnsureReady();
            return string.Equals(code, Languages.English, StringComparison.Ordinal) || (s_source != null && s_source.Has(code));
        }

        public static bool Has(string key)
        {
            EnsureReady();
            return TryFind(key, out _, out _);
        }

        /// <summary>Replaces <c>{name}</c> with the value; an unknown placeholder stays as written. Whole numbers print with
        /// thousands separators (<see cref="NumberFormat.Thousands"/>), other values invariantly.</summary>
        public static string Format(string key, params (string name, object value)[] args) => Fill(Get(key), args, null, 0);

        /// <summary>Picks <c>key#one/few/many/other</c> by the language's plural rule for <paramref name="count"/> (missing
        /// variant: <c>#other</c>, then the bare key) and fills <c>{count}</c> as well as <paramref name="args"/>.</summary>
        public static string Plural(string key, long count, params (string name, object value)[] args)
        {
            EnsureReady();
            // Each table is tried with its own language's rule: the current table, then English.
            if (!PickPlural(s_current, s_language, key, count, out string text)
                && (ReferenceEquals(s_current, s_english) || !PickPlural(s_english, Languages.English, key, count, out text)))
                text = Missing(key);
            return Fill(text, args, "count", count);
        }

        static bool PickPlural(LocTable table, string language, string key, long count, out string text)
        {
            text = null;
            if (table == null || key == null) return false;
            return NonEmpty(table, key + "#" + CategoryName(PluralRules.For(language, count)), out text)
                || NonEmpty(table, key + "#other", out text)
                || NonEmpty(table, key, out text);
        }

        static bool NonEmpty(LocTable table, string key, out string text) => table.TryGet(key, out text) && text.Length > 0;

        /// <summary>Forgets everything, including the source: the next use self-initialises with English only. Tests only.</summary>
        public static void ResetForTests()
        {
            s_source = null; s_current = null; s_english = null;
            s_language = Languages.English;
            s_ready = false; s_deferred = false;
            s_warned.Clear();
            Changed = null;
            Generation++;
        }

        /// <summary>Every Play session starts clean (Enter Play Mode without domain reload keeps statics, so stale <see cref="Changed"/>
        /// handlers and tables would survive). Runs before <c>LocBoot</c> loads the real tables; <see cref="Generation"/> only moves
        /// forward, so caches keyed on it (NumberFormat, LanguageFonts) refresh.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => ResetForTests();

        // ---- internals ----

        static void EnsureReady()
        {
            if (s_ready || s_deferred) return;
            // Edit mode, editor tools, tests: nobody ran LocBoot. English only.
            Init(new StreamingLocSource(), Languages.English);
        }

        static void LoadCurrent(string code)
        {
            if (string.IsNullOrEmpty(code) || string.Equals(code, Languages.English, StringComparison.Ordinal))
            {
                s_current = s_english; s_language = Languages.English;
                return;
            }
            var table = LoadTable(code, false);
            if (table == null)
            {
                Debug.LogError("Localization: no table for '" + code + "'; using English.");
                s_current = s_english; s_language = Languages.English;
                return;
            }
            s_current = table; s_language = code;
        }

        static LocTable LoadTable(string code, bool isEnglish)
        {
            if (s_source != null && s_source.TryRead(code, out string csv) && csv != null)
            {
                var table = LocTable.Parse(csv, out var problems);
                for (int i = 0; i < problems.Count; i++)
                    Debug.LogWarning("Localization (" + code + ".csv) " + problems[i]);
                return table;
            }
            if (isEnglish)
            {
                Debug.LogError("Localization: no English table; text shows as [key].");
                return new LocTable();
            }
            return null;
        }

        static bool TryFind(string key, out string text, out bool fromCurrent)
        {
            if (s_current != null && s_current.TryGet(key, out text) && text.Length > 0) { fromCurrent = true; return true; }
            if (s_english != null && s_english.TryGet(key, out text) && text.Length > 0)
            {
                fromCurrent = ReferenceEquals(s_current, s_english);
                return true;
            }
            text = null; fromCurrent = false;
            return false;
        }

        static string Missing(string key)
        {
            if (s_warned.Add(key ?? string.Empty))
                Debug.LogWarning("Localization: missing key '" + key + "' (language " + s_language + ", and English).");
            return "[" + key + "]";
        }

        static string CategoryName(PluralCategory c)
        {
            switch (c)
            {
                case PluralCategory.One: return "one";
                case PluralCategory.Few: return "few";
                case PluralCategory.Many: return "many";
                default: return "other";
            }
        }

        static string Fill(string template, (string name, object value)[] args, string extraName, long extra)
        {
            if (template.IndexOf('{') < 0) return template;
            var sb = s_sb;
            sb.Length = 0;
            int i = 0;
            while (i < template.Length)
            {
                char c = template[i];
                if (c == '{')
                {
                    int close = template.IndexOf('}', i + 1);
                    if (close > i + 1)
                    {
                        string name = template.Substring(i + 1, close - i - 1);
                        if (TryValue(name, args, extraName, extra, out string value))
                        {
                            sb.Append(value);
                            i = close + 1;
                            continue;
                        }
                    }
                }
                sb.Append(c);
                i++;
            }
            return sb.ToString();
        }

        static bool TryValue(string name, (string name, object value)[] args, string extraName, long extra, out string value)
        {
            if (args != null)
                for (int i = 0; i < args.Length; i++)
                    if (string.Equals(args[i].name, name, StringComparison.Ordinal)) { value = Text(args[i].value); return true; }
            if (extraName != null && string.Equals(name, extraName, StringComparison.Ordinal)) { value = NumberFormat.Thousands(extra); return true; }
            value = null;
            return false;
        }

        static string Text(object v)
        {
            switch (v)
            {
                case null: return string.Empty;
                case string s: return s;
                case int i: return NumberFormat.Thousands(i);
                case long l: return NumberFormat.Thousands(l);
                case short sh: return NumberFormat.Thousands(sh);
                case byte b: return NumberFormat.Thousands(b);
                case sbyte sb: return NumberFormat.Thousands(sb);
                case ushort us: return NumberFormat.Thousands(us);
                case uint ui: return NumberFormat.Thousands(ui);
                case ulong ul when ul <= long.MaxValue: return NumberFormat.Thousands((long)ul);
                case IFormattable f: return f.ToString(null, CultureInfo.InvariantCulture);
                default: return v.ToString();
            }
        }
    }
}
