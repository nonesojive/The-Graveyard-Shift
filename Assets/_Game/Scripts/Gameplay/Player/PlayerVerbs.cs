using System;
using System.Collections.Generic;
using GraveyardShift.Core.Audio;
using GraveyardShift.Core.Night;
using GraveyardShift.Gameplay.Audio;
using GraveyardShift.Core.Stamina;
using GraveyardShift.Core.Stats;
using UnityEngine;

namespace GraveyardShift.Gameplay.Player
{
    /// <summary>
    /// The player's action seam. Input, tests and debug tools all call these verbs; gameplay logic never
    /// reads input devices directly.
    /// Equip: bare hands (always), and once bought the digging tool (graves only), the axe (wood) and the
    /// pickaxe (metal). Work: hold to keep swinging at the target under the crosshair; every stroke winds up,
    /// lands a blow that takes one chunk, and recovers (<see cref="Swing"/>, owner 2026-11-18).
    /// Loot (owner, 2026-11-18): nothing is picked up by walking over it any more. <see cref="PickUp"/> takes the
    /// item you're looking at (whatever is in your hand), <see cref="Toss"/> throws the top of your stack, and
    /// once learned, <see cref="Pull"/> (the Necromancer's Grasp) draws loose loot within reach into your hands.
    /// </summary>
    public sealed class PlayerVerbs : MonoBehaviour
    {
        [SerializeField] Camera cam;
        [SerializeField] float reach = 2.8f;
        [SerializeField] LayerMask workMask = ~0;
        [Tooltip("How far away loot can be picked up, and how far off the crosshair (degrees).")]
        [SerializeField] float pickupReach = 3.4f;
        [SerializeField] float pickupAngle = 14f;
        [Tooltip("How far ahead a toss lands.")]
        [SerializeField] float tossDistance = 3.2f;

        /// <summary>The workable thing under the crosshair this frame (grave or breakable), or null.</summary>
        public IWorkTarget Target { get; private set; }
        /// <summary>The loose loot the crosshair is on (E picks it up), or null. Read-only; it also gets the strong loot cue (LootCue.Focused).</summary>
        public LootPickup LookedAtLoot { get; private set; }
        public Equip Equipped { get; private set; } = Equip.Hands;
        /// <summary>True while a stroke is under way (drives the tool's animation).</summary>
        public bool IsWorking => _stroke.Active;
        /// <summary>Where the current stroke is (0..1, -1 idle); the blow lands at StrokeTimer.Impact.</summary>
        public float StrokePhase => _stroke.Phase;
        /// <summary>True while the Grasp is drawing loot in.</summary>
        public bool IsPulling { get; private set; }
        /// <summary>True when the target needs a different tool than the one in hand.</summary>
        public bool WrongTool => Target != null && !ToolRules.CanWork(Equipped, Target.Kind);

        /// <summary>A blow landed: what it hit, where, and what kind of thing it was (for the dirt / chips / sparks).</summary>
        public event Action<IWorkTarget, Vector3, WorkKind> Struck;

        /// <summary>
        /// The player's stamina (spec 2026-11-21-stamina-design): every blow spends it (<see cref="Swing"/>), so does a
        /// sprint (<see cref="FirstPersonMotor"/> reads it from here); exhausted, strokes come at
        /// <see cref="StaminaCore.ExhaustedStrokeFactor"/> of the rate. Ticked once a frame here; limits follow the
        /// stats (StaminaMax / StaminaCost / StaminaRegen); <see cref="NightController"/> refills it at nightfall. Same
        /// rules in the Day and the Night. Minions have none.
        /// </summary>
        public StaminaCore Stamina { get; } = new();

        readonly StrokeTimer _stroke = new();
        readonly List<LootPickup> _pulling = new();
        float _staminaMax = -1f, _staminaCost = -1f, _staminaRegen = -1f;
        IWorkTarget _strokeTarget;
        Vector3 _hitPoint;
        CarryStack _carry;
        int _lastToolTier, _lastAxeTier, _lastPickTier;

        static GameSession S => GameSession.Current;

        void Awake()
        {
            if (cam == null) cam = GetComponentInChildren<Camera>();
            _carry = GetComponent<CarryStack>();
        }

        void Update()
        {
            // The first digging tool you buy goes straight into your hand. So do the first axe and the first pickaxe.
            var stats = S != null ? S.Stats : null;
            int tier = stats != null ? stats.GetInt(StatId.ToolTier) : 0;
            int axe = stats != null ? stats.GetInt(StatId.AxeTier) : 0;
            int pick = stats != null ? stats.GetInt(StatId.PickTier) : 0;
            var was = Equipped;
            if (tier > 0 && _lastToolTier == 0 && Equipped == Equip.Hands) Equipped = Equip.Digger;
            if (axe > 0 && _lastAxeTier == 0) Equipped = Equip.Axe;
            if (pick > 0 && _lastPickTier == 0) Equipped = Equip.Pick;
            if (Equipped != was && Time.timeSinceLevelLoad > 1f) GameAudio.Play(SoundId.ToolEquip); // not the auto-equip of a loaded save
            _lastToolTier = tier;
            _lastAxeTier = axe;
            _lastPickTier = pick;
            SyncStaminaLimits(stats);
            Stamina.Tick(Time.deltaTime);
            Target = FindTarget(out _hitPoint);
            LookedAtLoot = FindLoot();
            LootCue.Focused = LookedAtLoot; // the loot that shows the strong cue (E would take it)
        }

        /// <summary>
        /// The stamina limits from the stats: three cached lookups a frame, <see cref="StaminaCore.SetLimits"/> only when
        /// one moved (a purchase). A config without the stamina bases keeps the core's defaults (100 / x1 / 25).
        /// </summary>
        void SyncStaminaLimits(StatSheet stats)
        {
            if (stats == null || stats.GetBase(StatId.StaminaMax) <= 0f) return;
            float max = stats.Get(StatId.StaminaMax), cost = stats.Get(StatId.StaminaCost), regen = stats.Get(StatId.StaminaRegen);
            if (max == _staminaMax && cost == _staminaCost && regen == _staminaRegen) return;
            _staminaMax = max;
            _staminaCost = cost;
            _staminaRegen = regen;
            Stamina.SetLimits(max, cost, regen);
        }

        void OnDisable()
        {
            if (LootCue.Focused != null && ReferenceEquals(LootCue.Focused, LookedAtLoot)) LootCue.Focused = null;
        }

        public bool Has(Equip tool) => tool switch
        {
            Equip.Hands => true,
            Equip.Digger => S != null && S.Stats != null && S.Stats.GetInt(StatId.ToolTier) > 0,
            Equip.Axe => S != null && S.Stats != null && S.Stats.GetInt(StatId.AxeTier) > 0,
            Equip.Pick => S != null && S.Stats != null && S.Stats.GetInt(StatId.PickTier) > 0,
            _ => false,
        };

        public void Select(Equip tool)
        {
            if (!Has(tool) || tool == Equipped) return;
            Equipped = tool;
            _stroke.Cancel();
            GameAudio.Play(SoundId.ToolEquip);
        }

        /// <summary>Next / previous owned tool (mouse wheel).</summary>
        public void Cycle(int direction)
        {
            const int count = 4;
            int i = (int)Equipped;
            for (int step = 0; step < count; step++)
            {
                i = ((i + (direction >= 0 ? 1 : -1)) % count + count) % count;
                if (Has((Equip)i)) { Select((Equip)i); return; }
            }
        }

        // ───────────────────────────── strokes ─────────────────────────────

        /// <summary>Strokes a second at swing 1, per tool: fists are quick, a big shovel takes a moment.</summary>
        public static float BaseStrokeRate(Equip tool) => tool switch
        {
            Equip.Hands => 1.8f,
            Equip.Digger => 1.25f,
            Equip.Axe => 1.2f,
            Equip.Pick => 1.05f,
            _ => 1f,
        };

        /// <summary>
        /// Call every frame with whether the work button is held. Each stroke that lands applies one chunk of work:
        /// power / base rate, so over a second power x swing of work is done (the same as the old hold-to-dig).
        /// Returns true on the frame a blow lands.
        /// </summary>
        public bool Swing(float dt, bool held)
        {
            var s = S;
            bool canWork = s != null && s.Clock.IsWorkingNight && Target != null && Target.IsWorkable && ToolRules.CanWork(Equipped, Target.Kind);
            if (!_stroke.Active && canWork) _strokeTarget = Target;
            bool holding = held && canWork && ReferenceEquals(Target, _strokeTarget);
            // Exhausted: the strokes slow to 60% until stamina is back to 30% (work never stops).
            float rate = BaseStrokeRate(Equipped) * (s != null ? SwingFor(Equipped, s.Stats) : 1f) * Stamina.StrokeFactor;
            bool wasActive = _stroke.Active;
            bool landed = _stroke.Tick(dt, holding, rate);
            if (!wasActive && (_stroke.Active || landed)) GameAudio.Play(SoundId.SwingWhoosh, default, Equipped == Equip.Hands ? 0.6f : 1f); // the wind-up
            if (!landed) return false;
            Stamina.SpendBlow(); // every blow costs, whatever it lands on

            // The blow: fresh raycast, the target may have broken or the player may have turned away.
            var target = Target = FindTarget(out _hitPoint);
            if (target == null || !target.IsWorkable || !ToolRules.CanWork(Equipped, target.Kind)) return false;
            target.ApplyWork(1f / BaseStrokeRate(Equipped), SpeedFor(Equipped, s.Stats));
            Struck?.Invoke(target, _hitPoint, target.Kind);
            return true;
        }

        /// <summary>
        /// Work the target for <paramref name="seconds"/> straight away, without strokes (tests and debug tools).
        /// Returns true if it did anything.
        /// </summary>
        public bool Work(float seconds)
        {
            var s = S;
            if (s == null || !s.Clock.IsWorkingNight) return false;
            var target = Target = FindTarget(out _hitPoint);
            if (target == null || !target.IsWorkable || !ToolRules.CanWork(Equipped, target.Kind)) return false;
            target.ApplyWork(seconds, SpeedFor(Equipped, s.Stats) * SwingFor(Equipped, s.Stats));
            return true;
        }

        /// <summary>Kept for tests and older callers: digging is working a grave.</summary>
        public bool Dig(float seconds) => Work(seconds);

        /// <summary>How big a chunk a stroke takes (the tool's power).</summary>
        public static float SpeedFor(Equip tool, StatSheet stats) => tool switch
        {
            Equip.Hands => stats.Get(StatId.HandSpeed),
            Equip.Digger => stats.Get(StatId.DigSpeed),
            Equip.Axe => stats.Get(StatId.AxeSpeed),
            Equip.Pick => stats.Get(StatId.PickSpeed),
            _ => 0f,
        };

        /// <summary>How fast the strokes come (the tool's swing, x1 for bare hands).</summary>
        public static float SwingFor(Equip tool, StatSheet stats)
        {
            float v = tool switch
            {
                Equip.Digger => stats.Get(StatId.SwingSpeed),
                Equip.Axe => stats.Get(StatId.AxeSwing),
                Equip.Pick => stats.Get(StatId.PickSwing),
                _ => 1f,
            };
            return v > 0f ? v : 1f;
        }

        // ───────────────────────────── loot ─────────────────────────────

        /// <summary>Picks up the loot under the crosshair, whatever is in your hand. True if it went on the stack.</summary>
        public bool PickUp()
        {
            var s = S;
            if (s == null || !s.Clock.IsWorkingNight || _carry == null || !HandsFree) return false;
            var p = LookedAtLoot = FindLoot();
            if (p == null || !_carry.TryAdd(p)) return false;
            GameAudio.PickUp(p.Item.Def);
            return true;
        }

        /// <summary>The HUD line when E (or aiming at loot) meets a tool in hand: loot verbs are hands-only (owner, playtest 2026-11-21).</summary>
        public const string NeedHandsLine = "Switch to hands (1) to pick up";

        /// <summary>True with bare hands out: only then do E, F and the toss touch loot.</summary>
        public bool HandsFree => Equipped == Equip.Hands;

        /// <summary>Time.time of the last E refused because a tool was in hand (or -inf). The HUD keeps <see cref="NeedHandsLine"/> up a moment.</summary>
        public float LastNeedHandsAt { get; private set; } = float.NegativeInfinity;

        /// <summary>The HUD line when E is aimed at loot that doesn't fit (post-playtest fix, 2026-11-21).</summary>
        public const string TooFullLine = "Too full — set your stack on the portal base";

        /// <summary>
        /// The last <see cref="Interact"/> was refused: aimed at loot that doesn't fit (Time.time of the press, or
        /// -inf). The HUD keeps the "too full" line up for a moment after it.
        /// </summary>
        public float LastRefusedAt { get; private set; } = float.NegativeInfinity;

        /// <summary>
        /// The one loot button (owner, 2026-11-18), in this order (post-playtest fix, 2026-11-21): loot under the
        /// crosshair that fits is picked up, wherever it lies (refused ore comes back off a full hearth); loot that
        /// doesn't fit but already lies on the portal's base or an accepting hearth means "toss onto it", so E tosses;
        /// any other loot that doesn't fit is refused (it used to toss your top item, so a full stack shed loot every
        /// time you tried to take more). Aimed at no loot, E tosses the top of your stack. True if anything moved.
        /// </summary>
        public bool Interact()
        {
            var s = S;
            if (s == null || !s.Clock.IsWorkingNight) return false;
            LookedAtLoot = FindLoot();
            if (!HandsFree)
            {
                // Loot verbs (pick up, and the toss of the top of the stack) are hands-only.
                if (LookedAtLoot != null || (_carry != null && _carry.Count > 0)) LastNeedHandsAt = Time.time;
                return false;
            }
            if (LookedAtLoot != null && _carry != null)
            {
                // Fits: take it, wherever it lies (refused ore can come back off a full hearth).
                if (_carry.CanFit(LookedAtLoot)) return PickUp();
                // Doesn't fit but is already the portal's or the hearth's: E there means "toss onto it".
                if (!IsClaimedSpot(LookedAtLoot))
                {
                    LastRefusedAt = Time.time;
                    GameAudio.Play(SoundId.TooFull);
                    return false;
                }
            }
            return Toss();
        }

        /// <summary>Resting on the portal's base or on an accepting hearth: tossing onto it is still a toss.</summary>
        static bool IsClaimedSpot(LootPickup p)
        {
            if (Portal.Active != null && Portal.Active.IsOnBase(p.transform.position)) return true;
            return Smelting.Smelter.Active != null && Smelting.Smelter.Active.Holds(p);
        }

        /// <summary>E would refuse this loot (it doesn't fit and isn't already the portal's or the hearth's).</summary>
        public bool WouldRefuse(LootPickup p) => p != null && _carry != null && !_carry.CanFit(p) && !IsClaimedSpot(p);

        /// <summary>Throws the top of your stack a few metres ahead (onto the portal's base, say). True if it threw.</summary>
        public bool Toss()
        {
            if (!HandsFree || _carry == null || _carry.Count == 0 || cam == null) return false;
            var fwd = cam.transform.forward;
            fwd.y = 0f;
            fwd = fwd.sqrMagnitude > 0.001f ? fwd.normalized : transform.forward;
            var land = transform.position + fwd * tossDistance;
            if (Physics.Raycast(land + Vector3.up * 4f, Vector3.down, out var hit, 8f, workMask, QueryTriggerInteraction.Ignore))
                land = hit.point;
            if (_carry.Toss(land + Vector3.up * 0.05f, 1.1f, 0.55f) == null) return false;
            GameAudio.Play(SoundId.TossWhoosh);
            return true;
        }

        /// <summary>
        /// The Necromancer's Grasp: while held, loose loot within PullRange flies at PullStrength into your hands,
        /// as much as your stack can take. Does nothing until learned (PullRange 0).
        /// </summary>
        public void Pull(float dt, bool held)
        {
            var s = S;
            float range = s != null && s.Stats != null ? s.Stats.Get(StatId.PullRange) : 0f;
            IsPulling = held && HandsFree && range > 0f && s.Clock.IsWorkingNight && _carry != null && cam != null;
            if (!IsPulling)
            {
                ReleasePulled();
                return;
            }
            float speed = Mathf.Max(0.5f, s.Stats.Get(StatId.PullStrength));
            var hand = cam.transform.position + cam.transform.forward * 0.7f - cam.transform.up * 0.35f;
            var loose = LootPickup.Loose;
            for (int i = 0; i < loose.Count; i++)
            {
                var p = loose[i];
                if (_pulling.Contains(p) || !p.IsCollectable) continue;
                if (p.ClaimedBy != null && !ReferenceEquals(p.ClaimedBy, _carry)) continue;
                if (Portal.Active != null && Portal.Active.IsOnBase(p.transform.position)) continue;
                var d = p.transform.position - transform.position;
                d.y = 0f;
                if (d.sqrMagnitude > range * range || !_carry.CanFit(p)) continue;
                p.ClaimedBy = _carry;
                _pulling.Add(p);
            }
            for (int i = _pulling.Count - 1; i >= 0; i--)
            {
                var p = _pulling[i];
                if (p == null || !p.IsCollectable || !ReferenceEquals(p.ClaimedBy, _carry)) { _pulling.RemoveAt(i); continue; }
                p.transform.position = Vector3.MoveTowards(p.transform.position, hand, speed * dt);
                if ((p.transform.position - hand).sqrMagnitude < 0.36f)
                {
                    _pulling.RemoveAt(i);
                    if (!_carry.TryAdd(p)) DropPulled(p);
                    else { GameAudio.Play(SoundId.GraspCatch); GameAudio.PickUp(p.Item.Def); }
                }
            }
        }

        void ReleasePulled()
        {
            foreach (var p in _pulling)
                if (p != null && p.IsCollectable) DropPulled(p);
            _pulling.Clear();
        }

        // Let go mid-air: it falls straight down to the ground.
        void DropPulled(LootPickup p)
        {
            var at = p.transform.position;
            float y = transform.position.y;
            if (Physics.Raycast(at + Vector3.up * 0.2f, Vector3.down, out var hit, 6f, workMask, QueryTriggerInteraction.Ignore)) y = hit.point.y;
            p.Launch(null, new Vector3(at.x, y + 0.05f, at.z), 0.1f, 0.3f);
        }

        LootPickup FindLoot()
        {
            if (cam == null) return null;
            var eye = cam.transform.position;
            var fwd = cam.transform.forward;
            float cosMax = Mathf.Cos(pickupAngle * Mathf.Deg2Rad);
            LootPickup best = null;
            float bestScore = float.MaxValue;
            var loose = LootPickup.Loose;
            for (int i = 0; i < loose.Count; i++)
            {
                var p = loose[i];
                if (!p.IsCollectable || (p.ClaimedBy != null && !ReferenceEquals(p.ClaimedBy, _carry))) continue;
                var to = p.transform.position + Vector3.up * 0.15f - eye;
                float dist = to.magnitude;
                if (dist > pickupReach || dist < 0.01f) continue;
                float cos = Vector3.Dot(to / dist, fwd);
                if (cos < cosMax) continue;
                float score = (1f - cos) * 10f + dist * 0.05f; // closest to the crosshair, then nearest
                if (score < bestScore) { bestScore = score; best = p; }
            }
            return best;
        }

        IWorkTarget FindTarget(out Vector3 point)
        {
            point = default;
            if (cam == null) return null;
            var ray = new Ray(cam.transform.position, cam.transform.forward);
            float blockedAt = reach;
            if (Physics.Raycast(ray, out var hit, reach, workMask, QueryTriggerInteraction.Ignore))
            {
                point = hit.point;
                var direct = Resolve(hit.collider);
                if (direct != null) return direct;
                blockedAt = hit.distance;
            }
            // Forgiving aim (playtest 2026-11-23: "you have to find the right spot to punch/chop" a tree): the trunks
            // are thin capsules, so when the crosshair just misses, a fat sweep along the same line takes the nearest
            // workable thing, never one behind whatever the plain ray hit (no working through a wall).
            int n = Physics.SphereCastNonAlloc(ray, AimRadius, s_aimHits, reach, workMask, QueryTriggerInteraction.Ignore);
            IWorkTarget best = null;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                var h = s_aimHits[i];
                if (h.distance <= 0f || h.distance > blockedAt + AimRadius || h.distance >= bestDistance) continue;
                var t = Resolve(h.collider);
                if (t == null) continue;
                best = t;
                bestDistance = h.distance;
                point = h.point;
            }
            return best;
        }

        /// <summary>How wide the forgiving aim is (metres): about a fist either side of a trunk.</summary>
        public const float AimRadius = 0.35f;
        static readonly RaycastHit[] s_aimHits = new RaycastHit[16];

        /// <summary>A cross on a grave is its own target; anything else on a grave is the grave.</summary>
        static IWorkTarget Resolve(Collider c)
        {
            var b = c.GetComponentInParent<Breakable>();
            if (b != null && b.IsWorkable) return b;
            var g = c.GetComponentInParent<Grave>();
            return g != null && g.IsDiggable ? g : null;
        }
    }
}
