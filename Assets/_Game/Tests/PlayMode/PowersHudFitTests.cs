using System.Collections;
using System.Text;
using GraveyardShift.Core.Localization;
using GraveyardShift.Core.Powers;
using GraveyardShift.Gameplay.Minions;
using GraveyardShift.Gameplay.Powers;
using GraveyardShift.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The night HUD's power lines fit (final review I2, 2026-12-05), in the style of
    /// <see cref="HudPolishTests.SmelterStatusLine_FitsOneLine_AtItsLongest"/>: IMGUI draws nothing in batch, so each line
    /// is measured with <see cref="GUIStyle.CalcSize"/> in the HUD's own font for the language and size, in English and in
    /// the pseudo-language (qps, ~40% longer). Covers the why-not line at its longest (the spec's guard against "a spell
    /// that silently does nothing": if it clipped, the guard would fail), the minion-type label, and the mana bar, the
    /// type label and the right-aligned tool slot line (every tool, the longest tier names) never overlapping at
    /// 1024x768 (4:3, 960 HUD units wide) and 1280x720.
    /// </summary>
    public class PowersHudFitTests
    {
        static readonly string[] Languages_ = { Languages.English, "qps" };

        // The reasons a short cast can give (Spellbook.WhyFor and the queue's skip keys), and every refusal shown alone.
        static readonly string[] ShortReasons = { Spellbook.WhyNoMana, Spellbook.WhyCap, Spellbook.WhyNothing, Spellbook.WhyMaxTargets };
        static readonly string[] AllReasons =
        {
            Spellbook.WhyNoMana, Spellbook.WhyCooldown, Spellbook.WhyCap, Spellbook.WhyNothing, Spellbook.WhyOvertime,
            Spellbook.WhyNotOwned, Spellbook.WhyTool, Spellbook.WhyNotNow, Spellbook.WhyMaxTargets,
        };

        [TearDown]
        public void English() => Loc.SetLanguage(Languages.English);

        /// <summary>The HUD label style as <c>GreyboxHud.EnsureStyles</c> builds it, in the language's IMGUI body font.</summary>
        static GUIStyle Style(int size, bool wrap)
        {
            var font = GreyboxHud.BodyFontFor(LanguageFonts.CurrentSet);
            if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            return new GUIStyle
            {
                font = font,
                fontSize = size,
                richText = true,
                wordWrap = wrap,
                padding = new RectOffset(3, 3, 3, 3),
            };
        }

        [UnityTest]
        public IEnumerator WhyNotLine_FitsOneLine_AtItsLongest_InEnglishAndQps()
        {
            yield return null;
            foreach (var lang in Languages_)
            {
                Loc.SetLanguage(lang);
                var style = Style((int)GreyboxHud.LabelFontSize, false);
                string longest = null;
                float widest = 0f;
                void Try(string line)
                {
                    float x = style.CalcSize(new GUIContent(line)).x;
                    if (x > widest) { widest = x; longest = line; }
                }
                foreach (var key in AllReasons) Try(Loc.Get(key));
                foreach (var key in ShortReasons)
                    Try(Loc.Format("power.short", ("n", 99), ("m", 99), ("why", Loc.Get(key))));
                Assert.IsNotNull(longest);
                if (lang != Languages.English) StringAssert.StartsWith("[", longest, "the pseudo-language table is loaded");
                Debug.Log($"[PowersHudFit] {lang} why-not at its longest: \"{longest}\" {widest:0} units, rect {GreyboxHud.WhyNotWidth}"); // loc-ok
                Assert.LessOrEqual(widest, GreyboxHud.WhyNotWidth, $"{lang}: \"{longest}\" is {widest:0} wide, the rect {GreyboxHud.WhyNotWidth}");
                // The HUD draws it with the word-wrapping centre label: one line in the rect's height.
                var wrapped = Style((int)GreyboxHud.LabelFontSize, true);
                float h = wrapped.CalcHeight(new GUIContent(longest), GreyboxHud.WhyNotWidth);
                Assert.LessOrEqual(h, GreyboxHud.WhyNotHeight, $"{lang}: one line ({h:0} tall in the {GreyboxHud.WhyNotHeight} rect)");
            }
        }

        [UnityTest]
        public IEnumerator MinionTypeLabel_Fits_InEnglishAndQps()
        {
            yield return null;
            foreach (var lang in Languages_)
            {
                Loc.SetLanguage(lang);
                var style = Style(13, false);
                foreach (var role in MinionTypes.Order)
                {
                    string line = Loc.Get(MinionTypes.NameKey(role));
                    float x = style.CalcSize(new GUIContent(line)).x;
                    Assert.LessOrEqual(x, GreyboxHud.RaiseTypeWidth, $"{lang}: \"{line}\" is {x:0} wide, the label {GreyboxHud.RaiseTypeWidth}");
                }
            }
        }

        /// <summary>The slot line with every tool at its longest tier name, all bold (the widest it can be).</summary>
        static string LongestSlotLine()
        {
            string[][] tiers =
            {
                new[] { "tool.hands" },
                new[] { "tool.gardenSpade", "tool.woodenShovel", "tool.ironShovel" },
                new[] { "tool.hatchet", "tool.woodsmansAxe", "tool.ironAxe" },
                new[] { "tool.oldPick", "tool.ironPick", "tool.steelPick" },
            };
            var probe = Style((int)GreyboxHud.LabelFontSize, false);
            var sb = new StringBuilder();
            for (int i = 0; i < tiers.Length; i++)
            {
                string best = null;
                float bestW = -1f;
                foreach (var key in tiers[i])
                {
                    float x = probe.CalcSize(new GUIContent($"<b>{Loc.Get(key)}</b>")).x;
                    if (x > bestW) { bestW = x; best = Loc.Get(key); }
                }
                if (sb.Length > 0) sb.Append("    ");
                sb.Append($"<b>[{i + 1}] {best}</b>");
            }
            return sb.ToString();
        }

        [UnityTest]
        public IEnumerator ManaBar_TypeLabel_AndSlotLine_NeverOverlap_At1024x768And1280x720()
        {
            yield return null;
            var screens = new[] { new Vector2(1024f, 768f), new Vector2(1280f, 720f), new Vector2(2560f, 1440f) };
            foreach (var lang in Languages_)
            {
                Loc.SetLanguage(lang);
                string slots = LongestSlotLine();
                float slotsWide = Style((int)GreyboxHud.LabelFontSize, false).CalcSize(new GUIContent(slots)).x;
                var typeStyle = Style(13, false);
                float typeWide = 0f;
                foreach (var role in MinionTypes.Order)
                    typeWide = Mathf.Max(typeWide, typeStyle.CalcSize(new GUIContent(Loc.Get(MinionTypes.NameKey(role)))).x);
                foreach (var screen in screens)
                {
                    // HUD units: 720 high (GreyboxHud.OnGUI's matrix), so 1024x768 is 960 wide.
                    float h = 720f, w = screen.x / (screen.y / 720f);
                    GreyboxHud.ManaBarLayout(w, h, 1f, out var mana, out _, out _, out _);
                    GreyboxHud.StaminaBarLayout(w, h, 1f, 1f, 0f, out var stamina, out _, out _, out _);
                    var slotRect = GreyboxHud.SlotsRect(w, h);
                    var slotText = new Rect(slotRect.xMax - slotsWide, slotRect.y, slotsWide, slotRect.height); // right-aligned
                    var typeRect = GreyboxHud.RaiseTypeRect(w, h);
                    var typeText = new Rect(typeRect.xMax - typeWide, typeRect.y, typeWide, typeRect.height); // right-aligned
                    string at = $"{lang} {screen.x}x{screen.y} ({w:0} units wide; slot line {slotsWide:0} wide from x {slotText.xMin:0})";
                    Assert.IsFalse(slotText.Overlaps(mana), $"{at}: the slot line {slotText} touches the mana bar {mana}");
                    Assert.IsFalse(slotText.Overlaps(stamina), $"{at}: the slot line touches the stamina bar");
                    Assert.IsFalse(slotText.Overlaps(typeText), $"{at}: the slot line {slotText} touches the type label {typeText}");
                    Assert.IsFalse(typeText.Overlaps(mana), $"{at}: the type label touches the mana bar");
                    Assert.LessOrEqual(stamina.yMax, mana.yMin, $"{at}: the mana bar stays under the stamina bar");
                    Assert.Greater(typeText.xMin, 0f, $"{at}: the type label is on screen");
                }
            }
        }
    }
}
