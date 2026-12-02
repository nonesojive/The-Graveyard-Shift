using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using GraveyardShift.Core.Localization;
using UnityEngine;
using UnityEngine.UIElements;

namespace GraveyardShift.UI
{
    /// <summary>
    /// Marks a literal localization key that is stored in a table or passed on before it is looked up, so the key scan
    /// (<c>LocKeyTests</c>) still sees it. Returns the key unchanged.
    /// </summary>
    public static class L
    {
        public static string Key(string key) => key;
    }

    /// <summary>
    /// Keeps UI Toolkit text in step with the language. Bind an element to a key (or a key with arguments, or a function
    /// that builds the text) and it is set now and again every time <see cref="Loc.Changed"/> fires. A screen that
    /// builds its elements once makes one binder, binds each text once and never touches the text again.
    /// <para>The binder listens from its construction until <see cref="Dispose"/>; <see cref="Attach"/> listens again
    /// (a screen that is closed stops listening, and re-attaches on open). Nothing here allocates per frame: texts are
    /// set only on a language change.</para>
    /// </summary>
    public sealed class LocBinder : IDisposable
    {
        struct Entry
        {
            public TextElement Element;
            public string Key;
            public Func<(string, object)[]> Args;
            public Func<string> Text;
            public Action Run;
        }

        /// <summary>
        /// USS class for a text that cannot wrap (a button, a tab): when its translation is wider than its box the binder
        /// shrinks the font, one step at a time down to <see cref="ShrinkToFit"/>'s floor, instead of letting it overflow.
        /// </summary>
        public const string FitClass = "gs-fit";

        sealed class FitState
        {
            public float Base;        // the font size before any shrinking (resolved)
            public StyleLength Inline; // the element's own inline size before any shrinking (usually unset)
        }

        static readonly ConditionalWeakTable<TextElement, FitState> s_fit = new ConditionalWeakTable<TextElement, FitState>();

        readonly List<Entry> _entries = new List<Entry>();
        readonly HashSet<TextElement> _hooked = new HashSet<TextElement>();
        bool _attached;

        public LocBinder() { Attach(); }

        /// <summary>
        /// Shrinks <paramref name="e"/>'s font so its text fits the width of its box, to at most <paramref name="floor"/>
        /// times the size it had (0.8 = one step: a fifth smaller); below that the text overflows and the layout has to
        /// give it room. Needs a laid-out element (it reads the box and the resolved font size). Does nothing when the text
        /// already fits, and never grows the font: <see cref="ResetFit"/> puts the original size back first.
        /// </summary>
        public static void ShrinkToFit(TextElement e, float floor = 0.8f)
        {
            if (e == null || e.panel == null || string.IsNullOrEmpty(e.text)) return;
            float room = e.contentRect.width;
            float cur = e.resolvedStyle.fontSize;
            if (float.IsNaN(room) || room <= 0f || cur <= 0f) return;
            var st = s_fit.GetValue(e, x => new FitState { Base = x.resolvedStyle.fontSize, Inline = x.style.fontSize });
            float need = e.MeasureTextSize(e.text, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined).x;
            if (need <= room + 0.5f) return;
            float target = Mathf.Max(st.Base * floor, Mathf.Floor(cur * room / need * 2f) / 2f); // half pixels, rounded down
            if (target < cur - 0.1f) e.style.fontSize = target;
        }

        /// <summary>Puts back the font size <see cref="ShrinkToFit"/> took (the next layout may shrink it again).</summary>
        public static void ResetFit(TextElement e)
        {
            if (e != null && s_fit.TryGetValue(e, out var st)) e.style.fontSize = st.Inline;
        }

        static void OnGeometry(GeometryChangedEvent ev)
        {
            if (ev.target is TextElement t && t.ClassListContains(FitClass)) ShrinkToFit(t);
        }

        /// <summary>A bound text that wears <see cref="FitClass"/> is fitted whenever its box changes and again after a refresh.</summary>
        void Hook(TextElement e)
        {
            if (_hooked.Add(e)) e.RegisterCallback<GeometryChangedEvent>(OnGeometry);
        }

        /// <summary>Starts listening for language changes (does nothing if it already is).</summary>
        public void Attach()
        {
            if (_attached) return;
            _attached = true;
            Loc.Changed += Refresh;
        }

        /// <summary>Sets <paramref name="element"/>'s text to <c>Loc.Get(key)</c> now and on every language change.</summary>
        public T Bind<T>(T element, string key) where T : TextElement
        {
            _entries.Add(new Entry { Element = element, Key = key });
            element.text = Loc.Get(key);
            Hook(element);
            return element;
        }

        /// <summary>Like <see cref="Bind{T}"/> for a line with <c>{name}</c> placeholders; <paramref name="args"/> runs on every refresh.</summary>
        public void BindFormat(TextElement e, string key, Func<(string, object)[]> args)
        {
            _entries.Add(new Entry { Element = e, Key = key, Args = args });
            e.text = Loc.Format(key, args());
            Hook(e);
        }

        /// <summary>For text a key alone cannot say (a label made from two lookups): <paramref name="text"/> runs on every refresh.</summary>
        public void BindText(TextElement e, Func<string> text)
        {
            _entries.Add(new Entry { Element = e, Text = text });
            e.text = text();
            Hook(e);
        }

        /// <summary>Runs <paramref name="refresh"/> on every language change (and not now), for texts the screen sets itself.</summary>
        public void OnChange(Action refresh) => _entries.Add(new Entry { Run = refresh });

        /// <summary>Sets every bound text again.</summary>
        public void Refresh()
        {
            for (int i = 0; i < _entries.Count; i++)
            {
                var e = _entries[i];
                if (e.Run != null) { e.Run(); continue; }
                if (e.Text != null) e.Element.text = e.Text();
                else if (e.Args != null) e.Element.text = Loc.Format(e.Key, e.Args());
                else e.Element.text = Loc.Get(e.Key);
                if (e.Element.ClassListContains(FitClass))
                {
                    // The new text may be longer or shorter: start from the original size and fit once the layout has run.
                    ResetFit(e.Element);
                    var el = e.Element;
                    el.schedule.Execute(() => ShrinkToFit(el)).ExecuteLater(60);
                }
            }
        }

        /// <summary>Stops listening. The bindings stay, <see cref="Attach"/> and <see cref="Refresh"/> bring them back.</summary>
        public void Dispose()
        {
            if (!_attached) return;
            _attached = false;
            Loc.Changed -= Refresh;
        }
    }
}
