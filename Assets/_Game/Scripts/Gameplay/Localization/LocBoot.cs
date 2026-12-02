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

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            string code = LanguagePick.Resolve(GameSettings.Language, Application.systemLanguage);
#if UNITY_WEBGL && !UNITY_EDITOR
            Pending = true;
            Loc.Defer();
            var codes = new List<string> { Languages.English, code };
            if (Debug.isDebugBuild) codes.Add(Languages.Pseudo);
            var go = new GameObject("LocPreload");
            Object.DontDestroyOnLoad(go);
            go.AddComponent<Runner>().StartCoroutine(Preload(codes, code));
#else
            Loc.Init(new StreamingLocSource(), code);
#endif
        }

        static IEnumerator Preload(List<string> codes, string code)
        {
            PreloadedLocSource source = null;
            yield return PreloadedLocSource.Load(new WebFetcher(), codes, s => source = s);
            Loc.Init(source ?? new PreloadedLocSource(), code);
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
                    req.timeout = Mathf.CeilToInt(PreloadedLocSource.DefaultTimeoutSeconds); // a stall becomes a failure
                    yield return req.SendWebRequest();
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
