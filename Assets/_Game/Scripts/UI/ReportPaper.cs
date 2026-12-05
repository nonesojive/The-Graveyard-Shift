using System;
using System.Collections.Generic;
using GraveyardShift.Gameplay;
using UnityEngine;
using UnityEngine.UIElements;

namespace GraveyardShift.UI
{
    /// <summary>
    /// "The Daily Grind" as a sheet of paper (playtest, 2026-11-20: the old report was bland text). An off-white
    /// page, slightly rotated, with a soft drop shadow; a masthead (title, "Necromancer Industries — Internal
    /// Newsletter", issue number and a date line between ruled bands); the sections in two ruled columns with
    /// small-caps headings; the shift summary as a ledger; HR Corner as a boxed form with tick boxes; a red
    /// CONFIDENTIAL stamp at an angle. The copy is the newsletter's own (<see cref="NewsletterWriter"/>), unchanged.
    /// UI Toolkit, built in code (no UXML), on the upgrade tree's panel (scales with the screen height from
    /// 1280x720, so text stays sharp at any size); the paper, shadow, stamp grain and tick marks are made in code.
    /// Long text scrolls inside the paper. <see cref="GreyboxHud"/> opens and closes it with the report;
    /// "File it away" calls the close action it was given (E and Esc are the HUD's).
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class ReportPaper : MonoBehaviour
    {
        // Sheet size in panel units (the panel is 720 high at any resolution).
        const float SheetWidth = 800f;
        const float SheetTilt = -1.1f, StampTilt = -9f;

        static readonly Color Ink = new(0.13f, 0.11f, 0.1f);
        static readonly Color InkSoft = new(0.33f, 0.3f, 0.27f);
        static readonly Color Rule = new(0.13f, 0.11f, 0.1f, 0.55f);
        static readonly Color PaperTint = new(0.94f, 0.915f, 0.85f);
        static readonly Color StampRed = new(0.72f, 0.12f, 0.1f);
        static readonly Color PenBlue = new(0.16f, 0.24f, 0.55f);
        static readonly Color Dim = new(0.02f, 0.02f, 0.04f, 0.62f);

        static readonly HashSet<string> RightColumn = new() { "HR Corner", "Employee Of The Night", "Tip Of The Night", "The Small Print" };

        UIDocument _doc;
        Action _fileItAway;

        public bool IsOpen { get; private set; }
        /// <summary>The page (for layout checks).</summary>
        public VisualElement Sheet { get; private set; }
        public ScrollView Scroll { get; private set; }
        public Label Title { get; private set; }
        public Button FileButton { get; private set; }

        void Awake() => _doc = GetComponent<UIDocument>();

        /// <summary>Show the paper: tonight's issue, plus any end-of-demo or win notices after it.</summary>
        public void Open(NewsletterIssue issue, IReadOnlyList<NewsletterSection> extras, Action fileItAway)
        {
            if (_doc == null) _doc = GetComponent<UIDocument>();
            _fileItAway = fileItAway;
            Build(issue, extras);
            IsOpen = true;
            Gameplay.Audio.GameAudio.Play(Core.Audio.SoundId.PaperUnfold);
            Gameplay.Audio.GameAudio.Play(Core.Audio.SoundId.StampThunk, default, 0.8f);
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            Gameplay.Audio.GameAudio.Play(Core.Audio.SoundId.PaperFold);
            if (_doc != null && _doc.rootVisualElement != null)
            {
                UpgradeTreeView.ReleasePointerAndFocus(_doc.rootVisualElement);
                _doc.rootVisualElement.Clear();
            }
            Sheet = null; Scroll = null; Title = null; FileButton = null;
            _fileItAway = null;
        }

        void Build(NewsletterIssue issue, IReadOnlyList<NewsletterSection> extras)
        {
            var host = _doc.rootVisualElement;
            host.Clear();

            var root = new VisualElement { name = "ReportPaper" };
            Fill(root);
            root.style.backgroundColor = Dim;
            root.style.alignItems = Align.Center;
            root.style.justifyContent = Justify.Center;
            host.Add(root);

            var holder = new VisualElement { name = "Holder" };
            holder.style.width = SheetWidth;
            holder.style.maxWidth = Length.Percent(94);
            holder.style.height = Length.Percent(93);
            holder.style.rotate = new Rotate(new Angle(SheetTilt, AngleUnit.Degree));
            root.Add(holder);

            // Soft drop shadow, down and to the right.
            var shadow = new VisualElement { name = "Shadow", pickingMode = PickingMode.Ignore };
            shadow.style.position = Position.Absolute;
            shadow.style.left = -12; shadow.style.right = -24; shadow.style.top = -8; shadow.style.bottom = -30;
            shadow.style.backgroundImage = Background.FromTexture2D(PaperTextures.Shadow);
            shadow.style.backgroundSize = new BackgroundSize(Length.Percent(100), Length.Percent(100));
            int slice = PaperTextures.ShadowSlice;
            shadow.style.unitySliceLeft = slice; shadow.style.unitySliceRight = slice;
            shadow.style.unitySliceTop = slice; shadow.style.unitySliceBottom = slice;
            holder.Add(shadow);

            var sheet = new VisualElement { name = "Sheet" };
            Fill(sheet);
            sheet.style.backgroundColor = PaperTint;
            sheet.style.backgroundImage = Background.FromTexture2D(PaperTextures.Paper);
            sheet.style.backgroundSize = new BackgroundSize(Length.Percent(100), Length.Percent(100));
            sheet.style.paddingLeft = 34; sheet.style.paddingRight = 34;
            sheet.style.paddingTop = 20; sheet.style.paddingBottom = 14;
            sheet.style.flexDirection = FlexDirection.Column;
            sheet.style.overflow = Overflow.Hidden;
            holder.Add(sheet);
            Sheet = sheet;

            Masthead(sheet, issue);

            // The body scrolls inside the page if it is long.
            var scroll = new ScrollView(ScrollViewMode.Vertical) { name = "Body" };
            scroll.style.flexGrow = 1;
            scroll.style.flexShrink = 1;
            scroll.style.marginTop = 8;
            scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            scroll.verticalScrollerVisibility = ScrollerVisibility.Auto;
            scroll.mouseWheelScrollSize = 60f;
            sheet.Add(scroll);
            Scroll = scroll;
            InkScroller(scroll.verticalScroller);

            var columns = new VisualElement { name = "Columns" };
            columns.style.flexDirection = FlexDirection.Row;
            scroll.Add(columns);
            var left = Column(columns, false);
            var right = Column(columns, true);

            if (issue != null)
                foreach (var section in issue.Sections)
                {
                    var col = RightColumn.Contains(section.Heading) ? right : left;
                    if (section.Heading == "Shift Summary") Ledger(col, section);
                    else if (section.Heading == "HR Corner") HrForm(col, section);
                    else if (section.Heading == "Tip Of The Night") TipBox(col, section);
                    else if (section.Heading == "The Small Print") Section(col, section, 11, true);
                    else Section(col, section, 14, false);
                }

            if (extras != null)
                foreach (var extra in extras) Bulletin(scroll, extra);

            Footer(sheet);
            Stamp(holder);
        }

        // ── The masthead: ears, title, publisher line, a ruled date line.
        void Masthead(VisualElement sheet, NewsletterIssue issue)
        {
            string edition = issue?.Edition ?? "";
            var parts = edition.Split(new[] { " · " }, StringSplitOptions.None);
            string publisher = parts.Length >= 2 ? $"{parts[0]} — {parts[1]}" : edition;
            string shift = parts.Length >= 3 ? parts[2] : "";
            string number = shift.StartsWith("Shift #") ? shift.Substring("Shift #".Length) : "";

            var ears = Row(sheet);
            ears.Add(Text(number.Length > 0 ? $"ISSUE No. {number}" : "ISSUE", 10, InkSoft, bold: true, spacing: 1.5f));
            // The right ear is the CONFIDENTIAL stamp (Stamp, over the top right corner).

            Line(sheet, 3f, 3f);
            Line(sheet, 1f, 2f);

            var title = Text(issue?.Masthead ?? "THE DAILY GRIND", 42, Ink, bold: true, spacing: 4f);
            title.name = "Masthead";
            title.style.unityTextAlign = TextAnchor.MiddleCenter;
            title.style.marginTop = 2; title.style.marginBottom = -2;
            sheet.Add(title);
            Title = title;

            var pub = Text(publisher, 15, Ink, italic: true);
            pub.style.unityTextAlign = TextAnchor.MiddleCenter;
            sheet.Add(pub);

            Line(sheet, 1f, 4f);
            var date = Row(sheet);
            date.style.marginTop = 2; date.style.marginBottom = 2;
            date.Add(Text(shift, 11, Ink, bold: true, spacing: 1f));
            Spacer(date);
            date.Add(Text(number.Length > 0 ? $"The night of shift {number}, before dawn" : "Before dawn", 11, Ink, italic: true));
            Spacer(date);
            date.Add(Text("Delivered by hand", 11, Ink, bold: true, spacing: 1f));
            Line(sheet, 1f, 0f);
            Line(sheet, 3f, 2f);
        }

        static VisualElement Column(VisualElement columns, bool ruled)
        {
            var c = new VisualElement();
            c.style.flexGrow = 1; c.style.flexShrink = 1; c.style.flexBasis = 0;
            c.style.minWidth = 0;
            if (ruled)
            {
                c.style.paddingLeft = 16;
                c.style.borderLeftWidth = 1;
                c.style.borderLeftColor = Rule;
            }
            else c.style.paddingRight = 16;
            c.style.paddingBottom = 6;
            columns.Add(c);
            return c;
        }

        static void Heading(VisualElement col, string heading, Color colour, bool rule = true)
        {
            var h = new Label(SmallCaps(heading)) { enableRichText = true, pickingMode = PickingMode.Ignore };
            h.style.fontSize = 15;
            h.style.color = colour;
            h.style.unityFontStyleAndWeight = FontStyle.Bold;
            h.style.letterSpacing = 1f;
            h.style.marginTop = 10;
            h.style.marginLeft = 0; h.style.paddingLeft = 0;
            if (rule)
            {
                h.style.borderBottomWidth = 1;
                h.style.borderBottomColor = Rule;
                h.style.paddingBottom = 1;
            }
            col.Add(h);
        }

        static void Section(VisualElement col, NewsletterSection s, int size, bool smallPrint)
        {
            Heading(col, s.Heading, smallPrint ? InkSoft : Ink);
            var body = Body(s.Body, size, smallPrint ? InkSoft : Ink);
            if (smallPrint) body.style.unityFontStyleAndWeight = FontStyle.Italic;
            col.Add(body);
        }

        /// <summary>A ledger value longer than this many characters may wrap.</summary>
        const int LongLedgerValue = 24;

        /// <summary>The shift summary as a ledger: each "Label: value" line with the value ruled off on the right.</summary>
        static void Ledger(VisualElement col, NewsletterSection s)
        {
            Heading(col, s.Heading, Ink);
            foreach (var raw in s.Body.Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0) continue;
                int colon = line.IndexOf(": ", StringComparison.Ordinal);
                if (colon < 0) { col.Add(Body(line, 14, Ink)); continue; }
                var row = Row(col);
                row.style.alignItems = Align.FlexEnd;
                row.style.marginTop = 3;
                // The name wraps if it must; the figure never does (a wrapped figure overlapped the next row).
                var name = Text(line.Substring(0, colon), 14, Ink);
                name.style.whiteSpace = WhiteSpace.Normal;
                name.style.flexShrink = 1;
                name.style.minWidth = 0;
                // A long value (the shift order's "+12 Power and a promotion mark", in a longer language) wraps in what
                // is left of the row instead of pushing out of the column; the label keeps its width then.
                bool longValue = line.Length - colon - 2 > LongLedgerValue;
                if (longValue) name.style.flexShrink = 0;
                row.Add(name);
                var leader = new VisualElement { pickingMode = PickingMode.Ignore };
                leader.style.flexGrow = 1;
                leader.style.minWidth = 12;
                leader.style.height = 1;
                leader.style.marginBottom = 5; leader.style.marginLeft = 4; leader.style.marginRight = 4;
                leader.style.backgroundColor = new Color(Ink.r, Ink.g, Ink.b, 0.28f);
                row.Add(leader);
                var value = Text(line.Substring(colon + 2), 14, Ink, bold: true);
                value.style.flexShrink = longValue ? 1 : 0;
                if (longValue) { value.style.whiteSpace = WhiteSpace.Normal; value.style.minWidth = 0; value.style.unityTextAlign = TextAnchor.UpperRight; }
                row.Add(value);
            }
        }

        /// <summary>HR Corner as a staff form: an inked header strip, the notice, tick boxes and a signature line.</summary>
        static void HrForm(VisualElement col, NewsletterSection s)
        {
            var form = new VisualElement { name = "HrForm", pickingMode = PickingMode.Ignore };
            form.style.marginTop = 12;
            Border(form, 1.5f, Ink);
            form.style.backgroundColor = new Color(1f, 1f, 1f, 0.18f);
            col.Add(form);

            var strip = Row(form);
            strip.style.backgroundColor = Ink;
            strip.style.paddingLeft = 8; strip.style.paddingRight = 8; strip.style.paddingTop = 2; strip.style.paddingBottom = 2;
            strip.style.alignItems = Align.Center;
            var h = new Label(SmallCaps(s.Heading)) { enableRichText = true, pickingMode = PickingMode.Ignore };
            h.style.fontSize = 14; h.style.color = PaperTint; h.style.unityFontStyleAndWeight = FontStyle.Bold; h.style.letterSpacing = 1f;
            h.style.paddingLeft = 0; h.style.marginLeft = 0;
            strip.Add(h);
            Spacer(strip);
            strip.Add(Text("FORM HR-13", 10, PaperTint, bold: true, spacing: 1f));

            var body = Body(s.Body, 14, Ink);
            body.style.marginLeft = 8; body.style.marginRight = 8; body.style.marginTop = 6;
            form.Add(body);

            var ticks = Row(form);
            ticks.style.flexWrap = Wrap.Wrap;
            ticks.style.paddingLeft = 8; ticks.style.paddingRight = 8; ticks.style.paddingTop = 6;
            Tick(ticks, "Read", true);
            Tick(ticks, "Understood", false);
            Tick(ticks, "Disputed", false);

            var sign = Row(form);
            sign.style.alignItems = Align.FlexEnd;
            sign.style.paddingLeft = 8; sign.style.paddingRight = 8; sign.style.paddingTop = 4; sign.style.paddingBottom = 8;
            sign.Add(Text("Employee signature", 11, InkSoft, italic: true));
            var line = new VisualElement { pickingMode = PickingMode.Ignore };
            line.style.flexGrow = 1; line.style.height = 1; line.style.marginLeft = 6; line.style.marginBottom = 4;
            line.style.backgroundColor = Rule;
            sign.Add(line);
        }

        /// <summary>"Tip of the Night" (post-playtest pass, 2026-11-21): a ruled note with a pen-blue heading, the tip in italics.</summary>
        static void TipBox(VisualElement col, NewsletterSection s)
        {
            var box = new VisualElement { name = "TipBox", pickingMode = PickingMode.Ignore };
            box.style.marginTop = 12;
            Border(box, 1f, PenBlue);
            box.style.backgroundColor = new Color(PenBlue.r, PenBlue.g, PenBlue.b, 0.06f);
            box.style.paddingLeft = 8; box.style.paddingRight = 8; box.style.paddingTop = 4; box.style.paddingBottom = 7;
            col.Add(box);
            var h = new Label(SmallCaps(s.Heading)) { enableRichText = true, pickingMode = PickingMode.Ignore };
            h.style.fontSize = 14; h.style.color = PenBlue; h.style.unityFontStyleAndWeight = FontStyle.Bold; h.style.letterSpacing = 1f;
            h.style.paddingLeft = 0; h.style.marginLeft = 0;
            box.Add(h);
            var body = Body(s.Body, 13, Ink);
            body.style.unityFontStyleAndWeight = FontStyle.Italic;
            box.Add(body);
        }

        static void Tick(VisualElement row, string label, bool ticked)
        {
            var item = Row(row);
            item.style.alignItems = Align.Center;
            item.style.marginRight = 14;
            var box = new VisualElement { pickingMode = PickingMode.Ignore };
            box.style.width = 11; box.style.height = 11;
            Border(box, 1.2f, Ink);
            box.style.marginRight = 4;
            if (ticked)
                box.generateVisualContent += ctx =>
                {
                    var p = ctx.painter2D;
                    var r = box.contentRect;
                    p.strokeColor = PenBlue;
                    p.lineWidth = 2f;
                    p.lineCap = LineCap.Round;
                    p.lineJoin = LineJoin.Round;
                    p.BeginPath();
                    p.MoveTo(new Vector2(r.xMin + 1f, r.center.y));
                    p.LineTo(new Vector2(r.center.x - 0.5f, r.yMax - 1f));
                    p.LineTo(new Vector2(r.xMax + 3f, r.yMin - 3f)); // a pen tick runs out of the box
                    p.Stroke();
                };
            item.Add(box);
            item.Add(Text(label, 12, Ink));
        }

        /// <summary>A notice across both columns (end of the demo, the win), in a double-ruled box.</summary>
        static void Bulletin(VisualElement parent, NewsletterSection s)
        {
            var outer = new VisualElement { pickingMode = PickingMode.Ignore };
            outer.style.marginTop = 12; outer.style.marginBottom = 4;
            Border(outer, 2f, Ink);
            outer.style.paddingLeft = 2; outer.style.paddingRight = 2; outer.style.paddingTop = 2; outer.style.paddingBottom = 2;
            parent.Add(outer);
            var inner = new VisualElement { pickingMode = PickingMode.Ignore };
            Border(inner, 1f, Ink);
            inner.style.paddingLeft = 12; inner.style.paddingRight = 12; inner.style.paddingBottom = 8;
            outer.Add(inner);
            var h = new Label(SmallCaps(s.Heading)) { enableRichText = true, pickingMode = PickingMode.Ignore };
            h.style.fontSize = 17; h.style.color = Ink; h.style.unityFontStyleAndWeight = FontStyle.Bold; h.style.letterSpacing = 1.5f;
            h.style.unityTextAlign = TextAnchor.MiddleCenter; h.style.marginTop = 6;
            inner.Add(h);
            var body = Body(s.Body, 14, Ink);
            body.style.unityTextAlign = TextAnchor.UpperCenter;
            inner.Add(body);
        }

        void Footer(VisualElement sheet)
        {
            Line(sheet, 1f, 6f);
            var row = Row(sheet);
            row.style.alignItems = Align.Center;
            row.style.marginTop = 6;
            row.style.flexShrink = 0;
            var hint = Text("E or Esc also files it away", 11, InkSoft, italic: true);
            row.Add(hint);
            Spacer(row);
            var button = new Button(() => _fileItAway?.Invoke()) { name = "FileItAway", text = "File it away (E)" };
            button.style.fontSize = 14;
            button.style.unityFontStyleAndWeight = FontStyle.Bold;
            button.style.letterSpacing = 1f;
            button.style.color = PaperTint;
            button.style.backgroundColor = Ink;
            Border(button, 0f, Ink);
            button.style.borderTopLeftRadius = 2; button.style.borderTopRightRadius = 2;
            button.style.borderBottomLeftRadius = 2; button.style.borderBottomRightRadius = 2;
            button.style.paddingLeft = 16; button.style.paddingRight = 16; button.style.paddingTop = 6; button.style.paddingBottom = 6;
            button.style.marginRight = 0;
            button.RegisterCallback<PointerEnterEvent>(_ => button.style.backgroundColor = StampRed);
            button.RegisterCallback<PointerLeaveEvent>(_ => button.style.backgroundColor = Ink);
            row.Add(button);
            FileButton = button;
        }

        /// <summary>The red rubber stamp, at an angle over the top right of the page, with gaps in the ink.</summary>
        static void Stamp(VisualElement holder)
        {
            var stamp = new VisualElement { name = "Stamp", pickingMode = PickingMode.Ignore };
            stamp.style.position = Position.Absolute;
            // In the space right of the masthead title, clear of it, and wholly on the sheet
            // (ClockOffTests.Report_FitsTheScreen_720pTo1440p checks both).
            stamp.style.top = 22; stamp.style.right = 6;
            stamp.style.rotate = new Rotate(new Angle(StampTilt, AngleUnit.Degree));
            stamp.style.opacity = 0.85f;
            Border(stamp, 3f, StampRed);
            stamp.style.borderTopLeftRadius = 5; stamp.style.borderTopRightRadius = 5;
            stamp.style.borderBottomLeftRadius = 5; stamp.style.borderBottomRightRadius = 5;
            stamp.style.paddingLeft = 2; stamp.style.paddingRight = 2; stamp.style.paddingTop = 2; stamp.style.paddingBottom = 2;
            holder.Add(stamp);

            var inner = new VisualElement { pickingMode = PickingMode.Ignore };
            Border(inner, 1f, StampRed);
            inner.style.paddingLeft = 8; inner.style.paddingRight = 8;
            stamp.Add(inner);
            var word = Text("CONFIDENTIAL", 14, StampRed, bold: true, spacing: 1.5f);
            word.style.unityTextAlign = TextAnchor.MiddleCenter;
            inner.Add(word);
            var sub = Text("N.I. · HUMAN RESOURCES", 7, StampRed, bold: true, spacing: 1f);
            sub.style.unityTextAlign = TextAnchor.MiddleCenter;
            sub.style.marginTop = -2; sub.style.marginBottom = 2;
            inner.Add(sub);

            // Paper-coloured specks over the ink, so it reads as a worn rubber stamp rather than a font.
            var wear = new VisualElement { pickingMode = PickingMode.Ignore };
            wear.style.position = Position.Absolute;
            wear.style.left = -4; wear.style.right = -4; wear.style.top = -4; wear.style.bottom = -4;
            wear.style.backgroundImage = Background.FromTexture2D(PaperTextures.StampWear);
            wear.style.backgroundSize = new BackgroundSize(Length.Percent(100), Length.Percent(100));
            wear.style.unityBackgroundImageTintColor = PaperTint;
            stamp.Add(wear);
        }

        // ── Helpers.

        /// <summary>A thin ink scrollbar instead of the default grey one: no arrow buttons, a faint track.</summary>
        static void InkScroller(Scroller s)
        {
            if (s == null) return;
            s.style.width = 8;
            s.style.marginLeft = 6;
            s.style.backgroundColor = Color.clear;
            Border(s, 0f, Color.clear);
            if (s.lowButton != null) s.lowButton.style.display = DisplayStyle.None;
            if (s.highButton != null) s.highButton.style.display = DisplayStyle.None;
            var tracker = s.slider?.Q("unity-tracker");
            if (tracker != null)
            {
                tracker.style.backgroundColor = new Color(Ink.r, Ink.g, Ink.b, 0.08f);
                Border(tracker, 0f, Color.clear);
            }
            var dragger = s.slider?.Q("unity-dragger");
            if (dragger != null)
            {
                dragger.style.backgroundColor = new Color(Ink.r, Ink.g, Ink.b, 0.55f);
                Border(dragger, 0f, Color.clear);
                dragger.style.borderTopLeftRadius = 3; dragger.style.borderTopRightRadius = 3;
                dragger.style.borderBottomLeftRadius = 3; dragger.style.borderBottomRightRadius = 3;
            }
        }

        /// <summary>"Shift Summary" as small caps: the first letter of each word full size, the rest smaller capitals.</summary>
        public static string SmallCaps(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var sb = new System.Text.StringBuilder();
            foreach (var word in text.Split(' '))
            {
                if (sb.Length > 0) sb.Append(' ');
                if (word.Length == 0) continue;
                var up = word.ToUpperInvariant();
                if (up == word) { sb.Append(up); continue; } // an acronym ("HR") stays full size
                sb.Append(up[0]);
                if (up.Length > 1) sb.Append("<size=76%>").Append(up, 1, up.Length - 1).Append("</size>");
            }
            return sb.ToString();
        }

        static Label Body(string text, int size, Color colour)
        {
            var l = Text(text, size, colour);
            l.style.whiteSpace = WhiteSpace.Normal;
            l.style.marginTop = 4;
            return l;
        }

        static Label Text(string text, int size, Color colour, bool bold = false, bool italic = false, float spacing = 0f)
        {
            var l = new Label(text) { enableRichText = false, pickingMode = PickingMode.Ignore };
            l.style.fontSize = size;
            l.style.color = colour;
            l.style.unityFontStyleAndWeight = bold && italic ? FontStyle.BoldAndItalic : bold ? FontStyle.Bold : italic ? FontStyle.Italic : FontStyle.Normal;
            if (spacing > 0f) l.style.letterSpacing = spacing;
            l.style.whiteSpace = WhiteSpace.NoWrap; // one-liners; Body() wraps
            l.style.marginLeft = 0; l.style.marginRight = 0; l.style.marginTop = 0; l.style.marginBottom = 0;
            l.style.paddingLeft = 0; l.style.paddingRight = 0; l.style.paddingTop = 0; l.style.paddingBottom = 0;
            return l;
        }

        static VisualElement Row(VisualElement parent)
        {
            var r = new VisualElement { pickingMode = PickingMode.Ignore };
            r.style.flexDirection = FlexDirection.Row;
            parent.Add(r);
            return r;
        }

        static void Spacer(VisualElement row)
        {
            var s = new VisualElement { pickingMode = PickingMode.Ignore };
            s.style.flexGrow = 1;
            s.style.minWidth = 8;
            row.Add(s);
        }

        static void Line(VisualElement parent, float thickness, float marginTop)
        {
            var l = new VisualElement { pickingMode = PickingMode.Ignore };
            l.style.height = thickness;
            l.style.marginTop = marginTop;
            l.style.flexShrink = 0;
            l.style.backgroundColor = Ink;
            parent.Add(l);
        }

        static void Fill(VisualElement e)
        {
            e.style.position = Position.Absolute;
            e.style.left = 0; e.style.top = 0; e.style.right = 0; e.style.bottom = 0;
        }

        static void Border(VisualElement e, float width, Color colour)
        {
            e.style.borderTopWidth = width; e.style.borderBottomWidth = width;
            e.style.borderLeftWidth = width; e.style.borderRightWidth = width;
            e.style.borderTopColor = colour; e.style.borderBottomColor = colour;
            e.style.borderLeftColor = colour; e.style.borderRightColor = colour;
        }
    }

    /// <summary>
    /// The paper's textures, made in code once (a fixed seed, so every run prints the same sheet): the off-white
    /// grain with fibres, a faint edge age and a coffee ring; the soft shadow (nine-sliced); the stamp's wear.
    /// </summary>
    static class PaperTextures
    {
        public const int ShadowSlice = 28;
        static Texture2D _paper, _shadow, _wear;

        public static Texture2D Paper => _paper != null ? _paper : _paper = MakePaper(512, 512);
        public static Texture2D Shadow => _shadow != null ? _shadow : _shadow = MakeShadow(72);
        public static Texture2D StampWear => _wear != null ? _wear : _wear = MakeWear(160, 64);

        static Texture2D New(int w, int h, string name) => new(w, h, TextureFormat.RGBA32, false)
        {
            name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave,
        };

        static Texture2D MakePaper(int w, int h)
        {
            var rng = new System.Random(1313);
            var px = new Color32[w * h];
            var baseC = new Vector3(0.945f, 0.925f, 0.865f);
            var shade = new float[w * h];
            // Fibres: short faint strokes, some darker, some lighter.
            for (int f = 0; f < 420; f++)
            {
                float x = (float)rng.NextDouble() * w, y = (float)rng.NextDouble() * h;
                float a = (float)(rng.NextDouble() * Math.PI);
                float len = 4f + (float)rng.NextDouble() * 14f;
                float v = (rng.NextDouble() < 0.6 ? -1f : 1f) * (0.012f + (float)rng.NextDouble() * 0.018f);
                for (float t = 0; t < len; t += 0.5f)
                {
                    int ix = (int)(x + Mathf.Cos(a) * t), iy = (int)(y + Mathf.Sin(a) * t);
                    if (ix < 0 || iy < 0 || ix >= w || iy >= h) continue;
                    shade[iy * w + ix] += v;
                }
            }
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = (x + 0.5f) / w, v = (y + 0.5f) / h;
                float blotch = (Mathf.PerlinNoise(u * 3.1f + 7.3f, v * 3.1f + 1.9f) - 0.5f) * 0.045f +
                               (Mathf.PerlinNoise(u * 11f + 3.7f, v * 11f + 9.1f) - 0.5f) * 0.02f;
                float grain = ((float)rng.NextDouble() - 0.5f) * 0.03f;
                float edge = Mathf.Min(Mathf.Min(u, 1f - u), Mathf.Min(v, 1f - v));
                float age = edge < 0.06f ? Mathf.Pow(1f - edge / 0.06f, 2f) * 0.07f : 0f;
                // A faint coffee ring near the bottom right (UV origin is bottom left).
                float ring = Mathf.Abs(Vector2.Distance(new Vector2(u, v), new Vector2(0.84f, 0.13f)) - 0.075f);
                float coffee = ring < 0.006f ? (1f - ring / 0.006f) * 0.05f : 0f;
                float l = blotch + grain + shade[y * w + x] - age;
                var c = baseC + new Vector3(l, l, l * 1.15f) - new Vector3(0.01f, 0.03f, 0.06f) * (coffee / 0.05f) * 0.9f
                        - new Vector3(0f, 0.01f, 0.03f) * (age / 0.07f);
                px[y * w + x] = new Color(c.x, c.y, c.z, 1f);
            }
            var tex = New(w, h, "T_ReportPaper");
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        static Texture2D MakeShadow(int size)
        {
            var px = new Color32[size * size];
            float inner = ShadowSlice; // fully dark past the slice
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = Mathf.Max(0f, Mathf.Max(inner - x, x - (size - 1 - inner)));
                float dy = Mathf.Max(0f, Mathf.Max(inner - y, y - (size - 1 - inner)));
                float d = Mathf.Sqrt(dx * dx + dy * dy) / inner; // 0 inside, 1 at the edge
                float a = Mathf.Clamp01(1f - d);
                a = a * a * (3f - 2f * a) * 0.5f;
                px[y * size + x] = new Color(0f, 0f, 0f, a);
            }
            var tex = New(size, size, "T_ReportShadow");
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        static Texture2D MakeWear(int w, int h)
        {
            var rng = new System.Random(4242);
            var alpha = new float[w * h];
            // Patchy gaps (a rubber stamp never inks evenly) plus fine speckle.
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float n = Mathf.PerlinNoise(x * 0.09f + 2.3f, y * 0.09f + 5.1f);
                float a = Mathf.Clamp01((n - 0.66f) * 3f);
                if (rng.NextDouble() < 0.04) a = Mathf.Max(a, 0.55f + (float)rng.NextDouble() * 0.45f);
                alpha[y * w + x] = a;
            }
            var px = new Color32[w * h];
            for (int i = 0; i < px.Length; i++) px[i] = new Color(1f, 1f, 1f, alpha[i] * 0.7f);
            var tex = New(w, h, "T_ReportStampWear");
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }
    }
}
