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
    /// <summary>The built tree content after the web revamp (2026-11-23): rules, layout and look on the real 217 nodes (192 + the Coffin Contract's 25).</summary>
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
        public void Has216Nodes_AllSingleBuy()
        {
            // 217 since the Coffin Contract; 216 since the Grasp is owned from the start (owner's playtest, 2026-11-27).
            Assert.AreEqual(216, _all.Length);
            Assert.IsTrue(_all.All(u => u.maxLevel == 1));
        }

        /// <summary>
        /// The Grasp is owned from the start of every run (owner's playtest, 2026-11-27): its base stats are 4 m at 3 m/s,
        /// its old node is gone, and Long Grasp / Firm Grasp, which needed it, need nothing now (the web still opens them).
        /// </summary>
        [Test]
        public void TheGrasp_IsOwnedFromTheStart_ItsBoostsNeedNothing()
        {
            Assert.IsFalse(_all.Any(u => u.name == "Upgrade_NecroGrasp"), "no Grasp node");
            Assert.IsNull(AssetDatabase.LoadAssetAtPath<UpgradeDef>("Assets/_Game/Data/Upgrades/Upgrade_NecroGrasp.asset"), "its asset is gone");
            var stats = new StatSheet();
            foreach (var b in _config.baseStats) stats.SetBase(b.stat, b.value);
            Assert.AreEqual(4f, stats.Get(StatId.PullRange), 1e-4f);
            Assert.AreEqual(3f, stats.Get(StatId.PullStrength), 1e-4f);
            foreach (var u in _all.Where(u => u.family == "Long Grasp" || u.family == "Firm Grasp" || u.name.StartsWith("Upgrade_LongGrasp") || u.name.StartsWith("Upgrade_FirmGrasp")))
                Assert.IsEmpty(u.prerequisites, u.name + " needs nothing");
            Assert.AreEqual(6, _all.Count(u => u.name.StartsWith("Upgrade_LongGrasp") || u.name.StartsWith("Upgrade_FirmGrasp")));
            // No node adds the Grasp's own base again.
            foreach (var u in _all)
                foreach (var m in u.modifiersPerLevel)
                    if (m.stat == StatId.PullRange) Assert.AreEqual(1.5f, m.valuePerLevel, 1e-4f, u.name + ": only Long Grasp reaches further");
        }

        // The Coffin Contract's 25 nodes (2026-11-26).
        static readonly string[] BenchNodeIds =
        {
            "Upgrade_Carpenter", "Upgrade_Carpenter_2", "Upgrade_Carpenter_3", "Upgrade_Carpenter_4", "Upgrade_Carpenter_5",
            "Upgrade_BriskCarpenters", "Upgrade_BriskCarpenters_2", "Upgrade_BriskCarpenters_3",
            "Upgrade_SteadyHands", "Upgrade_SteadyHands_2", "Upgrade_SteadyHands_3",
            "Upgrade_SharperSaws", "Upgrade_SharperSaws_2", "Upgrade_SharperSaws_3", "Upgrade_SharperSaws_4", "Upgrade_SharperSaws_5",
            "Upgrade_MassProduction", "Upgrade_MassProduction_2", "Upgrade_MassProduction_3", "Upgrade_MassProduction_4", "Upgrade_MassProduction_5",
            "Upgrade_SecondWorkbench", "Upgrade_BenchSupply", "Upgrade_LumberStockpile",
        };

        /// <summary>Every prerequisite, transitively.</summary>
        static HashSet<string> HardClosure(UpgradeDef d)
        {
            var seen = new HashSet<string>();
            var stack = new Stack<UpgradeDef>();
            stack.Push(d);
            while (stack.Count > 0)
                foreach (var p in stack.Pop().prerequisites)
                    if (seen.Add(p.upgrade.name)) stack.Push(p.upgrade);
            return seen;
        }

        [Test]
        public void CoffinBench_NeedsTheSmelter()
        {
            // Since 2026-11-28 the bench waits for Stoker (ingots must be coming), which waits for the smelter.
            CollectionAssert.AreEqual(new[] { "Upgrade_Stoker" }, Hard(Node("Upgrade_CoffinBench")));
            CollectionAssert.Contains(HardClosure(Node("Upgrade_CoffinBench")), "Upgrade_BuildSmelter");
            Assert.AreEqual(Resource.Wood, Node("Upgrade_CoffinBench").costResource);
            Assert.IsTrue(Node("Upgrade_CoffinBench").big, "the bench is a big moment");
            Assert.IsTrue(Node("Upgrade_Carpenter").big, "Carpenter I is a big moment");
            // The demo has no smelter, so none of the 25 coffin nodes is sold in it (the demo cap, depth 2).
            var demo = new UpgradeService(new StatSheet(), new Wallet(), EditionCap.For(EditionKind.Demo, _config));
            Assert.IsFalse(BenchNodeIds.Append("Upgrade_CoffinBench").Any(id => demo.InEdition(Node(id))), "the demo sells no coffin node");
        }

        [Test]
        public void BenchNodes_NeedTheBench()
        {
            foreach (var id in BenchNodeIds)
                CollectionAssert.Contains(HardClosure(Node(id)), "Upgrade_CoffinBench", id);
            CollectionAssert.Contains(Hard(Node("Upgrade_SecondWorkbench")), "Upgrade_SharperSaws");
            foreach (var id in new[] { "Upgrade_BriskCarpenters", "Upgrade_BriskCarpenters_2", "Upgrade_BriskCarpenters_3",
                                       "Upgrade_SteadyHands", "Upgrade_SteadyHands_2", "Upgrade_SteadyHands_3" })
                CollectionAssert.Contains(Hard(Node(id)), "Upgrade_Carpenter", id);
        }

        [Test]
        public void BenchSupply_NeedsAZombie()
        {
            var hard = Hard(Node("Upgrade_BenchSupply"));
            CollectionAssert.Contains(hard, "Upgrade_CoffinBench");
            CollectionAssert.Contains(hard, "Upgrade_ZombieHauler");
        }

        /// <summary>
        /// The production chain unlocks in the order it works (owner's playtest, 2026-11-28: the smelter, the bench and
        /// its carpenters were bought while Stoker and Bench Supply sat hidden deep in the web, so nothing fed them).
        /// </summary>
        [Test]
        public void TheProductionChain_UnlocksInTheOrderItWorks()
        {
            CollectionAssert.AreEquivalent(new[] { "Upgrade_ZombieHauler", "Upgrade_BuildSmelter" }, Hard(Node("Upgrade_Stoker")));
            foreach (var id in new[] { "Upgrade_Bellows", "Upgrade_Bellows_2", "Upgrade_Bellows_3", "Upgrade_BankedCoals", "Upgrade_SecondCrucible", "Upgrade_CoffinBench" })
                CollectionAssert.Contains(Hard(Node(id)), "Upgrade_Stoker", id);
            CollectionAssert.AreEquivalent(new[] { "Upgrade_ZombieHauler", "Upgrade_CoffinBench" }, Hard(Node("Upgrade_BenchSupply")));
            foreach (var id in BenchNodeIds.Where(id => id != "Upgrade_BenchSupply"))
                CollectionAssert.Contains(HardClosure(Node(id)), "Upgrade_BenchSupply", id);
            foreach (var u in _all.Where(u => u.family == "Skeleton Miner" || u.family == "Skeleton Logger"))
                CollectionAssert.Contains(Hard(u), "Upgrade_ZombieHauler", u.name + ": a specialist leaves its loot lying, so a zombie comes first");
            // The add-ons that make a building work are priced as its first step, not deep in the web.
            Assert.LessOrEqual(Node("Upgrade_Stoker").baseCost, 200, "Stoker");
            Assert.LessOrEqual(Node("Upgrade_BenchSupply").baseCost, 300, "Bench Supply");
        }

        /// <summary>
        /// A node that other nodes need shows on the tree as soon as its own needs are owned (owner's playtest,
        /// 2026-11-28): it links to one of the nodes it needs, so the web never hides a gate behind unrelated buys.
        /// </summary>
        [Test]
        public void EveryNodeOthersNeed_ShowsOnceItsOwnNeedsAreOwned()
        {
            var gates = new HashSet<UpgradeDef>(_all.SelectMany(u => u.prerequisites.Select(p => p.upgrade)));
            var hidden = new List<string>();
            foreach (var g in gates)
            {
                var needs = HardClosure(g);
                if (needs.Count == 0) continue; // reached through the web like any root
                // A link to one of its needs, or to an area root (always on the tree, the first buys: the Old Pick by the
                // Garden Spade).
                if (!g.links.Any(l => l != null && (needs.Contains(l.name) || System.Array.IndexOf(l.links, _centre) >= 0)))
                    hidden.Add($"{g.name} (needs {string.Join(", ", Hard(g))}; links {string.Join(", ", g.links.Where(l => l != null).Select(l => l.name))})");
            }
            Assert.IsEmpty(hidden, "gates hidden once their needs are owned:\n" + string.Join("\n", hidden));
        }

        [Test]
        public void MassProduction_AddsItsAmounts_MostWithTheLast()
        {
            var amounts = new[] { "Upgrade_MassProduction", "Upgrade_MassProduction_2", "Upgrade_MassProduction_3", "Upgrade_MassProduction_4", "Upgrade_MassProduction_5" }
                .Select(id => { var m = Node(id).modifiersPerLevel; Assert.AreEqual(1, m.Length, id); Assert.AreEqual(GraveyardShift.Core.Stats.StatId.CoffinsPerCraft, m[0].stat); return m[0].valuePerLevel; })
                .ToArray();
            // Retuned in Task 7 (was +1, +2, +4, +8, +16): Mass Production V brings most of a craft's coffins, so the
            // contract is mostly made after the tree. V +36 since the headstones (2026-11-27; it was +30).
            CollectionAssert.AreEqual(new float[] { 1, 1, 1, 3, 36 }, amounts);
            Assert.AreEqual(1, _all.Where(u => u.family == "Mass Production").Select(u => u.family).Distinct().Count());
        }

        [Test]
        public void PercentEffects_ArePercentAdd()
        {
            foreach (var id in new[] { "Upgrade_BriskCarpenters", "Upgrade_SteadyHands", "Upgrade_SharperSaws" })
                Assert.AreEqual(GraveyardShift.Core.Stats.StatOp.PercentAdd, Node(id).modifiersPerLevel[0].op, id);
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
        public void DeadwoodNeedsHatchet_OldPickNeedsQuarry()
        {
            CollectionAssert.Contains(Hard(Node("Upgrade_District_DeadwoodThicket")), "Upgrade_Axe");
            // Owner's playtest (2026-11-26): no pick before there's ore to use it on. The quarry opens bare-handed.
            CollectionAssert.DoesNotContain(Hard(Node("Upgrade_District_OpenQuarry")), "Upgrade_Pickaxe");
            CollectionAssert.Contains(Hard(Node("Upgrade_Pickaxe")), "Upgrade_District_OpenQuarry");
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
                    // A requirement link (one end needs the other; 2026-11-28) may span further so a gate shows.
                    bool requirement = u.prerequisites.Any(p => p.upgrade == l) || l.prerequisites.Any(p => p.upgrade == u);
                    if (!requirement) Assert.LessOrEqual(cheb, l == _centre ? 2 : 1, $"{u.name}-{l.name}");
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
