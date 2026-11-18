using GraveyardShift.Core.Night;
using GraveyardShift.Core.Stats;
using UnityEngine;

namespace GraveyardShift.Gameplay.Player
{
    /// <summary>
    /// The player's action seam. Input, tests and debug tools all call these verbs; gameplay logic never
    /// reads input devices directly.
    /// Equip: bare hands (always), and once bought the digging tool (graves only), the axe (wood) and the
    /// pickaxe (metal). Work: hold on the target under the crosshair with a tool that can work on it.
    /// </summary>
    public sealed class PlayerVerbs : MonoBehaviour
    {
        [SerializeField] Camera cam;
        [SerializeField] float reach = 2.8f;
        [SerializeField] LayerMask workMask = ~0;

        /// <summary>The workable thing under the crosshair this frame (grave or breakable), or null.</summary>
        public IWorkTarget Target { get; private set; }
        public Equip Equipped { get; private set; } = Equip.Hands;
        /// <summary>True on frames the player is working something (drives the arm animation).</summary>
        public bool IsWorking { get; private set; }
        /// <summary>True when the target needs a different tool than the one in hand.</summary>
        public bool WrongTool => Target != null && !ToolRules.CanWork(Equipped, Target.Kind);

        int _lastToolTier, _lastAxeTier, _lastPickTier;

        static GameSession S => GameSession.Current;

        void Awake()
        {
            if (cam == null) cam = GetComponentInChildren<Camera>();
        }

        void Update()
        {
            // The first digging tool you buy goes straight into your hand.
            // So do the first axe and the first pickaxe.
            var stats = S != null ? S.Stats : null;
            int tier = stats != null ? stats.GetInt(StatId.ToolTier) : 0;
            int axe = stats != null ? stats.GetInt(StatId.AxeTier) : 0;
            int pick = stats != null ? stats.GetInt(StatId.PickTier) : 0;
            if (tier > 0 && _lastToolTier == 0 && Equipped == Equip.Hands) Equipped = Equip.Digger;
            if (axe > 0 && _lastAxeTier == 0) Equipped = Equip.Axe;
            if (pick > 0 && _lastPickTier == 0) Equipped = Equip.Pick;
            _lastToolTier = tier;
            _lastAxeTier = axe;
            _lastPickTier = pick;
            Target = FindTarget();
        }

        void LateUpdate() => IsWorking = false;

        public bool Has(Equip tool) => tool switch
        {
            Equip.Hands => true,
            Equip.Digger => S != null && S.Stats != null && S.Stats.GetInt(StatId.ToolTier) > 0,
            Equip.Axe => S != null && S.Stats != null && S.Stats.GetInt(StatId.AxeTier) > 0,
            Equip.Pick => S != null && S.Stats != null && S.Stats.GetInt(StatId.PickTier) > 0,
            _ => false,
        };

        public void Select(Equip tool)
        {
            if (Has(tool)) Equipped = tool;
        }

        /// <summary>Next / previous owned tool (mouse wheel).</summary>
        public void Cycle(int direction)
        {
            const int count = 4;
            int i = (int)Equipped;
            for (int step = 0; step < count; step++)
            {
                i = ((i + (direction >= 0 ? 1 : -1)) % count + count) % count;
                if (Has((Equip)i)) { Equipped = (Equip)i; return; }
            }
        }

        /// <summary>Work the target for <paramref name="seconds"/>. Returns true if it did anything.</summary>
        public bool Work(float seconds)
        {
            var s = S;
            if (s == null || !s.Clock.IsNight) return false;
            // Fresh raycast: last frame's target may have just broken (or the player moved).
            var target = Target = FindTarget();
            if (target == null || !target.IsWorkable || !ToolRules.CanWork(Equipped, target.Kind)) return false;
            target.ApplyWork(seconds, SpeedFor(Equipped, s.Stats));
            IsWorking = true;
            return true;
        }

        /// <summary>Kept for tests and older callers: digging is working a grave.</summary>
        public bool Dig(float seconds) => Work(seconds);

        public static float SpeedFor(Equip tool, StatSheet stats) => tool switch
        {
            Equip.Hands => stats.Get(StatId.HandSpeed),
            Equip.Digger => stats.Get(StatId.DigSpeed),
            Equip.Axe => stats.Get(StatId.AxeSpeed),
            Equip.Pick => stats.Get(StatId.PickSpeed),
            _ => 0f,
        };

        IWorkTarget FindTarget()
        {
            if (cam == null) return null;
            var ray = new Ray(cam.transform.position, cam.transform.forward);
            if (!Physics.Raycast(ray, out var hit, reach, workMask, QueryTriggerInteraction.Ignore)) return null;
            // A cross on a grave is its own target; anything else on a grave is the grave.
            var b = hit.collider.GetComponentInParent<Breakable>();
            if (b != null && b.IsWorkable) return b;
            var g = hit.collider.GetComponentInParent<Grave>();
            return g != null && g.IsDiggable ? g : null;
        }
    }
}
