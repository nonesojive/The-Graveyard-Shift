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
    /// overtime until the player clocks off. Skeleton Carpenters (Coffin Contract) ignore the grace too
    /// (<see cref="MinionJobs.WorksThroughOvertime"/>): they craft at the Coffin Bench while it is workable and, in
    /// overtime, go off duty once it isn't.</para>
    /// <para><b>Carpenters</b> only work the Coffin Bench: they claim a work spot (<c>CoffinBench.ClaimSpot</c>), stand at its
    /// <c>WorkSpot</c> and work it with <c>CoffinBench.ApplyWork(this, ...)</c> (which applies CraftSpeed). With nothing
    /// workable or no spot free they wait a step back from their spot. The spot is released whenever they stop.</para>
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent), typeof(CarryStack))]
    public sealed class MinionBrain : MonoBehaviour
    {
        enum State { FindWork, MoveToTarget, Work, MoveToLoot, MoveToPortal, MoveToSmelter, Idle, OffDuty, MoveToBench, MoveToBenchSupply }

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
        bool _skipSmelter; // the hearth already had its share of this load
        bool _skipBench;   // so has the bench's table (Bench Supply)
        /// <summary>How close (flat) to the bench table's centre a carrier sets its bench share down.</summary>
        const float BenchSupplyReach = 1.4f;
        bool _clockedOut; // the grace is over: finish the set-down, then off duty
        // Carpenters: the bench and the work spot claimed there (-1 = none); the spot it last held, where it waits.
        Coffins.CoffinBench _bench;
        int _spot = -1, _homeSpot;
        /// <summary>How close (flat) to its work spot a carpenter starts working, and how close counts when it is stuck.</summary>
        const float SpotReach = 0.45f, StuckSpotReach = 1.2f;
        /// <summary>How far back from its work spot (away from the bench) an idle carpenter waits, clear of a worker there.</summary>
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
            // the player hauling alone): they carry through all of overtime until clock-off. Carpenters craft while the
            // bench is workable (they go off duty themselves once it isn't). Gatherers still stop at the grace.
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
                case State.MoveToBench: TickMoveToBench(); break;
                case State.Work: TickWork(s); break;
                case State.MoveToLoot: TickMoveToLoot(); break;
                case State.MoveToPortal: TickMoveToPortal(); break;
                case State.MoveToSmelter: TickMoveToSmelter(); break;
                case State.MoveToBenchSupply: TickMoveToBenchSupply(); break;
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
            bool delivering = _carry.Count > 0 && (_state == State.MoveToPortal || _state == State.MoveToSmelter || _state == State.MoveToBenchSupply);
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
                if (_carry.Count > 0) GoToPortal(); // the portal (or, with Stoker and Banked Coals, the hearth first)
                else GoOffDuty();
                return;
            }
            if (_carry.Count == 0) { _skipSmelter = false; _skipBench = false; }

            if (Carries && _carry.IsFull) { GoToPortal(); return; }

            if (role == MinionRole.Carpenter) { FindBenchWork(); return; }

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

        // ───────────────────────────── carpenters ─────────────────────────────

        /// <summary>
        /// A carpenter's work is the Coffin Bench only: claim a workable spot (<see cref="Coffins.CoffinBench.ClaimSpot"/>)
        /// and walk to its <c>WorkSpot</c>. With nothing workable (no inputs, not built) or no spot free it waits by its
        /// spot, standing; in overtime, once the bench has nothing workable at all, it goes off duty instead.
        /// </summary>
        void FindBenchWork()
        {
            var bench = Coffins.CoffinBench.Active;
            int spot = bench != null && bench.IsWorkable ? bench.ClaimSpot(this) : -1;
            if (spot < 0)
            {
                // In overtime nothing new can arrive (the table takes nothing), so once the bench has nothing workable
                // it goes off duty; while a craft is still workable (another carpenter's spot) it waits for the spot.
                var s = GameSession.Current;
                if (s != null && s.Clock.Phase == NightPhase.Overtime && (bench == null || !bench.IsWorkable))
                {
                    _clockedOut = true;
                    GoOffDuty();
                    return;
                }
                WaitAtBench(bench);
                return;
            }
            _bench = bench;
            _target = bench;
            _spot = _homeSpot = spot;
            Job = WorkKind.Craft;
            SetDestinationNear(bench.WorkSpot(spot).position);
            _stuckTimer = 0f;
            _state = State.MoveToBench;
        }

        /// <summary>Its claimed spot can still be worked (the bench stands, the night is on, and that spot has a craft or the inputs).</summary>
        bool BenchStillMine() => _bench != null && _spot >= 0 && _bench.IsWorkable && _bench.Core.CanWork(_spot);

        void TickMoveToBench()
        {
            if (!BenchStillMine()) { _state = State.FindWork; return; }
            float d = FlatDistance(_bench.WorkSpot(_spot).position);
            if (d <= SpotReach) { StartBenchWork(); return; }
            if (!_agent.pathPending && (_agent.velocity.sqrMagnitude < 0.01f || _agent.pathStatus != NavMeshPathStatus.PathComplete))
            {
                _stuckTimer += Time.deltaTime;
                if (_stuckTimer >= stuckSeconds)
                {
                    if (d <= StuckSpotReach) StartBenchWork(); // close enough (another minion in the way)
                    else _state = State.FindWork;               // lets the spot go and tries again
                }
            }
            else _stuckTimer = 0f;
        }

        void StartBenchWork()
        {
            if (_agent.isOnNavMesh) _agent.ResetPath();
            _state = State.Work;
        }

        /// <summary>Works its own spot (the bench applies CraftSpeed itself). The crate drops at the bench; nobody here carries it.</summary>
        void TickBenchWork(GameSession s)
        {
            if (!BenchStillMine()) { _state = State.FindWork; return; }
            var to = _bench.WorkPoint - transform.position;
            to.y = 0f;
            if (to.sqrMagnitude > 0.001f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(to), Time.deltaTime * 8f);
            if (_bench.ApplyWork(this, Time.deltaTime, s.Stats.Get(MinionJobs.WorkStat(role)) * _strength))
                _state = State.FindWork; // the next craft, if the table holds its inputs
        }

        /// <summary>Stands a little back from its (last) work spot, idle, and looks again shortly.</summary>
        void WaitAtBench(Coffins.CoffinBench bench)
        {
            _state = State.Idle;
            _idleTimer = idleRecheck;
            if (bench == null)
            {
                if (_agent.isOnNavMesh) _agent.ResetPath();
                return;
            }
            var spot = bench.WorkSpot(_homeSpot).position;
            var back = spot - bench.WorkPoint;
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
            if (_bench != null) { TickBenchWork(s); return; }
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

        // Stoker: smelter-bound items are set down on the hearth first, the rest go on to the portal.
        // Built and accepting, and in overtime only with Banked Coals (DeliveryRules.SmelterTakesDeliveries: the hearth
        // accepts in overtime but starts no smelt, so without Banked Coals everything goes on to the portal).
        static bool SmelterOpen(Smelting.Smelter sm) => sm != null && sm.TakesDeliveries;

        static bool HasStoker(GameSession s) => s != null && s.Stats != null && s.Stats.GetInt(StatId.SmelterStoker) >= 1;

        bool PlansSmelterStop()
        {
            if (!SmelterRouteOpen()) return false;
            foreach (var stop in PlanLoad()) if (stop == DeliveryStop.Smelter) return true;
            return false;
        }

        /// <summary>Stoker owned, the smelter open, and this load has not been to it yet.</summary>
        bool SmelterRouteOpen() => !_skipSmelter && HasStoker(GameSession.Current) && SmelterOpen(Smelting.Smelter.Active);

        // Bench Supply: with the stat and the bench accepting, wood the smelter does not need and ingots go to the bench.
        static bool HasBenchSupply(GameSession s) => s != null && s.Stats != null && s.Stats.GetInt(StatId.BenchSupply) >= 1;

        static bool BenchOpen(Coffins.CoffinBench b) => b != null && b.isActiveAndEnabled && b.Built && b.Core.Accepting;

        bool BenchRouteOpen() => !_skipBench && HasBenchSupply(GameSession.Current) && BenchOpen(Coffins.CoffinBench.Active);

        bool PlansBenchStop()
        {
            if (!BenchRouteOpen()) return false;
            foreach (var stop in PlanLoad()) if (stop == DeliveryStop.Bench) return true;
            return false;
        }

        readonly List<(Smelting.SmeltRole role, int charges)> _planBuffer = new();
        readonly List<(Coffins.BenchRole role, int charges)> _benchBuffer = new();

        /// <summary>
        /// Stops for the carried items (in stack order), budgeted against the hearth and the bench table as they are now.
        /// A stop already made (<c>_skipSmelter</c>, <c>_skipBench</c>) is planned as closed, so what is left goes on.
        /// </summary>
        DeliveryStop[] PlanLoad()
        {
            var s = GameSession.Current;
            var sm = Smelting.Smelter.Active;
            var bench = Coffins.CoffinBench.Active;
            bool smelter = SmelterRouteOpen();
            bool benchOpen = BenchRouteOpen();
            var items = _carry.Carried;
            var load = _planBuffer; // reused (Task 4: no garbage per delivery); Plan copies what it needs
            var benchLoad = _benchBuffer;
            load.Clear();
            benchLoad.Clear();
            for (int i = 0; i < items.Count; i++)
            {
                var def = items[i].Item.Def;
                var role = Smelting.SmelterIntake.Classify(def, out int charges);
                load.Add((role, charges));
                int bc = 0;
                var br = benchOpen ? Coffins.CoffinIntake.Classify(def, s != null ? s.Config : null, out bc) : Coffins.BenchRole.None;
                benchLoad.Add((br, br == Coffins.BenchRole.Wood ? bc : 0));
            }
            // Unclamped: spare fuel on the hearth (fuel above its ore) makes the budget negative, so no branch is sent.
            return DeliveryRules.Plan(load, benchLoad, true, smelter,
                smelter ? sm.Core.OreRoom : 0, smelter ? sm.Core.FuelBudget : 0,
                benchOpen, benchOpen ? bench.WoodRoom : 0, benchOpen ? bench.IngotRoom : 0);
        }

        void TickMoveToSmelter()
        {
            if (_carry.Count == 0) { _state = State.FindWork; return; }
            var sm = Smelting.Smelter.Active;
            if (!SmelterOpen(sm)) { _skipSmelter = true; GoToPortal(); return; } // overtime without Banked Coals, or gone: carry everything on
            if (FlatDistance(sm.HearthCentre) <= 1.5f)
            {
                _agent.ResetPath();
                // Budget again now, with what the hearth has room for at this moment.
                var stops = PlanLoad();
                // Each item's stop is found by its place in the load as planned, not by the order or number of calls.
                var load = new List<LootPickup>(_carry.Carried);
                _carry.SetDownAround(sm.HearthCentre, sm.HearthRadius * 0.7f, p =>
                {
                    int i = load.IndexOf(p);
                    return i >= 0 && stops[i] == DeliveryStop.Smelter;
                });
                _skipSmelter = true; // whatever is left goes on (the bench, then the portal), never back to the hearth
                GoToPortal();
                return;
            }
            if (!_agent.pathPending && _agent.velocity.sqrMagnitude < 0.01f)
            {
                _stuckTimer += Time.deltaTime;
                if (_stuckTimer >= stuckSeconds) { _skipSmelter = true; GoToPortal(); }
            }
            else _stuckTimer = 0f;
        }

        /// <summary>Walks to the bench's table, sets the bench-bound items down on it (filtered), carries the rest on.</summary>
        void TickMoveToBenchSupply()
        {
            if (_carry.Count == 0) { _state = State.FindWork; return; }
            var bench = Coffins.CoffinBench.Active;
            if (!BenchOpen(bench)) { _skipBench = true; GoToPortal(); return; } // overtime or gone
            if (FlatDistance(bench.TableCentre) <= BenchSupplyReach)
            {
                _agent.ResetPath();
                var stops = PlanLoad(); // budget again against the room the table has now
                var load = new List<LootPickup>(_carry.Carried);
                _carry.SetDownAround(bench.TableCentre, bench.TableRadius * 0.7f, p =>
                {
                    int i = load.IndexOf(p);
                    return i >= 0 && stops[i] == DeliveryStop.Bench;
                });
                _skipBench = true;
                GoToPortal();
                return;
            }
            if (!_agent.pathPending && _agent.velocity.sqrMagnitude < 0.01f)
            {
                _stuckTimer += Time.deltaTime;
                if (_stuckTimer >= stuckSeconds) { _skipBench = true; GoToPortal(); }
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
            if (PlansBenchStop())
            {
                SetDestinationNear(Coffins.CoffinBench.Active.TableCentre);
                _stuckTimer = 0f;
                _state = State.MoveToBenchSupply;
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
            // Miners and interns take a grave marker only when nothing else they work is free (MinionJobs.MarkersLast).
            bool markersLast = MinionJobs.MarkersLast(role);
            IWorkTarget lastResort = null;
            float lastD = float.MaxValue;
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
                    if (p.Item.Def != null && p.Item.Def.kind == LootKind.Remains && Takeable(p)) anyRemainsFree = true;
                }
                TallyCarried();
            }

            var session = GameSession.Current;
            bool smelterFeeds = order != null && HasStoker(session) && SmelterOpen(Smelting.Smelter.Active);
            bool benchFeeds = order != null && HasBenchSupply(session) && BenchOpen(Coffins.CoffinBench.Active);

            LootPickup best = null;
            int bestPriority = int.MaxValue;
            float bestD = float.MaxValue;
            for (int i = 0; i < all.Count; i++)
            {
                var p = all[i];
                if (!Takeable(p)) continue;
                var def = p.Item.Def;
                var m = def != null ? def.material : MaterialKind.None;
                int prio = HaulPriority.Of(def != null ? def.kind : LootKind.Goods, m, order, anyRemainsFree, order != null ? CarriedFor(m) : 0, smelterFeeds, benchFeeds);
                if (prio == HaulPriority.Leave || prio > bestPriority) continue;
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
            // Ore and wood on an accepting hearth are about to be eaten (or were refused and stay put until the
            // smelter closes): leave them, or a carrier would take them off and set them back forever.
            if (Smelting.Smelter.Active != null && Smelting.Smelter.Active.Holds(p)) return false;
            // The same for wood and ingots on the coffin bench's accepting table.
            var bench = GraveyardShift.Gameplay.Coffins.CoffinBench.Active;
            if (bench != null && bench.Holds(p)) return false;
            return true;
        }

        static void TallyCarried()
        {
            for (int k = 0; k < s_carriedByKind.Length; k++) s_carriedByKind[k] = 0;
            var stacks = CarryStack.All;
            for (int s = 0; s < stacks.Count; s++)
            {
                var carried = stacks[s].Carried;
                for (int i = 0; i < carried.Count; i++)
                {
                    var def = carried[i].Item.Def;
                    if (def == null || def.material == MaterialKind.None) continue;
                    int k = (int)def.material;
                    if (k < 0 || k >= s_carriedByKind.Length) continue;
                    s_carriedByKind[k] += def.material == MaterialKind.Coffin ? carried[i].Coffins : def.materialUnits;
                }
            }
        }

        /// <summary>Units on heads that would fill a line of <paramref name="m"/>, in <paramref name="m"/> units.</summary>
        static double CarriedFor(MaterialKind m)
        {
            if (m == MaterialKind.None) return 0;
            double sum = 0;
            for (int k = 1; k < s_carriedByKind.Length; k++)
            {
                if (s_carriedByKind[k] <= 0) continue;
                if (Materials.CountsFor((MaterialKind)k, m, out double per)) sum += s_carriedByKind[k] * per;
            }
            return sum;
        }

        void ReleaseClaims()
        {
            if (_target is Grave g && g != null && ReferenceEquals(g.ClaimedBy, this)) g.ClaimedBy = null;
            if (_target is Breakable b && b != null && ReferenceEquals(b.ClaimedBy, this)) b.ClaimedBy = null;
            if (_loot != null && ReferenceEquals(_loot.ClaimedBy, _carry)) _loot.ClaimedBy = null;
            // A carpenter's work spot (clock-off, despawn, the bench no longer workable, or just looking again).
            if (_bench != null) _bench.ReleaseSpot(this);
            else if (role == MinionRole.Carpenter && Coffins.CoffinBench.Active != null) Coffins.CoffinBench.Active.ReleaseSpot(this);
            _bench = null;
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
