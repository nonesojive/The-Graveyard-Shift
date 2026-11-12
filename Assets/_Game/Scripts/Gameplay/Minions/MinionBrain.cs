using GraveyardShift.Core.Night;
using GraveyardShift.Core.Stats;
using UnityEngine;
using UnityEngine.AI;

namespace GraveyardShift.Gameplay.Minions
{
    public enum MinionRole
    {
        Digger = 0,
        Hauler = 1,
    }

    /// <summary>
    /// Tiny state machine: FindWork → MoveToGrave → Dig → (collect) → MoveToPortal.
    /// Haulers skip digging and only ferry loose loot. Claims stop minions dogpiling one target.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent), typeof(CarryStack))]
    public sealed class MinionBrain : MonoBehaviour
    {
        enum State { FindWork, MoveToGrave, Dig, MoveToLoot, MoveToPortal, Idle }

        [SerializeField] MinionRole role;
        [SerializeField] float digReach = 1.7f;
        [SerializeField] float idleRecheck = 0.5f;

        NavMeshAgent _agent;
        CarryStack _carry;
        Transform _portal;
        State _state;
        Grave _grave;
        LootPickup _loot;
        float _idleTimer;
        float _holdTimer;

        public MinionRole Role => role;
        /// <summary>True while standing at a grave digging (drives the dig animation).</summary>
        public bool IsDigging => _state == State.Dig;
        /// <summary>The grave being dug, or null.</summary>
        public Grave DigTarget => _state == State.Dig ? _grave : null;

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
            _carry.SetFixedCapacity(stats.GetInt(StatId.MinionCarryCapacity));
            _carry.AutoCollect = true;
            _agent.speed = stats.Get(StatId.MinionMoveSpeed);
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
                case State.MoveToGrave: TickMoveToGrave(); break;
                case State.Dig: TickDig(s); break;
                case State.MoveToLoot: TickMoveToLoot(); break;
                case State.MoveToPortal: TickMoveToPortal(); break;
                case State.Idle:
                    _idleTimer -= Time.deltaTime;
                    if (_idleTimer <= 0f) _state = State.FindWork;
                    break;
            }
        }

        // Overtime: no graves left, but haulers and diggers alike still ferry loose loot to the portal.
        static bool IsWorkPhase(NightPhase p) => p == NightPhase.Running || p == NightPhase.Overtime;

        void FindWork()
        {
            ReleaseClaims();

            if (_carry.IsFull) { GoToPortal(); return; }

            if (role == MinionRole.Digger)
            {
                _grave = NearestFreeGrave();
                if (_grave != null)
                {
                    _grave.ClaimedBy = this;
                    _agent.SetDestination(_grave.transform.position);
                    _state = State.MoveToGrave;
                    return;
                }
            }

            _loot = NearestFreeLoot();
            if (_loot != null)
            {
                _loot.ClaimedBy = _carry;
                _agent.SetDestination(_loot.transform.position);
                _state = State.MoveToLoot;
                return;
            }

            if (_carry.Count > 0) { GoToPortal(); return; }

            _state = State.Idle;
            _idleTimer = idleRecheck;
        }

        void TickMoveToGrave()
        {
            // Auto-collect can fill us up en route; deposit first rather than dig loot we can't carry.
            if (_grave == null || !_grave.IsDiggable || _carry.IsFull) { _state = State.FindWork; return; }
            if (FlatDistance(_grave.transform.position) <= digReach)
            {
                _agent.ResetPath();
                _state = State.Dig;
            }
        }

        void TickDig(GameSession s)
        {
            if (_grave == null || !_grave.IsDiggable) { _state = State.FindWork; return; }
            var to = _grave.transform.position - transform.position;
            to.y = 0f;
            if (to.sqrMagnitude > 0.001f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(to), Time.deltaTime * 8f);
            if (_grave.ApplyDig(Time.deltaTime, s.Stats.Get(StatId.MinionDigSpeed)))
                _state = State.FindWork; // loot pops out; next FindWork grabs it
        }

        void TickMoveToLoot()
        {
            // CarryStack auto-collects on arrival; the pickup then stops being collectable.
            if (_loot == null || !_loot.IsCollectable) { _state = State.FindWork; return; }
            if (!_agent.pathPending && _agent.remainingDistance < 0.3f) _state = State.FindWork;
        }

        void TickMoveToPortal()
        {
            if (_carry.Count == 0) _state = State.FindWork; // portal emptied us
        }

        void GoToPortal()
        {
            if (_portal == null) { _state = State.Idle; return; }
            _agent.SetDestination(_portal.position);
            _state = State.MoveToPortal;
        }

        Grave NearestFreeGrave()
        {
            Grave best = null;
            float bestD = float.MaxValue;
            var all = Grave.All;
            for (int i = 0; i < all.Count; i++)
            {
                var g = all[i];
                if (!g.IsDiggable || (g.ClaimedBy != null && !ReferenceEquals(g.ClaimedBy, this))) continue;
                float d = FlatDistance(g.transform.position);
                if (d < bestD) { bestD = d; best = g; }
            }
            return best;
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
                if (!_carry.CanFit(p)) continue; // a corpse won't go on a half-full head
                float d = FlatDistance(p.transform.position);
                if (d < bestD) { bestD = d; best = p; }
            }
            return best;
        }

        void ReleaseClaims()
        {
            if (_grave != null && ReferenceEquals(_grave.ClaimedBy, this)) _grave.ClaimedBy = null;
            if (_loot != null && ReferenceEquals(_loot.ClaimedBy, _carry)) _loot.ClaimedBy = null;
            _grave = null;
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
