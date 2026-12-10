using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using GraveyardShift.Core.Economy;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Progression;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;

namespace GraveyardShift.Gameplay.Feedback
{
    /// <summary>
    /// Player feedback (owner, 2026-11-25: public on itch.io now, Steam later). <see cref="Submit"/> first keeps the
    /// entry on the player's machine, then posts it to the Google Sheet's web app (<see cref="FeedbackConfig"/>); what
    /// could not be sent (offline, no address yet, a timeout) is sent again on the next launch. Never throws, never
    /// blocks: the send is a coroutine on a hidden object kept across scenes.
    /// <para>Where it is kept: Windows, <c>persistentDataPath/feedback/pending/&lt;id&gt;.json</c> (+ <c>.jpg</c>),
    /// moved to <c>feedback/sent/</c> once the sheet accepts it, so the player's own copy stays. The browser has no
    /// reliable file system: PlayerPrefs <c>gs.feedback.pending</c> holds unsent entries (without their screenshot,
    /// which only goes with the first try).</para>
    /// <para>The post is <c>text/plain</c> JSON: a "simple" request, so a browser sends it to Apps Script with no CORS
    /// preflight. The sheet's script answers {"ok":true} and ignores an id it has already stored, so a retry after a
    /// lost reply never makes a second row.</para>
    /// </summary>
    public static class FeedbackService
    {
        public const int MaxTextLength = 2000, MaxContactLength = 120;
        public const float MinSecondsBetween = 10f;
        public const int ScreenshotWidth = 960, ScreenshotQuality = 72;
        const string PendingPref = "gs.feedback.pending";
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public enum Result { Sent, SavedForLater, TooSoon, Empty }

        /// <summary>Every accepted submission (the playtest recorder logs it with the moment it happened).</summary>
        public static event Action<FeedbackEntry> Submitted;
        /// <summary>A send finished: the entry and whether the sheet took it.</summary>
        public static event Action<FeedbackEntry, bool> SendFinished;

        /// <summary>Test hook: replaces the web request (the body in, true if accepted).</summary>
        public static Func<string, bool> FakeSend;
        /// <summary>Test hook: replaces the local folder (Windows) for the pending and sent copies.</summary>
        public static string OverrideDir;
        /// <summary>Test hook: replaces the endpoint from <see cref="FeedbackConfig"/>. null = use the config, "" = no address (nothing is ever posted).</summary>
        public static string OverrideEndpoint;

        static float s_lastSubmit = -999f;
        static Runner s_runner;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Submitted = null; SendFinished = null; FakeSend = null; OverrideDir = null; OverrideEndpoint = null;
            s_lastSubmit = -999f; s_runner = null;
        }

        /// <summary>Test hook: forgets the last submission's time (the <see cref="MinSecondsBetween"/> guard).</summary>
        public static void ForgetLastSubmit() => s_lastSubmit = -999f;

        /// <summary>At start: anything left from an earlier session goes out now (quietly).</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void RetryAtStart()
        {
            if (Application.isBatchMode) return; // tests and builds never post
            Runner.Get().StartCoroutine(Runner.Get().RetryPending());
        }

        static bool IsWebGL => Application.platform == RuntimePlatform.WebGLPlayer;

        public static string Dir => OverrideDir ?? Path.Combine(Application.persistentDataPath, "feedback");
        static string PendingDir => Path.Combine(Dir, "pending");
        static string SentDir => Path.Combine(Dir, "sent");

        /// <summary>The game's context for a new entry: version, edition, hardware, the run's state, where the player is.</summary>
        public static FeedbackEntry NewEntry()
        {
            var e = new FeedbackEntry
            {
                id = Guid.NewGuid().ToString("N"),
                createdUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", Inv),
                version = Application.version,
                edition = Edition.Current.ToString(),
                platform = Application.platform.ToString(),
                os = SystemInfo.operatingSystem,
                gpu = SystemInfo.graphicsDeviceName,
                screen = Screen.width + "x" + Screen.height,
                quality = QualitySettings.names.Length > 0 ? QualitySettings.names[QualitySettings.GetQualityLevel()] : "",
                fps = Mathf.Round(Runner.Get().Fps * 10f) / 10f,
                scene = SceneManager.GetActiveScene().name,
                where = "title",
                night = -1,
                phase = "",
            };
            var s = GameSession.Current;
            if (s != null)
            {
                e.night = s.Clock != null ? s.Clock.NightIndex : -1;
                e.phase = s.Clock != null ? s.Clock.Phase.ToString() : "";
                e.playMinutes = (float)Math.Round(s.PlaySeconds / 60.0, 1);
                e.power = s.Wallet.Get(Resource.Power);
                e.metal = s.Wallet.Get(Resource.Metal);
                e.wood = s.Wallet.Get(Resource.Wood);
                e.lifetimePower = s.Wallet.LifetimeEarned(Resource.Power);
                if (s.Config != null) foreach (var u in s.Config.upgrades) if (u != null && s.Upgrades.LevelOf(u) > 0) e.owned++;
            }
            var player = UnityEngine.Object.FindFirstObjectByType<FirstPersonMotor>();
            if (player != null)
            {
                var p = player.transform.position;
                e.position = string.Format(Inv, "{0:0.0},{1:0.0},{2:0.0}", p.x, p.y, p.z);
                e.where = p.y < NightController.BreakroomBelowY ? "workshop" : Districts.DistrictMap.InYard(UnityEngine.Object.FindFirstObjectByType<Districts.DistrictMap>(), p) ? "yard" : "district"; // loc-ok: telemetry label or code identifier, not player text
            }
            return e;
        }

        /// <summary>
        /// The world as the player sees it (the main camera and its overlay, not the menus), JPG-encoded at
        /// <see cref="ScreenshotWidth"/> wide. Null without a camera (the title). Call it before a menu covers the view.
        /// </summary>
        public static byte[] CaptureView()
        {
            var cam = Camera.main;
            if (cam == null) return null;
            int w = ScreenshotWidth, h = Mathf.Max(1, Mathf.RoundToInt(w * (Screen.height / (float)Mathf.Max(1, Screen.width))));
            var rt = RenderTexture.GetTemporary(w, h, 24);
            var prevTarget = cam.targetTexture;
            var prevActive = RenderTexture.active;
            Texture2D tex = null;
            try
            {
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                tex.Apply();
                return tex.EncodeToJPG(ScreenshotQuality);
            }
            catch (Exception ex) { Debug.LogWarning("[Feedback] screenshot: " + ex.Message); return null; }
            finally
            {
                cam.targetTexture = prevTarget;
                RenderTexture.active = prevActive;
                RenderTexture.ReleaseTemporary(rt);
                if (tex != null) UnityEngine.Object.Destroy(tex);
            }
        }

        /// <summary>
        /// Keeps the entry locally, then sends it. <paramref name="jpg"/> (optional) goes with it. Empty text and no
        /// rating is refused; so is a second submission within <see cref="MinSecondsBetween"/> s.
        /// </summary>
        public static Result Submit(FeedbackEntry e, byte[] jpg)
        {
            if (e == null) return Result.Empty;
            e.text = Clip(e.text, MaxTextLength);
            e.contact = Clip(e.contact, MaxContactLength);
            if (string.IsNullOrWhiteSpace(e.text) && e.rating <= 0) return Result.Empty;
            if (Time.realtimeSinceStartup - s_lastSubmit < MinSecondsBetween) return Result.TooSoon;
            s_lastSubmit = Time.realtimeSinceStartup;
            e.hasScreenshot = jpg != null && jpg.Length > 0;
            e.screenshotJpgBase64 = null;
            KeepPending(e, jpg);
            try { Submitted?.Invoke(e); } catch (Exception ex) { Debug.LogException(ex); }
            bool canSend = FakeSend != null || !string.IsNullOrEmpty(Endpoint);
            if (!canSend) return Result.SavedForLater;
            Runner.Get().StartCoroutine(Runner.Get().Send(e, jpg));
            return Result.Sent; // on its way; SendFinished says how it went
        }

        static string Endpoint
        {
            get
            {
                if (OverrideEndpoint != null) return OverrideEndpoint.Trim();
                var c = FeedbackConfig.Load();
                return c != null ? (c.endpointUrl ?? "").Trim() : "";
            }
        }

        static string Clip(string s, int max) => string.IsNullOrEmpty(s) ? "" : s.Length > max ? s.Substring(0, max) : s.Trim();

        /// <summary>The body sent: the entry as JSON, the screenshot inline as base64.</summary>
        public static string Body(FeedbackEntry e, byte[] jpg)
        {
            e.screenshotJpgBase64 = jpg != null && jpg.Length > 0 ? Convert.ToBase64String(jpg) : null;
            string json = JsonUtility.ToJson(e);
            e.screenshotJpgBase64 = null;
            return json;
        }

        // ───────────────────────── the local copy ─────────────────────────

        [Serializable] sealed class PendingList { public List<FeedbackEntry> items = new(); }

        static void KeepPending(FeedbackEntry e, byte[] jpg)
        {
            try
            {
                if (IsWebGL)
                {
                    var list = ReadPrefs();
                    list.items.Add(e);
                    while (list.items.Count > 20) list.items.RemoveAt(0); // a long-offline player keeps the newest 20
                    PlayerPrefs.SetString(PendingPref, JsonUtility.ToJson(list));
                    PlayerPrefs.Save();
                    return;
                }
                Directory.CreateDirectory(PendingDir);
                File.WriteAllText(Path.Combine(PendingDir, e.id + ".json"), JsonUtility.ToJson(e, true), new UTF8Encoding(false));
                if (jpg != null && jpg.Length > 0) File.WriteAllBytes(Path.Combine(PendingDir, e.id + ".jpg"), jpg);
            }
            catch (Exception ex) { Debug.LogWarning("[Feedback] could not keep it locally: " + ex.Message); }
        }

        static PendingList ReadPrefs()
        {
            try
            {
                var json = PlayerPrefs.GetString(PendingPref, "");
                var l = string.IsNullOrEmpty(json) ? null : JsonUtility.FromJson<PendingList>(json);
                return l ?? new PendingList();
            }
            catch { return new PendingList(); }
        }

        static void MarkSent(FeedbackEntry e)
        {
            try
            {
                if (IsWebGL)
                {
                    var list = ReadPrefs();
                    list.items.RemoveAll(x => x.id == e.id);
                    PlayerPrefs.SetString(PendingPref, JsonUtility.ToJson(list));
                    PlayerPrefs.Save();
                    return;
                }
                Directory.CreateDirectory(SentDir);
                foreach (var ext in new[] { ".json", ".jpg" })
                {
                    string from = Path.Combine(PendingDir, e.id + ext), to = Path.Combine(SentDir, e.id + ext);
                    if (!File.Exists(from)) continue;
                    if (File.Exists(to)) File.Delete(to);
                    File.Move(from, to);
                }
            }
            catch (Exception ex) { Debug.LogWarning("[Feedback] could not file the sent copy: " + ex.Message); }
        }

        /// <summary>Entries not yet sent, oldest first (with their screenshot on Windows).</summary>
        public static List<(FeedbackEntry entry, byte[] jpg)> Pending()
        {
            var result = new List<(FeedbackEntry, byte[])>();
            try
            {
                if (IsWebGL)
                {
                    foreach (var e in ReadPrefs().items) result.Add((e, null));
                    return result;
                }
                if (!Directory.Exists(PendingDir)) return result;
                var files = Directory.GetFiles(PendingDir, "*.json");
                Array.Sort(files, (a, b) => File.GetLastWriteTimeUtc(a).CompareTo(File.GetLastWriteTimeUtc(b)));
                foreach (var f in files)
                {
                    var e = JsonUtility.FromJson<FeedbackEntry>(File.ReadAllText(f));
                    if (e == null || string.IsNullOrEmpty(e.id)) continue;
                    string jpgPath = Path.ChangeExtension(f, ".jpg");
                    result.Add((e, File.Exists(jpgPath) ? File.ReadAllBytes(jpgPath) : null));
                }
            }
            catch (Exception ex) { Debug.LogWarning("[Feedback] reading the pending copies: " + ex.Message); }
            return result;
        }

        // ───────────────────────── sending ─────────────────────────

        /// <summary>A hidden object kept across scenes: runs the sends and keeps a smoothed frame rate for the context.</summary>
        sealed class Runner : MonoBehaviour
        {
            public float Fps { get; private set; } = 60f;

            public static Runner Get()
            {
                if (s_runner != null) return s_runner;
                var go = new GameObject("FeedbackSender") { hideFlags = HideFlags.HideInHierarchy };
                DontDestroyOnLoad(go);
                s_runner = go.AddComponent<Runner>();
                return s_runner;
            }

            void Update()
            {
                float dt = Time.unscaledDeltaTime;
                if (dt > 0f) Fps = Mathf.Lerp(Fps, 1f / dt, 0.05f);
            }

            public IEnumerator Send(FeedbackEntry e, byte[] jpg)
            {
                string body = Body(e, jpg);
                bool ok = false;
                if (FakeSend != null) ok = FakeSend(body);
                else
                {
                    string url = Endpoint;
                    if (!string.IsNullOrEmpty(url))
                    {
                        var cfg = FeedbackConfig.Load();
                        using var req = new UnityWebRequest(url, UnityWebRequest.kHttpVerbPOST)
                        {
                            uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body)) { contentType = "text/plain;charset=utf-8" },
                            downloadHandler = new DownloadHandlerBuffer(),
                            timeout = cfg != null ? cfg.timeoutSeconds : 20,
                        };
                        yield return req.SendWebRequest();
                        ok = req.result == UnityWebRequest.Result.Success && (req.downloadHandler.text ?? "").Contains("\"ok\":true");
                        if (!ok) Debug.LogWarning($"[Feedback] not sent yet ({req.result} {req.responseCode}): kept for the next launch");
                    }
                }
                if (ok) MarkSent(e);
                try { SendFinished?.Invoke(e, ok); } catch (Exception ex) { Debug.LogException(ex); }
            }

            public IEnumerator RetryPending()
            {
                yield return null;
                if (FakeSend == null && string.IsNullOrEmpty(Endpoint)) yield break;
                int n = 0;
                foreach (var (e, jpg) in Pending())
                {
                    if (n++ >= 10) yield break; // a few at a time; the rest next launch
                    yield return Send(e, jpg);
                }
            }
        }
    }
}
