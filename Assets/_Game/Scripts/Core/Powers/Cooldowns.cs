using System;

namespace GraveyardShift.Core.Powers
{
    /// <summary>
    /// Per-spell cooldown clocks. Plain C#: the caller passes the current time, so it works with any clock. A spell that
    /// was never started is ready. Uses a fixed array indexed by the Spell value, so no call allocates.
    /// </summary>
    public sealed class Cooldowns
    {
        readonly float[] _readyAt = new float[Enum.GetValues(typeof(Spell)).Length];

        public Cooldowns() { Reset(); }

        public bool Ready(Spell spell, float now) => now >= _readyAt[(int)spell];

        /// <summary>Starts the spell's cooldown: it is ready again <paramref name="seconds"/> after <paramref name="now"/>.</summary>
        public void Start(Spell spell, float now, float seconds) => _readyAt[(int)spell] = now + Math.Max(0f, seconds);

        /// <summary>Seconds left, never below 0.</summary>
        public float Remaining(Spell spell, float now) => Math.Max(0f, _readyAt[(int)spell] - now);

        /// <summary>Makes every spell ready.</summary>
        public void Reset()
        {
            for (int i = 0; i < _readyAt.Length; i++) _readyAt[i] = float.NegativeInfinity;
        }
    }
}
