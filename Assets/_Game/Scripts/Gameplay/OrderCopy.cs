using System;
using System.Text;
using GraveyardShift.Core.Localization;
using GraveyardShift.Core.Orders;

namespace GraveyardShift.Gameplay
{
    /// <summary>
    /// The shift order as words: the HUD line and the newsletter's front page (Task 10). The strings are built from
    /// loc keys (<c>material.*</c>, <c>hud.order*</c>, <c>paper.order.*</c>); callers cache what they get, since each call allocates.
    /// </summary>
    public static class OrderCopy
    {
        /// <summary>The wording a met line wears on the HUD (rich text, the HUD's label has it on).</summary>
        public const string MetOpen = "<color=#7CFF9A>", MetClose = "</color>";

        /// <summary>The material's name for an amount ("Wood", "Ingot", "Ingots"); plural-aware for the countable ones.</summary>
        public static string MaterialName(MaterialKind kind, long amount)
        {
            string key = "material." + kind.ToString().ToLowerInvariant(); // loc-ok: built key, rows in en.csv
            return Loc.Plural(key, amount);
        }

        /// <summary>How many of a line's amount to show: whole units, never past the ask.</summary>
        public static long Whole(double amount) => (long)Math.Floor(amount + 1e-9);

        /// <summary>"5 Wood, 2 Ingots": what the order asks for, for the newsletter.</summary>
        public static string Wanted(ShiftOrder order)
        {
            var sb = new StringBuilder(48);
            for (int i = 0; i < order.Lines.Length; i++)
            {
                if (i > 0) sb.Append(", ");
                long want = Whole(order.Lines[i].wanted);
                sb.Append(Loc.Format("paper.order.line", ("want", want), ("material", MaterialName(order.Lines[i].material, want))));
            }
            return sb.ToString();
        }

        /// <summary>The newsletter's front-page body for the order for the next night.</summary>
        public static string Tonight(ShiftOrder order) => Loc.Format("paper.order.tonight", ("lines", Wanted(order)));

        /// <summary>"Order: 3/4 Wood, 0/1 Ingot": the HUD line, a met line in green.</summary>
        public static string HudLine(ShiftOrder order)
        {
            var sb = new StringBuilder(64);
            for (int i = 0; i < order.Lines.Length; i++)
            {
                if (i > 0) sb.Append(", ");
                var l = order.Lines[i];
                long want = Whole(l.wanted);
                long have = Math.Min(Whole(l.delivered), want);
                bool met = l.delivered >= l.wanted;
                if (met) sb.Append(MetOpen);
                sb.Append(Loc.Format("hud.order_line", ("have", have), ("want", want), ("material", MaterialName(l.material, want))));
                if (met) sb.Append(MetClose);
            }
            return Loc.Format("hud.order", ("lines", sb.ToString()));
        }

        /// <summary>The summary row for last night's order: met (with the Power paid) or missed; null when there was none.</summary>
        public static string ResultRow(in NightReport report)
        {
            if (report.OrderLines == null) return null;
            return report.OrderMet
                ? Loc.Format("paper.order.met", ("power", GraveyardShift.Core.Economy.NumberFormat.Short(report.OrderPayout)))
                : Loc.Get("paper.order.missed");
        }
    }
}
