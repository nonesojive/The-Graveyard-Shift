using System.Collections;
using System.IO;
using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Onboarding;
using GraveyardShift.Core.Save;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Save;
using GraveyardShift.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// Review shots (Explicit; writes Review/onboarding/apprenticeship_*.png): the onboarding's shop with Gary's box and
    /// Your Apprenticeship at the centre (owner, 2026-11-22). The tree's and Gary's documents are drawn into a
    /// RenderTexture over a render of the player camera (batch mode draws no game view). Run with
    /// -testFilter ApprenticeshipShotTests.
    /// </summary>
    [Explicit]
    public class ApprenticeshipShotTests
    {
        string _folder;

        [SetUp]
        public void SetUp()
        {
            OnboardingPolishTests.ForgetLoot();
            _folder = Path.Combine(Path.GetTempPath(), "gs_apprenticeship_shots_" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_folder);
            SaveStore.PathOverride = _folder;
            RunRequest.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            Time.captureDeltaTime = 0f;
            RunRequest.Clear();
            SaveStore.PathOverride = null;
            try { if (Directory.Exists(_folder)) Directory.Delete(_folder, true); } catch (IOException) { }
            OnboardingPolishTests.ForgetLoot();
        }

        [UnityTest]
        public IEnumerator CaptureApprenticeshipShots()
        {
            RunRequest.StartNew(seed: 7, onboard: true);
            yield return ClockOffTests.LoadScene();
            var night = Object.FindFirstObjectByType<NightController>();
            yield return night.UntilNightReady();
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            player.GetComponent<PlayerInputAdapter>().enabled = false;
            var d = Object.FindFirstObjectByType<OnboardingDirector>();
            var s = GameSession.Current;
            s.PlayerName = "Sam";
            // What a played Night 0 pays (bone 1, coin 2 Metal, a cross and a branch 3 Wood).
            s.Wallet.Add(Resource.Power, 1);
            s.Wallet.Add(Resource.Metal, 2);
            s.Wallet.Add(Resource.Wood, 3);
            night.EndNight();
            for (int i = 0; i < 3; i++) yield return null;
            Assert.AreEqual(OnboardingStep.MeetGary, d.Flow.Current);
            OnboardingUiTests.Dialogue.FinishTyping(); // her real box: the first E finishes the typing, the second moves on
            Assert.IsTrue(d.WaitingForE);
            d.Advance();
            yield return null;
            Assert.AreEqual(OnboardingStep.TalkToGary, d.Flow.Current);
            Object.FindFirstObjectByType<GreyboxHud>().enabled = false; // the tree is driven here

            var tree = Object.FindFirstObjectByType<UpgradeTreeView>();
            var gary = OnboardingUiTests.DialogueOf(OnboardingLines.GaryName);
            Assert.IsNotNull(gary);
            const int W = 1280, H = 720;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
            var docs = new[] { tree.GetComponent<UIDocument>(), gary.GetComponent<UIDocument>() };
            var original = docs[0].panelSettings;
            var settings = Object.Instantiate(original);
            settings.targetTexture = rt;
            settings.clearColor = true;
            settings.colorClearValue = Color.clear;
            foreach (var doc in docs) doc.panelSettings = settings;
            for (int i = 0; i < 4; i++) yield return null;

            string folder = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Review", "onboarding");
            Directory.CreateDirectory(folder);
            var cam = player.Camera;
            var app = s.Config.Apprenticeship;

            tree.Open();
            tree.Hover(app);
            gary.FinishTyping();
            for (int i = 0; i < 4; i++) yield return null;
            Assert.AreEqual(DialogueMode.Box, gary.Mode);
            Shot(cam, rt, Path.Combine(folder, "apprenticeship_shop.png"));

            Time.captureDeltaTime = 0.1f;
            for (int i = 0; i < 300 && gary.CurrentId != "gary.tree.04"; i++) yield return null;
            Time.captureDeltaTime = 0f;
            gary.FinishTyping();
            tree.Hover(s.Config.upgrades[1] == app ? s.Config.upgrades[2] : s.Config.upgrades[1]);
            for (int i = 0; i < 4; i++) yield return null;
            Shot(cam, rt, Path.Combine(folder, "apprenticeship_gary_last.png"));

            tree.Click(app);
            tree.Hover(app);
            for (int i = 0; i < 4; i++) yield return null;
            Shot(cam, rt, Path.Combine(folder, "apprenticeship_bought.png"));
            tree.Close();

            foreach (var doc in docs) doc.panelSettings = original;
            Object.Destroy(settings);
            rt.Release();
            Object.Destroy(rt);
            Debug.Log($"[ApprenticeshipShotTests] shots in {folder}");
        }

        static void Shot(Camera cam, RenderTexture ui, string path)
        {
            int w = ui.width, h = ui.height;
            var back = ClockOffTests.RenderCamera(cam, w, h);
            var prev = RenderTexture.active;
            RenderTexture.active = ui;
            var u = new Texture2D(w, h, TextureFormat.RGBA32, false);
            u.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            u.Apply();
            RenderTexture.active = prev;
            var b = back.GetPixels32();
            var p = u.GetPixels32();
            for (int i = 0; i < b.Length; i++)
            {
                float a = p[i].a / 255f;
                b[i] = new Color32((byte)Mathf.Clamp(p[i].r * a + b[i].r * (1f - a), 0, 255),
                    (byte)Mathf.Clamp(p[i].g * a + b[i].g * (1f - a), 0, 255),
                    (byte)Mathf.Clamp(p[i].b * a + b[i].b * (1f - a), 0, 255), 255);
            }
            back.SetPixels32(b);
            back.Apply();
            File.WriteAllBytes(path, back.EncodeToPNG());
            Object.Destroy(u);
            Object.Destroy(back);
        }
    }
}
