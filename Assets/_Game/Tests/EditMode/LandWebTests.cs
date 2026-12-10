using System.Collections.Generic;
using System.Linq;
using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;
using GraveyardShift.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The Land area of the upgrade web (piece 4, the map rebuild): a district's Open node, its More Plots chain, Older Dead,
    /// More Trees and Richer Veins, plus the Carts chains and the gates the districts put on Raise Dead, the tools and the
    /// station Build nodes. Numbers are the map spec's table; the nodes are built by CoreLoopContent.
    /// </summary>
    public class LandWebTests
    {
        GameConfig _config;
        UpgradeDef[] _all;
        Dictionary<string, UpgradeDef> _byName;

        // id, open rank, plots on unlock, plots per node, plot nodes (the spec's table).
        static readonly (string id, int rank, int first, int per, int nodes)[] Graves =
        {
            ("PottersField", 0, 12, 7, 4), ("SouthField", 1, 12, 7, 4), ("DrownedAcre", 1, 8, 5, 4), ("ChapelRuin", 2, 8, 6, 4),
            ("OssuaryGarden", 3, 8, 5, 4), ("FamilyTerraces", 3, 8, 4, 4), ("Crypts", 4, 6, 6, 3), ("Mausoleums", 5, 4, 2, 3),
        };

        static readonly (string id, int rank)[] OpenRanks =
        {
            ("PottersField", 0), ("SouthField", 1), ("DeadwoodThicket", 1), ("OpenQuarry", 1), ("DrownedAcre", 1), ("ProductionYard", 2),
            ("HollowGrove", 2), ("OldMineEntrance", 2), ("ChapelRuin", 2), ("OssuaryGarden", 3), ("FamilyTerraces", 3), ("WorkshopRow", 4),
            ("Crypts", 4), ("Mausoleums", 5),
        };

        [SetUp]
        public void SetUp()
        {
            _config = AssetDatabase.LoadAssetAtPath<GameConfig>("Assets/_Game/Data/GameConfig.asset");
            Assert.IsNotNull(_config, "Create Default Content first");
            _all = _config.upgrades.Where(u => u != null).ToArray();
            _byName = _all.ToDictionary(u => u.name, u => u);
        }

        UpgradeDef Node(string name)
        {
            Assert.IsTrue(_byName.TryGetValue(name, out var d), name + " exists");
            return d;
        }

        static string[] Hard(UpgradeDef d) => d.prerequisites.Select(p => p.upgrade.name).ToArray();

        string[] DistrictOrder() => _config.districts.Select(d => d.name.Replace("District_", "")).ToArray();

        [Test]
        public void OpenNodes_FollowTheUnlockOrder()
        {
            string[] order = DistrictOrder().Where(id => id != "StartYard").ToArray();
            Assert.AreEqual(14, order.Length);
            for (int i = 0; i < order.Length; i++)
            {
                var open = Node("Upgrade_Open" + order[i]);
                Assert.AreEqual(DistrictUpgrade.Unlock, open.districtEffect, open.name);
                Assert.AreEqual(order[i], open.district.name.Replace("District_", ""), open.name);
                Assert.AreEqual(TreeArea.Land, open.area, open.name);
                Assert.IsTrue(open.big, open.name + " is a diamond");
                if (i == 0) CollectionAssert.DoesNotContain(Hard(open).Select(h => h.StartsWith("Upgrade_Open")).ToArray(), true, "Potter's Field needs no district");
                else CollectionAssert.Contains(Hard(open), "Upgrade_Open" + order[i - 1], open.name);
            }
        }

        [Test]
        public void OpenNodes_FirstPlotsAreThePlotsTreesVeinsOrStations()
        {
            foreach (var d in _config.districts.Where(d => d.name != "District_StartYard"))
            {
                var open = Node("Upgrade_Open" + d.name.Replace("District_", ""));
                int expected = d.kind switch
                {
                    DistrictKind.Graves or DistrictKind.Row => d.name == "District_Mausoleums" ? 4 : d.name == "District_Crypts" ? 6 : d.name == "District_OssuaryGarden" || d.name == "District_DrownedAcre" ? 8 : d.name is "District_ChapelRuin" or "District_FamilyTerraces" ? 8 : d.name is "District_PottersField" or "District_SouthField" ? 12 : 3, // the 40-plot field opens 12 (map rework, piece 1)
                    DistrictKind.Forest or DistrictKind.Mine => open.district.name == "District_DeadwoodThicket" ? 12 : open.district.name == "District_HollowGrove" ? 8 : open.district.name == "District_OpenQuarry" ? 12 : 8, // the thicket opens 12 of its 40 (2026-12-08), the Grove 8 of its 24 (2026-12-09)
                    _ => 1,
                };
                Assert.AreEqual(expected, open.districtAmount, open.name);
            }
        }

        [Test]
        public void OpenRanks_MatchTheStages()
        {
            foreach (var (id, rank) in OpenRanks)
            {
                Assert.AreEqual(rank, Node("Upgrade_Open" + id).rank, id);
                Assert.AreEqual(rank, _config.districts.Single(d => d.name == "District_" + id).openRank, id + " def");
                Assert.AreEqual(1, Node("Upgrade_Open" + id).maxLevel, id + " is single-buy");
                Assert.AreEqual(Resource.Power, Node("Upgrade_Open" + id).costResource);
                Assert.AreEqual(CoreLoopContent.Price(rank), Node("Upgrade_Open" + id).baseCost, id + " price on the ladder");
            }
        }

        [Test]
        public void PlotsChains_AddUpToEachDistrictsMaximum()
        {
            foreach (var (id, openRank, first, per, count) in Graves)
            {
                var def = _config.districts.Single(d => d.name == "District_" + id);
                int total = Node("Upgrade_Open" + id).districtAmount;
                UpgradeDef before = null;
                for (int k = 1; k <= count; k++)
                {
                    var n = Node("Upgrade_" + id + "Plots" + (k == 1 ? "" : "_" + k));
                    Assert.AreEqual(DistrictUpgrade.Plots, n.districtEffect, n.name);
                    Assert.AreEqual(per, n.districtAmount, n.name);
                    Assert.AreEqual(def, n.district, n.name);
                    Assert.AreEqual(Mathf.Min(5, openRank + k), n.rank, n.name);
                    CollectionAssert.Contains(Hard(n), "Upgrade_Open" + id, n.name);
                    if (before != null) CollectionAssert.Contains(Hard(n), before.name, n.name + " needs the plots node before it");
                    total += n.districtAmount;
                    before = n;
                }
                Assert.AreEqual(def.plotCount, total, id + " plots on unlock + nodes = its maximum");
                Assert.IsFalse(_byName.ContainsKey("Upgrade_" + id + "Plots_" + (count + 1)), id + " has no extra plots node");
            }
        }

        [Test]
        public void OlderDead_OnlyOnLiftableDistricts()
        {
            var tiers = _all.Where(u => u.districtEffect == DistrictUpgrade.Tier).ToArray();
            var liftable = _config.districts.Where(d => d.baseGrave != null && d.liftedGrave != null).Select(d => d.name).ToArray();
            CollectionAssert.AreEquivalent(liftable, tiers.Select(t => t.district.name), "one Older Dead node per lifted district");
            Assert.AreEqual(5, tiers.Length);
            foreach (var t in tiers)
            {
                string id = t.district.name.Replace("District_", "");
                Assert.AreEqual("Upgrade_" + id + "OlderDead", t.name);
                Assert.AreEqual(1, t.districtAmount, t.name);
                Assert.AreEqual(t.district.baseGrave.name == "Grave_Shallow" ? 3 : 4, t.rank, t.name);
                CollectionAssert.Contains(Hard(t), "Upgrade_Open" + id, t.name);
            }
        }

        [Test]
        public void MoreTreesAndRicherVeins_AddThreeNodesAtTheOpenRankPlusOne()
        {
            // The thicket (map rework, piece 2, 2026-12-08): 40 trees, 12 with the district and four More Trees nodes of +7.
            var thicket = _config.districts.Single(d => d.name == "District_DeadwoodThicket");
            Assert.AreEqual(40, thicket.nodeCount, "the thicket's 40 tree spots");
            Assert.AreEqual(12, Node("Upgrade_OpenDeadwoodThicket").districtAmount, "12 trees with the district");
            string[] more = { "Upgrade_DeadwoodThicketMoreTrees", "Upgrade_DeadwoodThicketMoreTrees_2", "Upgrade_DeadwoodThicketMoreTrees_3", "Upgrade_DeadwoodThicketMoreTrees_4" };
            for (int k = 0; k < more.Length; k++)
            {
                var n = Node(more[k]);
                Assert.AreEqual(DistrictUpgrade.Nodes, n.districtEffect, n.name);
                Assert.AreEqual(7, n.districtAmount, n.name);
                Assert.AreEqual(2 + k, n.rank, n.name);
                CollectionAssert.Contains(Hard(n), "Upgrade_OpenDeadwoodThicket", n.name);
                if (k > 0) CollectionAssert.Contains(Hard(n), more[k - 1], n.name);
            }
            Assert.AreEqual(thicket.nodeCount, 12 + 4 * 7, "unlock + more = its maximum");

            // The Grove (piece 3, 2026-12-09): 24 trees, 8 with the district and four More Trees nodes of +4.
            var grove = _config.districts.Single(d => d.name == "District_HollowGrove");
            Assert.AreEqual(24, grove.nodeCount, "the Grove's 24 tree spots");
            string[] groveMore = { "Upgrade_HollowGroveMoreTrees", "Upgrade_HollowGroveMoreTrees_2", "Upgrade_HollowGroveMoreTrees_3", "Upgrade_HollowGroveMoreTrees_4" };
            int[] groveRanks = { 3, 4, 5, 5 };
            for (int k = 0; k < groveMore.Length; k++)
            {
                var n = Node(groveMore[k]);
                Assert.AreEqual(DistrictUpgrade.Nodes, n.districtEffect, n.name);
                Assert.AreEqual(4, n.districtAmount, n.name);
                Assert.AreEqual(groveRanks[k], n.rank, n.name);
                CollectionAssert.Contains(Hard(n), "Upgrade_OpenHollowGrove", n.name);
                if (k > 0) CollectionAssert.Contains(Hard(n), groveMore[k - 1], n.name);
            }
            Assert.AreEqual(grove.nodeCount, 8 + 4 * 4, "unlock + more = its maximum");

            // The quarry (piece 4, 2026-12-09): 40 veins, 12 with the district and four Richer Veins nodes of +7.
            var quarry = _config.districts.Single(d => d.name == "District_OpenQuarry");
            string[] quarryMore = { "Upgrade_OpenQuarryRicherVeins", "Upgrade_OpenQuarryRicherVeins_2", "Upgrade_OpenQuarryRicherVeins_3", "Upgrade_OpenQuarryRicherVeins_4" };
            for (int k = 0; k < quarryMore.Length; k++)
            {
                var n = Node(quarryMore[k]);
                Assert.AreEqual(DistrictUpgrade.Nodes, n.districtEffect, n.name);
                Assert.AreEqual(7, n.districtAmount, n.name);
                Assert.AreEqual(2 + k, n.rank, n.name);
                CollectionAssert.Contains(Hard(n), "Upgrade_OpenOpenQuarry", n.name);
                if (k > 0) CollectionAssert.Contains(Hard(n), quarryMore[k - 1], n.name);
            }
            Assert.AreEqual(quarry.nodeCount, 12 + 4 * 7, "unlock + more = its maximum");

            // The old mine (piece 5, 2026-12-09): 32 veins, 8 with the district and four Richer Veins nodes of +6.
            var mine = _config.districts.Single(d => d.name == "District_OldMineEntrance");
            string[] mineMore = { "Upgrade_OldMineEntranceRicherVeins", "Upgrade_OldMineEntranceRicherVeins_2", "Upgrade_OldMineEntranceRicherVeins_3", "Upgrade_OldMineEntranceRicherVeins_4" };
            for (int k = 0; k < mineMore.Length; k++)
            {
                var n = Node(mineMore[k]);
                Assert.AreEqual(DistrictUpgrade.Nodes, n.districtEffect, n.name);
                Assert.AreEqual(6, n.districtAmount, n.name);
                Assert.AreEqual(groveRanks[k], n.rank, n.name);
                CollectionAssert.Contains(Hard(n), "Upgrade_OpenOldMineEntrance", n.name);
                if (k > 0) CollectionAssert.Contains(Hard(n), mineMore[k - 1], n.name);
            }
            Assert.AreEqual(mine.nodeCount, 8 + 4 * 6, "unlock + more = its maximum");
        }

        [Test]
        public void RaiseDead_NeedsOpenPottersField() => CollectionAssert.Contains(Hard(Node("Upgrade_RaiseDead")), "Upgrade_OpenPottersField");

        [Test]
        public void ToolGates_Hatchet_OldPick_IronPick()
        {
            CollectionAssert.Contains(Hard(Node("Upgrade_OpenDeadwoodThicket")), "Upgrade_Axe");
            CollectionAssert.Contains(Hard(Node("Upgrade_OpenOpenQuarry")), "Upgrade_Pickaxe");
            CollectionAssert.Contains(Hard(Node("Upgrade_OpenCrypts")), "Upgrade_Pickaxe_2");
        }

        [Test]
        public void StationBuildNodes_NeedTheirDistrict_KilnAndSmelterAtRank2()
        {
            foreach (var n in new[] { "Upgrade_BuildKiln", "Upgrade_BuildSawmill", "Upgrade_BuildSmelter" })
                CollectionAssert.Contains(Hard(Node(n)), "Upgrade_OpenProductionYard", n);
            foreach (var n in new[] { "Upgrade_BuildNailPress", "Upgrade_CoffinBench" })
                CollectionAssert.Contains(Hard(Node(n)), "Upgrade_OpenWorkshopRow", n);
            Assert.AreEqual(2, Node("Upgrade_BuildKiln").rank);
            Assert.AreEqual(2, Node("Upgrade_BuildSmelter").rank);
        }

        [Test]
        public void CartChains_AddTheSpecAmounts()
        {
            foreach (var (file, stat, amount, first) in new[] { ("BiggerCarts", StatId.CartCapacity, 6f, 12f), ("FasterCarts", StatId.CartSpeed, 2f, 6f) })
            {
                float sum = first;
                for (int k = 1; k <= 3; k++)
                {
                    var n = Node("Upgrade_" + file + (k == 1 ? "" : "_" + k));
                    Assert.AreEqual(TreeArea.Portal, n.area, n.name);
                    Assert.AreEqual(k, n.rank, n.name);
                    Assert.AreEqual(1, n.modifiersPerLevel.Length, n.name);
                    Assert.AreEqual(stat, n.modifiersPerLevel[0].stat, n.name);
                    Assert.AreEqual(StatOp.Add, n.modifiersPerLevel[0].op, n.name);
                    sum += n.modifiersPerLevel[0].valuePerLevel;
                    CollectionAssert.Contains(Hard(n), "Upgrade_OpenPottersField", n.name);
                }
                Assert.AreEqual(first + 3 * amount, sum, 1e-4f, file);
                Assert.IsFalse(_byName.ContainsKey("Upgrade_" + file + "_4"));
            }
            var bases = _config.baseStats.ToDictionary(b => b.stat, b => b.value);
            Assert.AreEqual(12f, bases[StatId.CartCapacity]);
            Assert.AreEqual(6f, bases[StatId.CartSpeed]);
            Assert.AreEqual(138, (int)StatId.CartCapacity);
            Assert.AreEqual(139, (int)StatId.CartSpeed);
            Assert.AreEqual(13, (int)TreeArea.Land);
        }

        [Test]
        public void TheWeb_Has383Nodes_AllPlaced_NoRejectedPins()
        {
            Assert.AreEqual(386, _all.Length, "315 nodes before the map (283 powers + the 32 station nodes of piece 3) + 71 Land and Carts nodes (the Potter's Field's four Plots nodes, 2026-12-07; the thicket's four More Trees nodes, 2026-12-08; the Grove's, 2026-12-09)");
            var layout = AssetDatabase.LoadAssetAtPath<TreeLayout>(GreyboxSetup.TreeLayoutPath);
            Assert.IsNotNull(layout);
            var cells = new Dictionary<string, Vector2Int>();
            foreach (var e in layout.entries) cells.Add(e.id, e.cell); // throws on a duplicate id
            foreach (var u in _all)
            {
                Assert.IsTrue(cells.TryGetValue(u.name, out var c), u.name + " has a cell");
                Assert.AreEqual(c.x * GreyboxSetup.CellSize, u.treePosition.x, 0.01f, u.name);
                Assert.AreEqual(c.y * GreyboxSetup.CellSize, u.treePosition.y, 0.01f, u.name);
            }
            Assert.AreEqual(_all.Length, cells.Count, "no entry for a node that is gone");
            Assert.AreEqual(_all.Length, cells.Values.Distinct().Count(), "two nodes on one cell");
            // Every pinned entry sits where it was pinned (a rejected pin is moved and unpinned by the build).
            foreach (var e in layout.entries.Where(e => e.pinned)) Assert.AreEqual(e.cell, cells[e.id], e.id);
            // The Land area sits as one block at rank 0 beside Production: its nodes are a connected set that touches the
            // web only through the Open Potter's Field node's neighbours and the area's own links.
            var land = _all.Where(u => u.area == TreeArea.Land).ToArray();
            Assert.AreEqual(65, land.Length, "14 Open + 30 Plots + 5 Older Dead + 16 More");
            var seen = new HashSet<UpgradeDef> { land[0] };
            var stack = new Stack<UpgradeDef>(); stack.Push(land[0]);
            while (stack.Count > 0) foreach (var l in stack.Pop().links) if (l.area == TreeArea.Land && seen.Add(l)) stack.Push(l);
            Assert.AreEqual(land.Length, seen.Count, "the Land area is one connected block");
        }
    }
}
