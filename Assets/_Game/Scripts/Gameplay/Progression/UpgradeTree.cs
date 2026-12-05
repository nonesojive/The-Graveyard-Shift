using System.Collections.Generic;
using GraveyardShift.Core.Localization;
using GraveyardShift.Core.Orders;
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
                // PurchaseCheck.NeedsRank falls through to the link logic below, as Locked does.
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

        // Built key, so the Loc key scan skips it; rank.0.name .. rank.5.name are in en.csv.
        public static string RankName(int rank)
        {
            string key = "rank." + rank + ".name"; // loc-ok
            return Loc.Get(key);
        }

        /// <summary>
        /// What a locked node is waiting for, e.g. "Needs Digging Tool 3 (Iron Shovel)". The same order as
        /// <see cref="UpgradeService.Check"/>: a missing prerequisite first, then the links, then the promotion rank.
        /// </summary>
        public static string Requirement(UpgradeDef def, UpgradeService service)
        {
            foreach (var p in def.prerequisites)
            {
                if (p.upgrade == null) continue;
                int need = System.Math.Max(1, p.minLevel);
                if (service.LevelOf(p.upgrade) >= need) continue;
                bool named = p.upgrade.levelNames != null && p.upgrade.levelNames.Length >= need;
                return named ? $"Needs {Shown(p.upgrade.NameForLevel(need))}" : need > 1 ? $"Needs {Shown(p.upgrade.displayName)} {need}" : $"Needs {Shown(p.upgrade.displayName)}";
            }
            // Check says Locked before it asks for a rank: no linked node owned yet means no line about the rank.
            if (!service.AnyLinkOwned(def)) return "";
            var promo = service.Promotions;
            if (promo != null)
            {
                if (def.isPromotion)
                {
                    if (def.rank <= promo.Rank) return ""; // a seal for a rank already reached can never be earned: nothing to say
                    if (!promo.CanPromoteTo(def.rank))
                    {
                        if (def.rank > promo.Rank + 1)
                            return Loc.Format("tree.needs_rank", ("rank", RankName(def.rank - 1)));
                        return Loc.Format("tree.needs_marks", ("have", promo.Marks), ("need", Promotions.MarksNeeded(def.rank)));
                    }
                }
                else if (def.rank > promo.Rank)
                    return Loc.Format("tree.needs_rank", ("rank", RankName(def.rank)));
            }
            return "";
        }

        /// <summary>
        /// A node's name or description as shown: the core-loop content (2026-12-04) holds loc keys ("upgrade.deepwell.name"),
        /// read through <see cref="Loc.Get"/>; anything else (Your Apprenticeship, old content) is shown as written.
        /// </summary>
        public static string Shown(string text) =>
            text != null && text.StartsWith("upgrade.", System.StringComparison.Ordinal) ? Loc.Get(text) : text;
    }
}
