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
        Carpenter = 5, // skeleton: works the Coffin Bench only (Coffin Contract, 2026-11-26)
    }

    /// <summary>
    /// Who does what (owner, 2026-11-18). The Intern works on anything and carries; the specialists only do
    /// their own job and leave what they free on the ground; zombies only carry. Skeleton Carpenters (Coffin Contract,
    /// 2026-11-26) only work the Coffin Bench (<see cref="WorkKind.Craft"/>; the intern doesn't craft) and carry nothing.
    /// Plain C#, tested.
    /// </summary>
    public static class MinionJobs
    {
        /// <summary>Spawn order (append only: the spawner draws from the Minions stream in this order).</summary>
        public static readonly MinionRole[] All =
            { MinionRole.Intern, MinionRole.Digger, MinionRole.Hauler, MinionRole.Logger, MinionRole.Miner, MinionRole.Carpenter };

        /// <summary>Whether <paramref name="role"/> works things of <paramref name="kind"/>.</summary>
        public static bool Works(MinionRole role, WorkKind kind) => role switch
        {
            MinionRole.Intern => kind != WorkKind.Craft,
            MinionRole.Digger => kind == WorkKind.Grave,
            MinionRole.Logger => kind == WorkKind.Wood,
            MinionRole.Miner => kind == WorkKind.Metal,
            MinionRole.Carpenter => kind == WorkKind.Craft,
            _ => false,
        };

        /// <summary>Whether it looks for graves and breakables to work (carpenters only go to the bench).</summary>
        public static bool WorksAnything(MinionRole role) => role is not (MinionRole.Hauler or MinionRole.Carpenter);

        /// <summary>
        /// Leaves grave markers (headstones, 2026-11-27) until nothing else it works is free: Skeleton Miners keep to the
        /// ore in the mines, then break the yard's and districts' headstones (1 Power each); interns dig the graves,
        /// fell the trees and mine the ore first (review fix, 2026-11-27: a headstone stands at its grave's portal end,
        /// so an intern back from the portal reached it first and broke nearly every one, 8 s for 1 Power, before
        /// digging). Loggers take the nearest of everything, as before.
        /// </summary>
        public static bool MarkersLast(MinionRole role) => role is MinionRole.Miner or MinionRole.Intern;

        /// <summary>Only interns and zombies pick loot up.</summary>
        public static bool Carries(MinionRole role) => role is MinionRole.Intern or MinionRole.Hauler;

        /// <summary>
        /// Ignores the overtime grace (MinionOvertime): zombie haulers haul until clock-off (owner, 2026-11-26) and
        /// carpenters craft while the bench is workable; everyone else clocks out when the grace ends.
        /// </summary>
        public static bool WorksThroughOvertime(MinionRole role) => role is MinionRole.Hauler or MinionRole.Carpenter;

        public static StatId CountStat(MinionRole role) => role switch
        {
            MinionRole.Intern => StatId.MinionInterns,
            MinionRole.Digger => StatId.MinionDiggers,
            MinionRole.Hauler => StatId.MinionHaulers,
            MinionRole.Logger => StatId.MinionLoggers,
            MinionRole.Carpenter => StatId.MinionCarpenters,
            _ => StatId.MinionMiners,
        };

        public static StatId MoveStat(MinionRole role) => role switch
        {
            MinionRole.Intern => StatId.InternMoveSpeed,
            MinionRole.Digger => StatId.MinionMoveSpeed,
            MinionRole.Hauler => StatId.ZombieMoveSpeed,
            MinionRole.Logger => StatId.LoggerMoveSpeed,
            MinionRole.Carpenter => StatId.CarpenterMoveSpeed,
            _ => StatId.MinerMoveSpeed,
        };

        /// <summary>Swing speed. Zombies don't work, so theirs is never read.</summary>
        public static StatId WorkStat(MinionRole role) => role switch
        {
            MinionRole.Intern => StatId.InternWorkSpeed,
            MinionRole.Digger => StatId.MinionDigSpeed,
            MinionRole.Logger => StatId.LoggerChopSpeed,
            MinionRole.Carpenter => StatId.CarpenterWorkSpeed,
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
            MinionRole.Carpenter => "Skeleton Carpenter",
            _ => "Skeleton Miner",
        };
    }
}
