using System;
using System.Collections.Generic;

namespace GraveyardShift.Core.Perf
{
    /// <summary>
    /// The 60 fps floor (owner, playtest 2026-11-21, spec Part D: "the game never drops below 60 fps" in the late full
    /// game on this PC). Plain C#, shared by the late-game stress test, the Windows bench and its own EditMode test:
    /// frame times in milliseconds, the warm-up frames skipped, p99 and max both within <see cref="BudgetMs"/>.
    /// </summary>
    public static class FrameBudget
    {
        /// <summary>One frame at 60 fps.</summary>
        public const double BudgetMs = 1000.0 / 60.0; // 16.67

        /// <summary>The q-quantile (0..1) of the samples, nearest rank on a sorted copy; NaN when there are none.</summary>
        public static double Percentile(IReadOnlyList<double> samples, double q, int skip = 0)
        {
            int n = samples.Count - skip;
            if (n <= 0) return double.NaN;
            var sorted = new double[n];
            for (int i = 0; i < n; i++) sorted[i] = samples[skip + i];
            Array.Sort(sorted);
            int k = (int)Math.Ceiling(q * n) - 1;
            return sorted[Math.Max(0, Math.Min(n - 1, k))];
        }

        /// <summary>p50 / p95 / p99 / max of the samples after the first <paramref name="skip"/>.</summary>
        public static (double p50, double p95, double p99, double max) Summary(IReadOnlyList<double> samples, int skip = 0) =>
            (Percentile(samples, 0.50, skip), Percentile(samples, 0.95, skip), Percentile(samples, 0.99, skip), Percentile(samples, 1.0, skip));

        /// <summary>
        /// Null if the frames after the warm-up keep the budget (p99 and max both at or under <paramref name="budgetMs"/>),
        /// else what broke it: the p99, the max and the index of the worst frame.
        /// </summary>
        public static string Check(IReadOnlyList<double> frameMs, int warmup, double budgetMs = BudgetMs)
        {
            if (frameMs.Count - warmup <= 0) return $"no frames measured after a warm-up of {warmup}";
            var (_, _, p99, max) = Summary(frameMs, warmup);
            if (p99 <= budgetMs && max <= budgetMs) return null;
            int worst = warmup;
            for (int i = warmup; i < frameMs.Count; i++) if (frameMs[i] > frameMs[worst]) worst = i;
            return $"p99 {p99:0.00} ms, max {max:0.00} ms (frame {worst}) against a budget of {budgetMs:0.00} ms";
        }
    }
}
