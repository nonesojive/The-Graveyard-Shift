using System.Collections.Generic;
using System.IO;
using GraveyardShift.Core.Localization;
using NUnit.Framework;
using UnityEngine;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The player's underground room is the "breakroom" in everything the player reads (piece 4, 2026-12-06). Code
    /// identifiers and GameObject names (<c>Workshop</c>, <c>workshopZone</c>, <c>CryptWorkshop</c>) are not text and stay.
    /// </summary>
    public class BreakroomTextTests
    {
        /// <summary>
        /// Keys whose English text keeps the word "workshop" because it names something else: the Workshop Row district
        /// (the Production quarter's nail press and coffin bench) and the Workshop Supply upgrade family.
        /// </summary>
        static readonly HashSet<string> Skipped = new HashSet<string>
        {
            "upgrade.benchsupply.name",       // "Workshop Supply": the bench-supply upgrade family's name
            "district.WorkshopRow.name",      // "Workshop Row": a district name
            "upgrade.openworkshoprow.name",   // "Open Workshop Row": opens that district
            "upgrade.openworkshoprow.desc",   // "Opens Workshop Row, ...": names that district
        };

        static string TablesDir => Application.dataPath + "/StreamingAssets/Localization";

        [Test]
        public void EveryEnglishLine_SaysBreakroom_NotWorkshop()
        {
            var table = LocTable.Parse(File.ReadAllText(TablesDir + "/en.csv"), out _);
            var bad = new List<string>();
            foreach (var key in table.Keys)
            {
                if (Skipped.Contains(key)) continue;
                table.TryGet(key, out var text);
                if (text.IndexOf("workshop", System.StringComparison.OrdinalIgnoreCase) >= 0) bad.Add(key + ": " + text);
                // A context note may say workshop only for a station workshop (none does today), so it is held to the same rule.
                string context = table.ContextOf(key);
                if (context.IndexOf("workshop", System.StringComparison.OrdinalIgnoreCase) >= 0) bad.Add(key + " (context): " + context);
            }
            Assert.IsEmpty(bad, "the player's room is the breakroom:\n  " + string.Join("\n  ", bad));
        }

        [Test]
        public void NoHardcodedWorkshopLiteral()
        {
            var bad = new List<string>();
            foreach (var path in Directory.GetFiles(Application.dataPath + "/_Game/Scripts", "*.cs", SearchOption.AllDirectories))
            {
                // LocSourceScan skips Debug.Log, [Tooltip], UI Toolkit queries, #if and "// loc-ok" lines, and the literal
                // assigned to `name =` (an element or GameObject name a player never reads), as HardcodedTextTests does.
                foreach (var lit in LocSourceScan.Literals(File.ReadAllText(path)))
                {
                    if (lit.Text.IndexOf("workshop", System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                    if (LocSourceScan.LineExcluded(lit.LineText) || LocSourceScan.IsNameLiteral(lit)) continue;
                    bad.Add(Path.GetFileName(path) + ":" + lit.Line + ": \"" + lit.Text + "\"");
                }
            }
            Assert.IsEmpty(bad, "move the text to en.csv under a key (or end the line with // loc-ok):\n  " + string.Join("\n  ", bad));
        }
    }
}
