using GraveyardShift.Core.Stats;
using UnityEngine;

namespace GraveyardShift.Gameplay.Player
{
    /// <summary>
    /// First-person arms: the right hand holds the current digging tool (bare hands, garden spade, wooden
    /// shovel, iron shovel, from the ToolTier stat) and digs with it; the left hand carries the lantern.
    /// Presentation only: reads what PlayerVerbs has equipped and whether it is working, the ToolTier stat and
    /// the motor's movement. Bare hands punch wood and scoop graves.
    /// Runs after input (which calls Work in Update) and before PlayerVerbs clears IsWorking in LateUpdate.
    /// Built by the editor's ViewModelSetup.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public sealed class PlayerViewModel : MonoBehaviour
    {
        [System.Serializable]
        public struct DigMotion
        {
            [Tooltip("Strokes per second while digging.")] public float rate;
            [Tooltip("Arm offset at the bottom of a stroke (camera space).")] public Vector3 offset;
            [Tooltip("Arm rotation at the bottom of a stroke (degrees).")] public Vector3 tilt;
        }

        [SerializeField] PlayerVerbs verbs;
        [SerializeField] Transform rightArm;
        [SerializeField] Transform leftArm;
        [Tooltip("One per ToolTier: index 0 = bare hands (may be empty), 1 garden spade, 2 wooden shovel, 3 iron shovel.")]
        [SerializeField] GameObject[] tools = new GameObject[0];
        [Tooltip("Dig stroke per ToolTier (same indexing). Hands scoop; tools stab.")]
        [SerializeField] DigMotion[] motions = new DigMotion[0];
        [Tooltip("The axe (one model for every AxeTier) and its chop.")]
        [SerializeField] GameObject axe;
        [SerializeField] DigMotion chop = new() { rate = 2.4f, offset = new Vector3(-0.08f, -0.22f, 0.2f), tilt = new Vector3(55f, 0f, 0f) };
        [Tooltip("The pickaxe (one model for every PickTier) and its swing.")]
        [SerializeField] GameObject pick;
        [SerializeField] DigMotion mine = new() { rate = 2.0f, offset = new Vector3(-0.06f, -0.24f, 0.24f), tilt = new Vector3(65f, 0f, 0f) };
        [Tooltip("Bare-hands punch, for breaking wood.")]
        [SerializeField] DigMotion punch = new() { rate = 3.4f, offset = new Vector3(-0.12f, 0.12f, 0.32f), tilt = new Vector3(-10f, 0f, 0f) };

        [Header("Walk sway")]
        [SerializeField] float swayRate = 7f;
        [SerializeField] float swayAmount = 0.022f;

        [Header("Turn lag")]
        [Tooltip("The held props trail turns a little (degrees per degree/second), so they feel held rather than glued to the lens.")]
        [SerializeField] float turnLag = 0.012f;
        [SerializeField] float maxLag = 4f;
        [SerializeField] float lagReturn = 10f;

        Vector3 _rightPos, _leftPos;
        Quaternion _rightRot, _leftRot;
        Vector3 _lastPos;
        Quaternion _lastRot;
        Vector2 _lag;
        float _stabPhase, _stabBlend, _walkPhase, _walkBlend;
        int _tier = -1;

        public int ShownTier => _tier;

        void Awake()
        {
            if (verbs == null) verbs = GetComponentInParent<PlayerVerbs>();
            if (rightArm != null) { _rightPos = rightArm.localPosition; _rightRot = rightArm.localRotation; }
            if (leftArm != null) { _leftPos = leftArm.localPosition; _leftRot = leftArm.localRotation; }
            _lastPos = transform.position;
            _lastRot = transform.rotation;
            ShowTier(0);
        }

        void ShowTier(int tier)
        {
            tier = Mathf.Clamp(tier, 0, Mathf.Max(0, tools.Length - 1));
            if (tier == _tier) return;
            _tier = tier;
            for (int i = 0; i < tools.Length; i++)
                if (tools[i] != null) tools[i].SetActive(i == tier);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            var s = GameSession.Current;
            // What's in hand: bare hands show tier 0; the digging tool shows the tier you own.
            var equipped = verbs != null ? verbs.Equipped : Equip.Hands;
            bool hands = equipped == Equip.Hands;
            int owned = s != null && s.Stats != null ? s.Stats.GetInt(StatId.ToolTier) : 0;
            ShowTier(equipped == Equip.Digger ? owned : 0);
            if (axe != null && axe.activeSelf != (equipped == Equip.Axe)) axe.SetActive(equipped == Equip.Axe);
            if (pick != null && pick.activeSelf != (equipped == Equip.Pick)) pick.SetActive(equipped == Equip.Pick);

            var m = motions.Length > 0 ? motions[Mathf.Clamp(_tier, 0, motions.Length - 1)] : default;
            if (equipped == Equip.Axe) m = chop;
            if (equipped == Equip.Pick) m = mine;
            if (hands && verbs != null && verbs.Target != null && verbs.Target.Kind != WorkKind.Grave) m = punch;
            bool digging = verbs != null && verbs.IsWorking;
            _stabBlend = Mathf.MoveTowards(_stabBlend, digging ? 1f : 0f, dt * 8f);
            if (digging) _stabPhase += dt * Mathf.Max(0.1f, m.rate);
            // 0 → 1 → 0 each stroke: a quick drive in and a slower pull back.
            float stroke = _stabBlend * Mathf.Pow(Mathf.Abs(Mathf.Sin(_stabPhase * Mathf.PI)), 0.6f);

            var moved = transform.position - _lastPos;
            _lastPos = transform.position;
            moved.y = 0f;
            float speed = moved.magnitude / dt;
            _walkBlend = Mathf.MoveTowards(_walkBlend, Mathf.Clamp01(speed / 4f), dt * 4f);
            _walkPhase += dt * swayRate * Mathf.Max(0.2f, _walkBlend);
            var bob = new Vector3(Mathf.Cos(_walkPhase) * 0.5f, Mathf.Abs(Mathf.Sin(_walkPhase)), 0f) * (swayAmount * _walkBlend);

            // Turn lag: rotate the held props against the turn rate, easing back when the turn stops.
            var delta = Quaternion.Inverse(_lastRot) * transform.rotation;
            _lastRot = transform.rotation;
            delta.ToAngleAxis(out float angle, out var axis);
            if (angle > 180f) angle -= 360f;
            var rate = float.IsFinite(axis.x) ? axis * (angle / dt) : Vector3.zero; // degrees per second, camera axes
            var target = new Vector2(Mathf.Clamp(-rate.x * turnLag, -maxLag, maxLag), Mathf.Clamp(-rate.y * turnLag, -maxLag, maxLag));
            _lag = Vector2.Lerp(_lag, target, 1f - Mathf.Exp(-lagReturn * dt));
            var lagRot = Quaternion.Euler(_lag.x, _lag.y, 0f);

            if (rightArm != null)
            {
                rightArm.localPosition = _rightPos + m.offset * stroke + bob;
                rightArm.localRotation = lagRot * _rightRot * Quaternion.Euler(m.tilt * stroke);
            }
            if (leftArm != null)
            {
                leftArm.localPosition = _leftPos + bob * 1.3f;
                leftArm.localRotation = lagRot * _leftRot * Quaternion.Euler(0f, 0f, Mathf.Sin(_walkPhase) * 6f * _walkBlend);
            }
        }
    }
}
