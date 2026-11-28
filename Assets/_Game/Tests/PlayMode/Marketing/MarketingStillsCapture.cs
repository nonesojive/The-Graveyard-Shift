using System.Collections;
using System.IO;
using System.Linq;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Progression;
using GraveyardShift.Gameplay.Smelting;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GraveyardShift.Tests.Marketing
{
    /// <summary>
    /// Screenshot candidates (plan Task 3) at 3840x2160, HUD off: the demo at its cap (itch set) and the full late game
    /// (Steam set) into Marketing/captures/stills/{demo,full}/. Explicit:
    /// <c>-runTests -testPlatform PlayMode -testFilter MarketingStillsCapture</c>.
    /// </summary>
    public class MarketingStillsCapture
    {
        const int W = 3840, H = 2160;

        [UnityTest, Explicit("Marketing capture")]
        public IEnumerator Stills_Demo() => Run(EditionKind.Demo, "demo");

        [UnityTest, Explicit("Marketing capture")]
        public IEnumerator Stills_Full() => Run(EditionKind.Full, "full");

        static IEnumerator Run(EditionKind edition, string label)
        {
            var ctx = new MarketingStates.Ctx();
            yield return MarketingStates.Load(edition, true, ctx);
            var dir = Path.Combine(MarketingShot.Root, "captures", "stills", label);
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            float len = Flat(ctx.Portal - ctx.StairTop).magnitude;
            Vector3 P(float fwd, float right, float height) => ctx.StairTop + ctx.Fwd * fwd + ctx.Right * right + Vector3.up * height;
            void Shot(string name, Vector3 pos, Vector3 at, float fov) =>
                MarketingShot.Still(Path.Combine(dir, name + ".png"), W, H, new CamKey(0, pos, at, fov), ctx.PlayerCam);

            MarketingStates.HidePlayerModel(ctx, true);
            Shot("01_stairtop", P(1, 0, 1.75f), P(len, 0, 3.2f), 55);
            Shot("02_portal", P(len - 10.5f, 3.2f, 1.3f), P(len + 1, -0.6f, 3.4f), 46);
            Shot("03_busy_high", P(len * 0.12f, -7, 8.5f), P(len * 0.72f, 1.5f, 0), 50);
            Shot("04_side_wide", P(len * 0.5f, -16, 5), P(len * 0.55f, 4, 0.5f), 50);
            Shot("05_back_to_crypt", P(len - 4, -3, 3.2f), P(0, 0, 1.5f), 55);
            Shot("06_low_skull", P(len * 0.45f, -9, 0.6f), P(len * 0.85f, 2, 2.5f), 50);
            Shot("07_district_over_fence", P(len * 0.35f, 26, 11), P(len * 0.45f, 42, 0), 55);
            Shot("08_district_other_side", P(len * 0.35f, -26, 11), P(len * 0.45f, -42, 0), 55);

            var smelter = Object.FindObjectsByType<Smelter>(FindObjectsSortMode.None).FirstOrDefault(s => s.Built);
            if (smelter != null)
            {
                var sp = smelter.transform.position;
                var toward = Flat(ctx.StairTop - sp).normalized;
                Shot("09_smelter", sp + toward * 6.5f + Vector3.up * 1.6f + Vector3.Cross(Vector3.up, toward) * 2f, sp + Vector3.up * 1.2f, 45);
            }

            // The workshop: the player goes down (the workshop light comes on below y -1.5), the camera in the doorway.
            var gary = GameObject.Find("Necromancer");
            if (gary != null)
            {
                var g = gary.transform.position;
                var face = gary.transform.forward; face.y = 0; face.Normalize();
                ctx.Player.Teleport(g + face * 4f + Vector3.up * 0.1f, Quaternion.LookRotation(-face));
                for (int i = 0; i < 10; i++) yield return null;
                Shot("10_workshop", g + face * 6.5f + Vector3.up * 1.9f + Vector3.Cross(Vector3.up, face) * 1.5f, g + Vector3.up * 1.4f, 55);
            }

            // First person (view-model on, HUD off): digging a grave, then carrying a stack toward the portal.
            MarketingStates.HidePlayerModel(ctx, false);
            var adapter = Object.FindFirstObjectByType<PlayerInputAdapter>();
            if (adapter != null) adapter.enabled = false;
            var verbs = ctx.Player.GetComponent<PlayerVerbs>() ?? Object.FindFirstObjectByType<PlayerVerbs>();
            var grave = Grave.All.Where(gr => gr != null && gr.isActiveAndEnabled && gr.Progress < 0.2f)
                                 .OrderBy(gr => Vector3.Distance(gr.transform.position, ctx.StairTop + ctx.Fwd * 6f)).FirstOrDefault();
            if (grave != null && verbs != null)
            {
                verbs.Select(verbs.Has(Equip.Digger) ? Equip.Digger : Equip.Hands);
                var gp = grave.transform.position;
                var from = gp - ctx.Fwd * 1.7f;
                yield return AimAt(ctx, from, gp + Vector3.up * 0.1f);
                for (int i = 0; i < 40; i++) { verbs.Swing(Time.deltaTime, true); yield return null; }
                for (int i = 0; i < 7; i++) { verbs.Swing(Time.deltaTime, true); yield return null; }
                MarketingShot.StillFrom(ctx.PlayerCam, Path.Combine(dir, "11_fp_dig.png"), W, H);
            }

            Assert.IsNotNull(verbs, "no PlayerVerbs");
            verbs.Select(Equip.Hands);
            int got = 0;
            foreach (var p in LootPickup.Loose.Where(l => l != null).OrderBy(l => Vector3.Distance(l.transform.position, ctx.StairTop)).Take(12).ToList())
            {
                if (got >= 5) break;
                var lp = p.transform.position;
                yield return AimAt(ctx, lp - ctx.Fwd * 1.4f, lp);
                yield return null;
                if (verbs.PickUp()) got++;
            }
            yield return AimAt(ctx, ctx.StairTop + ctx.Fwd * (len * 0.55f), ctx.Portal + Vector3.up * 2.5f);
            for (int i = 0; i < 20; i++) yield return null; // let the stack sway settle
            MarketingShot.StillFrom(ctx.PlayerCam, Path.Combine(dir, "12_fp_carry.png"), W, H);
            Debug.Log($"[Marketing] stills {label}: carried {got}");
            if (adapter != null) adapter.enabled = true;
            Assert.IsTrue(File.Exists(Path.Combine(dir, "01_stairtop.png")));
        }

        /// <summary>Stands the player at <paramref name="from"/> (on the ground) and turns the view onto <paramref name="at"/>.</summary>
        internal static IEnumerator AimAt(MarketingStates.Ctx ctx, Vector3 from, Vector3 at)
        {
            var flat = Flat(at - from);
            ctx.Player.Teleport(from + Vector3.up * 0.1f, Quaternion.LookRotation(flat.sqrMagnitude > 1e-4f ? flat : ctx.Fwd));
            yield return null;
            yield return null;
            var cam = ctx.PlayerCam.transform;
            float Err() => Vector3.SignedAngle(cam.forward, (at - cam.position).normalized, cam.right);
            // Measure how many degrees one pixel of look turns the view (and which way), then close the gap.
            float e0 = Err();
            ctx.Player.Look(new Vector2(0f, 1f));
            float perPixel = e0 - Err();
            if (Mathf.Abs(perPixel) > 1e-4f)
                for (int i = 0; i < 4 && Mathf.Abs(Err()) > 0.3f; i++)
                    ctx.Player.Look(new Vector2(0f, Err() / perPixel));
            yield return null;
        }

        static Vector3 Flat(Vector3 v) { v.y = 0; return v; }
    }
}
