using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Rng;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Progression;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace GraveyardShift.Tests.Playtest
{
    /// <summary>
    /// Persona playtests (spec Docs/superpowers/specs/2026-11-21-playtest-bots-design.md): the real scene played by
    /// <see cref="PlaytestBot"/> with one profile's knobs. Explicit: never part of a suite run.
    ///
    /// Batch: set GS_PLAYTEST_PROFILE=&lt;id&gt; (a file in Docs/playtest/profiles/), optionally GS_PLAYTEST_TIMESCALE
    /// (default 4) and GS_PLAYTEST_TAG (the output folder becomes &lt;id&gt;_&lt;tag&gt;), then
    /// <c>Unity.exe -batchmode -projectPath . -runTests -testPlatform PlayMode -testFilter PlaytestRunner.RunProfile</c>
    /// (no -quit, never -nographics: the shots render the player camera). Output: Docs/playtest/2026-11-21/&lt;id&gt;/.
    ///
    /// Time: every frame advances a fixed 1/60 s x the time scale of game time (Time.captureDeltaTime), so a run is
    /// deterministic per frame and the time scale only changes how coarse the steps are. The profile's
    /// wallClockCapMinutes ends the run (partial results, "capped" in run.json); the test's own timeout is far longer.
    /// </summary>
    public class PlaytestRunner
    {
        const string Scene = "Assets/_Game/Scenes/Graveyard.unity";
        public const float BaseStep = 1f / 60f;
        public const float DefaultTimeScale = 4f;
        public const string OutRoot = "Docs/playtest/2026-11-21";

        /// <summary>The bot plays the real game: the stair top's orientation countdown on (the other PlayMode tests run without it).</summary>
        [SetUp]
        public void OrientationOn() => GraveyardShift.Gameplay.NightController.OrientationSeconds = GraveyardShift.Gameplay.NightController.DefaultOrientationSeconds;

        [TearDown]
        public void OrientationOff() => GraveyardShift.Gameplay.NightController.OrientationSeconds = 0f;

        [UnityTest, Explicit("Persona playtest run: minutes to an hour; set GS_PLAYTEST_PROFILE"), Timeout(36_000_000)]
        public IEnumerator RunProfile()
        {
            string id = Environment.GetEnvironmentVariable("GS_PLAYTEST_PROFILE");
            if (string.IsNullOrWhiteSpace(id)) Assert.Fail("Set GS_PLAYTEST_PROFILE to a profile id (Docs/playtest/profiles/<id>.json)");
            id = id.Trim();
            float scale = DefaultTimeScale;
            var envScale = Environment.GetEnvironmentVariable("GS_PLAYTEST_TIMESCALE");
            if (!string.IsNullOrWhiteSpace(envScale) && float.TryParse(envScale, NumberStyles.Float, CultureInfo.InvariantCulture, out var sc) && sc > 0f) scale = sc;
            string tag = Environment.GetEnvironmentVariable("GS_PLAYTEST_TAG");
            var profile = PlaytestProfile.Load(id);
            // GS_PLAYTEST_CAP_MINUTES overrides the profile's wall-clock cap (used to test the cap itself).
            var envCap = Environment.GetEnvironmentVariable("GS_PLAYTEST_CAP_MINUTES");
            if (!string.IsNullOrWhiteSpace(envCap) && float.TryParse(envCap, NumberStyles.Float, CultureInfo.InvariantCulture, out var cap) && cap > 0f)
                profile.wallClockCapMinutes = cap;
            // The bot opens the tree the way E at the counter does (the HUD's private flag); never shop with it closed.
            Assert.IsNotNull(typeof(GraveyardShift.UI.GreyboxHud).GetField("_shopOpen", BindingFlags.NonPublic | BindingFlags.Instance),
                "GreyboxHud._shopOpen was renamed or removed: the playtest bot can no longer open the upgrade tree");
            string dir = Path.Combine(PlaytestProfile.ProjectRoot, OutRoot, string.IsNullOrWhiteSpace(tag) ? profile.id : $"{profile.id}_{tag.Trim()}");

            PlaytestBot bot = null;
            yield return Play(profile, dir, scale, b => bot = b);

            Assert.LessOrEqual(bot.BrainExceptions, 5, "the bot itself kept throwing (see botException in events.jsonl)");
            if (bot.Capped)
            {
                Assert.IsTrue(File.Exists(Path.Combine(dir, "run.json")), "a capped run still writes run.json");
                Assert.IsTrue(File.Exists(Path.Combine(dir, "events.jsonl")), "a capped run keeps its events");
            }
            else if (profile.id == "_smoke") CheckSmoke(bot);
        }

        /// <summary>
        /// One playtest: load the scene with the profile's edition and seed, hand the player to a PlaytestBot, play until
        /// it is done, write run.json into <paramref name="dir"/>. <paramref name="done"/> gets the finished bot
        /// (RunProfile and PlaytestSkillTests).
        /// </summary>
        public static IEnumerator Play(PlaytestProfile profile, string dir, float scale, Action<PlaytestBot> done)
        {
            // The loot pool outlives a scene reload (test-only; SmelterSceneTests.ForgetLoot).
            var reset = typeof(LootPickup).GetMethod("ResetStatics", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.IsNotNull(reset, "LootPickup.ResetStatics was renamed or removed");
            reset.Invoke(null, null);

            // A game error must not end the run: the bot logs every one (events.jsonl "error").
            LogAssert.ignoreFailingMessages = true;
            var editionBefore = Edition.Current;
            Edition.Current = profile.IsDemo ? EditionKind.Demo : EditionKind.Full; // before the load: GameSession picks its cap in Awake

#if UNITY_EDITOR
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(Scene, new LoadSceneParameters(LoadSceneMode.Single));
#else
            yield return SceneManager.LoadSceneAsync("Graveyard");
#endif
            yield return null; // Start(): the day begins in the workshop
            var s = GameSession.Current;
            Assert.IsNotNull(s, "no GameSession");

            // The profile's seed (the scene's is 0 = random each play): the run's RNG streams, before night 1.
            var runProp = typeof(GameSession).GetProperty(nameof(GameSession.Run));
            var nightProp = typeof(GameSession).GetProperty(nameof(GameSession.NightRng));
            var rng = new RunRng((ulong)Math.Max(1, profile.bot.seed));
            runProp.SetValue(s, rng);
            nightProp.SetValue(s, rng.ForNight(0));

            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            Assert.IsNotNull(player, "no player");
            // The bot is the player's input: switch the keyboard/mouse adapter off so it doesn't zero the move every frame.
            var adapter = player.GetComponent<PlayerInputAdapter>();
            if (adapter != null) adapter.enabled = false;

            Time.captureDeltaTime = BaseStep;
            Time.timeScale = scale;
            var log = new PlaytestLog(dir);
            // Routine shots spread over the run's expected game time, at most MaxRoutineShots (key moments always).
            float expected = profile.GameMinutesCap > 0f ? profile.GameMinutesCap * 60f : profile.untilWin ? 170f * 60f : profile.NightLimit * 110f;
            log.RoutineInterval = Mathf.Max(PlaytestLog.ShotInterval, expected / PlaytestLog.MaxRoutineShots);
            var bot = player.gameObject.AddComponent<PlaytestBot>();
            bot.Init(profile, log, scale);

            while (!bot.Done) yield return null;

            Time.timeScale = 1f;
            Time.captureDeltaTime = 0f;
            WriteRun(bot, profile, log, s);
            log.Dispose();
            Edition.Current = editionBefore;
            LogAssert.ignoreFailingMessages = false;
            Debug.Log($"[Playtest] {profile.id}: {bot.NightsCompleted} nights, {bot.GameT:0} game s, {bot.WallSeconds:0} wall s, " +
                      $"{bot.Errors} errors, stuck botNav {bot.StuckBotNav} game {bot.StuckGame}, stop: {bot.StopReason} -> {dir}");

            done?.Invoke(bot);
        }

        /// <summary>The smoke profile's bar (Task 2, Step 1).</summary>
        static void CheckSmoke(PlaytestBot bot)
        {
            Assert.GreaterOrEqual(bot.NightsCompleted, 2, "played two nights through the stairs, the mailman and the report");
            var n1 = bot.Nights[0];
            Assert.GreaterOrEqual(n1.Dug, 2, "dug at least two graves on night 1");
            Assert.Greater(bot.Nights.Sum(n => n.PlayerItemsDeposited), 0, "set loot on the portal's base");
            Assert.Greater(bot.TotalPurchases, 0, "bought something at the counter");
            Assert.AreEqual(0, bot.StuckGame, "no game-side stuck reports (see stuck events with class game)");
            Assert.AreEqual(0, bot.Errors, "no errors logged by the game (see error events)");
            Assert.GreaterOrEqual(bot.ReportsTaken, 2, "the report was taken from the mailman after each night");
        }

        static void WriteRun(PlaytestBot bot, PlaytestProfile profile, PlaytestLog log, GameSession s)
        {
            float real = bot.Nights.Sum(n => n.RunningSeconds + n.OvertimeSeconds + 45f);
            var run = new J()
                .F("profile", profile.id)
                .F("name", profile.name)
                .F("edition", profile.IsDemo ? "demo" : "full")
                .F("seed", profile.bot.seed)
                .F("timeScale", bot.TimeScale)
                .F("frameStep", BaseStep * bot.TimeScale)
                .F("gameSeconds", bot.GameT)
                .F("realSecondsAt1xEstimate", real)
                .F("realTimeNote", "night timer actually played + overtime + 45 s per day (SimPacing's clock)")
                .F("wallSeconds", bot.WallSeconds)
                .F("capped", bot.Capped)
                .F("wallClockCapMinutes", profile.wallClockCapMinutes)
                .F("stopReason", bot.StopReason)
                .F("nightsCompleted", bot.NightsCompleted)
                .F("nightLimit", profile.NightLimit)
                .F("won", s.HasWon)
                .F("demoComplete", s.DemoComplete)
                .F("lifetime", new J().F("power", s.Wallet.LifetimeEarned(Resource.Power)).F("metal", s.Wallet.LifetimeEarned(Resource.Metal)).F("wood", s.Wallet.LifetimeEarned(Resource.Wood)))
                .F("nodesOwned", s.Config.upgrades.Count(u => u != null && s.Upgrades.LevelOf(u) > 0))
                .F("nodesInEdition", s.Config.upgrades.Count(u => u != null && s.Upgrades.InEdition(u)))
                .F("purchases", bot.TotalPurchases)
                .F("reportsTaken", bot.ReportsTaken)
                .F("gameMinutesTarget", profile.gameMinutesTarget)
                .F("errors", bot.Errors)
                .F("warnings", bot.Warnings)
                .F("botExceptions", bot.BrainExceptions)
                .F("stuck", new J().F("botNav", bot.StuckBotNav).F("game", bot.StuckGame).F("nudges", bot.Nudges))
                .F("events", log.EventCount)
                .F("shots", log.ShotCount)
                .F("routineShots", log.RoutineShots)
                .F("lostOnStairs", new J().F("policy", bot.Nights.Where(n => n.LostCause == "policy").Sum(n => n.LostOnStairs)).F("game", bot.Nights.Where(n => n.LostCause == "game").Sum(n => n.LostOnStairs)));
            log.WriteRun(run);
        }
    }
}
