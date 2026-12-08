using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Progression;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// Your Apprenticeship (owner, 2026-11-22): the tree's centre node. Its price is exactly what is held of all three
    /// resources (zero of one is fine), so buying it always leaves zero of everything, and it zeroes lifetime earnings
    /// too; it has no effect; while it is the only buyable node every other node is locked.
    /// </summary>
    public class ApprenticeshipTests
    {
        UpgradeDef _app, _other;

        [SetUp]
        public void SetUp()
        {
            _app = ScriptableObject.CreateInstance<UpgradeDef>();
            _app.name = "Upgrade_TestApprenticeship";
            _app.maxLevel = 1;
            _app.costsEverythingHeld = true;
            _other = ScriptableObject.CreateInstance<UpgradeDef>();
            _other.name = "Upgrade_TestOther";
            _other.maxLevel = 1;
            _other.costResource = Resource.Power;
            _other.baseCost = 1;
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_app);
            Object.DestroyImmediate(_other);
        }

        static Wallet Holding(double power, double metal, double wood)
        {
            var w = new Wallet();
            w.Add(Resource.Power, power);
            w.Add(Resource.Metal, metal);
            w.Add(Resource.Wood, wood);
            return w;
        }

        [Test]
        public void Price_IsExactlyWhatIsHeld_AndBuyingLeavesZeroOfEverything()
        {
            var w = Holding(3, 2, 0); // no Wood at all: still fine
            var svc = new UpgradeService(new StatSheet(), w) { OnlyBuyable = _app }; // the lesson
            var price = svc.PriceOf(_app);
            Assert.AreEqual(3.0, price.power);
            Assert.AreEqual(2.0, price.metal);
            Assert.AreEqual(0.0, price.wood);
            Assert.AreEqual(PurchaseCheck.Ok, svc.Check(_app));
            Assert.AreEqual(NodeState.Affordable, UpgradeTree.StateOf(_app, svc));
            int bought = 0;
            svc.Purchased += (d, l) => { if (d == _app && l == 1) bought++; };
            Assert.IsTrue(svc.TryPurchase(_app));
            Assert.AreEqual(1, bought, "Purchased once");
            Assert.AreEqual(1, svc.LevelOf(_app));
            for (int i = 0; i < ResourceSet.Count; i++)
            {
                Assert.AreEqual(0.0, w.Get((Resource)i), $"{(Resource)i} held");
                Assert.AreEqual(0.0, w.LifetimeEarned((Resource)i), $"{(Resource)i} lifetime");
                Assert.AreEqual(0.0, w.EarnedThisNight[(Resource)i], $"{(Resource)i} tonight");
            }
            Assert.AreEqual(PurchaseCheck.MaxLevel, svc.Check(_app), "bought once");
            Assert.IsFalse(svc.TryPurchase(_app));
        }

        [Test]
        public void Price_WithMoreOrLessThanPlanned_AlwaysEndsOnZero()
        {
            foreach (var (p, m, wd) in new[] { (0.0, 0.0, 0.0), (1.0, 0.0, 0.0), (40.0, 17.0, 9.0), (1e6, 3.5, 2.0) })
            {
                var w = Holding(p, m, wd);
                var svc = new UpgradeService(new StatSheet(), w) { OnlyBuyable = _app };
                var price = svc.PriceOf(_app);
                Assert.AreEqual(w.Current.power, price.power);
                Assert.AreEqual(w.Current.metal, price.metal);
                Assert.AreEqual(w.Current.wood, price.wood);
                Assert.IsTrue(svc.TryPurchase(_app), $"{p}/{m}/{wd}: buyable");
                Assert.AreEqual(0.0, w.Get(Resource.Power) + w.Get(Resource.Metal) + w.Get(Resource.Wood), $"{p}/{m}/{wd}: zero held");
                Assert.AreEqual(0.0, w.LifetimeEarned(Resource.Power) + w.LifetimeEarned(Resource.Metal) + w.LifetimeEarned(Resource.Wood), $"{p}/{m}/{wd}: zero lifetime");
            }
        }

        /// <summary>
        /// Review fix: outside the lesson (OnlyBuyable not it) the node is Locked, so a buy-everything or greedy loop on a
        /// service that has not been granted it never takes it and never empties the wallet.
        /// </summary>
        [Test]
        public void OutsideTheLesson_ItIsLocked_AndAGreedyBuyNeverTouchesIt()
        {
            var w = Holding(100, 100, 100);
            var svc = new UpgradeService(new StatSheet(), w);
            Assert.AreEqual(PurchaseCheck.Locked, svc.Check(_app));
            Assert.AreEqual(NodeState.Locked, UpgradeTree.StateOf(_app, svc));
            int bought = 0;
            for (bool any = true; any;)
            {
                any = false;
                foreach (var u in new[] { _app, _other })
                    if (svc.TryPurchase(u)) { any = true; bought++; }
            }
            Assert.AreEqual(1, bought, "only the other node");
            Assert.AreEqual(0, svc.LevelOf(_app));
            Assert.AreEqual(99.0, w.Get(Resource.Power), "the wallet was never emptied");
            Assert.AreEqual(100.0, w.LifetimeEarned(Resource.Power));
            svc.OnlyBuyable = _other;
            Assert.AreEqual(PurchaseCheck.Locked, svc.Check(_app), "nor while another node is the only buyable one");
        }

        /// <summary>The real content: a fresh, ungranted service buying everything it can never takes Your Apprenticeship.</summary>
        [Test]
        public void Content_GreedyBuyOnAFreshService_NeverTakesIt()
        {
            var config = Config();
            foreach (var edition in new[] { EditionKind.Full, EditionKind.Demo })
            {
                var w = new Wallet();
                foreach (Resource r in System.Enum.GetValues(typeof(Resource))) w.Add(r, 1e15);
                var svc = new UpgradeService(new StatSheet(), w, EditionCap.For(edition, config));
                for (bool any = true; any;)
                {
                    any = false;
                    foreach (var u in config.upgrades) if (u != null && svc.TryPurchase(u)) any = true;
                }
                Assert.AreEqual(0, svc.LevelOf(config.Apprenticeship), $"{edition}: never bought");
                Assert.AreEqual(1e15, w.LifetimeEarned(Resource.Power), $"{edition}: lifetime untouched");
            }
        }

        [Test]
        public void OtherNodes_PriceInTheirOwnResource()
        {
            var svc = new UpgradeService(new StatSheet(), Holding(10, 10, 10));
            var price = svc.PriceOf(_other);
            Assert.AreEqual(1.0, price.power);
            Assert.AreEqual(0.0, price.metal);
            Assert.AreEqual(0.0, price.wood);
        }

        [Test]
        public void OnlyBuyable_LocksEveryOtherNode_UntilCleared()
        {
            var w = Holding(100, 0, 0);
            var svc = new UpgradeService(new StatSheet(), w) { OnlyBuyable = _app };
            Assert.AreEqual(PurchaseCheck.Locked, svc.Check(_other));
            Assert.AreEqual(NodeState.Locked, UpgradeTree.StateOf(_other, svc), "shown, dimmed");
            Assert.IsFalse(svc.TryPurchase(_other));
            Assert.AreEqual(100.0, w.Get(Resource.Power), "nothing spent");
            Assert.AreEqual(NodeState.Affordable, UpgradeTree.StateOf(_app, svc));
            Assert.IsTrue(svc.TryPurchase(_app));
            Assert.AreEqual(PurchaseCheck.MaxLevel, svc.Check(_app), "an owned node stays Maxed under the lock");
            w.Add(Resource.Power, 5);
            Assert.AreEqual(PurchaseCheck.Locked, svc.Check(_other), "still locked while set");
            svc.OnlyBuyable = null;
            Assert.AreEqual(PurchaseCheck.Ok, svc.Check(_other));
            Assert.IsTrue(svc.TryPurchase(_other));
        }

        // ───────────────────────────── the real content ─────────────────────────────

        static GameConfig Config()
        {
            var c = AssetDatabase.LoadAssetAtPath<GameConfig>("Assets/_Game/Data/GameConfig.asset");
            Assert.IsNotNull(c, "GameConfig missing: run Graveyard Shift/Create Default Content");
            return c;
        }

        [Test]
        public void Content_HasYourApprenticeship_AtTheCentre_WithNoEffect_InBothEditions()
        {
            var config = Config();
            var app = config.Apprenticeship;
            Assert.IsNotNull(app, "the tree has Your Apprenticeship");
            Assert.AreEqual("Upgrade_Apprenticeship", app.Id);
            Assert.AreEqual("Your Apprenticeship", app.displayName);
            Assert.AreEqual(1, app.maxLevel);
            Assert.AreEqual(Vector2.zero, app.treePosition, "where the seal was");
            Assert.IsEmpty(app.prerequisites);
            Assert.IsEmpty(app.modifiersPerLevel, "no stat effect");
            Assert.IsNotEmpty(app.description);
            foreach (char c in app.description + app.displayName) Assert.Less(c, 128, "ASCII");
            int count = 0;
            foreach (var u in config.upgrades) if (u != null && u.costsEverythingHeld) count++;
            Assert.AreEqual(1, count, "exactly one node costs everything held");
            Assert.IsTrue(EditionCap.For(EditionKind.Demo, config).Allows(app), "in the demo");
            Assert.AreEqual(1, EditionCap.For(EditionKind.Demo, config).Depth(app));
        }

        [Test]
        public void Content_TheFiveRootsStayRoots()
        {
            // The web (core-loop rebuild, 2026-12-04): five powers area roots and the Land area's root (Open Potter's Field) link to the centre, none with a hard requirement;
            // Your Apprenticeship has no links of its own (always open). The first promotion seal also links to the
            // centre, but it is a seal (it needs the centre and the marks), not an area root.
            var config = Config();
            var app = config.Apprenticeship;
            Assert.IsEmpty(app.links);
            var roots = new System.Collections.Generic.List<string>();
            foreach (var u in config.upgrades)
                if (u != null && u != app && !u.isPromotion && System.Array.IndexOf(u.links, app) >= 0)
                {
                    roots.Add(u.name);
                    // Raise Dead is a root that waits for the first graveyard district (the map, piece 4); no other root needs anything.
                    if (u.name == "Upgrade_RaiseDead") CollectionAssert.AreEqual(new[] { "Upgrade_OpenPottersField" }, System.Array.ConvertAll(u.prerequisites, p => p.upgrade.name));
                    else Assert.IsEmpty(u.prerequisites, u.name);
                }
            Assert.AreEqual(6, roots.Count, string.Join(", ", roots)); // the five powers areas and the Land area (Open Potter's Field)
        }

        [Test]
        public void Sim_OwnsItFromTheStart()
        {
            var config = Config();
            foreach (var edition in new[] { EditionKind.Full, EditionKind.Demo })
            {
                var s = ProgressionSim.Settings.Default;
                s.seed = 1;
                s.nights = 1;
                s.edition = edition;
                var sim = new ProgressionSim(config, s);
                Assert.AreEqual(1, sim.Upgrades.LevelOf(config.Apprenticeship), $"{edition}: owned before Night 1");
                sim.Run();
                CollectionAssert.DoesNotContain(sim.Results[0].Bought, config.Apprenticeship.displayName, "never bought in the sim");
            }
        }
    }
}
