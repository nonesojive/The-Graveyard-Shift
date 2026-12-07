using System;
using System.Collections;
using System.Collections.Generic;
using GraveyardShift.Core.Localization;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Powers;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Minions;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Powers;
using GraveyardShift.Gameplay.Progression;
using GraveyardShift.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// Raise Dead in the real scene (piece 2, Task 6): a cast on an undug grave raises the selected type, which climbs out
    /// of the pit, works for its duration and sinks away; the grave is left open and empty with no dig counted; the cap
    /// counts only working minions; no raising in overtime; clock-off clears it all; nightfall raises no crew; Q cycles
    /// only owned types. Every wait has its own timeout.
    /// </summary>
    public class RaiseDeadSceneTests
    {
        GameSession _s;
        Spellbook _book;
        RaiseDeadEffect _raise;
        MinionSpawner _spawner;
        NightController _night;

        [SetUp, TearDown]
        public void Clean()
        {
            InputGate.Blocked = false;
            var reset = typeof(LootPickup).GetMethod("ResetStatics", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            reset?.Invoke(null, null);
        }

        static IEnumerator Until(Func<bool> cond, float seconds, Func<string> what)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!cond())
            {
                if (Time.realtimeSinceStartup > end) Assert.Fail("timed out waiting for " + what());
                yield return null;
            }
        }

        static IEnumerator Wait(float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.deltaTime) yield return null;
        }

        /// <summary>Sets a stat to exactly <paramref name="value"/> with a modifier.</summary>
        void Set(StatId stat, float value) => _s.Stats.AddModifier(new StatModifier(stat, StatOp.Add, value - _s.Stats.Get(stat), _s));

        IEnumerator Load()
        {
            yield return ClockOffTests.LoadScene();
            _s = GameSession.Current;
            _book = Object.FindFirstObjectByType<Spellbook>();
            _raise = Object.FindFirstObjectByType<RaiseDeadEffect>();
            _spawner = Object.FindFirstObjectByType<MinionSpawner>();
            _night = Object.FindFirstObjectByType<NightController>();
            Assert.IsNotNull(_book, "the built scene has a Spellbook");
            Assert.IsNotNull(_raise, "and Raise Dead's effect on the player");
            Assert.AreSame(_raise, _book.EffectOf(Spell.RaiseDead), "registered with the Spellbook");
            Assert.AreSame(_spawner, _raise.Spawner, "wired to the scene's spawner");
        }

        /// <summary>Owns Raise Dead with a big pool and a long night, starts it and waits for the graves.</summary>
        IEnumerator StartNight()
        {
            Set(StatId.NightLength, _s.Stats.Get(StatId.NightLength) + 1000f);
            Set(StatId.RaiseDead, 1);
            Set(StatId.ManaMax, 1000);
            StationDistricts.Open("Upgrade_OpenOverflowRows", "Upgrade_OverflowRowsPlots", "Upgrade_OverflowRowsPlots_2"); // the yard has six plots (piece 4): a cluster needs a district
            _night.BeginNight();
            yield return _night.UntilNightReady();
            yield return Until(() => UndugCount() >= 6 && RaisedCrew.AllGravesSummoned(), 8f, () => "the graves to finish summoning in");
            Assert.AreEqual(1000f, _s.Mana.Current, 1e-3f, "a full pool");
        }

        static int UndugCount()
        {
            int n = 0;
            foreach (var g in Grave.All) if (RaiseDeadRules.Accepts(g)) n++;
            return n;
        }

        static Grave NearestUndug(Vector3 to)
        {
            Grave best = null;
            float bestD = float.MaxValue;
            foreach (var g in Grave.All)
            {
                if (!RaiseDeadRules.Accepts(g)) continue;
                float d = Flat(g.transform.position, to);
                if (d < bestD) { bestD = d; best = g; }
            }
            Assert.IsNotNull(best, "an undug grave");
            return best;
        }

        static float Flat(Vector3 a, Vector3 b) { a.y = b.y; return (a - b).magnitude; }

        /// <summary>A tap on one grave: the tap ring takes just that grave, which plays on release.</summary>
        MinionBrain RaiseFrom(Grave g)
        {
            _book.Cooldowns.Reset();
            _book.AimOverride = g.transform.position;
            int before = _spawner.Active.Count;
            Assert.IsTrue(_book.BeginCharge(Spell.RaiseDead), "charge begins: " + _book.WhyNot);
            _book.Release();
            Assert.AreEqual(before + 1, _spawner.Active.Count, "one minion rose: " + _book.WhyNot);
            return _spawner.Active[_spawner.Active.Count - 1];
        }

        static LootDef Bones()
        {
#if UNITY_EDITOR
            var def = UnityEditor.AssetDatabase.LoadAssetAtPath<LootDef>("Assets/_Game/Data/Loot/Loot_Bones.asset");
            Assert.IsNotNull(def);
            return def;
#else
            Assert.Ignore("needs the editor's AssetDatabase");
            return null;
#endif
        }

        static LootPickup Lie(Vector3 at)
        {
            var p = LootPickup.SpawnBuried(new LootItem(Bones()), at, Quaternion.identity);
            p.Unbury();
            return p;
        }

        [UnityTest]
        public IEnumerator RaiseAHauler_ItClimbsOut_HaulsAndSinksAfterItsDuration()
        {
            yield return Load();
            yield return StartNight();
            const float duration = 25f;
            Set(StatId.RaiseDuration, duration);
            int opened = 0;
            void Dug(Grave _) => opened++;
            Grave.Opened += Dug;
            var offDuty = new List<MinionBrain>();
            void Off(MinionBrain b) => offDuty.Add(b);
            MinionBrain.WentOffDuty += Off;
            int deposited = 0;
            CarryStack head = null;
            void Paid(Core.Economy.ResourceSet _, int n, CarryStack who) { if (who != null && who == head) deposited += n; }
            Portal.Deposited += Paid;
            try
            {
                var field = Portal.Active.BaseCentre + new Vector3(0f, 0f, -10f);
                var g = NearestUndug(field);
                float mana0 = _s.Mana.Current;
                var hauler = RaiseFrom(g);
                head = hauler.GetComponent<CarryStack>();

                Assert.AreEqual(MinionRole.Hauler, hauler.Role, "Raise Dead starts on the Zombie Hauler");
                Assert.AreEqual(mana0 - PowerLevers.Cost(_s.Stats, Spell.RaiseDead), _s.Mana.Current, 1e-3f, "paid for the grave");
                Assert.AreEqual(GraveState.Empty, g.State, "the grave is used up");
                Assert.IsFalse(g.IsDiggable, "and can't be dug again tonight");
                Assert.IsFalse(RaiseDeadRules.Accepts(g), "or raised again");
                Assert.AreEqual(1, _raise.Climbing, "it climbs out");
                Assert.Less(hauler.transform.position.y, g.transform.position.y - 0.2f, "from the pit floor");
                Assert.AreEqual(1, _spawner.RaisedWorking);

                yield return Until(() => _raise.Climbing == 0, 4f, () => "the climb-out");
                var agent = hauler.GetComponent<NavMeshAgent>();
                Assert.IsTrue(agent.enabled && agent.isOnNavMesh, "stepped out onto the NavMesh beside the grave");
                Assert.Less(Flat(hauler.transform.position, g.transform.position), 3.5f, "beside its grave");

                // It hauls: two bones 10 m south of the portal go in.
                for (int i = 0; i < 2; i++) Lie(field + new Vector3(i * 0.6f - 0.3f, 0f, 0f));
                yield return Until(() => deposited >= 2, 30f, () => $"the hauler to bring both bones in ({deposited}, carrying {head.Count}, left {hauler.DurationLeft:0.0} s)");
                Assert.IsFalse(hauler.ClockedOut, "still on duty while its time lasts");

                // Its time runs out: it sinks away and leaves the cap at once.
                yield return Until(() => hauler.ClockedOut, duration + 10f, () => "its duration to end (left " + hauler.DurationLeft + ")");
                Assert.AreEqual(0, _spawner.RaisedWorking, "out of the cap the moment its time is up");
                yield return Until(() => hauler.IsOffDuty, 20f, () => "it to go off duty");
                CollectionAssert.Contains(offDuty, hauler, "WentOffDuty fired");
                Assert.IsNotNull(hauler.GetComponent<GraveSummon>(), "with the graves' green banish");
                yield return Until(() => !hauler.gameObject.activeSelf, 4f, () => "it to sink away");

                // The grave stayed open and empty: no loot of its own, and no dig counted.
                Assert.AreEqual(GraveState.Empty, g.State);
                foreach (var p in LootPickup.Loose)
                    Assert.Greater(Flat(p.transform.position, g.transform.position), 1.2f, "nothing lies in the raised grave");
                Assert.AreEqual(0, opened, "no Opened event");
                _night.EndNight();
                yield return null;
                Assert.AreEqual(0, _night.LastReport.GravesOpened, "the report counts no dig");
            }
            finally
            {
                Grave.Opened -= Dug;
                MinionBrain.WentOffDuty -= Off;
                Portal.Deposited -= Paid;
            }
        }

        [UnityTest]
        public IEnumerator UntilClockOff_KeepsThemToTheStairs()
        {
            yield return Load();
            yield return StartNight();
            Set(StatId.RaiseDuration, 1f);
            Set(StatId.RaiseUntilClockOff, 1f);
            var m = RaiseFrom(NearestUndug(Portal.Active.BaseCentre));
            Assert.IsTrue(float.IsPositiveInfinity(m.DurationLeft), "no duration timer");
            yield return Wait(5f);
            Assert.IsFalse(m.ClockedOut, "still working long after the 1 s duration");
            Assert.AreEqual(1, _spawner.RaisedWorking);

            // Overtime: a hauler keeps hauling (its rules are unchanged).
            _s.Clock.Tick(_s.Clock.Remaining + 0.01f);
            Assert.AreEqual(NightPhase.Overtime, _s.Clock.Phase);
            yield return Wait(1f);
            Assert.IsFalse(m.ClockedOut, "a hauler works through overtime");

            _night.EndNight();
            yield return null;
            Assert.IsTrue(m == null, "clock-off despawns it");
            Assert.AreEqual(0, _spawner.Active.Count);
        }

        [UnityTest]
        public IEnumerator RaiseStrength_SpeedsWalkAndWork()
        {
            yield return Load();
            yield return StartNight();
            Set(StatId.RaiseDiggers, 1f);
            Set(StatId.RaiseStrength, 1.5f);
            Assert.AreEqual(MinionRole.Digger, _book.CycleMinionType());
            var digger = RaiseFrom(NearestUndug(Portal.Active.BaseCentre));
            Assert.AreEqual(MinionRole.Digger, digger.Role);
            Assert.AreEqual(1.5f, digger.Strength, 1e-4f);
            yield return Until(() => _raise.Climbing == 0, 4f, () => "the climb-out");
            var agent = digger.GetComponent<NavMeshAgent>();
            Assert.AreEqual(_s.Stats.Get(StatId.MinionMoveSpeed) * 1.5f, agent.speed, 1e-3f, "walks 1.5x");

            // Work: measure the dig rate once it is at a grave.
            yield return Until(() => digger.WorkTarget is Grave, 30f, () => "the digger to start digging");
            var grave = (Grave)digger.WorkTarget;
            yield return null;
            float p0 = grave.Progress, t0 = Time.time;
            yield return Wait(1.0f);
            Assert.IsTrue(ReferenceEquals(digger.WorkTarget, grave), "still digging the same grave");
            float rate = (grave.Progress - p0) / (Time.time - t0) * grave.Type.digTime;
            float expected = _s.Stats.Get(StatId.MinionDigSpeed) * 1.5f;
            Assert.AreEqual(expected, rate, expected * 0.15f, "digs 1.5x");
        }

        [UnityTest]
        public IEnumerator CapCountsOnlyWorkingMinions_AndOvertimeRefuses()
        {
            yield return Load();
            yield return StartNight();
            Set(StatId.RaiseCap, 2f);
            Set(StatId.RaiseMaxTargets, 4f);
            Set(StatId.RaiseRange, 10f);
            // Aim at the grave with the most undug neighbours in the full ring.
            float range = PowerLevers.Range(_s.Stats, Spell.RaiseDead);
            Vector3 centre = default;
            int best = -1;
            foreach (var g in Grave.All)
            {
                if (!RaiseDeadRules.Accepts(g)) continue;
                int n = 0;
                foreach (var o in Grave.All) if (RaiseDeadRules.Accepts(o) && Flat(o.transform.position, g.transform.position) <= range) n++;
                if (n > best) { best = n; centre = g.transform.position; }
            }
            Assert.GreaterOrEqual(best, 4, "a cluster of undug graves");
            _book.AimOverride = centre;
            Assert.AreEqual(2, _raise.CapRoom(Spell.RaiseDead));
            Assert.AreEqual(int.MaxValue, _raise.CapRoom(Spell.SpectralShovel), "the cap is Raise Dead's only");

            Assert.IsTrue(_book.BeginCharge(Spell.RaiseDead), _book.WhyNot);
            yield return Until(() => _book.ChargeFraction >= 1f, 6f, () => "full charge");
            yield return null;
            Assert.AreEqual(2, _book.PreviewTargets.Count, "the preview stops at the cap");
            _book.Release();
            Assert.AreEqual(Spellbook.WhyCap, _book.WhyNot, "cut short by the cap");
            Assert.AreEqual(2, _book.WhyTaken);
            yield return Until(() => _book.QueuedCount == 0, 4f, () => "the queue to drain");
            Assert.AreEqual(2, _spawner.Active.Count);
            Assert.AreEqual(2, _spawner.RaisedWorking);
            Assert.AreEqual(0, _raise.CapRoom(Spell.RaiseDead));

            // Full: the charge is refused for the cap.
            _book.Cooldowns.Reset();
            _book.AimOverride = NearestUndug(centre).transform.position;
            Assert.IsFalse(_book.BeginCharge(Spell.RaiseDead), "no charge at the cap");
            Assert.AreEqual(Spellbook.WhyCap, _book.WhyNot);
            Assert.AreEqual(2, _spawner.Active.Count);

            // One's time is up: its place frees at once, while it still sinks away.
            var first = _spawner.Active[0];
            first.EndDuration();
            Assert.AreEqual(1, _spawner.RaisedWorking);
            Assert.AreEqual(1, _raise.CapRoom(Spell.RaiseDead));
            var third = RaiseFrom(NearestUndug(centre));
            Assert.IsNotNull(third);
            Assert.AreEqual(2, _spawner.RaisedWorking);

            // Overtime: no raising.
            _s.Clock.Tick(_s.Clock.Remaining + 0.01f);
            Assert.AreEqual(NightPhase.Overtime, _s.Clock.Phase);
            _book.Cooldowns.Reset();
            Assert.IsFalse(_book.BeginCharge(Spell.RaiseDead));
            Assert.AreEqual(Spellbook.WhyOvertime, _book.WhyNot);
        }

        [UnityTest]
        public IEnumerator ClockOffMidCast_ClearsEverything()
        {
            yield return Load();
            yield return StartNight();
            Set(StatId.RaiseCap, 6f);
            Set(StatId.RaiseMaxTargets, 4f);
            Set(StatId.RaiseRange, 10f);
            var centre = NearestUndug(Portal.Active.BaseCentre).transform.position;
            _book.AimOverride = centre;
            Assert.IsTrue(_book.BeginCharge(Spell.RaiseDead), _book.WhyNot);
            yield return Until(() => _book.ChargeFraction >= 1f, 6f, () => "full charge");
            yield return null;
            Assert.GreaterOrEqual(_book.PreviewTargets.Count, 2, "several graves in the ring");
            _book.Release();
            Assert.AreEqual(1, _spawner.Active.Count, "the first rises at once");
            Assert.Greater(_book.QueuedCount, 0, "the rest wait their turn");
            Assert.AreEqual(1, _raise.Climbing);

            _night.EndNight();
            Assert.AreEqual(0, _spawner.Active.Count, "the raised are despawned");
            Assert.AreEqual(0, _raise.Climbing, "the climb-out is dropped");
            Assert.AreEqual(0, _raise.GlowsShowing, "the pit glow is gone");
            yield return null;
            Assert.AreEqual(0, _book.QueuedCount, "the queued graves are dropped");
            Assert.IsFalse(_book.IsCharging);
            yield return Wait(1f);
            Assert.AreEqual(0, _spawner.Active.Count, "nothing more rose");
            Assert.AreEqual(0, Object.FindObjectsByType<MinionBrain>(FindObjectsSortMode.None).Length, "no minion left in the scene");
            Assert.IsNull(GameObject.Find("RaisePitGlow"), "no pit glow left");
        }

        [UnityTest]
        public IEnumerator NoNightlyCrewAtNightfall()
        {
            yield return Load();
            foreach (var role in MinionJobs.All) Set(MinionJobs.CountStat(role), 3f);
            yield return StartNight();
            yield return Wait(0.5f);
            Assert.AreEqual(0, _spawner.Active.Count, "nightfall raises nobody");
            Assert.AreEqual(0, Object.FindObjectsByType<MinionBrain>(FindObjectsSortMode.None).Length, "no minion in the scene");

            // A second nightfall too.
            _night.EndNight();
            yield return null;
            _night.ContinueToDay();
            yield return null;
            Assert.AreEqual(NightPhase.Day, _s.Clock.Phase);
            _night.BeginNight();
            yield return _night.UntilNightReady();
            yield return Wait(0.5f);
            Assert.AreEqual(0, Object.FindObjectsByType<MinionBrain>(FindObjectsSortMode.None).Length, "still none");
        }

        /// <summary>
        /// Final review I3 (2026-12-05): a raised minion's spot must reach the portal. The nearest NavMesh to a few graves is
        /// a cut-off pocket (behind the dais, beside the furnace: the pinned yard graves at (6.6, 10) and (9.9, 14) sit
        /// 0.05 m outside the furnace's grown box), where a minion would stand for its whole duration and hold a cap place.
        /// With every plot open (the full game, everything bought, the smelter and bench built), a minion is raised through
        /// <see cref="MinionSpawner.Raise"/> from every grave in the built scene, and each one stands with a complete NavMesh
        /// path to the portal's deposit point.
        /// </summary>
        [UnityTest]
        public IEnumerator RaiseFromEveryGrave_EveryMinionHasAPathToThePortal()
        {
            var edition = Edition.Current;
            Edition.Current = EditionKind.Full; // the whole map (before the scene loads: GameSession picks its cap in Awake)
            try
            {
                yield return Load();
                LateGameSetup.BuyEverything(_s); // every district open, every plot, the smelter and the bench built
                LateGameSetup.LongNight(_s);
                yield return null;
                _night.BeginNight();
                yield return _night.UntilNightReady();
                int allGraves = Object.FindObjectsByType<Grave>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Length;
                yield return Until(() => Grave.All.Count >= allGraves && UndugCount() >= allGraves, 20f,
                    () => $"every grave to arrive ({Grave.All.Count} of {allGraves}, {UndugCount()} raisable)");
                Assert.Greater(allGraves, 60, "graves across the open districts");
                Assert.IsTrue(NavMesh.SamplePosition(Portal.Active.transform.position, out var deposit, 4f, NavMesh.AllAreas), "NavMesh at the deposit point");

                var path = new NavMeshPath();
                var graves = new List<Grave>(Grave.All);
                var failures = new List<string>();
                int raised = 0;
                foreach (var g in graves)
                {
                    var at = g.transform.position;
                    bool can = _spawner.CanRaiseFrom(g);
                    var m = _spawner.Raise(MinionRole.Hauler, g);
                    if (m == null) { failures.Add($"{g.name} at {at}: refused (no spot beside it reaches the portal; CanRaiseFrom {can})"); continue; }
                    raised++;
                    Assert.IsTrue(can, $"{g.name}: CanRaiseFrom agrees with Raise");
                    NavMesh.CalculatePath(m.transform.position, deposit.position, NavMesh.AllAreas, path);
                    if (path.status != NavMeshPathStatus.PathComplete)
                        failures.Add($"{g.name} at {at}: the minion stands at {m.transform.position}, cut off from the portal ({path.status})");
                }
                Assert.IsEmpty(failures, $"{failures.Count} of {graves.Count} graves:\n" + string.Join("\n", failures));
                Assert.AreEqual(graves.Count, raised, "a minion rose from every grave");
                _night.EndNight();
            }
            finally { Edition.Current = edition; }
        }

        [UnityTest]
        public IEnumerator QCyclesOnlyOwnedTypes()
        {
            yield return Load();
            var hud = Object.FindFirstObjectByType<GreyboxHud>();
            Assert.IsNotNull(hud);
            Assert.IsNull(hud.RaiseTypeLine(), "no label before Raise Dead is bought");
            Assert.AreEqual(MinionRole.Hauler, _book.SelectedType, "every run starts on the Hauler");
            Assert.AreEqual(MinionRole.Hauler, _book.CycleMinionType(), "with nothing else owned, Q stays on it");

            Set(StatId.RaiseDead, 1f);
            Assert.AreEqual(Loc.Get("minion.type.hauler"), hud.RaiseTypeLine());
            Set(StatId.RaiseMiners, 1f);
            Set(StatId.RaiseInterns, 1f);
            var changed = new List<MinionRole>();
            _book.MinionTypeChanged += changed.Add;
            Assert.AreEqual(MinionRole.Miner, _book.CycleMinionType(), "skips the unowned Digger and Logger");
            Assert.AreEqual(MinionRole.Miner, _book.SelectedType);
            var line = hud.RaiseTypeLine();
            Assert.AreEqual(Loc.Get("minion.type.miner"), line, "the HUD names the selected type");
            Assert.AreSame(line, hud.RaiseTypeLine(), "cached while nothing changes");
            Assert.AreEqual(MinionRole.Intern, _book.CycleMinionType());
            Assert.AreEqual(MinionRole.Hauler, _book.CycleMinionType(), "wraps back to the Hauler");
            CollectionAssert.AreEqual(new[] { MinionRole.Miner, MinionRole.Intern, MinionRole.Hauler }, changed);

            // A type the run no longer owns (an older save) falls back to the Hauler.
            Assert.AreEqual(MinionRole.Miner, _book.CycleMinionType());
            _s.Stats.AddModifier(new StatModifier(StatId.RaiseMiners, StatOp.Add, -1f, _s));
            Assert.AreEqual(MinionRole.Hauler, _book.SelectedType);
            Assert.AreEqual(Loc.Get("minion.type.hauler"), hud.RaiseTypeLine());
            Assert.AreEqual(MinionRole.Intern, _book.CycleMinionType(), "and Q goes on from there");
        }
    }
}
