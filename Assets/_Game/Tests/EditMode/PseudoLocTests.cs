using System.Linq;
using GraveyardShift.Core.Localization;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.Text;

namespace GraveyardShift.Tests
{
    public class PseudoLocTests
    {
        [Test] public void Make_WrapsAccentsAndPads40Percent()
        {
            string s = PseudoLoc.Make("New Shift");
            StringAssert.StartsWith("[Ñéw", s);
            StringAssert.EndsWith("~]", s);
            Assert.AreEqual((int)System.Math.Ceiling(9 * 1.4) + 2, s.Length);
        }

        [Test] public void Make_PadIsExactForLengthsThatFloatingPointGetsWrong()
        {
            // 10 * 1.4 is 14.000000000000002 in doubles: the pad must still be 14, not 15.
            Assert.AreEqual(14 + 2, PseudoLoc.Make("0123456789").Length);
        }

        [Test] public void Make_KeepsPlaceholders()
        {
            string s = PseudoLoc.Make("Night {night}");
            StringAssert.Contains("{night}", s);
            StringAssert.Contains("Ñíght", s.Replace("{night}", ""));
        }

        [Test] public void Make_KeepsNewlines()
        {
            StringAssert.Contains("\\n", PseudoLoc.Make("one\\ntwo"));       // the two-character escape: its n stays n
            StringAssert.Contains("\n", PseudoLoc.Make("one\ntwo"));         // a real line break stays
            Assert.IsFalse(PseudoLoc.Make("one\\ntwo").Contains("\\ñ"));
        }

        [Test] public void MakeTable_KeepsNumberKeys()
        {
            var en = LocTable.Parse("key,text,context\nnum.group,\",\",note\nmenu.new,New Shift,\n", out _);
            var qps = LocTable.Parse(PseudoLoc.MakeTable(en), out var problems);
            Assert.IsEmpty(problems);
            Assert.AreEqual(en.Count, qps.Count);
            qps.TryGet("num.group", out var g); Assert.AreEqual(",", g);
            qps.TryGet("menu.new", out var m); StringAssert.StartsWith("[Ñéw", m);
            Assert.AreEqual("note", qps.ContextOf("num.group"));
        }

        [Test] public void MakeTable_RoundTripsCommasQuotesAndNewlines()
        {
            var en = LocTable.Parse("key,text,context\nk,\"a, \"\"b\"\"\nc\",\"x, y\"\n", out _);
            var qps = LocTable.Parse(PseudoLoc.MakeTable(en), out var problems);
            Assert.IsEmpty(problems);
            qps.TryGet("k", out var s);
            StringAssert.Contains("a, \"b\"\nc", s.Replace("á", "a").Replace("ç", "c"));
            Assert.AreEqual("x, y", qps.ContextOf("k"));
        }

        [Test] public void MakeTable_WritesNoBomAndLfLineEnds()
        {
            var en = LocTable.Parse("key,text,context\nk,v,\n", out _);
            string csv = PseudoLoc.MakeTable(en);
            Assert.AreNotEqual('\uFEFF', csv[0]);
            Assert.IsFalse(csv.Contains("\r"));
            StringAssert.StartsWith("key,text,context\n", csv);
        }

        const string CreepsterAsset = "Assets/_Game/Art/Fonts/FA_Creepster.asset", FellAsset = "Assets/_Game/Art/Fonts/FA_IMFellEnglish.asset";

        // The characters a pseudo line can contain (letters mapped to accents, plus the bracket and pad characters).
        static string Chars => PseudoLoc.MappedCharacters;

        // A baked static FontAsset is the shipped artifact. (Font.HasCharacter on the TTFs answers true for U+0105 even though
        // Creepster has no glyph for it, so it cannot say no and is not used; the bake itself warns about any glyph the TTF lacks.)
        [Test] public void EveryPseudoCharacter_IsInBothShippedStaticFontAssets()
        {
            // The shipped artifact: the game draws UI text from these static atlases, so a character missing here is a gap.
            foreach (string path in new[] { CreepsterAsset, FellAsset })
            {
                var fa = AssetDatabase.LoadAssetAtPath<FontAsset>(path);
                Assert.IsNotNull(fa, path);
                fa.ReadFontAssetDefinition();
                foreach (char c in Chars.Distinct())
                    Assert.IsTrue(fa.characterLookupTable.ContainsKey(c), path + " lacks '" + c + "' (U+" + ((int)c).ToString("X4") + ")");
            }
        }

        [Test] public void FontCheck_CanSayNo_ACharacterOutsideTheSetIsNotThere()
        {
            // Negative control: Creepster has no Polish ogonek letters (U+0105), so neither check may accept one.
            const char ogonek = '\u0105';
            Assert.IsFalse(Chars.Contains(ogonek));
            var fa = AssetDatabase.LoadAssetAtPath<FontAsset>(CreepsterAsset);
            fa.ReadFontAssetDefinition();
            Assert.IsFalse(fa.characterLookupTable.ContainsKey(ogonek), "FA_Creepster should not have U+0105");
        }
    }
}