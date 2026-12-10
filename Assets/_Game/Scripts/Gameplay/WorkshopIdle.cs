using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace GraveyardShift.Gameplay
{
    /// <summary>
    /// Life for the workshop's standing characters (playtest 2026-11-22, owner: "Gary and the Minion in the workshop feel
    /// completely lifeless, they should move around a bit"). Purely cosmetic: an idle loop, a gesture now and then, an
    /// optional walk between a few stops (each with a point to face), and an optional slow turn toward a nearby player.
    /// Clips play through a small PlayableGraph on the character's own Animator (Humanoid KayKit clips retarget onto
    /// Gary and the skeleton), so no controller asset is needed; <c>CryptWorkshop</c> wires the clips and stops when
    /// it builds the scene. Its own xorshift seeded from the object's name picks the timings (no <c>UnityEngine.Random</c>,
    /// nothing from the run's RNG streams). Scaled time, so the Esc menu freezes it. Nothing allocates per frame.
    /// </summary>
    public sealed class WorkshopIdle : MonoBehaviour
    {
        [SerializeField] Animator animator;
        [SerializeField] AnimationClip idle;
        [Tooltip("Played once now and then, from idle (and at each stop).")]
        [SerializeField] AnimationClip[] gestures;
        [Tooltip("In-place walk cycle; with no walk or fewer than two stops it stays where it stands.")]
        [SerializeField] AnimationClip walk;
        [Tooltip("Positions it walks between, in its parent's space (y is ignored: it keeps its height).")]
        [SerializeField] Vector3[] stops;
        [Tooltip("For each stop, the point (parent space) it faces once there.")]
        [SerializeField] Vector3[] faceAt;
        [SerializeField] float walkSpeed = 0.85f;
        [Tooltip("Seconds between gestures (each wait is this +/- 40%).")]
        [SerializeField] float gestureEvery = 7f;
        [Tooltip("How many idle-and-gesture rounds it spends at a stop before walking on.")]
        [SerializeField] int roundsPerStop = 2;
        [Tooltip("At most this many degrees it turns from its rest facing toward the player in the workshop (0 = never).")]
        [SerializeField] float lookAtPlayer;
        [SerializeField] float lookRange = 7f;

        const float Blend = 0.25f, TurnSpeed = 140f, LookTurnSpeed = 45f, ArriveDistance = 0.04f;

        enum Mode { Idle, Gesture, Walk }

        PlayableGraph _graph;
        AnimationMixerPlayable _mixer;
        AnimationClipPlayable[] _clips;    // 0 idle, 1 walk (if any), then the gestures
        int _gestureBase;
        Mode _mode;
        int _gesture = -1, _stop, _rounds;
        float _wait, _clipTime, _idleTime, _walkTime;
        float _restYaw, _lookYaw, _strideSpeed;
        bool _turning;
        uint _rng;
        Transform _player;

        public bool IsWalking => _mode == Mode.Walk;
        /// <summary>True while it turns on the spot (it steps through the turn instead of spinning like a statue).</summary>
        public bool IsTurning => _turning;
        /// <summary>Metres a second it moves while walking: the walk clip's own pace when the clip carries one, so the feet don't slide.</summary>
        public float StrideSpeed => _strideSpeed;

        /// <summary>The stop it is at or walking to, and where a stop is in the world (tests).</summary>
        public int CurrentStop => _stop;
        public Vector3 StopPoint(int i) => stops != null && i >= 0 && i < stops.Length ? Local(stops[i]) : transform.position;
        public int StopCount => stops?.Length ?? 0;

        /// <summary>Starts the walk to the next stop now (tests).</summary>
        public void WalkNow()
        {
            if (!Walks) return;
            _rounds = 0;
            _stop = (_stop + 1) % stops.Length;
            _mode = Mode.Walk;
        }
        public bool IsGesturing => _mode == Mode.Gesture;
        public bool HasGraph => _graph.IsValid();

        /// <summary>Wires the character (the scene builder, edit mode).</summary>
        public void Configure(Animator anim, AnimationClip idleClip, AnimationClip[] gestureClips, AnimationClip walkClip,
            Vector3[] stopPoints, Vector3[] facePoints, float lookDegrees, float gestureSeconds)
        {
            animator = anim;
            idle = idleClip;
            gestures = gestureClips;
            walk = walkClip;
            stops = stopPoints;
            faceAt = facePoints;
            lookAtPlayer = lookDegrees;
            gestureEvery = gestureSeconds;
        }

        bool Walks => walk != null && stops != null && stops.Length >= 2;

        /// <summary>A stop or face point (parent space) in world space.</summary>
        Vector3 Local(Vector3 p) => transform.parent != null ? transform.parent.TransformPoint(p) : p;

        void OnEnable()
        {
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (animator == null || idle == null) return;
            animator.applyRootMotion = false;
            // Playtest 2026-11-23 (third look: "legs do not move at all"): the KayKit prefabs carry an Animator Controller,
            // and while one is assigned its idle state drives the body and this graph's walk never reached the legs; the
            // character slid along on its idle. This graph is the only thing animating a workshop character.
            animator.runtimeAnimatorController = null;
            // A culled Animator ignores the graph's output; these are two characters in one room, so always animate.
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.enabled = true;
            int n = 1 + 1 + (gestures?.Length ?? 0);
            _graph = PlayableGraph.Create(name + ".WorkshopIdle"); // loc-ok: telemetry label or code identifier, not player text
            _graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            _mixer = AnimationMixerPlayable.Create(_graph, n);
            _clips = new AnimationClipPlayable[n];
            _clips[0] = AnimationClipPlayable.Create(_graph, idle);
            _clips[1] = AnimationClipPlayable.Create(_graph, walk != null ? walk : idle);
            _gestureBase = 2;
            for (int i = 0; i < (gestures?.Length ?? 0); i++)
                _clips[_gestureBase + i] = AnimationClipPlayable.Create(_graph, gestures[i] != null ? gestures[i] : idle);
            for (int i = 0; i < n; i++)
            {
                _clips[i].SetApplyFootIK(false);
                _clips[i].Pause(); // time is set by hand each frame (loops wrap, gestures play once)
                _graph.Connect(_clips[i], 0, _mixer, i);
                _mixer.SetInputWeight(i, i == 0 ? 1f : 0f);
            }
            var output = AnimationPlayableOutput.Create(_graph, "Workshop", animator); // loc-ok: telemetry label or code identifier, not player text
            output.SetSourcePlayable(_mixer);
            _graph.Play();

            _rng = (uint)name.GetHashCode() | 1u;
            _restYaw = transform.eulerAngles.y;
            _lookYaw = 0f;
            _mode = Mode.Idle;
            _stop = 0;
            _rounds = 0;
            _wait = NextWait() * 0.5f;
            if (Walks) _restYaw = FaceYaw(0, _restYaw);
            // Playtest 2026-11-23 ("they just slide/glide around"): move at the walk's own pace. A humanoid clip's
            // average speed is in body units, so it is scaled by the character's size; an in-place clip (no root
            // motion) keeps the tuned walkSpeed.
            _strideSpeed = walkSpeed;
            if (walk != null && walk.averageSpeed.magnitude > 0.05f)
                _strideSpeed = Mathf.Clamp(walk.averageSpeed.magnitude * animator.humanScale * animator.transform.lossyScale.y, 0.3f, 1.6f);
            else if (walk != null)
            {
                // An in-place walk (the KayKit clips carry no root motion): measure it. The playtest of 2026-11-23 still
                // saw a glide: the skeleton's shuffle steps ~0.2 m while it moved 0.85 m/s. So sample the clip once and
                // walk at the feet's own pace: one cycle covers two steps, each as long as the foot's fore-aft swing.
                float stride = MeasureStride();
                if (stride > 0.02f) _strideSpeed = Mathf.Clamp(2f * stride / Mathf.Max(0.1f, walk.length), 0.12f, 1.6f);
            }
        }

        /// <summary>
        /// The walk clip's step length (metres): how far the left foot swings fore and aft of the body over one cycle,
        /// sampled through the graph at 16 points, then the graph is put back to idle. 0 if the rig has no foot.
        /// </summary>
        float MeasureStride()
        {
            var foot = animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.LeftFoot) : null;
            if (foot == null) return 0f;
            for (int i = 0; i < _clips.Length; i++) _mixer.SetInputWeight(i, i == 1 ? 1f : 0f);
            float min = float.MaxValue, max = float.MinValue;
            const int samples = 16;
            for (int s = 0; s < samples; s++)
            {
                _clips[1].SetTime(walk.length * s / samples);
                _graph.Evaluate(0f);
                float z = transform.InverseTransformPoint(foot.position).z;
                min = Mathf.Min(min, z);
                max = Mathf.Max(max, z);
            }
            for (int i = 0; i < _clips.Length; i++) _mixer.SetInputWeight(i, i == 0 ? 1f : 0f);
            _clips[1].SetTime(0);
            _graph.Evaluate(0f);
            return max > min ? max - min : 0f;
        }

        void OnDisable()
        {
            if (_graph.IsValid()) _graph.Destroy();
        }

        void Start()
        {
            var motor = FindAnyObjectByType<Player.FirstPersonMotor>();
            if (motor != null) _player = motor.transform;
        }

        float Next01()
        {
            _rng ^= _rng << 13; _rng ^= _rng >> 17; _rng ^= _rng << 5;
            return (_rng & 0xFFFFFF) / (float)0x1000000;
        }

        float NextWait() => gestureEvery * (0.6f + 0.8f * Next01());

        float FaceYaw(int stop, float fallback)
        {
            if (faceAt == null || stop >= faceAt.Length) return fallback;
            var d = Local(faceAt[stop]) - Local(stops[stop]);
            d.y = 0f;
            return d.sqrMagnitude < 1e-4f ? fallback : Quaternion.LookRotation(d).eulerAngles.y;
        }

        void Update()
        {
            if (!_graph.IsValid()) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            switch (_mode)
            {
                case Mode.Idle:
                    _wait -= dt;
                    if (_wait <= 0f)
                    {
                        _rounds++;
                        if (Walks && _rounds > roundsPerStop) { _rounds = 0; _stop = (_stop + 1) % stops.Length; _mode = Mode.Walk; }
                        else if (gestures != null && gestures.Length > 0)
                        {
                            _gesture = (int)(Next01() * gestures.Length) % gestures.Length;
                            _clipTime = 0f;
                            _mode = Mode.Gesture;
                        }
                        else _wait = NextWait();
                    }
                    break;
                case Mode.Gesture:
                    _clipTime += dt;
                    float len = gestures[_gesture] != null ? gestures[_gesture].length : 0f;
                    if (_clipTime >= len - Blend) { _mode = Mode.Idle; _wait = NextWait(); }
                    break;
                case Mode.Walk:
                    WalkTowards(Local(stops[_stop]), dt);
                    break;
            }

            // Weights: ease toward the current clip.
            float k = Mathf.Clamp01(dt / Blend);
            bool stepping = _mode == Mode.Walk || (_turning && _mode == Mode.Idle && walk != null);
            int want = stepping ? 1 : _mode == Mode.Gesture ? _gestureBase + _gesture : 0;
            for (int i = 0; i < _clips.Length; i++)
                _mixer.SetInputWeight(i, Mathf.MoveTowards(_mixer.GetInputWeight(i), i == want ? 1f : 0f, k));

            _idleTime += dt;
            if (stepping) _walkTime += dt;
            _clips[0].SetTime(Mathf.Repeat(_idleTime, Mathf.Max(0.01f, idle.length)));
            if (walk != null) _clips[1].SetTime(Mathf.Repeat(_walkTime, Mathf.Max(0.01f, walk.length)));
            if (_gesture >= 0 && gestures[_gesture] != null)
                _clips[_gestureBase + _gesture].SetTime(Mathf.Min(_clipTime, gestures[_gesture].length));

            if (_mode != Mode.Walk) TurnToRest(dt);
            _graph.Evaluate(dt);
        }

        void WalkTowards(Vector3 target, float dt)
        {
            var pos = transform.position;
            var to = target - pos;
            to.y = 0f;
            float dist = to.magnitude;
            if (dist <= ArriveDistance)
            {
                _restYaw = FaceYaw(_stop, transform.eulerAngles.y);
                _lookYaw = 0f;
                _mode = Mode.Idle;
                _wait = NextWait() * 0.5f;
                return;
            }
            var dir = to / dist;
            float yaw = Quaternion.LookRotation(dir).eulerAngles.y;
            float now = Mathf.MoveTowardsAngle(transform.eulerAngles.y, yaw, TurnSpeed * dt);
            transform.rotation = Quaternion.Euler(0f, now, 0f);
            // Turn first, then walk: no moonwalking sideways.
            if (Mathf.Abs(Mathf.DeltaAngle(now, yaw)) < 30f)
                transform.position = pos + dir * Mathf.Min(dist, _strideSpeed * dt);
        }

        void TurnToRest(float dt)
        {
            float target = 0f;
            if (lookAtPlayer > 0f && _player != null && _player.position.y < NightController.BreakroomBelowY)
            {
                var d = _player.position - transform.position;
                d.y = 0f;
                if (d.sqrMagnitude < lookRange * lookRange && d.sqrMagnitude > 0.01f)
                    target = Mathf.Clamp(Mathf.DeltaAngle(_restYaw, Quaternion.LookRotation(d).eulerAngles.y), -lookAtPlayer, lookAtPlayer);
            }
            _lookYaw = Mathf.MoveTowards(_lookYaw, target, LookTurnSpeed * dt);
            float want = _restYaw + _lookYaw;
            float now = Mathf.MoveTowardsAngle(transform.eulerAngles.y, want, TurnSpeed * dt);
            transform.rotation = Quaternion.Euler(0f, now, 0f);
            // A big turn (arriving at a stop, facing the player) steps on the spot; a small drift doesn't.
            float left = Mathf.Abs(Mathf.DeltaAngle(now, want));
            _turning = _turning ? left > 2f : left > 12f;
        }
    }
}
