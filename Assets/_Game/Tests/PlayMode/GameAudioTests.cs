using System.Collections;
using GraveyardShift.Core.Audio;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Audio;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The sound wiring (2026-11-23): the game asks for the right sounds at the right moments. Counted requests, so it
    /// passes in a fresh clone too (the bought clips are git-ignored and those sounds are silent there).
    /// </summary>
    public class GameAudioTests
    {
        [Test]
        public void ClockTick_GetsLouderTowardZero()
        {
            Assert.AreEqual(0.2f, GameAudio.TickLoudness(10f), 1e-4, "20% at ten seconds left");
            Assert.AreEqual(0.4f, GameAudio.TickLoudness(5f), 1e-4, "0.2 + 0.8 * 0.25 at five");
            Assert.AreEqual(1f, GameAudio.TickLoudness(0f), 1e-4, "full at zero");
            Assert.AreEqual(0.2f, GameAudio.TickLoudness(30f), 1e-4, "clamped before the last ten seconds");
            Assert.AreEqual(1f, GameAudio.TickLoudness(-1f), 1e-4, "clamped past zero");
        }

        [UnityTest]
        public IEnumerator Nightfall_StingsSummonsAndHums_AndTheWorkshopDoorShutsBehindYou()
        {
            yield return ClockOffTests.LoadScene();
            Assert.IsNotNull(GameAudio.Instance, "the service is up at start-up");
            GameAudio.ResetCounts();
            var night = Object.FindFirstObjectByType<NightController>();
            night.BeginNight();
            yield return night.UntilNightReady();
            float until = Time.realtimeSinceStartup + 10f;
            while (GameAudio.Requests(SoundId.GraveSummoned) == 0 && Time.realtimeSinceStartup < until) yield return null;
            yield return null;
            Assert.AreEqual(1, GameAudio.Requests(SoundId.NightfallSting), "one sting as the night starts");
            Assert.Greater(GameAudio.Requests(SoundId.GraveSummoned), 0, "the graves rise with a sound");

            night.EndNight();
            yield return null;
            yield return null;
            Assert.AreEqual(1, GameAudio.Requests(SoundId.BackInWorkshop), "the door as you come back down");
        }

        /// <summary>Owner, 2026-11-23: the clock ticks only through the last ten seconds, and stops when the timer runs out.</summary>
        [UnityTest]
        public IEnumerator TheClockTicks_OnlyInTheLastTenSeconds()
        {
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            var night = Object.FindFirstObjectByType<NightController>();
            night.BeginNight();
            yield return night.UntilNightReady();
            yield return null;
            Assert.Greater(s.Clock.Remaining, 10f);
            Assert.AreNotEqual(SoundId.ClockTick, GameAudio.Instance.TickId, "no tick with time to spare");

            s.Clock.Tick(s.Clock.Remaining - 6f);
            yield return null;
            yield return null;
            Assert.IsTrue(GameAudio.LastTenSeconds(s, s.Clock.Phase));
            Assert.AreEqual(SoundId.ClockTick, GameAudio.Instance.TickId, "ticking with six seconds left");

            s.Clock.Tick(7f);
            float until = Time.realtimeSinceStartup + 0.6f; // the tick fades out (0.15 s) before its source lets go
            while (Time.realtimeSinceStartup < until) yield return null;
            Assert.AreEqual(Core.Night.NightPhase.Overtime, s.Clock.Phase);
            Assert.IsFalse(GameAudio.LastTenSeconds(s, s.Clock.Phase), "the ticking stops as the timer runs out");
            Assert.AreNotEqual(SoundId.ClockTick, GameAudio.Instance.TickId);
        }

        [UnityTest]
        public IEnumerator ABlowOnAGrave_SoundsLikeTheToolInHand()
        {
            yield return ClockOffTests.LoadScene();
            GameAudio.ResetCounts();
            GameAudio.Strike(Equip.Hands, WorkKind.Grave, Vector3.zero);
            GameAudio.Strike(Equip.Digger, WorkKind.Grave, Vector3.zero);
            GameAudio.Strike(Equip.Axe, WorkKind.Wood, Vector3.zero);
            GameAudio.Strike(Equip.Pick, WorkKind.Metal, Vector3.zero);
            Assert.AreEqual(1, GameAudio.Requests(SoundId.HandsScoop));
            Assert.AreEqual(1, GameAudio.Requests(SoundId.ShovelDig));
            Assert.AreEqual(1, GameAudio.Requests(SoundId.AxeChop));
            Assert.AreEqual(1, GameAudio.Requests(SoundId.PickaxeRock));
            // A burst of the same sound is thinned by the bank's gap, never queued up: no exception, no pile of voices.
            for (int i = 0; i < 50; i++) GameAudio.Play(SoundId.GraveSummoned, Vector3.zero);
            yield return null;
            Assert.AreEqual(50, GameAudio.Requests(SoundId.GraveSummoned), "every request is counted");
        }
    }
}
