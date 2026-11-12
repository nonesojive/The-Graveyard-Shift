using System;
using System.Collections.Generic;

namespace GraveyardShift.Core.Rng
{
    public static class WeightedPicker
    {
        /// <returns>Index of the picked entry, or -1 if all weights are ≤ 0.</returns>
        public static int PickIndex<T>(IReadOnlyList<T> items, Func<T, float> weight, RngStream rng)
        {
            float total = 0f;
            for (int i = 0; i < items.Count; i++) total += Math.Max(0f, weight(items[i]));
            if (total <= 0f) return -1;

            double roll = rng.NextDouble() * total;
            for (int i = 0; i < items.Count; i++)
            {
                float w = Math.Max(0f, weight(items[i]));
                if (w <= 0f) continue;
                if (roll < w) return i;
                roll -= w;
            }
            // Floating point fallthrough: return last positive-weight entry.
            for (int i = items.Count - 1; i >= 0; i--)
                if (weight(items[i]) > 0f) return i;
            return -1;
        }

        public static T Pick<T>(IReadOnlyList<T> items, Func<T, float> weight, RngStream rng)
        {
            int i = PickIndex(items, weight, rng);
            return i < 0 ? default : items[i];
        }
    }
}
