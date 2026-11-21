using System.Collections.Generic;
using System.Text.RegularExpressions;
using GraveyardShift.Data;
using GraveyardShift.EditorTools;
using NUnit.Framework;
using UnityEditor;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// CreateDefaultContent sweeps away the nodes past the end of a chain that got shorter (balance pass 2026-11-20:
    /// More Plots went from 6 nodes to 2). The sweep must never delete anything else: in particular not a district
    /// node whose DistrictDef failed to load in this build (its asset would come back with a new GUID).
    /// </summary>
    public class UpgradeSweepTests
    {
        const string Dir = "Assets/_Game/Data/Upgrades/";

        [Test]
        public void SweepTakesOnlyChainTails()
        {
            var chains = new List<(string, int)> { ("Upgrade_MorePlots", 2), ("Upgrade_Bellows", 3), ("Upgrade_Stoker", 1) };
            var existing = new List<string>
            {
                Dir + "Upgrade_MorePlots.asset", Dir + "Upgrade_MorePlots_2.asset", Dir + "Upgrade_MorePlots_3.asset",
                Dir + "Upgrade_MorePlots_6.asset", Dir + "Upgrade_Bellows_3.asset", Dir + "Upgrade_BellowsX_9.asset",
                Dir + "Upgrade_Stoker.asset", Dir + "Upgrade_Stoker_2.asset",
                // District nodes, present on disk but (say) missing from this build's tree: never swept.
                Dir + "Upgrade_District_OverflowRows.asset", Dir + "Upgrade_District_OverflowRows_Plots_3.asset",
                Dir + "Upgrade_District_OverflowRows_Tier.asset",
                Dir + "Upgrade_SkeletonHauler_2.asset", Dir + "Upgrade_MorePlots_03.asset",
            };
            CollectionAssert.AreEquivalent(
                new[] { Dir + "Upgrade_MorePlots_3.asset", Dir + "Upgrade_MorePlots_6.asset", Dir + "Upgrade_Stoker_2.asset" },
                GreyboxSetup.StaleChainTails(chains, existing));
        }

        /// <summary>On the real content: no node in the tree, district nodes included, is ever a stale tail.</summary>
        [Test]
        public void SweepNeverTakesANodeInTheTree()
        {
            var config = AssetDatabase.LoadAssetAtPath<GameConfig>("Assets/_Game/Data/GameConfig.asset");
            Assert.IsNotNull(config, "GameConfig missing: run Graveyard Shift/Create Default Content");
            // Every chain in the tree, with its length, read back from the node names (district nodes excluded).
            var lengths = new Dictionary<string, int>();
            var inTree = new List<string>();
            foreach (var u in config.upgrades)
            {
                if (u == null) continue;
                inTree.Add(AssetDatabase.GetAssetPath(u));
                if (u.district != null) continue;
                var m = Regex.Match(u.name, @"^(.*?)(?:_(\d+))?$");
                int k = m.Groups[2].Success ? int.Parse(m.Groups[2].Value) : 1;
                string first = m.Groups[1].Value;
                lengths[first] = System.Math.Max(k, lengths.TryGetValue(first, out int n) ? n : 0);
            }
            var chains = new List<(string, int)>();
            foreach (var kv in lengths) chains.Add((kv.Key, kv.Value));
            var existing = new List<string>(inTree);
            foreach (var guid in AssetDatabase.FindAssets("t:UpgradeDef", new[] { "Assets/_Game/Data/Upgrades" }))
                existing.Add(AssetDatabase.GUIDToAssetPath(guid));
            var stale = GreyboxSetup.StaleChainTails(chains, existing);
            foreach (var path in inTree)
                CollectionAssert.DoesNotContain(stale, path, $"the sweep would delete {path}, which is in the tree");
            Assert.IsEmpty(stale, "stale chain tails are still on disk: run Create Default Content");
        }
    }
}
