using System.Collections;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Powers;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Powers;
using GraveyardShift.Gameplay.Progression;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The Grasp as a spell (piece 2, Task 8): mana per piece as it starts flying, the caps on what flies at once, the
    /// cooldown from letting go, and the carry orb. The verbs are driven directly, as <c>LootCueTests</c> do: a whole pull
    /// happens inside one frame (the input adapter's own idle <c>Pull(false)</c> comes between frames).
    /// </summary>
    public class GraspManaSceneTests
    {
        const string LootDir = "Assets/_Game/Data/Loot";

        [SetUp, TearDown]
        public void ForgetLoot()
        {
            var reset = typeof(LootPickup).GetMethod("ResetStatics", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Assert.IsNotNull(reset, "LootPickup.ResetStatics was renamed or removed");
            reset.Invoke(null, null);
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

        /// <summary>A long night running, the player on open lawn, bare hands, no regeneration.</summary>
        static IEnumerator Night()
        {
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            s.Stats.AddModifier(new StatModifier(StatId.NightLength, StatOp.Add, 1000, s));
            var night = Object.FindFirstObjectByType<NightController>();
            night.BeginNight();
            yield return night.UntilNightReady();
            Player.Teleport(GameObject.Find("StairTop").transform.position + new Vector3(4f, 0.1f, 4f), Quaternion.identity);
            yield return null;
            Assert.AreEqual(NightPhase.Running, s.Clock.Phase);
        }

        static FirstPersonMotor Player => Object.FindFirstObjectByType<FirstPersonMotor>();
        static PlayerVerbs Verbs => Object.FindFirstObjectByType<PlayerVerbs>();
        static Spellbook Book => Object.FindFirstObjectByType<Spellbook>();

        static void Add(StatId stat, float amount)
        {
            var s = GameSession.Current;
            s.Stats.AddModifier(new StatModifier(stat, StatOp.Add, amount, s));
        }

        /// <summary>Drops pieces 3 m ahead in a row across the view and waits for them to land.</summary>
        static IEnumerator Scatter(LootDef def, int count, LootPickup[] into, float ahead = 3f)
        {
            var p = Player.transform;
            for (int i = 0; i < count; i++)
            {
                var at = p.position + p.forward * ahead + p.right * ((i - (count - 1) * 0.5f) * 0.7f);
                into[i] = LootPickup.Spawn(new LootItem(def), at + Vector3.up * 0.5f, at);
            }
            // Until they have landed (not a timed wait: the first frames after a rebuild hitch), then two more frames.
            for (float giveUp = Time.realtimeSinceStartup + 15f; Time.realtimeSinceStartup < giveUp;)
            {
                bool flying = false;
                foreach (var it in into) flying |= it != null && !it.IsCollectable && !it.IsOffered;
                if (!flying) break;
                yield return null;
            }
            yield return null;
            yield return null;
        }

        /// <summary>Holds the Grasp for up to <paramref name="seconds"/> of its own time, all inside the current frame.</summary>
        static void HoldFor(float seconds)
        {
            for (float t = 0f; t < seconds; t += 0.05f) Verbs.Pull(0.05f, true);
        }

        [UnityTest]
        public IEnumerator EachPieceCostsManaAsItStarts_StopsAtZero_FlyingOnesArrive()
        {
            yield return Night();
            var s = GameSession.Current;
            var carry = Player.GetComponent<CarryStack>();
            Add(StatId.CarryCapacity, 10f);
            var bones = new LootPickup[4];
            yield return Scatter(Loot("Loot_Bones"), 4, bones);
            Assert.AreEqual(5f, PowerLevers.Cost(s.Stats, Spell.Grasp), 1e-4f, "5 mana a piece at the start");
            Assert.IsTrue(s.Mana.TrySpend(s.Mana.Current - 10f));
            Assert.AreEqual(10f, s.Mana.Current, 1e-3f);

            var verbs = Verbs;
            verbs.Pull(0.001f, true);
            Assert.AreEqual(2, verbs.Pulling.Count, "10 mana pays for two pieces (3 may fly at once)");
            Assert.AreEqual(0f, s.Mana.Current, 1e-3f, "paid as they started");
            Assert.AreEqual(Spellbook.WhyNoMana, Book.WhyNot, "the third could not be paid for: why-not says so");
            verbs.Pull(0.001f, true);
            Assert.AreEqual(2, verbs.Pulling.Count, "no new piece without mana");
            Assert.AreEqual(0f, s.Mana.Current, 1e-3f, "and the pool never goes below zero");

            HoldFor(3f);
            Assert.AreEqual(2, carry.Count, "the two that were flying arrived");
            Assert.AreEqual(2, verbs.GraspCatches);
            int unclaimed = 0;
            foreach (var b in bones) if (b.ClaimedBy == null && !System.Linq.Enumerable.Contains(carry.Carried, b)) unclaimed++;
            Assert.AreEqual(2, unclaimed, "the other two were never started");
            verbs.Pull(0.05f, false);
        }

        [UnityTest]
        public IEnumerator CooldownAfterLettingGo()
        {
            yield return Night();
            var s = GameSession.Current;
            Add(StatId.GraspCooldown, 9f); // 10 s, so the checks below cannot race it
            var book = Book;
            var verbs = Verbs;
            Assert.IsTrue(book.IsReady(Spell.Grasp));

            // Letting go starts it even though nothing flew.
            verbs.Pull(0.02f, true);
            Assert.IsTrue(verbs.IsPulling);
            Assert.IsTrue(book.IsReady(Spell.Grasp), "not while it is held");
            verbs.Pull(0.02f, false);
            Assert.IsFalse(book.IsReady(Spell.Grasp), "letting go started the cooldown, empty-handed");
            Assert.AreEqual(10f, book.Cooldowns.Remaining(Spell.Grasp, Time.time), 0.05f);

            // F during it starts nothing and says why.
            book.Cooldowns.Reset();
            var bones = new LootPickup[2];
            yield return Scatter(Loot("Loot_Bones"), 2, bones);
            verbs.Pull(0.02f, true);
            Assert.AreEqual(2, verbs.Pulling.Count, "ready: both start");
            verbs.Pull(0.02f, false);
            Assert.IsFalse(book.IsReady(Spell.Grasp));
            var more = new LootPickup[1];
            yield return Scatter(Loot("Loot_Bones"), 1, more);
            float mana = s.Mana.Current;
            verbs.Pull(0.02f, true);
            Assert.IsFalse(verbs.IsPulling, "cooling down: nothing starts");
            Assert.AreEqual(0, verbs.Pulling.Count);
            Assert.IsNull(more[0].ClaimedBy);
            Assert.AreEqual(Spellbook.WhyCooldown, book.WhyNot);
            Assert.AreEqual(mana, s.Mana.Current, 1e-4f, "no mana for nothing");
            verbs.Pull(0.02f, false);
            Assert.IsFalse(book.IsReady(Spell.Grasp), "letting go during a cooldown does not restart it as a new use");

            book.Cooldowns.Reset();
            verbs.Pull(0.02f, true);
            Assert.IsTrue(verbs.IsPulling, "ready again");
            Assert.IsNotNull(more[0].ClaimedBy);
            verbs.Pull(0.02f, false);
        }

        [UnityTest]
        public IEnumerator MaxTargetsCapsInFlight()
        {
            yield return Night();
            Add(StatId.CarryCapacity, 10f);
            Add(StatId.GraspStrength, 10f);
            Add(StatId.GraspMaxTargets, -1f); // 3 -> 2
            Assert.AreEqual(2, PowerLevers.MaxTargets(GameSession.Current.Stats, Spell.Grasp));
            var bones = new LootPickup[4];
            yield return Scatter(Loot("Loot_Bones"), 4, bones);
            var verbs = Verbs;
            verbs.Pull(0.001f, true);
            Assert.AreEqual(2, verbs.Pulling.Count, "two at once, however much strength");
            verbs.Pull(0.001f, true);
            Assert.AreEqual(2, verbs.Pulling.Count);
            // As each arrives the next may start.
            HoldFor(3f);
            Assert.AreEqual(4, Player.GetComponent<CarryStack>().Count, "all four come, two at a time");
            verbs.Pull(0.05f, false);
        }

        [UnityTest]
        public IEnumerator AnEmptyGraspTakesABigPiece_AloneEvenAtStrengthThree()
        {
            yield return Night();
            Add(StatId.CarryCapacity, 10f);
            var verbs = Verbs;
            var corpse = new LootPickup[1];
            yield return Scatter(Loot("Loot_FreshCorpse"), 1, corpse, 1.5f); // clearly the nearest
            var bones = new LootPickup[2];
            yield return Scatter(Loot("Loot_Bones"), 2, bones, 3f);
            verbs.Pull(0.001f, true);
            Assert.AreEqual(1, verbs.Pulling.Count, "the 5-slot corpse alone: an empty Grasp takes it, and strength 3 is then full");
            Assert.IsNotNull(corpse[0].ClaimedBy);
            Assert.IsNull(bones[0].ClaimedBy);
            Assert.IsNull(bones[1].ClaimedBy);
            verbs.Pull(0.05f, false);
        }

        [UnityTest]
        public IEnumerator StrengthCapsTheSlotsInFlight()
        {
            yield return Night();
            Add(StatId.CarryCapacity, 10f);
            Add(StatId.GraspStrength, -1f); // 3 -> 2
            Assert.AreEqual(3, PowerLevers.MaxTargets(GameSession.Current.Stats, Spell.Grasp), "max targets is not the limit here");
            var bones = new LootPickup[3];
            yield return Scatter(Loot("Loot_Bones"), 3, bones, 3f);
            var verbs = Verbs;
            verbs.Pull(0.001f, true);
            Assert.AreEqual(2, verbs.Pulling.Count, "three 1-slot bones in reach, strength 2: exactly two fly");
            verbs.Pull(0.001f, true);
            Assert.AreEqual(2, verbs.Pulling.Count, "and the third waits");
            int claimed = 0;
            foreach (var b in bones) if (b.ClaimedBy != null) claimed++;
            Assert.AreEqual(2, claimed);
            verbs.Pull(0.05f, false);
        }

        [UnityTest]
        public IEnumerator FDuringTheCooldown_StillSwitchesToHands_AndStartsNothing()
        {
            yield return Night();
            var s = GameSession.Current;
            var verbs = Verbs;
            Add(StatId.GraspCooldown, 9f);
            Add(StatId.PullRange, 6f);
            s.Stats.AddModifier(new StatModifier(StatId.ToolTier, StatOp.Add, 1, s)); // a spade
            yield return null;
            var bones = new LootPickup[1];
            yield return Scatter(Loot("Loot_Bones"), 1, bones, 3f);
            Book.StartCooldown(Spell.Grasp);
            verbs.Select(Equip.Digger);
            Assert.AreEqual(Equip.Digger, verbs.Equipped);
            float mana = s.Mana.Current;
            verbs.Pull(0.02f, false);
            verbs.Pull(0.02f, true); // the press
            Assert.AreEqual(Equip.Hands, verbs.Equipped, "the press still puts the tool away");
            Assert.IsFalse(verbs.IsPulling);
            Assert.AreEqual(0, verbs.Pulling.Count);
            Assert.IsNull(bones[0].ClaimedBy, "nothing started");
            Assert.AreEqual(mana, s.Mana.Current, 1e-4f);
            Assert.AreEqual(Spellbook.WhyCooldown, Book.WhyNot);
            verbs.Pull(0.02f, false);
        }

        [UnityTest]
        public IEnumerator OrbShowsCarriedItems_StackRulesUnchanged()
        {
            yield return Night();
            var carry = Player.GetComponent<CarryStack>();
            var orb = Player.GetComponent<CarryOrb>();
            var wisps = Player.GetComponent<GraspWisps>();
            Assert.IsNotNull(orb, "the built scene has the carry orb");
            Assert.IsNotNull(wisps, "and the Grasp's wisps");
            Assert.Greater(carry.CarriedScale, 0.05f, "the stack's carried scale has a public getter");
            yield return null;
            Assert.IsFalse(orb.IsShowing, "nothing carried: no orb");

            var bones = new LootPickup[4];
            yield return Scatter(Loot("Loot_Bones"), 4, bones);
            Assert.IsTrue(carry.TryAdd(bones[0]));
            Assert.IsTrue(carry.TryAdd(bones[1]));
            yield return null;
            yield return null;
            Assert.IsTrue(orb.IsShowing, "carrying: the orb shows");
            Assert.AreEqual(2, carry.Count);
            Assert.AreEqual(2, carry.UsedSlots, "the stack's slots are unchanged by the look");
            for (int i = 0; i < 2; i++)
            {
                Assert.Less(Vector3.Distance(bones[i].transform.position, orb.Centre), 0.5f, "piece " + i + " swirls round the orb");
                Assert.AreEqual(carry.CarriedScale, bones[i].transform.localScale.x, 1e-3f, "each piece at its stack size");
            }

            // The rules are still the stack's: capacity 3 slots.
            Assert.IsTrue(carry.CanFit(bones[2]));
            Assert.IsTrue(carry.TryAdd(bones[2]));
            Assert.IsFalse(carry.CanFit(bones[3]), "full at 3 slots, as before");
            Assert.IsFalse(carry.TryAdd(bones[3]));
            Assert.AreEqual(3, carry.Count);

            carry.DropAll();
            yield return null;
            yield return null;
            Assert.IsFalse(orb.IsShowing, "emptied: the orb goes");
        }

        [UnityTest]
        public IEnumerator WispsReachOutWhileGrasping_AndStopWhenItLetsGo()
        {
            yield return Night();
            var wisps = Player.GetComponent<GraspWisps>();
            var bones = new LootPickup[2];
            yield return Scatter(Loot("Loot_Bones"), 2, bones);
            Player.GetComponent<PlayerInputAdapter>().enabled = false; // its idle Pull(false) would let go between frames
            Verbs.Pull(0.001f, true);
            Assert.AreEqual(2, Verbs.Pulling.Count);
            yield return null; // LateUpdate draws the strands
            Assert.AreEqual(2 * 2, wisps.ActiveStrands, "two strands to each piece");
            Verbs.Pull(0.001f, false);
            yield return null;
            Assert.AreEqual(0, wisps.ActiveStrands, "nothing drawn in: no strands");
        }

        [UnityTest]
        public IEnumerator WithoutASpellbook_TheGraspIsFree_AndHasNoCooldown()
        {
            yield return Night();
            var s = GameSession.Current;
            var verbs = Verbs;
            Object.DestroyImmediate(Book);
            Add(StatId.CarryCapacity, 10f);
            var bones = new LootPickup[3];
            yield return Scatter(Loot("Loot_Bones"), 3, bones);
            float mana = s.Mana.Current;
            verbs.Pull(0.001f, true);
            Assert.AreEqual(3, verbs.Pulling.Count, "the caps still hold, nothing is charged");
            Assert.AreEqual(mana, s.Mana.Current, 1e-4f, "free");
            verbs.Pull(0.02f, false);
            verbs.Pull(0.02f, true);
            Assert.IsTrue(verbs.IsPulling, "and no cooldown");
            verbs.Pull(0.02f, false);
        }
    }
}
