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
