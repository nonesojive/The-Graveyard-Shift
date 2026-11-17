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
    /// The map's districts and how far it has been opened up (owner, 2026-11-17). The placement list is the
    /// unlock order: the owner hasn't decided the order yet, so it is pure data, and the first
    /// <see cref="UnlockedCount"/> entries are open. Locked districts are switched off (WebGL: nothing to draw,
    /// nothing baked into the NavMesh). It also owns the map's perimeter: a fence and an invisible blocker on
    /// every side of an open cell (the yard or an unlocked district) that faces a closed one, rebuilt whenever
    /// the open set changes. This transform is the yard-local frame of <see cref="DistrictGrid"/>, so put it on
    /// the GraveyardGenerator's GameObject (or a child of it at the origin): districts and fences are then
    /// children of the generator and the NavMeshSurface bakes them.
    /// How districts get unlocked in play (an upgrade, a Wood purchase) isn't decided; F4 / F5 do it in dev.
    /// </summary>
    public sealed class DistrictMap : MonoBehaviour
    {
        [Tooltip("Unlock order: the first UnlockedCount entries are open.")]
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
        [Tooltip("Length of one fence piece along its local X (KayKit after AssetForge scaling: 2.22 m). Pieces stretch to fit.")]
        [SerializeField, Min(0.5f)] float fencePieceLength = 2.22f;
        [Tooltip("Invisible wall on every fenced side, so nobody hops over (jump height is ~1.2 m).")]
        [SerializeField, Min(1f)] float blockerHeight = 6f;
        [SerializeField, Min(0.1f)] float blockerThickness = 0.6f;
        [SerializeField] Color greyboxFenceColor = new(0.3f, 0.29f, 0.36f);

        int _unlocked;
        bool _initialised;
        Transform _boundary;

        /// <summary>Raised after the open set changes (the boundary is already rebuilt).</summary>
        public event Action Changed;

        public IReadOnlyList<DistrictPlacement> Placements => placements;
        public int Count => placements.Count;
        public int UnlockedCount { get { Init(); return _unlocked; } }
        public bool IsUnlocked(int index) => index >= 0 && index < UnlockedCount;
        /// <summary>The next placement to unlock, or null when all are open.</summary>
        public DistrictPlacement Next => UnlockedCount < placements.Count ? placements[UnlockedCount] : null;

        /// <summary>Unlocked districts that exist in the scene, in unlock order.</summary>
        public IEnumerable<District> UnlockedDistricts
        {
            get
            {
                int n = UnlockedCount;
                for (int i = 0; i < n && i < placements.Count; i++)
                    if (placements[i] != null && placements[i].instance != null) yield return placements[i].instance;
            }
        }

        void Awake() => Init();

        /// <summary>Lazy, so the generator or the scene builder can use the map before its Awake.</summary>
        void Init()
        {
            if (_initialised) return;
            _initialised = true;
            _unlocked = Mathf.Clamp(startUnlocked, 0, placements.Count);
            Validate();
            EnsureInstances();
            ApplyActive();
            RebuildBoundary();
        }

        public bool UnlockNext()
        {
            if (UnlockedCount >= placements.Count) return false;
            SetUnlocked(_unlocked + 1);
            return true;
        }

        public void UnlockAll() => SetUnlocked(placements.Count);

        /// <summary>Opens the first <paramref name="count"/> placements and closes the rest.</summary>
        public void SetUnlocked(int count)
        {
            Init();
            count = Mathf.Clamp(count, 0, placements.Count);
            if (count == _unlocked) return;
            _unlocked = count;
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
            var open = new HashSet<Cell>(DistrictGrid.Ring(0));
            int n = UnlockedCount;
            for (int i = 0; i < n && i < placements.Count; i++)
                foreach (var c in CellsOf(placements[i])) open.Add(c);
            return open;
        }

        public bool IsOpen(Cell c) => OpenCells().Contains(c);

        public HashSet<(Cell, Cell)> PermanentEdgeSet()
        {
            var set = new HashSet<(Cell, Cell)>();
            foreach (var e in permanentEdges) set.Add((new Cell(e.a.x, e.a.y), new Cell(e.b.x, e.b.y)));
            return set;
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

        /// <summary>Unlocked districts on, locked ones off.</summary>
        public void ApplyActive()
        {
            int n = UnlockedCount;
            for (int i = 0; i < placements.Count; i++)
            {
                var inst = placements[i]?.instance;
                if (inst != null && inst.gameObject.activeSelf != (i < n)) inst.gameObject.SetActive(i < n);
            }
        }

        // ───────────────────────────── Boundary ─────────────────────────────

        /// <summary>
        /// Fences the open area: a fence run (pieces stretched to fit, a pillar at every joint) and one invisible
        /// box per closed side, under the child "Boundary". Sides between two open cells get nothing.
        /// </summary>
        public void RebuildBoundary()
        {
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
            foreach (var e in DistrictBoundary.Edges(OpenCells(), PermanentEdgeSet()))
            {
                var (x0, z0, x1, z1) = DistrictBoundary.Segment(e);
                BuildFence(new Vector3(x0, 0f, z0), new Vector3(x1, 0f, z1), pillars);
            }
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
                    pillar.transform.localRotation = rot;
                }
                else GreyboxPart("FencePillar", p + Vector3.up * 0.6f, rot, new Vector3(0.22f, 1.2f, 0.22f));
            }

            var blocker = new GameObject("Blocker");
            blocker.transform.SetParent(_boundary, false);
            blocker.transform.localPosition = (from + to) * 0.5f + Vector3.up * (blockerHeight * 0.5f);
            blocker.transform.localRotation = rot;
            blocker.AddComponent<BoxCollider>().size = new Vector3(len + blockerThickness, blockerHeight, blockerThickness);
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
