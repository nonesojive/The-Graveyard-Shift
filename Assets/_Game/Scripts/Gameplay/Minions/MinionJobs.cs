using GraveyardShift.Core.Stats;

namespace GraveyardShift.Gameplay.Minions
{
    /// <summary>Append only (prefabs and scenes store the number).</summary>
    public enum MinionRole
    {
        Digger = 0,  // skeleton: digs graves
        Hauler = 1,  // zombie: carries loot to the portal (was a skeleton hauler before 2026-11-18)
        Intern = 2,  // skeleton: does every job, a bit slower
        Logger = 3,  // skeleton: chops trees and crosses
        Miner = 4,   // skeleton: mines ore
    }

    /// <summary>
    /// Who does what (owner, 2026-11-18). The Intern works on anything and carries; the specialists only do
    /// their own job and leave what they free on the ground; zombies only carry. Plain C#, tested.
    /// </summary>
    public static class MinionJobs
    {
        public static readonly MinionRole[] All =
            { MinionRole.Intern, MinionRole.Digger, MinionRole.Hauler, MinionRole.Logger, MinionRole.Miner };

        /// <summary>Whether <paramref name="role"/> works things of <paramref name="kind"/>.</summary>
        public static bool Works(MinionRole role, WorkKind kind) => role switch
        {
            MinionRole.Intern => true,
            MinionRole.Digger => kind == WorkKind.Grave,
            MinionRole.Logger => kind == WorkKind.Wood,
            MinionRole.Miner => kind == WorkKind.Metal,
            _ => false,
        };

        public static bool WorksAnything(MinionRole role) => role != MinionRole.Hauler;

        /// <summary>Only interns and zombies pick loot up.</summary>
        public static bool Carries(MinionRole role) => role is MinionRole.Intern or MinionRole.Hauler;

        public static StatId CountStat(MinionRole role) => role switch
        {
            MinionRole.Intern => StatId.MinionInterns,
            MinionRole.Digger => StatId.MinionDiggers,
            MinionRole.Hauler => StatId.MinionHaulers,
            MinionRole.Logger => StatId.MinionLoggers,
            _ => StatId.MinionMiners,
        };

        public static StatId MoveStat(MinionRole role) => role switch
        {
            MinionRole.Intern => StatId.InternMoveSpeed,
            MinionRole.Digger => StatId.MinionMoveSpeed,
            MinionRole.Hauler => StatId.ZombieMoveSpeed,
            MinionRole.Logger => StatId.LoggerMoveSpeed,
            _ => StatId.MinerMoveSpeed,
        };

        /// <summary>Swing speed. Zombies don't work, so theirs is never read.</summary>
        public static StatId WorkStat(MinionRole role) => role switch
        {
            MinionRole.Intern => StatId.InternWorkSpeed,
            MinionRole.Digger => StatId.MinionDigSpeed,
            MinionRole.Logger => StatId.LoggerChopSpeed,
            _ => StatId.MinerSwingSpeed,
        };

        /// <summary>Carry slots: zombies' and interns' own stats; specialists carry nothing.</summary>
        public static int Capacity(MinionRole role, StatSheet stats) => role switch
        {
            MinionRole.Hauler => stats.GetInt(StatId.MinionCarryCapacity),
            MinionRole.Intern => stats.GetInt(StatId.InternCarryCapacity),
            _ => 0,
        };

        public static string Title(MinionRole role) => role switch
        {
            MinionRole.Intern => "Skeleton Intern",
            MinionRole.Digger => "Skeleton Digger",
            MinionRole.Hauler => "Zombie Hauler",
            MinionRole.Logger => "Skeleton Logger",
            _ => "Skeleton Miner",
        };
    }
}
