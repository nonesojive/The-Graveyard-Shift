using System.IO;
using GraveyardShift.EditorTools;
using GraveyardShift.UI;
using NUnit.Framework;
using UnityEditor;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The title in the builds (title/save/options Task 6): Title is the first scene of every build, the browser build
    /// leaves the drift video out, and the Continue line's wording.
    /// </summary>
    public class TitleBuildTests
    {
        [Test]
        public void BuildScenes_TitleFirst()
        {
            var scenes = EditorBuildSettings.scenes;
            Assert.GreaterOrEqual(scenes.Length, 3, "Title, Intro and Graveyard are in the build");
            Assert.AreEqual(TitleSetup.ScenePath, scenes[0].path, "Title opens the game");
            Assert.IsTrue(scenes[0].enabled);
            Assert.IsTrue(File.Exists(TitleSetup.ScenePath), "the Title scene has been built");
        }

        [Test]
        public void BuildSettings_ListTitleIntroGraveyardInOrder()
        {
            var scenes = EditorBuildSettings.scenes;
            Assert.AreEqual(3, scenes.Length);
            Assert.AreEqual(TitleSetup.ScenePath, scenes[0].path);
            Assert.AreEqual(IntroSetup.ScenePath, scenes[1].path);
            Assert.AreEqual(TitleSetup.GraveyardPath, scenes[2].path);
            foreach (var s in scenes) Assert.IsTrue(s.enabled, s.path);
            Assert.IsTrue(File.Exists(IntroSetup.ScenePath), "the Intro scene has been built");
            Assert.AreEqual(TitleScreen.IntroScene, Path.GetFileNameWithoutExtension(IntroSetup.ScenePath));
        }

        /// <summary>The menu fonts are static atlases: nothing is written back into them on use, and every menu character is baked in.</summary>
        [TestCase(TitleSetup.CreepsterAsset)]
        [TestCase(TitleSetup.FellAsset)]
        public void MenuFonts_AreStaticAtlases_WithEveryMenuCharacter(string path)
        {
            var fa = AssetDatabase.LoadAssetAtPath<UnityEngine.TextCore.Text.FontAsset>(path);
            Assert.IsNotNull(fa, path);
            Assert.AreEqual(UnityEngine.TextCore.Text.AtlasPopulationMode.Static, fa.atlasPopulationMode, "a dynamic atlas is written back on every Play run");
            foreach (char c in TitleSetup.MenuCharacters)
                Assert.IsTrue(fa.HasCharacter(c), $"{fa.name} has no glyph for U+{(int)c:X4} '{c}'");
        }

        [Test]
        public void WebGLOutput_LeavesTheVideoOut()
        {
            string dir = Path.Combine(Path.GetTempPath(), "gs_webgl_" + System.Guid.NewGuid().ToString("N"));
            string streaming = Path.Combine(dir, "StreamingAssets");
            Directory.CreateDirectory(streaming);
            try
            {
                File.WriteAllText(Path.Combine(streaming, TitleScreen.VideoFile), "not a video");
                File.WriteAllText(Path.Combine(streaming, "other.txt"), "kept");
                Assert.IsTrue(ReleaseBuilds.StripTitleVideo(dir), "the video was there and is removed");
                Assert.IsFalse(File.Exists(Path.Combine(streaming, TitleScreen.VideoFile)));
                Assert.IsTrue(File.Exists(Path.Combine(streaming, "other.txt")), "nothing else is touched");
                Assert.IsFalse(ReleaseBuilds.StripTitleVideo(dir), "nothing left to remove");
            }
            finally { Directory.Delete(dir, true); }
        }

        [Test]
        public void ContinueLine_NightAndPlayTime()
        {
            Assert.AreEqual("Night 4 · 1 h 12 m", TitleScreen.ContinueLineFor(4, 4335));
            Assert.AreEqual("Night 1 · 0 m", TitleScreen.ContinueLineFor(1, 0));
            Assert.AreEqual("Night 2 · 59 m", TitleScreen.ContinueLineFor(2, 59 * 60 + 59));
            Assert.AreEqual("Night 14 · 10 h 0 m", TitleScreen.ContinueLineFor(14, 36000));
        }
    }
}
