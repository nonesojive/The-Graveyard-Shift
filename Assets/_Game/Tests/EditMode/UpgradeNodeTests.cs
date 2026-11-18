using System.Linq;
using GraveyardShift.Data;
using NUnit.Framework;
using UnityEditor;

namespace GraveyardShift.Tests
{
    /// <summary>Every upgrade is a single-buy node; five levels are five nodes (owner, 2026-11-17).</summary>
    public class UpgradeNodeTests
    {
        [Test]
        public void EveryUpgradeNode_IsBoughtOnce_AndSitsSomewhereOfItsOwn()
        {
            var config = AssetDatabase.LoadAssetAtPath<GameConfig>("Assets/_Game/Data/GameConfig.asset");
            Assert.IsNotNull(config);
            var nodes = config.upgrades.Where(u => u != null).ToArray();
            Assert.IsNotEmpty(nodes);
            foreach (var u in nodes) Assert.AreEqual(1, u.maxLevel, u.name + " can be bought more than once");
            foreach (var a in nodes)
            foreach (var b in nodes)
                if (a != b) Assert.Greater((a.treePosition - b.treePosition).magnitude, 90f, $"{a.name} and {b.name} overlap on the tree");
        }
    }
}
