using System.Collections.Generic;
using GraveyardShift.Core.Carts;
using GraveyardShift.Core.Map;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Progression;
using UnityEngine;

namespace GraveyardShift.Gameplay.Carts
{
    /// <summary>
    /// One stop's ghost minecart (piece 4, Task 10): the body that runs its <see cref="CartStop"/>'s track and the bin loot
    /// is set into. It wraps a <see cref="CartCore"/> (capacity <c>CartCapacity</c>, speed <c>CartSpeed</c>, read each
    /// frame, the speed at least <see cref="MinSpeed"/>). While waiting at an open stop in the night it takes resting loose
    /// loot in its bin, like the portal's base: each piece that fits goes into the load (the pickup back to the pool); one
    /// that does not fit sends it off. Tipped at a Portal stop's end, the load is thrown onto the portal's base (the
    /// portal takes it as if carried); at the depot it is stocked (<see cref="Depot.Add"/>); at the east drop it is paid at
    /// once (<see cref="Portal.PayNow"/>). It glows brighter as it fills (a property block). No allocation per frame.
    /// </summary>
    public sealed class GhostCart : MonoBehaviour
    {
        /// <summary>The slowest a cart runs, whatever the stat says (a speed of 0 would freeze it on the track).</summary>
        public const float MinSpeed = 0.5f;

        [SerializeField] CartStop stop;
        [Tooltip("The see-through body and wheels, tinted by fill through a property block.")]
        [SerializeField] Renderer[] glowRenderers = System.Array.Empty<Renderer>();
        [SerializeField] Color emptyColour = new(0.35f, 1f, 0.55f, 0.22f);
        [SerializeField] Color fullColour = new(0.6f, 1f, 0.75f, 0.9f);
        [SerializeField] Color lockedColour = new(0.3f, 0.45f, 0.4f, 0.08f);
        [SerializeField] float tipPitch = 35f;

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        CartCore _core;
        List<Vector3> _track;
        bool _early;
        readonly List<LootItem> _load = new();
        readonly List<int> _coffins = new();
        readonly List<LootPickup> _thrown = new(); // tipped onto the portal's base, still in the air
        MaterialPropertyBlock _block;
        float _shown = -1f;

        public CartStop Stop => stop;
        public CartCore Core { get { EnsureCore(); return _core; } }
        /// <summary>What it carries (the cart's load until it tips).</summary>
        public IReadOnlyList<LootItem> Load => _load;
        /// <summary>The coffins in load item <paramref name="i"/> (a crate's count).</summary>
        public int CoffinsAt(int i) => _coffins[i];
        /// <summary>0 empty .. 1 full (slots used over capacity), what the glow shows.</summary>
        public float Fill => _core == null || _core.Capacity <= 0 ? 0f : Mathf.Clamp01((float)_core.UsedSlots / _core.Capacity);

        public void Configure(CartStop owner, Renderer[] glow)
        {
            stop = owner;
            glowRenderers = glow ?? System.Array.Empty<Renderer>();
        }

        void Start()
        {
            EnsureCore();
            Pose();
            Glow(true);
        }

        void EnsureCore()
        {
            if (stop == null) return;
            var t = stop.ActiveTrack;
            if (_core != null && ReferenceEquals(t, _track)) return;
            // A new track (the Production Yard opened): switch only while waiting at the stop, keeping a part load.
            if (_core != null && _core.State != CartState.Waiting) return;
            int used = _core != null ? _core.UsedSlots : 0;
            var core = new CartCore(Outline.Length(t));
            if (_core != null) { core.Capacity = _core.Capacity; core.Speed = _core.Speed; }
            if (used > 0) core.TryLoad(used);
            _core = core;
            _track = t;
            _early = ReferenceEquals(t, stop.EarlyTrack) && stop.Destination == CartDestination.Depot;
        }

        void Update()
        {
            var s = GameSession.Current;
            if (s == null || s.Clock == null || stop == null) return;
            EnsureCore();
            if (s.Stats != null)
            {
                _core.Capacity = Mathf.Max(1, Mathf.RoundToInt(s.Stats.Get(StatId.CartCapacity)));
                _core.Speed = Mathf.Max(MinSpeed, s.Stats.Get(StatId.CartSpeed));
            }
            bool running = s.Clock.Phase == NightPhase.Running || s.Clock.Phase == NightPhase.Overtime;
            if (running && stop.Open && _core.State == CartState.Waiting) Capture();
            _core.Tick(Time.deltaTime, running);
            if (_core.TakeTipped()) Tip();
            PruneThrown();
            Pose();
            Glow(false);
        }

        /// <summary>Resting loose loot in the bin goes in while it fits; the first that doesn't sends the cart off.</summary>
        void Capture()
        {
            var loose = LootPickup.Loose;
            var c = stop.BinCentre;
            float r2 = stop.BinRadius * stop.BinRadius;
            for (int i = loose.Count - 1; i >= 0; i--)
            {
                if (i >= loose.Count) continue;
                var p = loose[i];
                if (p == null || !p.IsCollectable || p.ClaimedBy != null) continue;
                var at = p.transform.position;
                float dx = at.x - c.x, dz = at.z - c.z;
                if (dx * dx + dz * dz > r2) continue;
                if (!_core.TryLoad(p.Item.Slots)) break; // refused: it waits in the bin, the cart leaves
                _load.Add(p.Item);
                _coffins.Add(p.Coffins);
                LootPickup.Release(p);
            }
        }

        void Tip()
        {
            if (stop.Destination == CartDestination.Portal)
            {
                var portal = Portal.Active;
                var from = stop.TipPoint + Vector3.up * 1f;
                for (int i = 0; i < _load.Count; i++)
                {
                    if (portal == null) break;
                    // A ring over the base (golden angle), so the load lands spread over it; on the base Nudge never moves it.
                    float a = i * 2.39996f, r = 0.35f + 0.08f * (i % 10);
                    var to = portal.BaseCentre + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
                    var p = LootPickup.Spawn(_load[i], from, to);
                    p.Coffins = _coffins[i];
                    _thrown.Add(p);
                }
            }
            else if (!_early && Depot.Active != null)
            {
                for (int i = 0; i < _load.Count; i++) Depot.Active.Add(_load[i], _coffins[i]);
            }
            else PayAll();
            _load.Clear();
            _coffins.Clear();
        }

        void PayAll()
        {
            var portal = Portal.Active;
            if (portal != null)
                for (int i = 0; i < _load.Count; i++) portal.PayNow(_load[i].Def, _coffins[i], null);
        }

        void PruneThrown()
        {
            for (int i = _thrown.Count - 1; i >= 0; i--)
                if (_thrown[i] == null || !_thrown[i].IsFlying) _thrown.RemoveAt(i);
        }

        /// <summary>
        /// Clock-off: loot still in the air from a tip is paid, loot resting in the bin joins the load, and the load is
        /// paid at once or stocked at the depot (<see cref="CartRouting.ClockOff"/>); then the cart is back at its stop.
        /// </summary>
        public void SettleAtClockOff(bool productionYardOpen)
        {
            EnsureCore();
            var portal = Portal.Active;
            for (int i = 0; i < _thrown.Count; i++)
            {
                var p = _thrown[i];
                if (p == null || !p.IsFlying) continue;
                if (portal != null) portal.PayNow(p.Item.Def, p.Coffins, null);
                LootPickup.Release(p);
            }
            _thrown.Clear();
            if (stop != null && stop.Open)
            {
                var loose = LootPickup.Loose;
                for (int i = loose.Count - 1; i >= 0; i--)
                {
                    if (i >= loose.Count) continue;
                    var p = loose[i];
                    if (p == null || !p.IsCollectable || !stop.InBin(p.transform.position)) continue;
                    _load.Add(p.Item);
                    _coffins.Add(p.Coffins);
                    LootPickup.Release(p);
                }
            }
            var how = stop != null ? CartRouting.ClockOff(stop.Destination, productionYardOpen) : CartRouting.Settle.PayNow;
            if (how == CartRouting.Settle.ToDepot && Depot.Active != null)
                for (int i = 0; i < _load.Count; i++) Depot.Active.Add(_load[i], _coffins[i]);
            else PayAll();
            _load.Clear();
            _coffins.Clear();
            _core?.ResetToStop();
            EnsureCore(); // the Production Yard may have opened while it ran: the next night it takes the new track
            Pose();
            Glow(true);
        }

        void Pose()
        {
            if (_core == null || _track == null || _track.Count == 0) return;
            float d = _core.Position;
            var at = Outline.PointAt(_track, d);
            var dir = Outline.PointAt(_track, d + 0.4f) - Outline.PointAt(_track, d - 0.4f);
            dir.y = 0f;
            var rot = dir.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(dir) : transform.rotation;
            if (_core.State == CartState.Tipping) rot *= Quaternion.Euler(tipPitch, 0f, 0f);
            transform.SetPositionAndRotation(at, rot);
        }

        void Glow(bool force)
        {
            if (glowRenderers.Length == 0) return;
            float fill = stop != null && stop.Open ? Fill : -0.5f;
            if (!force && Mathf.Abs(fill - _shown) < 0.01f) return;
            _shown = fill;
            _block ??= new MaterialPropertyBlock();
            var c = fill < 0f ? lockedColour : Color.Lerp(emptyColour, fullColour, fill);
            _block.SetColor(BaseColorId, c);
            for (int i = 0; i < glowRenderers.Length; i++)
                if (glowRenderers[i] != null) glowRenderers[i].SetPropertyBlock(_block);
        }
    }
}
