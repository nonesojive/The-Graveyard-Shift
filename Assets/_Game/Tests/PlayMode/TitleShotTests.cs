using System.Collections;
using System.IO;
using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Save;
using GraveyardShift.Gameplay.Progression;
using GraveyardShift.Gameplay.Save;
using GraveyardShift.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// Review shots of the title screen (title/save/options Task 6): <c>Review/title/title_demo.png</c> (the painted
    /// still), <c>title_full.png</c> (a frame of the drift video), <c>title_options.png</c> and <c>title_confirm.png</c>,
    /// at 1920x1080 with a save so Continue shows. Explicit, in its own class; run with -testFilter TitleShotTests.
    /// Batch mode draws no game view, so the shared panel settings draw into a RenderTexture for the run (set before the
    /// scene loads, so the panel is made that way and keeps its focus; put back afterwards).
    /// </summary>
    [Explicit]
    public class TitleShotTests
    {
        const string TitleScene = "Assets/_Game/Scenes/Title.unity";
        const string PanelPath = "Assets/_Game/Data/UI/PS_UpgradeTree.asset";

        [UnityTest]
        public IEnumerator CaptureTitleShots()
        {
#if UNITY_EDITOR
            string folder = Path.Combine(Path.GetTempPath(), "gs_title_shots_" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            SaveStore.PathOverride = folder;
            var edition = Edition.Current;
            string dir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Review", "title");
            Directory.CreateDirectory(dir);
            var panel = UnityEditor.AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelPath);
            var oldTarget = panel.targetTexture;
            bool oldClear = panel.clearColor;
            var oldClearValue = panel.colorClearValue;
            var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32);
            panel.targetTexture = rt;
            panel.clearColor = true;
            panel.colorClearValue = Color.black;
            try
            {
                foreach (var kind in new[] { EditionKind.Demo, EditionKind.Full })
                {
                    Edition.Current = kind;
                    var d = new SaveData
                    {
                        edition = kind.ToString(), nextNight = 4, playSeconds = 4335,
                        walletCurrent = new double[ResourceSet.Count], walletLifetime = new double[ResourceSet.Count],
                    };
                    d.Seed = 12345;
                    SaveStore.Write(d);
                    yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(TitleScene, new LoadSceneParameters(LoadSceneMode.Single));
                    yield return null;
                    var t = TitleScreen.Active;
                    if (kind == EditionKind.Full)
                    {
                        float end = Time.realtimeSinceStartup + 15f;
                        while (!t.VideoShowing && Time.realtimeSinceStartup < end) yield return null;
                        end = Time.realtimeSinceStartup + 1.5f; // let it run a little
                        while (Time.realtimeSinceStartup < end) yield return null;
                        Debug.Log($"[TitleShotTests] full: video showing = {t.VideoShowing}, playing = {t.Video != null && t.Video.isPlaying}, frame = {(t.Video != null ? t.Video.frame : -1)}");
                    }
                    for (int i = 0; i < 6; i++) yield return null;
                    var focused = t.Root.panel?.focusController?.focusedElement as VisualElement;
                    Debug.Log($"[TitleShotTests] {kind}: focused = {focused?.name ?? "none"}, mark = {t.ContinueButton.Q(className: "gs-title-mark").resolvedStyle.visibility}");
                    Save(rt, Path.Combine(dir, kind == EditionKind.Demo ? "title_demo.png" : "title_full.png"));
                    if (kind == EditionKind.Full)
                    {
                        t.OpenOptions();
                        for (int i = 0; i < 6; i++) yield return null;
                        Save(rt, Path.Combine(dir, "title_options.png"));
                        t.Options.Close();
                        t.NewShift();
                        for (int i = 0; i < 6; i++) yield return null;
                        Save(rt, Path.Combine(dir, "title_confirm.png"));
                    }
                }
            }
            finally
            {
                panel.targetTexture = oldTarget;
                panel.clearColor = oldClear;
                panel.colorClearValue = oldClearValue;
                rt.Release();
                Object.Destroy(rt);
                Edition.Current = edition;
                SaveStore.PathOverride = null;
                RunRequest.Clear();
                try { Directory.Delete(folder, true); } catch (IOException) { }
            }
            Debug.Log("[TitleShotTests] shots in " + dir);
#else
            yield break;
#endif
        }

        static void Save(RenderTexture rt, string path)
        {
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.Destroy(tex);
        }
    }
}
