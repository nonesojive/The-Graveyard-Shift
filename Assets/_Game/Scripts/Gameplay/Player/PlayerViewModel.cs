using GraveyardShift.Core.Stats;
using UnityEngine;

namespace GraveyardShift.Gameplay.Player
{
    /// <summary>
    /// First-person hands and props, after Can 'Em All (owner, 2026-11-23: "very close to that look and feel").
    /// <list type="bullet">
    /// <item>A gloved right hand (chunky mitten and sleeve, built by ViewModelSetup) holds the current tool low in the
    /// bottom-right corner: the garden spade, wooden or iron shovel (ToolTier), the axe or the pickaxe. Each tool keeps its
    /// own stroke, driven by <see cref="PlayerVerbs.StrokePhase"/>: it lifts a little, thunks down where the blow lands,
    /// bites for a moment and pulls back.</item>
    /// <item>Bare hands show nothing at rest. Each blow is a jab: a fist and sleeve pop in from the bottom corner, reach
    /// just past the crosshair on the blow, and pull back out of view, alternating right and left. Aimed at a grave the
    /// jab goes down into the dirt.</item>
    /// <item>The hands are drawn at a fixed <see cref="handsFov"/> whatever the player's field of view: the hands root is
    /// scaled across the view by tan(fov/2) / tan(handsFov/2), which projects them exactly as a camera at handsFov would.</item>
    /// <item>The lantern floats up in the top left on the Necromancer's magic (owner, 2026-11-18): a slow hover, drifting
    /// behind your moves and turns. It is not under the hands root, so it keeps its tuned place.</item>
    /// </list>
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
        [Tooltip("The hands root, scaled each frame so the hands look as they would at handsFov.")]
        [SerializeField] Transform hands;
        [Tooltip("Vertical field of view the hands are drawn at, whatever the player's FOV setting.")]
        [SerializeField] float handsFov = 60f;
        [Tooltip("The holding hand (glove, sleeve and the current tool); pivots at the shoulder for strokes.")]
        [SerializeField] Transform rightArm;
        [Tooltip("The lantern's float point.")]
        [SerializeField] Transform leftArm;
        [Tooltip("One per ToolTier: index 0 = bare hands (may be empty), 1 garden spade, 2 wooden shovel, 3 iron shovel.")]
        [SerializeField] GameObject[] tools = new GameObject[0];
        [Tooltip("Stroke per ToolTier (same indexing). Index 0 is unused since the jabs (2026-11-23).")]
        [SerializeField] DigMotion[] motions = new DigMotion[0];
        [Tooltip("The axe (one model for every AxeTier) and its chop.")]
        [SerializeField] GameObject axe;
        [SerializeField] DigMotion chop = new() { rate = 2.4f, offset = new Vector3(-0.08f, -0.22f, 0.2f), tilt = new Vector3(55f, 0f, 0f) };
        [Tooltip("The pickaxe (one model for every PickTier) and its swing.")]
        [SerializeField] GameObject pick;
        [SerializeField] DigMotion mine = new() { rate = 2.0f, offset = new Vector3(-0.06f, -0.24f, 0.24f), tilt = new Vector3(65f, 0f, 0f) };
        [Tooltip("How far the wind-up lifts, as a fraction of the stroke (the other way).")]
        [SerializeField] float windup = 0.45f;

        [Header("Bare-hand jabs")]
        [Tooltip("The jabbing fists, built at full reach. Hidden at rest.")]
        [SerializeField] Transform rightFist;
        [SerializeField] Transform leftFist;
        [Tooltip("Where a fist waits out of view, relative to its full reach (right side; the left mirrors x).")]
        [SerializeField] Vector3 jabRetract = new(0.16f, -0.34f, -0.3f);
        [Tooltip("Degrees the whole jab tips down when it goes into a grave.")]
        [SerializeField] float jabDownForGrave = 8f;
        [Tooltip("The fist rolls in as it lands (degrees).")]
        [SerializeField] float jabRoll = 18f;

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

        Camera _cam, _overlay;
        bool _overlaySearched;
        Vector3 _rightPos, _leftPos, _rightFistPos, _leftFistPos;
        Quaternion _rightRot, _leftRot, _rightFistRot, _leftFistRot;
        Vector3 _lastPos;
        Quaternion _lastRot;
        Vector2 _lag, _lanternLag;
        Vector3 _drift;
        float _walkPhase, _walkBlend, _hover, _pose, _jab, _jolt, _lastPhase = -1f;
        bool _leftJab = true, _rested; // the first stroke flips it: the right fist jabs first
        int _tier = -1;

        public int ShownTier => _tier;
        /// <summary>True while a bare-hand jab is on screen; <see cref="JabIsLeft"/> says which fist.</summary>
        public bool JabVisible => (rightFist != null && rightFist.gameObject.activeSelf) || (leftFist != null && leftFist.gameObject.activeSelf);
        public bool JabIsLeft => _leftJab;

        /// <summary>
        /// The model the first-person hand holds for a tool (the wooden shovel for the digger, then the first one there is),
        /// for the spectral tools to copy. Null for bare hands or a model that is not built.
        /// </summary>
        public GameObject ToolModel(Equip tool)
        {
            switch (tool)
            {
                case Equip.Axe: return axe;
                case Equip.Pick: return pick;
                case Equip.Digger:
                    if (tools == null) return null;
                    if (tools.Length > 1 && tools[1] != null) return tools[1];
                    for (int i = 0; i < tools.Length; i++) if (tools[i] != null) return tools[i];
                    return null;
                default: return null;
            }
        }

        void Awake() => CacheRest();

        void CacheRest()
        {
            if (_rested) return;
            _rested = true;
            if (verbs == null) verbs = GetComponentInParent<PlayerVerbs>();
            _cam = GetComponent<Camera>();
            if (_cam == null) _cam = GetComponentInParent<Camera>();
            if (rightArm != null) { _rightPos = rightArm.localPosition; _rightRot = rightArm.localRotation; }
            if (leftArm != null) { _leftPos = leftArm.localPosition; _leftRot = leftArm.localRotation; }
            if (rightFist != null) { _rightFistPos = rightFist.localPosition; _rightFistRot = rightFist.localRotation; }
            if (leftFist != null) { _leftFistPos = leftFist.localPosition; _leftFistRot = leftFist.localRotation; }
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

        /// <summary>
        /// How far out a bare-hand jab is: 0 out of view, 1 at full reach. The fist waits through the wind-up, shoots
        /// out to land on the blow, holds a beat and pulls back out of view (Can 'Em All's punch is on screen ~0.3 s).
        /// </summary>
        public static float JabReach(float phase)
        {
            if (phase < 0f) return 0f;
            const float start = StrokeTimer.WindupEnd - 0.05f, hit = StrokeTimer.Impact, hold = 0.68f, gone = 0.95f;
            if (phase < start) return 0f;
            if (phase < hit)
            {
                float t = (phase - start) / (hit - start);
                return 1f - (1f - t) * (1f - t) * (1f - t); // snaps out, eases into the hit
            }
            if (phase < hold) return 1f;
            float r = Mathf.Clamp01((phase - hold) / (gone - hold));
            return 1f - r * r * (3f - 2f * r);
        }

        /// <summary>Scale across the view that makes the hands look as at <paramref name="handsFov"/> under a camera at <paramref name="cameraFov"/>.</summary>
        public static float FovScale(float cameraFov, float handsFov) =>
            Mathf.Tan(cameraFov * 0.5f * Mathf.Deg2Rad) / Mathf.Tan(Mathf.Clamp(handsFov, 1f, 179f) * 0.5f * Mathf.Deg2Rad);

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            var s = GameSession.Current;
            var equipped = verbs != null ? verbs.Equipped : Equip.Hands;
            int owned = s != null && s.Stats != null ? s.Stats.GetInt(StatId.ToolTier) : 0;
            var kind = verbs != null && verbs.Target != null ? verbs.Target.Kind : WorkKind.Wood;

            // The stroke follows the verbs' phase exactly; when a stroke is cancelled it eases back to rest.
            float phase = verbs != null ? verbs.StrokePhase : -1f;
            // A new stroke (started, or carried on into the next): the other fist jabs.
            if (phase >= 0f && (_lastPhase < 0f || phase < _lastPhase)) _leftJab = !_leftJab;
            _lastPhase = phase;
            _pose = phase >= 0f ? StrokePose(phase, windup) : Mathf.MoveTowards(_pose, 0f, dt * 5f);
            _jab = phase >= 0f ? JabReach(phase) : Mathf.MoveTowards(_jab, 0f, dt * 6f);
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

            Apply(equipped, owned, kind, bob, lagRot, shudder);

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

        /// <summary>
        /// Poses the hands for one moment of a stroke without input, sway or lag (review captures; works in edit mode).
        /// <paramref name="stroke"/> counts strokes since the button went down: even strokes jab with the right fist.
        /// </summary>
        public void PreviewPose(Equip equipped, int toolTier, WorkKind kind, float phase, int stroke)
        {
            CacheRest();
            _pose = StrokePose(phase, windup);
            _jab = JabReach(phase);
            _leftJab = stroke % 2 == 1;
            Apply(equipped, toolTier, kind, Vector3.zero, Quaternion.identity, 0f);
        }

        void Apply(Equip equipped, int ownedTier, WorkKind kind, Vector3 bob, Quaternion lagRot, float shudder)
        {
            bool bare = equipped == Equip.Hands;
            if (hands != null && _cam != null)
            {
                float k = FovScale(_cam.fieldOfView, handsFov);
                hands.localScale = new Vector3(k, k, 1f);
                // The overlay camera that draws the view model over the world (no clipping into walls) sees what the
                // world camera sees, so the fixed-hands-FOV scale above holds.
                if (_overlay == null && !_overlaySearched) { _overlaySearched = true; var t = _cam.transform.Find("ViewModelCamera"); if (t != null) _overlay = t.GetComponent<Camera>(); }
                if (_overlay != null && _overlay.fieldOfView != _cam.fieldOfView) _overlay.fieldOfView = _cam.fieldOfView;
            }

            // The holding hand: shown with a tool, hidden with bare hands (the jabs take over).
            ShowTier(equipped == Equip.Digger ? ownedTier : 0);
            if (axe != null && axe.activeSelf != (equipped == Equip.Axe)) axe.SetActive(equipped == Equip.Axe);
            if (pick != null && pick.activeSelf != (equipped == Equip.Pick)) pick.SetActive(equipped == Equip.Pick);
            if (rightArm != null)
            {
                if (rightArm.gameObject.activeSelf == bare) rightArm.gameObject.SetActive(!bare);
                var m = motions.Length > 0 ? motions[Mathf.Clamp(_tier, 0, motions.Length - 1)] : default;
                if (equipped == Equip.Axe) m = chop;
                if (equipped == Equip.Pick) m = mine;
                rightArm.localPosition = _rightPos + m.offset * _pose + bob + Vector3.down * (0.006f * shudder);
                rightArm.localRotation = lagRot * _rightRot * Quaternion.Euler(m.tilt * _pose + new Vector3(0f, 0f, 2.2f * shudder));
            }

            // The jabs: one fist on screen at a time, only while it is out.
            bool out_ = bare && _jab > 0.001f;
            Jab(rightFist, out_ && !_leftJab, _rightFistPos, _rightFistRot, 1f, kind, bob, lagRot);
            Jab(leftFist, out_ && _leftJab, _leftFistPos, _leftFistRot, -1f, kind, bob, lagRot);
        }

        void Jab(Transform fist, bool show, Vector3 reachPos, Quaternion reachRot, float side, WorkKind kind, Vector3 bob, Quaternion lagRot)
        {
            if (fist == null) return;
            if (fist.gameObject.activeSelf != show) fist.gameObject.SetActive(show);
            if (!show) return;
            var retract = new Vector3(jabRetract.x * side, jabRetract.y, jabRetract.z);
            var down = Quaternion.Euler(kind == WorkKind.Grave ? jabDownForGrave : 0f, 0f, 0f);
            fist.localPosition = lagRot * down * (reachPos + retract * (1f - _jab)) + bob;
            fist.localRotation = lagRot * down * reachRot * Quaternion.Euler(0f, 0f, -side * jabRoll * (_jab - 1f));
        }
    }
}
