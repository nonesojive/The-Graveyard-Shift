using System.Collections;
using System.IO;
using System.Linq;
using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Save;
using GraveyardShift.Data;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Progression;
using GraveyardShift.Gameplay.Save;
using GraveyardShift.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace GraveyardShift.Tests
{
    /// <summary>The tree as a web on screen (tree revamp, 2026-11-23): icons, no text labels, the popup carries the text.</summary>
    public class UpgradeTreeWebViewTests
    {
        string _folder;
        UpgradeTreeView _tree;
        GameSession _s;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            OnboardingPolishTests.ForgetLoot();
            _folder = Path.Combine(Path.GetTempPath(), "gs_treeweb_" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_folder);
            SaveStore.PathOverride = _folder;
            RunRequest.Clear();
            RunRequest.StartNew(seed: 7, onboard: false);
            yield return ClockOffTests.LoadScene();
            for (int i = 0; i < 3; i++) yield return null; // a run without the onboarding starts in the Day, at the workshop
            Object.FindFirstObjectByType<FirstPersonMotor>().GetComponent<PlayerInputAdapter>().enabled = false;
            Object.FindFirstObjectByType<GreyboxHud>().enabled = false; // the tree is driven here
            _s = GameSession.Current;
            _tree = Object.FindFirstObjectByType<UpgradeTreeView>();
            Assert.AreEqual(1, _s.Upgrades.LevelOf(_s.Config.Apprenticeship), "a run without the onboarding owns the centre");
        }

        [TearDown]
        public void TearDown()
        {
            if (_tree != null) _tree.Close();
            RunRequest.Clear();
            SaveStore.PathOverride = null;
            try { if (Directory.Exists(_folder)) Directory.Delete(_folder, true); } catch (IOException) { }
            OnboardingPolishTests.ForgetLoot();
        }

        UpgradeDef Node(string name) => _s.Config.upgrades.First(u => u != null && u.name == name);

        /// <summary>Task 10: the tree's header shows the rank and the marks toward the next one (the top rank: just the title).</summary>
        [UnityTest]
        public IEnumerator TreeHeader_ShowsRankAndMarks()
        {
            Core.Localization.Loc.SetLanguage(Core.Localization.Languages.English);
            _tree.Open();
            yield return null;
            Assert.AreEqual("Apprentice · 0/3 orders toward Junior Gravedigger", _tree.RankLine);
            _s.Promotions.AddMark(); _s.Promotions.AddMark();
            _tree.Close();
            _tree.Open();
            yield return null;
            Assert.AreEqual("Apprentice · 2/3 orders toward Junior Gravedigger", _tree.RankLine);
            _s.Promotions.Restore(Core.Orders.Promotions.TopRank, 0);
            _tree.Close();
            _tree.Open();
            yield return null;
            Assert.AreEqual("Regional Manager of the Dead", _tree.RankLine, "the top rank is just the title");
        }

        [UnityTest]
        public IEnumerator NodesHaveNoTextLabels()
        {
            _tree.Open();
            yield return null;
            foreach (var def in _s.Config.upgrades.Where(u => u != null && u != _s.Config.Apprenticeship))
            {
                var node = _tree.NodeOf(def);
                Assert.IsNotNull(node, def.name);
                foreach (var l in node.Query<Label>().ToList())
                    Assert.IsTrue(l.name == "Mystery" && l.text == "?", $"{def.name} has a text label '{l.text}'");
            }
        }

        [UnityTest]
        public IEnumerator NodeShowsItsIcon()
        {
            _tree.Open();
            yield return null;
            var spade = Node("Upgrade_DiggingTool");
            var icon = _tree.NodeOf(spade).Q("Icon");
            Assert.IsInstanceOf<Image>(icon);
            Assert.IsNotNull(((Image)icon).image, "the garden spade's silhouette");
            var dawn = Node("Upgrade_LongerNight");
            Assert.IsInstanceOf<TreeGlyph>(_tree.NodeOf(dawn).Q("Icon"), "Slow Dawn's moon is drawn in code");
        }

        [UnityTest]
        public IEnumerator MysteryPopup_ShowsNoName()
        {
            _tree.Open();
            yield return null;
            var mystery = _s.Config.upgrades.First(u => u != null && _tree.ShownState(u) == NodeState.Mystery);
            _tree.Hover(mystery);
            Assert.AreEqual("???", _tree.TooltipTitle);
            StringAssert.DoesNotContain(mystery.displayName, _tree.TooltipBody);
        }

        [UnityTest]
        public IEnumerator Popup_ShowsFamilyCount_AndNeeds()
        {
            // A family node: the popup counts how many of the family are owned.
            var bone = Node("Upgrade_BoneAppetit");
            _s.Upgrades.SetLevel(bone, 1);
            _tree.Open();
            yield return null;
            _tree.Hover(bone);
            StringAssert.StartsWith("1 of 7 owned.", _tree.TooltipBody);
            // A node next to something owned but missing a hard requirement: locked, and the popup says what it needs.
            var all = _s.Config.upgrades.Where(u => u != null).ToList();
            var (locked, neighbour) = all.Where(u => u.prerequisites.Length > 0 && u.prerequisites.All(p => _s.Upgrades.LevelOf(p.upgrade) == 0))
                .SelectMany(u => u.links.Where(l => l.prerequisites.Length == 0 && u.prerequisites.All(p => p.upgrade != l)).Select(l => (u, l))).First();
            _s.Upgrades.SetLevel(neighbour, 1);
            _tree.Close(); _tree.Open();
            yield return null;
            Assert.AreEqual(NodeState.Locked, _tree.ShownState(locked), locked.name);
            _tree.Hover(locked);
            StringAssert.StartsWith("Needs ", _tree.TooltipCost);
            Assert.AreEqual(UpgradeTree.Requirement(locked, _s.Upgrades), _tree.TooltipCost);
        }
        [UnityTest]
        public IEnumerator Pulse_KeepsTheNodesHoverAreaStill()
        {
            // Review fix: only the shape and icon breathe; the picked node keeps scale 1, so hover never flickers.
            _s.Wallet.Add(Resource.Power, 100000);
            _tree.Open();
            var root = _s.Config.upgrades.First(u => u != null && u.links.Contains(_s.Config.Apprenticeship) && _tree.ShownState(u) == NodeState.Affordable);
            for (int i = 0; i < 20; i++) yield return null;
            Assert.AreEqual(Vector2.one, (Vector2)_tree.NodeOf(root).resolvedStyle.scale.value, "the node itself never scales");
        }

        [UnityTest]
        public IEnumerator BuyingOpensNeighbours()
        {
            _s.Wallet.Add(Resource.Power, 100000);
            _s.Wallet.Add(Resource.Metal, 100000);
            _s.Wallet.Add(Resource.Wood, 100000);
            _tree.Open();
            yield return null;
            var root = _s.Config.upgrades.First(u => u != null && u.links.Contains(_s.Config.Apprenticeship) && u.prerequisites.Length == 0);
            var next = root.links.First(l => l != _s.Config.Apprenticeship && l.prerequisites.All(p => p.upgrade == root));
            Assert.AreNotEqual(NodeState.Affordable, _tree.ShownState(next));
            _tree.Click(root);
            Assert.AreEqual(1, _s.Upgrades.LevelOf(root));
            Assert.AreEqual(NodeState.Affordable, _tree.ShownState(next), $"{next.name} opens through {root.name}");
        }
    }
}
