using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GraveyardShift.Tests.Playtest
{
    /// <summary>
    /// The bot really plays by its skill (Task 3 fix round): the same profile (demo, one night, seed 1) played at skill
    /// 0.2 and 0.9 in the real scene. The clumsy hand slips its swing more often and presses E off the loot more often,
    /// and digs no more graves. Output goes to a temp folder, never Docs/playtest. About 10-20 s of wall time.
    /// </summary>
    public class PlaytestSkillTests
    {
        static PlaytestProfile Profile(float skill) => new()
        {
            id = $"_skill{skill:0.0}", name = "skill test", edition = "demo", nights = 1, wallClockCapMinutes = 5f,
            bot = new BotKnobs
            {
                skill = skill, wasteSeconds = 0f, targetPolicy = "nearest", carryPolicy = "depositWhenFull",
                overtimePolicy = "leaveAtTimer", shopPolicy = "cheapest", exploreRate = 0f, seed = 1,
            },
        };

        [UnityTest, Timeout(600_000)]
        public IEnumerator LowSkillSlipsAndMissesMoreThanHighSkill()
        {
            int lowSlips = 0, lowMisses = 0, lowDug = 0, highSlips = 0, highMisses = 0, highDug = 0, lowNights = 0, highNights = 0;
            var root = Path.Combine(Application.temporaryCachePath, "playtest_skill");
            yield return PlaytestRunner.Play(Profile(0.2f), Path.Combine(root, "low"), PlaytestRunner.DefaultTimeScale, b =>
            {
                lowNights = b.NightsCompleted;
                lowSlips = b.Nights.Sum(n => n.Slips);
                lowMisses = b.Nights.Sum(n => n.Misses);
                lowDug = b.Nights.Sum(n => n.Dug);
            });
            yield return PlaytestRunner.Play(Profile(0.9f), Path.Combine(root, "high"), PlaytestRunner.DefaultTimeScale, b =>
            {
                highNights = b.NightsCompleted;
                highSlips = b.Nights.Sum(n => n.Slips);
                highMisses = b.Nights.Sum(n => n.Misses);
                highDug = b.Nights.Sum(n => n.Dug);
            });
            Debug.Log($"[PlaytestSkillTests] skill 0.2: slips {lowSlips}, E misses {lowMisses}, dug {lowDug}; skill 0.9: slips {highSlips}, E misses {highMisses}, dug {highDug}");
            Assert.AreEqual(1, lowNights);
            Assert.AreEqual(1, highNights);
            Assert.Greater(lowSlips, highSlips, "a clumsy hand lets the swing slip more often");
            Assert.GreaterOrEqual(lowMisses, highMisses, "and presses E off the loot at least as often");
            Assert.Greater(lowSlips + lowMisses, highSlips + highMisses);
            Assert.LessOrEqual(lowDug, highDug, "and digs no more graves");
        }
    }
}
