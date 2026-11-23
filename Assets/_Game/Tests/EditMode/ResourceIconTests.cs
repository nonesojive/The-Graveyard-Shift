using System.Collections.Generic;
using System.Reflection;
using GraveyardShift.Core.Economy;
using GraveyardShift.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The HUD and the tree show resources as icons (owner's night-6 playtest, 2026-11-21: "instead of power, metal,
    /// wood text, get the respective icons"), and the controls line at the bottom of the screen is gone.
    /// </summary>
    public class ResourceIconTests
    {
        const string AssetPath = "Assets/_Game/Data/UI/ResourceIcons.asset";

        [Test]
        public void EveryResourceHasAnIcon()
        {
            var set = AssetDatabase.LoadAssetAtPath<ResourceIconSet>(AssetPath);
            Assert.IsNotNull(set, AssetPath + " is missing (menu Graveyard Shift/Art/Render Resource Icons)");
            foreach (Resource r in System.Enum.GetValues(typeof(Resource)))
            {
                var tex = set.Get(r);
                Assert.IsNotNull(tex, r + " has no icon");
                Assert.IsTrue(tex.isReadable, r + "'s icon is not readable");
                int w = tex.width - 1, h = tex.height - 1;
                foreach (var c in new[] { tex.GetPixel(0, 0), tex.GetPixel(w, 0), tex.GetPixel(0, h), tex.GetPixel(w, h) })
                    Assert.AreEqual(0f, c.a, 0.001f, r + "'s icon has an opaque corner (the background must be transparent)");
                // Something is drawn: at least a tenth of the pixels are opaque.
                int opaque = 0;
                var px = tex.GetPixels32();
                foreach (var p in px) if (p.a > 200) opaque++;
                Assert.Greater(opaque, px.Length / 10, r + "'s icon is (nearly) empty");
            }
        }

        /// <summary>The deposit toast shows icons, not the words Power / Metal / Wood (night-6 spec item 8; final review 1).</summary>
        [Test]
        public void DepositToast_UsesIconsNotWords()
        {
            var set = AssetDatabase.LoadAssetAtPath<ResourceIconSet>(AssetPath);
            Assert.IsNotNull(set, AssetPath + " is missing");
            var go = new GameObject("HudToastTest");
            try
            {
                var hud = go.AddComponent<GreyboxHud>();
                var gain = new ResourceSet(12, 0, 3);

                hud.ShowDeposit(gain, 2);
                Assert.IsFalse(hud.ToastUsesIcons, "without icons the toast keeps the words");
                StringAssert.Contains("Power", hud.ToastText);

                var so = new SerializedObject(hud);
                so.FindProperty("icons").objectReferenceValue = set;
                so.ApplyModifiedPropertiesWithoutUndo();

                hud.ShowDeposit(gain, 2);
                Assert.IsTrue(hud.ToastUsesIcons, "with icons wired the toast is drawn as icons");
                foreach (var word in new[] { "Power", "Metal", "Wood" })
                    StringAssert.DoesNotContain(word, hud.ToastText, "the toast still names " + word);
                StringAssert.Contains("+12", hud.ToastText);
                StringAssert.Contains("+3", hud.ToastText);
                // Playtest 2026-11-22: icon + x only, no item count; the feed sums deposits while it is up, and each
                // deposit flashes its wallet entries with a floating "+x" of that deposit alone.
                StringAssert.DoesNotContain("item", hud.ToastText, "no item count");
                Assert.AreEqual("+12", hud.FloatingGain(Resource.Power));
                Assert.AreEqual(1f, hud.WalletFlash(Resource.Power), 1e-4f, "Power flashes");
                Assert.IsNull(hud.FloatingGain(Resource.Metal), "Metal gained nothing: no +x, no flash");
                Assert.AreEqual(0f, hud.WalletFlash(Resource.Metal));
                hud.ShowDeposit(new ResourceSet(5, 0, 0), 1);
                StringAssert.Contains("+17", hud.ToastText, "the feed sums the deposits landing while it is up");
                Assert.AreEqual("+5", hud.FloatingGain(Resource.Power), "the floating number is this deposit's");
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void HudShowsNoControlsLine()
        {
            var found = new List<string>();
            foreach (var s in StringLiterals(typeof(GreyboxHud)))
                if (s.Contains("WASD move")) found.Add(s);
            Assert.IsEmpty(found, "GreyboxHud still draws a controls line: " + string.Join(" | ", found));
        }

        /// <summary>Every string literal (ldstr) in a type's own methods, lambdas and nested types included.</summary>
        static IEnumerable<string> StringLiterals(System.Type type)
        {
            const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
            var types = new List<System.Type> { type };
            for (int i = 0; i < types.Count; i++) types.AddRange(types[i].GetNestedTypes(all));
            foreach (var t in types)
            {
                var methods = new List<MethodBase>(t.GetMethods(all));
                methods.AddRange(t.GetConstructors(all));
                foreach (var m in methods)
                {
                    var il = m.GetMethodBody()?.GetILAsByteArray();
                    if (il == null) continue;
                    // ldstr is 0x72 + a 4-byte token whose top byte is 0x70 (user string). Scanning bytes may meet
                    // a false 0x72 inside another operand; ResolveString then throws and we skip it.
                    for (int i = 0; i + 4 < il.Length; i++)
                    {
                        if (il[i] != 0x72 || il[i + 4] != 0x70) continue;
                        int token = System.BitConverter.ToInt32(il, i + 1);
                        string s = null;
                        try { s = m.Module.ResolveString(token); } catch { }
                        if (s != null) yield return s;
                    }
                }
            }
        }
    }
}
