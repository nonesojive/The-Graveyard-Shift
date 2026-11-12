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

        [Header("Lights")]
        [Tooltip("Only on while the player is underground (keeps the WebGL realtime light count down).")]
        [SerializeField] Light[] workshopLights = Array.Empty<Light>();
        [Tooltip("Only on while the player is above ground (the portal).")]
        [SerializeField] Light[] surfaceLights = Array.Empty<Light>();
        [Tooltip("The player counts as underground below this height.")]
        [SerializeField] float undergroundBelowY = -1.5f;
        [SerializeField] bool autoStart = true;

        public NightReport LastReport { get; private set; }
        public event Action<NightReport> ReportReady;

        /// <summary>The player is at the Necromancer's counter during the day.</summary>
        public bool CanShop => S != null && S.Clock.Phase == NightPhase.Day && InZone(shopZone);
        public bool PlayerUnderground => player != null && player.transform.position.y < undergroundBelowY;

        int _gravesOpened, _itemsDeposited;
        bool? _lightsUnderground;

        static GameSession S => GameSession.Current;

        void OnEnable()
        {
            Grave.Opened += OnGraveOpened;
            Portal.Deposited += OnDeposited;
        }

        void OnDisable()
        {
            Grave.Opened -= OnGraveOpened;
            Portal.Deposited -= OnDeposited;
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

            generator.Generate(s.Config, s.Stats, s.NightRng);
            if (minions != null) minions.Respawn(s.NightRng.Minions);

            s.Clock.StartRunning();
        }

        /// <summary>The player is back underground: whatever is still carried is lost, the yard resets.</summary>
        public void EndNight()
        {
            var s = S;
            int lost = 0;
            var carriers = CarryStack.All;
            for (int i = 0; i < carriers.Count; i++) lost += carriers[i].DropAll();
            if (minions != null) minions.DespawnAll();
            generator.Clear();

            s.Clock.EndNight();
            LastReport = new NightReport(s.Clock.NightIndex, s.Wallet.EarnedThisNight, _gravesOpened, _itemsDeposited, lost);
            ReportReady?.Invoke(LastReport);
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
        void OnDeposited(ResourceSet _, int count, CarryStack __) => _itemsDeposited += count;
    }
}
