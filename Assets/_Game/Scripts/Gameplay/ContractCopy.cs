using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Onboarding;

namespace GraveyardShift.Gameplay
{
    /// <summary>
    /// Every line of copy for the Coffin Contract in one place (the HUD line, the ending, the newsletter's rows and message,
    /// the two tips' text lives in <see cref="NewsletterTips"/> beside the other tips). The owner edits the words here.
    /// Characters must stay inside <c>TitleSetup.MenuCharacters</c> (the paper draws any other as a gap).
    /// </summary>
    public static class ContractCopy
    {
        /// <summary>The target the copy names when a context carries none (GameConfig.contractTarget's default).</summary>
        public const long DefaultTarget = 6969;

        /// <summary>The ending. {name} goes through PlayerName.Sanitize.</summary>
        public const string WinText =
            "Contract fulfilled: 6,969 coffins. Afterlife Necromancer Industries thanks you for completing your free trial, {name}. " +
            "You are released. (Terms may renew.)";

        /// <summary>The Necromancer's message the night the bench is first on the books.</summary>
        public const string BenchNightMessage =
            "Sales has signed us to a bulk order. 6,969 coffins. You'll find a bench in the yard. Your free trial ends when the order ships.";

        /// <summary>The HUD line under the wallet ("Coffins 128 / 6,969").</summary>
        public static string HudLine(long contract, long target) =>
            "Coffins " + NumberFormat.Thousands(contract) + " / " + NumberFormat.Thousands(target);

        public static string WinLine(string playerName) => WinText.Replace("{name}", PlayerName.Sanitize(playerName));

        /// <summary>Shift summary rows (once the bench is built).</summary>
        public static string ShippedRow(int shippedTonight) => "Coffins shipped tonight: " + NumberFormat.Thousands(shippedTonight);
        /// <summary>Coffins in crates that lay in the yard at dawn (never shipped).</summary>
        public static string LeftRow(int coffinsLeft) => "Coffins left in the yard: " + NumberFormat.Thousands(coffinsLeft);
        public static string ContractRow(long contract, long target) =>
            "Contract: " + NumberFormat.Thousands(contract) + " / " + NumberFormat.Thousands(target <= 0 ? DefaultTarget : target);

        /// <summary>Shown aimed at the bench when the table accepts nothing (Overtime, nightfall).</summary>
        public const string BenchClosedHint = "Takes nothing after dark";
    }
}
