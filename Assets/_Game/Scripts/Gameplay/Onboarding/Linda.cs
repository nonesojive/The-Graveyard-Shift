using GraveyardShift.Core.Onboarding;
using UnityEngine;

namespace GraveyardShift.Gameplay
{
    /// <summary>
    /// Linda Cryptkeeper-Hale, Onboarding Coordinator (intro/onboarding Task 8): presentation only. She turns to watch
    /// the player like the mailman (<see cref="Mailman"/>), stands holding her clipboard, talks while one of her lines
    /// types, flips a page of the clipboard when the Terms step starts, and waves goodbye before a teleport (a procedural
    /// pose on her right arm after the Animator: KayKit's raises retarget no higher than her shoulder). All of it
    /// is read from the director she stands under (<see cref="OnboardingDirector.Speaker"/>'s typing and
    /// <see cref="OnboardingDirector.Flow"/>'s step); the director calls <see cref="WaveGoodbye"/> on the copy of her it
    /// banishes. She is toggled with SetActive and copied with Instantiate, so nothing here is a singleton and every
    /// re-enable starts from her idle. Nothing allocates per frame (state hashes are cached; animator calls only on a
    /// change).
    /// </summary>
    public sealed class Linda : MonoBehaviour
    {
        /// <summary>The director banishes her copy this long after it starts waving, so the wave reads first.</summary>
        public const float WaveLead = 0.7f;
        /// <summary>Animator layers and states (built by <c>LindaSetup</c>).</summary>
        public const int BaseLayer = 0, GestureLayer = 1;
        public static readonly int IdleState = Animator.StringToHash("Idle");
        public static readonly int TalkState = Animator.StringToHash("Talk");
        public static readonly int FlipState = Animator.StringToHash("Flip");
        public static readonly int EmptyState = Animator.StringToHash("Empty");

        [Tooltip("The director she stands under (found among her parents when unset).")]
        [SerializeField] OnboardingDirector director;
        [Tooltip("Who she turns to watch (the player).")]
        [SerializeField] Transform watch;
        [SerializeField] Animator animator;
        [Tooltip("Where the speech bubble's tail points, above her feet (set by LindaSetup from her bun's top).")]
        [SerializeField, Min(0.5f)] float headHeight = 1.6f;
        [SerializeField] float turnSpeed = 240f;
        [Tooltip("Her right arm's bones, for the wave (set by LindaSetup).")]
        [SerializeField] Transform upperArm, lowerArm;
        [Tooltip("The clipboard's top page on its hinge (set by LindaSetup): flipped up and over on the Terms beat.")]
        [SerializeField] Transform pageHinge;

        /// <summary>The page flip: up and over and back down in this long, this far round its hinge.</summary>
        public const float FlipSeconds = 1.1f, FlipAngle = 165f;
        float _flipT = -1f;

        /// <summary>The wave: the arm swings up and out over this long, then the forearm waves at this rate.</summary>
        const float WaveRaiseSeconds = 0.22f, WaveRaise = 150f, WaveSwing = 30f, WaveRate = 13f;
        float _waveT = -1f;

        bool _talking, _leaving, _hasStep;
        OnboardingStep _step;

        public float HeadHeight => headHeight;
        public bool Talking => _talking;
        public bool Leaving => _leaving;
        public Animator Animator => animator;

        public void Watch(Transform target) => watch = target;

        void Awake()
        {
            if (director == null) director = GetComponentInParent<OnboardingDirector>(true);
            if (animator == null) animator = GetComponentInChildren<Animator>(true);
        }

        void OnEnable()
        {
            _waveT = -1f;
            _flipT = -1f;
            _leaving = false;
            if (pageHinge != null) pageHinge.localRotation = Quaternion.identity;
            // The Animator starts from its default state (Idle, gesture Empty) every time she is enabled.
            _talking = false;
            _hasStep = false;
        }

        /// <summary>On the copy of her the director banishes: a wave, then nothing else (no talk, no turning).</summary>
        public void WaveGoodbye()
        {
            _leaving = true;
            _talking = false;
            _waveT = 0f;
            if (animator == null || !animator.isActiveAndEnabled) return;
            // The wave is laid on after the Animator each frame; a culled Animator would not reset the arm under it.
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.CrossFadeInFixedTime(IdleState, 0.15f, BaseLayer);
            animator.CrossFadeInFixedTime(EmptyState, 0.1f, GestureLayer);
        }

        /// <summary>The Terms beat: her right hand reaches over the clipboard (Interact) and the top page flips over.</summary>
        public void Flip()
        {
            if (animator != null && animator.isActiveAndEnabled) animator.CrossFadeInFixedTime(FlipState, 0.12f, GestureLayer);
            _flipT = 0f;
        }

        void LateUpdate()
        {
            if (_flipT >= 0f)
            {
                _flipT += Time.deltaTime;
                PosePage(_flipT);
                if (_flipT >= FlipSeconds) _flipT = -1f;
            }
            if (_waveT < 0f) return;
            _waveT += Time.deltaTime;
            PoseWave(_waveT);
        }

        /// <summary>The page <paramref name="t"/> seconds into a flip: up off the board, over, and back down flat.</summary>
        public void PosePage(float t)
        {
            if (pageHinge == null) return;
            float k = Mathf.Clamp01(t / FlipSeconds);
            pageHinge.localRotation = Quaternion.Euler(-FlipAngle * Mathf.Sin(k * Mathf.PI), 0f, 0f);
        }

        /// <summary>The page's angle off the board now (0 flat), for tests.</summary>
        public float PageAngle => pageHinge == null ? 0f : Quaternion.Angle(Quaternion.identity, pageHinge.localRotation);

        /// <summary>
        /// Lays the wave over whatever the Animator wrote this frame, <paramref name="t"/> seconds in: the right upper arm
        /// swings up and out to the side (about her forward axis), then the forearm rocks side to side. Public for the
        /// review shots, which pose her in edit mode.
        /// </summary>
        public void PoseWave(float t)
        {
            if (upperArm == null || lowerArm == null) return;
            var axis = transform.forward;
            float up = Mathf.SmoothStep(0f, 1f, t / WaveRaiseSeconds);
            upperArm.rotation = Quaternion.AngleAxis(WaveRaise * up, axis) * upperArm.rotation;
            float swing = Mathf.Sin(Mathf.Max(0f, t - WaveRaiseSeconds) * WaveRate) * WaveSwing * up;
            lowerArm.rotation = Quaternion.AngleAxis(swing, axis) * lowerArm.rotation;
        }

        void Update()
        {
            if (_leaving) return;
            Turn(Time.deltaTime);
            if (director == null || !director.Active || animator == null) return;

            bool talk = director.Speaker is IOnboardingTypist typist && typist.Typing;
            if (talk != _talking)
            {
                _talking = talk;
                animator.CrossFadeInFixedTime(talk ? TalkState : IdleState, 0.25f, BaseLayer);
            }

            var step = director.Flow.Current;
            if (!_hasStep || step != _step)
            {
                _hasStep = true;
                _step = step;
                if (step == OnboardingStep.Terms) Flip();
            }
        }

        void Turn(float dt)
        {
            if (watch == null) return;
            var to = watch.position - transform.position;
            to.y = 0f;
            if (to.sqrMagnitude < 0.01f) return;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(to), turnSpeed * dt);
        }
    }
}
