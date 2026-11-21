using System.Collections;
using System.Collections.Generic;
using System.IO;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Minions;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Progression;
using GraveyardShift.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The overtime redesign in the real scene (owner, 2026-11-21): minions work MinionOvertime seconds past the timer,
    /// then finish any set-down and go off duty by the portal; the Night Watchman's Ledger keeps resting loose loot for
    /// the next night where it lay (moved off new graves); the top-centre prompt shows from the timer's end until clock-off.
    /// </summary>
    public class OvertimeSceneTests
    {
        [SetUp, TearDown]
        public void ForgetLoot()
        {
            var reset = typeof(LootPickup).GetMethod("ResetStatics", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Assert.IsNotNull(reset, "LootPickup.ResetStatics was renamed or removed");
            reset.Invoke(null, null);
        }

        static LootDef Bones()
        {
#if UNITY_EDITOR
            var def = UnityEditor.AssetDatabase.LoadAssetAtPath<LootDef>("Assets/_Game/Data/Loot/Loot_Bones.asset");
            Assert.IsNotNull(def);
            return def;
#else
            Assert.Ignore("needs the editor's AssetDatabase");
            return null;
#endif
        }

        static LootPickup Lie(Vector3 at)
        {
            var p = LootPickup.SpawnBuried(new LootItem(Bones()), at, Quaternion.identity);
            p.Unbury();
            return p;
        }

        static void SkipToOvertime(GameSession s)
        {
            s.Clock.Tick(s.Clock.Remaining + 0.01f);
            Assert.AreEqual(NightPhase.Overtime, s.Clock.Phase);
        }

        /// <summary>The player out of every zone, in the yard south of the portal.</summary>
        static FirstPersonMotor PlayerOnTheLawn()
        {
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var top = GameObject.Find("StairTop").transform.position;
            player.Teleport(top + new Vector3(4f, 0.1f, 4f), Quaternion.identity);
            return player;
        }

        /// <summary>
        /// A zombie carrying a stack when the grace ends still walks it in and sets it down (nothing stranded on its
        /// head), then goes off duty by the portal, logs it, and never picks anything up again.
        /// </summary>
        [UnityTest]
        public IEnumerator HaulerFinishesItsSetDown_ThenGoesOffDuty()
        {
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            s.Stats.AddModifier(new StatModifier(StatId.MinionHaulers, StatOp.Add, 1, s));
            s.Stats.AddModifier(new StatModifier(StatId.NightLength, StatOp.Add, 1000, s));
            var night = Object.FindFirstObjectByType<NightController>();
            night.BeginNight();
            yield return night.UntilNightReady(); // nightfall is spread over frames (Task 4)
            PlayerOnTheLawn();
            yield return null;
            var brains = Object.FindObjectsByType<MinionBrain>(FindObjectsSortMode.None);
            Assert.AreEqual(1, brains.Length);
            var zombie = brains[0];
            var head = zombie.GetComponent<CarryStack>();
            var offDuty = new List<MinionBrain>();
            void Logged(MinionBrain b) => offDuty.Add(b);
            MinionBrain.WentOffDuty += Logged;
            try
            {
                // Three bones 10 m south of the portal: a full load for a 3-slot zombie.
                var field = Portal.Active.BaseCentre + new Vector3(0f, 0f, -10f);
                for (int i = 0; i < 3; i++) Lie(field + new Vector3(i * 0.6f - 0.6f, 0f, 0f));
                float t = 0f;
                while (head.Count < 3 && t < 40f) { t += Time.deltaTime; yield return null; }
                Assert.AreEqual(3, head.Count, $"the zombie loaded up (after {t:0.0} s)");

                // The timer ends and the grace (cut to 0 s here) ends with it, while the stack is on the zombie's head.
                s.Stats.AddModifier(new StatModifier(StatId.MinionOvertime, StatOp.Add, -s.Stats.Get(StatId.MinionOvertime), s));
                SkipToOvertime(s);
                yield return null;
                Assert.IsTrue(zombie.ClockedOut, "the grace is over");
                Assert.AreEqual(3, head.Count, "still carrying: it walks the stack in");
                int deposited = 0;
                void Paid(Core.Economy.ResourceSet _, int n, CarryStack who) { if (who == head) deposited += n; }
                Portal.Deposited += Paid;
                t = 0f;
                while (head.Count > 0 && t < 40f) { t += Time.deltaTime; yield return null; }
                Assert.AreEqual(0, head.Count, $"the stack was set down (after {t:0.0} s)");
                t = 0f;
                while (deposited < 3 && t < 10f) { t += Time.deltaTime; yield return null; }
                Portal.Deposited -= Paid;
                Assert.AreEqual(3, deposited, "on the portal's base, and paid");
                Assert.IsTrue(zombie.IsOffDuty, "then off duty");
                CollectionAssert.AreEqual(new[] { zombie }, offDuty, "logged once");

                // Off duty: it walks back toward the portal and stands; loot right beside it stays where it is.
                var near = Lie(zombie.transform.position + zombie.transform.forward * 0.5f);
                for (t = 0f; t < 4f; t += Time.deltaTime) yield return null;
                Assert.AreEqual(0, head.Count, "off duty: picks nothing up");
                Assert.IsTrue(near.IsCollectable, "the loot by its feet still lies there");
                Assert.IsFalse(zombie.IsWorking);
                var d = zombie.transform.position - Portal.Active.transform.position;
                d.y = 0f;
                Assert.Less(d.magnitude, 8f, "it stands by the portal");
            }
            finally { MinionBrain.WentOffDuty -= Logged; }
        }

        /// <summary>
        /// Overtime work stops when the grace ends: a logger chopping a yard tree keeps at it through the grace, then
        /// stops at once and lets the tree go (no claim left on it).
        /// </summary>
        [UnityTest]
        public IEnumerator LoggerWorksThroughTheGrace_ThenStopsCleanly()
        {
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            s.Stats.AddModifier(new StatModifier(StatId.MinionLoggers, StatOp.Add, 1, s));
            s.Stats.AddModifier(new StatModifier(StatId.NightLength, StatOp.Add, 1000, s));
            // A 2 s grace, so the test is quick; Overtime Pay only adds to the same stat.
            s.Stats.AddModifier(new StatModifier(StatId.MinionOvertime, StatOp.Add, 2f - s.Stats.Get(StatId.MinionOvertime), s));
            var nightfall = Object.FindFirstObjectByType<NightController>();
            nightfall.BeginNight();
            yield return nightfall.UntilNightReady(); // nightfall is spread over frames (Task 4)
            PlayerOnTheLawn();
            yield return null;
            var logger = Object.FindFirstObjectByType<MinionBrain>();
            Assert.IsNotNull(logger);
            float t = 0f;
            while (!logger.IsWorking && t < 60f) { t += Time.deltaTime; yield return null; }
            Assert.IsTrue(logger.IsWorking, $"the logger found a yard tree (after {t:0.0} s)");
            var tree = logger.WorkTarget as Breakable;
            Assert.IsNotNull(tree);

            SkipToOvertime(s);
            for (t = 0f; t < 1f; t += Time.deltaTime) yield return null;
            Assert.IsFalse(logger.ClockedOut, "1 s into a 2 s grace: still on duty");
            Assert.IsTrue(logger.IsWorking || tree == null || !tree.IsWorkable, "still chopping in the grace");
            while (s.Clock.OvertimeElapsed < 2.05f) yield return null;
            yield return null;
            Assert.IsTrue(logger.ClockedOut);
            Assert.IsFalse(logger.IsWorking, "work stops when the grace ends");
            Assert.IsNull(logger.WorkTarget);
            if (tree != null) Assert.IsNull(tree.ClaimedBy, "the tree is let go");
            float progress = tree != null ? tree.Progress : 0f;
            for (t = 0f; t < 2f; t += Time.deltaTime) yield return null;
            if (tree != null) Assert.AreEqual(progress, tree.Progress, 1e-5f, "nobody chops it after the grace");
            Assert.IsTrue(logger.IsOffDuty);
        }

        /// <summary>
        /// Without the Ledger, loose loot is cleared at clock-off as before; with it, resting loot stays where it lay
        /// for the next night (and is counted as kept, not left), while loot in the air or carried is still lost. Next
        /// night it is loose again, not buried, and a piece a new grave's footprint now covers is moved off it.
        /// </summary>
        [UnityTest]
        public IEnumerator Ledger_KeepsRestingLootForTheNextNight([Values(false, true)] bool ledger)
        {
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            if (ledger) s.Stats.AddModifier(new StatModifier(StatId.LootPersists, StatOp.Add, 1, s));
            var night = Object.FindFirstObjectByType<NightController>();
            var generator = Object.FindFirstObjectByType<GraveyardGenerator>();
            night.BeginNight();
            yield return night.UntilNightReady(); // nightfall is spread over frames (Task 4)
            PlayerOnTheLawn();
            yield return null;
            Assert.Greater(generator.Spawned.Count, 0);
            var graveAt = generator.Spawned[0].transform.position;
            SkipToOvertime(s);
            for (float t = 0f; t < 3f; t += Time.deltaTime) yield return null; // the graves sink away
            Assert.AreEqual(0, Grave.All.Count, "the graves are gone in overtime");

            var top = GameObject.Find("StairTop").transform.position;
            var lawn = top + new Vector3(-5f, 0f, 3f);
            var open = Lie(lawn);                    // open lawn: stays exactly where it is
            var onPlot = Lie(graveAt + new Vector3(0.1f, 0f, 0.2f)); // where a grave will rise tomorrow
            var flying = LootPickup.Spawn(new LootItem(Bones()), lawn + new Vector3(2f, 2f, 0f), lawn + new Vector3(2f, 0f, 0f));
            Assert.IsFalse(flying.IsCollectable, "in the air");
            var openAt = open.transform.position;
            night.EndNight();
            var report = night.LastReport;
            if (ledger)
            {
                Assert.AreEqual(2, report.ItemsKept, "the two resting pieces are kept");
                Assert.AreEqual(1, report.ItemsLeft, "the one in the air is still lost");
                CollectionAssert.AreEquivalent(new[] { open, onPlot }, LootPickup.Kept);
                Assert.IsFalse(open.gameObject.activeSelf, "hidden through the Day");
                StringAssert.Contains("Kept by the Ledger: 2", night.LastIssue.Sections[0].Body);
            }
            else
            {
                Assert.AreEqual(0, report.ItemsKept);
                Assert.AreEqual(3, report.ItemsLeft);
                Assert.AreEqual(0, LootPickup.Kept.Count);
            }
            Assert.AreEqual(0, LootPickup.Loose.Count, "nothing loose in the yard by day");

            night.ContinueToDay();
            Assert.AreEqual(NightPhase.Day, s.Clock.Phase);
            yield return null;
            night.BeginNight();
            yield return night.UntilNightReady(); // nightfall is spread over frames (Task 4)
            if (!ledger)
            {
                Assert.AreEqual(0, LootPickup.Loose.Count, "cleared as before: nothing comes back");
                yield break;
            }
            Assert.AreEqual(0, LootPickup.Kept.Count, "all of it is back");
            CollectionAssert.IsSubsetOf(new[] { open, onPlot }, (System.Collections.ICollection)new List<LootPickup>(LootPickup.Loose));
            Assert.IsTrue(open.IsCollectable && onPlot.IsCollectable, "loose loot again, not buried");
            Assert.IsTrue(open.gameObject.activeSelf);
            Assert.AreEqual(0f, Vector3.Distance(openAt, open.transform.position), 1e-4f, "where it lay");
            foreach (var g in generator.Spawned)
            {
                Assert.IsFalse(g.FootprintContains(open.transform.position), $"{g.name} covers the open-lawn piece");
                Assert.IsFalse(g.FootprintContains(onPlot.transform.position), $"the piece on tomorrow's plot was moved off {g.name}");
            }
            Assert.Less(Vector3.Distance(graveAt, onPlot.transform.position), 4f, "moved just off the grave, not across the yard");
            yield return null;
            Assert.IsTrue(open.IsCollectable && onPlot.IsCollectable, "still loose after the summons start");
        }

        /// <summary>
        /// "Return to the crypt to end your shift" shows from the timer's end until the player clocks off, with the haul
        /// line under it, and its per-frame animation allocates nothing.
        /// </summary>
        [UnityTest]
        public IEnumerator Prompt_ShowsFromTheTimersEndUntilClockOff()
        {
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            var night = Object.FindFirstObjectByType<NightController>();
            var prompt = Object.FindFirstObjectByType<OvertimePrompt>();
            var hud = Object.FindFirstObjectByType<GreyboxHud>();
            Assert.IsNotNull(prompt, "the scene has the overtime prompt");
            yield return null;
            Assert.IsFalse(prompt.IsShown, "not in the day");
            night.BeginNight();
            yield return night.UntilNightReady(); // nightfall is spread over frames (Task 4)
            PlayerOnTheLawn();
            yield return null;
            yield return null;
            Assert.IsFalse(prompt.IsShown, "not while the timer runs");
            SkipToOvertime(s);
            yield return null;
            Assert.IsTrue(prompt.IsShown, "from the timer's end");
            Assert.AreEqual("Return to the crypt to end your shift", prompt.Label.text);
            Assert.AreEqual(hud.OvertimeLine(), prompt.HaulLabel.text, "the haul line under it");
            var root = prompt.Root;
            Assert.AreEqual(DisplayStyle.Flex, root.resolvedStyle.display);
            for (int i = 0; i < 5; i++) yield return null;
            Assert.IsTrue(prompt.IsShown, "it stays");

            // No allocation per frame: the animation and the haul line (cached while nothing changes).
            for (int i = 0; i < 30; i++) { prompt.Tick(1f / 60f); prompt.Show(true, hud.OvertimeLine()); }
            long before = System.GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 300; i++) { prompt.Tick(1f / 60f); prompt.Show(true, hud.OvertimeLine()); }
            long allocated = System.GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.AreEqual(0, allocated, "the prompt allocates nothing per frame");

            night.EndNight();
            yield return null;
            Assert.IsFalse(prompt.IsShown, "gone once the player has clocked off");
        }
    }

    /// <summary>
    /// The overtime prompt's review shot (Explicit; writes Review/overtime/): the prompt's panel drawn into a
    /// RenderTexture over a render of the player camera at the stair top (batch mode draws no IMGUI or game view).
    /// Run with -testFilter OvertimePromptShotTests.
    /// </summary>
    [Explicit]
    public class OvertimePromptShotTests
    {
        [UnityTest]
        public IEnumerator CaptureOvertimePrompt()
        {
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            string dir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Review", "overtime");
            Directory.CreateDirectory(dir);
            var night = Object.FindFirstObjectByType<NightController>();
            var prompt = Object.FindFirstObjectByType<OvertimePrompt>();
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var cam = player.GetComponentInChildren<Camera>();
            night.BeginNight();
            yield return night.UntilNightReady(); // nightfall is spread over frames (Task 4)
            var top = GameObject.Find("StairTop").transform.position;
            var look = Portal.Active.transform.position - top; look.y = 0f;
            player.Teleport(top + Vector3.up * 0.1f + look.normalized * 2f, Quaternion.LookRotation(look));
            yield return null;
            s.Clock.Tick(s.Clock.Remaining + 0.01f);
            for (float t = 0f; t < 3f; t += Time.deltaTime) yield return null;

            var doc = prompt.GetComponent<UIDocument>();
            var original = doc.panelSettings;
            foreach (var size in new[] { new Vector2Int(1280, 720), new Vector2Int(1920, 1080) })
            {
                var rt = new RenderTexture(size.x, size.y, 24, RenderTextureFormat.ARGB32);
                var settings = Object.Instantiate(original);
                settings.targetTexture = rt;
                settings.clearColor = true;
                settings.colorClearValue = Color.clear;
                doc.panelSettings = settings;
                for (int i = 0; i < 4; i++) yield return null; // rebuilt on the new panel
                prompt.Tick(0.45f); // near the top of a breath
                for (int i = 0; i < 2; i++) yield return null;
                Assert.IsTrue(prompt.IsShown);
                var back = ClockOffTests.RenderCamera(cam, size.x, size.y);
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                var ui = new Texture2D(size.x, size.y, TextureFormat.RGBA32, false);
                ui.ReadPixels(new Rect(0, 0, size.x, size.y), 0, 0);
                ui.Apply();
                RenderTexture.active = prev;
                var b = back.GetPixels32();
                var u = ui.GetPixels32();
                for (int i = 0; i < b.Length; i++)
                {
                    float a = u[i].a / 255f;
                    b[i] = new Color32((byte)Mathf.Clamp(u[i].r * a + b[i].r * (1f - a), 0, 255),
                        (byte)Mathf.Clamp(u[i].g * a + b[i].g * (1f - a), 0, 255),
                        (byte)Mathf.Clamp(u[i].b * a + b[i].b * (1f - a), 0, 255), 255);
                }
                back.SetPixels32(b);
                back.Apply();
                File.WriteAllBytes(Path.Combine(dir, $"overtime_prompt_{size.x}x{size.y}.png"), back.EncodeToPNG());
                doc.panelSettings = original;
                Object.Destroy(settings);
                Object.Destroy(ui);
                Object.Destroy(back);
                rt.Release();
                Object.Destroy(rt);
            }
            Debug.Log($"[OvertimePromptShotTests] prompt shots in {dir}");
        }
    }
}
