using System.Collections.Generic;
using GraveyardShift.Core.Rng;

namespace GraveyardShift.Core.Orders
{
    /// <summary>What one rank of shift order may ask for: a bonus, a line count and the materials it draws from.</summary>
    public sealed class OrderPool
    {
        public int Rank;
        public double Bonus;
        /// <summary>Each material with its smallest and largest amount, both inclusive.</summary>
        public (MaterialKind m, int min, int max)[] Entries;
        public int LinesMin, LinesMax;
    }

    /// <summary>Rolls the day's shift order from a rank's pool. Plain C#, all randomness from the stream handed in.</summary>
    public static class OrderRoller
    {
        /// <summary>The first cut of the pools, one per rank (tuning later).</summary>
        public static readonly OrderPool[] Default =
        {
            new OrderPool { Rank = 0, Bonus = 40, LinesMin = 1, LinesMax = 2, Entries = new[] {
                (MaterialKind.Wood, 12, 20), (MaterialKind.Metal, 4, 8) } },
            new OrderPool { Rank = 1, Bonus = 120, LinesMin = 1, LinesMax = 2, Entries = new[] {
                (MaterialKind.Wood, 25, 40), (MaterialKind.Metal, 10, 16) } },
            new OrderPool { Rank = 2, Bonus = 300, LinesMin = 2, LinesMax = 2, Entries = new[] {
                (MaterialKind.Wood, 30, 50), (MaterialKind.Metal, 14, 22),
                (MaterialKind.Ingot, 4, 8), (MaterialKind.Planks, 6, 10) } },
            new OrderPool { Rank = 3, Bonus = 700, LinesMin = 2, LinesMax = 2, Entries = new[] {
                (MaterialKind.Ingot, 8, 14), (MaterialKind.Planks, 12, 20),
                (MaterialKind.Charcoal, 10, 16), (MaterialKind.Nails, 6, 10) } },
            new OrderPool { Rank = 4, Bonus = 1500, LinesMin = 2, LinesMax = 2, Entries = new[] {
                (MaterialKind.Nails, 12, 20), (MaterialKind.Ingot, 12, 20), (MaterialKind.Coffin, 4, 8) } },
            new OrderPool { Rank = 5, Bonus = 3000, LinesMin = 2, LinesMax = 3, Entries = new[] {
                (MaterialKind.Coffin, 10, 20), (MaterialKind.Nails, 20, 30), (MaterialKind.Ingot, 20, 30) } },
        };

        /// <summary>
        /// Rolls an order for <paramref name="rank"/> (clamped to the pools) using only materials in
        /// <paramref name="buildable"/>. If the rank's pool has nothing buildable, the highest lower rank's pool that
        /// has something is used instead; the order keeps the asked rank's bonus. If no pool has anything the order
        /// has no lines. Draws: the line count, then one pick per line, then one amount per line.
        /// </summary>
        public static ShiftOrder Roll(int rank, RngStream rng, IReadOnlyCollection<MaterialKind> buildable, OrderPool[] pools = null)
        {
            pools = pools ?? Default;
            int top = pools.Length - 1;
            int index = rank < 0 ? 0 : (rank > top ? top : rank);
            var asked = pools[index];

            var usable = new List<(MaterialKind m, int min, int max)>();
            for (int p = index; p >= 0 && usable.Count == 0; p--)
            {
                var entries = pools[p].Entries;
                if (entries == null) continue;
                for (int i = 0; i < entries.Length; i++)
                    if (Allowed(entries[i].m, buildable) && !Has(usable, entries[i].m)) usable.Add(entries[i]);
                if (usable.Count > 0)
                {
                    return Build(rank, asked.Bonus, pools[p], usable, rng);
                }
            }
            return new ShiftOrder(rank, asked.Bonus, new OrderLine[0]);
        }

        static ShiftOrder Build(int rank, double bonus, OrderPool pool, List<(MaterialKind m, int min, int max)> usable, RngStream rng)
        {
            int lines = rng.Range(pool.LinesMin, pool.LinesMax + 1);
            if (lines > usable.Count) lines = usable.Count;
            if (lines < 1) lines = 1;
            var result = new OrderLine[lines];
            for (int n = 0; n < lines; n++)
            {
                // Partial shuffle: pick one of the entries not yet taken.
                int pick = n + rng.Range(0, usable.Count - n);
                var chosen = usable[pick];
                usable[pick] = usable[n];
                usable[n] = chosen;
            }
            for (int n = 0; n < lines; n++)
            {
                var e = usable[n];
                result[n] = new OrderLine(e.m, rng.Range(e.min, e.max + 1));
            }
            return new ShiftOrder(rank, bonus, result);
        }

        static bool Allowed(MaterialKind m, IReadOnlyCollection<MaterialKind> buildable)
        {
            if (buildable == null) return true;
            foreach (var b in buildable) if (b == m) return true;
            return false;
        }

        static bool Has(List<(MaterialKind m, int min, int max)> list, MaterialKind m)
        {
            for (int i = 0; i < list.Count; i++) if (list[i].m == m) return true;
            return false;
        }
    }
}
