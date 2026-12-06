using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Orders;
using GraveyardShift.Core.Stations;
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

        /// <summary>The kiln and the smelter (Stoker) and the sawmill, press and bench (Workshop Supply), open or not.</summary>
        static StationView[] Stations(bool stoker, bool supply) => new[]
        {
            StationView.Of(StationRecipes.Kiln, stoker, 8),
            StationView.Of(StationRecipes.Smelter, stoker, 8, 8),
            StationView.Of(StationRecipes.Sawmill, supply, 8),
            StationView.Of(StationRecipes.NailPress, supply, 4),
            StationView.Of(StationRecipes.Bench, supply, 12, 12),
        };

        [Test]
        public void OreForAShortIngotLine_WithAStoker_IsFirst()
        {
            Assert.AreEqual(0, HaulPriority.Of(LootKind.Goods, MaterialKind.Ore, WantsIngots(4), true, 0, Stations(true, false)));
            Assert.AreEqual(0, HaulPriority.Of(LootKind.Goods, MaterialKind.Charcoal, WantsIngots(4), true, 0, Stations(true, false)), "fuel");
            Assert.AreEqual(0, HaulPriority.Of(LootKind.Goods, MaterialKind.Wood, WantsIngots(4), true, 0, Stations(true, false)), "wood for the kiln's charcoal");
        }

        [Test]
        public void OreForAShortIngotLine_WithoutAStoker_IsLeft()
        {
            Assert.AreEqual(int.MaxValue, HaulPriority.Of(LootKind.Goods, MaterialKind.Ore, WantsIngots(4), false, 0));
            Assert.AreEqual(int.MaxValue, HaulPriority.Of(LootKind.Goods, MaterialKind.Ore, WantsIngots(4), false, 0, Stations(false, true)));
        }

        [Test]
        public void PlanksAndNailsForAShortCoffinLine_WithBenchSupply_AreFirst_AndWithoutAreLeft()
        {
            Assert.AreEqual(0, HaulPriority.Of(LootKind.Goods, MaterialKind.Planks, WantsCoffins(3), true, 0, Stations(false, true)));
            Assert.AreEqual(0, HaulPriority.Of(LootKind.Goods, MaterialKind.Nails, WantsCoffins(3), true, 0, Stations(false, true)));
            Assert.AreEqual(int.MaxValue, HaulPriority.Of(LootKind.Goods, MaterialKind.Planks, WantsCoffins(3), false, 0));
        }

        [Test]
        public void Feeders_StopOnceTheLineIsMet()
        {
            var o = WantsIngots(1);
            o.Deliver(MaterialKind.Ingot, 1);
            Assert.AreEqual(2, HaulPriority.Of(LootKind.Goods, MaterialKind.Ore, o, false, 0, Stations(true, true)));
        }

        [Test]
        public void AStandIn_CountsForTheLineItFills()
        {
            var o = new ShiftOrder(1, 100, new OrderLine(MaterialKind.Metal, 3));
            Assert.AreEqual(0, HaulPriority.Of(LootKind.Goods, MaterialKind.Ingot, o, true, 0));
        }
    }
}
