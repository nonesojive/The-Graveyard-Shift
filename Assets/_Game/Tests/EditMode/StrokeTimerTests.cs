using GraveyardShift.Gameplay.Player;
using NUnit.Framework;
using UnityEngine;

namespace GraveyardShift.Tests
{
    /// <summary>Hold to keep swinging (owner, 2026-11-18): one blow per stroke, at the stroke's impact point.</summary>
    public class StrokeTimerTests
    {
        static int Blows(StrokeTimer t, float seconds, float rate, float dt = 1f / 60f, bool holding = true)
        {
            int n = 0;
            for (float s = 0f; s < seconds - 1e-4f; s += dt)
                if (t.Tick(dt, holding, rate)) n++;
            return n;
        }

        [Test]
        public void Holding_lands_one_blow_per_stroke()
        {
            var t = new StrokeTimer();
            // 2 strokes a second for 3 s: 6 strokes started, each blow at 60% of its stroke.
            Assert.AreEqual(6, Blows(t, 3f, 2f));
        }

        [Test]
        public void Faster_swing_means_more_blows()
        {
            Assert.Greater(Blows(new StrokeTimer(), 4f, 1.5f), Blows(new StrokeTimer(), 4f, 1f));
        }

        [Test]
        public void Letting_go_in_the_windup_cancels_the_blow()
        {
            var t = new StrokeTimer();
            Assert.AreEqual(0, Blows(t, 0.2f, 1f)); // phase 0.2, still winding up
            Assert.IsFalse(t.Tick(0.1f, false, 1f));
            Assert.IsFalse(t.Active);
        }

        [Test]
        public void Letting_go_after_the_blow_finishes_the_stroke_then_stops()
        {
            var t = new StrokeTimer();
            Assert.AreEqual(1, Blows(t, 0.65f, 1f));
            Assert.IsTrue(t.Active);
            Assert.AreEqual(0, Blows(t, 1f, 1f, holding: false));
            Assert.IsFalse(t.Active);
        }

        // Post-playtest fix (2026-11-21): the overshoot carries into the next stroke, so the blow count over a hold
        // doesn't depend on the frame rate (it used to drop the overshoot: slower strokes at low fps and high swing).
        [TestCase(1.8f)]
        [TestCase(2.16f)]
        [TestCase(6f)]
        public void Same_blows_at_any_frame_rate(float rate)
        {
            int expected = (int)(10f * rate - StrokeTimer.Impact) + 1; // blows at (k + Impact) / rate inside 10 s
            foreach (float fps in new[] { 15f, 30f, 60f, 144f })
                Assert.AreEqual(expected, Blows(new StrokeTimer(), 10f, rate, 1f / fps), 1, $"{fps} fps at {rate}/s");
        }

        [Test]
        public void Overshoot_past_the_impact_point_still_lands_the_next_blow()
        {
            var t = new StrokeTimer();
            Assert.IsFalse(t.Tick(0.5f, true, 1f));  // 0.5, winding up
            Assert.IsTrue(t.Tick(0.3f, true, 1f));   // 0.8, blow 1
            Assert.IsTrue(t.Tick(0.85f, true, 1f));  // 1.65: wraps to 0.65, past the next impact: blow 2
            Assert.AreEqual(0.65f, t.Phase, 1e-4f);
            Assert.IsFalse(t.Tick(0.3f, true, 1f));  // 0.95
            Assert.IsFalse(t.Tick(0.2f, true, 1f));  // wraps to 0.15
            Assert.AreEqual(0.15f, t.Phase, 1e-4f);
        }

        [Test]
        public void A_frame_longer_than_a_stroke_lands_one_blow_and_owes_the_rest()
        {
            // 0.33 s frames (Unity's max delta) at 9 strokes a second, three strokes a frame: one blow a frame.
            var t = new StrokeTimer();
            int blows = 0;
            for (int i = 0; i < 3; i++) if (t.Tick(0.33f, true, 9f)) blows++;
            Assert.AreEqual(3, blows);
            // One hitch, then normal frames: the owed strokes are paid one a frame, never in a burst.
            var u = new StrokeTimer();
            Assert.IsTrue(u.Tick(0.33f, true, 9f));
            int next = 0;
            for (int i = 0; i < 4; i++) if (u.Tick(1f / 60f, true, 9f)) next++;
            Assert.AreEqual(2, next); // the owed two strokes (capped at MaxOwedStrokes) land on the next frames
            // Letting go drops the debt.
            u.Cancel();
            Assert.IsFalse(u.Active);
            Assert.IsFalse(u.Tick(1f / 60f, false, 9f));
        }

        [Test]
        public void Stroke_pose_lifts_then_bites_then_returns()
        {
            Assert.AreEqual(0f, PlayerViewModel.StrokePose(-1f, 0.45f));
            Assert.Less(PlayerViewModel.StrokePose(StrokeTimer.WindupEnd - 0.01f, 0.45f), -0.4f); // wound up
            Assert.AreEqual(1f, PlayerViewModel.StrokePose(StrokeTimer.Impact + 0.01f, 0.45f));    // in the dirt
            Assert.AreEqual(0f, PlayerViewModel.StrokePose(1f, 0.45f), 1e-4f);                  // back at rest
        }

        [Test]
        public void Jab_is_out_of_view_at_rest_and_lands_at_full_reach_on_the_blow()
        {
            Assert.AreEqual(0f, PlayerViewModel.JabReach(-1f));
            Assert.AreEqual(0f, PlayerViewModel.JabReach(0.2f));                       // waits through the wind-up
            Assert.AreEqual(1f, PlayerViewModel.JabReach(StrokeTimer.Impact), 1e-4f);  // full reach as the blow lands
            Assert.AreEqual(1f, PlayerViewModel.JabReach(0.65f));                      // holds a beat
            Assert.AreEqual(0f, PlayerViewModel.JabReach(0.97f), 1e-4f);               // gone before the next one
        }

        [Test]
        public void Hands_fov_scale_matches_a_camera_at_the_hands_fov()
        {
            Assert.AreEqual(1f, PlayerViewModel.FovScale(60f, 60f), 1e-5f);
            // At 75 degrees a point scaled across the view by k projects where it would at 60 degrees.
            float k = PlayerViewModel.FovScale(75f, 60f);
            float at60 = 0.3f / Mathf.Tan(30f * Mathf.Deg2Rad);
            float at75 = 0.3f * k / Mathf.Tan(37.5f * Mathf.Deg2Rad);
            Assert.AreEqual(at60, at75, 1e-5f);
        }
    }
}
