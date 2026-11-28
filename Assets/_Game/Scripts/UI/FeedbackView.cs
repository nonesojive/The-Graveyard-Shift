using System;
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
        public static readonly string[] Categories = { "Bug", "Balance", "Confusing", "Idea", "Other" };
        public static readonly string[] RatingWords = { "Awful", "Meh", "Okay", "Good", "Great" };
        public const string SentLine = "Thank you! Sent to the night shift's management.";
        public const string SavedLine = "Thank you! Saved: it'll be sent next time you're online.";
        public const string TooSoonLine = "Thanks! Give it a few seconds before the next one.";
        public const string EmptyLine = "Pick a rating or write a few words first.";
        public const string ContextLine = "Sent with it: game version, night, play time, upgrades owned, wallet, frame rate, " +
                                          "screen size and graphics card. Nothing else about you.";

        readonly VisualElement _host;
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
            _status.text = r switch
            {
                FeedbackService.Result.Sent => SentLine,
                FeedbackService.Result.SavedForLater => SavedLine,
                FeedbackService.Result.TooSoon => TooSoonLine,
                _ => EmptyLine,
            };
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
            _status.text = "";
            _send.SetEnabled(true);
        }

        static void Mark(Button b, bool on)
        {
            if (on) b.AddToClassList("gs-tab-on"); else b.RemoveFromClassList("gs-tab-on");
        }

        // ───────────────────────── building ─────────────────────────

        void Build()
        {
            if (_root != null) return;
            _root = new VisualElement { name = "FeedbackView" };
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

            var title = new Label("FEEDBACK");
            title.AddToClassList("gs-title");
            panel.Add(title);
            var sub = new Label("Tell management what you think. We read every one.");
            sub.AddToClassList("gs-dim");
            sub.AddToClassList("gs-subtitle");
            panel.Add(sub);

            panel.Add(Heading("HOW'S THE SHIFT?"));
            var rateRow = Row();
            panel.Add(rateRow);
            for (int i = 0; i < 5; i++)
            {
                int r = i + 1;
                var b = new Button(() => SetRating(r)) { text = $"{r}  {RatingWords[i]}", name = "Feedback_Rate" + r };
                b.AddToClassList("gs-tab");
                b.style.flexGrow = 1;
                rateRow.Add(b);
                _ratings[i] = b;
            }

            panel.Add(Heading("WHAT IS IT ABOUT?"));
            var catRow = Row();
            panel.Add(catRow);
            for (int i = 0; i < Categories.Length; i++)
            {
                int c = i;
                var b = new Button(() => SetCategory(c)) { text = Categories[i], name = "Feedback_Cat_" + Categories[i] };
                b.AddToClassList("gs-tab");
                b.style.flexGrow = 1;
                catRow.Add(b);
                _cats[i] = b;
            }

            panel.Add(Heading("TELL US MORE"));
            _text = new TextField { name = "Feedback_Text", multiline = true, maxLength = FeedbackService.MaxTextLength };
            Paper(_text, 130);
            _text.verticalScrollerVisibility = ScrollerVisibility.Auto;
            panel.Add(_text);

            _shotRow = Row();
            _shot = new Toggle("Include a screenshot of where I am") { name = "Feedback_Shot", value = true };
            _shot.style.color = new Color(0.13f, 0.1f, 0.14f);
            _shotRow.Add(_shot);
            panel.Add(_shotRow);

            panel.Add(Heading("CONTACT (OPTIONAL)"));
            _contact = new TextField { name = "Feedback_Contact", maxLength = FeedbackService.MaxContactLength };
            Paper(_contact, 34);
            panel.Add(_contact);

            var note = new Label(ContextLine);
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
            _cancel = new Button(Close) { text = "Cancel", name = "Feedback_Cancel" };
            _cancel.AddToClassList("gs-btn");
            footer.Add(_cancel);
            _send = new Button(() => Send()) { text = "Send", name = "Feedback_Send" };
            _send.AddToClassList("gs-btn");
            footer.Add(_send);
        }

        static VisualElement Row()
        {
            var r = new VisualElement();
            r.style.flexDirection = FlexDirection.Row;
            r.style.marginBottom = 4;
            return r;
        }

        static Label Heading(string text)
        {
            var h = new Label(text);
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
