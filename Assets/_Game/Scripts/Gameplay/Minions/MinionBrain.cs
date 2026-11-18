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
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent), typeof(CarryStack))]
    public sealed class MinionBrain : MonoBehaviour
    {
        enum State { FindWork, MoveToTarget, Work, MoveToLoot, MoveToPortal, Idle }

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
            _agent.isStopped = false;

            switch (_state)
            {
                case State.FindWork: FindWork(); break;
                case State.MoveToTarget: TickMoveToTarget(); break;
                case State.Work: TickWork(s); break;
                case State.MoveToLoot: TickMoveToLoot(); break;
                case State.MoveToPortal: TickMoveToPortal(); break;
                case State.Idle:
                    _idleTimer -= Time.deltaTime;
                    if (_idleTimer <= 0f) _state = State.FindWork;
                    break;
            }
        }

        // Overtime: no graves or nodes left, but the carriers still ferry loose loot to the portal.
        static bool IsWorkPhase(NightPhase p) => p == NightPhase.Running || p == NightPhase.Overtime;

        void FindWork()
        {
            ReleaseClaims();
            ForgetOldIgnores();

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

        void GoToPortal()
        {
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

        float ReachOf(IWorkTarget t) => t is Breakable b ? digReach * 0.6f + b.Radius : digReach;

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
    }
}
