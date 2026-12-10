using GraveyardShift.Core.Night;
using GraveyardShift.Gameplay.Player;
using UnityEngine;

namespace GraveyardShift.Gameplay.Powers
{
    /// <summary>
    /// The Ossuary Garden's mana fountain (owner, 2026-12-10): while the night runs (overtime too), standing by it fills
    /// the player's mana. Nothing to press, no cooldown: the walk there is the cost.
    /// </summary>
    public sealed class ManaFountain : MonoBehaviour
    {
        [Tooltip("How near the fountain's middle the player must stand (m, flat): its rim is 6 m out.")]
        public float reach = 8.5f;
        [Tooltip("Seconds to fill an empty pool, however big it is (a placeholder until playtesting).")]
        public float secondsToFill = 5f;

        FirstPersonMotor _player;

        void Start() => _player = FindFirstObjectByType<FirstPersonMotor>();

        void Update()
        {
            var s = GameSession.Current;
            if (s == null || _player == null || s.Mana.Current >= s.Mana.Max) return;
            if (s.Clock.Phase != NightPhase.Running && s.Clock.Phase != NightPhase.Overtime) return;
            var d = _player.transform.position - transform.position;
            if (d.x * d.x + d.z * d.z > reach * reach) return;
            s.Mana.Tick(Time.deltaTime, s.Mana.Max / Mathf.Max(0.1f, secondsToFill));
        }
    }
}
