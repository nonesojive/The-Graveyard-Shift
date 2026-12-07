using System;
using System.Collections.Generic;
using GraveyardShift.Core.Rng;
using GraveyardShift.Data;

namespace GraveyardShift.Gameplay.Progression
{
    /// <summary>
    /// Decides what comes out of an opened grave: one set of remains from the type's remains table (remainsRolls sets for a mausoleum),
    /// then goodsRolls chances at grave goods. Each grave type keeps its own pity counter for the run, so a
    /// long streak of empty shallow graves ends in a find. Plain C# so tests and the progression sim use it.
    /// </summary>
    public sealed class GraveLootRoller
    {
        readonly Dictionary<GraveTypeDef, PityRoll> _goodsPity = new();

        /// <summary>Every type that has rolled so far with its current goods chance (for the save).</summary>
        public List<(GraveTypeDef type, float chance)> CapturePity()
        {
            var list = new List<(GraveTypeDef, float)>(_goodsPity.Count);
            foreach (var kv in _goodsPity) list.Add((kv.Key, kv.Value.CurrentChance));
            return list;
        }

        /// <summary>Loads a saved chance. A type's counter is made on its first roll, so make it here if it is not there yet.</summary>
        public void RestorePity(GraveTypeDef type, float chance)
        {
            if (type == null) return;
            if (!_goodsPity.TryGetValue(type, out var pity))
                _goodsPity[type] = pity = new PityRoll(type.goodsChance, type.goodsPityStep);
            pity.SetChance(chance);
        }

        public void Roll(GraveTypeDef type, RngStream rng, List<LootDef> into)
        {
            if (type == null) return;

            for (int r = 0, n = Math.Max(1, type.remainsRolls); r < n; r++)
            {
                var remains = WeightedPicker.Pick(type.remainsTable, e => e.loot != null ? e.weight : 0f, rng);
                if (remains.loot != null) into.Add(remains.loot);
            }

            if (type.goodsRolls <= 0 || type.goodsTable == null || type.goodsTable.Length == 0) return;
            if (!_goodsPity.TryGetValue(type, out var pity))
                _goodsPity[type] = pity = new PityRoll(type.goodsChance, type.goodsPityStep);
            for (int i = 0; i < type.goodsRolls; i++)
            {
                if (!pity.Roll(rng)) continue;
                // One-per-grave goods (a coin stack) can't come up twice.
                var goods = WeightedPicker.Pick(type.goodsTable,
                    e => e.loot != null && !(e.loot.onePerGrave && into.Contains(e.loot)) ? e.weight : 0f, rng);
                if (goods.loot != null) into.Add(goods.loot);
            }
        }
    }
}
