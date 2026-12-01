using System;
using System.Collections.Generic;
using GraveyardShift.Core.Localization;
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

        readonly List<Entry> _entries = new List<Entry>();
        bool _attached;

        public LocBinder() { Attach(); }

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
            return element;
        }

        /// <summary>Like <see cref="Bind{T}"/> for a line with <c>{name}</c> placeholders; <paramref name="args"/> runs on every refresh.</summary>
        public void BindFormat(TextElement e, string key, Func<(string, object)[]> args)
        {
            _entries.Add(new Entry { Element = e, Key = key, Args = args });
            e.text = Loc.Format(key, args());
        }

        /// <summary>For text a key alone cannot say (a label made from two lookups): <paramref name="text"/> runs on every refresh.</summary>
        public void BindText(TextElement e, Func<string> text)
        {
            _entries.Add(new Entry { Element = e, Text = text });
            e.text = text();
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
