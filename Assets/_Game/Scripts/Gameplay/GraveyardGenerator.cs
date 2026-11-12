using System.Collections.Generic;
using GraveyardShift.Core.Rng;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;
using Unity.AI.Navigation;
using UnityEngine;

namespace GraveyardShift.Gameplay
{
    /// <summary>
    /// Lays out a fresh graveyard every night: PlotCount graves on a jittered grid around the
    /// portal, types weighted by spawnWeight and gated by GraveTier. Rebakes the NavMesh after.
    /// </summary>
    public sealed class GraveyardGenerator : MonoBehaviour
    {
        [SerializeField] Transform graveRoot;
        [Tooltip("The deposit point. Graves fill outward from here, nearest first.")]
        [SerializeField] Transform portal;
        [Tooltip("Kept clear of graves (spawnClearRadius). Optional.")]
        [SerializeField] Transform playerSpawn;
        [Tooltip("Static set dressing (crypt, trees, lanterns). No grave is placed within decorClearance of its colliders.")]
        [SerializeField] Transform decorRoot;
        [SerializeField, Min(0f)] float decorClearance = 0.9f;
        [Tooltip("Green emissive material for the summon / banish magic. No effect if empty.")]
        [SerializeField] Material summonMaterial;
        [Tooltip("Seconds of delay per metre from the portal, so graves arrive and leave in a wave.")]
        [SerializeField, Min(0f)] float summonWave = 0.05f;

        readonly List<Bounds> _decorBounds = new();
        [Tooltip("Should collect only its children (ground, graves, portal) so the player isn't baked in.")]
        [SerializeField] NavMeshSurface navSurface;

        readonly List<Grave> _spawned = new();
        readonly List<GraveTypeDef> _eligible = new();
        readonly List<Vector2> _cells = new();

        public IReadOnlyList<Grave> Spawned => _spawned;

        public void Generate(GameConfig config, StatSheet stats, RunRng nightRng)
        {
            Clear();

            int count = Mathf.Max(0, stats.GetInt(StatId.PlotCount));
            int tier = stats.GetInt(StatId.GraveTier);

            _eligible.Clear();
            foreach (var t in config.graveTypes)
                if (t != null && t.tier <= tier && t.spawnWeight > 0f) _eligible.Add(t);

            if (_eligible.Count == 0)
            {
                Debug.LogWarning("[GraveyardGenerator] No eligible grave types for tier " + tier, this);
            }
            else
            {
                BuildCells(count, config, nightRng.Map);
                foreach (var cell in _cells)
                {
                    var type = WeightedPicker.Pick(_eligible, t => t.spawnWeight, nightRng.Map);
                    float jitter = config.plotSpacing * 0.15f;
                    var pos = transform.TransformPoint(new Vector3(
                        cell.x + nightRng.Map.Range(-jitter, jitter), 0f,
                        cell.y + nightRng.Map.Range(-jitter, jitter)));
                    // Rows face the portal wall (+Z): headstone fronts toward the player's start.
                    var rot = transform.rotation * Quaternion.Euler(0f, 180f + nightRng.Map.Range(-8f, 8f), 0f);
                    var grave = SpawnGrave(type, pos, rot, nightRng.Loot);
                    _spawned.Add(grave);
                    // In Play mode the Necromancer summons each grave in, in a wave out from the portal.
                    if (Application.isPlaying && summonMaterial != null)
                        GraveSummon.Appear(grave, summonMaterial, WaveDelay(grave.transform.position));
                }
            }

            if (navSurface != null) navSurface.BuildNavMesh();
        }

        /// <summary>Removes the graves and any loot lying on the ground.</summary>
        public void Clear()
        {
            DestroyGraves();
            LootPickup.ReleaseAllLoose();
        }

        /// <summary>
        /// End of the timer: the graves go, loot already dug up stays where it lies. Rebakes the NavMesh
        /// so minions can walk straight across the old plots.
        /// </summary>
        public void ClearGraves()
        {
            // Banish them in a wave (each destroys itself when its effect ends), then rebake once they're gone.
            float last = 0f;
            foreach (var g in _spawned)
            {
                if (g == null) continue;
                if (Application.isPlaying && summonMaterial != null)
                {
                    float d = WaveDelay(g.transform.position);
                    GraveSummon.Banish(g, summonMaterial, d);
                    last = Mathf.Max(last, d);
                }
                else
                {
                    g.gameObject.SetActive(false);
                    Destroy(g.gameObject);
                }
            }
            _spawned.Clear();
            if (navSurface == null) return;
            if (isActiveAndEnabled && last > 0f) StartCoroutine(RebakeAfter(last + 0.7f));
            else navSurface.BuildNavMesh();
        }

        System.Collections.IEnumerator RebakeAfter(float seconds)
        {
            yield return new WaitForSeconds(seconds);
            navSurface.BuildNavMesh();
        }

        float WaveDelay(Vector3 position) =>
            portal == null ? 0f : Mathf.Min(1.5f, Vector3.Distance(position, portal.position) * summonWave);

        void DestroyGraves()
        {
            foreach (var g in _spawned)
                if (g != null)
                {
                    // Destroy is deferred to the end of the frame; hide it now so it can't be dug or rebaked.
                    g.gameObject.SetActive(false);
                    Destroy(g.gameObject);
                }
            _spawned.Clear();
        }

        /// <summary>
        /// Grid cells inside the walled yard (local XZ, yard centred on this transform), nearest the
        /// portal first and lightly shuffled, skipping the portal apron and the spawn point. More plots
        /// therefore means graves further from the portal: longer hauls, which minions pay off.
        /// </summary>
        void BuildCells(int count, GameConfig config, RngStream rng)
        {
            _cells.Clear();
            if (count <= 0) return;

            float spacing = config.plotSpacing;
            var half = config.yardSize * 0.5f - Vector2.one * config.yardMargin;
            var portalLocal = Local(portal);
            var spawnLocal = Local(playerSpawn);

            CollectDecorBounds();
            int nx = Mathf.FloorToInt(half.x * 2f / spacing), nz = Mathf.FloorToInt(half.y * 2f / spacing);
            // Centre the grid in the yard so the leftover margin is even on both sides.
            var origin = new Vector2(-nx * spacing * 0.5f, -nz * spacing * 0.5f);
            var candidates = new List<(Vector2 pos, float key)>();
            for (int x = 0; x <= nx; x++)
            for (int z = 0; z <= nz; z++)
            {
                var p = origin + new Vector2(x * spacing, z * spacing);
                if (portalLocal.HasValue && Vector2.Distance(p, portalLocal.Value) < config.portalClearRadius) continue;
                if (spawnLocal.HasValue && Vector2.Distance(p, spawnLocal.Value) < config.spawnClearRadius) continue;
                if (HitsDecor(p)) continue;
                float d = portalLocal.HasValue ? Vector2.Distance(p, portalLocal.Value) : p.magnitude;
                candidates.Add((p, d + rng.Range(0f, spacing * 0.75f)));
            }
            candidates.Sort((a, b) => a.key.CompareTo(b.key));
            if (count > candidates.Count)
                Debug.LogWarning($"[GraveyardGenerator] {count} plots requested but the yard fits {candidates.Count}.", this);
            for (int i = 0; i < count && i < candidates.Count; i++) _cells.Add(candidates[i].pos);
        }

        /// <summary>Decor colliders as yard-local XZ boxes, grown by decorClearance (a grave is ~1 x 2 m).</summary>
        void CollectDecorBounds()
        {
            _decorBounds.Clear();
            if (decorRoot == null) return;
            Physics.SyncTransforms(); // collider bounds are stale until the physics scene catches up
            foreach (var col in decorRoot.GetComponentsInChildren<Collider>())
            {
                var b = col.bounds; // world space; the yard root is axis-aligned in practice
                var c = transform.InverseTransformPoint(b.center);
                _decorBounds.Add(new Bounds(new Vector3(c.x, 0f, c.z),
                    new Vector3(b.size.x + decorClearance * 2f, 1f, b.size.z + decorClearance * 2f)));
            }
        }

        bool HitsDecor(Vector2 cell)
        {
            var p = new Vector3(cell.x, 0f, cell.y);
            foreach (var b in _decorBounds)
                if (b.Contains(p)) return true;
            return false;
        }

        Vector2? Local(Transform t)
        {
            if (t == null) return null;
            var p = transform.InverseTransformPoint(t.position);
            return new Vector2(p.x, p.z);
        }

        Grave SpawnGrave(GraveTypeDef type, Vector3 pos, Quaternion rot, RngStream lootRng)
        {
            var parent = graveRoot != null ? graveRoot : transform;
            Grave grave;
            Transform mound = null;

            if (type.prefab != null)
            {
                var go = Instantiate(type.prefab, pos, rot, parent);
                if (!go.TryGetComponent(out grave)) grave = go.AddComponent<Grave>();
                mound = go.transform.Find("Mound");
            }
            else
            {
                var go = new GameObject(type.name);
                go.transform.SetParent(parent, false);
                go.transform.SetPositionAndRotation(pos, rot);
                var stoneColor = Color.Lerp(type.greyboxColor, type.rarityGlow, 0.35f);
                Greybox.Primitive(PrimitiveType.Cube, go.transform, new Vector3(0f, 0.55f, -0.75f),
                    new Vector3(0.8f, 1.1f, 0.2f), stoneColor, true, "Headstone");
                mound = Greybox.Primitive(PrimitiveType.Cube, go.transform, new Vector3(0f, 0.15f, 0.15f),
                    new Vector3(0.9f, 0.3f, 1.4f), new Color(0.28f, 0.2f, 0.14f), true, "Mound").transform;
                grave = go.AddComponent<Grave>();
            }

            grave.Init(type, lootRng, mound);
            return grave;
        }
    }
}
