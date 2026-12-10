using System.Collections;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Minions;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Progression;
using GraveyardShift.Gameplay.Smelting;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The owner's playtest, 2026-11-27, night 9 overtime: zombie haulers stood still on the smelter's hearth rune and
    /// hauled nothing more, while two pieces of loot rested up on the furnace at chimney height ("9 lying · 10 on the
    /// way"). Root cause: the player's toss lands on whatever the downward ray from above the aimed spot hits first, so
    /// a toss aimed at the furnace came to rest on top of its collider (~2 m up). A carrier sent for it walks to the
    /// nearest NavMesh under it, cannot get within its 1.4 m collect reach, "arrives" (remaining distance under 0.3 m)
    /// and picked the same piece again at once, forever, never delivering what it already carried.
    /// </summary>
    public class HaulerStuckTests
    {
        const string Scene = "Assets/_Game/Scenes/Graveyard.unity";

        [SetUp]
        public void SetUp() { ForgetLoot(); }

        [TearDown]
        public void TearDown() { ForgetLoot(); }

        void ForgetLoot()
        {
            var reset = typeof(LootPickup).GetMethod("ResetStatics", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Assert.IsNotNull(reset, "LootPickup.ResetStatics was renamed or removed");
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
            var def = UnityEditor.AssetDatabase.LoadAssetAtPath<LootDef>($"Assets/_Game/Data/Loot/{name}.asset");
            Assert.IsNotNull(def, name);
            return def;
#else
            Assert.Ignore("needs the editor's AssetDatabase");
            return null;
#endif
        }

        /// <summary>Resting loose loot exactly at <paramref name="at"/> (no flight, no landing nudge).</summary>
        static LootPickup Lie(LootDef def, Vector3 at)
        {
            var p = LootPickup.SpawnBuried(new LootItem(def), at, Quaternion.identity);
            p.Unbury();
            return p;
        }

        /// <summary>The smelter built, a long night running, <paramref name="haulers"/> zombies risen.</summary>
        static IEnumerator BuiltNight(int haulers)
        {
            yield return LoadScene();
            StationDistricts.Open(); // piece 4: the smelter stands in the Production Yard, behind its gate until it is open
            var s = GameSession.Current;
            s.Stats.AddModifier(new StatModifier(StatId.SmelterBuilt, StatOp.Add, 1, s));
            s.Stats.AddModifier(new StatModifier(StatId.NightLength, StatOp.Add, 1000, s));
            var night = Object.FindFirstObjectByType<NightController>();
            night.BeginNight();
            yield return night.UntilNightReady();
            if (haulers > 0) Assert.AreEqual(haulers, RaisedCrew.Rise(GraveyardShift.Gameplay.Minions.MinionRole.Hauler, haulers).Count, "the haulers rose"); // Raise Dead is the only spawn now
            yield return null;
            Assert.AreEqual(NightPhase.Running, s.Clock.Phase);
            Assert.IsTrue(Smelter.Active != null && Smelter.Active.Built, "the smelter is built");
            // Bought by day, the furnace's arrival plays on the first Running frame (scaled up from nothing): wait for it.
            var furnace = Smelter.Active.transform.Find("Furnace");
            for (float t = 0f; t < 4f && (furnace.GetComponent<GraveSummon>() != null || furnace.localScale.y < 0.999f); t += Time.deltaTime) yield return null;
            yield return null;
        }

        static BoxCollider FurnaceBody()
        {
            var furnace = Smelter.Active.transform.Find("Furnace");
            Assert.IsNotNull(furnace, "SmelterPad/Furnace");
            var body = furnace.GetComponent<BoxCollider>();
            Assert.IsNotNull(body, "the furnace's body collider");
            return body;
        }

        /// <summary>Flat unit vector from the furnace out over its hearth (the side you stand on to feed it).</summary>
        static Vector3 OutOverTheHearth(Vector3 furnaceCentre)
        {
            var away = Smelter.Active.IntakeCentre - furnaceCentre;
            away.y = 0f;
            return away.normalized;
        }

        static void SkipToOvertime(GameSession s)
        {
            s.Clock.Tick(s.Clock.Remaining + 0.01f);
            Assert.AreEqual(NightPhase.Overtime, s.Clock.Phase);
        }

        /// <summary>The quarry's cut walls (map rework, piece 4) are solid rock taller than the toss's downward ray starts: a toss at one comes down in front of it, not inside.</summary>
        [UnityTest]
        public IEnumerator TossAtTheQuarryWall_LandsInFrontOfIt_NotInsideTheRock()
        {
            yield return LoadScene();
            yield return null;
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var verbs = Object.FindFirstObjectByType<PlayerVerbs>();
            var carry = player.GetComponentInChildren<CarryStack>();
            player.Teleport(new Vector3(111.5f, 0.1f, 20f), Quaternion.LookRotation(Vector3.right)); // the east face stands at x 114
            yield return null;
            yield return null;
            var bone = Lie(Loot("Loot_Bones"), new Vector3(110f, 0f, 20f));
            Assert.IsTrue(carry.TryAdd(bone), "the bone is in your arms");
            Assert.IsTrue(verbs.Toss(), "tossed at the wall");
            for (float t = 0f; t < 2f && !bone.IsCollectable; t += Time.deltaTime) yield return null;
            Assert.IsTrue(bone.IsCollectable, "it landed and rests");
            Assert.Less(bone.transform.position.x, 114f, $"it rests at {bone.transform.position}, on this side of the wall");
            Assert.Greater(bone.transform.position.x, 111f, "and still ahead of you");
        }

        /// <summary>
        /// The root cause: standing on the hearth side and tossing toward the furnace (its centre 3.2 m ahead, the toss
        /// distance) must not leave the branch resting up on the furnace. It lands on the ground, where a carrier can
        /// reach it. Before the fix it came to rest on the body collider's top, ~2 m above your feet.
        /// </summary>
        [UnityTest]
        public IEnumerator TossAtTheFurnace_LandsOnTheGround_NotOnTop()
        {
            yield return BuiltNight(0);
            var body = FurnaceBody();
            var b = body.bounds;
            var centre = new Vector3(b.center.x, Smelter.Active.IntakeCentre.y, b.center.z);
            var away = OutOverTheHearth(centre);
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var verbs = Object.FindFirstObjectByType<PlayerVerbs>();
            var carry = player.GetComponentInChildren<CarryStack>();
            var stand = centre + away * 3.2f;
            player.Teleport(new Vector3(stand.x, stand.y + 0.1f, stand.z), Quaternion.LookRotation(-away));
            yield return null;
            yield return null;
            Assert.IsTrue(verbs.HandsFree, "bare hands out");

            // A bone, not ore or wood: since the 2026-11-27 playtest those land on the hearth when thrown at the furnace
            // (SmelterSceneTests.TossesRoundTheFurnaceLandOnTheHearth); anything else still comes down on the ground.
            var branch = Lie(Loot("Loot_Bones"), stand + away * 1.5f);
            Assert.IsTrue(carry.TryAdd(branch), "the branch is in your arms");
            float feet = verbs.transform.position.y;
            Assert.IsTrue(verbs.Toss(), "tossed toward the furnace");
            for (float t = 0f; t < 2f && !branch.IsCollectable; t += Time.deltaTime) yield return null;
            Assert.IsTrue(branch.IsCollectable, "it landed and rests");
            var at = branch.transform.position;
            float rise = at.y - feet;
            Assert.LessOrEqual(rise, PlayerVerbs.MaxLandingRise,
                $"the tossed branch rests {rise:0.00} m above your feet at {at} (the furnace's top is {b.max.y - feet:0.00} m up): no carrier can reach it there");
            bool overFurnace = at.x > b.min.x && at.x < b.max.x && at.z > b.min.z && at.z < b.max.z;
            Assert.IsFalse(overFurnace, $"it rests on the furnace's footprint at {at}");
            Assert.IsTrue(NavMesh.SamplePosition(at, out var nav, 1.4f, NavMesh.AllAreas),
                $"there is NavMesh within a carrier's 1.4 m collect reach of {at}");
        }

        /// <summary>
        /// The safety net, whatever put the loot out of reach: a zombie hauler in overtime sent for a bone lying on top
        /// of the furnace (nearest to it) gets as close as the NavMesh lets it, finds it did not collect it, leaves it
        /// alone for a while and hauls the bone on the lawn instead. Before the fix it stood under the furnace and
        /// re-picked the same bone every frame: nothing more was ever delivered (the playtest's stuck haulers).
        /// </summary>
        [UnityTest, Timeout(300000)] // past NUnit's 180 s default: up to 120 s of walking (piece 4 map)
        public IEnumerator HaulerGivesUpOnLootItCannotReach_AndHaulsTheRest()
        {
            yield return BuiltNight(1);
            var s = GameSession.Current;
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var top = GameObject.Find("StairTop").transform.position;
            player.Teleport(top + new Vector3(-6f, 0.1f, 2f), Quaternion.identity); // out of the way, out of every zone
            SkipToOvertime(s);
            for (int i = 0; i < 3; i++) yield return null; // the overtime rebake

            var zombie = Object.FindFirstObjectByType<MinionBrain>();
            Assert.IsNotNull(zombie, "a zombie hauler rose");
            Assert.AreEqual(MinionRole.Hauler, zombie.Role);
            var head = zombie.GetComponent<CarryStack>();
            var agent = zombie.GetComponent<NavMeshAgent>();
            var b = FurnaceBody().bounds;
            var bones = Loot("Loot_Bones");
            // Up on the furnace, in the middle of its top (as a toss used to leave it), and one on the lawn.
            var stuck = Lie(bones, new Vector3(b.center.x, b.max.y + 0.05f, b.center.z));
            // Piece 4: the lawn bone lies in the Production Yard, 6 m out past the hearth (the portal's lawn is ~80 m away now,
            // so far the hauler's 20 s ignore would run out before it got there and it would try the furnace bone again).
            var fromHearth = Smelter.Active.IntakeCentre + OutOverTheHearth(b.center) * 6f;
            Assert.IsTrue(NavMesh.SamplePosition(fromHearth, out var lawnHit, 3f, NavMesh.AllAreas), $"walkable ground near {fromHearth}");
            var lawn = Lie(bones, lawnHit.position);
            agent.Warp(Smelter.Active.IntakeCentre); // on the hearth rune: the bone on the furnace is the nearest
            yield return null;

            int deposited = 0;
            void Paid(Core.Economy.ResourceSet _, int n, CarryStack who) { deposited += n; } // by hand or by the Production Yard's portal cart
            Portal.Deposited += Paid;
            float t = 0f;
            try
            {
                // 120 s (40 before piece 4): the portal is now ~80 m west of the smelter.
                while (deposited < 1 && t < 120f) { t += Time.deltaTime; yield return null; }
            }
            finally { Portal.Deposited -= Paid; }
            Assert.AreEqual(1, deposited, $"the zombie hauled the lawn bone in (after {t:0.0} s; {Report(zombie, stuck)})");
            // Piece 4: the walk to the portal (~80 m) outlasts the 20 s ignore, so by the deposit the hauler may already be
            // heading back for the furnace bone (claimed again): only that it still lies there, never collected, is checked.
            Assert.IsTrue(stuck.IsCollectable, $"the bone on the furnace was left alone (collectable {stuck.IsCollectable}, offered {stuck.IsOffered}, kept {stuck.IsKept}, at {stuck.transform.position}, claimed by {stuck.ClaimedBy}; {Report(zombie, stuck)})");
            foreach (var c in head.Carried) Assert.AreNotSame(stuck, c, "the furnace bone is not on its head");
            Assert.AreEqual(NightPhase.Overtime, s.Clock.Phase);
        }

        static string Report(MinionBrain brain, LootPickup piece)
        {
            var state = typeof(MinionBrain).GetField("_state", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.GetValue(brain);
            var agent = brain.GetComponent<NavMeshAgent>();
            var flat = piece.transform.position - brain.transform.position;
            flat.y = 0f;
            return $"hauler {state} at {brain.transform.position}, carrying {brain.GetComponent<CarryStack>().Count}, onMesh {agent.isOnNavMesh}, path {agent.pathStatus}, "
                + $"remaining {agent.remainingDistance:0.00}, velocity {agent.velocity.magnitude:0.00}; furnace bone at {piece.transform.position}, {flat.magnitude:0.00} m flat away, claimed by the hauler {ReferenceEquals(piece.ClaimedBy, brain.GetComponent<CarryStack>())}";
        }
    }
}
