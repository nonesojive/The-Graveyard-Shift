using GraveyardShift.Core.Powers;
using NUnit.Framework;

namespace GraveyardShift.Tests
{
    public class GraspRulesTests
    {
        [Test]
        public void EmptyGraspLiftsOneOfAnySize_ThenStrengthCaps()
        {
            // Strength 3, up to 5 pieces. A 5-slot corpse is far over the strength, yet an empty Grasp takes it.
            Assert.IsTrue(GraspRules.CanStart(0, 0, 5, 5, 3), "an empty Grasp takes one piece however big");
            Assert.IsFalse(GraspRules.CanStart(1, 5, 1, 5, 3), "with the corpse flying, nothing else fits under strength 3");

            // Small pieces fill the strength slot by slot.
            Assert.IsTrue(GraspRules.CanStart(0, 0, 1, 5, 3));
            Assert.IsTrue(GraspRules.CanStart(1, 1, 1, 5, 3));
            Assert.IsTrue(GraspRules.CanStart(2, 2, 1, 5, 3), "3 slots exactly");
            Assert.IsFalse(GraspRules.CanStart(3, 3, 1, 5, 3), "a fourth slot is over the strength");
            Assert.IsFalse(GraspRules.CanStart(1, 1, 3, 5, 3), "1 + 3 slots is over strength 3");
            Assert.IsTrue(GraspRules.CanStart(1, 1, 2, 5, 3), "1 + 2 slots fits");
        }

        [Test]
        public void MaxTargetsCapsThePiecesInFlight_WhateverTheStrength()
        {
            Assert.IsTrue(GraspRules.CanStart(2, 2, 1, 3, 99));
            Assert.IsFalse(GraspRules.CanStart(3, 3, 1, 3, 99), "three flying is the cap");
            Assert.IsFalse(GraspRules.CanStart(0, 0, 1, 0, 99), "no targets at all: nothing starts, even when empty");
        }
    }
}
