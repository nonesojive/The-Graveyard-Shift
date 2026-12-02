using System;
using System.Collections.Generic;
using GraveyardShift.Core.Localization;
using UnityEngine;
using UnityEngine.TextCore.Text;

namespace GraveyardShift.UI
{
    /// <summary>
    /// Keeps the base font assets' fallback lists in the current language's order. Every script's fallback stays in the
    /// list at all times (the Options Language row shows every language's native name, whatever the current one is), but
    /// the current language's own script comes first. That matters for the Han characters Chinese and Japanese share:
    /// with the fixed order alone a Japanese line would draw its kanji in the Chinese font.
    /// <see cref="Sync"/> is cheap (one int compare) and is called by the screens and the HUD; it also runs on
    /// <see cref="Loc.Changed"/>.
    /// </summary>
    public static class LanguageFonts
    {
        public const string ResourceName = "LanguageFonts";

        static LanguageFontTable s_table;
        static bool s_loaded;
        static int s_generation = int.MinValue;
        static FontSet s_applied = FontSet.Latin;
        static bool s_didApply;

        /// <summary>The baked table, or null before the first bake.</summary>
        public static LanguageFontTable Table
        {
            get
            {
                if (!s_loaded) { s_loaded = true; s_table = Resources.Load<LanguageFontTable>(ResourceName); }
                return s_table;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_table = null; s_loaded = false; s_generation = int.MinValue; s_didApply = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Hook()
        {
            Loc.Changed -= Sync;
            Loc.Changed += Sync;
        }

        /// <summary>The script font set of the current language.</summary>
        public static FontSet CurrentSet => Languages.TryGet(Loc.Language, out var info) ? info.Fonts : FontSet.Latin;

        /// <summary>Re-orders the fallbacks when the language changed since the last call.</summary>
        public static void Sync()
        {
            int gen = Loc.Generation;
            if (gen == s_generation) return;
            s_generation = gen;
            Apply(CurrentSet);
        }

        /// <summary>Puts <paramref name="current"/>'s script first in both base fonts' fallback lists.</summary>
        public static void Apply(FontSet current)
        {
            var t = Table;
            if (t == null) return;
            if (s_didApply && s_applied == current) return;
            ApplyTo(t, current);
            s_applied = current; s_didApply = true;
        }

        /// <summary>Re-orders <paramref name="table"/>'s base fonts for <paramref name="current"/>, whether or not it is the table in use. The bake and tests call this.</summary>
        public static void ApplyTo(LanguageFontTable table, FontSet current)
        {
            Reorder(table.titleBase, table, current, true);
            Reorder(table.bodyBase, table, current, false);
            if (table == s_table) { s_applied = current; s_didApply = true; }
        }

        static void Reorder(FontAsset root, LanguageFontTable table, FontSet current, bool title)
        {
            if (root == null) return;
            var list = root.fallbackFontAssetTable;
            if (list == null) root.fallbackFontAssetTable = list = new List<FontAsset>();
            list.Clear();
            var first = table.SlotFor(current);
            if (first != null) Add(list, title ? first.title : first.body);
            for (int i = 0; i < table.slots.Length; i++)
            {
                var s = table.slots[i];
                if (s != null) Add(list, title ? s.title : s.body);
            }
        }

        static void Add(List<FontAsset> list, FontAsset fa)
        {
            if (fa != null && !list.Contains(fa)) list.Add(fa);
        }

        /// <summary>The legacy body <see cref="Font"/> for IMGUI text in <paramref name="set"/>; null means IMGUI's default font draws it (Latin, Latin Extended).</summary>
        public static Font BodyFontFor(FontSet set)
        {
            var t = Table;
            var slot = t != null ? t.SlotFor(set) : null;
            return slot != null ? slot.imguiBody : null;
        }
    }
}
