using System;
using System.Collections.Generic;
using GraveyardShift.Core.Audio;
using GraveyardShift.Core.Localization;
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
    /// Four tabs: Controls (language, sensitivity, field of view, invert Y, a row per key binding), Graphics (Windows only:
    /// display mode, resolution, vsync, frame cap; brightness for all), Audio (master, music, effects, ambience) and Comfort
    /// (camera shake, view sway). Every control is a focusable element, so arrows/Tab/Enter and a gamepad all reach it.
    /// <para>Sliders apply live and persist later: the setter runs with <see cref="GameSettings.DeferSave"/> (and the
    /// audio bus's) on, so a drag never rewrites PlayerPrefs per tick; the write happens 0.4 s after the last change, and
    /// on <see cref="Close"/>. Buttons (toggles, choices, bindings) save at once, they are rare. Closed, the view is
    /// <c>display:none</c> and has no per-frame work.</para>
    /// <para>All text is looked up by key (<see cref="Loc"/>) through a <see cref="LocBinder"/>, which sets it again when
    /// the language changes while the screen is open. Key caps come from the Input System's display strings, and the
    /// language names are written in their own language, so neither is a key. The Language row lists only the
    /// languages that have a table (<see cref="Loc.HasTable"/>).</para>
    /// </summary>
    public sealed class OptionsView
    {
        const int TabTotal = 4;
        public int TabCount => TabTotal;
        /// <summary>Only names the tab and pane elements (tests find them by these); the visible text is <see cref="TabKeys"/>.</summary>
        static readonly string[] TabNames = { "Controls", "Graphics", "Audio", "Comfort" };
        static readonly string[] TabKeys =
        {
            L.Key("options.tab.controls"), L.Key("options.tab.graphics"), L.Key("options.tab.audio"), L.Key("options.tab.comfort"),
        };
        const long FlushDelayMs = 400;

        readonly VisualElement _host;
        readonly InputActionAsset _actions;
        readonly bool _windows;
        readonly List<Action> _refresh = new();
        readonly Button[] _tabs = new Button[TabTotal];
        readonly VisualElement[] _panes = new VisualElement[TabTotal];
        readonly List<LanguageInfo> _languages = new();
        LocBinder _binder;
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
            LanguageFonts.PinLanguageRow(true); // the Language row draws each listed name in its own script
            _binder.Attach();
            _binder.Refresh(); // the language may have changed while the screen was closed
            _root.style.display = DisplayStyle.Flex;
            SelectTab(0);
            RefreshAll();
            _root.schedule.Execute(() => { if (IsOpen) _tabs[SelectedTab].Focus(); }).StartingIn(0);
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            LanguageFonts.PinLanguageRow(false);
            _binder.Dispose();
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
            _binder = new LocBinder();
            _binder.OnChange(RefreshAll); // choices and values are looked up in their refresh functions
            _root = new VisualElement { name = "OptionsView" };
            _root.AddToClassList("gs-scrim");
            _root.style.display = DisplayStyle.None;
            _root.RegisterCallback<NavigationCancelEvent>(e =>
            {
                if (!CloseOnCancel || _rebinding || GraveyardShift.Gameplay.Player.Rebinding.EscIsSpoken || ConfirmDialog.IsShowing(_root)) return;
                Close();
                e.StopPropagation();
            });
            _root.RegisterCallback<DetachFromPanelEvent>(_ => { _binder.Dispose(); LanguageFonts.PinLanguageRow(false); }); // a scene unloaded with Options open
            _host.Add(_root);

            var panel = new VisualElement { name = "OptionsPanel" };
            panel.AddToClassList("gs-panel");
            panel.AddToClassList("gs-options");
            _root.Add(panel);

            var title = new Label();
            title.AddToClassList("gs-title");
            _binder.Bind(title, L.Key("options.title"));
            panel.Add(title);

            var tabRow = new VisualElement();
            tabRow.AddToClassList("gs-tabs");
            panel.Add(tabRow);
            for (int i = 0; i < TabTotal; i++)
            {
                int index = i;
                var tab = new Button(() => SelectTab(index)) { name = "Opt_Tab_" + TabNames[i] };
                _binder.Bind(tab, TabKeys[i]);
                tab.AddToClassList("gs-tab");
                tab.AddToClassList(LocBinder.FitClass);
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
            var reset = new Button(AskReset) { name = "Opt_Reset" };
            _binder.Bind(reset, L.Key("options.reset"));
            reset.AddToClassList("gs-btn");
            reset.AddToClassList(LocBinder.FitClass);
            footer.Add(reset);
            var back = new Button(Close) { name = "Opt_Back" };
            _binder.Bind(back, L.Key("options.back"));
            back.AddToClassList("gs-btn");
            back.AddToClassList(LocBinder.FitClass);
            footer.Add(back);
        }

        void AskReset()
        {
            ConfirmDialog.Show(_root, Loc.Get("options.reset.confirm"), Loc.Get("options.reset.yes"), Loc.Get("options.reset.no"), () =>
            {
                if (_rebinding) GraveyardShift.Gameplay.Player.Rebinding.Cancel(); // a key still being chosen must not outlive the reset
                GameSettings.ResetToDefaults();
                if (_actions != null) GraveyardShift.Gameplay.Player.Rebinding.ResetAll(_actions);
                Loc.SetLanguage(LanguagePick.Resolve(GameSettings.Language, Application.systemLanguage, Loc.HasTable)); // the language is back to Auto
                RefreshAll();
                _root.schedule.Execute(() => _tabs[SelectedTab].Focus()).StartingIn(0);
            });
        }

        VisualElement Row(VisualElement pane, string key)
        {
            var l = new Label();
            _binder.Bind(l, key);
            return RowWith(pane, l);
        }

        VisualElement RowText(VisualElement pane, Func<string> text)
        {
            var l = new Label();
            _binder.BindText(l, text);
            return RowWith(pane, l);
        }

        VisualElement RowWith(VisualElement pane, Label l)
        {
            var row = new VisualElement();
            row.AddToClassList("gs-row");
            l.AddToClassList("gs-text");
            l.AddToClassList("gs-row-label");
            row.Add(l);
            pane.Add(row);
            row.RegisterCallback<FocusInEvent>(_ => _scroll.ScrollTo(row));
            return row;
        }

        void Heading(VisualElement pane, string key)
        {
            var h = new Label();
            h.AddToClassList("gs-heading");
            _binder.Bind(h, key);
            pane.Add(h);
        }

        void Note(VisualElement pane, string key)
        {
            var n = new Label();
            n.AddToClassList("gs-dim");
            n.AddToClassList("gs-note");
            _binder.Bind(n, key);
            pane.Add(n);
        }

        Slider AddSlider(VisualElement pane, string name, string labelKey, float min, float max, Func<float> get, Action<float> set,
            Func<float, string> format, bool whole = false)
        {
            var row = Row(pane, labelKey);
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
        Button AddChoice(VisualElement pane, string name, string labelKey, int count, Func<int> get, Action<int> set, Func<int, string> text,
            Action afterChange = null)
        {
            var row = Row(pane, labelKey);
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
                button.text = count > 0 ? text(Mathf.Clamp(get(), 0, count - 1)) : Loc.Get("options.default");
                row.SetEnabled(count > 0);
            });
            return button;
        }

        Button AddToggle(VisualElement pane, string name, string labelKey, Func<bool> get, Action<bool> set)
            => AddChoice(pane, name, labelKey, 2, () => get() ? 1 : 0, v => set(v == 1), v => v == 1 ? Loc.Get("options.on") : Loc.Get("options.off"));

        // ───────────────────────── Controls ─────────────────────────

        static readonly string[] BindingOrder = { "Move", "Jump", "Sprint", "Attack", "Interact", "Grasp", "Cast", "Raise", "NextMinionType", "Slot1", "Slot2", "Slot3", "Slot4" };

        /// <summary>The key of an action's row label (null for an action this screen has no name for).</summary>
        static string ActionKey(string action) => action switch
        {
            "Jump" => L.Key("options.bind.jump"),
            "Sprint" => L.Key("options.bind.sprint"),
            "Attack" => L.Key("options.bind.attack"),
            "Interact" => L.Key("options.bind.interact"),
            "Grasp" => L.Key("options.bind.grasp"),
            "Cast" => L.Key("options.bind.cast"),
            "Raise" => L.Key("options.bind.raise"),
            "NextMinionType" => L.Key("options.bind.next_minion"),
            "Slot1" => L.Key("options.bind.hands"),
            "Slot2" => L.Key("options.bind.digtool"),
            "Slot3" => L.Key("options.bind.axe"),
            "Slot4" => L.Key("options.bind.pickaxe"),
            _ => null,
        };

        static string PartKey(string part) => part switch
        {
            "up" => L.Key("options.bind.move.up"),
            "down" => L.Key("options.bind.move.down"),
            "left" => L.Key("options.bind.move.left"),
            "right" => L.Key("options.bind.move.right"),
            _ => null,
        };

        /// <summary>The languages the choice lists after Auto: every shipped one, the pseudo-language only in the editor and development builds.</summary>
        static bool Listed(LanguageInfo info) =>
            Loc.HasTable(info.Code) && (info.Code != Languages.Pseudo || Application.isEditor || Debug.isDebugBuild);

        void BuildControls(VisualElement pane)
        {
            _languages.Clear();
            var all = Languages.All;
            for (int i = 0; i < all.Count; i++)
                if (Listed(all[i])) _languages.Add(all[i]);
            AddChoice(pane, "Opt_Language", L.Key("options.language"), _languages.Count + 1,
                () =>
                {
                    string code = GameSettings.Language;
                    for (int i = 0; i < _languages.Count; i++) if (_languages[i].Code == code) return i + 1;
                    return 0;
                },
                i =>
                {
                    string code = i == 0 ? "" : _languages[i - 1].Code;
                    GameSettings.Language = code;
                    Loc.SetLanguage(LanguagePick.Resolve(code, Application.systemLanguage, Loc.HasTable));
                },
                i => i == 0 ? Loc.Get("options.language.auto") : _languages[i - 1].NativeName);

            Heading(pane, L.Key("options.heading.looking"));
            AddSlider(pane, "Opt_Sensitivity", L.Key("options.row.sensitivity"), 0.1f, 5f,
                () => GameSettings.MouseSensitivity, v => GameSettings.MouseSensitivity = v, v => v.ToString("0.00"));
            AddSlider(pane, "Opt_Fov", L.Key("options.row.fov"), 60f, 110f,
                () => GameSettings.FieldOfView, v => GameSettings.FieldOfView = v, v => Mathf.RoundToInt(v) + "°", whole: true);
            AddToggle(pane, "Opt_InvertToggle", L.Key("options.row.invert"), () => GameSettings.InvertY, v => GameSettings.InvertY = v);

            Heading(pane, L.Key("options.heading.keys"));
            var map = _actions != null ? _actions.FindActionMap("Player", false) : null;
            if (map == null) { Note(pane, L.Key("options.note.nokeys")); return; }
            var used = new HashSet<string>();
            foreach (var actionName in BindingOrder)
            {
                var action = map.FindAction(actionName, false);
                if (action == null || !GraveyardShift.Gameplay.Player.Rebinding.CanRebind(action)) continue;
                foreach (int index in GraveyardShift.Gameplay.Player.Rebinding.KeyboardMouseBindings(action))
                    AddBindingRow(pane, action, index, used);
            }
            Note(pane, L.Key("options.note.fixedkeys"));
        }

        void AddBindingRow(VisualElement pane, InputAction action, int index, HashSet<string> used)
        {
            var binding = action.bindings[index];
            bool move = action.name == "Move";
            string part = binding.name;
            string actionName = action.name;
            string key = move ? PartKey(part) : ActionKey(actionName);
            string id = key ?? (move ? "move:" + part : actionName);
            bool alt = !used.Add(id); // WASD and the arrow keys both bind Move
            var row = RowText(pane, () =>
            {
                string text = key != null ? Loc.Get(key)
                    : move ? Loc.Format("options.bind.move.other", ("part", part))
                    : actionName;
                return alt ? Loc.Format("options.bind.alt", ("label", text)) : text;
            });
            var button = new Button { name = $"Opt_Bind_{action.name}_{index}" };
            button.AddToClassList("gs-btn");
            button.AddToClassList("gs-choice");
            row.Add(button);
            button.clicked += () =>
            {
                if (_rebinding) return;
                _rebinding = true;
                button.text = Loc.Get("options.bind.press");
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

        static readonly (FullScreenMode mode, string key)[] Modes =
        {
            (FullScreenMode.ExclusiveFullScreen, L.Key("options.mode.fullscreen")),
            (FullScreenMode.FullScreenWindow, L.Key("options.mode.borderless")),
            (FullScreenMode.Windowed, L.Key("options.mode.windowed")),
        };

        void BuildGraphics(VisualElement pane)
        {
            Heading(pane, L.Key("options.heading.picture"));
            var quality = new Label();
            quality.AddToClassList("gs-text");
            quality.AddToClassList("gs-note");
            _binder.BindFormat(quality, "options.quality",
                () => new (string, object)[] { ("level", _windows ? Loc.Get("options.quality.pc") : Loc.Get("options.quality.browser")) });
            pane.Add(quality);
            AddSlider(pane, "Opt_Brightness", L.Key("options.row.brightness"), GameSettings.MinBrightness, GameSettings.MaxBrightness,
                () => GameSettings.Brightness, v => GameSettings.Brightness = v,
                v => Loc.Format("options.value.ev", ("value", (v > 0.005f ? "+" : "") + v.ToString("0.00"))));
            if (!_windows) { Note(pane, L.Key("options.note.browser")); return; }

            Heading(pane, L.Key("options.heading.window"));
            AddChoice(pane, "Opt_DisplayMode", L.Key("options.row.displaymode"), Modes.Length,
                () =>
                {
                    var current = GameSettings.DisplayChosen ? GameSettings.DisplayMode : Screen.fullScreenMode;
                    for (int i = 0; i < Modes.Length; i++) if (Modes[i].mode == current) return i;
                    return 1;
                },
                i => GameSettings.DisplayMode = Modes[i].mode, i => Loc.Get(Modes[i].key));

            // One entry per distinct size, the fastest refresh rate of each.
            var sizes = new List<int>();
            var all = Screen.resolutions;
            for (int i = 0; i < all.Length; i++)
            {
                if (sizes.Count > 0 && all[sizes[^1]].width == all[i].width && all[sizes[^1]].height == all[i].height) sizes[^1] = i;
                else sizes.Add(i);
            }
            AddChoice(pane, "Opt_Resolution", L.Key("options.row.resolution"), sizes.Count,
                () =>
                {
                    int chosen = GameSettings.ResolutionIndex;
                    int w = chosen >= 0 && chosen < all.Length ? all[chosen].width : Screen.width;
                    int h = chosen >= 0 && chosen < all.Length ? all[chosen].height : Screen.height;
                    for (int i = 0; i < sizes.Count; i++) if (all[sizes[i]].width == w && all[sizes[i]].height == h) return i;
                    return sizes.Count - 1;
                },
                i => GameSettings.ResolutionIndex = sizes[i], i => all[sizes[i]].width + " × " + all[sizes[i]].height);

            AddToggle(pane, "Opt_VSyncToggle", L.Key("options.row.vsync"), () => GameSettings.VSync, v => GameSettings.VSync = v);
            var cap = AddChoice(pane, "Opt_FrameCap", L.Key("options.row.framecap"), FrameCaps.Length,
                () =>
                {
                    int best = 0;
                    for (int i = 0; i < FrameCaps.Length; i++)
                        if (Mathf.Abs(FrameCaps[i] - GameSettings.FrameCap) < Mathf.Abs(FrameCaps[best] - GameSettings.FrameCap)) best = i;
                    return best;
                },
                i => GameSettings.FrameCap = FrameCaps[i],
                i => FrameCaps[i] == 0 ? Loc.Get("options.off") : Loc.Format("options.value.fps", ("n", FrameCaps[i])));
            _refresh.Add(() => cap.parent.SetEnabled(!GameSettings.VSync)); // the cap is ignored while vsync is on
        }

        // ───────────────────────── Audio ─────────────────────────

        void BuildAudio(VisualElement pane)
        {
            Heading(pane, L.Key("options.heading.volume"));
            AddVolume(pane, "Opt_Master", L.Key("options.row.master"), AudioBus.Channel.Master);
            AddVolume(pane, "Opt_Music", L.Key("options.row.music"), AudioBus.Channel.Music);
            AddVolume(pane, "Opt_Effects", L.Key("options.row.effects"), AudioBus.Channel.Effects);
            AddVolume(pane, "Opt_Ambience", L.Key("options.row.ambience"), AudioBus.Channel.Ambience);
        }

        void AddVolume(VisualElement pane, string name, string labelKey, AudioBus.Channel channel)
            => AddSlider(pane, name, labelKey, 0f, 1f, () => AudioBus.Get(channel), v => AudioBus.Set(channel, v),
                v => Mathf.RoundToInt(v * 100f) + "%");

        // ───────────────────────── Comfort ─────────────────────────

        void BuildComfort(VisualElement pane)
        {
            Heading(pane, L.Key("options.heading.comfort"));
            AddToggle(pane, "Opt_ShakeToggle", L.Key("options.row.shake"), () => GameSettings.CameraShake, v => GameSettings.CameraShake = v);
            AddToggle(pane, "Opt_SwayToggle", L.Key("options.row.sway"), () => GameSettings.ViewSway, v => GameSettings.ViewSway = v);
            Note(pane, L.Key("options.note.comfort"));
        }
    }
}
