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

        /// <summary>How long one fetch may take before it counts as failed (a stalled request must not hold the title forever).</summary>
        public const float DefaultTimeoutSeconds = 10f;

        /// <summary>
        /// Fetches each distinct non-empty code in order through <paramref name="fetcher"/> (a coroutine: yield it), then hands
        /// over the source. A fetch that has not answered after <paramref name="timeoutSeconds"/> on <paramref name="clock"/>
        /// (real time by default; tests pass a fake) is abandoned and counts as failed. English is tried once more after a
        /// failure; another language that fails is skipped with one warning. Always ends, and always calls <paramref name="done"/>.
        /// </summary>
        public static IEnumerator Load(ILocFetcher fetcher, IEnumerable<string> codes, Action<PreloadedLocSource> done,
            float timeoutSeconds = DefaultTimeoutSeconds, Func<float> clock = null)
        {
            clock = clock ?? (() => UnityEngine.Time.realtimeSinceStartup);
            var source = new PreloadedLocSource();
            var asked = new HashSet<string>(StringComparer.Ordinal);
            foreach (string code in codes)
            {
                if (string.IsNullOrEmpty(code) || !asked.Add(code)) continue;
                string text = null;
                int tries = code == Languages.English ? 2 : 1;
                for (int attempt = 0; attempt < tries && text == null; attempt++)
                {
                    bool answered = false;
                    var it = fetcher.Fetch(code, t => { text = t; answered = true; });
                    float start = clock();
                    while (!answered && it.MoveNext())
                    {
                        yield return it.Current;
                        if (!answered && clock() - start > timeoutSeconds) break;
                    }
                    (it as IDisposable)?.Dispose(); // ends an abandoned web request (its using block)
                }
                if (text == null && code != Languages.English)
                    UnityEngine.Debug.LogWarning("Localization: could not fetch '" + code + ".csv'; that language stays unavailable.");
                source.Add(code, text);
            }
            done(source);
        }
    }
}
