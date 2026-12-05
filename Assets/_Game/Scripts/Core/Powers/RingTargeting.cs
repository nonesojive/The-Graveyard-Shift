using System;
using System.Collections.Generic;
using UnityEngine;

namespace GraveyardShift.Core.Powers
{
    /// <summary>Why a cast took fewer targets than the ring held. None means every eligible candidate was taken.</summary>
    public enum CastShort
    {
        None = 0,
        NoTargets = 1,
        Mana = 2,
        Cap = 3,
        MaxTargets = 4,
    }

    /// <summary>
    /// Ring targeting: who a cast hits. Plain C#, allocates nothing beyond the caller's result list.
    /// </summary>
    public static class RingTargeting
    {
        /// <summary>
        /// Fills <paramref name="result"/> (cleared first) with the indices of the candidates a cast takes: eligible, inside
        /// the radius, nearest first (ties by lower index), at most min(maxTargets, capRoom, floor(mana / costEach)).
        /// A costEach of 0 or less means mana is no limit. Returns why the cast fell short; when two limits are equally
        /// tight the order of preference is Mana, then Cap, then MaxTargets.
        /// </summary>
        public static CastShort Pick(Vector3 centre, float radius, IReadOnlyList<Vector3> candidates, IReadOnlyList<bool> eligible,
            int maxTargets, int capRoom, float costEach, float mana, List<int> result)
        {
            result.Clear();
            float r2 = radius * radius;
            int n = candidates.Count;

            int inRing = 0;
            for (int i = 0; i < n; i++)
                if (eligible[i] && (candidates[i] - centre).sqrMagnitude <= r2) inRing++;
            if (inRing == 0) return CastShort.NoTargets;

            int manaLimit = int.MaxValue;
            if (costEach > 0f)
            {
                float m = Math.Max(0f, mana);
                double k = Math.Floor(m / costEach + 1e-4);
                manaLimit = k >= int.MaxValue ? int.MaxValue : (int)k;
            }
            int capLimit = Math.Max(0, capRoom);
            int maxLimit = Math.Max(0, maxTargets);
            int limit = Math.Min(manaLimit, Math.Min(capLimit, maxLimit));
            int take = Math.Min(limit, inRing);

            // Selection by repeated nearest-after-the-last-pick: no sorting, no scratch memory.
            float lastD = float.NegativeInfinity;
            int lastI = -1;
            for (int t = 0; t < take; t++)
            {
                int best = -1;
                float bestD = 0f;
                for (int i = 0; i < n; i++)
                {
                    if (!eligible[i]) continue;
                    float d = (candidates[i] - centre).sqrMagnitude;
                    if (d > r2) continue;
                    if (d < lastD || (d == lastD && i <= lastI)) continue;
                    if (best < 0 || d < bestD) { best = i; bestD = d; }
                }
                if (best < 0) break;
                result.Add(best);
                lastD = bestD;
                lastI = best;
            }

            if (take >= inRing) return CastShort.None;
            if (manaLimit == limit) return CastShort.Mana;
            if (capLimit == limit) return CastShort.Cap;
            return CastShort.MaxTargets;
        }
    }
}
