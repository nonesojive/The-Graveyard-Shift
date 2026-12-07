using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Localization;
using GraveyardShift.Core.Orders;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Progression;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The built tree content after the core-loop rebuild (2026-12-04): the powers web (Mana, Grasp, Raise Dead, Spectral
    /// tools, manual Tools, Portal, Night, Production) and the promotion seals, every node priced in Power and gated by rank.
    /// Rules, layout and look on the real nodes (CoreLoopContent).
    /// </summary>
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

        static string[] Hard(UpgradeDef d) => d.prerequisites.Select(p => p.upgrade.name).ToArray();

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
                // A link to one of its needs, or to an area root (always on the tree once the centre is owned).
                if (!g.links.Any(l => l != null && (needs.Contains(l.name) || Array.IndexOf(l.links, _centre) >= 0)))
                    hidden.Add($"{g.name} (needs {string.Join(", ", Hard(g))}; links {string.Join(", ", g.links.Where(l => l != null).Select(l => l.name))})");
            }
            Assert.IsEmpty(hidden, "gates hidden once their needs are owned:\n" + string.Join("\n", hidden));
        }

        [Test]
        public void MassProduction_AddsItsAmounts_MostWithTheLast()
        {
            var amounts = new[] { "Upgrade_MassProduction", "Upgrade_MassProduction_2", "Upgrade_MassProduction_3", "Upgrade_MassProduction_4", "Upgrade_MassProduction_5" }
                .Select(id => { var m = Node(id).modifiersPerLevel; Assert.AreEqual(1, m.Length, id); Assert.AreEqual(StatId.CoffinsPerCraft, m[0].stat); return m[0].valuePerLevel; })
                .ToArray();
            // Mass Production V brings most of a craft's coffins (Coffin Contract retune, kept by the core-loop web).
            CollectionAssert.AreEqual(new float[] { 1, 1, 1, 3, 36 }, amounts);
            Assert.AreEqual(5, _all.Count(u => u.family == Node("Upgrade_MassProduction").family), "one family of five");
        }

        [Test]
        public void PercentEffects_ArePercentAdd()
        {
            foreach (var id in new[] { "Upgrade_BriskCarpenters", "Upgrade_SteadyHands", "Upgrade_SharperSaws" })
                Assert.AreEqual(StatOp.PercentAdd, Node(id).modifiersPerLevel[0].op, id);
        }

        static (int x, int y) Cell(UpgradeDef d) =>
            (Mathf.RoundToInt(d.treePosition.x / 92f), Mathf.RoundToInt(d.treePosition.y / 92f));

        [Test]
        public void EveryNode_CostsPower_AndIsSingleBuy()
        {
            Assert.Greater(_all.Length, 200, "the new web is built");
            foreach (var u in _all)
            {
                Assert.AreEqual(1, u.maxLevel, u.name);
                Assert.AreEqual(Resource.Power, u.costResource, u.name);
                if (u == _centre) continue;
                // A seal is free (bought with shift-order marks); every other node has a price.
                if (u.isPromotion) Assert.AreEqual(0.0, u.baseCost, u.name + " is free");
                else Assert.Greater(u.baseCost, 0, u.name + " has a price");
            }
        }

        [Test]
        public void EveryChain_IsPricedInRankOrder()
        {
            // Within a family, a later node never costs less than an earlier one, and never sits at a lower rank.
            foreach (var fam in _all.Where(u => !string.IsNullOrEmpty(u.family)).GroupBy(u => u.family))
            {
                var ordered = fam.OrderBy(u => ChainIndex(u.name)).ToArray();
                for (int k = 1; k < ordered.Length; k++)
                {
                    Assert.GreaterOrEqual(ordered[k].baseCost, ordered[k - 1].baseCost, $"{ordered[k].name} is cheaper than {ordered[k - 1].name}");
                    Assert.GreaterOrEqual(ordered[k].rank, ordered[k - 1].rank, $"{ordered[k].name} has a lower rank than {ordered[k - 1].name}");
                }
            }
        }

        static int ChainIndex(string name)
        {
            int cut = name.LastIndexOf('_');
            return cut > 0 && int.TryParse(name.Substring(cut + 1), out int k) ? k : 1;
        }

        [Test]
        public void DistrictNodesAreOnlyTheLandArea_NoJamLandNodes()
        {
            foreach (var u in _all)
            {
                // The map's Land area (piece 4) opens districts; no other node touches one.
                Assert.AreEqual(u.area == TreeArea.Land, u.district != null, u.name + ": a district only on a Land node");
                Assert.AreEqual(u.area == TreeArea.Land, u.districtEffect != DistrictUpgrade.None, u.name);
                StringAssert.DoesNotStartWith("Upgrade_MorePlots", u.name);
                StringAssert.DoesNotStartWith("Upgrade_NewGraveTypes", u.name);
                StringAssert.DoesNotStartWith("Upgrade_District_", u.name);
            }
            // Their assets are gone too, not just out of the config.
            foreach (var gone in new[] { "Upgrade_MorePlots", "Upgrade_NewGraveTypes", "Upgrade_District_", "Upgrade_ZombieHauler", "Upgrade_BriskInterns" })
                Assert.IsEmpty(AssetDatabase.FindAssets(gone + " t:UpgradeDef", new[] { "Assets/_Game/Data/Upgrades" })
                    .Select(AssetDatabase.GUIDToAssetPath).Where(p => Path.GetFileNameWithoutExtension(p).StartsWith(gone)), gone + " assets are deleted");
            // Every asset in the folder is in the tree: nothing stale is left behind.
            var inTree = new HashSet<string>(_all.Select(AssetDatabase.GetAssetPath));
            var stale = AssetDatabase.FindAssets("t:UpgradeDef", new[] { "Assets/_Game/Data/Upgrades" })
                .Select(AssetDatabase.GUIDToAssetPath).Where(p => !inTree.Contains(p)).ToList();
            Assert.IsEmpty(stale, "upgrade assets not in the tree:\n" + string.Join("\n", stale));
        }

        [Test]
        public void EveryPowerStat_IsWrittenByANode()
        {
            var written = new HashSet<StatId>(_all.SelectMany(u => u.modifiersPerLevel).Select(m => m.stat));
            var missing = new List<StatId>();
            for (int id = (int)StatId.ManaMax; id <= (int)StatId.PickCooldown; id++)
                if (!written.Contains((StatId)id)) missing.Add((StatId)id);
            Assert.IsEmpty(missing, "power stats no node writes: " + string.Join(", ", missing));
        }

        /// <summary>The crafting stations' stats (120-137, piece 3): every one is written by some node.</summary>
        [Test]
        public void EveryStationStat_IsWrittenByANode()
        {
            var written = new HashSet<StatId>(_all.SelectMany(u => u.modifiersPerLevel).Select(m => m.stat));
            var missing = new List<StatId>();
            for (int id = (int)StatId.KilnBuilt; id <= (int)StatId.SmithWorkSpeed; id++)
                if (!written.Contains((StatId)id)) missing.Add((StatId)id);
            Assert.AreEqual(120, (int)StatId.KilnBuilt);
            Assert.AreEqual(137, (int)StatId.SmithWorkSpeed);
            Assert.IsEmpty(missing, "station stats no node writes: " + string.Join(", ", missing));
        }

        [Test]
        public void Smelter_NeedsTheKiln() => CollectionAssert.Contains(Hard(Node("Upgrade_BuildSmelter")), "Upgrade_BuildKiln");

        [Test]
        public void Bench_NeedsTheSawmillAndThePress()
        {
            var hard = Hard(Node("Upgrade_CoffinBench"));
            CollectionAssert.Contains(hard, "Upgrade_BuildSawmill");
            CollectionAssert.Contains(hard, "Upgrade_BuildNailPress");
            CollectionAssert.Contains(Hard(Node("Upgrade_BuildNailPress")), "Upgrade_BuildSmelter");
        }

        [Test]
        public void Stoker_NeedsTheKiln()
        {
            var hard = Hard(Node("Upgrade_Stoker"));
            CollectionAssert.Contains(hard, "Upgrade_BuildKiln");
            CollectionAssert.DoesNotContain(hard, "Upgrade_BuildSmelter");
        }

        [Test]
        public void WorkshopSupply_NeedsTheSawmill()
        {
            var hard = Hard(Node("Upgrade_BenchSupply"));
            CollectionAssert.Contains(hard, "Upgrade_BuildSawmill");
            CollectionAssert.DoesNotContain(hard, "Upgrade_CoffinBench");
        }

        [Test]
        public void SawyerAndSmith_NeedTheirStationAndRaiseDead()
        {
            var sawyer = Hard(Node("Upgrade_SkeletonSawyer"));
            CollectionAssert.Contains(sawyer, "Upgrade_BuildSawmill");
            CollectionAssert.Contains(sawyer, "Upgrade_RaiseDead");
            var smith = Hard(Node("Upgrade_SkeletonSmith"));
            CollectionAssert.Contains(smith, "Upgrade_BuildNailPress");
            CollectionAssert.Contains(smith, "Upgrade_RaiseDead");
        }

        [Test]
        public void Intern_NeedsSawyerAndSmith()
        {
            var hard = Hard(Node("Upgrade_SkeletonIntern"));
            CollectionAssert.Contains(hard, "Upgrade_SkeletonSawyer");
            CollectionAssert.Contains(hard, "Upgrade_SkeletonSmith");
            foreach (var chain in new[] { "BriskSawyers", "SteadySaws", "BriskSmiths", "SteadyForge" })
            {
                CollectionAssert.Contains(hard, "Upgrade_" + chain, chain + " I");
                CollectionAssert.Contains(hard, "Upgrade_" + chain + "_2", chain + " II");
            }
        }

        UpgradeDef[] Seals() => _all.Where(u => u.isPromotion).OrderBy(u => u.rank).ToArray();

        [Test]
        public void Seals_OnePerRank_LinkedInARow()
        {
            var seals = Seals();
            Assert.AreEqual(Promotions.TopRank, seals.Length);
            for (int r = 1; r <= Promotions.TopRank; r++)
            {
                var s = seals[r - 1];
                Assert.AreEqual($"Upgrade_Promotion_{r}", s.name);
                Assert.AreEqual(r, s.rank, s.name);
                Assert.AreEqual(TreeArea.Promotion, s.area, s.name);
                var previous = r == 1 ? _centre : seals[r - 2];
                CollectionAssert.Contains(s.links, previous, $"{s.name} links to {previous.name}");
                if (r > 1) CollectionAssert.Contains(Hard(s), previous.name, $"{s.name} needs {previous.name}");
            }
            Assert.IsFalse(_all.Any(u => u.isPromotion && u.area != TreeArea.Promotion));
        }

        [Test]
        public void NoNode_NeedsAHigherRankedNode()
        {
            // A hard requirement ranked above its node would gate the node at that higher rank in secret.
            foreach (var u in _all)
                foreach (var p in u.prerequisites)
                    Assert.LessOrEqual(p.upgrade.rank, u.rank, $"{u.name} (rank {u.rank}) needs {p.upgrade.name} (rank {p.upgrade.rank})");
        }

        [Test]
        public void SpectralTools_NeedTheirManualToolAndASwingNode()
        {
            var tools = new[]
            {
                ("Upgrade_SpectralShovel", "Upgrade_DiggingTool_2", "Upgrade_SharperShovel", StatId.ShovelOwned),
                ("Upgrade_SpectralAxe", "Upgrade_Axe_2", "Upgrade_KeenerEdge", StatId.AxeOwned),
                ("Upgrade_SpectralPick", "Upgrade_Pickaxe_2", "Upgrade_TemperedPick", StatId.PickOwned),
            };
            foreach (var (id, tool, swing, owned) in tools)
            {
                var d = Node(id);
                Assert.IsTrue(d.big, id + " is a diamond");
                Assert.AreEqual(TreeArea.Spectral, d.area, id);
                CollectionAssert.Contains(Hard(d), tool, id);
                CollectionAssert.Contains(Hard(d), swing, id);
                Assert.IsTrue(d.modifiersPerLevel.Any(m => m.stat == owned && m.valuePerLevel == 1f), id + " sets " + owned);
                // Every node of the tool's own chains needs the tool.
                var chain = _all.Where(u => u != d && u.area == TreeArea.Spectral && u.modifiersPerLevel.Any(m => SpectralStatOf(m.stat) == owned)).ToArray();
                Assert.AreEqual(24, chain.Length, id + ": six chains of four");
                foreach (var c in chain) CollectionAssert.Contains(Hard(c), id, c.name);
            }
        }

        /// <summary>The Owned flag of the spectral tool a stat belongs to (stats 99-119 come in sevens).</summary>
        static StatId SpectralStatOf(StatId s)
        {
            int i = (int)s;
            if (i < (int)StatId.ShovelOwned || i > (int)StatId.PickCooldown) return (StatId)(-1);
            return (StatId)((int)StatId.ShovelOwned + (i - (int)StatId.ShovelOwned) / 7 * 7);
        }

        [Test]
        public void Intern_NeedsEveryOtherTypeAndTwoOfEachTypesChain()
        {
            var intern = Node("Upgrade_SkeletonIntern");
            Assert.AreEqual(5, intern.rank);
            Assert.IsTrue(intern.modifiersPerLevel.Any(m => m.stat == StatId.RaiseInterns));
            var hard = Hard(intern);
            foreach (var type in new[] { "Upgrade_RaiseDead", "Upgrade_SkeletonDigger", "Upgrade_SkeletonLogger", "Upgrade_SkeletonMiner", "Upgrade_Carpenter" })
                CollectionAssert.Contains(hard, type);
            foreach (var chain in new[] { "BriskZombies", "StrongBacks", "BriskDiggers", "KeenDiggers", "BriskLoggers", "KeenLoggers",
                                          "BriskMiners", "KeenMiners", "BriskCarpenters", "SteadyHands" })
            {
                CollectionAssert.Contains(hard, "Upgrade_" + chain, chain + " I");
                CollectionAssert.Contains(hard, "Upgrade_" + chain + "_2", chain + " II");
            }
        }

        [Test]
        public void UntilClockOff_NeedsEveryDurationNode()
        {
            var contract = _all.Single(u => u.modifiersPerLevel.Any(m => m.stat == StatId.RaiseUntilClockOff));
            Assert.IsTrue(contract.big, "a diamond");
            var duration = _all.Where(u => u.modifiersPerLevel.Any(m => m.stat == StatId.RaiseDuration)).Select(u => u.name).ToArray();
            Assert.AreEqual(6, duration.Length);
            CollectionAssert.IsSubsetOf(duration, Hard(contract));
        }

        /// <summary>
        /// Piece 2 (powers), Task 9: the cards follow the lever table. A ring's Range is the ring's radius, so Raise Dead's and the
        /// spectral tools' Range cards talk about a wider ring (never "further" or "reach"); the Grasp's Range is how far it
        /// reaches; Max targets for the Grasp is pieces in flight, not "holds"; cost cards say mana.
        /// </summary>
        [Test]
        public void PowerCards_MatchTheLeverTable()
        {
            var en = LocTable.Parse(File.ReadAllText(Application.dataPath + "/StreamingAssets/Localization/en.csv"), out _);
            string Desc(UpgradeDef u) { Assert.IsTrue(en.TryGet(u.description, out var t), u.name); return t.ToLowerInvariant(); }
            var ringRange = new[] { StatId.RaiseRange, StatId.ShovelRange, StatId.AxeRange, StatId.PickRange };
            var costs = new[] { StatId.RaiseCost, StatId.ShovelCost, StatId.AxeCost, StatId.PickCost, StatId.GraspCost, StatId.ManaCostMult };
            int ring = 0, targets = 0, grasp = 0, mana = 0;
            foreach (var u in _all)
            {
                if (u.modifiersPerLevel == null) continue;
                foreach (var m in u.modifiersPerLevel)
                {
                    if (System.Array.IndexOf(ringRange, m.stat) >= 0)
                    {
                        ring++;
                        string d = Desc(u);
                        StringAssert.DoesNotContain("further", d, u.name);
                        StringAssert.DoesNotContain("reach", d, u.name);
                        StringAssert.Contains("wider ring", d, u.name);
                    }
                    if (m.stat == StatId.GraspMaxTargets)
                    {
                        targets++;
                        string d = Desc(u);
                        StringAssert.DoesNotContain("holds", d, u.name);
                        StringAssert.Contains("in flight at once", d, u.name);
                    }
                    if (m.stat == StatId.PullRange) { grasp++; StringAssert.Contains("reach", Desc(u), u.name); }
                    if (System.Array.IndexOf(costs, m.stat) >= 0) { mana++; StringAssert.Contains("mana", Desc(u), u.name); }
                }
            }
            Assert.AreEqual(16, ring, "Raise Dead's and the three spectral tools' Range chains, four nodes each");
            Assert.AreEqual(4, targets, "Many Hands, four nodes");
            Assert.Greater(grasp, 0);
            Assert.Greater(mana, 4);
        }

        [Test]
        public void EveryNode_HasALocKeyThatExists()
        {
            var en = LocTable.Parse(File.ReadAllText(Application.dataPath + "/StreamingAssets/Localization/en.csv"), out _);
            var missing = new List<string>();
            foreach (var u in _all)
            {
                if (u == _centre) continue; // Your Apprenticeship keeps its own text (onboarding)
                foreach (var key in new[] { u.displayName, u.description })
                    if (string.IsNullOrEmpty(key) || !key.StartsWith("upgrade.") || !en.TryGet(key, out _) || string.IsNullOrEmpty(en.ContextOf(key)))
                        missing.Add($"{u.name}: '{key}'");
            }
            Assert.IsEmpty(missing, "nodes without a loc key (with a context note) in en.csv:\n" + string.Join("\n", missing));
        }

        [Test]
        public void LinksAreSymmetric_ExceptTheCentre()
        {
            Assert.IsEmpty(_centre.links, "the centre is always open");
            foreach (var u in _all)
                foreach (var l in u.links)
                    if (l != _centre) Assert.Contains(u, l.links, $"{u.name} -> {l.name}");
        }

        /// <summary>A link that is not a requirement link never runs over another node: every cell its straight line passes is empty.</summary>
        [Test]
        public void NoLink_PassesThroughAnotherNode()
        {
            var at = _all.ToDictionary(Cell, u => u);
            var bad = new List<string>();
            foreach (var u in _all)
                foreach (var l in u.links)
                {
                    // A requirement link may span cells so a gate shows (it is allowed across the web, see the layout test).
                    if (u.prerequisites.Any(p => p.upgrade == l) || l.prerequisites.Any(p => p.upgrade == u)) continue;
                    var (x1, y1) = Cell(u); var (x2, y2) = Cell(l);
                    int steps = Math.Max(Math.Abs(x1 - x2), Math.Abs(y1 - y2));
                    for (int k = 1; k < steps; k++)
                    {
                        double t = k / (double)steps;
                        int x = (int)Math.Round(x1 + (x2 - x1) * t), y = (int)Math.Round(y1 + (y2 - y1) * t);
                        // Only cells the line crosses exactly count (a whole-number point on it).
                        if (Math.Abs(x1 + (x2 - x1) * t - x) > 1e-6 || Math.Abs(y1 + (y2 - y1) * t - y) > 1e-6) continue;
                        if (at.TryGetValue((x, y), out var o)) bad.Add($"{u.name} - {l.name} passes through {o.name} at ({x},{y})");
                    }
                }
            Assert.IsEmpty(bad, "links over nodes:\n" + string.Join("\n", bad.Distinct()));
        }

        [Test]
        public void Layout_NoOverlap_NeighbourLinks_NoCrossingDiagonals()
        {
            Assert.AreEqual(_all.Length, _all.Select(Cell).Distinct().Count(), "two nodes on one cell");
            Assert.AreEqual((0, 0), Cell(_centre));
            var at = _all.ToDictionary(Cell, u => u);
            var bad = new List<string>();
            foreach (var u in _all)
                foreach (var l in u.links)
                {
                    var (x1, y1) = Cell(u); var (x2, y2) = Cell(l);
                    int cheb = Math.Max(Math.Abs(x1 - x2), Math.Abs(y1 - y2));
                    // A requirement link (one end needs the other; 2026-11-28) may span further so a gate shows.
                    bool requirement = u.prerequisites.Any(p => p.upgrade == l) || l.prerequisites.Any(p => p.upgrade == u);
                    // Named exception (piece 3): at 315 nodes the Mana and Portal sectors hold no ring-2 cell, so their rank-0 roots
                    // sit at ring 3 and reach the centre across 3 cells.
                    bool rootException = l == _centre && cheb == 3 && (u.name == "Upgrade_DeepWell" || u.name == "Upgrade_BoneAppetit");
                    if (!requirement && !rootException && cheb > (l == _centre ? 2 : 1)) bad.Add($"{u.name} (rank {u.rank}) - {l.name} (rank {l.rank}): {cheb} cells");
                    if (Math.Abs(x1 - x2) == 1 && Math.Abs(y1 - y2) == 1 && at.TryGetValue((x1, y2), out var o1) && at.TryGetValue((x2, y1), out var o2))
                        Assert.IsFalse(o1.links.Contains(o2), $"{u.name}-{l.name} crosses {o1.name}-{o2.name}");
                }
            Assert.IsEmpty(bad, "long links that are not requirement links:\n" + string.Join("\n", bad.Distinct()));
        }

        [Test]
        public void EveryNode_SitsAtOrBeyondItsRanksRing()
        {
            // Each rank is a ring (spec 2026-12-04): a node never sits inside the ring of its rank.
            int[] ring = GraveyardShift.EditorTools.GreyboxSetup.RankMinRing;
            foreach (var u in _all.Where(u => u != _centre && u.rank > 0))
            {
                var (x, y) = Cell(u);
                Assert.GreaterOrEqual(Math.Max(Math.Abs(x), Math.Abs(y)), ring[u.rank], u.name);
            }
        }

        [Test]
        public void EveryNode_Reachable_BuyingGreedily_RanksRaisedOneAtATime()
        {
            var w = new Wallet();
            w.Add(Resource.Power, 1e12);
            var promotions = new Promotions();
            var svc = new UpgradeService(new StatSheet(), w, null, promotions);
            svc.SetLevel(_centre, 1);
            while (true)
            {
                bool grew = true;
                while (grew)
                {
                    grew = false;
                    foreach (var u in _all)
                        if (svc.Check(u) == PurchaseCheck.Ok && svc.TryPurchase(u)) grew = true;
                }
                if (promotions.Rank >= Promotions.TopRank || promotions.Marks >= Promotions.MarksNeeded(promotions.Rank + 1)) break;
                // Stuck at this rank: meet enough orders for the next seal.
                while (promotions.Marks < Promotions.MarksNeeded(promotions.Rank + 1)) promotions.AddMark();
            }
            Assert.AreEqual(Promotions.TopRank, promotions.Rank, "every seal bought");
            CollectionAssert.IsEmpty(_all.Where(u => svc.LevelOf(u) == 0).Select(u => u.name).ToList());
        }

        [Test]
        public void EveryNode_HasAnArea_AndAnIconOrIsASeal()
        {
            foreach (var u in _all.Where(u => u != _centre))
            {
                Assert.AreNotEqual(TreeArea.Centre, u.area, u.name);
                if (!u.isPromotion) Assert.IsFalse(string.IsNullOrEmpty(u.icon), u.name + " has an icon");
            }
        }
    }
}
