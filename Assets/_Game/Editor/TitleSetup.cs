using System.Collections.Generic;
using System.IO;
using System.Linq;
using GraveyardShift.Gameplay.Settings;
using GraveyardShift.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace GraveyardShift.EditorTools
{
    /// <summary>
    /// The title scene (title/save/options Task 6). Menu <i>Graveyard Shift/Build Title Scene</i>, also run at the end of
    /// <see cref="GreyboxSetup.BuildGreyboxScene"/>; batch <c>-executeMethod GraveyardShift.EditorTools.TitleSetup.BuildTitleScene -quit</c>.
    /// It (re)builds <c>Scenes/Title.unity</c>: a black camera that draws nothing, the <see cref="TitleScreen"/> on its own
    /// <see cref="UIDocument"/> (the tree's panel settings and theme) and a <see cref="SettingsApplier"/>, and sets the build
    /// scenes to Title first, then Graveyard. It also makes the two font assets (static SDF atlases, from the OFL TTFs in
    /// <c>Art/Fonts</c>) and sets the painted still's importer (sRGB, no mips, clamp).
    /// </summary>
    public static class TitleSetup
    {
        public const string ScenePath = "Assets/_Game/Scenes/Title.unity";
        public const string GraveyardPath = "Assets/_Game/Scenes/Graveyard.unity";
        const string FontFolder = "Assets/_Game/Art/Fonts";
        public const string CreepsterTtf = FontFolder + "/Creepster-Regular.ttf";
        public const string FellTtf = FontFolder + "/IMFellEnglish-Regular.ttf";
        public const string CreepsterAsset = FontFolder + "/FA_Creepster.asset";
        public const string FellAsset = FontFolder + "/FA_IMFellEnglish.asset";
        public const string StillPath = "Assets/_Game/Art/Textures/UI/T_TitleStill.png";
        const string PanelPath = "Assets/_Game/Data/UI/PS_UpgradeTree.asset";
        const string InputActionsPath = "Assets/InputSystem_Actions.inputactions";

        [MenuItem("Graveyard Shift/Build Title Scene", priority = 2)]
        public static void BuildTitleScene() => Build(true);

        /// <summary>Builds and saves the Title scene; <paramref name="reopen"/> opens the scene that was open before again.</summary>
        public static void Build(bool reopen)
        {
            string previous = SceneManager.GetActiveScene().path;
            ConfigureStill();
            var creepster = FontFor(CreepsterTtf, CreepsterAsset);
            var fell = FontFor(FellTtf, FellAsset);
            LocalizationTools.BakeLanguageFonts(); // idempotent: bakes the per-script font assets (the two assets above carry no fallbacks; LanguageFonts attaches them at run time)

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            // Load after NewScene: switching scenes unloads unreferenced assets.
            creepster = AssetDatabase.LoadAssetAtPath<FontAsset>(CreepsterAsset);
            fell = AssetDatabase.LoadAssetAtPath<FontAsset>(FellAsset);
            var still = AssetDatabase.LoadAssetAtPath<Texture2D>(StillPath);
            var panel = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelPath);
            var actions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputActionsPath);
            if (panel == null) Debug.LogError("[Title] no panel settings at " + PanelPath + " (build the greybox scene first)");

            // A camera that only clears to black: the title is all UI Toolkit (the backdrop is the still or the video).
            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            cam.cullingMask = 0;
            cam.orthographic = true;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 10f;
            var data = camGo.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = false;
            data.renderShadows = false;
            camGo.AddComponent<AudioListener>();

            var titleGo = new GameObject("Title");
            var doc = titleGo.AddComponent<UIDocument>();
            doc.panelSettings = panel;
            doc.sortingOrder = 0;
            var title = titleGo.AddComponent<TitleScreen>();
            SetRef(title, "actions", actions);
            SetRef(title, "still", still);
            SetRef(title, "titleFont", creepster);
            if (fell == null) Debug.LogError("[Title] no " + FellAsset + ": GraveyardTheme.tss's .gs-menu-font points at it");

            new GameObject("SettingsApplier").AddComponent<SettingsApplier>();

            EditorSceneManager.SaveScene(scene, ScenePath);
            EnsureBuildScenes();
            Debug.Log("[Title] Title scene built at " + ScenePath);
            if (reopen && !string.IsNullOrEmpty(previous) && previous != ScenePath && File.Exists(previous))
                EditorSceneManager.OpenScene(previous, OpenSceneMode.Single);
        }

        /// <summary>The build's scenes: Title first, then Intro, then Graveyard (and nothing else).</summary>
        public static void EnsureBuildScenes()
        {
            var list = new List<EditorBuildSettingsScene>();
            if (File.Exists(ScenePath)) list.Add(new EditorBuildSettingsScene(ScenePath, true));
            else Debug.LogError("[Title] " + ScenePath + " is missing: run Graveyard Shift/Build Title Scene");
            if (File.Exists(IntroSetup.ScenePath)) list.Add(new EditorBuildSettingsScene(IntroSetup.ScenePath, true));
            else Debug.LogError("[Title] " + IntroSetup.ScenePath + " is missing: run Graveyard Shift/Build Intro Scene");
            list.Add(new EditorBuildSettingsScene(GraveyardPath, true));
            if (EditorBuildSettings.scenes.Select(s => s.path + s.enabled).SequenceEqual(list.Select(s => s.path + s.enabled))) return;
            EditorBuildSettings.scenes = list.ToArray();
        }

        /// <summary>The painted still: a UI image, sRGB, no mips, clamped, high-quality compression, full 1920 wide.</summary>
        static void ConfigureStill()
        {
            var imp = AssetImporter.GetAtPath(StillPath) as TextureImporter;
            if (imp == null) { Debug.LogError("[Title] no still at " + StillPath); return; }
            imp.textureType = TextureImporterType.Default;
            imp.sRGBTexture = true;
            imp.mipmapEnabled = false;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.filterMode = FilterMode.Bilinear;
            imp.npotScale = TextureImporterNPOTScale.None;
            imp.maxTextureSize = 2048;
            imp.alphaSource = TextureImporterAlphaSource.None;
            imp.textureCompression = TextureImporterCompression.CompressedHQ;
            imp.SaveAndReimport();
        }

        /// <summary>
        /// Every character the title, the Esc menu, Options and the confirm dialog can show: printable ASCII plus the figures
        /// of speech the copy uses (middle dot, degree, multiplication sign, dashes, ellipsis, curly quotes). The font assets
        /// are STATIC atlases of exactly these (see <see cref="MakeStatic"/>).
        /// </summary>
        public static string MenuCharacters
        {
            get
            {
                var sb = new System.Text.StringBuilder();
                for (char c = ' '; c <= '~'; c++) sb.Append(c);
                sb.Append("·°×—–…’‘“”");
                sb.Append(GraveyardShift.Core.Localization.PseudoLoc.MappedCharacters); // the pseudo-language's accents (qps)
                return sb.ToString();
            }
        }

        /// <summary>Batch/menu entry: turns both font assets into static atlases (idempotent), leaving them compact.</summary>
        [MenuItem("Graveyard Shift/Art/Bake Menu Fonts", priority = 2)]
        public static void BakeMenuFonts()
        {
            BakeBaseFonts();
            LocalizationTools.BakeLanguageFonts(); // the per-script font assets LanguageFonts attaches to these two
        }

        /// <summary>The two base font assets only (Creepster, IM Fell English), static; <see cref="LocalizationTools.BakeLanguageFonts"/> calls this first.</summary>
        public static void BakeBaseFonts()
        {
            FontFor(CreepsterTtf, CreepsterAsset);
            FontFor(FellTtf, FellAsset);
            AssetDatabase.SaveAssets();
        }

        /// <summary>True when every <see cref="MenuCharacters"/> character is in the asset's lookup table (else it is rebaked).</summary>
        static bool HasEveryMenuCharacter(FontAsset fa)
        {
            fa.ReadFontAssetDefinition();
            foreach (char c in MenuCharacters)
                if (!fa.characterLookupTable.ContainsKey(c)) return false;
            return true;
        }

        /// <summary>
        /// Static, not dynamic (final fix wave): a dynamic font asset has its atlas written back into the asset on use (the
        /// editor does it after every Play run; 52k lines of diff each time), so a commit carried whatever glyphs the last
        /// session had drawn. A static atlas of <see cref="MenuCharacters"/> never changes in play, renders the same in the
        /// editor, Windows and WebGL (nothing is rasterised at run time, and WebGL needs no TTF in memory), and every
        /// character the menus can show is in it. A character outside the set would draw as a gap: add it to
        /// <see cref="MenuCharacters"/> and run <i>Graveyard Shift/Art/Bake Menu Fonts</i> after emptying the asset.
        /// </summary>
        static bool MakeStatic(FontAsset fa)
        {
            if (fa == null) return false;
            if (fa.atlasPopulationMode == AtlasPopulationMode.Static && fa.characterTable.Count >= 95 && HasEveryMenuCharacter(fa)) return false;
            fa.atlasPopulationMode = AtlasPopulationMode.Dynamic;
            fa.ClearFontAssetData(false);
            fa.TryAddCharacters(MenuCharacters, out string missing);
            if (!string.IsNullOrEmpty(missing)) Debug.LogWarning($"[Title] {fa.name} has no glyph for: {missing}");
            fa.atlasPopulationMode = AtlasPopulationMode.Static;
            EditorUtility.SetDirty(fa);
            foreach (var tex in fa.atlasTextures) if (tex != null) EditorUtility.SetDirty(tex);
            if (fa.material != null) EditorUtility.SetDirty(fa.material);
            AssetDatabase.SaveAssets();
            return true;
        }

        /// <summary>A static SDF font asset for a TTF, made once (its atlas and material saved inside it).</summary>
        static FontAsset FontFor(string ttfPath, string assetPath)
        {
            var existing = AssetDatabase.LoadAssetAtPath<FontAsset>(assetPath);
            if (existing != null) { MakeStatic(existing); return existing; }
            var font = AssetDatabase.LoadAssetAtPath<Font>(ttfPath);
            if (font == null) { Debug.LogError("[Title] no font at " + ttfPath); return null; }
            var fa = FontAsset.CreateFontAsset(font, 90, 9, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true);
            if (fa == null) { Debug.LogError("[Title] could not make a font asset from " + ttfPath); return null; }
            fa.name = Path.GetFileNameWithoutExtension(assetPath);
            AssetDatabase.CreateAsset(fa, assetPath);
            foreach (var tex in fa.atlasTextures)
            {
                if (tex == null) continue;
                tex.name = fa.name + " Atlas";
                AssetDatabase.AddObjectToAsset(tex, fa);
            }
            if (fa.material != null)
            {
                fa.material.name = fa.name + " Material";
                AssetDatabase.AddObjectToAsset(fa.material, fa);
            }
            EditorUtility.SetDirty(fa);
            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(assetPath);
            var made = AssetDatabase.LoadAssetAtPath<FontAsset>(assetPath);
            MakeStatic(made);
            return made;
        }

        static void SetRef(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            var p = so.FindProperty(field);
            if (p == null) { Debug.LogError($"[Title] {target.GetType().Name} has no field {field}"); return; }
            p.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
