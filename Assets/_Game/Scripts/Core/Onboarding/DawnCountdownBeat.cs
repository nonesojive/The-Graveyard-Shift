using System;
using System.Collections.Generic;

namespace GraveyardShift.Core.Onboarding
{
    /// <summary>
    /// Night 0's Dawn countdown as plain logic (owner playtest 2026-11-22: "Now watch this" and a small timer running out
    /// was very missable). While the 5 s timer runs: the whole second left, 5-4-3-2-1, each one popping in big and
    /// settling (<see cref="PopScale"/> down to 1 over <see cref="PopSeconds"/>) and dimming a little toward the next.
    /// From the timer's end: "DAWN" while the graves sink, held <see cref="DawnHold"/> s, then fading over
    /// <see cref="DawnFade"/> s. <see cref="Texts"/> holds every string it shows, so nothing is built per frame.
    /// </summary>
    public static class DawnCountdownBeat
    {
        public const float PopScale = 1.45f, PopSeconds = 0.35f, DimTo = 0.7f;
        public const float DawnPop = 1.4f, DawnHold = 2.2f, DawnFade = 0.6f;
        public const int Dawn = 5;
        /// <summary>"GO": the end of the orientation countdown at the stair top (every night but Night 0).</summary>
        public const int Go = 6;
        const int Digits = 5;
        public const float GoHold = 0.45f, GoFade = 0.35f;

        /// <summary>Index 0-4: the digits 1-5; <see cref="Dawn"/>: "DAWN"; <see cref="Go"/>: "GO". ASCII (Creepster's static atlas).</summary>
        public static IReadOnlyList<string> Texts { get; } = Array.AsReadOnly(new[] { "1", "2", "3", "4", "5", "DAWN", "GO" });

        /// <summary>
        /// The orientation countdown at the top of the stairs (owner's playtest, 2026-11-27: "a short timer when you come
        /// up the stairs before the night starts so you can orient yourself"): while the hold runs
        /// (<paramref name="orientRemaining"/> &gt; 0, at most 5 s) the digits pop exactly like Dawn's (3-2-1 for the 3 s
        /// hold); then "GO" pops as the timer starts, held <see cref="GoHold"/> s and faded over <see cref="GoFade"/> s
        /// (<paramref name="sinceGo"/>: seconds of the timer since). False once GO has faded.
        /// </summary>
        public static bool Orientation(float orientRemaining, float sinceGo, out int text, out float scale, out float alpha)
        {
            if (orientRemaining > 0f) return Frame(false, orientRemaining, 0f, out text, out scale, out alpha);
            text = Go;
            scale = 1f;
            alpha = 0f;
            if (sinceGo < 0f || sinceGo >= GoHold + GoFade) return false;
            scale = 1f + (DawnPop - 1f) * Settle(sinceGo / PopSeconds);
            alpha = sinceGo < GoHold ? 1f : 1f - (sinceGo - GoHold) / GoFade;
            return true;
        }

        /// <summary>
        /// One frame. <paramref name="overtime"/> false: <paramref name="remaining"/> is the timer's; true:
        /// <paramref name="sinceDawn"/> is the seconds since it ran out. Returns false once DAWN has faded (or for a
        /// timer longer than 5 s, which this never shows).
        /// </summary>
        public static bool Frame(bool overtime, float remaining, float sinceDawn, out int text, out float scale, out float alpha)
        {
            text = Dawn;
            scale = 1f;
            alpha = 0f;
            if (!overtime)
            {
                if (remaining <= 0f || remaining > Digits) return false;
                int n = (int)Math.Ceiling(remaining); // 5..1
                float u = n - remaining;              // 0 as the number appears, 1 as it ends
                text = n - 1;
                scale = 1f + (PopScale - 1f) * Settle(u / PopSeconds);
                alpha = 1f - (1f - DimTo) * u;
                return true;
            }
            if (sinceDawn < 0f || sinceDawn >= DawnHold + DawnFade) return false;
            scale = 1f + (DawnPop - 1f) * Settle(sinceDawn / PopSeconds);
            alpha = sinceDawn < DawnHold ? 1f : 1f - (sinceDawn - DawnHold) / DawnFade;
            return true;
        }

        /// <summary>1 at the start of the pop, easing out to 0 at its end.</summary>
        static float Settle(float u)
        {
            if (u >= 1f) return 0f;
            if (u <= 0f) return 1f;
            float k = 1f - u;
            return k * k * k;
        }
    }
}
