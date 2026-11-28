using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GraveyardShift.Tests.Marketing
{
    /// <summary>
    /// Proof of the capture method (plan Task 2): the full late game, a 5 s push toward the portal at 1920x1080 into
    /// Marketing/captures/raw/proof/, plus scouting stills of the yard for planning shots (Marketing/captures/scout/).
    /// Explicit: batch <c>-runTests -testPlatform PlayMode -testFilter MarketingProofCapture</c>.
    /// </summary>
    public class MarketingProofCapture
    {
        [UnityTest, Explicit("Marketing capture")]
        public IEnumerator Proof_PortalPush()
        {
            var ctx = new MarketingStates.Ctx();
            yield return MarketingStates.Full(ctx);
            MarketingStates.HidePlayerModel(ctx, true);

            Vector3 up = Vector3.up;
            Vector3 P(float fwd, float right, float height) => ctx.StairTop + ctx.Fwd * fwd + ctx.Right * right + up * height;
            float len = Vector3.Distance(Flat(ctx.StairTop), Flat(ctx.Portal));

            // Scouting stills: where things are, at the PC look.
            var scout = Path.Combine(MarketingShot.Root, "captures", "scout");
            var spots = new (string name, Vector3 pos, Vector3 at, float fov)[]
            {
                ("s01_stair_eye", P(1, 0, 1.7f), P(len, 0, 3), 60),
                ("s02_stair_high", P(-3, 0, 9), P(len * 0.6f, 0, 0), 55),
                ("s03_mid_low_left", P(len * 0.45f, -9, 0.6f), P(len * 0.85f, 2, 2.5f), 50),
                ("s04_portal_close", P(len - 9, 2.5f, 1.4f), P(len + 1, 0, 3.2f), 45),
                ("s05_birdseye", P(len * 0.5f, 0, 38), P(len * 0.5f + 0.01f, 0, 0), 60),
                ("s06_side_wide", P(len * 0.5f, -18, 6), P(len * 0.5f, 4, 0), 55),
                ("s07_back_from_portal", P(len - 4, -3, 3.5f), P(0, 0, 1), 55),
                ("s08_outside_fence_high", P(len * 0.3f, 30, 16), P(len * 0.5f, 0, 0), 55),
            };
            foreach (var s in spots)
                MarketingShot.Still(Path.Combine(scout, s.name + ".png"), 1920, 1080, new CamKey(0, s.pos, s.at, s.fov), ctx.PlayerCam);

            var keys = new List<CamKey>
            {
                new CamKey(0f, P(len * 0.35f, -1.5f, 2.2f), P(len + 1, 0, 3.5f), 50),
                new CamKey(5f, P(len * 0.62f, -0.6f, 1.8f), P(len + 1, 0, 3.8f), 48),
            };
            var dir = Path.Combine(MarketingShot.Root, "captures", "raw", "proof");
            yield return MarketingShot.Render(dir, 1920, 1080, 5f, keys, ctx.PlayerCam);
            Assert.AreEqual(150, Directory.GetFiles(dir, "f*.png").Length);
        }

        static Vector3 Flat(Vector3 v) { v.y = 0; return v; }
    }
}
