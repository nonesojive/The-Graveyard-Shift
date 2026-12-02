using System.Collections.Generic;
using System.IO;
using System.Text;
using GraveyardShift.Core.Localization;
using GraveyardShift.EditorTools;
using GraveyardShift.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.Text;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// Themed fonts per script (localization Task 10): every character the game can show in a language resolves through the
    /// title and body font chains (the base font, then its per-script fallbacks), the fallback atlases are static, and the
    /// current language's script comes first in the chain (Japanese kanji draw in the Japanese font, not the Chinese one).
    /// </summary>
    public class LanguageFontTests
    {
        static readonly FontSet[] Scripts = { FontSet.LatinExtended, FontSet.Cyrillic, FontSet.SimplifiedChinese, FontSet.Japanese, FontSet.Korean };

        static LanguageFontTable Table()
        {
            var t = AssetDatabase.LoadAssetAtPath<LanguageFontTable>(LocalizationTools.TablePath);
            Assert.IsNotNull(t, "no " + LocalizationTools.TablePath + ": run Graveyard Shift/Localization/Bake Language Fonts");
            return t;
        }

        [TearDown] public void PutTheDefaultOrderBack()
        {
            var t = AssetDatabase.LoadAssetAtPath<LanguageFontTable>(LocalizationTools.TablePath);
            if (t != null) LanguageFonts.ApplyTo(t, FontSet.Latin);
        }

        static IEnumerable<FontAsset> Chain(FontAsset root)
        {
            yield return root;
            if (root.fallbackFontAssetTable == null) yield break;
            foreach (var f in root.fallbackFontAssetTable) if (f != null) yield return f;
        }

        static void Prepare(FontAsset root) { foreach (var f in Chain(root)) f.ReadFontAssetDefinition(); }

        /// <summary>The first font in the chain that has <paramref name="c"/> (the one UI Toolkit draws it with), or null.</summary>
        static FontAsset Resolve(FontAsset root, char c)
        {
            foreach (var f in Chain(root)) if (f.characterLookupTable != null && f.characterLookupTable.ContainsKey(c)) return f;
            return null;
        }

        static string Show(char c) => "'" + c + "' U+" + ((int)c).ToString("X4");

        static void AssertChain(FontAsset root, string chars, string what)
        {
            Prepare(root);
            var missing = new StringBuilder();
            foreach (char c in chars)
            {
                if (c < ' ' || c == '﻿' || char.IsSurrogate(c) || c == ' ') continue;
                if (!root.HasCharacter(c, true)) missing.Append(Show(c)).Append(' ');
            }
            Assert.AreEqual(string.Empty, missing.ToString(), what + " (" + root.name + " chain) has no glyph for");
        }

        [Test] public void EveryCharacterInEveryTable_IsInItsFontChain()
        {
            var t = Table();
            string dir = Path.Combine(Application.dataPath, "StreamingAssets", "Localization");
            int tables = 0;
            foreach (string file in Directory.GetFiles(dir, "*.csv"))
            {
                string code = Path.GetFileNameWithoutExtension(file);
                Assert.IsTrue(Languages.TryGet(code, out var info), code + ".csv is not a known language");
                LanguageFonts.ApplyTo(t, info.Fonts);
                string text = File.ReadAllText(file, Encoding.UTF8);
                AssertChain(t.titleBase, text, code + ".csv");
                AssertChain(t.bodyBase, text, code + ".csv");
                tables++;
            }
            Assert.GreaterOrEqual(tables, 2, "en and qps at least");
        }

        [Test] public void CoverageStrings_ResolveInBothChains_WhenTheirScriptIsCurrent()
        {
            var t = Table();
            foreach (var set in Scripts)
            {
                string chars = LocalizationTools.CoverageFor(set);
                Assert.IsNotEmpty(chars, set.ToString());
                LanguageFonts.ApplyTo(t, set);
                AssertChain(t.titleBase, chars, set + " coverage");
                AssertChain(t.bodyBase, chars, set + " coverage");
            }
        }

        [Test] public void EveryNativeName_ResolvesThroughTheBodyChain_InEveryLanguage()
        {
            var t = Table();
            // The Options Language row draws every name in the body font, whatever language is current.
            foreach (var current in new[] { FontSet.Latin, FontSet.LatinExtended, FontSet.Cyrillic, FontSet.SimplifiedChinese, FontSet.Japanese, FontSet.Korean })
            {
                LanguageFonts.ApplyTo(t, current);
                foreach (var lang in Languages.All) AssertChain(t.bodyBase, lang.NativeName, "native name of " + lang.Code + " while " + current + " is current");
            }
        }

        [Test] public void FallbackAtlases_AreStatic()
        {
            var t = Table();
            int checkedAssets = 0;
            var seen = new HashSet<FontAsset>();
            foreach (var slot in t.slots)
            {
                foreach (var fa in new[] { slot.title, slot.body })
                {
                    if (fa == null || !seen.Add(fa)) continue;
                    Assert.AreEqual(AtlasPopulationMode.Static, fa.atlasPopulationMode, fa.name + " must be a static atlas");
                    Assert.GreaterOrEqual(fa.atlasTextures.Length, 1, fa.name);
                    int want = slot.set == FontSet.SimplifiedChinese || slot.set == FontSet.Japanese || slot.set == FontSet.Korean ? 2048 : 1024;
                    foreach (var tex in fa.atlasTextures)
                    {
                        Assert.IsNotNull(tex, fa.name);
                        Assert.AreEqual(want, tex.width, fa.name + " atlas width");
                        Assert.AreEqual(want, tex.height, fa.name + " atlas height");
                    }
                    fa.ReadFontAssetDefinition();
                    Assert.Greater(fa.characterTable.Count, 20, fa.name + " has baked characters");
                    checkedAssets++;
                }
            }
            Assert.AreEqual(8, checkedAssets, "eight fallback font assets");
        }

        [Test] public void BaseFonts_ListEveryScriptsFallback_InTheFixedOrder_WhenLatinIsCurrent()
        {
            var t = Table();
            LanguageFonts.ApplyTo(t, FontSet.Latin);
            var title = t.titleBase.fallbackFontAssetTable;
            var body = t.bodyBase.fallbackFontAssetTable;
            Assert.AreEqual(4, title.Count, "Rubik Wet Paint (two scripts, listed once), Zhi Mang Xing, Reggae One, Gugi");
            Assert.AreEqual(4, body.Count, "EB Garamond (listed once), ZCOOL XiaoWei, Zen Old Mincho, Nanum Myeongjo");
            Assert.AreEqual(t.SlotFor(FontSet.LatinExtended).title, title[0]);
            Assert.AreEqual(t.SlotFor(FontSet.LatinExtended).body, body[0]);
            Assert.Less(title.IndexOf(t.SlotFor(FontSet.SimplifiedChinese).title), title.IndexOf(t.SlotFor(FontSet.Japanese).title));
            Assert.Less(body.IndexOf(t.SlotFor(FontSet.SimplifiedChinese).body), body.IndexOf(t.SlotFor(FontSet.Japanese).body));
        }

        // 夜 and 新 are in both the Chinese and the Japanese sample: whichever script is current must draw them.
        [Test] public void SharedHan_DrawsInTheCurrentLanguagesFont()
        {
            var t = Table();
            var zh = t.SlotFor(FontSet.SimplifiedChinese);
            var ja = t.SlotFor(FontSet.Japanese);
            foreach (char c in "夜新")
            {
                LanguageFonts.ApplyTo(t, FontSet.Japanese);
                Prepare(t.titleBase); Prepare(t.bodyBase);
                Assert.AreSame(ja.title, Resolve(t.titleBase, c), "title " + Show(c) + " in Japanese");
                Assert.AreSame(ja.body, Resolve(t.bodyBase, c), "body " + Show(c) + " in Japanese");

                LanguageFonts.ApplyTo(t, FontSet.SimplifiedChinese);
                Assert.AreSame(zh.title, Resolve(t.titleBase, c), "title " + Show(c) + " in Chinese");
                Assert.AreSame(zh.body, Resolve(t.bodyBase, c), "body " + Show(c) + " in Chinese");
            }
            LanguageFonts.ApplyTo(t, FontSet.Korean);
            Assert.AreSame(t.SlotFor(FontSet.Korean).body, Resolve(t.bodyBase, '한'), "Hangul");
            LanguageFonts.ApplyTo(t, FontSet.Cyrillic);
            Assert.AreSame(t.SlotFor(FontSet.Cyrillic).body, Resolve(t.bodyBase, 'Я'), "Cyrillic body");
            Assert.AreSame(t.SlotFor(FontSet.Cyrillic).title, Resolve(t.titleBase, 'Я'), "Cyrillic title");
        }

        [Test] public void ImguiBodyFont_ExistsForTheScriptsTheDefaultCannotDraw()
        {
            foreach (var set in new[] { FontSet.Cyrillic, FontSet.SimplifiedChinese, FontSet.Japanese, FontSet.Korean })
            {
                var f = GreyboxHud.BodyFontFor(set);
                Assert.IsNotNull(f, set.ToString());
                foreach (char c in LocalizationTools.CoverageFor(set))
                    if (c > ' ') Assert.IsTrue(f.HasCharacter(c), f.name + " lacks " + Show(c));
            }
            Assert.IsNull(GreyboxHud.BodyFontFor(FontSet.Latin), "Latin keeps IMGUI's default font");
        }
    }
}
