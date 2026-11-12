using UnityEngine;
using UnityEngine.AI;

namespace GraveyardShift.Gameplay.Minions
{
    /// <summary>
    /// Drives a skeleton minion's Animator from what the brain is doing. Presentation only: it reads
    /// the agent, the brain and the carry stack and never changes gameplay (apart from asking the
    /// brain to wait while the skeleton climbs out of the ground).
    /// Controller contract (built by the editor's MinionSetup): float Speed, bool Digging,
    /// trigger Awaken, and a layer named "Carry" whose weight follows whether anything is carried.
    /// </summary>
    [RequireComponent(typeof(MinionBrain))]
    public sealed class MinionAnimator : MonoBehaviour
    {
        static readonly int SpeedId = Animator.StringToHash("Speed");
        static readonly int DiggingId = Animator.StringToHash("Digging");
        static readonly int AwakenId = Animator.StringToHash("Awaken");

        [SerializeField] Animator animator;
        [Tooltip("Held tool (the shovel). Shown on diggers only.")]
        [SerializeField] GameObject digTool;
        [Tooltip("How long the rise-from-the-ground clip holds the minion in place.")]
        [SerializeField] float awakenSeconds = 1.6f;
        [SerializeField] float carryBlendSpeed = 6f;
        [SerializeField] float faceGraveTurnSpeed = 540f;

        MinionBrain _brain;
        NavMeshAgent _agent;
        CarryStack _carry;
        int _carryLayer = -1;
        float _carryWeight;

        void Awake()
        {
            _brain = GetComponent<MinionBrain>();
            _agent = GetComponent<NavMeshAgent>();
            _carry = GetComponent<CarryStack>();
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (animator != null)
            {
                animator.applyRootMotion = false; // the NavMeshAgent moves the minion
                _carryLayer = animator.GetLayerIndex("Carry");
            }
        }

        void OnEnable()
        {
            if (animator == null) return;
            animator.SetTrigger(AwakenId);
            _brain.HoldFor(awakenSeconds);
        }

        void Update()
        {
            if (digTool != null)
            {
                bool show = _brain.Role == MinionRole.Digger;
                if (digTool.activeSelf != show) digTool.SetActive(show);
            }
            if (animator == null) return;
            float speed = _agent != null && _agent.isOnNavMesh ? _agent.velocity.magnitude : 0f;
            animator.SetFloat(SpeedId, speed, 0.1f, Time.deltaTime);
            animator.SetBool(DiggingId, _brain.IsDigging);

            if (_carryLayer >= 0)
            {
                float target = _carry != null && _carry.Count > 0 ? 1f : 0f;
                _carryWeight = Mathf.MoveTowards(_carryWeight, target, carryBlendSpeed * Time.deltaTime);
                animator.SetLayerWeight(_carryLayer, _carryWeight);
            }

            // The agent stops short of the grave; turn to face it so the shovel lands on the mound.
            var grave = _brain.DigTarget;
            if (grave != null)
            {
                var to = grave.transform.position - transform.position;
                to.y = 0f;
                if (to.sqrMagnitude > 0.01f)
                    transform.rotation = Quaternion.RotateTowards(transform.rotation,
                        Quaternion.LookRotation(to), faceGraveTurnSpeed * Time.deltaTime);
            }
        }
    }
}
