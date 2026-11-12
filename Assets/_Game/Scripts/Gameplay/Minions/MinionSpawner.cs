using System.Collections.Generic;
using GraveyardShift.Core.Rng;
using GraveyardShift.Core.Stats;
using UnityEngine;
using UnityEngine.AI;

namespace GraveyardShift.Gameplay.Minions
{
    /// <summary>Spawns MinionDiggers + MinionHaulers around the portal after the NavMesh is baked.</summary>
    public sealed class MinionSpawner : MonoBehaviour
    {
        [SerializeField] Transform portal;
        [Tooltip("Optional prefab with MinionBrain. If empty, greybox capsules are built.")]
        [SerializeField] MinionBrain prefab;
        [SerializeField] float spawnRadius = 3.5f;

        readonly List<MinionBrain> _active = new();

        public IReadOnlyList<MinionBrain> Active => _active;

        public void Respawn(RngStream rng)
        {
            DespawnAll();
            var s = GameSession.Current;
            if (s == null) return;
            int diggers = s.Stats.GetInt(StatId.MinionDiggers);
            int haulers = s.Stats.GetInt(StatId.MinionHaulers);
            for (int i = 0; i < diggers; i++) Spawn(MinionRole.Digger, rng, s.Stats);
            for (int i = 0; i < haulers; i++) Spawn(MinionRole.Hauler, rng, s.Stats);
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

            MinionBrain brain = prefab != null
                ? Instantiate(prefab, hit.position, Quaternion.identity, transform)
                : BuildGreybox(role, hit.position);
            brain.Init(role, portal, stats);
            _active.Add(brain);
        }

        MinionBrain BuildGreybox(MinionRole role, Vector3 position)
        {
            var go = new GameObject(role == MinionRole.Digger ? "Skeleton_Digger" : "Skeleton_Hauler");
            go.transform.SetParent(transform, false);
            go.transform.position = position;

            var color = role == MinionRole.Digger ? new Color(0.93f, 0.9f, 0.8f) : new Color(0.7f, 0.95f, 0.75f);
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
