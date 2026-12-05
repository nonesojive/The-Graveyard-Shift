using System;
using GraveyardShift.Core.Orders;
using NUnit.Framework;

namespace GraveyardShift.Tests
{
    public class PromotionTests
    {
        [Test]
        public void Promotions_ThreeMarks_OpenRank1()
        {
            var p = new Promotions();
            p.AddMark(); p.AddMark();
            Assert.IsFalse(p.CanPromoteTo(1));
            p.AddMark();
            Assert.IsTrue(p.CanPromoteTo(1));
        }

        [Test]
        public void Promotions_PromoteResetsMarks()
        {
            var p = new Promotions();
            for (int i = 0; i < 4; i++) p.AddMark();
            p.Promote();
            Assert.AreEqual(1, p.Rank);
            Assert.AreEqual(0, p.Marks);
        }

        [Test]
        public void Promotions_CanPromoteToOnlyTheNextRank()
        {
            var p = new Promotions();
            for (int i = 0; i < 6; i++) p.AddMark();
            Assert.IsFalse(p.CanPromoteTo(2));
            Assert.IsFalse(p.CanPromoteTo(0));
        }

        [Test]
        public void Promotions_PromoteWithoutMarks_Throws()
        {
            var p = new Promotions();
            Assert.Throws<InvalidOperationException>(() => p.Promote());
        }

        [Test]
        public void Promotions_TopRank_CannotPromoteFurther()
        {
            var p = new Promotions();
            p.Restore(Promotions.TopRank, 9);
            Assert.IsFalse(p.CanPromoteTo(Promotions.TopRank + 1));
            Assert.Throws<InvalidOperationException>(() => p.Promote());
        }

        [Test]
        public void Promotions_Restore_PutsRankAndMarksBack()
        {
            var p = new Promotions();
            p.Restore(3, 2);
            Assert.AreEqual(3, p.Rank);
            Assert.AreEqual(2, p.Marks);
        }
    }
}
