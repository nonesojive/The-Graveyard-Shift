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
        /// <see cref="MaxLength"/>; nothing left gives <see cref="Default"/>.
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
            return s.Length == 0 ? Default : s;
        }

        /// <summary>
        /// ASCII letters and digits only (Task 7 fix round 1): the fonts are static atlases of ASCII, so an é, ß or
        /// Cyrillic letter would draw as a gap in Linda's lines and the newsletter.
        /// </summary>
        public static bool IsNameChar(char c) => (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9');
    }
}
