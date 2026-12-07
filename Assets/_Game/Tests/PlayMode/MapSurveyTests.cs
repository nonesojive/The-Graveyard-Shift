using System.Collections;
using System.IO;
using GraveyardShift.Core.Night;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Dev;
using GraveyardShift.Gameplay.Player;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The map survey build's tool (owner, 2026-12-07): it flies through anything, holds the night's timer, and a note
    /// keeps the words with where the player was, where they looked and what the crosshair was on, plus a screenshot.
    /// </summary>
    public class MapSurveyTests
    {
        const string Scene = "Assets/_Game/Scenes/Graveyard.unity";
        string _dir;

        static IEnumerator LoadScene()
        {
#if UNITY_EDITOR
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(Scene, new LoadSceneParameters(LoadSceneMode.Single));
#else
            yield return SceneManager.LoadSceneAsync("Graveyard");
#endif
            yield return null;
        }

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "gs_survey_test_" + System.Guid.NewGuid().ToString("N"));
            MapSurvey.OverrideDir = _dir;
        }

        [TearDown]
        public void TearDown()
        {
            MapSurvey.ResetForTests();
            MapSurvey.OverrideDir = null;
            try { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); } catch (IOException) { }
        }

        // Read a file the survey still has open for writing.
        static string ReadShared(string path)
        {
            using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var r = new StreamReader(f);
            return r.ReadToEnd();
        }

        static IEnumerator StartSurvey()
        {
            // The first camera render in a batch run can log a URP editor shader import error that is not ours.
            LogAssert.ignoreFailingMessages = true;
            yield return LoadScene();
            var go = new GameObject("MapSurvey");
            var survey = go.AddComponent<MapSurvey>();
            survey.ReadKeys = false;
            yield return null; // binds the player and starts flying
        }

        [UnityTest]
        public IEnumerator Flying_RisesStraightThroughTheBreakroomCeiling()
        {
            yield return StartSurvey();
            var motor = Object.FindFirstObjectByType<FirstPersonMotor>();
            Assert.IsTrue(motor.Flying, "the survey starts in the air");
            Assert.IsFalse(motor.GetComponent<CharacterController>().enabled, "no collision while flying");
            float startY = motor.transform.position.y;
            Assert.Less(startY, -1.5f, "the day starts in the breakroom, under the yard");
            for (float t0 = Time.time; Time.time - t0 < 2f;) { motor.SetFlyVertical(1f); yield return null; }
            Assert.Greater(motor.transform.position.y, 1f, "it rose through the ceiling and the ground above it");
            motor.Flying = false;
            Assert.IsTrue(motor.GetComponent<CharacterController>().enabled, "walking has collision again");
        }

        [UnityTest]
        public IEnumerator Note_KeepsTheWords_ThePlace_TheAim_AndAScreenshot()
        {
            yield return StartSurvey();
            var survey = MapSurvey.Instance;
            var motor = Object.FindFirstObjectByType<FirstPersonMotor>();
            // Hover over the yard, looking down at it.
            motor.Teleport(new Vector3(2f, 12f, 3f), Quaternion.identity);
            motor.Look(new Vector2(0f, -1000f)); // pitch clamps at the limit: looking down
            yield return null;
            survey.OpenNote();
            Assert.IsTrue(survey.IsNoteOpen);
            Assert.IsTrue(InputGate.DevOverlay, "the game's input waits while the box is up");
            Assert.IsTrue(Rebinding.EscIsSpoken, "Esc belongs to the note box, not the Esc menu");
            survey.NoteText = "Move this \"grave\" row\nfurther west";
            survey.SaveNote();
            Assert.IsFalse(survey.IsNoteOpen);
            Assert.IsFalse(InputGate.DevOverlay);
            Assert.AreEqual(1, survey.NoteCount);

            string json = survey.LastNoteJson;
            StringAssert.Contains("\"text\":\"Move this \\\"grave\\\" row\\nfurther west\"", json);
            StringAssert.Contains("\"player\":[2.00,12.00,3.00]", json);
            StringAssert.Contains("\"district\":\"StartYard\"", json);
            StringAssert.Contains("\"aim\":{\"point\":", json);
            StringAssert.Contains("\"shot\":\"shots/note_001.jpg\"", json);
            Assert.IsTrue(File.Exists(Path.Combine(survey.Dir, "shots", "note_001.jpg")));
            Assert.AreEqual(json, ReadShared(Path.Combine(survey.Dir, "notes.jsonl")).Trim());
            string md = ReadShared(Path.Combine(survey.Dir, "notes.md"));
            StringAssert.Contains("## Note 1 (StartYard", md);
            StringAssert.Contains("> Move this \"grave\" row", md);
            StringAssert.Contains("> further west", md);
            StringAssert.Contains("**Aimed at:**", md);
        }

        [UnityTest]
        public IEnumerator CancelledNote_WritesNothing_AndThePathIsLogged()
        {
            yield return StartSurvey();
            var survey = MapSurvey.Instance;
            survey.OpenNote();
            survey.NoteText = "never mind";
            survey.CancelNote();
            Assert.AreEqual(0, survey.NoteCount);
            Assert.IsTrue(Rebinding.EscIsSpoken, "the Esc that closed the box does not also open the Esc menu");
            for (float t = 0f; t < 1.2f; t += Time.unscaledDeltaTime) yield return null;
            Object.Destroy(survey.gameObject); // flushes and closes
            yield return null;
            Assert.AreEqual("", File.ReadAllText(Path.Combine(survey.Dir, "notes.jsonl")).Trim());
            var rows = File.ReadAllLines(Path.Combine(survey.Dir, "path.csv"));
            Assert.GreaterOrEqual(rows.Length, 3, "a header and a row every half second");
            StringAssert.StartsWith("t,x,y,z,yaw,pitch,district,flying,phase", rows[0]);
            StringAssert.Contains(",Breakroom,1,Day", rows[1]);
        }

        [UnityTest]
        public IEnumerator ANightStartedInTheSurvey_HoldsItsTimer()
        {
            yield return StartSurvey();
            var night = Object.FindFirstObjectByType<NightController>();
            night.BeginNight();
            yield return night.UntilNightStarted();
            yield return null;
            var clock = GameSession.Current.Clock;
            Assert.IsTrue(clock.TimerHeld, "no timer in the survey");
            float left = clock.Remaining;
            for (int i = 0; i < 20; i++) yield return null;
            Assert.AreEqual(left, clock.Remaining, 1e-4f);
            Assert.AreEqual(NightPhase.Running, clock.Phase);
        }
    }
}
