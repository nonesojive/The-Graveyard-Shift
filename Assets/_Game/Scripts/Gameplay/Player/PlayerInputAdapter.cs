using UnityEngine;
using UnityEngine.InputSystem;

namespace GraveyardShift.Gameplay.Player
{
    /// <summary>
    /// Thin adapter: reads the "Player" action map and calls verbs on the motor / PlayerVerbs.
    /// Bindings: Move, Look, Jump, Sprint, Attack (= hold to dig).
    /// </summary>
    public sealed class PlayerInputAdapter : MonoBehaviour
    {
        [SerializeField] InputActionAsset actions;
        [SerializeField] FirstPersonMotor motor;
        [SerializeField] PlayerVerbs verbs;
        [Tooltip("Degrees/sec-ish scale for gamepad right stick, converted to pixel-equivalent delta.")]
        [SerializeField] float stickLookScale = 600f;

        InputActionMap _map;
        InputAction _move, _look, _jump, _sprint, _dig;

        void Awake()
        {
            if (motor == null) motor = GetComponent<FirstPersonMotor>();
            if (verbs == null) verbs = GetComponent<PlayerVerbs>();
            if (actions == null)
            {
                Debug.LogError("PlayerInputAdapter needs the InputSystem_Actions asset.", this);
                enabled = false;
                return;
            }
            _map = actions.FindActionMap("Player", true);
            _move = _map.FindAction("Move", true);
            _look = _map.FindAction("Look", true);
            _jump = _map.FindAction("Jump", true);
            _sprint = _map.FindAction("Sprint", true);
            _dig = _map.FindAction("Attack", true);
        }

        void OnEnable() => _map?.Enable();
        void OnDisable() => _map?.Disable();

        void Update()
        {
            if (InputGate.Blocked)
            {
                motor.SetMoveInput(Vector2.zero, false);
                return;
            }

            motor.SetMoveInput(_move.ReadValue<Vector2>(), _sprint.IsPressed());

            var look = _look.ReadValue<Vector2>();
            if (_look.activeControl != null && _look.activeControl.device is Gamepad)
                look *= stickLookScale * Time.deltaTime;
            motor.Look(look);

            if (_jump.WasPressedThisFrame()) motor.Jump();
            if (_dig.IsPressed()) verbs.Dig(Time.deltaTime);
        }
    }
}
