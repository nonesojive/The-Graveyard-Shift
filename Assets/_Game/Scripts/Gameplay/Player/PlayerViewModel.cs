using GraveyardShift.Core.Stats;
using UnityEngine;

namespace GraveyardShift.Gameplay.Player
{
    /// <summary>
    /// First-person props. The right hand holds the current tool (bare hands, garden spade, wooden shovel, iron
    /// shovel from ToolTier; the axe; the pickaxe) and swings it one stroke at a time, driven by
    /// <see cref="PlayerVerbs.StrokePhase"/> (owner, 2026-11-18): it lifts a little, thunks down hard where the blow
    /// lands, bites for a moment and pulls back. The lantern floats up in the top left of the view on the
    /// Necromancer's magic (owner, 2026-11-18): a slow hover, drifting behind your moves and turns.
    /// Presentation only: reads PlayerVerbs, the ToolTier stat and how the camera moved. Built by ViewModelSetup.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public sealed class PlayerViewModel : MonoBehaviour
    {
        [System.Serializable]
        public struct DigMotion
        {
            [Tooltip("Unused since strokes (kept for old data): PlayerVerbs sets the pace.")] public float rate;
            [Tooltip("Hand offset at the bottom of a stroke (camera space). The wind-up goes a little the other way.")] public Vector3 offset;
            [Tooltip("Hand rotation at the bottom of a stroke (degrees).")] public Vector3 tilt;
        }

        [SerializeField] PlayerVerbs verbs;
        [SerializeField] Transform rightArm;
        [Tooltip("The lantern's float point.")]
        [SerializeField] Transform leftArm;
        [Tooltip("One per ToolTier: index 0 = bare hands (may be empty), 1 garden spade, 2 wooden shovel, 3 iron shovel.")]
        [SerializeField] GameObject[] tools = new GameObject[0];
        [Tooltip("Stroke per ToolTier (same indexing). Hands scoop; tools stab.")]
        [SerializeField] DigMotion[] motions = new DigMotion[0];
        [Tooltip("The axe (one model for every AxeTier) and its chop.")]
        [SerializeField] GameObject axe;
        [SerializeField] DigMotion chop = new() { rate = 2.4f, offset = new Vector3(-0.08f, -0.22f, 0.2f), tilt = new Vector3(55f, 0f, 0f) };
        [Tooltip("The pickaxe (one model for every PickTier) and its swing.")]
        [SerializeField] GameObject pick;
        [SerializeField] DigMotion mine = new() { rate = 2.0f, offset = new Vector3(-0.06f, -0.24f, 0.24f), tilt = new Vector3(65f, 0f, 0f) };
        [Tooltip("Bare-hands punch, for breaking wood.")]
        [SerializeField] DigMotion punch = new() { rate = 3.4f, offset = new Vector3(-0.12f, 0.12f, 0.32f), tilt = new Vector3(-10f, 0f, 0f) };
        [Tooltip("How far the wind-up lifts, as a fraction of the stroke (the other way).")]
        [SerializeField] float windup = 0.45f;

        [Header("Walk sway")]
        [SerializeField] float swayRate = 7f;
        [SerializeField] float swayAmount = 0.022f;

        [Header("Turn lag")]
        [Tooltip("The held tool trails turns a little (degrees per degree/second), so it feels held rather than glued to the lens.")]
        [SerializeField] float turnLag = 0.012f;
        [SerializeField] float maxLag = 4f;
        [SerializeField] float lagReturn = 10f;

        [Header("Floating lantern")]
        [SerializeField] float hoverHeight = 0.018f;
        [SerializeField] float hoverRate = 1.7f;
        [Tooltip("How far it drifts behind your movement (metres per m/s), and how quickly it catches up.")]
        [SerializeField] float driftFromMove = 0.012f;
        [SerializeField] float driftCatchUp = 4f;
        [Tooltip("The lantern trails turns more than the tool does.")]
        [SerializeField] float lanternTurnLag = 0.03f;

        Vector3 _rightPos, _leftPos;
        Quaternion _rightRot, _leftRot;
        Vector3 _lastPos;
        Quaternion _lastRot;
        Vector2 _lag, _lanternLag;
        Vector3 _drift;
        float _walkPhase, _walkBlend, _hover, _pose, _jolt;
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

        void OnEnable() { if (verbs != null) verbs.Struck += OnStruck; }
        void OnDisable() { if (verbs != null) verbs.Struck -= OnStruck; }
        void OnStruck(IWorkTarget target, Vector3 point, WorkKind kind) => _jolt = 1f;

        void ShowTier(int tier)
        {
            tier = Mathf.Clamp(tier, 0, Mathf.Max(0, tools.Length - 1));
            if (tier == _tier) return;
            _tier = tier;
            for (int i = 0; i < tools.Length; i++)
                if (tools[i] != null) tools[i].SetActive(i == tier);
        }

        /// <summary>
        /// The hand's pose through one stroke: 0 at rest, 1 at the bottom of the blow, negative while wound up.
        /// Lift (ease out), slam (ease in, fast), bite (hold), pull back (smooth).
        /// </summary>
        public static float StrokePose(float phase, float windup)
        {
            if (phase < 0f) return 0f;
            const float lift = StrokeTimer.WindupEnd, hit = StrokeTimer.Impact, bite = 0.7f;
            if (phase < lift)
            {
                float t = phase / lift;
                return -windup * (1f - (1f - t) * (1f - t));
            }
            if (phase < hit)
            {
                float t = (phase - lift) / (hit - lift);
                return Mathf.Lerp(-windup, 1f, t * t * t);
            }
            if (phase < bite) return 1f;
            float r = Mathf.Clamp01((phase - bite) / (1f - bite));
            return 1f - r * r * (3f - 2f * r);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            var s = GameSession.Current;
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

            // The stroke follows the verbs' phase exactly; when a stroke is cancelled it eases back to rest.
            float phase = verbs != null ? verbs.StrokePhase : -1f;
            float pose = StrokePose(phase, windup);
            _pose = phase >= 0f ? pose : Mathf.MoveTowards(_pose, 0f, dt * 5f);
            // The blow's shudder: a quick, dying wobble once it bites.
            _jolt = Mathf.MoveTowards(_jolt, 0f, dt * 6f);
            float shudder = _jolt * _jolt * Mathf.Sin(Time.time * 70f);

            var moved = transform.position - _lastPos;
            _lastPos = transform.position;
            var flat = moved;
            flat.y = 0f;
            float speed = flat.magnitude / dt;
            _walkBlend = Mathf.MoveTowards(_walkBlend, Mathf.Clamp01(speed / 4f), dt * 4f);
            _walkPhase += dt * swayRate * Mathf.Max(0.2f, _walkBlend);
            // The "View sway" comfort setting: off holds the props still against walking and turning (bob, turn lag, lantern drift).
            float sway = GameSettings.ViewSway ? 1f : 0f;
            var bob = new Vector3(Mathf.Cos(_walkPhase) * 0.5f, Mathf.Abs(Mathf.Sin(_walkPhase)), 0f) * (swayAmount * _walkBlend * sway);

            // Turn lag: rotate the held props against the turn rate, easing back when the turn stops.
            var delta = Quaternion.Inverse(_lastRot) * transform.rotation;
            _lastRot = transform.rotation;
            delta.ToAngleAxis(out float angle, out var axis);
            if (angle > 180f) angle -= 360f;
            var rate = float.IsFinite(axis.x) ? axis * (angle / dt) : Vector3.zero; // degrees per second, camera axes
            var target = new Vector2(Mathf.Clamp(-rate.x * turnLag, -maxLag, maxLag), Mathf.Clamp(-rate.y * turnLag, -maxLag, maxLag));
            float ease = 1f - Mathf.Exp(-lagReturn * dt);
            _lag = Vector2.Lerp(_lag, target, ease);
            var lagRot = Quaternion.Euler(_lag.x * sway, _lag.y * sway, 0f);

            if (rightArm != null)
            {
                rightArm.localPosition = _rightPos + m.offset * _pose + bob + Vector3.down * (0.006f * shudder);
                rightArm.localRotation = lagRot * _rightRot * Quaternion.Euler(m.tilt * _pose + new Vector3(0f, 0f, 2.2f * shudder));
            }

            if (leftArm != null)
            {
                // The lantern hovers on its own: a slow bob and sway, drifting behind movement and turns.
                _hover += dt * hoverRate;
                var hover = new Vector3(Mathf.Sin(_hover * 0.53f) * 0.4f, Mathf.Sin(_hover), Mathf.Sin(_hover * 0.31f) * 0.3f) * hoverHeight;
                var localMove = transform.InverseTransformDirection(moved / dt);
                var driftTarget = Vector3.ClampMagnitude(-localMove * driftFromMove, 0.06f);
                _drift = Vector3.Lerp(_drift, driftTarget, 1f - Mathf.Exp(-driftCatchUp * dt));
                var lanternTarget = new Vector2(Mathf.Clamp(-rate.x * lanternTurnLag, -9f, 9f), Mathf.Clamp(-rate.y * lanternTurnLag, -9f, 9f));
                _lanternLag = Vector2.Lerp(_lanternLag, lanternTarget, 1f - Mathf.Exp(-5f * dt));
                // Turning drags it sideways a little across the view as well as tipping it.
                var turnDrag = new Vector3(_lanternLag.y * 0.006f, -_lanternLag.x * 0.004f, 0f) * sway;
                leftArm.localPosition = _leftPos + hover + _drift * sway + turnDrag;
                leftArm.localRotation = _leftRot * Quaternion.Euler(_lanternLag.x * 0.8f * sway + Mathf.Sin(_hover * 0.7f) * 3f,
                    _hover * 12f % 360f, -_lanternLag.y * 1.2f * sway + Mathf.Sin(_hover * 0.9f) * 4f);
            }
        }
    }
}
