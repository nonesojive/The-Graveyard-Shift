using System;
using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Rng;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Districts;
using GraveyardShift.Gameplay.Progression;
using UnityEngine;

namespace GraveyardShift.Gameplay
{
    /// <summary>
    /// Composition root for one play session. Owns the plain-C# services
    /// (stats, bank, upgrades, RNG, clock). MonoBehaviours read them via <see cref="Current"/>.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public sealed class GameSession : MonoBehaviour
    {
        [SerializeField] GameConfig config;
        [Tooltip("0 = random seed each play.")]
        [SerializeField] int seed;

        public static GameSession Current { get; private set; }

        public GameConfig Config => config;
        public StatSheet Stats { get; private set; }
        public Wallet Wallet { get; private set; }
        /// <summary>What opened graves give; keeps the grave-goods pity for the whole run.</summary>
        public GraveLootRoller LootRoller { get; private set; }
        public UpgradeService Upgrades { get; private set; }
        /// <summary>The district branch: which districts are open, their open plots and tier bonus.</summary>
        public DistrictProgress Districts { get; private set; }
        public NightClock Clock { get; private set; }
        public RunRng Run { get; private set; }
        /// <summary>Re-derived from <see cref="Run"/> at the start of every night.</summary>
        public RunRng NightRng { get; private set; }

        void Awake()
        {
            if (Current != null && Current != this)
            {
                Debug.LogError("Two GameSessions in the scene; destroying the newer one.", this);
                Destroy(gameObject);
                return;
            }
            Current = this;

            if (config == null)
            {
                Debug.LogError("GameSession has no GameConfig. Run 'Graveyard Shift/Create Default Content'.", this);
                enabled = false;
                return;
            }

            ulong s = seed != 0 ? (ulong)seed : (ulong)DateTime.UtcNow.Ticks;
            Run = new RunRng(s);
            NightRng = Run.ForNight(0);

            Stats = new StatSheet();
            foreach (var b in config.baseStats) Stats.SetBase(b.stat, b.value);

            Wallet = new Wallet();
            LootRoller = new GraveLootRoller();
            Upgrades = new UpgradeService(Stats, Wallet, EditionCap.For(Edition.Current, config));
            Districts = new DistrictProgress(Upgrades, config.upgrades);
            // Buying a district's unlock node opens it on the map at once (its fences move); its graves come next night.
            Upgrades.Purchased += (def, _) =>
            {
                if (def != null && def.districtEffect == DistrictUpgrade.Unlock)
                    FindFirstObjectByType<DistrictMap>()?.SyncWith(Districts);
            };
            Clock = new NightClock();

            Debug.Log($"[GameSession] seed {s}");
        }

        public void BeginNightRng(int nightIndex) => NightRng = Run.ForNight(nightIndex);

        public bool HasWon => Wallet != null && Wallet.LifetimeEarned(Resource.Power) >= config.winPowerThreshold;

        /// <summary>The browser demo is done: every node it sells is owned.</summary>
        public bool DemoComplete
        {
            get
            {
                if (Upgrades?.Cap == null) return false;
                foreach (var u in config.upgrades)
                    if (u != null && Upgrades.InEdition(u) && Upgrades.LevelOf(u) < u.maxLevel) return false;
                return true;
            }
        }

        void OnDestroy()
        {
            if (Current == this) Current = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Current = null;
    }
}
