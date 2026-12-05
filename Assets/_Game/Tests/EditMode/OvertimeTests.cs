using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Rng;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Progression;
using NUnit.Framework;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The overtime redesign (owner, 2026-11-21; spec Docs/superpowers/specs/2026-11-21-post-playtest-design.md Part B):
    /// minions work MinionOvertime seconds past the timer (base 10, Overtime Pay I-V add +10/15/20/30/45), the Night
    /// Watchman's Ledger keeps loose loot for the next night, and the sim models both.
    /// </summary>
    public class OvertimeTests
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

        static float Base(GameConfig config, StatId id)
        {
            foreach (var b in config.baseStats) if (b.stat == id) return b.value;
            Assert.Fail($"no base value for {id}");
            return 0f;
        }

        [Test]
        public void StatIdsAreAppended()
        {
            Assert.AreEqual(63, (int)StatId.MinionOvertime);
            Assert.AreEqual(64, (int)StatId.LootPersists);
        }

        [Test]
        public void MinionsAreOnDutyForTheGraceAfterTheTimer()
        {
            var clock = new NightClock();
            clock.EnterDay();
            Assert.IsFalse(clock.MinionsOnDuty(10f), "not in the day");
            clock.BeginNight(30f);
            clock.StartRunning();
            Assert.IsTrue(clock.MinionsOnDuty(10f), "while the timer runs");
            clock.Tick(29f);
            Assert.IsTrue(clock.MinionsOnDuty(0f), "a zero grace still works the whole timer");
            clock.Tick(5f); // the timer ends: overtime starts at 0 (the overshoot is not counted)
            Assert.AreEqual(NightPhase.Overtime, clock.Phase);
            Assert.AreEqual(0f, clock.OvertimeElapsed, 1e-4f);
            Assert.IsTrue(clock.MinionsOnDuty(10f));
            Assert.IsFalse(clock.MinionsOnDuty(0f), "no grace: off duty when the timer ends");
            clock.Tick(9.9f);
            Assert.IsTrue(clock.MinionsOnDuty(10f), "9.9 s into a 10 s grace");
            clock.Tick(0.2f);
            Assert.IsFalse(clock.MinionsOnDuty(10f), "off duty once the grace is over");
            Assert.IsTrue(clock.MinionsOnDuty(20f), "Overtime Pay I's 20 s");
            clock.EndNight();
            Assert.IsFalse(clock.MinionsOnDuty(1000f), "the night is over");
            clock.EnterDay();
            clock.BeginNight(30f);
            Assert.AreEqual(0f, clock.OvertimeElapsed, "a new night starts the count again");
        }

        [Test]
        public void OvertimePayAddsToTheGrace()
        {
            var config = Config();
            Assert.AreEqual(10f, Base(config, StatId.MinionOvertime), "base grace 10 s");
            Assert.AreEqual(0f, Base(config, StatId.LootPersists), "loot is cleared at clock-off by default");
            var stats = new StatSheet();
            foreach (var b in config.baseStats) stats.SetBase(b.stat, b.value);
            var wallet = new Wallet();
            wallet.Add(Resource.Power, 1e9);
            var svc = new UpgradeService(stats, wallet, null);
            Assert.AreEqual(10f, stats.Get(StatId.MinionOvertime), 1e-4f);
            float[] expect = { 20f, 35f, 55f, 85f, 130f };
            string[] names = { "Upgrade_OvertimePay", "Upgrade_OvertimePay_2", "Upgrade_OvertimePay_3", "Upgrade_OvertimePay_4", "Upgrade_OvertimePay_5" };
            // The web (tree revamp, 2026-11-23): Overtime Pay sits in the Night area, opened by its neighbours; own
            // them (not the Overtime Pay nodes) so each Overtime Pay node can be bought in turn.
            foreach (var u in config.upgrades)
                if (u != null && u.family != "Overtime Pay" && u.modifiersPerLevel.Length > 0 &&
                    System.Array.TrueForAll(u.modifiersPerLevel, m => m.stat != StatId.MinionOvertime)) svc.SetLevel(u, 1);
            // In whatever order the web opens them, each adds its own seconds (+10, +15, +20, +30, +45: 130 s in all).
            float[] adds = { 10f, 15f, 20f, 30f, 45f };
            var left = new System.Collections.Generic.List<int> { 0, 1, 2, 3, 4 };
            float grace = 10f;
            while (left.Count > 0)
            {
                int k = left.Find(i => svc.Check(Node(config, names[i])) == PurchaseCheck.Ok);
                Assert.IsTrue(left.Contains(k) && svc.Check(Node(config, names[k])) == PurchaseCheck.Ok, "an Overtime Pay node is open");
                var node = Node(config, names[k]);
                Assert.AreEqual(1, node.maxLevel, "single-buy nodes");
                Assert.AreEqual(Resource.Power, node.costResource);
                Assert.IsTrue(svc.TryPurchase(node), $"{names[k]} buys");
                grace += adds[k];
                Assert.AreEqual(grace, stats.Get(StatId.MinionOvertime), 1e-4f, $"after {names[k]}");
                left.Remove(k);
            }
            Assert.AreEqual(expect[4], stats.Get(StatId.MinionOvertime), 1e-4f);
            // The core-loop web (2026-12-04) puts Overtime Pay with the raised dead, whose grace it lengthens.
            Assert.AreEqual(TreeArea.RaiseDead, Node(config, "Upgrade_OvertimePay").area);
        }

        [Ignore("jam content retired by the core loop rebuild")]
        [Test]
        public void TheLedgerIsALateFullGameNode()
        {
            var config = Config();
            var ledger = Node(config, "Upgrade_NightWatchmansLedger");
            Assert.AreEqual(1, ledger.maxLevel);
            Assert.AreEqual(Resource.Power, ledger.costResource);
            Assert.AreEqual(StatId.LootPersists, ledger.modifiersPerLevel[0].stat);
            // "Full game only" waits for the demo's new slice (owner, 2026-11-23: forget the demo for now); on the web it
            // sits at the Night area's far edge.
            Assert.AreEqual(TreeArea.Night, ledger.area);
            double priciest = 0;
            foreach (var u in config.upgrades)
                if (u != null && u.costResource == Resource.Power && u != ledger) priciest = System.Math.Max(priciest, u.baseCost);
            Assert.GreaterOrEqual(ledger.baseCost, priciest * 0.5, "a late Power sink, priced with the top of the ladder");
        }

        [Test]
        public void Newsletter_CountsTheLedgersLootAsKept()
        {
            var c = new NewsletterContext { Holding = new ResourceSet(1, 2, 3), Minions = 2, MinionsLastNight = 2 };
            c.Report = new NightReport(12, new ResourceSet(7, 2, 3), 5, 6, 0, 2, new ResourceSet(4, 0, 0), kept: 9);
            var summary = Summary(NewsletterWriter.Write(c, new RngStream(1)));
            StringAssert.Contains("Kept by the Ledger: 9\n", summary);
            StringAssert.Contains("Left in the yard at dawn: 2\n", summary);
            c.Report = new NightReport(12, new ResourceSet(7, 2, 3), 5, 6, 0, 2, new ResourceSet(4, 0, 0));
            StringAssert.DoesNotContain("Ledger", Summary(NewsletterWriter.Write(c, new RngStream(1))));
        }

        static string Summary(NewsletterIssue issue)
        {
            foreach (var s in issue.Sections) if (s.Heading == "Shift Summary") return s.Body;
            Assert.Fail("no Shift Summary");
            return null;
        }

        // ───────────────────────────── the sim ─────────────────────────────

        /// <param name="waitForAll">The player waits in overtime up to the cap (no clock-off rule), so what is compared
        /// is what the haulers can bring in, not when the player chooses to leave.</param>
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

        static readonly string[] Crew =
        {
            "Upgrade_SkeletonIntern", "Upgrade_SkeletonDigger", "Upgrade_SkeletonDigger_2", "Upgrade_SkeletonDigger_3",
            "Upgrade_SkeletonDigger_4", "Upgrade_SkeletonDigger_5", "Upgrade_ZombieHauler", "Upgrade_MorePlots", "Upgrade_MorePlots_2",
            // Two near grave districts full of plots (20 and 34 m out), so the diggers free more than one zombie can
            // keep up with, all within a round trip before the overtime cap.
            "Upgrade_District_WaitingList", "Upgrade_District_WaitingList_Plots_1", "Upgrade_District_WaitingList_Plots_2",
            "Upgrade_District_WaitingList_Plots_3", "Upgrade_District_WaitingList_Plots_4",
            "Upgrade_District_OverflowRows", "Upgrade_District_OverflowRows_Plots_1", "Upgrade_District_OverflowRows_Plots_2",
            "Upgrade_District_OverflowRows_Plots_3", "Upgrade_District_OverflowRows_Plots_4",
            "Upgrade_LongerNight", "Upgrade_LongerNight_2", "Upgrade_LongerNight_3",
        };

        /// <summary>
        /// Owner's playtest (2026-11-26): zombie haulers haul through all of overtime, whatever the gatherers' grace, so
        /// Overtime Pay no longer changes what the zombies bring in (it was: a longer grace hauled more).
        /// </summary>
        [Ignore("core loop rebuilt; pacing sim rebuilt later")]
        [Test]
        public void Sim_ZombiesHaulThroughOvertime_WhateverTheGrace()
        {
            var config = Config();
            var plain = Sim(config, 4, 1, waitForAll: true);
            Own(plain, config, Crew);
            plain.Run();
            var paid = Sim(config, 4, 1, waitForAll: true);
            Own(paid, config, Crew);
            Own(paid, config, "Upgrade_OvertimePay", "Upgrade_OvertimePay_2", "Upgrade_OvertimePay_3", "Upgrade_OvertimePay_4", "Upgrade_OvertimePay_5");
            paid.Run();
            UnityEngine.Debug.Log($"[OvertimeTests] 10 s grace: dug {plain.Results[0].GravesDug}, lost {plain.Results[0].LootLost}, earned {plain.Results[0].Earned.power}, overtime {plain.Results[0].OvertimeSeconds:0.0}; " +
                                  $"130 s: dug {paid.Results[0].GravesDug}, lost {paid.Results[0].LootLost}, earned {paid.Results[0].Earned.power}, overtime {paid.Results[0].OvertimeSeconds:0.0}");
            Assert.AreEqual(plain.Results[0].LootLost, paid.Results[0].LootLost, "the zombies haul the same with a 10 s or a 130 s grace");
            Assert.Greater(plain.Results[0].Earned.power, 0);
        }

        /// <summary>
        /// With the Ledger what is left lying is kept, not lost, and comes back the next night as loose loot to haul
        /// (the haulers' trips are the limit, so it competes with that night's own loot).
        /// </summary>
        [Ignore("core loop rebuilt; pacing sim rebuilt later")]
        [Test]
        public void Sim_LedgerCarriesLootIntoTheNextNight()
        {
            var config = Config();
            var plain = Sim(config, 5, 3);
            Own(plain, config, Crew);
            plain.Run();
            var ledger = Sim(config, 5, 3);
            Own(ledger, config, Crew);
            Own(ledger, config, "Upgrade_NightWatchmansLedger");
            ledger.Run();
            Assert.AreEqual(0, plain.Results[0].LootKept, "nothing is kept without the Ledger");
            Assert.Greater(ledger.Results[0].LootKept, 0, "the Ledger keeps what was left lying");
            Assert.Less(ledger.Results[0].LootLost, plain.Results[0].LootLost, "kept, not lost");
            int lostPlain = 0, lostLedger = 0;
            for (int n = 0; n < 3; n++) { lostPlain += plain.Results[n].LootLost; lostLedger += ledger.Results[n].LootLost; }
            Assert.Less(lostLedger, lostPlain, "over three nights the Ledger loses less");
            // Night 2 starts with night 1's kept loot lying in the yard, so more of it is still lying at clock-off.
            int unresolvedPlain = plain.Results[1].LootLost + plain.Results[1].LootKept;
            int unresolvedLedger = ledger.Results[1].LootLost + ledger.Results[1].LootKept;
            Assert.Greater(unresolvedLedger, unresolvedPlain, "yesterday's kept loot is back tonight");
        }
    }
}
