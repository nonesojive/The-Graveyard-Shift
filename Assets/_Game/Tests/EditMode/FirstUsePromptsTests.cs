using GraveyardShift.Core.Powers;
using GraveyardShift.Core.Stats;
using NUnit.Framework;

namespace GraveyardShift.Tests
{
    /// <summary>Which first-use prompt is due (piece 2, Task 9): owned and unused, one at a time, the newest bought first.</summary>
    public class FirstUsePromptsTests
    {
        static StatSheet Sheet(params StatId[] flags)
        {
            var s = new StatSheet();
            foreach (var f in flags) s.SetBase(f, 1f);
            return s;
        }

        [Test]
        public void NothingOwned_NoPrompt()
        {
            Assert.IsNull(FirstUsePrompts.Pick(Sheet(), new System.Collections.Generic.List<string>(), null));
            Assert.IsNull(FirstUsePrompts.Pick(null, null, null));
        }

        [Test]
        public void OwnedAndUnused_Shows_UsedHides()
        {
            var s = Sheet(StatId.RaiseDead);
            Assert.AreEqual(FirstUsePrompts.Raise, FirstUsePrompts.Pick(s, new System.Collections.Generic.List<string>(), null));
            Assert.IsNull(FirstUsePrompts.Pick(s, new System.Collections.Generic.List<string> { FirstUsePrompts.Raise }, null));
        }

        [Test]
        public void NextMinion_NeedsASecondType()
        {
            Assert.IsFalse(FirstUsePrompts.IsOwned(Sheet(StatId.RaiseDead), FirstUsePrompts.NextMinion), "one type: Q has nothing to change to");
            Assert.IsFalse(FirstUsePrompts.IsOwned(Sheet(StatId.RaiseDiggers), FirstUsePrompts.NextMinion), "one type, even a skeleton");
            Assert.IsTrue(FirstUsePrompts.IsOwned(Sheet(StatId.RaiseDead, StatId.RaiseMiners), FirstUsePrompts.NextMinion));
        }

        [Test]
        public void TheNewestBoughtWins_ElseTheLaterInTheFixedOrder()
        {
            var s = Sheet(StatId.RaiseDead, StatId.ShovelOwned, StatId.PickOwned);
            var none = new System.Collections.Generic.List<string>();
            Assert.AreEqual(FirstUsePrompts.CastPick, FirstUsePrompts.Pick(s, none, null), "no purchase order: the later power");
            // Bought in this order this session: pick, then raise, then shovel.
            var order = new[] { FirstUsePrompts.CastPick, FirstUsePrompts.Raise, FirstUsePrompts.CastShovel };
            Assert.AreEqual(FirstUsePrompts.CastShovel, FirstUsePrompts.Pick(s, none, order));
            var used = new System.Collections.Generic.List<string> { FirstUsePrompts.CastShovel };
            Assert.AreEqual(FirstUsePrompts.Raise, FirstUsePrompts.Pick(s, used, order), "the shovel's is used: the raise, bought before it, is next");
            used.Add(FirstUsePrompts.Raise);
            Assert.AreEqual(FirstUsePrompts.CastPick, FirstUsePrompts.Pick(s, used, order));
            used.Add(FirstUsePrompts.CastPick);
            Assert.IsNull(FirstUsePrompts.Pick(s, used, order));
        }

        [Test]
        public void ACastUsesItsOwnPrompt_TheGraspHasNone()
        {
            Assert.AreEqual(FirstUsePrompts.Raise, FirstUsePrompts.ForCast(Spell.RaiseDead));
            Assert.AreEqual(FirstUsePrompts.CastShovel, FirstUsePrompts.ForCast(Spell.SpectralShovel));
            Assert.AreEqual(FirstUsePrompts.CastAxe, FirstUsePrompts.ForCast(Spell.SpectralAxe));
            Assert.AreEqual(FirstUsePrompts.CastPick, FirstUsePrompts.ForCast(Spell.SpectralPick));
            Assert.IsNull(FirstUsePrompts.ForCast(Spell.Grasp));
        }
    }
}
