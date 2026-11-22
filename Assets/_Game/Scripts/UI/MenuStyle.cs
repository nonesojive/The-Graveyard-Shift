using UnityEngine.UIElements;

namespace GraveyardShift.UI
{
    /// <summary>
    /// The menus' font (title/save/options Task 6): IM Fell English for the title's menu, the Esc menu, Options and the
    /// confirm dialog. The font itself is owned by one rule in <c>GraveyardTheme.tss</c> (<c>.gs-menu-font</c>, pointing
    /// at <c>Art/Fonts/FA_IMFellEnglish.asset</c>); a screen puts the class on the element its menus live under and
    /// everything below inherits it. Change the menu font there, nowhere else.
    /// </summary>
    public static class MenuStyle
    {
        public const string FontClass = "gs-menu-font";

        public static void UseMenuFont(VisualElement root) => root?.AddToClassList(FontClass);
    }
}
