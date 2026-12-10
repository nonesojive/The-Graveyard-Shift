using GraveyardShift.Core.Localization;
using GraveyardShift.Data;
using NUnit.Framework;
using UnityEditor;

namespace GraveyardShift.Tests
{
    /// <summary>The map's 15 districts (spec 2026-12-06-map-design, "Districts and the unlock order"), as DistrictContent writes them.</summary>
    public class DistrictContentTests
    {
        static GameConfig Config()
        {
            var c = AssetDatabase.LoadAssetAtPath<GameConfig>("Assets/_Game/Data/GameConfig.asset");
            Assert.IsNotNull(c, "GameConfig missing: run Graveyard Shift/Create Default Content");
            return c;
        }

        // id, kind, base grave, lifted grave (null = none), plots, open rank.
        static readonly (string id, DistrictKind kind, string baseGrave, string lifted, int plots, int rank)[] Table =
        {
            ("StartYard", DistrictKind.Start, "Shallow", null, 6, 0),
            ("PottersField", DistrictKind.Graves, "Shallow", "Plain", 40, 0),
            ("SouthField", DistrictKind.Graves, "Shallow", "Plain", 40, 1),
            ("DeadwoodThicket", DistrictKind.Forest, null, null, 0, 1),
            ("OpenQuarry", DistrictKind.Mine, null, null, 0, 1),
            ("WaitingList", DistrictKind.Graves, "Plain", "FamilyPlot", 12, 1),
            ("ProductionYard", DistrictKind.Stations, null, null, 0, 2),
            ("HollowGrove", DistrictKind.Forest, null, null, 0, 2),
            ("OldMineEntrance", DistrictKind.Mine, null, null, 0, 2),
            ("ChapelRuin", DistrictKind.Graves, "Plain", "FamilyPlot", 32, 2),
            ("OssuaryGarden", DistrictKind.Graves, "Plain", "FamilyPlot", 28, 3),
            ("FamilyTerraces", DistrictKind.Graves, "FamilyPlot", null, 24, 3),
            ("WorkshopRow", DistrictKind.Stations, null, null, 0, 4),
            ("Crypts", DistrictKind.Row, "Crypt", null, 24, 4),
            ("Mausoleums", DistrictKind.Row, "Mausoleum", null, 10, 5),
        };

        static string GraveName(GraveTypeDef g) => g == null ? null : g.name.Replace("Grave_", "");

        [Test]
        public void FifteenDistricts_InUnlockOrder_WithTheSpecKindsAndGraves()
        {
            var districts = Config().districts;
            Assert.AreEqual(Table.Length, districts.Length, "the map has 15 districts");
            for (int i = 0; i < Table.Length; i++)
            {
                var t = Table[i];
                var d = districts[i];
                Assert.IsNotNull(d, $"slot {i}");
                Assert.AreEqual("District_" + t.id, d.name, $"slot {i} is in unlock order");
                Assert.AreEqual(t.kind, d.kind, t.id + " kind");
                Assert.AreEqual(t.baseGrave, GraveName(d.baseGrave), t.id + " base grave");
                Assert.AreEqual(t.lifted, GraveName(d.liftedGrave), t.id + " lifted grave");
                Assert.AreEqual(t.plots, d.plotCount, t.id + " plots");
                Assert.AreEqual(t.rank, d.openRank, t.id + " open rank");
                Assert.AreEqual("district." + t.id + ".name", d.nameKey, t.id + " name key");
                if (d.kind == DistrictKind.Forest || d.kind == DistrictKind.Mine)
                {
                    Assert.AreEqual(t.id == "DeadwoodThicket" ? 40 : t.id == "HollowGrove" ? 24 : t.id == "OpenQuarry" ? 40 : t.id == "OldMineEntrance" ? 32 : 9, d.nodeCount, t.id + " nodes (6 on unlock + 3 from More Trees / Richer Veins; the thicket 12 + 4 x 7 since its round, 2026-12-08)");
                    Assert.IsNotEmpty(d.nodes, t.id + " node list");
                    foreach (var n in d.nodes) Assert.IsNotNull(n.node, t.id + " node asset");
                }
            }
            Assert.AreEqual(4, districts[3].nodes.Length, "the forest's four trees");
            // The Grove's own tree (map rework, piece 3): the large dead tree's twice-over, and most of what grows there.
            var grove = districts[7].nodes;
            Assert.AreEqual("Node_GreatDeadTree", grove[0].node.name);
            Assert.AreEqual(12f, grove[0].node.work, 0.01f, "twice the large dead tree's work");
            Assert.AreEqual(6, grove[0].node.drops.Length, "and twice its wood");
            float all = 0f;
            foreach (var n in grove) all += n.weight;
            Assert.GreaterOrEqual(grove[0].weight / all, 0.6f, "most of the Grove's trees are great ones");
            Assert.AreEqual("Node_IronVein", districts[4].nodes[0].node.name);
            Assert.AreEqual("Node_IronVein", districts[8].nodes[0].node.name, "iron in the old mine's yard");
            Assert.AreEqual("Node_RichIronVein", districts[8].deepNode.name, "rich iron in its cavern");
            Assert.AreEqual(14, districts[8].deepFrom);
            Assert.IsTrue(districts[4].deepNode == null, "no rich iron in the quarry");
        }

        [Test]
        public void EveryDistrict_HasAnEnglishName()
        {
            foreach (var d in Config().districts)
            {
                Assert.IsTrue(Loc.Has(d.nameKey), $"{d.name}: {d.nameKey} is not in en.csv");
                Assert.AreNotEqual(d.nameKey, Loc.Get(d.nameKey), d.name);
            }
            Assert.AreEqual("The Start Yard", Loc.Get("district.StartYard.name"));
        }

        /// <summary>A district's Open, More Plots, More Trees and Richer Veins cards say how many they give (final review, 2026-12-08: the Potter's Field said 3 for 12 and 7; forests and mines since the thicket's 40 trees).</summary>
        [Test]
        public void DistrictCards_SayHowManyTheyGive()
        {
            var problems = new System.Collections.Generic.List<string>();
            foreach (var u in Config().upgrades)
            {
                if (u == null || u.district == null) continue;
                var kind = u.district.kind;
                if (kind != DistrictKind.Graves && kind != DistrictKind.Forest && kind != DistrictKind.Mine) continue;
                if (u.districtEffect != DistrictUpgrade.Unlock && u.districtEffect != DistrictUpgrade.Plots && u.districtEffect != DistrictUpgrade.Nodes) continue;
                string shown = GraveyardShift.Gameplay.Progression.UpgradeTree.Shown(u.description);
                if (!System.Text.RegularExpressions.Regex.IsMatch(shown, $@"\b{u.districtAmount}\b"))
                    problems.Add($"{u.name} gives {u.districtAmount}: \"{shown}\"");
            }
            Assert.IsEmpty(problems, string.Join("\n", problems));
        }

        [Test]
        public void NoStrayDistrictAssets()
        {
            int files = AssetDatabase.FindAssets("t:DistrictDef", new[] { "Assets/_Game/Data/Districts" }).Length;
            Assert.AreEqual(Table.Length, files, "Data/Districts holds only the 15 districts");
        }
    }
}
