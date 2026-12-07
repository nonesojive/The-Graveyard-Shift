using System.Collections.Generic;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Progression;
using UnityEngine;

namespace GraveyardShift.Gameplay
{
    /// <summary>
    /// The visible, pooled body of a LootItem: pops out of a grave in an arc, rests and bobs,
    /// then gets reparented into a CarryStack. Collection is distance-based (no physics triggers).
    /// </summary>
    public sealed class LootPickup : MonoBehaviour
    {
        enum PickupState { Flying, Resting, Carried, Pooled, Buried, Offered, Kept }

        const float FlightTime = 0.45f;
        const float ArcHeight = 1.4f;

        static readonly List<LootPickup> s_loose = new();
        static readonly List<LootPickup> s_flying = new();
        static readonly List<LootPickup> s_buried = new();
        static readonly List<LootPickup> s_kept = new();
        static readonly Stack<LootPickup> s_pool = new();
        static Transform s_poolRoot;

        public static IReadOnlyList<LootPickup> Loose => s_loose;
        /// <summary>Loot in the air (popped from a grave, tossed, or an ingot leaving the smelter).</summary>
        public static int FlyingCount => s_flying.Count;
        /// <summary>The loot in the air (read only).</summary>
        public static IReadOnlyList<LootPickup> Flying => s_flying;
        /// <summary>
        /// Loot the Night Watchman's Ledger kept at clock-off (overtime redesign, 2026-11-21): hidden through the Day, out
        /// of <see cref="Loose"/> and the pool, until <see cref="RestoreKept"/> puts it back where it lay next night.
        /// </summary>
        public static IReadOnlyList<LootPickup> Kept => s_kept;
        /// <summary>Kept by the Ledger and waiting for the next night.</summary>
        public bool IsKept => _state == PickupState.Kept;
        /// <summary>Where it lands (or landed): the end of its flight.</summary>
        public Vector3 LandingPoint => _to;

        public LootItem Item { get; private set; }
        /// <summary>
        /// How many coffins this piece ships (a coffin crate carries the bench's batch; 1 for everything else). Reset to 1
        /// on spawn and release, kept through the Ledger and the save.
        /// </summary>
        public int Coffins
        {
            get => _coffins;
            set => _coffins = value < 1 ? 1 : value;
        }
        int _coffins = 1;
        public object ClaimedBy { get; set; }
        public bool IsCollectable => _state == PickupState.Resting;
        /// <summary>On the portal base, being drawn into the swirl (Portal owns it now).</summary>
        public bool IsOffered => _state == PickupState.Offered;
        /// <summary>In the air (popped, tossed or tipped from a cart), not yet resting.</summary>
        public bool IsFlying => _state == PickupState.Flying;
        /// <summary>
        /// Shown on the depot's pad (piece 4, Task 10): the depot's stock, put out for haulers. Cleared when it is picked
        /// up, tossed, offered, kept or goes back to the pool.
        /// </summary>
        public bool OnDepot { get; set; }
        /// <summary>Who last carried it (a toss or a minion's drop): the portal credits them when it takes it.</summary>
        public CarryStack LastCarrier { get; private set; }
        /// <summary>
        /// The "take me" cue it shows (<see cref="LootCue"/>): On while it rests loose and free, Focus under the
        /// crosshair, Off when buried, flying, carried, pooled, or claimed by the portal's base or the hearth.
        /// </summary>
        public LootCue.Level Cue => _cue;

        /// <summary>
        /// Night 0 (intro/onboarding): the step's loot target shows the Focus cue wherever the crosshair is (only while it
        /// rests loose and free, like any cue). Cleared when the pickup goes back to the pool.
        /// </summary>
        public bool Guided
        {
            get => _guided;
            set { if (_guided == value) return; _guided = value; RefreshCue(); }
        }
        bool _guided;

        PickupState _state = PickupState.Pooled;
        LootDef _visualDef;
        Transform _visual;
        Vector3 _from, _to;
        float _t, _bobPhase, _arc = ArcHeight, _flightTime = FlightTime;
        TrailRenderer _trail;
        static Material s_trailMaterial;
        bool _still; // lying in an open grave: no bob or spin
        LootCue.Level _cue;
        Renderer[] _cueRenderers;
        Material[][] _baseMaterials;
        // The On and Focus arrays per renderer, built on first use and kept for this visual (a cue change assigns a
        // cached array, never a new one), until LootCue's copies are rebuilt (its Generation moves on).
        Material[][] _onMaterials, _focusMaterials;
        int _cueGeneration = -1;

        public static LootPickup Spawn(LootItem item, Vector3 from, Vector3 to)
        {
            while (s_pool.Count > 0 && s_pool.Peek() == null) s_pool.Pop(); // destroyed with a scene (edit-mode review shots)
            LootPickup p = s_pool.Count > 0 ? s_pool.Pop() : new GameObject("LootPickup").AddComponent<LootPickup>();
            p.transform.SetParent(null, false);
            p.gameObject.SetActive(true);
            p.Setup(item, from, to);
            return p;
        }

        /// <summary>
        /// Loot lying on the floor of a grave that is being dug (owner, 2026-11-17): the dirt in the pit covers it
        /// and uncovers it as it goes down, but it isn't collectable until the grave is dug out (<see cref="Unbury"/>).
        /// </summary>
        public static LootPickup SpawnBuried(LootItem item, Vector3 position, Quaternion rotation)
        {
            var p = Spawn(item, position, position);
            s_flying.Remove(p);
            p._state = PickupState.Buried;
            p._still = true;
            p.SetCue(LootCue.Level.Off);
            p.transform.SetPositionAndRotation(position, rotation);
            if (p._visual != null) { p._visual.localPosition = Vector3.zero; p._visual.localRotation = Quaternion.identity; }
            s_buried.Add(p);
            return p;
        }

        /// <summary>The grave is dug out: this loot can be picked up where it lies.</summary>
        public void Unbury()
        {
            if (_state != PickupState.Buried) return;
            s_buried.Remove(this);
            _state = PickupState.Resting;
            s_loose.Add(this);
            RefreshCue();
        }

        public static void Release(LootPickup p)
        {
            if (ReferenceEquals(p, null)) return;
            if (p == null)
            {
                // Destroyed with its scene (edit-mode review shots open the scene again): just forget it.
                s_loose.Remove(p);
                s_flying.Remove(p);
                s_buried.Remove(p);
                s_kept.Remove(p);
                return;
            }
            if (p._state == PickupState.Pooled) return;
            s_loose.Remove(p);
            s_flying.Remove(p);
            s_buried.Remove(p);
            s_kept.Remove(p);
            p._state = PickupState.Pooled;
            p.ClaimedBy = null;
            p.OnDepot = false;
            p._coffins = 1;
            p._guided = false;
            p.SetCue(LootCue.Level.Off); // a reused pickup starts without it
            if (p._trail != null) { p._trail.emitting = false; p._trail.Clear(); }
            if (s_poolRoot == null)
            {
                s_poolRoot = new GameObject("[LootPool]").transform;
            }
            p.transform.SetParent(s_poolRoot, false);
            p.gameObject.SetActive(false);
            s_pool.Push(p);
        }

        /// <summary>
        /// Clears every pickup in the world: resting on the ground and still flying out of a grave. Loot the Ledger
        /// kept (<see cref="Kept"/>) is not in the world while it waits, so it stays.
        /// </summary>
        public static void ReleaseAllLoose()
        {
            for (int i = s_loose.Count - 1; i >= 0; i--) Release(s_loose[i]);
            for (int i = s_flying.Count - 1; i >= 0; i--) Release(s_flying[i]);
            for (int i = s_buried.Count - 1; i >= 0; i--) Release(s_buried[i]);
        }


        /// <summary>
        /// Clock-off with the Night Watchman's Ledger: this resting loose loot stays where it lies for the next night.
        /// It leaves <see cref="Loose"/> (nobody fetches it, the HUD and the glints skip it, the dawn clear-up passes it
        /// by) and is hidden through the Day; it never goes back to the pool. False if it isn't resting loose loot.
        /// </summary>
        public bool Keep()
        {
            if (_state != PickupState.Resting) return false;
            s_loose.Remove(this);
            _state = PickupState.Kept;
            ClaimedBy = null;
            OnDepot = false;
            SetCue(LootCue.Level.Off);
            if (_trail != null) { _trail.emitting = false; _trail.Clear(); }
            _keptStill = _still; // lying still (no bob) comes back the same
            s_kept.Add(this);
            gameObject.SetActive(false);
            return true;
        }

        bool _keptStill;

        /// <summary>Kept loot that lay still (in an open pit, no bob) comes back lying still (for the save).</summary>
        public bool KeptStill => _keptStill;

        /// <summary>
        /// Continue: loot the Ledger kept, back in the waiting state at the spot the save recorded (hidden through the
        /// Day, out of <see cref="Loose"/>); nightfall resettles and shows it like any kept loot.
        /// </summary>
        public static LootPickup SpawnKept(LootItem item, Vector3 position, bool still, int coffins = 1)
        {
            var p = Spawn(item, position, position); // from == to: no landing nudge
            p.Coffins = coffins;
            s_flying.Remove(p);
            p._state = PickupState.Kept;
            p._still = still;
            p._keptStill = still;
            p._to = position;
            p.SetCue(LootCue.Level.Off);
            p.transform.SetPositionAndRotation(position, Quaternion.identity);
            if (p._visual != null) { p._visual.localPosition = Vector3.zero; p._visual.localRotation = Quaternion.identity; }
            s_kept.Add(p);
            p.gameObject.SetActive(false);
            return p;
        }

        /// <summary>
        /// Night falls: kept loot is back where it lay, resting and loose again. <paramref name="moveIfBlocked"/> says
        /// where one has to go instead (a new grave or node covers its spot; see LootLanding.Resettle), or returns the
        /// spot unchanged. Returns how many came back (one destroyed with a scene is just forgotten).
        /// </summary>
        /// <summary>
        /// Staged nightfall (Task 4): moves a kept item to where it will come back, while it is still hidden (the same
        /// move <see cref="RestoreKept"/> makes: flat, keeping its height). Call <see cref="FinishRestoreKept"/> after the last.
        /// </summary>
        public static void MoveKept(LootPickup p, Vector3 to)
        {
            if (p == null) return;
            var at = p.transform.position;
            if ((to - at).sqrMagnitude > 1e-6f) p.transform.position = new Vector3(to.x, at.y, to.z);
            p._to = p.transform.position;
        }

        /// <summary>Staged nightfall: every kept item back, resting and loose, where <see cref="MoveKept"/> put it.</summary>
        public static int FinishRestoreKept()
        {
            int n = 0;
            for (int i = 0; i < s_kept.Count; i++)
            {
                var p = s_kept[i];
                if (p == null) continue;
                p.gameObject.SetActive(true);
                p._state = PickupState.Resting;
                p._still = p._keptStill;
                s_loose.Add(p);
                n++;
            }
            for (int i = 0; i < s_kept.Count; i++) if (s_kept[i] != null) s_kept[i].RefreshCue();
            s_kept.Clear();
            return n;
        }

        public static int RestoreKept(System.Func<LootPickup, Vector3> moveIfBlocked = null)
        {
            int n = 0;
            for (int i = 0; i < s_kept.Count; i++)
            {
                var p = s_kept[i];
                if (p == null) continue;
                p.gameObject.SetActive(true);
                p._state = PickupState.Resting;
                p._still = p._keptStill;
                s_loose.Add(p);
                n++;
            }
            // Moved once all are back, so each one keeps clear of the others too.
            if (moveIfBlocked != null)
                for (int i = 0; i < s_kept.Count; i++)
                {
                    var p = s_kept[i];
                    if (p == null) continue;
                    var to = moveIfBlocked(p);
                    var at = p.transform.position;
                    if ((to - at).sqrMagnitude > 1e-6f) p.transform.position = new Vector3(to.x, at.y, to.z);
                    p._to = p.transform.position;
                }
            for (int i = 0; i < s_kept.Count; i++) if (s_kept[i] != null) s_kept[i].RefreshCue();
            s_kept.Clear();
            return n;
        }

        /// <summary>
        /// Out of a carry stack and through the air to <paramref name="to"/> (a toss, or a minion setting things on the
        /// portal base), then resting there like any loose loot.
        /// </summary>
        public void Launch(CarryStack from, Vector3 to, float arc = 0.9f, float time = 0.5f)
        {
            LastCarrier = from;
            var start = transform.position;
            transform.SetParent(null, true);
            transform.localScale = Vector3.one;
            _from = start;
            _to = LootLanding.Nudge(to, this); // keep clear of other loot (post-playtest fix, 2026-11-21)
            _t = 0f;
            _arc = arc;
            _flightTime = Mathf.Max(0.05f, time);
            _still = false;
            ClaimedBy = null;
            OnDepot = false;
            _state = PickupState.Flying;
            SetCue(LootCue.Level.Off);
            s_loose.Remove(this); // it may be launched from the ground (popped out of a closing grave)
            s_flying.Add(this);
        }

        /// <summary>The portal has taken it from the base: it no longer counts as loose loot.</summary>
        public void Offer()
        {
            s_loose.Remove(this);
            s_flying.Remove(this);
            _state = PickupState.Offered;
            ClaimedBy = null;
            OnDepot = false;
            SetCue(LootCue.Level.Off);
            if (_trail == null)
            {
                _trail = gameObject.AddComponent<TrailRenderer>();
                _trail.time = 0.45f;
                _trail.startWidth = 0.18f;
                _trail.endWidth = 0f;
                _trail.minVertexDistance = 0.08f;
                _trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _trail.sharedMaterial = s_trailMaterial;
                var g = new Gradient();
                g.SetKeys(new[] { new GradientColorKey(new Color(0.55f, 1f, 0.6f), 0f), new GradientColorKey(new Color(0.2f, 0.9f, 0.4f), 1f) },
                    new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0f, 1f) });
                _trail.colorGradient = g;
            }
            _trail.Clear();
            _trail.emitting = true;
        }

        /// <summary>The material offered loot's trail uses (set once by the portal).</summary>
        public static Material TrailMaterial { set => s_trailMaterial = value; }

        void Setup(LootItem item, Vector3 from, Vector3 to)
        {
            Item = item;
            ClaimedBy = null;
            OnDepot = false;
            LastCarrier = null;
            _coffins = 1;
            _arc = ArcHeight;
            _flightTime = FlightTime;
            if (_trail != null) { _trail.emitting = false; _trail.Clear(); }
            _from = from;
            // A real landing (not buried in place) keeps clear of other loot (post-playtest fix, 2026-11-21).
            _to = from == to ? to : LootLanding.Nudge(to, this);
            _t = 0f;
            _bobPhase = (from.x + to.z) * 3.7f;
            _still = false;
            transform.SetPositionAndRotation(from, Quaternion.identity);
            transform.localScale = Vector3.one;
            BuildVisual(item.Def);
            _state = PickupState.Flying;
            SetCue(LootCue.Level.Off);
            s_flying.Add(this);
        }

        void BuildVisual(LootDef def)
        {
            if (_visual != null && _visualDef == def) return;
            if (_visual != null)
            {
                if (Application.isPlaying) Destroy(_visual.gameObject);
                else DestroyImmediate(_visual.gameObject); // edit-mode review captures and tests
            }
            _visualDef = def;
            if (def != null && def.prefab != null)
            {
                _visual = Instantiate(def.prefab, transform).transform;
            }
            else
            {
                var color = def != null ? def.greyboxColor : Color.magenta;
                // No model yet: a block lying flat, longer the more slots it takes (a corpse reads as a body).
                int slots = def != null ? def.slots : 1;
                var size = new Vector3(0.3f, 0.2f + 0.05f * slots, 0.3f + 0.22f * (slots - 1));
                _visual = Greybox.Primitive(PrimitiveType.Cube, transform, Vector3.zero, size, color, false, "Visual").transform;
            }
            CaptureCueMaterials();
        }

        // ───────────────────────────── the cue ─────────────────────────────

        /// <summary>A new visual: its own materials are the Off look.</summary>
        void CaptureCueMaterials()
        {
            _cue = LootCue.Level.Off;
            var all = _visual != null ? _visual.GetComponentsInChildren<Renderer>(true) : new Renderer[0];
            var list = new List<Renderer>(all.Length);
            foreach (var r in all)
                if (r is MeshRenderer || r is SkinnedMeshRenderer) list.Add(r);
            _cueRenderers = list.ToArray();
            _baseMaterials = new Material[_cueRenderers.Length][];
            for (int i = 0; i < _cueRenderers.Length; i++) _baseMaterials[i] = _cueRenderers[i].sharedMaterials;
            _onMaterials = new Material[_cueRenderers.Length][];
            _focusMaterials = new Material[_cueRenderers.Length][];
            _cueGeneration = LootCue.Generation;
        }

        /// <summary>
        /// Works out the cue from where the loot is and what the crosshair is on (every frame while it rests;
        /// review captures call it in edit mode). <paramref name="focused"/> is the loot under the crosshair.
        /// </summary>
        public void RefreshCue(LootPickup focused) => SetCue(WantedCue(focused));

        void RefreshCue() => RefreshCue(LootCue.Focused);

        LootCue.Level WantedCue(LootPickup focused)
        {
            if (_state != PickupState.Resting) return LootCue.Level.Off;
            // Already claimed: resting on the portal's base (it is the portal's) or ore/fuel on an accepting hearth.
            var portal = Portal.Active;
            if (portal != null && portal.IsOnBase(transform.position)) return LootCue.Level.Off;
            if (Stations.Station.AnyHolds(this)) return LootCue.Level.Off; // input on a station's accepting intake
            return ReferenceEquals(focused, this) || _guided ? LootCue.Level.Focus : LootCue.Level.On;
        }

        void SetCue(LootCue.Level level)
        {
            if (level == _cue || _cueRenderers == null) { _cue = level; return; }
            _cue = level;
            for (int i = 0; i < _cueRenderers.Length; i++)
            {
                var r = _cueRenderers[i];
                if (r == null) continue;
                var baseMats = _baseMaterials[i];
                if (level == LootCue.Level.Off) { r.sharedMaterials = baseMats; continue; }
                r.sharedMaterials = CueMaterials(i, level);
            }
        }

        /// <summary>Renderer i's cached cue array for a level (allocated once per visual and level).</summary>
        Material[] CueMaterials(int i, LootCue.Level level)
        {
            if (_cueGeneration != LootCue.Generation)
            {
                System.Array.Clear(_onMaterials, 0, _onMaterials.Length);
                System.Array.Clear(_focusMaterials, 0, _focusMaterials.Length);
                _cueGeneration = LootCue.Generation;
            }
            var cache = level == LootCue.Level.Focus ? _focusMaterials : _onMaterials;
            return cache[i] ??= LootCue.Variants(_baseMaterials[i], level);
        }

        /// <summary>Called by CarryStack. Removes the pickup from the world.</summary>
        public void AttachTo(Transform anchor, Vector3 localPosition)
        {
            s_loose.Remove(this);
            s_flying.Remove(this);
            s_buried.Remove(this);
            _state = PickupState.Carried;
            _still = false;
            ClaimedBy = null;
            OnDepot = false;
            SetCue(LootCue.Level.Off);
            transform.SetParent(anchor, false);
            transform.localPosition = localPosition;
            transform.localRotation = Quaternion.identity;
            if (_visual != null) _visual.localPosition = Vector3.zero;
        }

        void Update()
        {
            switch (_state)
            {
                case PickupState.Flying:
                {
                    _t = Mathf.Min(1f, _t + Time.deltaTime / _flightTime);
                    var p = Vector3.Lerp(_from, _to, _t);
                    p.y += _arc * 4f * _t * (1f - _t);
                    transform.position = p;
                    transform.rotation = Quaternion.Euler(_t * 540f, _t * 270f, 0f);
                    if (_t >= 1f)
                    {
                        _state = PickupState.Resting;
                        transform.rotation = Quaternion.identity;
                        s_flying.Remove(this);
                        s_loose.Add(this);
                        RefreshCue();
                        Audio.GameAudio.Land(Item.Def, transform.position);
                    }
                    break;
                }
                case PickupState.Resting:
                    RefreshCue();
                    // Idle bob + spin so loot reads as "pick me up" (not in a grave: it lies where it was buried).
                    _bobPhase += Time.deltaTime;
                    if (_visual != null && !_still)
                    {
                        _visual.localPosition = new Vector3(0f, 0.08f + Mathf.Sin(_bobPhase * 3f) * 0.06f, 0f);
                        _visual.localRotation = Quaternion.Euler(0f, _bobPhase * 90f, 0f);
                    }
                    break;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        internal static void ResetStatics()
        {
            s_loose.Clear();
            s_flying.Clear();
            s_buried.Clear();
            s_kept.Clear();
            s_pool.Clear();
            s_poolRoot = null;
            s_trailMaterial = null;
        }
    }
}
