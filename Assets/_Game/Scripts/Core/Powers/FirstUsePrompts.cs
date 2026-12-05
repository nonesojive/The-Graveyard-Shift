using System.Collections.Generic;
using GraveyardShift.Core.Stats;

namespace GraveyardShift.Core.Powers
{
    /// <summary>
    /// The first-use prompts that teach the new controls (piece 2, Task 9): a short line near the top of the screen from the
    /// first night after a power is bought until its action has been used once. Plain C#: which prompt is due, which key
    /// each is saved under and which action it teaches. The HUD draws it, the Spellbook marks it used, the save keeps the used keys.
    /// The keys are Loc keys (en.csv), and the same strings are what <c>SaveData.promptsUsed</c> holds.
    /// </summary>
    public static class FirstUsePrompts
    {
        public const string Raise = "prompt.raise";
        public const string CastShovel = "prompt.cast.shovel";
        public const string CastAxe = "prompt.cast.axe";
        public const string CastPick = "prompt.cast.pick";
        public const string NextMinion = "prompt.next_minion";

        /// <summary>Every prompt, oldest power first. This order also breaks a tie between two bought at the same time (the later one wins).</summary>
        public static readonly string[] All = { Raise, CastShovel, CastAxe, CastPick, NextMinion };

        /// <summary>The prompt a cast of <paramref name="spell"/> uses up (null for the Grasp, which is taught elsewhere).</summary>
        public static string ForCast(Spell spell) => spell switch
        {
            Spell.SpectralShovel => CastShovel,
            Spell.SpectralAxe => CastAxe,
            Spell.SpectralPick => CastPick,
            Spell.RaiseDead => Raise,
            _ => null,
        };

        /// <summary>
        /// Whether the player has what the prompt teaches: Raise Dead, the spectral tool, or a second minion type (the
        /// next-minion prompt only makes sense once Q has something to change to).
        /// </summary>
        public static bool IsOwned(StatSheet stats, string key)
        {
            if (stats == null) return false;
            switch (key)
            {
                case Raise: return PowerLevers.Owned(stats, Spell.RaiseDead);
                case CastShovel: return PowerLevers.Owned(stats, Spell.SpectralShovel);
                case CastAxe: return PowerLevers.Owned(stats, Spell.SpectralAxe);
                case CastPick: return PowerLevers.Owned(stats, Spell.SpectralPick);
                case NextMinion:
                    int owned = 0;
                    for (int i = 0; i < MinionTypes.Order.Length; i++)
                        if (MinionTypes.Owns(stats, MinionTypes.Order[i])) owned++;
                    return owned >= 2;
                default: return false;
            }
        }

        /// <summary>
        /// The prompt to show: the newest owned one not yet used, or null. <paramref name="boughtOrder"/> lists the keys in the
        /// order they became owned this session (the HUD records it from purchases); a key missing from it (bought before a
        /// Continue) ranks older than every key in it, and among those the later entry of <see cref="All"/> wins.
        /// Allocation-free.
        /// </summary>
        public static string Pick(StatSheet stats, IReadOnlyList<string> used, IReadOnlyList<string> boughtOrder)
        {
            string best = null;
            int bestRank = -2;
            for (int i = 0; i < All.Length; i++)
            {
                var key = All[i];
                if (!IsOwned(stats, key) || Contains(used, key)) continue;
                int rank = IndexOf(boughtOrder, key); // -1 = not seen bought
                // A later purchase wins; on equal rank the later key in All wins (<= keeps the last).
                if (rank >= bestRank) { best = key; bestRank = rank; }
            }
            return best;
        }

        static bool Contains(IReadOnlyList<string> list, string key) => IndexOf(list, key) >= 0;

        static int IndexOf(IReadOnlyList<string> list, string key)
        {
            if (list == null) return -1;
            for (int i = 0; i < list.Count; i++) if (list[i] == key) return i;
            return -1;
        }
    }
}
