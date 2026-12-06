using System.Collections;
using GraveyardShift.Core.Localization;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Orders;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The owner's HUD and workshop notes from the playtest of 2026-11-22: the stairs line's wording, the Interact
    /// key read from the real binding, the carry count bottom right, the work bar floating over its target, and the
    /// workshop characters moving.
    /// </summary>
    public class HudPolishTests
    {
        [UnityTest]
        public IEnumerator StairsLine_SaysNextShift_EvenAtTheCounter()
        {
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            var hud = Object.FindFirstObjectByType<GreyboxHud>();
            Assert.AreEqual(NightPhase.Day, s.Clock.Phase);
            Assert.AreEqual(GraveyardShift.Core.Localization.Loc.Get("hud.prompt.day"), GreyboxHud.DayPromptText);
            Assert.AreEqual("Climb the stairs to start your next Shift", GreyboxHud.DayPromptText, "the English wording the owner approved");
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var counter = GameObject.Find("ShopZone").transform.position;
            var middle = GameObject.Find("MailmanSpot").transform.position + Vector3.up * 0.05f;
            player.Teleport(new Vector3(counter.x, middle.y, counter.z), Quaternion.identity);
            for (int i = 0; i < 3; i++) yield return null;
            Assert.IsTrue(Object.FindFirstObjectByType<NightController>().CanShop, "at the counter");
            Assert.AreEqual(GreyboxHud.DayPromptText, hud.PromptLine(s, NightPhase.Day), "talking to Gary no longer hides it");
        }

        /// <summary>Night 0's dawn countdown has its own big centre count: the small night title/timer hides while it runs.</summary>
        [UnityTest]
        public IEnumerator NightTitle_HidesWhileTheDawnCountdownRuns()
        {
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            var hud = Object.FindFirstObjectByType<GreyboxHud>();
            var director = Object.FindFirstObjectByType<OnboardingDirector>(FindObjectsInactive.Include);
            Assert.IsNotNull(director, "the scene has the onboarding director");
            var counting = typeof(OnboardingDirector).GetProperty("CountingDown").GetSetMethod(true);
            Assert.IsTrue(hud.ShowsNightTitle(s), "shown normally");
            // Set and read in the same frame (the director rewrites it on its own tick).
            counting.Invoke(director, new object[] { true });
            Assert.IsFalse(hud.ShowsNightTitle(s), "hidden while the countdown runs");
            counting.Invoke(director, new object[] { false });
            Assert.IsTrue(hud.ShowsNightTitle(s), "back once it ends");
        }

        /// <summary>
        /// Fix wave (2026-11-27): the smelter's status line fits its rect on one line at its longest (eight ore and fuel
        /// for eight, working, full, in overtime with Banked Coals). Measured with the HUD label's font and size
        /// (IMGUI draws nothing in batch mode, so the style is built here: the built-in runtime font, the label's 3 px
        /// padding each side).
        /// </summary>
        [UnityTest]
        public IEnumerator SmelterStatusLine_FitsOneLine_AtItsLongest()
        {
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            s.Stats.AddModifier(new Core.Stats.StatModifier(Core.Stats.StatId.SmelterBuilt, Core.Stats.StatOp.Add, 1, s));
            s.Stats.AddModifier(new Core.Stats.StatModifier(Core.Stats.StatId.SmelterKeep, Core.Stats.StatOp.Add, 1, s));
            s.Stats.AddModifier(new Core.Stats.StatModifier(Core.Stats.StatId.NightLength, Core.Stats.StatOp.Add, 1000, s));
            var night = Object.FindFirstObjectByType<NightController>();
            night.BeginNight();
            yield return night.UntilNightReady();
            s.Clock.Tick(s.Clock.Remaining + 1f);
            Assert.AreEqual(NightPhase.Overtime, s.Clock.Phase);
            yield return null;
            var smelter = Gameplay.Smelting.Smelter.Active;
            Assert.IsTrue(smelter.Built && smelter.Core.Accepting, "built, and accepting in overtime with Banked Coals");
            var inputs = smelter.Core.Recipe.inputs; // ore, then charcoal in fuel units
            smelter.Core.Restore(new[] { inputs[0].capacity, inputs[1].capacity }, new[] { 0.5f });
            var line = smelter.Status();
            StringAssert.Contains(Loc.Get("station.status.suffix.full"), line);
            StringAssert.EndsWith(Loc.Get("station.status.suffix.storing"), line);
            StringAssert.Contains("4/4", line, "full charcoal shows as items, not fuel units");

            var style = new GUIStyle
            {
                font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"),
                fontSize = (int)GreyboxHud.LabelFontSize,
                richText = true,
                wordWrap = false,
                padding = new RectOffset(3, 3, 3, 3),
            };
            var content = new GUIContent(line);
            var size = style.CalcSize(content);
            Assert.LessOrEqual(size.x, GreyboxHud.SmelterLineWidth, $"\"{line}\" is {size.x:0} px wide, the rect {GreyboxHud.SmelterLineWidth}");
            style.wordWrap = true;
            float h = style.CalcHeight(content, GreyboxHud.SmelterLineWidth);
            Assert.LessOrEqual(h, GreyboxHud.SmelterLineHeight, $"one line ({h:0} px tall in the {GreyboxHud.SmelterLineHeight} px rect)");
        }

        [UnityTest]
        public IEnumerator InteractKey_FollowsARebind()
        {
            yield return ClockOffTests.LoadScene();
            var hud = Object.FindFirstObjectByType<GreyboxHud>();
            Assert.AreEqual("[E]", hud.InteractKeyLabel, "the default binding");
            var interact = hud.Actions.FindActionMap("Player").FindAction("Interact");
            int index = -1;
            for (int i = 0; i < interact.bindings.Count; i++)
                if (interact.bindings[i].effectivePath.StartsWith("<Keyboard>")) { index = i; break; }
            Assert.GreaterOrEqual(index, 0, "Interact has a keyboard binding");
            try
            {
                interact.ApplyBindingOverride(index, "<Keyboard>/g");
                Assert.AreEqual("[G]", hud.InteractKeyLabel, "the hint names the rebound key");
                Assert.AreEqual("G", hud.InteractKeyName);
            }
            finally { interact.RemoveBindingOverride(index); }
            Assert.AreEqual("[E]", hud.InteractKeyLabel, "and back");
        }

        /// <summary>The Coffin Contract's HUD line (Task 8): hidden until the bench is built, then "Coffins N / 6,969", cached.</summary>
        [UnityTest]
        public IEnumerator ContractLine_ShowsOnceTheBenchIsBuilt_AllocatesNothing()
        {
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            var hud = Object.FindFirstObjectByType<GreyboxHud>();
            Assert.IsNull(hud.ContractLine(), "no bench, no line");
            s.Stats.AddModifier(new GraveyardShift.Core.Stats.StatModifier(GraveyardShift.Core.Stats.StatId.CoffinBenchBuilt, GraveyardShift.Core.Stats.StatOp.Add, 1f, s));
            // IMGUI draws nothing in batch mode, so the layout is checked as geometry: the line starts below the feed row's 24 units.
            Assert.GreaterOrEqual(GreyboxHud.ContractTop, GreyboxHud.FeedTop + 24f + 4f, "clear of the deposit feed row");
            Assert.AreEqual("Coffins 0 / 6,969", hud.ContractLine());
            s.AddCoffins(128);
            Assert.AreEqual("Coffins 128 / 6,969", hud.ContractLine());
            s.AddCoffins(5000);
            Assert.AreEqual("Coffins 5,128 / 6,969", hud.ContractLine(), "thousands separator");
            Assert.AreSame(hud.ContractLine(), hud.ContractLine(), "the same string until the count changes");
            hud.ContractLine();
            long before = System.GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 200; i++) hud.ContractLine();
            Assert.AreEqual(0, System.GC.GetAllocatedBytesForCurrentThread() - before, "an unchanged count allocates nothing");
        }

        /// <summary>Task 10: the order line under the wallet during the night: "have/want material" per line, green once a line is met.</summary>
        [UnityTest]
        public IEnumerator OrderLine_ShowsAndTurnsGreenWhenMet()
        {
            Loc.SetLanguage(Languages.English);
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            var hud = Object.FindFirstObjectByType<GreyboxHud>();
            var night = Object.FindFirstObjectByType<NightController>();
            s.Order = new ShiftOrder(0, 30, new OrderLine(MaterialKind.Wood, 4), new OrderLine(MaterialKind.Ingot, 1));
            Assert.IsNull(hud.OrderLine(), "no order line in the Day");
            night.BeginNight();
            yield return night.UntilNightReady();
            var line = hud.OrderLine();
            Assert.AreEqual("Order: 0/4 Wood, 0/1 Ingot", line);
            s.Order.Deliver(MaterialKind.Wood, 3);
            Assert.AreEqual("Order: 3/4 Wood, 0/1 Ingot", hud.OrderLine());
            s.Order.Deliver(MaterialKind.Wood, 1);
            Assert.AreEqual("Order: <color=#7CFF9A>4/4 Wood</color>, 0/1 Ingot", hud.OrderLine(), "a met line turns green");
            s.Order.Deliver(MaterialKind.Ingot, 1);
            Assert.AreEqual("Order: <color=#7CFF9A>4/4 Wood</color>, <color=#7CFF9A>1/1 Ingot</color>", hud.OrderLine());
            s.Order = null;
            Assert.IsNull(hud.OrderLine(), "no order, no line");
        }

        /// <summary>The order line is cached: the same string until a delivered amount or the language changes.</summary>
        [UnityTest]
        public IEnumerator OrderLine_AllocatesNothingPerFrame()
        {
            Loc.SetLanguage(Languages.English);
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            var hud = Object.FindFirstObjectByType<GreyboxHud>();
            var night = Object.FindFirstObjectByType<NightController>();
            s.Order = new ShiftOrder(0, 30, new OrderLine(MaterialKind.Wood, 4), new OrderLine(MaterialKind.Ingot, 1));
            night.BeginNight();
            yield return night.UntilNightReady();
            var first = hud.OrderLine();
            Assert.IsNotNull(first);
            Assert.AreSame(first, hud.OrderLine());
            long before = System.GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 300; i++) hud.OrderLine();
            Assert.AreEqual(0, System.GC.GetAllocatedBytesForCurrentThread() - before, "an unchanged order allocates nothing");
            s.Order.Deliver(MaterialKind.Wood, 1);
            Assert.AreNotSame(first, hud.OrderLine(), "a delivery rebuilds it");
            var second = hud.OrderLine();
            Loc.SetLanguage(Languages.Pseudo);
            try { Assert.AreNotEqual(second, hud.OrderLine(), "a language change rebuilds it"); }
            finally { Loc.SetLanguage(Languages.English); }
        }

        [UnityTest]
        public IEnumerator CarryCount_ShowsOnlyWhileCarrying()
        {
            yield return ClockOffTests.LoadScene();
            var hud = Object.FindFirstObjectByType<GreyboxHud>();
            var carry = Object.FindFirstObjectByType<FirstPersonMotor>().GetComponentInChildren<CarryStack>();
            Assert.IsNotNull(carry, "the player has a stack");
            Assert.AreEqual(0, carry.UsedSlots);
            Assert.IsNull(hud.CarryLine(), "nothing carried: no count");
        }

        [UnityTest]
        public IEnumerator WorkBar_FloatsOverItsTarget()
        {
            yield return ClockOffTests.LoadScene();
            var night = Object.FindFirstObjectByType<NightController>();
            var hud = Object.FindFirstObjectByType<GreyboxHud>();
            night.BeginNight();
            yield return night.UntilNightReady();
            Grave grave = null;
            float until = Time.realtimeSinceStartup + 15f; // the summons finish (disabled while they play)
            while (grave == null && Time.realtimeSinceStartup < until)
            {
                yield return null;
                foreach (var g in Grave.All) if (g != null && g.IsDiggable) { grave = g; break; }
            }
            Assert.IsNotNull(grave, "a grave to dig");
            var anchor = hud.WorkBarAnchor(grave);
            var p = grave.transform.position;
            Assert.Less(new Vector2(anchor.x - p.x, anchor.z - p.z).magnitude, 1.5f, "over the grave, not at the cursor");
            Assert.Greater(anchor.y, p.y + 0.2f, "above it");
            Assert.Less(anchor.y, p.y + 2.5f, "but close to it");

            // Face it from 4 m: the bar is centred on the anchor's screen point.
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var from = p + new Vector3(0f, 0.1f, -4f);
            player.Teleport(from, Quaternion.LookRotation(p - from));
            yield return null;
            yield return null;
            float scale = Screen.height / 720f, w = Screen.width / scale;
            Assert.IsTrue(hud.WorkBarRect(grave, scale, w, 720f, out var bar), "in front of the camera");
            var sp = Camera.main.WorldToScreenPoint(anchor);
            Assert.AreEqual(sp.x / scale, bar.center.x, 1f);
            Assert.AreEqual((Screen.height - sp.y) / scale, bar.center.y, 1f);
        }

        [UnityTest]
        public IEnumerator WorkshopCharacters_Move()
        {
            yield return ClockOffTests.LoadScene();
            var lives = Object.FindObjectsByType<WorkshopIdle>(FindObjectsSortMode.InstanceID);
            Assert.AreEqual(2, lives.Length, "Gary and the skeleton");
            foreach (var life in lives) Assert.IsTrue(life.HasGraph, life.name + " plays its clips");
            var gary = GameObject.Find("Necromancer").GetComponentInChildren<Animator>();
            var head = gary.GetBoneTransform(HumanBodyBones.Head);
            Assert.IsNotNull(head, "Gary is Humanoid");
            var hand = gary.GetBoneTransform(HumanBodyBones.RightHand);
            var headAt = head.position;
            var handAt = hand.position;
            float moved = 0f;
            for (int i = 0; i < 90; i++)
            {
                yield return null;
                moved = Mathf.Max(moved, Vector3.Distance(headAt, head.position), Vector3.Distance(handAt, hand.position));
            }
            Assert.Greater(moved, 1e-3f, "his idle moves him");
        }

        /// <summary>
        /// Task 6: every station's status line fits the HUD's 600 x 24 rect on one line at its longest (every input full,
        /// a job under way, in overtime with its keep node, so the "full" and "storing for tomorrow" endings are on it).
        /// Measured like the smelter's line above.
        /// </summary>
        [UnityTest]
        public IEnumerator EveryStationStatusLine_FitsOneLine_AtItsLongest()
        {
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            foreach (var st in Gameplay.Stations.Station.All)
            {
                s.Stats.AddModifier(new Core.Stats.StatModifier(st.Def.builtStat, Core.Stats.StatOp.Add, 1, s));
                s.Stats.AddModifier(new Core.Stats.StatModifier(st.Def.keepStat, Core.Stats.StatOp.Add, 1, s));
            }
            s.Stats.AddModifier(new Core.Stats.StatModifier(Core.Stats.StatId.NightLength, Core.Stats.StatOp.Add, 1000, s));
            var night = Object.FindFirstObjectByType<NightController>();
            night.BeginNight();
            yield return night.UntilNightReady();
            s.Clock.Tick(s.Clock.Remaining + 1f);
            Assert.AreEqual(NightPhase.Overtime, s.Clock.Phase);
            yield return null;

            var style = new GUIStyle
            {
                font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"),
                fontSize = (int)GreyboxHud.LabelFontSize,
                richText = true,
                wordWrap = false,
                padding = new RectOffset(3, 3, 3, 3),
            };
            int checkedStations = 0;
            foreach (var st in Gameplay.Stations.Station.All)
            {
                Assert.IsTrue(st.Built && st.Core.Accepting, $"{st.Def.id} is built and accepting in overtime with its keep node");
                var inputs = st.Core.Recipe.inputs;
                var full = new int[inputs.Length];
                for (int i = 0; i < full.Length; i++) full[i] = inputs[i].capacity;
                st.Core.Restore(full, new[] { 0.5f });
                var line = st.Status();
                StringAssert.DoesNotStartWith("[", line, $"{st.Def.id}: the line comes from the tables");
                var content = new GUIContent(line);
                style.wordWrap = false;
                var size = style.CalcSize(content);
                Assert.LessOrEqual(size.x, GreyboxHud.SmelterLineWidth, $"\"{line}\" is {size.x:0} px wide, the rect {GreyboxHud.SmelterLineWidth}");
                style.wordWrap = true;
                float h = style.CalcHeight(content, GreyboxHud.SmelterLineWidth);
                Assert.LessOrEqual(h, GreyboxHud.SmelterLineHeight, $"\"{line}\" is one line ({h:0} px tall in the {GreyboxHud.SmelterLineHeight} px rect)");
                checkedStations++;
            }
            Assert.AreEqual(5, checkedStations, "all five stations");
        }
    }
}
