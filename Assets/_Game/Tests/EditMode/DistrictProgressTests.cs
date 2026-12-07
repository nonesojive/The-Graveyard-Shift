using System.Collections.Generic;
using System.IO;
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
    /// The district branch (map spec, Task 4): an Open node opens a district with its first plots, More Plots nodes open more
    /// up to its plotCount, More Trees / Richer Veins open more nodes, and Older Dead lifts its grave to liftedGrave.
    /// </summary>
    public class DistrictProgressTests
    {
        readonly List<Object> _made = new();
        DistrictDef _district, _noLift, _forest;
        GraveTypeDef _shallow, _plain;
        UpgradeService _svc;
        List<UpgradeDef> _nodes;
        UpgradeDef _open, _tier, _forestOpen, _forestMore, _noLiftOpen, _noLiftTier;
        UpgradeDef[] _plots;

        T Make<T>() where T : ScriptableObject { var o = ScriptableObject.CreateInstance<T>(); _made.Add(o); return o; }

        UpgradeDef Node(string name, DistrictDef district, DistrictUpgrade effect, int amount)
        {
            var n = Make<UpgradeDef>();
            n.name = name;
            n.maxLevel = 1;
            n.baseCost = 0;
            n.district = district;
            n.districtEffect = effect;
            n.districtAmount = amount;
            return n;
        }

        [SetUp]
        public void SetUp()
        {
            _shallow = Make<GraveTypeDef>(); _shallow.name = "Grave_Shallow";
            _plain = Make<GraveTypeDef>(); _plain.name = "Grave_Plain";
            _district = Make<DistrictDef>();
            _district.name = "District_OverflowRows";
            _district.plotCount = 9;
            _district.baseGrave = _shallow;
            _district.liftedGrave = _plain;
            _noLift = Make<DistrictDef>();
            _noLift.name = "District_FamilyTerraces";
            _noLift.plotCount = 15;
            _noLift.baseGrave = _plain;
            _forest = Make<DistrictDef>();
            _forest.name = "District_DeadwoodThicket";
            _forest.nodeCount = 9;
            _open = Node("Open", _district, DistrictUpgrade.Unlock, 3);
            _plots = new UpgradeDef[4];
            for (int i = 0; i < _plots.Length; i++) _plots[i] = Node("Plots" + i, _district, DistrictUpgrade.Plots, 3);
            _tier = Node("Tier", _district, DistrictUpgrade.Tier, 1);
            _noLiftOpen = Node("NoLiftOpen", _noLift, DistrictUpgrade.Unlock, 3);
            _noLiftTier = Node("NoLiftTier", _noLift, DistrictUpgrade.Tier, 1);
            _forestOpen = Node("ForestOpen", _forest, DistrictUpgrade.Unlock, 6);
            _forestMore = Node("MoreTrees", _forest, DistrictUpgrade.Nodes, 3);
            _nodes = new List<UpgradeDef> { _open, _tier, _noLiftOpen, _noLiftTier, _forestOpen, _forestMore };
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
        public void GraveFor_IsTheBaseTier_UntilOlderDead_ThenOnlyTheLifted()
        {
            var p = new DistrictProgress(_svc, _nodes);
            Assert.AreSame(_shallow, p.GraveFor(_district), "locked: its base grave");
            _svc.SetLevel(_open, 1);
            Assert.AreSame(_shallow, p.GraveFor(_district), "open, no Older Dead yet");
            _svc.SetLevel(_tier, 1);
            Assert.AreSame(_plain, p.GraveFor(_district), "Older Dead: only the lifted grave");
        }

        [Test]
        public void NoLiftDistrict_StaysOnItsBase()
        {
            var p = new DistrictProgress(_svc, _nodes);
            _svc.SetLevel(_noLiftOpen, 1);
            _svc.SetLevel(_noLiftTier, 1); // a tier node with nothing to lift to changes nothing
            Assert.AreSame(_plain, p.GraveFor(_noLift));
            Assert.IsNull(p.GraveFor(_forest), "a forest digs no graves");
            Assert.IsNull(p.GraveFor(null));
        }

        [Test]
        public void OpenPlots_SumsUnlockAndPlotsNodes_CappedAtPlotCount()
        {
            var p = new DistrictProgress(_svc, _nodes);
            Assert.IsFalse(p.IsUnlocked(_district));
            Assert.AreEqual(0, p.OpenPlots(_district));
            _svc.SetLevel(_plots[0], 1); // a plot node alone opens nothing
            Assert.AreEqual(0, p.OpenPlots(_district));
            _svc.SetLevel(_open, 1);
            Assert.IsTrue(p.IsUnlocked(_district));
            Assert.AreEqual(6, p.OpenPlots(_district));
            int expected = 6;
            for (int i = 1; i < _plots.Length; i++)
            {
                _svc.SetLevel(_plots[i], 1);
                expected = Mathf.Min(9, expected + 3);
                Assert.AreEqual(expected, p.OpenPlots(_district));
            }
            Assert.AreEqual(9, p.OpenPlots(_district), "never more than its plotCount");
        }

        [Test]
        public void OpenNodes_SumsUnlockAndNodesNodes()
        {
            var p = new DistrictProgress(_svc, _nodes);
            Assert.AreEqual(0, p.OpenNodes(_forest), "locked");
            _svc.SetLevel(_forestMore, 1);
            Assert.AreEqual(0, p.OpenNodes(_forest), "More Trees alone opens nothing");
            _svc.SetLevel(_forestOpen, 1);
            Assert.AreEqual(9, p.OpenNodes(_forest), "6 on unlock + 3 from More Trees");
            _forest.nodeCount = 7;
            Assert.AreEqual(7, p.OpenNodes(_forest), "capped at nodeCount");
        }

        [Test]
        public void IsUnlocked_ById_MatchesTheDefName()
        {
            var p = new DistrictProgress(_svc, _nodes);
            Assert.IsFalse(p.IsUnlocked("OverflowRows"));
            _svc.SetLevel(_open, 1);
            Assert.IsTrue(p.IsUnlocked("OverflowRows"));
            Assert.IsFalse(p.IsUnlocked("PottersField"));
            Assert.IsFalse(p.IsUnlocked("DeadwoodThicket"));
        }

        [Test]
        public void NothingReadsGraveTierOrPlotCount()
        {
            string scripts = Path.Combine(Application.dataPath, "_Game", "Scripts");
            foreach (var file in Directory.GetFiles(scripts, "*.cs", SearchOption.AllDirectories))
            {
                if (Path.GetFileName(file) == "StatId.cs") continue;
                string text = File.ReadAllText(file);
                StringAssert.DoesNotContain("StatId.GraveTier", text, file);
                StringAssert.DoesNotContain("StatId.PlotCount", text, file);
            }
        }
    }
}
