using GraveyardShift.Core.Audio;
using GraveyardShift.Gameplay.Audio;
using UnityEngine.UIElements;

namespace GraveyardShift.UI
{
    /// <summary>
    /// The menus' font (title/save/options Task 6): IM Fell English for the title's menu, the Esc menu, Options and the
    /// confirm dialog. The font itself is owned by one rule in <c>GraveyardTheme.tss</c> (<c>.gs-menu-font</c>, pointing
    /// at <c>Art/Fonts/FA_IMFellEnglish.asset</c>); a screen puts the class on the element its menus live under and
    /// everything below inherits it. Change the menu font there, nowhere else.
    /// Menu sounds (2026-11-23): <see cref="UseMenuSounds"/> on the same root gives every button under it a hover and a
    /// click, and every slider a tick, without each screen wiring its own.
    /// </summary>
    public static class MenuStyle
    {
        public const string FontClass = "gs-menu-font";
        const string SoundsClass = "gs-menu-sounds";

        public static void UseMenuFont(VisualElement root) => root?.AddToClassList(FontClass);

        /// <summary>Hover, click and slider sounds for everything under <paramref name="root"/> (call once per root).</summary>
        public static void UseMenuSounds(VisualElement root)
        {
            if (root == null || root.ClassListContains(SoundsClass)) return; // once per root, however often a screen rebuilds
            root.AddToClassList(SoundsClass);
            root.RegisterCallback<PointerEnterEvent>(e => { if (e.target is Button) GameAudio.Play(SoundId.UiHover); }, TrickleDown.TrickleDown);
            root.RegisterCallback<ClickEvent>(e => { if (e.target is Button) GameAudio.Play(SoundId.UiClick); }, TrickleDown.TrickleDown);
            root.RegisterCallback<ChangeEvent<float>>(_ => GameAudio.Play(SoundId.SliderTick));
        }
    }
}
