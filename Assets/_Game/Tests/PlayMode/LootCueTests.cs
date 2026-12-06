using System.Collections;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Progression;
using GraveyardShift.Gameplay.Smelting;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The loot cue (playtest, 2026-11-20: loot was hard to see): loose loot you can take shows a green rim and glints,
    /// the item under the crosshair a stronger one; buried loot, loot claimed by the portal's base or the hearth, and
    /// a pooled pickup reused for something buried show none. In the real scene, at night.
    /// </summary>
    public class LootCueTests
    {
        const string Scene = "Assets/_Game/Scenes/Graveyard.unity";
        const string LootDir = "Assets/_Game/Data/Loot";

        /// <summary>LootPickup's statics outlive the scene (see SmelterSceneTests.ForgetLoot); reset them between tests.</summary>
        [SetUp, TearDown]
        public void ForgetLoot()
        {
            var reset = typeof(LootPickup).GetMethod("ResetStatics", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Assert.IsNotNull(reset, "LootPickup.ResetStatics was renamed or removed: update this reset");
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

        /// <summary>A long night running, the player on open lawn south of the graves, looking north.</summary>
        static IEnumerator Night(bool smelter = false)
        {
#if UNITY_EDITOR
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(Scene, new LoadSceneParameters(LoadSceneMode.Single));
#else
            yield return SceneManager.LoadSceneAsync("Graveyard");
#endif
            yield return null;
            var s = GameSession.Current;
            if (smelter) s.Stats.AddModifier(new StatModifier(StatId.SmelterBuilt, StatOp.Add, 1, s));
            s.Stats.AddModifier(new StatModifier(StatId.NightLength, StatOp.Add, 1000, s));
            var nightfall = Object.FindFirstObjectByType<NightController>();
            nightfall.BeginNight();
            yield return nightfall.UntilNightReady(); // nightfall is spread over frames (Task 4)
            Player.Teleport(Lawn, Quaternion.identity);
            yield return null;
            Assert.AreEqual(NightPhase.Running, s.Clock.Phase);
        }

        static FirstPersonMotor Player => Object.FindFirstObjectByType<FirstPersonMotor>();
        static Vector3 Lawn => GameObject.Find("StairTop").transform.position + new Vector3(-5f, 0.1f, 1f);

        /// <summary>Thrown onto a spot and given time to land and settle.</summary>
        static LootPickup Drop(LootDef def, Vector3 at) => LootPickup.Spawn(new LootItem(def), at + Vector3.up * 0.5f, at);

        /// <summary>Game time passing (for things that run on time, not on landing: a buried item, a cooling ingot).</summary>
        static IEnumerator Wait(float seconds)
        {
            float end = Time.time + seconds;
            while (Time.time < end) yield return null;
        }

        /// <summary>
        /// Until every item has landed (or left the loose world: the portal or a hearth took it), then two more frames
        /// so PlayerVerbs and every LootPickup have run an Update on the landed state (they have no execution order
        /// between them, so the crosshair's LootCue.Focused may only be set the frame after the landing). Not timed:
        /// after a rebuild the first frames hitch at the 0.33 s maximumDeltaTime and a 0.45 s flight could land on the
        /// very frame a timed wait ended (the crosshair test's old flake).
        /// </summary>
        static IEnumerator Settle(params LootPickup[] items)
        {
            static bool InFlight(LootPickup p) =>
                p != null && p.gameObject.activeInHierarchy && p.transform.parent == null && !p.IsCollectable && !p.IsOffered;
            // A safety limit only (batch frames can be a millisecond long, so it is wall time, not a frame count).
            for (float giveUp = Time.realtimeSinceStartup + 15f; Time.realtimeSinceStartup < giveUp;)
            {
                bool flying = false;
                foreach (var p in items) flying |= InFlight(p);
                if (!flying) break;
                yield return null;
            }
            foreach (var p in items) Assert.IsFalse(InFlight(p), "an item never landed");
            yield return null;
            yield return null;
        }

        static float Rim(LootPickup p) => LootCue.RimStrengthOf(p.GetComponentInChildren<MeshRenderer>());

        [UnityTest]
        public IEnumerator LooseLootShowsTheCue()
        {
            yield return Night();
            var p = Drop(Loot("Loot_Bones"), Lawn + new Vector3(2f, 0f, 6f));
            Assert.AreEqual(LootCue.Level.Off, p.Cue, "no cue while it flies");
            yield return Settle(p);
            Assert.IsTrue(p.IsCollectable);
            Assert.AreEqual(LootCue.Level.On, p.Cue, "resting loose loot shows the cue");
            Assert.AreEqual(LootCue.RimStrength, Rim(p), 1e-4f, "drawn with the cue's green rim");
            // The shared glints pick it up.
            var glints = Object.FindFirstObjectByType<LootGlints>();
            Assert.IsNotNull(glints, "the scene has the shared LootGlints system");
            Assert.Greater(glints.Step(2f, null), 0, "the glints emit for loose loot");
        }

        /// <summary>
        /// Night-6 playtest (owner, 2026-11-21): "tone it down during the night gameplay and ramp it back up to what it
        /// is now during overtime". While the timer runs the rim and glints are at <see cref="LootCue.NightStrength"/>;
        /// from the first overtime frame at full strength (the old look); the next night dim again.
        /// </summary>
        [UnityTest]
        public IEnumerator LootGlow_DimDuringTheTimer_FullInOvertime()
        {
            yield return Night();
            var s = GameSession.Current;
            var night = Object.FindFirstObjectByType<NightController>();
            var p = Drop(Loot("Loot_Bones"), Lawn + new Vector3(2f, 0f, 6f));
            yield return Settle(p);
            Assert.AreEqual(LootCue.Level.On, p.Cue);
            var r = p.GetComponentInChildren<MeshRenderer>();
            var glints = Object.FindFirstObjectByType<LootGlints>();

            Assert.Less(LootCue.NightStrength, 0.6f, "dimmed by night, not just nudged");
            Assert.AreEqual(LootCue.NightStrength, LootCue.Strength, 1e-5f, "dim while the timer runs");
            AssertRim(LootCue.RimColor * LootCue.NightStrength, LootCue.RimColorOf(r), "the rim is dimmed");
            Assert.AreEqual(LootCue.RimStrength, Rim(p), 1e-4f, "still the On cue's material");
            var (nightAlpha, nightSize) = Glints(glints);

            s.Clock.Tick(s.Clock.Remaining + 0.01f); // the timer runs out
            Assert.AreEqual(NightPhase.Overtime, s.Clock.Phase);
            Assert.AreEqual(1f, LootCue.Strength, 1e-5f, "full strength on the first overtime frame");
            AssertRim(LootCue.RimColor, LootCue.RimColorOf(r), "the rim as it was before the playtest");
            var (fullAlpha, fullSize) = Glints(glints);
            Assert.AreEqual(nightAlpha / LootCue.NightStrength, fullAlpha, 0.02f, "the glints' alpha scales with the strength");
            Assert.Greater(fullSize, nightSize * 1.05f, "and they are bigger in overtime");
            yield return null;
            Assert.AreEqual(1f, LootCue.Strength, 1e-5f);

            night.EndNight();
            night.ContinueToDay();
            yield return null;
            night.BeginNight();
            yield return night.UntilNightReady();
            Assert.AreEqual(NightPhase.Running, s.Clock.Phase);
            Assert.AreEqual(LootCue.NightStrength, LootCue.Strength, 1e-5f, "dim again the next night");
        }

        static void AssertRim(Color want, Color got, string message)
        {
            Assert.AreEqual(want.r, got.r, 1e-3f, message);
            Assert.AreEqual(want.g, got.g, 1e-3f, message);
            Assert.AreEqual(want.b, got.b, 1e-3f, message);
        }

        /// <summary>
        /// The brightest glint and the glints' mean size right now (no viewer: no distance boost), over 30 rounds so the
        /// per-glint size jitter averages out.
        /// </summary>
        static (float alpha, float size) Glints(LootGlints glints)
        {
            var ps = glints.System;
            ps.Clear();
            for (int k = 0; k < 30; k++) glints.Step(1.5f, null);
            var parts = new ParticleSystem.Particle[ps.particleCount];
            int n = ps.GetParticles(parts);
            Assert.Greater(n, 0, "the glints emitted");
            float alpha = 0f, size = 0f;
            for (int i = 0; i < n; i++)
            {
                alpha = Mathf.Max(alpha, parts[i].startColor.a / 255f);
                size += parts[i].startSize;
            }
            ps.Clear();
            return (alpha, size / n);
        }

        [UnityTest]
        public IEnumerator BuriedLootHasNoCue()
        {
            yield return Night();
            var p = LootPickup.SpawnBuried(new LootItem(Loot("Loot_Bones")), Lawn + new Vector3(2f, -0.6f, 6f), Quaternion.identity);
            yield return Wait(0.3f);
            Assert.IsFalse(p.IsCollectable);
            Assert.AreEqual(LootCue.Level.Off, p.Cue, "buried loot can't be taken yet");
            Assert.Less(Rim(p), LootCue.RimStrength, "drawn with its own material");
            p.Unbury();
            yield return null;
            Assert.AreEqual(LootCue.Level.On, p.Cue, "dug out: the cue comes on");
        }

        [UnityTest]
        public IEnumerator LootOnThePortalBaseHasNoCue()
        {
            // By Day the portal takes nothing (it only captures while Running or Overtime), so the loot stays resting
            // and collectable on the base: what is tested is the cue's own IsOnBase rule, not the Offer that would
            // otherwise turn the cue off first.
#if UNITY_EDITOR
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(Scene, new LoadSceneParameters(LoadSceneMode.Single));
#else
            yield return SceneManager.LoadSceneAsync("Graveyard");
#endif
            yield return null;
            Assert.AreEqual(NightPhase.Day, GameSession.Current.Clock.Phase);
            var portal = Portal.Active;
            Assert.IsNotNull(portal);
            var onBase = Drop(Loot("Loot_Bones"), portal.BaseCentre + new Vector3(0.6f, 0f, 0f));
            var offBase = Drop(Loot("Loot_Bones"), Lawn + new Vector3(2f, 0f, 6f)); // control: same loot, same phase
            yield return Settle(onBase, offBase);
            Assert.IsTrue(onBase.IsCollectable, "still resting on the base, not offered");
            Assert.IsFalse(onBase.IsOffered);
            Assert.IsTrue(portal.IsOnBase(onBase.transform.position));
            Assert.AreEqual(LootCue.Level.Off, onBase.Cue, "loot resting on the portal's base is the portal's: no cue");
            Assert.Less(Rim(onBase), LootCue.RimStrength, "drawn with its own material");
            Assert.AreEqual(LootCue.Level.On, offBase.Cue, "the same loot off the base shows the cue (the rule, not the phase, turned it off)");
        }

        [UnityTest]
        public IEnumerator OreOnTheHearthHasNoCue()
        {
            yield return Night(smelter: true);
            var hearth = Smelter.Active.IntakeCentre;
            // Fill the hearth so the next ore is refused and lies there waiting (still the smelter's).
            var ore = new LootPickup[12];
            for (int i = 0; i < 12; i++) ore[i] = Drop(Loot("Loot_IronOre"), hearth + new Vector3(0.1f * (i % 4), 0f, 0.1f * (i / 4)));
            yield return Settle(ore);
            yield return Wait(0.8f); // the hearth draws in what it takes
            int waiting = 0;
            foreach (var p in LootPickup.Loose)
            {
                if (!Smelter.Active.OnIntake(p.transform.position)) continue;
                waiting++;
                Assert.AreEqual(LootCue.Level.Off, p.Cue, "ore waiting on the hearth is the smelter's: no cue");
            }
            Assert.Greater(waiting, 0, "some ore was refused and waits on the hearth");
        }

        [UnityTest]
        public IEnumerator PooledLootResetsItsCue()
        {
            yield return Night();
            var bones = Loot("Loot_Bones");
            var p = Drop(bones, Lawn + new Vector3(2f, 0f, 6f));
            yield return Settle(p);
            Assert.AreEqual(LootCue.Level.On, p.Cue);
            LootPickup.Release(p);
            Assert.AreEqual(LootCue.Level.Off, p.Cue, "pooled: off");
            var again = LootPickup.SpawnBuried(new LootItem(bones), Lawn + new Vector3(2f, -0.6f, 6f), Quaternion.identity);
            Assert.AreSame(p, again, "the pool reused the pickup (and its visual)");
            yield return null;
            Assert.AreEqual(LootCue.Level.Off, again.Cue, "reused as buried loot: no cue");
            Assert.Less(Rim(again), LootCue.RimStrength, "its own material again, not the cue's");
        }

        [UnityTest]
        public IEnumerator LootUnderTheCrosshairGetsTheStrongCue()
        {
            yield return Night();
            var verbs = Object.FindFirstObjectByType<PlayerVerbs>();
            var cam = verbs.GetComponentInChildren<Camera>();
            // Two items: one right ahead at eye height (under the crosshair), one off to the side.
            var ahead = cam.transform.position + cam.transform.forward * 2f - Vector3.up * 0.15f;
            var aside = cam.transform.position + cam.transform.right * 2.5f + cam.transform.forward * 1.5f - Vector3.up * 1.4f;
            var target = Drop(Loot("Loot_Bones"), ahead);
            var other = Drop(Loot("Loot_Bones"), aside);
            yield return Settle(target, other);
            Assert.AreSame(target, verbs.LookedAtLoot, "the crosshair is on the item ahead");
            Assert.AreSame(target, LootCue.Focused);
            Assert.AreEqual(LootCue.Level.Focus, target.Cue, "the item E would take shows the strong cue");
            Assert.AreEqual(LootCue.FocusRimStrength, Rim(target), 1e-4f);
            Assert.AreEqual(LootCue.Level.On, other.Cue, "the rest keep the faint one");
            // Look away: back to the faint cue.
            Player.Teleport(Player.transform.position, Quaternion.Euler(0f, 180f, 0f));
            yield return null;
            yield return null;
            Assert.AreEqual(LootCue.Level.On, target.Cue);
        }

        /// <summary>
        /// Post-playtest fix (2026-11-21): E aimed at loot that doesn't fit refuses, with a HUD line, instead of tossing
        /// the top of your stack; aimed at nothing, E still tosses.
        /// </summary>
        [UnityTest]
        public IEnumerator EOnLootThatDoesNotFitRefuses_EOnNothingTosses()
        {
            yield return Night();
            var verbs = Object.FindFirstObjectByType<PlayerVerbs>();
            var cam = verbs.GetComponentInChildren<Camera>();
            var carry = Player.GetComponentInChildren<CarryStack>();
            var hud = Object.FindFirstObjectByType<UI.GreyboxHud>();
            Assert.IsNotNull(hud);
            // A fresh corpse alone fills the stack (an empty stack takes one item however big).
            var corpse = LootPickup.SpawnBuried(new LootItem(Loot("Loot_FreshCorpse")), Player.transform.position, Quaternion.identity);
            corpse.Unbury();
            Assert.IsTrue(carry.TryAdd(corpse));
            var bone = Drop(Loot("Loot_Bones"), cam.transform.position + cam.transform.forward * 2f - Vector3.up * 0.15f);
            yield return Settle(bone);
            Assert.AreSame(bone, verbs.LookedAtLoot, "the crosshair is on the bone");
            Assert.IsFalse(carry.CanFit(bone));
            StringAssert.Contains(PlayerVerbs.TooFullLine, hud.LootHint());

            Assert.IsFalse(verbs.Interact(), "E refuses");
            Assert.AreEqual(1, carry.Count, "the corpse stays in your arms");
            Assert.IsTrue(bone.IsCollectable, "and the bone where it lies");
            Assert.AreEqual(0, LootPickup.FlyingCount, "nothing was tossed");

            // Look away at nothing: the line lingers a moment, and E tosses.
            Player.Teleport(Player.transform.position, Quaternion.Euler(0f, 180f, 0f));
            yield return null;
            yield return null;
            Assert.IsNull(verbs.LookedAtLoot);
            Assert.AreEqual(PlayerVerbs.TooFullLine, hud.LootHint(), "the refusal stays on screen briefly");
            Assert.IsTrue(verbs.Interact(), "E on nothing tosses");
            Assert.AreEqual(0, carry.Count);
            Assert.AreEqual(1, LootPickup.FlyingCount, "the corpse is in the air");
        }

        /// <summary>
        /// Post-playtest fix (2026-11-21; a bone lay through a cross at a pit edge): a crowded drop is nudged on a fixed
        /// spiral so every piece lands at least 0.3 m from every other, never over a grave's pit, never on the portal's
        /// base, and never further off the NavMesh than where it was thrown. The same drop lands the same way twice.
        /// </summary>
        [UnityTest]
        public IEnumerator CrowdedDropLandsClearOfOtherLoot()
        {
            yield return Night();
            var bones = Loot("Loot_Bones");
            // Beside a yard grave, so some spiral spots would be over its pit.
            yield return Wait(2.5f); // the summon wave (a grave joins Grave.All when its summon ends)
            Grave grave = null;
            foreach (var g in Grave.All) if (g != null && (grave == null || g.transform.position.z < grave.transform.position.z)) grave = g;
            Assert.IsNotNull(grave, "a yard grave");
            var at = grave.transform.position - grave.transform.right * (grave.PitSize.x * 0.5f + 0.35f); // the dug pile is on +X
            at.y = grave.transform.position.y + 0.05f;

            Vector3[] DropAll(out LootPickup[] items)
            {
                items = new LootPickup[12];
                for (int i = 0; i < items.Length; i++) items[i] = Drop(bones, at);
                var spots = new Vector3[items.Length];
                for (int i = 0; i < items.Length; i++) spots[i] = items[i].LandingPoint;
                return spots;
            }
            var first = DropAll(out var pile);
            yield return Settle(pile);
            for (int i = 0; i < pile.Length; i++)
            {
                var p = pile[i].transform.position;
                Assert.IsTrue(pile[i].IsCollectable, $"piece {i} rests");
                Assert.IsFalse(Portal.Active.IsOnBase(p), $"piece {i} is not on the base");
                foreach (var g in Grave.All) Assert.IsFalse(g.PitContains(p, 0.1f), $"piece {i} at {p} is over the pit of {g.name}");
                for (int k = 0; k < i; k++)
                {
                    var d = p - pile[k].transform.position;
                    d.y = 0f;
                    Assert.GreaterOrEqual(d.magnitude, LootLanding.Clearance - 1e-3f, $"pieces {k} and {i} overlap");
                }
            }
            float navAt = UnityEngine.AI.NavMesh.SamplePosition(at, out var hit0, 2f, UnityEngine.AI.NavMesh.AllAreas) ? Flat(hit0.position - at) : float.PositiveInfinity;
            foreach (var p in pile)
                if (navAt < float.PositiveInfinity)
                {
                    Assert.IsTrue(UnityEngine.AI.NavMesh.SamplePosition(p.transform.position, out var hit, 2f, UnityEngine.AI.NavMesh.AllAreas));
                    Assert.LessOrEqual(Flat(hit.position - p.transform.position), Mathf.Max(0.1f, navAt) + 1e-3f, "not pushed off the NavMesh");
                }

            // Deterministic: clear it and drop again, the same spots.
            LootPickup.ReleaseAllLoose();
            var second = DropAll(out var again);
            for (int i = 0; i < first.Length; i++) Assert.AreEqual(0f, (first[i] - second[i]).magnitude, 1e-4f, $"piece {i}");
            yield return Settle(again);

            // Aimed just off the portal's base: the nudge never pushes anything onto it.
            LootPickup.ReleaseAllLoose();
            var portal = Portal.Active;
            float r = GameSession.Current.Stats.Get(StatId.PortalRadius);
            var edge = portal.transform.position + new Vector3(0f, 0f, -(r + 0.2f));
            var near = new LootPickup[8];
            for (int i = 0; i < near.Length; i++) near[i] = LootPickup.Spawn(new LootItem(bones), edge + Vector3.up * 0.5f, edge);
            foreach (var p in near) Assert.IsFalse(portal.IsOnBase(p.LandingPoint), $"nudged onto the base at {p.LandingPoint}");
            yield return Settle(near);
        }

        // Hands-only loot verbs (owner, playtest 2026-11-21: "I can still pick things up with a tool in my hand").

        static void BuySpade()
        {
            var s = GameSession.Current;
            s.Stats.AddModifier(new StatModifier(StatId.ToolTier, StatOp.Add, 1, s));
        }

        // Owner's playtest, 2026-11-27: "pressing to pick up an item should auto switch to hands" (and the Grasp too).
        [UnityTest]
        public IEnumerator EWithAToolSwitchesToHands_AndPicksUpInTheSamePress()
        {
            yield return Night();
            var verbs = Object.FindFirstObjectByType<PlayerVerbs>();
            var cam = verbs.GetComponentInChildren<Camera>();
            var carry = Player.GetComponentInChildren<CarryStack>();
            var hud = Object.FindFirstObjectByType<UI.GreyboxHud>();
            BuySpade();
            yield return null;
            verbs.Select(Equip.Digger);
            Assert.AreEqual(Equip.Digger, verbs.Equipped);
            var bone = Drop(Loot("Loot_Bones"), cam.transform.position + cam.transform.forward * 2f - Vector3.up * 0.15f);
            yield return Settle(bone);
            Assert.AreSame(bone, verbs.LookedAtLoot);
            Assert.AreEqual(hud.InteractKeyLabel, hud.LootHint(), "the hint is the key cap, no 'switch to hands'");
            Assert.IsTrue(carry.CanFit(bone));
            int before = carry.Count;
            Assert.IsTrue(verbs.Interact(), "E puts the tool away and picks the bone up");
            Assert.AreEqual(Equip.Hands, verbs.Equipped);
            Assert.AreEqual(before + 1, carry.Count);
            Assert.AreSame(bone, carry.Top);
        }

        [UnityTest]
        public IEnumerator EWithAToolAndAStack_AimedAtNothing_SwitchesAndTosses()
        {
            yield return Night();
            var verbs = Object.FindFirstObjectByType<PlayerVerbs>();
            var carry = Player.GetComponentInChildren<CarryStack>();
            for (int i = 0; i < 2; i++)
            {
                var b = LootPickup.SpawnBuried(new LootItem(Loot("Loot_Bones")), Player.transform.position, Quaternion.identity);
                b.Unbury();
                Assert.IsTrue(carry.TryAdd(b));
            }
            BuySpade();
            yield return null;
            verbs.Select(Equip.Digger);
            Player.Teleport(Player.transform.position, Quaternion.Euler(0f, 180f, 0f));
            yield return null;
            yield return null;
            Assert.IsNull(verbs.LookedAtLoot);
            Assert.AreEqual(2, carry.Count);
            Assert.IsTrue(verbs.Interact(), "E puts the tool away and tosses");
            Assert.AreEqual(Equip.Hands, verbs.Equipped);
            Assert.AreEqual(1, carry.Count, "the top of the stack was tossed");
            Assert.AreEqual(1, LootPickup.FlyingCount);
        }

        [UnityTest]
        public IEnumerator EWithAToolAndNothingToDo_KeepsTheTool()
        {
            yield return Night();
            var verbs = Object.FindFirstObjectByType<PlayerVerbs>();
            var carry = Player.GetComponentInChildren<CarryStack>();
            BuySpade();
            yield return null;
            verbs.Select(Equip.Digger);
            Player.Teleport(Player.transform.position, Quaternion.Euler(0f, 180f, 0f));
            yield return null;
            yield return null;
            Assert.IsNull(verbs.LookedAtLoot);
            Assert.AreEqual(0, carry.Count);
            Assert.IsFalse(verbs.Interact(), "no loot and an empty stack: nothing to do");
            Assert.AreEqual(Equip.Digger, verbs.Equipped, "the tool stays in hand");
        }

        /// <summary>A yard grave whose own body (not its marker) is under the crosshair, the player 1.5 m off it, or fails.</summary>
        static IEnumerator AimAtAGrave(PlayerVerbs verbs, Camera cam, System.Action<Grave> found)
        {
            Grave pick = null;
            for (float w = 0f; w < 4f && pick == null; w += Time.deltaTime)
            {
                foreach (var g in Grave.All)
                    if (g != null && g.IsDiggable && g.Type != null && g.Type.markerLoot == null) { pick = g; break; }
                if (pick == null) foreach (var g in Grave.All) if (g != null && g.IsDiggable) { pick = g; break; }
                yield return null;
            }
            Assert.IsNotNull(pick, "a diggable grave");
            // Try each side until the crosshair is on the grave itself (a shallow grave's marker is a wood target).
            foreach (var dir in new[] { Vector3.back, Vector3.forward, Vector3.left, Vector3.right })
            {
                var at = pick.transform.position;
                var feet = at + dir * 1.5f + Vector3.up * 0.1f;
                yield return OvertimeLookShotTests.View(Player, cam, feet, at, 0.2f);
                yield return null;
                cam.transform.LookAt(at);
                yield return null;
                if (ReferenceEquals(verbs.Target, pick)) { found(pick); yield break; }
            }
            Assert.Fail($"never got the crosshair on {pick.name} (target {verbs.Target})");
        }

        /// <summary>
        /// Fix wave (2026-11-27): auto-hands no longer leaves bare hands out. Shovel out, E picks loot up (hands), then
        /// holding work on a grave takes the shovel back out and digs at shovel speed.
        /// </summary>
        [UnityTest]
        public IEnumerator AfterAutoHands_TheNextDigTakesTheShovelBackOut()
        {
            yield return Night();
            var s = GameSession.Current;
            var verbs = Object.FindFirstObjectByType<PlayerVerbs>();
            var cam = verbs.GetComponentInChildren<Camera>();
            var input = Player.GetComponent<PlayerInputAdapter>();
            if (input != null) input.enabled = false;
            BuySpade();
            s.Stats.AddModifier(new StatModifier(StatId.DigSpeed, StatOp.Add, 0.5f, s)); // the Garden Spade's +0.5
            yield return null;
            verbs.Select(Equip.Digger);
            var bone = Drop(Loot("Loot_Bones"), cam.transform.position + cam.transform.forward * 2f - Vector3.up * 0.15f);
            yield return Settle(bone);
            Assert.IsTrue(verbs.Interact(), "E picks the bone up");
            Assert.AreEqual(Equip.Hands, verbs.Equipped, "with bare hands");
            Assert.AreEqual(Equip.Digger, verbs.ToolBeforeHands, "remembering the shovel");

            Grave grave = null;
            yield return AimAtAGrave(verbs, cam, g => grave = g);
            float before = grave.Progress;
            bool landed = false;
            for (float t = 0f; t < 3f && !landed; t += Time.deltaTime)
            {
                cam.transform.LookAt(grave.transform.position);
                landed = verbs.Swing(Time.deltaTime, true);
                if (t == 0f) Assert.AreEqual(Equip.Digger, verbs.Equipped, "the press took the shovel back out");
                yield return null;
            }
            verbs.Swing(Time.deltaTime, false);
            Assert.IsTrue(landed, "a blow landed");
            Assert.AreEqual(Equip.Digger, verbs.Equipped);
            Assert.IsNull(verbs.ToolBeforeHands, "the memory is used up");
            float shovelBlow = 1f / PlayerVerbs.BaseStrokeRate(Equip.Digger) * PlayerVerbs.SpeedFor(Equip.Digger, s.Stats);
            float handBlow = 1f / PlayerVerbs.BaseStrokeRate(Equip.Hands) * PlayerVerbs.SpeedFor(Equip.Hands, s.Stats);
            Assert.Greater(shovelBlow, handBlow, "a shovel blow digs more than a bare-hand one");
            float expected = shovelBlow / grave.Type.digTime;
            Assert.AreEqual(expected, grave.Progress - before, expected * 0.05f + 1e-4f, "one blow at shovel speed");
            if (input != null) input.enabled = true;
        }

        /// <summary>Picking a slot after auto-hands forgets the remembered tool: the next dig is with what the player chose.</summary>
        [UnityTest]
        public IEnumerator AfterAutoHands_AManualSlotChangeClearsTheMemory()
        {
            yield return Night();
            var verbs = Object.FindFirstObjectByType<PlayerVerbs>();
            var cam = verbs.GetComponentInChildren<Camera>();
            var input = Player.GetComponent<PlayerInputAdapter>();
            if (input != null) input.enabled = false;
            BuySpade();
            yield return null;
            verbs.Select(Equip.Digger);
            var bone = Drop(Loot("Loot_Bones"), cam.transform.position + cam.transform.forward * 2f - Vector3.up * 0.15f);
            yield return Settle(bone);
            Assert.IsTrue(verbs.Interact());
            Assert.AreEqual(Equip.Digger, verbs.ToolBeforeHands);
            verbs.Select(Equip.Hands); // key 1: the player chose hands
            Assert.IsNull(verbs.ToolBeforeHands, "a manual slot pick clears it");
            verbs.Cycle(1);
            verbs.Cycle(-1);
            Assert.AreEqual(Equip.Hands, verbs.Equipped);

            Grave grave = null;
            yield return AimAtAGrave(verbs, cam, g => grave = g);
            verbs.Swing(Time.deltaTime, true);
            Assert.AreEqual(Equip.Hands, verbs.Equipped, "hands stay out: the player chose them");
            verbs.Swing(Time.deltaTime, false);
            if (input != null) input.enabled = true;
        }

        /// <summary>E on loot that doesn't fit, with a tool out: refused, and the tool stays in hand (and nothing is remembered).</summary>
        [UnityTest]
        public IEnumerator RefusedPickUp_KeepsTheTool()
        {
            yield return Night();
            var verbs = Object.FindFirstObjectByType<PlayerVerbs>();
            var cam = verbs.GetComponentInChildren<Camera>();
            var carry = Player.GetComponentInChildren<CarryStack>();
            var corpse = LootPickup.SpawnBuried(new LootItem(Loot("Loot_FreshCorpse")), Player.transform.position, Quaternion.identity);
            corpse.Unbury();
            Assert.IsTrue(carry.TryAdd(corpse), "a corpse fills the stack");
            BuySpade();
            yield return null;
            verbs.Select(Equip.Digger);
            var bone = Drop(Loot("Loot_Bones"), cam.transform.position + cam.transform.forward * 2f - Vector3.up * 0.15f);
            yield return Settle(bone);
            Assert.AreSame(bone, verbs.LookedAtLoot);
            Assert.IsFalse(carry.CanFit(bone));
            Assert.IsFalse(verbs.Interact(), "E refuses");
            Assert.AreEqual(Equip.Digger, verbs.Equipped, "the shovel stays in hand");
            Assert.IsNull(verbs.ToolBeforeHands);
            Assert.AreEqual(1, carry.Count);
        }

        [UnityTest]
        public IEnumerator GraspPressedWithAToolSwitchesToHands_AndPulls()
        {
            yield return Night();
            var s = GameSession.Current;
            var verbs = Object.FindFirstObjectByType<PlayerVerbs>();
            s.Stats.AddModifier(new StatModifier(StatId.PullRange, StatOp.Add, 6f, s));
            BuySpade();
            yield return null;
            verbs.Select(Equip.Digger);
            var bone = Drop(Loot("Loot_Bones"), Player.transform.position + Player.transform.forward * 4f);
            yield return Settle(bone);
            verbs.Pull(0.02f, false);
            verbs.Pull(0.02f, true); // the press
            Assert.AreEqual(Equip.Hands, verbs.Equipped, "F put the tool away");
            Assert.IsTrue(verbs.IsPulling, "and the Grasp draws at once");
            Assert.IsNotNull(bone.ClaimedBy, "the bone is in the Grasp");
            verbs.Pull(0.02f, false);
        }

        /// <summary>Taking a tool out while the Grasp is held lets go of what it drew (the press, not the hold, switches).</summary>
        [UnityTest]
        public IEnumerator SwitchingToAToolMidGraspDropsPulled()
        {
            yield return Night();
            var s = GameSession.Current;
            var verbs = Object.FindFirstObjectByType<PlayerVerbs>();
            s.Stats.AddModifier(new StatModifier(StatId.PullRange, StatOp.Add, 6f, s));
            BuySpade();
            yield return null;
            verbs.Select(Equip.Hands);
            var bone = Drop(Loot("Loot_Bones"), Player.transform.position + Player.transform.forward * 4f);
            yield return Settle(bone);
            verbs.Pull(0.02f, true);
            Assert.IsTrue(verbs.IsPulling, "hands: the Grasp draws");
            Assert.IsNotNull(bone.ClaimedBy, "the bone is in the Grasp");
            verbs.Select(Equip.Digger);
            verbs.Pull(0.02f, true);
            Assert.IsFalse(verbs.IsPulling, "a tool in hand: the Grasp lets go");
            Assert.IsNull(bone.ClaimedBy, "the pulled item is loose again");
            // Still held, the tool stays out and draws nothing new (only a fresh press switches back to hands).
            verbs.Pull(0.02f, true);
            Assert.IsFalse(verbs.IsPulling);
            Assert.AreEqual(Equip.Digger, verbs.Equipped);
            Assert.IsNull(bone.ClaimedBy);
        }

        [UnityTest]
        public IEnumerator EWithHandsStillPicksUp()
        {
            yield return Night();
            var verbs = Object.FindFirstObjectByType<PlayerVerbs>();
            var cam = verbs.GetComponentInChildren<Camera>();
            var carry = Player.GetComponentInChildren<CarryStack>();
            Assert.IsTrue(verbs.HandsFree);
            var bone = Drop(Loot("Loot_Bones"), cam.transform.position + cam.transform.forward * 2f - Vector3.up * 0.15f);
            yield return Settle(bone);
            Assert.IsTrue(verbs.Interact());
            Assert.AreEqual(1, carry.Count);
        }

        static float Flat(Vector3 v) { v.y = 0f; return v.magnitude; }

        /// <summary>A fresh ingot's heat (HotIngot, a property block) and the cue (shared materials) don't fight.</summary>
        [UnityTest]
        public IEnumerator HotIngotKeepsTheCueWhileItCools()
        {
            yield return Night();
            var p = Drop(Loot("Loot_IronIngot"), Lawn + new Vector3(2f, 0f, 6f));
            yield return Settle(p);
            var heat = p.GetComponentInChildren<HotIngot>(true);
            Assert.IsNotNull(heat, "the ingot wrapper has HotIngot");
            heat.FadeSeconds = 0.5f;
            heat.Heat();
            yield return null;
            Assert.IsTrue(heat.IsHot);
            Assert.AreEqual(LootCue.Level.On, p.Cue, "hot and still cued");
            Assert.AreEqual(LootCue.RimStrength, Rim(p), 1e-4f);
            // What renders: the heat's property block is on the renderer, and overrides only its own properties, never
            // the rim the cue's material carries.
            var block = new MaterialPropertyBlock();
            foreach (var r in p.GetComponentsInChildren<MeshRenderer>())
            {
                Assert.IsTrue(r.HasPropertyBlock(), $"{r.name}: the heat's block is applied");
                r.GetPropertyBlock(block);
                Assert.IsTrue(block.HasColor("_EmissionColor"), $"{r.name}: the block carries the heat");
                Assert.IsFalse(block.HasFloat("_RimStrength"), $"{r.name}: the block doesn't override the rim strength");
                Assert.IsFalse(block.HasFloat("_RimPower"), $"{r.name}: the block doesn't override the rim power");
                Assert.IsFalse(block.HasColor("_RimColor"), $"{r.name}: the block doesn't override the rim colour");
                Assert.AreEqual(LootCue.RimStrength, LootCue.RimStrengthOf(r), 1e-4f, $"{r.name}: drawn with the cue's material");
            }
            yield return Wait(0.8f);
            Assert.IsFalse(heat.IsHot, "cooled");
            Assert.AreEqual(LootCue.Level.On, p.Cue, "cold and still cued: clearing the heat's block left the cue");
            Assert.AreEqual(LootCue.RimStrength, Rim(p), 1e-4f);
        }
    }
}
