using System.Collections.Generic;
using GraveyardShift.Core.Stats;
using GraveyardShift.Gameplay.Minions;

namespace GraveyardShift.Core.Powers
{
    /// <summary>
    /// The minion types Raise Dead can raise (piece 2, Task 6), in the order Q cycles them: Zombie Hauler (the Raise Dead
    /// node), then Skeleton Digger, Logger, Miner, Carpenter, Sawyer, Smith and Intern (each its own <c>Raise&lt;Type&gt;</c> flag).
    /// Plain C#, reads the stat sheet and holds no state. Allocation-free.
    /// </summary>
    public static class MinionTypes
    {
        /// <summary>The cycle order. The Hauler comes first: it is the type every run starts on.</summary>
        public static readonly MinionRole[] Order =
        {
            MinionRole.Hauler, MinionRole.Digger, MinionRole.Logger, MinionRole.Miner, MinionRole.Carpenter,
            MinionRole.Sawyer, MinionRole.Smith, MinionRole.Intern,
        };

        /// <summary>The flag stat that unlocks raising <paramref name="role"/>.</summary>
        public static StatId FlagOf(MinionRole role) => role switch
        {
            MinionRole.Hauler => StatId.RaiseDead,
            MinionRole.Digger => StatId.RaiseDiggers,
            MinionRole.Logger => StatId.RaiseLoggers,
            MinionRole.Miner => StatId.RaiseMiners,
            MinionRole.Carpenter => StatId.RaiseCarpenters,
            MinionRole.Sawyer => StatId.RaiseSawyers,
            MinionRole.Smith => StatId.RaiseSmiths,
            _ => StatId.RaiseInterns,
        };

        /// <summary>The Loc key of the type's name, as the HUD shows it beside the mana bar.</summary>
        public static string NameKey(MinionRole role) => role switch
        {
            MinionRole.Hauler => "minion.type.hauler",
            MinionRole.Digger => "minion.type.digger",
            MinionRole.Logger => "minion.type.logger",
            MinionRole.Miner => "minion.type.miner",
            MinionRole.Carpenter => "minion.type.carpenter",
            MinionRole.Sawyer => "minion.type.sawyer",
            MinionRole.Smith => "minion.type.smith",
            _ => "minion.type.intern",
        };

        /// <summary>Whether the player may raise <paramref name="role"/>.</summary>
        public static bool Owns(StatSheet stats, MinionRole role) => stats != null && stats.Get(FlagOf(role)) >= 0.5f;

        /// <summary>Fills <paramref name="result"/> (cleared first) with the owned types, in cycle order.</summary>
        public static void Owned(StatSheet stats, List<MinionRole> result)
        {
            result.Clear();
            for (int i = 0; i < Order.Length; i++)
                if (Owns(stats, Order[i])) result.Add(Order[i]);
        }

        /// <summary>
        /// The type to raise: <paramref name="selected"/> while it is owned, else the Hauler (an older save, or a run
        /// that has not bought that type).
        /// </summary>
        public static MinionRole Valid(StatSheet stats, MinionRole selected) => Owns(stats, selected) ? selected : MinionRole.Hauler;

        /// <summary>
        /// The next owned type after <paramref name="current"/> in cycle order, wrapping round. With nothing else owned it
        /// stays where it is (the Hauler when <paramref name="current"/> is not owned either).
        /// </summary>
        public static MinionRole Next(StatSheet stats, MinionRole current)
        {
            int at = IndexOf(current);
            for (int step = 1; step <= Order.Length; step++)
            {
                var r = Order[(at + step) % Order.Length];
                if (Owns(stats, r)) return r;
            }
            return MinionRole.Hauler;
        }

        static int IndexOf(MinionRole role)
        {
            for (int i = 0; i < Order.Length; i++) if (Order[i] == role) return i;
            return 0;
        }
    }
}
