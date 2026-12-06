using System;
using GraveyardShift.Core.Orders;
using NUnit.Framework;

namespace GraveyardShift.Tests
{
    public class ShiftOrderTests
    {
        static ShiftOrder Order(double bonus, params OrderLine[] lines) => new ShiftOrder(1, bonus, lines);

        [Test]
        public void Deliver_RawWood_FillsTheWoodLine()
        {
            var o = Order(100, new OrderLine(MaterialKind.Wood, 30));
            o.Deliver(MaterialKind.Wood, 12);
            Assert.AreEqual(12, o.Lines[0].delivered, 1e-9);
            Assert.IsFalse(o.Met);
        }

        [Test]
        public void Deliver_IngotFillsAMetalLine()
        {
            var o = Order(100, new OrderLine(MaterialKind.Metal, 10));
            o.Deliver(MaterialKind.Ingot, 3);
            Assert.AreEqual(3, o.Lines[0].delivered, 1e-9);
        }

        [Test]
        public void Deliver_NailsFillAnIngotLine_ThenMetal()
        {
            var o = Order(100, new OrderLine(MaterialKind.Ingot, 2), new OrderLine(MaterialKind.Metal, 5));
            // A nail is a quarter ingot: 8 nails fill the ingot line, the other 4 are 1 Metal.
            double credited = o.Deliver(MaterialKind.Nails, 12);
            Assert.AreEqual(2, o.Lines[0].delivered, 1e-9);
            Assert.AreEqual(1, o.Lines[1].delivered, 1e-9);
            Assert.AreEqual(12, credited, 1e-9);
        }

        [Test]
        public void Deliver_FillsTheMostSpecificLineFirst()
        {
            var o = Order(100, new OrderLine(MaterialKind.Ingot, 1), new OrderLine(MaterialKind.Metal, 1));
            o.Deliver(MaterialKind.Ingot, 1);
            Assert.AreEqual(1, o.Lines[0].delivered, 1e-9);
            Assert.AreEqual(0, o.Lines[1].delivered, 1e-9);
        }

        [Test]
        public void Deliver_CoffinsNeverStandIn()
        {
            var o = Order(100, new OrderLine(MaterialKind.Planks, 4));
            double credited = o.Deliver(MaterialKind.Coffin, 1);
            Assert.AreEqual(0, o.Lines[0].delivered, 1e-9);
            Assert.AreEqual(0, credited, 1e-9);
            Assert.AreEqual(1, o.Over, 1e-9);
        }

        [Test]
        public void Deliver_PastTheOrder_IsOver()
        {
            var o = Order(100, new OrderLine(MaterialKind.Wood, 10));
            double credited = o.Deliver(MaterialKind.Wood, 16);
            Assert.IsTrue(o.Met);
            Assert.AreEqual(6, o.Over, 1e-9);
            Assert.AreEqual(10, credited, 1e-9);
        }

        [Test]
        public void StillNeeds_IsTrueWhileAStandInLineIsShort()
        {
            var o = Order(100, new OrderLine(MaterialKind.Metal, 2));
            Assert.IsTrue(o.StillNeeds(MaterialKind.Ingot));
            Assert.IsFalse(o.StillNeeds(MaterialKind.Wood));
            o.Deliver(MaterialKind.Ingot, 2);
            Assert.IsFalse(o.StillNeeds(MaterialKind.Ingot));
        }

        [Test]
        public void TotalWanted_SumsTheLines()
        {
            var o = Order(100, new OrderLine(MaterialKind.Wood, 4), new OrderLine(MaterialKind.Metal, 6));
            Assert.AreEqual(10, o.TotalWanted, 1e-9);
        }

        [Test]
        public void Payout_Missed_IsZero()
        {
            var o = Order(100, new OrderLine(MaterialKind.Wood, 10));
            o.Deliver(MaterialKind.Wood, 9);
            Assert.AreEqual(0, o.Payout(), 1e-9);
        }

        [Test]
        public void Payout_MetExactly_IsTheBonus()
        {
            var o = Order(100, new OrderLine(MaterialKind.Wood, 10));
            o.Deliver(MaterialKind.Wood, 10);
            Assert.AreEqual(100, o.Payout(), 1e-9);
        }

        [Test]
        public void Payout_OverDelivery_Diminishes()
        {
            var o = Order(100, new OrderLine(MaterialKind.Wood, 10));
            o.Deliver(MaterialKind.Wood, 20);
            Assert.AreEqual(100 + 50 * (1 - Math.Exp(-1)), o.Payout(), 1e-6);
            Assert.AreEqual(131.6, o.Payout(), 0.1);
            o.Deliver(MaterialKind.Wood, 1000);
            Assert.LessOrEqual(o.Payout(), 150); // the asymptote; in doubles it rounds to exactly 150 by Over 1000
            Assert.Greater(o.Payout(), 149.9);
        }
    }
}
