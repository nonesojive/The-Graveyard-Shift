using System;
using System.Collections.Generic;
using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Orders;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Progression;
using UnityEngine;

namespace GraveyardShift.Gameplay
{
    /// <summary>
    /// The Necromancer's portal (owner, 2026-11-18): you and your minions set loot down on its base, and it draws
    /// each piece up into the swirl and takes it there: remains pay Power; materials count toward the day's shift order.
    /// The base's reach is PortalRadius (Portal Pull), how fast it draws is PortalSuck (Portal Hunger). Anything
    /// already on the base when the night ends still counts (<see cref="FlushOffered"/>).
    /// Also the night's light beacon: keep its realtime light; it's one of only two.
    /// </summary>
    public sealed class Portal : MonoBehaviour
    {
        /// <summary>(resources gained, item count, who set it down)</summary>
        public static event Action<ResourceSet, int, CarryStack> Deposited;

        /// <summary>The portal in the scene (there is one).</summary>
        public static Portal Active { get; private set; }

        [Tooltip("The deposit point is this transform (on the floor in front of the portal); the visual can sit elsewhere, e.g. in a wall.")]
        [SerializeField] Transform visual;
        [SerializeField] float spinSpeed = 45f;
        [Tooltip("Local axis the visual spins around. Up for a floor portal, forward for one set in a wall.")]
        [SerializeField] Vector3 spinAxis = Vector3.up;
        [Tooltip("Seconds to draw one item in at PortalSuck 1.")]
        [SerializeField, Min(0.1f)] float suckSeconds = 2.4f;
        [Tooltip("Height of the base's top above this transform (the dais), where things are set down.")]
        [SerializeField] float baseTop = 0.3f;
        [Tooltip("Optional: a burst at the swirl when it swallows something.")]
        [SerializeField] ParticleSystem swallowBurst;
        [Tooltip("Optional: the trail material for items being drawn in.")]
        [SerializeField] Material trailMaterial;

        struct Offering
        {
            public LootPickup Pickup;
            public Vector3 Start;
            public float T, Spin;
        }

        readonly List<Offering> _offered = new();
        float _punch;
        Vector3 _visualScale = Vector3.one;

        /// <summary>Where carriers set loot down: the middle of the base's top.</summary>
        public Vector3 BaseCentre => transform.position + Vector3.up * baseTop;
        /// <summary>Where loot is drawn to: the swirl.</summary>
        public Vector3 SuctionPoint => visual != null ? visual.position : transform.position + Vector3.up * 3f;
        public int OfferedCount => _offered.Count;

        /// <summary>Whether a point is within the base's reach (where loot set down is the portal's).</summary>
        public bool IsOnBase(Vector3 point)
        {
            var s = GameSession.Current;
            float r = s != null && s.Stats != null ? s.Stats.Get(StatId.PortalRadius) : 2.5f;
            var d = point - transform.position;
            d.y = 0f;
            return d.sqrMagnitude <= r * r;
        }

        void Awake()
        {
            if (visual != null) _visualScale = visual.localScale;
            if (trailMaterial != null) LootPickup.TrailMaterial = trailMaterial;
        }

        void OnEnable() => Active = this;
        void OnDisable() { if (Active == this) Active = null; }

        void Update()
        {
            var s = GameSession.Current;
            if (s == null || s.Clock == null) return;

            if (s.Clock.Phase == NightPhase.Running || s.Clock.Phase == NightPhase.Overtime)
            {
                CaptureFromBase(s);
                DrawIn(s, Time.deltaTime);
            }

            if (visual != null)
            {
                _punch = Mathf.MoveTowards(_punch, 0f, Time.deltaTime * 3f);
                visual.Rotate(spinAxis, spinSpeed * Time.deltaTime, Space.Self);
                visual.localScale = _visualScale * (1f + _punch * 0.06f);
            }
        }

        /// <summary>Loose loot resting within reach of the base is the portal's now.</summary>
        void CaptureFromBase(GameSession s)
        {
            float r = s.Stats.Get(StatId.PortalRadius);
            float r2 = r * r;
            var pos = transform.position;
            var loose = LootPickup.Loose;
            for (int i = loose.Count - 1; i >= 0; i--)
            {
                var p = loose[i];
                var d = p.transform.position - pos;
                d.y = 0f;
                if (d.sqrMagnitude > r2) continue;
                p.Offer();
                _offered.Add(new Offering { Pickup = p, Start = p.transform.position, T = 0f, Spin = (i * 0.618f % 1f) * 6.28f });
            }
        }

        void DrawIn(GameSession s, float dt)
        {
            float speed = s.Stats.Get(StatId.PortalSuck);
            if (speed <= 0f) speed = 1f; // older content without the stat
            float step = dt * speed / suckSeconds;
            var to = SuctionPoint;
            var axis = visual != null ? visual.TransformDirection(spinAxis.normalized) : Vector3.forward;
            for (int i = _offered.Count - 1; i >= 0; i--)
            {
                var o = _offered[i];
                if (o.Pickup == null || !o.Pickup.IsOffered) { _offered.RemoveAt(i); continue; }
                o.T = Mathf.Min(1f, o.T + step);
                // A slow lift off the base, then faster and faster into the swirl, spiralling as it goes.
                float t = o.T * o.T * (3f - 2f * o.T);
                var p = Vector3.Lerp(o.Start, to, t);
                p += Vector3.up * Mathf.Sin(o.T * Mathf.PI) * 0.6f;
                var side = Vector3.Cross(axis, Vector3.up).normalized;
                float swirl = (1f - t) * 0.7f;
                p += (side * Mathf.Cos(o.Spin + o.T * 9f) + Vector3.up * Mathf.Sin(o.Spin + o.T * 9f)) * swirl * t;
                var tr = o.Pickup.transform;
                tr.position = p;
                tr.rotation = Quaternion.Euler(o.T * 220f, o.T * 400f + o.Spin * 40f, 0f);
                tr.localScale = Vector3.one * Mathf.Lerp(1f, 0.15f, t * t);
                _offered[i] = o;
                if (o.T >= 1f)
                {
                    Swallow(s, o.Pickup);
                    _offered.RemoveAt(i);
                }
            }
        }

        void Swallow(GameSession s, LootPickup p)
        {
            var def = p.Item.Def;
            int coffins = p.Coffins;
            var who = p.LastCarrier;
            LootPickup.Release(p);
            if (swallowBurst != null)
            {
                swallowBurst.transform.position = SuctionPoint;
                swallowBurst.Emit(14);
            }
            PayNow(def, coffins, who);
        }

        /// <summary>
        /// Pays one item as if the portal had swallowed it (no pickup, no burst): Power, the shift order, coffins, mana and
        /// <see cref="Deposited"/>. The swirl's own swallow ends here; a ghost cart tipping at the east drop (piece 4, Task
        /// 10) and the carts' clock-off pay through it too.
        /// </summary>
        public void PayNow(LootDef def, int coffins, CarryStack who)
        {
            var s = GameSession.Current;
            if (s == null) return;
            // The portal takes everything (core-loop rebuild): remains (and the Cursed Trinket) pay Power; a material counts
            // toward the day's shift order and never reaches the wallet; a coffin crate ships its coffins toward the contract
            // and also counts on the order. Deposited still fires for all of them (zero gained for a material or a crate).
            ResourceSet gained = default;
            int shipped = 0;
            if (def != null && def == s.Config.coffinCrate)
            {
                shipped = coffins;
                if (shipped > 0) s.Order?.Deliver(MaterialKind.Coffin, shipped);
            }
            else
            {
                gained[Resource.Power] = LootValue.Evaluate(new LootItem(def), s.Stats)[Resource.Power];
                if (gained[Resource.Power] > 0) s.Wallet.Add(gained);
                if (def != null && def.material != MaterialKind.None && def.materialUnits > 0)
                    s.Order?.Deliver(def.material, def.materialUnits);
            }
            if (shipped > 0) s.AddCoffins(shipped);
            // Mana per deposit (Soul Tithe): every item the portal takes, a crate and a material too. Deposited's int is
            // always 1 (one call per item), so the gain is made here, once per item, before the event.
            s.Mana.Gain(s.Stats.Get(StatId.ManaPerDeposit));
            _punch = 1f;
            Deposited?.Invoke(gained, 1, who);
        }

        /// <summary>
        /// The night is ending: everything on the base or on its way in counts now (owner's rule, 2026-11-18:
        /// setting loot on the base is what makes it safe). Returns how many items that was.
        /// </summary>
        public int FlushOffered()
        {
            var s = GameSession.Current;
            if (s == null) return 0;
            CaptureFromBase(s);
            int n = 0;
            foreach (var o in _offered)
                if (o.Pickup != null && o.Pickup.IsOffered) { Swallow(s, o.Pickup); n++; }
            _offered.Clear();
            return n;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        internal static void ResetStatics()
        {
            Deposited = null;
            Active = null;
        }
    }
}
