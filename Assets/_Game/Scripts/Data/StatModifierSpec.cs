using System;
using GraveyardShift.Core.Stats;
using UnityEngine;

namespace GraveyardShift.Data
{
    /// <summary>Serialized per-level modifier. Add/PercentAdd scale linearly with level; Multiply compounds.</summary>
    [Serializable]
    public struct StatModifierSpec
    {
        public StatId stat;
        public StatOp op;
        public float valuePerLevel;

        public StatModifier ForLevel(int level, object source)
        {
            float value = op == StatOp.Multiply
                ? Mathf.Pow(valuePerLevel, level)
                : valuePerLevel * level;
            return new StatModifier(stat, op, value, source);
        }
    }

    [Serializable]
    public struct StatBaseValue
    {
        public StatId stat;
        public float value;
    }
}
