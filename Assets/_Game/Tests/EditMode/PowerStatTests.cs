using GraveyardShift.Core.Stats;
using GraveyardShift.Data;
using NUnit.Framework;
using UnityEditor;

namespace GraveyardShift.Tests
{
    /// <summary>The power stats (core-loop Task 4): every new id has a base in the config.</summary>
    public class PowerStatTests
    {
        static float? BaseOf(GameConfig c, StatId id)
        {
            foreach (var b in c.baseStats) if (b.stat == id) return b.value;
            return null;
        }

        [Test]
        public void EveryPowerStat_HasABaseInTheConfig()
        {
            var c = AssetDatabase.LoadAssetAtPath<GameConfig>("Assets/_Game/Data/GameConfig.asset");
            Assert.NotNull(c);
            var expected = new (StatId id, float v)[]
            {
                (StatId.ManaMax, 100), (StatId.ManaRegen, 0), (StatId.ManaCostMult, 1), (StatId.ManaPerDeposit, 0),
                (StatId.GraspStrength, 3), (StatId.GraspMaxTargets, 3), (StatId.GraspCost, 5), (StatId.GraspCooldown, 1),
                (StatId.RaiseDead, 0), (StatId.RaiseRange, 6), (StatId.RaiseStrength, 1), (StatId.RaiseCap, 2),
                (StatId.RaiseCost, 25), (StatId.RaiseCooldown, 1), (StatId.RaiseMaxTargets, 1), (StatId.RaiseDuration, 30),
                (StatId.RaiseUntilClockOff, 0), (StatId.RaiseDiggers, 0), (StatId.RaiseLoggers, 0), (StatId.RaiseMiners, 0),
                (StatId.RaiseCarpenters, 0), (StatId.RaiseInterns, 0),
                (StatId.ShovelOwned, 0), (StatId.ShovelRange, 6), (StatId.ShovelStrength, 1), (StatId.ShovelSpeed, 1),
                (StatId.ShovelMaxTargets, 1), (StatId.ShovelCost, 15), (StatId.ShovelCooldown, 1.5f),
                (StatId.AxeOwned, 0), (StatId.AxeRange, 6), (StatId.AxeStrength, 1.5f), (StatId.SpectralAxeSpeed, 1),
                (StatId.AxeMaxTargets, 1), (StatId.AxeCost, 15), (StatId.AxeCooldown, 1.5f),
                (StatId.PickOwned, 0), (StatId.PickRange, 6), (StatId.PickStrength, 1.5f), (StatId.SpectralPickSpeed, 1),
                (StatId.PickMaxTargets, 1), (StatId.PickCost, 15), (StatId.PickCooldown, 1.5f),
            };
            foreach (var (id, v) in expected)
            {
                var got = BaseOf(c, id);
                Assert.IsTrue(got.HasValue, id + " has no base");
                Assert.AreEqual(v, got.Value, 1e-4f, id.ToString());
            }
        }

        [Test]
        public void PowerStatIds_AreAppendOnlyFrom77()
        {
            Assert.AreEqual(76, (int)StatId.CarpenterWorkSpeed);
            Assert.AreEqual(77, (int)StatId.ManaMax);
            Assert.AreEqual(119, (int)StatId.PickCooldown);
        }

        /// <summary>The station stats (120-137) are appended after the powers' and each has a base in the config.</summary>
        [Test]
        public void StationStats_AreAppended_AndEachHasABase()
        {
            Assert.AreEqual(120, (int)StatId.KilnBuilt);
            Assert.AreEqual(137, (int)StatId.SmithWorkSpeed);
            var c = AssetDatabase.LoadAssetAtPath<GameConfig>("Assets/_Game/Data/GameConfig.asset");
            Assert.NotNull(c);
            for (int id = (int)StatId.KilnBuilt; id <= (int)StatId.SmithWorkSpeed; id++)
                Assert.IsTrue(BaseOf(c, (StatId)id).HasValue, (StatId)id + " has no base");
        }
    }
}
