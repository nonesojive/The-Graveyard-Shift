using GraveyardShift.Core.Stats;
using GraveyardShift.Data;

namespace GraveyardShift.Gameplay
{
    /// <summary>
    /// Reads the live session into a <see cref="TipState"/> for the Tip of the Night. Nothing new is tracked: a feature is
    /// "fresh" while no node that changes its stat is owned and one of them is reachable (in the edition, its
    /// prerequisites owned, its promotion rank reached). The tools, the smelter, Overtime Pay and the Ledger are each a node;
    /// "used" is read as "bought", the nearest thing the game already records. The Grasp itself is owned from the start
    /// (owner's playtest, 2026-11-27), so <see cref="TipFeature.Grasp"/> is fresh while no Long Grasp node (the only
    /// nodes left that change <see cref="StatId.PullRange"/>) is owned and one is reachable.
    /// </summary>
    public static class TipStateBuilder
    {
        public static TipState From(GameSession s, int lastTip)
        {
            var state = new TipState { LastTip = lastTip };
            if (s == null || s.Upgrades == null || s.Config == null) return state;
            state.FullGame = s.Upgrades.Cap == null;

            bool grasp = false, smelter = false, dig = false, axe = false, pick = false, pay = false, ledger = false;
            bool graspOwned = false, smelterOwned = false, digOwned = false, axeOwned = false, pickOwned = false, payOwned = false, ledgerOwned = false;
            foreach (var def in s.Config.upgrades)
            {
                if (def == null || !s.Upgrades.InEdition(def)) continue;
                bool owned = s.Upgrades.LevelOf(def) > 0;
                bool reachable = !owned && Reachable(s.Upgrades, def);
                Note(def, StatId.PullRange, owned, reachable, ref grasp, ref graspOwned);
                Note(def, StatId.SmelterBuilt, owned, reachable, ref smelter, ref smelterOwned);
                Note(def, StatId.ToolTier, owned, reachable, ref dig, ref digOwned);
                Note(def, StatId.AxeTier, owned, reachable, ref axe, ref axeOwned);
                Note(def, StatId.PickTier, owned, reachable, ref pick, ref pickOwned);
                Note(def, StatId.MinionOvertime, owned, reachable, ref pay, ref payOwned);
                Note(def, StatId.LootPersists, owned, reachable, ref ledger, ref ledgerOwned);
            }
            // No district tip: the web has no Open nodes since the core-loop rebuild (2026-12-04).
            if (grasp && !graspOwned) state.Fresh |= TipFeature.Grasp;
            if (smelter && !smelterOwned) state.Fresh |= TipFeature.Smelter;
            if (dig && !digOwned) state.Fresh |= TipFeature.DiggingTool;
            if (axe && !axeOwned) state.Fresh |= TipFeature.Axe;
            if (pick && !pickOwned) state.Fresh |= TipFeature.Pick;
            if (pay && !payOwned) state.Fresh |= TipFeature.OvertimePay;
            if (ledger && !ledgerOwned) state.Fresh |= TipFeature.Ledger;
            // The powers' tips (piece 2): fresh while owned and not yet used; "used" is what the Spellbook recorded in the session
            // (and the save keeps), the same record the first-use prompts read.
            var used = s.PromptsUsed;
            if (Core.Powers.FirstUsePrompts.IsOwned(s.Stats, Core.Powers.FirstUsePrompts.Raise) && !used.Contains(Core.Powers.FirstUsePrompts.Raise))
                state.Fresh |= TipFeature.RaiseDead;
            foreach (var key in new[] { Core.Powers.FirstUsePrompts.CastShovel, Core.Powers.FirstUsePrompts.CastAxe, Core.Powers.FirstUsePrompts.CastPick })
                if (Core.Powers.FirstUsePrompts.IsOwned(s.Stats, key) && !used.Contains(key)) state.Fresh |= TipFeature.SpectralTools;
            if (Core.Powers.FirstUsePrompts.IsOwned(s.Stats, Core.Powers.FirstUsePrompts.NextMinion) && !used.Contains(Core.Powers.FirstUsePrompts.NextMinion))
                state.Fresh |= TipFeature.MinionTypes;
            // The bench's tips: from the night it is built until the contract is well under way.
            if (s.Stats.GetInt(StatId.CoffinBenchBuilt) >= 1 && s.Contract < BenchTipUntil) state.Fresh |= TipFeature.CoffinBench;
            return state;
        }

        /// <summary>Coffins shipped after which the bench's tips stop being pitched as news.</summary>
        public const long BenchTipUntil = 100;

        static void Note(UpgradeDef def, StatId stat, bool owned, bool reachable, ref bool anyReachable, ref bool anyOwned)
        {
            var mods = def.modifiersPerLevel;
            if (mods == null) return;
            for (int i = 0; i < mods.Length; i++)
            {
                if (mods[i].stat != stat) continue;
                if (owned) anyOwned = true;
                else if (reachable) anyReachable = true;
                return;
            }
        }

        /// <summary>
        /// Whether the tip may pitch the node: its hard prerequisites owned and, on the web (tree revamp, 2026-11-23),
        /// a linked node owned, so it is open on the tree now rather than somewhere deep in it; and its promotion rank
        /// reached (core-loop rebuild, final fix wave), so the paper never pitches a node the tree shows as "Needs promotion".
        /// </summary>
        public static bool Reachable(Progression.UpgradeService svc, UpgradeDef def)
        {
            if (svc.Promotions != null && def.rank > svc.Promotions.Rank) return false;
            foreach (var r in def.prerequisites ?? System.Array.Empty<UpgradePrerequisite>())
                if (r.upgrade != null && svc.LevelOf(r.upgrade) < r.minLevel) return false;
            return svc.AnyLinkOwned(def);
        }

    }
}
