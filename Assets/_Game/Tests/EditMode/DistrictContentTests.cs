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
            ("SouthField", DistrictKind.Graves, "Shallow", "Plain", 12, 1),
            ("DeadwoodThicket", DistrictKind.Forest, null, null, 0, 1),
            ("OpenQuarry", DistrictKind.Mine, null, null, 0, 1),
            ("WaitingList", DistrictKind.Graves, "Plain", "FamilyPlot", 12, 1),
            ("ProductionYard", DistrictKind.Stations, null, null, 0, 2),
            ("HollowGrove", DistrictKind.Forest, null, null, 0, 2),
            ("OldMineEntrance", DistrictKind.Mine, null, null, 0, 2),
            ("ChapelRuin", DistrictKind.Graves, "Plain", "FamilyPlot", 12, 2),
            ("OssuaryGarden", DistrictKind.Graves, "Plain", "FamilyPlot", 15, 3),
            ("FamilyTerraces", DistrictKind.Graves, "FamilyPlot", null, 15, 3),
            ("WorkshopRow", DistrictKind.Stations, null, null, 0, 4),
            ("Crypts", DistrictKind.Row, "Crypt", null, 12, 4),
            ("Mausoleums", DistrictKind.Row, "Mausoleum", null, 8, 5),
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
                    Assert.AreEqual(9, d.nodeCount, t.id + " nodes (6 on unlock + 3 from More Trees / Richer Veins)");
                    Assert.IsNotEmpty(d.nodes, t.id + " node list");
                    foreach (var n in d.nodes) Assert.IsNotNull(n.node, t.id + " node asset");
                }
            }
            Assert.AreEqual(4, districts[3].nodes.Length, "the forest's four trees");
            Assert.AreEqual("Node_IronVein", districts[4].nodes[0].node.name);
            Assert.AreEqual(2, districts[8].nodes.Length, "the old mine has Iron and Rich Iron Veins");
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

        /// <summary>A grave district's Open and More Plots cards say how many graves they give (final review, 2026-12-08: the Potter's Field said 3 for 12 and 7).</summary>
        [Test]
        public void GraveDistrictCards_SayHowManyGravesTheyGive()
        {
            var problems = new System.Collections.Generic.List<string>();
            foreach (var u in Config().upgrades)
            {
                if (u == null || u.district == null || u.district.kind != DistrictKind.Graves) continue;
                if (u.districtEffect != DistrictUpgrade.Unlock && u.districtEffect != DistrictUpgrade.Plots) continue;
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
