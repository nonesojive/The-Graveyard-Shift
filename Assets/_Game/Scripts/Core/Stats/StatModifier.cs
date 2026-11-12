namespace GraveyardShift.Core.Stats
{
    /// <summary>
    /// How a modifier combines. Final = (base + ΣAdd) × (1 + ΣPercentAdd) × ΠMultiply.
    /// PercentAdd values are fractions: 0.2 means +20%.
    /// </summary>
    public enum StatOp
    {
        Add = 0,
        PercentAdd = 1,
        Multiply = 2,
    }

    public readonly struct StatModifier
    {
        public readonly StatId Stat;
        public readonly StatOp Op;
        public readonly float Value;
        /// <summary>Who owns this modifier (usually an UpgradeDef). Used for bulk removal.</summary>
        public readonly object Source;

        public StatModifier(StatId stat, StatOp op, float value, object source)
        {
            Stat = stat;
            Op = op;
            Value = value;
            Source = source;
        }
    }
}
