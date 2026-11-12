using System;
using System.Collections.Generic;

namespace GraveyardShift.Core.Stats
{
    /// <summary>
    /// The single source of truth for every tunable number. Upgrades add/remove
    /// modifiers; every system reads <see cref="Get"/>. Plain C# — no Unity dependency,
    /// fully EditMode-testable.
    /// </summary>
    public sealed class StatSheet
    {
        readonly Dictionary<StatId, float> _base = new();
        readonly List<StatModifier> _modifiers = new();
        readonly Dictionary<StatId, float> _cache = new();

        /// <summary>Raised once per affected stat whenever its value may have changed.</summary>
        public event Action<StatId> Changed;

        public void SetBase(StatId stat, float value)
        {
            _base[stat] = value;
            Invalidate(stat);
        }

        public float GetBase(StatId stat) => _base.TryGetValue(stat, out var v) ? v : 0f;

        public float Get(StatId stat)
        {
            if (_cache.TryGetValue(stat, out var cached)) return cached;

            float add = 0f, percent = 0f, mult = 1f;
            for (int i = 0; i < _modifiers.Count; i++)
            {
                var m = _modifiers[i];
                if (m.Stat != stat) continue;
                switch (m.Op)
                {
                    case StatOp.Add: add += m.Value; break;
                    case StatOp.PercentAdd: percent += m.Value; break;
                    case StatOp.Multiply: mult *= m.Value; break;
                }
            }

            float value = (GetBase(stat) + add) * (1f + percent) * mult;
            _cache[stat] = value;
            return value;
        }

        /// <summary>Integer view for counts (plots, capacity, minions). Floors with a small epsilon.</summary>
        public int GetInt(StatId stat) => (int)Math.Floor(Get(stat) + 1e-4f);

        public void AddModifier(StatModifier modifier)
        {
            _modifiers.Add(modifier);
            Invalidate(modifier.Stat);
        }

        /// <returns>Number of modifiers removed.</returns>
        public int RemoveModifiersFromSource(object source)
        {
            int removed = 0;
            for (int i = _modifiers.Count - 1; i >= 0; i--)
            {
                if (!ReferenceEquals(_modifiers[i].Source, source)) continue;
                var stat = _modifiers[i].Stat;
                _modifiers.RemoveAt(i);
                Invalidate(stat);
                removed++;
            }
            return removed;
        }

        void Invalidate(StatId stat)
        {
            _cache.Remove(stat);
            Changed?.Invoke(stat);
        }
    }
}
