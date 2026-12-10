using System;
using System.Collections.Generic;
using GraveyardShift.Core.Audio;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Powers;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Audio;
using GraveyardShift.Gameplay.Minions;
using GraveyardShift.Gameplay.Player;
using UnityEngine;

namespace GraveyardShift.Gameplay.Powers
{
    /// <summary>
    /// What a spell does to one target. Tasks 5 (the spectral tools) and 6 (Raise Dead) register the real ones through
    /// <see cref="Spellbook.Register"/>. The Spellbook gathers the candidates (graves and breakables) and asks
    /// <see cref="Accepts"/> for eligibility, so an effect never enumerates the world itself.
    /// </summary>
    public interface ISpellEffect
    {
        /// <summary>Whether the spell may take this target right now (a Grave or a Breakable). Called every frame while charging: allocate nothing.</summary>
        bool Accepts(UnityEngine.Object target);

        /// <summary>Casts the spell on the target. Its mana is already paid.</summary>
        void Play(UnityEngine.Object target, Spellbook book);
    }

    /// <summary>
    /// Optional, beside <see cref="ISpellEffect"/>: a last check at a target's turn, before its mana is taken. A target
    /// that fails it is skipped unpaid, like one that has gone bad (Raise Dead: no spot beside the grave can walk to the
    /// portal). Called once per turn, not per frame.
    /// </summary>
    public interface ISpellTurnCheck
    {
        bool CanPlayNow(UnityEngine.Object target);
    }

    /// <summary>
    /// The core seam of piece 2 (the powers made real), one component on the player: it charges a spell (a rune ring
    /// grows on the ground where the crosshair meets it), picks targets with <see cref="RingTargeting"/>, releases
    /// them one at a time a beat apart, taking each one's mana at its turn, and says why a cast was refused or cut
    /// short. It reads no input itself: <see cref="PlayerInputAdapter"/>, tests and the HUD call its verbs
    /// (<see cref="BeginCharge"/>, <see cref="Release"/>, <see cref="Cancel"/>).
    /// It also holds the minion type Raise Dead raises (<see cref="SelectedType"/>, cycled by <see cref="CycleMinionType"/>,
    /// Q). Not here: what a spell looks like or does (the effects), the minion cap (<see cref="CapRoom"/>, filled by
    /// RaiseDeadEffect) and the Grasp. No static state, so there is nothing to reset between scenes: the selected type
    /// starts as the Zombie Hauler with each run (each load of the scene), not each night.
    /// </summary>
    public sealed class Spellbook : MonoBehaviour
    {
        // Why-not keys (en.csv). WhyNot holds one of these.
        public const string WhyNoMana = "power.why.no_mana";
        public const string WhyCooldown = "power.why.cooldown";
        public const string WhyCap = "power.why.cap";
        public const string WhyNothing = "power.why.nothing";
        public const string WhyOvertime = "power.why.overtime";
        public const string WhyNotOwned = "power.why.not_owned";
        public const string WhyTool = "power.why.tool";
        public const string WhyNotNow = "power.why.not_now";
        public const string WhyMaxTargets = "power.why.max_targets";

        /// <summary>How long the last refusal is kept, seconds.</summary>
        public const float WhyHoldSeconds = 2f;

        [SerializeField] PlayerVerbs verbs;
        [SerializeField] NightController night;
        [SerializeField] Camera cam;
        [SerializeField] SpellLook shovelLook;
        [SerializeField] SpellLook axeLook;
        [SerializeField] SpellLook pickLook;
        [SerializeField] SpellLook raiseLook;
        [Tooltip("Additive particle materials and the rune for the ring (no lights).")]
        [SerializeField] Material glowMaterial;
        [SerializeField] Material hotMaterial;
        [SerializeField] Texture2D runeTexture;

        /// <summary>
        /// The room left under a spell's cap. int.MaxValue means no cap. Task 6 sets this for Raise Dead (the minion cap).
        /// This is the one place a cap plugs in.
        /// </summary>
        public Func<Spell, int> CapRoom = NoCap;
        static int NoCap(Spell _) => int.MaxValue;

        /// <summary>Test seam: when set, the ring centre is this point instead of the crosshair's.</summary>
        public Vector3? AimOverride;

        /// <summary>The last spell cast (an event for the HUD, the audio and tests).</summary>
        public event Action<Spell> Cast;

        public bool IsCharging { get; private set; }
        public Spell Charging { get; private set; }
        public float RingRadius { get; private set; }
        public Vector3 RingCentre { get; private set; }
        /// <summary>0 at the tap size, 1 at full range.</summary>
        public float ChargeFraction { get; private set; }
        /// <summary>The targets a release would take right now, nearest the ring's centre first.</summary>
        public IReadOnlyList<IWorkTarget> PreviewTargets => _preview;
        public Cooldowns Cooldowns { get; } = new();
        /// <summary>Targets released and not yet played.</summary>
        public int QueuedCount => _queue.Count - _queueHead;
        public ChargeRing Ring => _ring;

        /// <summary>
        /// The minion type Raise Dead raises: the one picked with Q while it is owned, else the Zombie Hauler (a type the
        /// run no longer owns, as after loading an older save). Starts as the Hauler each run.
        /// </summary>
        public MinionRole SelectedType
        {
            get
            {
                var s = S;
                return s != null ? MinionTypes.Valid(s.Stats, _selectedType) : MinionRole.Hauler;
            }
        }

        /// <summary>Fires when Q picks another type (the HUD and the first-use prompt listen).</summary>
        public event Action<MinionRole> MinionTypeChanged;

        /// <summary>
        /// Q: the next owned minion type, wrapping round (<see cref="MinionTypes.Next"/>). Works at any time, while charging
        /// too (the cast raises the type selected when each grave's turn comes). Returns the type now selected.
        /// </summary>
        public MinionRole CycleMinionType()
        {
            var s = S;
            if (s == null) return MinionRole.Hauler;
            var was = SelectedType;
            _selectedType = MinionTypes.Next(s.Stats, was);
            if (_selectedType != was)
            {
                s.MarkPromptUsed(FirstUsePrompts.NextMinion); // one cycle teaches the key
                MinionTypeChanged?.Invoke(_selectedType);
            }
            return _selectedType;
        }

        MinionRole _selectedType = MinionRole.Hauler;

        /// <summary>The last refusal as a Loc key, held for <see cref="WhyHoldSeconds"/>; null when there is none (or it has expired).</summary>
        public string WhyNot => _whyKey != null && Time.time < _whyUntil ? _whyKey : null;
        /// <summary>For a cut-short cast: how many were taken and how many were eligible in the ring (-1 when the refusal has no numbers).</summary>
        public int WhyTaken { get; private set; } = -1;
        public int WhyEligible { get; private set; } = -1;

        struct Queued { public UnityEngine.Object Target; public float At; public float Cost; public Spell Spell; }

        readonly ISpellEffect[] _effects = new ISpellEffect[Enum.GetValues(typeof(Spell)).Length];
        readonly List<Vector3> _pos = new();
        readonly List<bool> _elig = new();
        readonly List<UnityEngine.Object> _cand = new();
        readonly List<int> _picked = new();
        readonly List<IWorkTarget> _preview = new();
        readonly List<Queued> _queue = new();
        int _queueHead;
        int _queueTotal, _queuePlayed, _queueEligible;
        string _queueSkipKey;
        ChargeRing _ring;
        Equip _chargedWith;
        float _chargeT;
        bool _fullCueDone;
        bool _wasWorking;
        string _whyKey;
        float _whyUntil;

        static GameSession S => GameSession.Current;

        void Awake()
        {
            if (verbs == null) verbs = GetComponent<PlayerVerbs>();
            if (cam == null) cam = GetComponentInChildren<Camera>();
            var go = new GameObject("ChargeRing");
            go.transform.SetParent(transform, false);
            _ring = go.AddComponent<ChargeRing>();
            _ring.Init(glowMaterial, hotMaterial, runeTexture);
        }

        void Start()
        {
            if (night == null) night = FindFirstObjectByType<NightController>();
        }

        void Update() => Tick(Time.deltaTime);

        // ───────────────────────────── the seam ─────────────────────────────

        /// <summary>Registers (or, with null, removes) what a spell does to a target.</summary>
        public void Register(Spell spell, ISpellEffect effect) => _effects[(int)spell] = effect;

        public ISpellEffect EffectOf(Spell spell) => _effects[(int)spell];

        /// <summary>The look asset of a spell (the spectral tools read their timing and shape from it).</summary>
        public SpellLook Look(Spell spell) => LookOf(spell);
        public Material GlowMaterial => glowMaterial;
        public Material HotMaterial => hotMaterial;
        public Texture2D RuneTexture => runeTexture;

        /// <summary>The spell Cast picks from the tool in hand: Dig = Spectral Shovel, Axe = Spectral Axe, Pick = Spectral Pick, Hands = none.</summary>
        public Spell? SpellForEquipped()
        {
            if (verbs == null) return null;
            switch (verbs.Equipped)
            {
                case Equip.Digger: return Spell.SpectralShovel;
                case Equip.Axe: return Spell.SpectralAxe;
                case Equip.Pick: return Spell.SpectralPick;
                default: return null;
            }
        }

        static Equip ToolOf(Spell spell) => spell switch
        {
            Spell.SpectralShovel => Equip.Digger,
            Spell.SpectralAxe => Equip.Axe,
            Spell.SpectralPick => Equip.Pick,
            _ => Equip.Hands,
        };

        SpellLook LookOf(Spell spell) => spell switch
        {
            Spell.SpectralShovel => shovelLook,
            Spell.SpectralAxe => axeLook,
            Spell.SpectralPick => pickLook,
            _ => raiseLook,
        };

        /// <summary>
        /// For the Grasp (<see cref="PlayerVerbs.Pull"/>), which is not charged like the other spells: whether the spell's
        /// cooldown is over. The cooldowns stay in this one place, so the HUD and the why-not line read the same clock.
        /// </summary>
        public bool IsReady(Spell spell) => Cooldowns.Ready(spell, Time.time);

        /// <summary>Starts the spell's cooldown now, for the length its Cooldown stat gives (the Grasp starts it on letting go).</summary>
        public void StartCooldown(Spell spell)
        {
            var s = S;
            if (s != null) Cooldowns.Start(spell, Time.time, PowerLevers.Cooldown(s.Stats, spell));
        }

        /// <summary>Shows a why-not line (a Loc key such as <see cref="WhyCooldown"/>) for <see cref="WhyHoldSeconds"/>. Allocates nothing.</summary>
        public void ShowWhy(string key) => SetWhy(key);

        /// <summary>
        /// The Cast button went down: charges the spell for the tool in hand. Bare hands refuse: "take out the matching
        /// tool" once a spectral tool is owned, and nothing at all before that (spec: bare hands do nothing).
        /// </summary>
        public bool BeginCast()
        {
            var spell = SpellForEquipped();
            if (spell == null)
            {
                if (!InputGate.Blocked && AnySpectralToolOwned()) SetWhy(WhyTool);
                return false;
            }
            return BeginCharge(spell.Value);
        }

        bool AnySpectralToolOwned()
        {
            var s = S;
            return s != null && (PowerLevers.Owned(s.Stats, Spell.SpectralShovel) || PowerLevers.Owned(s.Stats, Spell.SpectralAxe)
                                 || PowerLevers.Owned(s.Stats, Spell.SpectralPick));
        }

        /// <summary>
        /// Starts charging a spell. Refuses (sets <see cref="WhyNot"/>, returns false) when the clock is not in the
        /// working night, the orientation hold is running, it is Night 0, input is blocked, the spell is not owned, the
        /// matching tool is not in hand, the spell is cooling down, its cap is full (Raise Dead's minion cap), or the pool
        /// cannot pay for even one target.
        /// </summary>
        public bool BeginCharge(Spell spell)
        {
            if (IsCharging) return false;
            var s = S;
            if (s == null || spell == Spell.Grasp) return false;
            if (InputGate.Blocked) return false;
            var clock = s.Clock;
            if (!clock.IsWorkingNight || clock.Orienting || (night != null && night.IsOnboardingNight)) return Refuse(WhyNotNow);
            if (spell == Spell.RaiseDead && clock.Phase == NightPhase.Overtime) return Refuse(WhyOvertime);
            if (!PowerLevers.Owned(s.Stats, spell)) return Refuse(WhyNotOwned);
            if (spell != Spell.RaiseDead && (verbs == null || verbs.Equipped != ToolOf(spell))) return Refuse(WhyTool);
            if (!Cooldowns.Ready(spell, Time.time)) return Refuse(WhyCooldown);
            if (CapRoom != null && CapRoom(spell) <= 0) return Refuse(WhyCap); // Raise Dead at the minion cap
            float cost = PowerLevers.Cost(s.Stats, spell);
            if (cost > 0f && !s.Mana.CanAfford(cost)) return Refuse(WhyNoMana);

            IsCharging = true;
            Charging = spell;
            _chargedWith = verbs != null ? verbs.Equipped : Equip.Hands;
            _chargeT = 0f;
            _fullCueDone = false;
            ChargeFraction = 0f;
            RingRadius = PowerLevers.TapRadius;
            RingCentre = AimPoint();
            _preview.Clear();
            _ring.Begin(RingCentre);
            GameAudio.Play(SoundId.GraspPull, RingCentre, 0.5f);
            return true;
        }

        /// <summary>The Cast button came up: picks the targets, starts the cooldown and queues them a stagger apart.</summary>
        public void Release()
        {
            if (!IsCharging) return;
            var s = S;
            var spell = Charging;
            // Last look at the ring as it is now.
            RingCentre = AimPoint();
            Gather(spell);
            IsCharging = false;
            _ring.End(true, ChargeFraction);
            if (s == null) { _preview.Clear(); return; }

            float cost = PowerLevers.Cost(s.Stats, spell);
            int inRing = EligibleInRing(RingRadius);
            var why = RingTargeting.Pick(RingCentre, RingRadius, _pos, _elig, PowerLevers.MaxTargets(s.Stats, spell),
                CapRoom != null ? CapRoom(spell) : int.MaxValue, cost, s.Mana.Current, _picked);
            _preview.Clear();

            int n = _picked.Count;
            // Every release starts the cooldown, whatever it hit (spec: it starts when the cast is released).
            Cooldowns.Start(spell, Time.time, PowerLevers.Cooldown(s.Stats, spell));
            if (n == 0)
            {
                SetWhy(WhyFor(why), 0, inRing);
                return;
            }
            if (why != CastShort.None) SetWhy(WhyFor(why), n, inRing);

            var look = LookOf(spell);
            float stagger = look != null ? Mathf.Max(0f, look.stagger) : 0.12f;
            float now = Time.time;
            if (QueuedCount == 0) { _queue.Clear(); _queueHead = 0; _queueTotal = 0; _queuePlayed = 0; _queueSkipKey = null; }
            for (int i = 0; i < n; i++)
                _queue.Add(new Queued { Target = _cand[_picked[i]], At = now + i * stagger, Cost = cost, Spell = spell });
            _queueTotal += n;
            _queueEligible = inRing;
            // A cast that took a target teaches its first-use prompt (the spell's, or Raise Dead's) for good.
            s.MarkPromptUsed(FirstUsePrompts.ForCast(spell));
            Cast?.Invoke(spell);
            Drain(now);
        }

        /// <summary>Drops the charge: nothing is spent, no cooldown starts.</summary>
        public void Cancel()
        {
            if (!IsCharging) return;
            IsCharging = false;
            _preview.Clear();
            _ring.End(false, 0f);
        }

        /// <summary>One frame (Update calls it; tests call it directly to measure allocation).</summary>
        public void Tick(float dt)
        {
            var s = S;
            bool working = s != null && s.Clock != null && s.Clock.IsWorkingNight;
            if (_wasWorking && !working)
            {
                // Clock-off: spells in flight and the charge are cleared, every cooldown is over.
                Cancel();
                _queue.Clear();
                _queueHead = 0;
                Cooldowns.Reset();
            }
            _wasWorking = working;
            if (!working) return;

            if (IsCharging)
            {
                bool stop = InputGate.Blocked
                    || (Charging != Spell.RaiseDead && (verbs == null || verbs.Equipped != _chargedWith))
                    || (Charging == Spell.RaiseDead && s.Clock.Phase == NightPhase.Overtime);
                if (stop) Cancel();
                else TickCharge(s, dt);
            }
            if (QueuedCount > 0) Drain(Time.time);
        }

        void TickCharge(GameSession s, float dt)
        {
            var spell = Charging;
            var look = LookOf(spell);
            float seconds = look != null ? look.chargeSeconds : 1.4f;
            float curve = look != null ? look.chargeCurve : 1.4f;
            _chargeT += dt;
            float k = seconds > 0f ? Mathf.Clamp01(_chargeT / seconds) : 1f;
            ChargeFraction = k;
            float max = Mathf.Max(PowerLevers.TapRadius, PowerLevers.Range(s.Stats, spell));
            RingRadius = Mathf.Lerp(PowerLevers.TapRadius, max, Mathf.Pow(k, Mathf.Max(0.05f, curve)));
            RingCentre = AimPoint();
            Gather(spell);
            Preview(s, spell);
            _ring.Tick(dt, RingCentre, RingRadius, k, look, Time.time);
            _ring.SetMarkers(_preview, _preview.Count, cam, look);
            if (k >= 1f && !_fullCueDone) { _fullCueDone = true; GameAudio.Play(SoundId.GraspCatch, RingCentre, 0.6f); }
        }

        // ───────────────────────────── targets ─────────────────────────────

        /// <summary>Every grave and breakable, with its flat position and whether the spell's effect takes it (and nobody else has claimed it).</summary>
        void Gather(Spell spell)
        {
            _pos.Clear();
            _elig.Clear();
            _cand.Clear();
            var effect = _effects[(int)spell];
            if (effect == null) return; // no effect registered: nothing is eligible
            float y = RingCentre.y;
            var graves = Grave.All;
            for (int i = 0; i < graves.Count; i++)
            {
                var g = graves[i];
                if (g == null) continue;
                var p = g.transform.position;
                if (Mathf.Abs(p.y - y) > PowerLevers.FloorReach) continue; // on another floor
                p.y = y;
                _pos.Add(p); _cand.Add(g); _elig.Add(g.ClaimedBy == null && effect.Accepts(g));
            }
            var breakables = WorkRegistry.Breakables;
            for (int i = 0; i < breakables.Count; i++)
            {
                var b = breakables[i];
                if (b == null) continue;
                var p = b.transform.position;
                if (Mathf.Abs(p.y - y) > PowerLevers.FloorReach) continue;
                p.y = y;
                _pos.Add(p); _cand.Add(b); _elig.Add(b.ClaimedBy == null && effect.Accepts(b));
            }
        }

        int EligibleInRing(float radius)
        {
            float r2 = radius * radius;
            int n = 0;
            for (int i = 0; i < _pos.Count; i++)
                if (_elig[i] && (_pos[i] - RingCentre).sqrMagnitude <= r2) n++;
            return n;
        }

        /// <summary>Fills <see cref="PreviewTargets"/>: what a release would take right now (mana, max targets and cap room included).</summary>
        void Preview(GameSession s, Spell spell)
        {
            _preview.Clear();
            RingTargeting.Pick(RingCentre, RingRadius, _pos, _elig, PowerLevers.MaxTargets(s.Stats, spell),
                CapRoom != null ? CapRoom(spell) : int.MaxValue, PowerLevers.Cost(s.Stats, spell), s.Mana.Current, _picked);
            for (int i = 0; i < _picked.Count; i++)
                if (_cand[_picked[i]] is IWorkTarget t) _preview.Add(t);
        }

        // ───────────────────────────── the stagger queue ─────────────────────────────

        void Drain(float now)
        {
            var s = S;
            while (_queueHead < _queue.Count && _queue[_queueHead].At <= now + 1e-4f)
            {
                var q = _queue[_queueHead++];
                PlayOne(s, q);
            }
            if (_queueHead >= _queue.Count)
            {
                _queue.Clear();
                _queueHead = 0;
                if (_queuePlayed < _queueTotal)
                    SetWhy(_queueSkipKey ?? WhyNothing, _queuePlayed, Mathf.Max(_queueEligible, _queueTotal));
                _queueTotal = 0;
                _queuePlayed = 0;
                _queueSkipKey = null;
            }
        }

        /// <summary>A target's turn: it must still be eligible and unclaimed, then its mana is taken and it plays. One that has gone bad is skipped, unpaid.</summary>
        void PlayOne(GameSession s, Queued q)
        {
            var effect = _effects[(int)q.Spell];
            bool alive = q.Target != null; // Unity's null: a destroyed object counts as gone
            bool ok = alive && effect != null && s != null && s.Clock.IsWorkingNight
                && !(q.Spell == Spell.RaiseDead && s.Clock.Phase == NightPhase.Overtime)
                && IsUnclaimed(q.Target) && effect.Accepts(q.Target)
                && !(effect is ISpellTurnCheck check && !check.CanPlayNow(q.Target));
            if (!ok)
            {
                _queueSkipKey ??= WhyNothing;
                return;
            }
            // The cap is checked again at each turn: an earlier cast still in its stagger may have filled it.
            if (CapRoom != null && CapRoom(q.Spell) <= 0)
            {
                _queueSkipKey = WhyCap;
                return;
            }
            if (q.Cost > 0f && !s.Mana.TrySpend(q.Cost))
            {
                _queueSkipKey = WhyNoMana;
                return;
            }
            _queuePlayed++;
            effect.Play(q.Target, this);
        }

        static bool IsUnclaimed(UnityEngine.Object o)
        {
            if (o is Grave g) return g.ClaimedBy == null;
            if (o is Breakable b) return b.ClaimedBy == null;
            return true;
        }

        // ───────────────────────────── aiming ─────────────────────────────

        /// <summary>
        /// Where the ring lies: the crosshair ray's hit on the ground or a collider within <see cref="PowerLevers.AimReach"/>;
        /// with no hit, the point that far along the ray, dropped to the ground.
        /// </summary>
        Vector3 AimPoint()
        {
            if (AimOverride.HasValue) return AimOverride.Value;
            if (cam == null) return transform.position;
            var ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            if (Physics.Raycast(ray, out var hit, PowerLevers.AimReach, ~0, QueryTriggerInteraction.Ignore))
                return OnTheGround(hit.point);
            return OnTheGround(ray.origin + ray.direction * PowerLevers.AimReach);
        }

        /// <summary>
        /// The ring lies on the ground, so a hit on a headstone, a trunk, the portal arch or a wall puts the centre on the
        /// ground under that point: the NavMesh height there (what the landing spots use), else the player's feet.
        /// </summary>
        Vector3 OnTheGround(Vector3 p)
        {
            if (UnityEngine.AI.NavMesh.SamplePosition(p, out var nav, 6f, UnityEngine.AI.NavMesh.AllAreas) && Mathf.Abs(nav.position.y - p.y) <= PowerLevers.FloorReach) p.y = nav.position.y;
            else p.y = transform.position.y;
            return p;
        }

        // ───────────────────────────── why not ─────────────────────────────

        bool Refuse(string key)
        {
            SetWhy(key);
            return false;
        }

        void SetWhy(string key, int taken = -1, int eligible = -1)
        {
            _whyKey = key;
            _whyUntil = Time.time + WhyHoldSeconds;
            WhyTaken = taken;
            WhyEligible = eligible;
        }

        static string WhyFor(CastShort why) => why switch
        {
            CastShort.Mana => WhyNoMana,
            CastShort.Cap => WhyCap,
            CastShort.MaxTargets => WhyMaxTargets,
            _ => WhyNothing,
        };
    }
}
