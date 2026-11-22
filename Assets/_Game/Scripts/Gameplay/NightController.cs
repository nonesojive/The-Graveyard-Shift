using System;
using System.Collections;
using System.Collections.Generic;
using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Stats;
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

        public NightReport(int night, ResourceSet earned, int graves, int deposited, int lost, int left = 0, ResourceSet leftValue = default,
            int kept = 0)
        {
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
        [SerializeField] float undergroundBelowY = -1.5f;
        [SerializeField] bool autoStart = true;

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
        public bool CanShop => S != null && S.Clock.Phase == NightPhase.Day && InZone(shopZone);
        /// <summary>The player's own carry stack (what "dropped on the stairs" counts).</summary>
        public CarryStack PlayerStack => player != null ? player.GetComponentInChildren<CarryStack>() : null;
        public bool PlayerUnderground => player != null && player.transform.position.y < undergroundBelowY;
        PlayerVerbs _playerVerbs;
        /// <summary>The player's verbs (their stamina is refilled at nightfall), looked up once.</summary>
        PlayerVerbs PlayerVerbs => _playerVerbs != null ? _playerVerbs : player != null ? _playerVerbs = player.GetComponent<PlayerVerbs>() : null;

        int _gravesOpened, _itemsDeposited, _treesFelled, _minionsLastNight;
        int _lastTip = -1; // last night's Tip of the Night, so it is not repeated
        bool? _lightsUnderground;
        Mailman _mailman;

        static GameSession S => GameSession.Current;

        void OnEnable()
        {
            Grave.Opened += OnGraveOpened;
            Portal.Deposited += OnDeposited;
            Breakable.Broke += OnBroke;
        }

        void OnDisable()
        {
            Grave.Opened -= OnGraveOpened;
            Portal.Deposited -= OnDeposited;
            Breakable.Broke -= OnBroke;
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
            // A new shift is saved at once: night 1 next, in the Day.
            if (s.TakeSaveOnStart()) Save.RunSaver.Save();
        }

        /// <summary>Last night's Tip of the Night index (-1 = none yet), for the save.</summary>
        public int LastTip => _lastTip;
        /// <summary>Staff count at the last clock-off (the paper's "new hire" line), for the save.</summary>
        public int MinionsLastNight => _minionsLastNight;

        /// <summary>Continue: what the newsletter remembers from the last night.</summary>
        public void RestoreMemory(int lastTip, int minionsLastNight)
        {
            _lastTip = lastTip;
            _minionsLastNight = minionsLastNight;
        }

        void Update()
        {
            var s = S;
            if (s == null || s.Clock == null) return;
            s.Clock.Tick(Time.deltaTime);

            if (s.Clock.Phase == NightPhase.Day && InZone(surfaceZone)) BeginNight();
            else if ((s.Clock.Phase == NightPhase.Running || s.Clock.Phase == NightPhase.Overtime) && InZone(workshopZone)) EndNight();

            UpdateLights();
        }

        static readonly Unity.Profiling.ProfilerMarker s_generateMarker = new("GS.BeginNight.Generate"), s_minionsMarker = new("GS.BeginNight.Minions"), s_restoreMarker = new("GS.BeginNight.RestoreKept"), s_clockMarker = new("GS.BeginNight.Clock");

        /// <summary>Kept loot resettled per frame at nightfall, at most this long (then the rest next frame).</summary>
        const double ResettleBudgetMs = 4.0;
        /// <summary>Minions spawned per frame at nightfall.</summary>
        const int MinionsPerFrame = 6;

        bool _nightReady;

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
            _nightReady = false;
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
            using (s_clockMarker.Auto()) s.Clock.StartRunning();
            _nightReady = true;
            NightReady?.Invoke();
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

        /// <summary>The player is back underground: whatever is still carried is lost, the yard resets.</summary>
        public void EndNight()
        {
            var s = S;
            // Whatever is already on the portal's base counts (owner, 2026-11-18); then the rest is lost.
            if (Portal.Active != null) Portal.Active.FlushOffered();
            // What the yard keeps at dawn (nothing): counted after the base is flushed, before anything is cleared.
            var playerStack = PlayerStack;
            var leftBehind = LeftBehind.Count(playerStack, s.Stats);
            // The Night Watchman's Ledger (overtime redesign, 2026-11-21): loose loot resting in the yard stays for the
            // next night, hidden through the Day. What is in the air, carried, in a pit or in the smelter still goes.
            if (LeftBehind.LedgerOwned(s.Stats)) KeepLooseLoot();
            // The smelter keeps its hearth overnight only with Banked Coals.
            if (Smelting.Smelter.Active != null) Smelting.Smelter.Active.EndNight();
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
            LastReport = new NightReport(s.Clock.NightIndex, s.Wallet.EarnedThisNight, _gravesOpened, _itemsDeposited, lost,
                leftBehind.Items, leftBehind.Value, leftBehind.Kept);
            int staff = 0;
            foreach (var role in MinionJobs.All) staff += s.Stats.GetInt(MinionJobs.CountStat(role));
            LastIssue = NewsletterWriter.Write(new NewsletterContext
            {
                Report = LastReport, Minions = staff, MinionsLastNight = _minionsLastNight,
                TreesFelled = _treesFelled, Holding = s.Wallet.Current,
                TipSeed = s.NightRng.Seed, Tips = TipStateBuilder.From(s, _lastTip),
            }, s.NightRng.Events);
            _minionsLastNight = staff;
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

        void OnPhaseChanged(NightPhase from, NightPhase to)
        {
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
    }
}
