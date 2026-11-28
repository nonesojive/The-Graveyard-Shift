using System.Collections;
using System.IO;
using System.Reflection;
using GraveyardShift.Core.Economy;
using GraveyardShift.Data;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Progression;
using GraveyardShift.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace GraveyardShift.Tests.Marketing
{
    /// <summary>
    /// Trailer shots of the UI Toolkit screens (plan Task 5): UI_tree (the upgrade tree mid-run, a slow push and drift,
    /// a node's tooltip from 1 s) and UI_newspaper (tonight's real paper, scrolling slowly down the page). Batch mode draws
    /// no game view, so each panel is pointed at a RenderTexture and laid over a render of the player camera, as in
    /// ReportShotTests. Frames go to Marketing/captures/raw/&lt;id&gt;/f0000.png on. Run with -testFilter MarketingUiCapture.
    /// </summary>
    [Explicit]
    public class MarketingUiCapture
    {
        const int W = 1920, H = 1080, Fps = 30;
        static string Raw(string id) => Path.Combine(MarketingShot.Root, "captures", "raw", id);

        [UnityTest]
        public IEnumerator UI_Tree()
        {
            var ctx = new MarketingStates.Ctx();
            yield return MarketingStates.Load(EditionKind.Demo, false, ctx, 30, s => BuyCheapest(s, 14));
            ctx.Night.EndNight();
            Object.FindFirstObjectByType<GreyboxHud>().enabled = false; // the tree is driven here
            var shop = GameObject.Find("ShopZone").transform.position;
            ctx.Player.Teleport(shop + new Vector3(0f, -1f, -1.6f), Quaternion.identity);
            yield return null;

            var tree = Object.FindFirstObjectByType<UpgradeTreeView>();
            using var ui = new PanelShot(tree.GetComponent<UIDocument>());
            yield return null;
            tree.Open();
            UpgradeDef tip = null;
            foreach (var u in ctx.Session.Config.upgrades)
                if (u != null && tree.ShownState(u) == NodeState.Affordable) { tip = u; break; }
            var pan = typeof(UpgradeTreeView).GetField("_pan", BindingFlags.NonPublic | BindingFlags.Instance);
            var zoom = typeof(UpgradeTreeView).GetField("_zoom", BindingFlags.NonPublic | BindingFlags.Instance);
            var apply = typeof(UpgradeTreeView).GetMethod("ApplyView", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(pan); Assert.IsNotNull(zoom); Assert.IsNotNull(apply);

            string dir = Raw("UI_tree"); Directory.CreateDirectory(dir);
            int n = 4 * Fps;
            for (int f = -3; f < n; f++)
            {
                float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(f / (float)(n - 1)));
                pan.SetValue(tree, new Vector2(Mathf.Lerp(30f, -30f, t), Mathf.Lerp(60f, 20f, t)));
                zoom.SetValue(tree, Mathf.Lerp(0.62f, 0.82f, t));
                apply.Invoke(tree, null);
                if (f == Fps && tip != null) tree.Hover(tip);
                yield return null;
                if (f >= 0) { var img = ui.Composite(ctx.PlayerCam); File.WriteAllBytes(Path.Combine(dir, $"f{f:0000}.png"), img.EncodeToPNG()); Object.Destroy(img); }
            }
            tree.Close();
            Debug.Log($"[MarketingUiCapture] UI_tree {n} frames, tooltip on {(tip != null ? tip.name : "none")}");
        }

        [UnityTest]
        public IEnumerator UI_Newspaper()
        {
            var ctx = new MarketingStates.Ctx();
            // Mid-run, not the demo's cap: with everything bought the paper prints "End Of The Demo". And BuyEverything
            // left lifetime past the win (the win announcement). Wallet from zero, then 20 s of real deposits.
            yield return MarketingStates.Load(EditionKind.Demo, false, ctx, 300, s => BuyCheapest(s, 14));
            ctx.Session.Wallet.ResetAll();
            for (int i = 0; i < 600; i++) yield return null;
            ctx.Night.EndNight();
            var mailman = Object.FindFirstObjectByType<Mailman>();
            ctx.Player.Teleport(mailman.transform.position + new Vector3(0f, 0.05f, 1.5f), Quaternion.Euler(0f, 180f, 0f));
            for (int i = 0; i < 45; i++) yield return null; // summoned in
            var paper = Object.FindFirstObjectByType<ReportPaper>();
            using var ui = new PanelShot(paper.GetComponent<UIDocument>());
            yield return null;
            Assert.IsTrue(ctx.Night.TakeReport());
            for (int i = 0; i < 4; i++) yield return null;
            var scroll = paper.GetComponent<UIDocument>().rootVisualElement.Q<ScrollView>();

            string dir = Raw("UI_newspaper"); Directory.CreateDirectory(dir);
            int n = 4 * Fps;
            for (int f = -3; f < n; f++)
            {
                if (scroll != null)
                {
                    float max = Mathf.Max(0f, scroll.contentContainer.layout.height - scroll.contentViewport.layout.height);
                    float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(f / (float)(n - 1)));
                    scroll.scrollOffset = new Vector2(0f, Mathf.Min(max, 260f) * t);
                }
                yield return null;
                if (f >= 0) { var img = ui.Composite(ctx.PlayerCam); File.WriteAllBytes(Path.Combine(dir, $"f{f:0000}.png"), img.EncodeToPNG()); Object.Destroy(img); }
            }
            ctx.Night.CloseReport();
            Debug.Log($"[MarketingUiCapture] UI_newspaper {n} frames, scroll {(scroll != null ? "yes" : "none")}");
        }

        /// <summary>Buys the cheapest buyable node, <paramref name="count"/> times (a mid-run tree).</summary>
        static void BuyCheapest(GameSession s, int count)
        {
            foreach (Resource r in System.Enum.GetValues(typeof(Resource))) s.Wallet.Add(r, 100000);
            for (int k = 0; k < count; k++)
            {
                UpgradeDef best = null; double bestCost = double.MaxValue;
                foreach (var u in s.Config.upgrades)
                {
                    if (u == null || u.costsEverythingHeld || s.Upgrades.LevelOf(u) >= u.maxLevel || !s.Upgrades.InEdition(u)) continue;
                    if (s.Upgrades.Check(u) != PurchaseCheck.Ok) continue;
                    double c = s.Upgrades.NextCost(u);
                    if (c < bestCost) { bestCost = c; best = u; }
                }
                if (best == null || !s.Upgrades.TryPurchase(best)) break;
            }
            s.Wallet.ResetAll();
            foreach (Resource r in System.Enum.GetValues(typeof(Resource))) s.Wallet.Add(r, 60);
        }

        /// <summary>One UI document drawn into a RenderTexture, composited over the camera (straight alpha).</summary>
        sealed class PanelShot : System.IDisposable
        {
            readonly UIDocument _doc;
            readonly PanelSettings _original, _settings;
            readonly RenderTexture _rt;
            readonly Texture2D _ui = new(W, H, TextureFormat.RGBA32, false);

            public PanelShot(UIDocument doc)
            {
                _doc = doc;
                _original = doc.panelSettings;
                _rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
                _settings = Object.Instantiate(_original);
                _settings.targetTexture = _rt;
                _settings.clearColor = true;
                _settings.colorClearValue = Color.clear;
                doc.panelSettings = _settings;
            }

            public Texture2D Composite(Camera cam)
            {
                var back = ClockOffTests.RenderCamera(cam, W, H);
                var prev = RenderTexture.active;
                RenderTexture.active = _rt;
                _ui.ReadPixels(new Rect(0, 0, W, H), 0, 0);
                _ui.Apply();
                RenderTexture.active = prev;
                var b = back.GetPixels32();
                var u = _ui.GetPixels32();
                for (int i = 0; i < b.Length; i++)
                {
                    float a = u[i].a / 255f;
                    b[i] = new Color32((byte)Mathf.Clamp(u[i].r * a + b[i].r * (1f - a), 0, 255),
                        (byte)Mathf.Clamp(u[i].g * a + b[i].g * (1f - a), 0, 255),
                        (byte)Mathf.Clamp(u[i].b * a + b[i].b * (1f - a), 0, 255), 255);
                }
                back.SetPixels32(b);
                back.Apply();
                return back;
            }

            public void Dispose()
            {
                _doc.panelSettings = _original;
                Object.Destroy(_settings);
                _rt.Release();
                Object.Destroy(_rt);
                Object.Destroy(_ui);
            }
        }
    }
}
