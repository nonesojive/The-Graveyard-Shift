using UnityEngine;
using UnityEngine.TextCore.Text;

namespace GraveyardShift.UI
{
    /// <summary>
    /// The one small always-loaded asset of the per-script fonts (<c>Resources/LanguageFonts.asset</c>, written by
    /// <c>LocalizationTools.BakeLanguageFonts</c>): the two base UI Toolkit font assets (Creepster for titles, IM Fell
    /// English for the rest). The script fonts themselves are separate <see cref="ScriptFonts"/> assets, loaded on demand.
    /// </summary>
    public sealed class LanguageFontTable : ScriptableObject
    {
        public FontAsset titleBase;
        public FontAsset bodyBase;
    }
}
