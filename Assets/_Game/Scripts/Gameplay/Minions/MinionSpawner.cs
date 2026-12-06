using System.Collections.Generic;
using GraveyardShift.Core.Rng;
using UnityEngine;
using UnityEngine.AI;

namespace GraveyardShift.Gameplay.Minions
{
    /// <summary>
    /// Raises minions from graves (<see cref="Raise"/>, Raise Dead: piece 2, Task 6, the only spawn; the nightly crew is
    /// retired) and despawns them all at clock-off and nightfall. Skeletons (carpenters too: the plain one, with its
    /// hammer) use <see cref="prefab"/>, zombies <see cref="zombiePrefab"/>, the intern <see cref="internPrefab"/>.
    /// </summary>
    public sealed class MinionSpawner : MonoBehaviour
    {
        [SerializeField] Transform portal;
        [Tooltip("Skeleton prefab with MinionBrain (interns, diggers, loggers, miners, carpenters). If empty, greybox capsules are built.")]
        [SerializeField] MinionBrain prefab;
        [Tooltip("Zombie prefab with MinionBrain (haulers). Falls back to the skeleton prefab.")]
        [SerializeField] MinionBrain zombiePrefab;
        [Tooltip("The Skeleton Intern's own look (the hooded Rogue). Falls back to the skeleton prefab.")]
        [SerializeField] MinionBrain internPrefab;
        [Tooltip("The graves' green summon magic: a minion going off duty sinks away with it. Empty: the generator's.")]
        [SerializeField] Material summonMaterial;
        bool _lookedForMagic;

        /// <summary>The magic minions sink away with (this one's, else the yard generator's, looked up once).</summary>
        Material OffDutyMagic()
        {
            if (summonMaterial == null && !_lookedForMagic)
            {
                _lookedForMagic = true;
                var generator = FindFirstObjectByType<GraveyardGenerator>();
                if (generator != null) summonMaterial = generator.SummonMaterial;
            }
            return summonMaterial;
        }

        readonly List<MinionBrain> _active = new();

        /// <summary>
        /// Fires once for every minion placed, at the moment it rises (<see cref="Raise"/> and <see cref="RaiseAt"/>). The
        /// night counts its staff from it, so a minion that sinks away mid-night still counts on the paper.
        /// </summary>
        public event System.Action<MinionRole> Raised;

        public IReadOnlyList<MinionBrain> Active => _active;

        readonly List<Vector3> _spawnPoints = new();
        /// <summary>Where tonight's minions were raised, in order (on the NavMesh beside each grave; they climb out and walk off).</summary>
        public IReadOnlyList<Vector3> SpawnPoints => _spawnPoints;

        /// <summary>
        /// Raise Dead (piece 2, Task 6), the only way a minion appears: the body in <paramref name="from"/> stands up as a
        /// minion of <paramref name="role"/> on the NavMesh beside the grave. The grave is used up
        /// (<see cref="Grave.EmptyOut"/>: left open and empty, no loot, no dig counted). The minion's walk and work speed
        /// carry <c>RaiseStrength</c>, and it works <c>RaiseDuration</c> seconds unless <c>RaiseUntilClockOff</c> is owned
        /// (<see cref="MinionBrain.InitRaised"/>). Kept in <see cref="Active"/>, so clock-off despawns it. Null (the grave
        /// untouched) when there is no session or no NavMesh near the grave. The climb-out is the caller's (RaiseDeadEffect).
        /// </summary>
        public MinionBrain Raise(MinionRole role, Grave from)
        {
            if (from == null) return null;
            var brain = Place(role, from.transform.position);
            if (brain == null) return null;
            from.EmptyOut();
            Audio.GameAudio.Play(Core.Audio.SoundId.SkeletonRises, brain.transform.position);
            return brain;
        }

        /// <summary>
        /// TEST AND TOOL SEAM. Gameplay never calls this: a player raises through the Spellbook, which calls
        /// <see cref="Raise"/>. This puts a raised minion of <paramref name="role"/> on the NavMesh nearest
        /// <paramref name="at"/> with no climb-out and no grave, for fixtures that need a minion at a spot and for the
        /// late-game stress and bench. It is set up exactly like a raised minion (RaiseStrength, RaiseDuration or
        /// RaiseUntilClockOff) and counts in <see cref="RaisedWorking"/>. Null when there is no session or no NavMesh near.
        /// </summary>
        public MinionBrain RaiseAt(MinionRole role, Vector3 at) => Place(role, at);

        /// <summary>
        /// Whether a minion raised beside <paramref name="grave"/> would stand somewhere it can walk to the portal from
        /// (<see cref="TryRaiseSpot"/>). The Spellbook asks this at a grave's turn, before its mana is taken, so a grave
        /// with no connected spot is skipped unpaid. The answer is kept for the <see cref="Raise"/> that follows in the
        /// same frame, so the path is worked out once.
        /// </summary>
        public bool CanRaiseFrom(Grave grave) => grave != null && TryRaiseSpot(grave.transform.position, out _);

        NavMeshPath _path; // made on first use: Unity objects can't be built in a MonoBehaviour's field initialisers
        Vector3 _spotFor, _spotAt;
        int _spotFrame = -1;
        bool _spotFound;

        /// <summary>How far round a grave the fallback spots are tried, metres.</summary>
        public const float RaiseRingRadius = 1.6f;
        const int RaiseRingSpots = 8;

        /// <summary>
        /// Where a minion raised near <paramref name="near"/> stands: the nearest NavMesh (within 3 m), if it has a
        /// complete path to the portal's deposit point; else the first of <see cref="RaiseRingSpots"/> fixed spots on a
        /// <see cref="RaiseRingRadius"/> ring round it (from due east, anticlockwise; no RNG) that has one. The nearest
        /// NavMesh to a few graves is a cut-off pocket (behind the dais, between the furnace and the north wall), where a
        /// minion would stand for its whole duration. False when no spot reaches the portal. With no portal (or no
        /// NavMesh under it) any NavMesh spot does. Allocates nothing after the first call (one reused path).
        /// </summary>
        bool TryRaiseSpot(Vector3 near, out Vector3 spot)
        {
            if (_spotFrame == Time.frameCount && _spotFor == near) { spot = _spotAt; return _spotFound; }
            _spotFound = FindRaiseSpot(near, out _spotAt);
            _spotFor = near;
            _spotFrame = Time.frameCount;
            spot = _spotAt;
            return _spotFound;
        }

        bool FindRaiseSpot(Vector3 near, out Vector3 spot)
        {
            spot = default;
            bool haveTarget = false;
            NavMeshHit target = default;
            if (portal != null) haveTarget = NavMesh.SamplePosition(portal.position, out target, 4f, NavMesh.AllAreas);
            if (NavMesh.SamplePosition(near, out var hit, 3f, NavMesh.AllAreas)
                && (!haveTarget || Reaches(hit.position, target.position)))
            {
                spot = hit.position;
                return true;
            }
            if (!haveTarget) return false;
            for (int i = 0; i < RaiseRingSpots; i++)
            {
                float a = i * (Mathf.PI * 2f / RaiseRingSpots);
                var guess = near + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * RaiseRingRadius;
                if (!NavMesh.SamplePosition(guess, out hit, 1.5f, NavMesh.AllAreas)) continue;
                if (!Reaches(hit.position, target.position)) continue;
                spot = hit.position;
                return true;
            }
            return false;
        }

        bool Reaches(Vector3 from, Vector3 to)
        {
            _path ??= new NavMeshPath();
            return NavMesh.CalculatePath(from, to, NavMesh.AllAreas, _path) && _path.status == NavMeshPathStatus.PathComplete;
        }

        MinionBrain Place(MinionRole role, Vector3 near)
        {
            var s = GameSession.Current;
            if (s == null) return null;
            if (!TryRaiseSpot(near, out var at)) return null; // no spot beside it reaches the portal: refused
            var source = role switch
            {
                MinionRole.Hauler when zombiePrefab != null => zombiePrefab,
                MinionRole.Intern when internPrefab != null => internPrefab,
                _ => prefab,
            };
            MinionBrain brain = source != null
                ? Instantiate(source, at, Quaternion.identity, transform)
                : BuildGreybox(role, at);
            brain.name = MinionJobs.Title(role);
            brain.Init(role, portal, s.Stats, OffDutyMagic());
            brain.InitRaised(s.Stats);
            _active.Add(brain);
            _spawnPoints.Add(at);
            Raised?.Invoke(role);
            return brain;
        }

        /// <summary>
        /// Raised minions still working: not clocked out (its duration or the overtime grace ended), not off duty or sunk
        /// away, not despawned. The minion cap compares against this, so a minion leaves the cap the moment its time is up.
        /// Allocation-free.
        /// </summary>
        public int RaisedWorking
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _active.Count; i++)
                {
                    var m = _active[i];
                    if (m != null && !m.ClockedOut && !m.IsOffDuty) n++;
                }
                return n;
            }
        }

        /// <summary>
        /// Nightfall (piece 2: the nightly crew is retired, Raise Dead is the only spawn): last night's minions are
        /// cleared and none rise. The minion-count stats are no longer read. The RNG stream is kept in the signature for
        /// the callers; nothing is drawn from it.
        /// </summary>
        public void Respawn(RngStream rng) => DespawnAll();

        /// <summary>Staged nightfall: the same as <see cref="Respawn"/> (it only despawns now), kept as a step of the staging.</summary>
        public System.Collections.IEnumerator RespawnOverFrames(RngStream rng, int perFrame)
        {
            DespawnAll();
            yield break;
        }

        public void DespawnAll()
        {
            foreach (var m in _active)
                if (m != null) Destroy(m.gameObject);
            _active.Clear();
            _spawnPoints.Clear();
        }

        MinionBrain BuildGreybox(MinionRole role, Vector3 position)
        {
            var go = new GameObject(MinionJobs.Title(role));
            go.transform.SetParent(transform, false);
            go.transform.position = position;

            var color = role switch
            {
                MinionRole.Hauler => new Color(0.55f, 0.75f, 0.5f),
                MinionRole.Intern => new Color(0.95f, 0.85f, 0.6f),
                MinionRole.Logger => new Color(0.8f, 0.65f, 0.5f),
                MinionRole.Miner => new Color(0.7f, 0.72f, 0.8f),
                MinionRole.Carpenter => new Color(0.85f, 0.7f, 0.45f),
                MinionRole.Sawyer => new Color(0.75f, 0.6f, 0.4f),
                MinionRole.Smith => new Color(0.6f, 0.6f, 0.65f),
                _ => new Color(0.93f, 0.9f, 0.8f),
            };
            Greybox.Primitive(PrimitiveType.Capsule, go.transform, new Vector3(0f, 0.6f, 0f), new Vector3(0.5f, 0.6f, 0.5f), color, false, "Body");
            Greybox.Primitive(PrimitiveType.Sphere, go.transform, new Vector3(0f, 1.35f, 0f), Vector3.one * 0.4f, color, false, "Head");

            var anchor = new GameObject("StackAnchor").transform;
            anchor.SetParent(go.transform, false);
            anchor.localPosition = new Vector3(0f, 1.6f, 0f);

            var agent = go.AddComponent<NavMeshAgent>();
            agent.radius = 0.3f;
            agent.height = 1.5f;
            agent.angularSpeed = 540f;
            agent.acceleration = 20f;
            agent.stoppingDistance = 0.2f;

            var carry = go.AddComponent<CarryStack>();
            carry.SetAnchor(anchor);
            return go.AddComponent<MinionBrain>();
        }
    }
}
