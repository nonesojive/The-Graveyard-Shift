using System;
using System.Globalization;

namespace GraveyardShift.Core.Economy
{
    /// <summary>Incremental-style short numbers: 999, 1.2K, 34.5M, 123B. Floors so it never overstates.</summary>
    public static class NumberFormat
    {
        static readonly string[] Suffixes = { "", "K", "M", "B", "T", "Qa", "Qi", "Sx", "Sp", "Oc", "No", "Dc" };
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static string Short(double value)
        {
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
                return scaled.ToString("0.#", Inv) + Suffixes[tier];
            }
            return Math.Floor(scaled + 1e-9).ToString("0", Inv) + Suffixes[tier];
        }

        /// <summary>A whole count with comma thousands separators ("6,969"), invariant culture. Allocates: cache the result.</summary>
        public static string Thousands(long value) => value.ToString("N0", Inv);

        /// <summary>mm:ss for the night clock.</summary>
        public static string Clock(float seconds)
        {
            if (seconds < 0) seconds = 0;
            int s = (int)Math.Ceiling(seconds);
            return $"{s / 60}:{s % 60:00}";
        }
    }
}
