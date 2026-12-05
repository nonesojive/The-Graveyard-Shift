using System;
using System.Collections.Generic;
using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Orders;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;

namespace GraveyardShift.Gameplay.Progression
{
    public enum PurchaseCheck
    {
        Ok,
        MaxLevel,
        Locked,
        TooExpensive,
        NotInEdition, // past the browser demo's cap: in the full game only
        NeedsRank,    // the node needs a higher promotion rank (or, for a seal, more marks)
    }

    /// <summary>
    /// Owns upgrade levels and is the only thing that writes upgrade modifiers into the StatSheet.
    /// Plain C# so it can be driven by tests and the progression sim.
    /// </summary>
    public sealed class UpgradeService
    {
        readonly StatSheet _stats;
        readonly Wallet _wallet;
        readonly Dictionary<string, int> _levels = new();

        /// <summary>The demo's cap on the tree, or null for the full game.</summary>
        public EditionCap Cap { get; set; }

        public event Action<UpgradeDef, int> Purchased;

        /// <summary>
        /// While set, the only node that can be bought (the onboarding's shop, owner 2026-11-22: every node but Your
        /// Apprenticeship is locked while Gary explains the tree). Every other node not yet owned checks as Locked. A
        /// <see cref="UpgradeDef.costsEverythingHeld"/> node is buyable only while it is this one.
        /// </summary>
        public UpgradeDef OnlyBuyable { get; set; }

        /// <summary>The promotion ladder that gates ranked nodes, or null for no gate.</summary>
        public Promotions Promotions { get; }

        public UpgradeService(StatSheet stats, Wallet wallet, EditionCap cap = null, Promotions promotions = null)
        {
            _stats = stats;
            _wallet = wallet;
            Cap = cap;
            Promotions = promotions;
        }

        /// <summary>In this edition at all (true for every node in the full game).</summary>
        public bool InEdition(UpgradeDef def) => Cap == null || Cap.Allows(def);

        public int LevelOf(UpgradeDef def) => _levels.TryGetValue(def.Id, out var l) ? l : 0;

        /// <summary>The next level's price in the node's one resource (not used for <see cref="UpgradeDef.costsEverythingHeld"/>: see <see cref="PriceOf"/>).</summary>
        public double NextCost(UpgradeDef def) => def.CostForLevel(LevelOf(def));

        /// <summary>
        /// The next level's price in all three resources. Your Apprenticeship's (<see cref="UpgradeDef.costsEverythingHeld"/>)
        /// is exactly what is held now, so buying it always leaves zero of everything, whatever Night 0 paid; any other
        /// node's is <see cref="NextCost"/> in its own resource.
        /// </summary>
        public ResourceSet PriceOf(UpgradeDef def)
        {
            if (def.costsEverythingHeld) return _wallet.Current;
            var price = default(ResourceSet);
            price[def.costResource] = NextCost(def);
            return price;
        }

        public PurchaseCheck Check(UpgradeDef def)
        {
            if (LevelOf(def) >= def.maxLevel) return PurchaseCheck.MaxLevel;
            if (def.prerequisites != null)
                foreach (var p in def.prerequisites)
                    if (p.upgrade != null && LevelOf(p.upgrade) < Math.Max(1, p.minLevel))
                        return PurchaseCheck.Locked;
            if (!AnyLinkOwned(def)) return PurchaseCheck.Locked;
            if (Promotions != null)
            {
                if (def.isPromotion)
                {
                    if (!Promotions.CanPromoteTo(def.rank)) return PurchaseCheck.NeedsRank;
                }
                else if (def.rank > Promotions.Rank) return PurchaseCheck.NeedsRank;
            }
            if (OnlyBuyable != null && def != OnlyBuyable) return PurchaseCheck.Locked;
            // Your Apprenticeship is sold only in the onboarding's lesson (OnlyBuyable == it): anywhere else it would be
            // an always-affordable node that empties the wallet, and a buy-everything or greedy loop would take it first.
            if (def.costsEverythingHeld && OnlyBuyable != def) return PurchaseCheck.Locked;
            if (!InEdition(def)) return PurchaseCheck.NotInEdition;
            if (def.costsEverythingHeld) return PurchaseCheck.Ok; // it costs what you have: always affordable
            if (def.isPromotion && Promotions != null) return PurchaseCheck.Ok; // a seal is free
            if (!_wallet.CanAfford(def.costResource, NextCost(def))) return PurchaseCheck.TooExpensive;
            return PurchaseCheck.Ok;
        }

        /// <summary>
        /// The web rule (tree revamp, 2026-11-23): a node opens through any owned node it is linked to. A node without
        /// links (only the centre, Your Apprenticeship) needs none, and a link to it counts as owned: the area roots
        /// show round the centre from the first look at the tree (the onboarding's shop keeps them locked with
        /// <see cref="OnlyBuyable"/>), and a save from before the centre was a node still opens them.
        /// </summary>
        public bool AnyLinkOwned(UpgradeDef def)
        {
            if (def.links == null || def.links.Length == 0) return true;
            foreach (var l in def.links)
                if (l != null && (LevelOf(l) > 0 || l.links == null || l.links.Length == 0)) return true;
            return false;
        }

        public bool TryPurchase(UpgradeDef def)
        {
            if (Check(def) != PurchaseCheck.Ok) return false;
            if (def.costsEverythingHeld) _wallet.ResetAll(); // spends all three, and the run's earnings start from here
            else if (def.isPromotion && Promotions != null) { } // a seal is free
            else if (!_wallet.TrySpend(def.costResource, NextCost(def))) return false;
            int level = LevelOf(def) + 1;
            SetLevel(def, level);
            if (def.isPromotion && Promotions != null) Promotions.Promote();
            Purchased?.Invoke(def, level);
            return true;
        }

        /// <summary>Directly set a level (save loading, debug, sim). Re-applies modifiers.</summary>
        public void SetLevel(UpgradeDef def, int level)
        {
            level = Math.Clamp(level, 0, def.maxLevel);
            _levels[def.Id] = level;
            _stats.RemoveModifiersFromSource(def);
            if (level == 0 || def.modifiersPerLevel == null) return;
            foreach (var spec in def.modifiersPerLevel)
                _stats.AddModifier(spec.ForLevel(level, def));
        }
    }
}
