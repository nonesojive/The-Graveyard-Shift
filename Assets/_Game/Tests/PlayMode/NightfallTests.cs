using System.Collections;
using System.Collections.Generic;
using System.Linq;
using GraveyardShift.Core.Stats;
using GraveyardShift.Gameplay;
using GraveyardShift.Core.Night;
using GraveyardShift.Gameplay.Minions;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Progression;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The staged nightfall (Task 4, the 60 fps floor; fix round 1): spread over frames, it must lay out exactly what
    /// the old all-at-once nightfall did, and nothing it has spawned but not yet summoned may be worked.
    /// </summary>
    public class NightfallTests
    {
        // These tests load the late full game: the core-loop web's seals put every rank past the demo's depth-2 cap, so the edition
        // is set to Full before the scene loads (GameSession picks its cap in Awake), whatever the editor plays as.
        EditionKind _edition;
        [SetUp] public void SetEdition() { _edition = Edition.Current; Edition.Current = EditionKind.Full; }
        [TearDown] public void RestoreEdition() { Edition.Current = _edition; }

        const string Scene = "Assets/_Game/Scenes/Graveyard.unity";

        [SetUp, TearDown]
        public void ForgetLoot()
        {
            var reset = typeof(LootPickup).GetMethod("ResetStatics", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Assert.IsNotNull(reset, "LootPickup.ResetStatics was renamed or removed");
            reset.Invoke(null, null);
        }

        static IEnumerator LoadLateGame()
        {
#if UNITY_EDITOR
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(Scene, new LoadSceneParameters(LoadSceneMode.Single));
#else
            yield return SceneManager.LoadSceneAsync("Graveyard");
#endif
            yield return null;
            var s = GameSession.Current;
            LateGameSetup.BuyEverything(s); // opens every district (the late crew is raised after nightfall, by tests that want it)
            LateGameSetup.LongNight(s);
            Assert.GreaterOrEqual(s.Stats.GetInt(StatId.LootPersists), 1, "the Ledger is bought (kept loot comes back at nightfall)");
        }

        static bool AnyRendererOn(GameObject go)
        {
            foreach (var r in go.GetComponentsInChildren<Renderer>(true)) if (r.enabled && r.gameObject.activeInHierarchy) return true;
            return false;
        }

        /// <summary>I-1: while night falls, a spawned grave or node whose renderers are still off is not workable (its cross neither).</summary>
        [UnityTest]
        public IEnumerator NothingHiddenIsWorkable_WhileNightFalls()
        {
            yield return LoadLateGame();
            var night = Object.FindFirstObjectByType<NightController>();
            var gen = Object.FindFirstObjectByType<GraveyardGenerator>();
            night.BeginNight(); // night 1 (a synchronous bake: no NavMesh data yet)
            yield return night.UntilNightReady();
            night.EndNight();
            night.ContinueToDay();
            yield return null;

            night.BeginNight(); // night 2: the staged path with the async bake
            int hiddenSeen = 0, crossesSeen = 0, frames = 0;
            while (!night.IsNightReady)
            {
                Assert.Less(++frames, 600, "nightfall never got ready");
                var objects = gen.Spawned.Where(g => g != null).Select(g => g.gameObject)
                    .Concat(gen.SpawnedNodes.Where(n => n != null).Select(n => n.gameObject));
                foreach (var go in objects)
                {
                    if (AnyRendererOn(go)) continue;
                    hiddenSeen++;
                    var grave = go.GetComponent<Grave>();
                    if (grave != null) Assert.IsFalse(grave.IsDiggable, $"{go.name} is hidden but diggable");
                    foreach (var b in go.GetComponentsInChildren<Breakable>(true))
                    {
                        if (b.gameObject != go) crossesSeen++;
                        Assert.IsFalse(b.IsWorkable, $"{b.name} on {go.name} is hidden but workable");
                        Assert.IsFalse(WorkRegistry.Breakables.Contains(b), $"{b.name} on {go.name} is hidden but in the work registry");
                    }
                }
                yield return null;
            }
            Assert.Greater(hiddenSeen, 0, "the test saw spawns waiting hidden");
            Assert.Greater(crossesSeen, 0, "the test saw hidden graves' crosses");
            // Once everything has summoned, crosses work again.
            for (float t = 0f; t < 2.5f; t += Time.deltaTime) yield return null;
            Assert.IsTrue(gen.Spawned.Where(g => g != null).SelectMany(g => g.GetComponentsInChildren<Breakable>(true)).Any(b => b.IsWorkable),
                "the crosses are workable again after the summons");
        }

        sealed class Layout
        {
            public readonly List<string> Graves = new();
            public readonly List<string> Nodes = new();
            public readonly List<Vector3> Kept = new();
            public readonly List<(string role, Vector3 at)> Minions = new();
        }

        static string Pose(Transform t, string name) =>
            $"{name} @ {t.position.x:0.0000},{t.position.y:0.0000},{t.position.z:0.0000} yaw {t.rotation.eulerAngles.y:0.00}";

        static void Record(GraveyardGenerator gen, Layout into)
        {
            foreach (var g in gen.Spawned) if (g != null) into.Graves.Add(Pose(g.transform, g.Type != null ? g.Type.name : g.name));
            foreach (var n in gen.SpawnedNodes) if (n != null) into.Nodes.Add(Pose(n.transform, n.name));
        }

        static void RecordMinions(MinionSpawner spawner, Layout into)
        {
            // The spawn points themselves: the agents step apart from each other in the frames after (avoidance).
            for (int i = 0; i < spawner.Active.Count; i++)
                into.Minions.Add((spawner.Active[i] != null ? spawner.Active[i].name : "-", spawner.SpawnPoints[i]));
        }

        /// <summary>
        /// I-2: on the same seed, the staged nightfall (GenerateOverFrames, async bake, kept loot resettled over frames,
        /// minions over frames) lays out the same graves (type, position, yaw), nodes, kept-loot spots and minion spawn
        /// points as the old all-at-once one (Generate, synchronous bake, RestoreKept with the uncached Resettle, Respawn).
        /// </summary>
        [UnityTest]
        public IEnumerator StagedNightfall_LaysOutTheSameNightAsAllAtOnce()
        {
            yield return LoadLateGame();
            var s = GameSession.Current;
            var night = Object.FindFirstObjectByType<NightController>();
            var gen = Object.FindFirstObjectByType<GraveyardGenerator>();
            var spawner = Object.FindFirstObjectByType<MinionSpawner>();

            // Night 1: lay loot on graves, nodes and open lawn, then clock off: the Ledger keeps it for night 2.
            night.BeginNight();
            yield return night.UntilNightReady();
            var bone = LateGameSetup.FindLoot("Loot_Bone") ?? LateGameSetup.FindLoot("Loot_DeadBranch");
            Assert.IsNotNull(bone, "a loot def to keep");
            var spots = gen.Spawned.Where(g => g != null).Take(40).Select(g => g.transform.position)
                .Concat(gen.SpawnedNodes.Where(n => n != null).Take(20).Select(n => n.transform.position + Vector3.right * 0.2f))
                .ToList();
            foreach (var at in spots) LootPickup.Spawn(new LootItem(bone), at + Vector3.up * 0.5f, at);
            for (float t = 0f; t < 1.5f; t += Time.deltaTime) yield return null; // they land
            night.EndNight();
            night.ContinueToDay();
            yield return null;
            var kept = LootPickup.Kept.ToList();
            Assert.Greater(kept.Count, 20, "the Ledger kept the loot");
            var keptAt = kept.Select(p => p.transform.position).ToList();

            // A: all at once, the old way, on night 2's seed.
            var a = new Layout();
            int nightIndex = s.Clock.NightIndex + 1;
            s.BeginNightRng(nightIndex);
            gen.Generate(s.Config, s.Stats, s.NightRng);
            Record(gen, a);
            var graves = gen.Spawned;
            var nodes = gen.SpawnedNodes;
            LootPickup.RestoreKept(p => LootLanding.Resettle(p.transform.position, p, graves, nodes));
            foreach (var p in kept) a.Kept.Add(p.transform.position);
            spawner.Respawn(s.NightRng.Minions);
            RecordMinions(spawner, a);
            int moved = 0;
            for (int i = 0; i < kept.Count; i++) if ((a.Kept[i] - keptAt[i]).sqrMagnitude > 1e-6f) moved++;
            Assert.Greater(moved, 0, "some kept loot had to move off a new grave or node (the resettle is exercised)");

            // Back to the same Day: the kept loot where it lay, kept again in the same order; nothing spawned.
            spawner.DespawnAll();
            for (int i = 0; i < kept.Count; i++)
            {
                kept[i].transform.position = keptAt[i];
                Assert.IsTrue(kept[i].Keep(), "kept again");
            }
            gen.Clear();
            yield return null;
            yield return null;

            // B: the staged nightfall, through the game's own BeginNight (night index nightIndex again).
            var b = new Layout();
            void OnReady() => RecordMinions(spawner, b);
            night.NightReady += OnReady;
            night.BeginNight();
            Assert.AreEqual(nightIndex, s.Clock.NightIndex, "the same night's seed");
            yield return night.UntilNightReady();
            night.NightReady -= OnReady;
            Record(gen, b);
            foreach (var p in kept) b.Kept.Add(p.transform.position);

            CollectionAssert.AreEqual(a.Graves, b.Graves, "graves: type, position and yaw");
            CollectionAssert.AreEqual(a.Nodes, b.Nodes, "nodes");
            Assert.AreEqual(a.Kept.Count, b.Kept.Count);
            for (int i = 0; i < a.Kept.Count; i++)
                Assert.Less(Vector3.Distance(a.Kept[i], b.Kept[i]), 1e-4f, $"kept item {i}: {a.Kept[i]} vs {b.Kept[i]}");
            // The minion half of the old comparison is dropped (piece 2, Task 7): nightfall spawns no minions now, so the
            // staged and all-at-once paths have nothing to compare but zero. A deterministic raise afterwards would test
            // the raise, not the staging (RaiseDeadSceneTests covers that), so both paths just prove they raise no crew.
            Assert.AreEqual(0, b.Minions.Count, "the staged nightfall raises no crew either");
            Assert.Greater(a.Graves.Count, 12);
            Assert.Greater(a.Nodes.Count, 0);
            Assert.AreEqual(0, a.Minions.Count, "nightfall raises no crew (piece 2: Raise Dead is the only spawn)");
        }

        /// <summary>
        /// Final fix wave: the overtime rebake is cancelled by a nightfall that starts inside its delay. Left running, its
        /// synchronous BuildNavMesh would land mid-stage and replace the async bake with one made over graves still at scale
        /// zero (minions walking through mounds again).
        /// </summary>
        [UnityTest]
        public IEnumerator OvertimeRebake_IsCancelledByANightfallInsideItsDelay()
        {
            yield return LoadLateGame();
            var s = GameSession.Current;
            var night = Object.FindFirstObjectByType<NightController>();
            var gen = Object.FindFirstObjectByType<GraveyardGenerator>();
            night.BeginNight();
            yield return night.UntilNightReady();
            s.Clock.Tick(s.Clock.Remaining + 0.01f); // overtime: ClearGraves starts the rebake countdown
            Assert.AreEqual(NightPhase.Overtime, s.Clock.Phase);
            int before = gen.RebakeCount;
            night.EndNight();
            night.ContinueToDay();
            night.BeginNight(); // well inside the rebake delay
            yield return night.UntilNightReady();
            for (float t = 0f; t < 3f; t += Time.deltaTime) yield return null; // past the old rebake time
            Assert.AreEqual(before, gen.RebakeCount, "no overtime rebake ran after the nightfall took over");
            Assert.Greater(gen.Spawned.Count(g => g != null), 0);
            foreach (var g in gen.Spawned)
            {
                if (g == null) continue;
                Assert.IsFalse(UnityEngine.AI.NavMesh.SamplePosition(g.transform.position, out var hit, 0.35f, UnityEngine.AI.NavMesh.AllAreas),
                    $"the NavMesh covers {g.name} at {g.transform.position} (hit {hit.position}): a late bake saw the graves at zero size");
            }
        }

        /// <summary>Final fix wave: while the clock is in Generate (nightfall setup) the player's verbs refuse: nothing has spawned to work.</summary>
        [UnityTest]
        public IEnumerator PlayerVerbsRefuse_DuringGenerate()
        {
            yield return LoadLateGame();
            var s = GameSession.Current;
            var night = Object.FindFirstObjectByType<NightController>();
            var verbs = Object.FindFirstObjectByType<PlayerVerbs>();
            Assert.IsFalse(s.Clock.IsWorkingNight, "Day");
            night.BeginNight();
            Assert.AreEqual(NightPhase.Generate, s.Clock.Phase);
            Assert.IsTrue(s.Clock.IsNight, "IsNight still includes Generate (HUD, bot)");
            Assert.IsFalse(s.Clock.IsWorkingNight);
            Assert.IsFalse(verbs.Work(1f), "Work");
            Assert.IsFalse(verbs.Swing(1f, true), "Swing");
            Assert.IsFalse(verbs.PickUp(), "PickUp");
            Assert.IsFalse(verbs.Interact(), "Interact");
            yield return night.UntilNightReady();
            Assert.IsTrue(s.Clock.IsWorkingNight, "Running");
        }
    }
}
