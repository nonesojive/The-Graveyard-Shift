using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// Linda's model (intro/onboarding Task 8): <c>PF_Linda</c>, built by <c>LindaSetup</c> from the mailman's body
    /// (Asset Forge's corpse-basic) in her own palette (a dusty mauve cardigan where he wears brown), with her props
    /// made of simple shapes, a touch taller than him, nothing to bump into and no light. The built scene's Linda is
    /// that prefab. Paths and type names are strings so a missing piece fails here rather than breaking the build.
    /// </summary>
    public class LindaPrefabTests
    {
        const string LindaPath = "Assets/_Game/Art/Prefabs/Game/PF_Linda.prefab";
        const string MailmanPath = "Assets/_Game/Art/Prefabs/Game/PF_Mailman.prefab";
        const string Scene = "Assets/_Game/Scenes/Graveyard.unity";
        /// <summary>The corpse's vest and trousers (palette cells, bottom row first).</summary>
        static readonly int[] ClothesCells = { 16, 17 };

        static GameObject Linda()
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(LindaPath);
            Assert.IsNotNull(go, $"{LindaPath} exists (Graveyard Shift/Art/Build Linda)");
            return go;
        }

        static GameObject Mailman()
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(MailmanPath);
            Assert.IsNotNull(go, $"{MailmanPath} exists");
            return go;
        }

        static Color Cell(Texture2D tex, int cell)
        {
            // The palette textures are not readable; read the PNG itself.
            var copy = new Texture2D(2, 2);
            copy.LoadImage(File.ReadAllBytes(AssetDatabase.GetAssetPath(tex)));
            int cw = copy.width / 8, ch = copy.height / 4;
            var c = copy.GetPixel((cell % 8) * cw + cw / 2, (cell / 8) * ch + ch / 2);
            Object.DestroyImmediate(copy);
            return c;
        }

        static float Top(GameObject root)
        {
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(root);
            try
            {
                float top = 0f;
                foreach (var smr in inst.GetComponentsInChildren<SkinnedMeshRenderer>()) top = Mathf.Max(top, smr.bounds.max.y);
                return top;
            }
            finally { Object.DestroyImmediate(inst); }
        }

        [Test]
        public void Linda_UsesTheCorpseBodyWithHerOwnPalette()
        {
            var body = Linda().GetComponentInChildren<SkinnedMeshRenderer>(true);
            var his = Mailman().GetComponentInChildren<SkinnedMeshRenderer>(true);
            Assert.IsNotNull(body, "Linda has a skinned body");
            Assert.AreSame(his.sharedMesh, body.sharedMesh, "the same corpse-basic body as the mailman");
            Assert.AreNotSame(his.sharedMaterial, body.sharedMaterial, "her own material, not the mailman's");
            var tex = body.sharedMaterial.GetTexture("_BaseMap") as Texture2D;
            var shared = his.sharedMaterial.GetTexture("_BaseMap") as Texture2D;
            Assert.IsNotNull(tex);
            Assert.AreNotSame(shared, tex, "a palette variant, not the shared palette");
            foreach (int cell in ClothesCells)
            {
                var c = Cell(tex, cell);
                Color.RGBToHSV(c, out float h, out float s, out _);
                // Dusty mauve: a purple-pink hue (about 290-340 degrees), muted.
                Assert.That(h * 360f, Is.InRange(280f, 345f), $"cell {cell} is mauve (#{ColorUtility.ToHtmlStringRGB(c)})");
                Assert.That(s, Is.InRange(0.08f, 0.45f), $"cell {cell} is dusty, not bright");
                Assert.AreNotEqual(Cell(shared, cell), c, $"cell {cell} differs from the mailman's");
            }
            // The shared palette itself is untouched (append-only): the mailman keeps his brown vest.
            Color.RGBToHSV(Cell(shared, 16), out float sh, out _, out _);
            Assert.That(sh * 360f, Is.LessThan(60f), "the shared palette's vest is still brown");
        }

        [Test]
        public void Linda_HasGlassesLanyardClipboardBun()
        {
            var all = Linda().GetComponentsInChildren<Transform>(true);
            foreach (var part in new[] { "Glasses", "Lanyard", "Badge", "Clipboard", "Bun" })
            {
                var t = all.FirstOrDefault(x => x.name == part);
                Assert.IsNotNull(t, $"Linda has a {part}");
                Assert.IsTrue(t.GetComponentsInChildren<Renderer>(true).Length > 0, $"her {part} is drawn");
            }
            var bodyBones = Linda().GetComponentInChildren<SkinnedMeshRenderer>(true).bones;
            foreach (var part in new[] { "Glasses", "Bun", "Clipboard" })
            {
                var t = all.First(x => x.name == part);
                Assert.IsTrue(bodyBones.Any(b => t.IsChildOf(b)), $"her {part} rides on a bone, so it moves with her");
            }
            Assert.That(Top(Linda()) / Top(Mailman()), Is.InRange(1.03f, 1.08f), "a touch taller than the mailman (about 1.05x)");
            Assert.IsNotNull(Linda().GetComponent("Linda"), "the Linda component is on the root");
            var animator = Linda().GetComponentInChildren<Animator>(true);
            Assert.IsNotNull(animator, "she has an animator");
            Assert.IsNotNull(animator.runtimeAnimatorController, "she has an animator controller");
        }

        [Test]
        public void Linda_HasNoBlockingCollider()
        {
            var solid = Linda().GetComponentsInChildren<Collider>(true).Where(c => !c.isTrigger).ToArray();
            Assert.IsEmpty(solid, "nothing on Linda the player or a minion can catch on: " + string.Join(", ", solid.Select(c => c.name)));
            // Out of the NavMesh bake whatever the surface collects (render meshes included).
            var modifier = Linda().GetComponent("NavMeshModifier");
            Assert.IsNotNull(modifier, "a NavMeshModifier on the root");
            var ignore = modifier.GetType().GetProperty("ignoreFromBuild");
            Assert.IsTrue((bool)ignore.GetValue(modifier), "ignored by the NavMesh build");
        }

        [Test]
        public void Linda_HasNoLights()
        {
            Assert.IsEmpty(Linda().GetComponentsInChildren<Light>(true), "no lights: the Graveyard has two realtime lights only");
        }

        [Test]
        public void Scene_LindaIsPF_Linda_UnderOnboarding()
        {
            EditorSceneManager.OpenScene(Scene, OpenSceneMode.Single);
            try { CheckSceneLinda(); }
            // Leave an empty scene behind: later tests (SettingsTests' global Volume) must not find this scene's objects.
            finally { EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single); }
        }

        static void CheckSceneLinda()
        {
            var onboarding = GameObject.Find("Systems/Onboarding");
            Assert.IsNotNull(onboarding, "Systems/Onboarding");
            var linda = onboarding.transform.Find("Linda");
            Assert.IsNotNull(linda, "Systems/Onboarding/Linda");
            Assert.AreEqual(LindaPath, PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(linda.gameObject), "the scene's Linda is a PF_Linda instance");
            Assert.IsFalse(linda.gameObject.activeSelf, "hidden until the director summons her");
            Assert.IsEmpty(linda.GetComponentsInChildren<Collider>(true).Where(c => !c.isTrigger), "no collider in the scene either");
        }
    }
}
