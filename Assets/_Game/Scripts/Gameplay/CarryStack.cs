using System;
using System.Collections.Generic;
using GraveyardShift.Core.Stats;
using GraveyardShift.Gameplay.Progression;
using UnityEngine;

namespace GraveyardShift.Gameplay
{
    /// <summary>
    /// The wobbly tower of loot in your arms (or on a skeleton's head). Minions auto-collect nearby resting loot;
    /// the player picks items up one at a time (PlayerVerbs.PickUp) and tosses them (Toss). Loot leaves a stack by
    /// being set down on the portal's base (SetDownAround / Toss), never by walking past the portal.
    /// Sway is a procedural spring — no physics.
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

        /// <summary>The scale items have while carried (the carry orb draws them at the same size).</summary>
        public float CarriedScale => carriedScale;

        public int Count => _carried.Count;
        /// <summary>What is carried, bottom to top (read only).</summary>
        public IReadOnlyList<LootPickup> Carried => _carried;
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

        /// <summary>The item on top of the stack, or null.</summary>
        public LootPickup Top => _carried.Count > 0 ? _carried[_carried.Count - 1] : null;

        /// <summary>
        /// Takes the top item off and sends it through the air to <paramref name="to"/> (the player's toss).
        /// Returns it, or null when the stack is empty.
        /// </summary>
        public LootPickup Toss(Vector3 to, float arc = 0.9f, float time = 0.5f)
        {
            if (_carried.Count == 0) return null;
            var p = _carried[_carried.Count - 1];
            _carried.RemoveAt(_carried.Count - 1);
            UsedSlots -= p.Item.Slots;
            p.Launch(this, to, arc, time);
            Changed?.Invoke();
            return p;
        }

        /// <summary>
        /// Sets everything down around <paramref name="centre"/> (a minion unloading onto the portal base): each item
        /// takes a short hop to its own spot on a ring, so they don't land in one heap.
        /// </summary>
        public int SetDownAround(Vector3 centre, float radius) => SetDownAround(centre, radius, null);

        /// <summary>
        /// Like <see cref="SetDownAround(Vector3, float)"/> but only the items <paramref name="which"/> accepts (null = all)
        /// leave the stack; the rest stay carried, in order. Returns how many were set down.
        /// </summary>
        public int SetDownAround(Vector3 centre, float radius, Predicate<LootPickup> which)
        {
            var down = new List<LootPickup>();
            for (int i = 0; i < _carried.Count; i++)
                if (which == null || which(_carried[i])) down.Add(_carried[i]);
            int n = down.Count;
            if (n == 0) return 0;

            _carried.RemoveAll(p => down.Contains(p));
            UsedSlots = 0;
            float y = 0f;
            foreach (var c in _carried) // close the gaps left in the stack
            {
                UsedSlots += c.Item.Slots;
                c.transform.localPosition = new Vector3(0f, y, 0f);
                y += (c.Item.Def != null ? c.Item.Def.stackHeight : 0.25f) * carriedScale;
            }
            for (int i = 0; i < n; i++)
            {
                float a = (i + 0.5f) / n * Mathf.PI * 2f + transform.position.x;
                var spot = centre + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius * (0.4f + 0.6f * ((i * 0.618f) % 1f));
                down[i].Launch(this, spot, 0.5f, 0.35f);
            }
            Changed?.Invoke();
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
                // The depot's stock is taken only on purpose (final review I3): a carrier walking past the pad leaves it
                // unless it claimed the piece (MinionBrain.NearestFreeLoot only claims one the order still needs).
                if (p.OnDepot && !ReferenceEquals(p.ClaimedBy, this)) continue;
                // Distance first (Task 4: 23 minions x ~250 loose items a frame; the base and hearth checks cost more
                // and only matter for loot in reach). Same rule as before: all four must hold.
                var at = p.transform.position;
                float dx = at.x - pos.x, dz = at.z - pos.z;
                if (dx * dx + dz * dz > r2) continue;
                if (Portal.Active != null && Portal.Active.IsOnBase(at)) continue; // delivered
                if (Stations.Station.AnyHolds(p)) continue; // a station's intake, the hearth and the bench's table too (taken in or waiting for room)
                if (Carts.CartStop.InAnyBin(at)) continue; // set in a ghost cart's bin: the cart's
                TryAdd(p);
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
        internal static void ResetStatics() => s_all.Clear();
    }
}
