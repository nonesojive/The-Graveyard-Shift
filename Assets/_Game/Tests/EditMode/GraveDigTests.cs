using System.Linq;
using GraveyardShift.Core.Rng;
using GraveyardShift.Data;
using GraveyardShift.Gameplay;
using NUnit.Framework;
using UnityEngine;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The loot lies in the grave under the dirt while it is dug, and can be picked up where it lies once the
    /// grave is dug out (owner, 2026-11-17).
    /// </summary>
    public class GraveDigTests
    {
        GameObject _go;
        GraveTypeDef _type;
        LootDef _bones;

        [SetUp]
        public void SetUp()
        {
            LootPickup.ReleaseAllLoose();
            _bones = ScriptableObject.CreateInstance<LootDef>();
            _type = ScriptableObject.CreateInstance<GraveTypeDef>();
            _type.digTime = 2f;
            _type.goodsRolls = 0;
            _type.remainsTable = new[] { new LootEntry { loot = _bones, weight = 1f } };
            _go = new GameObject("Grave");
            _go.AddComponent<Grave>().Init(_type, new RngStream(42));
        }

        [TearDown]
        public void TearDown()
        {
            LootPickup.ReleaseAllLoose(); // back to the pool (destroying them would leave dead ones in it)
            Object.DestroyImmediate(_go);
            Object.DestroyImmediate(_type);
            Object.DestroyImmediate(_bones);
        }

        static LootPickup[] InWorld() =>
            Object.FindObjectsByType<LootPickup>(FindObjectsSortMode.None).Where(p => p.gameObject.activeInHierarchy).ToArray();

        [Test]
        public void UntouchedGrave_HoldsNothingYet()
        {
            Assert.AreEqual(0, InWorld().Length);
        }

        [Test]
        public void HalfDug_LootLiesInTheGrave_ButCannotBeTaken()
        {
            var grave = _go.GetComponent<Grave>();
            Assert.IsFalse(grave.ApplyDig(1f, 1f));
            var inGrave = InWorld();
            Assert.AreEqual(1, inGrave.Length);
            Assert.AreSame(_bones, inGrave[0].Item.Def);
            Assert.IsFalse(inGrave[0].IsCollectable);
            Assert.AreEqual(0, LootPickup.Loose.Count);
        }

        [Test]
        public void TheDirtInThePitGoesDownAsTheGraveIsDug()
        {
            var grave = _go.GetComponent<Grave>();
            Assert.AreEqual(1f, grave.DirtLevel);
            grave.ApplyDig(1f, 1f); // half dug
            Assert.That(grave.DirtLevel, Is.InRange(0.3f, 0.5f));
            grave.ApplyDig(1f, 1f);
            Assert.AreEqual(0f, grave.DirtLevel, "all the dirt is out once the grave is dug");
        }

        [Test]
        public void DugOut_LootStaysInTheGrave_AndCanBeTaken()
        {
            var grave = _go.GetComponent<Grave>();
            grave.ApplyDig(1f, 1f);
            Assert.IsTrue(grave.ApplyDig(1f, 1f));
            Assert.AreEqual(1, LootPickup.Loose.Count);
            var p = LootPickup.Loose[0];
            Assert.IsTrue(p.IsCollectable);
            var flat = p.transform.position - _go.transform.position;
            flat.y = 0f;
            Assert.Less(flat.magnitude, 0.6f, "the loot lies in the grave, not thrown out of it");
        }

        [Test]
        public void BuriedLoot_HasNoCue_UntilTheGraveIsDugOut()
        {
            var grave = _go.GetComponent<Grave>();
            grave.ApplyDig(1f, 1f);
            var buried = InWorld()[0];
            Assert.AreEqual(LootCue.Level.Off, buried.Cue, "buried loot can't be taken yet: no cue");
            grave.ApplyDig(1f, 1f);
            Assert.AreEqual(LootCue.Level.On, buried.Cue, "dug out, it lies loose in the pit: the cue comes on");
        }

        /// <summary>
        /// Playtest 2026-11-20 ("a dug grave is pitch black"): the outline pass is drawn before the opaques, before any
        /// grave Opening marks the stencil, so a ground slab's inverted hull drew its underside in near-black across
        /// every pit and hid the pit behind it. Ground materials must not draw that pass.
        /// </summary>
        [Test]
        public void GroundMaterials_DrawNoOutlineOverThePits()
        {
            foreach (var path in EditorTools.GroundCutout.KnownGround)
            {
                var m = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(path);
                Assert.IsNotNull(m, path);
                Assert.IsFalse(m.GetShaderPassEnabled(EditorTools.GroundCutout.OutlinePass), $"{path} draws its outline pass over the pits");
                Assert.AreEqual((float)UnityEngine.Rendering.CompareFunction.NotEqual, m.GetFloat("_StencilComp"), $"{path} isn't cut by grave openings");
            }
        }

        /// <summary>
        /// The same rule read off the built scene, not a hand-written list: every ground renderer a grave can be cut into
        /// (the yard's <c>Ground/*</c> slabs, <c>OuterGround</c>, and each district's <c>Slab</c>, <c>Path</c> and
        /// <c>Plaza</c>) draws no outline pass, is cut by the openings' stencil and casts no shadow. A new ground piece
        /// or material that skips <c>GroundCutout.MarkGround</c> fails here.
        /// </summary>
        [Test]
        public void SceneGroundRenderers_AreMarkedGround()
        {
            LootPickup.ReleaseAllLoose();
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/_Game/Scenes/Graveyard.unity", UnityEditor.SceneManagement.OpenSceneMode.Single);
            int yard = 0, outer = 0, district = 0;
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var parent = r.transform.parent;
                bool inDistrict = r.GetComponentInParent<Gameplay.Districts.District>(true) != null;
                bool isGround;
                if (inDistrict) isGround = r.name is "Slab" or "Path" or "Plaza";
                else if (parent != null && parent.name == "OuterGround") { isGround = true; outer++; }
                else if (parent != null && parent.name == "Ground" && parent.parent != null && parent.parent.GetComponent<GraveyardGenerator>() != null) { isGround = true; yard++; }
                else isGround = false;
                if (!isGround) continue;
                if (inDistrict) district++;
                Assert.AreEqual(UnityEngine.Rendering.ShadowCastingMode.Off, r.shadowCastingMode, $"{Path(r)} casts a shadow over the pits");
                foreach (var m in r.sharedMaterials)
                {
                    Assert.IsNotNull(m, $"{Path(r)} has a missing material");
                    Assert.IsFalse(m.GetShaderPassEnabled(EditorTools.GroundCutout.OutlinePass), $"{Path(r)} ({m.name}) draws its outline pass over the pits");
                    Assert.IsTrue(m.HasProperty("_StencilComp"), $"{Path(r)} ({m.name}) has no stencil to be cut by");
                    Assert.AreEqual((float)UnityEngine.Rendering.CompareFunction.NotEqual, m.GetFloat("_StencilComp"), $"{Path(r)} ({m.name}) isn't cut by grave openings");
                }
            }
            Assert.AreEqual(4, yard, "the yard's four ground slabs");
            Assert.AreEqual(4, outer, "the four OuterGround slabs");
            Assert.Greater(district, 13, "every district's slab, paths and plazas");
            UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single);
            // The scene change destroyed the pool's pickups: forget them so the next test doesn't reuse a dead one.
            typeof(LootPickup).GetMethod("ResetStatics", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).Invoke(null, null);
        }

        static readonly string[] GraveSets =
        {
            "Assets/_Game/Art/Prefabs/Game/PF_GraveSet_Shallow.prefab",
            "Assets/_Game/Art/Prefabs/Game/PF_GraveSet_Plain.prefab",
            "Assets/_Game/Art/Prefabs/Game/PF_GraveSet_FamilyPlot.prefab",
        };

        /// <summary>
        /// Playtest 2026-11-21 ("after the first 3 digs it stops looking like dirt and is just a black"): the mound was
        /// squashed to a y scale of exactly 0 once flat (progress 0.4, the fourth of a shallow grave's eight blows) and
        /// kept rendering. A zero-height transform has no inverse, so its normals (and its outline hull) degenerate and
        /// the flattened mound, wider than the hole and sinking with the fill, drew a near-black oval over the pit.
        /// A flat mound must be hidden, never drawn at zero height.
        /// </summary>
        [Test]
        public void FlatMound_IsHidden_NotDrawnAtZeroHeight()
        {
            foreach (var path in GraveSets)
            {
                var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(path);
                Assert.IsNotNull(prefab, path);
                var go = Object.Instantiate(prefab);
                try
                {
                    var grave = go.GetComponent<Grave>();
                    grave.Init(_type, new RngStream(7));
                    var mound = go.transform.Find("Mound");
                    Assert.IsNotNull(mound, path);
                    var drawn = mound.GetComponentsInChildren<Renderer>(true);
                    Assert.IsNotEmpty(drawn, path);
                    bool hidden = false;
                    for (int blow = 1; blow <= 8; blow++)
                    {
                        grave.ApplyDig(_type.digTime / 8f * 0.999f, 1f);
                        if (!mound.gameObject.activeInHierarchy || drawn.All(r => !r.enabled)) { hidden = true; continue; }
                        Assert.Greater(mound.localScale.y, 0.001f, $"{path}: blow {blow} draws the mound at zero height over the pit");
                    }
                    grave.Init(_type, new RngStream(8));
                    Assert.IsTrue(drawn.All(r => r.enabled), $"{path}: the next night's grave shows its mound again");
                    Assert.IsTrue(hidden, $"{path}: the flat mound is still shown near the end of the dig");
                }
                finally
                {
                    LootPickup.ReleaseAllLoose();
                    Object.DestroyImmediate(go);
                }
            }
        }

        /// <summary>
        /// Same playtest: with the mound gone the pit still went near-black as the fill sank, because the pit's own wall
        /// boxes cast the moon's shadow over the fill and the floor (the ground already casts none for that reason).
        /// The pit's insides must cast no shadow into it, and the pit earth must not drop to the shader's near-black
        /// floor where the moon doesn't reach it.
        /// </summary>
        [Test]
        public void PitInsides_CastNoShadowIntoThePit_AndStayEarthColoured()
        {
            foreach (var path in GraveSets)
            {
                var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(path);
                var plot = prefab.transform.Find("Plot");
                Assert.IsNotNull(plot, path);
                int pit = 0;
                foreach (var r in plot.GetComponentsInChildren<Renderer>(true))
                {
                    bool inside = r.name.StartsWith("Pit") || r.transform.parent.name == "DirtFill";
                    if (!inside) continue;
                    pit++;
                    Assert.AreEqual(UnityEngine.Rendering.ShadowCastingMode.Off, r.shadowCastingMode, $"{path}/{r.name} shadows the pit");
                    var m = r.sharedMaterial;
                    // What the shader's shadow floor gives this earth where neither moon nor lantern reaches.
                    var c = m.GetColor("_BaseColor") * m.GetColor("_ShadowTint") * m.GetFloat("_ShadowFloor");
                    float lum = 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;
                    Assert.Greater(lum, 0.09f, $"{path}/{r.name} ({m.name}) goes near-black in shadow: {c}");
                    Assert.Greater(c.r, c.b, $"{path}/{r.name} ({m.name}) reads purple, not earth, in shadow: {c}");
                }
                // Draw-call pass (2026-11-24): the four walls and the floor are one merged mesh, "PitInsides".
                Assert.AreEqual(2, pit, $"{path}: the walls and floor (merged) and the fill");
            }
        }

        static string Path(Component c)
        {
            var t = c.transform;
            string p = t.name;
            for (t = t.parent; t != null; t = t.parent) p = t.name + "/" + p;
            return p;
        }

        /// <summary>
        /// The loot cue is the Toon shader's rim (LootCue swaps in copies with _RimColor set): a loot model drawn by a
        /// material without one would show no cue at all. Every loot prefab's renderers must support it.
        /// </summary>
        [Test]
        public void EveryLootPrefab_SupportsTheRimCue()
        {
            int prefabs = 0;
            foreach (var guid in UnityEditor.AssetDatabase.FindAssets("t:LootDef", new[] { "Assets/_Game/Data" }))
            {
                var def = UnityEditor.AssetDatabase.LoadAssetAtPath<LootDef>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
                if (def == null || def.prefab == null) continue;
                prefabs++;
                var renderers = def.prefab.GetComponentsInChildren<Renderer>(true).Where(r => r is MeshRenderer || r is SkinnedMeshRenderer).ToArray();
                Assert.IsNotEmpty(renderers, $"{def.name}: its prefab draws nothing");
                foreach (var r in renderers)
                    foreach (var m in r.sharedMaterials)
                    {
                        Assert.IsNotNull(m, $"{def.name}/{r.name}: missing material");
                        Assert.IsTrue(m.HasProperty("_RimColor") && m.HasProperty("_RimStrength") && m.HasProperty("_RimPower"),
                            $"{def.name}/{r.name}: {m.name} ({m.shader.name}) has no rim, so the loot cue can't show on it");
                    }
            }
            Assert.Greater(prefabs, 10, "the loot has its models");
        }
    }
}
