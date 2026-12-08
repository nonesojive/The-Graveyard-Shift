using System;
using System.Collections;
using System.Collections.Generic;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Powers;
using GraveyardShift.Core.Stats;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Powers;
using GraveyardShift.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The Spellbook in the real scene (piece 2, Task 4): the ring grows from the tap size to the lever's range and
    /// previews the targets, a release casts nearest first a beat apart and pays per target at its turn, a tool change or
    /// a pause cancels a charge for free, a target that went bad before its turn is skipped unpaid, and every refusal says
    /// why. A fake effect stands in for the real ones (Tasks 5 and 6). Every wait has its own timeout.
    /// </summary>
    public class SpellbookSceneTests
    {
        sealed class FakeEffect : ISpellEffect
        {
            public readonly List<(Object target, float time)> Calls = new();
            public Object Reject;
            public bool Accepts(Object target) => target is Grave g && g.IsDiggable && !ReferenceEquals(g, Reject);
            public void Play(Object target, Spellbook book) => Calls.Add((target, Time.time));
        }

        GameSession _s;
        Spellbook _book;
        PlayerVerbs _verbs;
        FakeEffect _fake;
        Vector3 _centre;

        [SetUp, TearDown]
        public void Clean()
        {
            InputGate.Blocked = false;
            var reset = typeof(LootPickup).GetMethod("ResetStatics", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            reset?.Invoke(null, null);
        }

        static IEnumerator Until(Func<bool> cond, float seconds, string what)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!cond())
            {
                if (Time.realtimeSinceStartup > end) Assert.Fail("timed out waiting for " + what);
                yield return null;
            }
        }

        /// <summary>Loads the scene and stands in the Day, with the Spellbook found and the fake effect registered for the shovel.</summary>
        IEnumerator Load()
        {
            yield return ClockOffTests.LoadScene();
            _s = GameSession.Current;
            _book = Object.FindFirstObjectByType<Spellbook>();
            _verbs = Object.FindFirstObjectByType<PlayerVerbs>();
            Assert.IsNotNull(_book, "the built scene has a Spellbook on the player");
            _fake = new FakeEffect();
            _book.Register(Spell.SpectralShovel, _fake);
        }

        /// <summary>Owns the shovel spell with its tool out, a wide ring for five targets, and a running night over a few diggable graves.</summary>
        IEnumerator StartNight()
        {
            _s.Stats.AddModifier(new StatModifier(StatId.NightLength, StatOp.Add, 1000, _s));
            _s.Stats.AddModifier(new StatModifier(StatId.ShovelOwned, StatOp.Add, 1, _s));
            _s.Stats.AddModifier(new StatModifier(StatId.ShovelMaxTargets, StatOp.Add, 4, _s));
            _s.Stats.AddModifier(new StatModifier(StatId.ToolTier, StatOp.Add, 1, _s));
            StationDistricts.Open("Upgrade_OpenPottersField", "Upgrade_PottersFieldPlots", "Upgrade_PottersFieldPlots_2"); // the yard has six plots (piece 4): a cluster needs a district
            var night = Object.FindFirstObjectByType<NightController>();
            night.BeginNight();
            yield return night.UntilNightReady();
            yield return Until(() => DiggableCount() >= 4 && RaisedCrew.AllGravesSummoned(), 8f, "the graves to finish summoning in");
            _verbs.Select(Equip.Digger);
            Assert.AreEqual(Equip.Digger, _verbs.Equipped);
            // Aim at the grave with the most diggable neighbours inside the full ring.
            float full = PowerLevers.Range(_s.Stats, Spell.SpectralShovel);
            int best = -1;
            foreach (var g in Grave.All)
            {
                if (!g.IsDiggable) continue;
                int n = InRing(g.transform.position, full);
                if (n > best) { best = n; _centre = g.transform.position; }
            }
            Assert.GreaterOrEqual(best, 3, "the yard has a cluster of graves to aim a ring at");
            _book.AimOverride = _centre;
        }

        static int DiggableCount()
        {
            int n = 0;
            foreach (var g in Grave.All) if (g != null && g.IsDiggable) n++;
            return n;
        }

        int InRing(Vector3 centre, float radius)
        {
            int n = 0;
            foreach (var g in Grave.All) if (g != null && g.IsDiggable && Flat(g.transform.position, centre) <= radius) n++;
            return n;
        }

        static float Flat(Vector3 a, Vector3 b) { a.y = b.y; return (a - b).magnitude; }

        IEnumerator FullCharge()
        {
            Assert.IsTrue(_book.BeginCharge(Spell.SpectralShovel), "charge begins: " + _book.WhyNot);
            float end = Time.realtimeSinceStartup + 6f;
            while (_book.ChargeFraction < 1f)
            {
                if (Time.realtimeSinceStartup > end)
                    Assert.Fail("timed out waiting for full charge: charging " + _book.IsCharging + ", phase " + _s.Clock.Phase + ", equipped " + _verbs.Equipped + ", fraction " + _book.ChargeFraction + ", why " + _book.WhyNot);
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator RingGrowsFromTapToRange_AndPreviewsTargets()
        {
            yield return Load();
            yield return StartNight();
            float range = PowerLevers.Range(_s.Stats, Spell.SpectralShovel);
            Assert.IsTrue(_book.BeginCharge(Spell.SpectralShovel));
            Assert.IsTrue(_book.IsCharging);
            Assert.AreEqual(Spell.SpectralShovel, _book.Charging);
            Assert.AreEqual(PowerLevers.TapRadius, _book.RingRadius, 1e-3f, "starts at the tap size");
            yield return null;
            float early = _book.RingRadius;
            Assert.Less(early, range * 0.6f, "still small a frame in");
            yield return Until(() => _book.ChargeFraction >= 1f, 6f, "full charge");
            yield return null;
            Assert.AreEqual(range, _book.RingRadius, 1e-3f, "grows to the lever's range");
            Assert.AreEqual(_centre.x, _book.RingCentre.x, 1e-3f);

            int expected = Math.Min(5, InRing(_book.RingCentre, range));
            Assert.AreEqual(expected, _book.PreviewTargets.Count, "previews what a release would take (max targets 5)");
            Assert.Greater(_book.PreviewTargets.Count, 1);
            float last = -1f;
            foreach (var t in _book.PreviewTargets)
            {
                float d = Flat(t.transform.position, _book.RingCentre);
                Assert.GreaterOrEqual(d, last - 1e-3f, "nearest the centre first");
                last = d;
            }
            Assert.AreEqual(_book.PreviewTargets.Count, _book.Ring.MarkersShown, "a marker over every previewed target");
            _book.Cancel();
            Assert.IsFalse(_book.IsCharging);
            Assert.AreEqual(0, _book.Ring.MarkersShown);
        }

        [UnityTest]
        public IEnumerator ReleaseCastsNearestFirst_StaggeredAndPaid()
        {
            yield return Load();
            yield return StartNight();
            float cost = PowerLevers.Cost(_s.Stats, Spell.SpectralShovel);
            yield return FullCharge();
            yield return null;
            var order = new List<Object>();
            foreach (var t in _book.PreviewTargets) order.Add((Object)t);
            Assert.GreaterOrEqual(order.Count, 3);
            float mana0 = _s.Mana.Current;
            Spell cast = (Spell)(-1);
            _book.Cast += sp => cast = sp;

            _book.Release();
            Assert.IsFalse(_book.IsCharging);
            Assert.AreEqual(Spell.SpectralShovel, cast, "the Cast event fires");
            Assert.AreEqual(1, _fake.Calls.Count, "the first target plays at once");
            Assert.IsFalse(_book.Cooldowns.Ready(Spell.SpectralShovel, Time.time), "the cooldown starts on release");

            yield return Until(() => _fake.Calls.Count == order.Count, 4f, "every target to play");
            for (int i = 0; i < order.Count; i++) Assert.AreSame(order[i], _fake.Calls[i].target, "nearest first, #" + i);
            Assert.Greater(_fake.Calls[1].time, _fake.Calls[0].time, "a beat apart, not all at once");
            Assert.GreaterOrEqual(_fake.Calls[order.Count - 1].time - _fake.Calls[0].time, (order.Count - 1) * 0.12f - 0.06f);
            Assert.AreEqual(mana0 - cost * order.Count, _s.Mana.Current, 1e-3f, "paid per target");
            Assert.AreEqual(0, _book.QueuedCount);
        }

        [UnityTest]
        public IEnumerator ToolSwitchOrPauseMidCharge_CancelsAndSpendsNothing()
        {
            yield return Load();
            yield return StartNight();
            float mana0 = _s.Mana.Current;

            Assert.IsTrue(_book.BeginCharge(Spell.SpectralShovel));
            yield return null;
            _verbs.Select(Equip.Hands);
            yield return null;
            Assert.IsFalse(_book.IsCharging, "a tool change cancels the charge");

            _verbs.Select(Equip.Digger);
            Assert.IsTrue(_book.BeginCharge(Spell.SpectralShovel), "no cooldown after a cancel: " + _book.WhyNot);
            yield return null;
            // The HUD sets the gate itself every frame, so a test drives the Spellbook's own tick with the gate shut.
            InputGate.Blocked = true;
            _book.Tick(0.016f);
            Assert.IsFalse(_book.IsCharging, "input blocking cancels the charge");
            Assert.IsFalse(_book.BeginCharge(Spell.SpectralShovel), "and nothing begins while blocked");
            InputGate.Blocked = false;

            Assert.IsTrue(_book.BeginCharge(Spell.SpectralShovel));
            _book.Cancel();
            Assert.IsFalse(_book.IsCharging);
            Assert.AreEqual(mana0, _s.Mana.Current, 1e-4f, "nothing spent");
            Assert.AreEqual(0, _fake.Calls.Count);
            Assert.IsTrue(_book.Cooldowns.Ready(Spell.SpectralShovel, Time.time));
        }

        [UnityTest]
        public IEnumerator TargetGoneBeforeItsTurn_IsSkippedAndNotCharged()
        {
            yield return Load();
            yield return StartNight();
            float cost = PowerLevers.Cost(_s.Stats, Spell.SpectralShovel);
            yield return FullCharge();
            yield return null;
            var order = new List<Object>();
            foreach (var t in _book.PreviewTargets) order.Add((Object)t);
            Assert.GreaterOrEqual(order.Count, 3);
            float mana0 = _s.Mana.Current;

            _book.Release();
            _fake.Reject = order[1]; // goes bad before its turn
            yield return Until(() => _book.QueuedCount == 0, 4f, "the queue to drain");
            Assert.AreEqual(order.Count - 1, _fake.Calls.Count, "the bad one is skipped");
            foreach (var c in _fake.Calls) Assert.AreNotSame(order[1], c.target);
            Assert.AreEqual(mana0 - cost * (order.Count - 1), _s.Mana.Current, 1e-3f, "and not charged");
            Assert.IsNotNull(_book.WhyNot, "and the cut-short cast says why");
        }

        [UnityTest]
        public IEnumerator RefusalsSayWhy()
        {
            yield return Load();
            // The Day: no casting.
            Assert.IsFalse(_book.BeginCharge(Spell.SpectralShovel));
            Assert.AreEqual(Spellbook.WhyNotNow, _book.WhyNot);

            // Bare hands with no spectral tool owned (final review M1): Cast does nothing and says nothing (spec: bare
            // hands do nothing), rather than "Take out the matching tool" for a spell the player does not have.
            yield return new WaitForSeconds(Spellbook.WhyHoldSeconds + 0.1f); // the Day refusal above has faded
            _verbs.Select(Equip.Hands);
            Assert.IsFalse(PowerLevers.Owned(_s.Stats, Spell.SpectralShovel) || PowerLevers.Owned(_s.Stats, Spell.SpectralAxe)
                           || PowerLevers.Owned(_s.Stats, Spell.SpectralPick), "no spectral tool owned yet");
            Assert.IsFalse(_book.BeginCast());
            Assert.IsNull(_book.WhyNot, "bare hands with no spectral tool: no why-not line");

            yield return StartNight();
            // Not owned: the axe is out, but its spell was never bought.
            _s.Stats.AddModifier(new StatModifier(StatId.AxeTier, StatOp.Add, 1, _s));
            yield return null; // a first axe is put in hand by the verbs on their next frame
            _verbs.Select(Equip.Axe);
            Assert.IsFalse(_book.BeginCharge(Spell.SpectralAxe));
            Assert.AreEqual(Spellbook.WhyNotOwned, _book.WhyNot, "the axe spell is not bought");

            // Bare hands: Cast does nothing but says why.
            _verbs.Select(Equip.Hands);
            Assert.IsNull(_book.SpellForEquipped());
            Assert.IsFalse(_book.BeginCast());
            Assert.IsFalse(_book.IsCharging);
            Assert.AreEqual(Spellbook.WhyTool, _book.WhyNot);

            // The spell's own tool must be the one in hand.
            _verbs.Select(Equip.Digger);
            _s.Stats.AddModifier(new StatModifier(StatId.PickOwned, StatOp.Add, 1, _s));
            Assert.IsFalse(_book.BeginCharge(Spell.SpectralPick), "owned, but the digging tool is out");
            Assert.AreEqual(Spellbook.WhyTool, _book.WhyNot);

            // No mana.
            float all = _s.Mana.Current;
            Assert.IsTrue(_s.Mana.TrySpend(all));
            Assert.IsFalse(_book.BeginCast());
            Assert.AreEqual(Spellbook.WhyNoMana, _book.WhyNot);
            _s.Mana.Refill();

            // Cut short by max targets: one taken of several in the ring.
            _s.Stats.AddModifier(new StatModifier(StatId.ShovelMaxTargets, StatOp.Add, -4, _s));
            yield return FullCharge();
            yield return null;
            int inRing = InRing(_book.RingCentre, _book.RingRadius);
            Assert.GreaterOrEqual(inRing, 2);
            _book.Release();
            Assert.AreEqual(Spellbook.WhyMaxTargets, _book.WhyNot);
            Assert.AreEqual(1, _book.WhyTaken);
            Assert.AreEqual(inRing, _book.WhyEligible);
            var hud = Object.FindFirstObjectByType<GreyboxHud>();
            Assert.IsNotNull(hud);
            var line = hud.WhyNotLine();
            Assert.IsNotNull(line, "the HUD shows it");
            StringAssert.Contains("1 of " + inRing, line, "Cast on n of m: why");
            Assert.AreSame(line, hud.WhyNotLine(), "cached while nothing changes");

            // Cooling down.
            yield return Until(() => _book.QueuedCount == 0, 3f, "the queue to drain");
            Assert.IsFalse(_book.BeginCast());
            Assert.AreEqual(Spellbook.WhyCooldown, _book.WhyNot);

            // A cast with no effect for the spell finds nothing in range.
            _book.Register(Spell.SpectralShovel, null);
            _book.Cooldowns.Reset();
            yield return FullCharge();
            _book.Release();
            Assert.AreEqual(Spellbook.WhyNothing, _book.WhyNot);
            Assert.IsFalse(_book.Cooldowns.Ready(Spell.SpectralShovel, Time.time), "every release starts the cooldown, even one that took nothing");
        }

        [UnityTest]
        public IEnumerator AimingAtARaisedCollider_PutsTheRingOnTheGround()
        {
            yield return Load();
            yield return StartNight();
            _book.AimOverride = null; // the real crosshair ray
            var motor = Object.FindFirstObjectByType<FirstPersonMotor>();
            var top = GameObject.Find("StairTop").transform.position;
            var feet = top + new Vector3(4f, 0.1f, 4f);
            motor.Teleport(feet, Quaternion.identity); // looking along +Z
            yield return null;
            var at = feet + Vector3.forward * 5f;
            Assert.IsTrue(UnityEngine.AI.NavMesh.SamplePosition(at, out var nav, 6f, UnityEngine.AI.NavMesh.AllAreas), "the lawn has NavMesh");
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.localScale = new Vector3(6f, 6f, 0.5f);
            wall.transform.position = new Vector3(at.x, nav.position.y + 3f, at.z);
            yield return new WaitForFixedUpdate();
            try
            {
                Assert.IsTrue(_book.BeginCharge(Spell.SpectralShovel), _book.WhyNot);
                yield return null;
                float eyeHeight = nav.position.y + 1f;
                Assert.Greater(_book.RingCentre.z, at.z - 1.5f, "the ray hit the raised wall");
                Assert.Less(_book.RingCentre.y, eyeHeight, "the ring is not lifted up the wall's face");
                Assert.AreEqual(nav.position.y, _book.RingCentre.y, 0.3f, "the ring sits at ground height");
                _book.Cancel();
            }
            finally { Object.Destroy(wall); }
        }

        [UnityTest]
        public IEnumerator NoAllocationWhileCharging()
        {
            yield return Load();
            yield return StartNight();
            Assert.IsTrue(_book.BeginCharge(Spell.SpectralShovel));
            // Let the marker pool and every lazy buffer grow first.
            for (int i = 0; i < 20; i++) _book.Tick(0.016f);
            yield return null;
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 120; i++) _book.Tick(0.016f);
            long grown = GC.GetAllocatedBytesForCurrentThread() - before;
            _book.Cancel();
            Assert.AreEqual(0L, grown, "charging allocates nothing per frame");
        }
    }
}
