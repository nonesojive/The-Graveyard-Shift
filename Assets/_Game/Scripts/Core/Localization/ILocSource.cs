namespace GraveyardShift.Core.Localization
{
    /// <summary>Where a language's CSV text comes from (synchronous). Tests use a dictionary; the game reads StreamingAssets.</summary>
    public interface ILocSource
    {
        /// <summary>Reads <c>code</c>'s table. False when there is none (or it can't be read).</summary>
        bool TryRead(string code, out string csv);

        /// <summary>True when <c>code</c> has a table. The default reads it; a source that can answer cheaper overrides this.</summary>
        bool Has(string code) => TryRead(code, out _);
    }
}
