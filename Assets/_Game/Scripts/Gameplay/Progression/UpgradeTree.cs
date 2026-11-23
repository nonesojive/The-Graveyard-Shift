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

            if (def.links != null && def.links.Length > 0)
            {
                // The web (tree revamp, 2026-11-23): a node next to something owned shows, locked if a hard requirement
                // is missing; one link past what shows is a "?"; anything further is hidden. "Shows" is read directly
                // (owned, or open through its own links and in this edition), so nothing recurses through the web.
                if (service.AnyLinkOwned(def)) return NodeState.Locked;
                foreach (var l in def.links)
                    if (l != null && Shows(l, service)) return NodeState.Mystery;
                return NodeState.Hidden;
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

        /// <summary>A node the open tree shows (not hidden, not "?"): owned, or open through its links and in this edition.</summary>
        static bool Shows(UpgradeDef def, UpgradeService service) =>
            service.LevelOf(def) > 0 || (service.AnyLinkOwned(def) && service.InEdition(def));

        /// <summary>Asset names of the two yard nodes every district needs (tree revamp, 2026-11-23: districts once the yard is full).</summary>
        public const string YardPlotsNode = "Upgrade_MorePlots_2", YardRecordsNode = "Upgrade_NewGraveTypes";

        /// <summary>How many of the node's family are owned, of how many (the popup's "2 of 7 owned"); (0, 1) without a family.</summary>
        public static (int owned, int total) FamilyCount(UpgradeDef def, UpgradeService service, IEnumerable<UpgradeDef> all)
        {
            if (def == null) return (0, 0);
            if (string.IsNullOrEmpty(def.family)) return (service.LevelOf(def) > 0 ? 1 : 0, 1);
            int owned = 0, total = 0;
            foreach (var d in all)
            {
                if (d == null || d.family != def.family) continue;
                total++;
                if (service.LevelOf(d) > 0) owned++;
            }
            return (owned, total);
        }

        /// <summary>What a locked node is waiting for, e.g. "Needs Digging Tool 3 (Iron Shovel)".</summary>
        public static string Requirement(UpgradeDef def, UpgradeService service)
        {
            // Both yard nodes missing reads as one requirement (every district needs the yard full).
            bool plots = false, records = false;
            foreach (var p in def.prerequisites)
            {
                if (p.upgrade == null || service.LevelOf(p.upgrade) >= System.Math.Max(1, p.minLevel)) continue;
                if (p.upgrade.name == YardPlotsNode) plots = true;
                if (p.upgrade.name == YardRecordsNode) records = true;
            }
            if (plots && records) return "Needs the yard full: More Plots II and Deeper Records I";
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
