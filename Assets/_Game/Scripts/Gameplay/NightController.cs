using System;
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
        public readonly int ItemsLost;

        public NightReport(int night, ResourceSet earned, int graves, int deposited, int lost)
        {
            Night = night;
            Earned = earned;
            GravesOpened = graves;
            ItemsDeposited = deposited;
            ItemsLost = lost;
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
        public bool PlayerUnderground => player != null && player.transform.position.y < undergroundBelowY;

        int _gravesOpened, _itemsDeposited, _treesFelled, _minionsLastNight;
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
            if (!autoStart) return;
            if (player != null && playerSpawn != null) player.Teleport(playerSpawn.position, playerSpawn.rotation);
            generator.Clear();
            s.Clock.EnterDay();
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

        public void BeginNight()
        {
            var s = S;
            s.Clock.BeginNight(s.Stats.Get(StatId.NightLength));
            s.BeginNightRng(s.Clock.NightIndex);
            s.Wallet.BeginNight();
            _gravesOpened = 0;
            _itemsDeposited = 0;
            _treesFelled = 0;

            generator.Generate(s.Config, s.Stats, s.NightRng);
            if (minions != null) minions.Respawn(s.NightRng.Minions);

            s.Clock.StartRunning();
        }

        /// <summary>The player is back underground: whatever is still carried is lost, the yard resets.</summary>
        public void EndNight()
        {
            var s = S;
            // Whatever is already on the portal's base counts (owner, 2026-11-18); then the rest is lost.
            if (Portal.Active != null) Portal.Active.FlushOffered();
            // The smelter keeps its hearth overnight only with Banked Coals.
            if (Smelting.Smelter.Active != null) Smelting.Smelter.Active.EndNight();
            int lost = 0;
            var carriers = CarryStack.All;
            for (int i = 0; i < carriers.Count; i++) lost += carriers[i].DropAll();
            if (minions != null) minions.DespawnAll();
            generator.Clear();

            s.Clock.EndNight();
            LastReport = new NightReport(s.Clock.NightIndex, s.Wallet.EarnedThisNight, _gravesOpened, _itemsDeposited, lost);
            int staff = 0;
            foreach (var role in MinionJobs.All) staff += s.Stats.GetInt(MinionJobs.CountStat(role));
            LastIssue = NewsletterWriter.Write(new NewsletterContext
            {
                Report = LastReport, Minions = staff, MinionsLastNight = _minionsLastNight,
                TreesFelled = _treesFelled, Holding = s.Wallet.Current,
            }, s.NightRng.Events);
            _minionsLastNight = staff;
            ReportReady?.Invoke(LastReport);

            // The mailman is summoned in mid-workshop with the paper; without one, it just opens.
            if (mailmanPrefab != null && mailmanSpot != null)
            {
                _mailman = Instantiate(mailmanPrefab, mailmanSpot.position, mailmanSpot.rotation);
                if (player != null) _mailman.Watch(player.transform);
                if (summonMaterial != null) GraveSummon.Appear(_mailman.gameObject, summonMaterial, 0.15f);
            }
            else ReportOpen = true;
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
