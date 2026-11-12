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
        enum PickupState { Flying, Resting, Carried, Pooled }

        const float FlightTime = 0.45f;
        const float ArcHeight = 1.4f;

        static readonly List<LootPickup> s_loose = new();
        static readonly List<LootPickup> s_flying = new();
        static readonly Stack<LootPickup> s_pool = new();
        static Transform s_poolRoot;

        public static IReadOnlyList<LootPickup> Loose => s_loose;

        public LootItem Item { get; private set; }
        public object ClaimedBy { get; set; }
        public bool IsCollectable => _state == PickupState.Resting;

        PickupState _state = PickupState.Pooled;
        LootDef _visualDef;
        Transform _visual;
        Vector3 _from, _to;
        float _t, _bobPhase;

        public static LootPickup Spawn(LootItem item, Vector3 from, Vector3 to)
        {
            LootPickup p = s_pool.Count > 0 ? s_pool.Pop() : new GameObject("LootPickup").AddComponent<LootPickup>();
            p.transform.SetParent(null, false);
            p.gameObject.SetActive(true);
            p.Setup(item, from, to);
            return p;
        }

        public static void Release(LootPickup p)
        {
            if (p == null || p._state == PickupState.Pooled) return;
            s_loose.Remove(p);
            s_flying.Remove(p);
            p._state = PickupState.Pooled;
            p.ClaimedBy = null;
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
        }

        void Setup(LootItem item, Vector3 from, Vector3 to)
        {
            Item = item;
            ClaimedBy = null;
            _from = from;
            _to = to;
            _t = 0f;
            _bobPhase = (from.x + to.z) * 3.7f;
            transform.SetPositionAndRotation(from, Quaternion.identity);
            transform.localScale = Vector3.one;
            BuildVisual(item.Def);
            _state = PickupState.Flying;
            s_flying.Add(this);
        }

        void BuildVisual(LootDef def)
        {
            if (_visual != null && _visualDef == def) return;
            if (_visual != null) Destroy(_visual.gameObject);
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
            _state = PickupState.Carried;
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
                    _t = Mathf.Min(1f, _t + Time.deltaTime / FlightTime);
                    var p = Vector3.Lerp(_from, _to, _t);
                    p.y += ArcHeight * 4f * _t * (1f - _t);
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
                    // Idle bob + spin so loot reads as "pick me up".
                    _bobPhase += Time.deltaTime;
                    if (_visual != null)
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
            s_pool.Clear();
            s_poolRoot = null;
        }
    }
}
