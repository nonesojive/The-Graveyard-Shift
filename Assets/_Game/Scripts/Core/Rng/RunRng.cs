namespace GraveyardShift.Core.Rng
{
    /// <summary>
    /// One seed → independent named streams. Adding rolls to one system never
    /// changes another system's sequence. Use <see cref="ForNight"/> so each night
    /// is reproducible on its own.
    /// </summary>
    public sealed class RunRng
    {
        public ulong Seed { get; }

        public RngStream Map { get; }
        public RngStream Loot { get; }
        public RngStream Minions { get; }
        public RngStream Events { get; }

        public RunRng(ulong seed)
        {
            Seed = seed;
            Map = Stream("map");
            Loot = Stream("loot");
            Minions = Stream("minions");
            Events = Stream("events");
        }

        public RngStream Stream(string name) => new RngStream(Seed ^ Fnv1a64(name));

        public RunRng ForNight(int nightIndex) =>
            new RunRng(RngStream.SplitMix64(Seed + (ulong)nightIndex * 0x9E3779B97F4A7C15UL));

        /// <summary>Stable across runtimes, unlike string.GetHashCode.</summary>
        public static ulong Fnv1a64(string s)
        {
            ulong hash = 14695981039346656037UL;
            for (int i = 0; i < s.Length; i++)
            {
                hash ^= s[i];
                hash *= 1099511628211UL;
            }
            return hash;
        }
    }
}
