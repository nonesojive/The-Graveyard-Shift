using GraveyardShift.Core.Night;
using GraveyardShift.Core.Stats;
using UnityEngine;

namespace GraveyardShift.Gameplay.Player
{
    /// <summary>
    /// The player's action seam. Input, tests and debug tools all call these verbs —
    /// gameplay logic never reads input devices directly.
    /// </summary>
    public sealed class PlayerVerbs : MonoBehaviour
    {
        [SerializeField] Camera cam;
        [SerializeField] float reach = 2.8f;
        [SerializeField] LayerMask digMask = ~0;

        /// <summary>The grave under the crosshair this frame (null if none / not diggable).</summary>
        public Grave Target { get; private set; }
        public bool IsDigging { get; private set; }

        void Awake()
        {
            if (cam == null) cam = GetComponentInChildren<Camera>();
        }

        void Update()
        {
            Target = FindTarget();
        }

        void LateUpdate() => IsDigging = false;

        /// <summary>Dig the targeted grave for <paramref name="seconds"/>. Returns true if it dug anything.</summary>
        public bool Dig(float seconds)
        {
            var s = GameSession.Current;
            if (s == null || s.Clock.Phase != NightPhase.Running) return false;
            var target = Target != null ? Target : FindTarget();
            if (target == null) return false;
            target.ApplyDig(seconds, s.Stats.Get(StatId.DigSpeed));
            IsDigging = true;
            return true;
        }

        Grave FindTarget()
        {
            if (cam == null) return null;
            var ray = new Ray(cam.transform.position, cam.transform.forward);
            if (!Physics.Raycast(ray, out var hit, reach, digMask, QueryTriggerInteraction.Ignore)) return null;
            var g = hit.collider.GetComponentInParent<Grave>();
            return g != null && g.IsDiggable ? g : null;
        }
    }
}
