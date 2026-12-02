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
        /// Fetches every distinct non-empty code through <paramref name="fetcher"/> at the same time (one coroutine: yield it),
        /// then hands over the source. A fetch that has not answered after <paramref name="timeoutSeconds"/> on
        /// <paramref name="clock"/> (real time by default; tests pass a fake) is dropped (its enumerator disposed, which ends the
        /// web request) and counts as failed. The clock is checked here every frame, so it works however the fetcher waits. English
        /// is tried once more after a failure; another language that fails is skipped with one warning. So the whole load takes
        /// at most two timeouts (20 s), whatever the network does. Always ends, and always calls <paramref name="done"/>.
        /// </summary>
        public static IEnumerator Load(ILocFetcher fetcher, IEnumerable<string> codes, Action<PreloadedLocSource> done,
            float timeoutSeconds = DefaultTimeoutSeconds, Func<float> clock = null)
        {
            clock = clock ?? (() => UnityEngine.Time.realtimeSinceStartup);
            var source = new PreloadedLocSource();
            var asked = new HashSet<string>(StringComparer.Ordinal);
            var jobs = new List<Job>();
            foreach (string code in codes)
                if (!string.IsNullOrEmpty(code) && asked.Add(code)) jobs.Add(new Job(fetcher, code, clock()));

            while (Step(jobs, timeoutSeconds, clock)) yield return null;

            if (asked.Contains(Languages.English) && !jobs.Exists(j => j.Code == Languages.English && j.Text != null))
            {
                var retry = new List<Job> { new Job(fetcher, Languages.English, clock()) };
                while (Step(retry, timeoutSeconds, clock)) yield return null;
                jobs.RemoveAll(j => j.Code == Languages.English);
                jobs.AddRange(retry);
            }

            foreach (var j in jobs)
            {
                if (j.Text == null && j.Code != Languages.English)
                    UnityEngine.Debug.LogWarning("Localization: could not fetch '" + j.Code + ".csv'; that language stays unavailable.");
                source.Add(j.Code, j.Text);
            }
            done(source);
        }

        sealed class Job
        {
            public readonly string Code;
            public readonly float Start;
            public IEnumerator Run;
            public string Text;
            public bool Answered, Finished;

            public Job(ILocFetcher fetcher, string code, float start)
            {
                Code = code; Start = start;
                Run = fetcher.Fetch(code, t => { Text = t; Answered = true; });
            }

            public void Finish()
            {
                Finished = true;
                (Run as IDisposable)?.Dispose(); // ends an abandoned web request (its using block)
                Run = null;
            }
        }

        /// <summary>Advances every unfinished job one step; true while any is still going.</summary>
        static bool Step(List<Job> jobs, float timeoutSeconds, Func<float> clock)
        {
            bool any = false;
            for (int i = 0; i < jobs.Count; i++)
            {
                var j = jobs[i];
                if (j.Finished) continue;
                if (j.Answered || clock() - j.Start > timeoutSeconds || !j.Run.MoveNext()) j.Finish();
                else any = true;
            }
            return any;
        }
    }
}