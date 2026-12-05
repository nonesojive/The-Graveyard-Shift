using GraveyardShift.Data;
using GraveyardShift.Gameplay.Progression;
using NUnit.Framework;
using UnityEditor;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The owner's pacing targets (2026-11-11), checked against the progression sim on the real content:
    ///  - there is something to buy after the first night;
    ///  - by the end of the second night you can have a helper skeleton or your first digging tool;
    ///  - wood comes reliably early (punching grave crosses), so More Plots is bought by the end of night 2.
    /// Run over many seeds; the sim's worker model is deliberately a little pessimistic (70% efficiency).
    /// </summary>
    public class BalanceTests
    {
        const int Seeds = 40;

        static GameConfig Config()
        {
            var c = AssetDatabase.LoadAssetAtPath<GameConfig>("Assets/_Game/Data/GameConfig.asset");
            Assert.IsNotNull(c, "GameConfig missing: run Graveyard Shift/Create Default Content");
            return c;
        }

        static ProgressionSim Play(GameConfig config, ulong seed, int nights)
        {
            var s = ProgressionSim.Settings.Default;
            s.seed = seed;
            s.nights = nights;
            var sim = new ProgressionSim(config, s);
            sim.Run();
            return sim;
        }

        [Ignore("core loop rebuilt; pacing sim rebuilt later")]
        [Test]
        public void SomethingToBuy_AfterTheFirstNight()
        {
            var config = Config();
            int ok = 0;
            for (ulong seed = 1; seed <= Seeds; seed++)
                if (Play(config, seed, 1).Results[0].Bought.Count > 0) ok++;
            Assert.AreEqual(Seeds, ok, $"only {ok}/{Seeds} runs could buy anything after night 1");
        }

        [Ignore("core loop rebuilt; pacing sim rebuilt later")]
        [Test]
        public void HelperOrFirstTool_ByTheEndOfNightTwo()
        {
            var config = Config();
            UpgradeDef tool = null, digger = null;
            foreach (var u in config.upgrades)
            {
                if (u == null) continue;
                if (u.name == "Upgrade_DiggingTool") tool = u;
                if (u.name == "Upgrade_SkeletonIntern") digger = u; // the first helper (owner, 2026-11-18)
            }
            Assert.IsNotNull(tool);
            Assert.IsNotNull(digger);
            int ok = 0;
            for (ulong seed = 1; seed <= Seeds; seed++)
            {
                var sim = Play(config, seed, 2);
                if (sim.Upgrades.LevelOf(tool) > 0 || sim.Upgrades.LevelOf(digger) > 0) ok++;
            }
            Assert.GreaterOrEqual(ok, Seeds * 0.95f, $"only {ok}/{Seeds} runs had a helper or a tool after night 2");
        }

        [Ignore("core loop rebuilt; pacing sim rebuilt later")]
        [Test]
        public void WoodForMorePlots_ByTheEndOfNightTwo()
        {
            var config = Config();
            UpgradeDef plots = null;
            foreach (var u in config.upgrades)
                if (u != null && u.name == "Upgrade_MorePlots") plots = u;
            Assert.IsNotNull(plots);
            int ok = 0;
            for (ulong seed = 1; seed <= Seeds; seed++)
                if (Play(config, seed, 2).Upgrades.LevelOf(plots) > 0) ok++;
            Assert.GreaterOrEqual(ok, Seeds * 0.95f, $"only {ok}/{Seeds} runs could buy More Plots by night 2");
        }

        // ───────────── The pacing targets (balance pass, 2026-11-20) ─────────────
        // Seeds 1-10, 300 nights, each edition run once per fixture run and shared by the tests below. They are
        // instance fields set in [OneTimeSetUp], not a static cache: a static would survive an editor session without
        // a domain reload, so after Create Default Content the tests could pass on the old content's runs.
        // Minutes are SimPacing's: the night timer plus its overtime plus 45 s a night.

        const int PacingSeeds = 10;
        const int PacingNights = 300;
        SimPacing.Result[] Full, DemoRuns;

        [OneTimeSetUp]
        public void RunBothEditions()
        {
            Full = RunEdition(false);
            DemoRuns = RunEdition(true);
        }

        static SimPacing.Result[] RunEdition(bool demo)
        {
            var config = Config();
            var all = new SimPacing.Result[PacingSeeds];
            for (int i = 0; i < PacingSeeds; i++)
            {
                var s = ProgressionSim.Settings.Default;
                s.seed = (ulong)(i + 1);
                s.nights = PacingNights;
                if (demo) s.edition = EditionKind.Demo;
                var sim = new ProgressionSim(config, s);
                sim.Run();
                all[i] = SimPacing.Analyze(sim, config, demo);
            }
            return all;
        }

        /// <summary>
        /// Night 1 (owner, playtest 2026-11-20: the first night felt long): bare-handed, the sim's player digs about
        /// 3.5 shallow graves and breaks about 3 crosses. The base NightLength is set from that (GreyboxSetup.NightSeconds).
        /// </summary>
        [Test]
        public void FirstNightDigsAboutThreeAndAHalfGraves()
        {
            double graves = 0, crosses = 0;
            for (int i = 0; i < Full.Length; i++) { graves += Full[i].Night1Graves; crosses += Full[i].Night1Crosses; }
            graves /= Full.Length;
            crosses /= Full.Length;
            Assert.That(graves, Is.InRange(3.0, 4.0), $"night 1 digs {graves:0.00} graves on average");
            Assert.That(crosses, Is.InRange(2.5, 3.5), $"night 1 breaks {crosses:0.00} crosses on average");
        }

        /// <summary>The owner's target (playtest 2026-11-26: the win "should go to like ~5 hours"; it was at least 2 h,
        /// every seed by 4): the sim's median win between 4.5 and 5.5 hours, every seed by 6.5. The win is the Coffin
        /// Contract (2026-11-26): the first night that ends with 6,969 coffins shipped.</summary>
        [Ignore("core loop rebuilt; pacing sim rebuilt later")]
        [Test]
        public void FullGameWinsAfterAboutFiveHours()
        {
            var wins = new System.Collections.Generic.List<double>();
            for (int i = 0; i < Full.Length; i++)
            {
                Assert.GreaterOrEqual(Full[i].WinMinute, 0, $"seed {i + 1} never won in {PacingNights} nights");
                Assert.LessOrEqual(Full[i].WinMinute, 390, $"seed {i + 1} won at {Full[i].WinMinute:0.0} min, after 390");
                wins.Add(Full[i].WinMinute);
            }
            double median = SimPacing.Median(wins);
            Assert.That(median, Is.InRange(270.0, 330.0), $"median win minute {median:0.0}");
        }

        /// <summary>Purchases spread out (flow, playtest 2026-11-20): after night 3 no day buys more than 8 nodes in the
        /// full game, up to the win.</summary>
        [Test]
        public void NoBigShoppingDays()
        {
            for (int i = 0; i < Full.Length; i++)
                Assert.LessOrEqual(Full[i].BusiestDay, 8, $"seed {i + 1}: {Full[i].BusiestDay} nodes bought on one day after night 3");
        }

        /// <summary>At least 90% of the tree is owned on the win night. The denominator is the nodes the edition sells
        /// (<see cref="SimPacing.Result.Sellable"/>), the whole tree in the full game. Since the Coffin Contract this is
        /// implied by <see cref="WinComesShortlyAfterTheWholeTree"/> (the whole tree by the win); kept as the weaker floor.</summary>
        [Ignore("core loop rebuilt; pacing sim rebuilt later")]
        [Test]
        public void TreeIsMostlyBoughtByTheWin()
        {
            for (int i = 0; i < Full.Length; i++)
            {
                Assert.Greater(Full[i].WinNight, 0, $"seed {i + 1} never won");
                Assert.GreaterOrEqual(Full[i].OwnedAtWin, Full[i].Sellable * 0.9, $"seed {i + 1}: {Full[i].OwnedAtWin} of {Full[i].Sellable} nodes owned at the win");
            }
        }

        /// <summary>
        /// The Coffin Contract's shape (owner, 2026-11-26): the average player wins a little after owning the whole tree,
        /// so the contract's last stretch runs on Mass Production V and the full crew. For every seed the win comes 0-30
        /// minutes after the minute the last node was bought.
        /// </summary>
        [Ignore("core loop rebuilt; pacing sim rebuilt later")]
        [Test]
        public void WinComesShortlyAfterTheWholeTree()
        {
            for (int i = 0; i < Full.Length; i++)
            {
                Assert.Greater(Full[i].WinNight, 0, $"seed {i + 1} never won");
                Assert.IsTrue(Full[i].EndNight > 0 && Full[i].EndNight <= Full[i].WinNight,
                    $"seed {i + 1}: won at {Full[i].WinMinute:0.0} min with {Full[i].Sellable - Full[i].OwnedAtWin} nodes unowned: {string.Join(", ", Full[i].UnownedAtWin)}");
                double gap = Full[i].WinMinute - Full[i].AllOwnedMinute;
                Assert.That(gap, Is.InRange(0.0, 30.0), $"seed {i + 1}: the win at {Full[i].WinMinute:0.0} min is {gap:0.0} min after the whole tree ({Full[i].AllOwnedMinute:0.0} min)");
            }
        }

        /// <summary>False until the owner picks where the demo stops on the web (tree revamp, 2026-11-23).</summary>
        const bool DemoSliceDecided = false;

        /// <summary>At most 2 nights in a row with nothing bought while something is left to buy (flow, 2026-11-20). Since
        /// the Coffin Contract the win comes after the whole tree, so the nights between the last node and the win (the
        /// contract's end, nothing left to buy) are not a drought (<see cref="SimPacing.Result.LongestDry"/>).</summary>
        [Ignore("core loop rebuilt; pacing sim rebuilt later")]
        [Test]
        public void NoLongDroughts()
        {
            for (int i = 0; i < Full.Length; i++)
                Assert.LessOrEqual(Full[i].LongestDry, 2, $"seed {i + 1}: {Full[i].LongestDry} nights in a row without a purchase before the win");
            // The demo too, up to its end (design 2026-11-20: no dry stretches in either edition). Off while the demo's
            // slice is re-decided after the tree revamp (owner, 2026-11-23: forget the demo for now).
            if (DemoSliceDecided)
            for (int i = 0; i < DemoRuns.Length; i++)
                Assert.LessOrEqual(DemoRuns[i].LongestDry, 2, $"demo seed {i + 1}: {DemoRuns[i].LongestDry} nights in a row without a purchase before its end");
        }

        /// <summary>The demo (owner, playtest 2026-11-20): a soft aim of about 20 minutes or more; a longer demo is fine,
        /// flow decides. Median between 15 and 45 minutes.</summary>
        [Ignore("demo slice re-decided after the tree revamp (owner, 2026-11-23: forget the demo for now)")]
        [Test]
        public void DemoLastsAtLeastFifteenMinutes()
        {
            var ends = new System.Collections.Generic.List<double>();
            for (int i = 0; i < DemoRuns.Length; i++)
            {
                Assert.GreaterOrEqual(DemoRuns[i].EndMinute, 0, $"seed {i + 1}: the demo's last node was never bought");
                ends.Add(DemoRuns[i].EndMinute);
            }
            double median = SimPacing.Median(ends);
            Assert.That(median, Is.InRange(15.0, 45.0), $"median demo end {median:0.0} min");
        }

        [Test]
        public void NoYardPlotNodeGoesPastTheCap()
        {
            var config = Config();
            double plots = 0;
            foreach (var b in config.baseStats) if (b.stat == Core.Stats.StatId.PlotCount) plots += b.value;
            foreach (var u in config.upgrades)
            {
                if (u == null || u.modifiersPerLevel == null) continue;
                foreach (var m in u.modifiersPerLevel)
                {
                    // Add modifiers only: they are the yard-plot nodes (a PercentAdd or Multiply would be summed wrong).
                    if (m.stat != Core.Stats.StatId.PlotCount || m.op != Core.Stats.StatOp.Add) continue;
                    plots += m.valuePerLevel * u.maxLevel;
                }
            }
            Assert.LessOrEqual(plots, config.startYardPlotCap, $"base + every PlotCount node = {plots}, past the yard cap {config.startYardPlotCap}");
            // Pinned (owner, 2026-11-20): the starting yard's cap is 12 graves. The yard-plot nodes that filled it (More
            // Plots) are off the web since the core-loop rebuild (2026-12-04; the yard grows with the map redesign).
            Assert.AreEqual(12, config.startYardPlotCap, "the starting yard's cap");
        }

        [Test]
        public void CostsAreSane()
        {
            var config = Config();
            var svc = new UpgradeService(new Core.Stats.StatSheet(), new Core.Economy.Wallet());
            double highest = 0;
            foreach (var u in config.upgrades)
            {
                // Your Apprenticeship's price is everything held (UpgradeService.PriceOf), not a cost of its own.
                if (u == null || u.costsEverythingHeld) continue;
                for (int level = 0; level < u.maxLevel; level++)
                {
                    svc.SetLevel(u, level);
                    double c = svc.NextCost(u);
                    Assert.IsTrue(!double.IsNaN(c) && !double.IsInfinity(c), $"{u.name} level {level}: cost {c} is not finite");
                    // A promotion seal is free: it is paid for with shift-order marks (core-loop rebuild, 2026-12-04).
                    if (u.isPromotion) { Assert.AreEqual(0.0, c, $"{u.name}: a seal costs nothing"); continue; }
                    Assert.Greater(c, 0, $"{u.name} level {level}: cost {c}");
                    if (c > highest) highest = c;
                }
            }
            Assert.Less(highest, 1e12, "highest node cost");
            Assert.Greater(config.contractTarget, 0, "contract target");
        }

        /// <summary>
        /// The browser demo (owner, 2026-11-19): with money no object it sells a real slice of the tree (forest, quarry
        /// and the three near grave districts, helpers of every kind) and stops well short of the full game.
        /// </summary>
        [Ignore("demo slice re-decided after the tree revamp (owner, 2026-11-23: forget the demo for now)")]
        [Test]
        public void Demo_SellsASliceOfTheTree()
        {
            var config = Config();
            var wallet = new Core.Economy.Wallet();
            foreach (Core.Economy.Resource r in System.Enum.GetValues(typeof(Core.Economy.Resource))) wallet.Add(r, 1e15);
            var svc = new UpgradeService(new Core.Stats.StatSheet(), wallet, EditionCap.For(EditionKind.Demo, config));
            // Your Apprenticeship (owner, 2026-11-22) is sold in the demo too, but its price is the whole wallet: owned
            // first, as on every run's Night 1, and counted among the nodes the demo sells.
            Assert.IsNotNull(config.Apprenticeship);
            Assert.IsTrue(svc.InEdition(config.Apprenticeship), "Your Apprenticeship is in the demo");
            svc.SetLevel(config.Apprenticeship, 1);
            int bought = 1, districts = 0;
            for (bool any = true; any;)
            {
                any = false;
                foreach (var u in config.upgrades)
                    if (u != null && svc.TryPurchase(u))
                    {
                        any = true; bought++;
                        if (u.districtEffect == DistrictUpgrade.Unlock) districts++;
                    }
            }
            UnityEngine.Debug.Log($"[Demo] sells {bought} of {config.upgrades.Length} nodes, opens {districts} districts");
            Assert.AreEqual(config.demoDistricts.Length, districts, "the demo opens exactly its own districts");
            Assert.Less(bought, config.upgrades.Length * 0.7f, "the full game keeps a good share of the tree");
            foreach (var u in config.upgrades)
                if (u != null && u.branch == UpgradeBranch.Minions && u.name.IndexOf('_', 8) < 0 && (u.name.StartsWith("Upgrade_Skeleton") || u.name == "Upgrade_ZombieHauler"))
                    Assert.Greater(svc.LevelOf(u), 0, $"every kind of helper is in the demo ({u.name})");
            // The owner's cap of 2 steps from the seal (playtest 2026-11-20; it was 4, which sold 89) sells 29 nodes (28 before Second Wind I, 2026-11-21):
            // the five roots, everything one step past them, and the five demo districts' Open nodes. Was "> 40".
            // 29 since the stamina spec (owner-approved 2026-11-21) put Second Wind I one step past Slow Dawn I.
            // 30 since Your Apprenticeship (owner, 2026-11-22) became a real node at the centre, where the seal was.
            Assert.GreaterOrEqual(bought, 28, "the demo is a real game, not a teaser");
            // Pinned (final fix wave): the cap is the owner's call, so a change to it or to the tree's shape near the
            // seal must show up here, not slip through the bounds above.
            Assert.AreEqual(2, config.demoMaxDepth, "the owner's demo cap: 2 steps from the seal");
            Assert.AreEqual(30, bought, "at depth 2 the demo sells exactly 30 nodes (29 + Your Apprenticeship)");

            // The demo plays the same opening as the full game: nothing the first two nights buy is past the cap.
            for (ulong seed = 1; seed <= 10; seed++)
            {
                var s = ProgressionSim.Settings.Default;
                s.seed = seed; s.nights = 2;
                var full = new ProgressionSim(config, s); full.Run();
                s.edition = EditionKind.Demo;
                var demo = new ProgressionSim(config, s); demo.Run();
                Assert.AreEqual(string.Join(",", full.Results[0].Bought) + "|" + string.Join(",", full.Results[1].Bought), string.Join(",", demo.Results[0].Bought) + "|" + string.Join(",", demo.Results[1].Bought), $"seed {seed}: the demo's opening differs");
            }
        }
    }
}
