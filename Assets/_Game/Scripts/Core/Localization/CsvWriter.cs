using System.Text;

namespace GraveyardShift.Core.Localization
{
    /// <summary>Writes localization CSV rows the way <see cref="LocTable.Parse"/> reads them: RFC 4180 quoting, LF line ends.</summary>
    public static class CsvWriter
    {
        public static void Row(StringBuilder sb, string key, string text, string context)
        {
            Cell(sb, key); sb.Append(',');
            Cell(sb, text); sb.Append(',');
            Cell(sb, context); sb.Append('\n');
        }

        static void Cell(StringBuilder sb, string value)
        {
            value = value ?? string.Empty;
            if (value.IndexOfAny(new[] { ',', '"', '\n', '\r' }) < 0) { sb.Append(value); return; }
            sb.Append('"').Append(value.Replace("\"", "\"\"")).Append('"');
        }
    }
}
