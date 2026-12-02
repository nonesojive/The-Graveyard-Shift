using GraveyardShift.Core.Localization;
using UnityEngine;
using UnityEngine.TextCore.Text;

namespace GraveyardShift.UI
{
    /// <summary>
    /// One script's fonts (<c>Resources/ScriptFonts/&lt;FontSet&gt;.asset</c>), loaded only while a language of that script is
    /// current (or the Language row needs its name). Nothing else references the font assets, so the WebGL builds leave the
    /// whole folder out and an English session never loads any of it.
    /// </summary>
    public sealed class ScriptFonts : ScriptableObject
    {
        public FontSet set;
        [Tooltip("Static atlas for titles in this script (UI Toolkit). May be shared with another script. Empty: the base title font draws it.")] public FontAsset title;
        [Tooltip("Static atlas for body text in this script (UI Toolkit). Empty: the base body font draws it.")] public FontAsset body;
        [Tooltip("The body TTF as a legacy Font, for the IMGUI HUD. Empty: IMGUI's default font draws it.")] public Font imguiBody;
    }
}
