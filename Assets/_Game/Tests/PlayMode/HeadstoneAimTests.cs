using System.Collections;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Minions;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Progression;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// Review fix (2026-11-27) after the stone headstones became breakables: the stone's own collider used to resolve to
    /// the <see cref="Breakable"/>, so aiming at a plain grave's big headstone with the shovel did nothing ("wrong tool")
    /// and with hands punched the stone. Now a Metal grave marker gives way to its grave while the grave is diggable and
    /// the tool in hand digs (hands, the shovel); a pick gets the stone; once the grave is dug out hands punch it.
    /// Also interns leave headstones for last (they broke nearly every one before digging).
    /// </summary>
    public class HeadstoneAimTests
    {
        // The powers spike keeps the nightly crew down in the game; these tests raise minions from the stat sheet.
        [SetUp] public void CrewOn() => NightlyCrewSwitch.On();
        [TearDown] public void CrewRestore() => NightlyCrewSwitch.Restore();

        [SetUp, TearDown]
        public void ForgetLoot()
        {
            var reset = typeof(LootPickup).GetMethod("ResetStatics", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            reset.Invoke(null, null);
        }

        static UpgradeDef Node(GameSession s, string name)
        {
            foreach (var u in s.Config.upgrades) if (u != null && u.name == name) return u;
            Assert.Fail($"{name} is not in the config");
            return null;
        }

        /// <summary>A long night with stone graves in the yard (grave tier 2), every grave summoned in.</summary>
        static IEnumerator StoneNight(int interns = 0)
        {
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            // Grave tier 2 (Deeper Records I-II in the jam; the yard's land nodes are off the core-loop web, 2026-12-04).
            s.Stats.AddModifier(new StatModifier(StatId.GraveTier, StatOp.Add, 2, s));
            if (interns > 0) s.Stats.AddModifier(new StatModifier(StatId.MinionInterns, StatOp.Add, interns, s));
            LateGameSetup.LongNight(s);
            var night = Object.FindFirstObjectByType<NightController>();
            night.BeginNight();
            yield return night.UntilNightReady();
        }

        static IEnumerator UntilSummoned()
        {
            // Graves join Grave.All as their summon starts, in a wave out from the portal (up to 1.5 s of game time), so
            // wait out the wave first: "every grave so far is diggable" can be true with one grave in (2026-11-28 flake).
            float waveEnds = Time.time + 1.8f;
            for (float giveUp = Time.realtimeSinceStartup + 10f; Time.realtimeSinceStartup < giveUp;)
            {
                bool all = Grave.All.Count > 0 && Time.time >= waveEnds;
                foreach (var g in Grave.All) all &= g != null && g.IsDiggable;
                if (all) break;
                yield return null;
            }
        }

        /// <summary>
        /// Stands the player off a stone grave's headstone, on the side away from the pit, looking at the stone; the
        /// pick (which works stone, not graves) proves the crosshair is on the stone itself.
        /// </summary>
        static IEnumerator AimAtAHeadstone(PlayerVerbs verbs, Camera cam, System.Action<Grave, Vector3> found)
        {
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            foreach (var g in Grave.All)
            {
                if (g == null || !g.IsDiggable || g.Type == null || g.Type.markerKind != WorkKind.Metal) continue;
                var stone = g.Marker;
                if (stone == null || !stone.IsWorkable) continue;
                var col = stone.GetComponentInChildren<Collider>();
                if (col == null) continue;
                var at = col.bounds.center;
                var away = at - g.transform.position; away.y = 0f;
                if (away.sqrMagnitude < 0.01f) continue;
                var feet = at + away.normalized * 1.4f;
                feet.y = g.transform.position.y + 0.1f;
                verbs.Select(Equip.Pick);
                yield return OvertimeLookShotTests.View(player, cam, feet, at, 0.2f);
                yield return null;
                cam.transform.LookAt(at);
                yield return null;
                if (ReferenceEquals(verbs.Target, stone)) { found(g, at); yield break; }
            }
            Assert.Fail("never got the crosshair on a headstone");
        }

        [UnityTest]
        public IEnumerator AimedAtAHeadstone_TheToolInHandDecides()
        {
            yield return StoneNight();
            yield return UntilSummoned();
            var s = GameSession.Current;
            var verbs = Object.FindFirstObjectByType<PlayerVerbs>();
            var cam = verbs.GetComponentInChildren<Camera>();
            var input = Object.FindFirstObjectByType<PlayerInputAdapter>();
            if (input != null) input.enabled = false;
            s.Stats.AddModifier(new StatModifier(StatId.ToolTier, StatOp.Add, 1, s));
            s.Stats.AddModifier(new StatModifier(StatId.DigSpeed, StatOp.Add, 0.5f, s));
            s.Stats.AddModifier(new StatModifier(StatId.PickTier, StatOp.Add, 1, s));
            s.Stats.AddModifier(new StatModifier(StatId.PickSpeed, StatOp.Add, 0.5f, s));
            yield return null;
            yield return null;

            Grave grave = null; Vector3 at = default;
            yield return AimAtAHeadstone(verbs, cam, (g, p) => { grave = g; at = p; });
            var stone = grave.Marker;

            // The pick (stone, not graves): the stone.
            Assert.AreSame(stone, verbs.Target, "a pick aimed at the headstone breaks it");
            // The shovel (graves only): the grave, not "wrong tool".
            verbs.Select(Equip.Digger);
            yield return null;
            cam.transform.LookAt(at);
            yield return null;
            Assert.AreSame(grave, verbs.Target, "the shovel aimed at the headstone digs its grave");
            float before = grave.Progress;
            bool landed = false;
            for (float t = 0f; t < 3f && !landed; t += Time.deltaTime)
            {
                cam.transform.LookAt(at);
                landed = verbs.Swing(Time.deltaTime, true);
                yield return null;
            }
            verbs.Swing(Time.deltaTime, false);
            Assert.IsTrue(landed, "a shovel blow landed");
            Assert.Greater(grave.Progress, before, "and dug the grave");
            Assert.AreEqual(0f, stone.Progress, 1e-6f, "the stone is untouched");

            // Bare hands (work both): digging wins while the grave is diggable. Let the shovel blows' camera nod
            // (FirstPersonMotor.Kick) settle first: while it decays the motor rewrites the camera's pitch each frame and
            // undoes the LookAt (2026-11-28 flake: the ray then missed the stone).
            verbs.Select(Equip.Hands);
            for (float t = 0f; t < 0.8f; t += Time.deltaTime) yield return null;
            cam.transform.LookAt(at);
            yield return null;
            Assert.AreSame(grave, verbs.Target, "hands aimed at the stone of an undug grave dig the grave");

            // Dug out: hands punch the stone.
            for (int i = 0; i < 10 && grave.IsDiggable; i++) grave.ApplyDig(100f, 1f);
            yield return null;
            cam.transform.LookAt(at);
            yield return null;
            yield return null;
            Assert.IsFalse(grave.IsDiggable, "dug out");
            Assert.IsTrue(stone.IsWorkable, "the headstone still stands");
            Assert.AreSame(stone, verbs.Target, "hands at the stone of a dug-out grave break it");
            if (input != null) input.enabled = true;
        }

        /// <summary>Remembered pick (a loot verb put it away): a work press at the headstone takes it back out and works the stone.</summary>
        [UnityTest]
        public IEnumerator AfterAutoHands_APressAtTheHeadstoneTakesThePickBackOut()
        {
            yield return StoneNight();
            yield return UntilSummoned();
            var s = GameSession.Current;
            var verbs = Object.FindFirstObjectByType<PlayerVerbs>();
            var cam = verbs.GetComponentInChildren<Camera>();
            var input = Object.FindFirstObjectByType<PlayerInputAdapter>();
            if (input != null) input.enabled = false;
            s.Stats.AddModifier(new StatModifier(StatId.PickTier, StatOp.Add, 1, s));
            yield return null;
            yield return null;
            Grave grave = null; Vector3 at = default;
            yield return AimAtAHeadstone(verbs, cam, (g, p) => { grave = g; at = p; });
            var stone = grave.Marker;

            // F (the Grasp) with the pick out: hands, remembering the pick.
            verbs.Pull(0.02f, false);
            verbs.Pull(0.02f, true);
            verbs.Pull(0.02f, false);
            Assert.AreEqual(Equip.Hands, verbs.Equipped);
            Assert.AreEqual(Equip.Pick, verbs.ToolBeforeHands);
            cam.transform.LookAt(at);
            yield return null;
            cam.transform.LookAt(at);
            Assert.AreSame(grave, verbs.Target, "with hands the crosshair digs the grave");
            verbs.Swing(Time.deltaTime, true);
            Assert.AreEqual(Equip.Pick, verbs.Equipped, "the press takes the pick back out: it breaks the stone");
            Assert.AreSame(stone, verbs.Target, "and the pick's target is the stone");
            verbs.Swing(Time.deltaTime, false);
            if (input != null) input.enabled = true;
        }

        /// <summary>An intern's first job on a night with stone graves is never a headstone (MinionJobs.MarkersLast).</summary>
        [UnityTest]
        public IEnumerator Intern_DigsBeforeBreakingHeadstones()
        {
            yield return StoneNight(interns: 2);
            int checkedClaims = 0;
            for (float giveUp = Time.realtimeSinceStartup + 15f; Time.realtimeSinceStartup < giveUp && checkedClaims < 2;)
            {
                checkedClaims = 0;
                foreach (var g in Grave.All)
                    if (g != null && g.ClaimedBy is MinionBrain) checkedClaims++;
                foreach (var b in WorkRegistry.Breakables)
                {
                    if (b == null || !(b.ClaimedBy is MinionBrain)) continue;
                    Assert.IsFalse(b.OnGrave, $"an intern went for {b.name}, a grave marker, with graves free");
                    checkedClaims++;
                }
                yield return null;
            }
            Assert.GreaterOrEqual(checkedClaims, 2, "both interns took a job");
        }
    }
}
