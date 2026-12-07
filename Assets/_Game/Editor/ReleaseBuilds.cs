using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.Rendering;

namespace GraveyardShift.EditorTools
{
    /// <summary>
    /// The two releases (owner, 2026-11-19):
    ///  - Browser demo (WebGL): fully playable with the upgrade tree capped (GameConfig.demoMaxDepth / demoDistricts;
    ///    the cap switches on by itself in a WebGL build, see Edition). Drawn with the "Browser" quality level.
    ///  - Full game (Windows): the whole tree, drawn with the "PC" quality level.
    /// Batch: Unity -batchmode -projectPath P -executeMethod GraveyardShift.EditorTools.ReleaseBuilds.BuildWebGLDemo -quit
    /// (or BuildWindowsFull). Output goes to Builds/ (git-ignored). Build settings the browser needs (compression,
    /// memory) are set here at build time, so ProjectSettings.asset changes on disk: don't commit it.
    /// Every build has the Title scene first, then Graveyard (<see cref="TitleSetup.EnsureBuildScenes"/>); the WebGL
    /// builds drop the full game's title video from their output (<see cref="StripTitleVideo"/>).
    /// </summary>
    public static class ReleaseBuilds
    {
        const string SettingsDir = "Assets/Settings";
        const string BrowserAsset = SettingsDir + "/Browser_RPAsset.asset";
        const string BrowserRenderer = SettingsDir + "/Browser_Renderer.asset";

        /// <summary>
        /// The toon outline (Toon.shader's "ToonOutline" pass) is drawn by a Render Objects feature just before the opaques,
        /// on every renderer the game can use; without the feature there are no outlines.
        /// </summary>
        // Before the opaques, as the old SRPDefaultUnlit pass was (URP drew it ahead of each object's forward pass):
        // where an outline and its own surface meet at equal depth, the surface drawn after wins. Drawn after the
        // opaques instead, the outline painted over thin double-sided things (grass blades went black).
        const RenderPassEvent OutlineEvent = RenderPassEvent.BeforeRenderingOpaques;

        [MenuItem("Graveyard Shift/Release/Add Outline Pass To Renderers", priority = 199)]
        public static void EnsureOutlinePass()
        {
            foreach (var path in new[] { SettingsDir + "/PC_Renderer.asset", SettingsDir + "/Mobile_Renderer.asset", BrowserRenderer })
            {
                var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(path);
                if (data == null) continue;
                var existing = data.rendererFeatures.OfType<RenderObjects>().FirstOrDefault(f => f.name == "ToonOutline");
                if (existing != null)
                {
                    existing.settings.Event = OutlineEvent;
                    EditorUtility.SetDirty(existing);
                    data.SetDirty();
                    continue;
                }
                var feature = ScriptableObject.CreateInstance<RenderObjects>();
                feature.name = "ToonOutline";
                feature.settings.passTag = "ToonOutline";
                feature.settings.Event = OutlineEvent;
                feature.settings.filterSettings.RenderQueueType = RenderQueueType.Opaque;
                feature.settings.filterSettings.LayerMask = ~0;
                feature.settings.filterSettings.PassNames = new[] { "ToonOutline" };
                AssetDatabase.AddObjectToAsset(feature, data);
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out _, out long id);
                var so = new SerializedObject(data);
                var list = so.FindProperty("m_RendererFeatures");
                list.arraySize++;
                list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = feature;
                var map = so.FindProperty("m_RendererFeatureMap");
                map.arraySize++;
                map.GetArrayElementAtIndex(map.arraySize - 1).longValue = id;
                so.ApplyModifiedPropertiesWithoutUndo();
                data.SetDirty();
                EditorUtility.SetDirty(data);
                Debug.Log($"[Release] ToonOutline feature added to {path}");
            }
            AssetDatabase.SaveAssets();
        }

        /// <summary>
        /// SSAO off (owner, 2026-11-20, after an on/off comparison: no visible difference). The Toon shader never samples
        /// it; it only darkened a few URP Lit workshop props' floor seams, and it cost a depth-normals prepass of every
        /// draw (about 4,000 draw calls a frame against 2,000). The feature stays on the renderer, inactive.
        /// </summary>
        static void DisableSsao(string rendererPath)
        {
            var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(rendererPath);
            if (data == null) return;
            foreach (var f in data.rendererFeatures)
                if (f != null && f.GetType().Name == "ScreenSpaceAmbientOcclusion" && f.isActive)
                {
                    f.SetActive(false);
                    EditorUtility.SetDirty(f);
                    EditorUtility.SetDirty(data);
                }
        }

        [MenuItem("Graveyard Shift/Release/Set Up Browser Quality", priority = 200)]
        public static void SetUpBrowserQuality()
        {
            EnsureOutlinePass();
            // A copy of the PC pipeline, so the browser keeps the look every review was judged on (SSAO, soft moon
            // shadows, depth and opaque textures, full resolution), trimmed where it costs most and shows least.
            if (AssetDatabase.LoadAssetAtPath<Object>(BrowserRenderer) == null)
                AssetDatabase.CopyAsset(SettingsDir + "/PC_Renderer.asset", BrowserRenderer);
            if (AssetDatabase.LoadAssetAtPath<Object>(BrowserAsset) == null)
                AssetDatabase.CopyAsset(SettingsDir + "/PC_RPAsset.asset", BrowserAsset);
            AssetDatabase.Refresh();

            var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(BrowserRenderer);
            foreach (var f in renderer.rendererFeatures)
            {
                if (f == null || f.GetType().Name != "ScreenSpaceAmbientOcclusion") continue;
                var fso = new SerializedObject(f);
                fso.FindProperty("m_Settings.Downsample").boolValue = true; // half-resolution AO: soft anyway
                fso.ApplyModifiedPropertiesWithoutUndo();
            }
            EditorUtility.SetDirty(renderer);
            DisableSsao(SettingsDir + "/PC_Renderer.asset");
            DisableSsao(BrowserRenderer);
            // WebGL needs the surfaces' depth laid down before the ToonOutline pass (BeforeRenderingOpaques), or each
            // object's outline hull covers it: the browser build drew everything with an outline as a black silhouette
            // once SSAO (whose DepthNormals prepass did this as a side effect) was turned off (2026-11-20). A plain depth
            // prepass is the cheap way to keep that.
            var rso = new SerializedObject(renderer);
            rso.FindProperty("m_CopyDepthMode").intValue = 2; // CopyDepthMode.ForcePrepass
            rso.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(renderer);

            var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(BrowserAsset);
            var so = new SerializedObject(asset);
            so.FindProperty("m_RendererDataList").GetArrayElementAtIndex(0).objectReferenceValue = renderer;
            so.FindProperty("m_ShadowCascadeCount").intValue = 2;              // 4 on PC: each is another shadow pass
            so.FindProperty("m_ShadowDistance").floatValue = 40f;              // fog hides most of what's past it
            so.FindProperty("m_SoftShadowQuality").intValue = 1;               // low: still soft, fewer taps
            so.FindProperty("m_AdditionalLightShadowsSupported").boolValue = false; // no shadowed lamps in the game
            so.FindProperty("m_GPUResidentDrawerMode").intValue = 0;           // not available on WebGL
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset);

            // Quality level 0 (WebGL's default, was "Mobile" with no AO and hard shadows) becomes "Browser".
            var quality = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset").FirstOrDefault();
            var qso = new SerializedObject(quality);
            var levels = qso.FindProperty("m_QualitySettings");
            var level0 = levels.GetArrayElementAtIndex(0);
            level0.FindPropertyRelative("name").stringValue = "Browser";
            level0.FindPropertyRelative("customRenderPipeline").objectReferenceValue = asset;
            qso.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
            EnsureOutlinePass(); // a Browser renderer copied before the feature existed gets it too
            Debug.Log("[Release] Browser quality level set up (quality 0 -> Browser_RPAsset).");
        }

        const string PlayAsDemoMenu = "Graveyard Shift/Release/Play As Browser Demo";

        [MenuItem(PlayAsDemoMenu, priority = 201)]
        static void TogglePlayAsDemo() =>
            EditorPrefs.SetBool(Gameplay.Progression.Edition.PlayAsDemoPref, !EditorPrefs.GetBool(Gameplay.Progression.Edition.PlayAsDemoPref, false));

        [MenuItem(PlayAsDemoMenu, true)]
        static bool TogglePlayAsDemoCheck()
        {
            Menu.SetChecked(PlayAsDemoMenu, EditorPrefs.GetBool(Gameplay.Progression.Edition.PlayAsDemoPref, false));
            return true;
        }

        [MenuItem("Graveyard Shift/Release/Build Browser Demo (WebGL)", priority = 210)]
        public static void BuildWebGLDemo()
        {
            PrepareWebGL();
            if (!BuildWebGLChecked("Builds/WebGL_Demo") && Application.isBatchMode) EditorApplication.Exit(1);
        }

        public const string BenchDefine = "GS_BENCH";

        /// <summary>
        /// The browser bench (spec Docs/superpowers/specs/2026-11-20-browser-bench-design.md): the demo build exactly
        /// (same quality tier, compression, demo cap, not a Development build) plus the GS_BENCH define, which compiles
        /// in Gameplay/Dev/BrowserBench (?bench=1 in the page URL; &amp;views=1 for the three views). The define is
        /// added for this build only and the previous list is put back afterwards, so the shipping demo never has it.
        /// Batch: -executeMethod GraveyardShift.EditorTools.ReleaseBuilds.BuildWebGLBench -quit. Output Builds/WebGL_Bench.
        /// </summary>
        [MenuItem("Graveyard Shift/Release/Build Browser Bench (WebGL)", priority = 212)]
        public static void BuildWebGLBench()
        {
            PrepareWebGL();
            var target = UnityEditor.Build.NamedBuildTarget.WebGL;
            string before = PlayerSettings.GetScriptingDefineSymbols(target);
            bool ok = false;
            try
            {
                var defines = before.Split(';').Select(d => d.Trim()).Where(d => d.Length > 0).ToList();
                if (!defines.Contains(BenchDefine)) defines.Add(BenchDefine);
                PlayerSettings.SetScriptingDefineSymbols(target, string.Join(";", defines));
                ok = BuildWebGLChecked("Builds/WebGL_Bench");
            }
            finally
            {
                PlayerSettings.SetScriptingDefineSymbols(target, before);
                AssetDatabase.SaveAssets();
                Debug.Log($"[Release] scripting defines for WebGL restored: \"{before}\"");
            }
            if (Application.isBatchMode && !ok) EditorApplication.Exit(1);
        }

        public const string FullDefine = "GS_FULL";

        /// <summary>
        /// The full game in the browser (owner, 2026-11-28: "the public windows package but for web"): the browser demo's
        /// build exactly (Browser quality, gzip with the fallback, not a Development build) plus GS_FULL, so Edition is
        /// Full and the whole tree is sold. The define is added for this build only and put back afterwards.
        /// Batch: -executeMethod GraveyardShift.EditorTools.ReleaseBuilds.BuildWebGLFull -quit. Output Builds/WebGL_Full.
        /// </summary>
        [MenuItem("Graveyard Shift/Release/Build Full Game (WebGL)", priority = 215)]
        public static void BuildWebGLFull() => BuildWebGLWith("Builds/WebGL_Full", FullDefine);

        /// <summary>
        /// The browser bench on the full game: BuildWebGLFull plus GS_BENCH (?bench=1, &amp;views=1; see BrowserBench), so
        /// the late full game can be measured in a browser. Batch:
        /// -executeMethod GraveyardShift.EditorTools.ReleaseBuilds.BuildWebGLFullBench -quit. Output Builds/WebGL_FullBench.
        /// </summary>
        [MenuItem("Graveyard Shift/Release/Build Full Game Bench (WebGL)", priority = 216)]
        public static void BuildWebGLFullBench() => BuildWebGLWith("Builds/WebGL_FullBench", FullDefine, BenchDefine);

        static void BuildWebGLWith(string path, params string[] extra)
        {
            PrepareWebGL();
            var target = UnityEditor.Build.NamedBuildTarget.WebGL;
            string before = PlayerSettings.GetScriptingDefineSymbols(target);
            bool ok = false;
            try
            {
                var defines = before.Split(';').Select(d => d.Trim()).Where(d => d.Length > 0).ToList();
                foreach (var d in extra) if (!defines.Contains(d)) defines.Add(d);
                PlayerSettings.SetScriptingDefineSymbols(target, string.Join(";", defines));
                ok = BuildWebGLChecked(path);
            }
            finally
            {
                PlayerSettings.SetScriptingDefineSymbols(target, before);
                AssetDatabase.SaveAssets();
                Debug.Log($"[Release] scripting defines for WebGL restored: \"{before}\"");
            }
            if (Application.isBatchMode && !ok) EditorApplication.Exit(1);
        }

        /// <summary>The browser's quality level and the player settings every WebGL build uses.</summary>
        static void PrepareWebGL()
        {
            SetUpBrowserQuality();
            // Gzip with a fallback decompressor: plays on any static host (itch.io, GitHub Pages) without server setup.
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.decompressionFallback = true;
            PlayerSettings.WebGL.dataCaching = true;
            PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
        }

        [MenuItem("Graveyard Shift/Release/Build Full Game (Windows)", priority = 211)]
        public static void BuildWindowsFull() =>
            Build(BuildTarget.StandaloneWindows64, "Builds/Windows_Full/TheGraveyardShift.exe", BuildTargetGroup.Standalone);

        /// <summary>
        /// The Windows bench (Task 4, spec Part D: the 60 fps floor in the late full game on this PC): the full game
        /// exactly (PC quality, not a Development build) plus GS_BENCH, which compiles in Gameplay/Dev/WindowsBench. It
        /// runs by itself: the late game through LateGameSetup, the stress test's three views and an overtime transition,
        /// then writes bench_windows.txt next to the exe and quits (-nobench plays it like the full game). Frame Timing
        /// Stats are switched on for this build only (FrameTimingManager's CPU and GPU times); the define and the setting
        /// are put back afterwards, so the shipping build has neither. Batch:
        /// -executeMethod GraveyardShift.EditorTools.ReleaseBuilds.BuildWindowsBench -quit. Output Builds/Windows_Bench.
        /// Run: Builds/Windows_Bench/TheGraveyardShift.exe (about a minute; it closes itself).
        /// </summary>
        [MenuItem("Graveyard Shift/Release/Build Windows Bench", priority = 213)]
        public static void BuildWindowsBench()
        {
            var target = UnityEditor.Build.NamedBuildTarget.Standalone;
            string before = PlayerSettings.GetScriptingDefineSymbols(target);
            bool timingBefore = PlayerSettings.enableFrameTimingStats;
            bool ok = false;
            try
            {
                var defines = before.Split(';').Select(d => d.Trim()).Where(d => d.Length > 0).ToList();
                if (!defines.Contains(BenchDefine)) defines.Add(BenchDefine);
                PlayerSettings.SetScriptingDefineSymbols(target, string.Join(";", defines));
                PlayerSettings.enableFrameTimingStats = true;
                ok = BuildOnly(BuildTarget.StandaloneWindows64, "Builds/Windows_Bench/TheGraveyardShift.exe", BuildTargetGroup.Standalone);
            }
            finally
            {
                PlayerSettings.SetScriptingDefineSymbols(target, before);
                PlayerSettings.enableFrameTimingStats = timingBefore;
                AssetDatabase.SaveAssets();
                Debug.Log($"[Release] scripting defines for Standalone restored: \"{before}\", frame timing stats {timingBefore}");
            }
            if (Application.isBatchMode && !ok) EditorApplication.Exit(1);
        }

        public const string RecordDefine = "GS_RECORD";

        /// <summary>
        /// The playtest build (owner, 2026-11-24): the full Windows game exactly (PC quality, D3D11, not a Development
        /// build, so its numbers are the real game's) plus GS_RECORD, which compiles in Gameplay/Dev/PlaytestRecorder:
        /// each session writes Playtests/&lt;date_time&gt;/ next to the exe (session.json, events.jsonl, perf.csv,
        /// nights.json, F8 marker screenshots). The define is put back afterwards, so the shipping builds never have it.
        /// Batch: -executeMethod GraveyardShift.EditorTools.ReleaseBuilds.BuildWindowsPlaytest -quit.
        /// Output Builds/Windows_Playtest/TheGraveyardShift.exe.
        /// </summary>
        [MenuItem("Graveyard Shift/Release/Build Windows Playtest (records)", priority = 214)]
        public static void BuildWindowsPlaytest()
        {
            var target = UnityEditor.Build.NamedBuildTarget.Standalone;
            string before = PlayerSettings.GetScriptingDefineSymbols(target);
            bool ok = false;
            try
            {
                var defines = before.Split(';').Select(d => d.Trim()).Where(d => d.Length > 0).ToList();
                if (!defines.Contains(RecordDefine)) defines.Add(RecordDefine);
                PlayerSettings.SetScriptingDefineSymbols(target, string.Join(";", defines));
                ok = BuildOnly(BuildTarget.StandaloneWindows64, "Builds/Windows_Playtest/TheGraveyardShift.exe", BuildTargetGroup.Standalone);
            }
            finally
            {
                PlayerSettings.SetScriptingDefineSymbols(target, before);
                AssetDatabase.SaveAssets();
                Debug.Log($"[Release] scripting defines for Standalone restored: \"{before}\"");
            }
            if (Application.isBatchMode && !ok) EditorApplication.Exit(1);
        }

        public const string SurveyDefine = "GS_SURVEY";

        /// <summary>
        /// The map survey build (owner, 2026-12-07): the full Windows game plus GS_SURVEY, which boots
        /// Gameplay/Dev/MapSurvey: straight into the Graveyard, flying (V), no timer, T writes a note with the place, the
        /// view, what the crosshair is on and a screenshot. Output Surveys/&lt;time&gt;/ next to the exe.
        /// Batch: -executeMethod GraveyardShift.EditorTools.ReleaseBuilds.BuildWindowsSurvey -quit.
        /// Output Builds/Windows_Survey/TheGraveyardShift.exe.
        /// </summary>
        [MenuItem("Graveyard Shift/Release/Build Windows Map Survey (notes)", priority = 215)]
        public static void BuildWindowsSurvey()
        {
            var target = UnityEditor.Build.NamedBuildTarget.Standalone;
            string before = PlayerSettings.GetScriptingDefineSymbols(target);
            bool ok = false;
            try
            {
                var defines = before.Split(';').Select(d => d.Trim()).Where(d => d.Length > 0).ToList();
                if (!defines.Contains(SurveyDefine)) defines.Add(SurveyDefine);
                PlayerSettings.SetScriptingDefineSymbols(target, string.Join(";", defines));
                ok = BuildOnly(BuildTarget.StandaloneWindows64, "Builds/Windows_Survey/TheGraveyardShift.exe", BuildTargetGroup.Standalone);
            }
            finally
            {
                PlayerSettings.SetScriptingDefineSymbols(target, before);
                AssetDatabase.SaveAssets();
                Debug.Log($"[Release] scripting defines for Standalone restored: \"{before}\"");
            }
            if (Application.isBatchMode && !ok) EditorApplication.Exit(1);
        }

        /// <summary>
        /// The browser demo shows the painted still, never the drift video (title/save/options Task 6), so a WebGL build
        /// drops <c>StreamingAssets/title_drift.mp4</c> from its output (Unity copies StreamingAssets wholesale). True if
        /// a file was removed.
        /// </summary>
        public static bool StripTitleVideo(string buildFolder)
        {
            string file = Path.Combine(buildFolder, "StreamingAssets", GraveyardShift.UI.TitleScreen.VideoFile);
            if (!File.Exists(file)) return false;
            File.Delete(file);
            Debug.Log($"[Release] removed {file} (the browser demo shows the still)");
            return true;
        }

        /// <summary>
        /// Builds a WebGL player and checks the toon shader kept every lit variant; rebuilds once if it didn't.
        /// Found 2026-11-28: the first WebGL build of a batch session had URP's scriptable stripping halve the Toon
        /// shader's ToonForward pass (64 -> 32 variants; URP Lit and Simple Lit halved too, so one lighting keyword was
        /// judged unused), and every toon object drew black in the browser. The same command run again kept all 64.
        /// The cause inside URP is unknown, so the build checks its own log instead of trusting it.
        /// </summary>
        static bool BuildWebGLChecked(string path)
        {
            for (int attempt = 1; attempt <= 2; attempt++)
            {
                long logStart = LogLength();
                if (!BuildOnly(BuildTarget.WebGL, path, BuildTargetGroup.WebGL)) return false;
                string verdict = ToonStrippingVerdict(logStart);
                if (verdict == null) return true;
                if (attempt == 1) Debug.LogWarning($"[Release] {verdict}: building again (the first WebGL build of a session can strip the toon shader's lighting)");
                else Debug.LogError($"[Release] {verdict} again: this build would draw toon objects black in the browser. Build it once more before shipping.");
            }
            return false;
        }

        static long LogLength()
        {
            try { var f = new FileInfo(Application.consoleLogPath); return f.Exists ? f.Length : 0; }
            catch { return 0; }
        }

        /// <summary>
        /// Null if the log written since <paramref name="from"/> shows the Toon shader's ToonForward pass with as many
        /// variants after URP's scriptable stripping as after the built-in stripping (or the log can't be read: no
        /// verdict, no rebuild). Otherwise a short description of the loss.
        /// </summary>
        static string ToonStrippingVerdict(long from)
        {
            string text;
            try
            {
                using var fs = new FileStream(Application.consoleLogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                if (from > 0 && from <= fs.Length) fs.Seek(from, SeekOrigin.Begin);
                using var sr = new StreamReader(fs);
                text = sr.ReadToEnd();
            }
            catch (System.Exception e) { Debug.LogWarning("[Release] couldn't read the build log to check shader stripping: " + e.Message); return null; }
            int at = text.LastIndexOf("Compiling shader \"GraveyardShift/Toon\"", System.StringComparison.Ordinal);
            if (at < 0) { Debug.LogWarning("[Release] the build log has no Toon shader block: stripping not checked"); return null; }
            int pass = text.IndexOf("Pass \"ToonForward\"", at, System.StringComparison.Ordinal);
            if (pass < 0) return null;
            int builtIn = NumberAfter(text, "After built-in stripping:", pass), scripted = NumberAfter(text, "After scriptable stripping:", pass);
            if (builtIn < 0 || scripted < 0) return null;
            Debug.Log($"[Release] Toon ToonForward variants: {builtIn} after built-in stripping, {scripted} after URP's");
            return scripted < builtIn ? $"URP stripped the Toon shader's lit pass from {builtIn} to {scripted} variants" : null;
        }

        static int NumberAfter(string text, string label, int from)
        {
            int i = text.IndexOf(label, from, System.StringComparison.Ordinal);
            if (i < 0) return -1;
            i += label.Length;
            while (i < text.Length && text[i] == ' ') i++;
            int start = i;
            while (i < text.Length && char.IsDigit(text[i])) i++;
            return i > start && int.TryParse(text.Substring(start, i - start), out int n) ? n : -1;
        }

        static void Build(BuildTarget target, string path, BuildTargetGroup group)
        {
            if (!BuildOnly(target, path, group) && Application.isBatchMode) EditorApplication.Exit(1);
        }

        /// <summary>The Windows players' graphics APIs, in order: Direct3D 11, then 12 as a fallback (see BuildOnly).</summary>
        public static readonly GraphicsDeviceType[] WindowsGraphicsApis = { GraphicsDeviceType.Direct3D11, GraphicsDeviceType.Direct3D12 };

        // The per-script fonts (Resources/ScriptFonts, plus the fonts only they reference) stay out of the WebGL builds: the
        // browser demo is English-only today, and LanguageFonts finds nothing to load there without logging. Unity packs
        // every Resources folder, so the folder is moved out of Assets for the build and moved back after (its .meta
        // too, so the GUIDs hold). A stash left by a crashed build is restored first.
        const string ScriptFontsAssets = "Assets/_Game/Resources/ScriptFonts";
        static string StashDir => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Library", "ScriptFontsStash"));

        static bool StashScriptFonts()
        {
            RestoreScriptFonts(true);
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ScriptFontsAssets));
            if (!Directory.Exists(dir)) return false;
            Directory.CreateDirectory(StashDir);
            // A stale stash that RestoreScriptFonts left in place (the Assets copy won) is never touched: this build's copy
            // goes under a new timestamped name instead.
            string name = Directory.Exists(Path.Combine(StashDir, "ScriptFonts"))
                ? "ScriptFonts-" + System.DateTime.UtcNow.Ticks : "ScriptFonts";
            string stash = Path.Combine(StashDir, name);
            Directory.Move(dir, stash);
            if (File.Exists(dir + ".meta")) File.Move(dir + ".meta", stash + ".meta");
            s_stashed = stash;
            AssetDatabase.Refresh();
            Debug.Log("[Release] WebGL: the per-script fonts are left out of this build");
            return true;
        }

        /// <param name="stale">True at the start of a build: a stash found then is a leftover of a build that did not finish (warn). False after our own build: the normal put-back.</param>
        static void RestoreScriptFonts(bool stale = false)
        {
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ScriptFontsAssets));
            string stash;
            if (!stale)
            {
                // Our own put-back after this build: the stash this build made (Assets has no copy now).
                stash = s_stashed;
                s_stashed = null;
                if (stash == null || !Directory.Exists(stash) || Directory.Exists(dir)) return;
            }
            else
            {
                if (!Directory.Exists(StashDir)) return;
                var found = Directory.GetDirectories(StashDir, "ScriptFonts*");
                if (found.Length == 0) return;
                if (Directory.Exists(dir))
                {
                    // Both exist: keep the Assets copy and leave the stash alone for a person to look at (warn once per build).
                    if (!s_warnedBoth)
                        Debug.LogWarning("[Release] A script-font stash is left in " + StashDir + " but " + ScriptFontsAssets +
                            " exists too: keeping the Assets copy, leaving the stash in place.");
                    s_warnedBoth = true;
                    return;
                }
                System.Array.Sort(found, System.StringComparer.Ordinal);
                stash = found[0];
                Debug.LogWarning("[Release] Restoring the per-script fonts from a stale stash (an earlier WebGL build did not finish).");
            }
            Directory.Move(stash, dir);
            if (File.Exists(stash + ".meta") && !File.Exists(dir + ".meta")) File.Move(stash + ".meta", dir + ".meta");
            AssetDatabase.Refresh();
        }

        static string s_stashed;
        static bool s_warnedBoth;

        // A build killed while the fonts were stashed would leave the editor without them (Play mode English-only, the folder
        // shown as deleted in git status) until the next build; put them back as soon as the editor loads instead.
        [InitializeOnLoadMethod]
        static void RestoreStaleStashOnLoad()
        {
            EditorApplication.delayCall += () =>
            {
                if (s_stashed != null || BuildPipeline.isBuildingPlayer) return; // our own build is mid-way
                RestoreScriptFonts(true);
            };
        }

        /// <summary>Builds and logs the summary; true if it succeeded. Never exits, so a caller's finally still runs.</summary>
        static bool BuildOnly(BuildTarget target, string path, BuildTargetGroup group)
        {
            s_warnedBoth = false;
            RestoreScriptFonts(true); // a WebGL build killed midway leaves them stashed; any build starts with them back
            TitleSetup.EnsureBuildScenes(); // Title, Intro, then Graveyard, in every build
            FeedbackSetup.Report(); // the feedback button's address (made if missing; a warning when it isn't set)
            if (!File.Exists(IntroSetup.SquirrelPrefabPath))
                Debug.LogWarning("[Release] " + IntroSetup.SquirrelPrefabPath + " is missing (the Zenthrall pack is git-ignored): " +
                    "this build's intro plays the stand-in squirrel. Put the pack in Assets/_ThirdPartyPaid/Zenthrall, run " +
                    "Graveyard Shift/Art/Build Squirrel, then Graveyard Shift/Build Intro Scene, for the real one.");
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)) ?? ".");
            // Windows builds run on Direct3D 11 first, D3D12 as the fallback (optimization pass, 2026-11-24): on this PC the
            // D3D12 player put a pair of ~10 ms render-thread frames in every ~125 ms (p99 12-13 ms; off-switches for audio,
            // the overlay camera, the crypt, transparents, particles and every UI panel changed nothing), and D3D11 runs the
            // same bench at p50 2.8 / p99 3.6 / max 4.9-5.5 ms. Set here and put back afterwards, so ProjectSettings.asset
            // (never committed) keeps its own list.
            GraphicsDeviceType[] apisBefore = null;
            bool autoBefore = false;
            if (target == BuildTarget.StandaloneWindows64 || target == BuildTarget.StandaloneWindows)
            {
                autoBefore = PlayerSettings.GetUseDefaultGraphicsAPIs(target);
                apisBefore = PlayerSettings.GetGraphicsAPIs(target);
                PlayerSettings.SetUseDefaultGraphicsAPIs(target, false);
                PlayerSettings.SetGraphicsAPIs(target, WindowsGraphicsApis);
            }
            BuildReport report;
            bool stashed = target == BuildTarget.WebGL && StashScriptFonts();
            // The base font assets' in-memory fallback lists may still name the script fonts (a Play session attached them): empty them,
            // or the WebGL player would pull the stashed assets back in through those references.
            if (stashed) GraveyardShift.UI.LanguageFonts.ClearFallbacks();
            try
            {
                report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = scenes,
                    locationPathName = path,
                    target = target,
                    targetGroup = group,
                    options = BuildOptions.None,
                });
            }
            finally
            {
                if (stashed) RestoreScriptFonts();
                if (apisBefore != null)
                {
                    PlayerSettings.SetGraphicsAPIs(target, apisBefore);
                    PlayerSettings.SetUseDefaultGraphicsAPIs(target, autoBefore);
                }
            }
            var s = report.summary;
            Debug.Log($"[Release] {target}: {s.result}, {s.totalSize / (1024f * 1024f):0.0} MB, {s.totalTime.TotalMinutes:0.0} min, " +
                      $"{s.totalErrors} errors -> {path}");
            if (target == BuildTarget.WebGL && s.result == BuildResult.Succeeded) StripTitleVideo(path);
            return s.result == BuildResult.Succeeded;
        }
    }
}
