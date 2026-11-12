using System;
using System.Collections.Generic;
using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Stats;
using GraveyardShift.Gameplay.Progression;
using UnityEngine;

namespace GraveyardShift.Gameplay
{
    /// <summary>
    /// Anything carrying loot that steps within PortalRadius gets emptied: remains into Power, grave goods
    /// into Metal and Wood (the portal takes everything).
    /// Also the night's light beacon — keep its realtime light; it's one of only two.
    /// </summary>
    public sealed class Portal : MonoBehaviour
    {
        /// <summary>(resources gained, item count, who deposited)</summary>
        public static event Action<ResourceSet, int, CarryStack> Deposited;

        [Tooltip("The deposit point is this transform (on the floor in front of the portal); the visual can sit elsewhere, e.g. in a wall.")]
        [SerializeField] Transform visual;
        [SerializeField] float spinSpeed = 45f;
        [Tooltip("Local axis the visual spins around. Up for a floor portal, forward for one set in a wall.")]
        [SerializeField] Vector3 spinAxis = Vector3.up;

        readonly List<LootItem> _buffer = new();
        float _punch;
        Vector3 _visualScale = Vector3.one;

        void Awake()
        {
            if (visual != null) _visualScale = visual.localScale;
        }

        void Update()
        {
            var s = GameSession.Current;
            if (s == null || s.Clock == null) return;

            if (s.Clock.Phase == NightPhase.Running || s.Clock.Phase == NightPhase.Overtime) DepositNearby(s);

            if (visual != null)
            {
                _punch = Mathf.MoveTowards(_punch, 0f, Time.deltaTime * 3f);
                visual.Rotate(spinAxis, spinSpeed * Time.deltaTime, Space.Self);
                visual.localScale = _visualScale * (1f + _punch * 0.12f);
            }
        }

        void DepositNearby(GameSession s)
        {
            float r = s.Stats.Get(StatId.PortalRadius);
            float r2 = r * r;
            var pos = transform.position;
            var carriers = CarryStack.All;
            for (int i = 0; i < carriers.Count; i++)
            {
                var c = carriers[i];
                if (c.Count == 0) continue;
                var d = c.transform.position - pos;
                d.y = 0f;
                if (d.sqrMagnitude > r2) continue;

                _buffer.Clear();
                int n = c.TakeAll(_buffer);
                var gained = default(ResourceSet);
                foreach (var item in _buffer) gained += LootValue.Evaluate(item, s.Stats);
                s.Wallet.Add(gained);
                _punch = 1f;
                Deposited?.Invoke(gained, n, c);
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Deposited = null;
    }
}
