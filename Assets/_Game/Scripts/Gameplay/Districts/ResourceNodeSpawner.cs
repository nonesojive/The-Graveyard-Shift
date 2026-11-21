using System;
using System.Collections.Generic;
using GraveyardShift.Core.Map;
using GraveyardShift.Core.Rng;
using GraveyardShift.Data;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GraveyardShift.Gameplay.Districts
{
    /// <summary>
    /// Trees and ore veins in the districts (owner, 2026-11-17): they grow back every night and are banished
    /// at overtime, exactly like graves. Plain C# owned by <see cref="GraveyardGenerator"/>, so generation
    /// stays one entry point and the nodes exist before the NavMesh bake. Each node is a
    /// <see cref="Breakable"/> configured from its <see cref="ResourceNodeDef"/>; hands work on all of them,
    /// tools by ToolRules. While the summon / banish magic plays the Breakable is disabled (GraveSummon only
    /// knows to disable a Grave), so a node can't be worked half-grown.
    /// </summary>
    public sealed class ResourceNodeSpawner
    {
        /// <summary>Clear ground kept between a node and a grave's pivot, on top of the node's own radius.</summary>
        public float GraveClearance = 1.2f;

        readonly List<Breakable> _spawned = new();
        readonly List<(Breakable node, float at)> _held = new();

        public IReadOnlyList<Breakable> Spawned => _spawned;

        /// <summary>
        /// Places <c>def.nodeCount</c> nodes in the district's node areas, weighted by <c>def.nodes</c>, clear of
        /// <paramref name="blockers"/> (world-space boxes, already grown by the decor clearance) and of the graves
        /// at <paramref name="graves"/> (world positions). Returns the new nodes (also in <see cref="Spawned"/>).
        /// </summary>
        public List<Breakable> Spawn(District district, Transform parent, RngStream rng,
            IReadOnlyList<Bounds> blockers, IReadOnlyList<Vector3> graves)
        {
            var made = new List<Breakable>();
            var def = district != null ? district.def : null;
            if (def == null || def.nodeCount <= 0 || def.nodes == null || def.nodes.Length == 0) return made;

            var points = Plan(district, def.nodeCount, rng, blockers, graves, GraveClearance);
            if (points.Count < def.nodeCount)
                Debug.LogWarning($"[ResourceNodeSpawner] {def.name}: {def.nodeCount} nodes wanted, {points.Count} fit.", district);
            var dt = district.transform;
            foreach (var p in points)
            {
                var node = def.nodes[p.Kind].node;
                var pos = dt.TransformPoint(new Vector3(p.X, 0f, p.Z));
                var rot = dt.rotation * Quaternion.Euler(0f, rng.Range(0f, 360f), 0f);
                var made1 = Create(node, pos, rot, parent);
                _spawned.Add(made1);
                made.Add(made1);
            }
            return made;
        }

        /// <summary>Darts thrown after misses, per node wanted.</summary>
        public const int SpareDartsPerNode = 4;
        /// <summary>At least this many darts after misses, however few nodes are wanted.</summary>
        public const int MinSpareDarts = 64;

        /// <summary>
        /// Where <paramref name="count"/> nodes of <paramref name="district"/> would go (district-local XZ, kind = index
        /// into <c>def.nodes</c>), without making anything: the same darts <see cref="Spawn"/> throws. Shared with
        /// <c>DistrictKit.FitNodeCounts</c> (post-playtest fix, 2026-11-21), which sets each forest's and mine's
        /// <c>nodeCount</c> to what lands on every seed, so the data (and the sim that reads it) is honest.
        /// </summary>
        public static List<SpawnPoint> Plan(District district, int count, RngStream rng,
            IReadOnlyList<Bounds> blockers, IReadOnlyList<Vector3> graves, float graveClearance = 1.2f)
        {
            var def = district != null ? district.def : null;
            if (def == null || count <= 0 || def.nodes == null || def.nodes.Length == 0) return new List<SpawnPoint>();
            var areas = new List<AreaXZ>(district.nodeAreas.Count);
            foreach (var r in district.nodeAreas) areas.Add(new AreaXZ(r.xMin, r.yMin, r.xMax, r.yMax));
            var weights = new List<float>(def.nodes.Length);
            var radii = new List<float>(def.nodes.Length);
            foreach (var e in def.nodes)
            {
                weights.Add(e.node != null ? e.weight : 0f);
                radii.Add(e.node != null ? e.node.radius : 0f);
            }

            var dt = district.transform;
            bool Blocked(float x, float z, float r)
            {
                var p = dt.TransformPoint(new Vector3(x, 0f, z));
                p.y = 0f;
                if (blockers != null)
                    foreach (var box in blockers)
                        if (box.SqrDistance(p) < r * r || box.Contains(p)) return true;
                if (graves != null)
                {
                    float min = r + graveClearance;
                    foreach (var g in graves)
                    {
                        float dx = g.x - p.x, dz = g.z - p.z;
                        if (dx * dx + dz * dz < min * min) return true;
                    }
                }
                return false;
            }

            // Spare darts: a node whose kind finds no room doesn't cost a slot (post-playtest fix, 2026-11-21).
            return SpawnLayout.Scatter(areas, count, weights, radii, rng, Blocked, spareDarts: Mathf.Max(count * SpareDartsPerNode, MinSpareDarts));
        }

        /// <summary>
        /// A district's dressing colliders as world-space boxes on the ground, grown by <paramref name="clearance"/>
        /// (y flattened, so the district's own transform doesn't matter). What nodes and graves keep clear of.
        /// </summary>
        public static void DressingBlockers(Transform root, float clearance, List<Bounds> into)
        {
            into.Clear();
            if (root == null) return;
            Physics.SyncTransforms(); // collider bounds are stale until the physics scene catches up
            foreach (var col in root.GetComponentsInChildren<Collider>())
            {
                if (!col.enabled) continue;
                var b = col.bounds;
                into.Add(new Bounds(new Vector3(b.center.x, 0f, b.center.z),
                    new Vector3(b.size.x + clearance * 2f, 1f, b.size.z + clearance * 2f)));
            }
        }

        static Breakable Create(ResourceNodeDef def, Vector3 pos, Quaternion rot, Transform parent)
        {
            string label = string.IsNullOrEmpty(def.displayName) ? def.name : def.displayName;
            GameObject go;
            if (def.prefab != null)
            {
                go = Object.Instantiate(def.prefab, pos, rot, parent);
            }
            else
            {
                go = new GameObject(label);
                go.transform.SetParent(parent, false);
                go.transform.SetPositionAndRotation(pos, rot);
                if (def.workKind == WorkKind.Metal)
                    Greybox.Primitive(PrimitiveType.Cube, go.transform, new Vector3(0f, 0.5f, 0f),
                        new Vector3(1.4f, 1f, 1.2f), new Color(0.42f, 0.45f, 0.52f), true, "Rock");
                else
                {
                    Greybox.Primitive(PrimitiveType.Cylinder, go.transform, new Vector3(0f, 1.5f, 0f),
                        new Vector3(0.45f, 1.5f, 0.45f), new Color(0.36f, 0.27f, 0.2f), true, "Trunk");
                    Greybox.Primitive(PrimitiveType.Sphere, go.transform, new Vector3(0f, 3.2f, 0f),
                        new Vector3(1.8f, 1.4f, 1.8f), new Color(0.2f, 0.24f, 0.18f), true, "Crown");
                }
            }
            go.name = label;
            // The work raycast needs something to hit.
            if (go.GetComponentInChildren<Collider>() == null)
            {
                var cap = go.AddComponent<CapsuleCollider>();
                cap.radius = Mathf.Max(0.3f, def.radius * 0.4f);
                cap.height = 2f;
                cap.center = new Vector3(0f, 1f, 0f);
            }
            if (!go.TryGetComponent(out Breakable b)) b = go.AddComponent<Breakable>();
            b.Configure(label, def.workKind, def.work, def.drops);
            return b;
        }

        /// <summary>Keeps a node unworkable until <paramref name="time"/> (Time.time), while its summon plays.</summary>
        public void HoldUntil(Breakable node, float time)
        {
            if (node == null) return;
            node.enabled = false;
            // Held already (nightfall holds a node at spawn, then sets its time when its summon starts): move the time.
            for (int i = 0; i < _held.Count; i++)
                if (ReferenceEquals(_held[i].Item1, node)) { _held[i] = (node, time); return; }
            _held.Add((node, time));
        }

        /// <summary>Called every frame by the generator: releases nodes whose summon has finished.</summary>
        public void Tick(float time)
        {
            for (int i = _held.Count - 1; i >= 0; i--)
            {
                var (node, at) = _held[i];
                if (node != null && time < at) continue;
                if (node != null) node.enabled = true;
                _held.RemoveAt(i);
            }
        }

        /// <summary>
        /// Overtime: every node still standing sinks away with the banish magic (and destroys itself).
        /// Returns the longest delay used, so the caller knows when to rebake.
        /// </summary>
        public float BanishAll(Material magic, Func<Vector3, float> delayOf)
        {
            _held.Clear();
            float last = 0f;
            foreach (var b in _spawned)
            {
                if (b == null) continue;
                // Broken (or breaking) nodes are already on their way out; an inactive one would never finish the banish.
                if (magic == null || b.Broken || !b.gameObject.activeInHierarchy) { Kill(b.gameObject); continue; }
                b.enabled = false;
                float d = delayOf != null ? delayOf(b.transform.position) : 0f;
                GraveSummon.Banish(b.gameObject, magic, d);
                last = Mathf.Max(last, d);
            }
            _spawned.Clear();
            return last;
        }

        /// <summary>Removes every node now (end of night, or a new night's generation).</summary>
        public void DestroyAll()
        {
            _held.Clear();
            foreach (var b in _spawned)
                if (b != null) Kill(b.gameObject);
            _spawned.Clear();
        }

        static void Kill(GameObject go)
        {
            // Hidden now so it can't be worked or baked; Destroy itself waits for the end of the frame.
            go.SetActive(false);
            if (Application.isPlaying) Object.Destroy(go);
            else Object.DestroyImmediate(go);
        }
    }
}
