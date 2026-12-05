using System;

namespace GraveyardShift.Core.Orders
{
    /// <summary>The promotion ladder: meet orders to earn marks, spend a full set of marks to climb one rank. Plain C#.</summary>
    public sealed class Promotions
    {
        public const int TopRank = 5;

        /// <summary>Marks needed to be promoted to <paramref name="nextRank"/> (the same for every rank for now).</summary>
        public static int MarksNeeded(int nextRank) => 3;

        public int Rank { get; private set; }
        public int Marks { get; private set; }

        public bool CanPromoteTo(int rank) => rank == Rank + 1 && rank <= TopRank && Marks >= MarksNeeded(rank);

        public void AddMark() => Marks++;

        public void Promote()
        {
            if (!CanPromoteTo(Rank + 1)) throw new InvalidOperationException("Not enough marks to promote, or already at the top rank.");
            Rank++;
            Marks = 0;
        }

        /// <summary>Puts a saved rank and mark count back.</summary>
        public void Restore(int rank, int marks)
        {
            Rank = rank < 0 ? 0 : (rank > TopRank ? TopRank : rank);
            Marks = marks < 0 ? 0 : marks;
        }
    }
}
