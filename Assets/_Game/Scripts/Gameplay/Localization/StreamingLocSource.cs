using System;
using System.IO;
using GraveyardShift.Core.Localization;
using UnityEngine;

namespace GraveyardShift.Gameplay.Localization
{
    /// <summary>
    /// Reads <c>StreamingAssets/Localization/&lt;code&gt;.csv</c> from disk (UTF-8). Not on WebGL: there the files need a web
    /// request, so it says so once. The browser build preloads the tables with
    /// <see cref="PreloadedLocSource"/> instead (<see cref="LocBoot"/>).
    /// </summary>
    public sealed class StreamingLocSource : ILocSource
    {
        static bool s_warnedWebGl;

        public bool Has(string code)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return false;
#else
            try { return File.Exists(Path.Combine(Application.streamingAssetsPath, "Localization", code + ".csv")); }
            catch (Exception) { return false; }
#endif
        }

        public bool TryRead(string code, out string csv)
        {
            csv = null;
#if UNITY_WEBGL && !UNITY_EDITOR
            if (!s_warnedWebGl)
            {
                s_warnedWebGl = true;
                Debug.LogWarning("Localization: StreamingAssets can't be read synchronously on WebGL; staying in English.");
            }
            return false;
#else
            try
            {
                string path = Path.Combine(Application.streamingAssetsPath, "Localization", code + ".csv");
                if (!File.Exists(path)) return false;
                csv = File.ReadAllText(path);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("Localization: could not read '" + code + ".csv': " + e.Message);
                return false;
            }
#endif
        }
    }
}
