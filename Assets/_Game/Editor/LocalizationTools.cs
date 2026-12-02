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
        // static font asset per role (title, body). The base assets serialize no fallbacks: Resources/ScriptFonts/<set>.asset
        // holds one script's fonts and LanguageFonts attaches them at run time, on demand. Owner's picks, 2026-12-02.
        // ---------------------------------------------------------------------------------------------------------

        const string FontRoot = "Assets/_Game/Art/Fonts";
        public const string TablePath = "Assets/_Game/Resources/LanguageFonts.asset";
        public const string ScriptFolder = "Assets/_Game/Resources/ScriptFonts";
        const int MaxAtlas = 2048;

        /// <summary>One TTF baked to one static atlas, serving the listed scripts.</summary>
        sealed class FontUnit
        {
            public string Family, Ttf;
            public int Point;
            public FontSet[] Sets;
            public string TtfPath => FontRoot + "/" + Family + "/" + Ttf;
            public string AssetPath => FontRoot + "/" + Family + "/FA_" + Family + ".asset";
            public string AssetName => "FA_" + Family;
        }

        static FontUnit U(string family, string ttf, int point, params FontSet[] sets) => new FontUnit { Family = family, Ttf = ttf, Point = point, Sets = sets };

        // Latin-script faces sample at the base fonts' 90. The CJK faces at 64: their glyphs are big and many, and the
        // atlas is sized to what is baked, so a smaller sample keeps the pages small (the SDF still looks sharp at the
        // 20-58 px the menus draw).
        static readonly FontUnit RubikWetPaint = U("RubikWetPaint", "RubikWetPaint-Regular.ttf", 90, FontSet.LatinExtended, FontSet.Cyrillic);
        static readonly FontUnit EbGaramond = U("EBGaramond", "EBGaramond-Variable.ttf", 90, FontSet.Cyrillic);
        static readonly FontUnit ZhiMangXing = U("ZhiMangXing", "ZhiMangXing-Regular.ttf", 64, FontSet.SimplifiedChinese);
        static readonly FontUnit ZcoolXiaoWei = U("ZCOOLXiaoWei", "ZCOOLXiaoWei-Regular.ttf", 64, FontSet.SimplifiedChinese);
        static readonly FontUnit ReggaeOne = U("ReggaeOne", "ReggaeOne-Regular.ttf", 64, FontSet.Japanese);
        static readonly FontUnit ZenOldMincho = U("ZenOldMincho", "ZenOldMincho-Regular.ttf", 64, FontSet.Japanese);
        static readonly FontUnit Gugi = U("Gugi", "Gugi-Regular.ttf", 64, FontSet.Korean);
        static readonly FontUnit NanumMyeongjo = U("NanumMyeongjo", "NanumMyeongjo-Regular.ttf", 64, FontSet.Korean);

        /// <summary>Title unit and body unit per script (null: the base font draws it; Polish body is IM Fell's own).</summary>
        static readonly (FontSet set, FontUnit title, FontUnit body)[] Plan =
        {
            (FontSet.LatinExtended, RubikWetPaint, null),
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

        /// <summary>
        /// The characters a fallback font serving <paramref name="sets"/> is baked with: the sets' shipped tables, their
        /// native names (Ruling K) and the coverage strings. ASCII is left out: the base fonts draw it, so a fallback
        /// atlas would never be asked for it.
        /// </summary>
        public static string CharactersFor(params FontSet[] sets)
        {
            var seen = new SortedSet<char>();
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
            seen.RemoveWhere(c => c <= '~');
            var sb = new StringBuilder();
            foreach (char c in seen) sb.Append(c);
            return sb.ToString();
        }

        /// <summary>What IM Fell's own atlas needs beyond the menu characters: Polish and the Latin languages' native names.</summary>
        static string BodyExtras()
        {
            var set = new SortedSet<char>();
            Collect(set, CoverageFor(FontSet.LatinExtended));
            foreach (var lang in Languages.All)
                if (lang.Fonts == FontSet.Latin || lang.Fonts == FontSet.LatinExtended) Collect(set, lang.NativeName);
            return string.Join(string.Empty, set);
        }

        /// <summary>
        /// Makes (or tops up) the eight static font assets sized to their characters, the five per-script asset files and
        /// the small table, and puts IM Fell's Polish letters into its own atlas. The base assets keep no fallbacks.
        /// Idempotent: an asset that already holds exactly what a fresh bake would is left untouched (no rewrite, no diff).
        /// Also run by the Title scene build and <i>Art/Bake Menu Fonts</i>. Batch:
        /// <c>-executeMethod GraveyardShift.EditorTools.LocalizationTools.BakeLanguageFonts -quit</c>.
        /// </summary>
        [MenuItem("Graveyard Shift/Localization/Bake Language Fonts")]
        public static void BakeLanguageFonts()
        {
            TitleSetup.BakeBaseFonts(); // the base assets exist and are static before anything else
            var titleBase = AssetDatabase.LoadAssetAtPath<FontAsset>(TitleSetup.CreepsterAsset);
            var bodyBase = AssetDatabase.LoadAssetAtPath<FontAsset>(TitleSetup.FellAsset);
            if (titleBase == null || bodyBase == null) { Debug.LogError("[Fonts] the base font assets are missing"); return; }

            // IM Fell's TTF has the Polish letters; only its static atlas lacked them. Creepster has none (Rubik Wet Paint draws Polish titles).
            EnsureCharacters(bodyBase, BodyExtras());

            var made = new Dictionary<FontUnit, FontAsset>();
            foreach (var step in Plan)
                foreach (var unit in new[] { step.title, step.body })
                    if (unit != null && !made.ContainsKey(unit)) made[unit] = EnsureUnit(unit);

            // The small always-loaded table.
            var table = AssetDatabase.LoadAssetAtPath<LanguageFontTable>(TablePath);
            bool create = table == null;
            if (create) table = ScriptableObject.CreateInstance<LanguageFontTable>();
            table.titleBase = titleBase;
            table.bodyBase = bodyBase;
            if (create) AssetDatabase.CreateAsset(table, TablePath);
            EditorUtility.SetDirty(table);

            // One asset per script, loaded on demand (and left out of the WebGL builds).
            if (!AssetDatabase.IsValidFolder(ScriptFolder)) AssetDatabase.CreateFolder("Assets/_Game/Resources", "ScriptFonts");
            foreach (var step in Plan)
            {
                string path = ScriptFolder + "/" + step.set + ".asset";
                var sf = AssetDatabase.LoadAssetAtPath<ScriptFonts>(path);
                bool fresh = sf == null;
                if (fresh) sf = ScriptableObject.CreateInstance<ScriptFonts>();
                sf.set = step.set;
                sf.title = step.title != null ? made[step.title] : null;
                sf.body = step.body != null ? made[step.body] : null;
                sf.imguiBody = step.body != null ? AssetDatabase.LoadAssetAtPath<Font>(step.body.TtfPath) : null;
                if (fresh) AssetDatabase.CreateAsset(sf, path);
                EditorUtility.SetDirty(sf);
            }

            // The base assets serialize no fallbacks.
            foreach (var b in new[] { titleBase, bodyBase })
                if (b.fallbackFontAssetTable != null && b.fallbackFontAssetTable.Count > 0) { b.fallbackFontAssetTable.Clear(); EditorUtility.SetDirty(b); }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            LogSizes(made);
        }

        /// <summary>A trial bake of <paramref name="chars"/> into a dynamic asset at atlas size <paramref name="size"/>.</summary>
        static FontAsset Trial(Font font, int point, string chars, int size, out string missing)
        {
            var fa = FontAsset.CreateFontAsset(font, point, 9, GlyphRenderMode.SDFAA, size, size, AtlasPopulationMode.Dynamic, true);
            missing = string.Empty;
            if (fa != null && chars.Length > 0) fa.TryAddCharacters(chars, out missing);
            return fa;
        }

        static void Discard(FontAsset fa)
        {
            if (fa == null) return;
            foreach (var tex in fa.atlasTextures) if (tex != null) Object.DestroyImmediate(tex);
            if (fa.material != null) Object.DestroyImmediate(fa.material);
            Object.DestroyImmediate(fa);
        }

        /// <summary>The smallest power-of-two atlas (256 up, at most 2048) that holds the characters on one page; more pages only past 2048.</summary>
        static FontAsset Fit(Font font, int point, string chars, out int size, out string missing)
        {
            size = 256;
            while (true)
            {
                var fa = Trial(font, point, chars, size, out missing);
                if (fa == null) return null;
                if (fa.atlasTextures.Length == 1 || size >= MaxAtlas) return fa;
                Discard(fa);
                size *= 2;
            }
        }

        static FontUnit UnitFor(FontAsset fa)
        {
            foreach (var step in Plan)
                foreach (var u in new[] { step.title, step.body })
                    if (u != null && u.AssetName == fa.name) return u;
            return null;
        }

        /// <summary>The atlas size a fresh bake of <paramref name="fa"/> would pick (the smallest that holds its characters). For tests.</summary>
        public static int FitSizeFor(FontAsset fa)
        {
            var u = UnitFor(fa);
            if (u == null) return 0;
            var font = AssetDatabase.LoadAssetAtPath<Font>(u.TtfPath);
            var trial = Fit(font, u.Point, CharactersFor(u.Sets), out int size, out _);
            Discard(trial);
            return size;
        }

        static FontAsset EnsureUnit(FontUnit unit)
        {
            var font = AssetDatabase.LoadAssetAtPath<Font>(unit.TtfPath);
            if (font == null) { Debug.LogError("[Fonts] no font at " + unit.TtfPath); return null; }
            string chars = CharactersFor(unit.Sets);
            var trial = Fit(font, unit.Point, chars, out int size, out string missing);
            if (trial == null) { Debug.LogError("[Fonts] could not make a font asset from " + unit.TtfPath); return null; }
            if (!string.IsNullOrEmpty(missing)) Debug.LogWarning("[Fonts] " + unit.AssetName + " has no glyph for: " + missing);

            var existing = AssetDatabase.LoadAssetAtPath<FontAsset>(unit.AssetPath);
            if (existing != null && SameAs(existing, trial, size)) { Discard(trial); return existing; }
            if (existing != null) AssetDatabase.DeleteAsset(unit.AssetPath); // a bigger set (new translations) or a different size: bake again

            trial.name = unit.AssetName;
            trial.atlasPopulationMode = AtlasPopulationMode.Static;
            for (int i = 0; i < trial.atlasTextures.Length; i++)
            {
                var tex = trial.atlasTextures[i];
                tex.name = unit.AssetName + " Atlas" + (trial.atlasTextures.Length > 1 ? " " + i : string.Empty);
                tex.Apply(false, true); // no CPU copy in the build: a static atlas is only ever read by the GPU
            }
            AssetDatabase.CreateAsset(trial, unit.AssetPath);
            foreach (var tex in trial.atlasTextures) AssetDatabase.AddObjectToAsset(tex, trial);
            if (trial.material != null) { trial.material.name = unit.AssetName + " Material"; AssetDatabase.AddObjectToAsset(trial.material, trial); }
            EditorUtility.SetDirty(trial);
            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(unit.AssetPath);
            return AssetDatabase.LoadAssetAtPath<FontAsset>(unit.AssetPath);
        }

        /// <summary>True when the saved asset is what <paramref name="trial"/> would be: static, same size and page count, non-readable, same characters.</summary>
        static bool SameAs(FontAsset saved, FontAsset trial, int size)
        {
            if (saved.atlasPopulationMode != AtlasPopulationMode.Static) return false;
            if (saved.atlasTextures == null || saved.atlasTextures.Length != trial.atlasTextures.Length) return false;
            foreach (var tex in saved.atlasTextures) if (tex == null || tex.width != size || tex.isReadable) return false;
            saved.ReadFontAssetDefinition();
            if (saved.characterTable.Count != trial.characterTable.Count) return false;
            foreach (var ch in trial.characterTable) if (!saved.characterLookupTable.ContainsKey(ch.unicode)) return false;
            return true;
        }

        /// <summary>Adds the characters the (base) asset lacks: dynamic while adding, static again after, every new atlas page kept inside the asset.</summary>
        static bool EnsureCharacters(FontAsset fa, string chars)
        {
            fa.ReadFontAssetDefinition();
            var want = new StringBuilder();
            foreach (char c in chars) if (!fa.characterLookupTable.ContainsKey(c)) want.Append(c);
            if (want.Length == 0) return false;
            fa.atlasPopulationMode = AtlasPopulationMode.Dynamic;
            fa.TryAddCharacters(want.ToString(), out string missing);
            if (!string.IsNullOrEmpty(missing)) Debug.LogWarning("[Fonts] " + fa.name + " has no glyph for: " + missing);
            fa.atlasPopulationMode = AtlasPopulationMode.Static;
            foreach (var tex in fa.atlasTextures)
            {
                if (tex == null) continue;
                if (string.IsNullOrEmpty(AssetDatabase.GetAssetPath(tex)))
                {
                    tex.name = fa.name + " Atlas " + System.Array.IndexOf(fa.atlasTextures, tex);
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
                var fa = kv.Value;
                if (fa == null) continue;
                long bytes = File.Exists(kv.Key.AssetPath) ? new FileInfo(kv.Key.AssetPath).Length : 0;
                var t0 = fa.atlasTextures[0];
                Debug.Log($"[Fonts] {fa.name}: {fa.characterTable.Count} characters, {fa.atlasTextures.Length} page(s) of {t0.width} px, readable={t0.isReadable}, {bytes / 1024} KB on disk, TTF {new FileInfo(kv.Key.TtfPath).Length / 1024} KB");
            }
        }

        static void Collect(ISet<char> into, string text)
        {
            foreach (char c in text)
                if (c >= ' ' && c != '\u007F' && c != '﻿' && c != ' ' && !char.IsSurrogate(c)) into.Add(c);
        }
    }
}
