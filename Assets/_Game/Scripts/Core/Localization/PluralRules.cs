using System;

namespace GraveyardShift.Core.Localization
{
    /// <summary>The CLDR plural categories this game's languages use (Zero and Two are never needed).</summary>
    public enum PluralCategory { One, Few, Many, Other }

    /// <summary>
    /// CLDR plural rules for whole numbers. An unknown language code uses the English rule. The fractional and
    /// compact-number forms CLDR adds to French, Spanish and Portuguese ("many" for millions) are not modelled:
    /// the game only counts whole things.
    /// </summary>
    public static class PluralRules
    {
        public static PluralCategory For(string code, long n)
        {
            long a = n < 0 ? -n : n;
            switch (code)
            {
                case "ja":
                case "zh-Hans":
                case "ko":
                    return PluralCategory.Other;
                case "fr":
                case "pt-BR":
                    return a == 0 || a == 1 ? PluralCategory.One : PluralCategory.Other;
                case "ru":
                {
                    long m10 = a % 10, m100 = a % 100;
                    if (m10 == 1 && m100 != 11) return PluralCategory.One;
                    if (m10 >= 2 && m10 <= 4 && (m100 < 12 || m100 > 14)) return PluralCategory.Few;
                    return PluralCategory.Many;
                }
                case "pl":
                {
                    if (a == 1) return PluralCategory.One;
                    long m10 = a % 10, m100 = a % 100;
                    if (m10 >= 2 && m10 <= 4 && (m100 < 12 || m100 > 14)) return PluralCategory.Few;
                    return PluralCategory.Many;
                }
                default: // en, de, es, qps and anything unknown
                    return a == 1 ? PluralCategory.One : PluralCategory.Other;
            }
        }
    }
}
