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
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The generic crafting station in the real scene, proven on the charcoal kiln (piece 3, Task 3): wood set on its
    /// intake becomes charcoal beside it, a full intake leaves a whole item lying and carriers leave it, overtime takes
    /// input only with the keep node, the pad is fixed yard dressing that moves no plot and is reachable from the portal.
    /// Worked mode is proven on the scene's sawmill and nail press (Task 6) and the bench (Task 5).
    /// </summary>
    public class StationSceneTests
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
            yield return null; // Start(): the day begins in the workshop
        }

        static T Asset<T>(string path) where T : Object
        {
#if UNITY_EDITOR
            var a = UnityEditor.AssetDatabase.LoadAssetAtPath<T>(path);
            Assert.IsNotNull(a, path);
            return a;
#else
            Assert.Ignore("needs the editor's AssetDatabase");
            return null;
#endif
        }

        static LootDef Loot(string name) => Asset<LootDef>($"{LootDir}/{name}.asset");

        static Station Kiln
        {
            get
            {
                var k = Station.Find("kiln");
                Assert.IsNotNull(k, "a kiln station in the scene");
                return k;
            }
        }

        static void Add(StatId stat, float value)
        {
            var s = GameSession.Current;
            s.Stats.AddModifier(new StatModifier(stat, StatOp.Add, value, s));
        }

        /// <summary>The kiln built and a long night running, with the player out in the yard (not clocking off).</summary>
        static IEnumerator BuiltNight()
        {
            yield return LoadScene();
            Add(StatId.KilnBuilt, 1);
            Add(StatId.NightLength, 1000);
            var nightfall = Object.FindFirstObjectByType<NightController>();
            nightfall.BeginNight();
            yield return nightfall.UntilNightReady();
            GameSession.Current.Clock.EndOrientation();
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var at = Kiln.IntakeCentre;
            player.Teleport(new Vector3(at.x - 4f, 0.1f, at.z - 2f), Quaternion.identity);
            yield return null;
            Assert.AreEqual(NightPhase.Running, GameSession.Current.Clock.Phase);
            Assert.IsTrue(Kiln.Built);
        }

        static LootPickup SetOnIntake(Station st, LootDef def, Vector3 offset)
        {
            var at = st.IntakeCentre + offset;
            return LootPickup.Spawn(new LootItem(def), at + Vector3.up * 0.5f, at);
        }

        static int LooseOf(LootDef def)
        {
            int n = 0;
            foreach (var p in LootPickup.Loose)
                if (p.Item.Def == def) n++;
            return n;
        }

        static bool ContainsLoose(LootPickup p)
        {
            foreach (var l in LootPickup.Loose)
                if (l == p) return true;
            return false;
        }

        static float Flat(Vector3 a, Vector3 b)
        {
            var d = a - b;
            d.y = 0f;
            return d.magnitude;
        }

        [UnityTest]
        public IEnumerator Kiln_TakesWoodOnItsIntake_AndMakesCharcoal()
        {
            yield return BuiltNight();
            var kiln = Kiln;
            var charcoal = Loot("Loot_Charcoal");
            Assert.AreSame(charcoal, kiln.Def.outputItem, "the kiln makes Loot_Charcoal");
            Assert.IsNotNull(kiln.NeedsLine(), "empty: it says what it needs");
            Assert.IsFalse(kiln.IsHot, "cold while idle");
            Assert.IsFalse(kiln.IsWorkable, "a timed station is never worked");

            var branchDef = Loot("Loot_DeadBranch");
            SetOnIntake(kiln, branchDef, Vector3.zero);
            bool sawHot = false;
            float t = 0f;
            while (LooseOf(charcoal) < 2 && t < 12f)
            {
                t += Time.deltaTime;
                yield return null;
                sawHot |= kiln.IsHot;
            }
            Assert.AreEqual(2, LooseOf(charcoal), $"two charcoal came out within 12 s (after {t:0.0} s; wood {kiln.Core.Units(0)}, busy {kiln.Core.Busy})");
            Assert.AreEqual(0, LooseOf(branchDef), "the branch went in"); // by def: the pooled pickup comes back as charcoal
            Assert.IsTrue(sawHot, "the kiln glowed while it burned");
            foreach (var p in LootPickup.Loose)
            {
                if (p.Item.Def != charcoal) continue;
                Assert.Less(Flat(p.transform.position, kiln.OutputPoint), 1.6f, $"charcoal at {p.transform.position} is near the output point {kiln.OutputPoint}");
                Assert.IsFalse(kiln.OnIntake(p.transform.position), "charcoal lands off the intake");
            }
            Assert.AreEqual(0, kiln.Core.Units(0));
            StringAssert.DoesNotStartWith("[", kiln.Status(), "the status line comes from the tables");
        }

        [UnityTest]
        public IEnumerator FullIntake_RefusesWholeItem_AndCarriersLeaveIt()
        {
            yield return BuiltNight();
            var kiln = Kiln;
            Add(StatId.KilnSpeed, -0.99f); // a job takes ~500 s, so no room opens during the test
            Assert.IsTrue(kiln.Core.TryAdd(GraveyardShift.Core.Orders.MaterialKind.Wood, 8), "eight wood in");
            yield return null;
            yield return null;
            Assert.AreEqual(1, kiln.Core.Busy, "a job started");
            Assert.AreEqual(7, kiln.Core.Units(0), "7/8 wood left");

            var branch = SetOnIntake(kiln, Loot("Loot_DeadBranch"), Vector3.zero); // 2 units: does not fit whole
            for (float t = 0f; t < 1f; t += Time.deltaTime) yield return null;
            Assert.IsTrue(ContainsLoose(branch), "the branch is refused whole and lies there");
            Assert.AreEqual(7, kiln.Core.Units(0), "not half-eaten");
            Assert.IsTrue(kiln.Holds(branch), "the kiln holds it");
            Assert.IsTrue(Station.AnyHolds(branch));

            var raised = RaisedCrew.Rise(MinionRole.Hauler, 1);
            Assert.AreEqual(1, raised.Count, "a hauler rose");
            var brain = raised[0];
            var nearest = typeof(MinionBrain).GetMethod("NearestFreeLoot", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            Assert.IsNotNull(nearest, "MinionBrain.NearestFreeLoot was renamed: update this test");
            Assert.AreNotSame(branch, nearest.Invoke(brain, null), "the hauler's search skips the held branch");

            // Its walk-past auto-collect too: held right over the branch.
            var carrier = brain.GetComponent<CarryStack>();
            var agent = brain.GetComponent<UnityEngine.AI.NavMeshAgent>();
            var at = kiln.IntakeCentre;
            for (float t = 0f; t < 1.5f; t += Time.deltaTime)
            {
                if (agent != null && agent.isOnNavMesh) agent.Warp(at);
                else brain.transform.position = at;
                yield return null;
                foreach (var p in carrier.Carried) Assert.AreNotEqual(branch, p, $"the hauler took the branch off the intake after {t:0.00} s");
            }
            Assert.IsTrue(ContainsLoose(branch), "the branch still lies on the intake");
            Assert.IsTrue(kiln.OnIntake(branch.transform.position));
        }

        /// <summary>
        /// The player stands 4.6 m out in front of the intake, faces it and tosses one piece: the aim point (3.2 m ahead)
        /// is 0.5 m past the intake's rim, inside the snap reach. Returns the tossed piece.
        /// </summary>
        static LootPickup TossFromThePorch(Station st, LootDef def)
        {
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var verbs = Object.FindFirstObjectByType<PlayerVerbs>();
            var carry = player.GetComponentInChildren<CarryStack>();
            var intake = st.IntakeCentre;
            var away = intake - st.transform.Find("Body").position;
            away.y = 0f;
            away.Normalize();
            var stand = intake + away * (st.IntakeRadius + 0.5f + 3.2f);
            player.Teleport(new Vector3(stand.x, intake.y + 0.1f, stand.z), Quaternion.LookRotation(-away));
            var piece = LootPickup.SpawnBuried(new LootItem(def), player.transform.position, Quaternion.identity);
            piece.Unbury();
            Assert.IsTrue(carry.TryAdd(piece), "in your arms");
            Assert.IsTrue(verbs.Toss(), "tossed");
            return piece;
        }

        [UnityTest]
        public IEnumerator Overtime_AcceptsOnlyWithItsKeepNode()
        {
            yield return BuiltNight();
            var s = GameSession.Current;
            var kiln = Kiln;
            var branchDef = Loot("Loot_DeadBranch");
            s.Clock.Tick(s.Clock.Remaining + 1f);
            Assert.AreEqual(NightPhase.Overtime, s.Clock.Phase);
            yield return null;

            // Without Kiln Keep: nothing is taken, a set-down branch stays loose, a toss comes down on the ground.
            Assert.IsFalse(kiln.Core.Accepting, "overtime without the keep node: takes nothing");
            Assert.IsFalse(kiln.TakesDeliveries, "and carriers take everything to the portal");
            var lying = SetOnIntake(kiln, branchDef, Vector3.zero);
            for (float t = 0f; t < 1f; t += Time.deltaTime) yield return null;
            Assert.IsTrue(ContainsLoose(lying), "a branch set on the intake stays loose");
            Assert.IsFalse(kiln.Holds(lying), "and is not the kiln's");
            var tossed = TossFromThePorch(kiln, branchDef);
            Assert.IsFalse(kiln.OnIntake(tossed.LandingPoint), $"not snapped onto the intake (lands at {tossed.LandingPoint})");
            for (float t = 0f; t < 1.5f; t += Time.deltaTime) yield return null;
            Assert.IsTrue(ContainsLoose(tossed), "it rests on the ground");
            Assert.AreEqual(0, kiln.Core.Units(0), "nothing went in");

            // With it: the branch lying on the intake goes in, a toss from the porch snaps on and goes in, no job starts.
            Add(StatId.KilnKeep, 1);
            for (float t = 0f; t < 2f && kiln.Core.Units(0) < 2; t += Time.deltaTime) yield return null;
            Assert.AreEqual(2, kiln.Core.Units(0), "with the keep node the lying branch is taken");
            Assert.IsTrue(kiln.TakesDeliveries, "and carriers bring it wood");
            var second = TossFromThePorch(kiln, branchDef);
            Assert.IsTrue(kiln.OnIntake(second.LandingPoint), $"a toss snaps onto the intake (lands at {second.LandingPoint})");
            for (float t = 0f; t < 3f && kiln.Core.Units(0) < 4; t += Time.deltaTime) yield return null;
            Assert.AreEqual(4, kiln.Core.Units(0), "the tossed branch went in");
            Assert.AreEqual(0, kiln.Core.Busy, "no job starts in overtime");
            StringAssert.DoesNotStartWith("[", kiln.Status());

            Object.FindFirstObjectByType<NightController>().EndNight();
            Assert.AreEqual(4, kiln.Core.Units(0), "kept at dawn");
        }

        [UnityTest]
        public IEnumerator EndNight_LosesTheStockWithoutTheKeepNode()
        {
            yield return BuiltNight();
            var kiln = Kiln;
            Add(StatId.KilnSpeed, -0.99f);
            SetOnIntake(kiln, Loot("Loot_DeadBranch"), Vector3.zero);
            for (float t = 0f; t < 3f && kiln.Core.Busy < 1; t += Time.deltaTime) yield return null;
            Assert.AreEqual(1, kiln.Core.Busy, "a job is under way");
            Object.FindFirstObjectByType<NightController>().EndNight();
            Assert.AreEqual(0, kiln.Core.Units(0), "the stock is lost at dawn");
            Assert.AreEqual(0, kiln.Core.Busy, "and the job under way");
            Assert.IsFalse(kiln.IsHot, "cold by day");
        }

        /// <summary>
        /// Bought at the counter by day: the body (and its collider) is there at once, for the night's NavMesh bake, but
        /// its summon waits for the night and plays on the first Running frame.
        /// </summary>
        [UnityTest]
        public IEnumerator BuiltByDay_SummonsAtNightfall()
        {
            yield return LoadScene();
            var s = GameSession.Current;
            Assert.AreEqual(NightPhase.Day, s.Clock.Phase);
            var kiln = Kiln;
            var body = kiln.transform.Find("Body");
            Assert.IsNotNull(body);
            Assert.IsFalse(body.gameObject.activeInHierarchy, "hidden until built");
            Add(StatId.KilnBuilt, 1);
            Add(StatId.NightLength, 1000);
            yield return null;
            yield return null;
            Assert.IsTrue(kiln.Built);
            var scale = body.localScale;
            Assert.IsTrue(body.gameObject.activeInHierarchy, "the body is there by day");
            Assert.IsNull(body.GetComponent<GraveSummon>(), "no summon by day: the player is underground");
            var box = body.GetComponent<Collider>();
            Assert.IsNotNull(box);
            Assert.IsTrue(box.enabled && box.gameObject.activeInHierarchy, "the body's collider is active before Running begins");
            Assert.Greater(box.bounds.size.x, 1f, "at full size before Running begins");

            var nightfall = Object.FindFirstObjectByType<NightController>();
            nightfall.BeginNight();
            yield return nightfall.UntilNightReady();
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var at = kiln.IntakeCentre;
            player.Teleport(new Vector3(at.x - 4f, 0.1f, at.z - 2f), Quaternion.identity);
            yield return null;
            Assert.AreEqual(NightPhase.Running, s.Clock.Phase);
            Assert.IsNotNull(body.GetComponent<GraveSummon>(), "the summon starts on the first Running frame");
            Assert.Less(body.localScale.x, 0.01f, "the body waits hidden for its summon");
            for (float t = 0f; t < 1.5f; t += Time.deltaTime) yield return null;
            Assert.AreEqual(scale.x, body.localScale.x, 0.001f, "the summon played and left it at full size");
        }

        /// <summary>
        /// Building the kiln moves no grave: the whole grid and the open plots are the same, element by element, before
        /// and after; the body's colliders lie inside the pad's box; no plot comes within the 0.9 m decor clearance of the
        /// pad; the pad is under the generator's Decor root and low.
        /// </summary>
        [UnityTest]
        public IEnumerator PlotsIdenticalBeforeAndAfterBuilding()
        {
            yield return LoadScene();
            var s = GameSession.Current;
            var generator = Object.FindFirstObjectByType<GraveyardGenerator>();
            var kiln = Kiln;
            Assert.IsFalse(kiln.Built, "not built at the start of a run");
            var pad = kiln.GetComponent<Collider>();
            Assert.IsNotNull(pad, "the pad has a collider");
            Assert.IsTrue(pad.transform.IsChildOf(generator.transform.Find("Decor")), "the pad is under the generator's decor root");
            Assert.LessOrEqual(pad.bounds.max.y, 0.15f, "a low pad");

            var lifted = Object.Instantiate(s.Config);
            lifted.startYardPlotCap = 1000;
            try
            {
                var before = generator.YardPlotPositions(lifted);
                var capped = generator.YardPlotPositions(s.Config);
                Add(StatId.KilnBuilt, 1);
                yield return null;
                yield return null;
                Assert.IsTrue(kiln.Built, "the kiln is built");

                var body = kiln.transform.Find("Body").GetComponentsInChildren<Collider>(false);
                Assert.Greater(body.Length, 0, "the kiln has colliders");
                var padBox = pad.bounds;
                const float Eps = 0.001f;
                foreach (var c in body)
                {
                    Assert.IsTrue(c.enabled && c.gameObject.activeInHierarchy, $"kiln collider {c.name} is active when the plots are measured");
                    var cb = c.bounds;
                    Assert.IsTrue(cb.min.x >= padBox.min.x - Eps && cb.max.x <= padBox.max.x + Eps && cb.min.z >= padBox.min.z - Eps && cb.max.z <= padBox.max.z + Eps,
                        $"kiln collider {c.name} {cb} lies inside the pad's box {padBox}");
                }

                var after = generator.YardPlotPositions(lifted);
                Assert.AreEqual(before.Count, after.Count, "same number of plots in the whole grid");
                for (int i = 0; i < before.Count; i++) Assert.AreEqual(before[i], after[i], $"plot {i} did not move");
                var cappedAfter = generator.YardPlotPositions(s.Config);
                Assert.AreEqual(capped.Count, cappedAfter.Count);
                for (int i = 0; i < capped.Count; i++) Assert.AreEqual(capped[i], cappedAfter[i], $"open plot {i} did not move");

                var grown = padBox;
                grown.Expand(new Vector3(1.8f, 0f, 1.8f)); // GraveyardGenerator.decorClearance (0.9 m) each side
                foreach (var p in after)
                {
                    var grave = new Bounds(new Vector3(p.x, padBox.center.y, p.z),
                        new Vector3(GraveyardGenerator.GraveHalf.x * 2f, padBox.size.y, GraveyardGenerator.GraveHalf.y * 2f));
                    Assert.IsFalse(grown.Intersects(grave), $"plot at {p} is within 0.9 m of the kiln pad {padBox}");
                }
            }
            finally { Object.Destroy(lifted); }
        }

        /// <summary>
        /// Charcoal lands off the intake, off the portal's base at Portal Pull's widest reach, and clear of every yard
        /// grave's footprint (the output point plus the spread plus a lump's half-diagonal); the whole intake is outside
        /// that reach too, so the portal never takes input off it.
        /// </summary>
        [UnityTest]
        public IEnumerator OutputLandsOffTheIntakeThePortalAndTheGraves()
        {
            yield return LoadScene();
            var s = GameSession.Current;
            var kiln = Kiln;
            var output = kiln.OutputPoint;
            Assert.Greater(Flat(output, kiln.IntakeCentre), kiln.IntakeRadius + Station.MaxOutputSpread, "outputs land off the intake");

            var owner = new object();
            foreach (var def in s.Config.upgrades)
            {
                if (def == null || def.modifiersPerLevel == null) continue;
                foreach (var m in def.modifiersPerLevel)
                    if (m.stat == StatId.PortalRadius) s.Stats.AddModifier(m.ForLevel(Mathf.Max(1, def.maxLevel), owner));
            }
            float reach = s.Stats.Get(StatId.PortalRadius);
            var portalAt = Portal.Active.transform.position;
            Assert.IsFalse(Portal.Active.IsOnBase(output), "off the base at its widest reach");
            Assert.Greater(Flat(output, portalAt) - Station.MaxOutputSpread, reach, $"outputs land outside the widest reach ({reach} m)");
            Assert.Greater(Flat(kiln.IntakeCentre, portalAt) - kiln.IntakeRadius, reach, "the whole intake is outside the widest reach");
            s.Stats.RemoveModifiersFromSource(owner);

            var generator = Object.FindFirstObjectByType<GraveyardGenerator>();
            var lifted = Object.Instantiate(s.Config);
            lifted.startYardPlotCap = 1000;
            try
            {
                float r = Station.MaxOutputSpread + 0.2f; // a charcoal lump's half-diagonal, generous
                var half = GraveyardGenerator.GraveHalf;
                foreach (var p in generator.YardPlotPositions(lifted))
                {
                    bool overlaps = Mathf.Abs(output.x - p.x) < half.x + r && Mathf.Abs(output.z - p.z) < half.y + r;
                    Assert.IsFalse(overlaps, $"charcoal from {output} (reach {r} m) can land on the grave at {p}");
                }
            }
            finally { Object.Destroy(lifted); }
        }

        /// <summary>The intake and the output point have NavMesh with a complete path from the portal's deposit point, the kiln built.</summary>
        [UnityTest]
        public IEnumerator KilnPad_IsReachableFromThePortal()
        {
            yield return BuiltNight();
            var kiln = Kiln;
            Assert.IsTrue(UnityEngine.AI.NavMesh.SamplePosition(Portal.Active.BaseCentre, out var from, 3f, UnityEngine.AI.NavMesh.AllAreas), "NavMesh at the portal");
            var path = new UnityEngine.AI.NavMeshPath();
            foreach (var (at, what, reach) in new[] { (kiln.IntakeCentre, "the intake", kiln.IntakeRadius), (kiln.OutputPoint, "the output point", 0.6f) })
            {
                Assert.IsTrue(UnityEngine.AI.NavMesh.SamplePosition(at, out var hit, reach + 0.5f, UnityEngine.AI.NavMesh.AllAreas), $"NavMesh near {what} {at}");
                Assert.LessOrEqual(Flat(hit.position, at), reach, $"NavMesh within reach of {what} (nearest at {hit.position})");
                UnityEngine.AI.NavMesh.CalculatePath(from.position, hit.position, UnityEngine.AI.NavMesh.AllAreas, path);
                Assert.AreEqual(UnityEngine.AI.NavMeshPathStatus.PathComplete, path.status, $"a path from the portal to {what}");
            }
        }

        // ───────────────────────────── the sawmill and the nail press (Task 6) ─────────────────────────────

        static Station Worked(string id)
        {
            var st = Station.Find(id);
            Assert.IsNotNull(st, $"a {id} station in the scene");
            Assert.IsTrue(st.IsWorked, $"the {id} is worked, not timed");
            return st;
        }

        /// <summary>One station built and a long night running, the player out on the lawn away from every station.</summary>
        static IEnumerator WorkedNight(StatId built)
        {
            yield return LoadScene();
            Add(built, 1);
            Add(StatId.NightLength, 1000);
            var nightfall = Object.FindFirstObjectByType<NightController>();
            nightfall.BeginNight();
            yield return nightfall.UntilNightReady();
            GameSession.Current.Clock.EndOrientation();
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            player.Teleport(new Vector3(-1f, 0.1f, 4f), Quaternion.identity);
            yield return null;
            for (float t = 0f; t < 1.8f; t += Time.deltaTime) yield return null; // the station's summon plays on the first Running frames: its collider is full size after it
            Assert.AreEqual(NightPhase.Running, GameSession.Current.Clock.Phase);
        }

        /// <summary>Stands the player 2.3 m in front of the station's body and aims the camera at its middle (the bench test's way).</summary>
        static IEnumerator AimAt(Station st)
        {
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var verbs = Object.FindFirstObjectByType<PlayerVerbs>();
            var aim = st.WorkPoint;
            var away = st.IntakeCentre - aim;
            away.y = 0f;
            away.Normalize();
            var stand = aim + away * 2.3f;
            player.Teleport(new Vector3(stand.x, 0.1f, stand.z), Quaternion.LookRotation(-away));
            yield return null;
            var cam = verbs.GetComponentInChildren<Camera>();
            var flat = aim - cam.transform.position;
            float drop = -flat.y;
            flat.y = 0f;
            var pitch = typeof(FirstPersonMotor).GetField("_pitch", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            Assert.IsNotNull(pitch, "FirstPersonMotor._pitch was renamed: update this test");
            pitch.SetValue(player, Mathf.Atan2(drop, flat.magnitude) * Mathf.Rad2Deg);
            yield return null;
            yield return null;
            Assert.AreSame(st, verbs.Target as Station, $"the crosshair is on the {st.Def.id}");
        }

        /// <summary>Works the aimed station with the player's hands until a piece of <paramref name="output"/> lies loose (or 40 s of work are spent).</summary>
        static IEnumerator WorkUntilOutput(LootDef output)
        {
            var verbs = Object.FindFirstObjectByType<PlayerVerbs>();
            for (int i = 0; i < 40 && LooseOf(output) == 0; i++)
            {
                verbs.Work(1f);
                yield return null;
            }
            for (float t = 0f; t < 3f && LooseOf(output) == 0; t += Time.deltaTime) yield return null;
        }

        [UnityTest]
        public IEnumerator Sawmill_WorkedByHand_TurnsTwoWoodIntoAPlankBundle()
        {
            yield return WorkedNight(StatId.SawmillBuilt);
            var saw = Worked("sawmill");
            var bundle = Loot("Loot_PlankBundle");
            Assert.AreSame(bundle, saw.Def.outputItem, "the sawmill makes plank bundles");
            Assert.IsFalse(saw.IsWorkable, "no stock: not workable");
            StringAssert.StartsWith("Needs 2 Wood", saw.NeedsLine());
            yield return AimAt(saw); // an idle worked station under the crosshair: the HUD names what it needs
            var hud = Object.FindFirstObjectByType<GraveyardShift.UI.GreyboxHud>();
            Assert.AreEqual("Needs 2 Wood", hud.StationNeedsHint());

            SetOnIntake(saw, Loot("Loot_DeadBranch"), Vector3.zero); // a dead branch is 2 wood
            for (float t = 0f; t < 3f && saw.Core.Units(0) < 2; t += Time.deltaTime) yield return null;
            Assert.AreEqual(2, saw.Core.Units(0), "two wood went in");
            Assert.IsTrue(saw.IsWorkable);
            Assert.IsNull(saw.NeedsLine(), "nothing missing");

            yield return AimAt(saw);
            var verbs = Object.FindFirstObjectByType<PlayerVerbs>();
            Assert.AreEqual(Equip.Hands, verbs.Equipped, "bare hands");
            yield return WorkUntilOutput(bundle);
            Assert.AreEqual(1, LooseOf(bundle), "a plank bundle came off the saw");
            Assert.AreEqual(0, saw.Core.Units(0), "the wood was used up");
            foreach (var p in LootPickup.Loose)
            {
                if (p.Item.Def != bundle) continue;
                Assert.Less(Flat(p.transform.position, saw.OutputPoint), Station.MaxOutputSpread + 0.05f, "it landed at the output point");
                Assert.IsFalse(saw.OnIntake(p.transform.position), "off the intake");
            }
            Assert.IsFalse(saw.IsWorkable, "the stock is used up");
        }

        [UnityTest]
        public IEnumerator NailPress_WorkedByHand_TurnsAnIngotIntoANailBundle()
        {
            yield return WorkedNight(StatId.NailPressBuilt);
            var press = Worked("nailpress");
            var kegs = Loot("Loot_NailBundle");
            Assert.AreSame(kegs, press.Def.outputItem, "the press makes nail bundles");
            Assert.IsFalse(press.IsWorkable);
            StringAssert.StartsWith("Needs 1 Ingot", press.NeedsLine());

            SetOnIntake(press, Loot("Loot_IronIngot"), Vector3.zero);
            for (float t = 0f; t < 3f && press.Core.Units(0) < 1; t += Time.deltaTime) yield return null;
            Assert.AreEqual(1, press.Core.Units(0), "the ingot went in");
            Assert.IsTrue(press.IsWorkable);

            yield return AimAt(press);
            yield return WorkUntilOutput(kegs);
            Assert.AreEqual(1, LooseOf(kegs), "a nail bundle came off the press");
            Assert.AreEqual(0, press.Core.Units(0), "the ingot was used up");
        }

        /// <summary>The needs line counts in whole items and says "1 Plank" and "1 Nail", not "1 Planks" (Task 5's carry-forward).</summary>
        [UnityTest]
        public IEnumerator NeedsLine_UsesTheSingular_ForOnePlankAndOneNail()
        {
            yield return WorkedNight(StatId.CoffinBenchBuilt);
            var bench = Worked("bench");
            Assert.AreEqual("Needs 4 Planks, 4 Nails", bench.NeedsLine());
            Assert.IsTrue(bench.Core.TryAdd(GraveyardShift.Core.Orders.MaterialKind.Planks, 3));
            Assert.AreEqual("Needs 1 Plank, 4 Nails", bench.NeedsLine());
            Assert.IsTrue(bench.Core.TryAdd(GraveyardShift.Core.Orders.MaterialKind.Nails, 3));
            Assert.AreEqual("Needs 1 Plank, 1 Nail", bench.NeedsLine());
            Assert.IsTrue(bench.Core.TryAdd(GraveyardShift.Core.Orders.MaterialKind.Planks, 1));
            Assert.AreEqual("Needs 1 Nail", bench.NeedsLine());
        }

        static readonly StatId[] AllBuilt = { StatId.KilnBuilt, StatId.SmelterBuilt, StatId.SawmillBuilt, StatId.NailPressBuilt, StatId.CoffinBenchBuilt };
        static readonly string[] AllIds = { "kiln", "smelter", "sawmill", "nailpress", "bench" };

        /// <summary>Every station's intake and output point have NavMesh with a complete path from the portal, all five built.</summary>
        [UnityTest]
        public IEnumerator EveryStationPad_IsReachableFromThePortal()
        {
            yield return LoadScene();
            foreach (var b in AllBuilt) Add(b, 1);
            Add(StatId.NightLength, 1000);
            var nightfall = Object.FindFirstObjectByType<NightController>();
            nightfall.BeginNight();
            yield return nightfall.UntilNightReady();
            yield return null;
            Assert.IsTrue(UnityEngine.AI.NavMesh.SamplePosition(Portal.Active.BaseCentre, out var from, 3f, UnityEngine.AI.NavMesh.AllAreas), "NavMesh at the portal");
            var path = new UnityEngine.AI.NavMeshPath();
            foreach (var id in AllIds)
            {
                var st = Station.Find(id);
                Assert.IsNotNull(st, id);
                Assert.IsTrue(st.Built, $"{id} is built");
                foreach (var (at, what, reach) in new[] { (st.IntakeCentre, "intake", st.IntakeRadius), (st.OutputPoint, "output point", 0.6f) })
                {
                    Assert.IsTrue(UnityEngine.AI.NavMesh.SamplePosition(at, out var hit, reach + 0.5f, UnityEngine.AI.NavMesh.AllAreas), $"NavMesh near the {id}'s {what} {at}");
                    Assert.LessOrEqual(Flat(hit.position, at), reach, $"NavMesh within reach of the {id}'s {what} (nearest at {hit.position})");
                    UnityEngine.AI.NavMesh.CalculatePath(from.position, hit.position, UnityEngine.AI.NavMesh.AllAreas, path);
                    Assert.AreEqual(UnityEngine.AI.NavMeshPathStatus.PathComplete, path.status, $"a path from the portal to the {id}'s {what}");
                }
                if (st.IsWorked)
                    for (int i = 0; i < 2; i++)
                    {
                        var spot = st.WorkSpot(i).position;
                        Assert.IsTrue(UnityEngine.AI.NavMesh.SamplePosition(spot, out var hit, 0.7f, UnityEngine.AI.NavMesh.AllAreas), $"NavMesh by the {id}'s work spot {i} {spot}");
                    }
            }
        }

        /// <summary>
        /// Building every station moves no grave (the whole grid and the open plots are the same, element by element,
        /// before and after), every body's colliders lie inside its pad's box, no plot is within the 0.9 m decor clearance
        /// of any pad, and the sawmill's and press's pads keep clear of the rest of the yard's decor and the lantern avenue.
        /// </summary>
        [UnityTest]
        public IEnumerator PlotsIdenticalBeforeAndAfterBuildingEveryStation()
        {
            yield return LoadScene();
            var s = GameSession.Current;
            var generator = Object.FindFirstObjectByType<GraveyardGenerator>();
            var decor = generator.transform.Find("Decor");
            var lifted = Object.Instantiate(s.Config);
            lifted.startYardPlotCap = 1000;
            try
            {
                var before = generator.YardPlotPositions(lifted);
                var capped = generator.YardPlotPositions(s.Config);
                foreach (var id in AllIds) Assert.IsFalse(Station.Find(id).Built, $"{id} not built at the start of a run");
                foreach (var b in AllBuilt) Add(b, 1);
                yield return null;
                yield return null;

                var after = generator.YardPlotPositions(lifted);
                Assert.AreEqual(before.Count, after.Count, "same number of plots in the whole grid");
                for (int i = 0; i < before.Count; i++) Assert.AreEqual(before[i], after[i], $"plot {i} did not move");
                var cappedAfter = generator.YardPlotPositions(s.Config);
                Assert.AreEqual(capped.Count, cappedAfter.Count);
                for (int i = 0; i < capped.Count; i++) Assert.AreEqual(capped[i], cappedAfter[i], $"open plot {i} did not move");

                // The smelter and the bench have their own pad tests; here the three built by StationSetup (body named "Body").
                foreach (var id in new[] { "kiln", "sawmill", "nailpress" })
                {
                    var st = Station.Find(id);
                    Assert.IsTrue(st.Built, $"{id} is built");
                    var pad = st.GetComponent<Collider>();
                    Assert.IsNotNull(pad, $"the {id}'s pad has a collider");
                    Assert.IsTrue(pad.transform.IsChildOf(decor), $"the {id}'s pad is under the generator's decor root");
                    Assert.LessOrEqual(pad.bounds.max.y, 0.15f, $"the {id}'s pad is low");
                    var padBox = pad.bounds;
                    foreach (var c in st.transform.Find("Body").GetComponentsInChildren<Collider>(false))
                    {
                        var cb = c.bounds;
                        Assert.IsTrue(cb.min.x >= padBox.min.x - 0.001f && cb.max.x <= padBox.max.x + 0.001f && cb.min.z >= padBox.min.z - 0.001f && cb.max.z <= padBox.max.z + 0.001f,
                            $"the {id}'s collider {c.name} {cb} lies inside its pad {padBox}");
                    }
                    var grown = padBox;
                    grown.Expand(new Vector3(1.8f, 0f, 1.8f)); // the generator's decorClearance (0.9 m) each side
                    foreach (var p in after)
                    {
                        var grave = new Bounds(new Vector3(p.x, padBox.center.y, p.z),
                            new Vector3(GraveyardGenerator.GraveHalf.x * 2f, padBox.size.y, GraveyardGenerator.GraveHalf.y * 2f));
                        Assert.IsFalse(grown.Intersects(grave), $"plot at {p} is within 0.9 m of the {id}'s pad {padBox}");
                    }
                }

                // Clear of every other piece of decor (the crypt, the stairwell, the lantern posts, trees, the other pads).
                foreach (var id in new[] { "sawmill", "nailpress" })
                {
                    var st = Station.Find(id);
                    var pad = st.GetComponent<Collider>();
                    var padFlat = pad.bounds;
                    padFlat.Expand(new Vector3(0.2f, 10f, 0.2f));
                    foreach (var c in decor.GetComponentsInChildren<Collider>(false))
                    {
                        if (c.transform.IsChildOf(st.transform)) continue;
                        Assert.IsFalse(padFlat.Intersects(c.bounds), $"the {id}'s pad {pad.bounds} overlaps {c.name} {c.bounds}");
                    }
                    var yard = s.Config.yardSize * 0.5f;
                    Assert.Greater(pad.bounds.min.x, 2.8f, $"the {id} is east of the lantern avenue (posts at x = 2.6)");
                    Assert.Less(st.OutputPoint.x, 5.4f, $"the {id}'s output keeps off the plots at x 6.6");
                    Assert.Less(pad.bounds.max.x, yard.x - s.Config.yardMargin, "inside the yard margin");
                    Assert.Greater(pad.bounds.min.z, -yard.y + s.Config.yardMargin, "inside the yard margin");
                    Assert.Greater(Mathf.Abs(pad.bounds.center.z - (-10f)), 1.5f, "away from the passages' line at z = -10");
                }
            }
            finally { Object.Destroy(lifted); }
        }

        /// <summary>
        /// Ten outputs from each station: the drop's own spread stays off every grave's footprint and the station's intake, and the lumps that land (nudged apart by crowding) stay off the portal's base. Old text:
        /// off the portal's base at its widest reach.
        /// </summary>
        [UnityTest]
        public IEnumerator NoStationOutput_LandsOnAGraveOrTheBase()
        {
            yield return LoadScene();
            var s = GameSession.Current;
            var owner = new object();
            foreach (var def in s.Config.upgrades)
            {
                if (def == null || def.modifiersPerLevel == null) continue;
                foreach (var m in def.modifiersPerLevel)
                    if (m.stat == StatId.PortalRadius) s.Stats.AddModifier(m.ForLevel(Mathf.Max(1, def.maxLevel), owner));
            }
            var generator = Object.FindFirstObjectByType<GraveyardGenerator>();
            var lifted = Object.Instantiate(s.Config);
            lifted.startYardPlotCap = 1000;
            var plots = generator.YardPlotPositions(lifted);
            Object.Destroy(lifted);
            var pop = typeof(Station).GetMethod("PopOutput", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            Assert.IsNotNull(pop, "Station.PopOutput was renamed: update this test");
            var half = GraveyardGenerator.GraveHalf;
            const float Reach = 0.3f; // a bundle's, ingot's or lump's half-diagonal, generous (a crate is bigger: its own test)
            foreach (var id in AllIds)
            {
                var st = Station.Find(id);
                var item = st.Def.outputItem;
                int before = LooseOf(item);
                for (int i = 0; i < 10; i++) pop.Invoke(st, null);
                for (float t = 0f; t < 4f && LooseOf(item) - before < 10; t += Time.deltaTime) yield return null; // they join Loose as they land
                for (int n = 0; n < 10; n++) // the drop's own spread (crowding may nudge a lump further, to the landing spiral's reach)
                {
                    float a = n * 2.39996f, r = (0.07f + 0.075f * (n % 3)) * (st.OutputSpread / Station.MaxOutputSpread);
                    var spot = st.OutputPoint + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
                    Assert.IsFalse(st.OnIntake(spot), $"a {id} output {n} drops on its own intake at {spot}");
                    float reach = id == "bench" ? 0.5f : id == "smelter" ? 0.27f : Reach; // the smelter's ingot is 0.262 m
                    foreach (var pl in plots)
                    {
                        bool overlaps = Mathf.Abs(spot.x - pl.x) < half.x + reach && Mathf.Abs(spot.z - pl.z) < half.y + reach;
                        Assert.IsFalse(overlaps, $"a {id} output {n} drops at {spot} on the grave at {pl}");
                    }
                }
                int found = 0;
                foreach (var p in LootPickup.Loose)
                {
                    if (p.Item.Def != item) continue;
                    found++;
                    var at = p.LandingPoint;
                    Assert.IsFalse(Portal.Active.IsOnBase(at), $"a {id} output lands on the portal's base at {at}");
                }
                Assert.GreaterOrEqual(found - before, 10, $"ten {id} outputs lay on the lawn");
            }
            s.Stats.RemoveModifiersFromSource(owner);
        }

        // ───────────────────────────── haulers feed the chain (Task 7) ─────────────────────────────

        /// <summary>Several stations built, their feeder node owned, no order, a long night, one raised zombie hauler.</summary>
        static IEnumerator FedNight(StatId feeder, params StatId[] built)
        {
            yield return LoadScene();
            foreach (var b in built) Add(b, 1);
            Add(feeder, 1);
            Add(StatId.NightLength, 1000);
            var nightfall = Object.FindFirstObjectByType<NightController>();
            nightfall.BeginNight();
            yield return nightfall.UntilNightReady();
            GameSession.Current.Clock.EndOrientation();
            GameSession.Current.Order = null; // no order line pulls anything to the portal
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            player.Teleport(new Vector3(-1f, 0.1f, 4f), Quaternion.identity);
            yield return null;
            for (float t = 0f; t < 1.8f; t += Time.deltaTime) yield return null; // the stations' summons
            Assert.AreEqual(NightPhase.Running, GameSession.Current.Clock.Phase);
            Assert.AreEqual(1, RaisedCrew.Rise(MinionRole.Hauler, 1).Count, "one raised hauler");
        }

        /// <summary>Lays a piece on walkable ground near <paramref name="near"/>, off every intake.</summary>
        static LootPickup LayNear(LootDef def, Vector3 near)
        {
            Assert.IsTrue(UnityEngine.AI.NavMesh.SamplePosition(near, out var hit, 3f, UnityEngine.AI.NavMesh.AllAreas), $"walkable ground near {near}");
            Assert.IsFalse(Station.AnyIntakeAt(hit.position), "laid off every intake");
            return LootPickup.Spawn(new LootItem(def), hit.position + Vector3.up * 0.5f, hit.position);
        }

        /// <summary>
        /// Stoker: a hauler carries ore lying in the yard to the smelter; with that ore on the hearth and no fuel the
        /// smelter is short, so the wood it carries next goes to the kiln, and the charcoal the kiln makes is carried to
        /// the smelter, which smelts it with the ore. Nothing but the ore and one branch is laid down.
        /// </summary>
        [UnityTest]
        public IEnumerator StokerHaulerFeedsTheKilnAndTheSmelter()
        {
            yield return FedNight(StatId.SmelterStoker, StatId.KilnBuilt, StatId.SmelterBuilt);
            var kiln = Kiln;
            var smelter = Station.Find("smelter");
            Assert.IsNotNull(smelter);
            var sc = smelter.Core;
            int ore = sc.InputFor(GraveyardShift.Core.Orders.MaterialKind.Ore);
            int fuel = sc.InputFor(GraveyardShift.Core.Orders.MaterialKind.Charcoal);
            var ingot = Loot("Loot_IronIngot");
            var charcoal = Loot("Loot_Charcoal");
            var s = GameSession.Current;

            LayNear(Loot("Loot_IronOre"), smelter.IntakeCentre + new Vector3(0f, 0f, -5f));
            float t = 0f;
            while (sc.Units(ore) == 0 && t < 60f) { t += Time.deltaTime; yield return null; }
            Assert.AreEqual(1, sc.Units(ore), $"the hauler set the ore on the hearth (after {t:0.0} s)");
            Assert.AreEqual(0, sc.Busy, "no fuel yet: nothing smelts");

            // The smelter is short of fuel for its ore: a branch goes to the kiln (no sawmill is built, so else the portal).
            LayNear(Loot("Loot_DeadBranch"), smelter.IntakeCentre + new Vector3(0f, 0f, -5f));
            var kc = kiln.Core;
            for (t = 0f; kc.Units(0) + kc.Busy == 0 && LooseOf(charcoal) == 0 && t < 60f; t += Time.deltaTime) yield return null;
            Assert.IsTrue(kc.Units(0) + kc.Busy > 0 || LooseOf(charcoal) > 0, $"the hauler fed the branch to the kiln (after {t:0.0} s)");
            Assert.AreEqual(0, s.Wallet.LifetimeEarned(GraveyardShift.Core.Economy.Resource.Wood), "the branch did not go to the portal");

            // The kiln's charcoal is carried on to the smelter, which smelts the ore with it.
            for (t = 0f; sc.Units(fuel) == 0 && sc.Busy == 0 && LooseOf(ingot) == 0 && t < 90f; t += Time.deltaTime) yield return null;
            Assert.IsTrue(sc.Units(fuel) > 0 || sc.Busy > 0 || LooseOf(ingot) > 0,
                $"the hauler carried the kiln's charcoal to the smelter (after {t:0.0} s; charcoal loose {LooseOf(charcoal)}, kiln {kc.Units(0)} wood, {kc.Busy} busy)");
        }

        /// <summary>
        /// Workshop Supply (Bench Supply's node): a hauler takes a branch to the sawmill, an ingot to the nail press and a
        /// plank bundle and a nail bundle to the bench, all lying together on the lawn; nothing goes to the portal.
        /// </summary>
        [UnityTest]
        public IEnumerator WorkshopSupplyHaulerFeedsTheSawmillPressAndBench()
        {
            yield return FedNight(StatId.BenchSupply, StatId.SawmillBuilt, StatId.NailPressBuilt, StatId.CoffinBenchBuilt);
            var sawmill = Worked("sawmill");
            var press = Worked("nailpress");
            var bench = Worked("bench");
            var s = GameSession.Current;

            var lawn = (sawmill.IntakeCentre + bench.IntakeCentre) * 0.5f + new Vector3(0f, 0f, 3f);
            LayNear(Loot("Loot_DeadBranch"), lawn);
            LayNear(Loot("Loot_IronIngot"), lawn + new Vector3(0.9f, 0f, 0f));
            LayNear(Loot("Loot_PlankBundle"), lawn + new Vector3(-0.9f, 0f, 0f));
            LayNear(Loot("Loot_NailBundle"), lawn + new Vector3(0f, 0f, 0.9f));

            var bc = bench.Core;
            int planks = bc.InputFor(GraveyardShift.Core.Orders.MaterialKind.Planks);
            int nails = bc.InputFor(GraveyardShift.Core.Orders.MaterialKind.Nails);
            bool Done() => sawmill.Core.Units(0) >= 2 && press.Core.Units(0) >= 1 && bc.Units(planks) >= 3 && bc.Units(nails) >= 4;
            float t = 0f;
            while (!Done() && t < 150f) { t += Time.deltaTime; yield return null; }
            Assert.AreEqual(2, sawmill.Core.Units(0), $"the branch's 2 Wood went to the sawmill (after {t:0.0} s)");
            Assert.AreEqual(1, press.Core.Units(0), "the ingot went to the nail press");
            Assert.AreEqual(3, bc.Units(planks), "the plank bundle went to the bench");
            Assert.AreEqual(4, bc.Units(nails), "and the nail bundle");
            Assert.AreEqual(0, s.Wallet.LifetimeEarned(GraveyardShift.Core.Economy.Resource.Wood), "no wood through the portal");
            Assert.AreEqual(0, s.Wallet.LifetimeEarned(GraveyardShift.Core.Economy.Resource.Metal), "no metal through the portal");
        }
    }
}
