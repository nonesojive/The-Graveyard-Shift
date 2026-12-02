using System.Collections;
using System.Collections.Generic;
using GraveyardShift.Core.Localization;
using GraveyardShift.Gameplay.Player;
using UnityEngine;
using UnityEngine.Networking;

namespace GraveyardShift.Gameplay.Localization
{
    /// <summary>
    /// Loads the language tables before the first scene: the saved choice, else Steam's, else the system's. On Windows that
    /// is synchronous. On WebGL the CSVs have to be fetched from StreamingAssets with a web request, so
    /// <see cref="Pending"/> is true until English and the chosen language (and <c>qps</c> in a development build) have
    /// arrived; <c>TitleScreen</c> waits on it before it builds.
    /// </summary>
    public static class LocBoot
    {
        /// <summary>True while the WebGL preload is still running. Always false elsewhere.</summary>
        public static bool Pending { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Pending = false;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            string saved = GameSettings.Language;
            var system = Application.systemLanguage;
#if UNITY_WEBGL && !UNITY_EDITOR
            // Only languages that can exist are fetched: English, the pick, and the pseudo-language in a development build.
            Pending = true;
            Loc.Defer();
            var codes = new List<string> { Languages.English, LanguagePick.Resolve(saved, system) };
            if (Debug.isDebugBuild) codes.Add(Languages.Pseudo);
            var go = new GameObject("LocPreload");
            Object.DontDestroyOnLoad(go);
            go.AddComponent<Runner>().StartCoroutine(Preload(codes, saved, system));
#else
            Start(new StreamingLocSource(), saved, system);
#endif
        }

        /// <summary>Starts in English, then the chosen language when it has a table; a saved choice with none falls back to Auto with a warning.</summary>
        public static void Start(ILocSource source, string saved, SystemLanguage system)
        {
            string code = LanguagePick.Resolve(saved, system, source.Has);
            if (!string.IsNullOrEmpty(saved) && code != saved)
                Debug.LogWarning("Localization: the saved language '" + saved + "' has no table here; starting in '" + code + "' (Auto).");
            Loc.Init(source, code);
        }

        static IEnumerator Preload(List<string> codes, string saved, SystemLanguage system)
        {
            PreloadedLocSource source = null;
            yield return PreloadedLocSource.Load(new WebFetcher(), codes, s => source = s);
            Start(source ?? new PreloadedLocSource(), saved, system);
            Pending = false;
        }

        sealed class Runner : MonoBehaviour { }

        /// <summary>Reads <c>StreamingAssets/Localization/&lt;code&gt;.csv</c> over HTTP (the streaming path is a URL on WebGL).</summary>
        sealed class WebFetcher : ILocFetcher
        {
            public IEnumerator Fetch(string code, System.Action<string> done)
            {
                string url = Application.streamingAssetsPath + "/Localization/" + code + ".csv";
                using (var req = UnityWebRequest.Get(url))
                {
                    req.timeout = Mathf.CeilToInt(PreloadedLocSource.DefaultTimeoutSeconds); // a backstop; Load's own clock check is the real deadline
                    var op = req.SendWebRequest();
                    // Poll, never yield the operation itself: a stalled request would then hold this coroutine, and
                    // PreloadedLocSource.Load, which gives up on a fetch by disposing it, could never get to it.
                    while (!op.isDone) yield return null;
                    if (req.result == UnityWebRequest.Result.Success) done(req.downloadHandler.text);
                    else
                    {
                        // PreloadedLocSource.Load warns once for a failed language (English's failure is logged by Loc.Init).
                        Debug.Log("Localization: fetching " + url + " failed: " + req.error);
                        done(null);
                    }
                }
            }
        }
    }
}
