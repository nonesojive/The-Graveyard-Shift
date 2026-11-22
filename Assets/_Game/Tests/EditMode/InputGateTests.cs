using GraveyardShift.Gameplay.Player;
using NUnit.Framework;
using UnityEngine;

namespace GraveyardShift.Tests
{
    /// <summary>The cursor decision (playtest 2026-11-21: the pointer stayed free until a click).</summary>
    public class InputGateTests
    {
        [TestCase(false, true, true)]
        [TestCase(true, true, false)]
        [TestCase(false, false, false)]
        [TestCase(true, false, false)]
        public void WantsLock_OnlyWhenNotBlockedAndFocused(bool blocked, bool focused, bool expected)
            => Assert.AreEqual(expected, InputGate.WantsLock(blocked, focused));

        [TestCase(CursorLockMode.None, true, true)]
        [TestCase(CursorLockMode.Confined, true, true)]
        [TestCase(CursorLockMode.Locked, true, false)]
        [TestCase(CursorLockMode.None, false, false)]
        [TestCase(CursorLockMode.Locked, false, false)]
        public void ShouldReapply_WhenWantedAndNotLocked(CursorLockMode current, bool wants, bool expected)
            => Assert.AreEqual(expected, InputGate.ShouldReapply(current, wants));

        // Playtest 4 (owner, 2026-11-21: "when I leave the upgrade screen I still have to click to lock the cursor back
        // in"): the getter can answer Locked after the editor's Esc (or the OS) dropped the lock, and a lock set on the
        // frame a screen closes can be lost, so every close forces the lock for several frames whatever the getter says.

        /// <summary>Plays past the start-up forcing, unblocked and locked, so a test starts from steady play.</summary>
        static CursorLockLogic Steady()
        {
            var logic = new CursorLockLogic();
            for (int i = 0; i < CursorLockLogic.ForceFrames + 2; i++) logic.Step(false, true, false, CursorLockMode.Locked);
            Assert.AreEqual(CursorCommand.Leave, logic.Step(false, true, false, CursorLockMode.Locked), "steady play leaves a held lock alone");
            return logic;
        }

        static void AssertForcedFor(CursorLockLogic logic, int frames, string why)
        {
            for (int i = 0; i < frames; i++)
                Assert.AreEqual(CursorCommand.ForceLock, logic.Step(false, true, false, CursorLockMode.Locked), $"{why}: frame {i + 1} forces the lock though the getter says Locked");
            Assert.AreEqual(CursorCommand.Leave, logic.Step(false, true, false, CursorLockMode.Locked), $"{why}: then it trusts the getter again");
        }

        [Test]
        public void ClosingAScreen_ForcesTheLockForSeveralFrames_EvenIfTheGetterSaysLocked()
        {
            var logic = Steady();
            Assert.AreEqual(CursorCommand.Release, logic.Step(true, true, false, CursorLockMode.Locked), "the shop opens: release");
            Assert.AreEqual(CursorCommand.Leave, logic.Step(true, true, false, CursorLockMode.None), "still open and free: nothing to do");
            Assert.AreEqual(CursorCommand.ForceLock, logic.Step(false, true, false, CursorLockMode.Locked), "closed: forced on the closing frame");
            AssertForcedFor(logic, CursorLockLogic.ForceFrames - 1, "after the close");
        }

        [Test]
        public void ClosingWithEscape_ForcesTheLock()
        {
            var logic = Steady();
            logic.Step(true, true, false, CursorLockMode.Locked);
            // Esc closes the shop: Blocked is false on the same frame, and the editor releases the lock itself on Esc.
            Assert.AreEqual(CursorCommand.ForceLock, logic.Step(false, true, true, CursorLockMode.Locked));
            AssertForcedFor(logic, CursorLockLogic.ForceFrames - 1, "after Esc closed it");
        }

        [Test]
        public void EscapeWhileUnblocked_ForcesTheLock()
        {
            var logic = Steady();
            Assert.AreEqual(CursorCommand.ForceLock, logic.Step(false, true, true, CursorLockMode.Locked), "Esc with nothing open (the editor drops the lock)");
            AssertForcedFor(logic, CursorLockLogic.ForceFrames - 1, "after Esc");
        }

        [Test]
        public void FocusRegained_ForcesTheLock()
        {
            var logic = Steady();
            logic.NotifyFocusRegained();
            AssertForcedFor(logic, CursorLockLogic.ForceFrames, "after alt-tab back");
        }

        [Test]
        public void Unfocused_LeavesTheCursor_AndKeepsTheForcingForTheReturn()
        {
            var logic = Steady();
            logic.Step(true, true, false, CursorLockMode.Locked);
            Assert.AreEqual(CursorCommand.Leave, logic.Step(false, false, false, CursorLockMode.None), "closed while the window is unfocused: leave it to the OS");
            Assert.AreEqual(CursorCommand.Leave, logic.Step(false, false, false, CursorLockMode.None));
            AssertForcedFor(logic, CursorLockLogic.ForceFrames, "focus back");
        }

        [Test]
        public void Blocked_AlwaysReleases_AndCancelsAPendingForce()
        {
            var logic = Steady();
            logic.NotifyFocusRegained();
            Assert.AreEqual(CursorCommand.Release, logic.Step(true, true, false, CursorLockMode.None), "first blocked frame releases whatever the getter says");
            Assert.AreEqual(CursorCommand.Leave, logic.Step(true, true, false, CursorLockMode.None), "then only when the getter is not None");
            Assert.AreEqual(CursorCommand.Release, logic.Step(true, true, false, CursorLockMode.Locked));
        }

        [Test]
        public void SteadyPlay_LocksWhenTheGetterIsNotLocked()
        {
            var logic = Steady();
            Assert.AreEqual(CursorCommand.Lock, logic.Step(false, true, false, CursorLockMode.None));
        }

        [Test]
        public void StartOfPlay_IsForced()
        {
            var logic = new CursorLockLogic();
            AssertForcedFor(logic, CursorLockLogic.ForceFrames, "the first frames of play");
        }
    }
}
