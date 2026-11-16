using System.Collections;
using GraveyardShift.Core.Night;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Player;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The real scene, played: clock off → the mailman is summoned at the stair foot with the newsletter →
    /// walk up to him, take it → close it → he portals away and the day begins.
    /// </summary>
    public class ClockOffTests
    {
        const string Scene = "Assets/_Game/Scenes/Graveyard.unity";

        [UnityTest]
        public IEnumerator Mailman_DeliversTheNewsletter_ThenPortalsAway()
        {
#if UNITY_EDITOR
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(Scene, new LoadSceneParameters(LoadSceneMode.Single));
#else
            yield return SceneManager.LoadSceneAsync("Graveyard");
#endif
            yield return null; // Start(): the day begins in the workshop
            var s = GameSession.Current;
            var night = Object.FindFirstObjectByType<NightController>();
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            Assert.AreEqual(NightPhase.Day, s.Clock.Phase);

            night.BeginNight();
            yield return null;
            night.EndNight();
            Assert.AreEqual(NightPhase.Report, s.Clock.Phase);
            Assert.IsNotNull(night.LastIssue, "the newsletter was written");
            Assert.IsFalse(night.ReportOpen, "the report waits for you to take it from the mailman");
            Assert.IsTrue(night.MailmanWaiting);
            var mailman = Object.FindFirstObjectByType<Mailman>();
            Assert.IsNotNull(mailman, "the mailman was summoned");

            // Too far away to take it; then walk up to him.
            player.Teleport(mailman.transform.position + new Vector3(0f, 0.05f, 6f), Quaternion.identity);
            yield return null;
            Assert.IsFalse(night.CanTakeReport);
            player.Teleport(mailman.transform.position + new Vector3(0f, 0.05f, 1.5f), Quaternion.Euler(0f, 180f, 0f));
            yield return null;
            Assert.IsTrue(night.CanTakeReport);
            Assert.IsTrue(night.TakeReport());
            Assert.IsTrue(night.ReportOpen);
            Assert.AreEqual(NightPhase.Report, s.Clock.Phase, "the day waits until you've read it");

            night.CloseReport();
            Assert.IsFalse(night.ReportOpen);
            Assert.AreEqual(NightPhase.Day, s.Clock.Phase);
            // He portals away: gone once the banish effect (about 0.7 s) has played.
            float t = 0f;
            while (mailman != null && t < 3f) { t += Time.deltaTime; yield return null; }
            Assert.IsTrue(mailman == null, "the mailman portalled away");
        }
    }
}
