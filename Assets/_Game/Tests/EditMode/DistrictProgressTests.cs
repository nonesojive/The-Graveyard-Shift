using System.Collections.Generic;
using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Districts;
using GraveyardShift.Gameplay.Progression;
using NUnit.Framework;
using UnityEngine;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The district branch (owner, 2026-11-17): an unlock node opens a district with 3 plots, each plot node opens
    /// 3 more up to 15, and a tier node makes its graves a tier better.
    /// </summary>
    public class DistrictProgressTests
    {
        readonly List<Object> _made = new();
        DistrictDef _district;
        GraveTypeDef _shallow, _family;
        UpgradeService _svc;
        List<UpgradeDef> _nodes;
        UpgradeDef _open, _tier;
        UpgradeDef[] _plots;

        T Make<T>() where T : ScriptableObject { var o = ScriptableObject.CreateInstance<T>(); _made.Add(o); return o; }

        UpgradeDef Node(string name, DistrictUpgrade effect, int amount)
        {
            var n = Make<UpgradeDef>();
            n.name = name;
            n.maxLevel = 1;
            n.baseCost = 0;
            n.district = _district;
            n.districtEffect = effect;
            n.districtAmount = amount;
            return n;
        }

        [SetUp]
        public void SetUp()
        {
            _shallow = Make<GraveTypeDef>(); _shallow.tier = 0;
            _family = Make<GraveTypeDef>(); _family.tier = 2;
            _district = Make<DistrictDef>();
            _district.plotCount = 15;
            _district.graveTypes = new[] { new GraveTypeEntry { type = _shallow, weight = 1f }, new GraveTypeEntry { type = _family, weight = 1f } };
            _open = Node("Open", DistrictUpgrade.Unlock, 3);
            _plots = new UpgradeDef[5];
            for (int i = 0; i < _plots.Length; i++) _plots[i] = Node("Plots" + i, DistrictUpgrade.Plots, 3);
            _tier = Node("Tier", DistrictUpgrade.Tier, 1);
            _nodes = new List<UpgradeDef> { _open, _tier };
            _nodes.AddRange(_plots);
            _svc = new UpgradeService(new StatSheet(), new Wallet());
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var o in _made) Object.DestroyImmediate(o);
            _made.Clear();
        }

        [Test]
        public void Closed_UntilItsUnlockNodeIsOwned_ThenThreePlots()
        {
            var p = new DistrictProgress(_svc, _nodes);
            Assert.IsTrue(p.Governs(_district));
            Assert.IsFalse(p.IsUnlocked(_district));
            Assert.AreEqual(0, p.OpenPlots(_district));
            _svc.SetLevel(_plots[0], 1); // a plot node alone opens nothing
            Assert.AreEqual(0, p.OpenPlots(_district));
            _svc.SetLevel(_open, 1);
            Assert.IsTrue(p.IsUnlocked(_district));
            Assert.AreEqual(6, p.OpenPlots(_district));
        }

        [Test]
        public void EachPlotNode_OpensThreeMore_UpToItsPlotCount()
        {
            var p = new DistrictProgress(_svc, _nodes);
            _svc.SetLevel(_open, 1);
            int expected = 3;
            foreach (var n in _plots)
            {
                _svc.SetLevel(n, 1);
                expected = Mathf.Min(15, expected + 3);
                Assert.AreEqual(expected, p.OpenPlots(_district));
            }
            Assert.AreEqual(15, p.OpenPlots(_district), "never more than its plots");
        }

        [Test]
        public void TierNode_LetsBetterGravesIn_AndAnEarlyDistrictIsNeverEmpty()
        {
            var p = new DistrictProgress(_svc, _nodes);
            var types = new List<GraveTypeEntry>();
            DistrictProgress.Eligible(_district, 0, types);
            Assert.AreEqual(1, types.Count);
            Assert.AreSame(_shallow, types[0].type);
            _svc.SetLevel(_open, 1);
            _svc.SetLevel(_tier, 1);
            Assert.AreEqual(1, p.TierBonus(_district));
            DistrictProgress.Eligible(_district, 1 + p.TierBonus(_district), types);
            Assert.AreEqual(2, types.Count, "global tier 1 + the district's tier node reaches the family plot");

            var onlyFamily = Make<DistrictDef>();
            onlyFamily.graveTypes = new[] { new GraveTypeEntry { type = _family, weight = 1f } };
            DistrictProgress.Eligible(onlyFamily, 0, types);
            Assert.AreEqual(1, types.Count, "falls back to its lowest tier rather than spawning nothing");
        }
    }
}
