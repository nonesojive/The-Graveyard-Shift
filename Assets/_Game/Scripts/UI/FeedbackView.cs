using System;
using GraveyardShift.Core.Localization;
using GraveyardShift.Gameplay.Feedback;
using UnityEngine;
using UnityEngine.UIElements;

namespace GraveyardShift.UI
{
    /// <summary>
    /// The feedback form (owner, 2026-11-25): one view, used by the title and the Esc menu (and F7 in the game, which
    /// opens the Esc menu straight onto it, so the game is paused and typing never moves the player). UI Toolkit, built
    /// in code on the first <see cref="Open"/> inside the host it is given, in the menus' paper-and-ink look.
    /// A rating (1-5), a category, a text box, "include a screenshot" (only when there is one: the game, not the title),
    /// an optional contact, and a line saying what else is sent. Send hands it to <see cref="FeedbackService"/> and
    /// says how it went; the form then closes by itself.
    /// </summary>
    public sealed class FeedbackView
    {
        /// <summary>The category words as they are sent (data for the sheet, always English); what the buttons show comes from the table.</summary>
        public static readonly string[] Categories = { "Bug", "Balance", "Confusing", "Idea", "Other" };

        static readonly string[] CategoryKeys =
        {
            L.Key("feedback.category.bug"), L.Key("feedback.category.balance"), L.Key("feedback.category.confusing"),
            L.Key("feedback.category.idea"), L.Key("feedback.category.other"),
        };

        static readonly string[] RatingKeys =
        {
            L.Key("feedback.rating.1"), L.Key("feedback.rating.2"), L.Key("feedback.rating.3"), L.Key("feedback.rating.4"), L.Key("feedback.rating.5"),
        };

        readonly VisualElement _host;
        LocBinder _binder;
        string _statusKey;
        VisualElement _root, _shotRow;
        readonly Button[] _ratings = new Button[5];
        readonly Button[] _cats = new Button[Categories.Length];
        TextField _text, _contact;
        Toggle _shot;
        Label _status;
        Button _send, _cancel;
        Action _onClose;
        byte[] _jpg;
        int _rating;
        int _category = -1;
        bool _closing;

        public FeedbackView(VisualElement host) => _host = host;

        public bool IsOpen { get; private set; }
        public VisualElement Root => _root;
        public Button SendButton => _send;
        public TextField TextBox => _text;
        public Label Status => _status;
        public int Rating => _rating;

        /// <summary>Esc / B closes it (the Esc menu turns this off and routes Esc itself).</summary>
        public bool CloseOnCancel { get; set; } = true;

        /// <summary>Opens a blank form. <paramref name="screenshot"/> is the view captured just before (null on the title).</summary>
        public void Open(Action onClose, byte[] screenshot)
        {
            if (IsOpen) return;
            Build();
            _binder.Attach();
            _binder.Refresh(); // the language may have changed while the form was closed
            _onClose = onClose;
            _jpg = screenshot;
            IsOpen = true;
            _closing = false;
            Reset();
            _shotRow.style.display = _jpg != null ? DisplayStyle.Flex : DisplayStyle.None;
            _root.style.display = DisplayStyle.Flex;
            _root.schedule.Execute(() => { if (IsOpen) _ratings[3].Focus(); }).StartingIn(0);
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            _binder.Dispose();
            _jpg = null;
            UpgradeTreeView.ReleasePointerAndFocus(_root);
            _root.style.display = DisplayStyle.None;
            var cb = _onClose;
            _onClose = null;
            cb?.Invoke();
        }

        public void SetRating(int r)
        {
            _rating = Mathf.Clamp(r, 0, 5);
            for (int i = 0; i < 5; i++) Mark(_ratings[i], i + 1 == _rating);
        }

        public void SetCategory(int c)
        {
            _category = c;
            for (int i = 0; i < _cats.Length; i++) Mark(_cats[i], i == c);
        }

        /// <summary>Sends what is filled in (the Send button). Returns the service's answer.</summary>
        public FeedbackService.Result Send()
        {
            if (_closing) return FeedbackService.Result.TooSoon;
            var e = FeedbackService.NewEntry();
            e.rating = _rating;
            e.category = _category >= 0 ? Categories[_category] : "";
            e.text = _text.value;
            e.contact = _contact.value;
            var r = FeedbackService.Submit(e, _shot.value ? _jpg : null);
            SetStatus(r switch
            {
                FeedbackService.Result.Sent => L.Key("feedback.status.sent"),
                FeedbackService.Result.SavedForLater => L.Key("feedback.status.saved"),
                FeedbackService.Result.TooSoon => L.Key("feedback.status.tooSoon"),
                _ => L.Key("feedback.status.empty"),
            });
            if (r == FeedbackService.Result.Sent || r == FeedbackService.Result.SavedForLater)
            {
                _closing = true;
                _send.SetEnabled(false);
                _root.schedule.Execute(() => { if (IsOpen) Close(); }).StartingIn(1600);
            }
            return r;
        }

        void Reset()
        {
            SetRating(0);
            SetCategory(-1);
            _text.SetValueWithoutNotify("");
            _contact.SetValueWithoutNotify("");
            _shot.SetValueWithoutNotify(true);
            SetStatus(null);
            _send.SetEnabled(true);
        }

        /// <summary>The line under the form: a table key (kept so it follows a language change), or null for none.</summary>
        void SetStatus(string key)
        {
            _statusKey = key;
            _status.text = key == null ? "" : Loc.Get(key);
        }

        static void Mark(Button b, bool on)
        {
            if (on) b.AddToClassList("gs-tab-on"); else b.RemoveFromClassList("gs-tab-on");
        }

        // ───────────────────────── building ─────────────────────────

        void Build()
        {
            if (_root != null) return;
            _binder = new LocBinder();
            _binder.OnChange(() => { if (_status != null) _status.text = _statusKey == null ? "" : Loc.Get(_statusKey); });
            _root = new VisualElement { name = "FeedbackView" };
            _root.RegisterCallback<DetachFromPanelEvent>(_ => _binder.Dispose()); // a scene unloaded with the form open
            _root.AddToClassList("gs-scrim");
            _root.style.display = DisplayStyle.None;
            _root.RegisterCallback<NavigationCancelEvent>(e =>
            {
                if (!CloseOnCancel) return;
                Close();
                e.StopPropagation();
            });
            _host.Add(_root);

            var panel = new VisualElement { name = "FeedbackPanel" };
            panel.AddToClassList("gs-panel");
            panel.style.width = 640;
            _root.Add(panel);

            var title = new Label();
            title.AddToClassList("gs-title");
            _binder.Bind(title, L.Key("feedback.title"));
            panel.Add(title);
            var sub = new Label();
            sub.AddToClassList("gs-dim");
            sub.AddToClassList("gs-subtitle");
            _binder.Bind(sub, L.Key("feedback.subtitle"));
            panel.Add(sub);

            panel.Add(Heading(L.Key("feedback.heading.rate")));
            var rateRow = Row();
            panel.Add(rateRow);
            for (int i = 0; i < 5; i++)
            {
                int r = i + 1;
                var b = new Button(() => SetRating(r)) { name = "Feedback_Rate" + r };
                _binder.Bind(b, RatingKeys[i]);
                b.AddToClassList("gs-tab");
                b.AddToClassList(LocBinder.FitClass);
                EqualShare(b);
                b.style.paddingLeft = 8; b.style.paddingRight = 8; // five equal shares are narrow: the words get the room
                rateRow.Add(b);
                _ratings[i] = b;
            }

            panel.Add(Heading(L.Key("feedback.heading.about")));
            var catRow = Row();
            catRow.style.flexWrap = Wrap.Wrap;
            panel.Add(catRow);
            for (int i = 0; i < Categories.Length; i++)
            {
                int c = i;
                var b = new Button(() => SetCategory(c)) { name = "Feedback_Cat_" + Categories[i] };
                _binder.Bind(b, CategoryKeys[i]);
                b.AddToClassList("gs-tab");
                b.AddToClassList(LocBinder.FitClass);
                b.style.flexGrow = 1; // the words set their widths (as before); the row wraps if a language needs more than the form's width
                catRow.Add(b);
                _cats[i] = b;
            }

            panel.Add(Heading(L.Key("feedback.heading.more")));
            _text = new TextField { name = "Feedback_Text", multiline = true, maxLength = FeedbackService.MaxTextLength };
            Paper(_text, 56); // its least height: it takes the room the rest of the form leaves, up to 130 px
            _text.style.height = 130;
            _text.style.flexShrink = 1;
            _text.verticalScrollerVisibility = ScrollerVisibility.Auto;
            panel.Add(_text);

            _shotRow = Row();
            _shot = new Toggle { name = "Feedback_Shot", value = true };
            _shot.label = Loc.Get("feedback.screenshot"); // the label is only in the toggle once it has text, so set the property, not the element
            _binder.OnChange(() => _shot.label = Loc.Get("feedback.screenshot"));
            _shot.style.color = new Color(0.13f, 0.1f, 0.14f);
            _shotRow.Add(_shot);
            panel.Add(_shotRow);

            panel.Add(Heading(L.Key("feedback.heading.contact")));
            _contact = new TextField { name = "Feedback_Contact", maxLength = FeedbackService.MaxContactLength };
            Paper(_contact, 34);
            panel.Add(_contact);

            var note = new Label();
            _binder.Bind(note, L.Key("feedback.context"));
            note.AddToClassList("gs-dim");
            note.style.whiteSpace = WhiteSpace.Normal;
            note.style.fontSize = 13;
            note.style.marginTop = 8;
            panel.Add(note);

            _status = new Label { name = "Feedback_Status" };
            _status.style.color = new Color(0.13f, 0.36f, 0.2f);
            _status.style.unityFontStyleAndWeight = FontStyle.Bold;
            _status.style.whiteSpace = WhiteSpace.Normal;
            _status.style.minHeight = 20;
            _status.style.marginTop = 6;
            panel.Add(_status);

            var footer = new VisualElement();
            footer.AddToClassList("gs-footer");
            panel.Add(footer);
            _cancel = new Button(Close) { name = "Feedback_Cancel" };
            _binder.Bind(_cancel, L.Key("feedback.cancel"));
            _cancel.AddToClassList("gs-btn");
            _cancel.AddToClassList(LocBinder.FitClass);
            footer.Add(_cancel);
            _send = new Button(() => Send()) { name = "Feedback_Send" };
            _binder.Bind(_send, L.Key("feedback.send"));
            _send.AddToClassList("gs-btn");
            _send.AddToClassList(LocBinder.FitClass);
            footer.Add(_send);

            // Nothing in the form is squeezed: at 720p its rows and buttons used to give up a few pixels each (the pause form is
            // the tallest, with the screenshot row), which a longer translation made worse. Only the memo box gives (130 px
            // when there is room, down to 56), and the rows and buttons keep their height.
            foreach (var child in panel.Children()) if (child != _text) child.style.flexShrink = 0;
            LocBinder.FitTogether(_ratings); // the five ratings read in one size, the smallest any of them needs
            LocBinder.FitTogether(_cats);
        }

        /// <summary>One button of a row of equals: the row's width in equal shares whatever the words say (a long translation shrinks its font, <see cref="LocBinder.FitClass"/>, and cannot push the row wider than the form).</summary>
        static void EqualShare(Button b)
        {
            b.style.flexGrow = 1;
            b.style.flexShrink = 1;
            b.style.flexBasis = 0;
            b.style.minWidth = 0;
        }

        static VisualElement Row()
        {
            var r = new VisualElement();
            r.style.flexDirection = FlexDirection.Row;
            r.style.marginBottom = 4;
            return r;
        }

        Label Heading(string key)
        {
            var h = new Label();
            _binder.Bind(h, key);
            h.AddToClassList("gs-heading");
            h.style.marginTop = 10;
            h.style.marginBottom = 4;
            return h;
        }

        /// <summary>A text box in the menus' paper-and-ink look.</summary>
        static void Paper(TextField f, float height)
        {
            f.style.marginLeft = 0; f.style.marginRight = 0;
            var input = f.Q(className: TextField.inputUssClassName);
            if (input == null) return;
            input.style.minHeight = height;
            input.style.backgroundColor = new Color(0.98f, 0.96f, 0.9f);
            input.style.color = new Color(0.13f, 0.1f, 0.14f);
            input.style.fontSize = 16;
            input.style.borderTopWidth = input.style.borderBottomWidth = input.style.borderLeftWidth = input.style.borderRightWidth = 2;
            var ink = new Color(0.16f, 0.13f, 0.17f);
            input.style.borderTopColor = input.style.borderBottomColor = input.style.borderLeftColor = input.style.borderRightColor = ink;
            input.style.paddingLeft = 8; input.style.paddingRight = 8; input.style.paddingTop = 6; input.style.paddingBottom = 6;
            input.style.whiteSpace = WhiteSpace.Normal;
            input.style.unityTextAlign = TextAnchor.UpperLeft;
        }
    }
}
