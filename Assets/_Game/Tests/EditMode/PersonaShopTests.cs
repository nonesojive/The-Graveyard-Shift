using System.Collections.Generic;
using System.Linq;
using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Progression;
using NUnit.Framework;
using UnityEngine;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// Persona playtests (Task 3): each profile shop policy picks differently (PersonaShop, shared by the real-game bot
    /// and the sim), and the sim's persona mode follows the shop and clock-off policies.
    /// </summary>
    public class PersonaShopTests
    {
        readonly List<Object> _made = new();

        [TearDown]
        public void Clean()
        {
            foreach (var o in _made) Object.DestroyImmediate(o);
            _made.Clear();
        }

        UpgradeDef Node(string id, UpgradeBranch branch, double cost, StatId stat = StatId.NightLength, float value = 1f, Resource res = Resource.Power)
        {
            var u = ScriptableObject.CreateInstance<UpgradeDef>();
            u.name = id;
            u.displayName = id;
            u.branch = branch;
            u.maxLevel = 1;
            u.baseCost = cost;
            u.costGrowth = 1f;
            u.costResource = res;
            u.modifiersPerLevel = new[] { new StatModifierSpec { stat = stat, op = StatOp.Add, valuePerLevel = value } };
            _made.Add(u);
            return u;
        }

        sealed class Shop
        {
            public readonly StatSheet Stats = new();
            public readonly Wallet Wallet = new();
            public readonly UpgradeService Svc;
            public readonly List<UpgradeDef> Nodes = new();
            public Shop(double power) { Stats.SetBase(StatId.NightLength, 46); Svc = new UpgradeService(Stats, Wallet); Wallet.Add(Resource.Power, power); }
            public UpgradeDef Pick(PersonaShop p, int dry = 0) => p.Pick(Nodes, Svc, Wallet, Stats, dry, 1, out _);
        }

        Shop Standard(double power)
        {
            var s = new Shop(power);
            s.Nodes.Add(Node("Minion", UpgradeBranch.Minions, 8, StatId.MinionInterns, 1));
            s.Nodes.Add(Node("Tool", UpgradeBranch.Tools, 3));
            s.Nodes.Add(Node("Night", UpgradeBranch.Night, 5));
            s.Nodes.Add(Node("Plots", UpgradeBranch.Graveyard, 4));
            return s;
        }

        [Test]
        public void Cheapest_BuysTheCheapest()
        {
            Assert.AreEqual("Tool", Standard(10).Pick(new PersonaShop("cheapest", null, 1)).Id);
        }

        [Test]
        public void BranchPriority_FollowsTheProfilesOrder()
        {
            Assert.AreEqual("Night", Standard(10).Pick(new PersonaShop("branchPriority", new[] { "night", "tools" }, 1)).Id);
            Assert.AreEqual("Plots", Standard(10).Pick(new PersonaShop("branchPriority", new[] { "graveyard" }, 1)).Id);
        }

        [Test]
        public void HelpersFirst_BuysMinionsFirst_ThenTheProfilesOrder()
        {
            Assert.AreEqual("Minion", Standard(10).Pick(new PersonaShop("helpersFirst", new[] { "night" }, 1)).Id, "the dearer helper over a cheap tool");
            // Can't afford the helper: the profile's order (night) beats the cheaper tool.
            Assert.AreEqual("Night", Standard(6).Pick(new PersonaShop("helpersFirst", new[] { "night", "tools" }, 1)).Id);
        }

        [Test]
        public void HandsFirst_BuysHandsOnUpgradesAndHelpersLast()
        {
            Assert.AreEqual("Night", Standard(10).Pick(new PersonaShop("handsFirst", new[] { "night", "tools" }, 1)).Id, "hands-on, in the profile's order");
            Assert.AreEqual("Tool", Standard(10).Pick(new PersonaShop("handsFirst", null, 1)).Id, "hands-on, cheapest with no order");
            var s = new Shop(10);
            s.Nodes.Add(Node("Minion", UpgradeBranch.Minions, 3, StatId.MinionInterns, 1));
            s.Nodes.Add(Node("Plots", UpgradeBranch.Graveyard, 8));
            Assert.AreEqual("Plots", s.Pick(new PersonaShop("handsFirst", null, 1)).Id, "helpers last, even when cheaper");
        }

        [Test]
        public void SaveForBig_SavesForTheBestValue_ThenGivesInAfterTwoDryDays()
        {
            var s = new Shop(10);
            s.Wallet.BeginNight(); // lifetime 10 Power over 1 night = 10 a night of income
            s.Nodes.Add(Node("Big", UpgradeBranch.Minions, 20, StatId.MinionInterns, 1)); // a first helper: big value
            s.Nodes.Add(Node("Small", UpgradeBranch.Night, 5, StatId.NightLength, 1));    // +1 s on 46: tiny value
            var shop = new PersonaShop("saveForBig", null, 1);
            Assert.IsNull(s.Pick(shop, dry: 0), "saves for the helper rather than buy the tiny one");
            shop.Pick(s.Nodes, s.Svc, s.Wallet, s.Stats, 0, 1, out var why);
            StringAssert.Contains("saving for Big", why);
            Assert.AreEqual("Small", s.Pick(shop, dry: PersonaShop.MaxDryDays)?.Id, "two dry days: buys the best affordable step");
            s.Wallet.Add(Resource.Power, 15);
            Assert.AreEqual("Big", s.Pick(shop, dry: 0)?.Id, "buys the target once affordable");
        }

        [Test]
        public void SaveForBig_GivesInForOnePurchaseOnly()
        {
            var s = new Shop(100);
            s.Wallet.BeginNight();
            s.Nodes.Add(Node("Big", UpgradeBranch.Minions, 1000, StatId.MinionInterns, 1));
            s.Nodes.Add(Node("SmallA", UpgradeBranch.Night, 5, StatId.NightLength, 1));
            s.Nodes.Add(Node("SmallB", UpgradeBranch.Graveyard, 6, StatId.NightLength, 1));
            var shop = new PersonaShop("saveForBig", null, 1);
            var first = s.Pick(shop, dry: PersonaShop.MaxDryDays);
            Assert.IsNotNull(first, "two dry days: gives in");
            s.Svc.TryPurchase(first);
            Assert.IsNull(s.Pick(shop, dry: PersonaShop.MaxDryDays), "then back to saving for the rest of the day");
        }

        [Test]
        public void Random_NeverStopsBeforeTheFirstBuyAfterADryDay()
        {
            for (int seed = 0; seed < 50; seed++)
            {
                var shop = new PersonaShop("random", null, seed);
                Assert.IsNotNull(Standard(100).Pick(shop, dry: 1), $"seed {seed}: the day's first pick after a dry day");
                Assert.IsFalse(shop.LastWasRandomStop);
            }
            int stops = 0;
            for (int seed = 0; seed < 50; seed++)
            {
                var shop = new PersonaShop("random", null, seed);
                if (Standard(100).Pick(shop, dry: 0) == null) { stops++; Assert.IsTrue(shop.LastWasRandomStop); }
            }
            Assert.Greater(stops, 0, "after a day with a purchase it may still stop at once");
        }

        [Test]
        public void Random_IsSeeded()
        {
            string Run(int seed)
            {
                var shop = new PersonaShop("random", null, seed);
                var s = Standard(100);
                return string.Join(",", Enumerable.Range(0, 12).Select(_ => s.Pick(shop)?.Id ?? "-"));
            }
            Assert.AreEqual(Run(4), Run(4));
            Assert.AreNotEqual(Run(4), Run(9));
        }

        // ── the sim's persona mode ──

        static GameConfig Config()
        {
            var c = UnityEditor.AssetDatabase.LoadAssetAtPath<GameConfig>("Assets/_Game/Data/GameConfig.asset");
            Assert.IsNotNull(c, "GameConfig missing");
            return c;
        }

        static ProgressionSim RunSim(GameConfig config, string shop, string[] order, string overtime, int nights, float skill = 0.8f, float waste = 0f)
        {
            var s = PersonaSim.Settings(true, nights, 1, overtime, skill, waste);
            s.shopPicker = PersonaSim.Picker(new PersonaShop(shop, order, 1), config);
            var sim = new ProgressionSim(config, s);
            sim.Run();
            return sim;
        }

        static int FirstNight(ProgressionSim sim, System.Func<string, bool> match)
        {
            foreach (var r in sim.Results) if (r.BoughtIds.Any(match)) return r.Night;
            return int.MaxValue;
        }

        [Test]
        public void Sim_HelpersFirstHiresNoLaterThanCheapest_AndShopsDifferently()
        {
            var config = Config();
            var helpers = RunSim(config, "helpersFirst", new[] { "minions" }, "haulThenLeave", 8);
            var cheap = RunSim(config, "cheapest", null, "haulThenLeave", 8);
            // Raise Dead waits for Open Potter's Field (the map), which the cheapest shopper also buys first on a price tie, so
            // the minion-first and cheapest shoppers now buy alike: the shopping policy is told apart from the hands-on one.
            var hands = RunSim(config, "handsFirst", null, "haulThenLeave", 8);
            bool Minion(string id) => config.upgrades.Any(u => u != null && u.name == id && PersonaShop.BranchOf(u) == "minions");
            Assert.LessOrEqual(FirstNight(helpers, Minion), FirstNight(cheap, Minion));
            Assert.AreNotEqual(string.Join(" ", helpers.Results.SelectMany(r => r.BoughtIds)), string.Join(" ", hands.Results.SelectMany(r => r.BoughtIds)));
        }

        [Ignore("core loop rebuilt; pacing sim rebuilt later")]
        [Test]
        public void Sim_ClockOffPoliciesOrderTheOvertime()
        {
            var config = Config();
            float Overtime(string policy) => RunSim(config, "cheapest", null, policy, 15).Results.Sum(r => r.OvertimeSeconds);
            float leave = Overtime("leaveAtTimer"), haul = Overtime("haulThenLeave"), stay = Overtime("stayToCap");
            Assert.LessOrEqual(leave, haul, "leaving at the timer never waits longer than the trickle rule");
            Assert.LessOrEqual(haul, stay, "the trickle rule never waits longer than staying to the cap");
            Assert.Less(leave, stay);
        }

        [Test]
        public void Sim_SkillAndWasteLowerTheWorkersEfficiency()
        {
            var careful = PersonaSim.Settings(true, 5, 1, "leaveAtTimer", 0.25f, 22f);
            var sharp = PersonaSim.Settings(true, 5, 1, "leaveAtTimer", 1f, 0f);
            Assert.Less(careful.efficiency, sharp.efficiency);
            Assert.AreEqual(ProgressionSim.Settings.Default.efficiency, PersonaSim.Settings(true, 5, 1, "x", 0.8f, 0f).efficiency, 1e-4f);
        }
    }
}
