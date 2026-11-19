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
        enum PickupState { Flying, Resting, Carried, Pooled, Buried, Offered }

        const float FlightTime = 0.45f;
        const float ArcHeight = 1.4f;

        static readonly List<LootPickup> s_loose = new();
        static readonly List<LootPickup> s_flying = new();
        static readonly List<LootPickup> s_buried = new();
        static readonly Stack<LootPickup> s_pool = new();
        static Transform s_poolRoot;

        public static IReadOnlyList<LootPickup> Loose => s_loose;

        public LootItem Item { get; private set; }
        public object ClaimedBy { get; set; }
        public bool IsCollectable => _state == PickupState.Resting;
        /// <summary>On the portal base, being drawn into the swirl (Portal owns it now).</summary>
        public bool IsOffered => _state == PickupState.Offered;
        /// <summary>Who last carried it (a toss or a minion's drop): the portal credits them when it takes it.</summary>
        public CarryStack LastCarrier { get; private set; }

        PickupState _state = PickupState.Pooled;
        LootDef _visualDef;
        Transform _visual;
        Vector3 _from, _to;
        float _t, _bobPhase, _arc = ArcHeight, _flightTime = FlightTime;
        TrailRenderer _trail;
        static Material s_trailMaterial;
        bool _still; // lying in an open grave: no bob or spin

        public static LootPickup Spawn(LootItem item, Vector3 from, Vector3 to)
        {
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
        }

        public static void Release(LootPickup p)
        {
            if (p == null || p._state == PickupState.Pooled) return;
            s_loose.Remove(p);
            s_flying.Remove(p);
            s_buried.Remove(p);
            p._state = PickupState.Pooled;
            p.ClaimedBy = null;
            if (p._trail != null) { p._trail.emitting = false; p._trail.Clear(); }
            if (s_poolRoot == null)
            {
                s_poolRoot = new GameObject("[LootPool]").transform;
            }
            p.transform.SetParent(s_poolRoot, false);
            p.gameObject.SetActive(false);
            s_pool.Push(p);
        }

        /// <summary>Clears every pickup in the world: resting on the ground and still flying out of a grave.</summary>
        public static void ReleaseAllLoose()
        {
            for (int i = s_loose.Count - 1; i >= 0; i--) Release(s_loose[i]);
            for (int i = s_flying.Count - 1; i >= 0; i--) Release(s_flying[i]);
            for (int i = s_buried.Count - 1; i >= 0; i--) Release(s_buried[i]);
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
            _to = to;
            _t = 0f;
            _arc = arc;
            _flightTime = Mathf.Max(0.05f, time);
            _still = false;
            ClaimedBy = null;
            _state = PickupState.Flying;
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
            LastCarrier = null;
            _arc = ArcHeight;
            _flightTime = FlightTime;
            if (_trail != null) { _trail.emitting = false; _trail.Clear(); }
            _from = from;
            _to = to;
            _t = 0f;
            _bobPhase = (from.x + to.z) * 3.7f;
            _still = false;
            transform.SetPositionAndRotation(from, Quaternion.identity);
            transform.localScale = Vector3.one;
            BuildVisual(item.Def);
            _state = PickupState.Flying;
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
                    }
                    break;
                }
                case PickupState.Resting:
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
        static void ResetStatics()
        {
            s_loose.Clear();
            s_flying.Clear();
            s_buried.Clear();
            s_pool.Clear();
            s_poolRoot = null;
            s_trailMaterial = null;
        }
    }
}
