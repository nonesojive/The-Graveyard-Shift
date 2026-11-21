using System;
using System.IO;
using UnityEngine;

namespace GraveyardShift.Tests.Playtest
{
    /// <summary>
    /// One persona's profile (Docs/playtest/profiles/&lt;id&gt;.json, written in Task 1): who they are, which edition and
    /// how long they play, and the knobs the bot plays with. Read with JsonUtility, so field names match the JSON.
    /// </summary>
    [Serializable]
    public sealed class PlaytestProfile
    {
        public string id;
        public string name;
        public string persona;
        public string goals;
        public string surveyFocus;
        public string edition = "demo";   // "demo" or "full"
        public int nights;                // 0 with untilWin
        public bool untilWin;
        public float wallClockCapMinutes = 30f;
        [Tooltip("Game minutes the persona plays, e.g. \"15-25\" (demo profiles). The run stops at the first Day past the upper bound, or at nights, whichever comes first.")]
        public string gameMinutesTarget;
        public BotKnobs bot = new();

        /// <summary>The upper bound of gameMinutesTarget ("15-25" -> 25, "20" -> 20), or 0 if none.</summary>
        public float GameMinutesCap => ParseMinutesCap(gameMinutesTarget);

        public static float ParseMinutesCap(string target)
        {
            if (string.IsNullOrWhiteSpace(target)) return 0f;
            var parts = target.Split('-');
            return float.TryParse(parts[parts.Length - 1].Trim(), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var v) && v > 0f ? v : 0f;
        }

        public bool IsDemo => !string.Equals(edition, "full", StringComparison.OrdinalIgnoreCase);

        /// <summary>The run's night limit: the profile's nights, or (until the win) a ceiling the wall-clock cap normally ends first.</summary>
        public int NightLimit => nights > 0 ? nights : untilWin ? 400 : 10;

        public static string ProjectRoot => Path.GetDirectoryName(Application.dataPath);
        public static string ProfileDir => Path.Combine(ProjectRoot, "Docs", "playtest", "profiles");

        public static PlaytestProfile Load(string id)
        {
            var path = Path.Combine(ProfileDir, id + ".json");
            if (!File.Exists(path)) throw new FileNotFoundException($"No playtest profile {path}");
            var p = JsonUtility.FromJson<PlaytestProfile>(File.ReadAllText(path));
            if (string.IsNullOrEmpty(p.id)) p.id = id;
            p.bot ??= new BotKnobs();
            return p;
        }
    }

    [Serializable]
    public sealed class BotKnobs
    {
        [Tooltip("0-1: aim jitter, turn speed, decision delay and missed pickups scale with (1 - skill).")]
        public float skill = 0.7f;
        [Tooltip("Seconds per game minute spent idle or looking around.")]
        public float wasteSeconds = 5f;
        public string targetPolicy = "nearest";    // nearest, valuable, mixed
        public string carryPolicy = "depositWhenFull"; // depositWhenFull, tripEarly, greedy
        public string overtimePolicy = "leaveAtTimer"; // leaveAtTimer, haulThenLeave, stayToCap
        public string shopPolicy = "cheapest";     // cheapest, branchPriority, helpersFirst, handsFirst, saveForBig, random
        public string[] branchPriority = Array.Empty<string>();
        [Tooltip("0-1: how often the bot wanders off to a random reachable point instead of working.")]
        public float exploreRate;
        public int seed = 1;
    }
}
