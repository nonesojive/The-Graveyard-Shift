using GraveyardShift.Core.Powers;
using NUnit.Framework;

namespace GraveyardShift.Tests
{
    public class ManaPoolTests
    {
        static ManaPool Make(float max = 100f)
        {
            var m = new ManaPool();
            m.SetMax(max);
            m.Refill();
            return m;
        }

        [Test]
        public void SpendRefillRegen()
        {
            var m = Make();
            Assert.IsTrue(m.TrySpend(30f));
            Assert.AreEqual(70f, m.Current, 1e-4f);
            Assert.IsFalse(m.CanAfford(80f));
            Assert.IsFalse(m.TrySpend(80f), "short: refused");
            Assert.AreEqual(70f, m.Current, 1e-4f, "and nothing spent");
            m.Tick(2f, 5f);
            Assert.AreEqual(80f, m.Current, 1e-4f);
            m.Refill();
            Assert.AreEqual(100f, m.Current, 1e-4f);
            m.Gain(50f);
            Assert.AreEqual(100f, m.Current, 1e-4f, "never past the max");
        }

        [Test]
        public void LoweringMaxClampsCurrent()
        {
            var m = Make();
            m.SetMax(60f);
            Assert.AreEqual(60f, m.Max, 1e-4f);
            Assert.AreEqual(60f, m.Current, 1e-4f);
            m.SetMax(200f);
            Assert.AreEqual(60f, m.Current, 1e-4f, "a higher max does not fill the pool");
        }

        [Test]
        public void NoRegenWithZeroRate_AndTheExactBalanceIsAffordable()
        {
            var m = Make();
            m.TrySpend(100f);
            m.Tick(10f, 0f);
            Assert.AreEqual(0f, m.Current, 1e-4f);
            m.Gain(25f);
            Assert.IsTrue(m.TrySpend(25f));
            Assert.AreEqual(0f, m.Current, 1e-4f);
        }
    }
}
