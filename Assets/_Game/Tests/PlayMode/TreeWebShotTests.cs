using System.Collections;
using System.IO;
using System.Linq;
using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Save;
using GraveyardShift.Data;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Progression;
using GraveyardShift.Gameplay.Save;
using GraveyardShift.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// Review shots of the tree as a web (tree revamp, 2026-11-23; Explicit; writes Review/tree_web/*.png): a fresh run,
    /// mid-game, everything owned, a close-up of the node states, and two popups. The tree's panel is drawn into a
    /// RenderTexture over a dark backdrop. Run with -testFilter TreeWebShotTests.
    /// </summary>
    [Explicit]
    public class TreeWebShotTests
    {
        string _folder;

        [SetUp]
        public void SetUp()
        {
            OnboardingPolishTests.ForgetLoot();
            _folder = Path.Combine(Path.GetTempPath(), "gs_treeweb_shots_" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_folder);
            SaveStore.PathOverride = _folder;
            RunRequest.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            RunRequest.Clear();
            SaveStore.PathOverride = null;
            try { if (Directory.Exists(_folder)) Directory.Delete(_folder, true); } catch (IOException) { }
            OnboardingPolishTests.ForgetLoot();
        }

        [UnityTest]
        public IEnumerator CaptureTreeWebShots()
        {
            RunRequest.StartNew(seed: 7, onboard: false);
            yield return ClockOffTests.LoadScene();
            for (int i = 0; i < 3; i++) yield return null; // a run without the onboarding starts in the Day, at the workshop
            Object.FindFirstObjectByType<FirstPersonMotor>().GetComponent<PlayerInputAdapter>().enabled = false;
            Object.FindFirstObjectByType<GreyboxHud>().enabled = false;
            var s = GameSession.Current;
            var tree = Object.FindFirstObjectByType<UpgradeTreeView>();
            var doc = tree.GetComponent<UIDocument>();
            var original = doc.panelSettings;
            string folder = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Review", "tree_web");
            Directory.CreateDirectory(folder);

            IEnumerator Shot(string file, int w, int h)
            {
                var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
                var settings = Object.Instantiate(original);
                settings.targetTexture = rt;
                settings.clearColor = true;
                settings.colorClearValue = new Color(0.06f, 0.05f, 0.08f, 1f);
                doc.panelSettings = settings;
                for (int i = 0; i < 4; i++) yield return null;
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;
                File.WriteAllBytes(Path.Combine(folder, file), tex.EncodeToPNG());
                doc.panelSettings = original;
                Object.Destroy(tex); Object.Destroy(settings); rt.Release(); Object.Destroy(rt);
                for (int i = 0; i < 2; i++) yield return null;
            }

            // 1. A fresh run: the centre owned, the five area roots round it.
            tree.Open();
            yield return Shot("fresh_1280x720.png", 1280, 720);
            tree.Close();

            // 2. Mid-game: the cheapest open node bought until 45 are owned.
            s.Wallet.Add(Resource.Power, 1e7); s.Wallet.Add(Resource.Metal, 1e7); s.Wallet.Add(Resource.Wood, 1e7);
            var all = s.Config.upgrades.Where(u => u != null).ToList();
            for (int n = 0; n < 45; n++)
            {
                var next = all.Where(u => s.Upgrades.Check(u) == PurchaseCheck.Ok).OrderBy(u => u.baseCost * (u.costResource == Resource.Power ? 1 : 8)).FirstOrDefault();
                if (next == null) break;
                s.Upgrades.TryPurchase(next);
            }
            s.Wallet.ResetAll();
            s.Wallet.Add(Resource.Power, 300); s.Wallet.Add(Resource.Metal, 40); s.Wallet.Add(Resource.Wood, 60);
            tree.Open();
            tree.SetView(new Vector2(0f, 20f), 0.62f);
            yield return Shot("mid_1280x720.png", 1280, 720);
            // 3. Close-up of the node states round the centre.
            tree.SetView(new Vector2(0f, 0f), 1.45f);
            yield return Shot("states_closeup_1280x720.png", 1280, 720);
            // 4. Popups: a family node, a locked node.
            var family = all.FirstOrDefault(u => !string.IsNullOrEmpty(u.family) && s.Upgrades.LevelOf(u) == 0 && tree.ShownState(u) >= NodeState.TooExpensive && tree.ShownState(u) <= NodeState.Affordable);
            if (family != null) { tree.Hover(family); yield return Shot("popup_family_1280x720.png", 1280, 720); }
            var locked = all.FirstOrDefault(u => tree.ShownState(u) == NodeState.Locked);
            if (locked != null) { tree.Hover(locked); yield return Shot("popup_locked_1280x720.png", 1280, 720); }
            tree.Hover(null);
            tree.Close();

            // 5. Everything owned, the whole web.
            foreach (var u in all) s.Upgrades.SetLevel(u, 1);
            tree.Open();
            tree.SetView(Vector2.zero, 0.3f);
            yield return Shot("all_owned_2560x1440.png", 2560, 1440);
            tree.Close();
            Debug.Log($"[TreeWebShotTests] shots in {folder}");
        }
    }
}
