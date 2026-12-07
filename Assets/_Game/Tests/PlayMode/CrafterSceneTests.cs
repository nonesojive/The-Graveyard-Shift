using System.Collections;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Stations;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Minions;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Progression;
using GraveyardShift.Gameplay.Stations;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The new crafters in the real scene (piece 3, Task 8): a raised Skeleton Sawyer claims a spot at the sawmill and
    /// makes plank bundles, a raised Skeleton Smith makes nail bundles at the press, a crafter with nothing to work waits
    /// beside its spot in Running and goes off duty in overtime once the station is unworkable, and the Intern crafts only
    /// after the graves, trees and ore are taken care of.
    /// </summary>
    public class CrafterSceneTests
    {
        const string Scene = "Assets/_Game/Scenes/Graveyard.unity";
        const string LootDir = "Assets/_Game/Data/Loot";

        [SetUp]
        public void SetUp() { ForgetLoot(); }

        [TearDown]
        public void TearDown() { ForgetLoot(); }

        static void ForgetLoot()
        {
            var reset = typeof(LootPickup).GetMethod("ResetStatics", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Assert.IsNotNull(reset, "LootPickup.ResetStatics was renamed or removed: update this reset");
            reset.Invoke(null, null);
        }

        static IEnumerator LoadScene()
        {
#if UNITY_EDITOR
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(Scene, new LoadSceneParameters(LoadSceneMode.Single));
#else
            yield return SceneManager.LoadSceneAsync("Graveyard");
#endif
            yield return null;
        }

        static LootDef Loot(string name)
        {
#if UNITY_EDITOR
            var def = UnityEditor.AssetDatabase.LoadAssetAtPath<LootDef>($"{LootDir}/{name}.asset");
            Assert.IsNotNull(def, name);
            return def;
#else
            Assert.Ignore("needs the editor's AssetDatabase");
            return null;
#endif
        }

        static void Add(StatId id, float v)
        {
            var s = GameSession.Current;
            s.Stats.AddModifier(new StatModifier(id, StatOp.Add, v, s));
        }

        /// <summary>Sets a stat to <paramref name="value"/> (whatever its base) with one Add modifier.</summary>
        static void SetTo(StatId id, float value) => Add(id, value - GameSession.Current.Stats.Get(id));

        static Station Worked(string id)
        {
            var st = Station.Find(id);
            Assert.IsNotNull(st, $"a {id} station in the scene");
            Assert.IsTrue(st.IsWorked, $"the {id} is worked");
            return st;
        }

        /// <summary>
        /// One worked station built and a long night running with <paramref name="count"/> raised <paramref name="role"/>s,
        /// each of which makes one job in about <paramref name="jobSeconds"/> (its work stat is set for that); the player
        /// out on the lawn. <paramref name="grace"/> (when set) is the overtime grace.
        /// </summary>
        static IEnumerator CrafterNight(StatId built, string stationId, MinionRole role, int count, float jobSeconds, float grace = -1f)
        {
            yield return LoadScene();
            StationDistricts.Open(); // the stations stand in districts behind gates (piece 4)
            Add(built, 1);
            Add(StatId.NightLength, 1000);
            var s = GameSession.Current;
            if (grace >= 0f) SetTo(StatId.MinionOvertime, grace);
            float stationSpeed = Mathf.Max(0.0001f, s.Stats.Get(Station.Find(stationId).Def.speedStat));
            SetTo(MinionJobs.WorkStat(role), StationJobSeconds(stationId) / (jobSeconds * stationSpeed));
            var night = Object.FindFirstObjectByType<NightController>();
            night.BeginNight();
            yield return night.UntilNightReady();
            s.Clock.EndOrientation();
            s.Order = null; // nothing pulls an item to the portal
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            player.Teleport(new Vector3(-1f, 0.1f, 4f), Quaternion.identity);
            yield return null;
            for (float t = 0f; t < 1.8f; t += Time.deltaTime) yield return null; // the station's summon plays on the first Running frames
            Assert.AreEqual(NightPhase.Running, s.Clock.Phase);
            Assert.IsTrue(Worked(stationId).Built, $"the {stationId} is built");
            Assert.AreEqual(count, RaisedCrew.RiseNear(role, count, Worked(stationId).IntakeCentre).Count, $"{count} raised {role}");
        }

        static float StationJobSeconds(string id) => id switch
        {
            "sawmill" => StationRecipes.Sawmill.jobSeconds,
            "nailpress" => StationRecipes.NailPress.jobSeconds,
            _ => StationRecipes.Bench.jobSeconds,
        };

        static MinionBrain First(MinionRole role)
        {
            foreach (var b in Object.FindObjectsByType<MinionBrain>(FindObjectsSortMode.InstanceID))
                if (b.Role == role) return b;
            Assert.Fail($"no {role} in the scene");
            return null;
        }

        static LootPickup SetOnIntake(Station st, LootDef def)
        {
            var at = st.IntakeCentre;
            return LootPickup.Spawn(new LootItem(def), at + Vector3.up * 0.5f, at);
        }

        static IEnumerator UntilUnits(Station st, int input, int units, float timeout)
        {
            for (float t = 0f; t < timeout && st.Core.Units(input) < units; t += Time.deltaTime) yield return null;
            Assert.GreaterOrEqual(st.Core.Units(input), units, $"the {st.Def.id} took its stock");
        }

        static int LooseOf(LootDef def)
        {
            int n = 0;
            foreach (var p in LootPickup.Loose) if (p.Item.Def == def) n++;
            return n;
        }

        static float Flat(Vector3 a, Vector3 b)
        {
            var d = a - b;
            d.y = 0f;
            return d.magnitude;
        }

        static float ToNearestSpot(MinionBrain m, Station st)
        {
            float best = float.MaxValue;
            for (int i = 0; i < st.Core.Slots; i++) best = Mathf.Min(best, Flat(m.transform.position, st.WorkSpot(i).position));
            return best;
        }

        static object[] Claims(Station st)
        {
            var f = typeof(Station).GetField("_claims", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            Assert.IsNotNull(f, "Station._claims was renamed: update this test");
            return (object[])f.GetValue(st);
        }

        static bool Holds(Station st, object who)
        {
            foreach (var c in Claims(st)) if (ReferenceEquals(c, who)) return true;
            return false;
        }

        static IEnumerator Wait(float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.deltaTime) yield return null;
        }

        [UnityTest]
        public IEnumerator RaisedSawyer_ClaimsASpot_AndMakesPlanks()
        {
            yield return CrafterNight(StatId.SawmillBuilt, "sawmill", MinionRole.Sawyer, 1, jobSeconds: 3f);
            var saw = Worked("sawmill");
            var sawyer = First(MinionRole.Sawyer);
            var bundle = Loot("Loot_PlankBundle");
            Assert.IsFalse(sawyer.Carries, "a sawyer carries nothing");

            SetOnIntake(saw, Loot("Loot_DeadBranch")); // 2 wood: one job
            yield return UntilUnits(saw, 0, 2, 3f);

            float t = 0f;
            while (!sawyer.IsWorking && t < 30f) { t += Time.deltaTime; yield return null; }
            Assert.IsTrue(sawyer.IsWorking, $"the sawyer is working (after {t:0.0} s)");
            Assert.AreSame(saw, sawyer.WorkTarget as Station, "it works the sawmill");
            Assert.AreEqual(WorkKind.Craft, sawyer.Job);
            Assert.IsTrue(Holds(saw, sawyer), "it holds a work spot");
            Assert.Less(ToNearestSpot(sawyer, saw), 0.8f, "standing at a work spot");

            for (t = 0f; t < 30f && LooseOf(bundle) == 0; t += Time.deltaTime) yield return null;
            Assert.AreEqual(1, LooseOf(bundle), $"a plank bundle came off the saw (after {t:0.0} s)");
            Assert.AreEqual(0, saw.Core.Units(0), "the wood was used up");
            Assert.AreEqual(0, sawyer.GetComponent<CarryStack>().Count, "the sawyer never carried it");
            yield return Wait(0.6f);
            Assert.IsFalse(Holds(saw, sawyer), "nothing left to work: its spot is let go");
        }

        [UnityTest]
        public IEnumerator RaisedSmith_MakesNails()
        {
            yield return CrafterNight(StatId.NailPressBuilt, "nailpress", MinionRole.Smith, 1, jobSeconds: 3f);
            var press = Worked("nailpress");
            var smith = First(MinionRole.Smith);
            var kegs = Loot("Loot_NailBundle");

            SetOnIntake(press, Loot("Loot_IronIngot"));
            yield return UntilUnits(press, 0, 1, 3f);

            float t = 0f;
            while (!smith.IsWorking && t < 30f) { t += Time.deltaTime; yield return null; }
            Assert.IsTrue(smith.IsWorking, $"the smith is working (after {t:0.0} s)");
            Assert.AreSame(press, smith.WorkTarget as Station, "it works the nail press");
            Assert.Less(ToNearestSpot(smith, press), 0.8f, "standing at a work spot");

            for (t = 0f; t < 30f && LooseOf(kegs) == 0; t += Time.deltaTime) yield return null;
            Assert.AreEqual(1, LooseOf(kegs), $"a nail bundle came off the press (after {t:0.0} s)");
            Assert.AreEqual(0, press.Core.Units(0), "the ingot was used up");
        }

        /// <summary>
        /// Review Focus: in Running a sawyer with nothing to saw waits beside its spot, on duty; in overtime, past the grace,
        /// it goes off duty (once) as soon as the sawmill is unworkable, as the carpenter does with the bench.
        /// </summary>
        [UnityTest]
        public IEnumerator Sawyer_WaitsThenGoesOffDuty_WhenTheSawmillIsUnworkable()
        {
            yield return CrafterNight(StatId.SawmillBuilt, "sawmill", MinionRole.Sawyer, 1, jobSeconds: 3f, grace: 1f);
            var s = GameSession.Current;
            var saw = Worked("sawmill");
            var sawyer = First(MinionRole.Sawyer);
            int offDuty = 0;
            MinionBrain.WentOffDuty += m => { if (m == sawyer) offDuty++; };
            Assert.IsFalse(saw.IsWorkable, "no wood: the sawmill is unworkable");

            // Running: it walks to the sawmill and waits beside its spot, on duty, standing.
            float t = 0f;
            while (ToNearestSpot(sawyer, saw) > 2.5f && t < 30f) { t += Time.deltaTime; yield return null; }
            Assert.LessOrEqual(ToNearestSpot(sawyer, saw), 2.5f, $"the idle sawyer walked to the sawmill (after {t:0.0} s)");
            yield return Wait(1f);
            var waitAt = sawyer.transform.position;
            for (t = 0f; t < 2f; t += Time.deltaTime)
            {
                yield return null;
                Assert.IsFalse(sawyer.IsWorking, "nothing to work");
                Assert.IsFalse(sawyer.IsOffDuty, "Running: it waits, on duty");
                Assert.LessOrEqual(ToNearestSpot(sawyer, saw), 2.5f, "it stays by the sawmill");
            }
            Assert.Less(Flat(sawyer.transform.position, waitAt), 0.6f, "standing, not wandering");

            // Overtime, past the grace, still nothing workable: off duty, once, its spot let go.
            s.Clock.Tick(s.Clock.Remaining + 0.01f);
            Assert.AreEqual(NightPhase.Overtime, s.Clock.Phase);
            for (t = 0f; t < 6f && !sawyer.IsOffDuty; t += Time.deltaTime) yield return null;
            Assert.IsTrue(sawyer.IsOffDuty, "overtime with an unworkable sawmill: off duty");
            yield return Wait(1f);
            Assert.AreEqual(1, offDuty, "WentOffDuty fired once");
            Assert.IsFalse(Holds(saw, sawyer), "its spot is released");
        }

        /// <summary>The Intern digs first (a grave is free); with no grave, tree or ore free it takes the sawmill.</summary>
        [UnityTest]
        public IEnumerator Intern_DigsBeforeItCrafts()
        {
            yield return CrafterNight(StatId.SawmillBuilt, "sawmill", MinionRole.Intern, 1, jobSeconds: 3f);
            var saw = Worked("sawmill");
            var intern = First(MinionRole.Intern);
            var bundle = Loot("Loot_PlankBundle");
            for (float w = 0f; intern.Job == null && w < 6f; w += Time.deltaTime) yield return null; // it climbs out first
            Assert.AreEqual(WorkKind.Grave, intern.Job, "setup: graves are free, so it went for one");

            SetOnIntake(saw, Loot("Loot_DeadBranch"));
            yield return UntilUnits(saw, 0, 2, 3f);
            Assert.IsTrue(saw.IsWorkable, "the sawmill has a job to work");

            // A free grave comes first: for a while the intern works graves, holds no spot and touches nothing at the saw.
            for (float t = 0f; t < 3f; t += Time.deltaTime)
            {
                yield return null;
                Assert.IsFalse(Holds(saw, intern), "it has not taken the sawmill while something else is free");
                Assert.AreEqual(2, saw.Core.Units(0), "the wood is untouched");
            }
            Assert.AreNotEqual(WorkKind.Craft, intern.Job, "its work so far is not the sawmill");

            // Nothing left to dig, chop or mine: it goes to the sawmill and makes the planks.
            foreach (var g in Object.FindObjectsByType<Grave>(FindObjectsSortMode.None)) g.enabled = false;
            foreach (var b in Object.FindObjectsByType<Breakable>(FindObjectsSortMode.None)) b.enabled = false;
            float u = 0f;
            while (!(intern.IsWorking && intern.WorkTarget as Station == saw) && u < 40f) { u += Time.deltaTime; yield return null; }
            Assert.IsTrue(intern.IsWorking && intern.WorkTarget as Station == saw, $"the intern works the sawmill (after {u:0.0} s)");
            Assert.AreEqual(WorkKind.Craft, intern.Job);
            Assert.IsTrue(Holds(saw, intern), "it holds a spot there");
            for (u = 0f; u < 40f && LooseOf(bundle) == 0; u += Time.deltaTime) yield return null;
            Assert.AreEqual(1, LooseOf(bundle), $"the intern made a plank bundle (after {u:0.0} s)");
        }
    }
}
