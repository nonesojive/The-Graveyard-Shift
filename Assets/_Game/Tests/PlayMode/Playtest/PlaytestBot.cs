using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Minions;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Progression;
using GraveyardShift.UI;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UIElements;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace GraveyardShift.Tests.Playtest
{
    /// <summary>
    /// Plays the real game the way a player does, through the player's own seams only: it turns with
    /// FirstPersonMotor.Look, walks with SetMoveInput (forward, NavMesh path corners in the yard, fixed waypoints in the
    /// workshop and on the stairs), swings with PlayerVerbs.Swing, picks up and tosses with Interact, holds the Grasp with
    /// Pull, picks tools with Select, buys with UpgradeService.TryPurchase at the counter (what the tree's click does),
    /// starts and ends nights by walking the stairs and takes the report from the mailman. The one shortcut besides the
    /// time scale: if its own navigation is stuck for 20 s it nudges itself back to the last good path corner (logged as
    /// "botNav", never as a game fault).
    ///
    /// Timing: the brain (nested IEnumerators on a stack of its own, so an exception is logged rather than silently
    /// killing a coroutine) steps in LateUpdate, after PlayerVerbs.Update has found what is under the crosshair; it
    /// leaves its intent (aim point, move, swing, pull) for the next frame. Update (order -50, before the player's own
    /// scripts) turns the camera toward the aim point and sets the move input, so the verbs and the motor see it on the
    /// same frame, just as they would see the input adapter's.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public sealed class PlaytestBot : MonoBehaviour, IBotView
    {
        // ───────────────────────────── state the policies read ─────────────────────────────
        public PlaytestProfile Profile { get; private set; }
        public PlaytestLog Log { get; private set; }
        public System.Random Rng { get; private set; }
        public CarryStack Carry => _carry;
        public Vector3 Position => transform.position;
        public float OvertimeSeconds => _overtimeStart >= 0f ? GameT - _overtimeStart : 0f;
        public int DaysWithoutPurchase { get; private set; }
        public float GameT => Time.time - _t0;
        public bool Done { get; private set; }
        public bool Capped { get; private set; }
        public string StopReason { get; private set; } = "";
        public float TimeScale { get; private set; }
        public int NightsCompleted { get; private set; }
        public IReadOnlyList<NightStats> Nights => _nights;
        public int Errors { get; private set; }
        public int Warnings { get; private set; }
        public int StuckBotNav { get; private set; }
        public int StuckGame { get; private set; }
        public int Nudges { get; private set; }
        public int BrainExceptions { get; private set; }
        public float WallSeconds => (float)_wall.Elapsed.TotalSeconds;
        public int TotalPurchases { get; private set; }
        /// <summary>Reports taken from the mailman (TakeReport true).</summary>
        public int ReportsTaken { get; private set; }

        // IBotView (the policies' read-only view)
        public int CarryCount => _carry.Count;
        public int CarryUsed => _carry.UsedSlots;
        public int CarryCapacity => _carry.Capacity;
        public bool CarryFull => _carry.IsFull;
        public bool CarryHasBig => _carry.Carried.Any(p => p != null && p.Item.Slots >= 3);
        public bool Fits(int slots) => CarryRules.CanFit(_carry.UsedSlots, _carry.Count, _carry.Capacity, slots);
        /// <summary>Extra metres a walk to the stairs takes via the portal: me -> portal -> stair top, minus me -> stair top.</summary>
        public float PortalDetour => Portal.Active != null
            ? Flat(Portal.Active.transform.position - transform.position) + Flat(_stairTop - Portal.Active.transform.position) - Flat(_stairTop - transform.position)
            : 0f;
        public int LandedInLast(float seconds)
        {
            int n = 0;
            for (int i = _landings.Count - 1; i >= 0 && _landings[i].t >= GameT - seconds; i--) n += _landings[i].count;
            return n;
        }
        public double CarriedValue
        {
            get
            {
                double v = 0;
                foreach (var p in _carry.Carried) if (p != null) { var r = LootValue.Evaluate(p.Item, S.Stats); v += r.power + r.metal + r.wood; }
                return v;
            }
        }
        public float RunningPace => _cur != null && _cur.RunningSeconds > 1f ? _cur.LandedWhileRunning / _cur.RunningSeconds : 0f;
        readonly List<(float t, int count)> _landings = new();

        public bool IsBlacklisted(object o) => o != null && _blacklist.TryGetValue(o, out var until) && until > GameT;
        public Equip ToolFor(WorkKind kind)
        {
            var want = ToolRules.ToolFor(kind);
            return _verbs != null && _verbs.Has(want) ? want : Equip.Hands;
        }

        /// <summary>What one night did (summaries.json).</summary>
        public sealed class NightStats
        {
            public int Night;
            public bool Partial; // the run ended (cap, game-minutes target) before this night did
            public string LostCause = ""; // policy: the bot chose to walk down holding it; game: the night ended under it
            public float Start, RunningEnd = -1f, End = -1f, Timer;
            public float OrientSeconds; // the stair top's countdown before the timer (in no running/overtime figure)
            public int Dug, Crosses, Trees, Ore, Blows, PickedUp, Tossed, TossMissed, PlayerItemsDeposited, AllItemsDeposited;
            public ResourceSet PlayerEarned;
            public int LostOnStairs; public double LostOnStairsValue;
            public int ReportGraves, ReportDeposited, ReportLost; public ResourceSet ReportEarned;
            public int MinionsAtStart, MaxMinions;
            public int StuckBotNav, StuckGame, Nudges, Errors, Explores, Slips, Pauses, Misses, LandedWhileRunning; public float IdleSeconds;
            public readonly List<string> Bought = new();
            public int OwnedAfterNight, OwnedAfterShop;
            public ResourceSet WalletAfterNight, WalletAfterShop;
            public readonly List<float> FrameMs = new();
            public float RunningSeconds => (RunningEnd >= 0f ? RunningEnd : End >= 0f ? End : Start) - Start;
            public float OvertimeSeconds => RunningEnd >= 0f && End >= 0f ? End - RunningEnd : 0f;
        }

        // ───────────────────────────── wiring ─────────────────────────────
        FirstPersonMotor _motor;
        PlayerVerbs _verbs;
        CarryStack _carry;
        NightController _night;
        Camera _cam;
        GreyboxHud _hud;
        FieldInfo _hudShopOpen;
        UpgradeTreeView _tree;
        ReportPaper _paper;
        MinionSpawner _spawner;
        Vector3 _stairTop, _stairFoot, _shopSpot, _mailmanSpot, _mailmanFacing;

        ITargetPolicy _targetPolicy;
        ICarryPolicy _carryPolicy;
        IOvertimePolicy _overtimePolicy;
        PersonaShop _shop;

        // ───────────────────────────── intent (brain -> frame) ─────────────────────────────
        Vector3? _aim;
        Vector2 _move;
        bool _sprint, _swing, _pull, _jumpNext;
        float _kx = 0.25f, _ky = -0.25f; // degrees per Look pixel (yaw, pitch), measured at start
        float _jitterSeed;

        readonly Stack<IEnumerator> _brain = new();
        readonly Dictionary<object, float> _blacklist = new();
        readonly List<NightStats> _nights = new();
        readonly List<string> _day0Bought = new();
        readonly Dictionary<MinionBrain, float> _minionIdle = new();
        readonly HashSet<MinionBrain> _minionIdleLogged = new();
        readonly List<string> _newDistricts = new();
        readonly Stopwatch _wall = Stopwatch.StartNew();
        readonly Stopwatch _frame = new();
        NightStats _cur;
        float _t0, _overtimeStart = -1f, _lastMonitor, _lastMinionLog = -999f, _wasted;
        int _carriedLastFrame; double _carriedValueLastFrame;
        bool _finalized = true, _wonLogged, _demoLogged, _firstDepositShot;
        Vector3[] _exploreVerts;

        static GameSession S => GameSession.Current;
        NightPhase Phase => S != null && S.Clock != null ? S.Clock.Phase : NightPhase.Idle;
        bool IsNightPhase => Phase == NightPhase.Generate || Phase == NightPhase.Running || Phase == NightPhase.Overtime;
        float Skill => Mathf.Clamp01(Profile.bot.skill);

        public void Init(PlaytestProfile profile, PlaytestLog log, float timeScale)
        {
            Profile = profile;
            Log = log;
            TimeScale = timeScale;
            Rng = new System.Random(profile.bot.seed);
            _jitterSeed = (profile.bot.seed % 1000) * 0.37f;
            _t0 = Time.time;
            _motor = GetComponent<FirstPersonMotor>();
            _verbs = GetComponent<PlayerVerbs>();
            _carry = GetComponent<CarryStack>();
            _cam = _motor.Camera != null ? _motor.Camera : GetComponentInChildren<Camera>();
            _night = Object.FindFirstObjectByType<NightController>();
            _hud = Object.FindFirstObjectByType<GreyboxHud>();
            _hudShopOpen = typeof(GreyboxHud).GetField("_shopOpen", BindingFlags.NonPublic | BindingFlags.Instance);
            _tree = Object.FindFirstObjectByType<UpgradeTreeView>();
            _paper = Object.FindFirstObjectByType<ReportPaper>();
            _spawner = Object.FindFirstObjectByType<MinionSpawner>();
            _stairTop = GameObject.Find("StairTop").transform.position;
            _stairFoot = GameObject.Find("StairFootZone").transform.position;
            var shop = GameObject.Find("ShopZone").transform.position;
            var spot = GameObject.Find("MailmanSpot").transform;
            float floor = spot.position.y;
            _stairFoot.y = floor;
            _shopSpot = new Vector3(shop.x, floor, shop.z);
            _mailmanSpot = spot.position;
            _mailmanFacing = spot.forward;

            _targetPolicy = TargetPolicies.For(profile.bot.targetPolicy);
            _carryPolicy = CarryPolicies.For(profile.bot.carryPolicy);
            _overtimePolicy = OvertimePolicies.For(profile.bot.overtimePolicy);
            _shop = new PersonaShop(profile.bot.shopPolicy, profile.bot.branchPriority, profile.bot.seed);
            Candidates.ResetCache();

            log.GameTime = () => GameT;
            log.Night = () => S != null && S.Clock != null ? S.Clock.NightIndex : 0;
            log.Phase = () => Phase.ToString();

            Portal.Deposited += OnDeposited;
            Breakable.Broke += OnBroke;
            MinionBrain.WentOffDuty += OnMinionOffDuty;
            S.Clock.PhaseChanged += OnPhase;
            Application.logMessageReceived += OnLogMessage;

            Calibrate();
            log.Event("runStart", ("profile", profile.id), ("edition", Edition.Current), ("timeScale", timeScale),
                ("seed", profile.bot.seed), ("skill", profile.bot.skill), ("target", profile.bot.targetPolicy),
                ("carry", profile.bot.carryPolicy), ("overtime", profile.bot.overtimePolicy), ("shop", profile.bot.shopPolicy),
                ("lookDegPerPixel", new[] { _kx, _ky }), ("nodesInEdition", S.Config.upgrades.Count(u => u != null && S.Upgrades.InEdition(u))));
            _brain.Push(Run());
        }

        void OnDestroy()
        {
            Portal.Deposited -= OnDeposited;
            Breakable.Broke -= OnBroke;
            MinionBrain.WentOffDuty -= OnMinionOffDuty;
            if (S != null && S.Clock != null) S.Clock.PhaseChanged -= OnPhase;
            Application.logMessageReceived -= OnLogMessage;
        }

        /// <summary>How far one Look pixel turns the view, measured (sensitivity and invert-Y come from the settings).</summary>
        void Calibrate()
        {
            float y0 = transform.eulerAngles.y;
            _motor.Look(new Vector2(10f, 0f));
            float kx = Mathf.DeltaAngle(y0, transform.eulerAngles.y) / 10f;
            _motor.Look(new Vector2(-10f, 0f));
            float p0 = Pitch();
            _motor.Look(new Vector2(0f, 10f));
            float ky = (Pitch() - p0) / 10f;
            _motor.Look(new Vector2(0f, -10f));
            _kx = Mathf.Abs(kx) > 1e-4f ? kx : 0.25f;
            _ky = Mathf.Abs(ky) > 1e-4f ? ky : -0.25f;
        }

        /// <summary>The view's pitch, positive looking down (the motor's convention).</summary>
        float Pitch() => -Mathf.Asin(Mathf.Clamp(_cam.transform.forward.y, -1f, 1f)) * Mathf.Rad2Deg;

        // ───────────────────────────── per frame ─────────────────────────────

        void Update()
        {
            if (Done) return;
            if (_frame.IsRunning && _cur != null && IsNightPhase) _cur.FrameMs.Add((float)_frame.Elapsed.TotalMilliseconds);
            _frame.Restart();
            if (WallSeconds > Profile.wallClockCapMinutes * 60f)
            {
                Capped = true;
                Finish("wall-clock cap");
                return;
            }
            if (Profile.GameMinutesCap > 0f && GameT / 60f > Profile.GameMinutesCap * 1.5f)
            {
                Finish($"gameMinutesTarget {Profile.gameMinutesTarget} overrun by half mid-night");
                return;
            }
            ApplyLook();
            _motor.SetMoveInput(_move, _sprint);
            if (_jumpNext) { _motor.Jump(); _jumpNext = false; }
        }

        void LateUpdate()
        {
            if (Done) return;
            StepBrain();
            if (Done) return;
            if (_verbs.Swing(Time.deltaTime, _swing)) OnBlow();
            if (_pull && !_verbs.HandsFree) _verbs.Select(Equip.Hands); // loot verbs are hands-only
            _verbs.Pull(Time.deltaTime, _pull);
            Monitor();
            if (!_panelBusy) Log.Shot(_cam, IsNightPhase ? "play" : "day", key: false);
            _carriedLastFrame = _carry.Count;
            _carriedValueLastFrame = 0;
            foreach (var p in _carry.Carried) if (p != null) { var v = LootValue.Evaluate(p.Item, S.Stats); _carriedValueLastFrame += v.power + v.metal + v.wood; }
        }

        void ApplyLook()
        {
            if (_aim == null || _cam == null) return;
            var eye = _cam.transform.position;
            var to = _aim.Value - eye;
            float flat = new Vector2(to.x, to.z).magnitude;
            float jitterAmp = BotSkill.JitterDegrees(Skill);
            float tt = GameT * 0.8f;
            float jx = (Mathf.PerlinNoise(tt, _jitterSeed) - 0.5f) * 2f * jitterAmp;
            float jy = (Mathf.PerlinNoise(_jitterSeed, tt) - 0.5f) * 2f * jitterAmp;
            float wantYaw = (flat > 0.02f ? Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg : transform.eulerAngles.y) + jx;
            float wantPitch = Mathf.Clamp(-Mathf.Atan2(to.y, Mathf.Max(flat, 0.02f)) * Mathf.Rad2Deg + jy, -80f, 80f);
            float maxTurn = BotSkill.TurnSpeed(Skill) * Time.deltaTime;
            float dyaw = Mathf.Clamp(Mathf.DeltaAngle(transform.eulerAngles.y, wantYaw), -maxTurn, maxTurn);
            float dpitch = Mathf.Clamp(wantPitch - Pitch(), -maxTurn, maxTurn);
            if (Mathf.Abs(dyaw) < 0.01f && Mathf.Abs(dpitch) < 0.01f) return;
            _motor.Look(new Vector2(dyaw / _kx, dpitch / _ky));
        }

        float YawErrorTo(Vector3 point)
        {
            var d = point - transform.position;
            if (new Vector2(d.x, d.z).sqrMagnitude < 0.0004f) return 0f;
            return Mathf.Abs(Mathf.DeltaAngle(transform.eulerAngles.y, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg));
        }

        void StepBrain()
        {
            try
            {
                int guard = 0;
                while (_brain.Count > 0 && guard++ < 64)
                {
                    var top = _brain.Peek();
                    if (!top.MoveNext())
                    {
                        _brain.Pop();
                        (top as IDisposable)?.Dispose();
                        continue;
                    }
                    if (top.Current is IEnumerator child) { _brain.Push(child); continue; }
                    break; // null: wait for the next frame
                }
                if (_brain.Count == 0 && !Done) Finish(StopReason.Length > 0 ? StopReason : "brain finished");
            }
            catch (Exception e)
            {
                BrainExceptions++;
                Log.Event("botException", ("message", e.Message), ("stack", Trim(e.StackTrace, 600)));
                Debug.LogWarning($"[PlaytestBot] brain exception: {e}");
                while (_brain.Count > 0) (_brain.Pop() as IDisposable)?.Dispose();
                ClearIntent();
                _panelBusy = false;
                if (BrainExceptions > 5) Finish("too many bot exceptions");
                else _brain.Push(Run());
            }
        }

        void ClearIntent()
        {
            _move = Vector2.zero;
            _sprint = _swing = _pull = false;
        }

        public void Finish(string reason)
        {
            if (Done) return;
            StopReason = reason;
            ClearIntent();
            _motor.SetMoveInput(Vector2.zero, false);
            _verbs.Swing(0f, false);
            _verbs.Pull(0f, false);
            Log.Event("runEnd", ("reason", reason), ("capped", Capped), ("nightsCompleted", NightsCompleted), ("wallSeconds", WallSeconds));
            if (_cur != null && !_finalized) { if (_cur.End < 0f) _cur.End = GameT; FinalizeNight(partial: true); }
            Done = true;
        }

        // ───────────────────────────── the run ─────────────────────────────

        IEnumerator Run()
        {
            while (!Done)
            {
                var ph = Phase;
                if (ph == NightPhase.Day) yield return DayRoutine();
                else if (IsNightPhase) yield return NightRoutine();
                else if (ph == NightPhase.Report) yield return ReportRoutine();
                else yield return null;
            }
        }

        IEnumerator Wait(float seconds)
        {
            float end = GameT + seconds;
            while (GameT < end) yield return null;
        }

        /// <summary>A pause before acting: slower and longer at low skill.</summary>
        IEnumerator Decide() => Wait(BotSkill.DecisionDelay(Skill, Profile.bot.wasteSeconds, Rng));

        // ───────────────────────────── day ─────────────────────────────

        IEnumerator DayRoutine()
        {
            // The mailman portals away after the paper; let him go before walking through his spot.
            for (float t = 0f; t < 3f && Object.FindFirstObjectByType<Mailman>() != null; t += Time.deltaTime) yield return null;
            LogFlowState();
            yield return WalkTo(_shopSpot, 0.35f, false, () => _night.CanShop && Flat(_shopSpot - transform.position) < 0.9f, 30f, "counter");
            if (!_night.CanShop)
            {
                yield return Wait(1f);
                if (!_night.CanShop) LogStuck("game", "counter", "standing at the counter but NightController.CanShop is false");
            }
            if (_night.CanShop) yield return Shop();
            yield return MaybeWaste();

            if (ShouldStop(out var why)) { Finish(why); yield break; }

            // Up the crypt stairs: the top step starts the night.
            Log.Event("walkUp");
            yield return WalkTo(_stairFoot, 0.5f, false, () => Phase != NightPhase.Day, 30f, "stair foot");
            yield return WalkTo(_stairTop, 0.3f, false, () => Phase != NightPhase.Day, 30f, "stair top");
            if (Phase == NightPhase.Day)
            {
                yield return Wait(2f);
                if (Phase == NightPhase.Day)
                {
                    LogStuck("game", "stairs", "reached the top of the stairs in the Day but the night did not start");
                    Finish("stairs did not start the night");
                }
            }
        }

        bool ShouldStop(out string why)
        {
            why = "";
            if (NightsCompleted >= Profile.NightLimit) { why = $"night limit {Profile.NightLimit}"; return true; }
            if (Profile.GameMinutesCap > 0f && GameT / 60f >= Profile.GameMinutesCap) { why = $"gameMinutesTarget {Profile.gameMinutesTarget} reached ({GameT / 60f:0.0} game min)"; return true; }
            if (Profile.untilWin && S.HasWon) { why = "won"; return true; }
            return false;
        }

        void LogFlowState()
        {
            if (S.HasWon && !_wonLogged)
            {
                _wonLogged = true;
                Log.Event("win", ("lifetimePower", S.Wallet.LifetimeEarned(Resource.Power)));
                Log.Shot(_cam, "win", key: true);
            }
            if (S.DemoComplete && !_demoLogged)
            {
                _demoLogged = true;
                Log.Event("demoComplete", ("nights", NightsCompleted));
            }
        }

        bool _panelBusy;

        IEnumerator Shop()
        {
            var svc = S.Upgrades;
            var doc = _tree != null ? _tree.GetComponent<UIDocument>() : null;
            PlaytestLog.PanelShot panel = null;
            bool opened = false;
            if (_hud == null || _hudShopOpen == null || doc == null)
            {
                // The tree can't be opened the way E opens it: don't shop blind.
                LogStuck("game", "counter", $"cannot open the upgrade tree (hud {_hud != null}, GreyboxHud._shopOpen {_hudShopOpen != null}, tree document {doc != null}); not shopping");
                yield break;
            }
            {
                panel = new PlaytestLog.PanelShot(doc);
                _panelBusy = true;
                _hudShopOpen.SetValue(_hud, true); // what E at the counter does: the HUD opens the tree
                opened = true;
            }
            _aim = _shopSpot + (_shopSpot - _stairFoot).normalized * 2f + Vector3.up * 1.4f; // the Necromancer
            yield return Wait(0.4f);
            yield return Decide();

            int bought = 0;
            var stats = _cur;
            for (int guard = 0; guard < 60; guard++)
            {
                var pick = _shop.Pick(S.Config.upgrades, svc, S.Wallet, S.Stats, DaysWithoutPurchase, NightsCompleted, out var reason);
                if (pick == null) { Log.Event("shopStop", ("reason", reason), ("policy", _shop.Policy), ("randomStop", _shop.LastWasRandomStop)); break; }
                yield return Wait(0.4f + (1f - Skill) * 2f * (float)Rng.NextDouble() + Profile.bot.wasteSeconds / 60f * 2f * (float)Rng.NextDouble()); // reading the tooltip
                var state = UpgradeTree.StateOf(pick, svc);
                double cost = svc.NextCost(pick);
                bool ok = state == NodeState.Affordable && svc.TryPurchase(pick);
                Log.Event("purchase", ("id", pick.Id), ("name", pick.NameForLevel(svc.LevelOf(pick) + (ok ? 0 : 1))), ("cost", cost),
                    ("resource", pick.costResource), ("branch", PersonaShop.BranchOf(pick)), ("stateBefore", state), ("ok", ok),
                    ("policy", _shop.Policy), ("reason", reason), ("wallet", Wallet()));
                if (!ok) { LogStuck("game", "purchase", $"TryPurchase refused {pick.Id} which the tree showed as {state}"); break; }
                bought++;
                TotalPurchases++;
                (stats != null ? stats.Bought : _day0Bought).Add(pick.Id);
                if (pick.districtEffect == DistrictUpgrade.Unlock && pick.district != null)
                {
                    _newDistricts.Add(pick.district.name);
                    Log.Event("districtOpened", ("district", pick.district.name), ("node", pick.Id));
                }
            }
            DaysWithoutPurchase = bought > 0 ? 0 : DaysWithoutPurchase + 1;
            int owned = OwnedNodes();
            if (stats != null) { stats.OwnedAfterShop = owned; stats.WalletAfterShop = S.Wallet.Current; }
            Log.Event("shopVisit", ("bought", bought), ("owned", owned), ("wallet", Wallet()),
                ("affordableLeft", S.Config.upgrades.Count(u => u != null && UpgradeTree.StateOf(u, svc) == NodeState.Affordable)),
                ("visible", S.Config.upgrades.Count(u => u != null && UpgradeTree.StateOf(u, svc) is
                    NodeState.Locked or NodeState.TooExpensive or NodeState.Affordable or NodeState.Maxed or NodeState.FullGame)));
            if (opened)
            {
                yield return Wait(0.3f);
                yield return null;
                var ui = panel.Grab();
                Log.Shot(_cam, "tree", key: true, overlay: ui);
                Object.Destroy(ui);
                _hudShopOpen.SetValue(_hud, false);
                yield return null;
                panel.Dispose();
                _panelBusy = false;
            }
            if (bought > 0 && TotalPurchases == bought) Log.Event("firstPurchase", ("nodes", bought));
            SummariesChanged();
        }

        int OwnedNodes() => S.Config.upgrades.Count(u => u != null && S.Upgrades.LevelOf(u) > 0);

        J Wallet() => new J().F("power", S.Wallet.Get(Resource.Power)).F("metal", S.Wallet.Get(Resource.Metal)).F("wood", S.Wallet.Get(Resource.Wood));

        // ───────────────────────────── the report ─────────────────────────────

        IEnumerator ReportRoutine()
        {
            if (!_finalized) FinalizeNight(partial: false);
            Mailman mm = null;
            for (float t = 0f; t < 5f && (mm = Object.FindFirstObjectByType<Mailman>()) == null && !_night.ReportOpen; t += Time.deltaTime) yield return null;
            if (mm == null && !_night.ReportOpen)
            {
                LogStuck("game", "mailman", "the night ended but no mailman came");
                Finish("no mailman");
                yield break;
            }
            if (mm != null)
            {
                var head = mm.transform.position + Vector3.up * 1.5f;
                _aim = head;
                yield return Wait(0.8f);
                Log.Shot(_cam, "mailman", key: true);
                var approach = _mailmanSpot + _mailmanFacing * 1.5f;
                yield return WalkTo(approach, 0.35f, false, () => _night.CanTakeReport && Flat(approach - transform.position) < 0.6f, 20f, "mailman");
                _aim = head;
                for (float t = 0f; t < 5f && !_night.CanTakeReport; t += Time.deltaTime) yield return null;
                if (!_night.CanTakeReport)
                {
                    LogStuck("game", "mailman", "standing at the mailman but CanTakeReport is false");
                    Finish("cannot take report");
                    yield break;
                }
                yield return Decide();
            }

            var doc = _paper != null ? _paper.GetComponent<UIDocument>() : null;
            var shot = doc != null ? new PlaytestLog.PanelShot(doc) : null;
            _panelBusy = shot != null;
            bool took = _night.ReportOpen || _night.TakeReport();
            if (took) ReportsTaken++;
            Log.Event("takeReport", ("ok", took), ("issue", _night.LastIssue != null ? _night.LastIssue.Sections.Count : 0));
            yield return Wait(3f); // reading the paper
            if (shot != null)
            {
                var ui = shot.Grab();
                Log.Shot(_cam, "paper", key: true, overlay: ui);
                Object.Destroy(ui);
            }
            _night.CloseReport();
            Log.Event("closeReport", ("phase", Phase));
            yield return null;
            yield return null;
            shot?.Dispose();
            _panelBusy = false;
            if (Phase != NightPhase.Day) LogStuck("game", "report", $"closed the report but the phase is {Phase}");
        }

        // ───────────────────────────── night ─────────────────────────────

        void OnPhase(NightPhase from, NightPhase to)
        {
            if (to == NightPhase.Running)
            {
                _cur = new NightStats { Night = S.Clock.NightIndex, Start = GameT, Timer = S.Clock.Duration };
                _nights.Add(_cur);
                _finalized = false;
                _overtimeStart = -1f;
                _blacklist.Clear();
                _minionIdle.Clear();
                _minionIdleLogged.Clear();
                _exploreVerts = null;
                _cur.MinionsAtStart = _spawner != null ? _spawner.Active.Count : 0;
                Log.Event("nightStart", ("timer", S.Clock.Duration), ("graves", Grave.All.Count), ("breakables", WorkRegistry.Breakables.Count),
                    ("minions", MinionCounts(_spawner != null ? _spawner.Active : new List<MinionBrain>())), ("owned", OwnedNodes()), ("wallet", Wallet()), ("carryCapacity", _carry.Capacity),
                    ("tools", new J().F("digger", _verbs.Has(Equip.Digger)).F("axe", _verbs.Has(Equip.Axe)).F("pick", _verbs.Has(Equip.Pick)).F("grasp", S.Stats.Get(StatId.PullRange))));
            }
            else if (to == NightPhase.Overtime)
            {
                _overtimeStart = GameT;
                if (_cur != null) _cur.RunningEnd = GameT;
                _exploreVerts = null;
                var h = HaulLeft.Count();
                Log.Event("overtime", ("lying", h.Lying), ("onTheWay", h.OnTheWay), ("carrying", _carry.Count));
            }
            else if (to == NightPhase.Report)
            {
                if (_cur != null)
                {
                    _cur.End = GameT;
                    if (_cur.RunningEnd < 0f) _cur.RunningEnd = GameT;
                    _cur.LostOnStairs = _carriedLastFrame;
                    _cur.LostOnStairsValue = _carriedValueLastFrame;
                    if (_carriedLastFrame > 0) _cur.LostCause = _leftHoldingBy != null ? "policy" : "game";
                }
                if (_carriedLastFrame > 0)
                    Log.Event("lostOnStairs", ("count", _carriedLastFrame), ("value", _carriedValueLastFrame),
                        ("cause", _leftHoldingBy != null ? "policy" : "game"), ("why", _leftHoldingBy ?? "the night ended while the bot still held it"));
                _leftHoldingBy = null;
                _overtimeStart = -1f;
            }
        }

        void FinalizeNight(bool partial)
        {
            _finalized = true;
            if (_cur == null) return;
            NightsCompleted += partial ? 0 : 1;
            _cur.Partial = partial;
            var r = _night.LastReport;
            if (!partial && r.Night == _cur.Night)
            {
                _cur.ReportGraves = r.GravesOpened;
                _cur.ReportDeposited = r.ItemsDeposited;
                _cur.ReportLost = r.ItemsLost;
                _cur.ReportEarned = r.Earned;
            }
            _cur.OwnedAfterNight = _cur.OwnedAfterShop = OwnedNodes();
            _cur.WalletAfterNight = _cur.WalletAfterShop = S.Wallet.Current;
            Log.Event("nightEnd", ("partial", partial), ("dug", _cur.Dug), ("crosses", _cur.Crosses), ("trees", _cur.Trees), ("ore", _cur.Ore),
                ("pickedUp", _cur.PickedUp), ("playerDeposited", _cur.PlayerItemsDeposited), ("reportGraves", _cur.ReportGraves),
                ("reportDeposited", _cur.ReportDeposited), ("reportLost", _cur.ReportLost), ("earned", Res(_cur.ReportEarned)),
                ("overtimeSeconds", _cur.OvertimeSeconds), ("lostOnStairs", _cur.LostOnStairs));
            SummariesChanged();
        }

        /// <summary>
        /// Raise Dead is the only way a minion appears now (piece 2). A player with the spell raises from the graves at
        /// the start of the night, so the bot does: once the grave wave is up, it raises as many of the Spellbook's
        /// selected minion type as the cap and its mana allow, from the graves nearest the portal, paying the spell's
        /// cost. It does not walk or aim the spell like a hand would; it plays the effect directly. No spell, no raise.
        /// Called after the wave, then every <see cref="RaiseEvery"/> s of the Running phase (minions clock off and mana
        /// regenerates); each call that raises logs a raiseDead event (the first call logs even when it raised none).
        /// </summary>
        const float RaiseEvery = 2f;
        float _nextRaise;

        void RaiseTheDead(bool first = false)
        {
            _nextRaise = GameT + RaiseEvery;
            if (S == null || S.Stats.Get(StatId.RaiseDead) < 0.5f) return;
            var effect = Object.FindFirstObjectByType<GraveyardShift.Gameplay.Powers.RaiseDeadEffect>();
            var book = Object.FindFirstObjectByType<GraveyardShift.Gameplay.Powers.Spellbook>();
            if (effect == null || book == null || Portal.Active == null) return;
            float cost = GraveyardShift.Core.Powers.PowerLevers.Cost(S.Stats, GraveyardShift.Core.Powers.Spell.RaiseDead);
            if (!first && (effect.CapRoom(GraveyardShift.Core.Powers.Spell.RaiseDead) <= 0 || !S.Mana.CanAfford(cost))) return;
            var near = Grave.All.Where(g => g != null && GraveyardShift.Gameplay.Powers.RaiseDeadRules.Accepts(g))
                .OrderBy(g => Flat(g.transform.position - Portal.Active.BaseCentre)).ToList();
            int room = effect.CapRoom(GraveyardShift.Core.Powers.Spell.RaiseDead);
            int raised = 0;
            foreach (var g in near)
            {
                if (raised >= room || !S.Mana.TrySpend(cost)) break;
                effect.Play(g, book);
                raised++;
            }
            if (raised > 0 || first) Log.Event("raiseDead", ("raised", raised), ("capRoom", room), ("mana", S.Mana.Current), ("type", book.SelectedType.ToString()), ("first", first));
        }

        IEnumerator NightRoutine()
        {
            // Off the top step first (the stairwell isn't on the NavMesh).
            for (float t = 0f; t < 3f && Phase == NightPhase.Generate; t += Time.deltaTime) yield return null;
            // The stair top's orientation countdown (2026-11-27): the whole night waits 3 s, so the bot looks round
            // the yard like a player would and starts with the timer. Its night's running time starts there too.
            if (S.Clock.Orienting)
            {
                float o0 = GameT;
                while (S.Clock.Orienting) yield return null;
                if (_cur != null) { _cur.OrientSeconds = GameT - o0; _cur.Start = GameT; }
                Log.Event("nightStarted", ("orientSeconds", GameT - o0));
            }
            if (Flat(transform.position - _stairTop) > 1.2f && Flat(transform.position - _stairTop) < 4f)
                yield return WalkTo(_stairTop, 0.6f, false, () => !IsNightPhase, 15f, "off the stairs");
            Log.Shot(_cam, "night_start", key: true);
            yield return LookAtNewDistricts();
            // The graves rise in a wave out from the portal (at most 1.5 s): watch them come up before choosing one.
            for (float t = 0f; t < 2.5f && Phase == NightPhase.Running && !Grave.All.Any(g => g != null && g.IsDiggable); t += Time.deltaTime)
            {
                if (Portal.Active != null) _aim = Portal.Active.SuctionPoint;
                yield return null;
            }
            RaiseTheDead(first: true); // the grave wave is up

            while (IsNightPhase)
            {
                bool ot = Phase == NightPhase.Overtime;
                if (Phase == NightPhase.Running && GameT >= _nextRaise) RaiseTheDead();
                if (ot)
                {
                    bool lootLeft = Candidates.All(this, includeWork: false).Count > 0;
                    if (_overtimePolicy.ShouldLeave(this, lootLeft, out var leaveWhy)) { yield return GoDown(leaveWhy); yield break; }
                    bool hauling = _overtimePolicy.KeepsHauling(this);
                    if (_carry.Count > 0 && (!hauling || !lootLeft || _carry.IsFull))
                    {
                        yield return Deposit(hauling ? "overtime: haul what I hold" : "overtime: set my stack down before leaving");
                        continue;
                    }
                    if (!lootLeft || !hauling)
                    {
                        // Hands empty, nothing for me to fetch: watch the hauls land until the policy says go.
                        _move = Vector2.zero;
                        if (Portal.Active != null) _aim = Portal.Active.SuctionPoint;
                        yield return Wait(1f);
                        continue;
                    }
                }
                yield return MaybeWaste();
                if (!ot && Profile.bot.exploreRate > 0f && Rng.NextDouble() < BotSkill.ExploreChance(Profile.bot.exploreRate))
                {
                    yield return Explore();
                    continue;
                }
                var cands = Candidates.All(this, includeWork: !ot);
                // "Does the next one fit": loot that fits, or a target whose smallest piece would fit the free slots.
                var fitting = cands.Where(t => Fits(t.MinSlots)).ToList();
                bool nextFits = fitting.Count > 0;
                if (_carryPolicy.ShouldDeposit(this, nextFits, out var depositWhy)) { yield return Deposit(depositWhy); continue; }
                var target = _targetPolicy.Choose(this, _carryPolicy.OnlyFittingTargets ? fitting : cands);
                if (target == null)
                {
                    if (_carry.Count > 0) { yield return Deposit("nothing else to do"); continue; }
                    _move = Vector2.zero;
                    if (Portal.Active != null) _aim = Portal.Active.SuctionPoint;
                    yield return Wait(1f);
                    continue;
                }
                yield return Decide();
                if (!target.Alive) continue;
                Log.Event("target", ("kind", target.Kind), ("label", target.Label), ("at", target.Position),
                    ("distance", TargetPolicies.Distance(this, target)), ("value", target.Value));
                switch (target.Kind)
                {
                    case TargetKind.Grave: yield return DoGrave(target.Grave); break;
                    case TargetKind.Breakable: yield return DoBreak(target.Breakable); break;
                    case TargetKind.Loot: yield return PickUpLoot(target.Loot); break;
                }
            }
        }

        IEnumerator LookAtNewDistricts()
        {
            if (_newDistricts.Count == 0) yield break;
            var map = Object.FindFirstObjectByType<Gameplay.Districts.DistrictMap>();
            foreach (var name in _newDistricts)
            {
                var placement = map != null ? map.Placements.FirstOrDefault(p => p != null && p.def != null && p.def.name == name) : null;
                if (placement?.instance == null) continue;
                _aim = placement.instance.transform.position + Vector3.up * 1.5f;
                yield return Wait(1.2f);
                Log.Shot(_cam, "district_" + name, key: true);
            }
            _newDistricts.Clear();
        }

        string _leftHoldingBy; // the clock-off reason, if the bot chose to walk down holding loot

        IEnumerator GoDown(string reason)
        {
            _leftHoldingBy = _carry.Count > 0 ? reason : null;
            var h = HaulLeft.Count();
            Log.Event("clockOff", ("reason", reason), ("policy", Profile.bot.overtimePolicy), ("carrying", _carry.Count), ("lying", h.Lying),
                ("onTheWay", h.OnTheWay), ("overtimeSeconds", OvertimeSeconds), ("landedLast15s", LandedInLast(OvertimePolicies.Window)), ("runningPace", RunningPace));
            yield return WalkTo(_stairTop, 0.8f, true, () => Phase == NightPhase.Report, 90f, "stair top");
            yield return WalkTo(_stairFoot, 0.3f, false, () => Phase == NightPhase.Report, 30f, "stair foot");
            for (float t = 0f; t < 2f && IsNightPhase; t += Time.deltaTime) yield return null;
            if (IsNightPhase)
            {
                LogStuck("game", "stairs", "at the stair foot at night but the night did not end");
                Finish("stairs did not end the night");
            }
        }

        // ── work ──

        IEnumerator DoGrave(Grave g)
        {
            var cols = Colliders(g, excludeBreakables: true);
            var b = BoundsOf(cols, g.transform.position);
            var stand = StandPoint(b, Mathf.Max(b.extents.x, b.extents.z) + 0.45f);
            if (stand == null) { Unreachable(g, "no spot beside the grave the player fits", MinionCanReach(b.center) ? "botNav" : "game"); yield break; }
            yield return WalkTo(stand.Value, 0.35f, true, () => !g.IsDiggable, 40f, g.Label);
            if (!Arrived) { if (g.IsDiggable) Unreachable(g, "walk failed: " + _walkResult, _walkGame ? "game" : "botNav"); yield break; }

            // The wooden cross first (it is wood; a cross on a grave is its own target).
            foreach (var cross in g.GetComponentsInChildren<Breakable>())
            {
                if (cross == null || !cross.IsWorkable) continue;
                yield return WorkOn(cross, Colliders(cross, false), () => !cross.IsWorkable || !IsNightPhase || Phase == NightPhase.Overtime);
                if (cross.Broken) yield return CollectAround(cross.transform.position, 3f);
            }
            if (!g.IsDiggable) yield break;
            yield return WorkOn(g, cols, () => !g.IsDiggable || Phase != NightPhase.Running);
            if (g.State == GraveState.Empty)
            {
                yield return Wait(0.3f);
                yield return CollectAround(g.transform.position, 3f);
            }
        }

        IEnumerator DoBreak(Breakable br)
        {
            var cols = Colliders(br, false);
            var b = BoundsOf(cols, br.transform.position);
            var stand = StandPoint(b, br.Radius + 0.6f);
            if (stand == null) { Unreachable(br, "no spot beside it the player fits", MinionCanReach(b.center) ? "botNav" : "game"); yield break; }
            yield return WalkTo(stand.Value, 0.35f, true, () => !br.IsWorkable, 40f, br.Label);
            if (!Arrived) { if (br.IsWorkable) Unreachable(br, "walk failed: " + _walkResult, _walkGame ? "game" : "botNav"); yield break; }
            yield return WorkOn(br, cols, () => !br.IsWorkable || !IsNightPhase);
            if (br.Broken) yield return CollectAround(br.transform.position, 3.5f);
        }

        /// <summary>Hold the swing on a target until it is done, picking the right tool and re-aiming when the crosshair misses.</summary>
        IEnumerator WorkOn(IWorkTarget wt, Collider[] cols, Func<bool> done)
        {
            var tool = ToolFor(wt.Kind);
            if (_verbs.Equipped != tool)
            {
                var was = _verbs.Equipped;
                _verbs.Select(tool);
                Log.Event("select", ("tool", tool), ("from", was), ("ok", _verbs.Equipped == tool));
            }
            _move = Vector2.zero;
            float start = GameT, off = 0f;
            float est = Candidates.WorkSeconds(this, wt is Grave g0 ? new BotTarget { Kind = TargetKind.Grave, Grave = g0 } : new BotTarget { Kind = TargetKind.Breakable, Breakable = (Breakable)wt });
            float slipUntil = -1f;
            float limit = est * 3f + 10f;
            int mode = 0, closer = 0;
            while (!done())
            {
                if (GameT - start > limit) { Log.Event("workTimeout", ("target", wt.Label), ("progress", wt.Progress), ("seconds", GameT - start)); Blacklist(wt, 30f); break; }
                var b = BoundsOf(cols, wt.transform.position);
                _aim = AimPoint(b, mode);
                var t = _verbs.Target;
                bool onIt = ReferenceEquals(t, wt) || (wt is Grave && t is Breakable cb && cb.IsWorkable && cb.GetComponentInParent<Grave>() == (Grave)wt);
                if (onIt)
                {
                    off = 0f;
                    float dt = Time.deltaTime;
                    if (GameT < slipUntil) _swing = false;
                    else if (Rng.NextDouble() < BotSkill.SlipRate(Skill) * dt)
                    {
                        // The hold slips (let go in the wind-up): that stroke is lost.
                        _swing = false;
                        slipUntil = GameT + 0.3f + (float)Rng.NextDouble() * 0.3f;
                        if (_cur != null) _cur.Slips++;
                        Log.Event("swing", ("slip", true), ("target", wt.Label), ("tool", _verbs.Equipped));
                    }
                    else if (WasteOwed > 1f && Rng.NextDouble() < BotSkill.PauseRate(Profile.bot.wasteSeconds) * dt)
                    {
                        _swing = false;
                        if (_cur != null) _cur.Pauses++;
                        yield return MaybeWaste(1f);
                    }
                    else _swing = true;
                }
                else
                {
                    _swing = false;
                    off += Time.deltaTime;
                    if (off > 0.7f)
                    {
                        off = 0f;
                        if (++mode >= 3)
                        {
                            mode = 0;
                            if (++closer > 2) { Log.Event("aimFail", ("target", wt.Label), ("class", "botNav")); Blacklist(wt, 30f); break; }
                            var c = b.ClosestPoint(transform.position);
                            yield return WalkTo(c, 0.9f, false, done, 4f, "closer");
                        }
                    }
                }
                yield return null;
            }
            _swing = false;
        }

        /// <summary>Loose loot round a point: the Grasp if learned, then E on each piece that fits.</summary>
        IEnumerator CollectAround(Vector3 c, float r)
        {
            yield return Wait(0.6f); // drops land
            float range = S.Stats.Get(StatId.PullRange);
            if (range > 0f && Near(c, r).Any(p => Flat(p.transform.position - transform.position) <= range))
            {
                int before = _carry.Count;
                _pull = true;
                for (float t = 0f; t < 2.5f && !_carry.IsFull && Near(transform.position, range).Any(); t += Time.deltaTime) yield return null;
                yield return Wait(0.3f);
                _pull = false;
                int got = _carry.Count - before;
                _cur_PickedUp(got);
                Log.Event("grasp", ("got", got), ("carrying", _carry.Count), ("range", range));
            }
            for (int i = 0; i < 10; i++)
            {
                var p = Near(c, r).OrderBy(x => Flat(x.transform.position - transform.position)).FirstOrDefault();
                if (p == null) break;
                yield return PickUpLoot(p);
            }
        }

        IEnumerable<LootPickup> Near(Vector3 c, float r) =>
            LootPickup.Loose.Where(p => Candidates.FreeLoot(p) && !IsBlacklisted(p) && _carry.CanFit(p) && Flat(p.transform.position - c) <= r);

        void _cur_PickedUp(int n) { if (_cur != null && n > 0) _cur.PickedUp += n; }

        IEnumerator PickUpLoot(LootPickup p)
        {
            if (!Candidates.FreeLoot(p)) yield break;
            if (Flat(p.transform.position - transform.position) > 1.9f)
            {
                yield return WalkTo(p.transform.position, 1.5f, true, () => !Candidates.FreeLoot(p), 30f, "loot");
                if (!Candidates.FreeLoot(p)) yield break;
                if (!Arrived) { Unreachable(p, "walk failed: " + _walkResult, _walkGame ? "game" : "botNav"); yield break; }
            }
            _move = Vector2.zero;
            float t0 = GameT;
            // At least one frame on it: LookedAtLoot is found in PlayerVerbs.Update and can still name the piece just
            // picked up (and E on nothing tosses the top of the stack).
            _aim = p.transform.position + Vector3.up * 0.15f;
            yield return null;
            while (GameT - t0 < 1.5f && Candidates.FreeLoot(p) && !Candidates.FreeLoot(_verbs.LookedAtLoot))
            {
                _aim = p.transform.position + Vector3.up * 0.15f;
                yield return null;
            }
            var seen = _verbs.LookedAtLoot;
            if (!Candidates.FreeLoot(seen))
            {
                if (Candidates.FreeLoot(p)) { Log.Event("pickupMiss", ("item", Name(p)), ("class", "botNav")); Blacklist(p, 20f); }
                yield break;
            }
            if (!_carry.CanFit(seen)) { Log.Event("pickupNoRoom", ("item", Name(seen)), ("carrying", _carry.UsedSlots), ("capacity", _carry.Capacity)); Blacklist(seen, 10f); yield break; }
            if (Rng.NextDouble() < BotSkill.MissChance(Skill))
            {
                // E pressed with the crosshair slipped off the loot: with nothing under it, E tosses the top of the stack.
                var offAim = p.transform.position + Vector3.up * 0.9f + Quaternion.Euler(0f, 90f, 0f) * (p.transform.position - transform.position).normalized * 1.2f;
                _aim = offAim;
                for (int k = 0; k < 3; k++) yield return null;
                if (_verbs.LookedAtLoot == null)
                {
                    int had = _carry.Count;
                    _verbs.Select(Equip.Hands);
                    bool pressed = _verbs.Interact();
                    if (_cur != null) _cur.Misses++;
                    Log.Event("interact", ("result", _carry.Count < had ? "tossed" : "none"), ("ok", pressed), ("miss", true), ("item", Name(p)), ("carrying", _carry.Count));
                    yield break;
                }
            }
            if (Rng.NextDouble() < BotSkill.FumbleChance(Skill)) { Log.Event("fumble"); yield return Wait(0.4f + (float)Rng.NextDouble() * 0.6f); }
            if (!Candidates.FreeLoot(_verbs.LookedAtLoot) || !_carry.CanFit(_verbs.LookedAtLoot)) yield break; // it went (a minion took it)
            var item = _verbs.LookedAtLoot;
            int before = _carry.Count;
            _verbs.Select(Equip.Hands);
            bool ok = _verbs.Interact();
            string result = _carry.Count > before ? "picked" : _carry.Count < before ? "tossed" : "none";
            if (result == "picked") _cur_PickedUp(1);
            Log.Event("interact", ("result", result), ("ok", ok), ("item", Name(item)), ("carrying", _carry.Count), ("slots", _carry.UsedSlots), ("capacity", _carry.Capacity));
        }

        /// <summary>To the portal's base, face it, and E (toss) the stack onto it piece by piece.</summary>
        IEnumerator Deposit(string reason)
        {
            var portal = Portal.Active;
            if (portal == null || _carry.Count == 0) yield break;
            var centre = portal.transform.position;
            var dir = transform.position - centre;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.01f || dir.normalized.z > -0.3f) dir = new Vector3(Mathf.Clamp(dir.x, -1f, 1f), 0f, -1f);
            dir.Normalize();
            float standOff = _tossMisses >= 2 ? 1.4f : 2.0f;
            var stand = centre + dir * standOff;
            if (NavMesh.SamplePosition(stand, out var hit, 1.2f, NavMesh.AllAreas)) stand = hit.position;
            Log.Event("depositTrip", ("reason", reason), ("policy", Profile.bot.carryPolicy), ("carrying", _carry.Count), ("slots", _carry.UsedSlots), ("distance", Flat(centre - transform.position)));
            yield return WalkTo(stand, 0.5f, true, () => !IsNightPhase, 60f, "portal");
            if (!IsNightPhase) yield break;
            var aimAt = centre + Vector3.up * 0.3f;
            _aim = aimAt;
            for (float t = 0f; t < 1.2f && YawErrorTo(aimAt) > 4f; t += Time.deltaTime) yield return null;
            var tossed = new List<LootPickup>();
            for (int i = 0; i < 30 && _carry.Count > 0 && IsNightPhase; i++)
            {
                var top = _carry.Top;
                int before = _carry.Count;
                if (Candidates.FreeLoot(_verbs.LookedAtLoot))
                {
                    // E would pick that up (or, full, refuse it) rather than toss: look a little higher, over it.
                    _aim = aimAt + Vector3.up * 1.2f;
                    yield return null;
                    yield return null;
                }
                _verbs.Select(Equip.Hands);
                bool ok = _verbs.Interact();
                string result = _carry.Count < before ? "tossed" : _carry.Count > before ? "picked" : "none";
                if (result == "tossed") { tossed.Add(top); if (_cur != null) _cur.Tossed++; }
                Log.Event("interact", ("result", result), ("ok", ok), ("item", Name(top)), ("carrying", _carry.Count), ("at", "portal"));
                _aim = aimAt;
                yield return Wait(0.3f);
            }
            yield return Wait(0.8f); // let the last land and be taken
            int missed = 0;
            foreach (var p in tossed)
                if (p != null && p.IsCollectable && portal != null && !portal.IsOnBase(p.transform.position)) missed++;
            if (missed > 0)
            {
                _tossMisses += missed;
                if (_cur != null) _cur.TossMissed += missed;
                Log.Event("tossMiss", ("count", missed));
            }
            else _tossMisses = 0;
            if (!_firstDepositShot && tossed.Count > 0) { _firstDepositShot = true; Log.Shot(_cam, "first_deposit", key: true); }
        }

        int _tossMisses;

        IEnumerator Explore()
        {
            if (_exploreVerts == null)
            {
                var tri = NavMesh.CalculateTriangulation();
                _exploreVerts = tri.vertices;
            }
            if (_exploreVerts == null || _exploreVerts.Length == 0) yield break;
            var dest = _exploreVerts[Rng.Next(_exploreVerts.Length)];
            if (_cur != null) _cur.Explores++;
            Log.Event("explore", ("to", dest), ("distance", Flat(dest - transform.position)));
            yield return WalkTo(dest, 1.0f, true, () => !IsNightPhase || Phase == NightPhase.Overtime, 25f, "explore");
            Log.Event("exploreEnd", ("result", _walkResult), ("at", transform.position));
            if (Arrived)
            {
                yield return LookAround(1.5f);
                Log.Shot(_cam, "explore", key: true, perNight: 3);
            }
        }

        float WasteOwed => Profile.bot.wasteSeconds * GameT / 60f - _wasted;

        IEnumerator MaybeWaste(float minDebt = 2f)
        {
            float debt = WasteOwed;
            if (debt < minDebt) yield break;
            float s = Mathf.Min(debt, 2f + (float)Rng.NextDouble() * 4f);
            _wasted += s;
            if (_cur != null) _cur.IdleSeconds += s;
            Log.Event("idle", ("seconds", s));
            yield return LookAround(s);
        }

        IEnumerator LookAround(float seconds)
        {
            _move = Vector2.zero;
            float end = GameT + seconds;
            while (GameT < end)
            {
                float yaw = (float)Rng.NextDouble() * 360f;
                var d = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                _aim = _cam.transform.position + d * 6f + Vector3.up * ((float)Rng.NextDouble() - 0.6f) * 2f;
                yield return Wait(Mathf.Min(1.2f, end - GameT));
            }
        }

        // ───────────────────────────── walking ─────────────────────────────

        enum WalkResult { Arrived, Aborted, Failed, Unreachable, Timeout }
        WalkResult _walkResult;
        bool _walkGame; // the failure was the level's (no complete NavMesh path), not the bot's
        bool Arrived => _walkResult == WalkResult.Arrived;

        /// <summary>
        /// Walk to a point: NavMesh corners in the yard (nav), straight at it in the workshop and on the stairs. Turns
        /// toward the next corner and walks forward. Stuck: a jump and a sidestep at 3 s, a logged stuck at 10 s, and at
        /// 20 s the one allowed nudge back to the last good corner (logged "botNav"); a second time, it gives up.
        /// </summary>
        IEnumerator WalkTo(Vector3 dest, float stop, bool nav, Func<bool> until, float timeout, string what)
        {
            _walkResult = WalkResult.Failed;
            _walkGame = false;
            var corners = new List<Vector3>();
            int ci = 0;
            float started = GameT, lastRepath = -99f, best = float.MaxValue, bestAt = GameT, sideUntil = -1f;
            Vector3 lastGood = transform.position;
            bool softLogged = false, jumped = false, partial = false, backedOff = false;
            int nudges = 0;
            Vector2 side = Vector2.zero;
            while (true)
            {
                if (until != null && until()) { _move = Vector2.zero; _sprint = false; _walkResult = WalkResult.Aborted; yield break; }
                var pos = transform.position;
                float d = Flat(dest - pos);
                if (d <= stop) { _move = Vector2.zero; _sprint = false; _walkResult = WalkResult.Arrived; yield break; }
                if (GameT - started > timeout)
                {
                    _move = Vector2.zero; _sprint = false;
                    _walkResult = partial ? WalkResult.Unreachable : WalkResult.Timeout;
                    _walkGame = partial;
                    yield break;
                }
                if (GameT - lastRepath > 1.5f)
                {
                    lastRepath = GameT;
                    corners = PathCorners(pos, dest, nav, out partial);
                    ci = 0;
                }
                while (ci < corners.Count - 1 && Flat(corners[ci] - pos) < 0.5f) { lastGood = corners[ci]; ci++; }
                var next = corners[ci];
                if (partial && ci == corners.Count - 1 && Flat(next - pos) < 0.6f)
                {
                    // The NavMesh path ends short of the goal: nothing walkable gets there.
                    _move = Vector2.zero; _sprint = false;
                    _walkResult = WalkResult.Unreachable;
                    _walkGame = true;
                    yield break;
                }

                // Progress: what's left along the path.
                float left = Flat(next - pos);
                for (int i = ci; i < corners.Count - 1; i++) left += Flat(corners[i + 1] - corners[i]);
                if (left < best - 0.3f) { best = left; bestAt = GameT; jumped = false; backedOff = false; }
                float stuck = GameT - bestAt;
                if (stuck > 3f && !jumped)
                {
                    jumped = true;
                    _jumpNext = true;
                    side = new Vector2(Rng.NextDouble() < 0.5 ? -1f : 1f, -0.3f);
                    sideUntil = GameT + 1f;
                }
                if (stuck > 7f && !backedOff)
                {
                    backedOff = true;
                    side = new Vector2(-side.x, -1f).normalized;
                    sideUntil = GameT + 1.2f;
                    lastRepath = -99f;
                }
                if (stuck > 10f && !softLogged)
                {
                    softLogged = true;
                    LogStuck("botNav", what, "no progress for 10 s", pos);
                    var cc = GetComponent<CharacterController>();
                    Log.Event("stuckDetail", ("dest", dest), ("next", next), ("corner", ci), ("corners", corners.Count), ("partial", partial),
                        ("nav", nav), ("yawError", YawErrorTo(next)), ("move", new[] { _move.x, _move.y }), ("velocity", _motor.Velocity),
                        ("grounded", cc != null && cc.isGrounded), ("left", left),
                        ("overlaps", Physics.OverlapCapsule(pos + Vector3.up * 0.4f, pos + Vector3.up * 1.4f, 0.45f, ~0, QueryTriggerInteraction.Ignore)
                            .Where(c => !c.transform.IsChildOf(transform)).Select(c => c.name + "@" + c.transform.root.name).Take(8).ToArray()));
                    Log.Shot(_cam, "stuck", key: true, perNight: 3);
                }
                if (stuck > 20f)
                {
                    if (++nudges > 1)
                    {
                        _move = Vector2.zero; _sprint = false;
                        _walkResult = WalkResult.Failed;
                        Log.Event("walkGaveUp", ("what", what), ("at", pos), ("class", "botNav"));
                        yield break;
                    }
                    var back = lastGood;
                    if (nav && NavMesh.SamplePosition(back, out var h, 2f, NavMesh.AllAreas)) back = h.position;
                    Nudges++;
                    if (_cur != null) _cur.Nudges++;
                    Log.Event("stuck", ("class", "botNav"), ("what", what), ("action", "nudge"), ("from", pos), ("to", back));
                    _motor.Teleport(back + Vector3.up * 0.05f, transform.rotation); // the one allowed teleport: the bot's own nav failed
                    best = float.MaxValue; bestAt = GameT; jumped = false; softLogged = false; backedOff = false;
                    lastRepath = -99f;
                    yield return null;
                    continue;
                }

                _aim = new Vector3(next.x, _cam.transform.position.y - 0.15f, next.z);
                float err = YawErrorTo(next);
                float fwd = err > 70f ? 0.05f : err > 35f ? 0.45f : 1f;
                _move = GameT < sideUntil ? side : new Vector2(0f, fwd);
                _sprint = Skill >= 0.5f && d > 8f && err < 20f && GameT >= sideUntil;
                yield return null;
            }
        }

        static List<Vector3> PathCorners(Vector3 from, Vector3 to, bool nav, out bool partial)
        {
            partial = false;
            var list = new List<Vector3>();
            if (nav && NavMesh.SamplePosition(from, out var a, 2.5f, NavMesh.AllAreas) && NavMesh.SamplePosition(to, out var b, 2.5f, NavMesh.AllAreas))
            {
                var path = new NavMeshPath();
                if (NavMesh.CalculatePath(a.position, b.position, NavMesh.AllAreas, path) && path.status != NavMeshPathStatus.PathInvalid && path.corners.Length > 0)
                {
                    partial = path.status == NavMeshPathStatus.PathPartial;
                    for (int i = 1; i < path.corners.Length; i++) list.Add(path.corners[i]);
                    if (!partial) list.Add(to);
                    if (list.Count > 0) return list;
                }
            }
            list.Add(to);
            return list;
        }

        /// <summary>A minion-sized agent could walk from the portal to near this point (a complete NavMesh path).</summary>
        static bool MinionCanReach(Vector3 at)
        {
            if (Portal.Active == null) return false;
            if (!NavMesh.SamplePosition(Portal.Active.transform.position, out var a, 3f, NavMesh.AllAreas)) return false;
            if (!NavMesh.SamplePosition(at, out var b, 2.5f, NavMesh.AllAreas)) return false;
            var path = new NavMeshPath();
            return NavMesh.CalculatePath(a.position, b.position, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete;
        }

        /// <summary>A NavMesh point beside a target's bounds, nearest the player first.</summary>
        Vector3? StandPoint(Bounds b, float radius)
        {
            var c = b.center;
            Vector3? best = null;
            float bestD = float.MaxValue;
            float offset = (float)Rng.NextDouble() * 20f;
            for (int i = 0; i < 12; i++)
            {
                var dir = Quaternion.Euler(0f, offset + i * 30f, 0f) * Vector3.forward;
                var p = new Vector3(c.x, b.min.y, c.z) + dir * radius;
                if (!NavMesh.SamplePosition(p, out var hit, 0.7f, NavMesh.AllAreas)) continue;
                if (Flat(hit.position - c) < radius * 0.6f) continue;
                // The NavMesh is baked for the minions (radius 0.3) and runs over the low grave mounds; the player is a
                // 0.35 m CharacterController: keep off the target's own footprint and anywhere the capsule won't fit.
                if (FlatDistanceToBounds(hit.position, b) < 0.35f || !PlayerFits(hit.position)) continue;
                float dd = Flat(hit.position - transform.position);
                if (dd < bestD) { bestD = dd; best = hit.position; }
            }
            return best;
        }

        static float FlatDistanceToBounds(Vector3 p, Bounds b)
        {
            float dx = Mathf.Max(0f, Mathf.Max(b.min.x - p.x, p.x - b.max.x));
            float dz = Mathf.Max(0f, Mathf.Max(b.min.z - p.z, p.z - b.max.z));
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>The player's capsule (0.35 m, above its 0.4 m step) fits here, with a little room.</summary>
        bool PlayerFits(Vector3 at)
        {
            foreach (var c in Physics.OverlapCapsule(at + Vector3.up * 0.85f, at + Vector3.up * 1.5f, 0.42f, ~0, QueryTriggerInteraction.Ignore))
                if (!c.transform.IsChildOf(transform)) return false;
            foreach (var c in Physics.OverlapCapsule(at + Vector3.up * 0.45f, at + Vector3.up * 0.85f, 0.42f, ~0, QueryTriggerInteraction.Ignore))
                if (!c.transform.IsChildOf(transform)) return false;
            return true;
        }

        Vector3 AimPoint(Bounds b, int mode)
        {
            var eye = _cam.transform.position;
            switch (mode)
            {
                case 0:
                {
                    var p = b.ClosestPoint(eye);
                    var toC = b.center - p;
                    toC.y = 0f;
                    p += Vector3.ClampMagnitude(toC, 0.25f);
                    p.y = Mathf.Min(p.y, b.max.y - 0.05f);
                    return p;
                }
                case 1: return b.center;
                default: return new Vector3(b.center.x, b.max.y - 0.05f, b.center.z);
            }
        }

        static Collider[] Colliders(Component c, bool excludeBreakables)
        {
            var all = c.GetComponentsInChildren<Collider>();
            return all.Where(x => x != null && x.enabled && !x.isTrigger &&
                                  (!excludeBreakables || x.GetComponentInParent<Breakable>() == null)).ToArray();
        }

        static Bounds BoundsOf(Collider[] cols, Vector3 fallback)
        {
            Bounds? b = null;
            foreach (var c in cols)
                if (c != null && c.enabled) { if (b == null) b = c.bounds; else { var bb = b.Value; bb.Encapsulate(c.bounds); b = bb; } }
            return b ?? new Bounds(fallback + Vector3.up * 0.3f, new Vector3(1f, 0.6f, 1f));
        }

        static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;

        // ───────────────────────────── bookkeeping ─────────────────────────────

        void Blacklist(object o, float seconds) { if (o != null) _blacklist[o] = GameT + seconds; }

        void Unreachable(object target, string why, string cls)
        {
            Blacklist(target, 60f);
            LogStuck(cls, "unreachable", why, (target as Component) != null ? ((Component)target).transform.position : transform.position);
        }

        void LogStuck(string cls, string what, string why) => LogStuck(cls, what, why, transform.position);

        void LogStuck(string cls, string what, string why, Vector3 at)
        {
            if (cls == "game") { StuckGame++; if (_cur != null) _cur.StuckGame++; }
            else { StuckBotNav++; if (_cur != null) _cur.StuckBotNav++; }
            Log.Event("stuck", ("class", cls), ("what", what), ("why", why), ("at", at), ("player", transform.position));
        }

        void OnBlow()
        {
            var t = _verbs.Target;
            if (_cur != null) _cur.Blows++;
            Log.Event("blow", ("target", t != null ? t.Label : "?"), ("kind", t != null ? t.Kind.ToString() : "?"), ("tool", _verbs.Equipped),
                ("progress", t != null ? t.Progress : 0f));
            if (t is Grave g && g.State == GraveState.Empty)
            {
                if (_cur != null) _cur.Dug++;
                Log.Event("dug", ("grave", g.Label), ("at", g.transform.position), ("byPlayer", true));
                Log.Shot(_cam, "dug", key: true);
            }
            else if (t is Breakable b && b.Broken)
            {
                bool cross = b.GetComponentInParent<Grave>() != null;
                if (_cur != null) { if (cross) _cur.Crosses++; else if (b.Kind == WorkKind.Metal) _cur.Ore++; else _cur.Trees++; }
                Log.Event("broke", ("what", cross ? "cross" : b.Kind == WorkKind.Metal ? "ore" : "tree"), ("label", b.Label), ("byPlayer", true));
            }
        }

        void OnBroke(Breakable b) { }

        void OnDeposited(ResourceSet gained, int count, CarryStack who)
        {
            bool mine = who == _carry;
            _landings.Add((GameT, count));
            if (_landings.Count > 400) _landings.RemoveRange(0, 200);
            if (_cur != null && Phase == NightPhase.Running) _cur.LandedWhileRunning += count;
            if (_cur != null)
            {
                _cur.AllItemsDeposited += count;
                if (mine) { _cur.PlayerItemsDeposited += count; _cur.PlayerEarned += gained; }
            }
            Log.Event("deposit", ("by", mine ? "player" : who != null ? who.name : "unknown"), ("count", count), ("value", Res(gained)));
        }

        /// <summary>
        /// The overtime redesign (2026-11-21): MinionOvertime seconds after the timer each minion sets its stack down and
        /// goes off duty by the portal. Logged once per minion per night (the haul policies then meet idle minions).
        /// </summary>
        void OnMinionOffDuty(MinionBrain m)
        {
            if (m == null || Log == null) return;
            Log.Event("minionOffDuty", ("role", m.Role.ToString()), ("overtimeSeconds", OvertimeSeconds),
                ("grace", S != null ? S.Stats.Get(StatId.MinionOvertime) : 0f));
        }

        void OnLogMessage(string condition, string stack, LogType type)
        {
            if (type == LogType.Warning) { Warnings++; return; }
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
            Errors++;
            if (_cur != null) _cur.Errors++;
            if (Errors <= 200) Log?.Event("error", ("logType", type), ("message", Trim(condition, 400)), ("stack", Trim(stack, 300)));
        }

        void Monitor()
        {
            if (GameT - _lastMonitor < 1f) return;
            float dt = GameT - _lastMonitor;
            _lastMonitor = GameT;
            if (!IsNightPhase || _spawner == null || _cur == null) return;
            var active = _spawner.Active;
            _cur.MaxMinions = Mathf.Max(_cur.MaxMinions, active.Count);
            bool running = Phase == NightPhase.Running;
            bool gravesLeft = running && Grave.All.Any(x => x != null && x.IsDiggable && x.ClaimedBy == null);
            bool woodLeft = WorkRegistry.Breakables.Any(x => x != null && x.IsWorkable && x.ClaimedBy == null && x.Kind == WorkKind.Wood);
            bool metalLeft = WorkRegistry.Breakables.Any(x => x != null && x.IsWorkable && x.ClaimedBy == null && x.Kind == WorkKind.Metal);
            bool lootLeft = LootPickup.Loose.Any(p => Candidates.FreeLoot(p));
            int idle = 0, working = 0;
            foreach (var m in active)
            {
                if (m == null) continue;
                var agent = m.GetComponent<NavMeshAgent>();
                // Off duty after the grace (2026-11-21) is not idle: it is the rule, not a stuck minion.
                if (m.ClockedOut) { _minionIdle[m] = 0f; continue; }
                bool still = !m.IsWorking && (agent == null || agent.velocity.sqrMagnitude < 0.01f);
                if (m.IsWorking) working++;
                if (!still) { _minionIdle[m] = 0f; continue; }
                idle++;
                _minionIdle.TryGetValue(m, out float s);
                s += dt;
                _minionIdle[m] = s;
                var role = m.Role;
                bool workForIt = (m.Carries && lootLeft) ||
                                 (MinionJobs.Works(role, WorkKind.Grave) && gravesLeft) ||
                                 (MinionJobs.Works(role, WorkKind.Wood) && woodLeft) ||
                                 (MinionJobs.Works(role, WorkKind.Metal) && metalLeft);
                if (s > 20f && workForIt && _minionIdleLogged.Add(m))
                    LogStuck("game", "minionIdle", $"{m.Role} idle {s:0} s while work remains", m.transform.position);
            }
            if (GameT - _lastMinionLog >= 30f)
            {
                _lastMinionLog = GameT;
                Log.Event("minions", ("count", active.Count), ("working", working), ("idle", idle), ("byRole", MinionCounts(active)),
                    ("looseLoot", LootPickup.Loose.Count), ("graves", Grave.All.Count(x => x != null && x.IsDiggable)));
            }
        }

        // The minions out now, by role (the nightly crew's count stats are retired: Raise Dead is the only spawn).
        static J MinionCounts(IReadOnlyList<MinionBrain> active)
        {
            var j = new J();
            foreach (var role in MinionJobs.All)
            {
                int n = 0;
                for (int i = 0; i < active.Count; i++) if (active[i] != null && active[i].Role == role) n++;
                j.F(role.ToString(), n);
            }
            return j;
        }

        static J Res(ResourceSet r) => new J().F("power", r.power).F("metal", r.metal).F("wood", r.wood);
        static string Name(LootPickup p) => p != null && p.Item.Def != null ? p.Item.Def.displayName : "?";
        static string Trim(string s, int n) => string.IsNullOrEmpty(s) ? "" : s.Length <= n ? s : s.Substring(0, n);

        // ───────────────────────────── summaries ─────────────────────────────

        void SummariesChanged() => Log.SetSummaries(_nights.Select(Summary));

        public J Summary(NightStats n)
        {
            var f = n.FrameMs.OrderBy(x => x).ToList();
            float P(float q) => f.Count == 0 ? 0f : f[Mathf.Clamp((int)(q * (f.Count - 1)), 0, f.Count - 1)];
            return new J()
                .F("night", n.Night)
                .F("partial", n.Partial)
                .F("timer", n.Timer)
                .F("runningSeconds", n.RunningSeconds)
                .F("overtimeSeconds", n.OvertimeSeconds)
                .F("orientSeconds", n.OrientSeconds)
                .F("realSecondsAt1x", n.OrientSeconds + n.RunningSeconds + n.OvertimeSeconds + 45f)
                .F("dug", n.Dug).F("crossesBroken", n.Crosses).F("treesFelled", n.Trees).F("oreBroken", n.Ore)
                .F("blows", n.Blows)
                .F("itemsPickedUp", n.PickedUp)
                .F("itemsTossedOnBase", n.Tossed)
                .F("tossesMissedBase", n.TossMissed)
                .F("itemsDepositedByPlayer", n.PlayerItemsDeposited)
                .F("earnedByPlayer", Res(n.PlayerEarned))
                .F("itemsDepositedAll", n.AllItemsDeposited)
                .F("report", new J().F("graves", n.ReportGraves).F("deposited", n.ReportDeposited).F("lost", n.ReportLost).F("earned", Res(n.ReportEarned)))
                .F("lostOnStairs", n.LostOnStairs).F("lostOnStairsValue", n.LostOnStairsValue).F("lostOnStairsCause", n.LostCause)
                .F("minionsAtStart", n.MinionsAtStart).F("maxMinions", n.MaxMinions)
                .F("explores", n.Explores).F("idleSeconds", n.IdleSeconds)
                .F("swingSlips", n.Slips).F("workPauses", n.Pauses).F("eMisses", n.Misses)
                .F("boughtAfter", n.Bought)
                .F("ownedAfterNight", n.OwnedAfterNight).F("ownedAfterShop", n.OwnedAfterShop)
                .F("walletAfterNight", Res(n.WalletAfterNight)).F("walletAfterShop", Res(n.WalletAfterShop))
                .F("stuck", new J().F("botNav", n.StuckBotNav).F("game", n.StuckGame).F("nudges", n.Nudges))
                .F("errors", n.Errors)
                .F("frames", new J().F("count", f.Count).F("wallMsP50", P(0.5f)).F("wallMsP95", P(0.95f)).F("wallMsMax", P(1f)));
        }

        public List<string> Day0Bought => _day0Bought;
    }
}
