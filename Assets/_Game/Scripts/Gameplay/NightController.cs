using System;
using System.Collections;
using System.Collections.Generic;
using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Onboarding;
using GraveyardShift.Core.Orders;
using GraveyardShift.Core.Powers;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Minions;
using GraveyardShift.Gameplay.Player;
using UnityEngine;

namespace GraveyardShift.Gameplay
{
    public readonly struct NightReport
    {
        public readonly int Night;
        public readonly ResourceSet Earned;
        public readonly int GravesOpened;
        public readonly int ItemsDeposited;
        /// <summary>What the player still had in their own arms when they walked down the stairs (lost).</summary>
        public readonly int ItemsLost;
        /// <summary>
        /// Left in the yard at dawn (post-playtest fix, 2026-11-21): loose loot off the portal's base (and not on an
        /// accepting hearth), loot still in the air, and whatever minions were still carrying. None of it is paid.
        /// </summary>
        public readonly int ItemsLeft;
        /// <summary>What <see cref="ItemsLeft"/> would have paid at the portal (LootValue at tonight's stats).</summary>
        public readonly ResourceSet LeftValue;
        /// <summary>
        /// Loose loot the Night Watchman's Ledger kept for the next night (overtime redesign, 2026-11-21). Not lost, and
        /// not in <see cref="ItemsLeft"/>.
        /// </summary>
        public readonly int ItemsKept;
        /// <summary>Coffins shipped tonight (Coffin Contract): crates counted as they leave the bench.</summary>
        public readonly int CoffinsShipped;
        /// <summary>Coffins in crates left in the yard at dawn (never shipped; a crate is worth nothing, so the paper names them).</summary>
        public readonly int CoffinsLeft;

        /// <summary>Tonight's shift order was met (its Power bonus paid, a promotion mark earned). False with no order.</summary>
        public readonly bool OrderMet;
        /// <summary>The Power paid for the order (0 if missed or none).</summary>
        public readonly double OrderPayout;
        /// <summary>Tonight's order lines as they stood at clock-off (a copy); null when there was no order (Nights 0 and 1).</summary>
        public readonly OrderLine[] OrderLines;

        /// <summary>
        /// Minions raised tonight, counted as each one rose, by type in <see cref="MinionTypes.Order"/> order (a copy); null when
        /// none were counted. A minion that sank away mid-night still counts: this is the paper's staff.
        /// </summary>
        public readonly int[] RaisedByType;

        /// <summary>How many minions of <paramref name="role"/> were raised tonight.</summary>
        public int Raised(MinionRole role)
        {
            int at = System.Array.IndexOf(MinionTypes.Order, role);
            return RaisedByType != null && at >= 0 && at < RaisedByType.Length ? RaisedByType[at] : 0;
        }

        /// <summary>Every minion raised tonight.</summary>
        public int RaisedTotal
        {
            get
            {
                int n = 0;
                if (RaisedByType != null) for (int i = 0; i < RaisedByType.Length; i++) n += RaisedByType[i];
                return n;
            }
        }

        public NightReport(int night, ResourceSet earned, int graves, int deposited, int lost, int left = 0, ResourceSet leftValue = default,
            int kept = 0, int coffinsShipped = 0, int coffinsLeft = 0, bool orderMet = false, double orderPayout = 0, OrderLine[] orderLines = null,
            int[] raisedByType = null)
        {
            RaisedByType = raisedByType;
            OrderMet = orderMet;
            OrderPayout = orderPayout;
            OrderLines = orderLines;
            CoffinsShipped = coffinsShipped;
            CoffinsLeft = coffinsLeft;
            Night = night;
            Earned = earned;
            GravesOpened = graves;
            ItemsDeposited = deposited;
            ItemsLost = lost;
            ItemsLeft = left;
            LeftValue = leftValue;
            ItemsKept = kept;
        }
    }

    /// <summary>
    /// Drives the NightClock from where the player walks:
    /// day in the workshop under the crypt (shop open) → up the stairs starts the night → the timer
    /// runs out and the graves sink away (overtime: loose loot can still be hauled) → back down the
    /// stairs ends the night and shows the report → day again.
    /// The UI calls <see cref="ContinueToDay"/>; everything else advances from the stair zones.
    /// </summary>
    public sealed class NightController : MonoBehaviour
    {
        [SerializeField] GraveyardGenerator generator;
        [SerializeField] MinionSpawner minions;
        [SerializeField] FirstPersonMotor player;
        [Tooltip("Where the player starts the game: in the workshop.")]
        [SerializeField] Transform playerSpawn;
        [Tooltip("Top of the crypt stairs. Walking in during the day starts the night.")]
        [SerializeField] Zone surfaceZone;
        [Tooltip("Bottom of the crypt stairs. Walking in at night ends it.")]
        [SerializeField] Zone workshopZone;
        [Tooltip("In front of the Necromancer's counter. The shop opens from here during the day.")]
        [SerializeField] Zone shopZone;

        [Header("The mailman")]
        [Tooltip("Summoned in the middle of the workshop after every shift with the newsletter. Without one, the report just opens.")]
        [SerializeField] Mailman mailmanPrefab;
        [SerializeField] Transform mailmanSpot;
        [Tooltip("The Necromancer's green magic for his arrival and exit (the graves' summon material).")]
        [SerializeField] Material summonMaterial;

        [Header("Lights")]
        [Tooltip("Only on while the player is underground (keeps the WebGL realtime light count down).")]
        [SerializeField] Light[] workshopLights = Array.Empty<Light>();
        [Tooltip("Only on while the player is above ground (the portal).")]
        [SerializeField] Light[] surfaceLights = Array.Empty<Light>();
        [Tooltip("The player counts as underground below this height.")]
        [SerializeField] float undergroundBelowY = BreakroomBelowY;
        [SerializeField] bool autoStart = true;

        [Header("Night 0 (the onboarding)")]
        [Tooltip("Top of the crypt stairs: where Night 0 starts, facing the portal.")]
        [SerializeField] Transform stairTop;
        [Tooltip("The invisible wall over the stairwell's mouth (off by default; StairsLocked switches it). Outside the baked yard root and Decor.")]
        [SerializeField] BoxCollider stairWall;
        [Tooltip("Night 0's one grave (Grave_Shallow).")]
        [SerializeField] GraveTypeDef onboardingGraveType;
        [Tooltip("What it holds, laid as is (a Bone and a coin): nothing is rolled.")]
        [SerializeField] LootDef[] onboardingLoot = Array.Empty<LootDef>();

        /// <summary>Night 0 is under way: from <see cref="BeginOnboardingNight"/> until its <see cref="EndNight"/>.</summary>
        public bool IsOnboardingNight { get; private set; }
        /// <summary>The yard sapling nearest the onboarding grave (resolved once at Start on an onboarding run; null otherwise).</summary>
        public Breakable OnboardingTree { get; private set; }
        /// <summary>Night 0 has ended (straight to the Day: no report, no mailman).</summary>
        public event Action OnboardingNightEnded;
        /// <summary>The player walked into the locked stairs (at most once every <see cref="StairsRefusedCooldown"/> s).</summary>
        public event Action StairsRefused;

        const float StairsRefusedReach = 0.6f, StairsRefusedCooldown = 4f;
        bool _stairsLocked;
        float _lastRefusedAt = float.NegativeInfinity;

        /// <summary>An onboarding run whose onboarding is not over yet (Night 0, then the shop steps downstairs; only then can the stairs be locked).</summary>
        static bool OnboardingOpen => S != null && S.Onboarding && !S.TutorialDone;

        /// <summary>
        /// The director's stair lock (Night 0 until the Clock off step, and again downstairs from Meet Gary until Linda's
        /// farewell): switches the invisible wall at the stair top on; the stair foot no longer ends the night and the
        /// top step starts none. Always false outside an unfinished onboarding.
        /// </summary>
        public bool StairsLocked
        {
            get => _stairsLocked;
            set
            {
                _stairsLocked = value && OnboardingOpen;
                if (stairWall != null) stairWall.enabled = _stairsLocked;
            }
        }

        public NightReport LastReport { get; private set; }
        /// <summary>Tonight's "Daily Grind" newsletter (the shift report and messages from the Necromancer and HR).</summary>
        public NewsletterIssue LastIssue { get; private set; }
        public event Action<NightReport> ReportReady;
        /// <summary>The newsletter is open on screen (input is gated while it is).</summary>
        public bool ReportOpen { get; private set; }
        /// <summary>After the shift, the mailman is waiting and the player is close enough to take the report.</summary>
        public bool CanTakeReport => S != null && S.Clock.Phase == NightPhase.Report && !ReportOpen &&
                                     _mailman != null && player != null && _mailman.InReach(player.transform.position);
        public bool MailmanWaiting => S != null && S.Clock.Phase == NightPhase.Report && !ReportOpen && _mailman != null;

        /// <summary>The player is at the Necromancer's counter during the day.</summary>
        public bool CanShop => S != null && S.Clock.Phase == NightPhase.Day && !ShopLocked && InZone(shopZone);
        /// <summary>The onboarding director keeps the counter shut while Linda talks downstairs (Meet Gary, her farewell).</summary>
        public bool ShopLocked { get; set; }
        /// <summary>The player's own carry stack (what "dropped on the stairs" counts).</summary>
        public CarryStack PlayerStack => player != null ? player.GetComponentInChildren<CarryStack>() : null;
        /// <summary>Below this height is the breakroom and its stairs (its floor is at -6; the Production Yard's open floor is at -2).</summary>
        public const float BreakroomBelowY = -2.5f;
        public bool PlayerUnderground => player != null && player.transform.position.y < undergroundBelowY;
        PlayerVerbs _playerVerbs;
        /// <summary>The player's verbs (their stamina is refilled at nightfall), looked up once.</summary>
        PlayerVerbs PlayerVerbs => _playerVerbs != null ? _playerVerbs : player != null ? _playerVerbs = player.GetComponent<PlayerVerbs>() : null;

        int _gravesOpened, _itemsDeposited, _treesFelled;
        int _hiredTypes;          // bit 1 << (int)role = the paper has welcomed that minion type (its node was bought before the last report)
        readonly int[] _raisedTonight = new int[MinionTypes.Order.Length]; // minions raised tonight, by type, counted as each rises
        int _coffinsShipped;      // tonight (Coffin Contract), counted from GameSession.CoffinsShipped
        bool _benchAnnounced;     // the Necromancer has already announced the bulk order
        int _lastTip = -1; // last night's Tip of the Night, so it is not repeated
        bool? _lightsUnderground;
        Mailman _mailman;

        static GameSession S => GameSession.Current;

        void OnEnable()
        {
            Grave.Opened += OnGraveOpened;
            Portal.Deposited += OnDeposited;
            Breakable.Broke += OnBroke;
            GameSession.CoffinsShipped += OnCoffinsShipped;
            if (minions != null) minions.Raised += OnRaised;
        }

        void OnDisable()
        {
            if (minions != null) minions.Raised -= OnRaised;
            Grave.Opened -= OnGraveOpened;
            Portal.Deposited -= OnDeposited;
            Breakable.Broke -= OnBroke;
            GameSession.CoffinsShipped -= OnCoffinsShipped;
            if (S != null && S.Clock != null) S.Clock.PhaseChanged -= OnPhaseChanged;
        }

        void Start()
        {
            var s = S;
            if (s == null || s.Clock == null) return;
            s.Clock.PhaseChanged += OnPhaseChanged;
            // A scene reloaded inside one Play session (PlayMode tests) would otherwise keep the last phase's cue strength
            // until the next phase change (final review, Minor 5).
            LootCue.SetPhase(s.Clock.Phase);
            if (autoStart)
            {
                if (player != null && playerSpawn != null) player.Teleport(playerSpawn.position, playerSpawn.rotation);
                generator.Clear();
                s.Clock.EnterDay();
            }
            // Continue: the scene's part of the saved run, in the Day, before the player's first move. A continued run
            // starts in the workshop in the Day: no mailman, no paper (they only come with EndNight).
            var restore = s.TakePendingScene();
            if (restore != null) Save.RunSaver.ApplyScene(restore);
            // A new shift is saved at once: night 1 next, in the Day (an onboarding run's reads as a Skip save).
            if (s.TakeSaveOnStart()) Save.RunSaver.Save();
            // Night 0: a New Shift that asked for the onboarding starts at the stair top, facing the portal, with the
            // tutorial night already falling.
            if (OnboardingOpen && s.Clock.Phase == NightPhase.Day)
            {
                OnboardingTree = FindOnboardingTree(s);
                if (player != null && stairTop != null)
                    player.Teleport(stairTop.position + Vector3.up * 0.05f, Quaternion.LookRotation(Vector3.forward));
                BeginOnboardingNight();
            }
        }

        /// <summary>The yard sapling (two Dead Branches, still standing) nearest the onboarding grave's plot.</summary>
        Breakable FindOnboardingTree(GameSession s)
        {
            if (generator == null) return null;
            var plots = generator.YardPlots;
            if (GraveyardGenerator.OnboardingPlot >= plots.Count) return null;
            var plot = plots[GraveyardGenerator.OnboardingPlot];
            var decor = GameObject.Find("Graveyard/YardCore/Decor");
            if (decor == null) return null;
            Breakable best = null;
            float bestD = float.PositiveInfinity;
            foreach (var b in decor.GetComponentsInChildren<Breakable>())
            {
                if (b.Broken || b.Kind != WorkKind.Wood || b.Drops == null || b.Drops.Count != 2) continue;
                var d = b.transform.position - plot;
                d.y = 0f;
                if (d.sqrMagnitude < bestD) { bestD = d.sqrMagnitude; best = b; }
            }
            return best;
        }

        /// <summary>Last night's Tip of the Night index (-1 = none yet), for the save.</summary>
        public int LastTip => _lastTip;
        /// <summary>
        /// The minion types the paper has welcomed so far, a bit mask keyed on the role (bit <c>1 &lt;&lt; (int)MinionRole</c>), for
        /// the save (<c>SaveData.hiredTypes</c>).
        /// </summary>
        public int HiredTypes => _hiredTypes;
        /// <summary>The bulk-order message has been printed (saved: it decides which rng draws the next paper makes).</summary>
        public bool BenchAnnounced => _benchAnnounced;

        /// <summary>Continue: what the newsletter remembers from the last night.</summary>
        public void RestoreMemory(int lastTip, int hiredTypes, bool benchAnnounced = false)
        {
            _lastTip = lastTip;
            _hiredTypes = hiredTypes;
            _benchAnnounced = benchAnnounced;
        }

        void Update()
        {
            var s = S;
            if (s == null || s.Clock == null) return;
            // The orientation hold first (the stair top's 3-2-1), then the timer with whatever is left of the frame.
            s.Clock.Advance(Time.deltaTime);
            CheckStarted(s);
            // Mana regenerates while the night runs (the timer and overtime). Whenever it is not a night (the Day, the
            // Report) the pool is held full, so a ManaMax bought at the counter shows full at once (spec: refills to
            // full whenever you are not in a night). Nightfall (Generate) leaves it alone: it refills at its end.
            var phase = s.Clock.Phase;
            if (phase == NightPhase.Running || phase == NightPhase.Overtime)
                s.Mana.Tick(Time.deltaTime, s.Stats.Get(StatId.ManaRegen));
            else if (phase != NightPhase.Generate)
                s.Mana.Refill();

            // The director's stair lock holds by day too (the onboarding's shop steps): the top step starts no night.
            if (s.Clock.Phase == NightPhase.Day && !_stairsLocked && InZone(surfaceZone)) BeginNight();
            else if ((s.Clock.Phase == NightPhase.Running || s.Clock.Phase == NightPhase.Overtime) && !_stairsLocked && InZone(workshopZone)) EndNight();
            if (_stairsLocked) CheckStairsRefused();

            UpdateLights();
        }

        static readonly Unity.Profiling.ProfilerMarker s_generateMarker = new("GS.BeginNight.Generate"), s_minionsMarker = new("GS.BeginNight.Minions"), s_restoreMarker = new("GS.BeginNight.RestoreKept"), s_clockMarker = new("GS.BeginNight.Clock");

        /// <summary>Kept loot resettled per frame at nightfall, at most this long (then the rest next frame).</summary>
        const double ResettleBudgetMs = 4.0;
        /// <summary>Minions spawned per frame at nightfall.</summary>
        const int MinionsPerFrame = 6;

        bool _nightReady;
        bool _awaitingStart, _orientedTonight;

        /// <summary>
        /// The orientation countdown at the top of the stairs (owner's playtest, 2026-11-27: "a short timer when you come
        /// up the stairs before the night starts so you can orient yourself a bit"): once nightfall is ready the whole
        /// night is held this long (<see cref="NightClock.Orienting"/>: the timer, the minions, the smelter and the
        /// player's work wait) while a big centre 3-2-1 and "GO" play (<see cref="OrientationFrame"/>, drawn by
        /// <c>DawnCountdownView</c>). Not skippable. Night 0 has none (its timer is held by the onboarding instead).
        /// </summary>
        public const float DefaultOrientationSeconds = 3f;

        /// <summary>
        /// The hold the next nightfall uses: <see cref="DefaultOrientationSeconds"/> in the game. A test hook: the PlayMode
        /// tests set it to 0 for the whole run (<c>Tests/PlayMode/OrientationOff</c>), and the tests that are about it set
        /// it back. Reset on entering Play mode, so the editor never keeps a test's value.
        /// </summary>
        public static float OrientationSeconds = DefaultOrientationSeconds;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOrientation() => OrientationSeconds = DefaultOrientationSeconds;

        /// <summary>Fired once a night when the night really starts: the orientation is over and the timer runs (at once after <see cref="NightReady"/> with no orientation).</summary>
        public event Action NightStarted;

        /// <summary>The night is ready and past its orientation hold: the timer runs and the minions work.</summary>
        public bool IsNightStarted => IsNightReady && !_awaitingStart;

        /// <summary>For tests and tools: yields until the night has fallen and its orientation is over.</summary>
        public IEnumerator UntilNightStarted(float timeoutSeconds = 30f)
        {
            float deadline = Time.realtimeSinceStartup + timeoutSeconds;
            while (!IsNightStarted)
            {
                if (Time.realtimeSinceStartup > deadline)
                    throw new TimeoutException($"The night had not started after {timeoutSeconds} s (clock phase {S?.Clock?.Phase}, orienting {S?.Clock?.Orienting})");
                yield return null;
            }
        }

        /// <summary>
        /// The big centre countdown for this frame: while the orientation runs, 3-2-1; then "GO" as the timer starts
        /// (<see cref="DawnCountdownBeat.Orientation"/>; text is an index into <see cref="DawnCountdownBeat.Texts"/>).
        /// False when there is nothing to show. Allocates nothing.
        /// </summary>
        public bool OrientationFrame(out int text, out float scale, out float alpha)
        {
            text = DawnCountdownBeat.Go;
            scale = 1f;
            alpha = 0f;
            var s = S;
            if (!_orientedTonight || !_nightReady || s == null || s.Clock == null || s.Clock.Phase != NightPhase.Running) return false;
            float sinceGo = s.Clock.Orienting ? 0f : s.Clock.Duration - s.Clock.Remaining;
            return DawnCountdownBeat.Orientation(s.Clock.OrientRemaining, sinceGo, out text, out scale, out alpha);
        }

        void CheckStarted(GameSession s)
        {
            if (!_awaitingStart || !_nightReady || s.Clock.Orienting) return;
            _awaitingStart = false;
            // Full stamina as the timer starts (review fix, 2026-11-27: sprinting through the 3 s hold spent it first).
            var verbs = PlayerVerbs;
            if (verbs != null) verbs.Stamina.Refill();
            NightStarted?.Invoke();
        }

        /// <summary>
        /// Nightfall is over: graves and nodes placed and summoning, the NavMesh baked, kept loot back, minions up and
        /// the clock Running. False from <see cref="BeginNight"/> until then (the clock sits in Generate meanwhile).
        /// </summary>
        public bool IsNightReady => _nightReady && S != null && S.Clock != null && S.Clock.IsNight;

        /// <summary>Fired once a night when <see cref="IsNightReady"/> turns true.</summary>
        public event Action NightReady;

        /// <summary>For tests and tools: yields until the night has finished falling.</summary>
        public IEnumerator UntilNightReady(float timeoutSeconds = 30f)
        {
            // Fix round 1 (I-4): real time, so a stuck nightfall fails a test clearly instead of hanging it.
            float deadline = Time.realtimeSinceStartup + timeoutSeconds;
            while (!IsNightReady)
            {
                if (Time.realtimeSinceStartup > deadline)
                    throw new TimeoutException($"Nightfall was not ready after {timeoutSeconds} s (clock phase {S?.Clock?.Phase})");
                yield return null;
            }
        }

        /// <summary>
        /// Starts the night. Nightfall is spread over frames (Task 4, the 60 fps floor: done at once it was one ~47 ms
        /// frame in the late game), in the old order: graves and nodes (<see cref="GraveyardGenerator.GenerateOverFrames"/>:
        /// the yard, then a district a frame, then the bake and every summon), then the Ledger's kept loot (resettled
        /// while still hidden, a few milliseconds a frame, then shown all at once), then the minions (a few a frame, only
        /// once the NavMesh is ready). The night timer does not run meanwhile: the clock stays in Generate and starts
        /// Running when all of it is done (<see cref="IsNightReady"/>, <see cref="NightReady"/>); at 60 fps that is about
        /// a third of a second after the top step. The summons themselves play exactly as before.
        /// </summary>
        public void BeginNight()
        {
            var s = S;
            using (s_clockMarker.Auto())
            {
                s.Clock.BeginNight(s.Stats.Get(StatId.NightLength));
                s.BeginNightRng(s.Clock.NightIndex);
                s.Wallet.BeginNight();
            }
            _gravesOpened = 0;
            _itemsDeposited = 0;
            _treesFelled = 0;
            _coffinsShipped = 0;
            System.Array.Clear(_raisedTonight, 0, _raisedTonight.Length);
            _nightReady = false;
            _awaitingStart = false;
            _orientedTonight = false;
            LootLanding.EndBatch(); // fix round 1 (M-6): a batch left open by a stopped nightfall never leaks into this one
            StartCoroutine(Nightfall(s));
        }

        IEnumerator Nightfall(GameSession s)
        {
            var gen = generator.GenerateOverFrames(s.Config, s.Stats, s.NightRng);
            while (true)
            {
                bool more;
                using (s_generateMarker.Auto()) more = gen.MoveNext();
                if (!more) break;
                yield return null;
            }
            // The Ledger's loot is back where it lay (after the graves and nodes are placed and the NavMesh baked, so a
            // new grave or trunk over its spot moves it aside).
            var restore = RestoreKeptLootOverFrames();
            while (true)
            {
                bool more;
                using (s_restoreMarker.Auto()) more = restore.MoveNext();
                if (!more) break;
                yield return null;
            }
            if (minions != null)
            {
                var spawn = minions.RespawnOverFrames(s.NightRng.Minions, MinionsPerFrame);
                while (true)
                {
                    bool more;
                    using (s_minionsMarker.Auto()) more = spawn.MoveNext();
                    if (!more) break;
                    yield return null;
                }
            }
            // Every night starts with full stamina (spec 2026-11-21-stamina-design), as the timer starts.
            var verbs = PlayerVerbs;
            if (verbs != null) verbs.Stamina.Refill();
            s.Mana.Refill(); // a full pool at nightfall
            float orient = Mathf.Max(0f, OrientationSeconds);
            using (s_clockMarker.Auto()) s.Clock.StartRunning(orient);
            _orientedTonight = orient > 0f;
            _awaitingStart = true;
            _nightReady = true;
            NightReady?.Invoke();
            CheckStarted(s);
        }

        /// <summary>
        /// Staged: every kept item resettled while hidden (out of <see cref="LootPickup.Loose"/>, but counted as loose
        /// by the landing checks, as when they were all put back first), <see cref="ResettleBudgetMs"/> a frame, then
        /// all shown at once. Same spots as <see cref="RestoreKeptLoot"/>.
        /// </summary>
        IEnumerator RestoreKeptLootOverFrames()
        {
            if (LootPickup.Kept.Count == 0) yield break;
            var graves = generator != null ? generator.Spawned : null;
            var nodes = generator != null ? generator.SpawnedNodes : null;
            var kept = new List<LootPickup>(LootPickup.Kept);
            LootLanding.BeginBatch(graves, nodes, kept);
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                foreach (var p in kept)
                {
                    if (p == null) continue;
                    LootPickup.MoveKept(p, LootLanding.Resettle(p.transform.position, p, graves, nodes));
                    if (sw.Elapsed.TotalMilliseconds >= ResettleBudgetMs) { yield return null; sw.Restart(); }
                }
            }
            finally { LootLanding.EndBatch(); }
            LootPickup.FinishRestoreKept();
        }

        /// <summary>
        /// Night 0 (intro/onboarding): an uncounted night (the clock's night index stays, so the next is Night 1) with the
        /// timer held, on night 0's RNG streams (Night 1 derives its own from index 1, as a skipped run does), one fixed
        /// shallow grave with fixed loot and no minions. Staged like a nightfall: <see cref="IsNightReady"/> and
        /// <see cref="NightReady"/> as for any night. Only in the Day.
        /// </summary>
        public void BeginOnboardingNight()
        {
            var s = S;
            if (s == null || s.Clock == null || s.Clock.Phase != NightPhase.Day)
                throw new InvalidOperationException($"BeginOnboardingNight needs the Day (clock phase {s?.Clock?.Phase})");
            using (s_clockMarker.Auto())
            {
                s.Clock.BeginNight(s.Stats.Get(StatId.NightLength), counts: false);
                s.Clock.TimerHeld = true;
                s.BeginNightRng(0);
                s.Wallet.BeginNight();
            }
            _gravesOpened = 0;
            _itemsDeposited = 0;
            _treesFelled = 0;
            _coffinsShipped = 0;
            System.Array.Clear(_raisedTonight, 0, _raisedTonight.Length);
            _nightReady = false;
            _awaitingStart = false;
            _orientedTonight = false;
            IsOnboardingNight = true;
            LootLanding.EndBatch();
            StartCoroutine(OnboardingNightfall(s));
        }

        IEnumerator OnboardingNightfall(GameSession s)
        {
            using (s_generateMarker.Auto())
                generator.SpawnOnboardingGrave(onboardingGraveType, GraveyardGenerator.OnboardingPlot, onboardingLoot);
            yield return null;
            var verbs = PlayerVerbs;
            if (verbs != null) verbs.Stamina.Refill();
            s.Mana.Refill();
            using (s_clockMarker.Auto()) s.Clock.StartRunning(); // Night 0 has no orientation hold (TimerHeld instead)
            _orientedTonight = false;
            _awaitingStart = true;
            _nightReady = true;
            NightReady?.Invoke();
            CheckStarted(s);
        }

        /// <summary>Night 0's clock-off: no report, no newsletter, no mailman; the wallet is kept (it buys Your Apprenticeship) and the run saved.</summary>
        void EndOnboardingNight(GameSession s)
        {
            if (Portal.Active != null) Portal.Active.FlushOffered();
            Carts.CartStop.SettleAll();
            EndStationsNight();
            var carriers = CarryStack.All;
            for (int i = carriers.Count - 1; i >= 0; i--) carriers[i].DropAll();
            if (minions != null) minions.DespawnAll();
            generator.Clear();

            s.Clock.EndNight();
            s.Clock.EnterDay();
            IsOnboardingNight = false;
            // Night 0's haul stays in the wallet (owner, 2026-11-22): downstairs it buys Your Apprenticeship, whose price is
            // exactly what is held, so the onboarding still ends at zero. The onboarding is not over until then
            // (TutorialDone is set by the director once Linda has said goodbye), so the save below is a Skip save
            // (RunSaver.MakeSkipSave): a quit before the purchase continues as a Skip run.
            StairsLocked = false;
            Save.RunSaver.Save();
            OnboardingNightEnded?.Invoke();
        }

        /// <summary>The locked stairs: the player is within reach of the wall (at most once every cooldown).</summary>
        void CheckStairsRefused()
        {
            if (stairWall == null || player == null || !stairWall.enabled) return;
            var at = player.transform.position + Vector3.up * 0.9f;
            if ((stairWall.ClosestPoint(at) - at).sqrMagnitude > StairsRefusedReach * StairsRefusedReach) return;
            if (Time.time - _lastRefusedAt < StairsRefusedCooldown) return;
            _lastRefusedAt = Time.time;
            StairsRefused?.Invoke();
        }

        /// <summary>Dawn for every crafting station, in <see cref="Stations.Station.All"/> order (after the portal's flush).</summary>
        static void EndStationsNight()
        {
            var stations = Stations.Station.All;
            for (int i = 0; i < stations.Count; i++)
                if (stations[i] != null) stations[i].EndNight();
        }

        /// <summary>The player is back underground: whatever is still carried is lost, the yard resets.</summary>
        public void EndNight()
        {
            var s = S;
            // Over: a hold still running (walked back down during the 3-2-1) never fires NightStarted later (review fix, 2026-11-27).
            _awaitingStart = false;
            _nightReady = false;
            if (IsOnboardingNight) { EndOnboardingNight(s); return; }
            // Whatever is already on the portal's base counts (owner, 2026-11-18); then the rest is lost.
            if (Portal.Active != null) Portal.Active.FlushOffered();
            // The ghost carts (piece 4, Task 10): each load (and its bin) is paid now or stocked at the depot, every cart
            // goes back to its stop, and the depot takes back what it was showing.
            Carts.CartStop.SettleAll();
            // Tonight's haul, before the order's bonus joins the wallet (the paper lists the bonus on its own row).
            var haul = s.Wallet.EarnedThisNight;
            // The shift order (Night 2 on): met, it pays its bonus in Power and earns a promotion mark; missed, nothing.
            bool orderMet = false;
            double orderPayout = 0;
            OrderLine[] orderLines = null;
            var order = s.Order;
            if (order != null)
            {
                orderLines = (OrderLine[])order.Lines.Clone();
                if (order.Met)
                {
                    orderMet = true;
                    orderPayout = order.Payout();
                    s.Wallet.Add(Resource.Power, orderPayout);
                    s.Promotions.AddMark();
                }
            }
            // What the yard keeps at dawn (nothing): counted after the base is flushed, before anything is cleared.
            var playerStack = PlayerStack;
            var leftBehind = LeftBehind.Count(playerStack, s.Stats);
            // The Night Watchman's Ledger (overtime redesign, 2026-11-21): loose loot resting in the yard stays for the
            // next night, hidden through the Day. What is in the air, carried, in a pit or in the smelter still goes.
            if (LeftBehind.LedgerOwned(s.Stats)) KeepLooseLoot();
            // Every crafting station (the coffin bench too: its table and half-made crafts need Lumber Stockpile) keeps its stock and jobs overnight only with its keep node.
            EndStationsNight();
            // "Dropped on the stairs" is the player's own stack only (post-playtest fix, 2026-11-21: it used to add up
            // every minion's head too); the minions' stacks are in leftBehind.
            int lost = 0;
            var carriers = CarryStack.All;
            for (int i = carriers.Count - 1; i >= 0; i--)
            {
                var c = carriers[i];
                int n = c.DropAll();
                if (ReferenceEquals(c, playerStack)) lost += n;
            }
            if (minions != null) minions.DespawnAll();
            generator.Clear();

            s.Clock.EndNight();
            LastReport = new NightReport(s.Clock.NightIndex, haul, _gravesOpened, _itemsDeposited, lost,
                leftBehind.Items, leftBehind.Value, leftBehind.Kept, _coffinsShipped, leftBehind.Coffins,
                orderMet, orderPayout, orderLines, (int[])_raisedTonight.Clone());
            // New hires (piece 2): the first report after a minion type's node is bought welcomes it (RaiseDead for the
            // haulers, Raise<Type> for the rest), whether or not one was raised yet.
            int owned = 0;
            for (int i = 0; i < MinionTypes.Order.Length; i++)
                if (MinionTypes.Owns(s.Stats, MinionTypes.Order[i])) owned |= 1 << (int)MinionTypes.Order[i];
            int newHires = owned & ~_hiredTypes;
            // The Necromancer announces the bulk order the first night the bench is on the books.
            bool benchBuilt = s.Stats.GetInt(StatId.CoffinBenchBuilt) >= 1;
            bool benchNew = benchBuilt && !_benchAnnounced;
            if (benchBuilt) _benchAnnounced = true;
            LastIssue = NewsletterWriter.Write(new NewsletterContext
            {
                Report = LastReport, NewHires = newHires, FirstHire = _hiredTypes == 0,
                TreesFelled = _treesFelled, Holding = s.Wallet.Current,
                TipSeed = s.NightRng.Seed, Tips = TipStateBuilder.From(s, _lastTip), PlayerName = s.PlayerName,
                BenchBuilt = benchBuilt, BenchNew = benchNew, Contract = s.Contract, ContractTarget = s.Config.contractTarget,
                NextOrder = OrderForNextNight(s),
            }, s.NightRng.Events);
            _hiredTypes |= owned;
            _lastTip = LastIssue.TipIndex;
            ReportReady?.Invoke(LastReport);

            // The mailman is summoned in mid-workshop with the paper; without one, it just opens.
            if (mailmanPrefab != null && mailmanSpot != null)
            {
                _mailman = Instantiate(mailmanPrefab, mailmanSpot.position, mailmanSpot.rotation);
                if (player != null) _mailman.Watch(player.transform);
                if (summonMaterial != null) GraveSummon.Appear(_mailman.gameObject, summonMaterial, 0.15f);
            }
            else ReportOpen = true;

            // The night is over and settled (the Ledger has kept its loot, the smelter has banked or emptied): the run
            // is saved with the next night to play. A no-op for a run opened without the title (RunRequest None).
            Save.RunSaver.Save();
        }

        /// <summary>Clock-off with the Ledger: every loose item <see cref="LeftBehind.Keeps"/> allows is kept.</summary>
        static int KeepLooseLoot()
        {
            int n = 0;
            var loose = LootPickup.Loose;
            for (int i = loose.Count - 1; i >= 0; i--)
            {
                var p = loose[i];
                if (LeftBehind.Keeps(p) && p.Keep()) n++;
            }
            return n;
        }

        /// <summary>Take the newsletter from the mailman (the player is within reach).</summary>
        public bool TakeReport()
        {
            if (!CanTakeReport) return false;
            ReportOpen = true;
            return true;
        }

        /// <summary>Done reading: the mailman portals away and the day begins.</summary>
        public void CloseReport()
        {
            if (!ReportOpen) return;
            ReportOpen = false;
            if (_mailman != null)
            {
                if (summonMaterial != null) GraveSummon.Banish(_mailman.gameObject, summonMaterial, 0.1f);
                else Destroy(_mailman.gameObject);
                _mailman = null;
            }
            ContinueToDay();
        }

        public void ContinueToDay()
        {
            if (S?.Clock.Phase == NightPhase.Report) S.Clock.EnterDay();
        }

        /// <summary>
        /// The first night that has a shift order: Night 0 is the tutorial and Night 1 teaches the loop (the owner's
        /// design), so the order board opens on the Day before Night 2.
        /// </summary>
        public const int FirstOrderNight = 2;

        /// <summary>
        /// The Day begins: roll the order for the night to play next (its own "order" stream of that night's RNG, so the
        /// Events stream's other draws never move), or none before <see cref="FirstOrderNight"/>.
        /// </summary>
        void RollOrderForNextNight()
        {
            var s = S;
            if (s == null || s.Clock == null) return;
            s.Order = OrderForNextNight(s);
        }

        /// <summary>
        /// The order for the night to play next. A pure function of the run seed, the night and the rank, so the paper
        /// can print tomorrow's order at clock-off and the Day then rolls the very same one (nothing that changes the
        /// rank or the stations can happen between them: the shop is shut until the Day).
        /// </summary>
        static ShiftOrder OrderForNextNight(GameSession s)
        {
            int nextNight = s.Clock.NightIndex + 1;
            if (nextNight < FirstOrderNight) return null;
            // Only ask for what the stations opened so far could make (raw goods before the Production Yard).
            Materials.Buildable(s.Districts.IsUnlocked("ProductionYard"), s.Districts.IsUnlocked("WorkshopRow"), BuildableBuffer); // loc-ok: telemetry label or code identifier, not player text
            return OrderRoller.Roll(s.Promotions.Rank, s.Run.ForNight(nextNight).Stream("order"), BuildableBuffer);
        }

        /// <summary>Reused by <see cref="OrderForNextNight"/> so rolling an order allocates no list.</summary>
        static readonly List<MaterialKind> BuildableBuffer = new List<MaterialKind>(8);

        void OnPhaseChanged(NightPhase from, NightPhase to)
        {
            if (to == NightPhase.Day)
            {
                RollOrderForNextNight();
                S.Mana.Refill(); // the pool is full again when the Day starts
            }
            // The shift whistle: the graves sink away, but what's already dug up can still be hauled in.
            if (to == NightPhase.Overtime) generator.ClearGraves();
            // The loot cue is dimmed while the timer runs and full in overtime (night-6 playtest), set once per change.
            LootCue.SetPhase(to);
        }

        bool InZone(Zone z) => z != null && player != null && z.Contains(player.transform.position + Vector3.up * 0.9f);

        void UpdateLights()
        {
            bool under = PlayerUnderground;
            if (_lightsUnderground == under) return;
            _lightsUnderground = under;
            foreach (var l in workshopLights) if (l != null) l.enabled = under;
            foreach (var l in surfaceLights) if (l != null) l.enabled = !under;
        }

        void OnGraveOpened(Grave _) => _gravesOpened++;
        void OnBroke(Breakable b)
        {
            // Grave crosses and ore veins are not trees.
            if (b.Kind == WorkKind.Wood && b.GetComponentInParent<Grave>() == null) _treesFelled++;
        }
        void OnDeposited(ResourceSet _, int count, CarryStack __) => _itemsDeposited += count;

        void OnRaised(MinionRole role)
        {
            int at = System.Array.IndexOf(MinionTypes.Order, role);
            if (at >= 0) _raisedTonight[at]++;
        }
        void OnCoffinsShipped(int n) => _coffinsShipped += n;
    }
}
