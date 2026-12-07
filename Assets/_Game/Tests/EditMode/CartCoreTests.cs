using GraveyardShift.Core.Carts;
using GraveyardShift.Data;
using NUnit.Framework;

namespace GraveyardShift.Tests
{
    /// <summary>Task 8 of the map rebuild: the ghost cart's rules and the stop choice, in plain C#.</summary>
    public class CartCoreTests
    {
        static CartCore Cart(float length = 120f, int capacity = 12, float speed = 6f) =>
            new CartCore(length) { Capacity = capacity, Speed = speed };

        static void Run(CartCore c, float seconds, float dt = 0.1f)
        {
            for (float t = 0f; t < seconds - 1e-4f; t += dt) c.Tick(dt, true);
        }

        [Test]
        public void Waits_UntilFull_ThenLeaves()
        {
            var c = Cart();
            Assert.IsTrue(c.TryLoad(8));
            c.Tick(1f, true);
            Assert.AreEqual(CartState.Waiting, c.State);
            Assert.IsTrue(c.TryLoad(4));
            Assert.AreEqual(12, c.UsedSlots);
            c.Tick(0.1f, true);
            Assert.AreEqual(CartState.Outbound, c.State);
        }

        [Test]
        public void ARefusedItem_SendsItAtOnce()
        {
            var c = Cart();
            Assert.IsTrue(c.TryLoad(10));
            Assert.IsFalse(c.TryLoad(3), "does not fit");
            Assert.AreEqual(10, c.UsedSlots, "nothing loaded");
            Assert.IsTrue(c.DepartNow);
            c.Tick(0.1f, true);
            Assert.AreEqual(CartState.Outbound, c.State);
            Assert.IsFalse(c.DepartNow, "clears on leaving");
        }

        [Test]
        public void AnEmptyCart_AlwaysTakesItsFirstItem()
        {
            var c = Cart(capacity: 12);
            Assert.IsTrue(c.TryLoad(20));
            Assert.AreEqual(20, c.UsedSlots);
            c.Tick(0.1f, true);
            Assert.AreEqual(CartState.Outbound, c.State, "over capacity counts as full");
        }

        [Test]
        public void LoadingOnlyWorksWhileWaiting()
        {
            var c = Cart();
            c.TryLoad(2);
            c.Tick(PartLoad() + 0.1f, true);
            Assert.AreEqual(CartState.Outbound, c.State);
            Assert.IsFalse(c.TryLoad(1));
            Assert.AreEqual(2, c.UsedSlots);
        }

        static float PartLoad() => CartCore.PartLoadWait;

        [Test]
        public void APartLoad_Leaves20sAfterTheLastItem()
        {
            var c = Cart();
            c.TryLoad(2);
            Run(c, 10f);
            c.TryLoad(2); // timer restarts
            Run(c, 19f);
            Assert.AreEqual(CartState.Waiting, c.State);
            Run(c, 1.5f);
            Assert.AreEqual(CartState.Outbound, c.State);
        }

        [Test]
        public void AnEmptyCart_NeverLeaves()
        {
            var c = Cart();
            Run(c, 60f);
            Assert.AreEqual(CartState.Waiting, c.State);
        }

        [Test]
        public void TravelTime_IsLengthOverSpeed()
        {
            var c = Cart(120f, 12, 6f);
            c.TryLoad(12);
            float t = 0f;
            while (c.State != CartState.Tipping && t < 100f) { c.Tick(0.1f, true); t += 0.1f; }
            Assert.AreEqual(20f, t, 0.11f, "out");
            Assert.IsTrue(c.TakeTipped());
            Assert.IsFalse(c.TakeTipped(), "once per tip");
            Assert.AreEqual(0, c.UsedSlots);
            float tip = 0f;
            while (c.State == CartState.Tipping && tip < 10f) { c.Tick(0.1f, true); tip += 0.1f; }
            Assert.AreEqual(CartCore.TipSeconds, tip, 0.11f, "tip");
            float back = 0f;
            while (c.State == CartState.Returning && back < 100f) { c.Tick(0.1f, true); back += 0.1f; }
            Assert.AreEqual(20f, back, 0.11f, "back");
            Assert.AreEqual(CartState.Waiting, c.State);
            Assert.AreEqual(0f, c.Position, 1e-4f);
        }

        [Test]
        public void NothingMoves_OutsideRunning()
        {
            var c = Cart();
            c.TryLoad(12);
            for (int i = 0; i < 100; i++) c.Tick(0.1f, false);
            Assert.AreEqual(CartState.Waiting, c.State);
            c.Tick(0.1f, true);
            c.Tick(1f, false);
            Assert.AreEqual(CartState.Outbound, c.State);
            Assert.AreEqual(0.6f, c.Position, 1e-3f);
        }

        [Test]
        public void ResetToStop_EmptiesTheCart()
        {
            var c = Cart();
            c.TryLoad(12);
            Run(c, 5f);
            c.ResetToStop();
            Assert.AreEqual(CartState.Waiting, c.State);
            Assert.AreEqual(0f, c.Position);
            Assert.AreEqual(0, c.UsedSlots);
            Assert.IsFalse(c.DepartNow);
        }

        [Test]
        public void ChooseStop_TakesAStopOnlyIfItIsAShorterWalk()
        {
            var walks = new[] { 30f, 12f, 20f };
            var usable = new[] { true, true, true };
            Assert.AreEqual(1, CartRouting.ChooseStop(40f, walks, usable));
            Assert.AreEqual(-1, CartRouting.ChooseStop(12f, walks, usable), "equal is not shorter");
            Assert.AreEqual(-1, CartRouting.ChooseStop(5f, walks, usable));
            usable[1] = false;
            Assert.AreEqual(2, CartRouting.ChooseStop(40f, walks, usable));
            Assert.AreEqual(-1, CartRouting.ChooseStop(40f, new float[0], new bool[0]));
        }

        [Test]
        public void ClockOff_SettlesEveryCartByDestination()
        {
            Assert.AreEqual(CartRouting.Settle.PayNow, CartRouting.ClockOff(CartDestination.Portal, false));
            Assert.AreEqual(CartRouting.Settle.PayNow, CartRouting.ClockOff(CartDestination.Portal, true));
            Assert.AreEqual(CartRouting.Settle.PayNow, CartRouting.ClockOff(CartDestination.Depot, false));
            Assert.AreEqual(CartRouting.Settle.ToDepot, CartRouting.ClockOff(CartDestination.Depot, true));
        }
    }
}
