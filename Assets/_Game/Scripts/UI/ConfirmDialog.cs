using System;
using System.Collections.Generic;
using GraveyardShift.Core.Localization;
using UnityEngine.UIElements;

namespace GraveyardShift.UI
{
    /// <summary>
    /// The shared yes/no question (the Esc menu's "Leave now?", the title's "Start a new shift?", Options' reset). Built in
    /// code on whatever <c>host</c> it is given: a scrim over the host, a paper card with the text and two buttons. The
    /// safe answer ("no") has the focus, Enter and a click work, and the other children of the host are disabled while it
    /// is up so keyboard and gamepad navigation stay inside the card. One dialog per host at a time.
    /// </summary>
    public static class ConfirmDialog
    {
        /// <summary>The frame a dialog was last answered on (any way). Esc arrives as a cancel event and as the Pause action; whichever comes second on that frame must not step back again.</summary>
        public static int LastDismissFrame { get; private set; } = -1;

        public const string RootName = "ConfirmDialog", YesName = "ConfirmYes", NoName = "ConfirmNo", TextName = "ConfirmText";

        public static void Show(VisualElement host, string text, string yes, string no, Action onYes) => Show(host, text, yes, no, onYes, null);

        /// <summary>
        /// As above, with a callback for the "no" button (a real answer, e.g. the title's "Skip it"). Esc, B and
        /// <see cref="Dismiss"/> still just close the dialog and do not call <paramref name="onNo"/>.
        /// <paramref name="focusYes"/> puts the first focus on the yes button (default: the "no" button, the safe answer);
        /// <paramref name="dangerYes"/> styles yes as a destructive choice (default) or as a normal button.
        /// </summary>
        public static void Show(VisualElement host, string text, string yes, string no, Action onYes, Action onNo,
            bool focusYes = false, bool dangerYes = true)
        {
            if (host == null) return;
            Dismiss(host);

            // Everything already in the host stops taking focus and clicks until the answer.
            var disabled = new List<VisualElement>();
            foreach (var child in host.Children())
                if (child.enabledSelf) { child.SetEnabled(false); disabled.Add(child); }

            var scrim = new VisualElement { name = RootName };
            scrim.AddToClassList("gs-scrim");
            scrim.AddToClassList("gs-scrim-dialog");
            scrim.userData = new State { Disabled = disabled };

            var card = new VisualElement();
            card.AddToClassList("gs-panel");
            card.AddToClassList("gs-dialog");
            scrim.Add(card);

            var label = new Label(text) { name = TextName };
            label.AddToClassList("gs-text");
            label.AddToClassList("gs-dialog-text");
            card.Add(label);

            var row = new VisualElement();
            row.AddToClassList("gs-dialog-row");
            card.Add(row);

            var noButton = new Button(() =>
            {
                Dismiss(host);
                onNo?.Invoke();
            }) { text = no, name = NoName };
            noButton.AddToClassList("gs-btn");
            noButton.AddToClassList(LocBinder.FitClass);
            LocBinder.WatchFit(noButton); // their text comes from the constructor, not a binder: fit them on layout too
            var yesButton = new Button(() =>
            {
                Dismiss(host);
                onYes?.Invoke();
            }) { text = yes, name = YesName };
            yesButton.AddToClassList("gs-btn");
            yesButton.AddToClassList(LocBinder.FitClass);
            LocBinder.WatchFit(yesButton);
            if (dangerYes) yesButton.AddToClassList("gs-btn-danger");
            row.Add(yesButton);
            row.Add(noButton);

            // Esc / B answers no.
            scrim.RegisterCallback<NavigationCancelEvent>(e => { Dismiss(host); e.StopPropagation(); });
            host.Add(scrim);
            var first = focusYes ? yesButton : noButton;
            scrim.schedule.Execute(() => first.Focus()).StartingIn(0);
            first.Focus();
        }

        /// <summary>What a dialog remembers on its scrim: the host children it disabled, and (for <see cref="ShowKeys"/>) the binder that keeps its texts in the language.</summary>
        sealed class State
        {
            public List<VisualElement> Disabled;
            public LocBinder Binder;
        }

        /// <summary>
        /// As <see cref="Show(VisualElement, string, string, string, Action, Action, bool, bool)"/>, with the three texts given as
        /// table keys: they are looked up now and again on every language change while the dialog is up (the binder stops
        /// listening when the dialog closes or its panel goes).
        /// </summary>
        public static void ShowKeys(VisualElement host, string textKey, string yesKey, string noKey, Action onYes, Action onNo = null,
            bool focusYes = false, bool dangerYes = true)
        {
            Show(host, Loc.Get(textKey), Loc.Get(yesKey), Loc.Get(noKey), onYes, onNo, focusYes, dangerYes);
            var scrim = host?.Q(RootName);
            if (scrim == null || !(scrim.userData is State state)) return;
            var binder = new LocBinder();
            binder.Bind(scrim.Q<Label>(TextName), textKey);
            binder.Bind(scrim.Q<Button>(YesName), yesKey);
            binder.Bind(scrim.Q<Button>(NoName), noKey);
            state.Binder = binder;
            scrim.RegisterCallback<DetachFromPanelEvent>(_ => binder.Dispose()); // a scene unloaded with the question up
        }

        /// <summary>True while a dialog is up on the host.</summary>
        public static bool IsShowing(VisualElement host) => host != null && host.Q(RootName) != null;

        /// <summary>The question being asked (null when none).</summary>
        public static string Text(VisualElement host) => host?.Q<Label>(TextName)?.text;

        /// <summary>Closes the dialog as a "no" and gives the host its focus and clicks back. False when none was up.</summary>
        public static bool Dismiss(VisualElement host)
        {
            var scrim = host?.Q(RootName);
            if (scrim == null) return false;
            LastDismissFrame = UnityEngine.Time.frameCount;
            var panel = scrim.panel;
            panel?.focusController?.focusedElement?.Blur();
            if (scrim.userData is State state)
            {
                state.Binder?.Dispose();
                foreach (var el in state.Disabled) el.SetEnabled(true);
            }
            scrim.RemoveFromHierarchy();
            return true;
        }
    }
}
