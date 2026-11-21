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
            Object.FindFirstObjectByType<NightController>().BeginNight();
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
            var hearth = Smelter.Active.HearthCentre;
            // Fill the hearth so the next ore is refused and lies there waiting (still the smelter's).
            var ore = new LootPickup[12];
            for (int i = 0; i < 12; i++) ore[i] = Drop(Loot("Loot_IronOre"), hearth + new Vector3(0.1f * (i % 4), 0f, 0.1f * (i / 4)));
            yield return Settle(ore);
            yield return Wait(0.8f); // the hearth draws in what it takes
            int waiting = 0;
            foreach (var p in LootPickup.Loose)
            {
                if (!Smelter.Active.OnHearth(p.transform.position)) continue;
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
