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
    /// title and body font chains (the base font, then the current language's script fonts), the script atlases are static,
    /// non-readable and no bigger than their characters need, the base assets serialize no fallbacks, an English session
    /// attaches none, and the current script comes first (Japanese kanji draw in the Japanese font, not the Chinese one).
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

        [TearDown] public void BackToAnEnglishSession() => LanguageFonts.Apply(FontSet.Latin);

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
                if (c < ' ' || c == '\uFEFF' || char.IsSurrogate(c) || c == '\u00A0') continue;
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
                LanguageFonts.Apply(info.Fonts);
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
                LanguageFonts.Apply(set);
                AssertChain(t.titleBase, chars, set + " coverage");
                AssertChain(t.bodyBase, chars, set + " coverage");
            }
        }

        [Test] public void EveryNativeName_ResolvesThroughTheBodyChain_WhenTheLanguageRowIsPinned()
        {
            var t = Table();
            // The Options Language row draws every listed name in the body font, whatever language is current.
            foreach (var current in new[] { FontSet.Latin, FontSet.LatinExtended, FontSet.Cyrillic, FontSet.SimplifiedChinese, FontSet.Japanese, FontSet.Korean })
            {
                LanguageFonts.Apply(current, Scripts);
                foreach (var lang in Languages.All) AssertChain(t.bodyBase, lang.NativeName, "native name of " + lang.Code + " while " + current + " is current");
            }
        }

        [Test] public void PolishBody_IsImFellsOwnAtlas_NoFallbackFace()
        {
            var t = Table();
            LanguageFonts.Apply(FontSet.LatinExtended);
            t.bodyBase.ReadFontAssetDefinition();
            foreach (char c in "ĄĆĘŁŃÓŚŹŻąćęłńóśźż") Assert.IsTrue(t.bodyBase.characterLookupTable.ContainsKey(c), "IM Fell's own atlas lacks " + Show(c));
            Assert.AreEqual(0, t.bodyBase.fallbackFontAssetTable.Count, "Polish body needs no fallback");
            Assert.AreEqual(1, t.titleBase.fallbackFontAssetTable.Count, "Polish title is Rubik Wet Paint");
            Assert.AreEqual("FA_RubikWetPaint", t.titleBase.fallbackFontAssetTable[0].name);
        }

        [Test] public void ScriptAtlases_AreStatic_NonReadable_AndAsSmallAsTheirCharactersAllow()
        {
            var seen = new HashSet<FontAsset>();
            foreach (var set in Scripts)
            {
                var sf = LanguageFonts.ScriptFor(set);
                Assert.IsNotNull(sf, "no ScriptFonts asset for " + set);
                foreach (var fa in new[] { sf.title, sf.body })
                {
                    if (fa == null || !seen.Add(fa)) continue;
                    Assert.AreEqual(AtlasPopulationMode.Static, fa.atlasPopulationMode, fa.name + " must be a static atlas");
                    Assert.GreaterOrEqual(fa.atlasTextures.Length, 1, fa.name);
                    int want = LocalizationTools.FitSizeFor(fa);
                    Assert.Greater(want, 0, fa.name + " is not a baked unit");
                    Assert.IsTrue(want >= 256 && want <= 2048 && (want & (want - 1)) == 0, fa.name + " fit " + want);
                    foreach (var tex in fa.atlasTextures)
                    {
                        Assert.AreEqual(want, tex.width, fa.name + " atlas width: the smallest power of two that holds every baked character");
                        Assert.AreEqual(want, tex.height, fa.name + " atlas height");
                        Assert.IsFalse(tex.isReadable, fa.name + " keeps a CPU copy of its atlas");
                    }
                    if (want < 2048) Assert.AreEqual(1, fa.atlasTextures.Length, fa.name + " fits one page");
                    fa.ReadFontAssetDefinition();
                    Assert.Greater(fa.characterTable.Count, 20, fa.name + " has baked characters");
                }
            }
            Assert.AreEqual(8, seen.Count, "eight script font assets");
        }

        [Test] public void BaseFonts_SerializeNoFallbacks()
        {
            var t = Table();
            foreach (var fa in new[] { t.titleBase, t.bodyBase })
            {
                string yaml = File.ReadAllText(AssetDatabase.GetAssetPath(fa));
                int at = yaml.IndexOf("m_FallbackFontAssetTable:", System.StringComparison.Ordinal);
                Assert.GreaterOrEqual(at, 0, fa.name);
                string rest = yaml.Substring(at + "m_FallbackFontAssetTable:".Length, 20).TrimStart();
                StringAssert.StartsWith("[]", rest, fa.name + " lists fallbacks on disk");
            }
        }

        [Test] public void AnEnglishSession_AttachesNoScriptFallbacks()
        {
            var t = Table();
            LanguageFonts.Apply(FontSet.Latin);
            Assert.AreEqual(0, t.titleBase.fallbackFontAssetTable.Count);
            Assert.AreEqual(0, t.bodyBase.fallbackFontAssetTable.Count);
            LanguageFonts.Apply(FontSet.Latin, new[] { FontSet.Latin });
            Assert.AreEqual(0, t.bodyBase.fallbackFontAssetTable.Count, "Latin has no script fonts");
        }

        [Test] public void SwitchingToJapanese_AttachesOnlyTheJapaneseFonts_AndBackDetachesThem()
        {
            var t = Table();
            var ja = LanguageFonts.ScriptFor(FontSet.Japanese);
            LanguageFonts.Apply(FontSet.Japanese);
            CollectionAssert.AreEqual(new[] { ja.title }, t.titleBase.fallbackFontAssetTable);
            CollectionAssert.AreEqual(new[] { ja.body }, t.bodyBase.fallbackFontAssetTable);
            LanguageFonts.Apply(FontSet.Latin);
            Assert.AreEqual(0, t.titleBase.fallbackFontAssetTable.Count);
            Assert.AreEqual(0, t.bodyBase.fallbackFontAssetTable.Count);
        }

        [Test] public void ThePinnedLanguageRow_AddsOtherScriptsAfterTheCurrentOne_InTheFixedOrder()
        {
            var t = Table();
            LanguageFonts.Apply(FontSet.Korean, new[] { FontSet.Japanese, FontSet.SimplifiedChinese });
            var body = t.bodyBase.fallbackFontAssetTable;
            Assert.AreEqual(3, body.Count);
            Assert.AreEqual("FA_NanumMyeongjo", body[0].name, "current first");
            Assert.AreEqual("FA_ZCOOLXiaoWei", body[1].name);
            Assert.AreEqual("FA_ZenOldMincho", body[2].name);
        }

        // 夜 and 新 are in both the Chinese and the Japanese sample: whichever script is current must draw them.
        [Test] public void SharedHan_DrawsInTheCurrentLanguagesFont()
        {
            var t = Table();
            var zh = LanguageFonts.ScriptFor(FontSet.SimplifiedChinese);
            var ja = LanguageFonts.ScriptFor(FontSet.Japanese);
            foreach (char c in "夜新")
            {
                LanguageFonts.Apply(FontSet.Japanese, Scripts);
                Prepare(t.titleBase); Prepare(t.bodyBase);
                Assert.AreSame(ja.title, Resolve(t.titleBase, c), "title " + Show(c) + " in Japanese");
                Assert.AreSame(ja.body, Resolve(t.bodyBase, c), "body " + Show(c) + " in Japanese");

                LanguageFonts.Apply(FontSet.SimplifiedChinese, Scripts);
                Prepare(t.titleBase); Prepare(t.bodyBase);
                Assert.AreSame(zh.title, Resolve(t.titleBase, c), "title " + Show(c) + " in Chinese");
                Assert.AreSame(zh.body, Resolve(t.bodyBase, c), "body " + Show(c) + " in Chinese");
            }
            LanguageFonts.Apply(FontSet.Korean);
            Prepare(t.bodyBase);
            Assert.AreSame(LanguageFonts.ScriptFor(FontSet.Korean).body, Resolve(t.bodyBase, '한'), "Hangul");
            LanguageFonts.Apply(FontSet.Cyrillic);
            Prepare(t.titleBase); Prepare(t.bodyBase);
            Assert.AreSame(LanguageFonts.ScriptFor(FontSet.Cyrillic).body, Resolve(t.bodyBase, 'Я'), "Cyrillic body");
            Assert.AreSame(LanguageFonts.ScriptFor(FontSet.Cyrillic).title, Resolve(t.titleBase, 'Я'), "Cyrillic title");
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
            Assert.IsNull(GreyboxHud.BodyFontFor(FontSet.LatinExtended), "Polish IMGUI text uses the default font");
        }
    }
}
