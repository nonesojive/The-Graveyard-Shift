using System.Text;

namespace GraveyardShift.Core.Onboarding
{
    /// <summary>The player's name on the Night 0 sticker: what it defaults to and how typed text is cleaned.</summary>
    public static class PlayerName
    {
        public const string Default = "Intern #4471";
        public const int MaxLength = 16;

        /// <summary>
        /// ASCII letters, digits and single spaces only (accented and non-Latin letters, emoji and other symbols are
        /// dropped; the default passes through unchanged), trimmed, cut to
        /// <see cref="MaxLength"/>; nothing left, or a name the filter blocks (<see cref="IsBlocked"/>), gives
        /// <see cref="Default"/>.
        /// </summary>
        public static string Sanitize(string raw)
        {
            // The default keeps its '#' (it is sanitized again by the director and OnboardingLines.Format).
            if (string.IsNullOrEmpty(raw) || raw == Default) return Default;
            var sb = new StringBuilder(raw.Length);
            foreach (char c in raw)
            {
                if (IsNameChar(c)) sb.Append(c);
                else if (c == ' ' && sb.Length > 0 && sb[sb.Length - 1] != ' ') sb.Append(' ');
            }
            string s = sb.ToString().Trim();
            if (s.Length > MaxLength) s = s.Substring(0, MaxLength).TrimEnd();
            return s.Length == 0 || IsBlocked(s) ? Default : s;
        }

        /// <summary>
        /// ASCII letters and digits only (Task 7 fix round 1): the fonts are static atlases of ASCII, so an é, ß or
        /// Cyrillic letter would draw as a gap in Linda's lines and the newsletter.
        /// </summary>
        public static bool IsNameChar(char c) => (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9');

        // ───────────────────────────── the filter (playtest 2026-11-23) ─────────────────────────────

        // A basic filter, not a moderation system: slurs and the strongest swearing, so Linda and the newsletter never
        // read them back. Checked on letters only, after undoing number-for-letter swaps (0→o, 1→i, 3→e, 4→a, 5→s,
        // 7→t, 8→b, 9→g) and squashing repeated letters, so "F U C K", "fuuuck" and "sh1t" are caught too.
        // Anywhere: blocked wherever they appear in the squashed name (long enough not to hit ordinary names).
        static readonly string[] Anywhere =
        {
            "fuck", "shit", "bitch", "biatch", "cunt", "nigger", "nigga", "faggot", "retard", "whore", "slut",
            "pussy", "dickhead", "cocksucker", "penis", "vagina", "dildo", "porn", "nazi", "hitler", "kike",
            "wetback", "tranny", "twat", "jizz", "bastard", "molest", "pedophile", "paedophile",
        };

        // Whole words only: short ones that sit inside ordinary words and names (Cassandra, therapist, swanky,
        // document, Hancock, Fukuda...).
        static readonly string[] WholeWord =
        {
            "ass", "arse", "fag", "gay", "sex", "tit", "tits", "hoe", "rape", "rapist", "nig", "niga", "coon", "jap",
            "spic", "dick", "cock", "cum", "wank", "wanker", "fuk", "pedo", "chink", "niger", "kkk",
        };

        // Ordinary words and names the Anywhere list would otherwise catch.
        static readonly string[] Allowed = { "scunthorpe", "penistone", "shitake", "nigeria" };

        /// <summary>True if the name holds a slur or strong swearing (see the lists above). Case and spacing don't matter.</summary>
        public static bool IsBlocked(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            var words = Normalize(name).Split(' ');
            var squashed = new StringBuilder();
            foreach (var w in words)
            {
                if (w.Length == 0) continue;
                // "asss" is "ass", but "as" is not (squashing must not make a word shorter than the bad one).
                foreach (var bad in WholeWord) if (w.Length >= bad.Length && Squash(w) == Squash(bad)) return true;
                squashed.Append(w);
            }
            string all = Squash(squashed.ToString());
            foreach (var ok in Allowed)
            {
                string sq = Squash(ok);
                if (all == sq) return false;
            }
            foreach (var bad in Anywhere)
            {
                string sq = Squash(bad);
                int at = all.IndexOf(sq, System.StringComparison.Ordinal);
                while (at >= 0)
                {
                    if (!InsideAllowed(all, at, sq.Length)) return true;
                    at = all.IndexOf(sq, at + 1, System.StringComparison.Ordinal);
                }
            }
            return false;
        }

        static bool InsideAllowed(string all, int at, int len)
        {
            foreach (var ok in Allowed)
            {
                string sq = Squash(ok);
                int start = all.IndexOf(sq, System.StringComparison.Ordinal);
                while (start >= 0)
                {
                    if (at >= start && at + len <= start + sq.Length) return true;
                    start = all.IndexOf(sq, start + 1, System.StringComparison.Ordinal);
                }
            }
            return false;
        }

        /// <summary>Lower case, digits read as the letters they stand in for, anything else a space.</summary>
        static string Normalize(string s)
        {
            var sb = new StringBuilder(s.Length);
            foreach (char raw in s)
            {
                char c = char.ToLowerInvariant(raw);
                c = c switch { '0' => 'o', '1' => 'i', '3' => 'e', '4' => 'a', '5' => 's', '7' => 't', '8' => 'b', '9' => 'g', '@' => 'a', '$' => 's', _ => c };
                sb.Append(c >= 'a' && c <= 'z' ? c : ' ');
            }
            // Single letters spaced out ("f u c k") read as one word.
            var parts = sb.ToString().Split(' ');
            var outSb = new StringBuilder(s.Length);
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i].Length == 0) continue;
                bool single = parts[i].Length == 1;
                bool prevSingle = outSb.Length > 0 && i > 0 && LastWasSingle(parts, i);
                if (outSb.Length > 0 && !(single && prevSingle)) outSb.Append(' ');
                outSb.Append(parts[i]);
            }
            return outSb.ToString();
        }

        static bool LastWasSingle(string[] parts, int i)
        {
            for (int j = i - 1; j >= 0; j--)
                if (parts[j].Length > 0) return parts[j].Length == 1;
            return false;
        }

        /// <summary>Runs of the same letter squashed to one ("fuuuck" → "fuck").</summary>
        static string Squash(string s)
        {
            var sb = new StringBuilder(s.Length);
            foreach (char c in s)
                if (sb.Length == 0 || sb[sb.Length - 1] != c) sb.Append(c);
            return sb.ToString();
        }
    }
}
