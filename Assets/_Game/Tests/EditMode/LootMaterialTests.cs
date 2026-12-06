using System.Collections.Generic;
using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Orders;
using GraveyardShift.Data;
using NUnit.Framework;
using UnityEditor;

namespace GraveyardShift.Tests
{
    /// <summary>What each loot counts as on a shift order (Task 8): every piece is a material or it is remains / pure Power.</summary>
    public class LootMaterialTests
    {
        static List<LootDef> AllLoot()
        {
            var list = new List<LootDef>();
            foreach (var guid in AssetDatabase.FindAssets("t:LootDef", new[] { "Assets/_Game/Data/Loot" }))
                list.Add(AssetDatabase.LoadAssetAtPath<LootDef>(AssetDatabase.GUIDToAssetPath(guid)));
            return list;
        }

        static LootDef Named(string file)
        {
            var d = AssetDatabase.LoadAssetAtPath<LootDef>($"Assets/_Game/Data/Loot/{file}.asset");
            Assert.IsNotNull(d, file + " missing: run Create Default Content");
            return d;
        }

        static double Yield(LootDef d, Resource r)
        {
            double sum = 0;
            foreach (var y in d.yields) if (y.resource == r) sum += y.amount;
            return sum;
        }

        [Test]
        public void EveryLoot_HasAMaterialOrIsRemains()
        {
            var all = AllLoot();
            Assert.Greater(all.Count, 25);
            foreach (var d in all)
            {
                bool powerOnly = Yield(d, Resource.Metal) <= 0 && Yield(d, Resource.Wood) <= 0;
                if (d.kind == LootKind.Remains || (powerOnly && d.name != "Loot_CoffinCrate" && d.name != "Loot_IronOre" && d.name != "Loot_IronIngot"
                    && d.name != "Loot_Charcoal" && d.name != "Loot_PlankBundle" && d.name != "Loot_NailBundle")) // the stations' items pay no Power but are materials
                {
                    Assert.AreEqual(MaterialKind.None, d.material, d.name + ": remains and pure Power are no material");
                    continue;
                }
                Assert.AreNotEqual(MaterialKind.None, d.material, d.name + " needs a material");
                if (d.name != "Loot_CoffinCrate")
                    Assert.Greater(d.materialUnits, 0.0, d.name + " needs units");
            }
        }

        [Test]
        public void MetalGoods_AreMetal_WoodOnlyGoods_AreWood()
        {
            foreach (var d in AllLoot())
            {
                if (d.kind == LootKind.Remains) continue;
                double metal = Yield(d, Resource.Metal), wood = Yield(d, Resource.Wood);
                if (d.name == "Loot_IronOre" || d.name == "Loot_IronIngot") continue;
                if (metal > 0) { Assert.AreEqual(MaterialKind.Metal, d.material, d.name); Assert.AreEqual(metal, d.materialUnits, 1e-9, d.name); }
                else if (wood > 0) { Assert.AreEqual(MaterialKind.Wood, d.material, d.name); Assert.AreEqual(wood, d.materialUnits, 1e-9, d.name); }
            }
        }

        [Test]
        public void Ingot_IsOneIngot()
        {
            var d = Named("Loot_IronIngot");
            Assert.AreEqual(MaterialKind.Ingot, d.material);
            Assert.AreEqual(1.0, d.materialUnits);
        }

        [Test]
        public void Ore_IsOneOre_AndTheCrateIsACoffin()
        {
            var ore = Named("Loot_IronOre");
            Assert.AreEqual(MaterialKind.Ore, ore.material);
            Assert.AreEqual(1.0, ore.materialUnits);
            Assert.AreEqual(MaterialKind.Coffin, Named("Loot_CoffinCrate").material);
        }

        [Test]
        public void WoodOnlyLoot_IsWood()
        {
            Assert.AreEqual(MaterialKind.Wood, Named("Loot_DeadBranch").material);
            Assert.AreEqual(2.0, Named("Loot_DeadBranch").materialUnits);
            Assert.AreEqual(MaterialKind.Wood, Named("Loot_SplinteredCross").material);
            Assert.AreEqual(MaterialKind.Metal, Named("Loot_Hammer").material, "Metal and Wood goods count as Metal");
            Assert.AreEqual(MaterialKind.None, Named("Loot_CursedTrinket").material);
        }
    }
}
