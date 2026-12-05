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
    /// Review shots of the tree as a web (core-loop rebuild, 2026-12-04; Explicit; writes Review/core_loop/*.png): a fresh
    /// run, rank 2 and everything owned, each at 1280x720 and 2560x1440, plus a close-up of the seals and two popups at
    /// rank 2. The tree's panel is drawn into a RenderTexture over a dark backdrop. Run with -testFilter TreeWebShotTests.
    /// </summary>
    [Explicit]
    public class TreeWebShotTests
    {
        string _folder;

        EditionKind _edition;

        [SetUp]
        public void SetUp()
        {
            // The whole web: the seals put every rank past the demo's depth-2 cap, and the editor may play as the demo.
            _edition = Edition.Current;
            Edition.Current = EditionKind.Full;
            OnboardingPolishTests.ForgetLoot();
            _folder = Path.Combine(Path.GetTempPath(), "gs_treeweb_shots_" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_folder);
            SaveStore.PathOverride = _folder;
            RunRequest.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            Edition.Current = _edition;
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
            string folder = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Review", "core_loop");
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

            string[] sizes = { "1280x720", "2560x1440" };
            IEnumerator Both(string name)
            {
                foreach (var size in sizes)
                {
                    var wh = size.Split('x');
                    yield return Shot($"{name}_{size}.png", int.Parse(wh[0]), int.Parse(wh[1]));
                }
            }

            // 1. A fresh run: the centre owned, the five area roots and the first seal round it.
            tree.Open();
            yield return Both("fresh");
            tree.Close();

            // 2. Rank 2 (core-loop rebuild, 2026-12-04): every node open up to the second promotion bought, the marks
            // for each seal counted as met; then a modest purse, so the next ring shows locked and some nodes too dear.
            s.Wallet.Add(Resource.Power, 1e12);
            var all = s.Config.upgrades.Where(u => u != null).ToList();
            var promo = s.Promotions;
            // Bounded: a seal that never opens (the demo's cap, a missing link) fails the test instead of spinning forever
            // (a first version looped here for hours when the editor played as the demo).
            for (int round = 0; round < 3; round++)
            {
                for (bool any = true; any;)
                {
                    any = false;
                    foreach (var u in all)
                        if (s.Upgrades.Check(u) == PurchaseCheck.Ok && s.Upgrades.TryPurchase(u)) any = true;
                }
                if (promo.Rank >= 2) break;
                while (promo.Marks < GraveyardShift.Core.Orders.Promotions.MarksNeeded(promo.Rank + 1)) promo.AddMark();
            }
            Assert.AreEqual(2, promo.Rank, "rank 2 reached");
            promo.AddMark(); // one order met toward rank 3, for the header
            s.Wallet.ResetAll();
            s.Wallet.Add(Resource.Power, 900);
            tree.Open();
            tree.SetView(new Vector2(0f, 0f), 0.55f);
            yield return Both("rank2");
            // Close-up of the centre and the seals' gold pips.
            tree.SetView(new Vector2(0f, 460f), 1.0f); // the seals run up the north spine (y -368, -552, ...)
            yield return Shot("rank2_seals_closeup_1280x720.png", 1280, 720);
            // Popups: a ranked node past the rank, and an open one.
            var ranked = all.FirstOrDefault(u => !u.isPromotion && u.rank > promo.Rank && tree.ShownState(u) == NodeState.Locked);
            if (ranked != null) { tree.Hover(ranked); yield return Shot("rank2_popup_needs_rank_1280x720.png", 1280, 720); }
            var seal = all.FirstOrDefault(u => u.isPromotion && u.rank == promo.Rank + 1);
            if (seal != null) { tree.Hover(seal); yield return Shot("rank2_popup_next_seal_1280x720.png", 1280, 720); }
            tree.Hover(null);
            tree.Close();

            // 3. Everything owned, the whole web.
            foreach (var u in all) s.Upgrades.SetLevel(u, 1);
            tree.Open();
            tree.SetView(Vector2.zero, 0.3f);
            yield return Both("all_owned");
            tree.Close();
            Debug.Log($"[TreeWebShotTests] shots in {folder}");
        }
    }
}
