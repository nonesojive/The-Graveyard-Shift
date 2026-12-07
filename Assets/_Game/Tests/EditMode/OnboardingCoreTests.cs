using System;
using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Onboarding;
using NUnit.Framework;

namespace GraveyardShift.Tests
{
    /// <summary>Night 0 (the untimed tutorial night) rests on these: an uncounted, held night and a zeroed wallet.</summary>
    [Ignore("redone after the map and core loop are stable")]
    public class OnboardingCoreTests
    {
        static NightClock RunningClock(bool counts = true)
        {
            var c = new NightClock();
            c.EnterDay();
            c.BeginNight(46f, counts);
            c.StartRunning();
            return c;
        }

        [Test]
        public void UncountedNight_KeepsTheIndex()
        {
            var c = new NightClock();
            c.EnterDay();
            c.BeginNight(46f, counts: false);
            Assert.AreEqual(0, c.NightIndex);
            c.StartRunning();
            c.EndNight();
            c.EnterDay();
            c.BeginNight(46f);
            Assert.AreEqual(1, c.NightIndex);
        }

        [Test]
        public void HeldTimer_DoesNotRunOut()
        {
            var c = RunningClock();
            c.TimerHeld = true;
            c.Tick(1000f);
            Assert.AreEqual(NightPhase.Running, c.Phase);
            Assert.AreEqual(46f, c.Remaining, 1e-4f);
        }

        [Test]
        public void Countdown_ReachesOvertime()
        {
            var c = RunningClock();
            c.TimerHeld = true;
            c.StartCountdown(5f);
            Assert.IsFalse(c.TimerHeld);
            c.Tick(5.01f);
            Assert.AreEqual(NightPhase.Overtime, c.Phase);
        }

        [Test]
        public void StartCountdown_OutsideRunning_Throws()
        {
            var c = new NightClock();
            Assert.Throws<InvalidOperationException>(() => c.StartCountdown(5f));
        }

        [Test]
        public void Wallet_ResetAll_ZeroesEverything()
        {
            var w = new Wallet();
            w.Add(Resource.Power, 3);
            w.Add(Resource.Metal, 1);
            w.Add(Resource.Wood, 5);
            int changed = 0;
            w.Changed += () => changed++;
            w.ResetAll();
            Assert.AreEqual(1, changed);
            for (int i = 0; i < ResourceSet.Count; i++)
            {
                var r = (Resource)i;
                Assert.AreEqual(0.0, w.Get(r));
                Assert.AreEqual(0.0, w.LifetimeEarned(r));
                Assert.AreEqual(0.0, w.EarnedThisNight[r]);
            }
        }

        [Test]
        public void Sanitize_Cases()
        {
            Assert.AreEqual(PlayerName.Default, PlayerName.Sanitize(""));
            Assert.AreEqual(PlayerName.Default, PlayerName.Sanitize(null));
            Assert.AreEqual(PlayerName.Default, PlayerName.Sanitize("   "));
            Assert.AreEqual("Sam", PlayerName.Sanitize("Sam"));
            // Task 7: the default survives sanitizing (the director and OnboardingLines.Format sanitize it again).
            Assert.AreEqual(PlayerName.Default, PlayerName.Sanitize(PlayerName.Default));
            // Task 7 fix round 1: ASCII only (the fonts are static ASCII atlases).
            Assert.AreEqual("Zo", PlayerName.Sanitize("Zoë"));
            Assert.AreEqual("nal", PlayerName.Sanitize("Ünal"));
            Assert.AreEqual(PlayerName.Default, PlayerName.Sanitize("Иван"));
            Assert.AreEqual("Ana 7", PlayerName.Sanitize("Ana ß 7"));
            Assert.AreEqual("Sam Ray", PlayerName.Sanitize("  Sam   Ray "));
            Assert.AreEqual("bSamb", PlayerName.Sanitize("<b>Sam</b>"));
            Assert.AreEqual("Sam", PlayerName.Sanitize("Sam\uD83D\uDE00"));
            Assert.AreEqual(new string('a', 16), PlayerName.Sanitize(new string('a', 40)));
        }
    }
}
