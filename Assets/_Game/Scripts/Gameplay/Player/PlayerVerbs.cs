using System;
using System.Collections.Generic;
using GraveyardShift.Core.Audio;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Powers;
using GraveyardShift.Gameplay.Audio;
using GraveyardShift.Gameplay.Powers;
using GraveyardShift.Gameplay.Progression;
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
        bool _pullHeld; // the Grasp's button last call (a press is its rising edge)
        bool _graspActive; // the Grasp has been drawing since the press: letting go starts its cooldown
        Spellbook _book; // the player's Spellbook (mana cost, cooldown, why-not); none in an older test rig
        bool _bookLooked;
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

        /// <summary>
        /// The player picks a slot (keys 1-4, the wheel, tests): it also forgets the tool a loot verb put away
        /// (<see cref="ToolBeforeHands"/>), since the player has chosen for themselves.
        /// </summary>
        public void Select(Equip tool)
        {
            ToolBeforeHands = null;
            if (!Has(tool) || tool == Equipped) return;
            Equipped = tool;
            _stroke.Cancel();
            GameAudio.Play(SoundId.ToolEquip);
        }

        /// <summary>
        /// The tool that was out when a loot verb (E, F, <see cref="PickUp"/>, <see cref="Toss"/>) put it away, or null
        /// (fix wave 2026-11-27: dig, E to take the loot, and the next dig was at bare-hand speed). The next work press
        /// at a target it can work takes it out again (<see cref="Swing"/>); any slot the player picks clears it.
        /// </summary>
        public Equip? ToolBeforeHands { get; private set; }

        /// <summary>Next / previous owned tool (mouse wheel).</summary>
        public void Cycle(int direction)
        {
            const int count = 4;
            int i = (int)Equipped;
            for (int step = 0; step < count; step++)
            {
                i = ((i + (direction >= 0 ? 1 : -1)) % count + count) % count;
                if (Has((Equip)i)) { Select((Equip)i); return; } // Select clears ToolBeforeHands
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
            // A press with the hands a loot verb left out: the tool it put away comes back if it works the target.
            if (held && !_stroke.Active && ToolBeforeHands.HasValue) TakeBackTool();
            // Not during the stair top's orientation countdown: the whole night waits for the timer (2026-11-27).
            bool canWork = s != null && s.Clock.IsWorkingNight && !s.Clock.Orienting && Target != null && Target.IsWorkable && ToolRules.CanWork(Equipped, Target.Kind);
            if (!_stroke.Active && canWork) _strokeTarget = Target;
            bool holding = held && canWork && ReferenceEquals(Target, _strokeTarget);
            // Exhausted: the strokes slow to 60% until stamina is back to 30% (work never stops). The bench is worked
            // at hand speed whatever is in hand (WorkKind.Craft), so its strokes come at the hands' rate.
            var tool = WorkTool(Equipped, Target);
            float rate = BaseStrokeRate(tool) * (s != null ? SwingFor(tool, s.Stats) : 1f) * Stamina.StrokeFactor;
            bool wasActive = _stroke.Active;
            bool landed = _stroke.Tick(dt, holding, rate);
            if (!wasActive && (_stroke.Active || landed)) GameAudio.Play(SoundId.SwingWhoosh, default, Equipped == Equip.Hands ? 0.6f : 1f); // the wind-up
            if (!landed) return false;
            Stamina.SpendBlow(); // every blow costs, whatever it lands on

            // The blow: fresh raycast, the target may have broken or the player may have turned away.
            var target = Target = FindTarget(out _hitPoint);
            if (target == null || !target.IsWorkable || !ToolRules.CanWork(Equipped, target.Kind)) return false;
            var with = WorkTool(Equipped, target);
            target.ApplyWork(1f / BaseStrokeRate(with), SpeedFor(with, s.Stats));
            Struck?.Invoke(target, _hitPoint, target.Kind);
            return true;
        }

        /// <summary>
        /// The tool whose power and pace a blow on <paramref name="target"/> uses: bare hands on the coffin bench
        /// (any tool works it at hand speed; the bench adds CraftSpeed itself), the tool in hand on anything else.
        /// </summary>
        public static Equip WorkTool(Equip equipped, IWorkTarget target) =>
            target != null && target.Kind == WorkKind.Craft ? ToolRules.ToolFor(WorkKind.Craft) : equipped;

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
            var with = WorkTool(Equipped, target);
            target.ApplyWork(seconds, SpeedFor(with, s.Stats) * SwingFor(with, s.Stats));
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

        /// <summary>
        /// Picks up the loot under the crosshair. With a tool out it puts the tool away first (owner's playtest,
        /// 2026-11-27: E switches to hands and acts in the same press). True if it went on the stack.
        /// </summary>
        public bool PickUp()
        {
            var s = S;
            if (s == null || !s.Clock.IsWorkingNight || _carry == null) return false;
            var p = LookedAtLoot = FindLoot();
            if (p == null || !_carry.CanFit(p)) return false;
            ToHands();
            if (!_carry.TryAdd(p)) return false;
            GameAudio.PickUp(p.Item.Def);
            return true;
        }

        /// <summary>
        /// True with bare hands out. Loot is handled with bare hands only: E (pick up, toss) and F (the Grasp) put a tool
        /// away first (<see cref="ToHands"/>, owner's playtest 2026-11-27; it used to refuse with "Switch to hands (1)").
        /// </summary>
        public bool HandsFree => Equipped == Equip.Hands;

        /// <summary>Puts the tool in hand away (through <see cref="Select"/>, the same seam as key 1) so a loot verb can act.</summary>
        void ToHands()
        {
            if (HandsFree) return;
            var was = Equipped;
            Select(Equip.Hands);
            ToolBeforeHands = was; // the next work press at something it works takes it out again (Swing)
        }

        /// <summary>
        /// At the start of a work press with bare hands out (a loot verb put the tool away): if the remembered tool works
        /// what the crosshair is on, it comes back out first, through <see cref="Select"/> (which forgets it). Aimed at
        /// something it can't work, the hands do it and the memory waits.
        /// </summary>
        void TakeBackTool()
        {
            if (ToolBeforeHands is not Equip tool) return;
            if (!HandsFree) { ToolBeforeHands = null; return; } // something else took a tool out (a first purchase)
            if (!Has(tool)) return;
            // What the crosshair is on as that tool sees it (a headstone is its grave to the shovel, the stone to a pick).
            var forTool = FindTarget(tool, out var point);
            if (forTool == null || !forTool.IsWorkable || !ToolRules.CanWork(tool, forTool.Kind)) return;
            Select(tool);
            Target = forTool;
            _hitPoint = point;
        }

        /// <summary>The HUD line when E is aimed at loot that doesn't fit (post-playtest fix, 2026-11-21).</summary>
        public static string TooFullLine => Core.Localization.Loc.Get("hud.loot.tooFull");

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
        /// With a tool out, a press that has something to do (loot under the crosshair, or a stack to toss) switches to
        /// hands and acts at once (owner's playtest, 2026-11-27); with nothing to do it leaves the tool in hand.
        /// </summary>
        public bool Interact()
        {
            var s = S;
            if (s == null || !s.Clock.IsWorkingNight) return false;
            LookedAtLoot = FindLoot();
            if (LookedAtLoot != null && _carry != null)
            {
                // Fits: take it, wherever it lies (refused ore can come back off a full hearth). PickUp puts the tool away.
                if (_carry.CanFit(LookedAtLoot)) return PickUp();
                // Doesn't fit but is already the portal's or the hearth's: E there means "toss onto it". A refusal leaves
                // the tool in hand (fix wave 2026-11-27: it used to put it away first, then say "Too full").
                if (!IsClaimedSpot(LookedAtLoot))
                {
                    LastRefusedAt = Time.time;
                    GameAudio.Play(SoundId.TooFull);
                    return false;
                }
            }
            return Toss(); // puts the tool away only when there is a stack to toss
        }

        /// <summary>Resting on the portal's base or on an accepting hearth: tossing onto it is still a toss.</summary>
        static bool IsClaimedSpot(LootPickup p)
        {
            if (Portal.Active != null && Portal.Active.IsOnBase(p.transform.position)) return true;
            return Stations.Station.AnyHolds(p); // the smelter's hearth is one
        }

        /// <summary>E would refuse this loot (it doesn't fit and isn't already the portal's or the hearth's).</summary>
        public bool WouldRefuse(LootPickup p) => p != null && _carry != null && !_carry.CanFit(p) && !IsClaimedSpot(p);

        /// <summary>
        /// Throws the top of your stack a few metres ahead (onto the portal's base, say); with a tool out it is put away
        /// first. Ore and fuel thrown near the smelter's hearth, or while looking at the furnace, land on the hearth
        /// (<see cref="Stations.Station.TossLandsOnIntake"/>, owner's playtest 2026-11-27). True if it threw.
        /// </summary>
        public bool Toss()
        {
            if (_carry == null || _carry.Count == 0 || cam == null) return false;
            ToHands();
            var fwd = cam.transform.forward;
            fwd.y = 0f;
            fwd = fwd.sqrMagnitude > 0.001f ? fwd.normalized : transform.forward;
            var aimed = transform.position + fwd * tossDistance;
            var top = _carry.Top;
            Vector3 land = default;
            bool snapped = false;
            if (top != null && !OnPortalBase(aimed))
            {
                var lookedAt = LookedAtCollider(TossLookReach);
                // Any built station's intake first (the forgiving set-down, generalised), then the smelter's hearth.
                var stations = Stations.Station.All;
                for (int i = 0; i < stations.Count && !snapped; i++)
                {
                    var st = stations[i];
                    if (st == null || !st.TossLandsOnIntake(top.Item.Def, aimed, lookedAt, transform.position)) continue;
                    land = st.IntakeLanding(top);
                    snapped = true;
                }
            }
            if (!snapped) land = GroundLanding(OnPortalBase(aimed) ? aimed : ShortOfWall(fwd), 4f, 14f); // down past a ledge (the Family Terraces), even from a jump
            if (_carry.Toss(land + Vector3.up * 0.05f, 1.1f, 0.55f) == null) return false;
            GameAudio.Play(SoundId.TossWhoosh);
            return true;
        }

        /// <summary>How far the crosshair may be on the furnace or its pad for a toss to go onto the hearth.</summary>
        public const float TossLookReach = 6f;

        /// <summary>Where the toss's wall check runs (over headstones, ore and fences, under anything that counts as a wall), and how far short of one the loot comes down.</summary>
        const float WallCheckHeight = 2.5f, WallGap = 0.6f;

        /// <summary>
        /// The toss's spot ahead, or short of a wall standing in the way: <see cref="GroundLanding"/> casts down from above
        /// the spot, and behind a wall taller than that (the quarry's rock) it would find the ground inside it, where no
        /// carrier can go (map rework, piece 4).
        /// </summary>
        Vector3 ShortOfWall(Vector3 fwd)
        {
            float reach = tossDistance;
            int n = Physics.RaycastNonAlloc(new Ray(transform.position + Vector3.up * WallCheckHeight, fwd), s_lookHits, tossDistance + WallGap, workMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
                if (s_lookHits[i].collider is not CharacterController) reach = Mathf.Min(reach, s_lookHits[i].distance - WallGap);
            return transform.position + fwd * Mathf.Max(0f, reach);
        }

        static bool OnPortalBase(Vector3 at) => Portal.Active != null && Portal.Active.IsOnBase(at);

        /// <summary>The collider under the crosshair within <paramref name="distance"/> (not yourself), or null.</summary>
        Collider LookedAtCollider(float distance)
        {
            if (cam == null) return null;
            var ray = new Ray(cam.transform.position, cam.transform.forward);
            int n = Physics.RaycastNonAlloc(ray, s_lookHits, distance, workMask, QueryTriggerInteraction.Ignore);
            Collider best = null;
            float bestD = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                var h = s_lookHits[i];
                if (h.collider is CharacterController || h.distance >= bestD) continue;
                best = h.collider;
                bestD = h.distance;
            }
            return best;
        }

        static readonly RaycastHit[] s_lookHits = new RaycastHit[8];

        /// <summary>
        /// How far above your feet thrown or dropped loot may come to rest. The portal's dais (0.3 m) and the hearth pad
        /// are fine; the top of the furnace (~2 m) is not: no carrier can get within reach of loot up there.
        /// </summary>
        public const float MaxLandingRise = 0.75f;
        const float LandingStep = 0.4f, LandingNearest = 0.8f;

        /// <summary>
        /// Where loot aimed at <paramref name="aimed"/> comes to rest (playtest 2026-11-27: tossed loot came to rest on top
        /// of the furnace's collider at chimney height, where the zombie haulers walked up to it, stood under it and
        /// re-picked it forever). The ground under the spot, cast down from <paramref name="castFrom"/> metres above it;
        /// if that is up on something more than <see cref="MaxLandingRise"/> above your feet, the spot steps back toward
        /// you until the ground is low enough; if none is, it lands just in front of you, at your feet's height.
        /// </summary>
        Vector3 GroundLanding(Vector3 aimed, float castFrom, float castLength)
        {
            var feet = transform.position;
            // Under a roof (the Chapel Ruin's crypt) the cast starts below it, or it would find the ground on top.
            if (Physics.Raycast(feet + Vector3.up, Vector3.up, out var roof, castFrom, workMask, QueryTriggerInteraction.Ignore) && roof.collider is not CharacterController)
                castFrom = Mathf.Clamp(roof.point.y - 0.05f - aimed.y, 0.2f, castFrom);
            var back = feet - aimed;
            back.y = 0f;
            float dist = back.magnitude;
            var dir = dist > 0.001f ? back / dist : Vector3.zero;
            int steps = Mathf.Max(0, Mathf.FloorToInt((dist - LandingNearest) / LandingStep));
            for (int i = 0; i <= steps; i++)
            {
                var at = aimed + dir * (i * LandingStep);
                if (!Physics.Raycast(at + Vector3.up * castFrom, Vector3.down, out var hit, castLength, workMask, QueryTriggerInteraction.Ignore))
                {
                    if (i == 0) return new Vector3(aimed.x, feet.y, aimed.z); // nothing under it (as before): at your feet's height
                    continue;
                }
                if (hit.collider is CharacterController) continue; // yourself, close in
                if (hit.point.y - feet.y <= MaxLandingRise) return hit.point;
            }
            var near = dist > 0.001f ? aimed + dir * Mathf.Max(0f, dist - LandingNearest) : aimed;
            return new Vector3(near.x, feet.y, near.z);
        }

        /// <summary>Loot the Grasp has brought into the stack since this component woke (Night 0's Grasp step counts them).</summary>
        public int GraspCatches { get; private set; }

        /// <summary>The loot the Grasp is drawing in right now (<c>GraspWisps</c> reads it).</summary>
        public IReadOnlyList<LootPickup> Pulling => _pulling;

        /// <summary>Where the Grasp draws loot to: in front of the camera, low, by your hands (<c>GraspWisps</c> starts its strands here).</summary>
        public Vector3 GraspHand => cam != null ? cam.transform.position + cam.transform.forward * 0.7f - cam.transform.up * 0.35f : transform.position;

        /// <summary>
        /// The Necromancer's Grasp, a spell since piece 2 (spec 2026-12-05-powers-design): while held, loose loot within
        /// PullRange flies at PullStrength into your hands, nearest first. Each piece costs GraspCost x ManaCostMult mana
        /// as it starts flying; no mana means no new piece starts (pieces already flying arrive, and the Spellbook's why-not
        /// line says so). At most GraspMaxTargets pieces and GraspStrength slots fly at once (<see cref="GraspRules"/>),
        /// except that an empty Grasp always takes one piece, however big. Letting go starts the cooldown (GraspCooldown),
        /// even when nothing flew; holding F during it starts nothing and shows the cooldown why-not. Cost and cooldown live
        /// in the <see cref="Spellbook"/> (one clock for the HUD and the why-not line); with no Spellbook on the player the
        /// Grasp is free and has no cooldown. Owned from the start (base PullRange 4 m, PullStrength 3 m/s since the owner's
        /// playtest, 2026-11-27; a PullRange of 0 would still mean none). Pressing it with a tool out puts the
        /// tool away and pulls at once (owner's playtest, 2026-11-27); taking a tool out while it is held lets go. While
        /// it is held you walk (FirstPersonMotor: no sprint). Allocates nothing.
        /// </summary>
        public void Pull(float dt, bool held)
        {
            var s = S;
            float range = s != null && s.Stats != null ? s.Stats.Get(StatId.PullRange) : 0f;
            bool pressed = held && !_pullHeld;
            _pullHeld = held;
            bool can = range > 0f && s.Clock.IsWorkingNight && _carry != null && cam != null;
            if (pressed && can) ToHands();
            if (_book == null && !_bookLooked) { _bookLooked = true; _book = GetComponent<Spellbook>(); }
            bool wants = held && HandsFree && can;
            bool cooling = wants && !_graspActive && _book != null && !_book.IsReady(Spell.Grasp);
            if (cooling) _book.ShowWhy(Spellbook.WhyCooldown);
            IsPulling = wants && !cooling;
            if (!IsPulling)
            {
                ReleasePulled();
                if (_graspActive)
                {
                    _graspActive = false; // letting go starts the cooldown, even if nothing flew (not when the clock ran out)
                    if (can && _book != null) _book.StartCooldown(Spell.Grasp);
                }
                return;
            }
            _graspActive = true;
            float speed = Mathf.Max(0.5f, s.Stats.Get(StatId.PullStrength));
            var hand = GraspHand;
            StartPieces(s, range);
            for (int i = _pulling.Count - 1; i >= 0; i--)
            {
                var p = _pulling[i];
                if (p == null || !p.IsCollectable || !ReferenceEquals(p.ClaimedBy, _carry)) { _pulling.RemoveAt(i); continue; }
                p.transform.position = Vector3.MoveTowards(p.transform.position, hand, speed * dt);
                if ((p.transform.position - hand).sqrMagnitude < 0.36f)
                {
                    _pulling.RemoveAt(i);
                    if (!_carry.TryAdd(p)) DropPulled(p);
                    else { GraspCatches++; GameAudio.Play(SoundId.GraspCatch); GameAudio.PickUp(p.Item.Def); }
                }
            }
        }

        /// <summary>
        /// Starts the nearest loose pieces flying while the caps and the mana allow (see <see cref="Pull"/>). Each piece is
        /// paid for as it starts; the first piece that cannot be paid ends the pass and shows the no-mana why-not.
        /// </summary>
        void StartPieces(GameSession s, float range)
        {
            int maxTargets = PowerLevers.MaxTargets(s.Stats, Spell.Grasp);
            if (_pulling.Count >= maxTargets) return;
            int strength = s.Stats.GetInt(StatId.GraspStrength);
            float cost = _book != null ? PowerLevers.Cost(s.Stats, Spell.Grasp) : 0f;
            var loose = LootPickup.Loose;
            var feet = transform.position;
            for (int started = 0; started < maxTargets; started++)
            {
                int flySlots = 0;
                for (int i = 0; i < _pulling.Count; i++) flySlots += _pulling[i] != null ? _pulling[i].Item.Slots : 0;
                LootPickup best = null;
                float bestSq = range * range;
                for (int i = 0; i < loose.Count; i++)
                {
                    var p = loose[i];
                    if (!p.IsCollectable || _pulling.Contains(p)) continue;
                    if (p.ClaimedBy != null && !ReferenceEquals(p.ClaimedBy, _carry)) continue;
                    var d = p.transform.position - feet;
                    if (Mathf.Abs(d.y) > PowerLevers.FloorReach) continue; // on another floor
                    d.y = 0f;
                    float sq = d.sqrMagnitude;
                    if (sq > bestSq) continue;
                    if (Portal.Active != null && Portal.Active.IsOnBase(p.transform.position)) continue;
                    int slots = p.Item.Slots;
                    // The stack must have room for what is already flying as well as this piece, or the mana is wasted.
                    if (!CarryRules.CanFit(_carry.UsedSlots + flySlots, _carry.Count + _pulling.Count, _carry.Capacity, slots)) continue;
                    if (!GraspRules.CanStart(_pulling.Count, flySlots, slots, maxTargets, strength)) continue;
                    best = p;
                    bestSq = sq;
                }
                if (best == null) return;
                if (cost > 0f)
                {
                    if (s.Mana == null || !s.Mana.TrySpend(cost))
                    {
                        _book.ShowWhy(Spellbook.WhyNoMana);
                        return;
                    }
                }
                best.ClaimedBy = _carry;
                _pulling.Add(best);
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
            // Never onto something no carrier can reach (the furnace's top): GroundLanding steps it back toward you.
            var land = GroundLanding(p.transform.position, 0.2f, 6f);
            p.Launch(null, land + Vector3.up * 0.05f, 0.1f, 0.3f);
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

        IWorkTarget FindTarget(out Vector3 point) => FindTarget(Equipped, out point);

        /// <summary>The work target under the crosshair as <paramref name="tool"/> would see it (see <see cref="Resolve"/>).</summary>
        IWorkTarget FindTarget(Equip tool, out Vector3 point)
        {
            point = default;
            if (cam == null) return null;
            var ray = new Ray(cam.transform.position, cam.transform.forward);
            float blockedAt = reach;
            if (Physics.Raycast(ray, out var hit, reach, workMask, QueryTriggerInteraction.Ignore))
            {
                point = hit.point;
                var direct = Resolve(hit.collider, tool);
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
                var t = Resolve(h.collider, tool);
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

        /// <summary>
        /// What the collider stands for with <paramref name="tool"/> in hand. A wooden grave marker is its own target;
        /// anything else on a grave is the grave. A stone headstone (a Metal marker, 2026-11-27) gives way to its grave
        /// while the grave is still diggable, unless the tool breaks stone but can't dig (a pick): with the shovel out
        /// aiming at the big stone digs (review fix, 2026-11-27: it said "wrong tool"), and with bare hands, which work
        /// both, digging wins (the core verb); the stone is punched only once its grave is dug out or not diggable.
        /// </summary>
        static IWorkTarget Resolve(Collider c, Equip tool)
        {
            var b = c.GetComponentInParent<Breakable>();
            if (b != null && b.IsWorkable)
            {
                // Hands and the digging tool dig; a pick (stone, not graves) and an axe (neither) get the stone.
                if (b.OnGrave && b.Kind == WorkKind.Metal && ToolRules.CanWork(tool, WorkKind.Grave))
                {
                    var grave = b.GetComponentInParent<Grave>();
                    if (grave != null && grave.IsDiggable) return grave;
                }
                return b;
            }
            // The coffin bench is the target whenever it is built, workable or not, so the HUD can say what it needs.
            // Any worked station (the bench now, the sawmill and nail press later) is the target whenever it is built.
            var station = c.GetComponentInParent<Stations.Station>();
            if (station != null && station.IsWorked && station.Built && station.IsBody(c)) return station;
            var g = c.GetComponentInParent<Grave>();
            return g != null && g.IsDiggable ? g : null;
        }
    }
}
