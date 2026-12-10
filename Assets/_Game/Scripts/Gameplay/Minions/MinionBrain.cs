using System.Collections.Generic;
using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Orders;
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
    /// head still walks it to the portal and sets it down (nothing is stranded on a head). Then it goes off duty
    /// (<see cref="IsOffDuty"/>): <see cref="WentOffDuty"/> fires once (the playtest bot logs it) and it sinks into the
    /// ground with the green banish, hidden until the player clocks off (owner, 2026-11-27). Zombie haulers never clock out (owner, 2026-11-26): they haul through all of
    /// overtime until the player clocks off. The crafters (Skeleton Carpenter, Sawyer, Smith) ignore the grace too
    /// (<see cref="MinionJobs.WorksThroughOvertime"/>): they work their station while it is workable and, in overtime, go
    /// off duty once it isn't.</para>
    /// <para><b>Crafters</b> only work their own worked station (<see cref="MinionJobs.StationFor"/>: bench, sawmill, nail
    /// press): they claim a work spot (<c>Station.ClaimSpot</c>), stand at its <c>WorkSpot</c> and work it with
    /// <c>Station.ApplyWork(this, ...)</c> (which applies the station's speed stat). With nothing workable or no spot free
    /// they wait a step back from their spot. The spot is released whenever they stop. The <b>Intern</b> takes any worked
    /// station the same way, but only when no grave, tree or ore is free for it and its hands are empty
    /// (<see cref="MinionJobs.CraftsLast"/>).</para>
    /// <para><b>Feeding the stations</b> (piece 3): a carrier plans its load with <see cref="DeliveryRules"/> against a
    /// <see cref="StationView"/> of every station (open = built, taking deliveries, its feeder node owned), walks to the
    /// nearest stop the plan names (<c>MoveToStation</c>), plans again there and sets that station's share down, and so on
    /// until only the portal is left. Each station is a stop once per load.</para>
    /// <para><b>Ghost carts</b> (piece 4, Task 10): heading for the portal (or a station in the Production quarter), a
    /// carrier measures the walk there and to each open, accepting cart stop that leads there (NavMesh path lengths, once
    /// per decision; <see cref="Core.Carts.CartRouting.ChooseStop"/>). If a stop is the shorter walk it sets the pieces
    /// routed there down in the cart's bin (<c>MoveToCartStop</c>) and carries the rest on. Each stop once per load.</para>
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent), typeof(CarryStack))]
    public sealed class MinionBrain : MonoBehaviour
    {
        enum State { FindWork, MoveToTarget, Work, MoveToLoot, MoveToPortal, MoveToStation, Idle, OffDuty, MoveToSpot, MoveToCartStop }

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
        bool _clockedOut; // the grace is over: finish the set-down, then off duty
        // Crafters: the station and the work spot claimed there (-1 = none); the spot it last held, where it waits.
        Stations.Station _craft;
        int _spot = -1, _homeSpot;
        /// <summary>How close (flat) to its work spot a crafter starts working, and how close counts when it is stuck.</summary>
        const float SpotReach = 0.45f, StuckSpotReach = 1.2f;
        /// <summary>How far back from its work spot (away from the station) an idle crafter waits, clear of a worker there.</summary>
        const float WaitBack = 0.9f;

        /// <summary>A minion went off duty (its stack is set down; it sinks into the ground and is hidden until clock-off).</summary>
        public static event System.Action<MinionBrain> WentOffDuty;
        /// <summary>The grace is over: no more work or fetching (it may still be finishing a set-down).</summary>
        public bool ClockedOut => _clockedOut;
        /// <summary>Off duty: its stack is set down and it is sinking away, or already hidden (inactive) until clock-off.</summary>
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

        public void Init(MinionRole minionRole, Transform portal, StatSheet stats, Material offDutyMagic = null)
        {
            role = minionRole;
            _portal = portal;
            _offDutyMagic = offDutyMagic;
            _carry.SetFixedCapacity(Mathf.Max(1, MinionJobs.Capacity(role, stats)));
            _carry.AutoCollect = Carries;
            _agent.speed = stats.Get(MinionJobs.MoveStat(role));
            _clockedOut = false;
            _strength = 1f;
            _durationLeft = float.PositiveInfinity;
            _state = State.FindWork;
        }

        /// <summary>
        /// A raised minion (Raise Dead, piece 2, Task 6), after <see cref="Init"/>: <c>RaiseStrength</c> multiplies its walk
        /// and work speed for its whole life (read once, here), and it works <c>RaiseDuration</c> seconds, then
        /// <see cref="EndDuration"/>: unless <c>RaiseUntilClockOff</c> is owned, when it lasts until clock-off. The
        /// duration counts only while it may work (not while it climbs out, during the orientation hold or by day).
        /// The overtime rules are unchanged.
        /// </summary>
        public void InitRaised(StatSheet stats)
        {
            _strength = Mathf.Max(0f, stats.Get(StatId.RaiseStrength));
            _agent.speed = stats.Get(MinionJobs.MoveStat(role)) * _strength;
            _durationLeft = stats.Get(StatId.RaiseUntilClockOff) >= 0.5f
                ? float.PositiveInfinity
                : Mathf.Max(0f, stats.Get(StatId.RaiseDuration));
        }

        /// <summary>RaiseStrength as applied at the raise (1 for a minion that was not raised).</summary>
        public float Strength => _strength;
        /// <summary>Working seconds left before it sets down and sinks away; infinity with RaiseUntilClockOff.</summary>
        public float DurationLeft => _durationLeft;

        float _strength = 1f;
        float _durationLeft = float.PositiveInfinity;

        void Update()
        {
            var s = GameSession.Current;
            if (_holdTimer > 0f) _holdTimer -= Time.deltaTime;
            // The stair top's orientation countdown holds the whole night: minions start with the timer (2026-11-27).
            if (s == null || !IsWorkPhase(s.Clock.Phase) || s.Clock.Orienting || !_agent.isOnNavMesh || _holdTimer > 0f)
            {
                if (_agent.isOnNavMesh) _agent.isStopped = true;
                return;
            }
            // Zombie haulers are the cleanup crew (owner's playtest, 2026-11-26: overtime was two-thirds of a late night,
            // the player hauling alone): they carry through all of overtime until clock-off. Crafters work while their
            // station is workable (they go off duty themselves once it isn't). Gatherers still stop at the grace.
            if (!_clockedOut && !MinionJobs.WorksThroughOvertime(role) && !s.Clock.MinionsOnDuty(s.Stats.Get(StatId.MinionOvertime))) ClockOut();
            // A raised minion's time (Raise Dead): when it runs out it sets down what it carries, then sinks away.
            if (!_clockedOut && _state != State.OffDuty && !float.IsPositiveInfinity(_durationLeft))
            {
                _durationLeft -= Time.deltaTime;
                if (_durationLeft <= 0f) EndDuration();
            }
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
                case State.MoveToSpot: TickMoveToSpot(); break;
                case State.Work: TickWork(s); break;
                case State.MoveToLoot: TickMoveToLoot(); break;
                case State.MoveToPortal: TickMoveToPortal(); break;
                case State.MoveToStation: TickMoveToStation(); break;
                case State.MoveToCartStop: TickMoveToCartStop(); break;
                case State.Idle:
                    _idleTimer -= Time.deltaTime;
                    if (_idleTimer <= 0f) _state = State.FindWork;
                    break;
            }
        }

        // Overtime: no graves or nodes left, but the carriers still ferry loose loot to the portal.
        static bool IsWorkPhase(NightPhase p) => p == NightPhase.Running || p == NightPhase.Overtime;

        /// <summary>
        /// A raised minion's time is up (Raise Dead): the same as the overtime grace ending. Work stops, a carrier walks
        /// its stack in and sets it down, then it sinks away with the green banish. It leaves the minion cap at once
        /// (<see cref="ClockedOut"/>). Safe to call twice.
        /// </summary>
        public void EndDuration()
        {
            _durationLeft = 0f;
            if (!_clockedOut && _state != State.OffDuty) ClockOut();
        }

        /// <summary>The grace is over: drop any work at once; a carrier still sets down what it holds.</summary>
        void ClockOut()
        {
            _clockedOut = true;
            _carry.AutoCollect = false; // walking past loot on the way in must not load it again
            bool delivering = _carry.Count > 0 && (_state == State.MoveToPortal || _state == State.MoveToStation || _state == State.MoveToCartStop);
            if (delivering) return; // already on its way to set the stack down: let it finish
            ReleaseClaims();
            if (_agent.isOnNavMesh) _agent.ResetPath();
            _state = State.FindWork; // FindWork walks a held stack in first, else goes off duty
        }

        /// <summary>
        /// Off duty (owner's playtest, 2026-11-27: "looks weird just having them standing still"): it stops where it is
        /// and sinks back into the ground with the graves' green banish (<see cref="GraveSummon.Dismiss"/>), then is
        /// hidden (inactive) until clock-off despawns it. The brain stays: <see cref="IsOffDuty"/> stays true, and
        /// <see cref="WentOffDuty"/> fires once, before it sinks. Hidden, it holds no claims (OnDisable releases them).
        /// </summary>
        void GoOffDuty()
        {
            ReleaseClaims();
            _state = State.OffDuty;
            _carry.AutoCollect = false;
            if (_agent.isOnNavMesh)
            {
                _agent.ResetPath();
                _agent.isStopped = true;
            }
            WentOffDuty?.Invoke(this);
            if (_offDutyMagic != null && Application.isPlaying) GraveSummon.Dismiss(gameObject, _offDutyMagic, 0f, Core.Audio.SoundId.MinionSinks);
            else gameObject.SetActive(false);
        }

        /// <summary>The green magic it sinks away with when it goes off duty (the spawner hands it the graves' material).</summary>
        Material _offDutyMagic;

        /// <summary>Sinking away: it stands still while the banish plays (then it is hidden and no longer ticks).</summary>
        void TickOffDuty()
        {
            if (_agent.isOnNavMesh) _agent.isStopped = true;
        }

        void FindWork()
        {
            ReleaseClaims();
            ForgetOldIgnores();
            if (_clockedOut)
            {
                if (_carry.Count > 0) GoToPortal(); // the portal (or an open station first: in overtime only with its keep node)
                else GoOffDuty();
                return;
            }
            if (_carry.Count == 0) { _visited.Clear(); _stop = null; _cartStopsUsed.Clear(); _cartStop = null; }

            if (Carries && _carry.IsFull) { GoToPortal(); return; }

            if (MinionJobs.IsCrafter(role)) { FindCraftWork(); return; }

            if (MinionJobs.WorksAnything(role))
            {
                _target = NearestFreeTarget();
                if (_target != null)
                {
                    Claim(_target, this);
                    Job = _target.Kind;
                    _agent.SetDestination(WorkPointOf(_target));
                    _stuckTimer = 0f;
                    _state = State.MoveToTarget;
                    return;
                }
            }

            // The intern works a station only when nothing it digs, chops or mines is free, and not with a load on its head.
            if (MinionJobs.CraftsLast(role) && _carry.Count == 0 && TryClaimNearestCraft()) return;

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
            if (FlatDistance(WorkPointOf(_target)) <= reach)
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

        // ───────────────────────────── crafters ─────────────────────────────

        /// <summary>
        /// A crafter's work is its own worked station (<see cref="MinionJobs.StationFor"/>): claim a workable spot
        /// (<see cref="Stations.Station.ClaimSpot"/>) and walk to its <c>WorkSpot</c>. With nothing workable (no inputs, not
        /// built) or no spot free it waits by its spot, standing; in overtime, once the station has nothing workable at
        /// all, it goes off duty instead.
        /// </summary>
        void FindCraftWork()
        {
            var station = Stations.Station.Find(MinionJobs.StationFor(role));
            int spot = station != null && station.IsWorkable ? station.ClaimSpot(this) : -1;
            if (spot < 0)
            {
                // In overtime nothing new can arrive (the table takes nothing), so once the station has nothing workable
                // it goes off duty; while a craft is still workable (another crafter's spot) it waits for the spot.
                var s = GameSession.Current;
                if (s != null && s.Clock.Phase == NightPhase.Overtime && (station == null || !station.IsWorkable))
                {
                    _clockedOut = true;
                    GoOffDuty();
                    return;
                }
                WaitAtStation(station);
                return;
            }
            WalkToSpot(station, spot);
        }

        /// <summary>
        /// The intern's craft: the nearest worked station it works (<see cref="MinionJobs.WorksStation"/>) that is workable
        /// and has a free spot, claimed and walked to. False (nothing claimed) when there is none.
        /// </summary>
        bool TryClaimNearestCraft()
        {
            var all = Stations.Station.All;
            ulong tried = 0; // stations that had no free spot (stack bits: no garbage)
            for (int pass = 0; pass < all.Count && pass < 64; pass++)
            {
                Stations.Station best = null;
                int bestAt = -1;
                float bestD = float.MaxValue;
                for (int i = 0; i < all.Count && i < 64; i++)
                {
                    var st = all[i];
                    if ((tried & (1UL << i)) != 0 || st == null || st.Def == null || !st.IsWorked || !st.IsWorkable) continue;
                    if (!MinionJobs.WorksStation(role, st.Def.id)) continue;
                    float d = FlatDistance(st.IntakeCentre);
                    if (d < bestD) { bestD = d; best = st; bestAt = i; }
                }
                if (best == null) return false;
                int spot = best.ClaimSpot(this);
                if (spot >= 0) { WalkToSpot(best, spot); return true; }
                tried |= 1UL << bestAt;
            }
            return false;
        }

        void WalkToSpot(Stations.Station station, int spot)
        {
            _craft = station;
            _target = station;
            _spot = _homeSpot = spot;
            Job = WorkKind.Craft;
            SetDestinationNear(station.WorkSpot(spot).position);
            _stuckTimer = 0f;
            _state = State.MoveToSpot;
        }

        /// <summary>Its claimed spot can still be worked (the station stands, the night is on, and that spot has a craft or the inputs).</summary>
        bool CraftStillMine() => _craft != null && _spot >= 0 && _craft.IsWorkable && _craft.Core.CanWork(_spot);

        void TickMoveToSpot()
        {
            if (!CraftStillMine()) { _state = State.FindWork; return; }
            float d = FlatDistance(_craft.WorkSpot(_spot).position);
            if (d <= SpotReach) { StartCraftWork(); return; }
            if (!_agent.pathPending && (_agent.velocity.sqrMagnitude < 0.01f || _agent.pathStatus != NavMeshPathStatus.PathComplete))
            {
                _stuckTimer += Time.deltaTime;
                if (_stuckTimer >= stuckSeconds)
                {
                    if (d <= StuckSpotReach) StartCraftWork(); // close enough (another minion in the way)
                    else _state = State.FindWork;               // lets the spot go and tries again
                }
            }
            else _stuckTimer = 0f;
        }

        void StartCraftWork()
        {
            if (_agent.isOnNavMesh) _agent.ResetPath();
            _state = State.Work;
        }

        /// <summary>Works its own spot (the station applies its speed stat itself). The output drops at the station; nobody here carries it.</summary>
        void TickCraftWork(GameSession s)
        {
            if (!CraftStillMine()) { _state = State.FindWork; return; }
            var to = _craft.WorkPoint - transform.position;
            to.y = 0f;
            if (to.sqrMagnitude > 0.001f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(to), Time.deltaTime * 8f);
            if (_craft.ApplyWork(this, Time.deltaTime, s.Stats.Get(MinionJobs.WorkStat(role)) * _strength))
                _state = State.FindWork; // the next craft, if the station holds its inputs
        }

        /// <summary>Stands a little back from its (last) work spot, idle, and looks again shortly.</summary>
        void WaitAtStation(Stations.Station station)
        {
            _state = State.Idle;
            _idleTimer = idleRecheck;
            if (station == null)
            {
                if (_agent.isOnNavMesh) _agent.ResetPath();
                return;
            }
            var spot = station.WorkSpot(_homeSpot).position;
            var back = spot - station.WorkPoint;
            back.y = 0f;
            var at = spot + (back.sqrMagnitude > 0.01f ? back.normalized : Vector3.back) * WaitBack;
            if (FlatDistance(at) <= 0.8f)
            {
                if (_agent.isOnNavMesh) _agent.ResetPath();
                return;
            }
            var dest = _agent.destination - at;
            dest.y = 0f;
            if (!_agent.hasPath || dest.sqrMagnitude > 1f) SetDestinationNear(at);
        }

        void SetDestinationNear(Vector3 p)
        {
            if (!_agent.isOnNavMesh) return;
            if (NavMesh.SamplePosition(p, out var hit, 1.5f, NavMesh.AllAreas)) p = hit.position;
            _agent.SetDestination(p);
        }

        void TickWork(GameSession s)
        {
            if (_craft != null) { TickCraftWork(s); return; }
            if (!Alive(_target) || !_target.IsWorkable) { _state = State.FindWork; return; }
            var to = _target.transform.position - transform.position;
            to.y = 0f;
            if (to.sqrMagnitude > 0.001f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(to), Time.deltaTime * 8f);
            if (_target.ApplyWork(Time.deltaTime, s.Stats.Get(MinionJobs.WorkStat(role)) * _strength))
                _state = State.FindWork; // the loot pops out; carriers grab it on their next FindWork
        }

        void TickMoveToLoot()
        {
            // CarryStack auto-collects on arrival; the pickup then stops being collectable.
            if (_loot == null || !_loot.IsCollectable) { _state = State.FindWork; return; }
            if (!_agent.pathPending && _agent.remainingDistance < 0.3f)
            {
                // Arrived and it still lies there: walk-past collect would have taken it on the way in (it reaches 1.4 m),
                // so it is out of reach (up on the furnace, behind a collider). Leave it alone for a while, as for a target
                // it can't reach; without this it was picked again at once, forever, the carrier standing under it with
                // its load never delivered (playtest 2026-11-27, night 9 overtime). A carrier filled on the way just
                // goes on (FindWork walks the load in).
                if (_carry.IsFull || !_carry.CanFit(_loot)) _state = State.FindWork;
                else GiveUp(_loot);
                return;
            }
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

        // ───────────────────────────── feeding the stations (piece 3) ─────────────────────────────
        // Stoker feeds the kiln and the smelter, Workshop Supply (Bench Supply's node) the sawmill, the nail press and
        // the bench: a station is open to carriers while built, taking deliveries (in overtime only with its keep node)
        // and its def's feeder node is owned. DeliveryRules says where each carried piece goes; the stops are walked
        // nearest first, each once per load, then the portal. Nothing is lost: what a stop doesn't take goes on.

        /// <summary>How close (flat) to a station's intake centre a carrier sets its share down, at least.</summary>
        const float StationReach = 1.5f;

        // Reused buffers (no garbage per plan): one view per station in Station.All order, and the load as planned.
        StationView[] _views = new StationView[8];
        readonly List<Stations.Station> _viewStations = new();
        int _viewCount;
        readonly List<Stations.Station> _visited = new(); // stops this load has made
        Stations.Station _stop;                            // the stop it is walking to
        readonly List<MaterialKind> _loadKinds = new();
        readonly List<double> _loadUnits = new();
        readonly List<LootPickup> _loadItems = new();
        readonly List<int> _stops = new();
        int _setDownView;
        System.Predicate<LootPickup> _boundHere;
        // Units on other carriers' heads, by material kind (refilled per plan).
        static readonly double[] s_carriedElsewhere = new double[16];
        // Units lying free (loose, not on a station's intake, not on the portal's base), by material kind (refilled per plan).
        static readonly double[] s_lyingFree = new double[16];

        static bool FeederOwned(GameSession s, Stations.Station st) =>
            s != null && s.Stats != null && st.Def != null && s.Stats.GetInt(st.Def.feederStat) >= 1;

        /// <summary>Whether carriers bring this station input now (the visited ones excluded when <paramref name="forPlan"/>).</summary>
        bool OpenToCarriers(GameSession s, Stations.Station st, bool forPlan) =>
            st != null && st.Built && st.TakesDeliveries && FeederOwned(s, st) && !(forPlan && _visited.Contains(st));

        /// <summary>
        /// One view per station in <see cref="Stations.Station.All"/>, into the reused buffer: its inputs, the room each has
        /// now and whether it is open. For a plan (<paramref name="forPlan"/>) each view also says how much of its output is
        /// still to come, and the smelter's how short its fuel is for its ore; the priority reads neither.
        /// </summary>
        void BuildViews(bool forPlan)
        {
            var s = GameSession.Current;
            var all = Stations.Station.All;
            _viewStations.Clear();
            _viewCount = 0;
            if (forPlan) TallyLyingFree();
            for (int i = 0; i < all.Count; i++)
            {
                var st = all[i];
                if (st == null || st.Def == null || st.Core == null) continue;
                if (_viewCount == _views.Length) System.Array.Resize(ref _views, _views.Length * 2);
                var inputs = st.Core.Recipe.inputs;
                ref var v = ref _views[_viewCount];
                if (v.takes == null || v.takes.Length != inputs.Length)
                {
                    v.takes = new MaterialKind[inputs.Length];
                    v.room = new int[inputs.Length];
                    v.unitsPer = new int[inputs.Length];
                }
                v.id = st.Def.id;
                v.makes = st.Core.Recipe.output;
                v.open = OpenToCarriers(s, st, forPlan);
                v.fuelShortForOre = 0;
                v.madeToCome = 0;
                if (forPlan && st.Def.outputItem != null)
                {
                    v.madeToCome = st.Core.JobsToCome * (double)st.Def.outputItem.materialUnits;
                    int made = (int)v.makes;
                    if (made > 0 && made < s_lyingFree.Length) v.madeToCome += s_lyingFree[made];
                }
                for (int k = 0; k < inputs.Length; k++)
                {
                    v.takes[k] = inputs[k].material;
                    v.unitsPer[k] = Mathf.Max(1, inputs[k].unitsPerMaterialUnit);
                    v.room[k] = v.open ? st.RoomFor(inputs[k].material) : 0;
                }
                if (forPlan && v.open && v.id == Core.Stations.StationRecipes.Smelter.id)
                    v.fuelShortForOre = FuelShortForOre(st, s != null ? s.Order : null);
                _viewStations.Add(st);
                _viewCount++;
            }
        }

        /// <summary>
        /// The smelter's fuel units short of its ore: ore on the hearth, less the fuel on hand and the charcoal on other
        /// carriers' heads, still to come from the kiln and lying free, after the order's own short Charcoal (and Wood) lines
        /// take theirs (<see cref="DeliveryRules.FuelShortForOre"/>; this load's own is counted as it is planned). Unclamped.
        /// </summary>
        static double FuelShortForOre(Stations.Station smelter, ShiftOrder order)
        {
            var core = smelter.Core;
            int ore = core.InputFor(MaterialKind.Ore), fuel = core.InputFor(MaterialKind.Charcoal);
            if (ore < 0 || fuel < 0) return 0;
            int perCharcoal = Mathf.Max(1, core.Recipe.inputs[fuel].unitsPerMaterialUnit);
            double charcoal = s_carriedElsewhere[(int)MaterialKind.Charcoal] + s_lyingFree[(int)MaterialKind.Charcoal];
            var kiln = Stations.Station.Find(Core.Stations.StationRecipes.Kiln.id);
            if (kiln != null && kiln.Built && kiln.Core != null && kiln.Def.outputItem != null)
                charcoal += kiln.Core.JobsToCome * kiln.Def.outputItem.materialUnits;
            double forOrder = order != null ? HaulPriority.StillShort(order, MaterialKind.Charcoal) : 0;
            return DeliveryRules.FuelShortForOre(core.Units(ore), core.Units(fuel), perCharcoal, charcoal, forOrder);
        }

        /// <summary>
        /// Material units lying free, by kind, into <see cref="s_lyingFree"/>: loose, collectable, off the portal's base and
        /// not held on a station's intake (that is about to go in, or was refused there). Per plan, no allocation.
        /// </summary>
        static void TallyLyingFree()
        {
            System.Array.Clear(s_lyingFree, 0, s_lyingFree.Length);
            var loose = LootPickup.Loose;
            for (int i = 0; i < loose.Count; i++)
            {
                var p = loose[i];
                var def = p != null ? p.Item.Def : null;
                if (def == null || def.material == MaterialKind.None || !p.IsCollectable) continue;
                int k = (int)def.material;
                if (k <= 0 || k >= s_lyingFree.Length) continue;
                if (Portal.Active != null && Portal.Active.IsOnBase(p.transform.position)) continue;
                if (Stations.Station.AnyHolds(p)) continue;
                if (Carts.CartStop.InAnyBin(p.transform.position)) continue; // in a ghost cart's bin: on its way
                s_lyingFree[k] += def.materialUnits;
            }
        }

        /// <summary>
        /// Plans the carried load (stack order) against the stations as they are now, into <c>_stops</c> (a view index per
        /// item, or <see cref="DeliveryRules.Portal"/>); <c>_loadItems</c> holds the items in the same order.
        /// </summary>
        void PlanLoad()
        {
            var items = _carry.Carried;
            _loadItems.Clear();
            _loadKinds.Clear();
            _loadUnits.Clear();
            for (int i = 0; i < items.Count; i++)
            {
                var def = items[i].Item.Def;
                _loadItems.Add(items[i]);
                _loadKinds.Add(Stations.StationIntake.Classify(def));
                _loadUnits.Add(def != null ? def.materialUnits : 0);
            }
            Tally(s_carriedElsewhere, _carry); // other carriers only: this load is counted as it is planned
            BuildViews(true);
            var order = GameSession.Current != null ? GameSession.Current.Order : null;
            DeliveryRules.PlanInto(_loadKinds, _loadUnits, order, _views, _viewCount, s_carriedElsewhere, _stops);
        }

        /// <summary>The nearest station the plan sends anything to, or null (then the portal).</summary>
        Stations.Station NextStop()
        {
            if (_carry.Count == 0) return null;
            PlanLoad();
            Stations.Station best = null;
            float bestD = float.MaxValue;
            for (int i = 0; i < _stops.Count; i++)
            {
                int v = _stops[i];
                if (v < 0 || v >= _viewStations.Count) continue;
                var st = _viewStations[v];
                float d = FlatDistance(st.IntakeCentre);
                if (d < bestD) { bestD = d; best = st; }
            }
            return best;
        }

        /// <summary>Walks to a station's intake, sets the items planned for it down there (planned again on arrival), carries the rest on.</summary>
        void TickMoveToStation()
        {
            if (_carry.Count == 0) { _state = State.FindWork; return; }
            var st = _stop;
            if (st == null || !OpenToCarriers(GameSession.Current, st, false)) { LeaveStop(st); return; } // overtime without the keep node, or gone
            if (FlatDistance(st.IntakeCentre) <= Mathf.Max(StationReach, st.IntakeRadius + 0.3f))
            {
                _agent.ResetPath();
                PlanLoad(); // budget again against the room the station has now
                _setDownView = _viewStations.IndexOf(st);
                if (_boundHere == null) _boundHere = BoundHere;
                _carry.SetDownAround(st.IntakeCentre, st.IntakeRadius * 0.7f, _boundHere);
                LeaveStop(st);
                return;
            }
            if (!_agent.pathPending && _agent.velocity.sqrMagnitude < 0.01f)
            {
                _stuckTimer += Time.deltaTime;
                if (_stuckTimer >= stuckSeconds) LeaveStop(st);
            }
            else _stuckTimer = 0f;
        }

        /// <summary>Whether a carried piece is planned for the stop being set down at (by its place in the planned load).</summary>
        bool BoundHere(LootPickup p)
        {
            int i = _loadItems.IndexOf(p);
            return i >= 0 && _setDownView >= 0 && _stops[i] == _setDownView;
        }

        /// <summary>Done with this stop for the load (set down, closed or out of reach): on to the next, or the portal.</summary>
        void LeaveStop(Stations.Station st)
        {
            if (st != null && !_visited.Contains(st)) _visited.Add(st);
            _stop = null;
            GoToPortal();
        }

        void GoToPortal()
        {
            var next = NextStop();
            if (TryCartStop(next)) return;
            if (next != null)
            {
                _stop = next;
                SetDestinationNear(next.IntakeCentre);
                _stuckTimer = 0f;
                _state = State.MoveToStation;
                return;
            }
            if (_portal == null) { _state = State.Idle; return; }
            _agent.SetDestination(_portal.position);
            _state = State.MoveToPortal;
        }

        // ───────────────────────────── ghost cart stops (piece 4, Task 10) ─────────────────────────────

        /// <summary>How close (flat) to a cart stop's bin centre a carrier sets its share down.</summary>
        const float CartStopReach = 1.3f;
        /// <summary>The ring its share is set down in, around the bin's centre (inside the bin's 1.2 m).</summary>
        const float CartSetDownRadius = 0.8f;

        Carts.CartStop _cartStop;      // the stop it is walking to
        bool _cartStopForPortal;       // its share is what the plan sends to the portal (else to Production stations)
        readonly List<Carts.CartStop> _cartStopsUsed = new(); // stops this load has made
        readonly List<Carts.CartStop> _cartCandidates = new();
        readonly List<float> _cartWalks = new();
        readonly List<bool> _cartUsable = new();
        NavMeshPath _path;
        static readonly Vector3[] s_corners = new Vector3[64];
        System.Predicate<LootPickup> _boundForCart;

        /// <summary>
        /// Heading for the portal (<paramref name="next"/> null) or a station: a cart stop that leads there and is the
        /// shorter walk takes the pieces routed there (the order-first plan is unchanged: only where each piece is set
        /// down moves). Portal stops lead to the portal, and so does a depot stop still running to the east drop (it pays
        /// at once); a depot stop to the depot leads to the stations in the Production quarter. True if it is on its way.
        /// </summary>
        bool TryCartStop(Stations.Station next)
        {
            var stops = Carts.CartStop.All;
            if (stops.Count == 0 || _carry.Count == 0 || !_agent.isOnNavMesh) return false;
            bool toPortal = next == null;
            var depot = Carts.Depot.Active;
            if (!toPortal && (depot == null || !Carts.CartStop.ProductionYardOpen || !depot.Serves(next.IntakeCentre))) return false;
            if (!AnyBound(toPortal)) return false;

            _cartCandidates.Clear();
            _cartWalks.Clear();
            _cartUsable.Clear();
            for (int i = 0; i < stops.Count; i++)
            {
                var st = stops[i];
                if (st == null || !st.Accepting || _cartStopsUsed.Contains(st)) continue;
                bool leadsToPortal = st.Destination == Data.CartDestination.Portal ||
                                     (st.Destination == Data.CartDestination.Depot && !Carts.CartStop.ProductionYardOpen);
                bool leadsToDepot = st.Destination == Data.CartDestination.Depot && Carts.CartStop.ProductionYardOpen;
                if (toPortal ? !leadsToPortal : !leadsToDepot) continue;
                float walk = WalkTo(st.BinCentre);
                _cartCandidates.Add(st);
                _cartWalks.Add(walk);
                _cartUsable.Add(!float.IsPositiveInfinity(walk));
            }
            if (_cartCandidates.Count == 0) return false;

            Vector3 dest;
            if (toPortal) dest = Portal.Active != null ? Portal.Active.BaseCentre : (_portal != null ? _portal.position : transform.position);
            else dest = next.IntakeCentre;
            float toDest = WalkTo(dest);
            if (float.IsPositiveInfinity(toDest)) toDest = FlatDistance(dest) * 1.5f; // no full path: a generous straight line

            int pick = Core.Carts.CartRouting.ChooseStop(toDest, _cartWalks, _cartUsable);
            if (pick < 0) return false;
            _cartStop = _cartCandidates[pick];
            _cartStopForPortal = toPortal;
            SetDestinationNear(_cartStop.BinCentre);
            _stuckTimer = 0f;
            _state = State.MoveToCartStop;
            return true;
        }

        /// <summary>The NavMesh walk from here to <paramref name="to"/> (a reused path, no allocation); infinity if no full path.</summary>
        float WalkTo(Vector3 to)
        {
            _path ??= new NavMeshPath();
            if (NavMesh.SamplePosition(to, out var hit, 1.5f, NavMesh.AllAreas)) to = hit.position;
            if (!NavMesh.CalculatePath(transform.position, to, NavMesh.AllAreas, _path) || _path.status != NavMeshPathStatus.PathComplete)
                return float.PositiveInfinity;
            int n = _path.GetCornersNonAlloc(s_corners);
            float d = 0f;
            for (int i = 1; i < n; i++) d += Vector3.Distance(s_corners[i - 1], s_corners[i]);
            return d;
        }

        /// <summary>Whether the planned load (<c>_stops</c>) sends anything the way a cart could take it.</summary>
        bool AnyBound(bool toPortal)
        {
            for (int i = 0; i < _stops.Count; i++)
                if (RoutedForCart(i, toPortal)) return true;
            return false;
        }

        /// <summary>The planned piece i goes the cart's way: to the portal, or to a station in the Production quarter.</summary>
        bool RoutedForCart(int i, bool toPortal)
        {
            if (i < 0 || i >= _stops.Count) return false;
            int v = _stops[i];
            if (toPortal) return v == DeliveryRules.Portal;
            var depot = Carts.Depot.Active;
            return v >= 0 && v < _viewStations.Count && depot != null && _viewStations[v] != null && depot.Serves(_viewStations[v].IntakeCentre);
        }

        bool BoundForCart(LootPickup p) => RoutedForCart(_loadItems.IndexOf(p), _cartStopForPortal);

        /// <summary>Walks to a cart stop's bin, sets the pieces routed the cart's way down in it (planned again there), carries the rest on.</summary>
        void TickMoveToCartStop()
        {
            if (_carry.Count == 0) { _state = State.FindWork; return; }
            var st = _cartStop;
            if (st == null || !st.Accepting) { LeaveCartStop(st); return; } // the cart left, or the stop closed: walk it in
            if (FlatDistance(st.BinCentre) <= CartStopReach)
            {
                _agent.ResetPath();
                PlanLoad(); // the order may have moved on since
                if (_boundForCart == null) _boundForCart = BoundForCart;
                _carry.SetDownAround(st.BinCentre, CartSetDownRadius, _boundForCart);
                LeaveCartStop(st);
                return;
            }
            if (!_agent.pathPending && _agent.velocity.sqrMagnitude < 0.01f)
            {
                _stuckTimer += Time.deltaTime;
                if (_stuckTimer >= stuckSeconds) LeaveCartStop(st);
            }
            else _stuckTimer = 0f;
        }

        /// <summary>Done with this stop for the load: on to the next stop, station or the portal.</summary>
        void LeaveCartStop(Carts.CartStop st)
        {
            if (st != null && !_cartStopsUsed.Contains(st)) _cartStopsUsed.Add(st);
            _cartStop = null;
            if (_carry.Count == 0) { _state = State.FindWork; return; }
            GoToPortal();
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

        /// <summary>Where a minion walks to and measures its reach from: a structure's doorstep, else the target's pivot.</summary>
        public static Vector3 WorkPointOf(IWorkTarget t) => t is Grave g ? g.WorkPoint : t.transform.position;

        /// <summary>How close (flat, from the target's pivot) a minion must stand to work it.</summary>
        public static float ReachOf(IWorkTarget t, float digReach) => t is Breakable b ? digReach * 0.6f + b.Radius : digReach;

        /// <summary>This minion's reach to a grave (tests check every target has NavMesh within it).</summary>
        public float DigReach => digReach;

        IWorkTarget NearestFreeTarget()
        {
            IWorkTarget best = null;
            float bestD = float.MaxValue;
            // Miners and interns take a grave marker, or a crypt or mausoleum (a Metal-work grave), only when nothing else
            // they work is free (MinionJobs.MarkersLast).
            bool markersLast = MinionJobs.MarkersLast(role);
            IWorkTarget lastResort = null;
            float lastD = float.MaxValue;
            if (MinionJobs.Works(role, WorkKind.Grave) || MinionJobs.Works(role, WorkKind.Metal))
            {
                var all = Grave.All;
                for (int i = 0; i < all.Count; i++)
                {
                    var g = all[i];
                    if (!g.IsDiggable || !MinionJobs.Works(role, g.Kind) || !Free(g.ClaimedBy) || _ignore.ContainsKey(g)) continue;
                    float d = FlatDistance(g.WorkPoint);
                    if (markersLast && g.IsStructure) { if (d < lastD) { lastD = d; lastResort = g; } continue; }
                    if (d < bestD) { bestD = d; best = g; }
                }
            }
            var nodes = WorkRegistry.Breakables;
            for (int i = 0; i < nodes.Count; i++)
            {
                var b = nodes[i];
                if (b == null || !b.IsWorkable || !MinionJobs.Works(role, b.Kind) || !Free(b.ClaimedBy) || _ignore.ContainsKey(b)) continue;
                float d = FlatDistance(b.transform.position);
                if (markersLast && b.OnGrave) { if (d < lastD) { lastD = d; lastResort = b; } continue; }
                if (d < bestD) { bestD = d; best = b; }
            }
            return best ?? lastResort;
        }

        // Graves are destroyed when the night ends; an interface reference doesn't see Unity's fake null.
        static bool Alive(IWorkTarget t) => t is Object o ? o != null : t != null;

        bool Free(object claimedBy) => claimedBy == null || ReferenceEquals(claimedBy, this) || (claimedBy is Object o && o == null);

        static void Claim(IWorkTarget t, object by)
        {
            if (t is Grave g) g.ClaimedBy = by;
            else if (t is Breakable b) b.ClaimedBy = by;
        }

        // Units already on carriers' heads, by material kind (refilled each NearestFreeLoot call; no allocation).
        static readonly double[] s_carriedByKind = new double[16];

        /// <summary>
        /// The loot to walk to: the lowest <see cref="HaulPriority"/> first (what the shift order still needs, then remains
        /// and coffins, then other materials), the nearest within it. Loot the priority says to leave is never picked.
        /// </summary>
        LootPickup NearestFreeLoot()
        {
            var order = GameSession.Current != null ? GameSession.Current.Order : null;
            var all = LootPickup.Loose;

            bool anyRemainsFree = false;
            if (order != null)
            {
                for (int i = 0; i < all.Count && !anyRemainsFree; i++)
                {
                    var p = all[i];
                    if (p.Item.Def != null && p.Item.Def.kind == LootKind.Remains && !p.OnDepot && Takeable(p)) anyRemainsFree = true;
                }
                Tally(s_carriedByKind, null);
                BuildViews(false); // stations open to carriers: a material feeding one on the way to a short line ranks first
            }

            LootPickup best = null;
            int bestPriority = int.MaxValue;
            float bestD = float.MaxValue;
            for (int i = 0; i < all.Count; i++)
            {
                var p = all[i];
                if (!Takeable(p)) continue;
                var def = p.Item.Def;
                var m = def != null ? def.material : MaterialKind.None;
                int prio = HaulPriority.Of(def != null ? def.kind : LootKind.Goods, m, order, anyRemainsFree, order != null ? HaulPriority.CarriedFor(s_carriedByKind, m) : 0,
                    _views, order != null ? _viewCount : 0);
                if (prio == HaulPriority.Leave || prio > bestPriority) continue;
                // The depot's stock (final review I3) is kept overnight for the stations: a hauler takes a piece off the
                // pad only when the order still needs it, directly or through an open station on a short line (priority
                // 0), never as spare loot for the portal once the order is met.
                if (p.OnDepot && prio != 0) continue;
                float d = FlatDistance(p.transform.position);
                if (prio < bestPriority || d < bestD) { bestPriority = prio; bestD = d; best = p; }
            }
            return best;
        }

        bool Takeable(LootPickup p)
        {
            if (!p.IsCollectable || (p.ClaimedBy != null && !ReferenceEquals(p.ClaimedBy, _carry))) return false;
            if (_ignore.ContainsKey(p) || !_carry.CanFit(p)) return false; // a corpse won't go on a half-full head
            if (Portal.Active != null && Portal.Active.IsOnBase(p.transform.position)) return false; // already delivered
            // Input on any crafting station's accepting intake (ore and charcoal on the smelter's hearth too:
            // about to be eaten, or refused and left there until the station closes).
            if (Stations.Station.AnyHolds(p)) return false;
            if (Carts.CartStop.InAnyBin(p.transform.position)) return false; // set in a ghost cart's bin: the cart's
            return true;
        }

        /// <summary>
        /// Material units on carriers' heads and in ghost carts bound for the portal, by kind, into <paramref name="into"/> (cleared first); a crate counts its
        /// coffins. <paramref name="skip"/>'s stack is left out (null = count every carrier).
        /// </summary>
        static void Tally(double[] into, CarryStack skip)
        {
            for (int k = 0; k < into.Length; k++) into[k] = 0;
            var stacks = CarryStack.All;
            for (int s = 0; s < stacks.Count; s++)
            {
                if (stacks[s] == null || ReferenceEquals(stacks[s], skip)) continue;
                var carried = stacks[s].Carried;
                for (int i = 0; i < carried.Count; i++) Count(into, carried[i].Item.Def, carried[i].Coffins);
            }
            var stops = Carts.CartStop.All;
            for (int s = 0; s < stops.Count; s++)
            {
                if (stops[s] == null || !stops[s].PaysOnTip || stops[s].Cart == null) continue;
                var load = stops[s].Cart.Load;
                for (int i = 0; i < load.Count; i++) Count(into, load[i].Def, stops[s].Cart.CoffinsAt(i));
            }
        }

        static void Count(double[] into, Data.LootDef def, int coffins)
        {
            if (def == null || def.material == MaterialKind.None) return;
            int k = (int)def.material;
            if (k < 0 || k >= into.Length) return;
            into[k] += def.material == MaterialKind.Coffin ? coffins : def.materialUnits;
        }

        void ReleaseClaims()
        {
            if (_target is Grave g && g != null && ReferenceEquals(g.ClaimedBy, this)) g.ClaimedBy = null;
            if (_target is Breakable b && b != null && ReferenceEquals(b.ClaimedBy, this)) b.ClaimedBy = null;
            if (_loot != null && ReferenceEquals(_loot.ClaimedBy, _carry)) _loot.ClaimedBy = null;
            // A crafter's work spot (clock-off, despawn, the station no longer workable, or just looking again).
            if (_craft != null) _craft.ReleaseSpot(this);
            else if (MinionJobs.IsCrafter(role)) Stations.Station.Find(MinionJobs.StationFor(role))?.ReleaseSpot(this);
            _craft = null;
            _spot = -1;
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
