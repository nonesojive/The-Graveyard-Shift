using System.Collections;
using System.IO;
using System.Linq;
using GraveyardShift.Core.Economy;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Progression;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GraveyardShift.Tests.Marketing
{
    /// <summary>
    /// First-person trailer shots with the HUD on (plan Task 5, after the owner's fixes, 2026-11-23): FP_dig_bare (Night 1,
    /// bare hands), FP_dig (the demo, the shovel), FP_carry (walking a stack toward the portal), FP_deposit (tossing it onto
    /// the base). The HUD is IMGUI, which batch mode never draws, so these run in a WINDOWED editor (no -batchmode) and grab
    /// the game view with ScreenCapture at the end of each stepped frame. The game view is set to 1920x1080 first.
    /// Frames: Marketing/captures/raw/&lt;id&gt;/f0000.png on. Run with -testFilter MarketingHudCapture, not in batch.
    /// </summary>
    [Explicit]
    public class MarketingHudCapture
    {
        const int W = 1920, H = 1080, Fps = 30;
        static string Raw(string id) => Path.Combine(MarketingShot.Root, "captures", "raw", id);

        [UnityTest]
        public IEnumerator FP_DigBare()
        {
            var ctx = new MarketingStates.Ctx();
            yield return Prepare(ctx, EditionKind.Demo, false);
            var verbs = Object.FindFirstObjectByType<PlayerVerbs>();
            verbs.Select(Equip.Hands);
            yield return AimAtFreeGrave(ctx);
            yield return Capture("FP_dig_bare", 5f, () => verbs.Swing(Time.deltaTime, true));
        }

        [UnityTest]
        public IEnumerator FP_Dig()
        {
            var ctx = new MarketingStates.Ctx();
            yield return Prepare(ctx, EditionKind.Demo, true);
            var verbs = Object.FindFirstObjectByType<PlayerVerbs>();
            verbs.Select(verbs.Has(Equip.Digger) ? Equip.Digger : Equip.Hands);
            yield return AimAtFreeGrave(ctx);
            yield return Capture("FP_dig", 5f, () => verbs.Swing(Time.deltaTime, true));
        }

        [UnityTest]
        public IEnumerator FP_CarryAndDeposit()
        {
            var ctx = new MarketingStates.Ctx();
            yield return Prepare(ctx, EditionKind.Demo, true);
            var verbs = Object.FindFirstObjectByType<PlayerVerbs>();
            verbs.Select(Equip.Hands);
            var stack = verbs.GetComponent<CarryStack>();
            float len = Vector3.Distance(ctx.StairTop, ctx.Portal);

            // Walk a stack up the avenue toward the portal.
            yield return MarketingStillsCapture.AimAt(ctx, ctx.StairTop + ctx.Fwd * (len * 0.1f), ctx.Portal + Vector3.up * 1.2f);
            yield return Fill(ctx, stack, 6);
            for (int i = 0; i < 15; i++) yield return null; // the sway settles
            float t0 = Time.time;
            yield return Capture("FP_carry", 3.5f, () =>
            {
                ctx.Player.SetMoveInput(new Vector2(0f, 1f), false);
                ctx.Player.Look(new Vector2(Mathf.Sin((Time.time - t0) * 0.9f) * 0.6f, 0f));
            });
            ctx.Player.SetMoveInput(Vector2.zero, false);

            // Toss it onto the portal's base, one piece every 0.4 s: the swirl takes it and the wallet ticks up.
            yield return MarketingStillsCapture.AimAt(ctx, ctx.Portal - ctx.Fwd * 3.3f, ctx.Portal + Vector3.up * 0.7f);
            yield return Fill(ctx, stack, 6);
            for (int i = 0; i < 15; i++) yield return null;
            int frame = 0;
            yield return Capture("FP_deposit", 5f, () => { if (frame++ % 12 == 6 && stack.Count > 0) verbs.Toss(); });
        }

        /// <summary>
        /// One take (owner's notes, 2026-11-23): dig a plain-or-deeper grave out with the shovel until it opens on a
        /// corpse, switch to hands, lift the corpse, turn and walk it to the portal, toss it onto the base. Frames go to
        /// FP_corpse; the trailers cut the dig, the lift and the deposit out of it (edl "clip" + "in"). The frame of each
        /// beat is logged ("open", "lift", "toss").
        /// </summary>
        [UnityTest]
        public IEnumerator FP_CorpseRun()
        {
            var ctx = new MarketingStates.Ctx();
            yield return Prepare(ctx, EditionKind.Demo, true);
            var verbs = Object.FindFirstObjectByType<PlayerVerbs>();
            var stack = verbs.GetComponent<CarryStack>();
            for (int i = 0; i < 90 && !Grave.All.Any(g => g != null && g.IsDiggable); i++) yield return null;

            var body = ctx.Session.Config.graveTypes.Where(t => t != null).SelectMany(t => t.remainsTable).Select(e => e.loot)
                .Where(l => l != null && l.name.Contains("Corpse")).OrderByDescending(l => l.name.Contains("Fresh")).First();
            var minions = Object.FindObjectsByType<Gameplay.Minions.MinionBrain>(FindObjectsSortMode.None);
            var grave = Grave.All.Where(g => g != null && g.IsDiggable && g.State == GraveState.Untouched && g.ClaimedBy == null)
                .Where(g => minions.All(m => Vector3.Distance(m.transform.position, g.transform.position) > 4f))
                .OrderByDescending(g => g.Type.digTime)
                .ThenBy(g => Mathf.Abs(Vector3.Distance(g.transform.position, ctx.Portal) - 11f)).First();
            grave.ClaimedBy = "marketing"; // no minion comes to help
            grave.SetFixedLoot(new[] { body });
            var gp = grave.transform.position;
            Debug.Log($"[MarketingHudCapture] FP_corpse: {grave.Type.displayName} (dig {grave.Type.digTime} s), {body.name}, {Vector3.Distance(gp, ctx.Portal):0.0} m from the portal");

            verbs.Select(verbs.Has(Equip.Digger) ? Equip.Digger : Equip.Hands);
            // Beside the grave, on the side away from the portal's axis, so the walk out is clear of the headstone.
            var side = Vector3.Dot(gp - ctx.Portal, ctx.Right) >= 0f ? ctx.Right : -ctx.Right;
            yield return MarketingStillsCapture.AimAt(ctx, gp + side * 1.8f - ctx.Fwd * 0.3f, gp + Vector3.up * 0.1f);
            var look = Calibrate(ctx);

            int phase = 0, f = 0, open = -1, lift = -1, toss = -1, waitFrom = 0;
            LootPickup corpse = null;
            yield return Capture("FP_corpse", 14f, () =>
            {
                switch (phase)
                {
                    case 0: // dig until it opens
                        if (grave.State != GraveState.Empty) verbs.Swing(Time.deltaTime, true);
                        else { open = f; phase = 1; waitFrom = f; }
                        break;
                    case 1: // look down at the body, switch to hands, lift
                        corpse ??= LootPickup.Loose.Where(l => l != null && l.Item.Def == body)
                            .OrderBy(l => Vector3.Distance(l.transform.position, gp)).FirstOrDefault();
                        if (f - waitFrom == 8) verbs.Select(Equip.Hands);
                        if (corpse != null) Steer(ctx, look, corpse.transform.position, 4f);
                        if (f - waitFrom >= 22 && corpse != null && verbs.PickUp()) { lift = f; phase = 2; }
                        else if (f - waitFrom >= 60) { if (corpse != null) stack.TryAdd(corpse); lift = f; phase = 2; }
                        break;
                    case 2: // turn to the portal and walk it over
                    {
                        var at = ctx.Portal + Vector3.up * 1.2f;
                        float yawErr = Steer(ctx, look, at, 5f);
                        var to = ctx.Portal - ctx.Player.transform.position; to.y = 0f;
                        bool there = to.magnitude < 3.3f;
                        ctx.Player.SetMoveInput(!there && Mathf.Abs(yawErr) < 35f ? new Vector2(0f, 1f) : Vector2.zero, false);
                        if (there) { phase = 3; waitFrom = f; }
                        break;
                    }
                    case 3: // look at the base, toss
                        Steer(ctx, look, ctx.Portal + Vector3.up * 0.4f, 3f);
                        if (f - waitFrom == 10 && stack.Count > 0) { verbs.Toss(); toss = f; phase = 4; }
                        break;
                }
                f++;
            });
            ctx.Player.SetMoveInput(Vector2.zero, false);
            Debug.Log($"[MarketingHudCapture] FP_corpse beats: open {open} lift {lift} toss {toss} (frames at 30 fps)");
            File.WriteAllText(Path.Combine(Raw("FP_corpse"), "beats.txt"), $"open {open}\nlift {lift}\ntoss {toss}\n");
            Assert.IsTrue(open >= 0 && lift >= 0 && toss >= 0, "the take missed a beat: see the log");
        }

        /// <summary>Degrees of yaw and pitch one pixel of look turns the view (signed), measured and undone.</summary>
        static Vector2 Calibrate(MarketingStates.Ctx ctx)
        {
            var cam = ctx.PlayerCam.transform;
            float y0 = cam.eulerAngles.y;
            ctx.Player.Look(new Vector2(1f, 0f));
            float yaw = Mathf.DeltaAngle(y0, cam.eulerAngles.y);
            ctx.Player.Look(new Vector2(-1f, 0f));
            float p0 = Mathf.Asin(cam.forward.y) * Mathf.Rad2Deg;
            ctx.Player.Look(new Vector2(0f, 1f));
            float pitch = Mathf.Asin(cam.forward.y) * Mathf.Rad2Deg - p0;
            ctx.Player.Look(new Vector2(0f, -1f));
            return new Vector2(yaw, pitch);
        }

        /// <summary>Turns the view toward <paramref name="at"/> by at most <paramref name="maxDeg"/> a frame. Returns the yaw error left.</summary>
        static float Steer(MarketingStates.Ctx ctx, Vector2 perPixel, Vector3 at, float maxDeg)
        {
            var cam = ctx.PlayerCam.transform;
            var dir = (at - cam.position).normalized;
            var fl = cam.forward; fl.y = 0f; var dl = dir; dl.y = 0f;
            float yawErr = Vector3.SignedAngle(fl, dl, Vector3.up);
            float pitchErr = Mathf.Asin(dir.y) * Mathf.Rad2Deg - Mathf.Asin(cam.forward.y) * Mathf.Rad2Deg;
            float dy = Mathf.Abs(perPixel.x) > 1e-5f ? Mathf.Clamp(yawErr * 0.35f, -maxDeg, maxDeg) / perPixel.x : 0f;
            float dp = Mathf.Abs(perPixel.y) > 1e-5f ? Mathf.Clamp(pitchErr * 0.35f, -maxDeg, maxDeg) / perPixel.y : 0f;
            ctx.Player.Look(new Vector2(dy, dp));
            return yawErr;
        }

        static IEnumerator Prepare(MarketingStates.Ctx ctx, EditionKind edition, bool buy)
        {
            Assert.IsFalse(Application.isBatchMode, "the IMGUI HUD needs a windowed editor: run without -batchmode");
            Application.runInBackground = true;
#if UNITY_EDITOR
            // The MCP bridge's client checks froze the PC on Play (memory, 2026-11-21); UNITY_MCP_DISABLE_BATCH only works in
            // batch, so stop it here. Stop() leaves its settings alone; the editor quits after the run.
            System.Type.GetType("Unity.AI.MCP.Editor.UnityMCPBridge, Unity.AI.MCP.Editor")?.GetMethod("Stop")?.Invoke(null, null);
#endif
            yield return MarketingStates.Load(edition, buy, ctx, buy ? 300 : 45, null, longNight: false);
            if (buy) MarketingStates.PlausibleWallet(ctx.Session, 186, 24, 31);
            var adapter = Object.FindFirstObjectByType<PlayerInputAdapter>();
            if (adapter != null) adapter.enabled = false; // the real mouse over the window must not steer
            SetGameView(W, H);
            for (int i = 0; i < 5; i++) yield return null;
            Debug.Log($"[MarketingHudCapture] screen {Screen.width}x{Screen.height}");
        }

        static IEnumerator AimAtFreeGrave(MarketingStates.Ctx ctx)
        {
            for (int i = 0; i < 90 && !Grave.All.Any(g => g != null && g.IsDiggable); i++) yield return null;
            var minions = Object.FindObjectsByType<Gameplay.Minions.MinionBrain>(FindObjectsSortMode.None);
            var grave = Grave.All.Where(g => g != null && g.IsDiggable)
                .Where(g => minions.All(m => Vector3.Distance(m.transform.position, g.transform.position) > 3f))
                .OrderBy(g => Vector3.Distance(g.transform.position, ctx.StairTop)).FirstOrDefault()
                ?? Grave.All.Where(g => g != null).OrderBy(g => Vector3.Distance(g.transform.position, ctx.StairTop)).First();
            var gp = grave.transform.position;
            yield return MarketingStillsCapture.AimAt(ctx, gp - ctx.Fwd * 1.7f, gp + Vector3.up * 0.1f);
        }

        static IEnumerator Fill(MarketingStates.Ctx ctx, CarryStack stack, int count)
        {
            foreach (var p in LootPickup.Loose.Where(l => l != null).OrderBy(l => Vector3.Distance(l.transform.position, ctx.Player.transform.position)).ToList())
            {
                if (stack.Count >= count) break;
                if (stack.CanFit(p)) stack.TryAdd(p);
                yield return null;
            }
        }

        /// <summary>Steps <paramref name="seconds"/> at 30 fps, calling <paramref name="perFrame"/> then grabbing the game view.</summary>
        static IEnumerator Capture(string id, float seconds, System.Action perFrame)
        {
            string dir = Raw(id);
            if (Directory.Exists(dir)) foreach (var f in Directory.GetFiles(dir, "f*.png")) File.Delete(f);
            Directory.CreateDirectory(dir);
            int n = Mathf.RoundToInt(seconds * Fps);
            // Sound cues for the trailer mix (Marketing/tools/sfx.py): "<frame> <event> <detail>" per game event.
            var events = new System.Text.StringBuilder();
            int cur = 0;
            var verbs = Object.FindFirstObjectByType<PlayerVerbs>();
            var stack = verbs != null ? verbs.GetComponent<CarryStack>() : null;
            int last = stack != null ? stack.Count : 0;
            System.Action<IWorkTarget, Vector3, WorkKind> onStrike = (t, p, k) => events.AppendLine($"{cur} strike {k}");
            System.Action<Grave> onOpen = g => events.AppendLine($"{cur} open {g.name}");
            System.Action<ResourceSet, int, CarryStack> onDeposit = (r, c, s) => events.AppendLine($"{cur} deposit {c}");
            System.Action onStack = () =>
            {
                int now = stack.Count;
                events.AppendLine($"{cur} {(now > last ? "pickup" : "drop")} {now}");
                last = now;
            };
            if (verbs != null) verbs.Struck += onStrike;
            Grave.Opened += onOpen;
            Portal.Deposited += onDeposit;
            if (stack != null) stack.Changed += onStack;
            try
            {
                for (int f = 0; f < n; f++)
                {
                    cur = f;
                    perFrame?.Invoke();
                    yield return new WaitForEndOfFrame();
                    var tex = ScreenCapture.CaptureScreenshotAsTexture();
                    File.WriteAllBytes(Path.Combine(dir, $"f{f:0000}.png"), tex.EncodeToPNG());
                    if (f == 0) Debug.Log($"[MarketingHudCapture] {id} grabs {tex.width}x{tex.height}");
                    Object.Destroy(tex);
                }
            }
            finally
            {
                if (verbs != null) verbs.Struck -= onStrike;
                Grave.Opened -= onOpen;
                Portal.Deposited -= onDeposit;
                if (stack != null) stack.Changed -= onStack;
                File.WriteAllText(Path.Combine(dir, "events.txt"), events.ToString());
            }
            Debug.Log($"[MarketingHudCapture] {id} {n} frames");
        }

        /// <summary>Sets the editor's game view to a fixed resolution (internal API, by reflection; logs and carries on if it moved).</summary>
        internal static void SetGameView(int w, int h)
        {
#if UNITY_EDITOR
            try
            {
                var asm = typeof(UnityEditor.Editor).Assembly;
                var sizesType = asm.GetType("UnityEditor.GameViewSizes");
                var single = typeof(UnityEditor.ScriptableSingleton<>).MakeGenericType(sizesType);
                var sizes = single.GetProperty("instance").GetValue(null);
                var groupType = sizesType.GetProperty("currentGroupType").GetValue(sizes);
                var group = sizesType.GetMethod("GetGroup").Invoke(sizes, new[] { groupType });
                var sizeType = asm.GetType("UnityEditor.GameViewSize");
                var kind = System.Enum.Parse(asm.GetType("UnityEditor.GameViewSizeType"), "FixedResolution");
                var size = System.Activator.CreateInstance(sizeType, kind, w, h, "Marketing 1080p");
                group.GetType().GetMethod("AddCustomSize").Invoke(group, new[] { size });
                int index = (int)group.GetType().GetMethod("GetTotalCount").Invoke(group, null) - 1;
                var viewType = asm.GetType("UnityEditor.GameView");
                var view = UnityEditor.EditorWindow.GetWindow(viewType);
                var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
                var prop = viewType.GetProperty("selectedSizeIndex", flags);
                if (prop != null) prop.SetValue(view, index);
                else viewType.GetMethod("SizeSelectionCallback", flags)?.Invoke(view, new object[] { index, null });
                view.Repaint();
            }
            catch (System.Exception e) { Debug.LogWarning("[MarketingHudCapture] could not set the game view size: " + e.Message); }
#endif
        }
    }
}
