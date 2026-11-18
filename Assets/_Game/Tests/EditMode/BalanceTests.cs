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
    }
}
