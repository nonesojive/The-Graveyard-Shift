using UnityEngine;
using UnityEngine.AI;

namespace GraveyardShift.Gameplay.Minions
{
    /// <summary>
    /// Drives a minion's Animator from what the brain is doing. Presentation only: it reads the agent, the
    /// brain and the carry stack and never changes gameplay (apart from asking the brain to wait while the
    /// minion climbs out of the ground).
    /// Controller contract (built by the editor's MinionSetup): float Speed, bools Digging / Chopping / Mining,
    /// trigger Awaken, and optionally a layer named "Carry" whose weight follows whether anything is carried.
    /// Held tools: diggers the shovel, loggers the axe, miners the pickaxe; an intern shows the one for the job
    /// it last went to; zombies hold nothing.
    /// </summary>
    [RequireComponent(typeof(MinionBrain))]
    public sealed class MinionAnimator : MonoBehaviour
    {
        static readonly int SpeedId = Animator.StringToHash("Speed");
        static readonly int DiggingId = Animator.StringToHash("Digging");
        static readonly int ChoppingId = Animator.StringToHash("Chopping");
        static readonly int MiningId = Animator.StringToHash("Mining");
        static readonly int AwakenId = Animator.StringToHash("Awaken");

        [SerializeField] Animator animator;
        [Tooltip("Held shovel (diggers, interns digging).")]
        [SerializeField] GameObject digTool;
        [Tooltip("Held axe (loggers, interns chopping).")]
        [SerializeField] GameObject axeTool;
        [Tooltip("Held pickaxe (miners, interns mining).")]
        [SerializeField] GameObject pickTool;
        [Tooltip("How long the rise-from-the-ground clip holds the minion in place.")]
        [SerializeField] float awakenSeconds = 1.6f;
        [SerializeField] float carryBlendSpeed = 6f;
        [SerializeField] float faceTargetTurnSpeed = 540f;

        MinionBrain _brain;
        NavMeshAgent _agent;
        CarryStack _carry;
        int _carryLayer = -1;
        float _carryWeight;
        bool _hasChop, _hasMine;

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
                foreach (var p in animator.parameters)
                {
                    if (p.nameHash == ChoppingId) _hasChop = true;
                    if (p.nameHash == MiningId) _hasMine = true;
                }
            }
        }

        void OnEnable()
        {
            if (animator == null) return;
            animator.SetTrigger(AwakenId);
            _brain.HoldFor(awakenSeconds);
        }

        /// <summary>The kind of work this minion's tool is for right now (null = empty hands).</summary>
        WorkKind? HeldFor() => _brain.Role switch
        {
            MinionRole.Digger => WorkKind.Grave,
            MinionRole.Logger => WorkKind.Wood,
            MinionRole.Miner => WorkKind.Metal,
            MinionRole.Intern => _brain.Job ?? WorkKind.Grave,
            _ => null,
        };

        static void Show(GameObject go, bool on)
        {
            if (go != null && go.activeSelf != on) go.SetActive(on);
        }

        void Update()
        {
            var held = HeldFor();
            Show(digTool, held == WorkKind.Grave);
            Show(axeTool, held == WorkKind.Wood);
            Show(pickTool, held == WorkKind.Metal);
            if (animator == null) return;

            float speed = _agent != null && _agent.isOnNavMesh ? _agent.velocity.magnitude : 0f;
            animator.SetFloat(SpeedId, speed, 0.1f, Time.deltaTime);
            var target = _brain.WorkTarget;
            var kind = target != null ? target.Kind : (WorkKind?)null;
            // An old controller without the chop / mine states falls back to digging for everything.
            bool chop = kind == WorkKind.Wood && _hasChop, mine = kind == WorkKind.Metal && _hasMine;
            animator.SetBool(DiggingId, kind != null && !chop && !mine);
            if (_hasChop) animator.SetBool(ChoppingId, chop);
            if (_hasMine) animator.SetBool(MiningId, mine);

            if (_carryLayer >= 0)
            {
                float w = _carry != null && _carry.Count > 0 ? 1f : 0f;
                _carryWeight = Mathf.MoveTowards(_carryWeight, w, carryBlendSpeed * Time.deltaTime);
                animator.SetLayerWeight(_carryLayer, _carryWeight);
            }

            // The agent stops short of the target; turn to face it so the tool lands on it.
            if (target != null && target.transform != null)
            {
                var to = target.transform.position - transform.position;
                to.y = 0f;
                if (to.sqrMagnitude > 0.01f)
                    transform.rotation = Quaternion.RotateTowards(transform.rotation,
                        Quaternion.LookRotation(to), faceTargetTurnSpeed * Time.deltaTime);
            }
        }
    }
}
