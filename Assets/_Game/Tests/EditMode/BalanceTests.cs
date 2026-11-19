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

        [Test]
        public void SomethingToBuy_AfterTheFirstNight()
        {
            var config = Config();
            int ok = 0;
            for (ulong seed = 1; seed <= Seeds; seed++)
                if (Play(config, seed, 1).Results[0].Bought.Count > 0) ok++;
            Assert.AreEqual(Seeds, ok, $"only {ok}/{Seeds} runs could buy anything after night 1");
        }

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

        /// <summary>
        /// The browser demo (owner, 2026-11-19): with money no object it sells a real slice of the tree (forest, quarry
        /// and the three near grave districts, helpers of every kind) and stops well short of the full game.
        /// </summary>
        [Test]
        public void Demo_SellsASliceOfTheTree()
        {
            var config = Config();
            var wallet = new Core.Economy.Wallet();
            foreach (Core.Economy.Resource r in System.Enum.GetValues(typeof(Core.Economy.Resource))) wallet.Add(r, 1e15);
            var svc = new UpgradeService(new Core.Stats.StatSheet(), wallet, EditionCap.For(EditionKind.Demo, config));
            int bought = 0, districts = 0;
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
            Assert.Greater(bought, 40, "the demo is a real game, not a teaser");
            foreach (var u in config.upgrades)
                if (u != null && u.branch == UpgradeBranch.Minions && u.name.IndexOf('_', 8) < 0 && (u.name.StartsWith("Upgrade_Skeleton") || u.name == "Upgrade_ZombieHauler"))
                    Assert.Greater(svc.LevelOf(u), 0, $"every kind of helper is in the demo ({u.name})");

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
