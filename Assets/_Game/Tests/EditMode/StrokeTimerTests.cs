using GraveyardShift.Gameplay.Player;
using NUnit.Framework;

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

        [Test]
        public void Stroke_pose_lifts_then_bites_then_returns()
        {
            Assert.AreEqual(0f, PlayerViewModel.StrokePose(-1f, 0.45f));
            Assert.Less(PlayerViewModel.StrokePose(StrokeTimer.WindupEnd - 0.01f, 0.45f), -0.4f); // wound up
            Assert.AreEqual(1f, PlayerViewModel.StrokePose(StrokeTimer.Impact + 0.01f, 0.45f));    // in the dirt
            Assert.AreEqual(0f, PlayerViewModel.StrokePose(1f, 0.45f), 1e-4f);                  // back at rest
        }
    }
}
