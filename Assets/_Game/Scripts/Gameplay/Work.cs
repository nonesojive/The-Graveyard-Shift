using UnityEngine;

namespace GraveyardShift.Gameplay
{
    /// <summary>What a thing in the world is made of, which decides the tool that works on it.</summary>
    public enum WorkKind
    {
        Grave = 0,  // dig
        Wood = 1,   // trees, wooden crosses
        Metal = 2,  // ore, iron (pickaxe, later)
        Craft = 3,  // the coffin bench: any tool, at hand speed
    }

    /// <summary>What the player has in hand. Append only.</summary>
    public enum Equip
    {
        Hands = 0,   // works on everything, slowly
        Digger = 1,  // garden spade / wooden shovel / iron shovel: graves only
        Axe = 2,     // wood only (hatchet / woodsman's axe / iron axe, from AxeTier)
        Pick = 3,    // metal only (old pick / iron pick / steel pick, from PickTier)
    }

    /// <summary>Anything the player can hold the work button on: graves and breakables.</summary>
    public interface IWorkTarget
    {
        WorkKind Kind { get; }
        string Label { get; }
        float Progress { get; }
        bool IsWorkable { get; }
        Transform transform { get; }
        /// <returns>True on the call that finishes it.</returns>
        bool ApplyWork(float seconds, float speed);
    }

    /// <summary>
    /// Every workable thing that isn't a grave (trees, crosses, ore veins), so minions can find work without
    /// physics. Breakables add themselves while enabled.
    /// </summary>
    public static class WorkRegistry
    {
        public static readonly System.Collections.Generic.List<Breakable> Breakables = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        internal static void ResetStatics() => Breakables.Clear();
    }

    /// <summary>The owner's rule (2026-11-11): each tool works on one kind of thing; bare hands work on everything.</summary>
    public static class ToolRules
    {
        public static bool CanWork(Equip tool, WorkKind kind) => kind == WorkKind.Craft || tool switch
        {
            Equip.Hands => true,
            Equip.Digger => kind == WorkKind.Grave,
            Equip.Axe => kind == WorkKind.Wood,
            Equip.Pick => kind == WorkKind.Metal,
            _ => false,
        };

        /// <summary>The proper tool for a kind of target, for HUD hints.</summary>
        public static Equip ToolFor(WorkKind kind) => kind switch
        {
            WorkKind.Grave => Equip.Digger,
            WorkKind.Wood => Equip.Axe,
            WorkKind.Metal => Equip.Pick,
            WorkKind.Craft => Equip.Hands, // speed: HandSpeed
            _ => Equip.Hands,
        };
    }
}
