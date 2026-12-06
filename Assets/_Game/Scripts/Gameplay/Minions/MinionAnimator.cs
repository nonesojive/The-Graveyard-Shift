using UnityEngine;
using UnityEngine.AI;

namespace GraveyardShift.Gameplay.Minions
{
    /// <summary>
    /// Drives a minion's Animator from what the brain is doing. Presentation only: it reads the agent, the
    /// brain and the carry stack and never changes gameplay (apart from asking the brain to wait while the
    /// minion climbs out of the ground).
    /// Controller contract (built by the editor's MinionSetup): float Speed, bools Digging / Chopping / Mining,
    /// trigger Awaken, and optionally a layer named "Carry" whose weight follows whether anything is carried, and a
    /// right-arm layer named "Hold" (float Tool: 0 shovel, 1 axe, 2 pick) weighted in while a tool shows and the
    /// minion is neither working nor rising, so the tool is held as KayKit's Tools clips hold it, not flat forward.
    /// Held tools: diggers the shovel, loggers the axe, miners the pickaxe, carpenters the hammer (on the shoulder
    /// like the axe, working the bench in the Chop state); an intern shows the one for the job it last went to;
    /// zombies hold nothing.
    /// </summary>
    [RequireComponent(typeof(MinionBrain))]
    public sealed class MinionAnimator : MonoBehaviour
    {
        static readonly int SpeedId = Animator.StringToHash("Speed");
        static readonly int DiggingId = Animator.StringToHash("Digging");
        static readonly int ChoppingId = Animator.StringToHash("Chopping");
        static readonly int MiningId = Animator.StringToHash("Mining");
        static readonly int AwakenId = Animator.StringToHash("Awaken");
        static readonly int ToolId = Animator.StringToHash("Tool");

        [SerializeField] Animator animator;
        [Tooltip("Held shovel (diggers, interns digging).")]
        [SerializeField] GameObject digTool;
        [Tooltip("Held axe (loggers, sawyers, interns chopping).")]
        [SerializeField] GameObject axeTool;
        [Tooltip("Held pickaxe (miners, interns mining).")]
        [SerializeField] GameObject pickTool;
        [Tooltip("Held hammer (carpenters, smiths, interns crafting). They work a station with the Chop state.")]
        [SerializeField] GameObject hammerTool;
        [Tooltip("How long the rise-from-the-ground clip holds the minion in place.")]
        [SerializeField] float awakenSeconds = 1.6f;
        [SerializeField] float carryBlendSpeed = 6f;
        [Tooltip("How fast the tool arm (the Hold layer) blends in and out, in weight per second.")]
        [SerializeField] float holdBlendSpeed = 6f;
        [SerializeField] float faceTargetTurnSpeed = 540f;

        MinionBrain _brain;
        NavMeshAgent _agent;
        CarryStack _carry;
        int _carryLayer = -1, _holdLayer = -1;
        float _carryWeight, _holdWeight, _risingLeft;
        bool _hasChop, _hasMine, _hasTool;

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
                _holdLayer = animator.GetLayerIndex("Hold");
                foreach (var p in animator.parameters)
                {
                    if (p.nameHash == ChoppingId) _hasChop = true;
                    if (p.nameHash == MiningId) _hasMine = true;
                    if (p.nameHash == ToolId) _hasTool = true;
                }
            }
        }

        void OnEnable()
        {
            if (animator == null) return;
            animator.SetTrigger(AwakenId);
            _brain.HoldFor(awakenSeconds);
            _risingLeft = awakenSeconds; // the tool arm waits until it has climbed out
            _holdWeight = 0f;
            if (_holdLayer >= 0) animator.SetLayerWeight(_holdLayer, 0f);
        }

        /// <summary>The kind of work this minion's tool is for right now (null = empty hands).</summary>
        WorkKind? HeldFor() => _brain.Role switch
        {
            MinionRole.Digger => WorkKind.Grave,
            MinionRole.Logger => WorkKind.Wood,
            MinionRole.Miner => WorkKind.Metal,
            MinionRole.Carpenter or MinionRole.Smith => WorkKind.Craft, // the hammer
            MinionRole.Sawyer => WorkKind.Wood,                        // the axe stands in for a saw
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
            Show(hammerTool, held == WorkKind.Craft);
            if (animator == null) return;

            float speed = _agent != null && _agent.isOnNavMesh ? _agent.velocity.magnitude : 0f;
            animator.SetFloat(SpeedId, speed, 0.1f, Time.deltaTime);
            var target = _brain.WorkTarget;
            var kind = target != null ? target.Kind : (WorkKind?)null;
            // An old controller without the chop / mine states falls back to digging for everything. Carpenters
            // hammer at the bench with the Chop state (no clip of their own).
            bool chop = (kind == WorkKind.Wood || kind == WorkKind.Craft) && _hasChop, mine = kind == WorkKind.Metal && _hasMine;
            animator.SetBool(DiggingId, kind != null && !chop && !mine);
            if (_hasChop) animator.SetBool(ChoppingId, chop);
            if (_hasMine) animator.SetBool(MiningId, mine);

            // The tool arm: holds the tool (at the side or on the shoulder) while walking or standing; the work
            // clips and the rise own the arm themselves.
            if (_holdLayer >= 0)
            {
                if (_risingLeft > 0f) _risingLeft -= Time.deltaTime;
                bool holding = held != null && kind == null && _risingLeft <= 0f;
                if (_hasTool && held != null)
                    animator.SetFloat(ToolId, held == WorkKind.Wood || held == WorkKind.Craft ? 1f : held == WorkKind.Metal ? 2f : 0f);
                _holdWeight = Mathf.MoveTowards(_holdWeight, holding ? 1f : 0f, holdBlendSpeed * Time.deltaTime);
                animator.SetLayerWeight(_holdLayer, _holdWeight);
            }

            if (_carryLayer >= 0)
            {
                float w = _carry != null && _carry.Count > 0 ? 1f : 0f;
                _carryWeight = Mathf.MoveTowards(_carryWeight, w, carryBlendSpeed * Time.deltaTime);
                animator.SetLayerWeight(_carryLayer, _carryWeight);
            }

            // The agent stops short of the target; turn to face it so the tool lands on it.
            if (target != null && target.transform != null)
            {
                // The bench's pivot is its pad: face the bench itself.
                var at = target is Stations.Station station && station.IsWorked ? station.WorkPoint : target.transform.position;
                var to = at - transform.position;
                to.y = 0f;
                if (to.sqrMagnitude > 0.01f)
                    transform.rotation = Quaternion.RotateTowards(transform.rotation,
                        Quaternion.LookRotation(to), faceTargetTurnSpeed * Time.deltaTime);
            }
        }
    }
}
