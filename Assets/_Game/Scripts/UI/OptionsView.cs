using System;
using System.Collections.Generic;
using GraveyardShift.Core.Audio;
using GraveyardShift.Gameplay.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace GraveyardShift.UI
{
    /// <summary>
    /// The Options screen (title/save/options Task 5): one view, used by the Esc menu and (Task 6) the title. UI Toolkit,
    /// built in code once, on first <see cref="Open"/>, inside whatever host element it is given; looks come from
    /// <c>GraveyardTheme.tss</c> (the <c>gs-*</c> classes), the paper-and-ink look of the tree and the report.
    /// Four tabs: Controls (sensitivity, field of view, invert Y, a row per key binding), Graphics (Windows only: display
    /// mode, resolution, vsync, frame cap; brightness for all), Audio (master, music, effects, ambience) and Comfort
    /// (camera shake, view sway). Every control is a focusable element, so arrows/Tab/Enter and a gamepad all reach it.
    /// <para>Sliders apply live and persist later: the setter runs with <see cref="GameSettings.DeferSave"/> (and the
    /// audio bus's) on, so a drag never rewrites PlayerPrefs per tick; the write happens 0.4 s after the last change, and
    /// on <see cref="Close"/>. Buttons (toggles, choices, bindings) save at once, they are rare. Closed, the view is
    /// <c>display:none</c> and has no per-frame work.</para>
    /// </summary>
    public sealed class OptionsView
    {
        const int TabTotal = 4;
        public int TabCount => TabTotal;
        static readonly string[] TabNames = { "Controls", "Graphics", "Audio", "Comfort" };
        const long FlushDelayMs = 400;

        readonly VisualElement _host;
        readonly InputActionAsset _actions;
        readonly bool _windows;
        readonly List<Action> _refresh = new();
        readonly Button[] _tabs = new Button[TabTotal];
        readonly VisualElement[] _panes = new VisualElement[TabTotal];
        VisualElement _root;
        ScrollView _scroll;
        IVisualElementScheduledItem _flush;
        Action _onClose;
        bool _rebinding;

        public OptionsView(VisualElement host, InputActionAsset actions, bool showWindowsGraphics)
        {
            _host = host;
            _actions = actions;
            _windows = showWindowsGraphics;
        }

        public bool IsOpen { get; private set; }

        /// <summary>The element that holds the screen (null until the first Open).</summary>
        public VisualElement Root => _root;

        /// <summary>Esc / the gamepad's B (a cancel event inside the view) closes it. The Esc menu turns this off: the HUD's
        /// Pause routing owns Esc there and closes one screen at a time.</summary>
        public bool CloseOnCancel { get; set; } = true;

        public int SelectedTab { get; private set; } = -1;

        /// <summary>True while a rebind waits for a key.</summary>
        public bool IsRebinding => _rebinding;

        public void Open(Action onClose)
        {
            if (IsOpen) return;
            Build();
            _onClose = onClose;
            IsOpen = true;
            _root.style.display = DisplayStyle.Flex;
            SelectTab(0);
            RefreshAll();
            _root.schedule.Execute(() => { if (IsOpen) _tabs[SelectedTab].Focus(); }).StartingIn(0);
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            if (_rebinding) GraveyardShift.Gameplay.Player.Rebinding.Cancel();
            ConfirmDialog.Dismiss(_root);
            _flush?.Pause();
            Flush();
            UpgradeTreeView.ReleasePointerAndFocus(_root);
            _root.style.display = DisplayStyle.None;
            var cb = _onClose;
            _onClose = null;
            cb?.Invoke();
        }

        /// <summary>Shows tab <paramref name="i"/> (0 Controls, 1 Graphics, 2 Audio, 3 Comfort).</summary>
        public void SelectTab(int i)
        {
            if (_root == null) return;
            i = Mathf.Clamp(i, 0, TabTotal - 1);
            SelectedTab = i;
            for (int t = 0; t < TabTotal; t++)
            {
                _panes[t].style.display = t == i ? DisplayStyle.Flex : DisplayStyle.None;
                if (t == i) _tabs[t].AddToClassList("gs-tab-on"); else _tabs[t].RemoveFromClassList("gs-tab-on");
            }
            _scroll.scrollOffset = Vector2.zero;
        }

        /// <summary>Re-reads every control from the settings (after a reset, a rebind or a tab change).</summary>
        public void RefreshAll()
        {
            foreach (var r in _refresh) r();
        }

        // ───────────────────────── persistence ─────────────────────────

        void Live(Action set)
        {
            GameSettings.DeferSave = true;
            AudioBus.DeferSave = true;
            try { set(); }
            finally { GameSettings.DeferSave = false; AudioBus.DeferSave = false; }
            if (_flush == null) _flush = _root.schedule.Execute(Flush);
            _flush.ExecuteLater(FlushDelayMs);
        }

        void Flush()
        {
            GameSettings.FlushPending();
            AudioBus.FlushPending();
        }

        // ───────────────────────── building ─────────────────────────

        void Build()
        {
            if (_root != null) return;
            _root = new VisualElement { name = "OptionsView" };
            _root.AddToClassList("gs-scrim");
            _root.style.display = DisplayStyle.None;
            _root.RegisterCallback<NavigationCancelEvent>(e =>
            {
                if (!CloseOnCancel || _rebinding || GraveyardShift.Gameplay.Player.Rebinding.EscIsSpoken || ConfirmDialog.IsShowing(_root)) return;
                Close();
                e.StopPropagation();
            });
            _host.Add(_root);

            var panel = new VisualElement { name = "OptionsPanel" };
            panel.AddToClassList("gs-panel");
            panel.AddToClassList("gs-options");
            _root.Add(panel);

            var title = new Label("OPTIONS");
            title.AddToClassList("gs-title");
            panel.Add(title);

            var tabRow = new VisualElement();
            tabRow.AddToClassList("gs-tabs");
            panel.Add(tabRow);
            for (int i = 0; i < TabTotal; i++)
            {
                int index = i;
                var tab = new Button(() => SelectTab(index)) { text = TabNames[i], name = "Opt_Tab_" + TabNames[i] };
                tab.AddToClassList("gs-tab");
                tab.RegisterCallback<FocusInEvent>(_ => { if (SelectedTab != index) SelectTab(index); });
                tabRow.Add(tab);
                _tabs[i] = tab;
            }

            _scroll = new ScrollView(ScrollViewMode.Vertical) { name = "OptionsScroll" };
            _scroll.AddToClassList("gs-options-scroll");
            _scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            panel.Add(_scroll);
            for (int i = 0; i < TabTotal; i++)
            {
                _panes[i] = new VisualElement { name = "Opt_Pane_" + TabNames[i] };
                _panes[i].style.display = DisplayStyle.None;
                _scroll.Add(_panes[i]);
            }
            BuildControls(_panes[0]);
            BuildGraphics(_panes[1]);
            BuildAudio(_panes[2]);
            BuildComfort(_panes[3]);

            var footer = new VisualElement();
            footer.AddToClassList("gs-footer");
            panel.Add(footer);
            var reset = new Button(AskReset) { text = "Reset to defaults", name = "Opt_Reset" };
            reset.AddToClassList("gs-btn");
            footer.Add(reset);
            var back = new Button(Close) { text = "Back", name = "Opt_Back" };
            back.AddToClassList("gs-btn");
            footer.Add(back);
        }

        void AskReset()
        {
            ConfirmDialog.Show(_root, "Reset every option and key to its default?", "Reset", "Keep", () =>
            {
                if (_rebinding) GraveyardShift.Gameplay.Player.Rebinding.Cancel(); // a key still being chosen must not outlive the reset
                GameSettings.ResetToDefaults();
                if (_actions != null) GraveyardShift.Gameplay.Player.Rebinding.ResetAll(_actions);
                RefreshAll();
                _root.schedule.Execute(() => _tabs[SelectedTab].Focus()).StartingIn(0);
            });
        }

        VisualElement Row(VisualElement pane, string label)
        {
            var row = new VisualElement();
            row.AddToClassList("gs-row");
            var l = new Label(label);
            l.AddToClassList("gs-text");
            l.AddToClassList("gs-row-label");
            row.Add(l);
            pane.Add(row);
            row.RegisterCallback<FocusInEvent>(_ => _scroll.ScrollTo(row));
            return row;
        }

        static void Heading(VisualElement pane, string text)
        {
            var h = new Label(text);
            h.AddToClassList("gs-heading");
            pane.Add(h);
        }

        static void Note(VisualElement pane, string text)
        {
            var n = new Label(text);
            n.AddToClassList("gs-dim");
            n.AddToClassList("gs-note");
            pane.Add(n);
        }

        Slider AddSlider(VisualElement pane, string name, string label, float min, float max, Func<float> get, Action<float> set,
            Func<float, string> format, bool whole = false)
        {
            var row = Row(pane, label);
            var slider = new Slider(min, max) { name = name };
            slider.AddToClassList("gs-slider");
            var value = new Label();
            value.AddToClassList("gs-value");
            row.Add(slider);
            row.Add(value);
            slider.RegisterValueChangedCallback(e =>
            {
                float v = whole ? Mathf.Round(e.newValue) : e.newValue;
                if (whole && v != e.newValue) slider.SetValueWithoutNotify(v);
                Live(() => set(v));
                value.text = format(get());
            });
            _refresh.Add(() =>
            {
                slider.SetValueWithoutNotify(get());
                value.text = format(get());
            });
            return slider;
        }

        /// <summary>A button that steps through <paramref name="count"/> choices: click or Enter goes forward, left and right step.</summary>
        Button AddChoice(VisualElement pane, string name, string label, int count, Func<int> get, Action<int> set, Func<int, string> text,
            Action afterChange = null)
        {
            var row = Row(pane, label);
            var button = new Button { name = name };
            button.AddToClassList("gs-btn");
            button.AddToClassList("gs-choice");
            row.Add(button);
            void Step(int d)
            {
                if (count <= 0) return;
                set(((get() + d) % count + count) % count);
                RefreshAll();
                afterChange?.Invoke();
            }
            button.clicked += () => Step(1);
            button.RegisterCallback<NavigationMoveEvent>(e =>
            {
                if (e.direction == NavigationMoveEvent.Direction.Left) Step(-1);
                else if (e.direction == NavigationMoveEvent.Direction.Right) Step(1);
                else return;
                e.StopPropagation();
            });
            _refresh.Add(() =>
            {
                button.text = count > 0 ? text(Mathf.Clamp(get(), 0, count - 1)) : "Default";
                row.SetEnabled(count > 0);
            });
            return button;
        }

        Button AddToggle(VisualElement pane, string name, string label, Func<bool> get, Action<bool> set)
            => AddChoice(pane, name, label, 2, () => get() ? 1 : 0, v => set(v == 1), v => v == 1 ? "On" : "Off");

        // ───────────────────────── Controls ─────────────────────────

        static readonly string[] BindingOrder = { "Move", "Jump", "Sprint", "Attack", "Interact", "Grasp", "Slot1", "Slot2", "Slot3", "Slot4" };

        static string ActionLabel(string action) => action switch
        {
            "Jump" => "Jump",
            "Sprint" => "Sprint",
            "Attack" => "Dig, swing (hold)",
            "Interact" => "Interact, pick up, toss",
            "Grasp" => "The Grasp (hold)",
            "Slot1" => "Hands",
            "Slot2" => "Digging tool",
            "Slot3" => "Axe",
            "Slot4" => "Pickaxe",
            _ => action,
        };

        static string PartLabel(string part) => part switch
        {
            "up" => "Move forward",
            "down" => "Move back",
            "left" => "Move left",
            "right" => "Move right",
            _ => "Move " + part,
        };

        void BuildControls(VisualElement pane)
        {
            Heading(pane, "LOOKING AROUND");
            AddSlider(pane, "Opt_Sensitivity", "Mouse sensitivity", 0.1f, 5f,
                () => GameSettings.MouseSensitivity, v => GameSettings.MouseSensitivity = v, v => v.ToString("0.00"));
            AddSlider(pane, "Opt_Fov", "Field of view", 60f, 110f,
                () => GameSettings.FieldOfView, v => GameSettings.FieldOfView = v, v => Mathf.RoundToInt(v) + "°", whole: true);
            AddToggle(pane, "Opt_InvertToggle", "Invert Y axis", () => GameSettings.InvertY, v => GameSettings.InvertY = v);

            Heading(pane, "KEYS");
            var map = _actions != null ? _actions.FindActionMap("Player", false) : null;
            if (map == null) { Note(pane, "Key bindings are not available here."); return; }
            var used = new HashSet<string>();
            foreach (var actionName in BindingOrder)
            {
                var action = map.FindAction(actionName, false);
                if (action == null || !GraveyardShift.Gameplay.Player.Rebinding.CanRebind(action)) continue;
                foreach (int index in GraveyardShift.Gameplay.Player.Rebinding.KeyboardMouseBindings(action))
                    AddBindingRow(pane, action, index, used);
            }
            Note(pane, "Esc opens the menu and the mouse wheel changes tool. Neither can be changed. Press Esc while choosing a key to cancel.");
        }

        void AddBindingRow(VisualElement pane, InputAction action, int index, HashSet<string> used)
        {
            var binding = action.bindings[index];
            string label = action.name == "Move" ? PartLabel(binding.name) : ActionLabel(action.name);
            if (!used.Add(label)) label += " (alt)"; // WASD and the arrow keys both bind Move
            var row = Row(pane, label);
            var button = new Button { name = $"Opt_Bind_{action.name}_{index}" };
            button.AddToClassList("gs-btn");
            button.AddToClassList("gs-choice");
            row.Add(button);
            button.clicked += () =>
            {
                if (_rebinding) return;
                _rebinding = true;
                button.text = "Press a key…";
                GraveyardShift.Gameplay.Player.Rebinding.Start(action, index, () =>
                {
                    _rebinding = false;
                    RefreshAll();
                });
            };
            _refresh.Add(() =>
            {
                if (!_rebinding) button.text = action.GetBindingDisplayString(index);
            });
        }

        // ───────────────────────── Graphics ─────────────────────────

        static readonly int[] FrameCaps = { 0, 30, 60, 90, 120, 144, 165, 240, 360 };

        static readonly (FullScreenMode mode, string text)[] Modes =
        {
            (FullScreenMode.ExclusiveFullScreen, "Fullscreen"),
            (FullScreenMode.FullScreenWindow, "Borderless window"),
            (FullScreenMode.Windowed, "Windowed"),
        };

        void BuildGraphics(VisualElement pane)
        {
            Heading(pane, "PICTURE");
            var quality = new Label("Quality: " + (_windows ? "PC" : "Browser"));
            quality.AddToClassList("gs-text");
            quality.AddToClassList("gs-note");
            pane.Add(quality);
            AddSlider(pane, "Opt_Brightness", "Brightness", GameSettings.MinBrightness, GameSettings.MaxBrightness,
                () => GameSettings.Brightness, v => GameSettings.Brightness = v,
                v => (v > 0.005f ? "+" : "") + v.ToString("0.00") + " EV");
            if (!_windows) { Note(pane, "The browser keeps its own window and frame rate."); return; }

            Heading(pane, "WINDOW");
            AddChoice(pane, "Opt_DisplayMode", "Display mode", Modes.Length,
                () =>
                {
                    var current = GameSettings.DisplayChosen ? GameSettings.DisplayMode : Screen.fullScreenMode;
                    for (int i = 0; i < Modes.Length; i++) if (Modes[i].mode == current) return i;
                    return 1;
                },
                i => GameSettings.DisplayMode = Modes[i].mode, i => Modes[i].text);

            // One entry per distinct size, the fastest refresh rate of each.
            var sizes = new List<int>();
            var all = Screen.resolutions;
            for (int i = 0; i < all.Length; i++)
            {
                if (sizes.Count > 0 && all[sizes[^1]].width == all[i].width && all[sizes[^1]].height == all[i].height) sizes[^1] = i;
                else sizes.Add(i);
            }
            AddChoice(pane, "Opt_Resolution", "Resolution", sizes.Count,
                () =>
                {
                    int chosen = GameSettings.ResolutionIndex;
                    int w = chosen >= 0 && chosen < all.Length ? all[chosen].width : Screen.width;
                    int h = chosen >= 0 && chosen < all.Length ? all[chosen].height : Screen.height;
                    for (int i = 0; i < sizes.Count; i++) if (all[sizes[i]].width == w && all[sizes[i]].height == h) return i;
                    return sizes.Count - 1;
                },
                i => GameSettings.ResolutionIndex = sizes[i], i => all[sizes[i]].width + " × " + all[sizes[i]].height);

            AddToggle(pane, "Opt_VSyncToggle", "Vertical sync", () => GameSettings.VSync, v => GameSettings.VSync = v);
            var cap = AddChoice(pane, "Opt_FrameCap", "Frame rate cap", FrameCaps.Length,
                () =>
                {
                    int best = 0;
                    for (int i = 0; i < FrameCaps.Length; i++)
                        if (Mathf.Abs(FrameCaps[i] - GameSettings.FrameCap) < Mathf.Abs(FrameCaps[best] - GameSettings.FrameCap)) best = i;
                    return best;
                },
                i => GameSettings.FrameCap = FrameCaps[i], i => FrameCaps[i] == 0 ? "Off" : FrameCaps[i] + " fps");
            _refresh.Add(() => cap.parent.SetEnabled(!GameSettings.VSync)); // the cap is ignored while vsync is on
        }

        // ───────────────────────── Audio ─────────────────────────

        void BuildAudio(VisualElement pane)
        {
            Heading(pane, "VOLUME");
            AddVolume(pane, "Opt_Master", "Master", AudioBus.Channel.Master);
            AddVolume(pane, "Opt_Music", "Music", AudioBus.Channel.Music);
            AddVolume(pane, "Opt_Effects", "Effects", AudioBus.Channel.Effects);
            AddVolume(pane, "Opt_Ambience", "Ambience", AudioBus.Channel.Ambience);
        }

        void AddVolume(VisualElement pane, string name, string label, AudioBus.Channel channel)
            => AddSlider(pane, name, label, 0f, 1f, () => AudioBus.Get(channel), v => AudioBus.Set(channel, v),
                v => Mathf.RoundToInt(v * 100f) + "%");

        // ───────────────────────── Comfort ─────────────────────────

        void BuildComfort(VisualElement pane)
        {
            Heading(pane, "COMFORT");
            AddToggle(pane, "Opt_ShakeToggle", "Camera shake on a blow", () => GameSettings.CameraShake, v => GameSettings.CameraShake = v);
            AddToggle(pane, "Opt_SwayToggle", "Held props sway", () => GameSettings.ViewSway, v => GameSettings.ViewSway = v);
            Note(pane, "Off holds the view and the lantern still.");
        }
    }
}
