using System.Text;

namespace GraveyardShift.Core.Localization
{
    /// <summary>
    /// The pseudo-language (<c>qps</c>): English run through a fixed accent table, wrapped in brackets and padded 40%
    /// longer, so a build shows at a glance which text is still hard-coded (no brackets), which labels overflow
    /// (the padding) and which characters the fonts lack. Plain C#.
    /// Only Latin-1 letters are used: Creepster has no Polish letters, and both current fonts draw all of Latin-1.
    /// </summary>
    public static class PseudoLoc
    {
        // Lower case: a e i o u n c y. Upper case: A E I O U N C Y. Everything else stays as it is.
        const string From = "aeiouncyAEIOUNCY";
        const string To   = "áéíöüñçýÁÉÍÖÜÑÇÝ";

        /// <summary>Every character the mapping can produce, plus the bracket and pad characters.</summary>
        public static string MappedCharacters => To + "[]~";

        /// <summary>Keys copied unchanged: the number format's own characters would be wrecked by accents and padding.</summary>
        const string NumberPrefix = "num.";

        public static string Make(string english)
        {
            english = english ?? string.Empty;
            var sb = new StringBuilder(english.Length * 2 + 4);
            sb.Append('[');
            for (int i = 0; i < english.Length; i++)
            {
                char c = english[i];
                if (c == '{')
                {
                    int close = english.IndexOf('}', i + 1);
                    if (close > i) { sb.Append(english, i, close - i + 1); i = close; continue; }
                }
                else if (c == '\\' && i + 1 < english.Length)
                {
                    sb.Append(c).Append(english[i + 1]); i++; continue; // an escape such as \n: its letter is not text
                }
                int at = From.IndexOf(c);
                sb.Append(at >= 0 ? To[at] : c);
            }
            // ceil(len * 1.4) in integers: 10 * 1.4 is 14.000000000000002 as a double.
            int target = (english.Length * 14 + 9) / 10;
            for (int n = english.Length; n < target; n++) sb.Append('~');
            sb.Append(']');
            return sb.ToString();
        }

        /// <summary>The whole <c>qps.csv</c>: every English row, text pseudo-localised (the number keys copied), contexts copied.</summary>
        public static string MakeTable(LocTable english)
        {
            var sb = new StringBuilder();
            CsvWriter.Row(sb, "key", "text", "context");
            foreach (string key in english.Keys)
            {
                english.TryGet(key, out string text);
                string outText = key.StartsWith(NumberPrefix, System.StringComparison.Ordinal) ? text : Make(text);
                CsvWriter.Row(sb, key, outText, english.ContextOf(key));
            }
            return sb.ToString();
        }
    }
}
