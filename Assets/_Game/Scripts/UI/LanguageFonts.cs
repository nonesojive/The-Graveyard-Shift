using System.Collections.Generic;
using GraveyardShift.Core.Localization;
using UnityEngine;
using UnityEngine.TextCore.Text;

namespace GraveyardShift.UI
{
    /// <summary>
    /// Attaches the current language's script fonts to the base font assets' fallback lists (the base assets serialize no
    /// fallbacks) and loads that script's assets on demand from <c>Resources/ScriptFonts</c>. An English session loads no
    /// script font at all. While Options is open <see cref="PinLanguageRow"/> also attaches the scripts of every language
    /// the Language row lists, since it draws each name in its own script. A build without the assets (the WebGL builds)
    /// finds nothing to load and draws the base fonts only, without a log line.
    /// <see cref="Sync"/> is cheap (one int compare); the screens and the HUD call it, and it runs on <see cref="Loc.Changed"/>.
    /// The current script goes first, which matters for the Han characters Chinese and Japanese share.
    /// </summary>
    public static class LanguageFonts
    {
        public const string TableResource = "LanguageFonts";
        public const string ScriptFolder = "ScriptFonts";

        /// <summary>The fallback order of the scripts.</summary>
        static readonly FontSet[] Order = { FontSet.LatinExtended, FontSet.Cyrillic, FontSet.SimplifiedChinese, FontSet.Japanese, FontSet.Korean };

        static LanguageFontTable s_table;
        static bool s_tableTried;
        static readonly ScriptFonts[] s_scripts = new ScriptFonts[6];
        static readonly bool[] s_tried = new bool[6];
        static int s_generation = int.MinValue;
        static bool s_pinned;
        static FontSet s_current = FontSet.Latin;
        static uint s_extra; // bit per FontSet attached besides the current one
        static bool s_applied;

        /// <summary>The always-loaded table, or null before the first bake.</summary>
        public static LanguageFontTable Table
        {
            get
            {
                if (!s_tableTried) { s_tableTried = true; s_table = Resources.Load<LanguageFontTable>(TableResource); }
                return s_table;
            }
        }

        /// <summary>The fonts of one script, loaded on first ask; null when the build has none (Latin, or the WebGL builds).</summary>
        public static ScriptFonts ScriptFor(FontSet set)
        {
            int i = (int)set;
            if (set == FontSet.Latin) return null;
            if (!s_tried[i]) { s_tried[i] = true; s_scripts[i] = Resources.Load<ScriptFonts>(ScriptFolder + "/" + set); }
            return s_scripts[i];
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_table = null; s_tableTried = false;
            System.Array.Clear(s_scripts, 0, s_scripts.Length); System.Array.Clear(s_tried, 0, s_tried.Length);
            s_unloadQueued = false;
            s_generation = int.MinValue; s_pinned = false; s_applied = false; s_extra = 0; s_current = FontSet.Latin;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Hook()
        {
            Loc.Changed -= Sync;
            Loc.Changed += Sync;
        }

#if UNITY_EDITOR
        // The editor keeps asset objects between Play runs: leave the base fonts' in-memory lists empty, as on disk.
        [UnityEditor.InitializeOnLoadMethod]
        static void EditorHook()
        {
            UnityEditor.EditorApplication.playModeStateChanged += st =>
            {
                if (st == UnityEditor.PlayModeStateChange.ExitingPlayMode || st == UnityEditor.PlayModeStateChange.EnteredEditMode) { s_pinned = false; Apply(FontSet.Latin); }
            };
        }
#endif

        /// <summary>The script font set of the current language.</summary>
        public static FontSet CurrentSet => Languages.TryGet(Loc.Language, out var info) ? info.Fonts : FontSet.Latin;

        /// <summary>Attaches the right scripts when the language changed since the last call.</summary>
        public static void Sync()
        {
            int gen = Loc.Generation;
            if (gen == s_generation) return;
            s_generation = gen;
            Refresh();
        }

        /// <summary>While Options is open (true on open, false on close; safe to repeat): the Language row draws every listed language's name in its own script.</summary>
        public static void PinLanguageRow(bool on)
        {
            s_pinned = on;
            Refresh();
        }

        static void Refresh()
        {
            var current = CurrentSet;
            if (!s_pinned) { Apply(current); return; }
            var also = new List<FontSet>();
            foreach (var lang in Languages.All) if (Loc.HasTable(lang.Code)) also.Add(lang.Fonts);
            Apply(current, also.ToArray());
        }

        /// <summary>Empties both base fonts' fallback lists whatever was cached (a build must not see script fonts attached by a Play session), and forgets what was applied.</summary>
        public static void ClearFallbacks()
        {
            var t = Table;
            if (t != null)
            {
                if (t.titleBase != null && t.titleBase.fallbackFontAssetTable != null) t.titleBase.fallbackFontAssetTable.Clear();
                if (t.bodyBase != null && t.bodyBase.fallbackFontAssetTable != null) t.bodyBase.fallbackFontAssetTable.Clear();
            }
            s_applied = false; s_pinned = false; s_extra = 0; s_current = FontSet.Latin; s_generation = int.MinValue;
            System.Array.Clear(s_scripts, 0, s_scripts.Length); System.Array.Clear(s_tried, 0, s_tried.Length);
        }

        /// <summary>Attaches <paramref name="current"/>'s script fonts only (none for Latin).</summary>
        public static void Apply(FontSet current) => Apply(current, null);

        /// <summary>Attaches <paramref name="current"/>'s script fonts first, then those of <paramref name="also"/>, in the fixed order.</summary>
        public static void Apply(FontSet current, FontSet[] also)
        {
            var t = Table;
            if (t == null) return;
            uint extra = 0;
            if (also != null) foreach (var s in also) extra |= 1u << (int)s;
            extra &= ~(1u << (int)current);
            if (s_applied && s_current == current && s_extra == extra) return;
            s_applied = true; s_current = current; s_extra = extra;

            Reorder(t.titleBase, current, extra, true);
            Reorder(t.bodyBase, current, extra, false);

            // Let go of the scripts no longer attached, so their atlases and fonts can unload.
            bool released = false;
            for (int i = 0; i < Order.Length; i++)
            {
                var set = Order[i];
                if (set == current || (extra & (1u << (int)set)) != 0) continue;
                if (s_scripts[(int)set] != null) { s_scripts[(int)set] = null; released = true; }
                s_tried[(int)set] = false;
            }
            // Not now: the HUD still holds the old IMGUI Font until its own SyncLanguage runs (next Update), and an unload this
            // frame would find it still referenced. Only when a script asset was actually let go.
            if (released && Application.isPlaying) QueueUnload();
        }

        static bool s_unloadQueued;

        static void QueueUnload()
        {
            if (s_unloadQueued) return;
            s_unloadQueued = true;
            var go = new GameObject("LanguageFontsUnload") { hideFlags = HideFlags.HideAndDontSave };
            go.AddComponent<UnloadRunner>().StartCoroutine(UnloadLater(go));
        }

        static System.Collections.IEnumerator UnloadLater(GameObject go)
        {
            yield return null; // the screens and the HUD resync (and drop their old fonts) in these frames
            yield return null;
            s_unloadQueued = false;
            if (go != null) Object.Destroy(go);
            Resources.UnloadUnusedAssets();
        }

        sealed class UnloadRunner : MonoBehaviour { }

        static void Reorder(FontAsset root, FontSet current, uint extra, bool title)
        {
            if (root == null) return;
            var list = root.fallbackFontAssetTable;
            if (list == null) root.fallbackFontAssetTable = list = new List<FontAsset>();
            list.Clear();
            Add(list, ScriptFor(current), title);
            for (int i = 0; i < Order.Length; i++)
                if ((extra & (1u << (int)Order[i])) != 0) Add(list, ScriptFor(Order[i]), title);
        }

        static void Add(List<FontAsset> list, ScriptFonts s, bool title)
        {
            var fa = s == null ? null : (title ? s.title : s.body);
            if (fa != null && !list.Contains(fa)) list.Add(fa);
        }

        /// <summary>The legacy body <see cref="Font"/> for IMGUI text in <paramref name="set"/>; null means IMGUI's default font draws it (Latin, Latin Extended, builds without the assets).</summary>
        public static Font BodyFontFor(FontSet set)
        {
            var s = ScriptFor(set);
            return s != null ? s.imguiBody : null;
        }
    }
}
