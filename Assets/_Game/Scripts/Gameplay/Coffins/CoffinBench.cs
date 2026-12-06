using GraveyardShift.Core.Orders;
using GraveyardShift.Core.Stats;
using GraveyardShift.Gameplay.Stations;
using UnityEngine;

namespace GraveyardShift.Gameplay.Coffins
{
    /// <summary>
    /// The Coffin Bench in the yard (Coffin Contract; on the station system since piece 3): a worked
    /// <see cref="Station"/> taking Planks and Nails (4 of each a craft). Everything shared is the station's: the
    /// intake (the table, the stretch of pad in front of the bench), capture and the refused-piece <c>Holds</c>, the
    /// claims and work spots, <c>CraftSpeed</c> applied once inside <c>ApplyWork</c>, the overtime rule (the table
    /// takes input only with Lumber Stockpile), dawn, the status and needs lines. The sawdust is the station's smoke
    /// (it runs while someone works), the puff per crate its burst. This keeps what is the bench's alone: the
    /// <see cref="Active"/> handle, the coffins taking shape on the bench and the stock piles, and the crate that holds
    /// <c>CoffinsPerCraft</c> coffins. No lights.
    /// </summary>
    public sealed class CoffinBench : Station
    {
        /// <summary>The bench in the scene (there is one).</summary>
        public static CoffinBench Active { get; private set; }

        [Tooltip("Per spot: the coffin taking shape on the bench, shown while that spot's craft is under way.")]
        [SerializeField] Transform[] workPieces;
        [Tooltip("The stock on the bench: one object per plank, then one per nail bundle's worth (a quarter of the nails' capacity each).")]
        [SerializeField] GameObject[] stockPlanks;
        [SerializeField] GameObject[] stockNails;

        // The look last shown (so the stock and work pieces are only touched when something changes).
        int _shownPlanks = -1, _shownNails = -1;
        readonly int[] _shownPiece = { -1, -1, -1, -1 };

        /// <summary>The farthest a crate lands from <see cref="Station.OutputPoint"/> (the drop's spread).</summary>
        public const float MaxCrateSpread = MaxOutputSpread;

        /// <summary>The middle of the table (where input is set down).</summary>
        public Vector3 TableCentre => IntakeCentre;
        public float TableRadius => IntakeRadius;

        /// <summary>Planks (units) the table still takes now (0 unbuilt or not accepting). Bench Supply routes by these.</summary>
        public int PlankRoom => RoomFor(MaterialKind.Planks);
        /// <summary>Nails (units) the table still takes now.</summary>
        public int NailRoom => RoomFor(MaterialKind.Nails);

        protected override void OnEnable()
        {
            base.OnEnable();
            Active = this;
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            if (Active == this) Active = null;
        }

        protected override void Update()
        {
            base.Update();
            if (Built && Core != null) RefreshLook();
        }

        /// <summary>The crate holds the coffins one craft makes now (CoffinsPerCraft, at least 1).</summary>
        protected override void OnOutput(LootPickup p)
        {
            var s = GameSession.Current;
            p.Coffins = s != null && s.Stats != null ? Mathf.Max(1, s.Stats.GetInt(StatId.CoffinsPerCraft)) : 1;
        }

        /// <summary>The stock on the bench and each spot's coffin taking shape, touched only when something changes.</summary>
        void RefreshLook()
        {
            int planks = Core.Units(Core.InputFor(MaterialKind.Planks));
            int nails = Core.Units(Core.InputFor(MaterialKind.Nails));
            if (_shownPlanks != planks)
            {
                _shownPlanks = planks;
                ShowFirst(stockPlanks, planks);
            }
            if (_shownNails != nails)
            {
                _shownNails = nails;
                ShowFirst(stockNails, (nails + 3) / 4);
            }
            if (workPieces == null) return;
            for (int i = 0; i < workPieces.Length && i < _shownPiece.Length; i++)
            {
                var piece = workPieces[i];
                if (piece == null) continue;
                float p = i < Core.Slots ? Core.SlotProgress(i) : 0f;
                bool under = i < Core.Slots && Core.CanWork(i) && p > 0f;
                // Twenty steps from a few boards to the whole coffin.
                int step = under ? 1 + Mathf.FloorToInt(p * 20f) : 0;
                if (step == _shownPiece[i]) continue;
                _shownPiece[i] = step;
                piece.gameObject.SetActive(step > 0);
                if (step > 0) piece.localScale = new Vector3(1f, Mathf.Lerp(0.2f, 1f, step / 21f), 1f);
            }
        }

        static void ShowFirst(GameObject[] items, int n)
        {
            if (items == null) return;
            for (int i = 0; i < items.Length; i++)
                if (items[i] != null && items[i].activeSelf != (i < n)) items[i].SetActive(i < n);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        internal static new void ResetStatics() => Active = null;
    }
}
