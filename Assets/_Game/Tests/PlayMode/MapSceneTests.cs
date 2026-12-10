using System.Collections;
using System.Collections.Generic;
using GraveyardShift.Core.Map;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Coffins;
using GraveyardShift.Gameplay.Districts;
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
    /// The piece 4 map in the real scene (Task 9): night one digs the yard's six shallow plots and nothing else; opening a
    /// district breaks its gate at once and its plots come up at the next nightfall, on their layout spots; an Older Dead
    /// node lifts every grave in its district; a crypt in the row breaks with the pick and spills its loot; with
    /// everything open, every plot, node, station intake, cart stop, gate and structure doorstep is on NavMesh joined to
    /// the portal. Also the stone headstones (moved here from the retired DistrictPassageSceneTests).
    /// </summary>
    public class MapSceneTests
    {
        const string Scene = "Assets/_Game/Scenes/Graveyard.unity";
        const string LayoutPath = "Assets/_Game/Data/Map/MapLayout.asset";

        [SetUp, TearDown]
        public void ForgetLoot()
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
            yield return null; // Start(): the day begins in the breakroom
        }

        static MapLayout Layout()
        {
#if UNITY_EDITOR
            var layout = UnityEditor.AssetDatabase.LoadAssetAtPath<MapLayout>(LayoutPath);
            Assert.IsNotNull(layout, LayoutPath);
            return layout;
#else
            Assert.Ignore("needs the editor's AssetDatabase");
            return null;
#endif
        }

        static UpgradeDef Node(GameSession s, string name)
        {
            foreach (var u in s.Config.upgrades) if (u != null && u.name == name) return u;
            Assert.Fail($"{name} is not in the config");
            return null;
        }

        static float Flat(Vector3 a, Vector3 b)
        {
            var d = a - b;
            d.y = 0f;
            return d.magnitude;
        }

        static LootDef Loot(string name)
        {
#if UNITY_EDITOR
            var def = UnityEditor.AssetDatabase.LoadAssetAtPath<LootDef>($"Assets/_Game/Data/Loot/{name}.asset");
            Assert.IsNotNull(def, name);
            return def;
#else
            Assert.Ignore("needs the editor's AssetDatabase");
            return null;
#endif
        }

        static void Grant(GameSession s, params string[] nodes)
        {
            foreach (var n in nodes) s.Upgrades.SetLevel(Node(s, n), 1);
        }

        static DistrictPlacement Placement(DistrictMap map, string id)
        {
            foreach (var p in map.Placements)
                if (p != null && p.def != null && p.def.name == "District_" + id) return p;
            Assert.Fail($"{id} is not on the map");
            return null;
        }

        static IEnumerator Nightfall()
        {
            var night = Object.FindFirstObjectByType<NightController>();
            night.BeginNight();
            yield return night.UntilNightReady();
            GameSession.Current.Clock.EndOrientation();
            // The summons (a wave of at most 1.5 s, then 0.6 s each): every grave and node workable again.
            for (float giveUp = Time.realtimeSinceStartup + 3f; Time.realtimeSinceStartup < giveUp;) yield return null;
        }

        /// <summary>The graves standing inside a layout outline.</summary>
        static List<Grave> GravesIn(MapLayout.DistrictEntry e)
        {
            var list = new List<Grave>();
            // The generator's list: Grave.All leaves out graves whose summon is still playing (they are disabled).
            foreach (var g in Object.FindFirstObjectByType<GraveyardGenerator>().Spawned)
            {
                var p = g.transform.position;
                if (Outline.Contains(e.outline, new Vector2(p.x, p.z))) list.Add(g);
            }
            return list;
        }

        [UnityTest]
        public IEnumerator NightOne_SpawnsSixShallowYardGraves_AndNothingElse()
        {
            yield return LoadScene();
            var s = GameSession.Current;
            LateGameSetup.LongNight(s);
            yield return Nightfall();
            var layout = Layout();
            var yard = layout.District("StartYard");
            var generator = Object.FindFirstObjectByType<GraveyardGenerator>();
            Assert.AreEqual(6, generator.Spawned.Count, "six graves on night one");
            Assert.AreEqual(6, Grave.All.Count, "all six summoned in");
            var spots = new List<Vector3>();
            foreach (var p in yard.plots) spots.Add(p.position);
            foreach (var g in generator.Spawned)
            {
                Assert.IsNotNull(g.Type);
                Assert.AreEqual("Grave_Shallow", g.Type.name, $"{g.name} is a shallow grave");
                var at = g.transform.position;
                float best = float.MaxValue;
                foreach (var sp in spots) best = Mathf.Min(best, new Vector2(sp.x - at.x, sp.z - at.z).magnitude);
                Assert.Less(best, 0.05f, $"{g.name} at {at} stands on a yard plot spot");
            }
            Assert.AreEqual(0, generator.SpawnedNodes.Count, "no trees or veins with every district locked");
            Assert.AreEqual(6, generator.YardPlots.Count, "the yard's six plots");
        }

        /// <summary>
        /// Task 12: the intro and onboarding tests are set aside, so this is the run-start guard. A new run's first night
        /// (the orientation hold is off for PlayMode, see <see cref="OrientationOff"/>) comes up running on the new map with
        /// the yard's six graves and nothing logged as an error or exception.
        /// </summary>
        [UnityTest]
        public IEnumerator ANewRun_ReachesARunningNightOne_OnTheNewMap()
        {
            // LogAssert.NoUnexpectedReceived() fails on every unexpected message, and the scene logs ordinary Log lines
            // ("[GameSession] seed ..."), so the errors are collected here: an Error, Assert or Exception fails the test.
            var bad = new List<string>();
            void Collect(string condition, string stack, LogType type)
            {
                if (type == LogType.Error || type == LogType.Assert || type == LogType.Exception) bad.Add($"{type}: {condition}");
            }
            Application.logMessageReceived += Collect;
            try
            {
                yield return LoadScene();
                var s = GameSession.Current;
                Assert.IsNotNull(s, "a new run has a session");
                var night = Object.FindFirstObjectByType<NightController>();
                night.BeginNight();
                yield return night.UntilNightReady();
                Assert.AreEqual(NightPhase.Running, s.Clock.Phase, "night one is running");
                Assert.AreEqual(6, Object.FindFirstObjectByType<GraveyardGenerator>().Spawned.Count, "six yard graves");
                yield return null;
            }
            finally { Application.logMessageReceived -= Collect; }
            Assert.IsEmpty(bad, "no error or exception while the run started:\n" + string.Join("\n", bad));
        }

        [UnityTest]
        public IEnumerator OpenDistrict_BreaksItsGate_PlotsAppearNextNightfall()
        {
            yield return LoadScene();
            var s = GameSession.Current;
            LateGameSetup.LongNight(s);
            var map = Object.FindFirstObjectByType<DistrictMap>();
            var rows = Placement(map, "PottersField");
            Assert.IsNotNull(rows.gate, "Potter's Field has a gate");
            Assert.IsFalse(rows.gate.IsOpen, "locked: its gate is shut");

            // Buying the Open node opens the district on the map at once (GameSession's Purchased hook calls SyncWith).
            Grant(s, "Upgrade_OpenPottersField");
            map.SyncWith(s.Districts);
            Assert.IsTrue(rows.gate.IsOpen, "the gate breaks open as soon as the node is bought");
            var e = Layout().District("PottersField");
            Assert.AreEqual(0, GravesIn(e).Count, "no graves by day");

            yield return Nightfall();
            var graves = GravesIn(e);
            int open = s.Districts.OpenPlots(rows.def);
            Assert.Greater(open, 0, "the Open node opens plots");
            Assert.AreEqual(open, graves.Count, "the open plots come up at nightfall");
            var grave = s.Districts.GraveFor(rows.def);
            // Nearest the gate first: the open plots are the layout's first ones.
            for (int i = 0; i < graves.Count; i++)
            {
                Assert.AreSame(grave, graves[i].Type, $"{graves[i].name} digs the district's grave");
                bool onSpot = false;
                for (int k = 0; k < open; k++)
                {
                    var sp = e.plots[k].position;
                    if (new Vector2(sp.x - graves[i].transform.position.x, sp.z - graves[i].transform.position.z).magnitude < 0.05f) onSpot = true;
                }
                Assert.IsTrue(onSpot, $"{graves[i].name} at {graves[i].transform.position} stands on one of the first {open} plot spots");
            }
        }

        [UnityTest]
        public IEnumerator OlderDead_LiftsEveryGraveInTheDistrict()
        {
            yield return LoadScene();
            var s = GameSession.Current;
            LateGameSetup.LongNight(s);
            var map = Object.FindFirstObjectByType<DistrictMap>();
            var rows = Placement(map, "PottersField");
            Grant(s, "Upgrade_OpenPottersField", "Upgrade_PottersFieldPlots", "Upgrade_PottersFieldOlderDead");
            map.SyncWith(s.Districts);
            Assert.IsNotNull(rows.def.liftedGrave, "Potter's Field has a lift");
            yield return Nightfall();
            var graves = GravesIn(Layout().District("PottersField"));
            Assert.AreEqual(s.Districts.OpenPlots(rows.def), graves.Count);
            foreach (var g in graves) Assert.AreSame(rows.def.liftedGrave, g.Type, $"{g.name} is lifted");
        }

        [UnityTest]
        public IEnumerator ACryptBreaksWithThePick_AndSpillsLoot()
        {
            yield return LoadScene();
            var s = GameSession.Current;
            LateGameSetup.LongNight(s);
            var map = Object.FindFirstObjectByType<DistrictMap>();
            Grant(s, "Upgrade_Pickaxe", "Upgrade_OpenCrypts");
            map.SyncWith(s.Districts);
            Assert.Greater(s.Stats.GetInt(StatId.PickTier), 0, "the Old Pick is owned");
            yield return Nightfall();

            Grave crypt = null;
            foreach (var g in Object.FindFirstObjectByType<GraveyardGenerator>().Spawned)
                if (g.IsStructure && (crypt == null || g.transform.position.x > crypt.transform.position.x)) crypt = g;
            Assert.IsNotNull(crypt, "a crypt stands in the row");
            Assert.AreEqual(GraveState.Untouched, crypt.State);

            var verbs = Object.FindFirstObjectByType<PlayerVerbs>();
            verbs.Select(Equip.Pick);
            Assert.AreEqual(Equip.Pick, verbs.Equipped, "the Old Pick in hand");
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var door = crypt.transform.Find("Door");
            Assert.IsNotNull(door, "the crypt's door");
            var outward = crypt.WorkPoint - crypt.transform.position;
            outward.y = 0f;
            outward.Normalize();
            var stand = door.position + outward * 2.2f;
            player.Teleport(new Vector3(stand.x, crypt.transform.position.y + 0.1f, stand.z), Quaternion.LookRotation(-outward));
            yield return null;
            var cam = verbs.GetComponentInChildren<Camera>();
            var flat = door.position - cam.transform.position;
            float drop = -flat.y;
            flat.y = 0f;
            var pitch = typeof(FirstPersonMotor).GetField("_pitch", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            Assert.IsNotNull(pitch, "FirstPersonMotor._pitch was renamed: update this test");
            pitch.SetValue(player, Mathf.Atan2(drop, flat.magnitude) * Mathf.Rad2Deg);
            yield return null;
            yield return null;
            Assert.AreSame(crypt, verbs.Target as Grave, "the crosshair is on the crypt door");

            int before = LootPickup.Loose.Count;
            for (int i = 0; i < 200 && crypt.State != GraveState.Empty; i++)
            {
                verbs.Work(1f);
                yield return null;
            }
            Assert.AreEqual(GraveState.Empty, crypt.State, "the door broke");
            // Thrown loot is out of Loose while it flies; wait (game time, bounded) for it to land at the doorstep.
            for (float t = 0f; t < 4f && LootPickup.Loose.Count <= before; t += Time.deltaTime) yield return null;
            Assert.Greater(LootPickup.Loose.Count, before, "the crypt spilled its loot out of the doorway");
        }

        /// <summary>
        /// Owner, 2026-12-07: an opened gate can be walked through. With every district open, the player's real
        /// CharacterController starts 3 m outside each gate, facing in, holds forward, and must reach 3 m inside (ramps,
        /// pillars and the swung leaves included).
        /// </summary>
        [UnityTest]
        public IEnumerator Player_WalksThroughEveryOpenGate()
        {
            var edition = Edition.Current;
            Edition.Current = EditionKind.Full;
            var capture = Time.captureDeltaTime;
            try
            {
                yield return LoadScene();
                var s = GameSession.Current;
                LateGameSetup.BuyEverything(s);
                var map = Object.FindFirstObjectByType<DistrictMap>();
                map.SyncWith(s.Districts);
                for (int i = 0; i < 40; i++) yield return null; // the leaves finish their swing
                var player = Object.FindFirstObjectByType<FirstPersonMotor>();
                Assert.IsNotNull(player, "the player");
                Time.captureDeltaTime = 1f / 30f;
                var failures = new List<string>();
                int gates = 0;
                foreach (var e in Layout().districts)
                {
                    if (e.id == "StartYard") continue;
                    gates++;
                    var placed = Placement(map, e.id);
                    if (placed.gate == null || !placed.gate.IsOpen) { failures.Add($"{e.id}: gate not open"); continue; }
                    var outward = Quaternion.Euler(0f, e.gateYaw, 0f) * Vector3.forward;
                    var from = e.gate + outward * 3f;
                    var to = e.gate - outward * 3f;
                    if (!Physics.Raycast(from + Vector3.up * 20f, Vector3.down, out var hit, 40f, ~0, QueryTriggerInteraction.Ignore))
                    { failures.Add($"{e.id}: no ground 3 m outside"); continue; }
                    player.Teleport(hit.point + Vector3.up * 0.05f, Quaternion.LookRotation(-outward));
                    yield return null;
                    for (float t = 0f; t < 4f && Flat(player.transform.position, to) > 1f; t += Time.deltaTime)
                    {
                        // Steer straight at the target (a person holding W and aiming at the gap).
                        var d = to - player.transform.position; d.y = 0f;
                        if (d.sqrMagnitude > 0.01f) player.transform.rotation = Quaternion.LookRotation(d.normalized);
                        player.SetMoveInput(Vector2.up, false);
                        yield return null;
                    }
                    player.SetMoveInput(Vector2.zero, false);
                    float left = Flat(player.transform.position, to);
                    if (left > 1f) failures.Add($"{e.id}: stopped {left:0.0} m short, at {player.transform.position}");
                }
                Assert.Greater(gates, 10, "every district's gate was tried");
                Assert.IsEmpty(failures, $"{failures.Count} of {gates} gates could not be walked through:\n" + string.Join("\n", failures));
            }
            finally
            {
                Time.captureDeltaTime = capture;
                Edition.Current = edition;
            }
        }

        static readonly string[] FieldNodes =
        {
            "Upgrade_OpenPottersField", "Upgrade_PottersFieldPlots", "Upgrade_PottersFieldPlots_2", "Upgrade_PottersFieldPlots_3", "Upgrade_PottersFieldPlots_4",
        };

        /// <summary>Map rework, piece 1: the sunken Potter's Field with its whole Plots chain brings up 40 graves, each reachable from the portal (down the ramp).</summary>
        [UnityTest]
        public IEnumerator PottersField_AllFortyPlots_AreDugAndReachable() => AllPlots("PottersField", 40, FieldNodes);

        /// <summary>Map rework, piece 8: the South Field's 40, the same way.</summary>
        [UnityTest]
        public IEnumerator SouthField_AllFortyPlots_AreDugAndReachable() => AllPlots("SouthField", 40,
            "Upgrade_OpenSouthField", "Upgrade_SouthFieldPlots", "Upgrade_SouthFieldPlots_2", "Upgrade_SouthFieldPlots_3", "Upgrade_SouthFieldPlots_4");

        /// <summary>Review fix (2026-12-10): the open South Field is entered by its gate; no plain 4 m passage is cut in the same fence beside it.</summary>
        [UnityTest]
        public IEnumerator SouthField_Open_TheFenceBesideItsGateStands()
        {
            yield return LoadScene();
            var s = GameSession.Current;
            Grant(s, "Upgrade_OpenSouthField");
            Object.FindFirstObjectByType<DistrictMap>().SyncWith(s.Districts);
            yield return null;
            Physics.SyncTransforms();
            Assert.IsTrue(Physics.CheckBox(new Vector3(0f, 1f, -15f), new Vector3(0.2f, 0.4f, 0.6f)), "the yard's south fence still stands at x 0");
            Assert.IsFalse(Physics.CheckBox(new Vector3(-10f, 1f, -15f), new Vector3(1f, 0.4f, 0.6f)), "and the open gate is clear");
        }

        /// <summary>Map rework, piece 9: the Chapel Ruin's 32, six of them down in the crypt.</summary>
        [UnityTest]
        public IEnumerator ChapelRuin_AllPlots_AreDugAndReachable() => AllPlots("ChapelRuin", 32, ChapelNodes);

        static readonly string[] ChapelNodes =
        {
            "Upgrade_OpenSouthField", "Upgrade_OpenChapelRuin", "Upgrade_ChapelRuinPlots", "Upgrade_ChapelRuinPlots_2", "Upgrade_ChapelRuinPlots_3",
            "Upgrade_ChapelRuinPlots_4", "Upgrade_ChapelRuinOlderDead",
        };

        /// <summary>Map rework, piece 10: the Family Terraces' 24, up both ramps.</summary>
        [UnityTest]
        public IEnumerator FamilyTerraces_AllPlots_AreDugAndReachable() => AllPlots("FamilyTerraces", 24,
            "Upgrade_OpenSouthField", "Upgrade_OpenChapelRuin", "Upgrade_OpenFamilyTerraces", "Upgrade_FamilyTerracesPlots", "Upgrade_FamilyTerracesPlots_2", "Upgrade_FamilyTerracesPlots_3",
            "Upgrade_FamilyTerracesPlots_4");

        /// <summary>Map rework, piece 13: the Drowned Acre's 28, through the Potter's Field.</summary>
        [UnityTest]
        public IEnumerator DrownedAcre_AllPlots_AreDugAndReachable() => AllPlots("DrownedAcre", 28, "Upgrade_OpenPottersField", "Upgrade_OpenDrownedAcre",
            "Upgrade_DrownedAcrePlots", "Upgrade_DrownedAcrePlots_2", "Upgrade_DrownedAcrePlots_3", "Upgrade_DrownedAcrePlots_4");

        /// <summary>Map rework, piece 12: the Ossuary Garden's 28, over the Drowned Acre.</summary>
        [UnityTest]
        public IEnumerator OssuaryGarden_AllPlots_AreDugAndReachable() => AllPlots("OssuaryGarden", 28, "Upgrade_OpenPottersField", "Upgrade_OpenDrownedAcre", "Upgrade_OpenOssuaryGarden",
            "Upgrade_OssuaryGardenPlots", "Upgrade_OssuaryGardenPlots_2", "Upgrade_OssuaryGardenPlots_3", "Upgrade_OssuaryGardenPlots_4");

        /// <summary>Map rework, piece 11: the street's 24 crypts and the plaza's ten mausoleums.</summary>
        [UnityTest]
        public IEnumerator WestLane_AllCrypts_AreReachable() => AllPlots("Crypts", 24, "Upgrade_OpenCrypts", "Upgrade_CryptsPlots", "Upgrade_CryptsPlots_2", "Upgrade_CryptsPlots_3");

        [UnityTest]
        public IEnumerator WestLane_AllMausoleums_AreReachable() => AllPlots("Mausoleums", 10, "Upgrade_OpenCrypts", "Upgrade_OpenMausoleums", "Upgrade_MausoleumsPlots",
            "Upgrade_MausoleumsPlots_2", "Upgrade_MausoleumsPlots_3");

        /// <summary>Review (piece 10): loot tossed off the top of a ledge, even from a hop, lands on the ledge below.</summary>
        [UnityTest]
        public IEnumerator FamilyTerraces_ATossOffALedge_LandsBelow()
        {
            yield return LoadScene();
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            player.Teleport(new Vector3(-95.2f, 7.4f, -55f), Quaternion.LookRotation(new Vector3(1f, 0f, -0.6f)));
            var bone = LootPickup.SpawnBuried(new LootItem(Loot("Loot_Bones")), player.transform.position, Quaternion.identity);
            bone.Unbury();
            Assert.IsTrue(player.GetComponentInChildren<CarryStack>().TryAdd(bone), "a bone in your arms");
            player.Teleport(new Vector3(-94.6f, 7.6f, -64f), Quaternion.LookRotation(Vector3.right)); // a hop's height over the middle ledge's edge
            Assert.IsTrue(Object.FindFirstObjectByType<PlayerVerbs>().Toss(), "tossed");
            for (float t = 0f; t < 3f && !bone.IsCollectable; t += Time.deltaTime) yield return null;
            Assert.AreEqual(3f, bone.transform.position.y, 0.6f, "it lies on the bottom ledge");
        }

        /// <summary>Map rework, piece 9: loot tossed down in the crypt stays there (the toss's cast from above used to find the churchyard over its roof).</summary>
        [UnityTest]
        public IEnumerator ChapelCrypt_ATossLandsOnItsFloor()
        {
            yield return LoadScene();
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            player.Teleport(new Vector3(-67f, -2.2f, -41f), Quaternion.LookRotation(Vector3.right));
            yield return null;
            yield return null;
            var bone = LootPickup.SpawnBuried(new LootItem(Loot("Loot_Bones")), player.transform.position, Quaternion.identity);
            bone.Unbury();
            Assert.IsTrue(player.GetComponentInChildren<CarryStack>().TryAdd(bone), "a bone in your arms");
            Assert.IsTrue(Object.FindFirstObjectByType<PlayerVerbs>().Toss(), "tossed");
            for (float t = 0f; t < 2f && !bone.IsCollectable; t += Time.deltaTime) yield return null;
            Assert.AreEqual(-2.3f, bone.transform.position.y, 0.6f, "it lies on the crypt's floor");
            Assert.Greater(bone.transform.position.x, -65f, "out in front of you, not at your feet");
        }

        /// <summary>Review fix (piece 9): the Grasp does not pull loot up through the crypt's roof, and does along its floor.</summary>
        [UnityTest]
        public IEnumerator ChapelCrypt_TheGraspStopsAtItsRoof()
        {
            yield return LoadScene();
            yield return Nightfall();
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var verbs = Object.FindFirstObjectByType<PlayerVerbs>();
            var bone = LootPickup.SpawnBuried(new LootItem(Loot("Loot_Bones")), new Vector3(-60.9f, -2.2f, -36f), Quaternion.identity);
            bone.Unbury();
            foreach (var (at, taken) in new[] { (new Vector3(-60.9f, 1.55f, -33.8f), false), (new Vector3(-60.9f, -2.2f, -39f), true) })
            {
                player.Teleport(at, Quaternion.LookRotation(Vector3.back));
                yield return null;
                var book = Object.FindFirstObjectByType<GraveyardShift.Gameplay.Powers.Spellbook>();
                for (float t = 0f; t < 30f && !book.IsReady(GraveyardShift.Core.Powers.Spell.Grasp); t += Time.deltaTime) yield return null; // the last pull's cooldown
                yield return null;
                Assert.IsTrue(book.IsReady(GraveyardShift.Core.Powers.Spell.Grasp), "the Grasp is ready");
                for (float t = 0f; t < 3f; t += 0.05f) verbs.Pull(0.05f, true);
                verbs.Pull(0.05f, false);
                Assert.AreEqual(taken, player.GetComponentInChildren<CarryStack>().Count > 0, taken ? "pulled in the crypt" : "not through the ground");
            }
        }

        IEnumerator AllPlots(string id, int count, params string[] nodes)
        {
            yield return LoadScene();
            var s = GameSession.Current;
            LateGameSetup.LongNight(s);
            var map = Object.FindFirstObjectByType<DistrictMap>();
            Grant(s, nodes);
            map.SyncWith(s.Districts);
            yield return Nightfall();
            var e = Layout().District(id);
            var graves = GravesIn(e);
            Assert.AreEqual(count, graves.Count, "all the plots are up");
            foreach (var g in graves)
            {
                bool onSpot = false;
                foreach (var sp in e.plots)
                    if (Vector3.Distance(sp.position, g.transform.position) < 0.07f) onSpot = true;
                Assert.IsTrue(onSpot, $"{g.name} stands on a layout spot, on its floor");
            }
            Assert.IsTrue(NavMesh.SamplePosition(Portal.Active.BaseCentre, out var from, 3f, NavMesh.AllAreas), "NavMesh at the portal");
            var path = new NavMeshPath();
            var failures = new List<string>();
            foreach (var g in graves)
            {
                if (!NavMesh.SamplePosition(g.WorkPoint, out var hit, 2f, NavMesh.AllAreas)) { failures.Add($"{g.name}: no NavMesh within 2 m"); continue; }
                NavMesh.CalculatePath(from.position, hit.position, NavMesh.AllAreas, path);
                if (path.status != NavMeshPathStatus.PathComplete) failures.Add($"{g.name}: no path from the portal ({path.status})");
            }
            Assert.IsEmpty(failures, $"{failures.Count} of {graves.Count} graves unreachable:\n" + string.Join("\n", failures));
        }

        static readonly string[] ThicketNodes =
        {
            "Upgrade_OpenDeadwoodThicket", "Upgrade_DeadwoodThicketMoreTrees", "Upgrade_DeadwoodThicketMoreTrees_2",
            "Upgrade_DeadwoodThicketMoreTrees_3", "Upgrade_DeadwoodThicketMoreTrees_4",
        };

        static readonly string[] GroveNodes =
        {
            "Upgrade_OpenHollowGrove", "Upgrade_HollowGroveMoreTrees", "Upgrade_HollowGroveMoreTrees_2", "Upgrade_HollowGroveMoreTrees_3", "Upgrade_HollowGroveMoreTrees_4",
        };

        /// <summary>Map rework, piece 2 (greybox): the thicket with its whole More Trees chain brings up 40 trees on its layout spots, each reachable from the portal (through its gate on the spur).</summary>
        [UnityTest]
        public IEnumerator DeadwoodThicket_AllFortyTrees_SpawnAndAreReachable() => ForestTrees("DeadwoodThicket", ThicketNodes, 40);

        /// <summary>Map rework, piece 3 (greybox): the Grove with its whole More Trees chain brings up its 24 trees, each reachable from the portal through its gate on the road.</summary>
        [UnityTest]
        public IEnumerator HollowGrove_AllTrees_SpawnAndAreReachable() => ForestTrees("HollowGrove", GroveNodes, 24);

        /// <summary>With the thicket and the Grove both open, their shared fence has a way through: the short walk from one to the other stays off the road.</summary>
        [UnityTest]
        public IEnumerator ThicketAndGrove_BothOpen_JoinThroughAPassage()
        {
            yield return LoadScene();
            var s = GameSession.Current;
            LateGameSetup.LongNight(s);
            var map = Object.FindFirstObjectByType<DistrictMap>();
            Grant(s, "Upgrade_OpenDeadwoodThicket", "Upgrade_OpenHollowGrove");
            map.SyncWith(s.Districts);
            yield return Nightfall();
            Assert.IsTrue(NavMesh.SamplePosition(new Vector3(33f, 0f, 39f), out var a, 3f, NavMesh.AllAreas));
            Assert.IsTrue(NavMesh.SamplePosition(new Vector3(39f, 0f, 39f), out var b, 3f, NavMesh.AllAreas));
            var path = new NavMeshPath();
            NavMesh.CalculatePath(a.position, b.position, NavMesh.AllAreas, path);
            Assert.AreEqual(NavMeshPathStatus.PathComplete, path.status);
            float length = 0f;
            for (int i = 1; i < path.corners.Length; i++) length += Vector3.Distance(path.corners[i - 1], path.corners[i]);
            Assert.Less(length, 15f, "through the passage, not round by the gates");
        }

        static readonly string[] QuarryNodes =
        {
            "Upgrade_OpenOpenQuarry", "Upgrade_OpenQuarryRicherVeins", "Upgrade_OpenQuarryRicherVeins_2", "Upgrade_OpenQuarryRicherVeins_3", "Upgrade_OpenQuarryRicherVeins_4",
        };

        /// <summary>Map rework, piece 4 (greybox): the quarry with its whole Richer Veins chain brings up its 40 veins, each reachable from the portal.</summary>
        [UnityTest]
        public IEnumerator OpenQuarry_AllFortyVeins_SpawnAndAreReachable() => ForestTrees("OpenQuarry", QuarryNodes, 40, WorkKind.Metal);

        /// <summary>With the Grove and the quarry both open, their shared fence has a way through.</summary>
        [UnityTest]
        public IEnumerator GroveAndQuarry_BothOpen_JoinThroughAPassage()
        {
            yield return LoadScene();
            var s = GameSession.Current;
            LateGameSetup.LongNight(s);
            var map = Object.FindFirstObjectByType<DistrictMap>();
            Grant(s, "Upgrade_OpenHollowGrove", "Upgrade_OpenOpenQuarry");
            map.SyncWith(s.Districts);
            yield return Nightfall();
            Assert.IsTrue(NavMesh.SamplePosition(new Vector3(69f, 0f, 28f), out var a, 2f, NavMesh.AllAreas));
            Assert.IsTrue(NavMesh.SamplePosition(new Vector3(75f, 0f, 28f), out var b, 2f, NavMesh.AllAreas));
            var path = new NavMeshPath();
            NavMesh.CalculatePath(a.position, b.position, NavMesh.AllAreas, path);
            Assert.AreEqual(NavMeshPathStatus.PathComplete, path.status);
            float length = 0f;
            for (int i = 1; i < path.corners.Length; i++) length += Vector3.Distance(path.corners[i - 1], path.corners[i]);
            Assert.Less(length, 15f, "through the passage, not round by the gates");
        }

        /// <summary>Map rework, piece 7: with the Production Yard and Workshop Row both open, the back way joins the sunken floor to the row; every station is on the portal's NavMesh.</summary>
        [UnityTest]
        public IEnumerator ProductionYard_TheBackWay_JoinsWorkshopRow()
        {
            yield return LoadScene();
            var s = GameSession.Current;
            LateGameSetup.LongNight(s);
            var map = Object.FindFirstObjectByType<DistrictMap>();
            Grant(s, "Upgrade_OpenProductionYard", "Upgrade_OpenWorkshopRow");
            map.SyncWith(s.Districts);
            yield return Nightfall();
            Assert.IsTrue(NavMesh.SamplePosition(new Vector3(64f, -2f, -22f), out var a, 1f, NavMesh.AllAreas), "the sunken floor");
            Assert.IsTrue(NavMesh.SamplePosition(new Vector3(80f, 0f, -20.5f), out var b, 1f, NavMesh.AllAreas), "the row's floor");
            var path = new NavMeshPath();
            NavMesh.CalculatePath(a.position, b.position, NavMesh.AllAreas, path);
            Assert.AreEqual(NavMeshPathStatus.PathComplete, path.status);
            float length = 0f;
            for (int i = 1; i < path.corners.Length; i++) length += Vector3.Distance(path.corners[i - 1], path.corners[i]);
            Assert.Less(length, 45f, "up the back way, not round by the gates");
            foreach (var st in Station.All)
            {
                Assert.IsTrue(NavMesh.SamplePosition(st.IntakeCentre, out var at, 2f, NavMesh.AllAreas), st.Def.id);
                NavMesh.CalculatePath(Portal.Active.BaseCentre, at.position, NavMesh.AllAreas, path);
                Assert.AreEqual(NavMeshPathStatus.PathComplete, path.status, st.Def.id + " is reached from the portal");
            }
        }

        static readonly string[] MineNodes =
        {
            "Upgrade_OpenOldMineEntrance", "Upgrade_OldMineEntranceRicherVeins", "Upgrade_OldMineEntranceRicherVeins_2", "Upgrade_OldMineEntranceRicherVeins_3", "Upgrade_OldMineEntranceRicherVeins_4",
        };

        /// <summary>Map rework, piece 5 (greybox): the mine with its whole Richer Veins chain brings up its 32 veins, each reachable from the portal; the rich ones are all in the cavern, the plain ones in the yard.</summary>
        [UnityTest]
        public IEnumerator OldMine_AllVeins_SpawnAndAreReachable_RichOnesInside()
        {
            yield return ForestTrees("OldMineEntrance", MineNodes, 32, WorkKind.Metal);
            var e = Layout().District("OldMineEntrance");
            foreach (var b in Object.FindObjectsByType<Breakable>(FindObjectsSortMode.None))
            {
                var at = b.transform.position;
                if (b.Kind != WorkKind.Metal || b.OnGrave || !Core.Map.Outline.Contains(e.outline, new Vector2(at.x, at.z))) continue;
                Assert.AreEqual(at.x > 150f, b.name.StartsWith("Rich"), $"{b.name} at {at}");
            }
        }

        static IEnumerator ForestTrees(string district, string[] nodes, int count, WorkKind kind = WorkKind.Wood)
        {
            yield return LoadScene();
            var s = GameSession.Current;
            LateGameSetup.LongNight(s);
            var map = Object.FindFirstObjectByType<DistrictMap>();
            Grant(s, nodes);
            map.SyncWith(s.Districts);
            yield return Nightfall();
            var e = Layout().District(district);
            var trees = new List<Breakable>();
            foreach (var b in Object.FindObjectsByType<Breakable>(FindObjectsSortMode.None))
                if (b.Kind == kind && !b.OnGrave && Core.Map.Outline.Contains(e.outline, new Vector2(b.transform.position.x, b.transform.position.z)))
                    trees.Add(b);
            Assert.AreEqual(count, trees.Count, $"all {count} are up");
            foreach (var t in trees)
            {
                bool onSpot = false;
                foreach (var sp in e.nodeSpots)
                    if (new Vector2(sp.x - t.transform.position.x, sp.z - t.transform.position.z).magnitude < 0.05f) onSpot = true;
                Assert.IsTrue(onSpot, $"{t.name} at {t.transform.position} stands on a layout spot");
            }
            Assert.IsTrue(NavMesh.SamplePosition(Portal.Active.BaseCentre, out var from, 3f, NavMesh.AllAreas), "NavMesh at the portal");
            var path = new NavMeshPath();
            var failures = new List<string>();
            foreach (var t in trees)
            {
                if (!NavMesh.SamplePosition(t.transform.position, out var hit, t.Radius + 1.7f, NavMesh.AllAreas)) { failures.Add($"{t.name}: no NavMesh within reach"); continue; }
                NavMesh.CalculatePath(from.position, hit.position, NavMesh.AllAreas, path);
                if (path.status != NavMeshPathStatus.PathComplete) failures.Add($"{t.name} at {t.transform.position}: no path from the portal ({path.status})");
            }
            Assert.IsEmpty(failures, $"{failures.Count} of {trees.Count} trees unreachable:\n" + string.Join("\n", failures));
        }

        /// <summary>Map rework, piece 1: a grave in the sunken field digs out to a real pit below the field's floor, its loot lying in it.</summary>
        [UnityTest]
        public IEnumerator PottersField_ADigOpensAVisiblePit()
        {
            yield return LoadScene();
            var s = GameSession.Current;
            LateGameSetup.LongNight(s);
            var map = Object.FindFirstObjectByType<DistrictMap>();
            Grant(s, FieldNodes[0]);
            map.SyncWith(s.Districts);
            yield return Nightfall();
            var graves = GravesIn(Layout().District("PottersField"));
            Assert.IsNotEmpty(graves);
            var g = graves[0];
            Assert.IsTrue(g.ApplyDig(1000f, 1f), "dug out");
            yield return null;
            var opening = g.transform.Find("Plot/Opening");
            Assert.IsNotNull(opening, "the grave cuts the floor");
            Assert.IsTrue(opening.gameObject.activeInHierarchy && opening.GetComponent<Renderer>().enabled, "its opening is drawn");
            Assert.AreEqual(GraveyardShift.Core.Map.GroundStencil.Sunken, (int)opening.GetComponent<Renderer>().sharedMaterial.GetFloat("_StencilRef"),
                "a sunken grave's opening cuts only the sunken floor, never the yard's ground in front of it");
            var mound = g.transform.Find("Mound");
            if (mound != null)
                foreach (var r in mound.GetComponentsInChildren<Renderer>()) Assert.IsFalse(r.enabled, $"{r.name}: the mound is gone");
            int lying = 0;
            foreach (var p in LootPickup.Loose)
                if (p != null && Flat(p.transform.position, g.transform.position) < 1.5f)
                {
                    lying++;
                    Assert.Less(p.transform.position.y, -1f, $"{p.name} lies down in the pit, below the field's floor");
                }
            Assert.Greater(lying, 0, "its loot lies in the pit");
        }

        [UnityTest]
        public IEnumerator EverythingOpen_EverySpotIsReachableFromThePortal()
        {
            var edition = Edition.Current;
            Edition.Current = EditionKind.Full;
            try
            {
                yield return LoadScene();
                var s = GameSession.Current;
                LateGameSetup.BuyEverything(s);
                LateGameSetup.LongNight(s);
                yield return Nightfall();

                Assert.IsTrue(NavMesh.SamplePosition(Portal.Active.BaseCentre, out var from, 3f, NavMesh.AllAreas), "NavMesh at the portal");
                var path = new NavMeshPath();
                var failures = new List<string>();
                int checkedSpots = 0;
                void Check(string what, Vector3 at, float within = 2f)
                {
                    checkedSpots++;
                    if (!NavMesh.SamplePosition(at, out var hit, within, NavMesh.AllAreas)) { failures.Add($"{what} at {at}: no NavMesh within {within} m"); return; }
                    NavMesh.CalculatePath(from.position, hit.position, NavMesh.AllAreas, path);
                    if (path.status != NavMeshPathStatus.PathComplete) failures.Add($"{what} at {at}: no path from the portal ({path.status})");
                }

                var generator = Object.FindFirstObjectByType<GraveyardGenerator>();
                foreach (var g in generator.Spawned) Check(g.IsStructure ? $"{g.name} doorstep" : g.name, g.WorkPoint);
                foreach (var n in generator.SpawnedNodes) if (n != null) Check(n.name, n.transform.position, 2.5f);
                foreach (var st in Object.FindObjectsByType<Station>(FindObjectsSortMode.None)) Check($"{st.Def.id} intake", st.IntakeCentre);
                var layout = Layout();
                foreach (var stop in layout.stops) Check($"stop {stop.id}", stop.position);
                foreach (var e in layout.districts)
                {
                    if (e.id == "StartYard") continue;
                    var outward = Quaternion.Euler(0f, e.gateYaw, 0f) * Vector3.forward;
                    Check($"gate {e.id} (outside)", e.gate + outward * 1.5f);
                    Check($"gate {e.id} (inside)", e.gate - outward * 1.5f);
                }
                Assert.Greater(generator.Spawned.Count, 100, "every district's plots are up");
                Assert.IsEmpty(failures, $"{failures.Count} of {checkedSpots} spots unreachable:\n" + string.Join("\n", failures));
            }
            finally { Edition.Current = edition; }
        }

        /// <summary>In the built scene a plain grave's headstone is a Metal breakable called Headstone (moved from DistrictPassageSceneTests).</summary>
        [UnityTest]
        public IEnumerator YardHeadstones_AreMetalBreakables()
        {
            yield return LoadScene();
            var s = GameSession.Current;
            StoneYard.Set(s.Config);
            LateGameSetup.LongNight(s);
            var night = Object.FindFirstObjectByType<NightController>();
            night.BeginNight();
            yield return night.UntilNightReady();
            StoneYard.Restore();
            for (float giveUp = Time.realtimeSinceStartup + 5f; Time.realtimeSinceStartup < giveUp;) yield return null;
            int stones = 0;
            foreach (var g in Grave.All)
            {
                if (g.Type == null || g.Type.markerKind != WorkKind.Metal) continue;
                stones++;
                var b = g.Marker;
                Assert.IsNotNull(b, $"{g.name} has its headstone");
                Assert.AreEqual(WorkKind.Metal, b.Kind);
                Assert.AreEqual("Headstone", b.Label);
                Assert.IsTrue(b.IsWorkable, $"{g.name}: the headstone is workable");
                Assert.IsTrue(WorkRegistry.Breakables.Contains(b), "minions can find it");
            }
            Assert.Greater(stones, 0, "the stone yard brings plain graves");
        }
            /// <summary>
        /// Fix round 1 (the review's walking-distance finding; coordinator's ruling): in play a raised crafter rises at the
        /// grave the player picks, and the stations stand 30-100 m east of the yard. This makes the walk visible and guards
        /// it: with the coffin bench, a carpenter, the nail press and the station districts bought, a carpenter raised with
        /// the real <see cref="MinionSpawner.Raise"/> from the open yard grave nearest the bench, and a smith raised from the
        /// yard grave nearest the nail press (the farthest station after the bench), must each be working within 60 s. Both
        /// times are measured in full (up to 180 s) and logged before either is asserted.
        /// </summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator RaisedFromTheYard_ACarpenterAndASmith_StartWorkingWithinAMinute()
        {
            yield return LoadScene();
            var s = GameSession.Current;
            LateGameSetup.LongNight(s);
            Grant(s, "Upgrade_OpenProductionYard", "Upgrade_OpenWorkshopRow", "Upgrade_BuildNailPress", "Upgrade_CoffinBench",
                "Upgrade_Carpenter", "Upgrade_SkeletonSmith");
            Object.FindFirstObjectByType<DistrictMap>().SyncWith(s.Districts);
            RaisedCrew.LastTheNight(s); // the raised minions last the night: no duration end mid-walk
            yield return Nightfall();

            var bench = Station.Find("bench");
            var press = Station.Find("nailpress");
            Assert.IsNotNull(bench, "the coffin bench");
            Assert.IsNotNull(press, "the nail press");
            Assert.IsTrue(bench.Built && press.Built, "both built");
            // The farthest station from the yard (its centre, the origin) other than the bench is the nail press.
            foreach (var st in Station.All)
                if (st != null && st != bench)
                    Assert.LessOrEqual(Flat(st.IntakeCentre, Vector3.zero), Flat(press.IntakeCentre, Vector3.zero) + 0.01f, $"{st.Def.id} is nearer the yard than the press");

            // Work for both: two plank bundles and a nail bundle on the table, an ingot on the press.
            var table = CoffinBench.Active.TableCentre;
            LootPickup.Spawn(new LootItem(Loot("Loot_PlankBundle")), table + new Vector3(-0.35f, 0.5f, -0.35f), table + new Vector3(-0.35f, 0f, -0.35f));
            LootPickup.Spawn(new LootItem(Loot("Loot_PlankBundle")), table + new Vector3(-0.35f, 0.5f, 0.1f), table + new Vector3(-0.35f, 0f, 0.1f));
            LootPickup.Spawn(new LootItem(Loot("Loot_NailBundle")), table + new Vector3(0.35f, 0.5f, 0f), table + new Vector3(0.35f, 0f, 0f));
            var intake = press.IntakeCentre;
            LootPickup.Spawn(new LootItem(Loot("Loot_IronIngot")), intake + Vector3.up * 0.5f, intake);
            for (float t = 0f; t < 4f && !(bench.IsWorkable && press.IsWorkable); t += Time.deltaTime) yield return null;
            Assert.IsTrue(bench.IsWorkable, "the bench has a craft's inputs");
            Assert.IsTrue(press.IsWorkable, "the press has an ingot");

            var generator = Object.FindFirstObjectByType<GraveyardGenerator>();
            var spawner = Object.FindFirstObjectByType<MinionSpawner>();
            Grave NearestYardGrave(Vector3 to)
            {
                Grave best = null;
                foreach (var g in generator.Spawned)
                    if (g != null && g.isActiveAndEnabled && g.State == GraveState.Untouched && Flat(g.transform.position, Vector3.zero) < 20f
                        && (best == null || Flat(g.transform.position, to) < Flat(best.transform.position, to))) best = g;
                return best;
            }

            var fromBench = NearestYardGrave(bench.IntakeCentre);
            Assert.IsNotNull(fromBench, "an open yard grave");
            var benchGraveAt = fromBench.transform.position;
            var carpenter = spawner.Raise(MinionRole.Carpenter, fromBench);
            Assert.IsNotNull(carpenter, "a carpenter rose from the yard grave");
            var fromPress = NearestYardGrave(press.IntakeCentre);
            Assert.IsNotNull(fromPress, "a second open yard grave");
            var pressGraveAt = fromPress.transform.position;
            var smith = spawner.Raise(MinionRole.Smith, fromPress);
            Assert.IsNotNull(smith, "a smith rose from the yard grave");

            float carpenterAt = -1f, smithAt = -1f;
            for (float t = 0f; t < 180f && (carpenterAt < 0f || smithAt < 0f); t += Time.deltaTime)
            {
                if (carpenterAt < 0f && carpenter.IsWorking && ReferenceEquals(carpenter.WorkTarget, bench)) carpenterAt = t;
                if (smithAt < 0f && smith.IsWorking && ReferenceEquals(smith.WorkTarget, press)) smithAt = t;
                yield return null;
            }
            Debug.Log($"[MapSceneTests] walk to work: carpenter from the yard grave at {benchGraveAt} to the bench {(carpenterAt < 0f ? "not working after 180" : carpenterAt.ToString("0.0"))} s (straight line {Flat(benchGraveAt, bench.IntakeCentre):0} m); smith from {pressGraveAt} to the nail press {(smithAt < 0f ? "not working after 180" : smithAt.ToString("0.0"))} s (straight line {Flat(pressGraveAt, press.IntakeCentre):0} m)"); // loc-ok
            Assert.IsTrue(carpenterAt >= 0f && carpenterAt < 60f, $"the carpenter was working the bench within 60 s (took {(carpenterAt < 0f ? "over 180" : carpenterAt.ToString("0.0"))} s)");
            Assert.IsTrue(smithAt >= 0f && smithAt < 60f, $"the smith was working the nail press within 60 s (took {(smithAt < 0f ? "over 180" : smithAt.ToString("0.0"))} s)");
        }
    }
}
