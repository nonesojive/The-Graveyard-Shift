using System.Collections.Generic;
using System.Text;

namespace GraveyardShift.Core.Localization
{
    /// <summary>
    /// One language's strings, read from a <c>key,text,context</c> CSV (RFC 4180 quoting: a cell with a comma, a quote
    /// or a line break is wrapped in quotes and its quotes are doubled). A UTF-8 byte order mark and CRLF line ends are
    /// tolerated. Plain C#: <see cref="Parse"/> never throws; whatever is wrong with the file comes back as human-readable
    /// problems carrying the 1-based line number, and the rows that are fine are still loaded.
    /// </summary>
    public sealed class LocTable
    {
        const string HeaderKey = "key", HeaderText = "text", HeaderContext = "context";

        readonly Dictionary<string, string> _text = new Dictionary<string, string>();
        readonly Dictionary<string, string> _context = new Dictionary<string, string>();
        readonly List<string> _keys = new List<string>();

        public int Count => _keys.Count;

        /// <summary>Keys in file order.</summary>
        public IEnumerable<string> Keys => _keys;

        public bool TryGet(string key, out string text)
        {
            if (key != null && _text.TryGetValue(key, out text)) return true;
            text = null;
            return false;
        }

        /// <summary>The translator note for a key; empty when there is none (or no such key).</summary>
        public string ContextOf(string key) => key != null && _context.TryGetValue(key, out var c) ? c : string.Empty;

        public static LocTable Parse(string csv, out List<string> problems)
        {
            problems = new List<string>();
            var table = new LocTable();
            if (string.IsNullOrEmpty(csv)) { problems.Add("line 1: missing header row (key,text,context)"); return table; } // loc-ok: dev-facing

            int i = csv.Length > 0 && csv[0] == '\uFEFF' ? 1 : 0;
            int line = 1;
            bool header = true;
            var cells = new List<string>(3);
            var cell = new StringBuilder();

            while (i < csv.Length)
            {
                // Read one record (it may span physical lines when a quoted cell holds a line break).
                cells.Clear();
                cell.Clear();
                int startLine = line;
                bool inQuotes = false, wasQuoted = false, junkAfterQuote = false, recordEnded = false;

                while (i < csv.Length && !recordEnded)
                {
                    char c = csv[i];
                    if (inQuotes)
                    {
                        if (c == '"')
                        {
                            if (i + 1 < csv.Length && csv[i + 1] == '"') { cell.Append('"'); i += 2; continue; }
                            inQuotes = false; i++; continue;
                        }
                        if (c == '\n') line++;
                        cell.Append(c); i++; continue;
                    }
                    switch (c)
                    {
                        case '"':
                            if (cell.Length == 0 && !wasQuoted) { inQuotes = true; wasQuoted = true; }
                            else if (wasQuoted) junkAfterQuote = true;
                            else cell.Append(c); // a stray quote inside an unquoted cell is just a character
                            i++; break;
                        case ',':
                            cells.Add(cell.ToString()); cell.Clear(); wasQuoted = false; i++; break;
                        case '\r':
                            i++; break; // CRLF: the \n that follows ends the record
                        case '\n':
                            line++; i++; recordEnded = true; break;
                        default:
                            if (wasQuoted) junkAfterQuote = true;
                            cell.Append(c); i++; break;
                    }
                }

                if (inQuotes)
                {
                    problems.Add("line " + startLine + ": malformed row (a quote is never closed)"); // loc-ok: dev-facing
                    break; // the rest of the file is inside that quote
                }
                cells.Add(cell.ToString());

                if (header)
                {
                    header = false;
                    if (cells.Count != 3 || cells[0] != HeaderKey || cells[1] != HeaderText || cells[2] != HeaderContext)
                        problems.Add("line " + startLine + ": missing header row (expected key,text,context)"); // loc-ok: dev-facing
                    continue; // a wrong first row is dropped; the rest is read as data
                }

                if (cells.Count == 1 && cells[0].Length == 0) continue; // blank line

                if (junkAfterQuote)
                {
                    problems.Add("line " + startLine + ": malformed row (text after a closing quote)"); // loc-ok: dev-facing
                    continue;
                }
                if (cells.Count < 2 || cells.Count > 3)
                {
                    problems.Add("line " + startLine + ": malformed row (expected key,text,context, got " + cells.Count + " cells)"); // loc-ok: dev-facing
                    continue;
                }
                string key = cells[0], text = cells[1], ctx = cells.Count == 3 ? cells[2] : string.Empty;
                if (key.Length == 0)
                {
                    problems.Add("line " + startLine + ": malformed row (empty key)"); // loc-ok: dev-facing
                    continue;
                }
                if (table._text.ContainsKey(key))
                {
                    problems.Add("line " + startLine + ": duplicate key '" + key + "' (the first one is kept)"); // loc-ok: dev-facing
                    continue;
                }
                if (text.Length == 0) problems.Add("line " + startLine + ": empty text for '" + key + "'"); // loc-ok: dev-facing
                table._text[key] = text;
                table._context[key] = ctx;
                table._keys.Add(key);
            }
            return table;
        }
    }
}
