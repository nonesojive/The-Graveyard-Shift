using System.Collections.Generic;
using GraveyardShift.Core.Night;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Districts;
using UnityEngine;

namespace GraveyardShift.Gameplay.Carts
{
    /// <summary>
    /// A ghost-cart stop (piece 4, Task 10): where its cart waits, the bin loot is set into, the districts it serves, where
    /// its loads go and the track it runs. It is open while any district it serves is open on the <see cref="DistrictMap"/>
    /// (it follows <see cref="DistrictMap.Changed"/>); a locked stop's track is drawn in the dark rail material. A Depot
    /// stop runs its early branch to the east drop until the Production Yard opens. Built by the scene build (MapBuilder).
    /// </summary>
    public sealed class CartStop : MonoBehaviour
    {
        static readonly List<CartStop> s_all = new();
        /// <summary>Every stop in the scene, in layout order.</summary>
        public static IReadOnlyList<CartStop> All => s_all;
        /// <summary>The Production Yard is open: depot stops run to the depot (else to the east drop, paid at once).</summary>
        public static bool ProductionYardOpen { get; private set; }

        public const float DefaultBinRadius = 1.2f;
        public const string ProductionYardId = "ProductionYard";

        [SerializeField] string id;
        [SerializeField] CartDestination destination;
        [SerializeField] List<string> serves = new();
        [Tooltip("World polyline: [0] is the stop (the bin), the last point is where the cart tips.")]
        [SerializeField] List<Vector3> track = new();
        [Tooltip("Depot stops only: the branch to the east drop, run until the Production Yard opens.")]
        [SerializeField] List<Vector3> earlyTrack = new();
        [SerializeField, Min(0.3f)] float binRadius = DefaultBinRadius;
        [SerializeField] GhostCart cart;
        [Tooltip("The rail renderers of this stop's track (a renderer shared with another stop is listed by both).")]
        [SerializeField] List<Renderer> rails = new();
        [SerializeField] Material openRailMaterial;
        [SerializeField] Material lockedRailMaterial;

        DistrictMap _map;

        public string Id => id;
        public CartDestination Destination => destination;
        public IReadOnlyList<string> Serves => serves;
        /// <summary>Any district it serves is open.</summary>
        public bool Open { get; private set; }
        public GhostCart Cart => cart;
        public IReadOnlyList<Renderer> Rails => rails;
        public Material LockedRailMaterial => lockedRailMaterial;
        public Material OpenRailMaterial => openRailMaterial;

        /// <summary>The bin's middle: on the ground where the cart waits.</summary>
        public Vector3 BinCentre => track.Count > 0 ? track[0] : transform.position;
        public float BinRadius => binRadius;

        /// <summary>The track the cart runs now: a Depot stop's early branch until the Production Yard opens.</summary>
        public List<Vector3> ActiveTrack => RunsEarly ? earlyTrack : track;
        public List<Vector3> Track => track;
        public List<Vector3> EarlyTrack => earlyTrack;
        bool RunsEarly => destination == CartDestination.Depot && !ProductionYardOpen && earlyTrack.Count >= 2;

        /// <summary>What it carries is paid when it tips (the portal's base, or the east drop): for the order it is as good as on a head.</summary>
        public bool PaysOnTip => destination == CartDestination.Portal || RunsEarly;

        /// <summary>Where the cart tips: its track's end (a Depot stop's east drop before the Production Yard opens).</summary>
        public Vector3 TipPoint
        {
            get
            {
                var t = ActiveTrack;
                return t.Count > 0 ? t[t.Count - 1] : transform.position;
            }
        }

        /// <summary>Open, the night running (or in overtime) and its cart waiting at the stop.</summary>
        public bool Accepting
        {
            get
            {
                if (!Open || cart == null || cart.Core == null || cart.Core.State != Core.Carts.CartState.Waiting) return false;
                var s = GameSession.Current;
                return s != null && s.Clock != null && (s.Clock.Phase == NightPhase.Running || s.Clock.Phase == NightPhase.Overtime);
            }
        }

        /// <summary>A point within this open stop's bin (flat distance): loot resting there is the cart's.</summary>
        public bool InBin(Vector3 p)
        {
            if (!Open) return false;
            var c = BinCentre;
            float dx = p.x - c.x, dz = p.z - c.z;
            return dx * dx + dz * dz <= binRadius * binRadius;
        }

        /// <summary>A point within any open stop's bin (carriers and walk-past collect leave it there; landings are not nudged off it).</summary>
        public static bool InAnyBin(Vector3 p)
        {
            for (int i = 0; i < s_all.Count; i++)
                if (s_all[i] != null && s_all[i].InBin(p)) return true;
            return false;
        }

        /// <summary>The scene build: what this stop is.</summary>
        public void Configure(string stopId, CartDestination dest, IEnumerable<string> served, IEnumerable<Vector3> fullTrack,
            IEnumerable<Vector3> early, GhostCart ghost, IEnumerable<Renderer> railRenderers, Material openRail, Material lockedRail)
        {
            id = stopId;
            destination = dest;
            serves = new List<string>(served);
            track = new List<Vector3>(fullTrack);
            earlyTrack = early != null ? new List<Vector3>(early) : new List<Vector3>();
            cart = ghost;
            rails = new List<Renderer>(railRenderers);
            openRailMaterial = openRail;
            lockedRailMaterial = lockedRail;
        }

        void OnEnable()
        {
            s_all.Add(this);
            if (_map == null) _map = FindFirstObjectByType<DistrictMap>();
            if (_map != null) _map.Changed += RefreshAll;
            RefreshAll();
        }

        void OnDisable()
        {
            s_all.Remove(this);
            if (_map != null) _map.Changed -= RefreshAll;
        }

        /// <summary>
        /// Every stop's open state from the map (on a change only), and its rails: each rail renderer is drawn open when
        /// any stop it belongs to is open, else in the dark locked copy.
        /// </summary>
        public static void RefreshAll()
        {
            DistrictMap map = null;
            for (int i = 0; i < s_all.Count && map == null; i++) if (s_all[i] != null) map = s_all[i]._map;
            ProductionYardOpen = map != null && IsOpen(map, ProductionYardId);
            for (int i = 0; i < s_all.Count; i++)
            {
                var st = s_all[i];
                if (st == null) continue;
                bool open = false;
                if (map != null)
                    for (int k = 0; k < st.serves.Count && !open; k++) open = IsOpen(map, st.serves[k]);
                st.Open = open;
            }
            for (int i = 0; i < s_all.Count; i++)
                if (s_all[i] != null) s_all[i].PaintRails(false);
            for (int i = 0; i < s_all.Count; i++)
                if (s_all[i] != null && s_all[i].Open) s_all[i].PaintRails(true);
        }

        void PaintRails(bool open)
        {
            var mat = open ? openRailMaterial : lockedRailMaterial;
            if (mat == null) return;
            for (int i = 0; i < rails.Count; i++)
                if (rails[i] != null && rails[i].sharedMaterial != mat) rails[i].sharedMaterial = mat;
        }

        static bool IsOpen(DistrictMap map, string districtId)
        {
            var layout = map.Layout;
            var placements = map.Placements;
            for (int i = 0; i < placements.Count; i++)
            {
                var p = placements[i];
                if (p == null) continue;
                string pid = layout != null && p.layoutIndex >= 0 && p.layoutIndex < layout.districts.Count
                    ? layout.districts[p.layoutIndex].id
                    : (p.def != null ? p.def.name.Replace("District_", "") : null);
                if (pid == districtId) return map.IsUnlocked(i);
            }
            return false;
        }

        /// <summary>
        /// Clock-off (<see cref="NightController.EndNight"/>, right after the portal's flush): every cart's load (and loot
        /// resting in its bin) is paid at once or stocked at the depot (<see cref="Core.Carts.CartRouting.ClockOff"/>), every
        /// cart goes back to its stop, then the depot takes back what it was showing.
        /// </summary>
        public static void SettleAll()
        {
            for (int i = 0; i < s_all.Count; i++)
                if (s_all[i] != null && s_all[i].cart != null) s_all[i].cart.SettleAtClockOff(ProductionYardOpen);
            if (Depot.Active != null) Depot.Active.EndNight();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        internal static void ResetStatics()
        {
            s_all.Clear();
            ProductionYardOpen = false;
        }
    }
}
