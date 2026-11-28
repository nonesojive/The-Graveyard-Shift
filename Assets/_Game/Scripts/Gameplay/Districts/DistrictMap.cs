using System;
using System.Collections.Generic;
using GraveyardShift.Core.Map;
using GraveyardShift.Data;
using UnityEngine;

namespace GraveyardShift.Gameplay.Districts
{
    /// <summary>One district on the map: which def, where (the south-west cell of its footprint) and the scene object.</summary>
    [Serializable]
    public sealed class DistrictPlacement
    {
        public DistrictDef def;
        [Tooltip("South-west cell of the footprint on the DistrictGrid (x = east, y = north).")]
        public Vector2Int cell;
        [Tooltip("The placed district (a District on its root). Left empty, it is instantiated from def.prefab.")]
        public District instance;
    }

    /// <summary>A side shared by two neighbouring cells (order doesn't matter).</summary>
    [Serializable]
    public struct CellEdge
    {
        public Vector2Int a, b;
        public CellEdge(Vector2Int a, Vector2Int b) { this.a = a; this.b = b; }
    }

    /// <summary>
    /// The map's districts and which are open (owner, 2026-11-17). Each district opens on its own, when its unlock
    /// node on the upgrade tree's district branch is bought (<see cref="SyncWith"/>); the placement list order is
    /// only the dev keys' order (F4 opens the next closed one). Every district is in the world from the start (owner,
    /// 2026-11-18: you see the land you haven't bought across the fence); a locked one is dormant, since only unlocked
    /// districts get graves and nodes (<see cref="UnlockedDistricts"/>). It also owns the fences: one round every
    /// area (the yard, each district) with an invisible blocker, and a passage in the middle of every side two open
    /// areas share (<see cref="DistrictBoundary.Walls"/>), rebuilt whenever the open set changes.
    /// This transform is the yard-local frame of <see cref="DistrictGrid"/>, so put it on
    /// the GraveyardGenerator's GameObject (or a child of it at the origin): districts and fences are then
    /// children of the generator and the NavMeshSurface bakes them.
    /// </summary>
    public sealed class DistrictMap : MonoBehaviour
    {
        [Tooltip("The map's districts. The order is only what F4 (dev) opens next.")]
        [SerializeField] List<DistrictPlacement> placements = new();
        [Tooltip("How many are open at the start of a run.")]
        [SerializeField, Min(0)] int startUnlocked;
        [Tooltip("Sides that are never fenced or opened. Default: the yard's north side, the 9 m portal wall.")]
        [SerializeField] List<CellEdge> permanentEdges = new() { new CellEdge(new Vector2Int(0, 0), new Vector2Int(0, 1)) };
        [Tooltip("Move each district to the centre of its footprint (no rotation).")]
        [SerializeField] bool snapInstances = true;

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
        [Tooltip("Width of the passage that opens in the middle of a side two open areas share.")]
        [SerializeField, Min(1f)] float passageWidth = 4f;
        [Tooltip("Sides whose middle is taken (the crypt and its stairwell on the yard's south side): two passages there, " +
                 "besideOffset either side of the middle, instead of one in it (owner's playtest, 2026-11-27).")]
        [SerializeField] List<CellEdge> passagesBeside = new() { new CellEdge(new Vector2Int(0, -1), new Vector2Int(0, -2)) };
        [SerializeField, Min(0f)] float besideOffset = DefaultBesideOffset;
        /// <summary>The two passages beside the crypt: x = ±9.5 on the yard's south side (the crypt is x ±3.65, the
        /// corner trees at x -13, -6.5, 7 and 12.6 by the fence).</summary>
        public const float DefaultBesideOffset = 9.5f;
        [SerializeField] Color greyboxFenceColor = new(0.3f, 0.29f, 0.36f);

        bool[] _open = System.Array.Empty<bool>();
        bool _initialised;
        Transform _boundary;

        /// <summary>Raised after the open set changes (the boundary is already rebuilt).</summary>
        public event Action Changed;

        public IReadOnlyList<DistrictPlacement> Placements => placements;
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

        /// <summary>Cells a placement covers.</summary>
        public static IEnumerable<Cell> CellsOf(DistrictPlacement p)
        {
            if (p == null) yield break;
            var size = p.def != null ? p.def.footprint : Vector2Int.one;
            for (int x = 0; x < Mathf.Max(1, size.x); x++)
            for (int z = 0; z < Mathf.Max(1, size.y); z++)
                yield return new Cell(p.cell.x + x, p.cell.y + z);
        }

        /// <summary>Centre of a placement's footprint in yard-local metres (where the district's pivot goes).</summary>
        public static Vector3 FootprintCentre(DistrictPlacement p)
        {
            var size = p.def != null ? p.def.footprint : Vector2Int.one;
            var sw = DistrictGrid.Bounds(new Cell(p.cell.x, p.cell.y));
            var ne = DistrictGrid.Bounds(new Cell(p.cell.x + Mathf.Max(1, size.x) - 1, p.cell.y + Mathf.Max(1, size.y) - 1));
            return new Vector3((sw.minX + ne.maxX) * 0.5f, 0f, (sw.minZ + ne.maxZ) * 0.5f);
        }

        /// <summary>The yard (ring 0) plus every cell of every unlocked placement.</summary>
        public HashSet<Cell> OpenCells()
        {
            Init();
            var open = new HashSet<Cell>(DistrictGrid.Ring(0));
            for (int i = 0; i < placements.Count; i++)
                if (_open[i]) foreach (var c in CellsOf(placements[i])) open.Add(c);
            return open;
        }

        public bool IsOpen(Cell c) => OpenCells().Contains(c);

        public HashSet<(Cell, Cell)> PermanentEdgeSet()
        {
            var set = new HashSet<(Cell, Cell)>();
            foreach (var e in permanentEdges) set.Add((new Cell(e.a.x, e.a.y), new Cell(e.b.x, e.b.y)));
            return set;
        }

        public HashSet<(Cell, Cell)> BesideSet()
        {
            var set = new HashSet<(Cell, Cell)>();
            foreach (var e in passagesBeside) set.Add((new Cell(e.a.x, e.a.y), new Cell(e.b.x, e.b.y)));
            return set;
        }

        /// <summary>
        /// The middle of every open passage (yard-local, on the ground), with the two cells whose side it is in: what the
        /// fence leaves open between open areas. For tests and review shots.
        /// </summary>
        public List<(Vector3 at, Cell a, Cell b)> Passages()
        {
            var list = new List<(Vector3, Cell, Cell)>();
            var areas = Areas(out var open);
            var beside = BesideSet();
            var centres = new List<float>(2);
            foreach (var e in DistrictBoundary.Walls(areas, open, PermanentEdgeSet()))
            {
                if (!e.Gap) continue;
                var (x0, z0, x1, z1) = DistrictBoundary.Segment(e.A, e.B);
                var from = new Vector3(x0, 0f, z0);
                var dir = (new Vector3(x1, 0f, z1) - from).normalized;
                DistrictBoundary.PassageCentres(e.A, e.B, beside, besideOffset, centres);
                foreach (float c in centres) list.Add((from + dir * c, e.A, e.B));
            }
            return list;
        }

        /// <summary>Instantiates placements that have no scene object yet, and snaps them onto their footprint.</summary>
        public void EnsureInstances()
        {
            for (int i = 0; i < placements.Count; i++)
            {
                var p = placements[i];
                if (p == null) continue;
                if (p.instance == null && p.def != null && p.def.prefab != null)
                {
                    var go = Instantiate(p.def.prefab, transform);
                    go.name = $"District_{i:00}_{p.def.name}";
                    if (!go.TryGetComponent(out p.instance)) p.instance = go.AddComponent<District>();
                }
                if (p.instance == null) continue;
                if (p.instance.def == null) p.instance.def = p.def;
                if (snapInstances)
                {
                    var t = p.instance.transform;
                    t.SetPositionAndRotation(transform.TransformPoint(FootprintCentre(p)), transform.rotation);
                }
            }
        }

        /// <summary>Child of a district instance holding its dormant markers (a sunken slab, a toppled cross; one mesh, no colliders).</summary>
        public const string DormantName = "Dormant";
        /// <summary>How many placements the ground shader tracks (four float4 globals).</summary>
        public const int MaxTrackedDistricts = 16;
        static readonly int[] OpenIds =
        {
            Shader.PropertyToID("_DistrictOpen0"), Shader.PropertyToID("_DistrictOpen1"),
            Shader.PropertyToID("_DistrictOpen2"), Shader.PropertyToID("_DistrictOpen3"),
        };

        /// <summary>
        /// Every district is shown, locked or not (it is dormant until opened: no graves or nodes). A locked one also
        /// shows its dormant markers and reads as meadow (the ground shader leaves out the turned earth round its plots);
        /// opening it hides the markers and paints the earth back in at once: four shader globals and a SetActive, no
        /// texture upload (playtest fixes, critic pass 17).
        /// </summary>
        public void ApplyActive()
        {
            var open = new Vector4[OpenIds.Length];
            for (int i = 0; i < placements.Count; i++)
            {
                bool isOpen = i < _open.Length && _open[i];
                if (isOpen && i < MaxTrackedDistricts) open[i / 4][i % 4] = 1f;
                var inst = placements[i]?.instance;
                if (inst == null) continue;
                if (!inst.gameObject.activeSelf) inst.gameObject.SetActive(true);
                var dormant = inst.transform.Find(DormantName);
                if (dormant != null && dormant.gameObject.activeSelf == isOpen) dormant.gameObject.SetActive(!isOpen);
            }
            for (int k = 0; k < OpenIds.Length; k++) Shader.SetGlobalVector(OpenIds[k], open[k]);
        }

        /// <summary>Area ids per cell: the yard is 0, placement i is i + 1. Open ids: the yard and unlocked placements.</summary>
        public Dictionary<Cell, int> Areas(out HashSet<int> open)
        {
            Init();
            var areas = new Dictionary<Cell, int>();
            foreach (var c in DistrictGrid.Ring(0)) areas[c] = 0;
            open = new HashSet<int> { 0 };
            for (int i = 0; i < placements.Count; i++)
            {
                foreach (var c in CellsOf(placements[i])) if (!areas.ContainsKey(c)) areas[c] = i + 1;
                if (_open[i]) open.Add(i + 1);
            }
            return areas;
        }

        // ───────────────────────────── Boundary ─────────────────────────────

        /// <summary>
        /// Fences every area: a fence run (pieces stretched to fit, a pillar at every joint) and an invisible box per
        /// side, under the child "Boundary". A side two open areas share gets a passage in its middle.
        /// </summary>
        public void RebuildBoundary()
        {
            // First: Init itself rebuilds the boundary once, and Areas() below would otherwise trigger it mid-build.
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

            var pillars = new HashSet<(int, int)>();
            var areas = Areas(out var open);
            var beside = BesideSet();
            var centres = new List<float>(2);
            foreach (var e in DistrictBoundary.Walls(areas, open, PermanentEdgeSet()))
            {
                var (x0, z0, x1, z1) = DistrictBoundary.Segment(e.A, e.B);
                var from = new Vector3(x0, 0f, z0);
                var to = new Vector3(x1, 0f, z1);
                if (!e.Gap) { BuildFence(from, to, pillars); continue; }
                // A passage in the middle (the kits keep the middle of every side clear for it), or one each side of it
                // where the middle is taken (passagesBeside: the crypt).
                DistrictBoundary.PassageCentres(e.A, e.B, beside, besideOffset, centres);
                var dir = (to - from).normalized;
                foreach (var (a, b) in DistrictBoundary.FenceRuns((to - from).magnitude, centres, passageWidth))
                    BuildFence(from + dir * a, from + dir * b, pillars);
            }
            // Every district is fenced now: about 2,000 fence pieces and pillars. Batch them into a few draws (WebGL).
            if (Application.isPlaying) StaticBatchingUtility.Combine(_boundary.gameObject);
        }

        void BuildFence(Vector3 from, Vector3 to, HashSet<(int, int)> pillars)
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
                if (!pillars.Add((Mathf.RoundToInt(p.x * 100f), Mathf.RoundToInt(p.z * 100f)))) continue;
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
            blocker.transform.localPosition = (from + to) * 0.5f + Vector3.up * (blockerHeight * 0.5f);
            blocker.transform.localRotation = rot;
            blocker.AddComponent<BoxCollider>().size = new Vector3(len + blockerThickness, blockerHeight, blockerThickness);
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

        /// <summary>Warns about placements that overlap, cover the yard or fall off the map.</summary>
        void Validate()
        {
            var taken = new HashSet<Cell>(DistrictGrid.Ring(0));
            for (int i = 0; i < placements.Count; i++)
            {
                var p = placements[i];
                if (p == null || p.def == null) { Debug.LogWarning($"[DistrictMap] placement {i} has no DistrictDef.", this); continue; }
                foreach (var c in CellsOf(p))
                {
                    if (!DistrictGrid.IsOnMap(c)) Debug.LogWarning($"[DistrictMap] {p.def.name} at {p.cell} covers {c}, off the map.", this);
                    else if (!taken.Add(c)) Debug.LogWarning($"[DistrictMap] {p.def.name} at {p.cell} overlaps the yard or another district at {c}.", this);
                }
            }
        }
    }
}
