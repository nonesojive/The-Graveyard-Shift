using GraveyardShift.Core.Powers;
using GraveyardShift.Core.Stats;
using NUnit.Framework;

namespace GraveyardShift.Tests
{
    public class PowerLeverTests
    {
        static StatSheet Sheet()
        {
            var s = new StatSheet();
            s.SetBase(StatId.ManaCostMult, 1f);
            return s;
        }

        [Test]
        public void EachSpellReadsItsStats()
        {
            var s = Sheet();
            s.SetBase(StatId.ShovelRange, 6); s.SetBase(StatId.ShovelMaxTargets, 2); s.SetBase(StatId.ShovelStrength, 3);
            s.SetBase(StatId.ShovelSpeed, 4); s.SetBase(StatId.ShovelCost, 15); s.SetBase(StatId.ShovelCooldown, 1.5f); s.SetBase(StatId.ShovelOwned, 1);
            s.SetBase(StatId.AxeRange, 7); s.SetBase(StatId.AxeMaxTargets, 3); s.SetBase(StatId.AxeStrength, 2);
            s.SetBase(StatId.SpectralAxeSpeed, 5); s.SetBase(StatId.AxeCost, 16); s.SetBase(StatId.AxeCooldown, 2.5f); s.SetBase(StatId.AxeOwned, 1);
            s.SetBase(StatId.PickRange, 8); s.SetBase(StatId.PickMaxTargets, 4); s.SetBase(StatId.PickStrength, 1.5f);
            s.SetBase(StatId.SpectralPickSpeed, 2); s.SetBase(StatId.PickCost, 17); s.SetBase(StatId.PickCooldown, 3.5f);
            s.SetBase(StatId.RaiseRange, 9); s.SetBase(StatId.RaiseMaxTargets, 5); s.SetBase(StatId.RaiseCost, 25); s.SetBase(StatId.RaiseCooldown, 4.5f);
            s.SetBase(StatId.PullRange, 10); s.SetBase(StatId.GraspMaxTargets, 6); s.SetBase(StatId.GraspCost, 5); s.SetBase(StatId.GraspCooldown, 0.5f);

            Assert.AreEqual(6f, PowerLevers.Range(s, Spell.SpectralShovel));
            Assert.AreEqual(7f, PowerLevers.Range(s, Spell.SpectralAxe));
            Assert.AreEqual(8f, PowerLevers.Range(s, Spell.SpectralPick));
            Assert.AreEqual(9f, PowerLevers.Range(s, Spell.RaiseDead));
            Assert.AreEqual(10f, PowerLevers.Range(s, Spell.Grasp));

            Assert.AreEqual(2, PowerLevers.MaxTargets(s, Spell.SpectralShovel));
            Assert.AreEqual(3, PowerLevers.MaxTargets(s, Spell.SpectralAxe));
            Assert.AreEqual(4, PowerLevers.MaxTargets(s, Spell.SpectralPick));
            Assert.AreEqual(5, PowerLevers.MaxTargets(s, Spell.RaiseDead));
            Assert.AreEqual(6, PowerLevers.MaxTargets(s, Spell.Grasp));

            Assert.AreEqual(15f, PowerLevers.Cost(s, Spell.SpectralShovel));
            Assert.AreEqual(16f, PowerLevers.Cost(s, Spell.SpectralAxe));
            Assert.AreEqual(17f, PowerLevers.Cost(s, Spell.SpectralPick));
            Assert.AreEqual(25f, PowerLevers.Cost(s, Spell.RaiseDead));
            Assert.AreEqual(5f, PowerLevers.Cost(s, Spell.Grasp));

            Assert.AreEqual(1.5f, PowerLevers.Cooldown(s, Spell.SpectralShovel));
            Assert.AreEqual(2.5f, PowerLevers.Cooldown(s, Spell.SpectralAxe));
            Assert.AreEqual(3.5f, PowerLevers.Cooldown(s, Spell.SpectralPick));
            Assert.AreEqual(4.5f, PowerLevers.Cooldown(s, Spell.RaiseDead));
            Assert.AreEqual(0.5f, PowerLevers.Cooldown(s, Spell.Grasp));

            Assert.AreEqual(12f, PowerLevers.WorkPerSecond(s, Spell.SpectralShovel));
            Assert.AreEqual(10f, PowerLevers.WorkPerSecond(s, Spell.SpectralAxe));
            Assert.AreEqual(3f, PowerLevers.WorkPerSecond(s, Spell.SpectralPick));
            Assert.AreEqual(0f, PowerLevers.WorkPerSecond(s, Spell.RaiseDead));
            Assert.AreEqual(0f, PowerLevers.WorkPerSecond(s, Spell.Grasp));
        }

        [Test]
        public void Owned_ReadsTheFlags_AndTheGraspIsAlwaysOwned()
        {
            var s = Sheet();
            Assert.IsFalse(PowerLevers.Owned(s, Spell.SpectralShovel));
            Assert.IsFalse(PowerLevers.Owned(s, Spell.SpectralAxe));
            Assert.IsFalse(PowerLevers.Owned(s, Spell.SpectralPick));
            Assert.IsFalse(PowerLevers.Owned(s, Spell.RaiseDead));
            Assert.IsTrue(PowerLevers.Owned(s, Spell.Grasp));
            s.SetBase(StatId.ShovelOwned, 1); s.SetBase(StatId.AxeOwned, 1); s.SetBase(StatId.PickOwned, 1); s.SetBase(StatId.RaiseDead, 1);
            Assert.IsTrue(PowerLevers.Owned(s, Spell.SpectralShovel));
            Assert.IsTrue(PowerLevers.Owned(s, Spell.SpectralAxe));
            Assert.IsTrue(PowerLevers.Owned(s, Spell.SpectralPick));
            Assert.IsTrue(PowerLevers.Owned(s, Spell.RaiseDead));
        }

        [Test]
        public void Cost_MultipliesByManaCostMult_AndNeverGoesBelowZero()
        {
            var s = Sheet();
            s.SetBase(StatId.ShovelCost, 15);
            s.SetBase(StatId.ManaCostMult, 0.8f);
            Assert.AreEqual(12f, PowerLevers.Cost(s, Spell.SpectralShovel), 1e-4f);
            s.AddModifier(new StatModifier(StatId.ShovelCost, StatOp.Add, -100f, this));
            Assert.AreEqual(0f, PowerLevers.Cost(s, Spell.SpectralShovel));
            s.SetBase(StatId.ManaCostMult, -2f);
            Assert.AreEqual(0f, PowerLevers.Cost(s, Spell.Grasp));
        }

        [Test]
        public void MaxTargets_RoundsToNearest_AndIsNeverNegative()
        {
            var s = Sheet();
            s.SetBase(StatId.GraspMaxTargets, 2.6f);
            Assert.AreEqual(3, PowerLevers.MaxTargets(s, Spell.Grasp));
            s.SetBase(StatId.GraspMaxTargets, 2.4f);
            Assert.AreEqual(2, PowerLevers.MaxTargets(s, Spell.Grasp));
            s.SetBase(StatId.GraspMaxTargets, -3f);
            Assert.AreEqual(0, PowerLevers.MaxTargets(s, Spell.Grasp));
        }
    }
}
