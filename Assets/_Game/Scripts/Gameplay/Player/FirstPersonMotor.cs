using GraveyardShift.Core.Stats;
using UnityEngine;

namespace GraveyardShift.Gameplay.Player
{
    /// <summary>
    /// CharacterController first-person movement. Input never lives here — callers use the
    /// verbs <see cref="SetMoveInput"/>, <see cref="Look"/>, <see cref="Jump"/>, <see cref="Teleport"/>.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class FirstPersonMotor : MonoBehaviour
    {
        [SerializeField] Transform cameraPivot;
        [SerializeField] Camera cam;

        [Header("Movement")]
        [SerializeField] float fallbackMoveSpeed = 4.5f;
        [SerializeField] float sprintMultiplier = 1.6f;
        [SerializeField] float acceleration = 12f;
        [SerializeField] float jumpHeight = 0.9f;
        [SerializeField] float gravity = -20f;

        [Header("Look")]
        [Tooltip("Turn per unit of mouse delta at sensitivity 1. 0.1 was far too slow on 150% display scaling, where Unity reports smaller deltas.")]
        [SerializeField] float degreesPerPixel = 0.25f;
        [SerializeField] float pitchLimit = 85f;

        CharacterController _cc;
        Vector3 _planarVelocity;
        float _verticalVelocity;
        float _pitch;
        float _kick, _kickVelocity;
        Vector2 _moveInput;
        bool _sprint;
        bool _jumpQueued;

        PlayerVerbs _verbs; // owns the stamina (same GameObject), cached
        float _flyVertical;

        /// <summary>Fly speed (m/s) for <see cref="Flying"/>; Sprint multiplies it by <see cref="FlySprintMultiplier"/>.</summary>
        public const float FlySpeed = 10f, FlySprintMultiplier = 3.5f;

        /// <summary>
        /// Noclip flight (the map survey build, GS_SURVEY): no gravity, no collision (the CharacterController is off),
        /// move along the camera's look, <see cref="SetFlyVertical"/> straight up or down. No stamina is spent.
        /// </summary>
        public bool Flying
        {
            get => _flying;
            set
            {
                if (_flying == value) return;
                _flying = value;
                if (_cc != null) _cc.enabled = !value;
                _planarVelocity = Vector3.zero;
                _verticalVelocity = 0f;
                _flyVertical = 0f;
            }
        }
        bool _flying;

        /// <summary>While <see cref="Flying"/>: -1 down .. 1 up this frame.</summary>
        public void SetFlyVertical(float v) => _flyVertical = Mathf.Clamp(v, -1f, 1f);

        public Camera Camera => cam;
        public Vector3 Velocity => _cc != null ? _cc.velocity : Vector3.zero;
        /// <summary>True on a frame the motor sprinted (Shift, move input, and stamina to spend).</summary>
        public bool IsSprinting { get; private set; }

        void Awake()
        {
            _cc = GetComponent<CharacterController>();
            _verbs = GetComponent<PlayerVerbs>();
            if (cam == null) cam = GetComponentInChildren<Camera>();
            if (cameraPivot == null && cam != null) cameraPivot = cam.transform;
        }

        void OnEnable()
        {
            GameSettings.Changed += ApplySettings;
            ApplySettings();
        }

        void OnDisable() => GameSettings.Changed -= ApplySettings;

        void ApplySettings()
        {
            if (cam != null) cam.fieldOfView = GameSettings.FieldOfView;
        }

        public void SetMoveInput(Vector2 move, bool sprint)
        {
            _moveInput = Vector2.ClampMagnitude(move, 1f);
            _sprint = sprint;
        }

        /// <param name="deltaPixels">Mouse delta this frame (pixels). Stick input should be pre-scaled by dt.</param>
        public void Look(Vector2 deltaPixels)
        {
            float k = GameSettings.MouseSensitivity * degreesPerPixel;
            transform.Rotate(0f, deltaPixels.x * k, 0f, Space.Self);
            float invert = GameSettings.InvertY ? -1f : 1f;
            _pitch = Mathf.Clamp(_pitch - deltaPixels.y * k * invert, -pitchLimit, pitchLimit);
            ApplyPitch();
        }

        /// <summary>A small nod of the camera (a tool blow landing). Positive tips the view down; it springs back.</summary>
        public void Kick(float degrees)
        {
            if (!GameSettings.CameraShake) return; // the comfort setting: no nod on a blow
            _kickVelocity += degrees * 40f;
        }

        /// <summary>True while a kick is moving the camera (a nod in progress).</summary>
        public bool KickActive => _kick != 0f || _kickVelocity != 0f;

        void ApplyPitch()
        {
            if (cameraPivot != null) cameraPivot.localRotation = Quaternion.Euler(Mathf.Clamp(_pitch + _kick, -89f, 89f), 0f, 0f);
        }

        public void Jump() => _jumpQueued = true;

        public void Teleport(Vector3 position, Quaternion rotation)
        {
            bool was = _cc.enabled;
            _cc.enabled = false;
            transform.SetPositionAndRotation(position, Quaternion.Euler(0f, rotation.eulerAngles.y, 0f));
            _cc.enabled = was;
            _planarVelocity = Vector3.zero;
            _verticalVelocity = 0f;
            _pitch = 0f;
            if (cameraPivot != null) cameraPivot.localRotation = Quaternion.identity;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (_kick != 0f || _kickVelocity != 0f)
            {
                // A stiff, damped spring back to level.
                _kickVelocity += -_kick * 260f * dt;
                _kickVelocity *= Mathf.Exp(-22f * dt);
                _kick += _kickVelocity * dt;
                if (Mathf.Abs(_kick) < 0.001f && Mathf.Abs(_kickVelocity) < 0.01f) _kick = _kickVelocity = 0f;
                ApplyPitch();
            }
            if (_flying)
            {
                IsSprinting = false;
                var look = cam != null ? cam.transform : transform;
                var dir = look.forward * _moveInput.y + look.right * _moveInput.x + Vector3.up * _flyVertical;
                float fly = FlySpeed * (_sprint ? FlySprintMultiplier : 1f);
                transform.position += Vector3.ClampMagnitude(dir, 1f) * fly * dt;
                _jumpQueued = false;
                return;
            }
            var s = GameSession.Current;
            float speed = s != null && s.Stats != null ? s.Stats.Get(StatId.MoveSpeed) : fallbackMoveSpeed;
            // Stamina (spec 2026-11-21): a sprint needs move input and stamina, and only a real sprint spends it, so
            // Shift held standing still costs nothing. Exhausted: no sprint (walking speed) until 30% is back.
            var stamina = _verbs != null ? _verbs.Stamina : null;
            // The Grasp held: no sprint, walking speed, no stamina spent (owner's playtest, 2026-11-27).
            bool grasping = _verbs != null && _verbs.IsPulling;
            IsSprinting = _sprint && !grasping && _moveInput.sqrMagnitude > 0.0001f && (stamina == null || stamina.CanSprint);
            if (IsSprinting)
            {
                speed *= sprintMultiplier;
                stamina?.SpendSprint(dt);
            }

            var target = transform.TransformDirection(new Vector3(_moveInput.x, 0f, _moveInput.y)) * speed;
            _planarVelocity = Vector3.MoveTowards(_planarVelocity, target, acceleration * Mathf.Max(1f, speed) * dt);

            if (_cc.isGrounded)
            {
                if (_verticalVelocity < 0f) _verticalVelocity = -2f;
                if (_jumpQueued) _verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
            }
            _jumpQueued = false;
            _verticalVelocity += gravity * dt;

            _cc.Move((_planarVelocity + Vector3.up * _verticalVelocity) * dt);
        }
    }
}
