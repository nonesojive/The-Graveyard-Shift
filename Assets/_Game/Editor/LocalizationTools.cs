using System.Collections.Generic;
using System.IO;
using System.Text;
using GraveyardShift.Core.Localization;
using GraveyardShift.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.TextCore.Text;

namespace GraveyardShift.EditorTools
{
    /// <summary>
    /// Localization tooling. Batch: <c>-executeMethod GraveyardShift.EditorTools.LocalizationTools.BuildPseudo -quit</c>
    /// and <c>...LocalizationTools.BakeLanguageFonts -quit</c>.
    /// </summary>
    public static class LocalizationTools
    {
        const string Folder = "Assets/StreamingAssets/Localization";

        [MenuItem("Graveyard Shift/Localization/Build Pseudo Language")]
        public static void BuildPseudo()
        {
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", Folder));
            string enPath = Path.Combine(dir, Languages.English + ".csv");
            var en = LocTable.Parse(File.ReadAllText(enPath, Encoding.UTF8), out var problems);
            foreach (string p in problems) Debug.LogWarning("en.csv: " + p);
            string outPath = Path.Combine(dir, Languages.Pseudo + ".csv");
            File.WriteAllText(outPath, PseudoLoc.MakeTable(en), new UTF8Encoding(false));
            AssetDatabase.Refresh();
            Debug.Log("Wrote " + outPath + " (" + en.Count + " keys)");
        }

        // ---------------------------------------------------------------------------------------------------------
        // Language fonts (Task 10). Each script the base fonts (Creepster, IM Fell English) cannot draw gets a themed
        // static font asset per role (title, body), listed as fallbacks of the base asset. Owner's picks, 2026-12-02.
        // ---------------------------------------------------------------------------------------------------------

        const string FontRoot = "Assets/_Game/Art/Fonts";
        public const string TablePath = "Assets/_Game/Resources/LanguageFonts.asset";

        /// <summary>One TTF baked to one static atlas, serving the listed scripts.</summary>
        sealed class FontUnit
        {
            public string Family, Ttf;
            public int Atlas;
            public FontSet[] Sets;
            public string TtfPath => FontRoot + "/" + Family + "/" + Ttf;
            public string AssetPath => FontRoot + "/" + Family + "/FA_" + Family + ".asset";
        }

        static FontUnit U(string family, string ttf, int atlas, params FontSet[] sets) => new FontUnit { Family = family, Ttf = ttf, Atlas = atlas, Sets = sets };

        static readonly FontUnit RubikWetPaint = U("RubikWetPaint", "RubikWetPaint-Regular.ttf", 1024, FontSet.LatinExtended, FontSet.Cyrillic);
        static readonly FontUnit EbGaramond = U("EBGaramond", "EBGaramond-Variable.ttf", 1024, FontSet.Latin, FontSet.LatinExtended, FontSet.Cyrillic);
        static readonly FontUnit ZhiMangXing = U("ZhiMangXing", "ZhiMangXing-Regular.ttf", 2048, FontSet.SimplifiedChinese);
        static readonly FontUnit ZcoolXiaoWei = U("ZCOOLXiaoWei", "ZCOOLXiaoWei-Regular.ttf", 2048, FontSet.SimplifiedChinese);
        static readonly FontUnit ReggaeOne = U("ReggaeOne", "ReggaeOne-Regular.ttf", 2048, FontSet.Japanese);
        static readonly FontUnit ZenOldMincho = U("ZenOldMincho", "ZenOldMincho-Regular.ttf", 2048, FontSet.Japanese);
        static readonly FontUnit Gugi = U("Gugi", "Gugi-Regular.ttf", 2048, FontSet.Korean);
        static readonly FontUnit NanumMyeongjo = U("NanumMyeongjo", "NanumMyeongjo-Regular.ttf", 2048, FontSet.Korean);

        /// <summary>The fallback order (also the order of <see cref="LanguageFontTable.slots"/>): title unit, body unit (null: the base body font draws it).</summary>
        static readonly (FontSet set, FontUnit title, FontUnit body)[] Plan =
        {
            (FontSet.LatinExtended, RubikWetPaint, EbGaramond), // IM Fell has no Polish letters or the pseudo-language's accents: EB Garamond draws them
            (FontSet.Cyrillic, RubikWetPaint, EbGaramond),
            (FontSet.SimplifiedChinese, ZhiMangXing, ZcoolXiaoWei),
            (FontSet.Japanese, ReggaeOne, ZenOldMincho),
            (FontSet.Korean, Gugi, NanumMyeongjo),
        };

        /// <summary>
        /// Characters that must draw in <paramref name="set"/>'s script besides what its languages' tables hold: a
        /// representative menu/HUD sample (machine-drafted, not a translation) so the atlases are useful before real
        /// translations arrive. Ruling N: kept in code, never as a CSV in StreamingAssets (a CSV there makes the language
        /// choosable).
        /// </summary>
        public static string CoverageFor(FontSet set)
        {
            switch (set)
            {
                case FontSet.LatinExtended:
                    return "ĄĆĘŁŃÓŚŹŻąćęłńóśźż Zażółć gęślą jaźń";
                case FontSet.Cyrillic:
                    return "АБВГДЕЁЖЗИЙКЛМНОПРСТУФХЦЧШЩЪЫЬЭЮЯ абвгдеёжзийклмнопрстуфхцчшщъыьэюя";
                case FontSet.SimplifiedChinese:
                    return "墓园夜班 新的班次 继续 设置 爬上楼梯，开始你的下一个夜班。";
                case FontSet.Japanese:
                    return "墓場の夜勤 新しいシフト 続ける 設定 階段を上って、次のシフトを始めよう。" + Kana();
                case FontSet.Korean:
                    return "묘지 야간 근무 새 근무 계속하기 설정 계단을 올라 다음 근무를 시작하세요.";
                default:
                    return string.Empty;
            }
        }

        static string Kana()
        {
            var sb = new StringBuilder();
            for (char c = 'ぁ'; c <= 'ゔ'; c++) sb.Append(c); // hiragana
            for (char c = 'ァ'; c <= 'ヺ'; c++) sb.Append(c); // katakana
            sb.Append("ー");
            return sb.ToString();
        }

        /// <summary>The characters a font serving <paramref name="sets"/> is baked with: ASCII, the sets' shipped tables, their native names (Ruling K) and the coverage strings.</summary>
        public static string CharactersFor(params FontSet[] sets)
        {
            var seen = new SortedSet<char>();
            for (char c = ' '; c <= '~'; c++) seen.Add(c);
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", Folder));
            foreach (var set in sets)
            {
                foreach (var lang in Languages.All)
                {
                    if (lang.Fonts != set) continue;
                    Collect(seen, lang.NativeName);
                    string csv = Path.Combine(dir, lang.Code + ".csv");
                    if (File.Exists(csv)) Collect(seen, File.ReadAllText(csv, Encoding.UTF8));
                }
                Collect(seen, CoverageFor(set));
            }
            var sb = new StringBuilder();
            foreach (char c in seen) sb.Append(c);
            return sb.ToString();
        }

        /// <summary>
        /// Makes (or tops up) the eight static font assets, lists them as fallbacks of FA_Creepster and FA_IMFellEnglish and
        /// writes <see cref="TablePath"/>. Idempotent: an asset that already has every character, and a fallback list that
        /// is already right, are left untouched (no rewrite, no diff). Also run by the Title scene build and
        /// <i>Art/Bake Menu Fonts</i>. Batch: <c>-executeMethod GraveyardShift.EditorTools.LocalizationTools.BakeLanguageFonts -quit</c>.
        /// </summary>
        [MenuItem("Graveyard Shift/Localization/Bake Language Fonts")]
        public static void BakeLanguageFonts()
        {
            TitleSetup.BakeBaseFonts(); // the base assets exist and are static before anything hangs off them
            var titleBase = AssetDatabase.LoadAssetAtPath<FontAsset>(TitleSetup.CreepsterAsset);
            var bodyBase = AssetDatabase.LoadAssetAtPath<FontAsset>(TitleSetup.FellAsset);
            if (titleBase == null || bodyBase == null) { Debug.LogError("[Fonts] the base font assets are missing"); return; }

            // The Options Language row draws every native name in the body font: the Latin ones (ç, ñ, ê) need the base atlas.
            var latinNames = new SortedSet<char>();
            foreach (var lang in Languages.All)
                if (lang.Fonts == FontSet.Latin || lang.Fonts == FontSet.LatinExtended) Collect(latinNames, lang.NativeName);
            EnsureCharacters(bodyBase, string.Join(string.Empty, latinNames));

            var made = new Dictionary<FontUnit, FontAsset>();
            foreach (var step in Plan)
            {
                foreach (var unit in new[] { step.title, step.body })
                    if (unit != null && !made.ContainsKey(unit)) made[unit] = EnsureUnit(unit);
            }

            var table = AssetDatabase.LoadAssetAtPath<LanguageFontTable>(TablePath);
            bool create = table == null;
            if (create) table = ScriptableObject.CreateInstance<LanguageFontTable>();
            table.titleBase = titleBase;
            table.bodyBase = bodyBase;
            table.slots = new LanguageFontTable.Slot[Plan.Length];
            for (int i = 0; i < Plan.Length; i++)
            {
                var step = Plan[i];
                table.slots[i] = new LanguageFontTable.Slot
                {
                    set = step.set,
                    title = step.title != null ? made[step.title] : null,
                    body = step.body != null ? made[step.body] : null,
                    imguiBody = step.body != null ? AssetDatabase.LoadAssetAtPath<Font>(step.body.TtfPath) : null,
                };
            }
            if (create) AssetDatabase.CreateAsset(table, TablePath);
            EditorUtility.SetDirty(table);

            SetFallbacks(table, titleBase, bodyBase);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            LogSizes(made);
        }

        static void SetFallbacks(LanguageFontTable table, FontAsset titleBase, FontAsset bodyBase)
        {
            var before = new List<FontAsset>[] { new List<FontAsset>(titleBase.fallbackFontAssetTable ?? new List<FontAsset>()), new List<FontAsset>(bodyBase.fallbackFontAssetTable ?? new List<FontAsset>()) };
            LanguageFonts.ApplyTo(table, FontSet.Latin); // the saved order is the fixed one; the game re-orders it in memory per language
            if (!before[0].SequenceEqualRef(titleBase.fallbackFontAssetTable)) EditorUtility.SetDirty(titleBase);
            if (!before[1].SequenceEqualRef(bodyBase.fallbackFontAssetTable)) EditorUtility.SetDirty(bodyBase);
        }

        static bool SequenceEqualRef(this List<FontAsset> a, List<FontAsset> b)
        {
            if (b == null || a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++) if (!ReferenceEquals(a[i], b[i])) return false;
            return true;
        }

        static FontAsset EnsureUnit(FontUnit unit)
        {
            var fa = AssetDatabase.LoadAssetAtPath<FontAsset>(unit.AssetPath);
            if (fa == null)
            {
                var font = AssetDatabase.LoadAssetAtPath<Font>(unit.TtfPath);
                if (font == null) { Debug.LogError("[Fonts] no font at " + unit.TtfPath); return null; }
                fa = FontAsset.CreateFontAsset(font, 90, 9, GlyphRenderMode.SDFAA, unit.Atlas, unit.Atlas, AtlasPopulationMode.Dynamic, true);
                if (fa == null) { Debug.LogError("[Fonts] could not make a font asset from " + unit.TtfPath); return null; }
                fa.name = "FA_" + unit.Family;
                AssetDatabase.CreateAsset(fa, unit.AssetPath);
                if (fa.material != null) { fa.material.name = fa.name + " Material"; AssetDatabase.AddObjectToAsset(fa.material, fa); }
                AssetDatabase.SaveAssets();
            }
            EnsureCharacters(fa, CharactersFor(unit.Sets));
            return fa;
        }

        /// <summary>Adds the characters the static asset lacks (dynamic while adding, static again after), keeps every new atlas page inside the asset. False if nothing needed adding.</summary>
        static bool EnsureCharacters(FontAsset fa, string chars)
        {
            fa.ReadFontAssetDefinition();
            var want = new StringBuilder();
            foreach (char c in chars) if (!fa.characterLookupTable.ContainsKey(c)) want.Append(c);
            if (want.Length == 0 && fa.atlasPopulationMode == AtlasPopulationMode.Static) return false;
            if (want.Length > 0)
            {
                fa.atlasPopulationMode = AtlasPopulationMode.Dynamic;
                fa.TryAddCharacters(want.ToString(), out string missing);
                if (!string.IsNullOrEmpty(missing)) Debug.LogWarning("[Fonts] " + fa.name + " has no glyph for: " + missing);
            }
            fa.atlasPopulationMode = AtlasPopulationMode.Static;
            foreach (var tex in fa.atlasTextures)
            {
                if (tex == null) continue;
                if (string.IsNullOrEmpty(AssetDatabase.GetAssetPath(tex)))
                {
                    tex.name = fa.name + " Atlas" + (fa.atlasTextures.Length > 1 ? " " + System.Array.IndexOf(fa.atlasTextures, tex) : string.Empty);
                    AssetDatabase.AddObjectToAsset(tex, fa);
                }
                EditorUtility.SetDirty(tex);
            }
            if (fa.material != null) EditorUtility.SetDirty(fa.material);
            EditorUtility.SetDirty(fa);
            AssetDatabase.SaveAssets();
            return true;
        }

        static void LogSizes(Dictionary<FontUnit, FontAsset> made)
        {
            foreach (var kv in made)
            {
                string path = kv.Key.AssetPath;
                long bytes = File.Exists(path) ? new FileInfo(path).Length : 0;
                var fa = kv.Value;
                Debug.Log($"[Fonts] {fa.name}: {fa.characterTable.Count} characters, {fa.atlasTextures.Length} atlas page(s) of {kv.Key.Atlas} px, {bytes / 1024} KB on disk, source {new FileInfo(kv.Key.TtfPath).Length / 1024} KB");
            }
        }

        static void Collect(ISet<char> into, string text)
        {
            foreach (char c in text)
                if (c >= ' ' && c != '\u007F' && c != '﻿' && c != ' ' && !char.IsSurrogate(c)) into.Add(c);
        }
    }
}
