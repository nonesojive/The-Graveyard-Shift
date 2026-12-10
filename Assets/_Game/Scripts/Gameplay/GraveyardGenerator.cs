using System.Collections.Generic;
using GraveyardShift.Core.Rng;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Districts;
using Unity.AI.Navigation;
using GraveyardShift.Core.Map;
using UnityEngine;

namespace GraveyardShift.Gameplay
{
    /// <summary>
    /// Lays out a fresh graveyard every night (piece 4 map): the yard's six fixed plots (from the MapLayout, set by the
    /// scene build) each get the StartYard's grave (Shallow). Then every unlocked district (owner, 2026-11-17) gets the
    /// first <c>OpenPlots</c> of its plot spots (nearest its gate first) as its grave (<c>GraveFor</c>: Older Dead lifts it)
    /// and the first <c>OpenNodes</c> of its node spots as trees or ore. Everything it spawns is summoned in, banished at
    /// overtime and rebuilt next night. Rebakes the NavMesh after.
    /// </summary>
    public sealed class GraveyardGenerator : MonoBehaviour
    {
        [SerializeField] Transform graveRoot;
        [Tooltip("The deposit point. Graves fill outward from here, nearest first.")]
        [SerializeField] Transform portal;
        [Tooltip("The yard's fixed plots in world space (the MapLayout's StartYard plots; set by the scene build).")]
        [SerializeField] List<MapLayout.PlotSpot> yardPlots = new();
        [Tooltip("Green emissive material for the summon / banish magic. No effect if empty.")]
        [SerializeField] Material summonMaterial;
        /// <summary>The summon / banish magic (MinionSpawner borrows it when it has none of its own).</summary>
        public Material SummonMaterial => summonMaterial;

        [Tooltip("The grave opening for districts below the yard: writes GroundStencil.Sunken (2), so their pits never cut the yard's ground.")]
        [SerializeField] Material sunkenOpening;
        [Tooltip("The grave opening for raised districts: writes GroundStencil.Raised (3).")]
        [SerializeField] Material raisedOpening;
        [Tooltip("The grave openings for the Family Terraces' two upper ledges (GroundStencil.Ledge, HighLedge).")]
        [SerializeField] Material ledgeOpening, highLedgeOpening;

        /// <summary>The opening material for a grave on a floor at <paramref name="floorY"/>; null at yard level (the prefab's own, stencil 1).</summary>
        public Material OpeningFor(float floorY)
        {
            switch (GroundStencil.ForFloor(floorY))
            {
                case GroundStencil.Sunken: return sunkenOpening;
                case GroundStencil.Raised: return raisedOpening;
                case GroundStencil.Ledge: return ledgeOpening;
                case GroundStencil.HighLedge: return highLedgeOpening;
                default: return null;
            }
        }

        /// <summary>Gives a grave on a sunken or raised floor that floor's opening, so its pit cuts only its own floor's ground.</summary>
        void UseFloorOpening(Grave grave, float floorY)
        {
            var op = OpeningFor(floorY);
            if (op == null) return;
            var opening = grave.transform.Find("Plot/Opening");
            if (opening != null && opening.TryGetComponent<Renderer>(out var r)) r.sharedMaterial = op;
        }
        [Tooltip("Seconds of delay per metre from the portal, so graves arrive and leave in a wave.")]
        [SerializeField, Min(0f)] float summonWave = 0.05f;

        [Tooltip("Should collect only its children (ground, graves, portal) so the player isn't baked in.")]
        [SerializeField] NavMeshSurface navSurface;

        [Tooltip("The map's districts. Unlocked ones get graves and resource nodes every night. Optional.")]
        [SerializeField] DistrictMap districts;
        [Tooltip("Parent for trees / ore nodes. Falls back to graveRoot.")]
        [SerializeField] Transform nodeRoot;

        readonly List<Grave> _spawned = new();
        readonly List<GraveTypeDef> _eligible = new();
        readonly List<Vector3> _yardPositions = new();
        readonly ResourceNodeSpawner _nodes = new();
        // Summons waiting for the night's NavMesh bake (see Generate).
        readonly List<(GameObject go, float delay)> _summons = new();

        /// <summary>
        /// Night 0's one grave sits on this yard plot (an index into <see cref="YardPlots"/>): the plot nearest the straight
        /// walk from the stair top to the portal (OnboardingSceneTests.OnboardingPlot_IsNearestTheStairsToPortalWalk). On the
        /// piece 4 map that is the first, (-8, 5); Night 0 is redone with the core loop (Task 12).
        /// </summary>
        public const int OnboardingPlot = 0;
        public IReadOnlyList<Grave> Spawned => _spawned;
        /// <summary>Tonight's trees and ore veins in the districts.</summary>
        public IReadOnlyList<Breakable> SpawnedNodes => _nodes.Spawned;
        public DistrictMap Map => districts;
        /// <summary>The yard's fixed plots (world positions), the same every night: where its graves go.</summary>
        public IReadOnlyList<Vector3> YardPlots
        {
            get
            {
                if (_yardPositions.Count != yardPlots.Count)
                {
                    _yardPositions.Clear();
                    foreach (var p in yardPlots) _yardPositions.Add(p.position);
                }
                return _yardPositions;
            }
        }

        /// <summary>The scene build: the yard's plots from the MapLayout (world space).</summary>
        public void SetYardPlots(IReadOnlyList<MapLayout.PlotSpot> spots)
        {
            yardPlots.Clear();
            if (spots != null) yardPlots.AddRange(spots);
            _yardPositions.Clear();
        }

        /// <summary>The yard's fixed plots with their yaw (the MapLayout's facing; graves stand turned 180 degrees from it).</summary>
        public IReadOnlyList<MapLayout.PlotSpot> YardPlotSpots => yardPlots;

        void Awake()
        {
            if (districts == null) districts = GetComponent<DistrictMap>();
            SkipAgentAndObstacleFilters(navSurface);
        }

        /// <summary>
        /// Nothing under the yard's surface carries a NavMeshAgent or a NavMeshObstacle (minions live under Systems, the
        /// project has no obstacles), so the surface's two source filters only cost time: each runs GetComponent on every
        /// collected collider, and in the editor every miss builds an error message. That was half of the late game's
        /// second-nightfall frame-13 spike (piece 3 fix wave, I2: the bake frame's collection went from ~7.8 ms, 2.4 ms of
        /// it GetComponentNullErrorMessage, to ~3.4 ms; the other half was a streamed loop's teardown, see GameAudio's
        /// Loop). The sources are the same either way.
        /// </summary>
        public static void SkipAgentAndObstacleFilters(NavMeshSurface surface)
        {
            if (surface == null) return;
            surface.ignoreNavMeshAgent = false;
            surface.ignoreNavMeshObstacle = false;
        }

        void Update() => _nodes.Tick(Time.time);

        static readonly Unity.Profiling.ProfilerMarker s_clearMarker = new("GS.Generate.Clear"), s_bakeMarker = new("GS.Generate.Bake"), s_summonMarker = new("GS.Generate.Summons"), s_districtsMarker = new("GS.Generate.Districts");

        /// <summary>The whole night's layout in one call (edit mode, review shots, tools): bakes synchronously.</summary>
        public void Generate(GameConfig config, StatSheet stats, RunRng nightRng)
        {
            var steps = GenerateSteps(config, stats, nightRng, staged: false);
            while (steps.MoveNext()) { }
        }

        /// <summary>
        /// Nightfall spread over frames (Task 4, the 60 fps floor: in one frame it cost ~47 ms in the late game). The same
        /// work in the same order, so the same RNG draws and the same layout: the yard's graves in the first frame, then
        /// one district a frame; what is spawned waits with its renderers off (its colliders on, so the bake sees it at
        /// full size, and graves and nodes are not workable: graves disabled, nodes held). Then the NavMesh update starts
        /// (its sources are collected at once; the build runs on worker threads, `UpdateNavMesh` on the existing data,
        /// or a synchronous build the first time there is none) and every summon starts in that same frame, as before.
        /// Ends when the bake is done. <see cref="NightController"/> runs it and only then restores kept loot, spawns
        /// minions and starts the clock.
        /// </summary>
        public System.Collections.IEnumerator GenerateOverFrames(GameConfig config, StatSheet stats, RunRng nightRng) =>
            GenerateSteps(config, stats, nightRng, staged: true);

        readonly List<Renderer> _hidden = new();
        readonly HashSet<Renderer> _hiddenSet = new();
        readonly HashSet<Breakable> _hiddenBreakables = new();
        readonly List<Breakable> _breakableScratch = new();
        /// <summary>Staged nightfall: summons started per frame once the bake has its sources.</summary>
        const int SummonsPerFrame = 40;
        /// <summary>Staged nightfall: real seconds the async NavMesh update may take before the synchronous fallback.</summary>
        public const float BakeDeadlineSeconds = 2f;
        readonly List<Renderer> _rendererScratch = new();
        readonly List<(Breakable node, float delay)> _nodeHolds = new();
        int _hideFrom;

        /// <summary>Staged nightfall: what was spawned since the last call stays unseen and unworkable until the summons.</summary>
        void HideNew()
        {
            for (int i = _hideFrom; i < _summons.Count; i++)
            {
                var go = _summons[i].go;
                if (go == null) continue;
                go.GetComponentsInChildren(false, _rendererScratch);
                foreach (var r in _rendererScratch)
                    if (r.enabled) { r.enabled = false; _hidden.Add(r); _hiddenSet.Add(r); }
                var g = go.GetComponent<Grave>();
                if (g != null) g.enabled = false; // GraveSummon disables it too while it plays
                // A grave's cross (its marker Breakable) too (fix round 1, I-1): hidden, it must not be workable or a
                // HUD target. Nodes are already held (disabled), so only what is enabled now is switched, and back on
                // when that object's summon starts.
                go.GetComponentsInChildren(false, _breakableScratch);
                foreach (var b in _breakableScratch)
                    if (b.enabled) { b.enabled = false; _hiddenBreakables.Add(b); }
            }
            _hideFrom = _summons.Count;
        }

        System.Collections.IEnumerator GenerateSteps(GameConfig config, StatSheet stats, RunRng nightRng, bool staged)
        {
            StopRebake();
            _hideFrom = 0;
            _hidden.Clear();
            _hiddenSet.Clear();
            _hiddenBreakables.Clear();
            _nodeHolds.Clear();
            using (s_clearMarker.Auto()) Clear();

            // The start yard: its six fixed plots, each the StartYard district's grave (Shallow), else the lowest-tier type.
            var yardType = YardGrave(config);
            _eligible.Clear();
            if (yardType != null) _eligible.Add(yardType);

            if (_eligible.Count == 0)
            {
                Debug.LogWarning("[GraveyardGenerator] No grave type for the yard", this); // loc-ok
            }
            else
            {
                foreach (var spot in yardPlots)
                {
                    var type = WeightedPicker.Pick(_eligible, t => t.spawnWeight, nightRng.Map);
                    var grave = SpawnGrave(type, spot.position, GraveRotation(spot.yaw), nightRng.Loot);
                    _spawned.Add(grave);
                    // In Play mode the Necromancer summons each grave in, in a wave out from the portal.
                    if (Application.isPlaying && summonMaterial != null)
                        _summons.Add((grave.gameObject, WaveDelay(grave.transform.position)));
                }
            }

            if (staged) { HideNew(); yield return null; }

            // After the yard, so the yard's layout draws the same numbers from the Map stream as before districts.
            var map = districts != null ? districts : GetComponent<DistrictMap>();
            if (map != null)
            {
                var open = new List<District>(map.UnlockedDistricts); // fixed for the night, read once
                foreach (var district in open)
                {
                    using (s_districtsMarker.Auto()) GenerateDistrict(district, config, nightRng);
                    if (staged) { HideNew(); yield return null; }
                }
            }

            // Districts are children of this object, so the bake (CollectObjects.Children) includes them;
            // locked ones are inactive and left out. Staged: the sources are collected here, this frame, at full size;
            // the build itself runs on worker threads.
            AsyncOperation bake = null;
            float bakeStart = Time.realtimeSinceStartup;
            using (s_bakeMarker.Auto())
                if (navSurface != null)
                {
                    if (staged && navSurface.navMeshData != null) bake = navSurface.UpdateNavMesh(navSurface.navMeshData);
                    else navSurface.BuildNavMesh();
                }
            // The summons start after the bake (post-playtest fix, 2026-11-21): a summon scales its object to zero, so
            // a bake before it never saw the graves or nodes at all, and minions walked through mounds and trunks.
            // Now each grave's footprint is an obstacle (its mound carries a Not Walkable NavMeshModifier) and the
            // nodes' trunks and rocks are too. Same frame, so nothing shows at full size (staged: hidden until its summon).
            if (!staged || bake == null)
            {
                using (s_summonMarker.Auto())
                {
                    foreach (var r in _hidden) if (r != null) r.enabled = true;
                    _hidden.Clear();
                    foreach (var b in _hiddenBreakables) if (b != null) b.enabled = true;
                    _hiddenBreakables.Clear();
                    foreach (var (go, delay) in _summons)
                        if (go != null) GraveSummon.Appear(go, summonMaterial, delay);
                    // Nodes stay unworkable until their summon is over (0.6 s after its delay), counted from now.
                    foreach (var (node, delay) in _nodeHolds) _nodes.HoldUntil(node, Time.time + delay + 0.7f);
                }
            }
            else
            {
                // Staged: the bake has its sources, so the summons can start over the next frames, SummonsPerFrame at a
                // time, each object shown as its summon takes it (scale zero at once). The wave keeps its shape: each
                // delay is shortened by the time its chunk waited, so every summon still starts WaveDelay after the bake.
                float t0 = Time.time;
                for (int from = 0; from < _summons.Count; from += SummonsPerFrame)
                {
                    yield return null;
                    using (s_summonMarker.Auto())
                    {
                        float waited = Time.time - t0;
                        for (int i = from; i < Mathf.Min(from + SummonsPerFrame, _summons.Count); i++)
                        {
                            var (go, delay) = _summons[i];
                            if (go == null) continue;
                            go.GetComponentsInChildren(true, _rendererScratch);
                            foreach (var r in _rendererScratch) if (_hiddenSet.Contains(r)) r.enabled = true;
                            go.GetComponentsInChildren(true, _breakableScratch);
                            foreach (var b in _breakableScratch) if (_hiddenBreakables.Remove(b)) b.enabled = true;
                            GraveSummon.Appear(go, summonMaterial, Mathf.Max(0f, delay - waited));
                        }
                    }
                }
                foreach (var (node, delay) in _nodeHolds) _nodes.HoldUntil(node, t0 + delay + 0.7f);
                _hidden.Clear();
                _hiddenSet.Clear();
            }
            _summons.Clear();
            _nodeHolds.Clear();
            _hideFrom = 0;
            if (bake != null)
            {
                // Fix round 1 (I-4): a deadline in real time. An update that never finishes would hold the night in
                // Generate for ever; past it, say so and build synchronously (one long frame, but the night goes on).
                float deadline = Time.realtimeSinceStartup + BakeDeadlineSeconds;
                while (!bake.isDone)
                {
                    if (Time.realtimeSinceStartup > deadline)
                    {
                        Debug.LogError($"[GraveyardGenerator] the night's NavMesh update took over {BakeDeadlineSeconds} s; building it synchronously instead", this);
                        using (s_bakeMarker.Auto()) navSurface.BuildNavMesh();
                        break;
                    }
                    yield return null;
                }
            }
            // Task 9 (the NavMesh deadline rule): how long the night's bake took over the whole piece 4 map.
            LastBakeMs = (Time.realtimeSinceStartup - bakeStart) * 1000f;
            Debug.Log($"[GraveyardGenerator] nightfall NavMesh {(bake != null ? "update" : "build")}: {LastBakeMs:0} ms"); // loc-ok
        }

        /// <summary>Real milliseconds the last nightfall's NavMesh bake took, collecting to done (Task 9: the 2 s deadline rule).</summary>
        public float LastBakeMs { get; private set; }

        /// <summary>The yard's grave: the StartYard district's (Shallow), else the lowest-tier type in the config.</summary>
        static GraveTypeDef YardGrave(GameConfig config)
        {
            if (config.districts != null)
                foreach (var d in config.districts)
                    if (d != null && d.kind == DistrictKind.Start && d.baseGrave != null) return d.baseGrave;
            GraveTypeDef lowest = null;
            foreach (var t in config.graveTypes)
                if (t != null && t.spawnWeight > 0f && (lowest == null || t.tier < lowest.tier)) lowest = t;
            return lowest;
        }

        /// <summary>
        /// A plot's grave rotation: the layout's yaw is the way the plot faces (a crypt's door, a headstone's inscription),
        /// and the grave sets have that side on their local -Z, so they stand turned 180 degrees from it.
        /// </summary>
        public static Quaternion GraveRotation(float yaw) => Quaternion.Euler(0f, yaw + 180f, 0f);

        /// <summary>
        /// One unlocked district's graves (the first OpenPlots of its plot spots, nearest its gate first) and nodes (the
        /// first OpenNodes of its node spots). Outside a session (review captures), or for a district no node opens, all of them.
        /// </summary>
        void GenerateDistrict(District district, GameConfig config, RunRng nightRng)
        {
            if (district == null || !district.gameObject.activeInHierarchy) return;
            var def = district.def;
            if (def == null) return;

            var progress = GameSession.Current != null ? GameSession.Current.Districts : null;
            bool governed = progress != null && progress.Governs(def);
            var districtGrave = progress != null ? progress.GraveFor(def) : def.baseGrave;
            if (def.plotCount > 0 && districtGrave != null)
            {
                int open = governed ? progress.OpenPlots(def) : def.plotCount;
                if (district.plots.Count < open)
                    Debug.LogWarning($"[GraveyardGenerator] {def.name}: {open} plots open, {district.plots.Count} spots.", district); // loc-ok
                for (int i = 0; i < open && i < district.plots.Count; i++)
                {
                    var spot = district.plots[i];
                    var grave = SpawnGrave(districtGrave, spot.position, GraveRotation(spot.yaw), nightRng.Loot);
                    _spawned.Add(grave);
                    UseFloorOpening(grave, spot.position.y);
                    if (Application.isPlaying && summonMaterial != null)
                        _summons.Add((grave.gameObject, WaveDelay(spot.position)));
                }
            }

            int nodes = governed ? progress.OpenNodes(def) : def.nodeCount;
            var parent = nodeRoot != null ? nodeRoot : graveRoot != null ? graveRoot : transform;
            foreach (var node in _nodes.Spawn(district, nodes, parent, nightRng.Map))
            {
                if (!Application.isPlaying || summonMaterial == null) continue;
                float d = WaveDelay(node.transform.position);
                _summons.Add((node.gameObject, d));
                // Unworkable from now; the release time is set when the summons start (the summon lasts 0.6 s after its delay).
                _nodes.HoldUntil(node, float.PositiveInfinity);
                _nodeHolds.Add((node, d));
            }
        }

        /// <summary>
        /// Night 0 (intro/onboarding): clears the yard, then one grave of <paramref name="type"/> on fixed yard plot
        /// <paramref name="yardPlot"/> holding exactly <paramref name="loot"/> (nothing rolled), summoned in. No districts,
        /// no nodes. The NavMesh is baked after it (at full size, before its summon starts), so the overtime rebake in
        /// <see cref="ClearGraves"/> works as on any night.
        /// </summary>
        public Grave SpawnOnboardingGrave(GraveTypeDef type, int yardPlot, IReadOnlyList<LootDef> loot)
        {
            StopRebake();
            Clear();
            var config = GameSession.Current != null ? GameSession.Current.Config : null;
            if (type == null || config == null)
            {
                Debug.LogError("[GraveyardGenerator] no grave type or config for Night 0's grave", this);
                return null;
            }
            if (yardPlot < 0 || yardPlot >= yardPlots.Count)
            {
                Debug.LogError($"[GraveyardGenerator] Night 0's plot {yardPlot} is not one of the {yardPlots.Count} yard plots", this); // loc-ok
                return null;
            }
            var pos = yardPlots[yardPlot].position;
            var rot = GraveRotation(yardPlots[yardPlot].yaw); // as every yard grave
            var rng = GameSession.Current.NightRng != null ? GameSession.Current.NightRng.Loot : null;
            var grave = SpawnGrave(type, pos, rot, rng);
            grave.SetFixedLoot(loot);
            _spawned.Add(grave);
            if (navSurface != null) navSurface.BuildNavMesh();
            if (Application.isPlaying && summonMaterial != null)
                GraveSummon.Appear(grave.gameObject, summonMaterial, WaveDelay(pos));
            return grave;
        }

        /// <summary>Removes the graves, the districts' nodes and any loot lying on the ground.</summary>
        public void Clear()
        {
            StopRebake();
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
            if (isActiveAndEnabled && last > 0f) _rebake = StartCoroutine(RebakeAfter(last + 0.7f));
            else navSurface.BuildNavMesh();
        }

        Coroutine _rebake;
        /// <summary>Bakes done by the overtime rebake (tests: a nightfall that cancels it must not leave a late one).</summary>
        public int RebakeCount { get; private set; }

        /// <summary>Cancels a pending overtime rebake (final fix wave, 2026-11-21: a nightfall within its delay would otherwise get a synchronous bake landing mid-stage, over graves still at scale zero). Never leaves the NavMesh stale where it matters: clock-off's Clear is followed by a Day with no agents, and every nightfall bakes its own after laying out the graves.</summary>
        void StopRebake()
        {
            if (_rebake == null) return;
            StopCoroutine(_rebake);
            _rebake = null;
        }

        System.Collections.IEnumerator RebakeAfter(float seconds)
        {
            yield return new WaitForSeconds(seconds);
            _rebake = null;
            RebakeCount++;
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

        // Half the ground an undug grave covers (the biggest, a family plot, with its stone rim and headstone).
        public static readonly Vector2 GraveHalf = new(1.05f, 1.65f);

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
                Settle(go.transform.Find("HeadstoneBroken"), pos); // a broken headstone's stump leans the same way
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
