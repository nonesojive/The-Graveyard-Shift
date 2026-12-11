using System;
using System.Collections.Generic;
using GraveyardShift.Core.Map;
using GraveyardShift.Data;
using UnityEngine;

namespace GraveyardShift.Gameplay.Districts
{
    /// <summary>One district on the map: which def, its layout entry, the scene object and its gate.</summary>
    [Serializable]
    public sealed class DistrictPlacement
    {
        public DistrictDef def;
        [Tooltip("The placed district (a District on its root under Graveyard/Map), built by MapBuilder.")]
        public District instance;
        [Tooltip("The gate in this district's fence (built by RebuildBoundary).")]
        public DistrictGate gate;
        [Tooltip("Index of this district's entry in the map's MapLayout.")]
        public int layoutIndex = -1;
        [Tooltip("Renderers drawn only while this district is open (the Mausoleums' skyline domes; set by MapBuilder.Silhouettes).")]
        public List<Renderer> shownWhenOpen = new();
    }

    /// <summary>
    /// The map's districts and which are open (owner, 2026-11-17; piece 4 map, 2026-12-06). Each district opens on its own,
    /// when its Open node is bought (<see cref="SyncWith"/>); the placement list is in layout order, which is also what the
    /// dev keys open next (F4). Every district is in the world from the start (you see the land you haven't bought across
    /// the fence); a locked one is dormant, since only unlocked districts get graves and nodes (<see cref="UnlockedDistricts"/>).
    /// It also owns the fences, built from the <see cref="MapLayout"/>'s outlines (layout coordinates are this map's local
    /// space, which is the world: put it on the Graveyard root at the origin): every outline is fenced, with a gap at its
    /// gate, and a side two outlines share is fenced once; rebuilt whenever the open set changes.
    /// </summary>
    public sealed class DistrictMap : MonoBehaviour
    {
        [Tooltip("The map's districts. The order is only what F4 (dev) opens next.")]
        [SerializeField] List<DistrictPlacement> placements = new();
        [Tooltip("How many are open at the start of a run.")]
        [SerializeField, Min(0)] int startUnlocked;
        [Header("Layout (piece 4)")]
        [Tooltip("Fences and gates are built from the layout's outlines (placements point at entries by layoutIndex). " +
                 "Layout coordinates are this map's local space.")]
        [SerializeField] MapLayout layout;
        [Tooltip("Id of the layout entry for the yard, whose outline is always open.")]
        [SerializeField] string yardId = "StartYard";
        [Tooltip("Stretches of the yard's outline left unfenced (x0, z0, x1, z1 in this map's space): the portal wall stands there and is the boundary, its two openings the way through.")]
        [SerializeField] List<Vector4> yardUnfenced = new();

        [Tooltip("Fences outside every outline (x0, z0, x1, z1 in this map's space): the forecourt's, between its neighbours' own.")]
        [SerializeField] List<Vector4> extraFences = new();

        /// <summary>The scene build: fences that belong to no district.</summary>
        public void SetExtraFences(IEnumerable<(Vector2 a, Vector2 b)> sides)
        {
            extraFences.Clear();
            foreach (var (a, b) in sides) extraFences.Add(new Vector4(a.x, a.y, b.x, b.y));
        }

        /// <summary>The scene build: stretches of the yard's outline that get no fence (the portal wall's side).</summary>
        public void SetYardUnfenced(IEnumerable<(Vector2 a, Vector2 b)> sides)
        {
            yardUnfenced.Clear();
            foreach (var (a, b) in sides) yardUnfenced.Add(new Vector4(a.x, a.y, b.x, b.y));
        }

        [Header("Boundary")]
        [Tooltip("A fence piece spanning its local X, pivot at its centre on the ground (KayKit PF_Fence). Greybox if empty.")]
        [SerializeField] GameObject fencePrefab;
        [Tooltip("Optional broken variant, mixed in at brokenFenceChance.")]
        [SerializeField] GameObject brokenFencePrefab;
        [SerializeField, Range(0f, 1f)] float brokenFenceChance = 0.2f;
        [Tooltip("A post at both ends of every piece (KayKit PF_Fence_Pillar). Greybox if empty.")]
        [SerializeField] GameObject fencePillarPrefab;
        [Tooltip("If set, every fence piece and pillar is drawn with this (a darker copy of the palette; critic pass 12: the stone outshone the scene).")]
        [SerializeField] Material fenceMaterial;
        [Tooltip("Length of one fence piece along its local X (KayKit after AssetForge scaling: 2.22 m). Pieces stretch to fit.")]
        [SerializeField, Min(0.5f)] float fencePieceLength = 2.22f;
        [Tooltip("Invisible wall on every fenced side, so nobody hops over (jump height is ~1.2 m).")]
        [SerializeField, Min(1f)] float blockerHeight = 6f;
        [SerializeField, Min(0.1f)] float blockerThickness = 0.6f;
        [Tooltip("The gates' materials and prefabs (wired by the scene build); a gate made in play gets them.")]
        public DistrictGate.Look gateLook;
        [Tooltip("Width of the passage that opens in the middle of a side two open areas share.")]
        [SerializeField, Min(1f)] float passageWidth = OutlineFences.PassageWidth;
        [SerializeField] Color greyboxFenceColor = new(0.3f, 0.29f, 0.36f);

        bool[] _open = System.Array.Empty<bool>();
        bool _initialised;
        Transform _boundary;

        /// <summary>Raised after the open set changes (the boundary is already rebuilt).</summary>
        public event Action Changed;

        public IReadOnlyList<DistrictPlacement> Placements => placements;
        /// <summary>The layout the fences and gates are built from.</summary>
        public MapLayout Layout => layout;

        /// <summary>
        /// Whether a world point (on XZ) lies inside the yard's outline: telemetry's "yard" versus "district" time
        /// (final review M2). Without a map or a layout it falls back to the piece-4 yard's box (x within 18 m, z within 15 m
        /// of the origin).
        /// </summary>
        public static bool InYard(DistrictMap map, Vector3 world)
        {
            var yard = map != null && map.layout != null ? map.layout.District(map.yardId) : null;
            if (yard == null || yard.outline == null || yard.outline.Count < 3)
                return Mathf.Abs(world.x) <= 18f && Mathf.Abs(world.z) <= 15f;
            var local = map.transform.InverseTransformPoint(world);
            return Outline.Contains(yard.outline, new Vector2(local.x, local.z));
        }
        public int Count => placements.Count;
        public int UnlockedCount
        {
            get
            {
                Init();
                int n = 0;
                foreach (bool o in _open) if (o) n++;
                return n;
            }
        }

        public bool IsUnlocked(int index) { Init(); return index >= 0 && index < _open.Length && _open[index]; }

        /// <summary>The first closed placement (what F4 opens), or null when all are open.</summary>
        public DistrictPlacement Next
        {
            get
            {
                Init();
                for (int i = 0; i < placements.Count; i++) if (!_open[i]) return placements[i];
                return null;
            }
        }

        /// <summary>Unlocked districts that exist in the scene, in unlock order.</summary>
        public IEnumerable<District> UnlockedDistricts
        {
            get
            {
                Init();
                for (int i = 0; i < placements.Count; i++)
                    if (_open[i] && placements[i] != null && placements[i].instance != null) yield return placements[i].instance;
            }
        }

        void Awake() => Init();

        /// <summary>Lazy, so the generator or the scene builder can use the map before its Awake.</summary>
        void Init()
        {
            if (_initialised)
            {
                if (_open.Length == placements.Count) return;
                // The list changed after start-up (editor tools): keep what was open, by index.
                var old = _open;
                _open = new bool[placements.Count];
                for (int i = 0; i < _open.Length && i < old.Length; i++) _open[i] = old[i];
                return;
            }
            _initialised = true;
            _open = new bool[placements.Count];
            for (int i = 0; i < _open.Length && i < startUnlocked; i++) _open[i] = true;
            Validate();
            EnsureInstances();
            ApplyActive();
            RebuildBoundary();
        }

        /// <summary>Dev (F4): opens the first closed placement.</summary>
        public bool UnlockNext()
        {
            Init();
            for (int i = 0; i < placements.Count; i++)
                if (!_open[i]) { SetOpen(i, true); return true; }
            return false;
        }

        public void UnlockAll()
        {
            Init();
            bool any = false;
            for (int i = 0; i < _open.Length; i++) { any |= !_open[i]; _open[i] = true; }
            if (any) Refresh();
        }

        /// <summary>Opens the first <paramref name="count"/> placements and closes the rest (tests, dev).</summary>
        public void SetUnlocked(int count)
        {
            Init();
            bool changed = false;
            for (int i = 0; i < _open.Length; i++)
            {
                bool o = i < count;
                changed |= _open[i] != o;
                _open[i] = o;
            }
            if (changed) Refresh();
        }

        /// <summary>Opens (or closes) the placement of <paramref name="def"/>.</summary>
        public bool SetUnlocked(DistrictDef def, bool open)
        {
            Init();
            for (int i = 0; i < placements.Count; i++)
                if (placements[i] != null && placements[i].def == def) { SetOpen(i, open); return true; }
            return false;
        }

        /// <summary>
        /// Opens every district whose unlock node is owned. Never closes one (the dev keys can open districts that
        /// aren't bought yet).
        /// </summary>
        public void SyncWith(DistrictProgress progress)
        {
            if (progress == null) return;
            Init();
            bool changed = false;
            for (int i = 0; i < placements.Count; i++)
            {
                var def = placements[i]?.def;
                if (def == null || _open[i] || !progress.IsUnlocked(def)) continue;
                _open[i] = true;
                changed = true;
            }
            if (changed) Refresh();
        }

        void SetOpen(int i, bool open)
        {
            if (_open[i] == open) return;
            _open[i] = open;
            Refresh();
        }

        void Refresh()
        {
            ApplyActive();
            RebuildBoundary();
            Changed?.Invoke();
        }

        /// <summary>Gives every placed district its def (the scene build places them; nothing is instantiated here).</summary>
        public void EnsureInstances()
        {
            foreach (var p in placements)
                if (p != null && p.instance != null && p.instance.def == null) p.instance.def = p.def;
        }

        /// <summary>Child of a district instance holding its dormant markers (a sunken slab, a toppled cross; one mesh, no colliders).</summary>
        public const string DormantName = "Dormant";
        /// <summary>How many placements the ground shader tracks (eight float4 globals).</summary>
        public const int MaxTrackedDistricts = 32;
        static readonly int[] OpenIds =
        {
            Shader.PropertyToID("_DistrictOpen0"), Shader.PropertyToID("_DistrictOpen1"),
            Shader.PropertyToID("_DistrictOpen2"), Shader.PropertyToID("_DistrictOpen3"),
            Shader.PropertyToID("_DistrictOpen4"), Shader.PropertyToID("_DistrictOpen5"),
            Shader.PropertyToID("_DistrictOpen6"), Shader.PropertyToID("_DistrictOpen7"),
        };

        /// <summary>
        /// Every district is shown, locked or not (it is dormant until opened: no graves or nodes). A locked one also
        /// shows its dormant markers and reads as meadow (the ground shader leaves out the turned earth round its plots);
        /// opening it hides the markers and paints the earth back in at once: eight shader globals and a SetActive, no
        /// texture upload (playtest fixes, critic pass 17). Renderers in a placement's <c>shownWhenOpen</c> (the
        /// Mausoleums' skyline domes, Task 13) are drawn only while it is open. Runs on a change, never per frame.
        /// </summary>
        public void ApplyActive()
        {
            var open = new Vector4[OpenIds.Length];
            for (int i = 0; i < placements.Count; i++)
            {
                bool isOpen = i < _open.Length && _open[i];
                if (isOpen && i < MaxTrackedDistricts) open[i / 4][i % 4] = 1f;
                var shown = placements[i]?.shownWhenOpen;
                if (shown != null)
                    for (int r = 0; r < shown.Count; r++)
                        if (shown[r] != null && shown[r].enabled != isOpen) shown[r].enabled = isOpen;
                var inst = placements[i]?.instance;
                if (inst == null) continue;
                if (!inst.gameObject.activeSelf) inst.gameObject.SetActive(true);
                var dormant = inst.transform.Find(DormantName);
                if (dormant != null && dormant.gameObject.activeSelf == isOpen) dormant.gameObject.SetActive(!isOpen);
            }
            for (int k = 0; k < OpenIds.Length; k++) Shader.SetGlobalVector(OpenIds[k], open[k]);
        }

        // ───────────────────────────── Boundary ─────────────────────────────

        /// <summary>
        /// Fences every area along its layout outline (a fence run with pieces stretched to fit, a pillar at every joint,
        /// and an invisible box per run) under the child "Boundary", and places each district's gate.
        /// </summary>
        public void RebuildBoundary()
        {
            // First: Init itself rebuilds the boundary once.
            Init();
            if (_boundary == null)
            {
                _boundary = transform.Find("Boundary");
                if (_boundary == null)
                {
                    _boundary = new GameObject("Boundary").transform;
                    _boundary.SetParent(transform, false);
                }
            }
            for (int i = _boundary.childCount - 1; i >= 0; i--) Kill(_boundary.GetChild(i).gameObject);
            if (layout == null) { Debug.LogWarning("[DistrictMap] no MapLayout: no fences or gates.", this); return; } // loc-ok
            BuildOutlineBoundary();
            // Every district is fenced: about 2,000 fence pieces and pillars. Batch them into a few draws.
            if (Application.isPlaying) StaticBatchingUtility.Combine(_boundary.gameObject);
        }

        /// <summary>
        /// Every district (and the yard) is fenced along its outline, with a gap at its gate. A side two outlines share is
        /// fenced once, by one of them: the one whose gate is on it (so a gate never opens onto the other's fence), else the
        /// locked one (a locked district's fence stays whole), else the first in the layout; when both are open, the one
        /// that fences it leaves a passage in its middle. A locked district's gate is a closed <see cref="DistrictGate"/>,
        /// an open one's is open (it swings when it has just opened in play). The yard's outline is always open and has a
        /// gap at its gate but no leaves.
        /// </summary>
        void BuildOutlineBoundary()
        {
            var entries = new List<MapLayout.DistrictEntry>(placements.Count + 1);
            var openEntry = new List<bool>(placements.Count + 1);
            var gateOf = new List<DistrictPlacement>(placements.Count + 1);
            var yard = layout.District(yardId);
            if (yard != null) { entries.Add(yard); openEntry.Add(true); gateOf.Add(null); }
            for (int i = 0; i < placements.Count; i++)
            {
                var p = placements[i];
                if (p == null || p.layoutIndex < 0 || p.layoutIndex >= layout.districts.Count) continue;
                var entry = layout.districts[p.layoutIndex];
                if (entry == yard) continue;
                entries.Add(entry);
                openEntry.Add(i < _open.Length && _open[i]);
                gateOf.Add(p);
            }

            var pillars = new HashSet<(int, int, int)>();
            var passages = new List<(Vector2 a, Vector2 b)>(4);
            var skips = new List<(Vector2 a, Vector2 b)>(4);
            var sunken = new List<(Vector2 a, Vector2 b)>(4);
            for (int i = 0; i < entries.Count; i++)
            {
                var e = entries[i];
                if (e.outline == null || e.outline.Count < 3) continue;
                passages.Clear();
                skips.Clear();
                sunken.Clear();
                for (int j = 0; j < entries.Count; j++)
                {
                    if (j == i || entries[j].outline == null || entries[j].outline.Count < 3) continue;
                    foreach (var shared in OutlineFences.SharedEdges(e.outline, entries[j].outline))
                    {
                        if (e.floorY < -0.01f && Mathf.Abs(e.floorY - entries[j].floorY) < 0.05f) sunken.Add(shared);
                        if (!FencesShared(entries, openEntry, i, j, shared)) { skips.Add(shared); continue; }
                        if (!openEntry[i] || !openEntry[j]) continue;
                        if (BackWay(e, entries[j], shared) is { } way) passages.Add((way, way));
                        else if (GateOn(e, shared) || GateOn(entries[j], shared)) continue; // its gate is the way through
                        // Else never a passage between floors (a raised or sunken district): it would open onto a drop.
                        else if (Mathf.Abs(e.floorY - entries[j].floorY) < 0.05f) passages.Add(shared);
                    }
                }

                if (e == yard)
                    foreach (var u in yardUnfenced) skips.Add((new Vector2(u.x, u.y), new Vector2(u.z, u.w)));
                var gate2 = new Vector2(e.gate.x, e.gate.z);
                float top = Mathf.Max(e.floorY, 0f); // every blocker reaches as high as the highest ledge's, so nothing is thrown over a lower one from beside it
                foreach (var l in e.ledges) top = Mathf.Max(top, l.floorY);
                foreach (var (a, b, gap) in OutlineFences.Runs(e.outline, gate2, OutlineFences.GateWidth, passages, passageWidth, skips))
                {
                    if (gap) continue; // the gate's leaves, a passage's open ground, a side the neighbour fences
                    float y = e.EdgeFloor((a + b) * 0.5f);
                    if (!On(sunken, (a + b) * 0.5f)) y = Mathf.Max(y, 0f);
                    BuildFence(new Vector3(a.x, y, a.y), new Vector3(b.x, y, b.y), pillars, top - y); // a sunken district's fence stands on its bank top, but on the floor between two on the same one
                }
                if (gateOf[i] != null) PlaceGate(gateOf[i], e, openEntry[i]);
            }
            foreach (var f in extraFences) BuildFence(new Vector3(f.x, 0f, f.y), new Vector3(f.z, 0f, f.w), pillars, 0f);
        }

        static bool On(List<(Vector2 a, Vector2 b)> sides, Vector2 p)
        {
            foreach (var (a, b) in sides)
            {
                var ab = b - a;
                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
                if (Vector2.Distance(p, a + ab * t) < 0.3f) return true;
            }
            return false;
        }

        /// <summary>Whether entry <paramref name="i"/> fences the side it shares with entry <paramref name="j"/> (see <see cref="BuildOutlineBoundary"/>).</summary>
        static bool FencesShared(List<MapLayout.DistrictEntry> entries, List<bool> open, int i, int j, (Vector2 a, Vector2 b) shared)
        {
            bool iGate = GateOn(entries[i], shared), jGate = GateOn(entries[j], shared);
            if (iGate != jGate) return iGate;
            if (open[i] != open[j]) return !open[i];
            float rise = entries[i].floorY - entries[j].floorY;
            return Mathf.Abs(rise) > 0.05f ? rise > 0f : i < j; // the higher one: its fence guards the drop
        }

        /// <summary>The back way either district has on the side they share, if any.</summary>
        static Vector2? BackWay(MapLayout.DistrictEntry a, MapLayout.DistrictEntry b, (Vector2 a, Vector2 b) side)
        {
            foreach (var e in new[] { a, b })
                foreach (var w in e.backWays)
                    if (Vector2.Distance(side.a, w) + Vector2.Distance(w, side.b) - Vector2.Distance(side.a, side.b) < 0.05f) return w;
            return null;
        }

        static bool GateOn(MapLayout.DistrictEntry e, (Vector2 a, Vector2 b) side)
        {
            var g = new Vector2(e.gate.x, e.gate.z);
            var ab = side.b - side.a;
            float t = Mathf.Clamp01(Vector2.Dot(g - side.a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
            return Vector2.Distance(g, side.a + ab * t) <= 0.5f;
        }

        void PlaceGate(DistrictPlacement p, MapLayout.DistrictEntry e, bool open)
        {
            if (p.gate == null)
            {
                var gates = transform.Find("Gates");
                if (gates == null)
                {
                    gates = new GameObject("Gates").transform;
                    gates.SetParent(transform, false);
                }
                var go = new GameObject($"Gate_{e.id}");
                go.transform.SetParent(gates, false);
                p.gate = go.AddComponent<DistrictGate>();
                if (gateLook != null) p.gate.SetLook(gateLook);
                p.gate.SetOpen(open, false);
            }
            p.gate.transform.SetLocalPositionAndRotation(e.gate, Quaternion.Euler(0f, e.gateYaw, 0f));
            if (p.gate.IsOpen != open) p.gate.SetOpen(open, Application.isPlaying);
        }

        void BuildFence(Vector3 from, Vector3 to, HashSet<(int, int, int)> pillars, float blockerRise)
        {
            var d = to - from;
            float len = d.magnitude;
            if (len < 0.01f) return;
            var dir = d / len;
            var rot = Quaternion.FromToRotation(Vector3.right, dir);
            int n = Mathf.Max(1, Mathf.RoundToInt(len / fencePieceLength));
            float stretch = len / (n * fencePieceLength);

            for (int i = 0; i < n; i++)
            {
                var mid = from + d * ((i + 0.5f) / n);
                // Cosmetic only: a hash of the position, so the same fence is broken in the same place every time.
                bool broken = brokenFencePrefab != null && Hash01(mid) < brokenFenceChance;
                var prefab = broken ? brokenFencePrefab : fencePrefab;
                if (prefab != null)
                {
                    var piece = Instantiate(prefab, _boundary);
                    piece.name = "Fence";
                    piece.transform.localPosition = mid;
                    piece.transform.localRotation = rot;
                    piece.transform.localScale = Vector3.Scale(piece.transform.localScale, new Vector3(stretch, 1f, 1f));
                    Restyle(piece);
                }
                else
                {
                    GreyboxPart("Fence", mid + Vector3.up * 0.55f, rot, new Vector3(len / n, 0.25f, 0.08f));
                    GreyboxPart("Fence", mid + Vector3.up * 0.95f, rot, new Vector3(len / n, 0.12f, 0.08f));
                }
            }
            for (int i = 0; i <= n; i++)
            {
                var p = from + d * ((float)i / n);
                // Corners and joints between edges share a pillar.
                if (!pillars.Add((Mathf.RoundToInt(p.x * 100f), Mathf.RoundToInt(p.z * 100f), Mathf.RoundToInt(p.y)))) continue;
                if (fencePillarPrefab != null)
                {
                    var pillar = Instantiate(fencePillarPrefab, _boundary);
                    pillar.name = "FencePillar";
                    pillar.transform.localPosition = p;
                    // One in four leans a degree or two (hashed, so it is the same every rebuild): the run stops looking tiled.
                    float h = Hash01(p + new Vector3(3.1f, 0f, 7.7f));
                    pillar.transform.localRotation = h < 0.25f
                        ? rot * Quaternion.Euler((h * 8f - 1f) * 1.8f, 0f, (Hash01(p + Vector3.one) * 2f - 1f) * 1.8f)
                        : rot;
                    Restyle(pillar);
                }
                else GreyboxPart("FencePillar", p + Vector3.up * 0.6f, rot, new Vector3(0.22f, 1.2f, 0.22f));
            }

            var blocker = new GameObject("Blocker");
            blocker.transform.SetParent(_boundary, false);
            blocker.transform.localPosition = (from + to) * 0.5f + Vector3.up * ((blockerHeight + blockerRise) * 0.5f);
            blocker.transform.localRotation = rot;
            blocker.AddComponent<BoxCollider>().size = new Vector3(len + blockerThickness, blockerHeight + blockerRise, blockerThickness);
        }

        void Restyle(GameObject go)
        {
            if (fenceMaterial == null) return;
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>())
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++) mats[i] = fenceMaterial;
                r.sharedMaterials = mats;
            }
        }

        void GreyboxPart(string name, Vector3 localPos, Quaternion rot, Vector3 scale)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Kill(go.GetComponent<Collider>()); // the blocker is the collision
            go.transform.SetParent(_boundary, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            Greybox.Tint(go.GetComponent<Renderer>(), greyboxFenceColor);
        }

        static float Hash01(Vector3 p)
        {
            unchecked
            {
                uint h = (uint)Mathf.RoundToInt(p.x * 10f) * 73856093u ^ (uint)Mathf.RoundToInt(p.z * 10f) * 19349663u;
                h ^= h >> 13; h *= 0x5bd1e995u; h ^= h >> 15;
                return (h & 0xFFFFFF) / (float)0x1000000;
            }
        }

        static void Kill(UnityEngine.Object o)
        {
            if (o == null) return;
            if (Application.isPlaying)
            {
                // Destroy waits for the end of the frame: hide it now so its collider stops blocking at once.
                if (o is GameObject go) go.SetActive(false);
                Destroy(o);
            }
            else DestroyImmediate(o);
        }

        /// <summary>Warns about placements with no def or no layout entry.</summary>
        void Validate()
        {
            for (int i = 0; i < placements.Count; i++)
            {
                var p = placements[i];
                if (p == null || p.def == null) { Debug.LogWarning($"[DistrictMap] placement {i} has no DistrictDef.", this); continue; } // loc-ok
                if (layout != null && (p.layoutIndex < 0 || p.layoutIndex >= layout.districts.Count))
                    Debug.LogWarning($"[DistrictMap] {p.def.name} has no layout entry ({p.layoutIndex}).", this); // loc-ok
            }
        }
    }
}
