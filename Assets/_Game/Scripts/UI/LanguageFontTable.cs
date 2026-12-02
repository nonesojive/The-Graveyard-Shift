using System;
using GraveyardShift.Core.Localization;
using UnityEngine;
using UnityEngine.TextCore.Text;

namespace GraveyardShift.UI
{
    /// <summary>
    /// The per-script fonts (localization Task 10). Written by <c>LocalizationTools.BakeLanguageFonts</c> to
    /// <c>Resources/LanguageFonts.asset</c>: the two base UI Toolkit font assets (Creepster for titles, IM Fell English
    /// for the rest), and one <see cref="Slot"/> per script they cannot draw, in the fixed fallback order.
    /// </summary>
    public sealed class LanguageFontTable : ScriptableObject
    {
        [Serializable]
        public sealed class Slot
        {
            public FontSet set;
            [Tooltip("Static atlas for titles in this script (UI Toolkit). May be shared by two slots.")] public FontAsset title;
            [Tooltip("Static atlas for body text in this script (UI Toolkit). Empty: the base body font draws it.")] public FontAsset body;
            [Tooltip("The same body TTF as a legacy Font, for the IMGUI HUD. Empty: IMGUI's default font draws it.")] public Font imguiBody;
        }

        public FontAsset titleBase;
        public FontAsset bodyBase;
        public Slot[] slots = Array.Empty<Slot>();

        public Slot SlotFor(FontSet set)
        {
            for (int i = 0; i < slots.Length; i++) if (slots[i] != null && slots[i].set == set) return slots[i];
            return null;
        }
    }
}
