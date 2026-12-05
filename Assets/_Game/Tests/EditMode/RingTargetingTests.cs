using System;
using System.Collections.Generic;
using GraveyardShift.Core.Powers;
using NUnit.Framework;
using UnityEngine;

namespace GraveyardShift.Tests
{
    public class RingTargetingTests
    {
        static readonly Vector3 Zero = Vector3.zero;

        // Candidates at distances 1..5 along x, listed out of order: index 0 is 3 away, 1 is 1 away, and so on.
        static List<Vector3> Line(params float[] xs)
        {
            var l = new List<Vector3>();
            foreach (var x in xs) l.Add(new Vector3(x, 0, 0));
            return l;
        }

        static List<bool> AllEligible(int n)
        {
            var l = new List<bool>();
            for (int i = 0; i < n; i++) l.Add(true);
            return l;
        }

        [Test]
        public void NearestFirst_CappedByMaxTargets()
        {
            var c = Line(3, 1, 2, 5, 4);
            var r = new List<int>();
            var s = RingTargeting.Pick(Zero, 10, c, AllEligible(5), 3, 99, 0, 0, r);
            CollectionAssert.AreEqual(new[] { 1, 2, 0 }, r);
            Assert.AreEqual(CastShort.MaxTargets, s);
        }

        [Test]
        public void TiesBreakByIndex_AndOutsideTheRadiusIsSkipped()
        {
            var c = Line(2, -2, 2, 9);
            var r = new List<int>();
            var s = RingTargeting.Pick(Zero, 5, c, AllEligible(4), 10, 10, 0, 0, r);
            CollectionAssert.AreEqual(new[] { 0, 1, 2 }, r);
            Assert.AreEqual(CastShort.None, s);
        }

        [Test]
        public void CapRoomLimits()
        {
            var c = Line(1, 2, 3, 4);
            var r = new List<int>();
            var s = RingTargeting.Pick(Zero, 10, c, AllEligible(4), 10, 2, 0, 0, r);
            CollectionAssert.AreEqual(new[] { 0, 1 }, r);
            Assert.AreEqual(CastShort.Cap, s);
        }

        [Test]
        public void PartialMana_TakesTheNearestItCanPay()
        {
            var c = Line(4, 1, 3, 2);
            var r = new List<int>();
            var s = RingTargeting.Pick(Zero, 10, c, AllEligible(4), 10, 10, 15, 40, r);
            CollectionAssert.AreEqual(new[] { 1, 3 }, r);
            Assert.AreEqual(CastShort.Mana, s);
        }

        [Test]
        public void EqualLimits_PreferManaThenCapThenMaxTargets()
        {
            var c = Line(1, 2, 3);
            var r = new List<int>();
            Assert.AreEqual(CastShort.Mana, RingTargeting.Pick(Zero, 10, c, AllEligible(3), 2, 2, 10, 20, r));
            Assert.AreEqual(CastShort.Cap, RingTargeting.Pick(Zero, 10, c, AllEligible(3), 2, 2, 0, 0, r));
            Assert.AreEqual(CastShort.MaxTargets, RingTargeting.Pick(Zero, 10, c, AllEligible(3), 2, 5, 0, 0, r));
        }

        [Test]
        public void ZeroLimits_TakeNothingAndNameTheLimit()
        {
            var c = Line(1, 2);
            var r = new List<int>();
            Assert.AreEqual(CastShort.MaxTargets, RingTargeting.Pick(Zero, 10, c, AllEligible(2), 0, 5, 0, 0, r));
            Assert.IsEmpty(r);
            Assert.AreEqual(CastShort.Cap, RingTargeting.Pick(Zero, 10, c, AllEligible(2), 5, 0, 0, 0, r));
            Assert.IsEmpty(r);
            Assert.AreEqual(CastShort.Mana, RingTargeting.Pick(Zero, 10, c, AllEligible(2), 5, 5, 10, 5, r));
            Assert.IsEmpty(r);
        }

        [Test]
        public void IneligibleSkipped()
        {
            var c = Line(1, 2, 3);
            var e = new List<bool> { false, true, true };
            var r = new List<int>();
            var s = RingTargeting.Pick(Zero, 10, c, e, 10, 10, 0, 0, r);
            CollectionAssert.AreEqual(new[] { 1, 2 }, r);
            Assert.AreEqual(CastShort.None, s);
        }

        [Test]
        public void EmptyRing_SaysNoTargets_AndClearsResult()
        {
            var c = Line(50, 60);
            var r = new List<int> { 7, 8 };
            var s = RingTargeting.Pick(Zero, 5, c, AllEligible(2), 5, 5, 1, 100, r);
            Assert.AreEqual(CastShort.NoTargets, s);
            Assert.IsEmpty(r);
            // All ineligible reads the same.
            r.Add(1);
            s = RingTargeting.Pick(Zero, 100, Line(1), new List<bool> { false }, 5, 5, 1, 100, r);
            Assert.AreEqual(CastShort.NoTargets, s);
            Assert.IsEmpty(r);
        }

        [Test]
        public void NoAllocation()
        {
            var c = Line(3, 1, 2, 5, 4);
            var e = AllEligible(5);
            var r = new List<int>(8);
            RingTargeting.Pick(Zero, 10, c, e, 3, 9, 5, 100, r); // warm up
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++) RingTargeting.Pick(Zero, 10, c, e, 3, 9, 5, 100, r);
            long after = GC.GetAllocatedBytesForCurrentThread();
            Assert.AreEqual(0, after - before);
        }
    }

    public class CooldownsTests
    {
        [Test]
        public void StartAndReady()
        {
            var c = new Cooldowns();
            Assert.IsTrue(c.Ready(Spell.Grasp, 0f), "never started is ready");
            Assert.AreEqual(0f, c.Remaining(Spell.Grasp, 0f));
            c.Start(Spell.Grasp, 10f, 1.5f);
            Assert.IsFalse(c.Ready(Spell.Grasp, 10.5f));
            Assert.AreEqual(1f, c.Remaining(Spell.Grasp, 10.5f), 1e-4f);
            Assert.IsTrue(c.Ready(Spell.SpectralAxe, 10.5f), "other spells are unaffected");
            Assert.IsTrue(c.Ready(Spell.Grasp, 11.5f));
            Assert.AreEqual(0f, c.Remaining(Spell.Grasp, 20f));
        }

        [Test]
        public void ZeroSeconds_IsReadyAtOnce_AndNothingAllocates()
        {
            var c = new Cooldowns();
            c.Start(Spell.RaiseDead, 5f, 0f);
            Assert.IsTrue(c.Ready(Spell.RaiseDead, 5f));
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++) { c.Start(Spell.Grasp, i, 1f); c.Ready(Spell.Grasp, i); c.Remaining(Spell.Grasp, i); }
            Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);
        }
    }
}
