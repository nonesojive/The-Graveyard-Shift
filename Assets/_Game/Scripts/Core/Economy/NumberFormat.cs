using System;
using System.Globalization;
using GraveyardShift.Core.Localization;

namespace GraveyardShift.Core.Economy
{
    /// <summary>Incremental-style short numbers: 999, 1.2K, 34.5M, 123B. Floors so it never overstates.</summary>
    public static class NumberFormat
    {
        static readonly string[] Suffixes = { "", "K", "M", "B", "T", "Qa", "Qi", "Sx", "Sp", "Oc", "No", "Dc" };
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        // The language's separators and the K/M/B/T suffixes, read from Loc (num.*) and cached: refreshed only when
        // Loc.Generation moves (Init, SetLanguage, ResetForTests). Missing keys keep the invariant defaults.
        static int s_generation = -1;
        static string s_group = ",", s_decimal = ".";
        static readonly string[] s_suffixes = (string[])Suffixes.Clone();

        static void Refresh()
        {
            int gen = Loc.Generation;
            if (gen == s_generation) return;
            s_group = ","; s_decimal = ".";
            s_suffixes[1] = "K"; s_suffixes[2] = "M"; s_suffixes[3] = "B"; s_suffixes[4] = "T";
            if (Loc.IsReady)
            {
                s_group = Pick("num.group", s_group);
                s_decimal = Pick("num.decimal", s_decimal);
                s_suffixes[1] = Pick("num.suffix.k", "K");
                s_suffixes[2] = Pick("num.suffix.m", "M");
                s_suffixes[3] = Pick("num.suffix.b", "B");
                s_suffixes[4] = Pick("num.suffix.t", "T");
            }
            s_generation = gen;
        }

        static string Pick(string key, string fallback) => Loc.Has(key) ? Loc.Get(key) : fallback;

        public static string Short(double value)
        {
            Refresh();
            if (double.IsNaN(value)) return "NaN";
            if (double.IsInfinity(value)) return value > 0 ? "∞" : "-∞";
            if (value < 0) return "-" + Short(-value);
            if (value < 1000) return Math.Floor(value).ToString("0", Inv);

            int tier = (int)Math.Floor(Math.Log10(value) / 3.0);
            double scaled = value / Math.Pow(1000, tier);
            // Guard against Log10 rounding at exact powers of 1000.
            if (scaled >= 1000) { tier++; scaled /= 1000; }
            else if (scaled < 1) { tier--; scaled *= 1000; }

            if (tier >= Suffixes.Length) return value.ToString("0.##e0", Inv);

            if (scaled < 100)
            {
                scaled = Math.Floor(scaled * 10 + 1e-9) / 10;
                string s = scaled.ToString("0.#", Inv);
                if (s_decimal != ".") s = s.Replace(".", s_decimal);
                return s + s_suffixes[tier];
            }
            return Math.Floor(scaled + 1e-9).ToString("0", Inv) + s_suffixes[tier];
        }

        /// <summary>A whole count with the language's group separator ("6,969" in English). Allocates: cache the result.</summary>
        public static string Thousands(long value)
        {
            Refresh();
            string s = value.ToString("N0", Inv);
            return s_group == "," ? s : s.Replace(",", s_group);
        }

        /// <summary>mm:ss for the night clock.</summary>
        public static string Clock(float seconds)
        {
            if (seconds < 0) seconds = 0;
            int s = (int)Math.Ceiling(seconds);
            return $"{s / 60}:{s % 60:00}";
        }
    }
}
