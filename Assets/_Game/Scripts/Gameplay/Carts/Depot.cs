using System;
using System.Collections.Generic;
using GraveyardShift.Core.Night;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Progression;
using UnityEngine;

namespace GraveyardShift.Gameplay.Carts
{
    /// <summary>
    /// The production depot (piece 4, Task 10): where the depot carts tip once the Production Yard is open. Its stock
    /// survives dawn and the save; through the night it puts up to <see cref="PresentMax"/> pieces out on its pad (loose,
    /// <see cref="LootPickup.OnDepot"/>) for haulers to take to the stations, topping up as they are taken. At clock-off
    /// what is still on the pad goes back into stock.
    /// </summary>
    public sealed class Depot : MonoBehaviour
    {
        public const int PresentMax = 12;

        /// <summary>The scene's depot (none before the scene build adds one).</summary>
        public static Depot Active { get; private set; }

        [Tooltip("The pad's size (x across, z deep), in the depot's own frame.")]
        [SerializeField] Vector2 padSize = new(8f, 6f);
        [Tooltip("World XZ rect of the Production quarter: stations in it are served from the depot.")]
        [SerializeField] Rect quarter;

        struct Stocked { public LootDef def; public int coffins; }

        readonly List<Stocked> _stock = new();
        readonly LootPickup[] _slots = new LootPickup[PresentMax];
        readonly List<LootPickup> _presented = new();

        // A 4 x 3 grid on the pad's east part, in the depot's own frame (the carts tip at the west end).
        static readonly float[] SpotX = { -3.3f, -2.0f, -0.7f, 0.6f };
        static readonly float[] SpotZ = { -1.8f, 0f, 1.8f };
        /// <summary>The pad's top above the site (MapBuilder's pad is 0.12 thick).</summary>
        const float PadTop = 0.12f;

        /// <summary>Pieces in stock (not counting those out on the pad).</summary>
        public int Stock => _stock.Count;
        /// <summary>The pieces out on the pad now.</summary>
        public IReadOnlyList<LootPickup> Presented => _presented;
        public Rect Quarter => quarter;

        public void Configure(Vector2 pad, Rect productionQuarter)
        {
            padSize = pad;
            quarter = productionQuarter;
        }

        /// <summary>A world point in the Production quarter (its stations are served from here).</summary>
        public bool Serves(Vector3 p) => quarter.width > 0f && quarter.Contains(new Vector2(p.x, p.z));

        void OnEnable() => Active = this;
        void OnDisable() { if (Active == this) Active = null; }

        public void Add(LootItem item, int coffins = 1)
        {
            if (item.Def == null) return;
            _stock.Add(new Stocked { def = item.Def, coffins = coffins < 1 ? 1 : coffins });
        }

        Vector3 Spot(int i)
        {
            var local = new Vector3(SpotX[i % SpotX.Length], PadTop, SpotZ[i / SpotX.Length]);
            return transform.TransformPoint(local);
        }

        void Update()
        {
            var s = GameSession.Current;
            if (s == null || s.Clock == null) return;
            if (s.Clock.Phase != NightPhase.Running && s.Clock.Phase != NightPhase.Overtime) return;
            Prune();
            if (!CartStop.ProductionYardOpen) return;
            for (int i = 0; i < _slots.Length && _stock.Count > 0; i++)
            {
                if (_slots[i] != null) continue;
                var top = _stock[_stock.Count - 1];
                _stock.RemoveAt(_stock.Count - 1);
                var at = Spot(i);
                var p = LootPickup.Spawn(new LootItem(top.def), at, at); // from == to: lands on its spot, no nudge
                p.Coffins = top.coffins;
                p.OnDepot = true;
                _slots[i] = p;
                _presented.Add(p);
            }
        }

        /// <summary>Taken by a hauler (or otherwise gone from the pad): the slot is free again.</summary>
        void Prune()
        {
            for (int i = 0; i < _slots.Length; i++)
            {
                var p = _slots[i];
                if (ReferenceEquals(p, null)) continue;
                if (p == null || !p.OnDepot) { _slots[i] = null; _presented.Remove(p); }
            }
        }

        /// <summary>Clock-off: what is still out on the pad goes back into stock.</summary>
        public void EndNight()
        {
            for (int i = 0; i < _slots.Length; i++)
            {
                var p = _slots[i];
                _slots[i] = null;
                if (p == null || !p.OnDepot) continue;
                _stock.Add(new Stocked { def = p.Item.Def, coffins = p.Coffins });
                LootPickup.Release(p);
            }
            _presented.Clear();
        }

        /// <summary>For the save: each piece's loot name (with "#n" for a crate of n coffins), the pad's included.</summary>
        public List<string> Capture()
        {
            var list = new List<string>(_stock.Count + _presented.Count);
            for (int i = 0; i < _stock.Count; i++) list.Add(Key(_stock[i].def, _stock[i].coffins));
            for (int i = 0; i < _slots.Length; i++)
            {
                var p = _slots[i];
                if (p != null && p.OnDepot && p.Item.Def != null) list.Add(Key(p.Item.Def, p.Coffins));
            }
            return list;
        }

        static string Key(LootDef def, int coffins) => coffins > 1 ? def.name + "#" + coffins : def.name;

        /// <summary>From the save (a missing list is an empty depot); names that no longer resolve are dropped.</summary>
        public void Restore(IReadOnlyList<string> ids, Func<string, LootDef> resolve)
        {
            EndNight();
            _stock.Clear();
            if (ids == null || resolve == null) return;
            for (int i = 0; i < ids.Count; i++)
            {
                var key = ids[i];
                if (string.IsNullOrEmpty(key)) continue;
                int coffins = 1;
                int hash = key.LastIndexOf('#');
                if (hash > 0 && int.TryParse(key.Substring(hash + 1), out var n)) { coffins = n; key = key.Substring(0, hash); }
                var def = resolve(key);
                if (def != null) _stock.Add(new Stocked { def = def, coffins = coffins < 1 ? 1 : coffins });
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        internal static void ResetStatics() => Active = null;
    }
}
