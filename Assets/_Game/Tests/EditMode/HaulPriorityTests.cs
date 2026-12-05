using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Orders;
using GraveyardShift.Gameplay.Minions;
using NUnit.Framework;

namespace GraveyardShift.Tests
{
    /// <summary>What a zombie hauler picks first: the order's materials, then remains, then other materials.</summary>
    public class HaulPriorityTests
    {
        static ShiftOrder WantsWood(double n) => new ShiftOrder(1, 100, new OrderLine(MaterialKind.Wood, n));

        [Test]
        public void OrderMaterialFirst()
        {
            var o = WantsWood(10);
            Assert.AreEqual(0, HaulPriority.Of(LootKind.Goods, MaterialKind.Wood, o, true, 0));
            Assert.Less(HaulPriority.Of(LootKind.Goods, MaterialKind.Wood, o, true, 0),
                        HaulPriority.Of(LootKind.Remains, MaterialKind.None, o, true, 0));
        }

        [Test]
        public void ThenRemains()
        {
            Assert.AreEqual(1, HaulPriority.Of(LootKind.Remains, MaterialKind.None, WantsWood(10), true, 0));
            Assert.AreEqual(1, HaulPriority.Of(LootKind.Goods, MaterialKind.Coffin, WantsWood(10), false, 0), "a crate nobody ordered ships like remains");
        }

        [Test]
        public void MaterialsAfterTheOrderAndTheRemains()
        {
            var o = WantsWood(2);
            o.Deliver(MaterialKind.Wood, 2);
            Assert.IsTrue(o.Met);
            Assert.AreEqual(2, HaulPriority.Of(LootKind.Goods, MaterialKind.Ore, o, false, 0));
            Assert.AreEqual(int.MaxValue, HaulPriority.Of(LootKind.Goods, MaterialKind.Ore, o, true, 0), "remains still lie free");
        }

        [Test]
        public void UnneededMaterialLeft_WhileTheOrderIsShort()
        {
            Assert.AreEqual(int.MaxValue, HaulPriority.Of(LootKind.Goods, MaterialKind.Ore, WantsWood(10), false, 0));
        }

        [Test]
        public void NoOrder_RemainsThenMaterials()
        {
            Assert.AreEqual(1, HaulPriority.Of(LootKind.Remains, MaterialKind.None, null, true, 0));
            Assert.AreEqual(2, HaulPriority.Of(LootKind.Goods, MaterialKind.Wood, null, true, 0));
            Assert.AreEqual(2, HaulPriority.Of(LootKind.Goods, MaterialKind.Wood, null, false, 0));
        }

        [Test]
        public void CarriedUnitsCountTowardTheOrder()
        {
            var o = WantsWood(5);
            Assert.AreEqual(0, HaulPriority.Of(LootKind.Goods, MaterialKind.Wood, o, false, 4));
            Assert.AreEqual(int.MaxValue, HaulPriority.Of(LootKind.Goods, MaterialKind.Wood, o, false, 5), "already on its way");
        }

        static ShiftOrder WantsIngots(double n) => new ShiftOrder(1, 100, new OrderLine(MaterialKind.Ingot, n));
        static ShiftOrder WantsCoffins(double n) => new ShiftOrder(1, 100, new OrderLine(MaterialKind.Coffin, n));

        [Test]
        public void OreForAShortIngotLine_WithAStoker_IsFirst()
        {
            Assert.AreEqual(0, HaulPriority.Of(LootKind.Goods, MaterialKind.Ore, WantsIngots(4), true, 0, smelterFeeds: true));
            Assert.AreEqual(0, HaulPriority.Of(LootKind.Goods, MaterialKind.Wood, WantsIngots(4), true, 0, smelterFeeds: true), "fuel");
        }

        [Test]
        public void OreForAShortIngotLine_WithoutAStoker_IsLeft()
        {
            Assert.AreEqual(int.MaxValue, HaulPriority.Of(LootKind.Goods, MaterialKind.Ore, WantsIngots(4), false, 0));
            Assert.AreEqual(int.MaxValue, HaulPriority.Of(LootKind.Goods, MaterialKind.Ore, WantsIngots(4), false, 0, benchFeeds: true));
        }

        [Test]
        public void WoodForAShortCoffinLine_WithBenchSupply_IsFirst_AndWithoutIsLeft()
        {
            Assert.AreEqual(0, HaulPriority.Of(LootKind.Goods, MaterialKind.Wood, WantsCoffins(3), true, 0, benchFeeds: true));
            Assert.AreEqual(0, HaulPriority.Of(LootKind.Goods, MaterialKind.Ingot, WantsCoffins(3), true, 0, benchFeeds: true));
            Assert.AreEqual(int.MaxValue, HaulPriority.Of(LootKind.Goods, MaterialKind.Wood, WantsCoffins(3), false, 0));
        }

        [Test]
        public void Feeders_StopOnceTheLineIsMet()
        {
            var o = WantsIngots(1);
            o.Deliver(MaterialKind.Ingot, 1);
            Assert.AreEqual(2, HaulPriority.Of(LootKind.Goods, MaterialKind.Ore, o, false, 0, smelterFeeds: true));
        }

        [Test]
        public void AStandIn_CountsForTheLineItFills()
        {
            var o = new ShiftOrder(1, 100, new OrderLine(MaterialKind.Metal, 3));
            Assert.AreEqual(0, HaulPriority.Of(LootKind.Goods, MaterialKind.Ingot, o, true, 0));
        }
    }
}
