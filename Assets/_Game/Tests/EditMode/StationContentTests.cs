using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Orders;
using GraveyardShift.Core.Stations;
using GraveyardShift.Data;
using NUnit.Framework;
using UnityEditor;

namespace GraveyardShift.Tests
{
    /// <summary>The five station defs match the plain recipes, and the three new loot items carry their units (piece 3, Task 2).</summary>
    public class StationContentTests
    {
        static GameConfig Config()
        {
            var c = AssetDatabase.LoadAssetAtPath<GameConfig>("Assets/_Game/Data/GameConfig.asset");
            Assert.IsNotNull(c, "GameConfig missing: run Create Default Content");
            return c;
        }

        static StationDef DefFor(GameConfig config, string id)
        {
            foreach (var d in config.stations) if (d != null && d.id == id) return d;
            Assert.Fail("no station def for " + id + ": run Create Default Content");
            return null;
        }

        static LootDef Loot(string file)
        {
            var d = AssetDatabase.LoadAssetAtPath<LootDef>($"Assets/_Game/Data/Loot/{file}.asset");
            Assert.IsNotNull(d, file + " missing: run Create Default Content");
            return d;
        }

        [Test]
        public void EveryStationDef_MatchesItsRecipe()
        {
            var config = Config();
            Assert.AreEqual(StationRecipes.All.Length, config.stations.Length);
            foreach (var want in StationRecipes.All)
            {
                var got = DefFor(config, want.id).ToRecipe();
                Assert.AreEqual(want.id, got.id);
                Assert.AreEqual(want.mode, got.mode, want.id + " mode");
                Assert.AreEqual(want.output, got.output, want.id + " output");
                Assert.AreEqual(want.jobSeconds, got.jobSeconds, 1e-4f, want.id + " job seconds");
                Assert.AreEqual(want.maxSlots, got.maxSlots, want.id + " slots");
                Assert.AreEqual(want.inputs.Length, got.inputs.Length, want.id + " input count");
                for (int i = 0; i < want.inputs.Length; i++)
                {
                    Assert.AreEqual(want.inputs[i].material, got.inputs[i].material, want.id + " input " + i + " material");
                    Assert.AreEqual(want.inputs[i].capacity, got.inputs[i].capacity, want.id + " input " + i + " capacity");
                    Assert.AreEqual(want.inputs[i].perJob, got.inputs[i].perJob, want.id + " input " + i + " per job");
                    Assert.AreEqual(want.inputs[i].unitsPerMaterialUnit, got.inputs[i].unitsPerMaterialUnit, want.id + " input " + i + " units");
                }
            }
        }

        [Test]
        public void EveryStationDef_HasAnOutputWithItsMaterial()
        {
            var config = Config();
            foreach (var want in StationRecipes.All)
            {
                var def = DefFor(config, want.id);
                Assert.IsNotNull(def.outputItem, want.id + " has no output item");
                Assert.AreEqual(want.output, def.outputItem.material, want.id + " output item's material");
                Assert.IsFalse(string.IsNullOrEmpty(def.nameKey), want.id + " name key");
            }
            Assert.AreSame(config.coffinCrate, DefFor(config, "bench").outputItem, "the bench packs the contract's crate");
        }

        [Test]
        public void NewLoot_CarriesItsUnits()
        {
            var charcoal = Loot("Loot_Charcoal");
            var planks = Loot("Loot_PlankBundle");
            var nails = Loot("Loot_NailBundle");
            Assert.AreEqual(MaterialKind.Charcoal, charcoal.material); Assert.AreEqual(1.0, charcoal.materialUnits); Assert.AreEqual(1, charcoal.slots);
            Assert.AreEqual(MaterialKind.Planks, planks.material); Assert.AreEqual(3.0, planks.materialUnits); Assert.AreEqual(2, planks.slots);
            Assert.AreEqual(MaterialKind.Nails, nails.material); Assert.AreEqual(4.0, nails.materialUnits); Assert.AreEqual(1, nails.slots);
            foreach (var d in new[] { charcoal, planks, nails })
            {
                Assert.AreEqual(LootKind.Goods, d.kind, d.name);
                Assert.IsEmpty(d.yields, d.name + " pays no Power or anything else");
                Assert.IsNotNull(d.prefab, d.name + " has its greybox model");
            }
        }

        [Test]
        public void StationIntake_CrateFeedsNoStation_AndTheBenchTakesPlanksAndNailsOnly()
        {
            var crateMaterial = GraveyardShift.Gameplay.Stations.StationIntake.Classify(Loot("Loot_CoffinCrate"));
            foreach (var r in StationRecipes.All)
                Assert.AreEqual(-1, new StationCore(r).InputFor(crateMaterial), $"a crate is no input of the {r.id}");
            var bench = StationRecipes.Bench;
            Assert.GreaterOrEqual(bench.inputs.Length, 2);
            Assert.AreEqual(MaterialKind.Planks, bench.inputs[0].material);
            Assert.AreEqual(MaterialKind.Nails, bench.inputs[1].material);
            var core = new StationCore(bench);
            Assert.AreEqual(-1, core.InputFor(MaterialKind.Wood), "the bench does not take wood");
            Assert.AreEqual(-1, core.InputFor(MaterialKind.Ingot), "or ingots");
        }

        [Test]
        public void Craft_WorksWithAnyTool_AtHandSpeed()
        {
            foreach (var e in new[] { GraveyardShift.Gameplay.Equip.Hands, GraveyardShift.Gameplay.Equip.Digger, GraveyardShift.Gameplay.Equip.Axe, GraveyardShift.Gameplay.Equip.Pick })
                Assert.IsTrue(GraveyardShift.Gameplay.ToolRules.CanWork(e, GraveyardShift.Gameplay.WorkKind.Craft), e.ToString());
            Assert.AreEqual(GraveyardShift.Gameplay.Equip.Hands, GraveyardShift.Gameplay.ToolRules.ToolFor(GraveyardShift.Gameplay.WorkKind.Craft));
        }
    }
}
