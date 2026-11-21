using System.Collections.Generic;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Progression;
using GraveyardShift.Gameplay.Smelting;
using NUnit.Framework;
using UnityEngine;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The progression sim earns Wood and Metal the way the game does (balance pass, task 1): the yard's trees once
    /// per run, district forests and mines every night, loggers and miners at their own jobs, and the smelter
    /// turning ore and wood into ingots.
    /// </summary>
    public class ProgressionSimTests
    {
        static GameConfig Config()
        {
            var c = UnityEditor.AssetDatabase.LoadAssetAtPath<GameConfig>("Assets/_Game/Data/GameConfig.asset");
            Assert.IsNotNull(c, "GameConfig missing: run Graveyard Shift/Create Default Content");
            return c;
        }

        static UpgradeDef Node(GameConfig config, string name)
        {
            foreach (var u in config.upgrades) if (u != null && u.name == name) return u;
            Assert.Fail($"{name} is not in the config's upgrade list");
            return null;
        }

        /// <param name="waitForAll">The player waits in overtime for every haul up to the cap, instead of clocking off
        /// by <see cref="ProgressionSim.DefaultClockOffWindow"/>'s rule (for tests of who frees and hauls what).</param>
        static ProgressionSim Sim(GameConfig config, ulong seed, int nights, bool waitForAll = false)
        {
            var s = ProgressionSim.Settings.Default;
            s.seed = seed;
            s.nights = nights;
            if (waitForAll) s.clockOffWindowSeconds = 0f;
            return new ProgressionSim(config, s);
        }

        static void Own(ProgressionSim sim, GameConfig config, params string[] nodes)
        {
            foreach (var n in nodes) sim.Upgrades.SetLevel(Node(config, n), 1);
        }

        /// <summary>
        /// Every district a node opens or improves has a distance to the portal (GreyboxSetup.DistrictBranch writes
        /// it): the sim walks and hauls to its graves and nodes over it, so 0 would make that district's loot free.
        /// </summary>
        [Test]
        public void EveryTreeDistrictHasAPortalDistance()
        {
            var config = Config();
            int seen = 0;
            foreach (var u in config.upgrades)
            {
                if (u == null || u.district == null) continue;
                seen++;
                Assert.Greater(u.district.portalDistance, 0f, $"{u.district.name} (used by {u.name}) has no portalDistance");
            }
            Assert.Greater(seen, 0, "the tree has district nodes");
        }

        /// <summary>
        /// The overtime clock (final fix wave): loot only reaches the portal through someone carrying it. With
        /// diggers and no zombies, the diggers' loot is lost; adding a zombie brings some of it in and spends overtime.
        /// Every night's overtime is within the cap.
        /// </summary>
        [Test]
        public void OvertimeIsHaulingAndCapped()
        {
            var config = Config();
            var none = Sim(config, 3, 1);
            Own(none, config, "Upgrade_SkeletonDigger", "Upgrade_SkeletonDigger_2", "Upgrade_SkeletonDigger_3");
            none.Run();
            var zombie = Sim(config, 3, 1);
            Own(zombie, config, "Upgrade_SkeletonDigger", "Upgrade_SkeletonDigger_2", "Upgrade_SkeletonDigger_3", "Upgrade_ZombieHauler");
            zombie.Run();
            // Overtime redesign (2026-11-21): with no zombie, the player fetches the diggers' loot in overtime (it used to
            // be lost outright), so that night runs into overtime; a zombie brings it in sooner and loses no more.
            Assert.Greater(none.Results[0].OvertimeSeconds, 0f, "with nobody else to haul, the player fetches the diggers' loot in overtime");
            Assert.LessOrEqual(zombie.Results[0].LootLost, none.Results[0].LootLost, "a zombie loses no more of it");
            Assert.GreaterOrEqual(zombie.Results[0].Earned.power, none.Results[0].Earned.power, "and earns no less");
            // Strict (fix round 1): a zombie hauls while the timer runs, so with the player waiting for every haul the
            // last loot lands sooner than when the player alone fetches it all after the timer.
            var noneWait = Sim(config, 3, 1, waitForAll: true);
            Own(noneWait, config, "Upgrade_SkeletonDigger", "Upgrade_SkeletonDigger_2", "Upgrade_SkeletonDigger_3");
            noneWait.Run();
            var zombieWait = Sim(config, 3, 1, waitForAll: true);
            Own(zombieWait, config, "Upgrade_SkeletonDigger", "Upgrade_SkeletonDigger_2", "Upgrade_SkeletonDigger_3", "Upgrade_ZombieHauler");
            zombieWait.Run();
            Assert.Less(zombieWait.Results[0].OvertimeSeconds, noneWait.Results[0].OvertimeSeconds,
                $"a zombie shortens the overtime haul ({zombieWait.Results[0].OvertimeSeconds:0.0} s against {noneWait.Results[0].OvertimeSeconds:0.0} s)");

            var full = Sim(config, 1, 60);
            full.Run();
            foreach (var r in full.Results)
            {
                Assert.GreaterOrEqual(r.OvertimeSeconds, 0f);
                Assert.LessOrEqual(r.OvertimeSeconds, ProgressionSim.DefaultOvertimeCap + 0.01f, $"night {r.Night}: overtime past the cap");
            }
        }

        [Test]
        public void SimFellsYardTreesOnce()
        {
            var real = Config();
            Assert.Greater(real.yardTrees.Length, 0, "GameConfig.yardTrees is empty: rebuild the scene (YardDressing writes it)");
            // No districts: only the yard's own trees.
            var config = Object.Instantiate(real);
            try
            {
                var kept = new List<UpgradeDef>();
                foreach (var u in real.upgrades) if (u != null && u.district == null) kept.Add(u);
                config.upgrades = kept.ToArray();

                for (ulong seed = 1; seed <= 3; seed++)
                {
                    var sim = Sim(config, seed, 40);
                    sim.Stats.SetBase(StatId.AxeTier, 1f); // an axe from the start, so the player takes trees
                    sim.Run();
                    int felled = 0;
                    double wood = 0;
                    foreach (var r in sim.Results)
                    {
                        felled += r.TreesFelled;
                        wood += r.WoodFromTrees;
                        if (r.TreesFelled == 0) Assert.AreEqual(0, r.WoodFromTrees, 1e-9, $"seed {seed} night {r.Night}: tree Wood with no tree felled");
                        if (felled >= real.yardTrees.Length && r.TreesFelled == 0) Assert.AreEqual(0, r.WoodFromTrees);
                    }
                    Assert.AreEqual(real.yardTrees.Length, felled, $"seed {seed}: each yard tree is felled exactly once in 40 nights");
                    Assert.Greater(wood, 0, $"seed {seed}: the yard's trees pay Wood");
                }
            }
            finally { Object.DestroyImmediate(config); }
        }

        [Test]
        public void SimMinesOreWithAPick()
        {
            var config = Config();
            var sim = Sim(config, 1, 1);
            Own(sim, config, "Upgrade_District_OpenQuarry", "Upgrade_Pickaxe");
            sim.Stats.SetBase(StatId.PlotCount, 0f); // no yard graves: the player goes straight for the ore
            sim.Run();
            var r = sim.Results[0];
            Assert.Greater(r.OreMined, 0, "the player mines the quarry's veins");
            Assert.Greater(r.MetalFromOre, 0, "the ore pays Metal");
            Assert.AreEqual(0, r.IngotsSmelted, "no smelter, no ingots");

            // Control: the same night without the pick mines nothing (the player never punches veins in the sim).
            var control = Sim(config, 1, 1);
            Own(control, config, "Upgrade_District_OpenQuarry");
            control.Stats.SetBase(StatId.PlotCount, 0f);
            control.Run();
            Assert.AreEqual(0, control.Results[0].OreMined, "no pick, no ore");
            Assert.AreEqual(0, control.Results[0].MetalFromOre);
        }

        static ProgressionSim.NightResult Night(GameConfig config, bool smelter, params string[] nodes)
        {
            var sim = Sim(config, 1, 1);
            Own(sim, config, nodes);
            if (smelter) Own(sim, config, "Upgrade_BuildSmelter");
            sim.Stats.SetBase(StatId.PlotCount, 0f); // no yard graves: everyone goes for the trees and the ore
            // A late-game night (Slow Dawn bought): a 60 s night is too short for a zombie's 80 m round trip to the
            // quarry to land before the timer.
            sim.Stats.SetBase(StatId.NightLength, 120f);
            sim.Run();
            return sim.Results[0];
        }

        /// <summary>
        /// Ore and fuel reach the hearth only when someone carries them there: the player and an intern hauling their
        /// own (the player mines, the intern chops), or Stoker zombies hauling what miners and loggers leave lying.
        /// Each against the same night without the smelter.
        /// </summary>
        [Test]
        public void SimSmeltsWhenBuilt()
        {
            var config = Config();
            Assert.IsNotNull(config.smelterIngot, "GameConfig.smelterIngot is unset: run Create Default Content");
            foreach (var (label, nodes) in new[]
                     {
                         ("carriers", new[] { "Upgrade_District_OpenQuarry", "Upgrade_District_DeadwoodThicket", "Upgrade_Pickaxe", "Upgrade_SkeletonIntern" }),
                         ("stoker", new[] { "Upgrade_District_OpenQuarry", "Upgrade_District_DeadwoodThicket", "Upgrade_SkeletonMiner",
                             "Upgrade_SkeletonLogger", "Upgrade_ZombieHauler", "Upgrade_Stoker" }),
                     })
            {
                var r = Night(config, true, nodes);
                Assert.Greater(r.IngotsSmelted, 0, $"{label}: ore and wood were carried in, so the smelter made ingots");
                Assert.Greater(r.OreMined, 0, label);
                var control = Night(config, false, nodes);
                // Per ore mined (some ore is lost when nobody hauls it in time), smelting pays more than the raw route.
                Assert.Greater(r.MetalFromOre / r.OreMined, control.MetalFromOre / control.OreMined, $"{label}: smelting pays more Metal per ore than raw");
                Assert.AreEqual(r.OreMined, control.OreMined, $"{label}: the smelter doesn't change the mining");
                Assert.AreEqual(0, control.IngotsSmelted, $"{label}: no smelter, no ingots");
                // Without the smelter each ore that is hauled in pays its raw 1 Metal (ore nobody hauls in time is lost).
                Assert.Greater(control.MetalFromOre, 0, label);
                Assert.LessOrEqual(control.MetalFromOre, control.OreMined, label);
                Assert.AreEqual(System.Math.Round(control.MetalFromOre), control.MetalFromOre, 1e-9, $"{label}: without the smelter ore pays its raw 1 Metal");
                Assert.Greater(r.MetalFromOre, control.MetalFromOre, $"{label}: the smelter raises the night's Metal from ore");
            }
        }

        /// <summary>Without Stoker, zombies take a miner's ore to the portal: the smelter never sees it.</summary>
        [Test]
        public void SpecialistOreIsRawWithoutStoker()
        {
            var config = Config();
            var r = Night(config, true, "Upgrade_District_OpenQuarry", "Upgrade_District_DeadwoodThicket",
                "Upgrade_SkeletonMiner", "Upgrade_SkeletonLogger", "Upgrade_ZombieHauler");
            Assert.Greater(r.OreMined, 0, "the miner mines");
            Assert.AreEqual(0, r.IngotsSmelted, "nobody carries the miner's ore to the hearth");
            // What the zombie hauls in is paid raw at the portal, 1 Metal an ore (ore it can't reach in time is lost).
            Assert.Greater(r.MetalFromOre, 0, "the zombie hauls some of it in");
            Assert.LessOrEqual(r.MetalFromOre, r.OreMined);
            Assert.AreEqual(System.Math.Round(r.MetalFromOre), r.MetalFromOre, 1e-9, "it is paid raw at the portal");
        }

        [Test]
        public void SimBuysSmelterNodes()
        {
            var config = Config();
            var smelter = new List<UpgradeDef>();
            foreach (var u in config.upgrades)
                if (u != null && SmelterIntake.IsSmelterNode(u)) smelter.Add(u);
            Assert.AreEqual(7, smelter.Count, "build, coals, three bellows, crucible, stoker");
            var build = Node(config, "Upgrade_BuildSmelter");
            var everBought = new HashSet<UpgradeDef>();
            for (ulong seed = 1; seed <= 5; seed++)
            {
                var sim = Sim(config, seed, 150);
                sim.Run();
                Assert.Greater(sim.Upgrades.LevelOf(build), 0, $"seed {seed}: Build the Smelter is bought");
                foreach (var u in smelter) if (sim.Upgrades.LevelOf(u) > 0) everBought.Add(u);
            }
            foreach (var u in smelter) Assert.IsTrue(everBought.Contains(u), $"{u.name} is bought on some seed");
        }

        [Test]
        public void LoggersAndMinersWork()
        {
            var config = Config();
            foreach (var (district, minion, kind) in new[]
                     {
                         ("Upgrade_District_DeadwoodThicket", "Upgrade_SkeletonLogger", Core.Economy.Resource.Wood),
                         ("Upgrade_District_OpenQuarry", "Upgrade_SkeletonMiner", Core.Economy.Resource.Metal),
                     })
            {
                // A zombie in both runs: specialists leave their loot lying, and only zombies bring it in. The player
                // waits for every haul: on a 46 s first night the zombie's first trip from the quarry lands well after
                // the timer, and the clock-off rule (tested on its own below) would walk down before it.
                var without = Sim(config, 7, 1, waitForAll: true);
                Own(without, config, district, "Upgrade_ZombieHauler");
                without.Run();
                var with = Sim(config, 7, 1, waitForAll: true);
                Own(with, config, district, minion, "Upgrade_ZombieHauler");
                with.Run();
                Assert.Greater(with.Results[0].Earned[kind], without.Results[0].Earned[kind],
                    $"{minion} raises the night's {kind} in {district}");
            }
        }

        /// <summary>
        /// The clock-off rule (fix round 1, 2026-11-20): the player walks down once loot lands at under half the night's
        /// pace, so overtime is never longer than waiting for every haul, and what lands in the extra wait is lost.
        /// </summary>
        [Test]
        public void PlayerClocksOffWhenHaulsTrickle()
        {
            var config = Config();
            var rule = Sim(config, 2, 40);
            rule.Run();
            var wait = Sim(config, 2, 40, waitForAll: true);
            wait.Run();
            double ruleOvertime = 0, waitOvertime = 0;
            for (int n = 0; n < 40; n++)
            {
                ruleOvertime += rule.Results[n].OvertimeSeconds;
                waitOvertime += wait.Results[n].OvertimeSeconds;
                Assert.LessOrEqual(rule.Results[n].OvertimeSeconds, ProgressionSim.DefaultOvertimeCap + 0.01f);
            }
            Assert.Less(ruleOvertime, waitOvertime * 0.75, $"clocking off saves overtime ({ruleOvertime:0} s against {waitOvertime:0} s over 40 nights)");
            Assert.Greater(ruleOvertime, 0, "the player still waits for some hauls");
        }
    }
}
