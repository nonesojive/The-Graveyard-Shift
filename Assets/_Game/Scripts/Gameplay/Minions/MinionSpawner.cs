using System.Collections.Generic;
using GraveyardShift.Core.Rng;
using GraveyardShift.Core.Stats;
using UnityEngine;
using UnityEngine.AI;

namespace GraveyardShift.Gameplay.Minions
{
    /// <summary>
    /// Spawns every minion the stats call for (interns, diggers, zombie haulers, loggers, miners) around the
    /// portal after the NavMesh is baked. Skeletons use <see cref="prefab"/>, zombies <see cref="zombiePrefab"/>.
    /// </summary>
    public sealed class MinionSpawner : MonoBehaviour
    {
        [SerializeField] Transform portal;
        [Tooltip("Skeleton prefab with MinionBrain (interns, diggers, loggers, miners). If empty, greybox capsules are built.")]
        [SerializeField] MinionBrain prefab;
        [Tooltip("Zombie prefab with MinionBrain (haulers). Falls back to the skeleton prefab.")]
        [SerializeField] MinionBrain zombiePrefab;
        [Tooltip("The Skeleton Intern's own look (the hooded Rogue). Falls back to the skeleton prefab.")]
        [SerializeField] MinionBrain internPrefab;
        [SerializeField] float spawnRadius = 3.5f;

        readonly List<MinionBrain> _active = new();

        public IReadOnlyList<MinionBrain> Active => _active;

        public void Respawn(RngStream rng)
        {
            DespawnAll();
            var s = GameSession.Current;
            if (s == null) return;
            foreach (var role in MinionJobs.All)
                for (int i = 0, n = s.Stats.GetInt(MinionJobs.CountStat(role)); i < n; i++) Spawn(role, rng, s.Stats);
        }

        public void DespawnAll()
        {
            foreach (var m in _active)
                if (m != null) Destroy(m.gameObject);
            _active.Clear();
        }

        void Spawn(MinionRole role, RngStream rng, StatSheet stats)
        {
            var center = portal != null ? portal.position : transform.position;
            float a = rng.Range(0f, Mathf.PI * 2f);
            var guess = center + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * spawnRadius;
            if (!NavMesh.SamplePosition(guess, out var hit, 4f, NavMesh.AllAreas))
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
            brain.Init(role, portal, stats);
            _active.Add(brain);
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
