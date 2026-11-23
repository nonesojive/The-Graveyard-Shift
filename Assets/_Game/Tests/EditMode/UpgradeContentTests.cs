using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Progression;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace GraveyardShift.Tests
{
    /// <summary>The built tree content after the web revamp (2026-11-23): rules, layout and look on the real 192 nodes.</summary>
    public class UpgradeContentTests
    {
        GameConfig _config;
        UpgradeDef[] _all;
        UpgradeDef _centre;

        [SetUp]
        public void SetUp()
        {
            _config = AssetDatabase.LoadAssetAtPath<GameConfig>("Assets/_Game/Data/GameConfig.asset");
            Assert.IsNotNull(_config, "Create Default Content first");
            _all = _config.upgrades.Where(u => u != null).ToArray();
            _centre = _config.Apprenticeship;
        }

        UpgradeDef Node(string assetName) => _all.Single(u => u.name == assetName);

        UpgradeService RichService()
        {
            var w = new Wallet();
            foreach (Resource r in Enum.GetValues(typeof(Resource))) w.Add(r, 1e9);
            return new UpgradeService(new StatSheet(), w);
        }

        static (int x, int y) Cell(UpgradeDef d) =>
            (Mathf.RoundToInt(d.treePosition.x / 92f), Mathf.RoundToInt(d.treePosition.y / 92f));

        [Test]
        public void Has192Nodes_AllSingleBuy()
        {
            Assert.AreEqual(192, _all.Length);
            Assert.IsTrue(_all.All(u => u.maxLevel == 1));
        }

        [Test]
        public void CentreOwned_OpensEveryAreaRoot()
        {
            var svc = RichService();
            svc.SetLevel(_centre, 1);
            foreach (var area in new[] { TreeArea.Minions, TreeArea.Night, TreeArea.Portal, TreeArea.Graveyard, TreeArea.Tools })
                Assert.IsTrue(_all.Any(u => u.area == area && svc.Check(u) == PurchaseCheck.Ok), $"{area} has an open node");
            Assert.IsFalse(_all.Any(u => u.area == TreeArea.Wilds && svc.Check(u) == PurchaseCheck.Ok), "the Wilds wait for the yard");
        }

        static string[] Hard(UpgradeDef d) => d.prerequisites.Select(p => p.upgrade.name).ToArray();

        [Test]
        public void EveryFirstDistrictNeedsTheYardFull()
        {
            foreach (var open in _all.Where(u => u.districtEffect == DistrictUpgrade.Unlock))
            {
                var hard = Hard(open);
                bool viaAnother = hard.Any(h => h.StartsWith("Upgrade_District_"));
                if (!viaAnother)
                    CollectionAssert.IsSubsetOf(new[] { "Upgrade_MorePlots_2", "Upgrade_NewGraveTypes" }, hard, open.name);
            }
        }

        [Test]
        public void DeadwoodNeedsHatchet_QuarryNeedsOldPick()
        {
            CollectionAssert.Contains(Hard(Node("Upgrade_District_DeadwoodThicket")), "Upgrade_Axe");
            CollectionAssert.Contains(Hard(Node("Upgrade_District_OpenQuarry")), "Upgrade_Pickaxe");
            CollectionAssert.Contains(Hard(Node("Upgrade_SkeletonLogger")), "Upgrade_District_DeadwoodThicket");
            CollectionAssert.Contains(Hard(Node("Upgrade_SkeletonMiner")), "Upgrade_District_OpenQuarry");
            CollectionAssert.Contains(Hard(Node("Upgrade_BuildSmelter")), "Upgrade_District_OpenQuarry");
        }

        [Test]
        public void EveryWildsMinionNeedsItsDistrict()
        {
            // Review fix (2026-11-23): a miner with no mine (or a logger with no forest) can't be bought through a web link.
            foreach (var u in _all.Where(u => u.family == "Skeleton Miner"))
                CollectionAssert.Contains(Hard(u), "Upgrade_District_OpenQuarry", u.name);
            foreach (var u in _all.Where(u => u.family == "Skeleton Logger"))
                CollectionAssert.Contains(Hard(u), "Upgrade_District_DeadwoodThicket", u.name);
        }

        [Test]
        public void TipReachable_FollowsTheWeb()
        {
            // Review fix (2026-11-23): the Tip of the Night only pitches what the tree can open now, not a node deep in the web.
            var svc = RichService();
            svc.SetLevel(_centre, 1);
            Assert.IsFalse(Gameplay.TipStateBuilder.Reachable(svc, Node("Upgrade_NightWatchmansLedger")), "the Ledger is far out");
            Assert.IsTrue(Gameplay.TipStateBuilder.Reachable(svc, _all.First(u => System.Array.IndexOf(u.links, _centre) >= 0)), "a root is");
        }

        [Test]
        public void ToolTiersInOrder()
        {
            CollectionAssert.AreEqual(new[] { "Upgrade_DiggingTool" }, Hard(Node("Upgrade_DiggingTool_2")));
            CollectionAssert.AreEqual(new[] { "Upgrade_DiggingTool_2" }, Hard(Node("Upgrade_DiggingTool_3")));
            CollectionAssert.AreEqual(new[] { "Upgrade_Axe_2" }, Hard(Node("Upgrade_Axe_3")));
            CollectionAssert.AreEqual(new[] { "Upgrade_Pickaxe_2" }, Hard(Node("Upgrade_Pickaxe_3")));
            CollectionAssert.AreEqual(new[] { "Upgrade_DiggingTool_3" }, Hard(Node("Upgrade_SharperShovel_4")));
        }

        [Test]
        public void NoNumeralsOnFamilyNodes()
        {
            var numeral = new Regex(@" (I|II|III|IV|V|VI|VII)$");
            foreach (var u in _all.Where(u => !string.IsNullOrEmpty(u.family)))
                Assert.IsFalse(numeral.IsMatch(u.displayName), u.name + ": " + u.displayName);
            Assert.AreEqual(7, _all.Count(u => u.family == "Bone Appetit"));
        }

        [Test]
        public void EveryNodeHasAnIconKeyAndArea()
        {
            foreach (var u in _all.Where(u => u != _centre))
            {
                Assert.IsFalse(string.IsNullOrEmpty(u.icon), u.name);
                Assert.AreNotEqual(TreeArea.Centre, u.area, u.name);
            }
        }

        [Test]
        public void LinksAreSymmetric_ExceptTheCentre()
        {
            Assert.IsEmpty(_centre.links, "the centre is always open");
            foreach (var u in _all)
                foreach (var l in u.links)
                    if (l != _centre) Assert.Contains(u, l.links, $"{u.name} -> {l.name}");
        }

        [Test]
        public void Layout_NoOverlap_NeighbourLinks_NoCrossingDiagonals()
        {
            Assert.AreEqual(_all.Length, _all.Select(Cell).Distinct().Count(), "two nodes on one cell");
            Assert.AreEqual((0, 0), Cell(_centre));
            var at = _all.ToDictionary(Cell, u => u);
            foreach (var u in _all)
                foreach (var l in u.links)
                {
                    var (x1, y1) = Cell(u); var (x2, y2) = Cell(l);
                    int cheb = Math.Max(Math.Abs(x1 - x2), Math.Abs(y1 - y2));
                    Assert.LessOrEqual(cheb, l == _centre ? 2 : 1, $"{u.name}-{l.name}");
                    if (Math.Abs(x1 - x2) == 1 && Math.Abs(y1 - y2) == 1 && at.TryGetValue((x1, y2), out var o1) && at.TryGetValue((x2, y1), out var o2))
                        Assert.IsFalse(o1.links.Contains(o2), $"{u.name}-{l.name} crosses {o1.name}-{o2.name}");
                }
        }

        [Test]
        public void EveryNodeReachable_BuyingGreedily()
        {
            var svc = RichService();
            svc.SetLevel(_centre, 1);
            bool grew = true;
            while (grew)
            {
                grew = false;
                foreach (var u in _all)
                    if (svc.Check(u) == PurchaseCheck.Ok && svc.TryPurchase(u)) grew = true;
            }
            CollectionAssert.IsEmpty(_all.Where(u => svc.LevelOf(u) == 0).Select(u => u.name).ToList());
        }
    }
}
