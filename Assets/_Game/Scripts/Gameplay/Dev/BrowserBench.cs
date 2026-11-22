#if GS_BENCH
using System.Collections;
using System.Globalization;
using System.Text;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Minions;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Progression;
using GraveyardShift.Gameplay.Smelting;
using Unity.Profiling;
using UnityEngine;

namespace GraveyardShift.Gameplay.Dev
{
    /// <summary>
    /// The browser bench (spec Docs/superpowers/specs/2026-11-20-browser-bench-design.md). Only in the bench build
    /// (ReleaseBuilds.BuildWebGLBench defines GS_BENCH); the demo and the full game never contain it.
    /// With ?bench=1 in the page URL it sets up the late demo through LateGameSetup (everything the demo sells bought,
    /// a long night, half the graves dug out and half the breakables broken), stands the player at the stair top looking
    /// north, shows FPS and frame-time p50/p95/p99 over the last 300 frames top right, and logs each 300-frame window to
    /// the console as one JSON line {"bench":true,...}. With &amp;views=1 it steps through the stress test's three views,
    /// 300 frames each, then logs {"bench":"done"}. Without the parameter the build plays like the demo.
    /// </summary>
    public sealed class BrowserBench : MonoBehaviour
    {
        const int Window = 300;
        const int Settle = 30;
        const float RefreshSeconds = 0.5f;
        const float FeedSeconds = 1.5f; // the stress test feeds every 45 frames at 30 fps

        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        bool _views;
        bool _ready;      // set-up finished: windows are measured and logged
        bool _logFree;    // log every window (no views run)
        bool _done;       // the views run is over: nothing more is logged
        string _view = "setup";
        int _windowIndex;

        // Frame times, a ring of the last 300 frames, and the current window's own samples.
        readonly float[] _ring = new float[Window];
        readonly float[] _sorted = new float[Window];
        int _ringCount, _ringHead;
        readonly float[] _win = new float[Window];
        int _winCount;
        long _winDraws, _winSetPass, _winTris;
        int _winRenderSamples;
        double _lastFrame = -1;

        ProfilerRecorder _draws, _setPass, _tris;

        // Overlay: cached strings, rebuilt every RefreshSeconds.
        string _line1 = "bench: setting up", _line2 = "", _line3 = "";
        float _nextRefresh;
        GUIStyle _style;
        readonly StringBuilder _sb = new StringBuilder(512);

        MinionSpawner _spawner;
        LateGameSetup.Result _setup;
        LootDef _ore, _branch;
        float _nextFeed;
        int _fed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            string url = Application.absoluteURL;
            bool bench = QueryFlag(url, "bench"), views = QueryFlag(url, "views");
            if (!bench && !views) return;
            var go = new GameObject("BrowserBench");
            DontDestroyOnLoad(go);
            go.AddComponent<BrowserBench>()._views = views;
            // Title is build scene 0 in every build now: the bench plays the Graveyard scene directly (a request-less load
            // never saves, so the bench's run can't overwrite a real save).
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == "Title")
            {
                GraveyardShift.Gameplay.Save.RunRequest.Clear();
                UnityEngine.SceneManagement.SceneManager.LoadScene("Graveyard");
            }
        }

        /// <summary>True if the URL's query has key=1 (or key=true, or a bare key).</summary>
        static bool QueryFlag(string url, string key)
        {
            if (string.IsNullOrEmpty(url)) return false;
            int q = url.IndexOf('?');
            if (q < 0) return false;
            int hash = url.IndexOf('#', q);
            string query = hash < 0 ? url.Substring(q + 1) : url.Substring(q + 1, hash - q - 1);
            foreach (var part in query.Split('&'))
            {
                int eq = part.IndexOf('=');
                string k = eq < 0 ? part : part.Substring(0, eq);
                if (k != key) continue;
                if (eq < 0) return true;
                string v = part.Substring(eq + 1).ToLowerInvariant();
                return v == "1" || v == "true" || v == "yes";
            }
            return false;
        }

        void OnEnable()
        {
            _draws = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            _setPass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            _tris = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
        }

        void OnDisable()
        {
            _draws.Dispose(); _setPass.Dispose(); _tris.Dispose();
        }

        void Start()
        {
            Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None); // one clean JSON line per log
            StartCoroutine(Run());
        }

        IEnumerator Run()
        {
            while (GameSession.Current == null || FindFirstObjectByType<NightController>() == null) yield return null;
            for (int i = 0; i < 10; i++) yield return null; // let every Start run
            var s = GameSession.Current;
            var night = FindFirstObjectByType<NightController>();
            var player = FindFirstObjectByType<FirstPersonMotor>();
            _spawner = FindFirstObjectByType<MinionSpawner>();
            _ore = LateGameSetup.FindLoot(SmelterIntake.OreAsset);
            _branch = LateGameSetup.FindLoot("Loot_DeadBranch");

            _setup = new LateGameSetup.Result();
            LateGameSetup.BuyEverything(s, _setup);
            LateGameSetup.LongNight(s);
            yield return LateGameSetup.NightWithLoot(night, _setup);
            Debug.Log($"[Bench] set up: edition {Edition.Current}, bought {_setup.Bought} of {s.Config.upgrades.Length} ({_setup.BuyMs} ms), " +
                      $"BeginNight {_setup.BeginNightMs} ms, dug {_setup.Dug}, broke {_setup.Broken}, smelter built {Smelter.Active != null && Smelter.Active.Built}");

            var views = LateGameSetup.Views();
            if (!_views)
            {
                Look(player, views[0]);
                for (int i = 0; i < Settle; i++) yield return null;
                StartWindow(views[0].name);
                _logFree = true;
                _ready = true;
                yield break;
            }
            foreach (var v in views)
            {
                Look(player, v);
                _ready = false;
                _view = v.name;
                for (int i = 0; i < Settle; i++) yield return null;
                StartWindow(v.name);
                _ready = true;
                while (_ready) yield return null; // Update logs the window and clears _ready
            }
            _done = true; // the overlay keeps running; nothing more is logged
            Debug.Log("{\"bench\":\"done\"}");
        }

        void Look(FirstPersonMotor player, (string name, Vector3 pos, Vector3 look) v)
        {
            if (player != null) player.Teleport(v.pos, Quaternion.LookRotation(v.look));
        }

        void StartWindow(string view)
        {
            _view = view;
            _winCount = 0;
            _winDraws = _winSetPass = _winTris = 0;
            _winRenderSamples = 0;
        }

        void Update()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            if (_lastFrame >= 0)
            {
                float ms = (float)((now - _lastFrame) * 1000.0);
                _ring[_ringHead] = ms;
                _ringHead = (_ringHead + 1) % Window;
                if (_ringCount < Window) _ringCount++;
                if (_ready && _winCount < Window)
                {
                    _win[_winCount++] = ms;
                    if (_draws.Valid && _draws.LastValue > 0)
                    {
                        _winDraws += _draws.LastValue;
                        _winSetPass += _setPass.Valid ? _setPass.LastValue : 0;
                        _winTris += _tris.Valid ? _tris.LastValue : 0;
                        _winRenderSamples++;
                    }
                    if (_winCount == Window) EndWindow();
                }
            }
            _lastFrame = now;

            if (_setup != null && Time.unscaledTime >= _nextFeed)
            {
                _nextFeed = Time.unscaledTime + FeedSeconds;
                if (LateGameSetup.FeedSmelter(_ore, _branch)) _fed++;
            }

            if (Time.unscaledTime >= _nextRefresh)
            {
                _nextRefresh = Time.unscaledTime + RefreshSeconds;
                RefreshOverlay();
            }
        }

        void EndWindow()
        {
            bool log = _logFree || (_views && !_done);
            if (log)
            {
                System.Array.Copy(_win, _sorted, Window);
                System.Array.Sort(_sorted, 0, Window);
                double sum = 0;
                for (int i = 0; i < Window; i++) sum += _sorted[i];
                double mean = sum / Window;
                _sb.Clear();
                _sb.Append("{\"bench\":true,\"view\":\"").Append(_view).Append('"');
                Num("window", _windowIndex);
                Num("frames", Window);
                Num("t", Time.realtimeSinceStartup, "0.0");
                Num("fps", mean > 0 ? 1000.0 / mean : 0, "0.0");
                Num("p50", Pct(_sorted, Window, 0.5), "0.00");
                Num("p95", Pct(_sorted, Window, 0.95), "0.00");
                Num("p99", Pct(_sorted, Window, 0.99), "0.00");
                Num("max", _sorted[Window - 1], "0.00");
                Num("mean", mean, "0.00");
                Num("loot", LootPickup.Loose.Count);
                Num("minions", _spawner != null ? _spawner.Active.Count : -1);
                Num("graves", Grave.All.Count);
                int n = _winRenderSamples;
                Num("drawCalls", n > 0 ? _winDraws / n : -1);
                Num("setPass", n > 0 ? _winSetPass / n : -1);
                Num("tris", n > 0 ? _winTris / n : -1);
                Num("bought", _setup != null ? _setup.Bought : 0);
                Num("smelterFed", _fed);
                _sb.Append(",\"screen\":\"").Append(Screen.width).Append('x').Append(Screen.height).Append('"');
                _sb.Append(",\"quality\":\"").Append(QualitySettings.names[QualitySettings.GetQualityLevel()]).Append('"');
                _sb.Append(",\"edition\":\"").Append(Edition.Current.ToString()).Append("\"}");
                Debug.Log(_sb.ToString());
                _windowIndex++;
            }
            if (_logFree) StartWindow(_view);
            else _ready = false; // a views run: the coroutine moves on
        }

        void Num(string key, double v, string format)
        {
            _sb.Append(",\"").Append(key).Append("\":").Append(v.ToString(format, Inv));
        }

        void Num(string key, long v)
        {
            _sb.Append(",\"").Append(key).Append("\":").Append(v.ToString(Inv));
        }

        static float Pct(float[] sorted, int n, double q) =>
            n == 0 ? 0f : sorted[Mathf.Clamp((int)(q * (n - 1)), 0, n - 1)];

        void RefreshOverlay()
        {
            int n = _ringCount;
            if (n == 0) return;
            // The ring in any order: only the percentiles are wanted.
            System.Array.Copy(_ring, _sorted, n);
            System.Array.Sort(_sorted, 0, n);
            double sum = 0;
            for (int i = 0; i < n; i++) sum += _sorted[i];
            double mean = sum / n;
            _line1 = $"FPS {(mean > 0 ? 1000.0 / mean : 0):0.0}  ({_view})";
            _line2 = $"ms p50 {Pct(_sorted, n, 0.5):0.0}  p95 {Pct(_sorted, n, 0.95):0.0}  p99 {Pct(_sorted, n, 0.99):0.0}  [{n}]";
            _line3 = $"loot {LootPickup.Loose.Count}  minions {(_spawner != null ? _spawner.Active.Count : 0)}  graves {Grave.All.Count}";
        }

        void OnGUI()
        {
            if (_style == null)
            {
                _style = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, fontSize = 12, wordWrap = false };
                _style.normal.textColor = Color.white;
                _style.padding = new RectOffset(6, 6, 4, 4);
            }
            const float w = 290f, h = 18f;
            float x = Screen.width - w - 8f, y = 8f;
            GUI.Label(new Rect(x, y, w, h), _line1, _style);
            GUI.Label(new Rect(x, y + h, w, h), _line2, _style);
            GUI.Label(new Rect(x, y + 2 * h, w, h), _line3, _style);
        }
    }
}
#endif
