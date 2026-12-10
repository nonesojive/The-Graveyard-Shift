using System.Collections;
using System.Collections.Generic;
using GraveyardShift.Core.Stations;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Coffins;
using GraveyardShift.Gameplay.Minions;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Progression;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// Skeleton Carpenters in the real scene (Coffin Contract, Task 4): they only work the Coffin Bench, standing at a
    /// work spot they claim; a crate they finish is hauled to the portal by a zombie and ships its coffins; they keep
    /// crafting through overtime (past the grace) while the bench is workable and go off duty once it isn't; a second
    /// carpenter waits for a spot, and with a second spot both work.
    /// </summary>
    public class CarpenterSceneTests
    {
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

        /// <summary>Sets a stat to <paramref name="value"/> (whatever its base) with one Add modifier.</summary>
        static void SetTo(StatId id, float value) => Add(id, value - GameSession.Current.Stats.Get(id));

        /// <summary>
        /// The bench built and a long night running with <paramref name="carpenters"/> carpenters, each craft taking
        /// <paramref name="craftSeconds"/> of a carpenter's work; the player out on the lawn away from the bench.
        /// </summary>
        static IEnumerator BuiltNight(int carpenters, float craftSeconds, int haulers = 0, int spots = 1, float grace = -1f)
        {
            yield return StationDistricts.LoadScene();
            Add(StatId.CoffinBenchBuilt, 1);
            Add(StatId.NightLength, 1000);
            if (spots > 1) SetTo(StatId.CoffinSpots, spots);
            var st = GameSession.Current.Stats;
            float craft = Mathf.Max(0.0001f, st.Get(StatId.CraftSpeed));
            SetTo(StatId.CarpenterWorkSpeed, StationRecipes.Bench.jobSeconds / (craftSeconds * craft));
            if (grace >= 0f) SetTo(StatId.MinionOvertime, grace);
            var night = Object.FindFirstObjectByType<NightController>();
            night.BeginNight();
            yield return night.UntilNightReady();
            // Raise Dead is the only spawn now. The bench stands in the Workshop Row, ~100 m east of the yard's graves
            // (piece 4): the crew rises on the road side of it, 6 m off its table.
            var nearBench = CoffinBench.Active.TableCentre + new Vector3(0f, 0f, 6f);
            RaisedCrew.RiseNear(MinionRole.Carpenter, carpenters, nearBench);
            if (haulers > 0) RaisedCrew.RiseNear(MinionRole.Hauler, haulers, nearBench + new Vector3(3f, 0f, 0f));
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var top = GameObject.Find("StairTop").transform.position;
            player.Teleport(top + new Vector3(4f, 0.1f, 4f), Quaternion.identity);
            yield return null;
            Assert.AreEqual(NightPhase.Running, GameSession.Current.Clock.Phase);
            Assert.IsTrue(CoffinBench.Active != null && CoffinBench.Active.Built, "the bench is built");
            Assert.AreEqual(carpenters, Carpenters().Count, "the carpenters rose");
        }

        static List<MinionBrain> Carpenters()
        {
            var list = new List<MinionBrain>();
            foreach (var b in Object.FindObjectsByType<MinionBrain>(FindObjectsSortMode.InstanceID))
                if (b.Role == MinionRole.Carpenter) list.Add(b);
            return list;
        }

        static LootPickup SetOnTable(LootDef def, Vector3 offset)
        {
            var at = CoffinBench.Active.TableCentre + offset;
            return LootPickup.Spawn(new LootItem(def), at + Vector3.up * 0.5f, at);
        }

        /// <summary>Two plank bundles (6 planks) and a nail bundle (4 nails) per craft, and waits until the table has taken them.</summary>
        static IEnumerator InputsFor(int crafts)
        {
            for (int i = 0; i < crafts; i++)
            {
                SetOnTable(Loot("Loot_PlankBundle"), new Vector3(-0.35f, 0f, (i - 0.5f) * 0.7f));
                SetOnTable(Loot("Loot_PlankBundle"), new Vector3(-0.35f, 0f, (i - 0.5f) * 0.7f + 0.35f));
                SetOnTable(Loot("Loot_NailBundle"), new Vector3(0.35f, 0f, (i - 0.5f) * 0.7f));
            }
            var c = CoffinBench.Active.Core;
            for (float t = 0f; t < 4f && !(c.Units(0) == 6 * crafts && c.Units(1) == 4 * crafts); t += Time.deltaTime) yield return null;
            Assert.AreEqual(6 * crafts, c.Units(0), "planks on the table");
            Assert.AreEqual(4 * crafts, c.Units(1), "nails on the table");
        }

        static IEnumerator Wait(float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.deltaTime) yield return null;
        }

        static float Flat(Vector3 a, Vector3 b)
        {
            var d = a - b;
            d.y = 0f;
            return d.magnitude;
        }

        /// <summary>The flat distance from a minion to the nearest of the bench's work spots.</summary>
        static float ToNearestSpot(MinionBrain m)
        {
            var bench = CoffinBench.Active;
            float best = float.MaxValue;
            for (int i = 0; i < StationRecipes.Bench.maxSlots; i++) best = Mathf.Min(best, Flat(m.transform.position, bench.WorkSpot(i).position));
            return best;
        }

        static int CountLoose(LootDef def)
        {
            int n = 0;
            foreach (var p in LootPickup.Loose) if (p.Item.Def == def) n++;
            return n;
        }

        static object[] Claims()
        {
            var f = typeof(GraveyardShift.Gameplay.Stations.Station).GetField("_claims", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            Assert.IsNotNull(f, "Station._claims was renamed: update this test");
            return (object[])f.GetValue(CoffinBench.Active);
        }

        // ───────────────────────────── tests ─────────────────────────────

        [UnityTest, Timeout(360000)] // past NUnit's 180 s default: the crate's haul to the portal is long now (below)
        public IEnumerator CarpenterWorksTheBench_CrateDrops_HaulerShipsIt()
        {
            yield return BuiltNight(carpenters: 1, craftSeconds: 3f, haulers: 1);
            var s = GameSession.Current;
            var carpenter = Carpenters()[0];
            Assert.IsFalse(carpenter.Carries, "carpenters carry nothing");
            long before = s.Contract;
            yield return InputsFor(1);

            float t = 0f;
            while (!carpenter.IsWorking && t < 30f) { t += Time.deltaTime; yield return null; }
            Assert.IsTrue(carpenter.IsWorking, $"the carpenter is working (after {t:0.0} s)");
            Assert.AreSame(CoffinBench.Active, carpenter.WorkTarget as CoffinBench, "it works the bench");
            Assert.AreEqual(WorkKind.Craft, carpenter.Job);
            Assert.Less(ToNearestSpot(carpenter), 0.8f, "standing at a work spot");

            // Piece 4: the bench stands ~117 m east of the portal (the carts of Task 10 shorten it later), ~45 s each way.
            for (t = 0f; t < 150f && s.Contract == before; t += Time.deltaTime) yield return null;
            Assert.AreEqual(before + 1, s.Contract, $"the crate was hauled and shipped its coffin (after {t:0.0} s)");
            Assert.AreEqual(0, carpenter.GetComponent<CarryStack>().Count, "the carpenter never carried it");
        }

        [UnityTest]
        public IEnumerator CarpenterKeepsCraftingThroughOvertime()
        {
            yield return BuiltNight(carpenters: 1, craftSeconds: 6f, grace: 1f);
            var s = GameSession.Current;
            var bench = CoffinBench.Active;
            var carpenter = Carpenters()[0];
            int offDuty = 0;
            MinionBrain.WentOffDuty += m => { if (m == carpenter) offDuty++; };

            // Nothing to work: it waits by its spot, idle, not wandering.
            float t = 0f;
            while (ToNearestSpot(carpenter) > 2.5f && t < 30f) { t += Time.deltaTime; yield return null; }
            Assert.LessOrEqual(ToNearestSpot(carpenter), 2.5f, $"the idle carpenter walked to the bench (after {t:0.0} s)");
            yield return Wait(2.5f); // the last steps to its waiting place
            var waitAt = carpenter.transform.position;
            for (t = 0f; t < 2f; t += Time.deltaTime)
            {
                yield return null;
                Assert.IsFalse(carpenter.IsWorking, "nothing to work");
                Assert.LessOrEqual(ToNearestSpot(carpenter), 2.5f, "it stays by the bench");
            }
            Assert.Less(Flat(carpenter.transform.position, waitAt), 0.6f, "standing, not wandering");

            yield return InputsFor(1);
            for (t = 0f; !carpenter.IsWorking && t < 10f; t += Time.deltaTime) yield return null;
            Assert.IsTrue(carpenter.IsWorking, "working the craft");

            // Past the grace: still crafting while the bench is workable.
            s.Clock.Tick(s.Clock.Remaining + 0.01f);
            Assert.AreEqual(NightPhase.Overtime, s.Clock.Phase);
            while (s.Clock.OvertimeElapsed < 2f) yield return null;
            Assert.IsTrue(bench.IsWorkable, "the half-made craft is still workable");
            Assert.IsFalse(carpenter.ClockedOut, "past the grace: not clocked out");
            Assert.IsFalse(carpenter.IsOffDuty, "past the grace: not off duty while the bench is workable");
            Assert.IsTrue(carpenter.IsWorking, "still crafting in overtime");
            Assert.AreEqual(0, offDuty);

            // The craft finishes: nothing left to work, so it goes off duty (once) and lets its spot go.
            for (t = 0f; t < 10f && CountLoose(Crate) == 0; t += Time.deltaTime) yield return null;
            Assert.AreEqual(1, CountLoose(Crate), "the craft finished in overtime");
            Assert.IsFalse(bench.IsWorkable);
            for (t = 0f; t < 3f && !carpenter.IsOffDuty; t += Time.deltaTime) yield return null;
            Assert.IsTrue(carpenter.IsOffDuty, "nothing workable in overtime: off duty");
            yield return Wait(1f);
            Assert.AreEqual(1, offDuty, "WentOffDuty fired once");
            Assert.IsFalse(carpenter.IsWorking);
            foreach (var c in Claims()) Assert.IsNull(c, "its work spot is released");
        }

        [UnityTest]
        public IEnumerator TwoCarpenters_OneSpot_SecondWaits()
        {
            yield return BuiltNight(carpenters: 2, craftSeconds: 4f, grace: 1f);
            var s = GameSession.Current;
            var bench = CoffinBench.Active;
            var pair = Carpenters();
            var offDuty = new Dictionary<MinionBrain, int> { [pair[0]] = 0, [pair[1]] = 0 };
            MinionBrain.WentOffDuty += m => { if (offDuty.ContainsKey(m)) offDuty[m]++; };
            yield return InputsFor(2);

            float t = 0f;
            while (!(pair[0].IsWorking || pair[1].IsWorking) && t < 30f) { t += Time.deltaTime; yield return null; }
            Assert.IsTrue(pair[0].IsWorking || pair[1].IsWorking, "one carpenter works the one spot");
            var worker = pair[0].IsWorking ? pair[0] : pair[1];
            var waiter = worker == pair[0] ? pair[1] : pair[0];
            for (t = 0f; t < 2f; t += Time.deltaTime)
            {
                yield return null;
                Assert.IsFalse(waiter.IsWorking && worker.IsWorking, "one spot: never two at work");
            }
            Assert.IsTrue(worker.IsWorking, "the first keeps working");
            Assert.IsFalse(waiter.IsOffDuty, "the second waits, on duty");
            Assert.LessOrEqual(ToNearestSpot(waiter), 3f, "the second waits by the bench");

            // Into overtime, past the grace: while the bench is workable (the first's craft under way, or the second
            // craft's inputs on the table) nobody goes off duty, the waiter included.
            s.Clock.Tick(s.Clock.Remaining + 0.01f);
            Assert.AreEqual(NightPhase.Overtime, s.Clock.Phase);
            while (s.Clock.OvertimeElapsed < 1.5f) yield return null;
            for (t = 0f; t < 30f && bench.IsWorkable; t += Time.deltaTime)
            {
                Assert.IsFalse(waiter.IsOffDuty, $"the waiter is not off duty while the bench is workable ({s.Clock.OvertimeElapsed:0.0} s into overtime)");
                Assert.IsFalse(worker.IsOffDuty, "nor is the worker");
                Assert.AreEqual(0, offDuty[waiter] + offDuty[worker], "nobody went off duty yet");
                Assert.IsFalse(waiter.IsWorking && worker.IsWorking, "one spot: never two at work");
                yield return null;
            }

            Assert.Greater(t, 1f, "the bench stayed workable well past the grace (the check above ran)");
            // Both crafts got made through the one spot; then both go off duty, once each.
            Assert.IsFalse(bench.IsWorkable);
            for (t = 0f; t < 3f && CountLoose(Crate) < 2; t += Time.deltaTime) yield return null; // the last crate lands
            Assert.AreEqual(2, CountLoose(Crate), "two crafts, one spot: both made in turn");
            for (t = 0f; t < 3f && !(waiter.IsOffDuty && worker.IsOffDuty); t += Time.deltaTime) yield return null;
            Assert.IsTrue(waiter.IsOffDuty, "nothing workable in overtime: the waiter goes off duty");
            Assert.IsTrue(worker.IsOffDuty, "and so does the worker");
            yield return Wait(1f);
            Assert.AreEqual(1, offDuty[waiter], "WentOffDuty fired once for the waiter");
            Assert.AreEqual(1, offDuty[worker], "and once for the worker");
            foreach (var c in Claims()) Assert.IsNull(c, "every work spot is released");
        }

        /// <summary>Bench Supply (Task 5): a zombie hauler takes a plank bundle and a nail bundle lying in the yard to the bench's table, not the portal.</summary>
        [UnityTest]
        public IEnumerator BenchSupplyHaulerFeedsTheBench()
        {
            yield return BuiltNight(carpenters: 0, craftSeconds: 3f, haulers: 1);
            var s = GameSession.Current;
            Add(StatId.BenchSupply, 1);
            var bench = CoffinBench.Active;
            var c = bench.Core;
            Assert.AreEqual(0, c.Units(0) + c.Units(1), "an empty table");

            // Lying off the table on the lawn north of it, where a walker can reach.
            var want = bench.TableCentre + new Vector3(0f, 0f, 6f);
            Assert.IsTrue(UnityEngine.AI.NavMesh.SamplePosition(want, out var hit, 4f, UnityEngine.AI.NavMesh.AllAreas), "walkable ground near the bench");
            Assert.IsFalse(bench.OnIntake(hit.position));
            LootPickup.Spawn(new LootItem(Loot("Loot_PlankBundle")), hit.position + Vector3.up * 0.5f, hit.position);
            var second = hit.position + new Vector3(0.9f, 0f, 0f);
            LootPickup.Spawn(new LootItem(Loot("Loot_NailBundle")), second + Vector3.up * 0.5f, second);

            float t = 0f;
            while ((c.Units(0) < 3 || c.Units(1) < 4) && t < 90f) { t += Time.deltaTime; yield return null; }
            Assert.AreEqual(3, c.Units(0), $"the hauler set the plank bundle on the bench's table (after {t:0.0} s)");
            Assert.AreEqual(4, c.Units(1), "and the nail bundle");
            Assert.AreEqual(0, s.Wallet.LifetimeEarned(GraveyardShift.Core.Economy.Resource.Wood), "nothing went through the portal");
        }

        [UnityTest]
        public IEnumerator SecondWorkbench_BothWork()
        {
            yield return BuiltNight(carpenters: 2, craftSeconds: 20f, spots: 2);
            var bench = CoffinBench.Active;
            Assert.AreEqual(2, GameSession.Current.Stats.GetInt(StatId.CoffinSpots));
            var pair = Carpenters();
            yield return InputsFor(2);

            float t = 0f;
            while (!(pair[0].IsWorking && pair[1].IsWorking) && t < 30f) { t += Time.deltaTime; yield return null; }
            Assert.IsTrue(pair[0].IsWorking && pair[1].IsWorking, $"two spots: both carpenters work (after {t:0.0} s)");
            yield return Wait(1f);
            Assert.Greater(bench.Core.SlotProgress(0), 0f, "spot 0 is under way");
            Assert.Greater(bench.Core.SlotProgress(1), 0f, "spot 1 is under way");
            Assert.Greater(Flat(pair[0].transform.position, pair[1].transform.position), 0.5f, "each at its own spot");
            Assert.Less(ToNearestSpot(pair[0]), 0.8f);
            Assert.Less(ToNearestSpot(pair[1]), 0.8f);

            // Each carpenter advances its own spot: hold one still and let its spot go free (a craft under way, claimed
            // by nobody); the other must keep working the spot it holds, not the free one.
            var claims = Claims();
            int spotOf0 = System.Array.IndexOf(claims, pair[0]), spotOf1 = System.Array.IndexOf(claims, pair[1]);
            Assert.That(spotOf0, Is.InRange(0, 1), "carpenter 0 holds a spot");
            Assert.That(spotOf1, Is.InRange(0, 1), "carpenter 1 holds a spot");
            Assert.AreNotEqual(spotOf0, spotOf1, "each its own spot");
            // The one holding the lower spot is frozen and lets it go, so it is the first free workable spot.
            var held = spotOf0 < spotOf1 ? pair[0] : pair[1];
            var other = held == pair[0] ? pair[1] : pair[0];
            int freeSpot = Mathf.Min(spotOf0, spotOf1), ownSpot = Mathf.Max(spotOf0, spotOf1);
            held.HoldFor(5f);
            bench.ReleaseSpot(held);
            Assert.IsNull(Claims()[freeSpot], "the lower spot is free");
            float freeBefore = bench.Core.SlotProgress(freeSpot), ownBefore = bench.Core.SlotProgress(ownSpot);
            yield return Wait(1.5f);
            Assert.IsTrue(other.IsWorking, "the other carpenter is still working");
            Assert.AreSame(other, Claims()[ownSpot], "it still holds its own spot");
            Assert.AreEqual(freeBefore, bench.Core.SlotProgress(freeSpot), 1e-5f, "nobody advanced the free spot");
            Assert.Greater(bench.Core.SlotProgress(ownSpot), ownBefore + 0.03f, "the other advanced its own spot");
        }
    }
}
