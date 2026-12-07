using System;
using UnityEngine.InputSystem;

namespace GraveyardShift.Gameplay.Player
{
    /// <summary>
    /// Keyboard and mouse rebinding on the "Player" map of the shared <see cref="InputActionAsset"/>. The interactive
    /// rebind is the Input System's own; the pure part (<see cref="Apply"/>: set a binding's path, swapping with
    /// whatever already uses it) is separate so it is testable without a device. Overrides are saved as the asset's
    /// override JSON in <see cref="GameSettings.BindingOverridesJson"/>. Gamepad bindings are not rebound (spec
    /// non-goal). Pause (Esc) is never offered, and Esc cancels a rebind in progress, so there is always a way out.
    /// </summary>
    public static class Rebinding
    {
        /// <summary>The binding group that rebinding works in (conflicts are looked for inside it).</summary>
        public const string Group = "Keyboard&Mouse";

        static readonly string[] Rebindable =
            { "Move", "Jump", "Sprint", "Attack", "Interact", "Grasp", "Cast", "Raise", "NextMinionType", "Slot1", "Slot2", "Slot3", "Slot4" };

        static InputActionRebindingExtensions.RebindingOperation s_op;

        /// <summary>True while an interactive rebind waits for a press.</summary>
        public static bool InProgress => s_op != null;

        /// <summary>The actions the Options screen lists: Move (its four parts), Jump, Sprint, Attack, Interact, Grasp, Cast, Raise, NextMinionType, Slot1-4.
        /// Pause, Look and CycleTool (the wheel) are left out.</summary>
        public static bool CanRebind(InputAction a)
        {
            if (a == null) return false;
            return Array.IndexOf(Rebindable, a.name) >= 0;
        }

        /// <summary>True if the binding is a keyboard/mouse one that can be rebound (not a composite root, not another device).</summary>
        public static bool IsKeyboardMouseBinding(InputBinding b)
            => !b.isComposite && !string.IsNullOrEmpty(b.groups) && HasGroup(b.groups, Group);

        static bool HasGroup(string groups, string group)
        {
            foreach (var g in groups.Split(InputBinding.Separator))
                if (g == group) return true;
            return false;
        }

        /// <summary>Indices of the action's keyboard/mouse bindings (a composite's parts, a plain key, a mouse button).</summary>
        public static int[] KeyboardMouseBindings(InputAction a)
        {
            var list = new System.Collections.Generic.List<int>();
            var bs = a.bindings;
            for (int i = 0; i < bs.Count; i++)
                if (IsKeyboardMouseBinding(bs[i])) list.Add(i);
            return list.ToArray();
        }

        /// <summary>
        /// Sets binding <paramref name="bindingIndex"/> of <paramref name="a"/> to <paramref name="newPath"/>. If another
        /// keyboard/mouse binding of the same map already uses that path, it takes this binding's old path (a swap), so no
        /// two actions ever share a key. Returns the swapped partner's action, or null.
        /// </summary>
        public static InputAction Apply(InputAction a, int bindingIndex, string newPath)
        {
            var map = a.actionMap;
            string oldPath = a.bindings[bindingIndex].effectivePath;
            InputAction partner = null;
            if (map != null && oldPath != newPath)
            {
                var all = map.bindings;
                for (int i = 0; i < all.Count; i++)
                {
                    var b = all[i];
                    if (!IsKeyboardMouseBinding(b) || b.effectivePath != newPath) continue;
                    var other = map.FindAction(b.action);
                    if (other == null || (other == a && IndexIn(other, b) == bindingIndex)) continue;
                    other.ApplyBindingOverride(IndexIn(other, b), oldPath);
                    partner = other;
                    break;
                }
            }
            a.ApplyBindingOverride(bindingIndex, newPath);
            return partner;
        }

        static int IndexIn(InputAction action, InputBinding binding)
        {
            var bs = action.bindings;
            for (int i = 0; i < bs.Count; i++)
                if (bs[i].id == binding.id) return i;
            return -1;
        }

        /// <summary>
        /// Waits for the next key or mouse button and rebinds binding <paramref name="bindingIndex"/> of <paramref name="a"/>
        /// to it (swapping on a conflict, see <see cref="Apply"/>), then saves. Esc cancels. Mouse movement and wheel are
        /// ignored. <paramref name="onDone"/> runs on completion and on cancel. The action is disabled while it waits and
        /// enabled again after.
        /// </summary>
        public static void Start(InputAction a, int bindingIndex, Action onDone)
        {
            if (s_op != null) s_op.Cancel();
            bool wasEnabled = a.enabled;
            a.Disable();
            var asset = a.actionMap?.asset;
            s_op = a.PerformInteractiveRebinding(bindingIndex)
                .WithControlsHavingToMatchPath("<Keyboard>")
                .WithControlsHavingToMatchPath("<Mouse>")
                .WithControlsExcluding("<Mouse>/position")
                .WithControlsExcluding("<Mouse>/delta")
                .WithControlsExcluding("<Mouse>/scroll")
                .WithControlsExcluding("<Pointer>/position")
                .WithControlsExcluding("<Pointer>/delta")
                .WithCancelingThrough("<Keyboard>/escape")
                .OnApplyBinding((op, path) => Apply(a, bindingIndex, path))
                .OnComplete(op => Finish(a, asset, wasEnabled, true, onDone))
                .OnCancel(op => Finish(a, asset, wasEnabled, false, onDone))
                .Start();
        }

        /// <summary>The frame the last rebind ended on (done or cancelled): Esc cancels a rebind and fires Pause on that same frame.</summary>
        public static int LastEndFrame { get; private set; } = -1;

        /// <summary>True on the frame a rebind ends and while one waits: the menu ignores Pause then.</summary>
        public static bool EscIsSpoken => InProgress || LastEndFrame == UnityEngine.Time.frameCount
            || InputGate.DevOverlay || InputGate.DevOverlayClosedFrame >= UnityEngine.Time.frameCount - 1;

        /// <summary>Cancels a rebind that is waiting (no change, nothing saved).</summary>
        public static void Cancel() => s_op?.Cancel();

        static void Finish(InputAction a, InputActionAsset asset, bool wasEnabled, bool changed, Action onDone)
        {
            LastEndFrame = UnityEngine.Time.frameCount;
            s_op?.Dispose();
            s_op = null;
            if (wasEnabled) a.Enable();
            if (changed && asset != null) Save(asset);
            onDone?.Invoke();
        }

        /// <summary>Drops every override (the defaults come back) and saves that.</summary>
        public static void ResetAll(InputActionAsset asset)
        {
            asset.RemoveAllBindingOverrides();
            GameSettings.BindingOverridesJson = "";
        }

        /// <summary>Applies the saved overrides to the asset (none saved = the defaults).</summary>
        public static void Load(InputActionAsset asset)
        {
            string json = GameSettings.BindingOverridesJson;
            if (string.IsNullOrEmpty(json)) { asset.RemoveAllBindingOverrides(); return; }
            try { asset.LoadBindingOverridesFromJson(json); }
            catch (System.Exception e)
            {
                // A bad saved string (hand-edited prefs, a truncated write, an older format) must not break input.
                UnityEngine.Debug.LogWarning("Ignoring unreadable saved binding overrides: " + e.Message);
                asset.RemoveAllBindingOverrides();
                GameSettings.BindingOverridesJson = "";
            }
        }

        /// <summary>Saves the asset's current overrides.</summary>
        public static void Save(InputActionAsset asset)
            => GameSettings.BindingOverridesJson = asset.SaveBindingOverridesAsJson();
    }
}

