using System.Collections.Generic;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Stats;
using UnityEngine;
using UnityEngine.AI;

namespace GraveyardShift.Gameplay.Minions
{
    /// <summary>
    /// Tiny state machine: FindWork → MoveToTarget → Work → FindWork, plus MoveToLoot / MoveToPortal for the
    /// ones that carry. What a minion works on and whether it carries comes from <see cref="MinionJobs"/>:
    /// interns do everything (graves, trees, ore, hauling), diggers / loggers / miners only their own job and
    /// leave the loot lying, zombies only haul. Claims stop minions dogpiling one target.
    /// <para><b>Off duty</b> (overtime redesign, 2026-11-21): minions keep working for MinionOvertime seconds after the
    /// timer (<see cref="NightClock.MinionsOnDuty"/>; base 10 s, Overtime Pay adds). When that grace ends, work stops at
    /// once (a dig or chop is dropped and its claim released), auto-collect goes off, and a carrier with anything on its
    /// head still walks it to the portal and sets it down (nothing is stranded on a head). Then it walks back toward the
    /// portal, stands there (<see cref="IsOffDuty"/>) until the player clocks off, and <see cref="WentOffDuty"/> fires
    /// once (the playtest bot logs it).</para>
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent), typeof(CarryStack))]
    public sealed class MinionBrain : MonoBehaviour
    {
        enum State { FindWork, MoveToTarget, Work, MoveToLoot, MoveToPortal, MoveToSmelter, Idle, OffDuty }

        [SerializeField] MinionRole role;
        [Tooltip("How close (flat) to a grave's pivot, or to the edge of a tree or rock, to work it.")]
        [SerializeField] float digReach = 1.7f;
        [SerializeField] float idleRecheck = 0.5f;
        [Tooltip("Give up on a target it can't get any closer to after this long, and leave it alone for a while.")]
        [SerializeField] float stuckSeconds = 2.5f;
        [SerializeField] float ignoreSeconds = 20f;

        NavMeshAgent _agent;
        CarryStack _carry;
        Transform _portal;
        State _state;
        IWorkTarget _target;
        LootPickup _loot;
        float _idleTimer, _holdTimer, _stuckTimer;
        bool _portalOnly; // the hearth already had its share of this load
        bool _clockedOut; // the grace is over: finish the set-down, then off duty
        /// <summary>How far from the deposit point an off-duty minion stands (off the dais, round the portal).</summary>
        const float OffDutyRadius = 4.5f;

        /// <summary>A minion went off duty after the grace (its stack is set down; it walks to its spot by the portal).</summary>
        public static event System.Action<MinionBrain> WentOffDuty;
        /// <summary>The grace is over: no more work or fetching (it may still be finishing a set-down).</summary>
        public bool ClockedOut => _clockedOut;
        /// <summary>Off duty: its stack is set down and it is walking to, or standing at, its spot by the portal.</summary>
        public bool IsOffDuty => _state == State.OffDuty;
        readonly Dictionary<object, float> _ignore = new();
        readonly List<object> _expired = new();

        public MinionRole Role => role;
        /// <summary>True while standing at something working it (drives the work animation).</summary>
        public bool IsWorking => _state == State.Work;
        /// <summary>Kept for older callers: working a grave.</summary>
        public bool IsDigging => IsWorking && _target != null && _target.Kind == WorkKind.Grave;
        /// <summary>What it is working, or null.</summary>
        public IWorkTarget WorkTarget => _state == State.Work ? _target : null;
        /// <summary>What it last went to work on (an intern shows the tool for it).</summary>
        public WorkKind? Job { get; private set; }
        public bool Carries => MinionJobs.Carries(role);

        /// <summary>Stand still for a while before working (e.g. while climbing out of the ground).</summary>
        public void HoldFor(float seconds) => _holdTimer = Mathf.Max(_holdTimer, seconds);

        void Awake()
        {
            _agent = GetComponent<NavMeshAgent>();
            _carry = GetComponent<CarryStack>();
        }

        public void Init(MinionRole minionRole, Transform portal, StatSheet stats)
        {
            role = minionRole;
            _portal = portal;
            _carry.SetFixedCapacity(Mathf.Max(1, MinionJobs.Capacity(role, stats)));
            _carry.AutoCollect = Carries;
            _agent.speed = stats.Get(MinionJobs.MoveStat(role));
            _clockedOut = false;
            _state = State.FindWork;
        }

        void Update()
        {
            var s = GameSession.Current;
            if (_holdTimer > 0f) _holdTimer -= Time.deltaTime;
            if (s == null || !IsWorkPhase(s.Clock.Phase) || !_agent.isOnNavMesh || _holdTimer > 0f)
            {
                if (_agent.isOnNavMesh) _agent.isStopped = true;
                return;
            }
            if (!_clockedOut && !s.Clock.MinionsOnDuty(s.Stats.Get(StatId.MinionOvertime))) ClockOut();
            if (_state == State.OffDuty)
            {
                TickOffDuty();
                return;
            }
            _agent.isStopped = false;

            switch (_state)
            {
                case State.FindWork: FindWork(); break;
                case State.MoveToTarget: TickMoveToTarget(); break;
                case State.Work: TickWork(s); break;
                case State.MoveToLoot: TickMoveToLoot(); break;
                case State.MoveToPortal: TickMoveToPortal(); break;
                case State.MoveToSmelter: TickMoveToSmelter(); break;
                case State.Idle:
                    _idleTimer -= Time.deltaTime;
                    if (_idleTimer <= 0f) _state = State.FindWork;
                    break;
            }
        }

        // Overtime: no graves or nodes left, but the carriers still ferry loose loot to the portal.
        static bool IsWorkPhase(NightPhase p) => p == NightPhase.Running || p == NightPhase.Overtime;

        /// <summary>The grace is over: drop any work at once; a carrier still sets down what it holds.</summary>
        void ClockOut()
        {
            _clockedOut = true;
            _carry.AutoCollect = false; // walking past loot on the way in must not load it again
            bool delivering = _carry.Count > 0 && (_state == State.MoveToPortal || _state == State.MoveToSmelter);
            if (delivering) return; // already on its way to set the stack down: let it finish
            ReleaseClaims();
            if (_agent.isOnNavMesh) _agent.ResetPath();
            _state = State.FindWork; // FindWork walks a held stack in first, else goes off duty
        }

        void GoOffDuty()
        {
            ReleaseClaims();
            _state = State.OffDuty;
            var centre = _portal != null ? _portal.position : transform.position;
            var away = transform.position - centre;
            away.y = 0f;
            if (away.sqrMagnitude < 0.01f) away = Vector3.back;
            var spot = centre + away.normalized * OffDutyRadius;
            if (_agent.isOnNavMesh && NavMesh.SamplePosition(spot, out var hit, 3f, NavMesh.AllAreas))
            {
                _agent.isStopped = false;
                _agent.SetDestination(hit.position);
            }
            WentOffDuty?.Invoke(this);
        }

        void TickOffDuty()
        {
            if (_agent.pathPending) return;
            if (!_agent.hasPath) { _agent.isStopped = true; return; }
            _agent.isStopped = false;
            if (_agent.remainingDistance <= Mathf.Max(0.4f, _agent.stoppingDistance))
            {
                _agent.ResetPath();
                _agent.isStopped = true;
            }
        }

        void FindWork()
        {
            ReleaseClaims();
            ForgetOldIgnores();
            if (_clockedOut)
            {
                if (_carry.Count > 0) GoToPortal(); // in overtime the smelter takes nothing, so this is the portal
                else GoOffDuty();
                return;
            }
            if (_carry.Count == 0) _portalOnly = false;

            if (Carries && _carry.IsFull) { GoToPortal(); return; }

            if (MinionJobs.WorksAnything(role))
            {
                _target = NearestFreeTarget();
                if (_target != null)
                {
                    Claim(_target, this);
                    Job = _target.Kind;
                    _agent.SetDestination(_target.transform.position);
                    _stuckTimer = 0f;
                    _state = State.MoveToTarget;
                    return;
                }
            }

            if (Carries)
            {
                _loot = NearestFreeLoot();
                if (_loot != null)
                {
                    _loot.ClaimedBy = _carry;
                    _agent.SetDestination(_loot.transform.position);
                    _stuckTimer = 0f;
                    _state = State.MoveToLoot;
                    return;
                }
                if (_carry.Count > 0) { GoToPortal(); return; }
            }

            _state = State.Idle;
            _idleTimer = idleRecheck;
        }

        void TickMoveToTarget()
        {
            // Auto-collect can fill a carrier up en route; deposit first rather than free loot it can't carry.
            if (!Alive(_target) || !_target.IsWorkable || (Carries && _carry.IsFull)) { _state = State.FindWork; return; }
            float reach = ReachOf(_target);
            if (FlatDistance(_target.transform.position) <= reach)
            {
                _agent.ResetPath();
                _state = State.Work;
                return;
            }
            // A tree in a thicket or a rock against a wall may be out of reach: give up on it for a while.
            if (!_agent.pathPending && (_agent.velocity.sqrMagnitude < 0.01f || _agent.pathStatus != NavMeshPathStatus.PathComplete))
            {
                _stuckTimer += Time.deltaTime;
                if (_stuckTimer >= stuckSeconds) GiveUp(_target);
            }
            else _stuckTimer = 0f;
        }

        void TickWork(GameSession s)
        {
            if (!Alive(_target) || !_target.IsWorkable) { _state = State.FindWork; return; }
            var to = _target.transform.position - transform.position;
            to.y = 0f;
            if (to.sqrMagnitude > 0.001f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(to), Time.deltaTime * 8f);
            if (_target.ApplyWork(Time.deltaTime, s.Stats.Get(MinionJobs.WorkStat(role))))
                _state = State.FindWork; // the loot pops out; carriers grab it on their next FindWork
        }

        void TickMoveToLoot()
        {
            // CarryStack auto-collects on arrival; the pickup then stops being collectable.
            if (_loot == null || !_loot.IsCollectable) { _state = State.FindWork; return; }
            if (!_agent.pathPending && _agent.remainingDistance < 0.3f) { _state = State.FindWork; return; }
            if (!_agent.pathPending && _agent.velocity.sqrMagnitude < 0.01f)
            {
                _stuckTimer += Time.deltaTime;
                if (_stuckTimer >= stuckSeconds) GiveUp(_loot);
            }
            else _stuckTimer = 0f;
        }

        void TickMoveToPortal()
        {
            if (_carry.Count == 0) { _state = State.FindWork; return; }
            // At the base: set the load down on it (owner, 2026-11-18); the portal draws it in from there.
            var portal = Portal.Active;
            var target = portal != null ? portal.BaseCentre : _portal.position;
            if (FlatDistance(target) <= 1.9f)
            {
                _agent.ResetPath();
                _carry.SetDownAround(target, 1.1f);
                _state = State.FindWork;
            }
        }

        // Stoker: smelter-bound items are set down on the hearth first, the rest go on to the portal.
        static bool SmelterOpen(Smelting.Smelter sm) => sm != null && sm.isActiveAndEnabled && sm.Built && sm.Core.Accepting;

        static bool HasStoker(GameSession s) => s != null && s.Stats != null && s.Stats.GetInt(StatId.SmelterStoker) >= 1;

        bool PlansSmelterStop()
        {
            var sm = Smelting.Smelter.Active;
            if (_portalOnly || !HasStoker(GameSession.Current) || !SmelterOpen(sm)) return false;
            foreach (var stop in PlanLoad(sm)) if (stop == DeliveryStop.Smelter) return true;
            return false;
        }

        readonly List<(Smelting.SmeltRole role, int charges)> _planBuffer = new();

        /// <summary>Stops for the carried items (in stack order), budgeted against the hearth as it is now.</summary>
        DeliveryStop[] PlanLoad(Smelting.Smelter sm)
        {
            var items = _carry.Carried;
            var load = _planBuffer; // reused (Task 4: no garbage per delivery); Plan copies what it needs
            load.Clear();
            for (int i = 0; i < items.Count; i++)
            {
                var role = Smelting.SmelterIntake.Classify(items[i].Item.Def, out int charges);
                load.Add((role, charges));
            }
            // Unclamped: spare fuel on the hearth (fuel above its ore) makes the budget negative, so no branch is sent.
            return DeliveryRules.Plan(load, true, true, sm.Core.OreRoom, sm.Core.FuelBudget);
        }

        void TickMoveToSmelter()
        {
            if (_carry.Count == 0) { _state = State.FindWork; return; }
            var sm = Smelting.Smelter.Active;
            if (!SmelterOpen(sm)) { GoToPortal(); return; } // overtime or gone: carry everything on to the portal
            if (FlatDistance(sm.HearthCentre) <= 1.5f)
            {
                _agent.ResetPath();
                // Budget again now, with what the hearth has room for at this moment.
                var stops = PlanLoad(sm);
                // Each item's stop is found by its place in the load as planned, not by the order or number of calls.
                var load = new List<LootPickup>(_carry.Carried);
                _carry.SetDownAround(sm.HearthCentre, sm.HearthRadius * 0.7f, p =>
                {
                    int i = load.IndexOf(p);
                    return i >= 0 && stops[i] == DeliveryStop.Smelter;
                });
                _portalOnly = true; // whatever is left goes to the portal, never back to the hearth
                GoToPortal();
                return;
            }
            if (!_agent.pathPending && _agent.velocity.sqrMagnitude < 0.01f)
            {
                _stuckTimer += Time.deltaTime;
                if (_stuckTimer >= stuckSeconds) { _portalOnly = true; GoToPortal(); }
            }
            else _stuckTimer = 0f;
        }

        void GoToPortal()
        {
            if (PlansSmelterStop())
            {
                _agent.SetDestination(Smelting.Smelter.Active.HearthCentre);
                _stuckTimer = 0f;
                _state = State.MoveToSmelter;
                return;
            }
            if (_portal == null) { _state = State.Idle; return; }
            _agent.SetDestination(_portal.position);
            _state = State.MoveToPortal;
        }

        void GiveUp(object thing)
        {
            _ignore[thing] = Time.time + ignoreSeconds;
            _state = State.FindWork;
        }

        void ForgetOldIgnores()
        {
            if (_ignore.Count == 0) return;
            _expired.Clear();
            foreach (var kv in _ignore) if (kv.Value <= Time.time) _expired.Add(kv.Key);
            foreach (var k in _expired) _ignore.Remove(k);
        }

        float ReachOf(IWorkTarget t) => ReachOf(t, digReach);

        /// <summary>How close (flat, from the target's pivot) a minion must stand to work it.</summary>
        public static float ReachOf(IWorkTarget t, float digReach) => t is Breakable b ? digReach * 0.6f + b.Radius : digReach;

        /// <summary>This minion's reach to a grave (tests check every target has NavMesh within it).</summary>
        public float DigReach => digReach;

        IWorkTarget NearestFreeTarget()
        {
            IWorkTarget best = null;
            float bestD = float.MaxValue;
            if (MinionJobs.Works(role, WorkKind.Grave))
            {
                var all = Grave.All;
                for (int i = 0; i < all.Count; i++)
                {
                    var g = all[i];
                    if (!g.IsDiggable || !Free(g.ClaimedBy) || _ignore.ContainsKey(g)) continue;
                    float d = FlatDistance(g.transform.position);
                    if (d < bestD) { bestD = d; best = g; }
                }
            }
            var nodes = WorkRegistry.Breakables;
            for (int i = 0; i < nodes.Count; i++)
            {
                var b = nodes[i];
                if (b == null || !b.IsWorkable || !MinionJobs.Works(role, b.Kind) || !Free(b.ClaimedBy) || _ignore.ContainsKey(b)) continue;
                float d = FlatDistance(b.transform.position);
                if (d < bestD) { bestD = d; best = b; }
            }
            return best;
        }

        // Graves are destroyed when the night ends; an interface reference doesn't see Unity's fake null.
        static bool Alive(IWorkTarget t) => t is Object o ? o != null : t != null;

        bool Free(object claimedBy) => claimedBy == null || ReferenceEquals(claimedBy, this) || (claimedBy is Object o && o == null);

        static void Claim(IWorkTarget t, object by)
        {
            if (t is Grave g) g.ClaimedBy = by;
            else if (t is Breakable b) b.ClaimedBy = by;
        }

        LootPickup NearestFreeLoot()
        {
            LootPickup best = null;
            float bestD = float.MaxValue;
            var all = LootPickup.Loose;
            for (int i = 0; i < all.Count; i++)
            {
                var p = all[i];
                if (!p.IsCollectable || (p.ClaimedBy != null && !ReferenceEquals(p.ClaimedBy, _carry))) continue;
                if (_ignore.ContainsKey(p) || !_carry.CanFit(p)) continue; // a corpse won't go on a half-full head
                if (Portal.Active != null && Portal.Active.IsOnBase(p.transform.position)) continue; // already delivered
                // Ore and wood on an accepting hearth are about to be eaten (or were refused and stay put until the
                // smelter closes): leave them, or a carrier would take them off and set them back forever.
                if (Smelting.Smelter.Active != null && Smelting.Smelter.Active.Holds(p)) continue;
                float d = FlatDistance(p.transform.position);
                if (d < bestD) { bestD = d; best = p; }
            }
            return best;
        }

        void ReleaseClaims()
        {
            if (_target is Grave g && g != null && ReferenceEquals(g.ClaimedBy, this)) g.ClaimedBy = null;
            if (_target is Breakable b && b != null && ReferenceEquals(b.ClaimedBy, this)) b.ClaimedBy = null;
            if (_loot != null && ReferenceEquals(_loot.ClaimedBy, _carry)) _loot.ClaimedBy = null;
            _target = null;
            _loot = null;
        }

        float FlatDistance(Vector3 p)
        {
            var d = p - transform.position;
            d.y = 0f;
            return d.magnitude;
        }

        void OnDisable() => ReleaseClaims();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        internal static void ResetStatics() => WentOffDuty = null;
    }
}
