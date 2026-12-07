using System;
using System.Collections.Generic;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Onboarding;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Progression;
using UnityEngine;
using LindaModel = GraveyardShift.Gameplay.Linda;

namespace GraveyardShift.Gameplay
{
    /// <summary>
    /// Linda's side of the dialogue (Task 7 builds the bubble and the box). The director only says what to show.
    /// <see cref="Say"/> replaces the current line; <see cref="SayOnce"/> is an interjection ("Not yet, hon."), after
    /// which the current line comes back; <see cref="WaitingForE"/> is true while a line that waits for E has finished
    /// typing (the director's <see cref="OnboardingDirector.Advance"/> then moves on); <see cref="AskName"/> shows the
    /// name sticker and calls back once with what was typed (the director sanitizes it).
    /// </summary>
    public interface IOnboardingSpeaker
    {
        void Say(DialogueLine line, string name);
        void SayOnce(DialogueLine line, string name);
        bool WaitingForE { get; }
        void AskName(Action<string> onConfirmed);
    }

    /// <summary>A speaker whose lines type out (Task 7's <c>LindaDialogue</c>): E or a click finishes the typing early.</summary>
    public interface IOnboardingTypist
    {
        bool Typing { get; }
        void FinishTyping();
    }

    /// <summary>A speaker whose line can be taken down (the real dialogue box; a test's fake need not be).</summary>
    public interface IOnboardingQuiet
    {
        void Hush();
    }

    /// <summary>
    /// Runs Night 0 (intro/onboarding Task 6) on the real systems, step by step (<see cref="OnboardingFlow"/>): Linda's
    /// lines, the top-centre objective (<see cref="Objective"/>, read by the HUD), a marker over each step's target,
    /// the scripted dawn (<c>StartCountdown(5)</c>), the clean-up, the stair lock, Linda's teleports and the recovery
    /// of lost items. Each step completes on something the game already does: a grave opening, a breakable breaking,
    /// the player's stack changing, a tracked pickup going onto the portal's base (<see cref="LootPickup.IsOffered"/>),
    /// the clock reaching overtime, <see cref="HaulLeft"/>, the night ending. A step's condition is checked every frame
    /// while it is current (latched facts for what may happen early), so nothing done out of order soft-locks it.
    /// After Night 0, downstairs (owner, 2026-11-22, "Your Apprenticeship"): Linda introduces Gary and stays; the player
    /// talks to Gary (opens the shop: <see cref="OnShopOpened"/>), where Gary explains the tree in his own dialog box and
    /// every node but Your Apprenticeship is locked (<see cref="UpgradeService.OnlyBuyable"/>); the player buys it (its
    /// price is everything held) and closes the shop; Linda says goodbye and vanishes. That is the end of the onboarding:
    /// <c>TutorialDone</c> and a save. Timers run on scaled time (they stop while the Esc menu pauses). Nothing allocates per frame.
    /// </summary>
    public sealed class OnboardingDirector : MonoBehaviour
    {
        [SerializeField] NightController night;
        [SerializeField] GraveyardGenerator generator;
        [SerializeField] FirstPersonMotor player;
        [SerializeField] CarryStack playerCarry;
        [Tooltip("Linda (a placeholder until Task 8's PF_Linda). Moved by teleports only; hidden until summoned.")]
        [SerializeField] Transform linda;
        [Tooltip("A component implementing IOnboardingSpeaker (the scene's LindaDialogue). Without one the lines go nowhere and the name is the default.")]
        [SerializeField] MonoBehaviour speakerSource;
        [Tooltip("Gary's dialog box over the shop (a second LindaDialogue named Gary). Without one his lines go nowhere.")]
        [SerializeField] MonoBehaviour garySource;
        [Tooltip("The green summon magic (Linda's teleports, the graves' material).")]
        [SerializeField] Material summonMaterial;
        [Tooltip("Linda's fixed spots: in front of the stair top, beside the portal's base, beside the counter (outside the shop zone).")]
        [SerializeField] Transform arrivalSpot, portalSpot, counterSpot;
        [Tooltip("Where the Clock off marker points (the stair top).")]
        [SerializeField] Transform stairsSpot;
        [SerializeField] OnboardingMarker[] markers = Array.Empty<OnboardingMarker>();
        [Tooltip("Night 0's tracked loot: the grave's bone and coin, the tree's branches (Linda's spare too).")]
        [SerializeField] LootDef boneLoot, coinLoot, branchLoot;

        public const float WalkOverReach = 3f, LostDistance = 25f, LostBelowY = -3f, RespawnAfter = 1f, DawnCountdown = 5f;
        /// <summary>A line that does not wait for E stays up its typing time (40 a second) plus this.</summary>
        public const float CharsPerSecond = 40f, LineHold = 2.5f;

        public OnboardingFlow Flow { get; private set; } = new OnboardingFlow();
        /// <summary>From Night 0's start until Linda vanishes after the Gary lines.</summary>
        public bool Active { get; private set; }
        /// <summary>The current step's top-centre prompt (cached: changes only on a step change), or null.</summary>
        public string Objective { get; private set; }
        public Transform Linda => linda;
        /// <summary>A line that waits for E is up and has finished typing: E (<see cref="PressE"/>, from the player's input adapter) calls <see cref="Advance"/>.</summary>
        public bool WaitingForE => Active && _eLines != null && _speaker != null && _speaker.WaitingForE;
        /// <summary>The voice the director speaks through (the scene's LindaDialogue, a test's fake, or the silent fallback).</summary>
        public IOnboardingSpeaker Speaker => _speaker;
        /// <summary>Gary's voice over the shop (the scene's Gary box, a test's fake, or nothing).</summary>
        public IOnboardingSpeaker Gary => _gary;
        /// <summary>The upgrade tree is open (the tree view tells the director: <see cref="OnShopOpened"/>, <see cref="OnShopClosed"/>).</summary>
        public bool ShopOpen { get; private set; }
        /// <summary>
        /// The shop is Gary's lesson right now (talking to him, buying Your Apprenticeship): his lines are in the box, so
        /// the tree leaves out its one-time header greeting (his first line is that greeting).
        /// </summary>
        public bool GaryExplainsTheTree => Active && (Flow.Current == OnboardingStep.TalkToGary || Flow.Current == OnboardingStep.BuyApprenticeship);
        /// <summary>E went to Linda this frame (the HUD then leaves it alone: no shop on the press that ends her lines).</summary>
        public bool ConsumedEThisFrame => _eFrame == Time.frameCount;

        /// <summary>
        /// The Dawn countdown is on screen (owner playtest 2026-11-22): true from the Dawn step's <c>StartCountdown</c>
        /// through 5-4-3-2-1 and "DAWN" while the graves sink, until DAWN has faded (<see cref="DawnCountdownBeat"/>).
        /// The HUD hides its small timer while it is true.
        /// </summary>
        public bool CountingDown { get; private set; }
        /// <summary>While <see cref="CountingDown"/>: what the big centre text shows (an index into <see cref="DawnCountdownBeat.Texts"/>), its scale and alpha.</summary>
        public int CountdownText { get; private set; } = DawnCountdownBeat.Dawn;
        public float CountdownScale { get; private set; } = 1f;
        public float CountdownAlpha { get; private set; }

        int _eFrame = -1;
        bool _countdownStarted;

        /// <summary>
        /// The E press (Task 7; <c>PlayerInputAdapter</c> calls it before pick-up or toss). A line that waits for E: while
        /// it types, E finishes it; once typed, E moves on (<see cref="Advance"/>). Either way E does nothing else this
        /// frame (returns true). Any other line: E finishes its typing too but stays the player's (returns false).
        /// </summary>
        public bool PressE()
        {
            if (!Active || _speaker == null) return false;
            if (WaitingForE)
            {
                Advance();
                _eFrame = Time.frameCount;
                return true;
            }
            // Fix round 1: only a line still typing takes E (and only an E-step's line keeps it); a finished line that
            // waits for nothing (an interjection over Arrival, say) leaves E to the player.
            if (!(_speaker is IOnboardingTypist t) || !t.Typing) return false;
            t.FinishTyping();
            if (_eLines == null) return false;
            _eFrame = Time.frameCount;
            return true;
        }

        /// <summary>A click (the Attack action) finishes a typing line; the click still works whatever it is aimed at.</summary>
        public void SkipTyping()
        {
            if (Active && _speaker is IOnboardingTypist t && t.Typing) t.FinishTyping();
        }

        // ───────────────────────────── state ─────────────────────────────

        sealed class Tracked
        {
            public LootDef Def;
            public LootPickup Pickup;
            public Vector3 Home;
            public bool Live, Deposited;
            public float LostFor;
            public void Reset() { Pickup = null; Live = false; Deposited = false; LostFor = 0f; Home = default; }
        }

        const int Bone = 0, Coin = 1, CrossItem = 2, BranchA = 3, BranchB = 4, Spare = 5;
        readonly Tracked[] _items = { new(), new(), new(), new(), new(), new() };

        enum Spot { None = -1, Arrival, Grave, Portal, Tree, Counter }

        IOnboardingSpeaker _speaker, _gary;
        int _garyLine;
        float _garyIn;
        UpgradeDef _apprenticeship;
        bool _apprenticeshipResolved;
        bool _initialized, _begun, _gated, _fastForward;
        Grave _grave;
        Breakable _cross, _tree;
        readonly List<Breakable> _gatedList = new();
        Vector3 _lindaScale = Vector3.one;
        Spot _lindaAt = Spot.None, _lindaWant = Spot.None;

        // Facts latched as they happen (the step that needs one may come later).
        bool _nameConfirmed, _linesRead, _graveOpened, _crossBroken, _treeBroken, _bonePicked, _nightEnded, _keenDone, _keenThisFrame;
        int _left = -1; // the branch Clean up wants hauled (an index into _items)
        // The Grasp step: loot the player's Grasp has caught since Night 0 began (PlayerVerbs.GraspCatches over its count then).
        PlayerVerbs _verbs;
        int _graspBase;
        bool _grasped;

        // The current step's lines: E-lines (Arrival, Terms, Meet Gary) step through on Advance; others play on a timer.
        IReadOnlyList<DialogueLine> _eLines;
        int _eIndex;
        DialogueLine _queued;
        bool _hasQueued;
        float _queuedIn;
        // Clock off: Linda leaves when her line has typed and held.
        bool _leaving;
        float _leaveIn;

        Action<string> _onName;
        Action<OnboardingStep, OnboardingStep> _onStep;

        static GameSession S => GameSession.Current;
        string Name => S != null ? S.PlayerName : PlayerName.Default;

        // ───────────────────────────── set-up ─────────────────────────────

        void Awake()
        {
            _onName = OnNameConfirmed;
            _onStep = OnStepChanged;
            if (linda != null) _lindaScale = linda.localScale;
        }

        // The static events are cleared on every GameSession.Awake (order -100, before this scene's OnEnable), so
        // subscribing here is after the scene's session exists, as NightController does.
        void OnEnable()
        {
            Grave.Opened += OnGraveOpened;
            Breakable.Broke += OnBroke;
            if (playerCarry != null) playerCarry.Changed += OnStackChanged;
            if (night == null) return;
            night.StairsRefused += OnStairsRefused;
            night.OnboardingNightEnded += OnNightEnded;
        }

        void OnDisable()
        {
            Grave.Opened -= OnGraveOpened;
            Breakable.Broke -= OnBroke;
            if (playerCarry != null) playerCarry.Changed -= OnStackChanged;
            if (night != null)
            {
                night.StairsRefused -= OnStairsRefused;
                night.OnboardingNightEnded -= OnNightEnded;
            }
            Ungate();
            // The lesson's lock never outlives the director (a scene unload mid-lesson, a test that disables it).
            if (S != null && S.Upgrades != null && Active && S.Upgrades.OnlyBuyable != null) S.Upgrades.OnlyBuyable = null;
        }

        void Start()
        {
            // The built scene wires Linda's dialogue (Task 7) as speakerSource, so she speaks from her first line. Only a
            // scene without one falls back to the silent speaker (no text; the sticker confirms the default at once).
            // Init from a test swaps in another speaker without restarting anything.
            if (_gary == null) _gary = garySource as IOnboardingSpeaker;
            if (!_initialized) Init(speakerSource as IOnboardingSpeaker ?? new SilentSpeaker(), linda);
        }

        /// <summary>Gives Gary's lines another voice (tests); null keeps them silent.</summary>
        public void InitGary(IOnboardingSpeaker gary)
        {
            _gary = gary;
            if (Active && ShopOpen && Flow.Current == OnboardingStep.BuyApprenticeship) SayGary();
        }

        /// <summary>
        /// Gives the director Linda's voice and Linda herself. The first call starts Night 0's steps (now, or when it
        /// begins); a later call only swaps the speaker and Linda, keeping the step and everything done so far.
        /// </summary>
        public void Init(IOnboardingSpeaker speaker, Transform lindaTransform)
        {
            _speaker = speaker ?? new SilentSpeaker();
            if (lindaTransform != null && lindaTransform != linda)
            {
                // A new Linda takes over where the old one stood (hidden without a banish; she is re-summoned next frame).
                if (linda != null) linda.gameObject.SetActive(false);
                linda = lindaTransform;
                _lindaScale = linda.localScale;
                _lindaAt = Spot.None;
            }
            _initialized = true;
            if (!_begun)
            {
                if (night != null && night.IsOnboardingNight) Begin();
                return;
            }
            // Already running (review fix 2): only the voice changes, never the steps or what was already done (a
            // restart would wait for a grave or a cross that had already opened or broken). The new speaker picks up
            // the line that is up, or the name sticker.
            if (!Active) return;
            if (_askingName) _speaker.AskName(_onName);
            else if (_hasLast) _speaker.Say(_lastLine, Name);
        }

        void Begin()
        {
            if (Flow != null) Flow.StepChanged -= _onStep;
            Flow = new OnboardingFlow();
            Flow.StepChanged += _onStep;
            _begun = true;
            Active = true;
            _nameConfirmed = _linesRead = _graveOpened = _crossBroken = _treeBroken = _bonePicked = _nightEnded = _keenDone = false;
            _grasped = false;
            _verbs = player != null ? player.GetComponent<PlayerVerbs>() : null;
            _graspBase = _verbs != null ? _verbs.GraspCatches : 0;
            _left = -1;
            _hasLast = _askingName = false;
            _countdownStarted = false;
            CountingDown = false;
            _garyLine = 0;
            _garyIn = 0f;
            for (int i = 0; i < _items.Length; i++) { ClearGuided(_items[i]); _items[i].Reset(); }
            _items[Bone].Def = boneLoot;
            _items[Coin].Def = coinLoot;
            _items[BranchA].Def = branchLoot;
            _items[BranchB].Def = branchLoot;
            _items[Spare].Def = branchLoot;
            _grave = null;
            _cross = _tree = null;
            HideMarkers();
            if (night != null) { night.StairsLocked = true; night.ShopLocked = false; }
            // Linda comes in at the stair top (summoned in by MoveLinda).
            _lindaAt = Spot.None;
            if (linda != null) linda.gameObject.SetActive(false);
            Resolve();
            EnterStep(Flow.Current);
        }

        /// <summary>The grave, its cross and the tree, once they exist (the grave is spawned at Night 0's nightfall).</summary>
        void Resolve()
        {
            if (_grave == null && generator != null && generator.Spawned.Count > 0)
            {
                _grave = generator.Spawned[0];
                if (_grave != null) _cross = _grave.GetComponentInChildren<Breakable>(true);
            }
            if (_tree == null && night != null) _tree = night.OnboardingTree;
            if (!_gated && _tree != null) Gate();
        }

        /// <summary>Every yard Breakable but the tutorial tree is not workable during Night 0 (controller ruling).</summary>
        void Gate()
        {
            _gated = true;
            var decor = GameObject.Find("Graveyard/YardCore/Decor");
            if (decor == null) return;
            foreach (var b in decor.GetComponentsInChildren<Breakable>(true))
            {
                if (b == _tree || b.Gated) continue;
                b.Gated = true;
                _gatedList.Add(b);
            }
        }

        void Ungate()
        {
            for (int i = 0; i < _gatedList.Count; i++)
                if (_gatedList[i] != null) _gatedList[i].Gated = false;
            _gatedList.Clear();
        }

        // ───────────────────────────── the frame ─────────────────────────────

        void Update() => Tick(Time.deltaTime);

        /// <summary>One frame (Update; tests call it to check it allocates nothing). Scaled time: paused, nothing moves.</summary>
        public void Tick(float dt)
        {
            if (!_begun && _initialized && night != null && night.IsOnboardingNight) Begin();
            if (!Active) return;
            Resolve();
            TrackDeposits();
            if (!_grasped && _verbs != null && _verbs.GraspCatches > _graspBase) _grasped = true;
            if (night != null && night.IsOnboardingNight && Flow.Current <= OnboardingStep.CleanUp) Recover(dt);
            // A loot or wood step done ahead of its turn is marked done now, so the flow skips it when it comes up
            // (never entered: no line, no teleport); then the current step completes if its condition holds.
            for (var ahead = Flow.Current + 1; ahead <= OnboardingStep.DepositWood; ahead++)
                if (!Flow.IsDone(ahead) && Met(ahead)) Flow.Complete(ahead);
            // The downstairs steps belong to the Day: a night started some other way (a test's BeginNight) ends them, with
            // Your Apprenticeship bought for whatever is held (never a night with the onboarding half done).
            if (Flow.Current >= OnboardingStep.MeetGary && Flow.Current < OnboardingStep.Done && S != null && S.Clock.Phase != NightPhase.Day)
                SkipToDone();
            for (int guard = 0; guard < 16 && Active && Flow.Current != OnboardingStep.Done && Met(Flow.Current); guard++)
                Flow.Complete(Flow.Current);
            PlayQueued(dt);
            TickGary(dt);
            if (_leaving)
            {
                _leaveIn -= dt;
                if (_leaveIn <= 0f) { _leaving = false; _lindaWant = Spot.None; }
            }
            UpdateMarkers();
            UpdateCountdown();
            _keenThisFrame = false;
            MoveLinda();
        }

        void UpdateCountdown()
        {
            bool on = false;
            if (_countdownStarted && S != null)
            {
                var clock = S.Clock;
                if (clock.Phase == NightPhase.Running && !clock.TimerHeld)
                    on = DawnCountdownBeat.Frame(false, clock.Remaining, 0f, out _cdText, out _cdScale, out _cdAlpha);
                else if (clock.Phase == NightPhase.Overtime)
                    on = DawnCountdownBeat.Frame(true, 0f, clock.OvertimeElapsed, out _cdText, out _cdScale, out _cdAlpha);
                if (!on && clock.Phase != NightPhase.Running) _countdownStarted = false; // it has run its course
            }
            CountingDown = on;
            if (!on) return;
            CountdownText = _cdText;
            CountdownScale = _cdScale;
            CountdownAlpha = _cdAlpha;
        }

        int _cdText;
        float _cdScale, _cdAlpha;

        /// <summary>
        /// Where the current objective is (the first marker that is up, at its arrow), for the edge chevron; false when
        /// no marker is up (Linda's lines, Meet Gary) or the onboarding is over.
        /// </summary>
        public bool TryGetObjectiveTarget(out Vector3 point)
        {
            point = default;
            if (!Active) return false;
            for (int i = 0; i < markers.Length; i++)
            {
                var m = markers[i];
                if (m == null || !m.Showing) continue;
                point = m.ArrowPosition;
                return true;
            }
            return false;
        }

        bool Met(OnboardingStep step)
        {
            switch (step)
            {
                case OnboardingStep.Arrival: return _nameConfirmed;
                case OnboardingStep.Terms: return _linesRead;
                case OnboardingStep.WalkOver: return _graveOpened || PlayerNear(_grave != null ? _grave.transform.position : (Vector3?)null, WalkOverReach);
                case OnboardingStep.Dig: return _graveOpened;
                case OnboardingStep.PickUpBone: return _bonePicked || _items[Bone].Deposited;
                case OnboardingStep.DepositBone: return _items[Bone].Deposited;
                // The Grasp's lesson (2026-11-27): any loot caught with it, or the coin already taken (carried or in).
                case OnboardingStep.GraspCoin:
                    return _grasped || _items[Coin].Deposited || (Owns(_items[Coin]) && IsCarried(_items[Coin].Pickup));
                case OnboardingStep.DepositCoin: return _items[Coin].Deposited;
                case OnboardingStep.BreakCross: return _crossBroken;
                case OnboardingStep.BreakTree: return _treeBroken;
                case OnboardingStep.DepositWood: return _items[CrossItem].Deposited && (_items[BranchA].Deposited || _items[BranchB].Deposited);
                case OnboardingStep.Dawn: return S != null && S.Clock.Phase == NightPhase.Overtime;
                case OnboardingStep.CleanUp:
                    return (_left >= 0 && _items[_left].Deposited) || HaulLeft.Count().Nothing;
                case OnboardingStep.ClockOff: return _nightEnded;
                case OnboardingStep.MeetGary: return _linesRead;
                case OnboardingStep.TalkToGary: return ShopOpen || Apprenticeship == null;
                // Bought, and the shop closed again (Linda's farewell comes once you are back at the counter).
                case OnboardingStep.BuyApprenticeship: return !ShopOpen && (Apprenticeship == null || S == null || S.Upgrades.LevelOf(Apprenticeship) > 0);
                case OnboardingStep.Farewell: return _linesRead;
                default: return false;
            }
        }

        bool PlayerNear(Vector3? point, float reach)
        {
            if (player == null || point == null) return false;
            var d = player.transform.position - point.Value;
            d.y = 0f;
            return d.sqrMagnitude <= reach * reach;
        }

        // ───────────────────────────── steps ─────────────────────────────

        void OnStepChanged(OnboardingStep from, OnboardingStep to)
        {
            if (!_fastForward) EnterStep(to);
        }

        void EnterStep(OnboardingStep step)
        {
            Objective = OnboardingLines.Objective(step);
            _leaving = false;
            _linesRead = false;
            _eLines = null;
            _hasQueued = false;
            var lines = OnboardingLines.For(step);
            switch (step)
            {
                case OnboardingStep.Arrival:
                case OnboardingStep.Terms:
                    _lindaWant = Spot.Arrival;
                    break;
                case OnboardingStep.WalkOver:
                case OnboardingStep.Dig:
                    _lindaWant = Spot.Grave;
                    break;
                case OnboardingStep.PickUpBone:
                case OnboardingStep.DepositBone:
                case OnboardingStep.GraspCoin:
                case OnboardingStep.DepositCoin:
                    _lindaWant = Spot.Portal;
                    break;
                case OnboardingStep.BreakCross:
                case OnboardingStep.BreakTree:
                case OnboardingStep.DepositWood:
                    _lindaWant = Spot.Tree;
                    break;
                case OnboardingStep.Dawn:
                    _lindaWant = Spot.Grave;
                    if (S != null && S.Clock.Phase == NightPhase.Running)
                    {
                        S.Clock.StartCountdown(DawnCountdown);
                        _countdownStarted = true;
                        UpdateCountdown();
                    }
                    // "Now watch this." (her second Dawn line comes with the graves going, at Clean up). After "Oh,
                    // keen" said this same frame, it waits its turn.
                    if (lines.Count > 0)
                    {
                        if (_keenThisFrame) Queue(lines[0], HoldFor(OnboardingLines.Keen));
                        else Say(lines[0]);
                    }
                    return;
                case OnboardingStep.CleanUp:
                    _lindaWant = Spot.Grave;
                    ChooseLeftBranch();
                    // The graves have gone: her second Dawn line, then the clean-up line.
                    var dawn = OnboardingLines.For(OnboardingStep.Dawn);
                    if (dawn.Count > 1)
                    {
                        Say(dawn[1]);
                        if (lines.Count > 0) Queue(lines[0], HoldFor(dawn[1]));
                        lines = Array.Empty<DialogueLine>();
                    }
                    break;
                case OnboardingStep.ClockOff:
                    // She teleports away once her line has typed and held (Task 7 ruling), not as it starts.
                    if (lines.Count > 0) { _leaving = true; _leaveIn = HoldFor(lines[0]); }
                    else _lindaWant = Spot.None;
                    if (night != null) night.StairsLocked = false;
                    break;
                case OnboardingStep.MeetGary:
                    _lindaWant = Spot.Counter;
                    // The counter shut while she talks; the stairs shut until she has said goodbye (the Day's stairs line
                    // is hidden meanwhile too: following it would leave the onboarding half done).
                    if (night != null) { night.ShopLocked = true; night.StairsLocked = true; }
                    break;
                case OnboardingStep.TalkToGary:
                    // She stays by the counter; her line comes down so the objective ("Talk to Gary") is what shows.
                    _lindaWant = Spot.Counter;
                    if (_speaker is IOnboardingQuiet quiet) quiet.Hush();
                    _hasLast = false;
                    if (night != null) night.ShopLocked = false;
                    if (S != null && Apprenticeship != null) S.Upgrades.OnlyBuyable = Apprenticeship;
                    break;
                case OnboardingStep.BuyApprenticeship:
                    _lindaWant = Spot.Counter;
                    if (night != null) night.ShopLocked = false;
                    if (S != null && Apprenticeship != null) S.Upgrades.OnlyBuyable = Apprenticeship;
                    _garyLine = 0;
                    if (ShopOpen) SayGary();
                    break;
                case OnboardingStep.Farewell:
                    _lindaWant = Spot.Counter;
                    HushGary();
                    if (S != null) S.Upgrades.OnlyBuyable = null;
                    if (night != null) night.ShopLocked = true;
                    break;
                case OnboardingStep.Done:
                    Finish();
                    return;
            }
            if (lines.Count == 0) return;
            if (lines[0].WaitsForE)
            {
                _eLines = lines;
                _eIndex = 0;
            }
            // E-lines step on with Advance; every other step has one line (Dawn's two are split above), which stays up
            // until the step changes.
            Say(lines[0]);
        }

        void Finish()
        {
            HushGary();
            if (S != null)
            {
                S.Upgrades.OnlyBuyable = null;
                // The official end of the onboarding (owner, 2026-11-22): from here a save is a normal one, the Day before Night 1.
                S.TutorialDone = true;
            }
            Save.RunSaver.Save();
            Objective = null;
            CountingDown = false;
            _countdownStarted = false;
            Active = false;
            _lindaWant = Spot.None;
            MoveLinda();
            HideMarkers();
            for (int i = 0; i < _items.Length; i++) ClearGuided(_items[i]);
            if (night != null) { night.ShopLocked = false; night.StairsLocked = false; }
            Ungate();
        }

        // ───────────────────────────── the shop and Gary ─────────────────────────────

        /// <summary>Your Apprenticeship in the session's content (looked up once), or null.</summary>
        UpgradeDef Apprenticeship
        {
            get
            {
                if (!_apprenticeshipResolved && S != null && S.Config != null)
                {
                    _apprenticeship = S.Config.Apprenticeship;
                    _apprenticeshipResolved = true;
                }
                return _apprenticeship;
            }
        }

        /// <summary>The upgrade tree opened (UpgradeTreeView.Open). Talking to Gary: his lesson starts.</summary>
        public void OnShopOpened()
        {
            ShopOpen = true;
            if (!Active) return;
            if (Flow.Current == OnboardingStep.TalkToGary) Flow.Complete(OnboardingStep.TalkToGary); // enters Buy: Gary speaks
            else if (Flow.Current == OnboardingStep.BuyApprenticeship) SayGary(); // back again: the line he was on
        }

        /// <summary>The upgrade tree closed (UpgradeTreeView.Close): Gary's box goes with it.</summary>
        public void OnShopClosed()
        {
            ShopOpen = false;
            HushGary();
        }

        void SayGary()
        {
            var lines = OnboardingLines.GaryTree;
            if (_garyLine >= lines.Count) _garyLine = lines.Count - 1;
            if (_garyLine < 0) return;
            _garyIn = HoldFor(lines[_garyLine]);
            if (_gary != null) _gary.Say(lines[_garyLine], Name);
        }

        void HushGary()
        {
            if (_gary is IOnboardingQuiet quiet) quiet.Hush();
        }

        /// <summary>Gary's lines one after another while the shop is open (none waits for E: E closes the shop); the last stays.</summary>
        void TickGary(float dt)
        {
            if (!ShopOpen || Flow.Current != OnboardingStep.BuyApprenticeship) return;
            if (_garyLine >= OnboardingLines.GaryTree.Count - 1) return;
            _garyIn -= dt;
            if (_garyIn > 0f) return;
            _garyLine++;
            SayGary();
        }

        /// <summary>Every step to Done at once (a night began before the onboarding's end): Your Apprenticeship bought first.</summary>
        void SkipToDone()
        {
            var app = Apprenticeship;
            if (S != null && app != null && S.Upgrades.LevelOf(app) == 0)
            {
                S.Upgrades.OnlyBuyable = app; // the only way it is sold
                S.Upgrades.TryPurchase(app);
            }
            _fastForward = true;
            for (int guard = 0; guard < 16 && Flow.Current < OnboardingStep.Done; guard++) Flow.Complete(Flow.Current);
            _fastForward = false;
            EnterStep(OnboardingStep.Done);
        }

        /// <summary>E on a line that waits for it: the next line, the name sticker after the nametag line, or the step's end.</summary>
        public void Advance()
        {
            if (!WaitingForE) return;
            var line = _eLines[_eIndex];
            if (line.Id == OnboardingLines.NameStickerAfter)
            {
                _eLines = null; // the sticker is up
                _askingName = true;
                _speaker.AskName(_onName);
                return;
            }
            _eIndex++;
            if (_eIndex < _eLines.Count) Say(_eLines[_eIndex]);
            else { _eLines = null; _linesRead = true; }
        }

        void OnNameConfirmed(string name)
        {
            if (S != null) S.PlayerName = PlayerName.Sanitize(name);
            _askingName = false;
            _nameConfirmed = true;
            // Quitting mid-Night 0 keeps the name: the slot is rewritten now (as a Skip save, see RunSaver.Capture).
            Save.RunSaver.Save();
        }

        void Say(DialogueLine line)
        {
            _lastLine = line;
            _hasLast = true;
            if (_speaker != null) _speaker.Say(line, Name);
        }

        DialogueLine _lastLine;
        bool _hasLast, _askingName;

        static float HoldFor(DialogueLine line) => (line.Text != null ? line.Text.Length : 0) / CharsPerSecond + LineHold;

        void Queue(DialogueLine line, float inSeconds)
        {
            _queued = line;
            _hasQueued = true;
            _queuedIn = inSeconds;
        }

        void PlayQueued(float dt)
        {
            if (!_hasQueued) return;
            _queuedIn -= dt;
            if (_queuedIn > 0f) return;
            _hasQueued = false;
            Say(_queued);
        }

        void OnStairsRefused()
        {
            if (Active && _speaker != null) _speaker.SayOnce(OnboardingLines.NotYet, Name);
        }

        /// <summary>Night 0 is over (the stair foot, or a test's EndNight): every step before Meet Gary is done.</summary>
        void OnNightEnded()
        {
            Ungate();
            if (!Active) return;
            _nightEnded = true;
            if (Flow.Current < OnboardingStep.MeetGary)
            {
                _fastForward = true;
                for (int guard = 0; guard < 16 && Flow.Current < OnboardingStep.MeetGary; guard++) Flow.Complete(Flow.Current);
                _fastForward = false;
                for (int i = 0; i < _items.Length; i++) ClearGuided(_items[i]);
                EnterStep(Flow.Current);
            }
        }

        // ───────────────────────────── the loot ─────────────────────────────

        void OnGraveOpened(Grave g)
        {
            if (!Active || g == null || g != _grave) return;
            _graveOpened = true;
            var home = Ground(g.transform.position);
            TrackNear(Bone, g.transform.position, 3f, LootPickup.Loose, home);
            TrackNear(Coin, g.transform.position, 3f, LootPickup.Loose, home);
        }

        void OnBroke(Breakable b)
        {
            if (!Active || b == null) return;
            if (b == _cross)
            {
                _crossBroken = true;
                _items[CrossItem].Def = b.Drops.Count > 0 ? b.Drops[0] : null;
                TrackNear(CrossItem, b.transform.position, 3f, LootPickup.Flying, default);
            }
            else if (b == _tree)
            {
                _treeBroken = true;
                TrackNear(BranchA, b.transform.position, 3f, LootPickup.Flying, default);
                TrackNear(BranchB, b.transform.position, 3f, LootPickup.Flying, default);
            }
        }

        /// <summary>Takes the untracked pickup of the slot's kind nearest <paramref name="near"/> as the slot's item.</summary>
        void TrackNear(int slot, Vector3 near, float within, IReadOnlyList<LootPickup> from, Vector3 home)
        {
            var t = _items[slot];
            if (t.Def == null || t.Live) return;
            LootPickup best = null;
            float bestD = within * within;
            for (int i = 0; i < from.Count; i++)
            {
                var p = from[i];
                if (p == null || p.Item.Def != t.Def || IsTracked(p)) continue;
                var d = p.transform.position - near;
                d.y = 0f;
                if (d.sqrMagnitude <= bestD) { bestD = d.sqrMagnitude; best = p; }
            }
            if (best == null) return;
            t.Pickup = best;
            t.Live = true;
            t.LostFor = 0f;
            t.Home = home != default ? home : Ground(best.LandingPoint);
        }

        bool IsTracked(LootPickup p)
        {
            for (int i = 0; i < _items.Length; i++)
                if (Owns(_items[i]) && ReferenceEquals(_items[i].Pickup, p)) return true;
            return false;
        }

        Vector3 Ground(Vector3 p)
        {
            float y = _grave != null ? _grave.transform.position.y : 0f;
            return new Vector3(p.x, y + 0.2f, p.z);
        }

        bool IsCarried(LootPickup p)
        {
            if (playerCarry == null || p == null) return false;
            var c = playerCarry.Carried;
            for (int i = 0; i < c.Count; i++) if (ReferenceEquals(c[i], p)) return true;
            return false;
        }

        void OnStackChanged()
        {
            if (!Active) return;
            var bone = _items[Bone];
            if (Owns(bone) && IsCarried(bone.Pickup)) _bonePicked = true;
        }

        /// <summary>A tracked item that went onto the portal's base counts as deposited (latched).</summary>
        void TrackDeposits()
        {
            bool branchesBefore = _items[BranchA].Deposited && _items[BranchB].Deposited;
            for (int i = 0; i < _items.Length; i++)
            {
                var t = _items[i];
                if (!t.Live || t.Deposited || t.Pickup == null) continue;
                // Paid loot goes back to the shared pool and is soon another item (a cross, a branch): the slot lets go
                // of it at once, so nothing it becomes is mistaken for this slot's (review fix 1).
                if (t.Pickup.IsOffered && t.Pickup.Item.Def == t.Def) { ClearGuided(t); t.Deposited = true; t.Pickup = null; }
            }
            // Both branches in before Dawn: Linda drops one of her own, so Clean up always has something to haul.
            if (!_keenDone && !branchesBefore && _items[BranchA].Deposited && _items[BranchB].Deposited &&
                Flow.Current <= OnboardingStep.Dawn && S != null && S.Clock.Phase == NightPhase.Running)
                DropSpare();
        }

        void DropSpare()
        {
            _keenDone = true;
            _keenThisFrame = true;
            Say(OnboardingLines.Keen);
            var spare = _items[Spare];
            if (spare.Def == null) return;
            var from = linda != null && linda.gameObject.activeInHierarchy ? linda.position + Vector3.up * 0.7f + linda.forward * 0.3f // her clipboard (PF_Linda is about 1.3 m tall)
                : (_grave != null ? _grave.transform.position + Vector3.up * 1.5f : Vector3.up);
            var to = SpareSpot();
            spare.Pickup = LootPickup.Spawn(new LootItem(spare.Def), from, to);
            spare.Live = true;
            spare.Deposited = false;
            spare.LostFor = 0f;
            spare.Home = Ground(spare.Pickup.LandingPoint);
        }

        /// <summary>A resting spot near the grave, on the side toward the stairs (the landing nudge keeps it off the pit).</summary>
        Vector3 SpareSpot()
        {
            if (_grave == null) return Ground(player != null ? player.transform.position : Vector3.zero);
            var g = _grave.transform.position;
            return Ground(g + TowardStairs(g) * 2.0f + SideOf(g) * 0.8f);
        }

        void ChooseLeftBranch()
        {
            if (_items[Spare].Live && !_items[Spare].Deposited) _left = Spare;
            else if (_items[BranchA].Live && !_items[BranchA].Deposited) _left = BranchA;
            else if (_items[BranchB].Live && !_items[BranchB].Deposited) _left = BranchB;
            else _left = -1;
        }

        /// <summary>
        /// The no-soft-lock rule: a tracked item not yet deposited that was pooled, reused, thrown more than
        /// <see cref="LostDistance"/> m from its marker or fell below <see cref="LostBelowY"/> comes back at its marker
        /// after <see cref="RespawnAfter"/> s.
        /// </summary>
        void Recover(float dt)
        {
            for (int i = 0; i < _items.Length; i++)
            {
                var t = _items[i];
                if (!t.Live || t.Deposited || t.Def == null) continue;
                if (!IsLost(t)) { t.LostFor = 0f; continue; }
                t.LostFor += dt;
                if (t.LostFor < RespawnAfter) continue;
                Respawn(t);
            }
        }

        bool IsLost(Tracked t)
        {
            var p = t.Pickup;
            if (p == null || !p.gameObject.activeInHierarchy || p.Item.Def != t.Def) return true;
            if (p.IsOffered || IsCarried(p)) return false;
            var pos = p.transform.position;
            if (pos.y < LostBelowY) return true;
            var d = pos - t.Home;
            d.y = 0f;
            return d.sqrMagnitude > LostDistance * LostDistance;
        }

        void Respawn(Tracked t)
        {
            var old = t.Pickup;
            ClearGuided(t);
            // The lost one goes (never two of it in the yard), unless the pool already handed it to something else.
            if (old != null && old.gameObject.activeInHierarchy && old.Item.Def == t.Def && !old.IsOffered && !IsCarried(old))
                LootPickup.Release(old);
            t.Pickup = LootPickup.Spawn(new LootItem(t.Def), t.Home + Vector3.up * 1.2f, t.Home);
            t.LostFor = 0f;
        }

        /// <summary>The slot still holds its own item (tracked, not yet paid, and the object has not been reused for other loot).</summary>
        static bool Owns(Tracked t) => t.Live && !t.Deposited && t.Pickup != null && t.Pickup.Item.Def == t.Def;

        static void ClearGuided(Tracked t)
        {
            if (t.Pickup != null && t.Pickup.Item.Def == t.Def && t.Pickup.Guided) t.Pickup.Guided = false;
        }

        // ───────────────────────────── markers ─────────────────────────────

        const float LootArrow = 0.75f, GraveArrow = 1.5f, TreeArrow = 3.3f, LindaArrow = 2.5f, PortalArrow = 1.7f, StairsArrow = 1.4f;

        void HideMarkers()
        {
            for (int i = 0; i < markers.Length; i++) if (markers[i] != null) markers[i].Hide();
        }

        void UpdateMarkers()
        {
            int used = 0;
            for (int i = 0; i < _items.Length; i++) _wantGuided[i] = false;
            switch (Flow.Current)
            {
                case OnboardingStep.WalkOver:
                    if (linda != null && linda.gameObject.activeInHierarchy) used = Mark(used, linda, LindaArrow);
                    else if (_grave != null) used = Mark(used, _grave.transform, GraveArrow);
                    break;
                case OnboardingStep.Dig:
                    if (_grave != null) used = Mark(used, _grave.transform, GraveArrow);
                    break;
                case OnboardingStep.PickUpBone:
                case OnboardingStep.DepositBone:
                    used = MarkItem(used, Bone);
                    break;
                case OnboardingStep.GraspCoin:
                case OnboardingStep.DepositCoin:
                    used = MarkItem(used, Coin);
                    break;
                case OnboardingStep.BreakCross:
                    if (_cross != null && !_crossBroken) used = Mark(used, _cross.transform, GraveArrow);
                    break;
                case OnboardingStep.BreakTree:
                    if (_tree != null && !_treeBroken) used = Mark(used, _tree.transform, TreeArrow);
                    break;
                case OnboardingStep.DepositWood:
                    used = MarkItem(used, CrossItem);
                    used = MarkItem(used, !_items[BranchA].Deposited ? BranchA : BranchB);
                    break;
                case OnboardingStep.CleanUp:
                    if (_left >= 0) used = MarkItem(used, _left);
                    break;
                case OnboardingStep.ClockOff:
                    if (stairsSpot != null) used = Mark(used, stairsSpot, StairsArrow);
                    break;
            }
            for (int i = used; i < markers.Length; i++) if (markers[i] != null) markers[i].Hide();
            for (int i = 0; i < _items.Length; i++)
            {
                var p = _items[i].Pickup;
                if (Owns(_items[i]) && p.Guided != _wantGuided[i]) p.Guided = _wantGuided[i];
            }
        }

        readonly bool[] _wantGuided = new bool[6];

        int Mark(int used, Transform target, float height)
        {
            if (used >= markers.Length || markers[used] == null) return used;
            markers[used].Show(target, height);
            return used + 1;
        }

        int MarkAt(int used, Vector3 point, float height)
        {
            if (used >= markers.Length || markers[used] == null) return used;
            markers[used].ShowAt(point, height);
            return used + 1;
        }

        /// <summary>The item while it lies about (with the Focus cue), the portal's base while it is carried; nothing once in.</summary>
        int MarkItem(int used, int slot)
        {
            var t = _items[slot];
            if (!Owns(t)) return used;
            if (IsCarried(t.Pickup))
            {
                // Two carried items share one arrow over the base.
                for (int i = 0; i < used; i++)
                    if (markers[i] != null && markers[i].Target == null && Portal.Active != null && markers[i].Anchor == Portal.Active.BaseCentre) return used;
                return Portal.Active != null ? MarkAt(used, Portal.Active.BaseCentre, PortalArrow) : used;
            }
            if (!t.Pickup.gameObject.activeInHierarchy) return used;
            _wantGuided[slot] = true;
            return Mark(used, t.Pickup.transform, LootArrow);
        }

        // ───────────────────────────── Linda ─────────────────────────────

        Vector3 TowardStairs(Vector3 from)
        {
            var to = (stairsSpot != null ? stairsSpot.position : from + Vector3.back) - from;
            to.y = 0f;
            return to.sqrMagnitude > 1e-4f ? to.normalized : Vector3.back;
        }

        static Vector3 SideOf(Vector3 _) => Vector3.right;

        bool SpotPose(Spot spot, out Vector3 pos, out Quaternion rot)
        {
            pos = default;
            rot = Quaternion.identity;
            Transform fixedSpot = spot switch { Spot.Arrival => arrivalSpot, Spot.Portal => portalSpot, Spot.Counter => counterSpot, _ => null };
            if (fixedSpot != null)
            {
                pos = fixedSpot.position;
                rot = fixedSpot.rotation;
                return true;
            }
            Vector3 anchor;
            float off;
            if (spot == Spot.Grave && _grave != null) { anchor = _grave.transform.position; off = 2.4f; }
            else if (spot == Spot.Tree && _tree != null) { anchor = _tree.transform.position; off = _tree.Radius + 1.6f; }
            else return false;
            // Beside it on the side the player comes from (the stairs), turned a little aside so she does not block it.
            var toward = Quaternion.Euler(0f, 35f, 0f) * TowardStairs(anchor);
            pos = new Vector3(anchor.x, anchor.y, anchor.z) + toward * off;
            var face = (player != null ? player.transform.position : anchor) - pos;
            face.y = 0f;
            rot = Quaternion.LookRotation(face.sqrMagnitude > 1e-4f ? face.normalized : -toward);
            return true;
        }

        /// <summary>Linda's teleport to the wanted spot, once a frame at most: the old Linda banishes, the new one appears.</summary>
        void MoveLinda()
        {
            if (linda == null || _lindaWant == _lindaAt) return;
            Vector3 pos = default;
            Quaternion rot = default;
            if (_lindaWant != Spot.None && !SpotPose(_lindaWant, out pos, out rot)) return; // its anchor isn't there yet
            bool shown = linda.gameObject.activeSelf && _lindaAt != Spot.None;
            if (shown && summonMaterial != null)
            {
                var ghost = Instantiate(linda.gameObject, linda.position, linda.rotation, linda.parent);
                StripSummons(ghost);
                ghost.transform.localScale = _lindaScale;
                // Task 8: the copy waves goodbye, then goes (the model's Linda component; a bare transform just goes).
                float lead = 0f;
                if (ghost.TryGetComponent(out LindaModel waver)) { waver.WaveGoodbye(); lead = LindaModel.WaveLead; }
                GraveSummon.Banish(ghost, summonMaterial, lead);
            }
            _lindaAt = _lindaWant;
            if (_lindaWant == Spot.None)
            {
                linda.gameObject.SetActive(false);
                return;
            }
            linda.gameObject.SetActive(true);
            StripSummons(linda.gameObject);
            linda.localScale = _lindaScale;
            linda.SetPositionAndRotation(pos, rot);
            if (summonMaterial != null) GraveSummon.Appear(linda.gameObject, summonMaterial, shown ? 0.25f : 0.05f);
        }

        static void StripSummons(GameObject go)
        {
            var old = go.GetComponents<GraveSummon>();
            for (int i = 0; i < old.Length; i++) DestroyImmediate(old[i]);
        }

        /// <summary>A scene without LindaDialogue: no text, lines that wait for E wait for E, and the name is the default.</summary>
        sealed class SilentSpeaker : IOnboardingSpeaker
        {
            DialogueLine _line;
            public void Say(DialogueLine line, string name) => _line = line;
            public void SayOnce(DialogueLine line, string name) { }
            public bool WaitingForE => _line.Id != null && _line.WaitsForE;
            public void AskName(Action<string> onConfirmed)
            {
                _line = default;
                onConfirmed?.Invoke(""); // blank: the default name
            }
        }
    }
}
