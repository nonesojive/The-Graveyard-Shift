using System;
using GraveyardShift.Core.Orders;
using NUnit.Framework;

namespace GraveyardShift.Tests
{
    /// <summary>What one item of a material is worth on an order line (the stand-in amounts).</summary>
    public class MaterialsTests
    {
        [Test]
        public void StandIn_PlankIsTwoThirdsWood_CharcoalIsOneWood()
        {
            Assert.AreEqual(2.0 / 3.0, Materials.StandIn(MaterialKind.Planks, MaterialKind.Wood), 1e-9);
            Assert.AreEqual(1.0, Materials.StandIn(MaterialKind.Charcoal, MaterialKind.Wood), 1e-9);
        }

        [Test]
        public void StandIn_NailIsAQuarterIngotAndAQuarterMetal_IngotIsOneMetal()
        {
            Assert.AreEqual(0.25, Materials.StandIn(MaterialKind.Nails, MaterialKind.Ingot), 1e-9);
            Assert.AreEqual(0.25, Materials.StandIn(MaterialKind.Nails, MaterialKind.Metal), 1e-9);
            Assert.AreEqual(1.0, Materials.StandIn(MaterialKind.Ingot, MaterialKind.Metal), 1e-9);
        }

        [Test]
        public void StandIn_ItemCountsOneForItself_AndZeroForWhatItWasNotMadeFrom()
        {
            foreach (MaterialKind k in Enum.GetValues(typeof(MaterialKind)))
            {
                if (k == MaterialKind.None) continue;
                Assert.AreEqual(1.0, Materials.StandIn(k, k), 1e-9, k.ToString());
            }
            Assert.AreEqual(0.0, Materials.StandIn(MaterialKind.Planks, MaterialKind.Metal));
            Assert.AreEqual(0.0, Materials.StandIn(MaterialKind.Wood, MaterialKind.Planks));
            Assert.AreEqual(0.0, Materials.StandIn(MaterialKind.Metal, MaterialKind.Ingot));
            Assert.AreEqual(0.0, Materials.StandIn(MaterialKind.Ore, MaterialKind.Metal));
            Assert.AreEqual(0.0, Materials.StandIn(MaterialKind.Wood, MaterialKind.None));
        }

        [Test]
        public void StandIn_CoffinsStandInForNothing()
        {
            foreach (MaterialKind x in Enum.GetValues(typeof(MaterialKind)))
            {
                if (x == MaterialKind.Coffin) continue;
                Assert.AreEqual(0.0, Materials.StandIn(MaterialKind.Coffin, x), x.ToString());
            }
        }

        [Test]
        public void CountsFor_UsesTheStandInAmounts()
        {
            Assert.IsTrue(Materials.CountsFor(MaterialKind.Nails, MaterialKind.Metal, out double per));
            Assert.AreEqual(0.25, per, 1e-9);
            Assert.IsFalse(Materials.CountsFor(MaterialKind.Coffin, MaterialKind.Wood, out per));
            Assert.AreEqual(0.0, per);
        }

        [Test]
        public void Buildable_WithBothDistricts_IsEveryKindButNone()
        {
            var all = new System.Collections.Generic.List<MaterialKind>();
            Materials.Buildable(true, true, all);
            foreach (MaterialKind k in Enum.GetValues(typeof(MaterialKind)))
            {
                if (k == MaterialKind.None) CollectionAssert.DoesNotContain(all, k);
                else CollectionAssert.Contains(all, k, k.ToString());
            }
        }
    }
}
