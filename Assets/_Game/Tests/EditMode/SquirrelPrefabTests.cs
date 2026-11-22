using System.Collections.Generic;
using System.IO;
using GraveyardShift.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The intro's squirrel (<see cref="SquirrelSetup"/>): Zenthrall's model lives only in the git-ignored
    /// <c>Assets/_ThirdPartyPaid/Zenthrall/</c>, so on a clone without it these tests are ignored, not failed.
    /// With it: a Generic rig, the Alert, Hop and Idle clips as named clips, Idle the default state, Alert and Hop
    /// reachable by trigger, and sampling Alert and Hop really moves the bones.
    /// </summary>
    public class SquirrelPrefabTests
    {
        static GameObject Prefab()
        {
            if (!File.Exists(SquirrelSetup.ModelPath)) Assert.Ignore("Zenthrall squirrel not on this machine (git-ignored)");
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(SquirrelSetup.PrefabPath);
            Assert.IsNotNull(go, $"{SquirrelSetup.PrefabPath} exists (Graveyard Shift/Art/Build Squirrel)");
            return go;
        }

        [Test]
        public void Model_IsGeneric_WithTheClipsKept()
        {
            Prefab();
            var mi = (ModelImporter)AssetImporter.GetAtPath(SquirrelSetup.ModelPath);
            Assert.AreEqual(ModelImporterAnimationType.Generic, mi.animationType);
            foreach (var name in new[] { SquirrelSetup.Idle, SquirrelSetup.Alert, SquirrelSetup.Hop })
                Assert.IsNotNull(SquirrelSetup.Clip(name), name);
        }

        [Test]
        public void Controller_StartsInIdle_AndTriggersAlertAndHop()
        {
            var animator = Prefab().GetComponentInChildren<Animator>();
            Assert.IsNotNull(animator);
            var ac = (UnityEditor.Animations.AnimatorController)animator.runtimeAnimatorController;
            Assert.IsNotNull(ac);
            var sm = ac.layers[0].stateMachine;
            Assert.AreEqual("Idle", sm.defaultState.name);
            var targets = new HashSet<string>();
            foreach (var t in sm.anyStateTransitions) targets.Add(t.destinationState.name + ":" + t.conditions[0].parameter);
            CollectionAssert.IsSupersetOf(targets, new[] { "Alert:Alert", "Hop:Hop", "Idle:Idle" });
            Assert.IsFalse(animator.applyRootMotion);
        }

        [Test]
        public void Renderer_UsesTheToonShader_OnItsOwnPointFilteredSkin()
        {
            var r = Prefab().GetComponentInChildren<SkinnedMeshRenderer>();
            Assert.IsNotNull(r);
            Assert.AreEqual("GraveyardShift/Toon", r.sharedMaterial.shader.name);
            var tex = r.sharedMaterial.GetTexture("_BaseMap");
            Assert.AreEqual(SquirrelSetup.SkinPath, AssetDatabase.GetAssetPath(tex));
            Assert.AreEqual(FilterMode.Point, tex.filterMode);
        }

        [TestCase(SquirrelSetup.Alert)]
        [TestCase(SquirrelSetup.Hop)]
        public void Clip_MovesTheBones(string clipName)
        {
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(Prefab());
            try
            {
                var body = inst.GetComponentInChildren<Animator>().gameObject;
                var smr = inst.GetComponentInChildren<SkinnedMeshRenderer>();
                var clip = SquirrelSetup.Clip(clipName);
                Assert.Greater(clip.length, 0.05f, clipName + " has length");
                clip.SampleAnimation(body, 0f);
                var start = Pose(smr.bones);
                float moved = 0f;
                for (int i = 1; i <= 8; i++)
                {
                    clip.SampleAnimation(body, clip.length * i / 8f);
                    var now = Pose(smr.bones);
                    for (int b = 0; b < now.Length; b++)
                        moved = Mathf.Max(moved, Quaternion.Angle(start[b], now[b]));
                }
                Assert.Greater(moved, 5f, $"{clipName}: the largest bone turn over the clip (degrees)");
                TestContext.WriteLine($"{clipName}: length {clip.length:0.00} s, largest bone turn {moved:0.0} deg, {smr.bones.Length} bones");
            }
            finally { Object.DestroyImmediate(inst); }
        }

        static Quaternion[] Pose(Transform[] bones)
        {
            var q = new Quaternion[bones.Length];
            for (int i = 0; i < bones.Length; i++) q[i] = bones[i].localRotation;
            return q;
        }
    }
}
