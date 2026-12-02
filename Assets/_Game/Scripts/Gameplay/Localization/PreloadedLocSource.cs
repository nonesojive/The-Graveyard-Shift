using System;
using System.Collections;
using System.Collections.Generic;
using GraveyardShift.Core.Localization;

namespace GraveyardShift.Gameplay.Localization
{
    /// <summary>Fetches one language's CSV text asynchronously (a web request on WebGL, a fake in tests). <c>done</c> gets null when there is none.</summary>
    public interface ILocFetcher
    {
        IEnumerator Fetch(string code, Action<string> done);
    }

    /// <summary>
    /// Serves CSV text that was fetched ahead of time, for WebGL where StreamingAssets can't be read synchronously
    /// (<see cref="StreamingLocSource"/> says nothing there). <see cref="Has"/> reports only what was fetched.
    /// </summary>
    public sealed class PreloadedLocSource : ILocSource
    {
        readonly Dictionary<string, string> _tables = new Dictionary<string, string>(StringComparer.Ordinal);

        public void Add(string code, string csv)
        {
            if (!string.IsNullOrEmpty(code) && csv != null) _tables[code] = csv;
        }

        public bool Has(string code) => code != null && _tables.ContainsKey(code);

        public bool TryRead(string code, out string csv)
        {
            csv = null;
            return code != null && _tables.TryGetValue(code, out csv);
        }

        /// <summary>Fetches each distinct non-empty code in order through <paramref name="fetcher"/> (a coroutine: yield it), then hands over the source.</summary>
        public static IEnumerator Load(ILocFetcher fetcher, IEnumerable<string> codes, Action<PreloadedLocSource> done)
        {
            var source = new PreloadedLocSource();
            var asked = new HashSet<string>(StringComparer.Ordinal);
            foreach (string code in codes)
            {
                if (string.IsNullOrEmpty(code) || !asked.Add(code)) continue;
                string text = null;
                var it = fetcher.Fetch(code, t => text = t);
                while (it.MoveNext()) yield return it.Current;
                source.Add(code, text);
            }
            done(source);
        }
    }
}
