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
        /// Owner's playtest (2026-11-26): zombie haulers are the cleanup crew and haul through all of overtime. A zombie
        /// carrying a stack when the grace ends walks it in and sets it down, and then keeps fetching: loot dropped after
        /// the grace is still hauled. It never goes off duty (it was: off duty at the grace, like every minion).
        /// </summary>
        [UnityTest]
        public IEnumerator HaulerKeepsHaulingThroughOvertime()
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
                Assert.IsFalse(zombie.ClockedOut, "the grace is over, but a hauler stays on duty");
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
                Assert.IsFalse(zombie.IsOffDuty, "still on duty");

                // Loot dropped in overtime, after the grace: the zombie still fetches it and brings it in.
                deposited = 0;
                Portal.Deposited += Paid;
                Lie(field);
                t = 0f;
                while (deposited < 1 && t < 40f) { t += Time.deltaTime; yield return null; }
                Portal.Deposited -= Paid;
                Assert.AreEqual(1, deposited, $"the late bone was hauled in (after {t:0.0} s)");
                CollectionAssert.IsEmpty(offDuty, "a hauler never goes off duty");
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
            Assert.IsFalse(logger.gameObject.activeSelf, "off duty, it sank away (hidden until clock-off)");
        }

        /// <summary>
        /// Owner's playtest (2026-11-27): "when a minion is done working it should collapse to the ground or teleport out".
        /// Off duty, a minion no longer walks to a spot by the portal and stands there: it stops where it is and sinks into
        /// the ground with the graves' green banish (<see cref="GraveSummon"/>), then is hidden (inactive) with its brain
        /// kept: IsOffDuty stays true, WentOffDuty fired once, no claims. Clock-off despawns it as before.
        /// </summary>
        [UnityTest]
        public IEnumerator OffDutyMinion_SinksIntoTheGround_ThenIsHiddenUntilClockOff()
        {
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            s.Stats.AddModifier(new StatModifier(StatId.MinionLoggers, StatOp.Add, 1, s));
            s.Stats.AddModifier(new StatModifier(StatId.NightLength, StatOp.Add, 1000, s));
            s.Stats.AddModifier(new StatModifier(StatId.MinionOvertime, StatOp.Add, 0.5f - s.Stats.Get(StatId.MinionOvertime), s));
            var night = Object.FindFirstObjectByType<NightController>();
            night.BeginNight();
            yield return night.UntilNightReady();
            PlayerOnTheLawn();
            yield return null;
            var logger = Object.FindFirstObjectByType<MinionBrain>();
            Assert.IsNotNull(logger);
            var go = logger.gameObject;
            var fullScale = logger.transform.localScale;
            int fired = 0;
            void Logged(MinionBrain b) { if (b == logger) fired++; }
            MinionBrain.WentOffDuty += Logged;
            try
            {
                for (float w = 0f; w < 2f; w += Time.deltaTime) yield return null; // it sets off for a tree
                int sinks = Gameplay.Audio.GameAudio.Requests(Core.Audio.SoundId.MinionSinks);
                SkipToOvertime(s);
                float t = 0f;
                while (!logger.IsOffDuty && t < 5f) { t += Time.deltaTime; yield return null; }
                Assert.IsTrue(logger.IsOffDuty, $"off duty after the 0.5 s grace (after {t:0.0} s)");
                Assert.AreEqual(1, fired, "WentOffDuty fired");
                yield return null;
                Assert.AreEqual(sinks + 1, Gameplay.Audio.GameAudio.Requests(Core.Audio.SoundId.MinionSinks), "the minion's own sink sound");
                Assert.IsTrue(go.activeSelf, "it sinks away first, in view");
                Assert.IsNotNull(go.GetComponent<GraveSummon>(), "with the graves' green banish");
                var at = logger.transform.position;

                bool shrank = false;
                t = 0f;
                while (go.activeSelf && t < 3f)
                {
                    if (logger.transform.localScale.y < fullScale.y * 0.9f) shrank = true;
                    t += Time.deltaTime;
                    yield return null;
                }
                Assert.IsTrue(shrank, "it shrank down into the ground");
                Assert.IsFalse(go.activeSelf, $"then it is hidden (after {t:0.0} s)");
                yield return null;
                Assert.IsTrue(logger != null, "kept, not destroyed, until clock-off");
                Assert.IsTrue(logger.IsOffDuty, "still off duty while hidden");
                Assert.AreEqual(1, fired, "WentOffDuty fired once");
                Assert.AreEqual(fullScale, logger.transform.localScale, "hidden at full size");
                Assert.IsNull(go.GetComponent<GraveSummon>(), "the effect cleaned itself up");
                var flat = logger.transform.position - at;
                flat.y = 0f;
                Assert.Less(flat.magnitude, 0.3f, "it sank where it stood (no walk to the portal)");
                Assert.AreEqual(0, go.GetComponentsInChildren<Light>(true).Length, "no lights");
                foreach (var b in WorkRegistry.Breakables) Assert.AreNotSame(logger, b.ClaimedBy, "it holds no claims");

                // Clock-off despawns it as before.
                night.EndNight();
                yield return null;
                Assert.IsTrue(logger == null, "clock-off despawned the hidden minion");
            }
            finally { MinionBrain.WentOffDuty -= Logged; }
        }

        /// <summary>A dismissed minion asks for its own sink sound, not the graves' banish; the default stays GraveBanished.</summary>
        [UnityTest]
        public IEnumerator Dismiss_PlaysTheSoundItIsGiven_GravesKeepTheBanish()
        {
            yield return ClockOffTests.LoadScene();
            var own = new GameObject("DismissOwn");
            var def = new GameObject("DismissDefault");
            try
            {
                int sinks = Gameplay.Audio.GameAudio.Requests(Core.Audio.SoundId.MinionSinks);
                int banished = Gameplay.Audio.GameAudio.Requests(Core.Audio.SoundId.GraveBanished);
                GraveSummon.Dismiss(own, null, 0f, Core.Audio.SoundId.MinionSinks);
                yield return null;
                yield return null;
                Assert.AreEqual(sinks + 1, Gameplay.Audio.GameAudio.Requests(Core.Audio.SoundId.MinionSinks), "the override is requested");
                Assert.AreEqual(banished, Gameplay.Audio.GameAudio.Requests(Core.Audio.SoundId.GraveBanished), "and not GraveBanished");
                GraveSummon.Dismiss(def, null, 0f);
                yield return null;
                yield return null;
                Assert.AreEqual(sinks + 1, Gameplay.Audio.GameAudio.Requests(Core.Audio.SoundId.MinionSinks), "the default adds no minion sound");
                Assert.AreEqual(banished + 1, Gameplay.Audio.GameAudio.Requests(Core.Audio.SoundId.GraveBanished), "graves keep GraveBanished");
            }
            finally { Object.Destroy(own); Object.Destroy(def); }
        }

        /// <summary>
        /// Fix wave (2026-11-27): the clock-off sting plays once a night, for the first minion off duty, not once per
        /// minion; each minion still sinks with the graves' banish.
        /// </summary>
        [UnityTest]
        public IEnumerator ClockOffSting_PlaysOncePerNight_NotPerMinion()
        {
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            s.Stats.AddModifier(new StatModifier(StatId.MinionLoggers, StatOp.Add, 3, s));
            s.Stats.AddModifier(new StatModifier(StatId.NightLength, StatOp.Add, 1000, s));
            s.Stats.AddModifier(new StatModifier(StatId.MinionOvertime, StatOp.Add, 0.5f - s.Stats.Get(StatId.MinionOvertime), s));
            var night = Object.FindFirstObjectByType<NightController>();
            night.BeginNight();
            yield return night.UntilNightReady();
            PlayerOnTheLawn();
            yield return null;
            var brains = Object.FindObjectsByType<MinionBrain>(FindObjectsSortMode.None);
            Assert.AreEqual(3, brains.Length, "three loggers");
            int fired = 0;
            void Logged(MinionBrain b) => fired++;
            MinionBrain.WentOffDuty += Logged;
            try
            {
                int stings = Gameplay.Audio.GameAudio.Requests(Core.Audio.SoundId.MinionsClockOff);
                SkipToOvertime(s);
                for (float t = 0f; t < 5f && fired < 3; t += Time.deltaTime) yield return null;
                Assert.AreEqual(3, fired, "all three went off duty");
                Assert.AreEqual(stings + 1, Gameplay.Audio.GameAudio.Requests(Core.Audio.SoundId.MinionsClockOff), "one clock-off sting for the night");
            }
            finally { MinionBrain.WentOffDuty -= Logged; }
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
                StringAssert.Contains("Kept by the Ledger: 2", night.LastIssue.Sections.Find(x => x.Heading == "Shift Summary").Body);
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
            Assert.AreNotEqual(OvertimePrompt.Text, prompt.IsShown ? prompt.Label.text : null, "not the overtime line in the day");
            night.BeginNight();
            yield return night.UntilNightReady(); // nightfall is spread over frames (Task 4)
            PlayerOnTheLawn();
            yield return null;
            yield return null;
            Assert.IsFalse(prompt.IsShown, "not while the timer runs");
            SkipToOvertime(s);
            yield return null;
            Assert.IsTrue(prompt.IsShown, "from the timer's end");
            Assert.AreEqual(GraveyardShift.Core.Localization.Loc.Get("hud.prompt.overtime"), prompt.Label.text);
            Assert.AreEqual("Return to the crypt to end your shift", prompt.Label.text, "the English wording");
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

            // No green glow any more (playtest 4): a near-neutral, barely-there haze and small motes.
            var haze = prompt.Haze;
            Color.RGBToHSV(haze.style.unityBackgroundImageTintColor.value, out _, out float hazeSat, out float hazeVal);
            Assert.Less(hazeSat, 0.3f, "the haze is near-neutral, not green");
            Assert.LessOrEqual(haze.style.opacity.value, OvertimePrompt.MaxHazeOpacity + 1e-4f, "and very light");
            Assert.IsNull(prompt.Box.Q("MistA"), "the green mist is gone");
            Assert.IsNull(prompt.Box.Q("MistB"));
            // Playtest 2026-11-22: a soft green drop shadow under the text (not the old glow round it), breathing.
            var shadow = prompt.Label.style.textShadow.value;
            Color.RGBToHSV(shadow.color, out float shadowHue, out float shadowSat, out _);
            Assert.Greater(shadowSat, 0.3f, "the drop shadow is green");
            Assert.That(shadowHue, Is.InRange(0.25f, 0.45f), "green, not yellow or teal");
            Assert.LessOrEqual(shadow.color.a, OvertimePrompt.MaxShadowAlpha + 1e-4f, "and soft");
            Assert.Greater(shadow.offset.y, 0f, "below the glyphs: a drop shadow, not a halo");
            Assert.AreEqual(OvertimePrompt.MoteCount, prompt.Motes.Length);
            foreach (var m in prompt.Motes)
                Assert.LessOrEqual(m.style.width.value.value, OvertimePrompt.MaxMoteSize, "small motes");

            night.EndNight();
            yield return null;
            Assert.IsFalse(prompt.IsShown, "gone once the player has clocked off (the mailman waits: no prompt)");
        }

        /// <summary>
        /// Playtest 4 (owner, 2026-11-21: "Climb stairs to start night message should be same as the message to go down
        /// the stairs, top middle pulsing w/ effects"): in the Day, away from the counter, the same top-centre prompt says
        /// "Climb the stairs to start your next Shift" (playtest 2026-11-22; no haul line), at the counter too (the
        /// "talk to Gary" prompt no longer hides it); with the shop open or paused it is hidden; and showing it
        /// allocates nothing per frame.
        /// </summary>
        [UnityTest]
        public IEnumerator Prompt_ShowsTheStairsLineInTheDay_AtTheCounterToo_HiddenInTheShop()
        {
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            Assert.AreEqual(NightPhase.Day, s.Clock.Phase);
            var night = Object.FindFirstObjectByType<NightController>();
            var prompt = Object.FindFirstObjectByType<OvertimePrompt>();
            var hud = Object.FindFirstObjectByType<GreyboxHud>();
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var middle = GameObject.Find("MailmanSpot").transform.position + Vector3.up * 0.05f;
            player.Teleport(middle, Quaternion.identity);
            for (int i = 0; i < 4; i++) yield return null;
            Assert.IsFalse(night.CanShop, "the middle of the workshop is not the counter");
            Assert.IsTrue(prompt.IsShown, "the Day shows the prompt");
            string expected = GreyboxHud.DayPromptText;
            Assert.AreEqual(expected, prompt.Label.text);
            Assert.AreEqual("", prompt.HaulLabel.text, "no haul line in the Day");
            var screen = prompt.Box.panel.visualTree.worldBound;
            Assert.Greater(prompt.Box.worldBound.center.x - screen.xMin, screen.width * 0.4f, "top centre, where the overtime line is");
            Assert.Less(prompt.Box.worldBound.center.x - screen.xMin, screen.width * 0.6f);
            Assert.Less(prompt.Box.worldBound.yMin - screen.yMin, screen.height * 0.15f);

            for (int i = 0; i < 30; i++) { prompt.Tick(1f / 60f); prompt.Show(true, hud.PromptLine(s, NightPhase.Day), null); }
            long before = System.GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 300; i++) { prompt.Tick(1f / 60f); prompt.Show(true, hud.PromptLine(s, NightPhase.Day), null); }
            Assert.AreEqual(0, System.GC.GetAllocatedBytesForCurrentThread() - before, "the Day prompt allocates nothing per frame");

            // At the counter: still shown (playtest 2026-11-22: "E- talk to gary removes the Climb the stairs message").
            var counter = GameObject.Find("ShopZone").transform.position;
            player.Teleport(new Vector3(counter.x, middle.y, counter.z), Quaternion.identity);
            for (int i = 0; i < 3; i++) yield return null;
            Assert.IsTrue(night.CanShop, "at the counter");
            Assert.IsTrue(prompt.IsShown, "still shown at the counter");

            // The shop open (as the E key does): hidden, even away from the counter.
            var shopOpen = typeof(GreyboxHud).GetField("_shopOpen", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            Assert.IsNotNull(shopOpen, "GreyboxHud._shopOpen was renamed");
            shopOpen.SetValue(hud, true);
            player.Teleport(middle, Quaternion.identity);
            for (int i = 0; i < 3; i++) yield return null;
            Assert.IsFalse(prompt.IsShown, "hidden while the shop is open");
            shopOpen.SetValue(hud, false);
            for (int i = 0; i < 3; i++) yield return null;
            Assert.IsTrue(prompt.IsShown, "back once the shop closes");

            // Paused (Esc settings): hidden.
            var menu = GraveyardShift.UI.PauseMenu.Active;
            Assert.IsNotNull(menu, "the scene has the Esc menu");
            menu.Open();
            yield return null;
            Assert.IsFalse(prompt.IsShown, "hidden while paused");
            menu.Close();
            yield return null;
            Assert.IsTrue(prompt.IsShown);
        }

        /// <summary>
        /// Night-6 playtest (owner, 2026-11-21: "Slightly smaller ... The loot remaining info to the top right and
        /// smaller"): the prompt's box is at most 70% of its old width (620 px of panel space), its text smaller, and
        /// the haul line sits in the top right corner (right edge within 24 px of the panel's right) at 14 px or less.
        /// </summary>
        [UnityTest]
        public IEnumerator Prompt_IsSmallerAndHaulLineIsTopRight()
        {
            const float TodaysWidth = 620f, TodaysFont = 26f; // before the night-6 playtest
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            var night = Object.FindFirstObjectByType<NightController>();
            var prompt = Object.FindFirstObjectByType<OvertimePrompt>();
            night.BeginNight();
            yield return night.UntilNightReady();
            PlayerOnTheLawn();
            yield return null;
            SkipToOvertime(s);
            for (int i = 0; i < 4; i++) yield return null; // laid out
            Assert.IsTrue(prompt.IsShown);

            var box = prompt.Box;
            Assert.Greater(box.resolvedStyle.width, 0f, "laid out");
            Assert.LessOrEqual(box.resolvedStyle.width, TodaysWidth * 0.7f, "the prompt is smaller");
            Assert.LessOrEqual(prompt.Label.resolvedStyle.fontSize, TodaysFont * 0.75f, "its text is smaller");

            var haul = prompt.HaulLabel;
            var screen = haul.panel.visualTree.worldBound;
            Assert.Greater(haul.worldBound.width, 0f, "the haul line is laid out");
            Assert.LessOrEqual(screen.xMax - haul.worldBound.xMax, 24f, "the haul line hugs the right edge");
            Assert.GreaterOrEqual(screen.xMax - haul.worldBound.xMax, 0f, "inside the screen");
            Assert.Less(haul.worldBound.yMin - screen.yMin, screen.height * 0.12f, "at the top");
            Assert.LessOrEqual(haul.resolvedStyle.fontSize, 14f, "and smaller");
            Assert.Greater(box.worldBound.center.x - screen.xMin, screen.width * 0.4f, "the prompt itself stays top centre");
            Assert.Less(box.worldBound.center.x - screen.xMin, screen.width * 0.6f);
        }

        /// <summary>
        /// Night-6 playtest (owner: "Lantern glow, yellow looks weird get it shifted a bit more too green and have the
        /// lantern move slightly to the left"): the realtime lantern light is a warm green (hue 70-90 deg, not the
        /// portal's ~135 deg), and the floating lantern sits further left than its old -0.74.
        /// </summary>
        [UnityTest]
        public IEnumerator HandLantern_IsWarmGreen_AndFurtherLeft()
        {
            yield return ClockOffTests.LoadScene();
            var cam = Object.FindFirstObjectByType<FirstPersonMotor>().GetComponentInChildren<Camera>();
            Light lantern = null;
            foreach (var l in cam.GetComponentsInChildren<Light>(true)) if (l.name == "Lantern") lantern = l;
            Assert.IsNotNull(lantern, "the player's lantern light");
            Color.RGBToHSV(lantern.color, out float hue, out float sat, out _);
            Assert.That(hue * 360f, Is.InRange(70f, 90f), "a warm green light");
            Assert.Greater(sat, 0.3f, "visibly tinted");
            var float_ = cam.transform.Find("ViewModel/LanternFloat");
            Assert.IsNotNull(float_);
            Assert.That(float_.localPosition.x, Is.InRange(-0.86f, -0.79f), "0.06-0.1 further left than -0.74 (give or take its sway)");
            Assert.Less(lantern.transform.localPosition.x, -0.74f, "the light follows it");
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

        /// <summary>
        /// Playtest 4 (Review/playtest4/prompt_*.png): the Day's stairs line in the workshop facing the stairs, then the
        /// overtime line at the stair top and out in the yard facing the crypt door; the haze and motes, no green glow.
        /// </summary>
        [UnityTest]
        public IEnumerator CapturePlaytest4Prompts()
        {
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            s.Stats.AddModifier(new StatModifier(StatId.NightLength, StatOp.Add, 1000, s));
            string dir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Review", "playtest4");
            Directory.CreateDirectory(dir);
            var night = Object.FindFirstObjectByType<NightController>();
            var prompt = Object.FindFirstObjectByType<OvertimePrompt>();
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var cam = player.GetComponentInChildren<Camera>();
            var top = GameObject.Find("StairTop").transform.position;
            var foot = GameObject.Find("StairFootZone").transform.position;

            // The Day: the middle of the workshop, facing the doorway and the stairs up.
            var mid = GameObject.Find("MailmanSpot").transform.position + Vector3.up * 0.05f;
            yield return OvertimeLookShotTests.View(player, cam, mid, foot + Vector3.up * 1.4f, 1.5f);
            Assert.IsTrue(prompt.IsShown, "the Day prompt is up");
            yield return OvertimeLookShotTests.Shot(prompt, cam, Path.Combine(dir, "prompt_day_workshop.png"));

            night.BeginNight();
            yield return night.UntilNightReady();
            s.Clock.Tick(s.Clock.Remaining + 0.01f);
            Assert.AreEqual(NightPhase.Overtime, s.Clock.Phase);
            var look = Portal.Active.transform.position - top; look.y = 0f;
            var stairTopEye = top + Vector3.up * 0.1f + look.normalized * 2f;
            yield return OvertimeLookShotTests.View(player, cam, stairTopEye, stairTopEye + look.normalized * 10f + Vector3.up * 1.2f, 1.5f);
            Assert.IsTrue(prompt.IsShown, "the overtime prompt is up");
            yield return OvertimeLookShotTests.Shot(prompt, cam, Path.Combine(dir, "prompt_overtime_stairtop.png"));
            var cryptEye = top + Vector3.up * 0.1f + look.normalized * 6f;
            yield return OvertimeLookShotTests.View(player, cam, cryptEye, top + Vector3.up * 0.6f, 1.5f);
            yield return OvertimeLookShotTests.Shot(prompt, cam, Path.Combine(dir, "prompt_overtime_cryptdoor.png"));
            Debug.Log($"[OvertimePromptShotTests] playtest-4 prompt shots in {dir}");
        }
    }

    /// <summary>
    /// The night-6 playtest look (Task 9, Explicit; writes Review/playtest3/): the overtime prompt at the stair top and
    /// facing the crypt door, the hand lantern and its light down the stairwell, and the loot field while the timer
    /// runs and in overtime. Player camera with its props, the prompt's panel composited over it. <see cref="Label"/>
    /// tags the files (before/after). Run with -testFilter OvertimeLookShotTests.
    /// </summary>
    [Explicit]
    public class OvertimeLookShotTests
    {
        public static string Label = "after";
        const int W = 1920, H = 1080;

        [SetUp, TearDown]
        public void ForgetLoot()
        {
            var reset = typeof(LootPickup).GetMethod("ResetStatics", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            reset.Invoke(null, null);
        }

        [UnityTest]
        public IEnumerator CaptureOvertimeLook()
        {
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            s.Stats.AddModifier(new StatModifier(StatId.NightLength, StatOp.Add, 1000, s));
            string dir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Review", "playtest3");
            Directory.CreateDirectory(dir);
            var night = Object.FindFirstObjectByType<NightController>();
            var prompt = Object.FindFirstObjectByType<OvertimePrompt>();
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var cam = player.GetComponentInChildren<Camera>();
            night.BeginNight();
            yield return night.UntilNightReady();
            var top = GameObject.Find("StairTop").transform.position;
            var foot = GameObject.Find("StairFootZone").transform.position;

            // The loot field (as PlaytestShots): a bone and a coin side by side at 3, 8 and 14 m on open lawn.
            var bones = Load("Loot_Bones");
            var coin = Load("Loot_Coin");
            var origin = top + new Vector3(-5f, 0f, 0f);
            foreach (float d in new[] { 3f, 8f, 14f })
            {
                Lie(bones, origin + new Vector3(-0.3f, 0.05f, d));
                Lie(coin, origin + new Vector3(0.35f, 0.05f, d));
            }
            var fieldEye = origin + Vector3.up * 0.1f;
            var fieldAt = origin + new Vector3(0f, 0.2f, 9f);
            yield return View(player, cam, fieldEye, fieldAt, 3f);
            yield return Shot(prompt, cam, Path.Combine(dir, $"lootglow_running_{Label}.png"));

            s.Clock.Tick(s.Clock.Remaining + 0.01f); // the timer runs out
            Assert.AreEqual(NightPhase.Overtime, s.Clock.Phase);
            yield return View(player, cam, fieldEye, fieldAt, 3f);
            yield return Shot(prompt, cam, Path.Combine(dir, $"lootglow_overtime_{Label}.png"));

            var look = Portal.Active.transform.position - top; look.y = 0f;
            var stairTopEye = top + Vector3.up * 0.1f + look.normalized * 2f;
            yield return View(player, cam, stairTopEye, stairTopEye + look.normalized * 10f + Vector3.up * 1.2f, 1.5f);
            yield return Shot(prompt, cam, Path.Combine(dir, $"prompt_stairtop_{Label}.png"));

            // Out in the yard, turned round to face the crypt door and the stairwell.
            var cryptEye = top + Vector3.up * 0.1f + look.normalized * 6f;
            yield return View(player, cam, cryptEye, top + Vector3.up * 0.6f, 1.5f);
            yield return Shot(prompt, cam, Path.Combine(dir, $"prompt_cryptdoor_{Label}.png"));

            // Halfway down the stairs, looking down at the workshop doorway: the lantern and its light on the walls.
            var mid = Vector3.Lerp(top, foot, 0.4f);
            yield return View(player, cam, mid + Vector3.up * 0.1f, foot + Vector3.up * 1.2f, 1.5f);
            yield return Shot(prompt, cam, Path.Combine(dir, $"lantern_stairwell_{Label}.png"));
            Debug.Log($"[OvertimeLookShotTests] {Label} shots in {dir}");
        }

        static LootDef Load(string name)
        {
#if UNITY_EDITOR
            return UnityEditor.AssetDatabase.LoadAssetAtPath<LootDef>($"Assets/_Game/Data/Loot/{name}.asset");
#else
            return null;
#endif
        }

        static void Lie(LootDef def, Vector3 at)
        {
            if (def == null) return;
            var p = LootPickup.SpawnBuried(new LootItem(def), at, Quaternion.Euler(0f, at.x * 37f, 0f));
            p.Unbury();
        }

        /// <summary>The player stands at <paramref name="feet"/>, the camera aimed at <paramref name="at"/>, for a while.</summary>
        internal static IEnumerator View(FirstPersonMotor player, Camera cam, Vector3 feet, Vector3 at, float seconds)
        {
            var flat = at - feet; flat.y = 0f;
            player.Teleport(feet, Quaternion.LookRotation(flat));
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                cam.transform.LookAt(at);
                yield return null;
            }
            cam.transform.LookAt(at);
        }

        internal static IEnumerator Shot(OvertimePrompt prompt, Camera cam, string file)
        {
            var doc = prompt.GetComponent<UIDocument>();
            var original = doc.panelSettings;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
            var settings = Object.Instantiate(original);
            settings.targetTexture = rt;
            settings.clearColor = true;
            settings.colorClearValue = Color.clear;
            doc.panelSettings = settings;
            for (int i = 0; i < 4; i++) yield return null; // rebuilt on the new panel
            if (prompt.IsShown) prompt.Tick(0.45f); // near the top of a breath
            yield return null;
            var back = ClockOffTests.RenderCamera(cam, W, H);
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var ui = new Texture2D(W, H, TextureFormat.RGBA32, false);
            ui.ReadPixels(new Rect(0, 0, W, H), 0, 0);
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
            File.WriteAllBytes(file, back.EncodeToPNG());
            doc.panelSettings = original;
            Object.Destroy(settings);
            Object.Destroy(ui);
            Object.Destroy(back);
            rt.Release();
            Object.Destroy(rt);
            for (int i = 0; i < 3; i++) yield return null; // back on the game's panel
        }
    }
}
