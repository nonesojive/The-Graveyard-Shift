using System.Collections;
using System.IO;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Stamina;
using GraveyardShift.Core.Stats;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Minions;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// Stamina in the real scene (spec 2026-11-21-stamina-design, Task 2): sprint and every blow spend it; exhausted
    /// means no sprint and 60% stroke rate until 30% is back; nightfall refills it; minions have none; the HUD bar is
    /// cached. The input adapter is switched off so the tests own the motor's input.
    /// </summary>
    public class StaminaSceneTests
    {
        // The powers spike keeps the nightly crew down in the game; these tests raise minions from the stat sheet.
        [SetUp] public void CrewOn() => NightlyCrewSwitch.On();
        [TearDown] public void CrewRestore() => NightlyCrewSwitch.Restore();

        [SetUp, TearDown]
        public void ForgetLoot()
        {
            var reset = typeof(LootPickup).GetMethod("ResetStatics", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Assert.IsNotNull(reset, "LootPickup.ResetStatics was renamed or removed");
            reset.Invoke(null, null);
        }

        static FirstPersonMotor Player(out PlayerVerbs verbs)
        {
            var motor = Object.FindFirstObjectByType<FirstPersonMotor>();
            verbs = motor.GetComponent<PlayerVerbs>();
            var input = motor.GetComponent<PlayerInputAdapter>();
            if (input != null) input.enabled = false; // the tests drive SetMoveInput / Swing themselves
            return motor;
        }

        static IEnumerator StartNight(GameSession s)
        {
            s.Stats.AddModifier(new StatModifier(StatId.NightLength, StatOp.Add, 1000, s));
            var night = Object.FindFirstObjectByType<NightController>();
            night.BeginNight();
            yield return night.UntilNightReady();
        }

        static void OnTheLawn(FirstPersonMotor player)
        {
            var top = GameObject.Find("StairTop").transform.position;
            player.Teleport(top + new Vector3(4f, 0.1f, 4f), Quaternion.identity);
        }

        /// <summary>Review Focus 1: Shift held while standing still spends nothing and is not a sprint.</summary>
        [UnityTest]
        public IEnumerator HoldingShiftStill_DrainsNothing()
        {
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            var player = Player(out var verbs);
            Assert.IsNotNull(verbs.Stamina, "PlayerVerbs owns the stamina");
            yield return StartNight(s);
            OnTheLawn(player);
            s.Stats.AddModifier(new StatModifier(StatId.StaminaRegen, StatOp.Multiply, 0f, s)); // no refill to hide a drain
            yield return null;
            verbs.Stamina.SpendBlow(); // off full, so a drain would show and regen can't mask it
            float start = verbs.Stamina.Current;
            for (int i = 0; i < 90; i++)
            {
                player.SetMoveInput(Vector2.zero, true);
                yield return null;
                Assert.IsFalse(player.IsSprinting, "standing still with Shift is not a sprint");
            }
            Assert.AreEqual(start, verbs.Stamina.Current, 1e-4f, "Shift held still drains nothing");
        }

        /// <summary>Sprinting drains 20/s; at 0 the player is exhausted and can't sprint (walks at normal speed) until 30% is back.</summary>
        [UnityTest]
        public IEnumerator SprintDrains_ThenExhaustedBlocksSprint()
        {
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            var player = Player(out var verbs);
            yield return StartNight(s);
            OnTheLawn(player);
            s.Stats.AddModifier(new StatModifier(StatId.StaminaMax, StatOp.Multiply, 0.2f, s)); // 20: one second of sprint
            yield return null;
            Assert.AreEqual(20f, verbs.Stamina.Max, 1e-3f, "limits follow the stats");
            bool sawSprint = false;
            float t = 0f;
            while (!verbs.Stamina.Exhausted && t < 4f)
            {
                player.SetMoveInput(Vector2.up, true);
                yield return null;
                t += Time.deltaTime;
                sawSprint |= player.IsSprinting;
            }
            Assert.IsTrue(sawSprint, "moving with Shift sprints");
            Assert.IsTrue(verbs.Stamina.Exhausted, $"sprinting ran it dry (after {t:0.00} s)");
            Assert.Greater(t, 0.6f, "about a second from 20 at 20/s, not at once");
            for (int i = 0; i < 10; i++)
            {
                player.SetMoveInput(Vector2.up, true);
                yield return null;
                if (!verbs.Stamina.Exhausted) break;
                Assert.IsFalse(player.IsSprinting, "exhausted: Shift does not sprint");
                Assert.IsFalse(verbs.Stamina.CanSprint);
            }
            // Walking spends nothing: with Shift up it refills past 30% and the sprint comes back.
            t = 0f;
            while (verbs.Stamina.Exhausted && t < 4f) { player.SetMoveInput(Vector2.up, false); yield return null; t += Time.deltaTime; }
            Assert.IsFalse(verbs.Stamina.Exhausted, "back past 30% while walking");
            Assert.GreaterOrEqual(verbs.Stamina.Current, StaminaCore.ExhaustedRecover * verbs.Stamina.Max - 1e-3f);
            player.SetMoveInput(Vector2.up, true);
            yield return null;
            Assert.IsTrue(player.IsSprinting, "and Shift sprints again");
            player.SetMoveInput(Vector2.zero, false);
        }

        /// <summary>
        /// Owner's playtest, 2026-11-27: "should not be able to sprint and use grasp at same time; you slow to walking
        /// when using grasp". While the Grasp is held Shift is ignored: no sprint, walking speed, no stamina spent.
        /// </summary>
        [UnityTest]
        public IEnumerator GraspHeld_NoSprint_WalkingSpeed_NoStaminaSpent()
        {
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            var player = Player(out var verbs);
            yield return StartNight(s);
            OnTheLawn(player);
            s.Stats.AddModifier(new StatModifier(StatId.PullRange, StatOp.Add, 4f, s)); // the Grasp learned
            s.Stats.AddModifier(new StatModifier(StatId.StaminaRegen, StatOp.Multiply, 0f, s));
            yield return null;
            verbs.Stamina.SpendBlow(); // off full, so a drain would show
            float start = verbs.Stamina.Current;
            float walk = s.Stats.Get(StatId.MoveSpeed);
            float fastest = 0f;
            for (float t = 0f; t < 0.8f; t += Time.deltaTime) // by time: batch frames are short
            {
                verbs.Pull(Time.deltaTime, true);
                player.SetMoveInput(Vector2.up, true);
                yield return null;
                Assert.IsTrue(verbs.IsPulling, "the Grasp is held");
                Assert.IsFalse(player.IsSprinting, "Grasp held: Shift does not sprint");
                var v = player.Velocity;
                v.y = 0f;
                fastest = Mathf.Max(fastest, v.magnitude);
            }
            Assert.AreEqual(start, verbs.Stamina.Current, 1e-4f, "no stamina spent while grasping");
            Assert.Greater(fastest, walk * 0.8f, "still walking");
            Assert.LessOrEqual(fastest, walk * 1.05f, "at walking speed, not a sprint");
            // Let go: the sprint comes back.
            verbs.Pull(Time.deltaTime, false);
            player.SetMoveInput(Vector2.up, true);
            yield return null;
            Assert.IsTrue(player.IsSprinting, "Grasp released: Shift sprints again");
            player.SetMoveInput(Vector2.zero, false);
        }

        /// <summary>
        /// Review Focus 2: exhausted strokes come at 60% of the rate, then at full rate once 30% is back, and over the hold
        /// the blow count is exactly what the stroke progress gives (no blow lost or doubled when the rate changes).
        /// </summary>
        [UnityTest]
        public IEnumerator ExhaustedSwing_ContinuesAt60Percent_NoLostOrDoubleBlows()
        {
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            var player = Player(out var verbs);
            yield return StartNight(s);
            // Hands barely scratch it, so the target lasts the whole hold. Base regen: exhausted, blows are free and the
            // refill runs at once (Task 2 fix), so 30% is back after 1.2 s of swinging; at full rate 4 a blow with no
            // refill (blows 0.56 s apart, under the rest delay) runs it dry again: several exhausted -> full -> exhausted
            // switches inside the hold.
            s.Stats.AddModifier(new StatModifier(StatId.HandSpeed, StatOp.Multiply, 0.0001f, s));
            Grave grave = null;
            for (float w = 0f; w < 3f && grave == null; w += Time.deltaTime)
            {
                foreach (var g in Grave.All)
                    if (g != null && g.IsDiggable) { grave = g; break; }
                yield return null;
            }
            Assert.IsNotNull(grave, "a diggable grave");
            var cam = player.Camera;
            var at = grave.transform.position;
            var feet = at + new Vector3(0f, 0.1f, -1.5f);
            if (Portal.Active != null)
            {
                var away = at - Portal.Active.BaseCentre; away.y = 0f;
                if (away.sqrMagnitude > 0.01f) feet = at + away.normalized * 1.5f + Vector3.up * 0.1f;
            }
            yield return OvertimeLookShotTests.View(player, cam, feet, at, 0.3f);
            yield return null;
            Assert.IsNotNull(verbs.Target, "aimed at the grave (or its cross)");

            verbs.Select(Equip.Hands);
            verbs.Stamina.SpendSprint(100f);
            Assert.IsTrue(verbs.Stamina.Exhausted);
            float rate = PlayerVerbs.BaseStrokeRate(Equip.Hands) * PlayerVerbs.SwingFor(Equip.Hands, s.Stats);
            const float dt = 1f / 60f;
            double strokes = 0;
            int blows = 0, exhaustedBlows = 0, fullBlows = 0;
            float lastBlow = -1f, now = 0f, firstBlowAt = -1f;
            float minFullGap = float.MaxValue, maxFullGap = 0f, minTiredGap = float.MaxValue, maxTiredGap = 0f;
            bool prevTired = true, wasTired = true;
            int recoveries = 0, exhaustions = 0;
            for (int i = 0; i < 600; i++)
            {
                float factor = verbs.Stamina.StrokeFactor;
                bool tired = verbs.Stamina.Exhausted;
                if (tired != wasTired) { if (tired) exhaustions++; else recoveries++; wasTired = tired; }
                strokes += dt * rate * factor;
                now += dt;
                if (verbs.Swing(dt, true))
                {
                    blows++;
                    if (blows == 1) firstBlowAt = now;
                    if (tired) exhaustedBlows++; else fullBlows++;
                    if (lastBlow >= 0f && tired == prevTired)
                    {
                        float gap = now - lastBlow;
                        if (tired) { minTiredGap = Mathf.Min(minTiredGap, gap); maxTiredGap = Mathf.Max(maxTiredGap, gap); }
                        else { minFullGap = Mathf.Min(minFullGap, gap); maxFullGap = Mathf.Max(maxFullGap, gap); }
                    }
                    lastBlow = now;
                    prevTired = tired;
                }
                verbs.Stamina.Tick(dt);
            }
            verbs.Swing(dt, false);
            Assert.Greater(exhaustedBlows, 0, "blows landed while exhausted: work never stops");
            Assert.Greater(fullBlows, 2, "and at full rate once 30% was back");
            Assert.GreaterOrEqual(recoveries, 2, "swinging nonstop still recovers (exhausted blows are free)");
            Assert.GreaterOrEqual(exhaustions, 1, "and runs dry again at full rate");
            int lo = (int)System.Math.Floor(strokes - StrokeTimer.Impact - 1e-3) + 1;
            int hi = (int)System.Math.Floor(strokes - StrokeTimer.Impact + 1e-3) + 1;
            Assert.That(blows, Is.InRange(lo, hi), $"no lost or double blows: {strokes:0.000} strokes of progress");
            Assert.AreEqual(1f / rate, minFullGap, dt * 1.01f, "full rate");
            Assert.AreEqual(1f / rate, maxFullGap, dt * 1.01f, "full rate");
            // The hold starts exhausted: its first blow lands at the 60% rate (later exhausted spells are short, since
            // recovery runs while swinging, so they rarely hold two whole exhausted strokes in a row).
            Assert.AreEqual(StrokeTimer.Impact / (rate * StaminaCore.ExhaustedStrokeFactor), firstBlowAt, dt * 1.01f, "60% while exhausted");
            if (minTiredGap < float.MaxValue)
                Assert.AreEqual(1f / (rate * StaminaCore.ExhaustedStrokeFactor), minTiredGap, dt * 1.01f, "60% while exhausted");
            Assert.Less(verbs.Stamina.Current, verbs.Stamina.Max, "full-rate blows spend");
        }

        /// <summary>Review Focus 3: a night ended exhausted (no regen through the Day) begins the next one full.</summary>
        [UnityTest]
        public IEnumerator Nightfall_RefillsStamina()
        {
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            var player = Player(out var verbs);
            yield return StartNight(s);
            s.Stats.AddModifier(new StatModifier(StatId.StaminaRegen, StatOp.Multiply, 0f, s));
            yield return null;
            verbs.Stamina.SpendSprint(100f);
            Assert.IsTrue(verbs.Stamina.Exhausted);
            var night = Object.FindFirstObjectByType<NightController>();
            night.EndNight();
            night.ContinueToDay();
            for (int i = 0; i < 5; i++) yield return null;
            Assert.AreEqual(NightPhase.Day, s.Clock.Phase);
            Assert.IsTrue(verbs.Stamina.Exhausted, "nothing refilled it through the Day (regen 0)");
            night.BeginNight();
            yield return night.UntilNightReady();
            Assert.AreEqual(verbs.Stamina.Max, verbs.Stamina.Current, 1e-4f, "nightfall refills it");
            Assert.IsFalse(verbs.Stamina.Exhausted);
        }

        /// <summary>Minions have no stamina: a digger works the same with the player exhausted as with the player fresh.</summary>
        [UnityTest]
        public IEnumerator MinionsUnaffected()
        {
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            var player = Player(out var verbs);
            s.Stats.AddModifier(new StatModifier(StatId.MinionDiggers, StatOp.Add, 1, s));
            yield return StartNight(s);
            OnTheLawn(player);
            s.Stats.AddModifier(new StatModifier(StatId.StaminaRegen, StatOp.Multiply, 0f, s));
            var brains = Object.FindObjectsByType<MinionBrain>(FindObjectsSortMode.None);
            Assert.AreEqual(1, brains.Length);
            var digger = brains[0];
            float t = 0f;
            while (!digger.IsDigging && t < 30f) { t += Time.deltaTime; yield return null; }
            Assert.IsTrue(digger.IsDigging, "the digger reached a grave");
            var target = digger.WorkTarget;

            IEnumerator Rate(System.Action<float> done)
            {
                float p0 = target.Progress, time = 0f;
                for (int i = 0; i < 20 && digger.IsDigging && ReferenceEquals(digger.WorkTarget, target); i++) { yield return null; time += Time.deltaTime; }
                done((target.Progress - p0) / Mathf.Max(time, 1e-5f));
            }
            float fresh = 0f, tired = 0f;
            Assert.IsFalse(verbs.Stamina.Exhausted);
            yield return Rate(r => fresh = r);
            verbs.Stamina.SpendSprint(100f);
            Assert.IsTrue(verbs.Stamina.Exhausted);
            yield return Rate(r => tired = r);
            Assert.Greater(fresh, 0f, "it was digging");
            Assert.AreEqual(fresh, tired, fresh * 0.05f, "the player's stamina never touches a minion's work rate");
        }

        /// <summary>The HUD bar: shown while not full, fades out when full, pulses when exhausted; its per-frame update allocates nothing.</summary>
        [UnityTest]
        public IEnumerator HudBar_AllocatesNothing()
        {
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            var player = Player(out var verbs);
            var hud = Object.FindFirstObjectByType<GreyboxHud>();
            yield return StartNight(s);
            s.Stats.AddModifier(new StatModifier(StatId.StaminaRegen, StatOp.Multiply, 0f, s));
            yield return null;

            // Full: it fades out.
            for (int i = 0; i < 120; i++) hud.TickStaminaBar(1f / 60f);
            Assert.AreEqual(0f, hud.StaminaBarAlpha, 1e-3f, "full: faded out");
            // Spent: it shows.
            verbs.Stamina.SpendSprint(2.5f); // 50 of 100
            for (int i = 0; i < 30; i++) hud.TickStaminaBar(1f / 60f);
            Assert.AreEqual(1f, hud.StaminaBarAlpha, 1e-3f, "half: shown");
            Assert.AreEqual(0.5f, hud.StaminaBarFill, 1e-3f);
            Assert.AreEqual(0f, hud.StaminaBarPulse, 1e-4f, "no pulse unless exhausted");
            // Exhausted: it pulses.
            verbs.Stamina.SpendSprint(100f);
            float lo = 1f, hi = 0f;
            for (int i = 0; i < 120; i++) { hud.TickStaminaBar(1f / 60f); lo = Mathf.Min(lo, hud.StaminaBarPulse); hi = Mathf.Max(hi, hud.StaminaBarPulse); }
            Assert.Greater(hi - lo, 0.5f, "exhausted: it pulses");

            long before = System.GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 300; i++)
            {
                hud.TickStaminaBar(1f / 60f);
                GreyboxHud.StaminaBarLayout(1280f, 720f, hud.StaminaBarFill, hud.StaminaBarAlpha, hud.StaminaBarPulse, out _, out _, out _, out _);
            }
            Assert.AreEqual(0, System.GC.GetAllocatedBytesForCurrentThread() - before, "the bar allocates nothing per frame");

            // Bottom centre, slim, clear of the slot bar's row (bottom right) and the wallet (top left).
            GreyboxHud.StaminaBarLayout(1280f, 720f, 1f, 1f, 0f, out var back, out _, out _, out _);
            Assert.AreEqual(640f, back.center.x, 0.5f, "centred");
            Assert.Greater(back.yMin, 720f * 0.85f, "at the bottom");
            Assert.LessOrEqual(back.height, 12f, "slim");
            Assert.LessOrEqual(back.yMax, 720f - GreyboxHud.SlotsMargin - 26f, "above the slot bar's row, so a narrow screen never overlaps them");
            GreyboxHud.StaminaBarLayout(960f, 720f, 1f, 1f, 0f, out var narrow, out _, out _, out _);
            Assert.Greater(narrow.xMin, 0f, "fits a 4:3 screen");
        }

        /// <summary>Review shots of the bar over the player's view: full (faded out), half, exhausted. Explicit.</summary>
        [UnityTest, Explicit]
        public IEnumerator CaptureHudBarShots()
        {
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            var player = Player(out var verbs);
            var hud = Object.FindFirstObjectByType<GreyboxHud>();
            yield return StartNight(s);
            OnTheLawn(player);
            s.Stats.AddModifier(new StatModifier(StatId.StaminaRegen, StatOp.Multiply, 0f, s));
            for (int i = 0; i < 30; i++) yield return null;
            string dir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Review", "stamina");
            Directory.CreateDirectory(dir);

            for (int i = 0; i < 120; i++) hud.TickStaminaBar(1f / 60f);
            Shot(player.Camera, hud, Path.Combine(dir, "hud_bar_full.png"));
            verbs.Stamina.SpendSprint(2.5f);
            for (int i = 0; i < 60; i++) hud.TickStaminaBar(1f / 60f);
            Shot(player.Camera, hud, Path.Combine(dir, "hud_bar_half.png"));
            verbs.Stamina.SpendSprint(100f);
            float best = 0f;
            for (int i = 0; i < 120 && best < 0.95f; i++) { hud.TickStaminaBar(1f / 60f); best = hud.StaminaBarPulse; }
            Shot(player.Camera, hud, Path.Combine(dir, "hud_bar_exhausted.png"));
            Debug.Log("[StaminaShots] wrote " + dir);
        }

        // The camera, then the bar drawn with the HUD's own layout and colours (IMGUI itself never renders into a texture).
        static void Shot(Camera cam, GreyboxHud hud, string file)
        {
            const int w = 1280, h = 720;
            var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32);
            var old = cam.targetTexture;
            cam.targetTexture = rt;
            cam.Render();
            cam.targetTexture = old;
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            GreyboxHud.StaminaBarLayout(w, h, hud.StaminaBarFill, hud.StaminaBarAlpha, hud.StaminaBarPulse, out var back, out var fill, out var backCol, out var fillCol);
            GL.PushMatrix();
            GL.LoadPixelMatrix(0, w, h, 0);
            var white = Texture2D.whiteTexture;
            Graphics.DrawTexture(back, white, new Rect(0, 0, 1, 1), 0, 0, 0, 0, backCol * 0.5f);
            Graphics.DrawTexture(fill, white, new Rect(0, 0, 1, 1), 0, 0, 0, 0, fillCol * 0.5f);
            GL.PopMatrix();
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            File.WriteAllBytes(file, tex.EncodeToPNG());
            Object.Destroy(tex);
        }
    }
}
