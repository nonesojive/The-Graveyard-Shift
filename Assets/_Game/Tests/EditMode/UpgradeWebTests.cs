using System.Collections.Generic;
using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Progression;
using NUnit.Framework;
using UnityEngine;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The web rule (tree revamp, 2026-11-23): a node opens when every hard prerequisite is owned AND any node it is
    /// linked to is owned. Links are written on both ends.
    /// </summary>
    public class UpgradeWebTests
    {
        UpgradeService _svc;
        Wallet _wallet;
        readonly List<UpgradeDef> _made = new();

        [SetUp]
        public void SetUp()
        {
            _wallet = new Wallet();
            _wallet.Add(Resource.Power, 100000);
            _svc = new UpgradeService(new StatSheet(), _wallet);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var d in _made) Object.DestroyImmediate(d);
            _made.Clear();
        }

        UpgradeDef Make(string name, string family = "")
        {
            var d = ScriptableObject.CreateInstance<UpgradeDef>();
            d.name = name;
            d.displayName = name;
            d.maxLevel = 1;
            d.baseCost = 1;
            d.costGrowth = 1f;
            d.family = family;
            _made.Add(d);
            return d;
        }

        static void Link(UpgradeDef a, UpgradeDef b)
        {
            a.links = Append(a.links, b);
            b.links = Append(b.links, a);
        }

        static UpgradeDef[] Append(UpgradeDef[] list, UpgradeDef d)
        {
            var l = new List<UpgradeDef>(list ?? System.Array.Empty<UpgradeDef>()) { d };
            return l.ToArray();
        }

        static void Needs(UpgradeDef d, params UpgradeDef[] hard)
        {
            d.prerequisites = new UpgradePrerequisite[hard.Length];
            for (int i = 0; i < hard.Length; i++) d.prerequisites[i] = new UpgradePrerequisite { upgrade = hard[i], minLevel = 1 };
        }

        [Test]
        public void LinkedToOwned_IsBuyable()
        {
            var a = Make("A"); var b = Make("B");
            Link(a, b);
            _svc.SetLevel(a, 1);
            Assert.AreEqual(PurchaseCheck.Ok, _svc.Check(b));
        }

        [Test]
        public void LinkToTheCentre_OpensEvenUnowned()
        {
            // The centre has no links of its own; a root linked to it shows (locked only by OnlyBuyable in the onboarding).
            var centre = Make("Centre"); var root = Make("Root");
            root.links = new[] { centre };
            Assert.AreEqual(PurchaseCheck.Ok, _svc.Check(root));
            _svc.OnlyBuyable = centre;
            Assert.AreEqual(NodeState.Locked, UpgradeTree.StateOf(root, _svc));
        }

        [Test]
        public void NoOwnedLink_IsLocked()
        {
            var a = Make("A"); var b = Make("B");
            Link(a, b);
            Assert.AreEqual(PurchaseCheck.Locked, _svc.Check(b));
        }

        [Test]
        public void HardMissing_EvenWithOwnedLink_IsLocked()
        {
            var a = Make("A"); var b = Make("B"); var hub = Make("Hub");
            Link(a, b);
            Needs(b, hub);
            _svc.SetLevel(a, 1);
            Assert.AreEqual(PurchaseCheck.Locked, _svc.Check(b));
            Assert.AreEqual(NodeState.Locked, UpgradeTree.StateOf(b, _svc));
            Assert.AreEqual("Needs Hub", UpgradeTree.Requirement(b, _svc));
        }

        [Test]
        public void HardMet_NoOwnedLink_IsLocked()
        {
            var a = Make("A"); var b = Make("B"); var hub = Make("Hub");
            Link(a, b);
            Needs(b, hub);
            _svc.SetLevel(hub, 1);
            Assert.AreEqual(PurchaseCheck.Locked, _svc.Check(b));
        }

        [Test]
        public void LinksWorkBothWays()
        {
            var a = Make("A"); var b = Make("B"); var root = Make("Root");
            Link(root, a); Link(root, b); Link(a, b);
            _svc.SetLevel(root, 1);
            _svc.SetLevel(b, 1);
            Assert.AreEqual(PurchaseCheck.Ok, _svc.Check(a), "owning B opens A");
            _svc.SetLevel(b, 0);
            _svc.SetLevel(a, 1);
            Assert.AreEqual(PurchaseCheck.Ok, _svc.Check(b), "owning A opens B");
        }

        [Test]
        public void Owned_NodeOpensNeighbours_WhateverItsFamilyOrder()
        {
            // An old save owning Bone Appetit III but not II: III still counts as owned and opens its neighbours.
            var x1 = Make("X1", "X"); var x2 = Make("X2", "X"); var x3 = Make("X3", "X");
            Link(x1, x2); Link(x2, x3);
            _svc.SetLevel(x3, 1);
            Assert.AreEqual(NodeState.Maxed, UpgradeTree.StateOf(x3, _svc));
            Assert.AreEqual(PurchaseCheck.Ok, _svc.Check(x2));
            Assert.AreEqual(NodeState.Mystery, UpgradeTree.StateOf(x1, _svc));
        }

        [Test]
        public void OnlyBuyable_StillLocksEverythingElse()
        {
            var a = Make("A"); var b = Make("B"); var centre = Make("Centre");
            Link(a, b);
            _svc.SetLevel(a, 1);
            _svc.OnlyBuyable = centre;
            Assert.AreEqual(PurchaseCheck.Locked, _svc.Check(b));
        }

        [Test]
        public void MysteryAndHidden()
        {
            var a = Make("A"); var b = Make("B"); var c = Make("C"); var d = Make("D");
            Link(a, b); Link(b, c); Link(c, d);
            _svc.SetLevel(a, 1);
            Assert.AreEqual(NodeState.Affordable, UpgradeTree.StateOf(b, _svc));
            Assert.AreEqual(NodeState.Mystery, UpgradeTree.StateOf(c, _svc), "one link past a visible node");
            Assert.AreEqual(NodeState.Hidden, UpgradeTree.StateOf(d, _svc), "two links past");
        }

        [Test]
        public void YardRequirement_ReadsAsTheYardFull()
        {
            var plots2 = Make("Upgrade_MorePlots_2"); plots2.displayName = "More Plots II";
            var records1 = Make("Upgrade_NewGraveTypes"); records1.displayName = "Deeper Records I";
            var open = Make("Open"); var a = Make("A");
            Link(a, open);
            Needs(open, plots2, records1);
            _svc.SetLevel(a, 1);
            Assert.AreEqual("Needs the yard full: More Plots II and Deeper Records I", UpgradeTree.Requirement(open, _svc));
            _svc.SetLevel(plots2, 1);
            Assert.AreEqual("Needs Deeper Records I", UpgradeTree.Requirement(open, _svc));
        }

        [Test]
        public void FamilyCount_CountsOwnedInFamily()
        {
            var x1 = Make("X1", "X"); var x2 = Make("X2", "X"); var x3 = Make("X3", "X"); var y = Make("Y", "Y");
            _svc.SetLevel(x2, 1);
            var all = new[] { x1, x2, x3, y };
            Assert.AreEqual((1, 3), UpgradeTree.FamilyCount(x1, _svc, all));
            Assert.AreEqual((0, 1), UpgradeTree.FamilyCount(y, _svc, all));
        }
    }
}
