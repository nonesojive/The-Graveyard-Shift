using GraveyardShift.Core.Stats;
using UnityEngine;

namespace GraveyardShift.Gameplay.Player
{
    /// <summary>
    /// First-person arms: the right hand holds the current digging tool (bare hands, garden spade, wooden
    /// shovel, iron shovel, from the ToolTier stat) and digs with it; the left hand carries the lantern.
    /// Presentation only: reads PlayerVerbs.IsDigging, the ToolTier stat and the motor's movement.
    /// Runs after input (which calls Dig in Update) and before PlayerVerbs clears IsDigging in LateUpdate.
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

        [Header("Walk sway")]
        [SerializeField] float swayRate = 7f;
        [SerializeField] float swayAmount = 0.018f;

        Vector3 _rightPos, _leftPos;
        Quaternion _rightRot, _leftRot;
        Vector3 _lastPos;
        float _stabPhase, _stabBlend, _walkPhase, _walkBlend;
        int _tier = -1;

        public int ShownTier => _tier;

        void Awake()
        {
            if (verbs == null) verbs = GetComponentInParent<PlayerVerbs>();
            if (rightArm != null) { _rightPos = rightArm.localPosition; _rightRot = rightArm.localRotation; }
            if (leftArm != null) { _leftPos = leftArm.localPosition; _leftRot = leftArm.localRotation; }
            _lastPos = transform.position;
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
            if (s != null && s.Stats != null) ShowTier(s.Stats.GetInt(StatId.ToolTier));

            var m = motions.Length > 0 ? motions[Mathf.Clamp(_tier, 0, motions.Length - 1)] : default;
            bool digging = verbs != null && verbs.IsDigging;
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

            if (rightArm != null)
            {
                rightArm.localPosition = _rightPos + m.offset * stroke + bob;
                rightArm.localRotation = _rightRot * Quaternion.Euler(m.tilt * stroke);
            }
            if (leftArm != null)
            {
                leftArm.localPosition = _leftPos + bob * 1.3f;
                leftArm.localRotation = _leftRot * Quaternion.Euler(0f, 0f, Mathf.Sin(_walkPhase) * 4f * _walkBlend);
            }
        }
    }
}
