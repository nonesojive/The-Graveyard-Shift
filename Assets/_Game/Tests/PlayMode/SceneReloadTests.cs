using System.Collections;
using System.Collections.Generic;
using GraveyardShift.Core.Night;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Progression;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The game reloads its scene (Return to Menu, then Continue). Every static registry must come out of a reload
    /// holding only live objects of the new scene: <c>GameSession.Awake</c> resets them through <c>SceneStatics</c>.
    /// </summary>
    public class SceneReloadTests
    {
        static void AssertAllLive<T>(string what, IEnumerable<T> items) where T : Component
        {
            var active = SceneManager.GetActiveScene();
            foreach (var it in items)
            {
                Assert.IsTrue(it != null, $"{what} holds a destroyed object after the reload");
                Assert.AreEqual(active, it.gameObject.scene, $"{what} holds an object from another scene: {it.name}");
            }
        }

        static readonly System.Type[] SceneStaticOwners =
        {
            typeof(Breakable), typeof(CarryStack), typeof(Grave), typeof(GraveLayout), typeof(GraveSummon), typeof(LootCue),
            typeof(LootLanding), typeof(LootPickup), typeof(Portal), typeof(WorkRegistry),
            typeof(GraveyardShift.Gameplay.Minions.MinionBrain), typeof(GraveyardShift.Gameplay.Smelting.Smelter),
            typeof(GraveyardShift.Gameplay.Coffins.CoffinBench),
            typeof(GraveyardShift.UI.OvertimePrompt),
        };

        static bool Destroyed(object o) => o is Object u && !ReferenceEquals(u, null) && u == null;

        /// <summary>Every static field of the scene-static owners (collections, caches, pools, event handlers, singletons) holds no destroyed Unity object.</summary>
        static void AssertNoDestroyedObjectsInStatics()
        {
            const System.Reflection.BindingFlags all = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            foreach (var owner in SceneStaticOwners)
            foreach (var field in owner.GetFields(all))
            {
                var v = field.GetValue(null);
                string where = $"{owner.Name}.{field.Name}";
                if (v == null) continue;
                Assert.IsFalse(Destroyed(v), $"{where} is a destroyed object");
                if (v is System.Delegate d)
                {
                    foreach (var h in d.GetInvocationList()) Assert.IsFalse(Destroyed(h.Target), $"{where} has a destroyed subscriber");
                }
                else if (v is System.Collections.IDictionary dict)
                {
                    foreach (System.Collections.DictionaryEntry e in dict)
                        Assert.IsFalse(Destroyed(e.Key) || Destroyed(e.Value), $"{where} holds a destroyed object");
                }
                else if (v is System.Collections.IEnumerable list && !(v is string))
                {
                    foreach (var item in list) Assert.IsFalse(Destroyed(item), $"{where} holds a destroyed object");
                }
            }
        }
        static void AssertRegistriesLive()
        {
            AssertAllLive("Grave.All", Grave.All);
            AssertAllLive("LootPickup.Loose", LootPickup.Loose);
            AssertAllLive("LootPickup.Kept", LootPickup.Kept);
            AssertAllLive("CarryStack.All", CarryStack.All);
            AssertAllLive("WorkRegistry.Breakables", WorkRegistry.Breakables);
            AssertNoDestroyedObjectsInStatics();
        }

        [UnityTest]
        public IEnumerator ReloadTwice_LeavesNoStaleRegistries()
        {
            yield return ClockOffTests.LoadScene();
            var night = Object.FindFirstObjectByType<NightController>();
            // A rich night, so there is plenty of state to go stale: graves, breakables, loot, minions.
            var setup = new LateGameSetup.Result();
            LateGameSetup.BuyEverything(GameSession.Current, setup);
            LateGameSetup.LongNight(GameSession.Current);
            night.BeginNight();
            yield return night.UntilNightReady();
            LateGameSetup.BreakHalf(setup);
            for (int i = 0; i < 60; i++) yield return null;
            for (float w = 0f; w < 3f; w += Time.deltaTime) yield return null;
            Assert.Greater(Grave.All.Count + LootPickup.Loose.Count + WorkRegistry.Breakables.Count, 0, "the night left state behind to go stale");

            // Reload while the night is still running (Return to Menu mid-night).
            yield return ClockOffTests.LoadScene();
            AssertRegistriesLive();
            Assert.AreEqual(0, Grave.All.Count, "no graves in the Day");

            // A whole night in the new scene, ended (loot goes back to the pool), then reload twice more.
            night = Object.FindFirstObjectByType<NightController>();
            LateGameSetup.LongNight(GameSession.Current);
            night.BeginNight();
            yield return night.UntilNightReady();
            LateGameSetup.BreakHalf(new LateGameSetup.Result());
            for (float w = 0f; w < 3f; w += Time.deltaTime) yield return null;
            night.EndNight();
            for (float w = 0f; w < 3f; w += Time.deltaTime) yield return null; // the banished graves hand their effects back to the pool
            for (int n = 0; n < 2; n++)
            {
                yield return ClockOffTests.LoadScene();
                AssertRegistriesLive();
                Assert.AreEqual(0, Grave.All.Count, "no graves in the Day");
            }
            night = Object.FindFirstObjectByType<NightController>();
            night.BeginNight();
            yield return night.UntilNightReady();
            Assert.IsTrue(night.IsNightReady);
            for (float w = 0f; w < 3f; w += Time.deltaTime) yield return null; // the graves summon in over the first seconds
            Assert.Greater(Grave.All.Count, 0, "the night after the reloads has graves");
            AssertRegistriesLive();

            // The summon FX pool root is DontDestroyOnLoad: a reload must not leave one behind per reload.
            Assert.LessOrEqual(CountNamed("SummonFxPool"), 1, "one pool root at most after the reloads");
            night.EndNight();
            for (float w = 0f; w < 3f; w += Time.deltaTime) yield return null;
            yield return ClockOffTests.LoadScene();
            yield return null;
            Assert.LessOrEqual(CountNamed("SummonFxPool"), 1, "a reload destroys the old pool root instead of leaking it");
        }

        static int CountNamed(string name)
        {
            int n = 0;
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (t.parent == null && t.name == name) n++;
            return n;
        }
    }
}







