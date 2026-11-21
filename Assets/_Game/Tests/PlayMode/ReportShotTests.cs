using System.Collections;
using System.IO;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// Review shots for the mailman and the paper report (playtest fixes, 2026-11-20). Explicit and in its own class,
    /// so a ClockOffTests run never rewrites Review/playtest2. Run it with -testFilter ReportShotTests.
    /// </summary>
    [Explicit]
    public class ReportShotTests
    {
        /// <summary>
        /// Review shots (Explicit; writes Review/playtest2/): the view from the stair foot with the mailman waiting, tonight's
        /// real paper at 1280x720, and the longest paper at 1280x720, 1920x1080 and 2560x1440, over the game's own view.
        /// Batch mode renders no IMGUI or game view, so the paper's panel is drawn into a RenderTexture and laid over a
        /// render of the player camera.
        /// </summary>
        [UnityTest]
        public IEnumerator CaptureReportShots()
        {
            yield return ClockOffTests.LoadScene();
            string dir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Review", "playtest2");
            Directory.CreateDirectory(dir);
            var night = Object.FindFirstObjectByType<NightController>();
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var paper = Object.FindFirstObjectByType<ReportPaper>();
            var cam = player.GetComponentInChildren<Camera>();

            night.BeginNight();

            yield return night.UntilNightReady(); // nightfall is spread over frames (Task 4)
            yield return null;
            night.EndNight();
            var mailman = Object.FindFirstObjectByType<Mailman>();
            var foot = GameObject.Find("StairFootZone").transform.position;
            var floor = mailman.transform.position.y;
            var at = new Vector3(foot.x, floor + 0.05f, foot.z);
            var look = mailman.transform.position - at; look.y = 0f;
            player.Teleport(at, Quaternion.LookRotation(look));
            for (float t = 0f; t < 1.5f; t += Time.deltaTime) yield return null; // summoned in, turned to watch you
            File.WriteAllBytes(Path.Combine(dir, "mailman_from_stairfoot.png"), ClockOffTests.RenderCamera(cam, 1600, 900).EncodeToPNG());
            LogWorkshopLighting(night, player, cam);

            // Tonight's real paper, taken from him.
            player.Teleport(mailman.transform.position + new Vector3(0f, 0.05f, 1.5f), Quaternion.Euler(0f, 180f, 0f));
            yield return null;
            using (var shot = new ClockOffTests.PaperShot(paper, 1280, 720))
            {
                Assert.IsTrue(night.TakeReport());
                yield return shot.Wait();
                File.WriteAllBytes(Path.Combine(dir, "report_night1_1280x720.png"), shot.Composite(cam).EncodeToPNG());
                night.CloseReport();
                yield return null;
            }

            foreach (var size in ClockOffTests.Sizes)
            {
                using var shot = new ClockOffTests.PaperShot(paper, size.x, size.y);
                yield return shot.Show(ClockOffTests.LongIssue(out var extras), extras);
                ClockOffTests.CheckFits(paper, size);
                File.WriteAllBytes(Path.Combine(dir, $"report_long_{size.x}x{size.y}.png"), shot.Composite(cam).EncodeToPNG());
            }
            Debug.Log($"[ClockOffTests] report shots in {dir}");
        }

        /// <summary>
        /// Review shots for the Tip of the Night (post-playtest pass, 2026-11-21; writes Review/tips/): a later night's real
        /// paper (no HR Corner, so the tip is on screen) with a fresh-Grasp tip at 1920x1080 and 1280x720, and the long issue
        /// (longest tip) at both. Run with -testFilter ReportShotTests.
        /// </summary>
        [UnityTest]
        public IEnumerator CaptureTipShots()
        {
            yield return ClockOffTests.LoadScene();
            string dir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Review", "tips");
            Directory.CreateDirectory(dir);
            var paper = Object.FindFirstObjectByType<ReportPaper>();
            var cam = Object.FindFirstObjectByType<FirstPersonMotor>().GetComponentInChildren<Camera>();
            var ctx = new NewsletterContext
            {
                Report = new Gameplay.NightReport(5, new Core.Economy.ResourceSet(42, 3, 2), 6, 9, 0),
                Minions = 2, MinionsLastNight = 2, Holding = new Core.Economy.ResourceSet(57, 4, 6),
                TipSeed = 12345, Tips = new TipState { FullGame = true, Fresh = TipFeature.Grasp | TipFeature.Smelter, LastTip = -1 },
            };
            NewsletterIssue issue = null;
            for (ulong seed = 1; seed < 200; seed++)
            {
                ctx.TipSeed = seed;
                issue = NewsletterWriter.Write(ctx, new Core.Rng.RunRng(seed).ForNight(5).Events);
                if (!issue.Sections.Exists(x => x.Heading == "HR Corner")) break;
            }
            foreach (var size in new[] { new Vector2Int(1920, 1080), new Vector2Int(1280, 720) })
            {
                using var shot = new ClockOffTests.PaperShot(paper, size.x, size.y);
                yield return shot.Show(issue, null);
                ClockOffTests.CheckFits(paper, size);
                File.WriteAllBytes(Path.Combine(dir, $"tip_night5_{size.x}x{size.y}.png"), shot.Composite(cam).EncodeToPNG());
            }
            foreach (var size in new[] { new Vector2Int(1920, 1080), new Vector2Int(1280, 720) })
            {
                using var shot = new ClockOffTests.PaperShot(paper, size.x, size.y);
                yield return shot.Show(ClockOffTests.LongIssue(out var extras), extras);
                File.WriteAllBytes(Path.Combine(dir, $"tip_longest_{size.x}x{size.y}.png"), shot.Composite(cam).EncodeToPNG());
            }
            Debug.Log($"[ReportShotTests] tip shots in {dir}");
        }

        /// <summary>
        /// What lights the workshop when the mailman shot is taken (playtest fixes Task 4: round 2's shot looked darker than
        /// round 1's): the workshop light, the realtime lights on, the ambient and the post exposure.
        /// </summary>
        static void LogWorkshopLighting(NightController night, FirstPersonMotor player, Camera cam)
        {
            var sb = new System.Text.StringBuilder("[WorkshopLighting]");
            var wl = GameObject.Find("WorkshopLight");
            var l = wl != null ? wl.GetComponent<Light>() : null;
            sb.Append(l == null ? " no WorkshopLight" :
                $" workshop light enabled={l.enabled} active={l.gameObject.activeInHierarchy} intensity={l.intensity} range={l.range} colour={l.color} at {l.transform.position} (camera {Vector3.Distance(l.transform.position, cam.transform.position):0.0} m away)");
            sb.Append($"; underground={night.PlayerUnderground} player y={player.transform.position.y:0.00}");
            foreach (var any in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (any.enabled && any.gameObject.activeInHierarchy) sb.Append($"; on: {any.name} {any.type} {any.intensity}");
            sb.Append($"; ambient mode={RenderSettings.ambientMode} ambientLight={RenderSettings.ambientLight} sky={RenderSettings.ambientSkyColor} equator={RenderSettings.ambientEquatorColor} ground={RenderSettings.ambientGroundColor}");
            var volume = Object.FindFirstObjectByType<UnityEngine.Rendering.Volume>();
            if (volume != null && volume.sharedProfile != null && volume.sharedProfile.TryGet<UnityEngine.Rendering.Universal.ColorAdjustments>(out var grade))
                sb.Append($"; postExposure={grade.postExposure.value} contrast={grade.contrast.value} (volume {volume.name}, weight {volume.weight})");
            else sb.Append("; no ColorAdjustments volume");
            sb.Append($"; quality={QualitySettings.names[QualitySettings.GetQualityLevel()]} pipeline={QualitySettings.renderPipeline?.name ?? UnityEngine.Rendering.GraphicsSettings.defaultRenderPipeline?.name}");
            Debug.Log(sb.ToString());
        }
    }
}
