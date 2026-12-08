using System;
using System.Collections;
using System.Collections.Generic;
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
using Object = UnityEngine.Object;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The three spectral tools in the real scene (piece 2, Task 5): each ghost tool works only its own kind, at
    /// Strength x Speed, claims its target for the whole job, leaves the loot where it falls, is cleared at clock-off,
    /// is pooled, and adds no light. Every wait has its own timeout.
    /// </summary>
    public class SpectralToolSceneTests
    {
        GameSession _s;
        Spellbook _book;
        PlayerVerbs _verbs;
        SpectralToolRig _rig;
        NightController _night;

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

        static float Flat(Vector3 a, Vector3 b) { a.y = b.y; return (a - b).magnitude; }

        /// <summary>
        /// A long night with every spectral tool owned and out of the way of the rules under test: lots of mana, a big
        /// ring count, short cooldowns, grave tier 2 (so plain graves with stone headstones exist), and every grave summoned in.
        /// </summary>
        IEnumerator StartNight(int maxTargets = 20)
        {
            yield return ClockOffTests.LoadScene();
            _s = GameSession.Current;
            _book = Object.FindFirstObjectByType<Spellbook>();
            _verbs = Object.FindFirstObjectByType<PlayerVerbs>();
            _rig = Object.FindFirstObjectByType<SpectralToolRig>();
            _night = Object.FindFirstObjectByType<NightController>();
            Assert.IsNotNull(_book, "the built scene has a Spellbook");
            Assert.IsNotNull(_rig, "the built scene has the spectral tool rig (rebuild the scene)");
            LateGameSetup.LongNight(_s);
            void Add(StatId id, float v) => _s.Stats.AddModifier(new StatModifier(id, StatOp.Add, v, _s));
            Add(StatId.ManaMax, 2000f);
            // The yard is six Shallow graves since piece 4 (GraveTier is retired): Potter's Field, its graves lifted by Older Dead, holds the plain ones.
            StationDistricts.Open("Upgrade_OpenPottersField", "Upgrade_PottersFieldPlots", "Upgrade_PottersFieldOlderDead");
            Add(StatId.ShovelOwned, 1); Add(StatId.AxeOwned, 1); Add(StatId.PickOwned, 1);
            Add(StatId.ShovelMaxTargets, maxTargets); Add(StatId.AxeMaxTargets, maxTargets); Add(StatId.PickMaxTargets, maxTargets);
            Add(StatId.ToolTier, 1); Add(StatId.AxeTier, 1); Add(StatId.PickTier, 1);
            Add(StatId.ShovelCooldown, -1.45f); Add(StatId.AxeCooldown, -1.45f); Add(StatId.PickCooldown, -1.45f);
            // Own the tools in the Day: the pool warms over the next frames, before any cast.
            yield return Until(() => _rig.PoolShortfall == 0, 15f, "the ghost tool pool to warm");
            _night.BeginNight();
            yield return _night.UntilNightReady();
            yield return UntilSummoned();
        }

        static IEnumerator UntilSummoned()
        {
            float waveEnds = Time.time + 1.8f;
            for (float giveUp = Time.realtimeSinceStartup + 10f; Time.realtimeSinceStartup < giveUp;)
            {
                bool all = Grave.All.Count > 0 && Time.time >= waveEnds;
                foreach (var g in Grave.All) all &= g != null && g.IsDiggable;
                if (all) break;
                yield return null;
            }
            Assert.Greater(Grave.All.Count, 0, "the yard has graves");
        }

        static Grave FirstDiggable()
        {
            foreach (var g in Grave.All) if (g != null && g.IsDiggable && g.ClaimedBy == null) return g;
            Assert.Fail("no diggable grave");
            return null;
        }

        /// <summary>A breakable of our own (a tree or an ore vein) with a collider, on the ground at <paramref name="at"/>, dropping what a yard tree drops.</summary>
        Breakable MakeBreakable(string name, WorkKind kind, Vector3 at, float work)
        {
            LootDef[] drops = null;
            foreach (var b in WorkRegistry.Breakables)
                if (b != null && b.Drops != null && b.Drops.Count > 0 && b.name.IndexOf("Test", StringComparison.Ordinal) < 0)
                {
                    drops = new LootDef[b.Drops.Count];
                    for (int i = 0; i < drops.Length; i++) drops[i] = b.Drops[i];
                    break;
                }
            Assert.IsNotNull(drops, "a scene breakable to borrow drops from");
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "Test " + name;
            go.transform.position = at + Vector3.up * 0.5f;
            var br = go.AddComponent<Breakable>();
            br.Configure(name, kind, work, drops);
            return br;
        }

        IEnumerator Cast(Spell spell, Vector3 centre, bool full)
        {
            _verbs.Select(SpectralToolRules.ToolOf(spell));
            Assert.AreEqual(SpectralToolRules.ToolOf(spell), _verbs.Equipped);
            _book.AimOverride = centre;
            yield return Until(() => _book.Cooldowns.Ready(spell, Time.time), 4f, "the cooldown");
            Assert.IsTrue(_book.BeginCharge(spell), "charge begins: " + _book.WhyNot);
            if (full) yield return Until(() => _book.ChargeFraction >= 1f, 6f, "full charge");
            else yield return null;
            _book.Release();
            yield return Until(() => _book.QueuedCount == 0, 8f, "the cast to play out");
            yield return null;
        }

        List<GhostTool> Busy(Spell spell)
        {
            var list = new List<GhostTool>();
            foreach (var t in _rig.Tools) if (t.IsBusy && t.Spell == spell) list.Add(t);
            return list;
        }

        static bool Has(List<GhostTool> list, IWorkTarget target)
        {
            foreach (var t in list) if (ReferenceEquals(t.Target, target)) return true;
            return false;
        }

        // ───────────────────────────── tests ─────────────────────────────

        [UnityTest]
        public IEnumerator EachToolWorksOnlyItsKind()
        {
            yield return StartNight();
            var grave = FirstDiggable();
            var at = grave.transform.position;
            var tree = MakeBreakable("tree", WorkKind.Wood, at + new Vector3(1.6f, 0f, 0.4f), 30f);
            var ore = MakeBreakable("ore", WorkKind.Metal, at + new Vector3(-1.6f, 0f, 0.4f), 30f);
            yield return null;

            yield return Cast(Spell.SpectralShovel, at, true);
            var shovels = Busy(Spell.SpectralShovel);
            Assert.IsTrue(Has(shovels, grave), "the shovel takes the grave");
            Assert.IsFalse(Has(shovels, tree) || Has(shovels, ore), "the shovel leaves the tree and the ore");
            foreach (var t in shovels) Assert.IsInstanceOf<Grave>(t.Target, "the shovel works graves only");

            yield return Cast(Spell.SpectralAxe, at, true);
            var axes = Busy(Spell.SpectralAxe);
            Assert.IsTrue(Has(axes, tree), "the axe takes the tree");
            Assert.IsFalse(Has(axes, ore), "the axe leaves the ore");
            foreach (var t in axes) { Assert.IsInstanceOf<Breakable>(t.Target); Assert.AreEqual(WorkKind.Wood, t.Target.Kind, "the axe works wood only"); }

            yield return Cast(Spell.SpectralPick, at, true);
            var picks = Busy(Spell.SpectralPick);
            Assert.IsTrue(Has(picks, ore), "the pick takes the ore");
            Assert.IsFalse(Has(picks, tree), "the pick leaves the tree");
            foreach (var t in picks) { Assert.IsInstanceOf<Breakable>(t.Target); Assert.AreEqual(WorkKind.Metal, t.Target.Kind, "the pick works metal only"); }

            // Claims: every target is held by its own ghost tool, none by another kind's.
            foreach (var t in _rig.Tools) if (t.IsBusy) Assert.AreSame(t, ClaimOf(t.Target), "the ghost tool holds its target's claim");
        }

        static object ClaimOf(IWorkTarget t) => t is Grave g ? g.ClaimedBy : t is Breakable b ? b.ClaimedBy : null;

        [UnityTest]
        public IEnumerator WorkRateIsStrengthTimesSpeed()
        {
            yield return StartNight();
            var grave = FirstDiggable();
            Assert.AreEqual(GraveState.Untouched, grave.State);
            float dig = grave.Type.digTime;
            // Strength 0.5 x Speed 1.5 -> a rate of digTime / 4, so the job takes four seconds of work.
            float speed = 1.5f, rate = dig / 4f;
            _s.Stats.AddModifier(new StatModifier(StatId.ShovelSpeed, StatOp.Add, speed - 1f, _s));
            _s.Stats.AddModifier(new StatModifier(StatId.ShovelStrength, StatOp.Add, rate / speed - 1f, _s));
            float expected = dig / (_s.Stats.Get(StatId.ShovelStrength) * _s.Stats.Get(StatId.ShovelSpeed));
            Assert.AreEqual(PowerLevers.WorkPerSecond(_s.Stats, Spell.SpectralShovel), rate, 1e-3f);

            yield return Cast(Spell.SpectralShovel, grave.transform.position, false);
            var ghosts = Busy(Spell.SpectralShovel);
            Assert.AreEqual(1, ghosts.Count, "a tap ring takes the one grave");
            var ghost = ghosts[0];
            Assert.AreSame(grave, ghost.Target);
            yield return Until(() => ghost.Current == GhostTool.Phase.Work, 6f, "the ghost shovel to start digging");
            float started = ghost.WorkStartedAt;
            yield return Until(() => grave.State == GraveState.Empty, expected * 3f + 4f, "the grave to be dug out");
            float took = Time.time - started;
            Assert.AreEqual(expected, took, expected * 0.1f, $"work / (Strength x Speed): expected {expected:0.00}s, took {took:0.00}s");
            Assert.IsNull(grave.ClaimedBy, "the claim is released when the job finishes");
            yield return Until(() => !ghost.IsBusy, 6f, "the ghost shovel to fade back into the pool");
        }

        [UnityTest]
        public IEnumerator LootStaysWhereItFalls()
        {
            yield return StartNight();
            var grave = FirstDiggable();
            var at = grave.transform.position;
            // Quick work: the grave and a tree open in about a second of work.
            _s.Stats.AddModifier(new StatModifier(StatId.ShovelStrength, StatOp.Add, 20f, _s));
            _s.Stats.AddModifier(new StatModifier(StatId.AxeStrength, StatOp.Add, 20f, _s));
            var tree = MakeBreakable("tree", WorkKind.Wood, at + new Vector3(1.8f, 0f, 1.2f), 2f);
            yield return null;
            int carried0 = _verbs.GetComponent<CarryStack>().Count;
            yield return Cast(Spell.SpectralShovel, at, false);
            yield return Cast(Spell.SpectralAxe, tree.transform.position, false);
            yield return Until(() => grave.State == GraveState.Empty && tree.Broken, 12f, "the grave and the tree to be finished");
            yield return Until(() => NearLoot(at, 3.5f) > 0 && NearLoot(tree.transform.position, 3.5f) > 0, 6f, "the loot to land");
            // Let it all land and settle (the same loot count, all resting, for a second), then it must not move.
            int lastCount = -1; float stableSince = Time.time;
            yield return Until(() =>
            {
                int c = LootPickup.Loose.Count;
                if (c != lastCount || !AllResting()) { lastCount = c; stableSince = Time.time; }
                return Time.time - stableSince >= 1f;
            }, 15f, "the loot to land and come to rest");
            var before = SnapshotLoot();
            float end = Time.time + 1.5f;
            while (Time.time < end) yield return null;
            var after = SnapshotLoot();
            Assert.AreEqual(before.Count, after.Count, "no loot was picked up or added");
            for (int i = 0; i < before.Count; i++)
                Assert.AreEqual(0f, (before[i] - after[i]).magnitude, 0.02f, "loot #" + i + " stayed where it fell");
            Assert.AreEqual(carried0, _verbs.GetComponent<CarryStack>().Count, "a ghost tool does not hand the player the loot");
        }

        static int NearLoot(Vector3 p, float r)
        {
            int n = 0;
            foreach (var l in LootPickup.Loose) if (l != null && Flat(l.transform.position, p) <= r) n++;
            return n;
        }

        static bool AllResting()
        {
            foreach (var l in LootPickup.Loose) if (l != null && !l.IsCollectable) return false;
            return true;
        }

        static List<Vector3> SnapshotLoot()
        {
            var list = new List<Vector3>();
            foreach (var l in LootPickup.Loose) if (l != null) list.Add(l.transform.position);
            return list;
        }

        [UnityTest]
        public IEnumerator ClaimedTargetsAreNotTaken()
        {
            yield return StartNight();
            var grave = FirstDiggable();
            var at = grave.transform.position;
            var minion = new object();
            grave.ClaimedBy = minion;
            Assert.IsFalse(SpectralToolRules.Accepts(Spell.SpectralShovel, grave), "a grave a minion has claimed is not accepted");
            yield return Cast(Spell.SpectralShovel, at, false);
            Assert.IsFalse(Has(Busy(Spell.SpectralShovel), grave), "the cast leaves the claimed grave");
            Assert.AreSame(minion, grave.ClaimedBy, "and does not take its claim over");

            var tree = MakeBreakable("tree", WorkKind.Wood, at + new Vector3(1.4f, 0f, 0f), 30f);
            tree.ClaimedBy = minion;
            Assert.IsFalse(SpectralToolRules.Accepts(Spell.SpectralAxe, tree), "a claimed tree is not accepted");
            yield return Cast(Spell.SpectralAxe, tree.transform.position, false);
            Assert.IsFalse(Has(Busy(Spell.SpectralAxe), tree));
            Assert.AreSame(minion, tree.ClaimedBy);

            // Once a ghost tool holds a target nobody else (a second cast included) takes it.
            grave.ClaimedBy = null;
            yield return Cast(Spell.SpectralShovel, at, false);
            var ghosts = Busy(Spell.SpectralShovel);
            Assert.IsTrue(Has(ghosts, grave), "released, the grave is taken");
            Assert.IsFalse(SpectralToolRules.Accepts(Spell.SpectralShovel, grave), "a grave a ghost tool holds is not accepted again");
            int n = ghosts.Count;
            yield return Cast(Spell.SpectralShovel, at, false);
            Assert.AreEqual(n, Busy(Spell.SpectralShovel).Count, "a second cast does not send a second ghost tool at the same grave");
        }

        [UnityTest]
        public IEnumerator HeadstoneOnAGrave_PickTakesTheStone_ShovelTakesTheGrave()
        {
            yield return StartNight();
            Grave grave = null;
            foreach (var g in Grave.All)
                if (g != null && g.IsDiggable && g.Marker != null && g.Marker.Kind == WorkKind.Metal && g.Marker.IsWorkable) { grave = g; break; }
            Assert.IsNotNull(grave, "a plain grave with a stone headstone (grave tier 2)");
            var stone = grave.Marker;
            var at = grave.transform.position;
            Assert.IsTrue(SpectralToolRules.Accepts(Spell.SpectralPick, stone), "the pick accepts a stone headstone");
            Assert.IsFalse(SpectralToolRules.Accepts(Spell.SpectralPick, grave), "the pick does not accept the grave");
            Assert.IsFalse(SpectralToolRules.Accepts(Spell.SpectralShovel, stone), "the shovel does not accept the stone");
            Assert.IsFalse(SpectralToolRules.Accepts(Spell.SpectralAxe, stone), "the axe does not accept a stone");

            yield return Cast(Spell.SpectralPick, at, true);
            var picks = Busy(Spell.SpectralPick);
            Assert.IsTrue(Has(picks, stone), "the pick takes the headstone");
            Assert.IsFalse(Has(picks, grave), "the pick leaves the grave under it");

            yield return Cast(Spell.SpectralShovel, at, true);
            var shovels = Busy(Spell.SpectralShovel);
            Assert.IsTrue(Has(shovels, grave), "the shovel takes the grave");
            Assert.IsFalse(Has(shovels, stone), "the shovel leaves the stone");
            Assert.IsInstanceOf<GhostTool>(ClaimOf(stone), "the stone is held by a ghost tool");
            Assert.AreEqual(Spell.SpectralPick, ((GhostTool)ClaimOf(stone)).Spell, "and by the pick");
            Assert.AreEqual(Spell.SpectralShovel, ((GhostTool)ClaimOf(grave)).Spell, "while the grave is held by the shovel");
        }

        [UnityTest]
        public IEnumerator ClockOffClearsGhostTools()
        {
            yield return StartNight();
            var grave = FirstDiggable();
            var at = grave.transform.position;
            var tree = MakeBreakable("tree", WorkKind.Wood, at + new Vector3(1.6f, 0f, 0f), 60f);
            yield return null;
            yield return Cast(Spell.SpectralShovel, at, false);
            yield return Cast(Spell.SpectralAxe, tree.transform.position, false);
            Assert.GreaterOrEqual(_rig.ActiveCount, 2, "a ghost shovel and a ghost axe are out");
            Assert.AreSame(Busy(Spell.SpectralAxe)[0], tree.ClaimedBy, "the ghost axe holds the tree");

            _night.EndNight();
            Assert.AreNotEqual(NightPhase.Running, _s.Clock.Phase);
            Assert.AreEqual(0, _rig.ActiveCount, "clock-off clears every ghost tool at once");
            Assert.IsNull(tree.ClaimedBy, "and releases its claim");
            foreach (var t in _rig.Tools) Assert.IsFalse(t.gameObject.activeSelf, "a cleared ghost tool is back in the pool, hidden");
            yield return null;
            Assert.AreEqual(0, _rig.ActiveCount);
        }

        [UnityTest]
        public IEnumerator GoneTargetMidJob_FadesOutAndGoesBackToThePool_NoRefund()
        {
            yield return StartNight();
            var at = FirstDiggable().transform.position;
            var tree = MakeBreakable("tree", WorkKind.Wood, at + new Vector3(1.6f, 0f, 0f), 60f);
            yield return null;
            float mana0 = _s.Mana.Current;
            float cost = PowerLevers.Cost(_s.Stats, Spell.SpectralAxe);
            yield return Cast(Spell.SpectralAxe, tree.transform.position, false);
            var ghost = Busy(Spell.SpectralAxe)[0];
            Assert.AreSame(tree, ghost.Target);
            yield return Until(() => ghost.Current == GhostTool.Phase.Work, 6f, "the ghost axe to start chopping");
            Object.Destroy(tree.gameObject);
            yield return Until(() => !ghost.IsBusy, 6f, "the ghost axe to fade out");
            Assert.AreEqual(GhostTool.Phase.Idle, ghost.Current);
            Assert.GreaterOrEqual(mana0 - _s.Mana.Current, cost - 0.01f, "no refund");
        }

        [UnityTest]
        public IEnumerator CastWithinTheCap_NeverGrowsThePoolDuringTheNight()
        {
            yield return StartNight();
            // The warm-up ran before the night was ready: every owned kind has a ghost for each of its max targets.
            Assert.AreEqual(0, _rig.PoolShortfall, "the pool is warm");
            foreach (var spell in new[] { Spell.SpectralShovel, Spell.SpectralAxe, Spell.SpectralPick })
            {
                int n = 0;
                foreach (var t in _rig.Tools) if (t.Spell == spell) n++;
                Assert.AreEqual(PowerLevers.MaxTargets(_s.Stats, spell) * SpectralToolRig.PoolPerTarget, n, spell + ": two ghost tools per max target");
            }
            int pool0 = _rig.PoolSize;
            var made = new List<GhostTool>(_rig.Tools);
            var at = FirstDiggable().transform.position;
            MakeBreakable("tree", WorkKind.Wood, at + new Vector3(1.6f, 0f, 0f), 60f);
            MakeBreakable("ore", WorkKind.Metal, at + new Vector3(-1.6f, 0f, 0f), 60f);
            yield return null;

            yield return Cast(Spell.SpectralShovel, at, true);
            yield return Cast(Spell.SpectralAxe, at, true);
            yield return Cast(Spell.SpectralPick, at, true);
            Assert.GreaterOrEqual(_rig.ActiveCount, 3, "ghost tools are out");
            // A second full cast of each kind while the first one's ghosts are still working (jobs outlast the cooldown).
            yield return Cast(Spell.SpectralShovel, at, true);
            yield return Cast(Spell.SpectralAxe, at, true);
            yield return Cast(Spell.SpectralPick, at, true);
            Assert.AreEqual(pool0, _rig.PoolSize, "two overlapping full casts build nothing");
            for (int i = 0; i < made.Count; i++) Assert.AreSame(made[i], _rig.Tools[i], "the same ghost objects");

            _night.EndNight();
            Assert.AreEqual(0, _rig.ActiveCount);
            Assert.AreEqual(pool0, _rig.PoolSize, "clearing keeps the pool");
        }

        [UnityTest]
        public IEnumerator MaxTargetsBoughtByDay_WarmsTheNewGhosts()
        {
            yield return ClockOffTests.LoadScene();
            _s = GameSession.Current;
            _rig = Object.FindFirstObjectByType<SpectralToolRig>();
            Assert.AreEqual(NightPhase.Day, _s.Clock.Phase);
            Assert.AreEqual(0, _rig.PoolSize, "nothing owned, nothing built");
            _s.Stats.AddModifier(new StatModifier(StatId.ShovelOwned, StatOp.Add, 1, _s));
            _s.Stats.AddModifier(new StatModifier(StatId.ShovelMaxTargets, StatOp.Add, 2, _s)); // 1 + 2 = 3
            yield return Until(() => _rig.PoolShortfall == 0, 6f, "the pool to warm");
            Assert.AreEqual(6, _rig.PoolSize);
            _s.Stats.AddModifier(new StatModifier(StatId.ShovelMaxTargets, StatOp.Add, 2, _s));
            yield return Until(() => _rig.PoolShortfall == 0, 6f, "the pool to warm again");
            Assert.AreEqual(10, _rig.PoolSize, "a new max-targets node adds ghosts by day (two per target)");
        }

        [UnityTest]
        public IEnumerator SecondCast_AllocatesNoMoreThanAnIdleFrame()
        {
            yield return StartNight();
            var grave = FirstDiggable();
            var at = grave.transform.position;
            var tree = MakeBreakable("tree", WorkKind.Wood, at + new Vector3(1.6f, 0f, 0f), 60f);
            yield return null;
            yield return Cast(Spell.SpectralAxe, tree.transform.position, false); // a warm cast: first-use paths run once
            yield return Until(() => Busy(Spell.SpectralAxe)[0].Current == GhostTool.Phase.Work, 8f, "the ghost axe to be working");
            tree.ClaimedBy = null;
            Busy(Spell.SpectralAxe)[0].Clear();
            yield return null;

            // Idle baseline: the same number of frames with nothing launched (IMGUI and the rest allocate a little a frame).
            const int frames = 4;
            GC.Collect();
            long b0 = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < frames; i++) yield return null;
            long idle = GC.GetAllocatedBytesForCurrentThread() - b0;

            _book.AimOverride = tree.transform.position;
            yield return Until(() => _book.Cooldowns.Ready(Spell.SpectralAxe, Time.time), 4f, "the cooldown");
            Assert.IsTrue(_book.BeginCharge(Spell.SpectralAxe), _book.WhyNot);
            yield return null;
            long c0 = GC.GetAllocatedBytesForCurrentThread();
            _book.Release();
            for (int i = 0; i < frames; i++) yield return null;
            long cast = GC.GetAllocatedBytesForCurrentThread() - c0;
            Assert.AreEqual(1, Busy(Spell.SpectralAxe).Count, "the second cast sent a ghost");
            Assert.LessOrEqual(cast, idle + 16 * 1024, $"a second cast allocated {cast} B over {frames} frames, an idle stretch {idle} B");
        }

        [UnityTest]
        public IEnumerator NoLightsAdded()
        {
            yield return StartNight();
            int before = RealtimeLights();
            var grave = FirstDiggable();
            var at = grave.transform.position;
            var tree = MakeBreakable("tree", WorkKind.Wood, at + new Vector3(1.6f, 0f, 0f), 60f);
            var ore = MakeBreakable("ore", WorkKind.Metal, at + new Vector3(-1.6f, 0f, 0f), 60f);
            yield return null;
            yield return Cast(Spell.SpectralShovel, at, true);
            yield return Cast(Spell.SpectralAxe, at, true);
            yield return Cast(Spell.SpectralPick, at, true);
            Assert.GreaterOrEqual(_rig.ActiveCount, 3);
            yield return Until(() => Busy(Spell.SpectralShovel).TrueForAll(t => t.Current == GhostTool.Phase.Work), 8f, "the ghosts to be working");
            Assert.AreEqual(before, RealtimeLights(), "the scene's realtime light count is unchanged while ghost tools work");
            foreach (var t in _rig.Tools) Assert.AreEqual(0, t.GetComponentsInChildren<Light>(true).Length, "a ghost tool has no light");
            Assert.IsNotNull(tree); Assert.IsNotNull(ore);
        }

        static int RealtimeLights()
        {
            int n = 0;
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (l.enabled && l.lightmapBakeType == LightmapBakeType.Realtime) n++;
            return n;
        }
    }
}
