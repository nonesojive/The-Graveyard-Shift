using System;
using GraveyardShift.Core.Onboarding;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Player;
using UnityEngine;
using UnityEngine.UIElements;

namespace GraveyardShift.UI
{
    /// <summary>
    /// The "HELLO my name is" nametag (intro/onboarding Task 7), in the middle of the screen after Linda's nametag line:
    /// a red band with HELLO and "my name is", a white field (up to <see cref="PlayerName.MaxLength"/> characters) and a
    /// button. Enter or the button confirms; what was typed goes through <see cref="PlayerName.Sanitize"/> into
    /// <see cref="GameSession.PlayerName"/> (blank gives the default) and the raw text to the caller (the director, which
    /// sanitizes it the same way). While it is up the player is held and the cursor free (<see cref="InputGate"/>: the
    /// HUD keeps <c>Blocked</c> true while <see cref="IsOpen"/>; once it is down the cursor lock is forced back the next
    /// frames, <see cref="CursorLockLogic"/>). UI Toolkit, built in code, on the tree's panel, in the menu font.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class NameSticker : MonoBehaviour
    {
        static readonly Color StickerRed = new(0.72f, 0.12f, 0.12f);
        static readonly Color StickerWhite = new(0.97f, 0.96f, 0.93f);
        static readonly Color Ink = new(0.13f, 0.1f, 0.14f);

        UIDocument _doc;
        VisualElement _root, _card;
        TextField _field;
        Label _hello, _myName;
        Button _ok;
        Action<string> _onConfirmed;

        public bool IsOpen { get; private set; }
        public TextField Field { get { Build(); return _field; } }
        public Label HelloLabel { get { Build(); return _hello; } }
        public VisualElement Root => _root;

        void Awake() => _doc = GetComponent<UIDocument>();

        void OnEnable() => _root = null;

        /// <summary>Shows the sticker, empty; <paramref name="onConfirmed"/> gets what was typed, once.</summary>
        public void Open(Action<string> onConfirmed)
        {
            Build();
            _onConfirmed = onConfirmed;
            IsOpen = true;
            InputGate.Blocked = true; // the HUD keeps it so while the sticker is up
            if (_root == null) return;
            // Playtest 2026-11-23: it starts with HR's number (the name a skipped tutorial gets), all selected, so
            // "That's me" keeps it and typing replaces it.
            _field.SetValueWithoutNotify(PlayerName.Default);
            _openedAt = Time.unscaledTime;
            ShowRefused(false);
            _root.style.display = DisplayStyle.Flex;
            _field.schedule.Execute(FocusField);
        }

        /// <summary>
        /// Seconds after opening in which typing is ignored: the E press that opened the sticker would otherwise land
        /// in the field as an "e" (playtest 2026-11-23). Nobody types a name that fast.
        /// </summary>
        public const float SwallowSeconds = 0.3f;

        /// <summary>A single character arriving within <see cref="SwallowSeconds"/> of opening: the opening key's echo.</summary>
        public static bool IsStrayKey(float sinceOpen, string before, string after)
        {
            if (sinceOpen < 0f || sinceOpen >= SwallowSeconds || after == null) return false;
            before ??= "";
            return after.Length == 1 || (after.Length == before.Length + 1 && after.StartsWith(before, StringComparison.Ordinal));
        }

        float _openedAt = float.NegativeInfinity;
        Label _note;

        const string NoteText = "Letters, numbers and spaces. Or keep HR's number.";
        const string RefusedText = "HR won't print that one. Try another.";

        void ShowRefused(bool refused)
        {
            if (_note == null) return;
            _note.text = refused ? RefusedText : NoteText;
            _note.style.color = refused ? new Color(0.75f, 0.12f, 0.1f) : new Color(0.4f, 0.37f, 0.36f);
        }

        void FocusField()
        {
            if (IsOpen && _field != null) _field.Focus();
        }

        /// <summary>Takes what is typed (Enter or the button).</summary>
        public void Confirm()
        {
            if (!IsOpen) return;
            string raw = _field != null ? _field.value : "";
            // The basic filter (playtest 2026-11-23): a blocked name stays on the sticker with a note, back to HR's number.
            if (PlayerName.IsBlocked(raw))
            {
                _field.SetValueWithoutNotify(PlayerName.Default);
                ShowRefused(true);
                _field.Focus();
                _field.SelectAll();
                return;
            }
            IsOpen = false;
            if (_root != null) _root.style.display = DisplayStyle.None;
            _field?.Blur();
            var s = GameSession.Current;
            if (s != null) s.PlayerName = PlayerName.Sanitize(raw);
            var cb = _onConfirmed;
            _onConfirmed = null;
            cb?.Invoke(raw);
        }

        void Update()
        {
            // A panel swap (review shots) rebuilds the document: build again, keeping what was typed.
            if (IsOpen && (_root == null || _root.panel == null))
            {
                string typed = _field != null ? _field.value : "";
                Build();
                if (_root == null) return;
                _field.SetValueWithoutNotify(typed);
                _root.style.display = DisplayStyle.Flex;
            }
            // Esc over the sticker, then Resume: the menu gives focus back to nobody, so typing would go nowhere until a
            // click. While it is up, unpaused, with nothing focused, the field takes the focus back.
            if (IsOpen && _field != null && _root != null && _root.panel != null
                && (PauseMenu.Active == null || !PauseMenu.Active.IsOpen)
                && _root.panel.focusController != null && _root.panel.focusController.focusedElement == null)
                _field.Focus();
        }

        void Build()
        {
            if (_root != null && _root.panel != null) return;
            if (_doc == null) _doc = GetComponent<UIDocument>();
            var host = _doc != null ? _doc.rootVisualElement : null;
            if (host == null) return;
            host.Clear();
            host.pickingMode = PickingMode.Ignore;

            _root = new VisualElement { name = "NameSticker" };
            _root.style.position = Position.Absolute;
            _root.style.left = 0; _root.style.right = 0; _root.style.top = 0; _root.style.bottom = 0;
            _root.style.alignItems = Align.Center;
            _root.style.justifyContent = Justify.Center;
            _root.style.backgroundColor = new Color(0.02f, 0.02f, 0.04f, 0.35f);
            _root.style.display = IsOpen ? DisplayStyle.Flex : DisplayStyle.None;
            MenuStyle.UseMenuFont(_root);
            host.Add(_root);

            _card = new VisualElement { name = "Sticker" };
            _card.style.width = 420;
            _card.style.backgroundColor = StickerRed;
            Round(_card, 16f);
            _card.style.paddingBottom = 18;
            _card.style.rotate = new StyleRotate(new Rotate(-2f));
            _root.Add(_card);

            _hello = new Label("HELLO") { name = "Hello", pickingMode = PickingMode.Ignore };
            _hello.style.fontSize = 56;
            _hello.style.color = Color.white;
            _hello.style.unityFontStyleAndWeight = FontStyle.Bold;
            _hello.style.unityTextAlign = TextAnchor.MiddleCenter;
            _hello.style.letterSpacing = 6f;
            _hello.style.marginTop = 10; _hello.style.marginBottom = -8;
            _card.Add(_hello);

            _myName = new Label("my name is") { name = "MyNameIs", pickingMode = PickingMode.Ignore };
            _myName.style.fontSize = 22;
            _myName.style.color = Color.white;
            _myName.style.unityTextAlign = TextAnchor.MiddleCenter;
            _myName.style.marginBottom = 10;
            _card.Add(_myName);

            var white = new VisualElement { name = "Writing" };
            white.style.backgroundColor = StickerWhite;
            white.style.marginLeft = 14; white.style.marginRight = 14;
            white.style.paddingTop = 18; white.style.paddingBottom = 14;
            white.style.paddingLeft = 16; white.style.paddingRight = 16;
            Round(white, 6f);
            _card.Add(white);

            _field = new TextField { name = "NameField", maxLength = PlayerName.MaxLength, isDelayed = false, selectAllOnFocus = true, selectAllOnMouseUp = true };
            _field.style.fontSize = 34;
            _field.style.marginLeft = 0; _field.style.marginRight = 0;
            var input = _field.Q(className: TextField.inputUssClassName);
            if (input != null)
            {
                input.style.backgroundColor = new Color(0, 0, 0, 0);
                input.style.borderLeftWidth = 0; input.style.borderRightWidth = 0; input.style.borderTopWidth = 0;
                input.style.borderBottomWidth = 2f;
                input.style.borderBottomColor = new Color(0.3f, 0.3f, 0.38f);
                input.style.color = new Color(0.08f, 0.12f, 0.35f); // marker-pen blue
                input.style.unityTextAlign = TextAnchor.MiddleCenter;
                input.style.minHeight = 50;
            }
            // Only what a name can hold (ASCII letters, digits, spaces; PlayerName.IsNameChar): anything else never
            // shows in the field, so what is typed is what Linda will say.
            _field.RegisterValueChangedCallback(OnTyped);
            white.Add(_field);
            // On the root, trickling down: it sees Enter before the field (or its text element) can take it.
            _root.RegisterCallback<KeyDownEvent>(OnKey, TrickleDown.TrickleDown);

            var note = _note = new Label(NoteText) { name = "Note", pickingMode = PickingMode.Ignore };
            note.style.fontSize = 13;
            note.style.color = new Color(0.4f, 0.37f, 0.36f);
            note.style.unityTextAlign = TextAnchor.MiddleCenter;
            note.style.whiteSpace = WhiteSpace.Normal;
            note.style.marginTop = 6;
            white.Add(note);

            _ok = new Button(Confirm) { name = "Confirm", text = "That's me" };
            _ok.AddToClassList("gs-btn");
            _ok.style.alignSelf = Align.Center;
            _ok.style.marginTop = 14;
            _ok.style.minWidth = 170;
            _card.Add(_ok);
        }

        void OnTyped(ChangeEvent<string> e)
        {
            // The key that opened the sticker (E) must not type into it: one stray character just after opening is
            // dropped (a pasted or set name, several characters at once, still goes in).
            if (IsStrayKey(Time.unscaledTime - _openedAt, e.previousValue, e.newValue)) { _field.SetValueWithoutNotify(e.previousValue); return; }
            if (_note != null && _note.text == RefusedText) ShowRefused(false);
            string filtered = Filter(e.newValue);
            if (!ReferenceEquals(filtered, e.newValue)) _field.SetValueWithoutNotify(filtered);
        }

        /// <summary>The text with every character a name cannot hold removed (the same string back when there is none).</summary>
        public static string Filter(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            int bad = 0;
            foreach (char c in s) if (c != ' ' && !PlayerName.IsNameChar(c)) bad++;
            if (bad == 0) return s;
            var sb = new System.Text.StringBuilder(s.Length - bad);
            foreach (char c in s) if (c == ' ' || PlayerName.IsNameChar(c)) sb.Append(c);
            return sb.ToString();
        }

        void OnKey(KeyDownEvent e)
        {
            if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter || e.character == '\n' || e.character == '\r')
            {
                e.StopImmediatePropagation();
                Confirm();
            }
        }

        static void Round(VisualElement e, float r)
        {
            e.style.borderTopLeftRadius = r; e.style.borderTopRightRadius = r;
            e.style.borderBottomLeftRadius = r; e.style.borderBottomRightRadius = r;
        }
    }
}
