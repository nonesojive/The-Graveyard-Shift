using System.Collections.Generic;
using System.Text;
using GraveyardShift.Core.Audio;
using GraveyardShift.Core.Localization;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Orders;
using GraveyardShift.Core.Stations;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Progression;
using UnityEngine;

namespace GraveyardShift.Gameplay.Stations
{
    /// <summary>
    /// A crafting station in the yard (piece 3), any of them, driven by its <see cref="StationDef"/>: the smelter's and
    /// the bench's scene side, written once. The pad (this object, with its collider) is yard dressing from night 1, so
    /// the plot grid never changes; the body shows once the def's built stat is owned, summoned in with the graves' green
    /// magic (bought by day: at nightfall; by night: at once). Loose loot resting on the intake whose material the def
    /// takes, and that fits whole, is drawn in while it accepts (Running, or Overtime with the keep node); a piece that
    /// doesn't fit stays lying there and carriers leave it alone (<see cref="Holds"/>). Timed stations run their jobs on
    /// the clock (only Running starts one, never while the night is orienting); worked ones only while someone works
    /// them (<see cref="ApplyWork(object,float,float)"/>). Each finished job drops the def's output item at
    /// <see cref="OutputPoint"/>. Dawn loses the stock and jobs unless the keep node is owned. No lights: the glow is
    /// emission and particles. The rules are <see cref="StationCore"/>; subclasses add their own look through the hooks.
    /// </summary>
    public class Station : MonoBehaviour, IWorkTarget
    {
        static readonly List<Station> s_all = new();

        /// <summary>Every station in the scene, in the order they were enabled (the scene's build order).</summary>
        public static IReadOnlyList<Station> All => s_all;

        /// <summary>The station whose def has this id (kiln, smelter, sawmill, nailpress, bench), or null.</summary>
        public static Station Find(string id)
        {
            for (int i = 0; i < s_all.Count; i++)
            {
                var st = s_all[i];
                if (st != null && st.def != null && st.def.id == id) return st;
            }
            return null;
        }

        /// <summary>Whether any station claims this loot where it lies (<see cref="Holds"/>). Carriers and the loot cue leave it alone.</summary>
        public static bool AnyHolds(LootPickup p)
        {
            for (int i = 0; i < s_all.Count; i++)
                if (s_all[i] != null && s_all[i].Holds(p)) return true;
            return false;
        }

        /// <summary>Whether a point is on a built station's intake (LootLanding never moves loot on or off one).</summary>
        public static bool AnyIntakeAt(Vector3 at)
        {
            for (int i = 0; i < s_all.Count; i++)
            {
                var st = s_all[i];
                if (st != null && st.Built && st.OnIntake(at)) return true;
            }
            return false;
        }

        [SerializeField] StationDef def;
        [Tooltip("The station itself (hidden until built): its look and its collider. The anchors sit beside it, on the pad.")]
        [SerializeField] GameObject body;
        [Tooltip("Centre of the intake, where input is set down (on the pad in front of the body).")]
        [SerializeField] Transform intake;
        [Tooltip("Where captured input flies to and outputs come out from.")]
        [SerializeField] Transform mouth;
        [Tooltip("Where outputs land: off the intake, beside the body.")]
        [SerializeField] Transform output;
        [Tooltip("Worked stations: where a worker stands for each spot.")]
        [SerializeField] Transform[] workSpots;
        [Tooltip("The farthest an output lands from the output point (at most MaxOutputSpread): a station beside a grave or an intake keeps it small.")]
        [SerializeField, Range(0.05f, MaxOutputSpread)] float outputSpread = MaxOutputSpread;
        [SerializeField, Min(0.1f)] float intakeRadius = 0.9f;
        [Tooltip("How far past the intake's edge a toss may be aimed and still land on it (PlayerVerbs.Toss).")]
        [SerializeField, Min(0f)] float tossSnapMargin = 1.0f;
        [Tooltip("How far behind the intake's centre (toward the body) the porch side starts: about the body's front face.")]
        [SerializeField, Min(0f)] float porchBack = 0.7f;
        [Tooltip("Seconds for a captured piece to fly in.")]
        [SerializeField, Min(0.05f)] float drawSeconds = 0.4f;
        [Tooltip("The mouth's renderers: cold material when idle (hidden if none), hot (emissive) while working.")]
        [SerializeField] Renderer[] mouthGlow;
        [SerializeField] Material coldMaterial;
        [SerializeField] Material hotMaterial;
        [Tooltip("Renderers shown only while hot (a fake light pool, say).")]
        [SerializeField] Renderer[] hotGlow;
        [Tooltip("Runs while hot (chimney smoke, sawdust).")]
        [SerializeField] ParticleSystem smoke;
        [Tooltip("A burst at the mouth as each output comes out.")]
        [SerializeField] ParticleSystem burst;
        [SerializeField] SoundId intakeSound = SoundId.LandWood;
        [SerializeField] SoundId outputSound = SoundId.LootPopsOut;
        [Tooltip("The graves' green summon magic, for the body's arrival.")]
        [SerializeField] Material summonMaterial;

        struct Feeding
        {
            public LootPickup Pickup;
            public Vector3 Start;
            public float T;
        }

        /// <summary>The farthest an output may land from <see cref="OutputPoint"/> (a station's own <see cref="OutputSpread"/> is at most this).</summary>
        public const float MaxOutputSpread = 0.22f;
        /// <summary>Delay of a summon held over from the Day, so it plays with the graves' wave.</summary>
        const float SummonAtNightfall = 0.35f;
        /// <summary>How long the glow keeps going after the last job or blow, so it doesn't blink between jobs.</summary>
        const float HotHold = 0.35f;

        readonly List<Feeding> _feeding = new();
        StationCore _core;
        object[] _claims;
        bool _hot, _hotInit, _summonPending;
        float _hotHold;
        Collider _bodyCollider; // cached: WorkPoint is read every frame per working crafter
        int _outputs;

        public StationDef Def => def;

        /// <summary>The rules, made from the def on first use.</summary>
        public StationCore Core
        {
            get
            {
                if (_core == null && def != null)
                {
                    _core = new StationCore(def.ToRecipe());
                    _claims = new object[Mathf.Max(1, def.maxSlots)];
                }
                return _core;
            }
        }

        public bool Built { get; private set; }
        public Vector3 IntakeCentre => intake != null ? intake.position : transform.position;
        public float IntakeRadius => intakeRadius;
        /// <summary>The farthest this station's outputs land from <see cref="OutputPoint"/>.</summary>
        public float OutputSpread => outputSpread;
        public Vector3 OutputPoint => output != null ? output.position : transform.position + transform.right * 2f;
        protected Vector3 MouthPoint => mouth != null ? mouth.position : IntakeCentre + Vector3.up;
        protected GameObject Body => body;
        bool Worked => def != null && def.mode == StationMode.Worked;

        /// <summary>Whether a point is on the intake (flat distance from its centre).</summary>
        public bool OnIntake(Vector3 p)
        {
            var d = p - IntakeCentre;
            d.y = 0f;
            return d.sqrMagnitude <= intakeRadius * intakeRadius;
        }

        /// <summary>The input slot this loot would go into and the units it would add, or -1 if the station doesn't take it.</summary>
        int InputOf(LootDef item, out int units)
        {
            units = 0;
            var m = StationIntake.Classify(item);
            if (m == MaterialKind.None || Core == null) return -1;
            int input = Core.InputFor(m);
            if (input < 0) return -1;
            units = (int)System.Math.Floor(item.materialUnits * Core.Recipe.inputs[input].unitsPerMaterialUnit + 1e-9);
            return units > 0 ? input : -1;
        }

        /// <summary>
        /// Whether this loot is the station's while it lies where it is: input resting on the intake of a built, accepting
        /// station (about to be drawn in, or refused and waiting for room). Carriers leave it alone, both the brain's
        /// search and walk-past auto-collect. In overtime (accepting only with the keep node) no room opens for a timed
        /// station, so only a piece that fits now is the station's; a refused one is ordinary loot for the portal again.
        /// </summary>
        public bool Holds(LootPickup p)
        {
            if (p == null || !Built || Core == null || !Core.Accepting || !isActiveAndEnabled) return false;
            if (!OnIntake(p.transform.position)) return false;
            int input = InputOf(p.Item.Def, out int units);
            if (input < 0) return false;
            // A worked station keeps being worked in overtime, so room opens as crafts finish: a refused piece stays its
            // own (the kiln's overtime case, where no room ever opens, is the only one that lets go).
            if (Core.StartsJobs || Worked) return true;
            return units <= Core.Room(input);
        }

        /// <summary>Whether carriers bring input here now: built and accepting, and in overtime only with the keep node.</summary>
        public bool TakesDeliveries
        {
            get
            {
                if (!Built || Core == null || !isActiveAndEnabled) return false;
                var s = GameSession.Current;
                bool overtime = s != null && s.Clock != null && s.Clock.Phase == NightPhase.Overtime;
                return Minions.DeliveryRules.SmelterTakesDeliveries(Core.Accepting, overtime, Keeps(s));
            }
        }

        /// <summary>Units of <paramref name="m"/> that would still go in now (0 unbuilt, not accepting, or not an input).</summary>
        public int RoomFor(MaterialKind m)
        {
            if (!Built || Core == null) return 0;
            int input = Core.InputFor(m);
            return input < 0 ? 0 : Core.Room(input);
        }

        /// <summary>Whether the input stays in through dawn and goes in during overtime: the def's keep node is owned.</summary>
        public bool Keeps(GameSession s) => s != null && s.Stats != null && def != null && s.Stats.GetInt(def.keepStat) >= 1;

        /// <summary>
        /// Whether the intake takes loads in this phase: Running, or Overtime with the keep node. Every claim on the intake
        /// (capture, <see cref="Holds"/>, <see cref="TossLandsOnIntake"/>, carriers' deliveries) follows
        /// <see cref="StationCore.Accepting"/>, which this sets.
        /// </summary>
        public static bool AcceptsIn(NightPhase phase, bool keep) =>
            phase == NightPhase.Running || (phase == NightPhase.Overtime && keep);

        // ───────────────────────────── the forgiving set-down ─────────────────────────────

        /// <summary>The flat direction from the body out over the intake (the porch side).</summary>
        Vector3 PorchOut
        {
            get
            {
                var d = IntakeCentre - (body != null ? body.transform.position : transform.position);
                d.y = 0f;
                return d.sqrMagnitude > 1e-4f ? d.normalized : Vector3.zero;
            }
        }

        /// <summary>A point on the porch side: no further back than porchBack behind the intake's centre.</summary>
        public bool OnPorchSide(Vector3 p)
        {
            var o = PorchOut;
            if (o == Vector3.zero) return true;
            var d = p - IntakeCentre;
            d.y = 0f;
            return Vector3.Dot(d, o) >= -porchBack;
        }

        /// <summary>
        /// The smelter's forgiving set-down, for any station: a toss of input aimed within tossSnapMargin of the intake's
        /// edge on the porch side, or thrown from the porch side (<paramref name="from"/>) while looking at the station
        /// or its pad (<paramref name="lookedAt"/>), lands on the intake while it accepts (in overtime only with the keep
        /// node).
        /// </summary>
        public bool TossLandsOnIntake(LootDef item, Vector3 aimed, Collider lookedAt, Vector3 from)
        {
            if (item == null || !Built || Core == null || !Core.Accepting || !isActiveAndEnabled) return false;
            if (InputOf(item, out _) < 0) return false;
            if (lookedAt != null && OnPorchSide(from) && lookedAt.GetComponentInParent<Station>() == this) return true;
            if (!OnPorchSide(aimed)) return false;
            var d = aimed - IntakeCentre;
            d.y = 0f;
            float r = intakeRadius + tossSnapMargin;
            return d.sqrMagnitude <= r * r;
        }

        /// <summary>
        /// Where a toss onto the intake lands: its centre, or the first spot of LootLanding's spiral that is clear of other
        /// loot and well inside the intake (so a pile spreads instead of stacking).
        /// </summary>
        public Vector3 IntakeLanding(LootPickup self)
        {
            var c = IntakeCentre;
            float inside = intakeRadius * 0.7f;
            for (int k = 0; k <= LootLanding.Steps; k++)
            {
                var at = k == 0 ? c : c + LootLanding.Offset(k);
                var d = at - c;
                d.y = 0f;
                if (d.sqrMagnitude > inside * inside) continue;
                if (LootLanding.Clear(at, self)) return at;
            }
            return c;
        }

        // ───────────────────────────── worked mode (IWorkTarget) ─────────────────────────────

        public WorkKind Kind => WorkKind.Craft;
        public string Label => def != null ? Loc.Get(def.nameKey) : name;

        /// <summary>The job the player would work (the first spot nobody has claimed): 0..1.</summary>
        public float Progress
        {
            get
            {
                if (!Worked || Core == null) return 0f;
                int spot = SpotFor(null);
                return spot >= 0 ? Core.SlotProgress(spot) : 0f;
            }
        }

        /// <summary>Worked only: built, the night on (Running or Overtime), and a job under way or the stock for one.</summary>
        public bool IsWorkable
        {
            get
            {
                if (!Worked || !Built || Core == null || !isActiveAndEnabled) return false;
                var s = GameSession.Current;
                if (s == null || s.Clock == null || !s.Clock.IsWorkingNight) return false;
                for (int i = 0; i < Core.Slots; i++) if (Core.CanWork(i)) return true;
                return false;
            }
        }

        /// <summary>Whether this station is worked by hand or by crafters (not timed): the player can aim at it.</summary>
        public bool IsWorked => Worked;

        /// <summary>The middle of the station's body (what the player and crafters aim at): its collider's centre, else the mouth.</summary>
        public Vector3 WorkPoint
        {
            get
            {
                if (_bodyCollider == null && body != null) _bodyCollider = body.GetComponent<Collider>();
                var c = _bodyCollider;
                return c != null && c.enabled && c.gameObject.activeInHierarchy ? c.bounds.center : MouthPoint;
            }
        }

        /// <summary>True if <paramref name="c"/> is one of the station's own colliders (the pad is floor, not the station).</summary>
        public bool IsBody(Collider c) => c != null && body != null && c.transform.IsChildOf(body.transform);

        /// <summary>The player's work (no claim): the first workable spot nobody has claimed.</summary>
        public bool ApplyWork(float seconds, float speed) => ApplyWork(null, seconds, speed);

        /// <summary>
        /// Works the first workable spot whose claim is free or held by <paramref name="who"/> for seconds x speed x the
        /// def's speed stat (applied here once, for every worker: never multiply it again). True on the call that
        /// finishes a job (its output drops at once).
        /// </summary>
        public bool ApplyWork(object who, float seconds, float speed)
        {
            if (!IsWorkable || seconds <= 0f || speed <= 0f) return false;
            int spot = SpotFor(who);
            if (spot < 0) return false;
            float mult = GameSession.Current.Stats.Get(def.speedStat);
            if (mult <= 0f) mult = 1f;
            _hotHold = HotHold;
            int done = Core.Work(spot, seconds, speed * mult);
            for (int i = 0; i < done; i++) PopOutput();
            return done > 0;
        }

        /// <summary>
        /// The spot <paramref name="who"/> has claimed, if workable; else the first workable spot that is free (or its
        /// own), or -1. The player (no claim) helps at any workable spot when none is free.
        /// </summary>
        int SpotFor(object who)
        {
            if (Core == null) return -1;
            if (who != null)
                for (int i = 0; i < Core.Slots; i++)
                    if (ReferenceEquals(_claims[i], who) && Core.CanWork(i)) return i;
            for (int i = 0; i < Core.Slots; i++)
            {
                if (!Core.CanWork(i)) continue;
                var c = _claims[i];
                if (c == null || IsGone(c) || ReferenceEquals(c, who)) return i;
            }
            if (who == null)
                for (int i = 0; i < Core.Slots; i++)
                    if (Core.CanWork(i)) return i;
            return -1;
        }

        static bool IsGone(object o) => o is Object u && u == null;

        /// <summary>A worker takes a spot: the one it already holds, else the first workable spot nobody holds; -1 when none.</summary>
        public int ClaimSpot(object who)
        {
            if (who == null || !Worked || Core == null) return -1;
            for (int i = 0; i < Core.Slots; i++) if (ReferenceEquals(_claims[i], who)) return i;
            for (int i = 0; i < Core.Slots; i++)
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
            if (_claims == null) return;
            for (int i = 0; i < _claims.Length; i++)
                if (ReferenceEquals(_claims[i], who)) _claims[i] = null;
        }

        /// <summary>Where a worker stands for spot <paramref name="i"/> (the last anchor past the end; the intake without any).</summary>
        public Transform WorkSpot(int i)
        {
            if (workSpots == null || workSpots.Length == 0) return intake != null ? intake : transform;
            return workSpots[Mathf.Clamp(i, 0, workSpots.Length - 1)];
        }

        // ───────────────────────────── the scene side ─────────────────────────────

        protected virtual void Awake()
        {
            if (body != null) body.SetActive(false);
            SetHotState(false);
        }

        protected virtual void OnEnable()
        {
            if (!s_all.Contains(this)) s_all.Add(this);
        }

        protected virtual void OnDisable() => s_all.Remove(this);

        protected virtual void Update()
        {
            var s = GameSession.Current;
            if (def == null || Core == null || s == null || s.Clock == null || s.Stats == null) return;

            var phase = s.Clock.Phase;
            bool night = phase == NightPhase.Running || phase == NightPhase.Overtime;
            bool built = s.Stats.GetInt(def.builtStat) >= 1;
            if (built != Built) SetBuilt(built, night);
            if (!Built) return;
            // Bought by day: the body is already there for the night's NavMesh bake; its arrival plays as the night
            // starts, with the graves' summon wave.
            if (_summonPending && phase == NightPhase.Running)
            {
                _summonPending = false;
                Summon(SummonAtNightfall);
            }

            float dt = Time.deltaTime;
            Core.Slots = Mathf.Max(1, s.Stats.GetInt(def.slotsStat));
            Core.Accepting = AcceptsIn(phase, Keeps(s));
            Core.StartsJobs = phase == NightPhase.Running;
            if (Core.Accepting) CaptureFromIntake();
            DrawIn(dt);

            if (!Worked && night && !s.Clock.Orienting)
            {
                float speed = s.Stats.Get(def.speedStat);
                if (speed <= 0f) speed = 1f;
                int done = Core.Tick(dt, speed);
                for (int i = 0; i < done; i++) PopOutput();
                if (Core.Busy > 0) _hotHold = HotHold;
            }
            // Only hot at night: a job kept by the keep node sits in the station all Day without glowing.
            _hotHold -= dt;
            SetHotState(night && _hotHold > 0f);
        }

        void SetBuilt(bool built, bool night)
        {
            Built = built;
            _summonPending = false;
            OnBuiltChanged(built);
            if (body == null) return;
            if (!built) { body.SetActive(false); return; }
            // Active (and its collider) at once, at full scale, so the night's NavMesh bake sees it; the summon, which
            // starts it at scale zero, waits for the night unless it is night already.
            body.SetActive(true);
            if (night) Summon(0.1f);
            else _summonPending = true;
        }

        void Summon(float delay)
        {
            if (!Application.isPlaying || summonMaterial == null || body == null) return;
            var old = body.GetComponent<GraveSummon>();
            if (old != null) DestroyImmediate(old);
            GraveSummon.Appear(body, summonMaterial, delay);
        }

        /// <summary>Input resting on the intake goes in while it fits whole; anything else, or what doesn't fit, stays.</summary>
        void CaptureFromIntake()
        {
            var loose = LootPickup.Loose;
            for (int i = loose.Count - 1; i >= 0; i--)
            {
                var p = loose[i];
                if (!OnIntake(p.transform.position)) continue;
                var m = StationIntake.Classify(p.Item.Def);
                if (m == MaterialKind.None || !Core.TryAdd(m, p.Item.Def.materialUnits)) continue;
                GraveyardShift.Gameplay.Audio.GameAudio.Play(intakeSound, MouthPoint);
                p.Offer();
                var trail = p.GetComponent<TrailRenderer>(); // Offer lights the portal's green trail; not here
                if (trail != null) { trail.emitting = false; trail.Clear(); }
                _feeding.Add(new Feeding { Pickup = p, Start = p.transform.position, T = 0f });
            }
        }

        void DrawIn(float dt)
        {
            var to = MouthPoint;
            for (int i = _feeding.Count - 1; i >= 0; i--)
            {
                var f = _feeding[i];
                if (f.Pickup == null || !f.Pickup.IsOffered) { _feeding.RemoveAt(i); continue; }
                f.T = Mathf.Min(1f, f.T + dt / drawSeconds);
                float t = f.T * f.T; // a little hop, then fast in
                var tr = f.Pickup.transform;
                tr.position = Vector3.Lerp(f.Start, to, t) + Vector3.up * Mathf.Sin(f.T * Mathf.PI) * 0.35f;
                tr.localScale = Vector3.one * Mathf.Lerp(1f, 0.3f, t);
                _feeding[i] = f;
                if (f.T >= 1f)
                {
                    LootPickup.Release(f.Pickup);
                    _feeding.RemoveAt(i);
                }
            }
        }

        void PopOutput()
        {
            if (def.outputItem == null) return;
            // A fixed spread (golden angle), no RNG stream: outputs don't stack on one spot. At most outputSpread.
            float a = _outputs * 2.39996f, r = (0.07f + 0.075f * (_outputs % 3)) * (outputSpread / MaxOutputSpread);
            _outputs++;
            var land = OutputPoint + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
            var pickup = LootPickup.Spawn(new LootItem(def.outputItem), MouthPoint, land);
            GraveyardShift.Gameplay.Audio.GameAudio.Play(outputSound, MouthPoint);
            if (burst != null)
            {
                burst.transform.position = MouthPoint;
                burst.Emit(16);
            }
            OnOutput(pickup);
        }

        void SetHotState(bool hot)
        {
            if (hot == _hot && Application.isPlaying && _hotInit) return;
            _hotInit = true;
            _hot = hot;
            SetHot(hot);
        }

        // ───────────────────────────── hooks ─────────────────────────────

        /// <summary>An output has just been spawned (a subclass heats an ingot, fills a crate).</summary>
        protected virtual void OnOutput(LootPickup p) { }

        /// <summary>
        /// The station turned hot or cold (only ever hot while Running or Overtime). The base swaps the mouth's material
        /// (no material for a state hides it), shows the hot-only renderers and runs the smoke.
        /// </summary>
        protected virtual void SetHot(bool hot)
        {
            var m = hot ? hotMaterial : coldMaterial;
            if (mouthGlow != null)
                foreach (var r in mouthGlow)
                {
                    if (r == null) continue;
                    r.enabled = m != null;
                    if (m != null) r.sharedMaterial = m;
                }
            if (hotGlow != null)
                foreach (var r in hotGlow)
                    if (r != null) r.enabled = hot;
            if (smoke != null)
            {
                if (hot && !smoke.isEmitting) smoke.Play(true);
                else if (!hot && smoke.isEmitting) smoke.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
        }

        /// <summary>The built stat changed (bought, or a run without it loaded).</summary>
        protected virtual void OnBuiltChanged(bool built) { }

        /// <summary>Whether the station is hot now (glowing, smoking).</summary>
        public bool IsHot => _hot;

        // ───────────────────────────── the HUD ─────────────────────────────

        readonly StringBuilder _sb = new(96);
        string _status, _needs;
        long _statusKey = long.MinValue, _needsKey = long.MinValue;

        /// <summary>
        /// The HUD's status line ("Charcoal Kiln: 3/8 Wood · working"). Cached: rebuilt only when what it shows changes
        /// (phase, built, keep, accepting, stock, jobs, the shown progress, the language).
        /// </summary>
        public string Status()
        {
            if (def == null || Core == null) return string.Empty;
            var s = GameSession.Current;
            var phase = s != null && s.Clock != null ? s.Clock.Phase : NightPhase.Day;
            bool keep = Keeps(s);
            long key = StateKey(phase, keep);
            if (key == _statusKey && _status != null) return _status;
            _statusKey = key;
            _status = BuildStatus(phase, keep);
            return _status;
        }

        string BuildStatus(NightPhase phase, bool keep)
        {
            string stationName = Loc.Get(def.nameKey);
            if (!Built) return Loc.Format("station.status.unbuilt", ("name", stationName));
            bool empty = Empty;
            if (phase != NightPhase.Running && phase != NightPhase.Overtime)
                return keep && !empty
                    ? Loc.Format("station.status.kept", ("name", stationName), ("contents", Contents()))
                    : Loc.Format("station.status.idle", ("name", stationName));
            string line = empty
                ? Loc.Format("station.status.empty", ("name", stationName))
                : Loc.Format("station.status.stock", ("name", stationName), ("contents", Contents()));
            int busy = Core.Busy;
            if (busy > 0)
                line += Worked
                    ? Loc.Format("station.status.suffix.progress", ("percent", Mathf.RoundToInt(BestProgress() * 100f)))
                    : Loc.Format("station.status.suffix.working", ("jobs", busy));
            if (AnyInputFull()) line += Loc.Get("station.status.suffix.full");
            if (phase == NightPhase.Overtime)
                line += Core.Accepting ? Loc.Get("station.status.suffix.storing") : Loc.Get("station.status.suffix.closed");
            return line;
        }

        /// <summary>"3/8 Wood · 1/8 Charcoal": each input's stock against what it holds.</summary>
        string Contents()
        {
            _sb.Clear();
            var inputs = Core.Recipe.inputs;
            for (int i = 0; i < inputs.Length; i++)
            {
                if (i > 0) _sb.Append(Loc.Get("station.status.separator"));
                _sb.Append(Loc.Format("station.status.input", ("units", ItemsShown(Core.Units(i), inputs[i].unitsPerMaterialUnit)),
                    ("capacity", ItemsShown(inputs[i].capacity, inputs[i].unitsPerMaterialUnit)),
                    ("material", OrderCopy.MaterialName(inputs[i].material, inputs[i].capacity))));
            }
            return _sb.ToString();
        }

        /// <summary>
        /// An input's units shown as items: the smelter counts charcoal as 2 fuel units, but the player counts pieces, so
        /// 6 units show as "3" and an odd unit as a half ("2.5"). Inputs with one unit per item show the units as they are.
        /// </summary>
        static string ItemsShown(int units, int unitsPerItem)
        {
            if (unitsPerItem <= 1) return units.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return (units / (float)unitsPerItem).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// What a built station is missing before a job can start ("Needs 1 Wood"), or null when one can (or one is
        /// under way, or it isn't built). Cached: rebuilt only when what is missing changes.
        /// </summary>
        public string NeedsLine()
        {
            if (def == null || Core == null || !Built || Core.Busy > 0) return null;
            var inputs = Core.Recipe.inputs;
            long key = Loc.Generation;
            bool missing = false;
            for (int i = 0; i < inputs.Length; i++)
            {
                int m = Mathf.Max(0, inputs[i].perJob - Core.Units(i));
                if (m > 0) missing = true;
                key = key * 31 + m;
            }
            if (!missing) return null;
            if (key == _needsKey && _needs != null) return _needs;
            _needsKey = key;
            _sb.Clear();
            for (int i = 0; i < inputs.Length; i++)
            {
                int m = inputs[i].perJob - Core.Units(i);
                if (m <= 0) continue;
                int per = Mathf.Max(1, inputs[i].unitsPerMaterialUnit);
                m = (m + per - 1) / per; // missing units as whole items: 1 missing fuel unit is "1 Charcoal"
                if (_sb.Length > 0) _sb.Append(Loc.Get("station.needs.separator"));
                _sb.Append(Loc.Format("station.needs.part", ("n", m), ("material", OrderCopy.MaterialName(inputs[i].material, m))));
            }
            _needs = Loc.Format("station.needs.line", ("what", _sb.ToString()));
            return _needs;
        }

        long StateKey(NightPhase phase, bool keep)
        {
            long k = Loc.Generation;
            k = k * 7 + (int)phase;
            k = k * 2 + (Built ? 1 : 0);
            k = k * 2 + (keep ? 1 : 0);
            k = k * 2 + (Core.Accepting ? 1 : 0);
            k = k * 31 + Core.Busy;
            for (int i = 0; i < Core.Recipe.inputs.Length; i++) k = k * 257 + Core.Units(i);
            if (Worked) k = k * 101 + Mathf.RoundToInt(BestProgress() * 100f);
            return k;
        }

        bool Empty
        {
            get
            {
                if (Core.Busy > 0) return false;
                for (int i = 0; i < Core.Recipe.inputs.Length; i++) if (Core.Units(i) > 0) return false;
                return true;
            }
        }

        bool AnyInputFull()
        {
            var inputs = Core.Recipe.inputs;
            for (int i = 0; i < inputs.Length; i++) if (Core.Units(i) >= inputs[i].capacity) return true;
            return false;
        }

        float BestProgress()
        {
            float best = 0f;
            for (int i = 0; i < Core.Slots; i++) best = Mathf.Max(best, Core.SlotProgress(i));
            return best;
        }

        // ───────────────────────────── dawn and the save ─────────────────────────────

        /// <summary>
        /// The night is over (NightController.EndNight, after the portal's flush): anything on its way in is already
        /// counted and goes; then the stock and every job are cleared unless the keep node is owned. Claims are dropped
        /// (the minions despawn).
        /// </summary>
        public void EndNight()
        {
            foreach (var f in _feeding)
                if (f.Pickup != null && f.Pickup.IsOffered) LootPickup.Release(f.Pickup);
            _feeding.Clear();
            if (Core == null) return;
            Core.EndNight(Keeps(GameSession.Current));
            Core.Accepting = false;
            if (_claims != null) for (int i = 0; i < _claims.Length; i++) _claims[i] = null;
            _hotHold = 0f;
            SetHotState(false);
            // Each night's outputs spread from the first spot again (the count is not in the save).
            _outputs = 0;
        }

        /// <summary>The station for the save: units per input and each slot's progress (negative = idle).</summary>
        public (int[] units, float[] progress) CaptureCore() => Core != null ? Core.Capture() : (System.Array.Empty<int>(), System.Array.Empty<float>());

        /// <summary>
        /// Continue (in the Day): the saved stock and jobs back, and the body up at once if it is built (no arrival
        /// summon: it was already standing).
        /// </summary>
        public void RestoreCore(int[] units, float[] progress)
        {
            if (Core == null) return;
            Core.Restore(units, progress);
            _outputs = 0;
            var s = GameSession.Current;
            bool built = s != null && s.Stats != null && s.Stats.GetInt(def.builtStat) >= 1;
            if (built && !Built)
            {
                SetBuilt(true, false);
                _summonPending = false;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        internal static void ResetStatics() => s_all.Clear();
    }
}
