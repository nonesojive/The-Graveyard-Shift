using GraveyardShift.Core.Orders;
using GraveyardShift.Core.Rng;
using NUnit.Framework;

namespace GraveyardShift.Tests
{
    public class OrderRollerTests
    {
        static System.Collections.Generic.List<MaterialKind> AllBuildable() => Buildable(true, true);

        static System.Collections.Generic.List<MaterialKind> Buildable(bool yard, bool row)
        {
            var l = new System.Collections.Generic.List<MaterialKind>();
            Materials.Buildable(yard, row, l);
            return l;
        }

        [Test]
        public void Buildable_BeforeProductionYard_IsRawOnly()
        {
            CollectionAssert.AreEquivalent(
                new[] { MaterialKind.Wood, MaterialKind.Metal, MaterialKind.Ore }, Buildable(false, false));
        }

        [Test]
        public void Buildable_WithProductionYard_AddsIngotPlanksCharcoal()
        {
            CollectionAssert.AreEquivalent(
                new[] { MaterialKind.Wood, MaterialKind.Metal, MaterialKind.Ore, MaterialKind.Ingot, MaterialKind.Planks, MaterialKind.Charcoal },
                Buildable(true, false));
        }

        [Test]
        public void Buildable_WithWorkshopRow_AddsNailsAndCoffins()
        {
            var l = Buildable(false, true);
            CollectionAssert.AreEquivalent(
                new[] { MaterialKind.Wood, MaterialKind.Metal, MaterialKind.Ore, MaterialKind.Nails, MaterialKind.Coffin }, l);
        }

        [Test]
        public void Buildable_ClearsTheListItFills()
        {
            var l = new System.Collections.Generic.List<MaterialKind> { MaterialKind.Coffin };
            Materials.Buildable(false, false, l);
            Assert.AreEqual(3, l.Count);
        }

        [Test]
        public void Roll_AtRank3_BeforeProductionYard_AsksOnlyForRawGoods()
        {
            var raw = Buildable(false, false);
            for (ulong seed = 1; seed <= 20; seed++)
            {
                var o = OrderRoller.Roll(3, new RngStream(seed), raw);
                Assert.Greater(o.Lines.Length, 0);
                foreach (var line in o.Lines)
                    Assert.That(line.material, Is.EqualTo(MaterialKind.Wood).Or.EqualTo(MaterialKind.Metal).Or.EqualTo(MaterialKind.Ore));
            }
        }

        [Test]
        public void OrderRoller_SameSeed_SameOrder()
        {
            for (int rank = 0; rank <= 5; rank++)
            {
                var a = OrderRoller.Roll(rank, new RngStream(42), AllBuildable());
                var b = OrderRoller.Roll(rank, new RngStream(42), AllBuildable());
                Assert.AreEqual(a.Lines.Length, b.Lines.Length);
                Assert.AreEqual(a.Bonus, b.Bonus);
                for (int i = 0; i < a.Lines.Length; i++)
                {
                    Assert.AreEqual(a.Lines[i].material, b.Lines[i].material);
                    Assert.AreEqual(a.Lines[i].wanted, b.Lines[i].wanted);
                }
            }
        }

        /// <summary>Piece 3, Task 10: over 50 seeds, a rank 3 order rolls planks, charcoal and nails (the stations' products) as well.</summary>
        [Test]
        public void Orders_RollPlanksCharcoalAndNails()
        {
            var seen = new System.Collections.Generic.HashSet<MaterialKind>();
            for (ulong seed = 1; seed <= 50; seed++)
                foreach (var line in OrderRoller.Roll(3, new RngStream(seed), AllBuildable()).Lines)
                    seen.Add(line.material);
            Assert.IsTrue(seen.Contains(MaterialKind.Planks), "planks");
            Assert.IsTrue(seen.Contains(MaterialKind.Charcoal), "charcoal");
            Assert.IsTrue(seen.Contains(MaterialKind.Nails), "nails");
        }

        [Test]
        public void OrderRoller_NeverRollsAMaterialTheBuildCantMake()
        {
            // The build with no stations yet (the old list): only what the player can make by hand.
            var withoutStations = new[] { MaterialKind.Wood, MaterialKind.Metal, MaterialKind.Ore, MaterialKind.Ingot, MaterialKind.Coffin };
            for (ulong seed = 1; seed <= 200; seed++)
            {
                var o = OrderRoller.Roll(3, new RngStream(seed), withoutStations);
                Assert.Greater(o.Lines.Length, 0);
                foreach (var line in o.Lines)
                    Assert.That(line.material, Is.Not.EqualTo(MaterialKind.Planks)
                        .And.Not.EqualTo(MaterialKind.Charcoal).And.Not.EqualTo(MaterialKind.Nails));
            }
        }

        [Test]
        public void OrderRoller_AmountsWithinThePool()
        {
            bool sawWoodMax = false, sawWoodMin = false;
            for (ulong seed = 1; seed <= 200; seed++)
            {
                var o = OrderRoller.Roll(0, new RngStream(seed), AllBuildable());
                Assert.That(o.Lines.Length, Is.InRange(1, 2));
                Assert.AreEqual(40, o.Bonus);
                Assert.AreEqual(0, o.Rank);
                var seen = new System.Collections.Generic.HashSet<MaterialKind>();
                foreach (var line in o.Lines)
                {
                    Assert.IsTrue(seen.Add(line.material), "distinct materials");
                    if (line.material == MaterialKind.Wood)
                    {
                        Assert.That(line.wanted, Is.InRange(12, 20));
                        sawWoodMin |= line.wanted == 12; sawWoodMax |= line.wanted == 20;
                    }
                    else
                    {
                        Assert.AreEqual(MaterialKind.Metal, line.material);
                        Assert.That(line.wanted, Is.InRange(4, 8));
                    }
                }
            }
            Assert.IsTrue(sawWoodMin && sawWoodMax, "inclusive ends are reachable");
        }

        [Test]
        public void OrderRoller_NothingBuildableAtRank_FallsBackToALowerRank()
        {
            // Rank 4 needs Nails, Ingot or Coffin; with only Wood buildable the highest lower pool with Wood is rank 2
            // (Wood 30-50, 2 lines asked but only one entry fits). The order keeps the asked rank and its bonus.
            for (ulong seed = 1; seed <= 200; seed++)
            {
                var o = OrderRoller.Roll(4, new RngStream(seed), new[] { MaterialKind.Wood });
                Assert.AreEqual(1, o.Lines.Length);
                Assert.AreEqual(MaterialKind.Wood, o.Lines[0].material);
                Assert.That(o.Lines[0].wanted, Is.InRange(30, 50));
                Assert.AreEqual(1500, o.Bonus);
                Assert.AreEqual(4, o.Rank);
            }
        }

        [Test]
        public void OrderRoller_NothingBuildableAnywhere_GivesNoLines()
        {
            var o = OrderRoller.Roll(2, new RngStream(7), new MaterialKind[0]);
            Assert.AreEqual(0, o.Lines.Length);
        }
    }
}
