using System.Collections;
using System.Collections.Generic;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Onboarding;
using GraveyardShift.Core.Stats;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Minions;
using GraveyardShift.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The stair top's orientation countdown (owner's playtest, 2026-11-27: "A short timer when you come up the stairs
    /// before the night starts so you can orient yourself a bit"): once nightfall is ready the whole night waits
    /// <see cref="NightController.DefaultOrientationSeconds"/> (3 s): the timer is frozen, minions wait, and the big
    /// centre text shows 3-2-1, then GO as the timer starts. The rest of the PlayMode tests run with it off
    /// (<see cref="OrientationOff"/>); these turn it on.
    /// </summary>
    public class OrientationSceneTests
    {
        [SetUp]
        public void On()
        {
            NightController.OrientationSeconds = NightController.DefaultOrientationSeconds;
            NightlyCrewSwitch.On(); // the powers spike keeps the nightly crew down; these tests watch stat-spawned minions
        }

        [TearDown]
        public void Off()
        {
            NightController.OrientationSeconds = 0f;
            NightlyCrewSwitch.Restore();
        }

        [Test]
        public void Clock_HoldsTheTimerThroughTheOrientation_ThenCarriesTheRest()
        {
            var c = new NightClock();
            c.EnterDay();
            c.BeginNight(46f);
            c.StartRunning(3f);
            Assert.IsTrue(c.Orienting);
            Assert.IsFalse(c.IsTimerRunning);
            c.Advance(2.5f);
            Assert.AreEqual(46f, c.Remaining, 1e-4f, "the timer does not run during the orientation");
            Assert.IsTrue(c.Orienting);
            c.Advance(1.0f); // 0.5 s of hold, then 0.5 s of timer
            Assert.IsFalse(c.Orienting);
            Assert.IsTrue(c.IsTimerRunning);
            Assert.AreEqual(45.5f, c.Remaining, 1e-4f, "the frame's rest goes to the timer");
            Assert.IsTrue(c.MinionsOnDuty(10f));

            // A skip to overtime (Tick, the raw timer) still lands in overtime during the hold, and ends it.
            var d = new NightClock();
            d.EnterDay();
            d.BeginNight(46f);
            d.StartRunning(3f);
            d.Tick(d.Remaining + 1f);
            Assert.AreEqual(NightPhase.Overtime, d.Phase);
            Assert.IsFalse(d.Orienting);
        }

        [Test]
        public void Beat_ShowsThreeTwoOne_ThenGo()
        {
            var seen = new List<string>();
            for (float r = 3f; r > 0f; r -= 0.02f)
            {
                Assert.IsTrue(DawnCountdownBeat.Orientation(r, 0f, out int text, out _, out _));
                string s = DawnCountdownBeat.Texts[text];
                if (seen.Count == 0 || seen[seen.Count - 1] != s) seen.Add(s);
            }
            for (float g = 0f; g < DawnCountdownBeat.GoHold + DawnCountdownBeat.GoFade; g += 0.02f)
            {
                Assert.IsTrue(DawnCountdownBeat.Orientation(0f, g, out int text, out _, out float alpha));
                string s = DawnCountdownBeat.Texts[text];
                if (seen[seen.Count - 1] != s) seen.Add(s);
                Assert.That(alpha, Is.InRange(0f, 1f));
            }
            CollectionAssert.AreEqual(new[] { "3", "2", "1", "GO" }, seen);
            Assert.IsFalse(DawnCountdownBeat.Orientation(0f, DawnCountdownBeat.GoHold + DawnCountdownBeat.GoFade + 0.01f, out _, out _, out _), "GO fades and goes");
        }

        [UnityTest]
        public IEnumerator Nightfall_HoldsTheNightForThreeSeconds_ShowsTheCountdown_ThenTheTimerAndMinionsStart()
        {
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            var night = Object.FindFirstObjectByType<NightController>();
            var view = Object.FindFirstObjectByType<DawnCountdownView>();
            Assert.IsNotNull(view, "the scene has the big centre countdown");
            s.Stats.AddModifier(new StatModifier(StatId.MinionDiggers, StatOp.Add, 2, s));
            int started = 0;
            night.NightStarted += () => started++;

            night.BeginNight();
            yield return night.UntilNightReady();
            Assert.AreEqual(NightPhase.Running, s.Clock.Phase, "nightfall is ready: the clock is Running (UntilNightReady is unchanged)");
            Assert.IsTrue(s.Clock.Orienting, "then the orientation hold");
            Assert.IsFalse(night.IsNightStarted);
            Assert.AreEqual(0, started);
            float duration = s.Clock.Duration;
            var brains = Object.FindObjectsByType<MinionBrain>(FindObjectsSortMode.None);
            Assert.AreEqual(2, brains.Length, "the diggers rose with the nightfall");
            var at = new Vector3[brains.Length];
            for (int i = 0; i < brains.Length; i++) at[i] = brains[i].transform.position;

            var seen = new List<string>();
            float t0 = Time.realtimeSinceStartup;
            while (s.Clock.Orienting && Time.realtimeSinceStartup - t0 < 10f)
            {
                Assert.AreEqual(duration, s.Clock.Remaining, 1e-4f, "the timer is frozen during the countdown");
                foreach (var b in brains)
                {
                    Assert.IsFalse(b.IsDigging, "minions wait for the timer");
                    Assert.IsNull(b.WorkTarget);
                }
                if (view.Showing && (seen.Count == 0 || seen[seen.Count - 1] != view.Text)) seen.Add(view.Text);
                yield return null;
            }
            Assert.IsFalse(s.Clock.Orienting, "the hold ends");
            Assert.That(Time.realtimeSinceStartup - t0, Is.InRange(2.5f, 4f), "after about 3 s");
            for (int i = 0; i < brains.Length; i++)
                Assert.Less(Vector3.Distance(at[i], brains[i].transform.position), 0.15f, "no minion walked off during the countdown");
            CollectionAssert.AreEqual(new[] { "3", "2", "1" }, seen, "a big centre 3-2-1");

            yield return null;
            Assert.IsTrue(night.IsNightStarted);
            Assert.AreEqual(1, started, "NightStarted fires once, as the timer starts");
            Assert.IsTrue(view.Showing);
            Assert.AreEqual("GO", view.Text, "then GO");
            yield return null;
            yield return null;
            Assert.Less(s.Clock.Remaining, duration, "the timer runs");
            yield return night.UntilNightStarted();

            float t1 = Time.realtimeSinceStartup;
            bool working = false;
            while (!working && Time.realtimeSinceStartup - t1 < 30f)
            {
                foreach (var b in brains) if (b.IsDigging) working = true;
                yield return null;
            }
            Assert.IsTrue(working, "the minions start with the timer");
            yield return new WaitForSeconds(DawnCountdownBeat.GoHold + DawnCountdownBeat.GoFade + 0.1f);
            Assert.IsFalse(view.Showing, "GO has faded");
        }

        [UnityTest]
        public IEnumerator Countdown_AllocatesNothingPerFrame()
        {
            yield return ClockOffTests.LoadScene();
            var night = Object.FindFirstObjectByType<NightController>();
            var view = Object.FindFirstObjectByType<DawnCountdownView>();
            night.BeginNight();
            yield return night.UntilNightReady();
            yield return null;
            Assert.IsTrue(GameSession.Current.Clock.Orienting);
            view.Tick(); // the digit is set
            long before = System.GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 200; i++)
            {
                night.OrientationFrame(out _, out _, out _);
                view.Tick();
            }
            long after = System.GC.GetAllocatedBytesForCurrentThread();
            Assert.AreEqual(0, after - before, "the countdown's frame allocates nothing");
        }

        /// <summary>
        /// Review fix (2026-11-27): sprinting through the hold used to spend stamina before the timer started (the refill
        /// ran at nightfall, before the hold); now it refills again as the night starts. And walking back down during the
        /// hold ends the night cleanly: no NightStarted afterwards (EndNight clears the pending start).
        /// </summary>
        [UnityTest]
        public IEnumerator SprintDuringTheHold_StaminaIsFullAtTheStart_AndWalkingDownEndsItCleanly()
        {
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            var night = Object.FindFirstObjectByType<NightController>();
            var motor = Object.FindFirstObjectByType<GraveyardShift.Gameplay.Player.FirstPersonMotor>();
            var verbs = Object.FindFirstObjectByType<GraveyardShift.Gameplay.Player.PlayerVerbs>();
            var input = Object.FindFirstObjectByType<GraveyardShift.Gameplay.Player.PlayerInputAdapter>();
            if (input != null) input.enabled = false;
            try
            {
                int started = 0;
                float staminaAtStart = -1f;
                night.NightStarted += () => { started++; staminaAtStart = verbs.Stamina.Current; };

                // 1. Sprint through the hold.
                night.BeginNight();
                yield return night.UntilNightReady();
                Assert.IsTrue(s.Clock.Orienting);
                var lawn = GameObject.Find("StairTop").transform.position + new Vector3(-5f, 0.1f, 1f);
                motor.Teleport(lawn, Quaternion.Euler(0f, -90f, 0f));
                float least = float.MaxValue;
                for (float giveUp = Time.realtimeSinceStartup + 10f; s.Clock.Orienting && Time.realtimeSinceStartup < giveUp;)
                {
                    motor.SetMoveInput(Vector2.up, true);
                    least = Mathf.Min(least, verbs.Stamina.Current);
                    yield return null;
                }
                motor.SetMoveInput(Vector2.zero, false);
                yield return null;
                Assert.Less(least, verbs.Stamina.Max, "sprinting during the hold spent stamina");
                Assert.AreEqual(1, started, "the night started");
                Assert.AreEqual(verbs.Stamina.Max, staminaAtStart, 1e-3f, "and stamina was full as the timer started");

                // 2. Next night: walk back down during the hold.
                night.EndNight();
                night.ContinueToDay();
                yield return null;
                Assert.AreEqual(NightPhase.Day, s.Clock.Phase);
                started = 0;
                night.BeginNight();
                yield return night.UntilNightReady();
                Assert.IsTrue(s.Clock.Orienting, "the hold is on");
                var zone = (Zone)typeof(NightController).GetField("workshopZone", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(night);
                Assert.IsNotNull(zone, "the stair foot's zone");
                motor.Teleport(zone.transform.position, Quaternion.identity);
                for (float giveUp = Time.realtimeSinceStartup + 3f; s.Clock.Phase == NightPhase.Running && Time.realtimeSinceStartup < giveUp;) yield return null;
                Assert.AreEqual(NightPhase.Report, s.Clock.Phase, "walking down during the hold ends the night");
                Assert.IsFalse(night.IsNightStarted);
                for (float wait = Time.realtimeSinceStartup + 4f; Time.realtimeSinceStartup < wait;) yield return null;
                Assert.AreEqual(0, started, "no NightStarted after the night ended");
                Assert.IsFalse(night.IsNightStarted);
            }
            finally
            {
                if (input != null) input.enabled = true;
            }
        }

        [UnityTest]
        public IEnumerator NightZero_HasNoOrientation()
        {
            yield return ClockOffTests.LoadScene();
            var night = Object.FindFirstObjectByType<NightController>();
            var s = GameSession.Current;
            night.BeginOnboardingNight();
            yield return night.UntilNightReady();
            Assert.IsFalse(s.Clock.Orienting, "Night 0 keeps its own flow (TimerHeld), no countdown");
            Assert.IsTrue(night.IsNightStarted);
            Assert.IsFalse(night.OrientationFrame(out _, out _, out _));
        }
    }
}
