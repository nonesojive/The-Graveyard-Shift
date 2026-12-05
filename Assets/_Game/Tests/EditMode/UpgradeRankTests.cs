using System.Collections.Generic;
using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Localization;
using GraveyardShift.Core.Orders;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Progression;
using NUnit.Framework;
using UnityEngine;

namespace GraveyardShift.Tests
{
    /// <summary>The rank gate and the promotion seals (core loop rebuild): a node can need a rank, a seal buys the next rank for free.</summary>
    public class UpgradeRankTests
    {
        UpgradeService _svc;
        Wallet _wallet;
        Promotions _promo;
        readonly List<UpgradeDef> _made = new();

        [SetUp]
        public void SetUp()
        {
            _wallet = new Wallet();
            _wallet.Add(Resource.Power, 100000);
            _promo = new Promotions();
            _svc = new UpgradeService(new StatSheet(), _wallet, null, _promo);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var d in _made) Object.DestroyImmediate(d);
            _made.Clear();
        }

        UpgradeDef Make(string name, int rank = 0, bool seal = false)
        {
            var d = ScriptableObject.CreateInstance<UpgradeDef>();
            d.name = name;
            d.displayName = name;
            d.maxLevel = 1;
            d.baseCost = seal ? 0 : 1;
            d.costGrowth = 1f;
            d.rank = rank;
            d.isPromotion = seal;
            _made.Add(d);
            return d;
        }

        static void Link(UpgradeDef a, UpgradeDef b)
        {
            a.links = new List<UpgradeDef>(a.links ?? System.Array.Empty<UpgradeDef>()) { b }.ToArray();
            b.links = new List<UpgradeDef>(b.links ?? System.Array.Empty<UpgradeDef>()) { a }.ToArray();
        }

        void Marks(int n) { for (int i = 0; i < n; i++) _promo.AddMark(); }

        [Test]
        public void RankedNode_LockedBelowItsRank_OpenAtIt()
        {
            var root = Make("Root"); var ranked = Make("Ranked", 1);
            Link(root, ranked);
            _svc.SetLevel(root, 1);
            Assert.AreEqual(PurchaseCheck.NeedsRank, _svc.Check(ranked));
            Marks(3); _promo.Promote();
            Assert.AreEqual(PurchaseCheck.Ok, _svc.Check(ranked));
        }

        [Test]
        public void SealForRank1_NeedsThreeMarks()
        {
            var seal = Make("Seal1", 1, true);
            Marks(2);
            Assert.AreEqual(PurchaseCheck.NeedsRank, _svc.Check(seal));
            Marks(1);
            Assert.AreEqual(PurchaseCheck.Ok, _svc.Check(seal));
        }

        [Test]
        public void SealForRank2_LockedAtRank0_EvenWithMarks()
        {
            var seal = Make("Seal2", 2, true);
            Marks(9);
            Assert.AreEqual(PurchaseCheck.NeedsRank, _svc.Check(seal));
        }

        [Test]
        public void BuyingTheSeal_Promotes_AndResetsMarks()
        {
            var seal = Make("Seal1", 1, true);
            Marks(3);
            Assert.IsTrue(_svc.TryPurchase(seal));
            Assert.AreEqual(1, _promo.Rank);
            Assert.AreEqual(0, _promo.Marks);
            Assert.AreEqual(1, _svc.LevelOf(seal));
        }

        [Test]
        public void Seal_IsFree()
        {
            var seal = Make("Seal1", 1, true);
            var poor = new Wallet();
            var svc = new UpgradeService(new StatSheet(), poor, null, _promo);
            Marks(3);
            Assert.AreEqual(PurchaseCheck.Ok, svc.Check(seal));
            Assert.IsTrue(svc.TryPurchase(seal));
            Assert.AreEqual(0.0, poor.Current[Resource.Power]);
        }

        [Test]
        public void NoPromotions_NoGate()
        {
            var svc = new UpgradeService(new StatSheet(), _wallet);
            Assert.IsNull(svc.Promotions);
            Assert.AreEqual(PurchaseCheck.Ok, svc.Check(Make("Deep", 3)));
        }

        [Test]
        public void StateOf_NeedsRank_WithAnOwnedLink_IsLocked()
        {
            var root = Make("Root"); var ranked = Make("Ranked", 2);
            Link(root, ranked);
            _svc.SetLevel(root, 1);
            Assert.AreEqual(NodeState.Locked, UpgradeTree.StateOf(ranked, _svc));
        }

        [Test]
        public void Requirement_NamesTheGate()
        {
            GraveyardShift.Core.Localization.Loc.SetLanguage(GraveyardShift.Core.Localization.Languages.English);
            var root = Make("Root"); var ranked = Make("Ranked", 1); Link(root, ranked);
            _svc.SetLevel(root, 1);
            // A node one rank ahead: needs the rank before it is named by the rank it asks for.
            Assert.AreEqual(Loc.Format("tree.needs_rank", ("rank", Loc.Get("rank.1.name"))), UpgradeTree.Requirement(ranked, _svc));

            // A seal one rank ahead (rank 1 at rank 0) is held back by marks: the marks line, with the count so far.
            var seal1 = Make("Seal1", 1, true);
            Marks(2);
            Assert.AreEqual(Loc.Format("tree.needs_marks", ("have", 2), ("need", 3)), UpgradeTree.Requirement(seal1, _svc));

            // A seal two ranks ahead is held back by the rank in between, whatever the marks.
            var seal2 = Make("Seal2", 2, true);
            Marks(9);
            Assert.AreEqual(Loc.Format("tree.needs_rank", ("rank", Loc.Get("rank.1.name"))), UpgradeTree.Requirement(seal2, _svc));
        }

        /// <summary>Check looks at prerequisites before the rank, so the line names the same gate (review leftover, Task 10).</summary>
        [Test]
        public void Requirement_PrerequisiteComesBeforeRank_LikeCheck()
        {
            var need = Make("Digger"); var both = Make("Both", 2);
            Link(need, both);
            both.prerequisites = new[] { new UpgradePrerequisite { upgrade = need, minLevel = 1 } };
            Assert.AreEqual(PurchaseCheck.Locked, _svc.Check(both), "Check puts the missing prerequisite first");
            Assert.AreEqual("Needs Digger", UpgradeTree.Requirement(both, _svc));
            _svc.SetLevel(need, 1);
            Assert.AreEqual(PurchaseCheck.NeedsRank, _svc.Check(both));
            StringAssert.StartsWith(Loc.Get("tree.needs_rank").Split('{')[0], UpgradeTree.Requirement(both, _svc), "the rank once the prerequisite is owned");
        }

        /// <summary>A seal for a rank already reached can never be earned: no "meet N orders" line (review leftover, Task 10).</summary>
        [Test]
        public void Requirement_SealAtOrBelowTheCurrentRank_HasNoLine()
        {
            var seal1 = Make("Seal1", 1, true); var seal2 = Make("Seal2", 2, true);
            Marks(3); _promo.Promote();
            Marks(3); _promo.Promote(); // rank 2
            Assert.AreEqual("", UpgradeTree.Requirement(seal1, _svc), "below the rank");
            Assert.AreEqual("", UpgradeTree.Requirement(seal2, _svc), "at the rank");
        }
    }
}
