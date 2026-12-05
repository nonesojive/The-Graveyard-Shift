using System.Collections;
using System.IO;
using GraveyardShift.Core.Coffins;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Save;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Coffins;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Progression;
using GraveyardShift.Gameplay.Save;
using GraveyardShift.Gameplay.Smelting;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The Coffin Bench in the real scene (Coffin Contract, Task 3): its pad is fixed yard dressing from night 1, wood
    /// and iron ingots set on its table are taken in while the night runs, working it (by hand, any tool) finishes a
    /// craft that drops a coffin crate beside it, a full table and overtime leave loot lying, dawn clears the table
    /// unless Lumber Stockpile, and the save keeps what Lumber Stockpile keeps.
    /// </summary>
    public class CoffinBenchSceneTests
    {
        string _folder;

        [SetUp]
        public void SetUp()
        {
            ForgetLoot();
            _folder = Path.Combine(Path.GetTempPath(), "gs_bench_scene_" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_folder);
            SaveStore.PathOverride = _folder;
            RunRequest.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            ForgetLoot();
            RunRequest.Clear();
            SaveStore.PathOverride = null;
            try { if (Directory.Exists(_folder)) Directory.Delete(_folder, true); } catch (IOException) { }
        }

        /// <summary>Loot spawned here stays in LootPickup's statics; the next test's scene load destroys it (as in SmelterSceneTests).</summary>
        static void ForgetLoot()
        {
            var reset = typeof(LootPickup).GetMethod("ResetStatics", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Assert.IsNotNull(reset, "LootPickup.ResetStatics was renamed or removed: update this reset");
            reset.Invoke(null, null);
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

        static LootDef Crate => GameSession.Current.Config.coffinCrate;
        static LootDef Ingot => GameSession.Current.Config.smelterIngot;

        static void Add(StatId id, float v)
        {
            var s = GameSession.Current;
            s.Stats.AddModifier(new StatModifier(id, StatOp.Add, v, s));
        }

        /// <summary>The bench built and a long night running, the player out on the lawn away from the bench.</summary>
        static IEnumerator BuiltNight(int haulers = 0, bool smelter = false)
        {
            yield return ClockOffTests.LoadScene();
            Add(StatId.CoffinBenchBuilt, 1);
            Add(StatId.NightLength, 1000);
            if (smelter) Add(StatId.SmelterBuilt, 1);
            var night = Object.FindFirstObjectByType<NightController>();
            night.BeginNight();
            yield return night.UntilNightReady();
            if (haulers > 0) Assert.AreEqual(haulers, RaisedCrew.Rise(GraveyardShift.Gameplay.Minions.MinionRole.Hauler, haulers).Count, "the haulers rose"); // Raise Dead is the only spawn now
            var bench = CoffinBench.Active;
            Assert.IsNotNull(bench, "a coffin bench in the scene");
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var t = bench.TableCentre;
            player.Teleport(new Vector3(t.x + 6f, 0.1f, t.z + 6f), Quaternion.identity);
            yield return null;
            Assert.AreEqual(NightPhase.Running, GameSession.Current.Clock.Phase);
            Assert.IsTrue(bench.Built);
        }

        static LootPickup SetOnTable(LootDef def, Vector3 offset)
        {
            var at = CoffinBench.Active.TableCentre + offset;
            return LootPickup.Spawn(new LootItem(def), at + Vector3.up * 0.5f, at);
        }

        static IEnumerator Wait(float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.deltaTime) yield return null;
        }

        static IEnumerator UntilTable(int wood, int ingots, float giveUp = 3f)
        {
            var c = CoffinBench.Active.Core;
            for (float t = 0f; t < giveUp && !(c.Wood == wood && c.Ingots == ingots); t += Time.deltaTime) yield return null;
            Assert.AreEqual(wood, c.Wood, "wood on the table");
            Assert.AreEqual(ingots, c.Ingots, "ingots on the table");
        }

        static int LooseOf(LootDef def)
        {
            int n = 0;
            foreach (var p in LootPickup.Loose) if (p.Item.Def == def) n++;
            return n;
        }

        static LootPickup FirstLoose(LootDef def)
        {
            foreach (var p in LootPickup.Loose) if (p.Item.Def == def) return p;
            return null;
        }

        static bool IsLoose(LootPickup p)
        {
            foreach (var l in LootPickup.Loose) if (l == p) return true;
            return false;
        }

        /// <summary>
        /// Stands the player in front of the bench (beyond the table, so no loot is under the crosshair) and aims the
        /// camera at the middle of the bench's body. Returns the player's verbs.
        /// </summary>
        static IEnumerator AimAtBench()
        {
            var bench = CoffinBench.Active;
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var verbs = Object.FindFirstObjectByType<PlayerVerbs>();
            var aim = bench.WorkPoint;
            var away = bench.TableCentre - aim;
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
            Assert.AreSame(bench, verbs.Target as CoffinBench, "the crosshair is on the bench");
        }

        /// <summary>Work-seconds of the player's bare hands that make one whole craft (HandSpeed x CraftSpeed against CraftWork).</summary>
        static float SecondsForACraft()
        {
            var st = GameSession.Current.Stats;
            return CoffinCore.CraftWork / (st.Get(StatId.HandSpeed) * Mathf.Max(0.0001f, st.Get(StatId.CraftSpeed)));
        }

        static IEnumerator UntilCrate(float giveUp = 3f)
        {
            for (float t = 0f; t < giveUp && FirstLoose(Crate) == null; t += Time.deltaTime) yield return null;
        }

        // ───────────────────────────── placement ─────────────────────────────

        /// <summary>
        /// Buying the bench moves no grave (owner: grave spots fixed per unlock): the pad is under the yard's Decor from
        /// night 1; the yard's whole grid (cap lifted) is the same, element by element, before and after it is built;
        /// the bench's colliders lie inside the pad's; no plot's grave comes within the 0.9 m decor clearance of the pad;
        /// and the pad and the crate drop keep off the lantern avenue, the stairwell and the passages.
        /// </summary>
        [UnityTest]
        public IEnumerator PlotsIdenticalBeforeAndAfterBuilding()
        {
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            var bench = CoffinBench.Active;
            Assert.IsNotNull(bench, "a coffin bench in the scene");
            Assert.IsFalse(bench.Built, "not built at the start of a run");
            var generator = Object.FindFirstObjectByType<GraveyardGenerator>();
            var decor = generator.transform.Find("Decor");
            var pad = bench.GetComponent<Collider>();
            Assert.IsNotNull(pad, "the pad has a collider");
            Assert.IsTrue(pad.enabled && pad.gameObject.activeInHierarchy, "the pad is there from night 1");
            Assert.IsTrue(pad.transform.IsChildOf(decor), "the pad is under the generator's decor root");
            Assert.LessOrEqual(pad.bounds.max.y, 0.15f, "a low pad");

            var lifted = Object.Instantiate(s.Config);
            lifted.startYardPlotCap = 1000;
            try
            {
                var before = generator.YardPlotPositions(lifted);
                var capped = generator.YardPlotPositions(s.Config);
                Add(StatId.CoffinBenchBuilt, 1);
                yield return null;
                yield return null;
                Assert.IsTrue(bench.Built, "the bench is built");

                var body = bench.transform.Find("Bench").GetComponentsInChildren<Collider>(false);
                Assert.Greater(body.Length, 0, "the bench has colliders");
                var padBox = pad.bounds;
                const float Eps = 0.001f;
                foreach (var c in body)
                {
                    Assert.IsTrue(c.enabled && c.gameObject.activeInHierarchy, $"bench collider {c.name} is active when the plots are measured");
                    var cb = c.bounds;
                    Assert.IsTrue(cb.min.x >= padBox.min.x - Eps && cb.max.x <= padBox.max.x + Eps && cb.min.z >= padBox.min.z - Eps && cb.max.z <= padBox.max.z + Eps,
                        $"bench collider {c.name} {cb} lies inside the pad's box {padBox}");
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
                    Assert.IsFalse(grown.Intersects(grave), $"plot at {p} is within 0.9 m of the bench pad {padBox}");
                }
            }
            finally { Object.Destroy(lifted); }

            // Clear of every other Decor collider (the crypt, the stairwell, the lantern posts, the coffin, trees).
            var padFlat = pad.bounds;
            padFlat.Expand(new Vector3(0.2f, 10f, 0.2f));
            foreach (var c in decor.GetComponentsInChildren<Collider>(false))
            {
                if (c.transform.IsChildOf(bench.transform)) continue;
                Assert.IsFalse(padFlat.Intersects(c.bounds), $"the bench pad {pad.bounds} overlaps {c.name} {c.bounds}");
            }
            // West of the lantern avenue (posts at x = +-2.6) and away from the passages (x = +-15 at z = +-10, the
            // south side at x = 0) and the yard's edge.
            var yard = s.Config.yardSize * 0.5f;
            Assert.Less(pad.bounds.max.x, -3.2f, "west of the lantern avenue");
            Assert.Less(bench.OutputPoint.x, -3.0f, "crates drop west of the lantern avenue");
            Assert.Greater(pad.bounds.min.x, -yard.x + s.Config.yardMargin, "inside the yard margin");
            Assert.Greater(pad.bounds.min.z, -yard.y + s.Config.yardMargin, "inside the yard margin");
            Assert.Greater(Mathf.Abs(pad.bounds.center.z - (-10f)), 3f, "away from the west passage at z = -10");
        }

        // ───────────────────────────── crafting ─────────────────────────────

        [UnityTest]
        public IEnumerator WoodAndIngotOnTheTable_PlayerWorks_CrateDrops()
        {
            yield return BuiltNight();
            var bench = CoffinBench.Active;
            Assert.IsFalse(bench.OnTable(bench.OutputPoint), "crates land off the table");
            Assert.IsFalse(Portal.Active.IsOnBase(bench.OutputPoint), "crates land off the portal base");
            SetOnTable(Loot("Loot_DeadBranch"), new Vector3(-0.3f, 0f, 0f)); // a branch is two wood
            SetOnTable(Ingot, new Vector3(0.3f, 0f, 0f));
            yield return UntilTable(2, 1);
            Assert.AreEqual(WorkKind.Craft, bench.Kind);
            Assert.IsTrue(bench.IsWorkable, "inputs for a craft: workable");

            yield return AimAtBench();
            var verbs = Object.FindFirstObjectByType<PlayerVerbs>();
            Assert.IsTrue(verbs.Work(SecondsForACraft() * 0.5f), "the first half");
            Assert.AreEqual(0.5f, bench.Progress, 0.01f, "half a craft at HandSpeed x CraftSpeed");
            Assert.AreEqual(0, bench.Core.Wood, "the craft took its wood");
            Assert.AreEqual(0, bench.Core.Ingots, "and its ingot");
            Assert.IsNull(FirstLoose(Crate), "no crate yet");
            Assert.IsTrue(verbs.Work(SecondsForACraft() * 0.5f + 0.01f), "the second half");
            yield return UntilCrate();
            var crate = FirstLoose(Crate);
            Assert.IsNotNull(crate, "a crate came off the bench");
            Assert.AreEqual(1, LooseOf(Crate), "one crate");
            Assert.AreEqual(1, crate.Coffins, "one coffin a craft at the base CoffinsPerCraft");
            var d = crate.transform.position - bench.OutputPoint;
            d.y = 0f;
            Assert.LessOrEqual(d.magnitude, CoffinBench.MaxCrateSpread + 0.05f, $"it landed at the output ({crate.transform.position} vs {bench.OutputPoint})");
            Assert.IsFalse(Portal.Active.IsOnBase(crate.transform.position), "off the portal's base");
            Assert.IsFalse(bench.OnTable(crate.transform.position), "off the table");
            Assert.IsFalse(bench.IsWorkable, "nothing left to work");
            Assert.AreEqual(0f, bench.Progress);
        }

        [UnityTest]
        public IEnumerator MassProduction_CrateHoldsN()
        {
            yield return BuiltNight();
            Add(StatId.CoffinsPerCraft, 7); // base 1 -> 8
            var bench = CoffinBench.Active;
            SetOnTable(Loot("Loot_DeadBranch"), new Vector3(-0.3f, 0f, 0f));
            SetOnTable(Ingot, new Vector3(0.3f, 0f, 0f));
            yield return UntilTable(2, 1);
            yield return AimAtBench();
            var verbs = Object.FindFirstObjectByType<PlayerVerbs>();
            Assert.IsTrue(verbs.Work(SecondsForACraft() + 0.01f));
            yield return UntilCrate();
            var crate = FirstLoose(Crate);
            Assert.IsNotNull(crate, "a crate came off the bench");
            Assert.AreEqual(8, crate.Coffins, "Mass Production: the crate holds CoffinsPerCraft");
        }

        [UnityTest]
        public IEnumerator FullTable_RefusesAndLeavesItLying()
        {
            yield return BuiltNight(haulers: 1);
            var bench = CoffinBench.Active;
            Assert.IsTrue(bench.WantsIngot);
            Assert.AreEqual(CoffinCore.MaxIngots, bench.IngotRoom);
            for (int i = 0; i < CoffinCore.MaxIngots; i++) SetOnTable(Ingot, new Vector3((i - 1.5f) * 0.3f, 0f, 0f));
            yield return UntilTable(0, CoffinCore.MaxIngots);
            Assert.IsFalse(bench.WantsIngot, "a full table wants no more ingots");
            Assert.AreEqual(0, bench.IngotRoom);
            Assert.IsTrue(bench.WantsWood);
            Assert.AreEqual(CoffinCore.MaxWood, bench.WoodRoom);

            var fifth = SetOnTable(Ingot, new Vector3(0f, 0f, 0.25f));
            yield return Wait(0.6f);
            Assert.IsTrue(IsLoose(fifth), "the fifth ingot is refused and lies where it was set");
            Assert.IsTrue(bench.OnTable(fifth.transform.position), "on the table");
            Assert.IsTrue(bench.Holds(fifth), "the table holds it (nobody carries it off)");
            Assert.AreEqual(CoffinCore.MaxIngots, bench.Core.Ingots);

            // A zombie hauler with free slots held on the table leaves it alone (search and walk-past auto-collect).
            CarryStack carrier = null;
            foreach (var b in Object.FindObjectsByType<GraveyardShift.Gameplay.Minions.MinionBrain>(FindObjectsSortMode.None))
            {
                var c = b.GetComponent<CarryStack>();
                if (c != null && c.AutoCollect) { carrier = c; break; }
            }
            Assert.IsNotNull(carrier, "a zombie hauler rose");
            var agent = carrier.GetComponent<UnityEngine.AI.NavMeshAgent>();
            var at = fifth.transform.position;
            for (float t = 0f; t < 2f; t += Time.deltaTime)
            {
                if (agent != null && agent.isOnNavMesh) agent.Warp(at);
                else carrier.transform.position = at;
                yield return null;
                Assert.IsFalse(carrier.IsFull, "the carrier has free slots");
                foreach (var p in carrier.Carried) Assert.AreNotEqual(fifth, p, $"the carrier took the refused ingot after {t:0.00} s");
            }
            var flat = carrier.transform.position - at;
            flat.y = 0f;
            Assert.Less(flat.magnitude, 1.4f, "the carrier stood within its collect radius of the ingot");
            Assert.IsTrue(IsLoose(fifth), "the fifth ingot still lies on the table");
        }

        /// <summary>Review Focus 2: a crate yields nothing, so neither the table nor the hearth may take it as wood.</summary>
        [UnityTest]
        public IEnumerator CrateIsNotTakenByTheTableOrTheHearth()
        {
            yield return BuiltNight(smelter: true);
            var bench = CoffinBench.Active;
            var smelter = Smelter.Active;
            Assert.IsTrue(smelter.Built);
            var onTable = SetOnTable(Crate, Vector3.zero);
            var hearthAt = smelter.HearthCentre;
            var onHearth = LootPickup.Spawn(new LootItem(Crate), hearthAt + Vector3.up * 0.5f, hearthAt);
            yield return Wait(1.2f);
            Assert.IsTrue(IsLoose(onTable), "the crate lies on the table, not taken");
            Assert.IsTrue(IsLoose(onHearth), "the crate lies on the hearth, not taken");
            Assert.AreEqual(0, bench.Core.Wood);
            Assert.AreEqual(0, bench.Core.Ingots);
            Assert.AreEqual(0, smelter.Core.Fuel, "not fuel");
            Assert.AreEqual(0, smelter.Core.Ore);
            Assert.IsFalse(bench.Holds(onTable), "the table does not hold a crate (carriers take it to the portal)");
            Assert.IsFalse(smelter.Holds(onHearth), "nor does the hearth");
        }

        /// <summary>Review Focus 4: half a craft survives into overtime and can be finished; the table takes nothing new.</summary>
        [UnityTest]
        public IEnumerator Overtime_AcceptsNothing_ButFinishesTheCraft()
        {
            yield return BuiltNight();
            var s = GameSession.Current;
            var bench = CoffinBench.Active;
            SetOnTable(Loot("Loot_DeadBranch"), new Vector3(-0.3f, 0f, 0f));
            SetOnTable(Ingot, new Vector3(0.3f, 0f, 0f));
            yield return UntilTable(2, 1);
            yield return AimAtBench();
            var verbs = Object.FindFirstObjectByType<PlayerVerbs>();
            Assert.IsTrue(verbs.Work(SecondsForACraft() * 0.5f));
            Assert.AreEqual(0.5f, bench.Progress, 0.01f);

            s.Clock.Tick(s.Clock.Remaining + 1f);
            Assert.AreEqual(NightPhase.Overtime, s.Clock.Phase);
            yield return null;
            Assert.IsFalse(bench.Core.Accepting, "overtime: the table accepts nothing");
            Assert.IsFalse(bench.WantsWood);
            Assert.IsFalse(bench.WantsIngot);
            Assert.AreEqual(0, bench.WoodRoom);
            Assert.AreEqual(0, bench.IngotRoom);
            var late = SetOnTable(Ingot, new Vector3(0f, 0f, 0.3f));
            yield return Wait(0.8f);
            Assert.IsTrue(IsLoose(late), "an ingot set down in overtime stays on the ground");
            Assert.IsFalse(bench.Holds(late), "and is ordinary loot again");
            Assert.AreEqual(0, bench.Core.Ingots);

            Assert.AreEqual(0.5f, bench.Progress, 0.01f, "the half-made craft is still there");
            Assert.IsTrue(bench.IsWorkable, "and can be worked in overtime");
            yield return AimAtBench();
            Assert.IsTrue(verbs.Work(SecondsForACraft() * 0.5f + 0.01f));
            yield return UntilCrate();
            Assert.IsNotNull(FirstLoose(Crate), "the craft finished in overtime and its crate came out");
        }

        /// <summary>
        /// Final fix wave: in overtime a loaded bench is work still to come, so the HUD line must not say nothing is left
        /// (walking down would lose it at dawn); once the craft is done and its crate shipped, it does.
        /// </summary>
        [UnityTest]
        public IEnumerator Overtime_LoadedBench_KeepsTheHaulLineFromSayingNothingIsLeft()
        {
            yield return BuiltNight();
            var s = GameSession.Current;
            var bench = CoffinBench.Active;
            LootPickup.ReleaseAllLoose();
            SetOnTable(Loot("Loot_DeadBranch"), new Vector3(-0.3f, 0f, 0f));
            SetOnTable(Ingot, new Vector3(0.3f, 0f, 0f));
            yield return UntilTable(2, 1);
            s.Clock.Tick(s.Clock.Remaining + 1f);
            Assert.AreEqual(NightPhase.Overtime, s.Clock.Phase);
            yield return null;
            Assert.IsTrue(bench.IsWorkable);
            var left = HaulLeft.Count();
            Assert.IsFalse(left.Nothing, "inputs for a craft on the table are still to come");
            Assert.AreEqual(1, left.OnTheWay, "one craft to come");
            StringAssert.DoesNotContain("Nothing left", left.Line());

            // Half made: the craft under way counts too.
            yield return AimAtBench();
            var verbs = Object.FindFirstObjectByType<PlayerVerbs>();
            Assert.IsTrue(verbs.Work(SecondsForACraft() * 0.5f));
            Assert.AreEqual(1, HaulLeft.Count().OnTheWay, "the half-made craft is on the way");

            // Finished: the crate lies in the yard until it is shipped.
            Assert.IsTrue(verbs.Work(SecondsForACraft() * 0.5f + 0.01f));
            yield return UntilCrate();
            var crate = FirstLoose(Crate);
            Assert.IsNotNull(crate);
            Assert.IsFalse(bench.IsWorkable);
            Assert.AreEqual(1, HaulLeft.Count().Lying, "the crate is still to haul");
            LootPickup.Release(crate); // shipped
            var done = HaulLeft.Count();
            Assert.IsTrue(done.Nothing, "nothing left to haul once it is done and shipped");
            StringAssert.Contains("Nothing left", done.Line());
        }

        /// <summary>Final fix wave: a carpenter holds the only workable spot, and the player's blows still count (helping).</summary>
        [UnityTest]
        public IEnumerator Player_HelpsAtTheOnlySpot_WhenACarpenterHoldsIt()
        {
            yield return BuiltNight();
            var bench = CoffinBench.Active;
            SetOnTable(Loot("Loot_DeadBranch"), new Vector3(-0.3f, 0f, 0f));
            SetOnTable(Ingot, new Vector3(0.3f, 0f, 0f));
            yield return UntilTable(2, 1);
            Assert.AreEqual(1, bench.Core.Spots, "one work spot");
            var carpenter = new object();
            Assert.AreEqual(0, bench.ClaimSpot(carpenter), "the carpenter holds the only spot");
            Assert.IsFalse(bench.ApplyWork(carpenter, 2f, 1f));
            float alone = bench.Core.SpotProgress(0);
            Assert.Greater(alone, 0f, "the carpenter's work counts");
            Assert.IsFalse(bench.ApplyWork(2f, 1f), "the player's blows");
            Assert.AreEqual(alone * 2f, bench.Core.SpotProgress(0), 0.001f, "the player helps at the same spot: twice the progress");
        }

        /// <summary>Review Focus 4: dawn loses the table and the half-made craft, unless Lumber Stockpile (CoffinKeep).</summary>
        [UnityTest]
        public IEnumerator Dawn_LosesTheTable_UnlessLumberStockpile()
        {
            yield return BuiltNight();
            var s = GameSession.Current;
            var bench = CoffinBench.Active;
            var night = Object.FindFirstObjectByType<NightController>();
            var verbs = Object.FindFirstObjectByType<PlayerVerbs>();

            // Without it: everything goes.
            SetOnTable(Loot("Loot_DeadBranch"), new Vector3(-0.3f, 0f, 0f));
            SetOnTable(Loot("Loot_DeadBranch"), new Vector3(-0.3f, 0f, 0.3f));
            SetOnTable(Ingot, new Vector3(0.3f, 0f, 0f));
            SetOnTable(Ingot, new Vector3(0.3f, 0f, 0.3f));
            yield return UntilTable(4, 2);
            yield return AimAtBench();
            Assert.IsTrue(verbs.Work(SecondsForACraft() * 0.4f));
            Assert.AreEqual(0.4f, bench.Core.SpotProgress(0), 0.01f);
            night.EndNight();
            Assert.AreEqual(NightPhase.Report, s.Clock.Phase);
            Assert.AreEqual(0, bench.Core.Wood, "dawn: the wood is lost");
            Assert.AreEqual(0, bench.Core.Ingots, "and the ingots");
            Assert.AreEqual(0f, bench.Core.SpotProgress(0), "and the half-made craft");

            // With Lumber Stockpile: all of it stays.
            night.ContinueToDay();
            Add(StatId.CoffinKeep, 1);
            night.BeginNight();
            yield return night.UntilNightReady();
            yield return null;
            SetOnTable(Loot("Loot_DeadBranch"), new Vector3(-0.3f, 0f, 0f));
            SetOnTable(Loot("Loot_DeadBranch"), new Vector3(-0.3f, 0f, 0.3f));
            SetOnTable(Ingot, new Vector3(0.3f, 0f, 0f));
            SetOnTable(Ingot, new Vector3(0.3f, 0f, 0.3f));
            yield return UntilTable(4, 2);
            yield return AimAtBench();
            Assert.IsTrue(verbs.Work(SecondsForACraft() * 0.4f));
            night.EndNight();
            Assert.AreEqual(2, bench.Core.Wood, "Lumber Stockpile keeps the wood");
            Assert.AreEqual(1, bench.Core.Ingots, "and the ingots");
            Assert.AreEqual(0.4f, bench.Core.SpotProgress(0), 0.01f, "and the half-made craft");
            Assert.IsFalse(bench.IsWorkable, "nobody crafts by day");
        }

        /// <summary>Review Focus 4: an empty (or short) bench does nothing when worked and says what is missing.</summary>
        [UnityTest]
        public IEnumerator EmptyBench_SaysWhatItNeeds()
        {
            yield return BuiltNight();
            var bench = CoffinBench.Active;
            Assert.IsFalse(bench.IsWorkable, "an empty bench is not workable");
            Assert.AreEqual("Needs 2 wood and an iron ingot", bench.NeedsLine());
            Assert.AreSame(bench.NeedsLine(), bench.NeedsLine(), "cached: the same string each call");

            yield return AimAtBench();
            var verbs = Object.FindFirstObjectByType<PlayerVerbs>();
            Assert.IsFalse(verbs.Work(30f), "working an empty bench does nothing");
            Assert.AreEqual(0f, bench.Progress);
            Assert.IsNull(FirstLoose(Crate));
            var hud = Object.FindFirstObjectByType<GraveyardShift.UI.GreyboxHud>();
            Assert.AreEqual("Needs 2 wood and an iron ingot", hud.BenchNeedsHint(), "the HUD says what the aimed bench needs");

            SetOnTable(Loot("Loot_SplinteredCross"), Vector3.zero); // one wood
            yield return UntilTable(1, 0);
            Assert.AreEqual("Needs 1 more wood and an iron ingot", bench.NeedsLine());
            SetOnTable(Ingot, new Vector3(0.3f, 0f, 0f));
            yield return UntilTable(1, 1);
            Assert.AreEqual("Needs 1 more wood", bench.NeedsLine());
            Assert.IsFalse(verbs.Work(30f), "one wood short: still nothing");
            Assert.AreEqual(1, bench.Core.Wood, "nothing was used up");
            Assert.AreEqual(1, bench.Core.Ingots);
            SetOnTable(Loot("Loot_SplinteredCross"), new Vector3(-0.3f, 0f, 0f));
            yield return UntilTable(2, 1);
            Assert.IsNull(bench.NeedsLine(), "nothing missing");
            Assert.IsTrue(bench.IsWorkable);

            // The other wordings (wood held, ingots held).
            Assert.AreEqual("Needs an iron ingot", CoffinBench.NeedsFor(2, 0));
            Assert.AreEqual("Needs 2 wood", CoffinBench.NeedsFor(0, 1));
            Assert.AreEqual("Bench: 2/8 wood · 1/4 ingots · 0%", bench.Status());
        }

        /// <summary>
        /// Task 3 review: after the timer the table accepts nothing, so the aimed bench must not say what it needs. Overtime
        /// shows a cached "Takes nothing after dark"; the running night still names what is missing.
        /// </summary>
        [UnityTest]
        public IEnumerator AimedBench_InOvertime_SaysItTakesNothing_NotWhatItNeeds()
        {
            yield return BuiltNight();
            var s = GameSession.Current;
            var hud = Object.FindFirstObjectByType<GraveyardShift.UI.GreyboxHud>();
            yield return AimAtBench();
            Assert.AreEqual("Needs 2 wood and an iron ingot", hud.BenchNeedsHint(), "the running night names what is missing");
            s.Clock.Tick(s.Clock.Remaining + 1f);
            Assert.AreEqual(NightPhase.Overtime, s.Clock.Phase);
            yield return null;
            Assert.AreEqual("Takes nothing after dark", hud.BenchNeedsHint());
            Assert.AreSame(hud.BenchNeedsHint(), hud.BenchNeedsHint(), "cached: the same string each call");
        }

        /// <summary>
        /// A loaded bench in overtime is still workable (a craft can be finished): the aimed bench stays the work target, so the
        /// HUD shows its work bar and no needs line, closed or otherwise.
        /// </summary>
        [UnityTest]
        public IEnumerator AimedLoadedBench_InOvertime_IsAWorkTarget_WithNoNeedsLine()
        {
            yield return BuiltNight();
            var s = GameSession.Current;
            var bench = CoffinBench.Active;
            var hud = Object.FindFirstObjectByType<GraveyardShift.UI.GreyboxHud>();
            SetOnTable(Loot("Loot_SplinteredCross"), new Vector3(-0.3f, 0f, 0f));
            SetOnTable(Loot("Loot_SplinteredCross"), new Vector3(-0.3f, 0f, 0.3f));
            SetOnTable(Ingot, new Vector3(0.3f, 0f, 0f));
            yield return UntilTable(2, 1);
            yield return AimAtBench();
            var verbs = Object.FindFirstObjectByType<PlayerVerbs>();
            Assert.IsTrue(verbs.Work(SecondsForACraft() * 0.4f), "a craft is under way");
            s.Clock.Tick(s.Clock.Remaining + 1f);
            Assert.AreEqual(NightPhase.Overtime, s.Clock.Phase);
            yield return null;
            Assert.IsTrue(bench.IsWorkable, "a loaded bench can still be worked in overtime");
            Assert.AreSame(bench, verbs.Target, "it is still the aimed work target (the work bar shows)");
            Assert.Greater(bench.Progress, 0f, "with a half-made craft");
            Assert.IsNull(hud.BenchNeedsHint(), "no needs line, and no misleading closed line either");
        }

        /// <summary>Task 3 review: the status cache key must hold the core's largest wood and ingot counts without aliasing.</summary>
        [Test]
        public void StatusKey_HoldsTheCoresMaximums()
        {
            Assert.Less(CoffinCore.MaxWood + 1, 1 << GraveyardShift.UI.GreyboxHud.BenchWoodBits, "wood (plus the key's 1) fits its bits");
            Assert.Less(CoffinCore.MaxIngots, 1 << GraveyardShift.UI.GreyboxHud.BenchIngotBits, "ingots fit theirs");
        }

        /// <summary>Review Focus 1: a crate of eight carried and tossed onto the portal's base ships eight.</summary>
        [UnityTest]
        public IEnumerator PlayerCarriesAndTossesACrateOfEight_ShipsEight()
        {
            yield return BuiltNight();
            var s = GameSession.Current;
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var verbs = Object.FindFirstObjectByType<PlayerVerbs>();
            var carry = player.GetComponentInChildren<CarryStack>();
            var baseAt = Portal.Active.BaseCentre;
            // Stand south of the base, facing it, the toss distance away.
            var stand = baseAt + new Vector3(0f, 0f, -3.2f);
            player.Teleport(new Vector3(stand.x, 0.1f, stand.z), Quaternion.LookRotation(Vector3.forward));
            yield return null;
            // The player's real E: face away from the base (the crate must lie well off it), crate under the crosshair.
            player.Teleport(new Vector3(stand.x, 0.1f, stand.z), Quaternion.LookRotation(Vector3.back));
            yield return null;
            var cam = verbs.GetComponentInChildren<Camera>();
            var at = cam.transform.position + cam.transform.forward * 2f - Vector3.up * 0.15f;
            Assert.IsFalse(Portal.Active.IsOnBase(at));
            var crate = LootPickup.Spawn(new LootItem(Crate), at + Vector3.up * 0.4f, at);
            crate.Coffins = 8;
            for (float t = 0f; t < 15f && !(crate.IsCollectable && ReferenceEquals(verbs.LookedAtLoot, crate)); t += Time.deltaTime) yield return null;
            Assert.AreSame(crate, verbs.LookedAtLoot, "the crosshair is on the crate");
            Assert.IsTrue(verbs.Interact(), "E picks the crate up (PlayerVerbs.Interact, not TryAdd)");
            Assert.AreEqual(1, carry.Count, "the crate goes in your arms");
            Assert.AreEqual(8, crate.Coffins, "still eight in your arms");
            // Turn to the base for the toss.
            player.Teleport(new Vector3(stand.x, 0.1f, stand.z), Quaternion.LookRotation(Vector3.forward));
            yield return Wait(0.3f);
            long before = s.Contract;
            Assert.IsTrue(verbs.Toss(), "tossed toward the base");
            for (float t = 0f; t < 12f && s.Contract == before; t += Time.deltaTime) yield return null;
            Assert.AreEqual(before + 8, s.Contract, "the crate shipped its eight");
        }

        // ───────────────────────────── arrival, NavMesh, save ─────────────────────────────

        /// <summary>
        /// Bought at the counter by day: the bench (and its collider) is there at once for the night's NavMesh bake, its
        /// summon waits for the first Running frame; the bake leaves no walkable NavMesh inside its body, and the spots
        /// where carpenters will stand are on the NavMesh with a path from the portal.
        /// </summary>
        [UnityTest]
        public IEnumerator BuiltByDay_SummonsAtNightfall_AndBakesIntoTheNavMesh()
        {
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            Assert.AreEqual(NightPhase.Day, s.Clock.Phase);
            var bench = CoffinBench.Active;
            var body = bench.transform.Find("Bench");
            Assert.IsNotNull(body);
            Assert.IsFalse(body.gameObject.activeSelf, "hidden until built");
            Add(StatId.CoffinBenchBuilt, 1);
            Add(StatId.NightLength, 1000);
            yield return null;
            yield return null;
            Assert.IsTrue(bench.Built);
            var scale = body.localScale;
            Assert.IsTrue(body.gameObject.activeInHierarchy, "the bench is there by day");
            Assert.IsNull(body.GetComponent<GraveSummon>(), "no summon by day: the player is underground");
            var col = body.GetComponent<Collider>();
            Assert.IsNotNull(col);
            Assert.IsTrue(col.enabled, "the bench collider is active before Running begins");

            var night = Object.FindFirstObjectByType<NightController>();
            night.BeginNight();
            yield return night.UntilNightReady();
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var t = bench.TableCentre;
            player.Teleport(new Vector3(t.x + 6f, 0.1f, t.z + 6f), Quaternion.identity);
            yield return null;
            Assert.AreEqual(NightPhase.Running, s.Clock.Phase);
            Assert.IsNotNull(body.GetComponent<GraveSummon>(), "the summon starts on the first Running frame");
            yield return Wait(1.5f);
            Assert.AreEqual(scale.x, body.localScale.x, 0.001f, "the summon played and left it at full size");

            var centre = col.bounds.center;
            Assert.IsFalse(UnityEngine.AI.NavMesh.SamplePosition(new Vector3(centre.x, 0.1f, centre.z), out var inside, 0.25f, UnityEngine.AI.NavMesh.AllAreas),
                $"the bench's body is off the NavMesh (hit {inside.position})");
            Assert.IsTrue(UnityEngine.AI.NavMesh.SamplePosition(Portal.Active.BaseCentre, out var from, 3f, UnityEngine.AI.NavMesh.AllAreas), "NavMesh at the portal");
            var path = new UnityEngine.AI.NavMeshPath();
            for (int i = 0; i < 2; i++)
            {
                var spot = bench.WorkSpot(i).position;
                Assert.IsTrue(UnityEngine.AI.NavMesh.SamplePosition(spot, out var hit, 0.6f, UnityEngine.AI.NavMesh.AllAreas), $"work spot {i} {spot} is on the NavMesh");
                UnityEngine.AI.NavMesh.CalculatePath(from.position, hit.position, UnityEngine.AI.NavMesh.AllAreas, path);
                Assert.AreEqual(UnityEngine.AI.NavMeshPathStatus.PathComplete, path.status, $"work spot {i} is reachable from the portal");
            }
            Assert.IsTrue(UnityEngine.AI.NavMesh.SamplePosition(bench.OutputPoint, out var outHit, 0.6f, UnityEngine.AI.NavMesh.AllAreas), "the crate drop is on the NavMesh");
            UnityEngine.AI.NavMesh.CalculatePath(from.position, outHit.position, UnityEngine.AI.NavMesh.AllAreas, path);
            Assert.AreEqual(UnityEngine.AI.NavMeshPathStatus.PathComplete, path.status, "haulers can reach the crates");
        }

        /// <summary>
        /// The save keeps exactly what Lumber Stockpile keeps (the table and each half-made craft); without it the bench
        /// is saved empty (dawn emptied it anyway); a save with no bench at all loads an empty bench.
        /// </summary>
        [UnityTest]
        public IEnumerator Continue_KeepsTheStockpiledBench_AndAnOldSaveLoadsItEmpty()
        {
            RunRequest.StartNew();
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            Add(StatId.CoffinBenchBuilt, 1);
            Add(StatId.CoffinKeep, 1);
            yield return null;
            var bench = CoffinBench.Active;
            bench.RestoreCore(3, 2, new[] { 0.4f, -1f, -1f, -1f });
            RunSaver.Save();
            Assert.AreEqual(LoadResult.Ok, SaveStore.TryRead(out var d));
            Assert.IsNotNull(d.bench);
            Assert.AreEqual(3, d.bench.wood);
            Assert.AreEqual(2, d.bench.ingots);
            Assert.AreEqual(0.4f, d.bench.progress[0], 1e-4f);

            // Continue: the bench's table and craft come back as they were. (Its nodes are not content yet, so this run
            // owns neither Build the Coffin Bench nor Lumber Stockpile after the load: the next save is the "without".)
            RunRequest.Continue(d);
            yield return ClockOffTests.LoadScene();
            Assert.AreEqual(3, CoffinBench.Active.Core.Wood, "the stockpiled wood is back");
            Assert.AreEqual(2, CoffinBench.Active.Core.Ingots);
            Assert.AreEqual(0.4f, CoffinBench.Active.Core.SpotProgress(0), 1e-4f, "the half-made craft is back");

            // Without Lumber Stockpile nothing of the bench is saved.
            var s2 = GameSession.Current;
            CoffinBench.Active.RestoreCore(3, 2, new[] { 0.4f });
            RunSaver.Save();
            Assert.AreEqual(LoadResult.Ok, SaveStore.TryRead(out var d2));
            Assert.AreEqual(0, d2.bench.wood, "no Lumber Stockpile: no wood saved");
            Assert.AreEqual(0, d2.bench.ingots);
            foreach (var p in d2.bench.progress) Assert.Less(p, 0.0001f, "and no craft");

            // An old save without the field.
            d2.bench = null;
            RunRequest.Continue(d2);
            yield return ClockOffTests.LoadScene();
            Assert.AreEqual(0, CoffinBench.Active.Core.Wood, "an old save loads an empty bench");
            Assert.AreEqual(0, CoffinBench.Active.Core.Ingots);
            Assert.AreEqual(0f, CoffinBench.Active.Core.SpotProgress(0));
            Assert.IsNotNull(s2);
        }
    }
}
