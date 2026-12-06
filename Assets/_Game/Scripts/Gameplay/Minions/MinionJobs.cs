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
        Sawyer = 6,    // skeleton: works the sawmill only (crafting stations, piece 3)
        Smith = 7,     // skeleton: works the nail press only (crafting stations, piece 3)
    }

    /// <summary>
    /// Who does what (owner, 2026-11-18). The Intern works on anything and carries; the specialists only do
    /// their own job and leave what they free on the ground; zombies only carry. The crafters (Skeleton Carpenter, Sawyer
    /// and Smith) each work one station (<see cref="StationFor"/>: the bench, the sawmill, the nail press;
    /// <see cref="WorkKind.Craft"/>) and carry nothing. The intern works any station, but only when nothing else is free
    /// for it (piece 3).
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
            MinionRole.Intern => true,
            MinionRole.Digger => kind == WorkKind.Grave,
            MinionRole.Logger => kind == WorkKind.Wood,
            MinionRole.Miner => kind == WorkKind.Metal,
            MinionRole.Carpenter or MinionRole.Sawyer or MinionRole.Smith => kind == WorkKind.Craft,
            _ => false,
        };

        /// <summary><see cref="StationFor"/>'s answer for a role that works any worked station (the intern).</summary>
        public const string AnyStation = "*";

        /// <summary>
        /// The worked station a role crafts at, by its <c>StationDef</c> id: the carpenter the bench, the sawyer the sawmill,
        /// the smith the nail press; the intern <see cref="AnyStation"/> (last, see <see cref="CraftsLast"/>); null for
        /// everyone else.
        /// </summary>
        public static string StationFor(MinionRole role) => role switch
        {
            MinionRole.Carpenter => Core.Stations.StationRecipes.Bench.id,
            MinionRole.Sawyer => Core.Stations.StationRecipes.Sawmill.id,
            MinionRole.Smith => Core.Stations.StationRecipes.NailPress.id,
            MinionRole.Intern => AnyStation,
            _ => null,
        };

        /// <summary>Whether <paramref name="role"/> works the station with this def id (see <see cref="StationFor"/>).</summary>
        public static bool WorksStation(MinionRole role, string stationId)
        {
            var own = StationFor(role);
            return own != null && stationId != null && (own == AnyStation || own == stationId);
        }

        /// <summary>A crafter that has no work but a station (carpenter, sawyer, smith): it never looks for graves or breakables.</summary>
        public static bool IsCrafter(MinionRole role) => role is MinionRole.Carpenter or MinionRole.Sawyer or MinionRole.Smith;

        /// <summary>
        /// Takes a station only when no grave, tree or ore is free for it (like <see cref="MarkersLast"/>): so a raised
        /// intern is not pulled off the work it was raised for.
        /// </summary>
        public static bool CraftsLast(MinionRole role) => role == MinionRole.Intern;

        /// <summary>Whether it looks for graves and breakables to work (the crafters only go to their station).</summary>
        public static bool WorksAnything(MinionRole role) => role is not (MinionRole.Hauler or MinionRole.Carpenter or MinionRole.Sawyer or MinionRole.Smith);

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
        /// crafters work while their station is workable; everyone else clocks out when the grace ends.
        /// </summary>
        public static bool WorksThroughOvertime(MinionRole role) => role is MinionRole.Hauler or MinionRole.Carpenter or MinionRole.Sawyer or MinionRole.Smith;

        public static StatId CountStat(MinionRole role) => role switch
        {
            MinionRole.Intern => StatId.MinionInterns,
            MinionRole.Digger => StatId.MinionDiggers,
            MinionRole.Hauler => StatId.MinionHaulers,
            MinionRole.Logger => StatId.MinionLoggers,
            MinionRole.Carpenter => StatId.MinionCarpenters,
            // Raised only (Raise Dead is the only spawn): the type's own flag stands in, a count nobody reads.
            MinionRole.Sawyer => StatId.RaiseSawyers,
            MinionRole.Smith => StatId.RaiseSmiths,
            _ => StatId.MinionMiners,
        };

        public static StatId MoveStat(MinionRole role) => role switch
        {
            MinionRole.Intern => StatId.InternMoveSpeed,
            MinionRole.Digger => StatId.MinionMoveSpeed,
            MinionRole.Hauler => StatId.ZombieMoveSpeed,
            MinionRole.Logger => StatId.LoggerMoveSpeed,
            MinionRole.Carpenter => StatId.CarpenterMoveSpeed,
            MinionRole.Sawyer => StatId.SawyerMoveSpeed,
            MinionRole.Smith => StatId.SmithMoveSpeed,
            _ => StatId.MinerMoveSpeed,
        };

        /// <summary>Swing speed. Zombies don't work, so theirs is never read.</summary>
        public static StatId WorkStat(MinionRole role) => role switch
        {
            MinionRole.Intern => StatId.InternWorkSpeed,
            MinionRole.Digger => StatId.MinionDigSpeed,
            MinionRole.Logger => StatId.LoggerChopSpeed,
            MinionRole.Carpenter => StatId.CarpenterWorkSpeed,
            MinionRole.Sawyer => StatId.SawyerWorkSpeed,
            MinionRole.Smith => StatId.SmithWorkSpeed,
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
            MinionRole.Sawyer => "Skeleton Sawyer",
            MinionRole.Smith => "Skeleton Smith",
            _ => "Skeleton Miner",
        };
    }
}
