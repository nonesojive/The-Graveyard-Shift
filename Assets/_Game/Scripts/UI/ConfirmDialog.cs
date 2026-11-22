using System;
using System.Collections.Generic;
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

        public static void Show(VisualElement host, string text, string yes, string no, Action onYes)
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
            scrim.userData = disabled;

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

            var noButton = new Button(() => Dismiss(host)) { text = no, name = NoName };
            noButton.AddToClassList("gs-btn");
            var yesButton = new Button(() =>
            {
                Dismiss(host);
                onYes?.Invoke();
            }) { text = yes, name = YesName };
            yesButton.AddToClassList("gs-btn");
            yesButton.AddToClassList("gs-btn-danger");
            row.Add(yesButton);
            row.Add(noButton);

            // Esc / B answers no.
            scrim.RegisterCallback<NavigationCancelEvent>(e => { Dismiss(host); e.StopPropagation(); });
            host.Add(scrim);
            scrim.schedule.Execute(() => noButton.Focus()).StartingIn(0);
            noButton.Focus();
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
            if (scrim.userData is List<VisualElement> disabled)
                foreach (var el in disabled) el.SetEnabled(true);
            scrim.RemoveFromHierarchy();
            return true;
        }
    }
}
