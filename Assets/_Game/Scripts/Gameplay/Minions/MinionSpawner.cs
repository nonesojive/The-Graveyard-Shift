using System.Collections.Generic;
using GraveyardShift.Core.Rng;
using GraveyardShift.Core.Stats;
using UnityEngine;
using UnityEngine.AI;

namespace GraveyardShift.Gameplay.Minions
{
    /// <summary>
    /// Spawns every minion the stats call for (interns, diggers, zombie haulers, loggers, miners, carpenters) around
    /// the portal after the NavMesh is baked. Skeletons (carpenters too: the plain one, with its hammer) use
    /// <see cref="prefab"/>, zombies <see cref="zombiePrefab"/>.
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
        [SerializeField] float spawnRadius = 3.5f;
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

        public IReadOnlyList<MinionBrain> Active => _active;

        readonly List<Vector3> _spawnPoints = new();
        /// <summary>Where tonight's minions were put down, in spawn order (they walk off; tests compare nightfalls by these).</summary>
        public IReadOnlyList<Vector3> SpawnPoints => _spawnPoints;

        /// <summary>
        /// SPIKE (necro powers, throwaway): a minion raised from a grave by a cast, at <paramref name="at"/>. Kept in
        /// <see cref="Active"/> so clock-off despawns it like the nightly crew.
        /// </summary>
        public MinionBrain SpawnSummoned(MinionRole role, Vector3 at)
        {
            var s = GameSession.Current;
            if (s == null) return null;
            if (!NavMesh.SamplePosition(at, out var hit, 3f, NavMesh.AllAreas)) return null;
            var source = role switch
            {
                MinionRole.Hauler when zombiePrefab != null => zombiePrefab,
                MinionRole.Intern when internPrefab != null => internPrefab,
                _ => prefab,
            };
            MinionBrain brain = source != null
                ? Instantiate(source, hit.position, Quaternion.identity, transform)
                : BuildGreybox(role, hit.position);
            brain.name = MinionJobs.Title(role) + " (summoned)";
            brain.Init(role, portal, s.Stats, OffDutyMagic());
            Audio.GameAudio.Play(Core.Audio.SoundId.SkeletonRises, hit.position);
            _active.Add(brain);
            return brain;
        }

        public void Respawn(RngStream rng)
        {
            DespawnAll();
            var s = GameSession.Current;
            if (s == null) return;
            if (Spike.NecroPowers.SuppressNightlyCrew) return; // SPIKE: minions only come from casts
            foreach (var role in MinionJobs.All)
                for (int i = 0, n = s.Stats.GetInt(MinionJobs.CountStat(role)); i < n; i++) Spawn(role, rng, s.Stats);
        }

        /// <summary>
        /// Staged nightfall (Task 4): the same spawns in the same order (so the same draws from the Minions stream),
        /// <paramref name="perFrame"/> a frame. Runs after the night's NavMesh is ready.
        /// </summary>
        public System.Collections.IEnumerator RespawnOverFrames(RngStream rng, int perFrame)
        {
            DespawnAll();
            var s = GameSession.Current;
            if (s == null) yield break;
            if (Spike.NecroPowers.SuppressNightlyCrew) yield break; // SPIKE: minions only come from casts
            int made = 0;
            foreach (var role in MinionJobs.All)
                for (int i = 0, n = s.Stats.GetInt(MinionJobs.CountStat(role)); i < n; i++)
                {
                    Spawn(role, rng, s.Stats);
                    if (++made % Mathf.Max(1, perFrame) == 0) yield return null;
                }
        }

        public void DespawnAll()
        {
            foreach (var m in _active)
                if (m != null) Destroy(m.gameObject);
            _active.Clear();
            _spawnPoints.Clear();
        }

        void Spawn(MinionRole role, RngStream rng, StatSheet stats)
        {
            var center = portal != null ? portal.position : transform.position;
            float a = rng.Range(0f, Mathf.PI * 2f);
            if (!SpawnPoint(center, a, out var hit))
            {
                Debug.LogWarning("[MinionSpawner] No NavMesh near portal; is the surface baked?", this);
                return;
            }

            var source = role switch
            {
                MinionRole.Hauler when zombiePrefab != null => zombiePrefab,
                MinionRole.Intern when internPrefab != null => internPrefab,
                _ => prefab,
            };
            MinionBrain brain = source != null
                ? Instantiate(source, hit.position, Quaternion.identity, transform)
                : BuildGreybox(role, hit.position);
            brain.name = MinionJobs.Title(role);
            brain.Init(role, portal, stats, OffDutyMagic());
            Audio.GameAudio.Play(Core.Audio.SoundId.SkeletonRises, hit.position);
            _active.Add(brain);
            _spawnPoints.Add(hit.position);
        }

        NavMeshPath _path; // made on first use: Unity objects can't be built in a MonoBehaviour's field initialisers

        /// <summary>
        /// A spot on the circle round the portal, snapped to the NavMesh, that can walk to the deposit point. The
        /// nearest NavMesh to some angles is a cut-off pocket (behind the dais, between the furnace and the north
        /// wall), where a minion would stand all night; those angles are skipped, trying the circle 30 deg at a time.
        /// </summary>
        bool SpawnPoint(Vector3 center, float angle, out NavMeshHit hit)
        {
            bool haveTarget = NavMesh.SamplePosition(center, out var target, 4f, NavMesh.AllAreas);
            bool any = false;
            NavMeshHit first = default;
            for (int i = 0; i < 12; i++)
            {
                float a = angle + i * (Mathf.PI / 6f);
                var guess = center + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * spawnRadius;
                if (!NavMesh.SamplePosition(guess, out hit, 4f, NavMesh.AllAreas)) continue;
                if (!any) { first = hit; any = true; }
                if (!haveTarget) return true;
                _path ??= new NavMeshPath();
                if (NavMesh.CalculatePath(hit.position, target.position, NavMesh.AllAreas, _path)
                    && _path.status == NavMeshPathStatus.PathComplete)
                    return true;
            }
            hit = first;
            if (any) Debug.LogWarning("[MinionSpawner] No spawn point round the portal reaches it; using a cut-off one.", this);
            return any;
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
