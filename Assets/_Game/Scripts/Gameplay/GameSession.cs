using System;
using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Orders;
using GraveyardShift.Core.Powers;
using GraveyardShift.Core.Rng;
using GraveyardShift.Core.Save;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Districts;
using GraveyardShift.Gameplay.Progression;
using GraveyardShift.Gameplay.Save;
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
        /// <summary>The promotion ladder: the rank held and the marks toward the next (core-loop rebuild). Upgrade nodes are gated by it.</summary>
        public Promotions Promotions { get; private set; }
        /// <summary>The shift order for the coming (or current) night; null on Night 0 and Night 1. Rolled by NightController at the start of each Day from Night 2.</summary>
        public ShiftOrder Order { get; set; }
        /// <summary>The mana pool the powers spend. Its Max follows StatId.ManaMax; NightController refills and regenerates it.</summary>
        public ManaPool Mana { get; private set; }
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
            // Every scene static starts empty each time the scene loads (this runs before the rest of the new scene's scripts).
            SceneStatics.ResetForNewScene();
            Current = this;

            if (config == null)
            {
                Debug.LogError("GameSession has no GameConfig. Run 'Graveyard Shift/Create Default Content'.", this);
                enabled = false;
                return;
            }

            // How this run starts (the title's request, read and cleared here). No request = the scene opened directly:
            // a fresh run exactly as before, and nothing is ever saved.
            var request = RunRequest.Take(out var saved, out ulong newSeed, out bool onboard);
            if (request == RunRequest.Kind.Continue && !RunSaver.Matches(saved))
            {
                Debug.LogWarning($"[GameSession] the save is from the {saved?.edition} edition, this is {Edition.Current}: starting a new shift instead.");
                request = RunRequest.Kind.New;
                saved = null;
                newSeed = 0;
                onboard = false;
            }
            SavesEnabled = request != RunRequest.Kind.None;

            ulong s = request switch
            {
                RunRequest.Kind.Continue => saved.Seed,
                RunRequest.Kind.New => newSeed != 0 ? newSeed : (ulong)DateTime.UtcNow.Ticks,
                _ => seed != 0 ? (ulong)seed : (ulong)DateTime.UtcNow.Ticks,
            };
            Run = new RunRng(s);
            NightRng = Run.ForNight(0);

            Stats = new StatSheet();
            foreach (var b in config.baseStats) Stats.SetBase(b.stat, b.value);

            Mana = new ManaPool();
            Stats.Changed += OnStatChanged;
            Mana.SetMax(Stats.Get(StatId.ManaMax));
            Mana.Refill();

            Wallet = new Wallet();
            LootRoller = new GraveLootRoller();
            Promotions = new Promotions();
            Order = null;
            Upgrades = new UpgradeService(Stats, Wallet, EditionCap.For(Edition.Current, config), Promotions);
            Districts = new DistrictProgress(Upgrades, config.upgrades);
            // Buying a district's unlock node opens it on the map at once (its fences move); its graves come next night.
            Upgrades.Purchased += (def, _) =>
            {
                if (def != null && def.districtEffect == DistrictUpgrade.Unlock)
                    FindFirstObjectByType<DistrictMap>()?.SyncWith(Districts);
            };
            Clock = new NightClock();

            // Continue: the session's part of the run now (the clock is still Idle: NightController.Start enters the
            // Day); the scene's part (trees, kept loot, smelter, districts) once the scene's objects are awake.
            if (saved != null)
            {
                RunSaver.ApplySession(this, saved);
                PendingScene = saved;
            }
            SaveOnStart = request == RunRequest.Kind.New;
            // A new shift either plays Night 0 first (not done yet) or skips it (done, the default name).
            Onboarding = request == RunRequest.Kind.New && onboard;
            if (request == RunRequest.Kind.New)
            {
                TutorialDone = !Onboarding;
                PlayerName = Core.Onboarding.PlayerName.Default;
            }
            // Your Apprenticeship (owner, 2026-11-22): bought at the end of the onboarding, so every other run owns it from
            // the start (Skip, a Continue, an older save without it, the scene opened directly). Set directly: no money
            // spent, no Purchased, no save.
            var apprenticeship = config.Apprenticeship;
            if (apprenticeship != null && !(Onboarding && !TutorialDone) && Upgrades.LevelOf(apprenticeship) == 0)
                Upgrades.SetLevel(apprenticeship, 1);
            // After every purchase by day (restoring levels above never fires Purchased, so it never saves).
            Upgrades.Purchased += (_, _) =>
            {
                if (Clock.Phase == NightPhase.Day) RunSaver.Save();
            };

            Debug.Log($"[GameSession] seed {s} ({request})");
        }

        // Keeps the pool's ceiling on the stat sheet (a purchase or a restored save moves ManaMax).
        void OnStatChanged(StatId stat)
        {
            if (stat == StatId.ManaMax) Mana.SetMax(Stats.Get(StatId.ManaMax));
        }

        /// <summary>This run came from the title (New or Continue), so it writes the save slot. False when the scene is opened directly.</summary>
        public bool SavesEnabled { get; private set; }
        /// <summary>Seconds played in this run (unscaled, not while paused), carried over by the save.</summary>
        public double PlaySeconds { get; set; }
        /// <summary>Carried by the save: Night 0 is over (played or skipped).</summary>
        public bool TutorialDone { get; set; }
        /// <summary>This run began as a New request that asked for Night 0 (set once in Awake; TutorialDone says whether it is over).</summary>
        public bool Onboarding { get; private set; }
        /// <summary>The sticker's name (already sanitized); the default until the player confirms one.</summary>
        public string PlayerName { get; set; } = Core.Onboarding.PlayerName.Default;
        /// <summary>Gary has greeted the player at the counter.</summary>
        public bool GaryGreeted { get; set; }
        /// <summary>A save to finish restoring in NightController.Start (scene objects); taken once.</summary>
        internal SaveData PendingScene { get; private set; }
        /// <summary>A new shift writes its save as soon as its first Day starts; taken once.</summary>
        internal bool SaveOnStart { get; private set; }

        internal SaveData TakePendingScene()
        {
            var d = PendingScene;
            PendingScene = null;
            return d;
        }

        internal bool TakeSaveOnStart()
        {
            bool b = SaveOnStart;
            SaveOnStart = false;
            return b;
        }

        void Update()
        {
            // Paused (the Esc menu sets timeScale 0) doesn't count; unscaled otherwise, so slow motion still counts real time.
            if (Time.timeScale > 0f) PlaySeconds += Time.unscaledDeltaTime;
        }

        public void BeginNightRng(int nightIndex) => NightRng = Run.ForNight(nightIndex);

        /// <summary>Coffins shipped to the Necromancer this run (the Coffin Contract; saved).</summary>
        public long Contract { get; private set; }

        /// <summary>The contract's coffin count after a shipment (raised by <see cref="AddCoffins"/>). Cleared on every GameSession.Awake.</summary>
        public static event Action<int> CoffinsShipped;

        /// <summary>A shipment of coffins counts toward the contract. Zero or fewer is ignored.</summary>
        public void AddCoffins(int n)
        {
            if (n <= 0) return;
            Contract += n;
            CoffinsShipped?.Invoke(n);
        }

        /// <summary>Continue: the saved count, set without raising <see cref="CoffinsShipped"/>.</summary>
        internal void RestoreContract(long contract) => Contract = contract < 0 ? 0 : contract;

        /// <summary>
        /// The first-use prompts used once (Loc keys, see <see cref="Core.Powers.FirstUsePrompts"/>; saved, so one never comes
        /// back after a Continue). Order is the order they were used in.
        /// </summary>
        public readonly System.Collections.Generic.List<string> PromptsUsed = new System.Collections.Generic.List<string>();

        public bool IsPromptUsed(string key) => PromptsUsed.Contains(key);

        /// <summary>Records that the player has used the action a first-use prompt teaches. Safe to call again.</summary>
        public void MarkPromptUsed(string key)
        {
            if (!string.IsNullOrEmpty(key) && !PromptsUsed.Contains(key)) PromptsUsed.Add(key);
        }

        /// <summary>The contract is filled.</summary>
        public bool HasWon => Contract >= config.contractTarget;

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
        static void ResetStatics() { Current = null; CoffinsShipped = null; }

        /// <summary>Clears the static event (SceneStatics, on every GameSession.Awake).</summary>
        internal static void ResetEvents() => CoffinsShipped = null;
    }
}
