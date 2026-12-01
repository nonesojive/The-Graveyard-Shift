using System.Linq;
using GraveyardShift.Core.Localization;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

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
            Assert.AreNotEqual('﻿', csv[0]);
            Assert.IsFalse(csv.Contains("\r"));
            StringAssert.StartsWith("key,text,context\n", csv);
        }

        [Test] public void EveryPseudoCharacter_IsInBothFonts()
        {
            // A dynamic font only reports characters it has been asked for, so request them first.
            string chars = PseudoLoc.MappedCharacters + "[]~";
            foreach (string path in new[] { "Assets/_Game/Art/Fonts/Creepster-Regular.ttf", "Assets/_Game/Art/Fonts/IMFellEnglish-Regular.ttf" })
            {
                var font = AssetDatabase.LoadAssetAtPath<Font>(path);
                Assert.IsNotNull(font, path);
                font.RequestCharactersInTexture(chars, 16, FontStyle.Normal);
                foreach (char c in chars.Distinct())
                    Assert.IsTrue(font.HasCharacter(c), path + " lacks '" + c + "' (U+" + ((int)c).ToString("X4") + ")");
            }
        }
    }
}
