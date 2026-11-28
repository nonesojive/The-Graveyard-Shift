using System.Collections.Generic;
using GraveyardShift.Core.Audio;
using GraveyardShift.Core.Coffins;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Progression;
using UnityEngine;

namespace GraveyardShift.Gameplay.Coffins
{
    /// <summary>
    /// The Coffin Bench in the yard (Coffin Contract, Task 3), built the smelter's way: a workbench on a pad in the
    /// yard's south-west. Wood and iron ingots resting on its table (the stretch of pad in front of it) are taken in
    /// while the night is Running, as long as <see cref="Core"/> has room; a full table leaves the rest lying (and
    /// <see cref="Holds"/> keeps carriers off it). Unlike the smelter it never works by itself: it is an
    /// <see cref="IWorkTarget"/> (<see cref="WorkKind.Craft"/>, any tool at hand speed), and each finished craft drops
    /// a <see cref="GameConfig.coffinCrate"/> holding CoffinsPerCraft coffins at <see cref="OutputPoint"/>.
    /// The pad (this object, with its collider) is yard dressing from night 1, so the plot grid never changes; the
    /// bench itself (child "Bench") shows once CoffinBenchBuilt is owned, summoned in with the green magic. No lights.
    /// </summary>
    public sealed class CoffinBench : MonoBehaviour, IWorkTarget
    {
        /// <summary>The bench in the scene (there is one).</summary>
        public static CoffinBench Active { get; private set; }

        [Tooltip("The bench (hidden until CoffinBenchBuilt): its look and its collider.")]
        [SerializeField] GameObject bench;
        [Tooltip("Centre of the table, where wood and ingots are set down (on the pad in front of the bench).")]
        [SerializeField] Transform table;
        [Tooltip("Where captured wood and ingots fly to (the bench top).")]
        [SerializeField] Transform stock;
        [Tooltip("Where crates land: off the table, beside the bench.")]
        [SerializeField] Transform output;
        [Tooltip("Where a worker stands for each spot (carpenters, later).")]
        [SerializeField] Transform[] workSpots;
        [SerializeField, Min(0.1f)] float tableRadius = 0.95f;
        [Tooltip("Seconds for a captured piece to fly onto the bench.")]
        [SerializeField, Min(0.05f)] float drawSeconds = 0.35f;
        [Tooltip("Per spot: the coffin taking shape on the bench, shown while that spot's craft is under way.")]
        [SerializeField] Transform[] workPieces;
        [Tooltip("The stock on the bench: one object per wood charge, then one per ingot.")]
        [SerializeField] GameObject[] stockWood;
        [SerializeField] GameObject[] stockIngots;
        [Tooltip("Sawdust while someone works it.")]
        [SerializeField] ParticleSystem dust;
        [Tooltip("Burst as each crate comes off.")]
        [SerializeField] ParticleSystem puff;
        [Tooltip("The graves' green summon magic, for the bench's arrival.")]
        [SerializeField] Material summonMaterial;

        struct Feeding
        {
            public LootPickup Pickup;
            public Vector3 Start;
            public float T;
        }

        readonly List<Feeding> _feeding = new();
        readonly object[] _claims = new object[CoffinCore.MaxSpots];
        int _cratesOut;
        Collider _bodyCollider; // cached: WorkPoint is read every frame per working carpenter
        float _workHold;
        bool _dusting;
        bool _summonPending;
        // The look last shown (so the stock and work pieces are only touched when something changes).
        int _shownWood = -1, _shownIngots = -1;
        readonly int[] _shownPiece = { -1, -1, -1, -1 };

        /// <summary>The farthest a crate lands from <see cref="OutputPoint"/> (the drop's spread).</summary>
        public const float MaxCrateSpread = 0.22f;
        /// <summary>How long the sawdust keeps going after the last blow.</summary>
        const float WorkHold = 0.35f;
        const float SummonAtNightfall = 0.35f;

        public CoffinCore Core { get; } = new CoffinCore();
        public bool Built { get; private set; }
        public float TableRadius => tableRadius;
        public Vector3 TableCentre => table != null ? table.position : transform.position;
        public Vector3 OutputPoint => output != null ? output.position : transform.position + transform.right * 2f;
        Vector3 StockPoint => stock != null ? stock.position : transform.position + Vector3.up * 0.8f;

        /// <summary>The middle of the bench's body (what the player aims at).</summary>
        public Vector3 WorkPoint
        {
            get
            {
                if (_bodyCollider == null && bench != null) _bodyCollider = bench.GetComponent<Collider>();
                var c = _bodyCollider;
                return c != null && c.enabled && c.gameObject.activeInHierarchy ? c.bounds.center : StockPoint;
            }
        }

        /// <summary>Where a worker stands for spot <paramref name="i"/> (the last anchor past the end).</summary>
        public Transform WorkSpot(int i)
        {
            if (workSpots == null || workSpots.Length == 0) return table != null ? table : transform;
            return workSpots[Mathf.Clamp(i, 0, workSpots.Length - 1)];
        }

        /// <summary>Wood charges the table still takes (0 unbuilt or not accepting). Bench Supply routes by these.</summary>
        public int WoodRoom => Built ? Core.WoodRoom : 0;
        public int IngotRoom => Built ? Core.IngotRoom : 0;
        public bool WantsWood => WoodRoom > 0;
        public bool WantsIngot => IngotRoom > 0;

        /// <summary>Whether a point is on the table (flat distance from its centre).</summary>
        public bool OnTable(Vector3 p)
        {
            var d = p - TableCentre;
            d.y = 0f;
            return d.sqrMagnitude <= tableRadius * tableRadius;
        }

        /// <summary>
        /// Whether this loot is the bench's while it lies where it is: wood or an ingot resting on the table of a built,
        /// accepting bench (about to be taken, or refused and waiting for room). Carriers leave it alone (the smelter's
        /// <c>Holds</c> guard). In overtime it is false: what still lies there is ordinary loot for the portal. A crate
        /// is never held (it yields nothing: <see cref="CoffinIntake"/> says None).
        /// </summary>
        public bool Holds(LootPickup p)
        {
            if (p == null || !Built || !Core.Accepting || !isActiveAndEnabled) return false;
            if (!OnTable(p.transform.position)) return false;
            var s = GameSession.Current;
            return CoffinIntake.Classify(p.Item.Def, s != null ? s.Config : null, out _) != BenchRole.None;
        }

        /// <summary>True if <paramref name="c"/> is one of the bench's own colliders (the pad is floor, not the bench).</summary>
        public bool IsBody(Collider c) => c != null && bench != null && c.transform.IsChildOf(bench.transform);

        // ───────────────────────────── IWorkTarget ─────────────────────────────

        public WorkKind Kind => WorkKind.Craft;
        public string Label => "Coffin Bench";

        /// <summary>The craft the player would work (the first spot nobody has claimed): 0..1.</summary>
        public float Progress
        {
            get
            {
                int spot = SpotFor(null);
                return spot >= 0 ? Core.SpotProgress(spot) : 0f;
            }
        }

        /// <summary>Built, the night on (Running or Overtime), and a craft under way or the inputs for one on the table.</summary>
        public bool IsWorkable
        {
            get
            {
                if (!Built || !isActiveAndEnabled) return false;
                var s = GameSession.Current;
                if (s == null || s.Clock == null || !s.Clock.IsWorkingNight) return false;
                for (int i = 0; i < Core.Spots; i++) if (Core.CanWork(i)) return true;
                return false;
            }
        }

        /// <summary>The player's work (no claim): the first workable spot nobody has claimed.</summary>
        public bool ApplyWork(float seconds, float speed) => ApplyWork(null, seconds, speed);

        /// <summary>
        /// Works the first workable spot whose claim is free or held by <paramref name="who"/> for seconds x speed x
        /// CraftSpeed. True on the call that finishes a craft (its crate drops at once).
        /// </summary>
        public bool ApplyWork(object who, float seconds, float speed)
        {
            if (!IsWorkable || seconds <= 0f || speed <= 0f) return false;
            int spot = SpotFor(who);
            if (spot < 0) return false;
            var stats = GameSession.Current.Stats;
            float craft = stats.Get(StatId.CraftSpeed);
            if (craft <= 0f) craft = 1f; // older content without the stat
            int perCraft = Mathf.Max(1, stats.GetInt(StatId.CoffinsPerCraft));
            _workHold = WorkHold;
            int coffins = Core.Work(spot, seconds, speed * craft, perCraft);
            if (coffins <= 0) return false;
            DropCrate(coffins);
            return true;
        }

        /// <summary>
        /// The spot <paramref name="who"/> has claimed, if it is workable; else the first spot that is workable and free
        /// (or <paramref name="who"/>'s own), or -1. So a carpenter holding spot 1 never advances spot 0.
        /// </summary>
        int SpotFor(object who)
        {
            if (who != null)
                for (int i = 0; i < Core.Spots; i++)
                    if (ReferenceEquals(_claims[i], who) && Core.CanWork(i)) return i;
            for (int i = 0; i < Core.Spots; i++)
            {
                if (!Core.CanWork(i)) continue;
                var c = _claims[i];
                if (c == null || IsGone(c) || ReferenceEquals(c, who)) return i;
            }
            // The player (no claim) helps at any workable spot when none is free, so a carpenter holding the only
            // one never makes the player's blows count for nothing.
            if (who == null)
                for (int i = 0; i < Core.Spots; i++)
                    if (Core.CanWork(i)) return i;
            return -1;
        }

        static bool IsGone(object o) => o is Object u && u == null;

        /// <summary>
        /// A worker (a carpenter) takes a spot to work: the one it already holds, else the first workable spot nobody
        /// holds. -1 when none is free.
        /// </summary>
        public int ClaimSpot(object who)
        {
            if (who == null) return -1;
            for (int i = 0; i < Core.Spots; i++) if (ReferenceEquals(_claims[i], who)) return i;
            for (int i = 0; i < Core.Spots; i++)
            {
                if (!Core.CanWork(i)) continue;
                if (_claims[i] != null && !IsGone(_claims[i])) continue;
                _claims[i] = who;
                return i;
            }
            return -1;
        }

        /// <summary>Lets go of every spot <paramref name="who"/> holds.</summary>
        public void ReleaseSpot(object who)
        {
            for (int i = 0; i < _claims.Length; i++)
                if (ReferenceEquals(_claims[i], who)) _claims[i] = null;
        }

        // ───────────────────────────── the scene side ─────────────────────────────

        void Awake()
        {
            if (bench != null) bench.SetActive(false);
            SetDust(false);
        }

        void OnEnable() => Active = this;
        void OnDisable() { if (Active == this) Active = null; }

        void Update()
        {
            var s = GameSession.Current;
            if (s == null || s.Clock == null || s.Stats == null) return;

            var phase = s.Clock.Phase;
            bool night = phase == NightPhase.Running || phase == NightPhase.Overtime;
            bool built = s.Stats.GetInt(StatId.CoffinBenchBuilt) >= 1;
            if (built != Built) SetBuilt(built, night);
            if (!Built) return;
            // Bought by day at the counter: the bench is already there for the night's NavMesh bake; its arrival plays
            // as the night starts, with the graves' summon wave.
            if (_summonPending && phase == NightPhase.Running)
            {
                _summonPending = false;
                Summon(SummonAtNightfall);
            }

            float dt = Time.deltaTime;
            Core.Spots = Mathf.Max(1, s.Stats.GetInt(StatId.CoffinSpots));
            Core.Accepting = phase == NightPhase.Running;
            if (phase == NightPhase.Running) CaptureFromTable(s.Config);
            DrawIn(dt);

            _workHold -= dt;
            SetDust(night && _workHold > 0f);
            RefreshLook();
        }

        /// <summary>The night's phase moved (NightController): overtime closes the table at once.</summary>
        public void OnPhase(NightPhase to)
        {
            if (to != NightPhase.Running) Core.Accepting = false;
        }

        void SetBuilt(bool built, bool night)
        {
            Built = built;
            _summonPending = false;
            if (bench == null) return;
            if (!built) { bench.SetActive(false); return; }
            // Active (and its collider) at once, at full scale, so the night's NavMesh bake sees it; the summon, which
            // starts it at scale zero, waits for the night unless it is night already.
            bench.SetActive(true);
            if (night) Summon(0.1f);
            else _summonPending = true;
        }

        void Summon(float delay)
        {
            if (!Application.isPlaying || summonMaterial == null || bench == null) return;
            var old = bench.GetComponent<GraveSummon>();
            if (old != null) DestroyImmediate(old);
            GraveSummon.Appear(bench, summonMaterial, delay);
        }

        /// <summary>Wood and ingots resting on the table go in while there's room; anything else, or what doesn't fit, stays.</summary>
        void CaptureFromTable(GameConfig cfg)
        {
            var loose = LootPickup.Loose;
            for (int i = loose.Count - 1; i >= 0; i--)
            {
                var p = loose[i];
                if (!OnTable(p.transform.position)) continue;
                var role = CoffinIntake.Classify(p.Item.Def, cfg, out int charges);
                bool taken = role switch
                {
                    BenchRole.Wood => Core.TryAddWood(charges),
                    BenchRole.Ingot => Core.TryAddIngot(),
                    _ => false,
                };
                if (!taken) continue;
                Audio.GameAudio.Play(role == BenchRole.Wood ? SoundId.LandWood : SoundId.LandMetal, StockPoint);
                p.Offer();
                var trail = p.GetComponent<TrailRenderer>(); // Offer lights the portal's green trail; not here
                if (trail != null) { trail.emitting = false; trail.Clear(); }
                _feeding.Add(new Feeding { Pickup = p, Start = p.transform.position, T = 0f });
            }
        }

        void DrawIn(float dt)
        {
            var to = StockPoint;
            for (int i = _feeding.Count - 1; i >= 0; i--)
            {
                var f = _feeding[i];
                if (f.Pickup == null || !f.Pickup.IsOffered) { _feeding.RemoveAt(i); continue; }
                f.T = Mathf.Min(1f, f.T + dt / drawSeconds);
                float t = f.T * f.T;
                var tr = f.Pickup.transform;
                tr.position = Vector3.Lerp(f.Start, to, t) + Vector3.up * Mathf.Sin(f.T * Mathf.PI) * 0.3f;
                tr.localScale = Vector3.one * Mathf.Lerp(1f, 0.4f, t);
                _feeding[i] = f;
                if (f.T >= 1f)
                {
                    LootPickup.Release(f.Pickup);
                    _feeding.RemoveAt(i);
                }
            }
        }

        void DropCrate(int coffins)
        {
            var s = GameSession.Current;
            var crate = s != null && s.Config != null ? s.Config.coffinCrate : null;
            if (crate == null) { Debug.LogWarning("[CoffinBench] GameConfig.coffinCrate is not set: run Create Default Content.", this); return; }
            // A fixed spread (golden angle), no RNG stream: crates don't stack on one spot (LootLanding.Nudge also
            // moves one off another that already lies there).
            float a = _cratesOut * 2.39996f, r = 0.07f + 0.075f * (_cratesOut % 3);
            _cratesOut++;
            var land = OutputPoint + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
            var pickup = LootPickup.Spawn(new LootItem(crate), StockPoint + Vector3.up * 0.2f, land);
            pickup.Coffins = coffins;
            Audio.GameAudio.Play(SoundId.LootPopsOut, StockPoint);
            if (puff != null)
            {
                puff.transform.position = StockPoint;
                puff.Emit(18);
            }
        }

        void SetDust(bool on)
        {
            if (dust == null) { _dusting = on; return; }
            if (on == _dusting && Application.isPlaying) return;
            _dusting = on;
            if (on && !dust.isEmitting) dust.Play(true);
            else if (!on && dust.isEmitting) dust.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        /// <summary>The stock on the bench and each spot's coffin taking shape, touched only when something changed.</summary>
        void RefreshLook()
        {
            if (_shownWood != Core.Wood)
            {
                _shownWood = Core.Wood;
                ShowFirst(stockWood, Core.Wood);
            }
            if (_shownIngots != Core.Ingots)
            {
                _shownIngots = Core.Ingots;
                ShowFirst(stockIngots, Core.Ingots);
            }
            if (workPieces == null) return;
            for (int i = 0; i < workPieces.Length && i < _shownPiece.Length; i++)
            {
                var piece = workPieces[i];
                if (piece == null) continue;
                float p = i < Core.Spots ? Core.SpotProgress(i) : 0f;
                bool under = i < Core.Spots && Core.CanWork(i) && p > 0f;
                // Twenty steps from a few boards to the whole coffin.
                int step = under ? 1 + Mathf.FloorToInt(p * 20f) : 0;
                if (step == _shownPiece[i]) continue;
                _shownPiece[i] = step;
                piece.gameObject.SetActive(step > 0);
                if (step > 0) piece.localScale = new Vector3(1f, Mathf.Lerp(0.2f, 1f, step / 21f), 1f);
            }
        }

        static void ShowFirst(GameObject[] items, int n)
        {
            if (items == null) return;
            for (int i = 0; i < items.Length; i++)
                if (items[i] != null && items[i].activeSelf != (i < n)) items[i].SetActive(i < n);
        }

        // ───────────────────────────── the HUD ─────────────────────────────

        // NeedsLine's wording, indexed by wood still missing (0..WoodPerCraft) and whether an ingot is missing.
        static readonly string[] s_needs =
        {
            null, "Needs an iron ingot",
            "Needs 1 more wood", "Needs 1 more wood and an iron ingot",
            "Needs 2 wood", "Needs 2 wood and an iron ingot",
        };

        /// <summary>The line for a bench with <paramref name="wood"/> charges and <paramref name="ingots"/> ingots and no craft under way (cached strings).</summary>
        public static string NeedsFor(int wood, int ingots)
        {
            int missingWood = Mathf.Clamp(CoffinCore.WoodPerCraft - wood, 0, 2);
            bool missingIngot = ingots < CoffinCore.IngotsPerCraft;
            return s_needs[missingWood * 2 + (missingIngot ? 1 : 0)];
        }

        /// <summary>
        /// What a built bench is missing before it can be worked ("Needs 1 more wood", "Needs an iron ingot"), or null
        /// when it can be (or isn't built). Cached strings: nothing is formatted.
        /// </summary>
        public string NeedsLine()
        {
            if (!Built) return null;
            for (int i = 0; i < Core.Spots; i++) if (Core.CanWork(i)) return null;
            return NeedsFor(Core.Wood, Core.Ingots);
        }

        /// <summary>The HUD's status line near the bench ("Bench: 3/8 wood · 1/4 ingots · 40%"). Formats: call it only when what it shows changes.</summary>
        public string Status()
        {
            var s = GameSession.Current;
            var phase = s != null && s.Clock != null ? s.Clock.Phase : NightPhase.Day;
            bool keep = s != null && s.Stats != null && s.Stats.GetInt(StatId.CoffinKeep) >= 1;
            string contents = $"{Core.Wood}/{CoffinCore.MaxWood} wood · {Core.Ingots}/{CoffinCore.MaxIngots} ingots · {Mathf.RoundToInt(ProgressShown() * 100f)}%";
            if (phase != NightPhase.Running && phase != NightPhase.Overtime)
                return keep && !Empty ? "Stockpiled for tomorrow: " + contents : "Bench: idle";
            string line = "Bench: " + contents;
            if (phase == NightPhase.Overtime) line += " · takes nothing after dark";
            return line;
        }

        bool Empty
        {
            get
            {
                if (Core.Wood > 0 || Core.Ingots > 0) return false;
                for (int i = 0; i < CoffinCore.MaxSpots; i++) if (Core.SpotProgress(i) > 0f) return false;
                return true;
            }
        }

        /// <summary>The furthest-along craft (0..1), for the status line.</summary>
        public float ProgressShown()
        {
            float best = 0f;
            for (int i = 0; i < Core.Spots; i++) best = Mathf.Max(best, Core.SpotProgress(i));
            return best;
        }

        // ───────────────────────────── dawn and the save ─────────────────────────────

        /// <summary>
        /// The night is over (NightController.EndNight, after the smelter's): anything on its way onto the bench is
        /// already counted and goes; then the table and every half-made craft are cleared unless Lumber Stockpile
        /// (CoffinKeep) is owned. Claims are dropped (the minions despawn).
        /// </summary>
        public void EndNight()
        {
            foreach (var f in _feeding)
                if (f.Pickup != null && f.Pickup.IsOffered) LootPickup.Release(f.Pickup);
            _feeding.Clear();
            var s = GameSession.Current;
            bool keep = s != null && s.Stats != null && s.Stats.GetInt(StatId.CoffinKeep) >= 1;
            Core.EndNight(keep);
            Core.Accepting = false;
            for (int i = 0; i < _claims.Length; i++) _claims[i] = null;
            _workHold = 0f;
            SetDust(false);
            // Each night's crates spread from the first spot again (the count is not in the save).
            _cratesOut = 0;
            RefreshLook();
        }

        /// <summary>The table for the save (each spot's craft is <see cref="CaptureProgress"/>).</summary>
        public (int wood, int ingots) CaptureCore() => Core.Capture();

        /// <summary>Each spot's craft for the save (negative = idle). Allocates: save time only.</summary>
        public float[] CaptureProgress() => Core.CaptureProgress();

        public void RestoreCore(int wood, int ingots) => RestoreCore(wood, ingots, null);

        /// <summary>
        /// Continue (in the Day): the saved table and crafts back, and the bench up at once if it is built (no arrival
        /// summon: it was already standing).
        /// </summary>
        public void RestoreCore(int wood, int ingots, float[] progress)
        {
            Core.Restore(wood, ingots);
            Core.RestoreProgress(progress);
            _cratesOut = 0;
            var s = GameSession.Current;
            bool built = s != null && s.Stats != null && s.Stats.GetInt(StatId.CoffinBenchBuilt) >= 1;
            if (built && !Built)
            {
                SetBuilt(true, false);
                _summonPending = false;
            }
            RefreshLook();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        internal static void ResetStatics() => Active = null;
    }
}
