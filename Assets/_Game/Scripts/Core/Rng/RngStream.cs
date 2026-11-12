namespace GraveyardShift.Core.Rng
{
    /// <summary>
    /// Deterministic xorshift64* stream. Identical sequence on Mono, IL2CPP and WebGL.
    /// Never use UnityEngine.Random for gameplay — get a named stream from <see cref="RunRng"/>.
    /// </summary>
    public sealed class RngStream
    {
        ulong _state;

        public RngStream(ulong seed)
        {
            _state = SplitMix64(seed);
            if (_state == 0) _state = 0x9E3779B97F4A7C15UL;
        }

        public ulong NextULong()
        {
            _state ^= _state >> 12;
            _state ^= _state << 25;
            _state ^= _state >> 27;
            return _state * 2685821657736338717UL;
        }

        /// <summary>[0, 1)</summary>
        public double NextDouble() => (NextULong() >> 11) * (1.0 / (1UL << 53));

        public float Value01 => (float)NextDouble();

        /// <summary>[minInclusive, maxExclusive)</summary>
        public int Range(int minInclusive, int maxExclusive)
        {
            if (maxExclusive <= minInclusive) return minInclusive;
            return minInclusive + (int)(NextDouble() * (maxExclusive - minInclusive));
        }

        public float Range(float min, float max) => min + (max - min) * (float)NextDouble();

        public bool Chance(double probability) => NextDouble() < probability;

        internal static ulong SplitMix64(ulong x)
        {
            x += 0x9E3779B97F4A7C15UL;
            x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
            x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
            return x ^ (x >> 31);
        }
    }
}
