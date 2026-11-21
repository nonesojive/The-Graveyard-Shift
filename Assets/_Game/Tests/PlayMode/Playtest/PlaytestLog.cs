using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace GraveyardShift.Tests.Playtest
{
    /// <summary>A tiny JSON object builder (no dependencies): fields in order, numbers in the invariant culture.</summary>
    public sealed class J
    {
        readonly StringBuilder _sb = new("{");
        bool _first = true;

        public J F(string key, object value)
        {
            if (!_first) _sb.Append(',');
            _first = false;
            Str(_sb, key);
            _sb.Append(':');
            Val(_sb, value);
            return this;
        }

        public override string ToString() => _sb + "}";

        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static void Val(StringBuilder sb, object v)
        {
            switch (v)
            {
                case null: sb.Append("null"); break;
                case J j: sb.Append(j.ToString()); break;
                case Raw r: sb.Append(r.Json); break;
                case string s: Str(sb, s); break;
                case bool b: sb.Append(b ? "true" : "false"); break;
                case int or long or short or byte: sb.Append(Convert.ToInt64(v, Inv).ToString(Inv)); break;
                case float f: Num(sb, f); break;
                case double d: Num(sb, d); break;
                case Vector3 p: sb.Append('['); Num(sb, Math.Round(p.x, 2)); sb.Append(','); Num(sb, Math.Round(p.y, 2)); sb.Append(','); Num(sb, Math.Round(p.z, 2)); sb.Append(']'); break;
                case Enum e: Str(sb, e.ToString()); break;
                case IDictionary dict:
                    sb.Append('{');
                    bool firstK = true;
                    foreach (DictionaryEntry kv in dict)
                    {
                        if (!firstK) sb.Append(',');
                        firstK = false;
                        Str(sb, kv.Key.ToString());
                        sb.Append(':');
                        Val(sb, kv.Value);
                    }
                    sb.Append('}');
                    break;
                case IEnumerable list:
                    sb.Append('[');
                    bool first = true;
                    foreach (var item in list)
                    {
                        if (!first) sb.Append(',');
                        first = false;
                        Val(sb, item);
                    }
                    sb.Append(']');
                    break;
                default: Str(sb, v.ToString()); break;
            }
        }

        static void Num(StringBuilder sb, double d)
        {
            if (double.IsNaN(d) || double.IsInfinity(d)) { sb.Append("null"); return; }
            sb.Append(Math.Round(d, 3).ToString("0.###", Inv));
        }

        static void Str(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }

        /// <summary>Pre-built JSON, written as is.</summary>
        public sealed class Raw { public readonly string Json; public Raw(string json) => Json = json; }
    }

    /// <summary>
    /// A run's artefacts in Docs/playtest/2026-11-21/&lt;id&gt;/: events.jsonl (one JSON object a line: t = game seconds
    /// since the run began, night, phase, type, then the event's fields), summaries.json (one entry a night), run.json,
    /// and shots/nNN_tSSSS_label.png (the player camera rendered into a RenderTexture: batch mode renders nothing itself).
    /// </summary>
    public sealed class PlaytestLog : IDisposable
    {
        public const float ShotInterval = 15f; // at most one routine shot per 15 s of game time
        /// <summary>Routine shots per run at most (key moments are always kept); long runs space them out instead.</summary>
        public const int MaxRoutineShots = 60;
        /// <summary>Game seconds between routine shots: 15 s, or longer so a long run's routine shots spread over it.</summary>
        public float RoutineInterval = ShotInterval;
        public int RoutineShots { get; private set; }
        const int ShotW = 1280, ShotH = 720;

        public readonly string Dir, ShotDir;
        readonly StreamWriter _events;
        readonly List<string> _summaries = new();
        readonly Dictionary<string, int> _keyShotsThisNight = new();
        float _lastShot = -999f, _lastRoutine = -999f;
        int _shotNight = -1;

        public Func<float> GameTime = () => Time.time;
        public Func<int> Night = () => 0;
        public Func<string> Phase = () => "";
        public int EventCount { get; private set; }
        public int ShotCount { get; private set; }

        public PlaytestLog(string dir)
        {
            Dir = dir;
            ShotDir = Path.Combine(dir, "shots");
            Directory.CreateDirectory(dir);
            // A fresh run: never mix two runs' artefacts.
            foreach (var f in new[] { "events.jsonl", "summaries.json", "run.json" })
                if (File.Exists(Path.Combine(dir, f))) File.Delete(Path.Combine(dir, f));
            if (Directory.Exists(ShotDir)) Directory.Delete(ShotDir, true);
            Directory.CreateDirectory(ShotDir);
            _events = new StreamWriter(Path.Combine(dir, "events.jsonl"), false, new UTF8Encoding(false)) { AutoFlush = true };
        }

        public void Event(string type, params (string key, object value)[] fields)
        {
            var j = new J().F("t", Math.Round(GameTime(), 2)).F("night", Night()).F("phase", Phase()).F("type", type);
            foreach (var (k, v) in fields) j.F(k, v);
            _events.WriteLine(j.ToString());
            EventCount++;
        }

        public void SetSummaries(IEnumerable<J> nights)
        {
            _summaries.Clear();
            foreach (var n in nights) _summaries.Add(n.ToString());
            File.WriteAllText(Path.Combine(Dir, "summaries.json"), "[\n  " + string.Join(",\n  ", _summaries) + "\n]\n");
        }

        public void WriteRun(J run) => File.WriteAllText(Path.Combine(Dir, "run.json"), run + "\n");

        /// <summary>
        /// A screenshot. Routine shots (key = false) come at most every 15 s of game time; key moments always, but each
        /// label at most <paramref name="perNight"/> times a night. Returns the path, or null if skipped.
        /// </summary>
        public string Shot(Camera cam, string label, bool key, int perNight = 1, Texture2D overlay = null)
        {
            if (cam == null) return null;
            float t = GameTime();
            int night = Night();
            if (night != _shotNight) { _shotNight = night; _keyShotsThisNight.Clear(); }
            if (key)
            {
                _keyShotsThisNight.TryGetValue(label, out int n);
                if (n >= perNight) return null;
                _keyShotsThisNight[label] = n + 1;
            }
            else if (t - _lastShot < ShotInterval || t - _lastRoutine < RoutineInterval || RoutineShots >= MaxRoutineShots) return null;
            if (!key) { _lastRoutine = t; RoutineShots++; }
            _lastShot = t;

            var tex = Render(cam, ShotW, ShotH);
            if (overlay != null) Composite(tex, overlay);
            string name = $"n{night:00}_t{Mathf.FloorToInt(t):0000}_{label}.png";
            string path = Path.Combine(ShotDir, name);
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.Destroy(tex);
            ShotCount++;
            Event("shot", ("file", "shots/" + name), ("label", label));
            return path;
        }

        public static Texture2D Render(Camera cam, int w, int h)
        {
            var rt = RenderTexture.GetTemporary(w, h, 24);
            var prev = cam.targetTexture;
            cam.targetTexture = rt;
            cam.Render();
            cam.targetTexture = prev;
            var tex = Read(rt);
            RenderTexture.ReleaseTemporary(rt);
            return tex;
        }

        public static Texture2D Read(RenderTexture rt)
        {
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            return tex;
        }

        /// <summary>A UI panel (straight alpha) laid over a camera render of the same size.</summary>
        static void Composite(Texture2D back, Texture2D ui)
        {
            if (ui.width != back.width || ui.height != back.height) return;
            var b = back.GetPixels32();
            var u = ui.GetPixels32();
            for (int i = 0; i < b.Length; i++)
            {
                float a = u[i].a / 255f;
                b[i] = new Color32(
                    (byte)Mathf.Clamp(u[i].r * a + b[i].r * (1f - a), 0, 255),
                    (byte)Mathf.Clamp(u[i].g * a + b[i].g * (1f - a), 0, 255),
                    (byte)Mathf.Clamp(u[i].b * a + b[i].b * (1f - a), 0, 255), 255);
            }
            back.SetPixels32(b);
            back.Apply();
        }

        public void Dispose() => _events?.Dispose();

        /// <summary>
        /// A UI Toolkit document drawn into a RenderTexture instead of the screen (the upgrade tree, the paper), so batch
        /// mode can capture it (the same trick as ClockOffTests.PaperShot). Put back on Dispose.
        /// </summary>
        public sealed class PanelShot : IDisposable
        {
            readonly UIDocument _doc;
            readonly PanelSettings _original, _settings;
            readonly RenderTexture _rt;

            public PanelShot(UIDocument doc)
            {
                _doc = doc;
                _original = doc.panelSettings;
                _rt = new RenderTexture(ShotW, ShotH, 24, RenderTextureFormat.ARGB32);
                _settings = Object.Instantiate(_original);
                _settings.targetTexture = _rt;
                _settings.clearColor = true;
                _settings.colorClearValue = Color.clear;
                doc.panelSettings = _settings;
            }

            public Texture2D Grab() => Read(_rt);

            public void Dispose()
            {
                if (_doc != null) _doc.panelSettings = _original;
                Object.Destroy(_settings);
                _rt.Release();
                Object.Destroy(_rt);
            }
        }
    }
}
