#if GS_RECORD || UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Onboarding;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Minions;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Progression;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace GraveyardShift.Gameplay.Dev
{
    /// <summary>
    /// The playtest recorder (owner, 2026-11-24: "a test build that gathers information you can use: performance, my
    /// inputs, the time it takes to do things"). Only in the playtest build (ReleaseBuilds.BuildWindowsPlaytest defines
    /// GS_RECORD; compiled in the editor too, for its test, but it only boots itself with the define). The shipping
    /// builds never contain it. Nothing leaves the PC: each session writes a folder next to the exe,
    /// Playtests/&lt;yyyy-MM-dd_HH-mm-ss&gt;/:
    ///  - session.json: build, edition, hardware, screen, quality and the player's settings, start and end time;
    ///  - events.jsonl: one JSON object a line, {"t": real seconds since the session began, "scene", "night", "phase",
    ///    "type", ...} (the bot playtests' shape), for scenes, phases, nightfall, inputs (press/release with the hold),
    ///    strikes, graves opened (with the dig time from the player's first blow), breakables, pickups, deposits (who,
    ///    what), coffins shipped (n, the contract after), purchases (node, price, wallet before), the tree/paper/Esc
    ///    menu opening and closing (time spent), stamina running out, onboarding steps, hitches (frames over 50 ms) and F8 markers;
    ///  - perf.csv: a row a second: fps, frame ms p50/p95/max, draw and SetPass calls, managed heap growth, position,
    ///    where (yard, district, workshop), metres moved, mouse look, the open screen;
    ///  - nights.json: one entry a night (the night's report plus the recorder's own counts and the contract);
    ///  - markers/: an F8 screenshot per marker.
    /// Cheap: perf rows are written once a second, events as they happen, the writer flushed every 2 s and on quit.
    /// </summary>
    public sealed class PlaytestRecorder : MonoBehaviour
    {
        public const float HitchMs = 50f;
        const float FlushSeconds = 2f;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        /// <summary>Tests point the output somewhere else; null = Playtests/ next to the exe (the project folder in the editor).</summary>
        public static string OverrideDir;
        public static PlaytestRecorder Instance { get; private set; }
        public string Dir { get; private set; }
        public int EventCount { get; private set; }

        StreamWriter _events, _perf;
        float _start, _nextFlush, _secondStart;
        readonly List<float> _frames = new(512);
        readonly float[] _sorted = new float[512];
        float _lookPx, _moved;
        Vector3 _lastPos;
        bool _hasPos;
        long _heapAtSecond;
        ProfilerRecorder _draws, _setPass;
        long _drawSum, _setPassSum;
        int _drawSamples;
        string _bannerUntilText;
        float _bannerUntil;
        int _markers;

        // Scene bindings (rebound whenever a new GameSession appears).
        GameSession _session;
        NightController _night;
        PlayerVerbs _verbs;
        FirstPersonMotor _player;
        Districts.DistrictMap _districtMap;
        CarryStack _playerStack;
        UI.UpgradeTreeView _tree;
        UI.ReportPaper _paper;
        UI.PauseMenu _pause;
        OnboardingDirector _onboarding;
        InputActionMap _map;
        readonly Dictionary<InputAction, float> _pressedAt = new();
        readonly List<(InputAction action, Action<InputAction.CallbackContext> down, Action<InputAction.CallbackContext> up)> _bound = new();

        // Polled screens: when each opened (-1 = closed).
        float _treeOpenAt = -1f, _paperOpenAt = -1f, _pauseOpenAt = -1f;
        int _boughtWhileOpen;
        bool _wasExhausted;
        int _lastStackCount;
        ResourceSet _walletLastFrame;
        // A grave's first player blow, and the player's last strike (for "by the player" on breaks).
        readonly Dictionary<Grave, float> _firstBlow = new();
        IWorkTarget _lastStruck;
        float _lastStruckAt = -99f;

        // Tonight's own counts, written with the night's report.
        int _nStrikes, _nGravesByPlayer, _nGravesByMinions, _nBreaksByPlayer, _nBreaksByMinions, _nPickups, _nDeposits, _nDepositsByPlayer, _nHitches;
        float _nMoved, _nExhaustedSeconds, _nightStartedAt = -1f, _orientSeconds;
        readonly Dictionary<string, float> _nZoneSeconds = new();
        readonly List<string> _nights = new();

#if GS_RECORD
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Instance != null) return;
            var go = new GameObject("PlaytestRecorder");
            DontDestroyOnLoad(go);
            go.AddComponent<PlaytestRecorder>();
        }
#endif

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            _start = Time.realtimeSinceStartup;
            string root = OverrideDir ?? Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "Playtests");
            Dir = Path.Combine(root, DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss", Inv));
            Directory.CreateDirectory(Path.Combine(Dir, "markers"));
            _events = new StreamWriter(Path.Combine(Dir, "events.jsonl"), false, new UTF8Encoding(false));
            _perf = new StreamWriter(Path.Combine(Dir, "perf.csv"), false, new UTF8Encoding(false));
            _perf.WriteLine("t,scene,night,phase,fps,ms_p50,ms_p95,ms_max,frames_over_33ms,draws,setpass,heap_kb_growth,x,y,z,where,moved_m,look_px,screen");
            _draws = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            _setPass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            WriteSession(null);
            SceneManager.sceneLoaded += OnSceneLoaded;
            Feedback.FeedbackService.Submitted += OnFeedback;
            Event("sessionStart", ("dir", Dir));
            _bannerUntilText = "Playtest build: recording to " + Dir + "   (F8 marks a moment)";
            _bannerUntil = Time.realtimeSinceStartup + 8f;
            _secondStart = Time.realtimeSinceStartup;
            _heapAtSecond = GC.GetTotalMemory(false);
        }

        void OnDestroy()
        {
            if (Instance != this) return;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            Feedback.FeedbackService.Submitted -= OnFeedback;
            Unbind();
            Close();
            _draws.Dispose(); _setPass.Dispose();
            Instance = null;
        }

        void OnApplicationQuit() => Close();

        bool _closed;
        void Close()
        {
            if (_closed || _events == null) return;
            Event("sessionEnd", ("seconds", Math.Round(Now, 1)));
            _closed = true;
            WriteSession(DateTime.Now);
            WriteNights();
            _events.Flush(); _events.Dispose();
            _perf.Flush(); _perf.Dispose();
        }

        float Now => Time.realtimeSinceStartup - _start;

        // ───────────────────────────── per frame ─────────────────────────────

        void Update()
        {
            if (_closed) return;
            float dt = Time.unscaledDeltaTime * 1000f;
            if (_frames.Count < _sorted.Length) _frames.Add(dt);
            if (dt > HitchMs && Time.frameCount > 5)
            {
                _nHitches++;
                Event("hitch", ("ms", Math.Round(dt, 1)), ("pos", Pos()), ("where", Where()), ("screen", OpenScreen()));
            }
            if (_draws.Valid && _draws.LastValue > 0) { _drawSum += _draws.LastValue; _setPassSum += _setPass.Valid ? _setPass.LastValue : 0; _drawSamples++; }

            if (GameSession.Current != _session) Rebind();
            PollScreens();
            PollStamina();
            if (_map != null)
            {
                var look = _map.FindAction("Look");
                if (look != null) _lookPx += look.ReadValue<Vector2>().magnitude;
            }
            if (_player != null)
            {
                var p = _player.transform.position;
                if (_hasPos)
                {
                    float d = Vector2.Distance(new Vector2(p.x, p.z), new Vector2(_lastPos.x, _lastPos.z));
                    if (d < 5f) { _moved += d; _nMoved += d; } // a teleport isn't a walk
                }
                _lastPos = p; _hasPos = true;
                if (Running) { string w = Where(); _nZoneSeconds.TryGetValue(w, out float s); _nZoneSeconds[w] = s + Time.unscaledDeltaTime; }
            }
            if (_session != null) _walletLastFrame = _session.Wallet.Current;
            // Pickups: the player's stack growing (E on loot, the Grasp). The stack's own count, so no game hook is needed.
            if (_playerStack != null)
            {
                int c = _playerStack.Count;
                for (int i = _lastStackCount; i < c; i++)
                {
                    var item = _playerStack.Carried[i];
                    _nPickups++;
                    Event("pickup", ("item", item != null ? item.name : null), ("carried", c), ("slots", _playerStack.UsedSlots), ("capacity", _playerStack.Capacity), ("pos", Pos()));
                }
                if (c < _lastStackCount) Event("stackDown", ("from", _lastStackCount), ("to", c), ("where", Where()));
                _lastStackCount = c;
            }

            var kb = Keyboard.current;
            if (kb != null && kb.f8Key.wasPressedThisFrame) Marker();

            if (Time.realtimeSinceStartup - _secondStart >= 1f) PerfRow();
            if (Time.realtimeSinceStartup >= _nextFlush) { _nextFlush = Time.realtimeSinceStartup + FlushSeconds; _events.Flush(); _perf.Flush(); }
        }

        void PerfRow()
        {
            float span = Time.realtimeSinceStartup - _secondStart;
            int n = _frames.Count, over = 0;
            for (int i = 0; i < n; i++) { _sorted[i] = _frames[i]; if (_frames[i] > 33.4f) over++; }
            Array.Sort(_sorted, 0, n);
            float P(float q) => n == 0 ? 0f : _sorted[Mathf.Clamp(Mathf.CeilToInt(q * n) - 1, 0, n - 1)];
            long heap = GC.GetTotalMemory(false);
            var p = _player != null ? _player.transform.position : Vector3.zero;
            var sb = new StringBuilder(160);
            sb.Append(Now.ToString("0.0", Inv)).Append(',').Append(SceneManager.GetActiveScene().name).Append(',').Append(NightIndex).Append(',').Append(PhaseName).Append(',')
              .Append((n / Mathf.Max(0.001f, span)).ToString("0.0", Inv)).Append(',').Append(P(0.5f).ToString("0.00", Inv)).Append(',').Append(P(0.95f).ToString("0.00", Inv)).Append(',')
              .Append((n > 0 ? _sorted[n - 1] : 0f).ToString("0.00", Inv)).Append(',').Append(over).Append(',')
              .Append(_drawSamples > 0 ? _drawSum / _drawSamples : 0).Append(',').Append(_drawSamples > 0 ? _setPassSum / _drawSamples : 0).Append(',')
              .Append(Math.Max(0L, heap - _heapAtSecond) / 1024).Append(',')
              .Append(p.x.ToString("0.0", Inv)).Append(',').Append(p.y.ToString("0.0", Inv)).Append(',').Append(p.z.ToString("0.0", Inv)).Append(',')
              .Append(Where()).Append(',').Append(_moved.ToString("0.0", Inv)).Append(',').Append(Mathf.RoundToInt(_lookPx)).Append(',').Append(OpenScreen());
            _perf.WriteLine(sb.ToString());
            _frames.Clear();
            _drawSum = _setPassSum = 0; _drawSamples = 0;
            _moved = 0f; _lookPx = 0f;
            _heapAtSecond = heap;
            _secondStart = Time.realtimeSinceStartup;
        }

        // ───────────────────────────── binding ─────────────────────────────

        void OnSceneLoaded(Scene s, LoadSceneMode mode) => Event("scene", ("name", s.name));

        void Rebind()
        {
            Unbind();
            _session = GameSession.Current;
            if (_session == null) return;
            _night = FindFirstObjectByType<NightController>();
            _verbs = FindFirstObjectByType<PlayerVerbs>();
            _player = FindFirstObjectByType<FirstPersonMotor>();
            _districtMap = FindFirstObjectByType<Districts.DistrictMap>();
            _playerStack = _player != null ? _player.GetComponentInChildren<CarryStack>() : null;
            _tree = FindFirstObjectByType<UI.UpgradeTreeView>();
            _paper = FindFirstObjectByType<UI.ReportPaper>();
            _pause = FindFirstObjectByType<UI.PauseMenu>();
            _onboarding = FindFirstObjectByType<OnboardingDirector>();
            _hasPos = false;
            _lastStackCount = _playerStack != null ? _playerStack.Count : 0;

            _session.Clock.PhaseChanged += OnPhase;
            _session.Upgrades.Purchased += OnPurchased;
            if (_night != null) { _night.NightReady += OnNightReady; _night.NightStarted += OnNightStarted; _night.ReportReady += OnReport; }
            if (_verbs != null) _verbs.Struck += OnStruck;
            if (_onboarding != null) _onboarding.Flow.StepChanged += OnStep;
            Grave.Opened += OnGraveOpened;
            Breakable.Broke += OnBroke;
            Portal.Deposited += OnDeposited;
            MinionBrain.WentOffDuty += OnOffDuty;
            GameSession.CoffinsShipped += OnCoffinsShipped;
            BindInputs();
            Event("session", ("edition", Edition.Current), ("onboarding", _session.Onboarding),
                ("owned", OwnedCount()), ("wallet", W(_session.Wallet.Current)), ("lifetimePower", _session.Wallet.LifetimeEarned(Resource.Power)));
        }

        void Unbind()
        {
            if (_session != null)
            {
                _session.Clock.PhaseChanged -= OnPhase;
                _session.Upgrades.Purchased -= OnPurchased;
            }
            if (_night != null) { _night.NightReady -= OnNightReady; _night.NightStarted -= OnNightStarted; _night.ReportReady -= OnReport; }
            if (_verbs != null) _verbs.Struck -= OnStruck;
            if (_onboarding != null) _onboarding.Flow.StepChanged -= OnStep;
            Grave.Opened -= OnGraveOpened;
            Breakable.Broke -= OnBroke;
            Portal.Deposited -= OnDeposited;
            MinionBrain.WentOffDuty -= OnOffDuty;
            GameSession.CoffinsShipped -= OnCoffinsShipped;
            foreach (var (a, down, up) in _bound) { a.started -= down; a.canceled -= up; }
            _bound.Clear();
            _pressedAt.Clear();
            _map = null;
            _session = null;
        }

        static readonly string[] Actions = { "Attack", "Interact", "Grasp", "Sprint", "Jump", "Slot1", "Slot2", "Slot3", "Slot4", "CycleTool", "Pause" };

        void BindInputs()
        {
            var asset = PlayerInputAdapter.SharedActions;
            _map = asset != null ? asset.FindActionMap("Player") : null;
            if (_map == null) return;
            foreach (var name in Actions)
            {
                var a = _map.FindAction(name);
                if (a == null) continue;
                Action<InputAction.CallbackContext> down = ctx =>
                {
                    _pressedAt[a] = Now;
                    if (a.name == "CycleTool") Event("input", ("action", a.name), ("value", Math.Sign(ctx.ReadValue<float>())));
                    else Event("input", ("action", a.name), ("edge", "down"), ("pos", Pos()), ("screen", OpenScreen()));
                };
                Action<InputAction.CallbackContext> up = ctx =>
                {
                    if (a.name == "CycleTool") return;
                    float held = _pressedAt.TryGetValue(a, out float at) ? Now - at : 0f;
                    Event("input", ("action", a.name), ("edge", "up"), ("held", Math.Round(held, 2)));
                };
                a.started += down;
                a.canceled += up;
                _bound.Add((a, down, up));
            }
        }

        // ───────────────────────────── game events ─────────────────────────────

        void OnPhase(NightPhase from, NightPhase to)
        {
            Event("phase", ("from", from), ("to", to), ("wallet", W(_session.Wallet.Current)));
        }

        void OnNightReady()
        {
            _nightStartedAt = Now;
            _nStrikes = _nGravesByPlayer = _nGravesByMinions = _nBreaksByPlayer = _nBreaksByMinions = _nPickups = _nDeposits = _nDepositsByPlayer = _nHitches = 0;
            _nMoved = _nExhaustedSeconds = 0f;
            _nZoneSeconds.Clear();
            _firstBlow.Clear();
            var spawner = FindFirstObjectByType<MinionSpawner>();
            // Graves still summoning in are disabled (not in Grave.All yet): count them all.
            Event("nightReady", ("graves", FindObjectsByType<Grave>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Length), ("minions", spawner != null ? spawner.Active.Count : -1), ("owned", OwnedCount()),
                ("wallet", W(_session.Wallet.Current)));
            _orientSeconds = _session.Clock.OrientRemaining; // the stair top's hold this night (0 for Night 0 or with it off)
        }

        /// <summary>
        /// The hold is over and the timer runs (review fix, 2026-11-27): separates the orientation countdown from Running
        /// in the recordings. <c>orientSeconds</c> is the hold's length, <c>heldFor</c> the real seconds since nightReady.
        /// </summary>
        void OnNightStarted() =>
            Event("nightStarted", ("orientSeconds", Math.Round(_orientSeconds, 2)),
                ("heldFor", _nightStartedAt >= 0f ? Math.Round(Now - _nightStartedAt, 2) : -1), ("pos", Pos()));

        void OnReport(NightReport report)
        {
            var j = new StringBuilder("{");
            Field(j, "night", report.Night, true);
            Field(j, "realSecondsFromReady", _nightStartedAt >= 0f ? Math.Round(Now - _nightStartedAt, 1) : -1);
            foreach (var f in typeof(NightReport).GetFields(BindingFlags.Public | BindingFlags.Instance))
                if (f.Name != "Night" && f.Name != "CoffinsLeft") Field(j, "report." + f.Name, f.GetValue(report));
            Field(j, "coffinsLeft", report.CoffinsLeft); // coffins in crates left lying in the yard at dawn
            Field(j, "strikes", _nStrikes);
            Field(j, "gravesOpenedByPlayer", _nGravesByPlayer);
            Field(j, "gravesOpenedByMinions", _nGravesByMinions);
            Field(j, "breaksByPlayer", _nBreaksByPlayer);
            Field(j, "breaksByMinions", _nBreaksByMinions);
            Field(j, "pickups", _nPickups);
            Field(j, "deposits", _nDeposits);
            Field(j, "depositsByPlayer", _nDepositsByPlayer);
            Field(j, "metresWalked", Math.Round(_nMoved, 1));
            Field(j, "exhaustedSeconds", Math.Round(_nExhaustedSeconds, 1));
            Field(j, "hitches", _nHitches);
            var zones = new StringBuilder("{");
            bool first = true;
            foreach (var kv in _nZoneSeconds) { Field(zones, kv.Key, Math.Round(kv.Value, 1), first); first = false; }
            zones.Append('}');
            j.Append(",\"secondsIn\":").Append(zones);
            Field(j, "owned", OwnedCount());
            Field(j, "walletAfter", W((_session.Wallet.Current)));
            Field(j, "lifetimePower", _session.Wallet.LifetimeEarned(Resource.Power));
            Field(j, "contract", _session.Contract);
            j.Append('}');
            _nights.Add(j.ToString());
            WriteNights();
            Event("report", ("night", report.Night));
        }

        void OnStruck(IWorkTarget target, Vector3 at, WorkKind kind)
        {
            _nStrikes++;
            _lastStruck = target;
            _lastStruckAt = Now;
            bool first = false;
            if (target is Grave g && !_firstBlow.ContainsKey(g)) { _firstBlow[g] = Now; first = true; }
            Event("strike", ("kind", kind), ("tool", _verbs != null ? _verbs.Equipped : Equip.Hands), ("target", target?.Label), ("first", first),
                ("stamina", _verbs != null ? Math.Round(_verbs.Stamina.Current, 1) : -1));
        }

        void OnGraveOpened(Grave g)
        {
            bool byPlayer = _firstBlow.TryGetValue(g, out float started);
            if (byPlayer) _nGravesByPlayer++; else _nGravesByMinions++;
            Event("graveOpened", ("grave", g != null ? g.Label : null), ("byPlayer", byPlayer), ("digSeconds", byPlayer ? Math.Round(Now - started, 2) : -1),
                ("pos", g != null ? g.transform.position : Vector3.zero));
        }

        void OnBroke(Breakable b)
        {
            bool byPlayer = b != null && ReferenceEquals(_lastStruck, b) && Now - _lastStruckAt < 2f;
            if (byPlayer) _nBreaksByPlayer++; else _nBreaksByMinions++;
            Event("broke", ("label", b != null ? b.Label : null), ("kind", b != null ? b.Kind : WorkKind.Grave), ("byPlayer", byPlayer));
        }

        void OnDeposited(ResourceSet gained, int count, CarryStack who)
        {
            bool byPlayer = who != null && who == _playerStack;
            _nDeposits++;
            if (byPlayer) _nDepositsByPlayer++;
            Event("deposit", ("items", count), ("gained", W(gained)), ("byPlayer", byPlayer), ("who", who != null ? who.name : null));
        }

        void OnOffDuty(MinionBrain m) => Event("minionOffDuty", ("minion", m != null ? m.name : null));

        /// <summary>A crate shipped at the portal (Coffin Contract): how many coffins, and the contract after it.</summary>
        void OnCoffinsShipped(int n) =>
            Event("coffinsShipped", ("n", n), ("contract", _session != null ? _session.Contract : -1));

        void OnPurchased(UpgradeDef def, int level)
        {
            _boughtWhileOpen++;
            Event("purchase", ("node", def != null ? def.name : null), ("title", def != null ? UpgradeTree.Shown(def.displayName) : null), ("level", level),
                ("walletBefore", W((_walletLastFrame))), ("walletAfter", W((_session.Wallet.Current))),
                ("owned", OwnedCount()), ("shopSeconds", _treeOpenAt >= 0f ? Math.Round(Now - _treeOpenAt, 1) : -1));
        }

        void OnStep(OnboardingStep from, OnboardingStep to) => Event("onboarding", ("from", from), ("to", to));

        void OnFeedback(Feedback.FeedbackEntry e)
        {
            Event("feedback", ("id", e.id), ("rating", e.rating), ("category", e.category), ("text", e.text), ("screenshot", e.hasScreenshot),
                ("pos", Pos()), ("where", Where()));
            _events.Flush();
        }

        void PollScreens()
        {
            Poll(_tree != null && _tree.IsOpen, ref _treeOpenAt, "shop", true);
            Poll(_paper != null && _paper.IsOpen, ref _paperOpenAt, "report", false);
            Poll(_pause != null && _pause.IsOpen, ref _pauseOpenAt, "pause", false);
        }

        void Poll(bool open, ref float openedAt, string what, bool countBuys)
        {
            if (open && openedAt < 0f)
            {
                openedAt = Now;
                if (countBuys) _boughtWhileOpen = 0;
                Event(what + "Open", ("wallet", _session != null ? W((_session.Wallet.Current)) : null));
            }
            else if (!open && openedAt >= 0f)
            {
                if (countBuys) Event(what + "Close", ("seconds", Math.Round(Now - openedAt, 1)), ("bought", _boughtWhileOpen));
                else Event(what + "Close", ("seconds", Math.Round(Now - openedAt, 1)));
                openedAt = -1f;
            }
        }

        void PollStamina()
        {
            if (_verbs == null) return;
            bool ex = _verbs.Stamina.Exhausted;
            if (ex) _nExhaustedSeconds += Time.unscaledDeltaTime;
            if (ex != _wasExhausted) Event(ex ? "exhausted" : "recovered", ("pos", Pos()));
            _wasExhausted = ex;
        }

        // ───────────────────────────── markers ─────────────────────────────

        void Marker()
        {
            _markers++;
            string file = $"marker_{_markers:000}_n{NightIndex:00}_{Mathf.FloorToInt(Now):00000}s.png";
            ScreenCapture.CaptureScreenshot(Path.Combine(Dir, "markers", file));
            Event("marker", ("index", _markers), ("file", "markers/" + file), ("pos", Pos()), ("where", Where()), ("screen", OpenScreen()));
            _bannerUntilText = $"Marked moment {_markers} (screenshot saved)";
            _bannerUntil = Time.realtimeSinceStartup + 2f;
            _events.Flush();
        }

        void OnGUI()
        {
            if (Time.realtimeSinceStartup < _bannerUntil)
                GUI.Label(new Rect(12, Screen.height - 30, Screen.width - 24, 24), _bannerUntilText);
            else
                GUI.Label(new Rect(Screen.width - 46, Screen.height - 24, 40, 20), "REC");
        }

        // ───────────────────────────── helpers ─────────────────────────────

        int NightIndex => _session != null ? _session.Clock.NightIndex : -1;
        string PhaseName => _session != null ? _session.Clock.Phase.ToString() : "-";
        bool Running => _session != null && (_session.Clock.Phase == NightPhase.Running || _session.Clock.Phase == NightPhase.Overtime);

        Vector3 Pos() => _player != null ? _player.transform.position : Vector3.zero;

        string Where()
        {
            if (_player == null) return "-";
            var p = _player.transform.position;
            if (p.y < NightController.BreakroomBelowY) return "workshop"; // loc-ok: telemetry label or code identifier, not player text
            return Districts.DistrictMap.InYard(_districtMap, p) ? "yard" : "district"; // loc-ok: telemetry label
        }

        string OpenScreen()
        {
            if (_tree != null && _tree.IsOpen) return "shop";
            if (_paper != null && _paper.IsOpen) return "report";
            if (_pause != null && _pause.IsOpen) return "pause";
            return "none";
        }

        int OwnedCount()
        {
            if (_session == null || _session.Config == null) return 0;
            int n = 0;
            foreach (var u in _session.Config.upgrades) if (u != null && _session.Upgrades.LevelOf(u) > 0) n++;
            return n;
        }

        /// <summary>A resource set as a JSON object field value (not a quoted string).</summary>
        static Raw W(ResourceSet r) => new Raw(Wallet(r));

        static string Wallet(ResourceSet r) =>
            "{\"power\":" + Num(r[Resource.Power]) + ",\"metal\":" + Num(r[Resource.Metal]) + ",\"wood\":" + Num(r[Resource.Wood]) + "}";

        sealed class Raw { public readonly string Json; public Raw(string j) => Json = j; }

        public void Event(string type, params (string key, object value)[] fields)
        {
            if (_events == null || _closed) return;
            var sb = new StringBuilder(160);
            sb.Append('{');
            Field(sb, "t", Math.Round(Now, 2), true);
            Field(sb, "scene", SceneManager.GetActiveScene().name);
            Field(sb, "night", NightIndex);
            Field(sb, "phase", PhaseName);
            Field(sb, "type", type);
            foreach (var (k, v) in fields) Field(sb, k, v);
            sb.Append('}');
            _events.WriteLine(sb.ToString());
            EventCount++;
        }

        static void Field(StringBuilder sb, string key, object v, bool first = false)
        {
            if (!first) sb.Append(',');
            Str(sb, key);
            sb.Append(':');
            Val(sb, v);
        }

        static void Val(StringBuilder sb, object v)
        {
            switch (v)
            {
                case null: sb.Append("null"); break;
                case Raw r: sb.Append(r.Json); break;
                case string s: Str(sb, s); break;
                case bool b: sb.Append(b ? "true" : "false"); break;
                case int or long or short or byte: sb.Append(Convert.ToInt64(v, Inv).ToString(Inv)); break;
                case float f: sb.Append(Num(f)); break;
                case double d: sb.Append(Num(d)); break;
                case Vector3 p: sb.Append('[').Append(Num(Math.Round(p.x, 2))).Append(',').Append(Num(Math.Round(p.y, 2))).Append(',').Append(Num(Math.Round(p.z, 2))).Append(']'); break;
                case ResourceSet rs: sb.Append(Wallet(rs)); break;
                case Enum e: Str(sb, e.ToString()); break;
                default: Str(sb, v.ToString()); break;
            }
        }

        static string Num(double d) => double.IsNaN(d) || double.IsInfinity(d) ? "null" : Math.Round(d, 3).ToString("0.###", Inv);

        static void Str(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char c in s)
            {
                if (c == '"') sb.Append("\\\"");
                else if (c == '\\') sb.Append("\\\\");
                else if (c == '\n') sb.Append("\\n");
                else if (c < 0x20) sb.Append(' ');
                else sb.Append(c);
            }
            sb.Append('"');
        }

        void WriteNights()
        {
            try { File.WriteAllText(Path.Combine(Dir, "nights.json"), "[\n  " + string.Join(",\n  ", _nights) + "\n]\n"); }
            catch (Exception e) { Debug.LogWarning("[Playtest] nights.json: " + e.Message); }
        }

        void WriteSession(DateTime? ended)
        {
            var sb = new StringBuilder("{");
            Field(sb, "started", DateTime.Now.AddSeconds(-Now).ToString("yyyy-MM-dd HH:mm:ss", Inv), true);
            Field(sb, "ended", ended?.ToString("yyyy-MM-dd HH:mm:ss", Inv));
            Field(sb, "seconds", Math.Round(Now, 1));
            Field(sb, "version", Application.version);
            Field(sb, "unity", Application.unityVersion);
            Field(sb, "edition", Edition.Current);
            Field(sb, "platform", Application.platform);
            Field(sb, "os", SystemInfo.operatingSystem);
            Field(sb, "cpu", SystemInfo.processorType);
            Field(sb, "cpuCores", SystemInfo.processorCount);
            Field(sb, "ramMB", SystemInfo.systemMemorySize);
            Field(sb, "gpu", SystemInfo.graphicsDeviceName);
            Field(sb, "gpuApi", SystemInfo.graphicsDeviceType);
            Field(sb, "vramMB", SystemInfo.graphicsMemorySize);
            Field(sb, "screen", Screen.width + "x" + Screen.height + " " + Screen.fullScreenMode);
            Field(sb, "refreshHz", Math.Round(Screen.currentResolution.refreshRateRatio.value, 1));
            Field(sb, "quality", QualitySettings.names[QualitySettings.GetQualityLevel()]);
            Field(sb, "vSync", QualitySettings.vSyncCount);
            Field(sb, "targetFrameRate", Application.targetFrameRate);
            // The player's own settings: every public static value GameSettings exposes.
            foreach (var p in typeof(GameSettings).GetProperties(BindingFlags.Public | BindingFlags.Static))
            {
                if (p.GetIndexParameters().Length > 0) continue;
                var t = p.PropertyType;
                if (!(t.IsPrimitive || t.IsEnum || t == typeof(string))) continue;
                try { Field(sb, "settings." + p.Name, p.GetValue(null)); } catch { }
            }
            sb.Append('}');
            try { File.WriteAllText(Path.Combine(Dir, "session.json"), sb + "\n"); }
            catch (Exception e) { Debug.LogWarning("[Playtest] session.json: " + e.Message); }
        }
    }
}
#endif
