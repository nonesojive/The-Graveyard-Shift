using System.Collections;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Minions;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Progression;
using GraveyardShift.Gameplay.Stations;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The whole crafting chain in the real scene (piece 3, Task 10): every station built, Stoker and Workshop Supply
    /// owned, raised haulers, a Carpenter, a Sawyer and a Smith, and nothing but wood and ore lying on the ground near the
    /// portal and no order. Haulers carry the wood to the kiln and the sawmill and the ore to the smelter, the charcoal
    /// to the smelter, the ingot to the nail press, the planks and nails to the bench, and the crate to the portal: the
    /// contract rises. Bounded by its own timeout.
    /// </summary>
    public class StationChainSceneTests
    {
        const string Scene = "Assets/_Game/Scenes/Graveyard.unity";
        const string LootDir = "Assets/_Game/Data/Loot";

        /// <summary>Game seconds the chain may take before the test gives up (the first crate shipped after about 100 s when written,
        /// with every station in the yard; piece 4 spreads them 30-100 m apart along the road).</summary>
        const float ChainTimeout = 480f;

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
            StationDistricts.Open(); // the stations' districts are open (Task 9: they stand behind gates)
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

        static LootPickup LayNear(LootDef def, Vector3 near)
        {
            Assert.IsTrue(NavMesh.SamplePosition(near, out var hit, 3f, NavMesh.AllAreas), $"walkable ground near {near}");
            Assert.IsFalse(Station.AnyIntakeAt(hit.position), "laid off every intake");
            return LootPickup.Spawn(new LootItem(def), hit.position + Vector3.up * 0.5f, hit.position);
        }

        static string Stock()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var st in Station.All)
            {
                if (st == null) continue;
                sb.Append(st.Def.id).Append(" [");
                for (int k = 0; k < st.Core.Recipe.inputs.Length; k++) sb.Append(st.Core.Units(k)).Append(k + 1 < st.Core.Recipe.inputs.Length ? " " : "");
                sb.Append("] busy ").Append(st.Core.Busy).Append("; ");
            }
            return sb.ToString();
        }

        [UnityTest, Timeout(720000)] // past NUnit's 180 s default: the chain's own budget is ChainTimeout game seconds
        public IEnumerator WholeChain_WoodAndOreIn_ACrateShipped()
        {
            yield return LoadScene();
            foreach (var built in new[] { StatId.KilnBuilt, StatId.SmelterBuilt, StatId.SawmillBuilt, StatId.NailPressBuilt, StatId.CoffinBenchBuilt })
                Add(built, 1);
            Add(StatId.SmelterStoker, 1);
            Add(StatId.BenchSupply, 1);
            Add(StatId.NightLength, 1000);
            var s = GameSession.Current;
            var night = Object.FindFirstObjectByType<NightController>();
            night.BeginNight();
            yield return night.UntilNightReady();
            s.Clock.EndOrientation();
            s.Order = null; // nothing pulls an item to the portal early
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            player.Teleport(new Vector3(-1f, 0.1f, 4f), Quaternion.identity);
            yield return null;
            for (float t = 0f; t < 1.8f; t += Time.deltaTime) yield return null; // the stations' summons
            Assert.AreEqual(NightPhase.Running, s.Clock.Phase);
            foreach (var id in new[] { "kiln", "smelter", "sawmill", "nailpress", "bench" })
            {
                Assert.IsNotNull(Station.Find(id), $"a {id} station in the scene");
                Assert.IsTrue(Station.Find(id).Built, $"the {id} is built");
            }

            // Piece 4 (Task 9): the stations stand in the production quarter east of the yard, where the forest and mine
            // carts tip their loads onto the depot pad (Task 10). The crew rises there and the wood and ore lie in front
            // of the depot, rather than by the portal 50 m away.
            var depotPad = GameObject.Find("DepotPad");
            Assert.IsNotNull(depotPad, "the depot's pad");
            var depot = depotPad.transform.position;
            var crewAt = depot + new Vector3(0f, 0f, -6f);
            Assert.AreEqual(3, RaisedCrew.RiseNear(MinionRole.Hauler, 3, crewAt).Count, "three raised haulers");
            Assert.AreEqual(1, RaisedCrew.RiseNear(MinionRole.Carpenter, 1, crewAt + new Vector3(4f, 0f, 0f)).Count, "a carpenter");
            Assert.AreEqual(1, RaisedCrew.RiseNear(MinionRole.Sawyer, 1, crewAt + new Vector3(6f, 0f, 0f)).Count, "a sawyer");
            Assert.AreEqual(1, RaisedCrew.RiseNear(MinionRole.Smith, 1, crewAt + new Vector3(8f, 0f, 0f)).Count, "a smith");

            // Wood and ore on the ground in front of the depot, nothing else: 6 branches (12 Wood: 4 for the planks, the
            // rest for charcoal and spare) and 2 ore.
            var branch = Loot("Loot_DeadBranch");
            var ore = Loot("Loot_IronOre");
            for (int i = 0; i < 6; i++) LayNear(branch, depot + new Vector3(-3f + i * 1.0f, 0f, -4.5f));
            for (int i = 0; i < 2; i++) LayNear(ore, depot + new Vector3(-2f + i * 1.0f, 0f, -6.5f));

            long before = s.Contract;
            float elapsed = 0f;
            while (s.Contract <= before && elapsed < ChainTimeout) { elapsed += Time.deltaTime; yield return null; }
            Assert.Greater(s.Contract, before, $"a crate shipped within {ChainTimeout:0} s (waited {elapsed:0} s; {Stock()}; loose {LootPickup.Loose.Count})");
            Debug.Log($"[StationChain] the first crate shipped after {elapsed:0} game seconds, contract {s.Contract}");
        }
    }
}
