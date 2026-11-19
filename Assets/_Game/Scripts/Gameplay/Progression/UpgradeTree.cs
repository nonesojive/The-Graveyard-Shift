using System.Collections.Generic;
using GraveyardShift.Data;

namespace GraveyardShift.Gameplay.Progression
{
    /// <summary>How a node on the upgrade tree is shown.</summary>
    public enum NodeState
    {
        Hidden = 0,       // nothing next to it is known yet
        Mystery = 1,      // a "?" just past what you can see: one of its prerequisites is visible but not owned
        Locked = 2,       // its prerequisites are owned, but not to the level it needs (e.g. needs the Iron Shovel)
        TooExpensive = 3, // buyable, not affordable yet
        Affordable = 4,   // buy it now
        Maxed = 5,        // every level owned
        FullGame = 6,     // its prerequisites are owned but it is past the browser demo's cap
    }

    /// <summary>
    /// The upgrade tree's rules, kept out of the UI so they can be tested: which nodes are visible and in what
    /// state. The Necromancer's seal is the root; an upgrade with no prerequisites hangs off the seal and is
    /// always visible. Links are the prerequisites, so a web is just more of them.
    /// </summary>
    public static class UpgradeTree
    {
        public static NodeState StateOf(UpgradeDef def, UpgradeService service) =>
            StateOf(def, service, new HashSet<UpgradeDef>());

        static NodeState StateOf(UpgradeDef def, UpgradeService service, HashSet<UpgradeDef> visiting)
        {
            if (def == null) return NodeState.Hidden;
            switch (service.Check(def))
            {
                case PurchaseCheck.MaxLevel: return NodeState.Maxed;
                case PurchaseCheck.Ok: return NodeState.Affordable;
                case PurchaseCheck.TooExpensive: return NodeState.TooExpensive;
                case PurchaseCheck.NotInEdition: return NodeState.FullGame;
            }

            // Locked by prerequisites. Owned to some level but not enough: show it with what it needs.
            bool allOwned = true, anyKnown = false;
            if (!visiting.Add(def)) return NodeState.Hidden; // a cycle in the data; don't recurse forever
            foreach (var p in def.prerequisites)
            {
                if (p.upgrade == null) continue;
                if (service.LevelOf(p.upgrade) <= 0) allOwned = false;
                var parent = StateOf(p.upgrade, service, visiting);
                if (parent >= NodeState.Locked && parent != NodeState.FullGame) anyKnown = true;
            }
            visiting.Remove(def);
            if (allOwned) return NodeState.Locked;
            return anyKnown ? NodeState.Mystery : NodeState.Hidden;
        }

        /// <summary>What a locked node is waiting for, e.g. "Needs Digging Tool 3 (Iron Shovel)".</summary>
        public static string Requirement(UpgradeDef def, UpgradeService service)
        {
            foreach (var p in def.prerequisites)
            {
                if (p.upgrade == null) continue;
                int need = System.Math.Max(1, p.minLevel);
                if (service.LevelOf(p.upgrade) >= need) continue;
                bool named = p.upgrade.levelNames != null && p.upgrade.levelNames.Length >= need;
                return named ? $"Needs {p.upgrade.NameForLevel(need)}" : need > 1 ? $"Needs {p.upgrade.displayName} {need}" : $"Needs {p.upgrade.displayName}";
            }
            return "";
        }
    }
}
