using System.Collections;
using System.Reflection;
using GraveyardShift.Core.Localization;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Stats;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The HUD lines that read from the language tables (localization groundwork, Task 8): each constant or method
    /// returns the table's line, a language switch rebuilds the cached ones, and a steady frame allocates nothing.
    /// </summary>
    public class HudKeysTests
    {
        [TearDown]
        public void English() => Loc.SetLanguage(Languages.English);

        [Test]
        public void DayPrompt_IsTheTableLine()
        {
            Assert.AreEqual(Loc.Get("hud.prompt.day"), GreyboxHud.DayPromptText);
            Assert.AreEqual(Loc.Get("hud.prompt.talkToGary"), GreyboxHud.TalkToGaryText);
            Assert.AreEqual(Loc.Get("hud.prompt.takeReport"), GreyboxHud.TakeReportText);
            Assert.AreEqual(Loc.Get("hud.prompt.overtime"), OvertimePrompt.Text);
            Assert.IsFalse(GreyboxHud.DayPromptText.StartsWith("["), "the key exists in English: " + GreyboxHud.DayPromptText);
            Assert.IsFalse(OvertimePrompt.Text.StartsWith("["), OvertimePrompt.Text);
        }

        [Test]
        public void TooFullLine_IsTheTableLine()
        {
            Assert.AreEqual(Loc.Get("hud.loot.tooFull"), PlayerVerbs.TooFullLine);
            Assert.IsFalse(PlayerVerbs.TooFullLine.StartsWith("["), PlayerVerbs.TooFullLine);
        }

        [Test]
        public void HaulLine_IsFormattedFromTheTable()
        {
            Assert.AreEqual(Loc.Get("hud.haul.none"), new HaulLeft(0, 0).Line());
            Assert.AreEqual(Loc.Format("hud.haul.counts", ("lying", 3), ("coming", 5)), new HaulLeft(3, 5).Line());
            StringAssert.Contains("3", new HaulLeft(3, 5).Line());
            StringAssert.DoesNotContain("{", new HaulLeft(3, 5).Line(), "no raw placeholder");
        }

        [UnityTest]
        public IEnumerator ToolSlotNames_AreTableLines()
        {
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            var slotName = typeof(GreyboxHud).GetMethod("SlotName", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static);
            Assert.IsNotNull(slotName, "GreyboxHud.SlotName was renamed");
            string Name(Equip e) => (string)slotName.Invoke(null, new object[] { s, e });

            Assert.AreEqual(Loc.Get("tool.hands"), Name(Equip.Hands));
            var digger = new[] { "tool.gardenSpade", "tool.woodenShovel", "tool.ironShovel" };
            var axe = new[] { "tool.hatchet", "tool.woodsmansAxe", "tool.ironAxe" };
            var pick = new[] { "tool.oldPick", "tool.ironPick", "tool.steelPick" };
            for (int tier = 0; tier < 3; tier++)
            {
                s.Stats.AddModifier(new StatModifier(StatId.ToolTier, StatOp.Add, 1, s));
                s.Stats.AddModifier(new StatModifier(StatId.AxeTier, StatOp.Add, 1, s));
                s.Stats.AddModifier(new StatModifier(StatId.PickTier, StatOp.Add, 1, s));
                Assert.AreEqual(Loc.Get(digger[tier]), Name(Equip.Digger), "digger tier " + (tier + 1));
                Assert.AreEqual(Loc.Get(axe[tier]), Name(Equip.Axe), "axe tier " + (tier + 1));
                Assert.AreEqual(Loc.Get(pick[tier]), Name(Equip.Pick), "pick tier " + (tier + 1));
                Assert.IsFalse(Name(Equip.Digger).StartsWith("["), Name(Equip.Digger));
            }
        }

        [UnityTest]
        public IEnumerator HudLines_RebuildOnLanguageChange()
        {
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            var hud = Object.FindFirstObjectByType<GreyboxHud>();
            Assert.IsFalse(hud.PromptLine(s, NightPhase.Day).StartsWith("["), "English first");
            string haulEnglish = hud.OvertimeLine();
            Assert.IsFalse(haulEnglish.StartsWith("["), haulEnglish);

            Loc.SetLanguage("qps");
            yield return null;
            Assert.IsTrue(hud.PromptLine(s, NightPhase.Day).StartsWith("["), "the day prompt follows the language: " + hud.PromptLine(s, NightPhase.Day));
            Assert.IsTrue(hud.PromptLine(s, NightPhase.Overtime).StartsWith("["), "the overtime line too");
            Assert.IsTrue(hud.OvertimeLine().StartsWith("["), "the cached haul line is rebuilt: " + hud.OvertimeLine());

            Loc.SetLanguage(Languages.English);
            yield return null;
            Assert.AreEqual(haulEnglish, hud.OvertimeLine(), "and back");
        }

        [UnityTest]
        public IEnumerator HudLines_AllocateNothingPerFrame()
        {
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            var prompt = Object.FindFirstObjectByType<OvertimePrompt>();
            var hud = Object.FindFirstObjectByType<GreyboxHud>();
            Assert.IsNotNull(prompt, "the scene has the overtime prompt");
            yield return null;

            // Steady state, the Day line and then the overtime line with its haul line: 60 frames, nothing allocated.
            for (int i = 0; i < 30; i++) { prompt.Tick(1f / 60f); prompt.Show(true, hud.PromptLine(s, NightPhase.Day), null); }
            long before = System.GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 60; i++) { prompt.Tick(1f / 60f); prompt.Show(true, hud.PromptLine(s, NightPhase.Day), null); }
            Assert.AreEqual(0, System.GC.GetAllocatedBytesForCurrentThread() - before, "the Day prompt allocates nothing per frame");

            for (int i = 0; i < 30; i++) { prompt.Tick(1f / 60f); prompt.Show(true, hud.PromptLine(s, NightPhase.Overtime), hud.OvertimeLine()); }
            before = System.GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 60; i++) { prompt.Tick(1f / 60f); prompt.Show(true, hud.PromptLine(s, NightPhase.Overtime), hud.OvertimeLine()); }
            Assert.AreEqual(0, System.GC.GetAllocatedBytesForCurrentThread() - before, "the overtime prompt and its haul line allocate nothing per frame");
        }
    }
}
