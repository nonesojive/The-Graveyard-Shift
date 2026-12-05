using System.Collections;
using System.IO;
using System.Linq;
using GraveyardShift.Core.Localization;
using GraveyardShift.Core.Orders;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// Review shots of the shift order on screen (core-loop rebuild, Task 11; Explicit; writes Review/core_loop/*.png):
    /// the newsletter printing a met order and tomorrow's, and the HUD's order line in play. The paper is a UI Toolkit
    /// panel, drawn into a RenderTexture over the player camera (batch is fine). The HUD is IMGUI, which batch mode never
    /// draws, so <see cref="CaptureHudOrderLine"/> runs only in a windowed editor (no -batchmode), grabbing the game view
    /// like Marketing/MarketingHudCapture. Run with -testFilter CoreLoopShotTests.
    /// </summary>
    [Explicit]
    public class CoreLoopShotTests
    {
        static string Folder()
        {
            string folder = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Review", "core_loop");
            Directory.CreateDirectory(folder);
            return folder;
        }

        [SetUp]
        public void SetUp() => OnboardingPolishTests.ForgetLoot();

        [TearDown]
        public void TearDown() => OnboardingPolishTests.ForgetLoot();

        /// <summary>Night 1 with an order met, then the real paper: the met row and tomorrow's order, at 1280x720 and 1920x1080.</summary>
        [UnityTest]
        public IEnumerator CapturePaperWithOrder()
        {
            Loc.SetLanguage(Languages.English);
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            var night = Object.FindFirstObjectByType<NightController>();
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var paper = Object.FindFirstObjectByType<ReportPaper>();
            var cam = player.GetComponentInChildren<Camera>();
            night.BeginNight();
            yield return night.UntilNightReady();
            s.Order = new ShiftOrder(0, 30, new OrderLine(MaterialKind.Wood, 4), new OrderLine(MaterialKind.Metal, 3));
            s.Order.Deliver(MaterialKind.Wood, 5);
            s.Order.Deliver(MaterialKind.Metal, 3);
            yield return null;
            night.EndNight();
            Assert.IsNotNull(night.LastIssue);
            Assert.IsTrue(night.LastIssue.Sections.Any(x => x.Heading == Loc.Get("paper.order.heading")), "the paper prints an order");
            var mailman = Object.FindFirstObjectByType<Mailman>();
            player.Teleport(mailman.transform.position + new Vector3(0f, 0.05f, 1.5f), Quaternion.Euler(0f, 180f, 0f));
            yield return null;
            string folder = Folder();
            foreach (var size in new[] { new Vector2Int(1280, 720), new Vector2Int(1920, 1080) })
            {
                using var shot = new ClockOffTests.PaperShot(paper, size.x, size.y);
                yield return shot.Show(night.LastIssue, null);
                File.WriteAllBytes(Path.Combine(folder, $"paper_order_{size.x}x{size.y}.png"), shot.Composite(cam).EncodeToPNG());
            }
            Debug.Log($"[CoreLoopShotTests] paper shots in {folder}");
        }

        /// <summary>
        /// The HUD in play with an order half met (one line green), at the stair top looking over the yard: once without the
        /// coffin bench (no contract line above it) and once with it. Windowed editor only.
        /// </summary>
        [UnityTest]
        public IEnumerator CaptureHudOrderLine()
        {
            if (Application.isBatchMode) Assert.Ignore("the IMGUI HUD needs a windowed editor: run without -batchmode");
            Application.runInBackground = true;
#if UNITY_EDITOR
            // The MCP bridge's client checks froze the PC on Play (memory, 2026-11-21): stop it, as MarketingHudCapture does.
            System.Type.GetType("Unity.AI.MCP.Editor.UnityMCPBridge, Unity.AI.MCP.Editor")?.GetMethod("Stop")?.Invoke(null, null);
#endif
            Loc.SetLanguage(Languages.English);
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            var night = Object.FindFirstObjectByType<NightController>();
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var adapter = Object.FindFirstObjectByType<PlayerInputAdapter>();
            if (adapter != null) adapter.enabled = false; // the real mouse over the window must not steer
            string folder = Folder();

            foreach (bool bench in new[] { false, true })
            {
                if (bench)
                {
                    var node = s.Config.upgrades.First(u => u != null && u.name == "Upgrade_CoffinBench");
                    s.Upgrades.SetLevel(node, 1);
                }
                night.BeginNight();
                yield return night.UntilNightReady();
                s.Order = new ShiftOrder(1, 60, new OrderLine(MaterialKind.Wood, 12), new OrderLine(MaterialKind.Metal, 8), new OrderLine(MaterialKind.Ore, 6));
                s.Order.Deliver(MaterialKind.Wood, 12);
                s.Order.Deliver(MaterialKind.Metal, 3);
                var top = GameObject.Find("StairTop").transform.position;
                player.Teleport(top + new Vector3(0f, 0.05f, 2f), Quaternion.LookRotation(Vector3.forward));
                foreach (var size in new[] { new Vector2Int(1280, 720), new Vector2Int(1920, 1080) })
                {
                    Marketing.MarketingHudCapture.SetGameView(size.x, size.y);
                    for (int i = 0; i < 20; i++) yield return null;
                    yield return new WaitForEndOfFrame();
                    var tex = ScreenCapture.CaptureScreenshotAsTexture();
                    string file = $"hud_order_{(bench ? "bench" : "nobench")}_{size.x}x{size.y}.png";
                    File.WriteAllBytes(Path.Combine(folder, file), tex.EncodeToPNG());
                    Debug.Log($"[CoreLoopShotTests] {file}: grabbed {tex.width}x{tex.height}");
                    Object.Destroy(tex);
                }
                night.EndNight();
                var mailman = Object.FindFirstObjectByType<Mailman>();
                player.Teleport(mailman.transform.position + new Vector3(0f, 0.05f, 1.5f), Quaternion.Euler(0f, 180f, 0f));
                yield return null;
                Assert.IsTrue(night.TakeReport());
                night.CloseReport();
                for (int i = 0; i < 3; i++) yield return null;
            }
            Debug.Log($"[CoreLoopShotTests] HUD shots in {folder}");
        }
    }
}
