using System;
using System.Collections.Generic;
using GraveyardShift.Core.Economy;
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

        public UpgradeService(StatSheet stats, Wallet wallet, EditionCap cap = null)
        {
            _stats = stats;
            _wallet = wallet;
            Cap = cap;
        }

        /// <summary>In this edition at all (true for every node in the full game).</summary>
        public bool InEdition(UpgradeDef def) => Cap == null || Cap.Allows(def);

        public int LevelOf(UpgradeDef def) => _levels.TryGetValue(def.Id, out var l) ? l : 0;

        public double NextCost(UpgradeDef def) => def.CostForLevel(LevelOf(def));

        public PurchaseCheck Check(UpgradeDef def)
        {
            if (LevelOf(def) >= def.maxLevel) return PurchaseCheck.MaxLevel;
            if (def.prerequisites != null)
                foreach (var p in def.prerequisites)
                    if (p.upgrade != null && LevelOf(p.upgrade) < Math.Max(1, p.minLevel))
                        return PurchaseCheck.Locked;
            if (!InEdition(def)) return PurchaseCheck.NotInEdition;
            if (!_wallet.CanAfford(def.costResource, NextCost(def))) return PurchaseCheck.TooExpensive;
            return PurchaseCheck.Ok;
        }

        public bool TryPurchase(UpgradeDef def)
        {
            if (Check(def) != PurchaseCheck.Ok) return false;
            if (!_wallet.TrySpend(def.costResource, NextCost(def))) return false;
            int level = LevelOf(def) + 1;
            SetLevel(def, level);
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
