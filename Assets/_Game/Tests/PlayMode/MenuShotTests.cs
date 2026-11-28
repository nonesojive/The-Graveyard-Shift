using System.Collections;
using System.IO;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// Review shots of the Esc menu and the Options tabs (title/save/options Task 5). Explicit, in its own class so a
    /// normal run never rewrites Review/menus. Run with -testFilter MenuShotTests. Batch mode draws no game view, so the
    /// menu's panel is drawn into a RenderTexture and laid over a render of the player camera, like ReportShotTests.
    /// </summary>
    [Explicit]
    public class MenuShotTests
    {
        [UnityTest]
        public IEnumerator CaptureMenuShots()
        {
            yield return ClockOffTests.LoadScene();
            string dir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Review", "menus");
            Directory.CreateDirectory(dir);
            var menu = PauseMenu.Active;
            var doc = menu.GetComponent<UIDocument>();
            var cam = Object.FindFirstObjectByType<FirstPersonMotor>().GetComponentInChildren<Camera>();
            var original = doc.panelSettings;
            var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
            var settings = Object.Instantiate(original);
            settings.targetTexture = rt;
            settings.clearColor = true;
            settings.colorClearValue = Color.clear;
            doc.panelSettings = settings;
            yield return null;
            var back = ClockOffTests.RenderCamera(cam, 1280, 720);

            IEnumerator Shot(string file)
            {
                for (int i = 0; i < 6; i++) yield return null;
                File.WriteAllBytes(Path.Combine(dir, file), Composite(back, rt).EncodeToPNG());
            }

            menu.Open();
            yield return Shot("pause.png");

            menu.OpenOptions();
            string[] names = { "controls", "graphics", "audio", "comfort" };
            for (int i = 0; i < names.Length; i++)
            {
                menu.Options.SelectTab(i);
                yield return Shot($"options_{names[i]}.png");
            }

            menu.Options.SelectTab(0);
            menu.Options.Close();
            ConfirmDialog.Show(menu.Root, PauseMenu.LeaveText, "Leave", "Stay", null);
            yield return Shot("confirm.png");
            ConfirmDialog.Dismiss(menu.Root);

            // The feedback form (owner, 2026-11-25): blank, then filled in. Nothing is sent (the shot never presses Send).
            menu.OpenFeedback();
            yield return Shot("feedback.png");
            menu.Feedback.SetRating(4);
            menu.Feedback.SetCategory(1);
            menu.Feedback.TextBox.value = "Night 2 felt great once I had the spade, but overtime hauling dragged on a bit.";
            yield return Shot("feedback_filled.png");
            menu.Feedback.Close();

            menu.Close();
            doc.panelSettings = original;
            Object.Destroy(settings);
            rt.Release();
            Object.Destroy(rt);
            Debug.Log("[MenuShotTests] menu shots in " + dir);
        }

        static Texture2D Composite(Texture2D back, RenderTexture rt)
        {
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var ui = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            ui.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            ui.Apply();
            RenderTexture.active = prev;
            var b = back.GetPixels32();
            var u = ui.GetPixels32();
            for (int i = 0; i < b.Length; i++)
            {
                float a = u[i].a / 255f;
                b[i] = new Color32(
                    (byte)Mathf.Clamp(u[i].r * a + b[i].r * (1f - a), 0, 255),
                    (byte)Mathf.Clamp(u[i].g * a + b[i].g * (1f - a), 0, 255),
                    (byte)Mathf.Clamp(u[i].b * a + b[i].b * (1f - a), 0, 255), 255);
            }
            var outTex = new Texture2D(back.width, back.height, TextureFormat.RGBA32, false);
            outTex.SetPixels32(b);
            outTex.Apply();
            Object.Destroy(ui);
            return outTex;
        }
    }
}
