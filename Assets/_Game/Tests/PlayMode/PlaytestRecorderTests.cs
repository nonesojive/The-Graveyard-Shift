using System.Collections;
using System.IO;
using System.Linq;
using GraveyardShift.Core.Night;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Dev;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The playtest build's recorder (owner, 2026-11-24): a session played through a night writes session.json, an
    /// events.jsonl of one JSON object a line (scenes, phases, nightfall, the report), a perf.csv with a row a second,
    /// and nights.json with the night's entry. Output goes to a temp folder here, never the project.
    /// </summary>
    public class PlaytestRecorderTests
    {
        string _root;

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), "gs_playtest_" + System.Guid.NewGuid().ToString("N"));
            PlaytestRecorder.OverrideDir = _root;
        }

        [TearDown]
        public void TearDown()
        {
            PlaytestRecorder.OverrideDir = null;
            if (PlaytestRecorder.Instance != null) Object.DestroyImmediate(PlaytestRecorder.Instance.gameObject);
            try { if (Directory.Exists(_root)) Directory.Delete(_root, true); } catch { }
        }

        [UnityTest]
        public IEnumerator ANight_IsRecorded_InEveryFile()
        {
            var go = new GameObject("PlaytestRecorder");
            Object.DontDestroyOnLoad(go);
            var rec = go.AddComponent<PlaytestRecorder>();
            yield return ClockOffTests.LoadScene();
            yield return null;
            yield return null;

            var s = GameSession.Current;
            var night = Object.FindFirstObjectByType<NightController>();
            night.BeginNight();
            yield return night.UntilNightReady();
            float t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < 1.3f) yield return null; // at least one perf row
            night.EndNight();
            Assert.AreEqual(NightPhase.Report, s.Clock.Phase);
            yield return null;

            string dir = rec.Dir;
            Object.Destroy(go); // closes the files
            yield return null;

            Assert.IsTrue(File.Exists(Path.Combine(dir, "session.json")), "session.json");
            StringAssert.Contains("\"gpu\":", File.ReadAllText(Path.Combine(dir, "session.json")));
            StringAssert.Contains("\"ended\":\"", File.ReadAllText(Path.Combine(dir, "session.json")), "the session's end is written on close");

            var lines = File.ReadAllLines(Path.Combine(dir, "events.jsonl"));
            Assert.Greater(lines.Length, 3);
            foreach (var l in lines)
            {
                Assert.IsTrue(l.StartsWith("{") && l.EndsWith("}"), "one JSON object a line: " + l);
                StringAssert.Contains("\"type\":", l);
            }
            string all = string.Join("\n", lines);
            foreach (var type in new[] { "sessionStart", "scene", "session", "phase", "nightReady", "report", "sessionEnd" })
                StringAssert.Contains($"\"type\":\"{type}\"", all, type + " event");

            var perf = File.ReadAllLines(Path.Combine(dir, "perf.csv"));
            Assert.Greater(perf.Length, 1, "a perf row a second");
            int columns = perf[0].Split(',').Length;
            Assert.IsTrue(perf.Skip(1).All(r => r.Split(',').Length == columns), "every perf row has every column");

            string nights = File.ReadAllText(Path.Combine(dir, "nights.json"));
            StringAssert.Contains("\"night\":1", nights, "the night's entry");
            StringAssert.Contains("\"secondsIn\":", nights);
            Assert.IsTrue(Directory.Exists(Path.Combine(dir, "markers")));
        }
    }
}
