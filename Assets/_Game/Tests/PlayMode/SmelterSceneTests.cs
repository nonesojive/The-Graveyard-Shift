using System.Collections;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Progression;
using GraveyardShift.Core.Localization;
using GraveyardShift.Gameplay.Smelting;
using GraveyardShift.Gameplay.Stations;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The smelter in the real scene: its pad is fixed yard dressing, ore and wood set on the hearth become an
    /// iron ingot beside it, a full hearth and overtime leave loot on the ground.
    /// </summary>
    public class SmelterSceneTests
    {
        const string Scene = "Assets/_Game/Scenes/Graveyard.unity";
        const string LootDir = "Assets/_Game/Data/Loot";

        /// <summary>
        /// Loot spawned here stays in LootPickup's static lists and pool, but the next test's scene load destroys it.
        /// Entering Play mode resets those statics (SubsystemRegistration); do the same between tests.
        /// </summary>
        [SetUp]
        public void SetUp() { ForgetLoot(); }

        [TearDown]
        public void TearDown() { ForgetLoot(); }

        void ForgetLoot()
        {
            var reset = typeof(LootPickup).GetMethod("ResetStatics", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Assert.IsNotNull(reset, "LootPickup.ResetStatics was renamed or removed: update this reset (PlayMode tests need it between tests)");
            reset.Invoke(null, null);
            Assert.AreEqual(0, LootPickup.Loose.Count, "ResetStatics emptied the loose-loot list");
        }

        static IEnumerator LoadScene()
        {
#if UNITY_EDITOR
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(Scene, new LoadSceneParameters(LoadSceneMode.Single));
#else
            yield return SceneManager.LoadSceneAsync("Graveyard");
#endif
            yield return null; // Start(): the day begins in the workshop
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

        /// <summary>The smelter built and a long night running, with the player out in the yard (not clocking off).</summary>
        static IEnumerator BuiltNight()
        {
            yield return LoadScene();
            var s = GameSession.Current;
            s.Stats.AddModifier(new StatModifier(StatId.SmelterBuilt, StatOp.Add, 1, s));
            s.Stats.AddModifier(new StatModifier(StatId.NightLength, StatOp.Add, 1000, s));
            var nightfall = Object.FindFirstObjectByType<NightController>();
            nightfall.BeginNight();
            yield return nightfall.UntilNightReady(); // nightfall is spread over frames (Task 4)
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var hearth = Smelter.Active.IntakeCentre;
            player.Teleport(new Vector3(hearth.x - 5f, 0.1f, hearth.z - 5f), Quaternion.identity);
            yield return null;
            Assert.AreEqual(NightPhase.Running, s.Clock.Phase);
            Assert.IsTrue(Smelter.Active.Built);
        }

        static LootPickup SetOnHearth(LootDef def, Vector3 offset)
        {
            var at = Smelter.Active.IntakeCentre + offset;
            return LootPickup.Spawn(new LootItem(def), at + Vector3.up * 0.5f, at);
        }

        static int LooseOf(LootDef def)
        {
            int n = 0;
            foreach (var p in LootPickup.Loose)
                if (p.Item.Def == def) n++;
            return n;
        }

        [UnityTest]
        public IEnumerator PadIsInDecorAndOutputIsOffHearthAndPortal()
        {
            yield return LoadScene();
            var smelter = Smelter.Active;
            Assert.IsNotNull(smelter, "a smelter in the scene");
            Assert.IsFalse(smelter.Built, "not built at the start of a run");

            var pad = smelter.GetComponent<Collider>();
            Assert.IsNotNull(pad, "the pad has a collider");
            Assert.IsTrue(pad.enabled && pad.gameObject.activeInHierarchy);
            var generator = Object.FindFirstObjectByType<GraveyardGenerator>();
            var decor = generator.transform.Find("Decor");
            Assert.IsNotNull(decor);
            Assert.IsTrue(pad.transform.IsChildOf(decor), "the pad is under the generator's decor root");
            Assert.LessOrEqual(pad.bounds.max.y, 0.15f, "a low pad");

            Assert.IsTrue(smelter.OnIntake(smelter.IntakeCentre));
            Assert.IsFalse(smelter.OnIntake(smelter.OutputPoint), "ingots land off the hearth");
            Assert.IsFalse(Portal.Active.IsOnBase(smelter.OutputPoint), "ingots land off the portal base");
            Assert.Greater(Vector3.Distance(smelter.IntakeCentre, Portal.Active.BaseCentre), smelter.IntakeRadius + 2.5f);

            // The portal's widest reach: every node that adds to PortalRadius (Portal Pull), bought to its last level.
            var s = GameSession.Current;
            float baseReach = s.Stats.Get(StatId.PortalRadius);
            var owner = new object();
            foreach (var def in s.Config.upgrades)
            {
                if (def == null || def.modifiersPerLevel == null) continue;
                foreach (var m in def.modifiersPerLevel)
                    if (m.stat == StatId.PortalRadius) s.Stats.AddModifier(m.ForLevel(Mathf.Max(1, def.maxLevel), owner));
            }
            float reach = s.Stats.Get(StatId.PortalRadius);
            Assert.Greater(reach, baseReach, "the content has Portal Pull nodes");
            var portalAt = Portal.Active.transform.position;
            float Flat(Vector3 a) { var d = a - portalAt; d.y = 0f; return d.magnitude; }
            const float IngotSpread = 0.3f; // Smelter.PopIngot lands ingots up to MaxIngotSpread (0.18 m) from the output point; kept generous
            Assert.IsFalse(Portal.Active.IsOnBase(smelter.OutputPoint), "ingots land off the base at its widest reach");
            Assert.Greater(Flat(smelter.OutputPoint) - IngotSpread, reach, $"ingots land outside the widest reach ({reach} m)");
            Assert.Greater(Flat(smelter.IntakeCentre) - smelter.IntakeRadius, reach, "the whole hearth is outside the widest reach");
            s.Stats.RemoveModifiersFromSource(owner);
        }

        /// <summary>
        /// One ingot: the scene's Smelter makes the same LootDef that GameConfig.smelterIngot names, the one
        /// ProgressionSim pays for each ingot it smelts (two writers, SmelterSetup and CreateDefaultContent).
        /// </summary>
        [UnityTest]
        public IEnumerator SmelterIngotIsTheConfigsIngot()
        {
            yield return LoadScene();
            var sceneIngot = Smelter.Active.Def.outputItem;
            Assert.IsNotNull(sceneIngot, "the scene's Smelter has an ingot");
            Assert.AreSame(GameSession.Current.Config.smelterIngot, sceneIngot, "the scene's Smelter ingot is GameConfig.smelterIngot");
        }

        /// <summary>
        /// The owner's art: the furnace's Visual is an instance of their PF_Smelter (its mesh, so this holds in Play
        /// mode where prefab links aren't kept), and the pad is the portal base in M_SmelterPad, whose texture has the
        /// green rune tiles turned orange-red and nothing green left.
        /// </summary>
        [UnityTest]
        public IEnumerator VisualIsTheOwnersModelAndPadIsOrange()
        {
#if UNITY_EDITOR
            yield return LoadScene();
            var smelter = Smelter.Active;
            Assert.IsNotNull(smelter, "a smelter in the scene");

            var visual = smelter.transform.Find("Furnace/Visual");
            Assert.IsNotNull(visual, "Furnace/Visual");
            var model = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Art/Prefabs/PF_Smelter.prefab");
            Assert.IsNotNull(model, "PF_Smelter is imported");
            Assert.IsTrue(UsesMeshOf(visual, model), "Visual holds the owner's PF_Smelter");
            foreach (var r in visual.GetComponentsInChildren<Renderer>(true))
                Assert.IsTrue(r is MeshRenderer mr && (UsesMeshOf(mr.transform, model) || r.name == "MouthGlow"),
                    $"no stand-in shapes left in Visual ({r.name})");

            // The anchors and the glow plate are points measured on this model (SmelterSetup.Model*): a reshaped
            // re-import must fail here rather than leave them floating or buried. The furnace is inactive until
            // built, so measure the mesh bounds, not the renderers'.
            var model3 = ModelBounds(visual, model);
            var scaleGuess = model3.size.y / 2.2f;
            Assert.AreEqual(2.62f * scaleGuess, model3.size.x, 0.1f * scaleGuess, "PF_Smelter's width changed: re-measure SmelterSetup's model points");
            Assert.AreEqual(2.62f * scaleGuess, model3.size.z, 0.1f * scaleGuess, "PF_Smelter's depth changed: re-measure SmelterSetup's model points");
            var mouthAt = smelter.transform.Find("Mouth").position;
            var chimneyAt = smelter.transform.Find("ChimneyTop").position;
            var plateAt = visual.Find("MouthGlow").position;
            Assert.IsTrue(InsideXZ(model3, mouthAt) && mouthAt.y > model3.min.y && mouthAt.y < model3.center.y,
                $"Mouth {mouthAt} is in the model's lower half ({model3.min}..{model3.max})");
            Assert.IsTrue(model3.Contains(plateAt), $"the mouth glow {plateAt} is inside the model");
            Assert.IsTrue(InsideXZ(model3, chimneyAt), $"ChimneyTop {chimneyAt} over the model");
            Assert.AreEqual(model3.max.y, chimneyAt.y, 0.15f, "ChimneyTop at the chimney cap, the model's top");
            // The mouth faces the hearth: it sits on the model's hearth side.
            var hearthAt = smelter.IntakeCentre;
            Assert.Less(Vector2.Distance(new Vector2(mouthAt.x, mouthAt.z), new Vector2(hearthAt.x, hearthAt.z)),
                Vector2.Distance(new Vector2(model3.center.x, model3.center.z), new Vector2(hearthAt.x, hearthAt.z)) - 0.3f,
                "the mouth is on the hearth side of the furnace");

            var padMat = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Art/Materials/Smelter/M_SmelterPad.mat");
            Assert.IsNotNull(padMat, "M_SmelterPad exists");
            var portalBase = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Art/Prefabs/PF_PortalBase.prefab");
            var furnace = smelter.transform.Find("Furnace");
            int padRenderers = 0;
            foreach (var r in smelter.GetComponentsInChildren<Renderer>(true))
            {
                if (r.transform.IsChildOf(furnace)) continue;
                padRenderers++;
                Assert.AreEqual(padMat, r.sharedMaterial, $"pad renderer {r.name} uses M_SmelterPad");
                Assert.IsTrue(UsesMeshOf(r.transform, portalBase), $"pad renderer {r.name} is the portal base's slab");
            }
            Assert.Greater(padRenderers, 0, "the pad has a visible slab");

            // The texture: orange-red where the forge texture is green, nothing green left.
            var tex = padMat.GetTexture("_BaseMap");
            Assert.IsNotNull(tex);
            var path = UnityEditor.AssetDatabase.GetAssetPath(tex);
            Assert.AreEqual("Assets/_Game/Art/Textures/Smelter/T_SmelterPad.png", path);
            var copy = new Texture2D(2, 2);
            copy.LoadImage(System.IO.File.ReadAllBytes(path));
            int orange = 0, green = 0;
            foreach (var c in copy.GetPixels32())
            {
                if (c.g > c.r + 10 && c.g > c.b + 10) green++;
                Color.RGBToHSV(c, out float h, out float sat, out float v);
                if (sat > 0.5f && v > 0.4f && h * 360f >= 5f && h * 360f <= 25f) orange++;
            }
            Object.Destroy(copy);
            Assert.AreEqual(0, green, "no green rune pixels left");
            Assert.Greater(orange, 500, "orange-red rune pixels");
#else
            Assert.Ignore("needs the editor's AssetDatabase");
            yield break;
#endif
        }

        /// <summary>World bounds of the meshes under <paramref name="root"/> that come from <paramref name="prefab"/> (works while inactive).</summary>
        static Bounds ModelBounds(Transform root, GameObject prefab)
        {
            var meshes = new System.Collections.Generic.HashSet<Mesh>();
            foreach (var mf in prefab.GetComponentsInChildren<MeshFilter>(true)) meshes.Add(mf.sharedMesh);
            bool any = false;
            var b = new Bounds();
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null || !meshes.Contains(mf.sharedMesh)) continue;
                var mb = mf.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var w = mf.transform.TransformPoint(corner);
                    if (!any) { b = new Bounds(w, Vector3.zero); any = true; }
                    else b.Encapsulate(w);
                }
            }
            Assert.IsTrue(any, "the model has meshes");
            return b;
        }

        static GameObject PrefabModel()
        {
#if UNITY_EDITOR
            var model = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Art/Prefabs/PF_Smelter.prefab");
            Assert.IsNotNull(model, "PF_Smelter is imported");
            return model;
#else
            Assert.Ignore("needs the editor's AssetDatabase");
            return null;
#endif
        }

        static bool InsideXZ(Bounds b, Vector3 p) => p.x > b.min.x && p.x < b.max.x && p.z > b.min.z && p.z < b.max.z;

        static Renderer MouthGlow()
        {
            var f = typeof(Station).GetField("mouthGlow", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var glow = (Renderer[])f.GetValue(Smelter.Active);
            Assert.IsNotNull(glow);
            Assert.Greater(glow.Length, 0, "the smelter has a mouth glow");
            return glow[0];
        }

        static bool UsesMeshOf(Transform root, GameObject prefab)
        {
            var meshes = new System.Collections.Generic.HashSet<Mesh>();
            foreach (var mf in prefab.GetComponentsInChildren<MeshFilter>(true)) meshes.Add(mf.sharedMesh);
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
                if (mf.sharedMesh != null && meshes.Contains(mf.sharedMesh)) return true;
            return false;
        }

        [UnityTest]
        public IEnumerator SmeltsOreIntoAnIngot()
        {
            yield return BuiltNight();
            var ore = Loot("Loot_IronOre");
            var charcoal = Loot("Loot_Charcoal");
            var ingot = Loot("Loot_IronIngot");
            var glow = MouthGlow();
            Assert.IsFalse(glow.enabled, "idle: the mouth glow is hidden");
            SetOnHearth(ore, new Vector3(0.3f, 0f, 0f));
            SetOnHearth(charcoal, new Vector3(-0.3f, 0f, 0.2f));

            float t = 0f;
            bool sawSmelting = false, glowWhileSmelting = true;
            while (LooseOf(ingot) == 0 && t < 10f)
            {
                t += Time.deltaTime;
                yield return null;
                if (Smelter.Active.Core.Busy > 0)
                {
                    sawSmelting = true;
                    glowWhileSmelting &= glow.enabled;
                }
            }
            var core = Smelter.Active.Core;
            Assert.IsTrue(sawSmelting, "it smelted");
            Assert.IsTrue(glowWhileSmelting, "the mouth glows while it smelts");
            Assert.AreEqual(0, core.Busy, "one ore: nothing left smelting");
            for (float h = 0f; h < 0.6f; h += Time.deltaTime) yield return null; // past the 0.35 s hold
            Assert.IsFalse(glow.enabled, "the glow goes out after the hold");
            Assert.AreEqual(1, LooseOf(ingot), $"an ingot came out (after {t:0.0} s; ore {core.Units(0)}, fuel {core.Units(1)}, " +
                                               $"smelting {core.Busy}, loose ore {LooseOf(ore)}, loose charcoal {LooseOf(charcoal)})");
            Assert.AreEqual(0, LooseOf(ore), "the ore went in");
            Assert.AreEqual(0, LooseOf(charcoal), "the charcoal went in");
            Assert.AreEqual(1, Smelter.Active.Core.Units(1), "a charcoal is two fuel units, one smelt used: one left");
        }

        /// <summary>The smelter burns charcoal only: wood (a branch) set on the hearth is not its input and stays lying, so carriers take it elsewhere.</summary>
        [UnityTest]
        public IEnumerator Smelter_RefusesWood()
        {
            yield return BuiltNight();
            var core = Smelter.Active.Core;
            var branch = SetOnHearth(Loot("Loot_DeadBranch"), new Vector3(-0.3f, 0f, 0.2f));
            SetOnHearth(Loot("Loot_IronOre"), new Vector3(0.3f, 0f, 0f));
            for (float t = 0f; t < 3f && core.Units(0) + core.Busy < 1; t += Time.deltaTime) yield return null;
            for (float t = 0f; t < 1f; t += Time.deltaTime) yield return null;
            Assert.IsTrue(ContainsLoose(branch), "the branch set on the hearth stays lying there");
            Assert.AreEqual(0, core.Units(1), "no fuel: wood is not charcoal");
            Assert.IsFalse(Smelter.Active.Holds(branch), "the hearth does not hold it, so carriers take it to the portal or the bench");
            Assert.IsFalse(Station.AnyHolds(branch), "and no other station holds it");
            Assert.AreEqual(0, core.Busy, "ore with no charcoal starts no smelt");
        }

        /// <summary>One charcoal is two fuel units: it smelts two ore into two ingots, one after the other.</summary>
        [UnityTest]
        public IEnumerator Smelter_OneCharcoalSmeltsTwoOre()
        {
            yield return BuiltNight();
            var core = Smelter.Active.Core;
            var ingot = Loot("Loot_IronIngot");
            SetOnHearth(Loot("Loot_IronOre"), new Vector3(0.3f, 0f, 0f));
            SetOnHearth(Loot("Loot_IronOre"), new Vector3(0.3f, 0f, 0.3f));
            SetOnHearth(Loot("Loot_Charcoal"), new Vector3(-0.3f, 0f, 0.2f));
            for (float t = 0f; t < 3f && core.Units(1) + core.Busy < 1; t += Time.deltaTime) yield return null;
            Assert.AreEqual(2, core.Units(1) + core.Busy, "one charcoal is two fuel units (one of them already in the first smelt)");
            for (float t = 0f; t < 25f && LooseOf(ingot) < 2; t += Time.deltaTime) yield return null;
            Assert.AreEqual(2, LooseOf(ingot), "two ingots from one charcoal");
            Assert.AreEqual(0, core.Units(0), "both ore used");
            Assert.AreEqual(0, core.Units(1), "and the charcoal burnt out");
        }

        /// <summary>
        /// The kiln's charcoal lands near its output point; wherever it lands it must not be on the smelter's intake, or the
        /// smelter would eat it where it fell (and the kiln would feed the smelter by itself). The whole spread, from the
        /// output point out, stays outside the smelter's capture radius.
        /// </summary>
        [UnityTest]
        public IEnumerator KilnOutputsNeverLandOnTheSmelterIntake()
        {
            yield return LoadScene();
            var kiln = Station.Find("kiln");
            Assert.IsNotNull(kiln, "a kiln in the scene");
            var smelter = Smelter.Active;
            var d = kiln.OutputPoint - smelter.IntakeCentre;
            d.y = 0f;
            float clear = d.magnitude - smelter.IntakeRadius - kiln.OutputSpread;
            Assert.Greater(clear, 0.5f, $"the kiln's output spread ends {clear:0.00} m from the smelter's intake (needs half a metre for a spinning piece)");
        }

        static Renderer HearthGlowPool()
        {
            var f = typeof(Station).GetField("hotGlow", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            Assert.IsNotNull(f, "Smelter.hotGlow");
            var pools = (Renderer[])f.GetValue(Smelter.Active);
            Assert.IsNotNull(pools);
            Assert.Greater(pools.Length, 0, "the smelter has a glow pool");
            Assert.IsNotNull(pools[0]);
            Assert.AreEqual("GraveyardShift/GlowDecal", pools[0].sharedMaterial.shader.name, "the pool is a GlowDecal quad");
            return pools[0];
        }

        static LootPickup LooseIngot(LootDef ingot)
        {
            foreach (var p in LootPickup.Loose)
                if (p.Item.Def == ingot) return p;
            return null;
        }

        /// <summary>
        /// Critic pass 16: the hearth's glow pool is on exactly while the mouth glows; the smelter's ingot comes out
        /// hot and cools to its normal look within HotIngot's fade time; an ingot from anywhere else (and a pooled
        /// pickup reused after a hot one) is cold.
        /// </summary>
        [UnityTest]
        public IEnumerator GlowPoolFollowsTheMouthAndTheIngotCools()
        {
            yield return BuiltNight();
            var ore = Loot("Loot_IronOre");
            var charcoal = Loot("Loot_Charcoal");
            var ingot = Loot("Loot_IronIngot");
            var mouth = MouthGlow();
            var pool = HearthGlowPool();
            Assert.IsFalse(mouth.enabled, "idle: mouth dark");
            Assert.IsFalse(pool.enabled, "idle: no glow pool");

            // Another path (not the smelter): cold.
            var other = LootPickup.Spawn(new LootItem(ingot), Smelter.Active.IntakeCentre + new Vector3(0f, 0.5f, -6f), Smelter.Active.IntakeCentre + new Vector3(0f, 0f, -6f));
            var otherHeat = other.GetComponentInChildren<HotIngot>(true);
            Assert.IsNotNull(otherHeat, "the ingot's wrapper carries HotIngot");
            Assert.IsFalse(otherHeat.IsHot, "an ingot from any other path starts cold");
            LootPickup.Release(other);

            SetOnHearth(ore, new Vector3(0.3f, 0f, 0f));
            SetOnHearth(charcoal, new Vector3(-0.3f, 0f, 0.2f));
            bool sawHot = false, agreed = true;
            for (float t = 0f; LooseIngot(ingot) == null && t < 10f; t += Time.deltaTime)
            {
                yield return null;
                agreed &= pool.enabled == mouth.enabled;
                sawHot |= pool.enabled;
            }
            Assert.IsTrue(sawHot, "the pool came on while it smelted");
            Assert.IsTrue(agreed, "the pool is on exactly while the mouth glows");

            var made = LooseIngot(ingot);
            Assert.IsNotNull(made, "an ingot came out");
            var heat = made.GetComponentInChildren<HotIngot>(true);
            Assert.IsTrue(heat.IsHot && heat.enabled, "the smelter's ingot comes out hot");
            var r = heat.GetComponentInChildren<MeshRenderer>(); // the bar (a reused pickup may carry the portal trail too)
            var block = new MaterialPropertyBlock();
            r.GetPropertyBlock(block);
            var e = block.GetColor("_EmissionColor");
            Assert.Greater(e.r, 1f, $"hot orange emission (HDR, bloom catches it): {e}");
            Assert.Greater(e.r, e.b * 3f, "orange, not white");

            for (float h = 0f; h < 0.6f; h += Time.deltaTime) yield return null; // past the 0.35 s hold
            Assert.IsFalse(mouth.enabled, "the mouth goes dark");
            Assert.IsFalse(pool.enabled, "and the pool with it");

            float fade = heat.FadeSeconds;
            Assert.AreEqual(4f, fade, 1.01f, "about 4 s to cool");
            float half = heat.Heat01;
            for (float h = 0f; h < 1f; h += Time.deltaTime) yield return null;
            Assert.Less(heat.Heat01, half, "it cools");
            for (float h = 0f; h < fade; h += Time.deltaTime) yield return null;
            Assert.IsFalse(heat.IsHot, "cold after the fade");
            Assert.IsFalse(heat.enabled, "not ticking once cold");
            Assert.IsFalse(r.HasPropertyBlock(), "back on its material, no block");

            // Pool reuse: a hot ingot released and its pickup spawned again comes back cold.
            heat.Heat();
            Assert.IsTrue(heat.IsHot);
            LootPickup.Release(made);
            var again = LootPickup.Spawn(new LootItem(ingot), Smelter.Active.IntakeCentre + new Vector3(0f, 0.5f, -6f), Smelter.Active.IntakeCentre + new Vector3(0f, 0f, -6f));
            Assert.AreSame(made, again, "the pool reused the pickup");
            var reused = again.GetComponentInChildren<HotIngot>(true);
            Assert.IsFalse(reused.IsHot, "a reused pickup comes back cold");
            Assert.IsFalse(reused.GetComponentInChildren<MeshRenderer>().HasPropertyBlock(), "with no hot block left on it");
            // Don't leave it flying: it would land (join LootPickup.Loose) after the static reset, while the next
            // test loads its scene, and stay there destroyed.
            LootPickup.Release(again);
        }

        [UnityTest]
        public IEnumerator FullHearthLeavesLootOnTheGround()
        {
            yield return BuiltNight();
            var core = Smelter.Active.Core;
            var ore = Loot("Loot_IronOre");
            // Eight set down on the hearth go in (no fuel, so none is smelted)...
            for (int i = 0; i < SmelterCoreMax; i++) SetOnHearth(ore, new Vector3((i % 4 - 1.5f) * 0.3f, 0f, (i / 4 - 0.5f) * 0.4f));
            for (float t = 0f; t < 3f && core.Units(0) < SmelterCoreMax; t += Time.deltaTime) yield return null;
            Assert.AreEqual(SmelterCoreMax, core.Units(0), "eight ore set on the hearth went in");

            // ...the ninth doesn't.
            var ninth = SetOnHearth(ore, Vector3.zero);
            for (float t = 0f; t < 1f; t += Time.deltaTime) yield return null;
            Assert.IsTrue(ContainsLoose(ninth), "a full hearth leaves the ninth ore where it lies");
            Assert.AreEqual(SmelterCoreMax, core.Units(0));
        }

        /// <summary>
        /// Overtime with Banked Coals (owner's playtest, 2026-11-27: "by the time I got resources ... to the smelter there
        /// wasnt enough time to really smelt"): the hearth still takes ore and wood but starts no new smelt; the smelt under
        /// way finishes and its ingot comes out; what went in is kept to the next night. The HUD line says it is stored, and
        /// carriers bring it loads.
        /// </summary>
        [UnityTest]
        public IEnumerator OvertimeWithBankedCoals_TakesLoadsButStartsNoSmelt_AndKeepsThem()
        {
            yield return BuiltNight();
            var s = GameSession.Current;
            s.Stats.AddModifier(new StatModifier(StatId.SmelterKeep, StatOp.Add, 1, s)); // Banked Coals
            var core = Smelter.Active.Core;
            var ore = Loot("Loot_IronOre");
            var ingot = Loot("Loot_IronIngot");
            // Running: one ore and one charcoal go in and a smelt starts.
            SetOnHearth(ore, new Vector3(0.3f, 0f, 0f));
            SetOnHearth(Loot("Loot_Charcoal"), new Vector3(-0.3f, 0f, 0.2f));
            for (float t = 0f; t < 3f && core.Busy < 1; t += Time.deltaTime) yield return null;
            Assert.AreEqual(1, core.Busy, "running: a smelt is under way");
            Assert.IsTrue(Smelter.Active.TakesDeliveries, "running: carriers bring it loads");

            s.Clock.Tick(s.Clock.Remaining + 1f);
            Assert.AreEqual(NightPhase.Overtime, s.Clock.Phase);
            yield return null;
            Assert.IsTrue(core.Accepting, "overtime with Banked Coals: the hearth still accepts");
            Assert.IsTrue(Smelter.Active.TakesDeliveries, "overtime with Banked Coals: carriers bring it loads");
            StringAssert.EndsWith(Loc.Get("station.status.suffix.storing"), Smelter.Active.Status());

            // Two more ore set down in overtime go in (one has the charcoal's spare charge) but neither starts.
            var a = SetOnHearth(ore, Vector3.zero);
            var b = SetOnHearth(ore, new Vector3(0f, 0f, 0.35f));
            for (float t = 0f; t < 2f && core.Units(0) < 2; t += Time.deltaTime) yield return null;
            Assert.AreEqual(2, core.Units(0), "overtime: the ore went in");
            Assert.IsFalse(ContainsLoose(a) || ContainsLoose(b), "nothing left lying on the hearth");
            for (float t = 0f; t < 10f && LooseOf(ingot) == 0; t += Time.deltaTime) yield return null;
            Assert.AreEqual(1, LooseOf(ingot), "the smelt under way finished and its ingot came out");
            for (float t = 0f; t < 7f; t += Time.deltaTime) yield return null;
            Assert.AreEqual(0, core.Busy, "no new smelt starts in overtime");
            Assert.AreEqual(2, core.Units(0));
            Assert.AreEqual(1, core.Units(1));
            Assert.AreEqual(1, LooseOf(ingot), "no second ingot");

            // A toss from in front, aimed just past the rim: it snaps onto the hearth and goes in.
            var tossed = TossOreFromThePorch(ore);
            for (float t = 0f; t < 3f && core.Units(0) < 3; t += Time.deltaTime) yield return null;
            Assert.AreEqual(3, core.Units(0), $"the tossed ore was captured (it lies at {tossed.transform.position})");

            var night = Object.FindFirstObjectByType<NightController>();
            night.EndNight();
            Assert.AreEqual(3, core.Units(0), "Banked Coals keeps what went in during overtime");
            Assert.AreEqual(1, core.Units(1));
        }

        /// <summary>
        /// The player stands 5.1 m out in front of the hearth (40 degrees round toward the lantern avenue, so neither the
        /// spot nor the aim point is on the grave at (6.6, 10)), faces the hearth and tosses one ore: the aim point (3.2 m
        /// ahead) is 0.5 m past the hearth's rim, inside the snap reach. Returns the tossed piece.
        /// </summary>
        static LootPickup TossOreFromThePorch(LootDef ore)
        {
            var smelter = Smelter.Active;
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var verbs = Object.FindFirstObjectByType<PlayerVerbs>();
            var carry = player.GetComponentInChildren<CarryStack>();
            var hearth = smelter.IntakeCentre;
            var away = hearth - smelter.transform.Find("Furnace").position;
            away.y = 0f;
            away = Quaternion.AngleAxis(40f, Vector3.up) * away.normalized;
            var stand = hearth + away * (smelter.IntakeRadius + 0.5f + 3.2f);
            player.Teleport(new Vector3(stand.x, hearth.y + 0.1f, stand.z), Quaternion.LookRotation(-away));
            var piece = LootPickup.SpawnBuried(new LootItem(ore), player.transform.position, Quaternion.identity);
            piece.Unbury();
            Assert.IsTrue(carry.TryAdd(piece), "in your arms");
            Assert.IsTrue(verbs.Toss(), "tossed");
            return piece;
        }

        /// <summary>
        /// Fix wave (2026-11-27): without Banked Coals the hearth takes nothing in overtime (it would only be destroyed at
        /// dawn), exactly as before the playtest change: ore set on it lies there as portal loot, a toss at the furnace
        /// comes down on the ground and is not captured, carriers take nothing to it, the smelt under way still finishes,
        /// and the HUD line carries no overtime ending.
        /// </summary>
        [UnityTest]
        public IEnumerator OvertimeWithoutBankedCoals_TakesNothing_TossesLandOnTheGround()
        {
            yield return BuiltNight();
            var s = GameSession.Current;
            var smelter = Smelter.Active;
            var core = smelter.Core;
            var ore = Loot("Loot_IronOre");
            var ingot = Loot("Loot_IronIngot");
            SetOnHearth(ore, new Vector3(0.3f, 0f, 0f));
            SetOnHearth(Loot("Loot_Charcoal"), new Vector3(-0.3f, 0f, 0.2f));
            for (float t = 0f; t < 3f && core.Busy < 1; t += Time.deltaTime) yield return null;
            Assert.AreEqual(1, core.Busy, "running: a smelt is under way");

            s.Clock.Tick(s.Clock.Remaining + 1f);
            Assert.AreEqual(NightPhase.Overtime, s.Clock.Phase);
            yield return null;
            Assert.IsFalse(core.Accepting, "overtime without Banked Coals: the hearth takes nothing");
            Assert.IsFalse(smelter.TakesDeliveries, "and carriers take everything to the portal");
            StringAssert.DoesNotContain(Loc.Get("station.status.suffix.storing"), smelter.Status());
            StringAssert.DoesNotContain("dawn", smelter.Status());

            // Set down on the hearth: it lies there, not the smelter's (carriers may take it to the portal).
            var lying = SetOnHearth(ore, Vector3.zero);
            for (float t = 0f; t < 1f; t += Time.deltaTime) yield return null;
            Assert.IsTrue(ContainsLoose(lying), "ore on the hearth stays loose");
            Assert.IsFalse(smelter.Holds(lying), "and is not the smelter's");
            Assert.AreEqual(0, core.Units(0));

            // A toss at the furnace from in front: not snapped onto the hearth, comes down on the ground, not captured.
            var piece = TossOreFromThePorch(ore);
            Assert.IsFalse(smelter.OnIntake(piece.LandingPoint), $"not snapped onto the hearth (lands at {piece.LandingPoint})");
            for (float t = 0f; t < 2f; t += Time.deltaTime) yield return null;
            Assert.IsTrue(ContainsLoose(piece), "it rests on the ground");
            Assert.AreEqual(0, core.Units(0), "nothing captured in overtime without Banked Coals");

            for (float t = 0f; t < 10f && LooseOf(ingot) == 0; t += Time.deltaTime) yield return null;
            Assert.AreEqual(1, LooseOf(ingot), "the smelt under way still finished");
        }

        /// <summary>
        /// Fix wave (2026-11-27): the toss snap reaches only 1 m past the hearth's edge and only on the porch side. A toss
        /// aimed at the grave south of the pad, or behind the furnace, comes down where it was thrown.
        /// </summary>
        [UnityTest]
        public IEnumerator TossSnap_StaysOnThePorchSide_AndOffTheNextGrave()
        {
            yield return BuiltNight();
            var smelter = Smelter.Active;
            var ore = Loot("Loot_IronOre");
            var hearth = smelter.IntakeCentre;
            var furnace = smelter.transform.Find("Furnace").position;
            var away = hearth - furnace;
            away.y = 0f;
            away.Normalize();
            float r = smelter.IntakeRadius;
            Assert.IsTrue(smelter.TossLandsOnIntake(ore, hearth + away * (r + 0.9f), null, hearth + away * 4f), "just past the rim in front: snaps");
            Assert.IsFalse(smelter.TossLandsOnIntake(ore, hearth + away * (r + 1.2f), null, hearth + away * 4f), "1.2 m past the rim: no snap");
            // The grave at (6.6, 10), south of the pad: its centre and its near end are out of reach.
            var grave = new Vector3(6.6f, hearth.y, 10f);
            Assert.IsFalse(smelter.TossLandsOnIntake(ore, grave, null, grave + Vector3.back), "aimed at the grave's centre");
            Assert.IsFalse(smelter.TossLandsOnIntake(ore, grave + Vector3.forward * 0.8f, null, grave), "aimed at the grave's near half");
            // Behind the furnace: not on the porch side, whether aimed there or thrown from there looking at the furnace.
            var behind = furnace - away * 2.2f;
            var furnaceCollider = smelter.transform.Find("Furnace").GetComponent<Collider>();
            Assert.IsFalse(smelter.OnPorchSide(behind));
            Assert.IsFalse(smelter.TossLandsOnIntake(ore, behind, null, behind - away), "aimed behind the furnace");
            Assert.IsFalse(smelter.TossLandsOnIntake(ore, furnace, furnaceCollider, behind), "from behind, looking at the furnace");
            Assert.IsTrue(smelter.TossLandsOnIntake(ore, furnace, furnaceCollider, hearth + away * 2f), "from the porch side, looking at the furnace");
            // Not ore or fuel: never snaps.
            Assert.IsFalse(smelter.TossLandsOnIntake(Loot("Loot_Bones"), hearth, furnaceCollider, hearth + away * 2f), "a bone");
        }

        /// <summary>
        /// Owner's playtest, 2026-11-27 ("area to put something into the smelter needs adjusted, keeping missing"): a
        /// toss of ore from spots and angles round the furnace (looking at the furnace, at the hearth, or aimed near it)
        /// lands on the hearth and is taken in while Running. The aim point of several of these (3.2 m ahead) lies
        /// on or behind the furnace, or beside the hearth, so a plain toss would come down off it.
        /// </summary>
        [UnityTest]
        public IEnumerator TossesRoundTheFurnaceLandOnTheHearth()
        {
            yield return BuiltNight();
            var smelter = Smelter.Active;
            var core = smelter.Core;
            var ore = Loot("Loot_IronOre");
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var verbs = Object.FindFirstObjectByType<PlayerVerbs>();
            var carry = player.GetComponentInChildren<CarryStack>();
            var cam = verbs.GetComponentInChildren<Camera>();
            var input = player.GetComponent<PlayerInputAdapter>();
            if (input != null) input.enabled = false;
            var hearth = smelter.IntakeCentre;
            var furnace = smelter.transform.Find("Furnace");
            var away = hearth - furnace.position;
            away.y = 0f;
            away.Normalize();
            var side = Vector3.Cross(Vector3.up, away);
            var pitchField = typeof(FirstPersonMotor).GetField("_pitch", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var applyPitch = typeof(FirstPersonMotor).GetMethod("ApplyPitch", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            Assert.IsNotNull(pitchField, "FirstPersonMotor._pitch was renamed: update this test");
            Assert.IsNotNull(applyPitch, "FirstPersonMotor.ApplyPitch was renamed: update this test");

            // (where to stand, what to look at)
            var spots = new (Vector3 stand, Vector3 look, string what)[]
            {
                (hearth + away * 2.2f, furnace.position + Vector3.up * 1.2f, "in front, looking at the furnace (aim point on it)"),
                (hearth + away * 1.2f, furnace.position + Vector3.up * 0.6f, "close in, looking at the mouth"),
                (hearth + side * 2.0f + away * 0.6f, furnace.position + Vector3.up * 1.0f, "beside the hearth, looking at the furnace"),
                (hearth - side * 2.0f + away * 0.6f, hearth, "the other side, looking down at the hearth"),
                (hearth + away * 4.0f + side * 1.2f, hearth + side * 1.6f, "further out, aimed just past the hearth's side"),
            };
            foreach (var (stand, look, what) in spots)
            {
                var flatLook = look - stand;
                flatLook.y = 0f;
                player.Teleport(new Vector3(stand.x, hearth.y + 0.2f, stand.z), Quaternion.LookRotation(flatLook.normalized));
                for (int i = 0; i < 4; i++) yield return null; // settle on the ground
                var eye = cam.transform.position;
                var to = look - eye;
                float drop = -to.y;
                to.y = 0f;
                pitchField.SetValue(player, Mathf.Atan2(drop, to.magnitude) * Mathf.Rad2Deg);
                applyPitch.Invoke(player, null);
                yield return null;

                var piece = LootPickup.SpawnBuried(new LootItem(ore), player.transform.position, Quaternion.identity);
                piece.Unbury();
                Assert.IsTrue(carry.TryAdd(piece), what);
                int before = core.Units(0);
                Assert.IsTrue(verbs.Toss(), $"{what}: tossed");
                for (float t = 0f; t < 3f && core.Units(0) == before; t += Time.deltaTime) yield return null;
                Assert.AreEqual(before + 1, core.Units(0),
                    $"{what}: the ore landed on the hearth and went in (it lies at {piece.transform.position}, hearth {hearth}, on hearth {smelter.OnIntake(piece.transform.position)})");
            }
            if (input != null) input.enabled = true;
        }

        /// <summary>
        /// Refused ore stays on the hearth until there is room or overtime: a zombie hauler with free slots standing
        /// on the hearth (its walk-past auto-collect, not just its search) leaves the ninth ore of a full hearth alone.
        /// </summary>
        [UnityTest]
        public IEnumerator CarrierOnAFullHearthLeavesTheRefusedOre()
        {
            yield return LoadScene();
            var s = GameSession.Current;
            s.Stats.AddModifier(new StatModifier(StatId.SmelterBuilt, StatOp.Add, 1, s));
            s.Stats.AddModifier(new StatModifier(StatId.NightLength, StatOp.Add, 1000, s));
            var nightfall = Object.FindFirstObjectByType<NightController>();
            nightfall.BeginNight();
            yield return nightfall.UntilNightReady(); // nightfall is spread over frames (Task 4)
            RaisedCrew.Rise(GraveyardShift.Gameplay.Minions.MinionRole.Hauler, 1); // Raise Dead is the only spawn now
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var hearth = Smelter.Active.IntakeCentre;
            player.Teleport(new Vector3(hearth.x - 12f, 0.1f, hearth.z - 12f), Quaternion.identity);
            yield return null;
            Assert.AreEqual(NightPhase.Running, s.Clock.Phase);

            var core = Smelter.Active.Core;
            var ore = Loot("Loot_IronOre");
            for (int i = 0; i < SmelterCoreMax; i++) SetOnHearth(ore, new Vector3((i % 4 - 1.5f) * 0.3f, 0f, (i / 4 - 0.5f) * 0.4f));
            for (float t = 0f; t < 3f && core.Units(0) < SmelterCoreMax; t += Time.deltaTime) yield return null;
            Assert.AreEqual(SmelterCoreMax, core.Units(0), "the hearth is full");
            var ninth = SetOnHearth(ore, Vector3.zero);
            for (float t = 0f; t < 0.5f; t += Time.deltaTime) yield return null; // landed and refused
            Assert.IsTrue(ContainsLoose(ninth), "the ninth ore is refused and lies on the hearth");

            CarryStack carrier = null;
            foreach (var b in Object.FindObjectsByType<GraveyardShift.Gameplay.Minions.MinionBrain>(FindObjectsSortMode.None))
            {
                var c = b.GetComponent<CarryStack>();
                if (c != null && c.AutoCollect) { carrier = c; break; }
            }
            Assert.IsNotNull(carrier, "a zombie hauler rose");
            var agent = carrier.GetComponent<UnityEngine.AI.NavMeshAgent>();
            for (float t = 0f; t < 2f; t += Time.deltaTime)
            {
                // Held on the hearth, right over the ninth ore.
                if (agent != null && agent.isOnNavMesh) agent.Warp(hearth);
                else carrier.transform.position = hearth;
                yield return null;
                Assert.IsFalse(carrier.IsFull, "the carrier has free slots");
                foreach (var p in carrier.Carried) Assert.AreNotEqual(ninth, p, $"the carrier took the ninth ore off the hearth after {t:0.00} s");
            }
            var flat = carrier.transform.position - hearth;
            flat.y = 0f;
            Assert.Less(flat.magnitude, 1.4f, "the carrier stood within its collect radius of the ore");
            Assert.IsTrue(ContainsLoose(ninth), "the ninth ore is still loose on the hearth");
            Assert.IsTrue(Smelter.Active.OnIntake(ninth.transform.position), "and still on the hearth");
        }

        /// <summary>
        /// Bought at the counter by day: the furnace (and its collider) is there at once, for the night's NavMesh bake,
        /// but its summon waits for the night and plays on the first Running frame, out where the player can see it.
        /// </summary>
        [UnityTest]
        public IEnumerator BuiltByDaySummonsAtNightfall()
        {
            yield return LoadScene();
            var s = GameSession.Current;
            Assert.AreEqual(NightPhase.Day, s.Clock.Phase);
            var smelter = Smelter.Active;
            var furnace = smelter.transform.Find("Furnace");
            Assert.IsNotNull(furnace);
            s.Stats.AddModifier(new StatModifier(StatId.SmelterBuilt, StatOp.Add, 1, s));
            s.Stats.AddModifier(new StatModifier(StatId.NightLength, StatOp.Add, 1000, s));
            yield return null;
            yield return null;
            Assert.IsTrue(smelter.Built);
            var scale = furnace.localScale;
            Assert.IsTrue(furnace.gameObject.activeInHierarchy, "the furnace is there by day");
            Assert.Greater(scale.x, 0.5f, "at full size by day (not scaled to nothing before the bake)");
            Assert.IsNull(furnace.GetComponent<GraveSummon>(), "no summon by day: the player is underground");
            var body = furnace.GetComponent<Collider>();
            Assert.IsNotNull(body);
            Assert.IsTrue(body.enabled && body.gameObject.activeInHierarchy, "the furnace collider is active before Running begins");
            Assert.Greater(body.bounds.size.x, 1f, "at full size before Running begins");

            var nightfall = Object.FindFirstObjectByType<NightController>();

            nightfall.BeginNight();

            yield return nightfall.UntilNightReady(); // nightfall is spread over frames (Task 4)
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var hearth = smelter.IntakeCentre;
            player.Teleport(new Vector3(hearth.x - 5f, 0.1f, hearth.z - 5f), Quaternion.identity);
            yield return null;
            Assert.AreEqual(NightPhase.Running, s.Clock.Phase);
            Assert.IsNotNull(furnace.GetComponent<GraveSummon>(), "the summon starts on the first Running frame");
            Assert.Less(furnace.localScale.x, 0.01f, "the furnace waits hidden for its summon");

            for (float t = 0f; t < 1.5f; t += Time.deltaTime) yield return null;
            Assert.AreEqual(scale.x, furnace.localScale.x, 0.001f, "the summon played and left it at full size");
        }

        /// <summary>Clock off without Banked Coals: what is in the hearth is lost.</summary>
        [UnityTest]
        public IEnumerator EndNightLosesTheHearthWithoutBankedCoals()
        {
            yield return BuiltNight();
            var core = Smelter.Active.Core;
            SetOnHearth(Loot("Loot_IronOre"), new Vector3(0.3f, 0f, 0f));
            for (float t = 0f; t < 3f && core.Units(0) < 1; t += Time.deltaTime) yield return null;
            Assert.AreEqual(1, core.Units(0), "the ore went in");

            var night = Object.FindFirstObjectByType<NightController>();
            night.EndNight();
            Assert.AreEqual(NightPhase.Report, GameSession.Current.Clock.Phase);
            Assert.AreEqual(0, core.Units(0), "without Banked Coals the hearth is emptied");
        }

        /// <summary>
        /// Banked Coals (SmelterKeep 1): the clock-off keeps the queue, the fuel and the smelt in progress, and the
        /// furnace stays cold by day (no glow) though a smelt is banked.
        /// </summary>
        [UnityTest]
        public IEnumerator BankedCoalsKeepsTheHearthAndStaysColdByDay()
        {
            yield return BuiltNight();
            var s = GameSession.Current;
            s.Stats.AddModifier(new StatModifier(StatId.SmelterKeep, StatOp.Add, 1, s));
            var core = Smelter.Active.Core;
            var ore = Loot("Loot_IronOre");
            SetOnHearth(ore, new Vector3(0.3f, 0f, 0f));
            SetOnHearth(ore, new Vector3(0.3f, 0f, 0.3f));
            SetOnHearth(Loot("Loot_Charcoal"), new Vector3(-0.3f, 0f, 0.2f));
            for (float t = 0f; t < 3f && !(core.Busy == 1 && core.Units(0) == 1); t += Time.deltaTime) yield return null;
            Assert.AreEqual(1, core.Busy, "one smelting");
            Assert.AreEqual(1, core.Units(0), "one ore waiting");
            Assert.AreEqual(1, core.Units(1), "one charge left");

            var night = Object.FindFirstObjectByType<NightController>();
            night.EndNight();
            Assert.AreEqual(NightPhase.Report, s.Clock.Phase);
            Assert.AreEqual(1, core.Units(0), "Banked Coals keeps the ore");
            Assert.AreEqual(1, core.Units(1), "and the fuel");
            Assert.AreEqual(1, core.Busy, "and the smelt in progress");

            var glow = MouthGlow();
            var pool = HearthGlowPool();
            for (int i = 0; i < 5; i++)
            {
                yield return null;
                Assert.IsFalse(glow.enabled, "a banked smelt doesn't glow out of the night");
                Assert.IsFalse(pool.enabled, "nor light its hearth");
            }
            night.ContinueToDay();
            Assert.AreEqual(NightPhase.Day, s.Clock.Phase);
            for (int i = 0; i < 5; i++)
            {
                yield return null;
                Assert.IsFalse(glow.enabled, "by Day the mouth stays dark");
                Assert.IsFalse(pool.enabled, "by Day the hearth glow pool stays off");
            }
            Assert.AreEqual(1, core.Busy, "nothing smelts by day");
        }

        /// <summary>The Stoker: a zombie hauler carries ore lying in the yard to the hearth, without the player.</summary>
        [UnityTest]
        public IEnumerator StokerHaulerFeedsTheSmelter()
        {
            yield return LoadScene();
            var s = GameSession.Current;
            s.Stats.AddModifier(new StatModifier(StatId.SmelterBuilt, StatOp.Add, 1, s));
            s.Stats.AddModifier(new StatModifier(StatId.SmelterStoker, StatOp.Add, 1, s));
            s.Stats.AddModifier(new StatModifier(StatId.NightLength, StatOp.Add, 1000, s));
            var nightfall = Object.FindFirstObjectByType<NightController>();
            nightfall.BeginNight();
            yield return nightfall.UntilNightReady(); // nightfall is spread over frames (Task 4)
            RaisedCrew.Rise(GraveyardShift.Gameplay.Minions.MinionRole.Hauler, 1); // Raise Dead is the only spawn now
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var hearth = Smelter.Active.IntakeCentre;
            player.Teleport(new Vector3(hearth.x - 12f, 0.1f, hearth.z - 12f), Quaternion.identity);
            yield return null;
            Assert.AreEqual(NightPhase.Running, s.Clock.Phase);

            var ore = Loot("Loot_IronOre");
            var at = hearth + new Vector3(0f, 0f, -5f);
            Assert.IsFalse(Smelter.Active.OnIntake(at));
            var piece = LootPickup.Spawn(new LootItem(ore), at + Vector3.up * 0.5f, at);

            var ingot = Loot("Loot_IronIngot");
            float t = 0f;
            var core = Smelter.Active.Core;
            while (core.Units(0) + core.Busy == 0 && LooseOf(ingot) == 0 && t < 60f)
            {
                t += Time.deltaTime;
                yield return null;
            }
            Assert.IsTrue(core.Units(0) + core.Busy > 0 || LooseOf(ingot) > 0,
                $"the hauler brought the ore to the smelter (after {t:0.0} s; {HaulerReport(piece)}; ore still loose: {ContainsLoose(piece)}; haulers {Object.FindObjectsByType<GraveyardShift.Gameplay.Minions.MinionBrain>(FindObjectsSortMode.None).Length}, grave stoker stat {s.Stats.GetInt(StatId.SmelterStoker)}, raised {s.Stats.GetInt(StatId.RaiseUntilClockOff)}, built {Smelter.Active.Built}, phase {s.Clock.Phase})");
        }

        /// <summary>
        /// Minions rise round the portal; with the furnace up, the nearest NavMesh to some angles is a cut-off pocket
        /// between the furnace, the dais and the north wall. Every minion must spawn where it can walk to the yard.
        /// </summary>
        [UnityTest]
        public IEnumerator EveryMinionSpawnsConnectedToTheYard()
        {
            yield return LoadScene();
            var s = GameSession.Current;
            s.Stats.AddModifier(new StatModifier(StatId.SmelterBuilt, StatOp.Add, 1, s));
            s.Stats.AddModifier(new StatModifier(StatId.NightLength, StatOp.Add, 1000, s));
            var nightfall = Object.FindFirstObjectByType<NightController>();
            nightfall.BeginNight();
            yield return nightfall.UntilNightReady(); // nightfall is spread over frames (Task 4)
            var brains = RaisedCrew.Rise(GraveyardShift.Gameplay.Minions.MinionRole.Hauler, 24); // Raise Dead is the only spawn now: 24 raised beside the graves in turn
            yield return null;
            Assert.AreEqual(NightPhase.Running, s.Clock.Phase);

            var hearth = Smelter.Active.IntakeCentre;
            Assert.IsTrue(UnityEngine.AI.NavMesh.SamplePosition(hearth + new Vector3(0f, 0f, -5f), out var yard, 2f, UnityEngine.AI.NavMesh.AllAreas));
            Assert.GreaterOrEqual(brains.Count, 24);
            var path = new UnityEngine.AI.NavMeshPath();
            foreach (var b in brains)
            {
                UnityEngine.AI.NavMesh.CalculatePath(b.transform.position, yard.position, UnityEngine.AI.NavMesh.AllAreas, path);
                Assert.AreEqual(UnityEngine.AI.NavMeshPathStatus.PathComplete, path.status,
                    $"{b.name} spawned at {b.transform.position}, cut off from the yard");
            }
        }

        /// <summary>
        /// Post-playtest fix (2026-11-21): grave mounds were on the minion NavMesh (a summon scaled every grave to zero
        /// before the bake, and the low mound box was walkable). The night's bake now runs before the summons and each
        /// grave's colliders bake Not Walkable: no NavMesh over a grave's pit, and diggers still dig graves from beside
        /// them.
        /// </summary>
        [UnityTest]
        public IEnumerator GravesAreOffTheMinionNavMesh_AndDiggersStillDigThem()
        {
            yield return LoadScene();
            var s = GameSession.Current;
            s.Stats.AddModifier(new StatModifier(StatId.NightLength, StatOp.Add, 1000, s));
            int opened = 0;
            void OnOpened(Grave _) => opened++;
            Grave.Opened += OnOpened;
            try
            {
                var nightfall = Object.FindFirstObjectByType<NightController>();
                nightfall.BeginNight();
                yield return nightfall.UntilNightReady(); // nightfall is spread over frames (Task 4)
                float end = Time.time + 2.5f;
                while (Time.time < end) yield return null; // the summon wave
                Assert.Greater(Grave.All.Count, 0);
                foreach (var g in Grave.All)
                {
                    // The pit's middle and both ends: no walkable NavMesh within 0.35 m.
                    var len = g.transform.forward * (g.PitSize.y * 0.35f);
                    foreach (var p in new[] { g.transform.position, g.transform.position + len, g.transform.position - len })
                        Assert.IsFalse(UnityEngine.AI.NavMesh.SamplePosition(p, out var hit, 0.35f, UnityEngine.AI.NavMesh.AllAreas),
                            $"the NavMesh covers {g.name} at {p} (hit {hit.position})");
                }

                // Diggers stand beside the graves and dig them out.
                var brains = RaisedCrew.Rise(GraveyardShift.Gameplay.Minions.MinionRole.Digger, 3); // Raise Dead is the only spawn now
                Assert.GreaterOrEqual(brains.Count, 3, "the diggers rose");
                float giveUp = Time.time + 60f;
                while (opened < 2 && Time.time < giveUp) yield return null;
                Assert.GreaterOrEqual(opened, 2, "the diggers dug graves out");
            }
            finally { Grave.Opened -= OnOpened; }
        }

        /// <summary>
        /// Fix round 1 (2026-11-21): with every upgrade bought (all districts open, every plot, all minions), every
        /// grave and every breakable (yard trees, crosses, district trees and ore) has a NavMesh point within the
        /// minions' reach of it (MinionBrain.ReachOf, flat), and a complete path to that point from the portal's base.
        /// The graves and nodes are obstacles in the bake now, so this is what keeps them workable.
        /// </summary>
        [UnityTest]
        public IEnumerator EveryGraveAndNodeIsReachableFromThePortal()
        {
            var edition = Edition.Current;
            Edition.Current = EditionKind.Full; // the whole map (before the scene loads: GameSession picks its cap in Awake)
            try
            {
                yield return ReachableFromThePortal();
            }
            finally { Edition.Current = edition; }
        }

        static IEnumerator ReachableFromThePortal()
        {
            yield return LoadScene();
            var s = GameSession.Current;
            LateGameSetup.BuyEverything(s); // every district open (the test needs a raised minion's dig reach: raised below)
            LateGameSetup.LongNight(s);
            yield return null;
            var nightfall = Object.FindFirstObjectByType<NightController>();
            nightfall.BeginNight();
            yield return nightfall.UntilNightReady(); // nightfall is spread over frames (Task 4)
            // The summon wave: wait until every grave and node has arrived (each joins its registry when it has).
            int allGraves = Object.FindObjectsByType<Grave>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Length;
            for (float giveUp = Time.realtimeSinceStartup + 20f; Time.realtimeSinceStartup < giveUp;)
            {
                yield return null;
                if (Grave.All.Count >= allGraves) break;
            }
            for (int i = 0; i < 10; i++) yield return null;
            Assert.AreEqual(allGraves, Grave.All.Count, "every grave arrived");
            var raised = RaisedCrew.Rise(GraveyardShift.Gameplay.Minions.MinionRole.Digger, 1); // Raise Dead is the only spawn now
            Assert.AreEqual(1, raised.Count, "a digger was raised");
            var brain = raised[0];
            float digReach = brain.DigReach;
            Assert.IsTrue(UnityEngine.AI.NavMesh.SamplePosition(Portal.Active.BaseCentre, out var from, 3f, UnityEngine.AI.NavMesh.AllAreas), "NavMesh at the portal");

            var path = new UnityEngine.AI.NavMeshPath();
            var failures = new System.Collections.Generic.List<string>();
            int checkedTargets = 0;
            void Check(IWorkTarget t, Vector3 at, string name)
            {
                checkedTargets++;
                float reach = GraveyardShift.Gameplay.Minions.MinionBrain.ReachOf(t, digReach);
                // The nearest NavMesh within reach (a little vertical room: mounds and the dais sit above the lawn).
                if (!UnityEngine.AI.NavMesh.SamplePosition(at, out var hit, reach + 0.5f, UnityEngine.AI.NavMesh.AllAreas))
                { failures.Add($"{name} at {at}: no NavMesh near"); return; }
                var d = hit.position - at;
                d.y = 0f;
                if (d.magnitude > reach) { failures.Add($"{name} at {at}: nearest NavMesh {d.magnitude:0.00} m, reach {reach:0.00}"); return; }
                UnityEngine.AI.NavMesh.CalculatePath(from.position, hit.position, UnityEngine.AI.NavMesh.AllAreas, path);
                if (path.status != UnityEngine.AI.NavMeshPathStatus.PathComplete) failures.Add($"{name} at {at}: no path from the portal ({path.status})");
            }
            int graves = 0;
            foreach (var g in Grave.All) { Check(g, g.transform.position, g.name); graves++; }
            int nodes = 0;
            foreach (var b in WorkRegistry.Breakables)
                if (b != null && b.IsWorkable) { Check(b, b.transform.position, b.name); nodes++; }
            var map = Object.FindFirstObjectByType<GraveyardShift.Gameplay.Districts.DistrictMap>();
            Assert.Greater(graves, 60, $"graves across the open districts ({map.UnlockedCount} of {map.Count} open, {s.Stats.GetInt(StatId.PlotCount)} PlotCount)");
            Assert.Greater(nodes, 40, "trees, crosses and ore");
            Assert.IsEmpty(failures, $"{failures.Count} of {checkedTargets} targets out of the minions' reach:\n" + string.Join("\n", failures));
        }

        /// <summary>
        /// Fix round 1 (2026-11-21): refused ore lying on a full hearth is released at dawn like any loose loot, so the
        /// newsletter counts it as left in the yard, even with Banked Coals (which keeps only what is inside the smelter).
        /// </summary>
        [UnityTest]
        public IEnumerator RefusedOreOnAFullHearthIsLeftInTheYard()
        {
            yield return BuiltNight();
            var s = GameSession.Current;
            s.Stats.AddModifier(new StatModifier(StatId.SmelterKeep, StatOp.Add, 1, s)); // Banked Coals
            var core = Smelter.Active.Core;
            var ore = Loot("Loot_IronOre");
            for (int i = 0; i < SmelterCoreMax; i++) SetOnHearth(ore, new Vector3((i % 4 - 1.5f) * 0.3f, 0f, (i / 4 - 0.5f) * 0.4f));
            for (float t = 0f; t < 3f && core.Units(0) < SmelterCoreMax; t += Time.deltaTime) yield return null;
            Assert.AreEqual(SmelterCoreMax, core.Units(0), "the hearth is full");
            var ninth = SetOnHearth(ore, Vector3.zero);
            for (float t = 0f; t < 0.5f; t += Time.deltaTime) yield return null;
            Assert.IsTrue(Smelter.Active.Holds(ninth), "the ninth ore is refused and lies on the hearth");

            var night = Object.FindFirstObjectByType<NightController>();
            night.EndNight();
            var r = night.LastReport;
            var value = LootValue.Evaluate(new LootItem(ore), s.Stats);
            Assert.AreEqual(1, r.ItemsLeft, "the refused ore is left in the yard");
            Assert.AreEqual(value.power, r.LeftValue.power, 1e-6, "valued in Power only, as the portal pays");
            Assert.AreEqual(0.0, r.LeftValue.metal, "ore's Metal is not counted: it goes on orders, never in the wallet");
            Assert.IsFalse(ContainsLoose(ninth), "and dawn cleared it");
            Assert.AreEqual(SmelterCoreMax, core.Units(0), "Banked Coals kept what was inside");
        }

        /// <summary>
        /// Fix round 1 (2026-11-21): E on refused ore lying on a full hearth picks it up when it fits (the E-refusal
        /// change briefly checked "the hearth's" first and tossed instead, so the ore could never come back off).
        /// </summary>
        [UnityTest]
        public IEnumerator PlayerPicksRefusedOreOffAFullHearth()
        {
            yield return BuiltNight();
            var core = Smelter.Active.Core;
            var ore = Loot("Loot_IronOre");
            for (int i = 0; i < SmelterCoreMax; i++) SetOnHearth(ore, new Vector3((i % 4 - 1.5f) * 0.3f, 0f, (i / 4 - 0.5f) * 0.4f));
            for (float t = 0f; t < 3f && core.Units(0) < SmelterCoreMax; t += Time.deltaTime) yield return null;
            Assert.AreEqual(SmelterCoreMax, core.Units(0), "the hearth is full");
            var ninth = SetOnHearth(ore, Vector3.zero);
            for (float t = 0f; t < 0.5f; t += Time.deltaTime) yield return null;
            Assert.IsTrue(Smelter.Active.Holds(ninth), "the ninth ore is refused and lies on the hearth");

            // Stand in front of the hearth, away from the furnace, and look down at the ore.
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var verbs = Object.FindFirstObjectByType<PlayerVerbs>();
            var carry = player.GetComponentInChildren<CarryStack>();
            var hud = Object.FindFirstObjectByType<GraveyardShift.UI.GreyboxHud>();
            var hearth = Smelter.Active.IntakeCentre;
            var away = hearth - Smelter.Active.transform.Find("Furnace").position;
            away.y = 0f;
            away.Normalize();
            var stand = hearth + away * 2.2f;
            player.Teleport(new Vector3(stand.x, hearth.y + 0.1f, stand.z), Quaternion.LookRotation(-away));
            yield return null;
            var cam = verbs.GetComponentInChildren<Camera>();
            var target = ninth.transform.position + Vector3.up * 0.15f;
            var flat = target - cam.transform.position;
            float drop = -flat.y;
            flat.y = 0f;
            var pitch = typeof(FirstPersonMotor).GetField("_pitch", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            Assert.IsNotNull(pitch, "FirstPersonMotor._pitch was renamed: update this test");
            pitch.SetValue(player, Mathf.Atan2(drop, flat.magnitude) * Mathf.Rad2Deg);
            yield return null;
            yield return null;
            Assert.AreSame(ninth, verbs.LookedAtLoot, "the crosshair is on the refused ore");
            Assert.AreEqual(0, carry.Count);
            Assert.IsFalse(verbs.WouldRefuse(ninth));
            Assert.AreEqual(hud.InteractKeyLabel, hud.LootHint(), "the Interact key, as a key cap");
            Assert.IsTrue(verbs.Interact(), "E picks it up");
            Assert.AreEqual(1, carry.Count);
            Assert.AreSame(ninth, carry.Top, "the refused ore is in your arms, not tossed");
        }

        static string HaulerReport(LootPickup piece)
        {
            var brain = Object.FindFirstObjectByType<GraveyardShift.Gameplay.Minions.MinionBrain>();
            if (brain == null) return "no hauler";
            var state = typeof(GraveyardShift.Gameplay.Minions.MinionBrain)
                .GetField("_state", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.GetValue(brain);
            var agent = brain.GetComponent<UnityEngine.AI.NavMeshAgent>();
            string nav = agent == null ? "no agent"
                : $"onMesh {agent.isOnNavMesh}, path {agent.pathStatus}, remaining {agent.remainingDistance:0.0}, dest {agent.destination}";
            return $"hauler {state} at {brain.transform.position} ({nav}); ore at {(piece != null ? piece.transform.position.ToString() : "gone")}";
        }

        /// <summary>
        /// Buying the smelter moves no grave (owner: grave spots fixed per unlock): the yard's plot list is the same,
        /// element by element, before and after it is built, and no plot's grave footprint comes within the generator's 0.9 m decor clearance of the pad.
        /// </summary>
        [UnityTest]
        public IEnumerator PlotsIdenticalBeforeAndAfterBuilding()
        {
            yield return LoadScene();
            var s = GameSession.Current;
            var generator = Object.FindFirstObjectByType<GraveyardGenerator>();
            var smelter = Smelter.Active;
            Assert.IsFalse(smelter.Built);
            var before = generator.YardPlotPositions(s.Config);
            Assert.Greater(before.Count, 0);

            s.Stats.AddModifier(new StatModifier(StatId.SmelterBuilt, StatOp.Add, 1, s));
            yield return null;
            yield return null;
            Assert.IsTrue(smelter.Built, "the smelter is built");
            var furnaceColliders = smelter.transform.Find("Furnace").GetComponentsInChildren<Collider>(false);
            Assert.Greater(furnaceColliders.Length, 0, "the furnace has colliders");
            var padBox = smelter.GetComponent<Collider>().bounds;
            foreach (var c in furnaceColliders)
            {
                Assert.IsTrue(c.enabled && c.gameObject.activeInHierarchy, $"furnace collider {c.name} is active when the plots are measured");
                var cb = c.bounds;
                const float Eps = 0.001f;
                Assert.IsTrue(cb.min.x >= padBox.min.x - Eps && cb.max.x <= padBox.max.x + Eps && cb.min.z >= padBox.min.z - Eps && cb.max.z <= padBox.max.z + Eps,
                    $"furnace collider {c.name} {cb} lies inside the pad's box {padBox}");
            }
            // The body is as deep as the model (its porch included), so the player doesn't walk into the mouth.
            var model = ModelBounds(smelter.transform.Find("Furnace/Visual"), PrefabModel());
            var bodyBox = smelter.transform.Find("Furnace").GetComponent<Collider>().bounds;
            Assert.GreaterOrEqual(Mathf.Min(bodyBox.size.x, bodyBox.size.z), Mathf.Min(model.size.x, model.size.z) - 0.05f,
                $"the furnace collider {bodyBox.size} is as deep as the model {model.size}");

            var after = generator.YardPlotPositions(s.Config);
            Assert.AreEqual(before.Count, after.Count, "same number of plots");
            for (int i = 0; i < before.Count; i++)
                Assert.AreEqual(before[i], after[i], $"plot {i} did not move");

            var pad = smelter.GetComponent<Collider>().bounds;
            var grown = pad;
            grown.Expand(new Vector3(1.8f, 0f, 1.8f)); // 0.9 m (GraveyardGenerator.decorClearance) each side
            foreach (var p in after)
            {
                // The grave's footprint (the biggest, a family plot, with rim and headstone) in world XZ.
                var grave = new Bounds(new Vector3(p.x, pad.center.y, p.z),
                    new Vector3(GraveyardGenerator.GraveHalf.x * 2f, pad.size.y, GraveyardGenerator.GraveHalf.y * 2f));
                Assert.IsFalse(grown.Intersects(grave), $"plot at {p} is within 0.9 m of the smelter pad {pad}");
            }
        }

        /// <summary>
        /// The yard's fixed plots (world x, z), in the generator's order, as dumped from the scene on 2026-11-20 before
        /// critic pass 16 grew the smelter pad. PlotsIdenticalBeforeAndAfterBuilding compares the scene with itself
        /// (the generator simply drops any cell near the pad, so a bigger pad would quietly swap plots and still pass);
        /// this pins the list itself. If a deliberate layout change moves a plot, update this list on purpose.
        /// </summary>
        static readonly Vector2[] PinnedYardPlots =
        {
            new(-6.6f, 14f), new(-6.6f, 10f), new(6.6f, 10f), new(-9.9f, 14f), new(9.9f, 14f), new(0f, 6f),
            new(-9.9f, 10f), new(9.9f, 10f), new(-6.6f, 6f), new(6.6f, 6f), new(-9.9f, 6f), new(9.9f, 6f),
            new(0f, 2f), new(-6.6f, 2f), new(6.6f, 2f), new(-9.9f, 2f), new(9.9f, 2f), new(-6.6f, -2f),
            new(6.6f, -2f), new(-9.9f, -2f), new(9.9f, -2f), new(6.6f, -6f), new(-9.9f, -6f), new(9.9f, -6f),
            new(6.6f, -10f), new(-9.9f, -10f), new(9.9f, -10f), new(-9.9f, -14f), new(9.9f, -14f),
        };

        [UnityTest]
        public IEnumerator YardPlotsArePinned()
        {
            yield return LoadScene();
            var s = GameSession.Current;
            var generator = Object.FindFirstObjectByType<GraveyardGenerator>();
            // The layout is the grid's, whatever the cap (balance pass 2026-11-20: the starting yard opens 12 of its
            // 29 cells). Read it from a copy of the config with the cap lifted, so the asset is never touched.
            var lifted = Object.Instantiate(s.Config);
            try
            {
                lifted.startYardPlotCap = 1000;
                var plots = generator.YardPlotPositions(lifted);
                Assert.AreEqual(PinnedYardPlots.Length, plots.Count, "the yard's grid fits exactly the pinned plots");
                for (int i = 0; i < plots.Count; i++)
                {
                    Assert.AreEqual(PinnedYardPlots[i].x, plots[i].x, 0.01f, $"plot {i} x ({plots[i]})");
                    Assert.AreEqual(PinnedYardPlots[i].y, plots[i].z, 0.01f, $"plot {i} z ({plots[i]})");
                }
            }
            finally { Object.Destroy(lifted); }

            // The cap opens the first plots of that layout, nearest the portal first.
            int cap = s.Config.startYardPlotCap;
            Assert.LessOrEqual(cap, PinnedYardPlots.Length, "startYardPlotCap is never more than the grid holds");
            var capped = generator.YardPlotPositions(s.Config);
            Assert.AreEqual(cap, capped.Count, "the capped yard opens startYardPlotCap plots");
            for (int i = 0; i < capped.Count; i++)
            {
                Assert.AreEqual(PinnedYardPlots[i].x, capped[i].x, 0.01f, $"capped plot {i} x ({capped[i]})");
                Assert.AreEqual(PinnedYardPlots[i].y, capped[i].z, 0.01f, $"capped plot {i} z ({capped[i]})");
            }
        }

        /// <summary>
        /// Ingots land clear of every yard grave (its footprint with rim and headstone): the output point plus the
        /// spread plus the bar's half-diagonal (it spins while it rests) stays outside each plot's box.
        /// </summary>
        [UnityTest]
        public IEnumerator IngotsLandOffTheGraves()
        {
            yield return LoadScene();
            var s = GameSession.Current;
            var generator = Object.FindFirstObjectByType<GraveyardGenerator>();
            var output = Smelter.Active.OutputPoint;
            float reach = Smelter.Active.OutputSpread + 0.262f; // the 0.48 x 0.21 m bar's half-diagonal
            var half = GraveyardGenerator.GraveHalf;
            foreach (var p in generator.YardPlotPositions(s.Config))
            {
                bool overlaps = Mathf.Abs(output.x - p.x) < half.x + reach && Mathf.Abs(output.z - p.z) < half.y + reach;
                Assert.IsFalse(overlaps, $"ingots from {output} (reach {reach} m) can land on the grave at {p}");
            }
            var furnace = Smelter.Active.transform.Find("Furnace").GetComponent<BoxCollider>();
            var body = furnace.bounds; // inactive until built: compute from the collider's own frame
            var c = furnace.transform.TransformPoint(furnace.center);
            var e = Vector3.Scale(furnace.size * 0.5f, furnace.transform.lossyScale);
            float dx = Mathf.Abs(output.x - c.x) - e.x;
            Assert.Greater(dx, reach - 0.05f, $"ingots land clear of the furnace's side (gap {dx:0.00} m, body {body})");
        }

        static readonly int SmelterCoreMax = GraveyardShift.Core.Stations.StationRecipes.Smelter.inputs[0].capacity;

        static bool ContainsLoose(LootPickup p)
        {
            foreach (var l in LootPickup.Loose)
                if (l == p) return true;
            return false;
        }
    }
}
