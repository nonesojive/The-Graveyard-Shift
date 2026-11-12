using System;
using System.Collections.Generic;
using GraveyardShift.Core.Stats;
using GraveyardShift.Gameplay.Progression;
using UnityEngine;

namespace GraveyardShift.Gameplay
{
    /// <summary>
    /// The wobbly tower of loot in your arms (or on a skeleton's head). Auto-collects nearby
    /// resting loot until full; the Portal empties it. Sway is a procedural spring — no physics.
    /// </summary>
    public sealed class CarryStack : MonoBehaviour
    {
        static readonly List<CarryStack> s_all = new();
        public static IReadOnlyList<CarryStack> All => s_all;

        [SerializeField] Transform stackAnchor;
        [Tooltip("Player: capacity comes from the CarryCapacity stat. Minions: fixed capacity.")]
        [SerializeField] bool usePlayerCapacity = true;
        [SerializeField, Min(1)] int fixedCapacity = 3;
        [SerializeField] bool autoCollect = true;
        [SerializeField, Min(0.1f)] float collectRadius = 1.4f;
        [Tooltip("Scale of items while carried. First-person needs smaller so the stack doesn't eat the view.")]
        [SerializeField, Min(0.1f)] float carriedScale = 1f;

        [Header("Sway")]
        [SerializeField] float swayFromMove = 2.5f;
        [SerializeField] float swayFromTurn = 0.05f;
        [SerializeField] float swayStiffness = 60f;
        [SerializeField] float swayDamping = 7f;
        [SerializeField] float maxSwayDegrees = 25f;

        readonly List<LootPickup> _carried = new();
        Quaternion _anchorBaseRotation;
        Vector3 _lastPosition;
        float _lastYaw;
        Vector2 _sway, _swayVelocity;

        public event Action Changed;

        public int Count => _carried.Count;
        /// <summary>Stack slots in use: a bone takes 1, a fresh corpse 5.</summary>
        public int UsedSlots { get; private set; }
        public bool IsFull => CarryRules.IsFull(UsedSlots, Count, Capacity);
        public bool CanFit(LootPickup pickup) => pickup != null && CarryRules.CanFit(UsedSlots, Count, Capacity, pickup.Item.Slots);
        public bool AutoCollect { get => autoCollect; set => autoCollect = value; }

        public int Capacity
        {
            get
            {
                if (!usePlayerCapacity) return fixedCapacity;
                var s = GameSession.Current;
                return s != null && s.Stats != null ? Mathf.Max(1, s.Stats.GetInt(StatId.CarryCapacity)) : fixedCapacity;
            }
        }

        public void SetFixedCapacity(int capacity)
        {
            usePlayerCapacity = false;
            fixedCapacity = Mathf.Max(1, capacity);
        }

        public void SetAnchor(Transform anchor)
        {
            stackAnchor = anchor;
            _anchorBaseRotation = anchor != null ? anchor.localRotation : Quaternion.identity;
        }

        public bool TryAdd(LootPickup pickup)
        {
            if (pickup == null || !pickup.IsCollectable || !CanFit(pickup)) return false;
            float y = 0f;
            foreach (var c in _carried) y += (c.Item.Def != null ? c.Item.Def.stackHeight : 0.25f) * carriedScale;
            pickup.AttachTo(stackAnchor != null ? stackAnchor : transform, new Vector3(0f, y, 0f));
            pickup.transform.localScale = Vector3.one * carriedScale;
            _carried.Add(pickup);
            UsedSlots += pickup.Item.Slots;
            Changed?.Invoke();
            return true;
        }

        /// <summary>Moves every carried item into <paramref name="into"/> and returns the visuals to the pool.</summary>
        public int TakeAll(List<LootItem> into)
        {
            int n = _carried.Count;
            foreach (var p in _carried)
            {
                into.Add(p.Item);
                LootPickup.Release(p);
            }
            _carried.Clear();
            UsedSlots = 0;
            if (n > 0) Changed?.Invoke();
            return n;
        }

        /// <summary>End of the night (back down the stairs): whatever you're still holding is lost.</summary>
        public int DropAll()
        {
            int n = _carried.Count;
            foreach (var p in _carried) LootPickup.Release(p);
            _carried.Clear();
            UsedSlots = 0;
            if (n > 0) Changed?.Invoke();
            return n;
        }

        void Awake()
        {
            if (stackAnchor == null) stackAnchor = transform;
            _anchorBaseRotation = stackAnchor.localRotation;
        }

        void OnEnable()
        {
            s_all.Add(this);
            _lastPosition = transform.position;
            _lastYaw = transform.eulerAngles.y;
        }

        void OnDisable()
        {
            s_all.Remove(this);
            // Skip during scene teardown — pooling objects then would leak them into the next scene.
            if (gameObject.scene.isLoaded) DropAll();
        }

        void Update()
        {
            if (autoCollect && !IsFull) CollectNearby();
            UpdateSway(Time.deltaTime);
        }

        void CollectNearby()
        {
            var loose = LootPickup.Loose;
            float r2 = collectRadius * collectRadius;
            var pos = transform.position;
            for (int i = loose.Count - 1; i >= 0 && !IsFull; i--)
            {
                var p = loose[i];
                if (p.ClaimedBy != null && !ReferenceEquals(p.ClaimedBy, this)) continue;
                var d = p.transform.position - pos;
                d.y = 0f;
                if (d.sqrMagnitude <= r2) TryAdd(p);
            }
        }

        void UpdateSway(float dt)
        {
            if (dt <= 0f || stackAnchor == null || stackAnchor == transform) return;

            var velocity = (transform.position - _lastPosition) / dt;
            float yawRate = Mathf.DeltaAngle(_lastYaw, transform.eulerAngles.y) / dt;
            _lastPosition = transform.position;
            _lastYaw = transform.eulerAngles.y;

            var local = transform.InverseTransformDirection(velocity);
            // Lag behind motion: pitch back when running forward, roll against strafes and turns.
            var target = new Vector2(-local.z * swayFromMove, local.x * swayFromMove + yawRate * swayFromTurn);
            target = Vector2.ClampMagnitude(target, maxSwayDegrees);

            _swayVelocity += (target - _sway) * (swayStiffness * dt);
            _swayVelocity *= Mathf.Exp(-swayDamping * dt);
            _sway += _swayVelocity * dt;

            stackAnchor.localRotation = _anchorBaseRotation * Quaternion.Euler(_sway.x, 0f, _sway.y);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => s_all.Clear();
    }
}
