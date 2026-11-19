using System.Collections.Generic;
using GraveyardShift.Core.Rng;
using GraveyardShift.Core.Stats;
using GraveyardShift.Core.Map;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Districts;
using Unity.AI.Navigation;
using UnityEngine;

namespace GraveyardShift.Gameplay
{
    /// <summary>
    /// Lays out a fresh graveyard every night: PlotCount graves (at most GameConfig.startYardPlotCap) on the
    /// yard's fixed plots, nearest the portal first (PlotLayout, the same every night), types weighted by
    /// spawnWeight and gated by GraveTier. Then, for every
    /// unlocked district (owner, 2026-11-17), its own graves and resource nodes (trees, ore) inside its spawn
    /// areas. Everything it spawns is summoned in, banished at overtime and rebuilt next night. Rebakes the
    /// NavMesh after.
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

        [Tooltip("The map's districts. Unlocked ones get graves and resource nodes every night. Optional.")]
        [SerializeField] DistrictMap districts;
        [Tooltip("Parent for trees / ore nodes. Falls back to graveRoot.")]
        [SerializeField] Transform nodeRoot;

        readonly List<Grave> _spawned = new();
        readonly List<GraveTypeDef> _eligible = new();
        readonly List<Vector2> _cells = new();
        readonly ResourceNodeSpawner _nodes = new();
        readonly List<Bounds> _districtBlockers = new();
        readonly List<Vector3> _districtGraves = new();
        readonly List<GraveTypeEntry> _districtTypes = new();

        public IReadOnlyList<Grave> Spawned => _spawned;
        /// <summary>Tonight's trees and ore veins in the districts.</summary>
        public IReadOnlyList<Breakable> SpawnedNodes => _nodes.Spawned;
        public DistrictMap Map => districts;

        void Awake()
        {
            if (districts == null) districts = GetComponent<DistrictMap>();
        }

        void Update() => _nodes.Tick(Time.time);

        public void Generate(GameConfig config, StatSheet stats, RunRng nightRng)
        {
            Clear();

            // The starting yard is capped; more plots than that only pay off once districts open.
            int count = Mathf.Clamp(stats.GetInt(StatId.PlotCount), 0, config.startYardPlotCap);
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
                BuildCells(count, config);
                foreach (var cell in _cells)
                {
                    var type = WeightedPicker.Pick(_eligible, t => t.spawnWeight, nightRng.Map);
                    // Fixed plots: no jitter, square to the rows (owner, 2026-11-17).
                    var pos = transform.TransformPoint(new Vector3(cell.x, 0f, cell.y));
                    // Rows face the portal wall (+Z): headstone fronts toward the player's start.
                    var rot = transform.rotation * Quaternion.Euler(0f, 180f, 0f);
                    var grave = SpawnGrave(type, pos, rot, nightRng.Loot);
                    _spawned.Add(grave);
                    // In Play mode the Necromancer summons each grave in, in a wave out from the portal.
                    if (Application.isPlaying && summonMaterial != null)
                        GraveSummon.Appear(grave, summonMaterial, WaveDelay(grave.transform.position));
                }
            }

            // After the yard, so the yard's layout draws the same numbers from the Map stream as before districts.
            var map = districts != null ? districts : GetComponent<DistrictMap>();
            if (map != null)
                foreach (var district in map.UnlockedDistricts)
                    GenerateDistrict(district, config, nightRng, tier);

            // Districts are children of this object, so the bake (CollectObjects.Children) includes them;
            // locked ones are inactive and left out.
            if (navSurface != null) navSurface.BuildNavMesh();
        }

        /// <summary>One unlocked district's graves (def.plotCount in its grave areas) and nodes (def.nodeCount).</summary>
        void GenerateDistrict(District district, GameConfig config, RunRng nightRng, int globalTier)
        {
            if (district == null || !district.gameObject.activeInHierarchy) return;
            var def = district.def;
            if (def == null) return;
            var dt = district.transform;
            CollectBounds(district.dressing, _districtBlockers);
            _districtGraves.Clear();

            if (def.plotCount > 0 && def.graveTypes != null && def.graveTypes.Length > 0)
            {
                // Fixed plots (DistrictPlots), the first plotCount of them; only the grave type is rolled.
                var plots = DistrictPlots.Of(district.graveAreas);
                // The district branch (owner, 2026-11-17): only the plots bought so far, and its own tier bonus.
                // Outside a session (review captures) or for a district no node opens, all of them.
                var progress = GameSession.Current != null ? GameSession.Current.Districts : null;
                bool governed = progress != null && progress.Governs(def);
                int open = governed ? progress.OpenPlots(def) : def.plotCount;
                DistrictProgress.Eligible(def, globalTier + (governed ? progress.TierBonus(def) : 0), _districtTypes);
                if (plots.Count < def.plotCount)
                    Debug.LogWarning($"[GraveyardGenerator] {def.name}: {def.plotCount} plots wanted, {plots.Count} fit.", district);
                for (int i = 0; i < open && i < plots.Count && _districtTypes.Count > 0; i++)
                {
                    var type = WeightedPicker.Pick(_districtTypes, e => e.weight, nightRng.Map).type;
                    if (type == null) break; // no grave type has weight
                    var pos = dt.TransformPoint(plots[i].Position);
                    var rot = dt.rotation * Quaternion.Euler(0f, plots[i].Yaw, 0f);
                    var grave = SpawnGrave(type, pos, rot, nightRng.Loot);
                    _spawned.Add(grave);
                    _districtGraves.Add(pos);
                    if (Application.isPlaying && summonMaterial != null)
                        GraveSummon.Appear(grave, summonMaterial, WaveDelay(pos));
                }
            }

            var parent = nodeRoot != null ? nodeRoot : graveRoot != null ? graveRoot : transform;
            foreach (var node in _nodes.Spawn(district, parent, nightRng.Map, _districtBlockers, _districtGraves))
            {
                if (!Application.isPlaying || summonMaterial == null) continue;
                float d = WaveDelay(node.transform.position);
                GraveSummon.Appear(node.gameObject, summonMaterial, d);
                _nodes.HoldUntil(node, Time.time + d + 0.7f); // the summon lasts 0.6 s after its delay
            }
        }

        /// <summary>Removes the graves, the districts' nodes and any loot lying on the ground.</summary>
        public void Clear()
        {
            DestroyGraves();
            _nodes.DestroyAll();
            LootPickup.ReleaseAllLoose();
        }

        /// <summary>
        /// End of the timer: the graves go, loot already dug up stays (loot in an open pit pops up onto the ground,
        /// <see cref="Grave.PopLootOut"/>). Rebakes the NavMesh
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
                    g.PopLootOut();
                    g.gameObject.SetActive(false);
                    Destroy(g.gameObject);
                }
            }
            _spawned.Clear();
            // District trees and ore go the same way.
            if (Application.isPlaying && summonMaterial != null) last = Mathf.Max(last, _nodes.BanishAll(summonMaterial, WaveDelay));
            else _nodes.DestroyAll();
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
        /// The yard's fixed plots (local XZ, yard centred on this transform): whole GameConfig.plotCell cells,
        /// nearest the portal first, skipping the portal apron, the spawn point and dressing. More plots therefore
        /// means graves further from the portal: longer hauls, which minions pay off.
        /// </summary>
        void BuildCells(int count, GameConfig config)
        {
            _cells.Clear();
            if (count <= 0) return;

            var half = config.yardSize * 0.5f - Vector2.one * config.yardMargin;
            var portalLocal = Local(portal);
            var spawnLocal = Local(playerSpawn);
            var cell = config.plotCell;

            CollectDecorBounds();
            var from = portalLocal ?? Vector2.zero;
            var plots = PlotLayout.Grid(new AreaXZ(-half.x, -half.y, half.x, half.y), cell.x, cell.y, from.x, from.y,
                (x, z) => PlotBlocked(new Vector2(x, z), portalLocal, spawnLocal, config));
            if (count > plots.Count)
                Debug.LogWarning($"[GraveyardGenerator] {count} plots requested but the yard fits {plots.Count}.", this);
            for (int i = 0; i < count && i < plots.Count; i++) _cells.Add(new Vector2(plots[i].X, plots[i].Z));
        }

        /// <summary>
        /// Every fixed yard plot (world positions, up to startYardPlotCap), for set dressing that must keep off
        /// the graves (the visual pass's ground paint, grass and props). Same cells the nights use.
        /// </summary>
        public List<Vector3> YardPlotPositions(GameConfig config)
        {
            BuildCells(config.startYardPlotCap, config);
            var list = new List<Vector3>(_cells.Count);
            foreach (var c in _cells) list.Add(transform.TransformPoint(new Vector3(c.x, 0f, c.y)));
            _cells.Clear();
            return list;
        }

        // Half the ground an undug grave covers (the biggest, a family plot, with its stone rim and headstone).
        public static readonly Vector2 GraveHalf = new(1.05f, 1.65f);

        bool PlotBlocked(Vector2 p, Vector2? portalLocal, Vector2? spawnLocal, GameConfig config)
        {
            // Clearances are measured from the grave's edge, not its centre: plots are big now.
            if (portalLocal.HasValue && DistanceToGrave(p, portalLocal.Value) < config.portalClearRadius) return true;
            if (spawnLocal.HasValue && DistanceToGrave(p, spawnLocal.Value) < config.spawnClearRadius) return true;
            var box = new Bounds(new Vector3(p.x, 0f, p.y), new Vector3(GraveHalf.x * 2f, 1f, GraveHalf.y * 2f));
            foreach (var b in _decorBounds)
                if (b.Intersects(box)) return true;
            // Nothing may be under the ground where the pit goes (the crypt workshop's ceiling is 0.7 m down).
            // The ground slabs end 0.1 m down, so they don't count.
            var under = transform.TransformPoint(new Vector3(p.x, -0.15f - PitRoom * 0.5f, p.y));
            return Physics.OverlapBoxNonAlloc(under, new Vector3(GraveHalf.x, PitRoom * 0.5f, GraveHalf.y), s_hits,
                transform.rotation, ~0, QueryTriggerInteraction.Ignore) > 0;
        }

        const float PitRoom = 1.1f; // the deepest pit (1 m) and its floor
        static readonly Collider[] s_hits = new Collider[4];

        static float DistanceToGrave(Vector2 plot, Vector2 point)
        {
            float dx = Mathf.Max(0f, Mathf.Abs(point.x - plot.x) - GraveHalf.x);
            float dz = Mathf.Max(0f, Mathf.Abs(point.y - plot.y) - GraveHalf.y);
            return Mathf.Sqrt(dx * dx + dz * dz);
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

        /// <summary>
        /// A district's dressing colliders as world-space boxes on the ground, grown by decorClearance. Kept in
        /// world space (y flattened) so a district's own transform doesn't matter.
        /// </summary>
        void CollectBounds(Transform root, List<Bounds> into)
        {
            into.Clear();
            if (root == null) return;
            Physics.SyncTransforms(); // collider bounds are stale until the physics scene catches up
            foreach (var col in root.GetComponentsInChildren<Collider>())
            {
                if (!col.enabled) continue;
                var b = col.bounds;
                into.Add(new Bounds(new Vector3(b.center.x, 0f, b.center.z),
                    new Vector3(b.size.x + decorClearance * 2f, 1f, b.size.z + decorClearance * 2f)));
            }
        }

        static bool InsideAny(List<Bounds> boxes, Vector3 world)
        {
            world.y = 0f;
            foreach (var b in boxes)
                if (b.Contains(world)) return true;
            return false;
        }

        Vector2? Local(Transform t)
        {
            if (t == null) return null;
            var p = transform.InverseTransformPoint(t.position);
            return new Vector2(p.x, p.z);
        }

        /// <summary>
        /// Old graves aren't laid with a ruler (visual pass, 2026-11-18): a headstone or cross leans and turns a
        /// few degrees. Cosmetic, so it comes from a hash of the plot's position, not a night RNG stream: the same
        /// plot always leans the same way and no roll in the game shifts.
        /// </summary>
        static void Settle(Transform headstone, Vector3 pos)
        {
            if (headstone == null) return;
            float H(float k) => Mathf.Repeat(Mathf.Sin(pos.x * 12.9898f + pos.z * 78.233f + k) * 43758.5453f, 1f) * 2f - 1f;
            headstone.localRotation *= Quaternion.Euler(H(1f) * 6f, H(2f) * 9f, H(3f) * 7f);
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
                Settle(go.transform.Find("Headstone"), pos);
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
