using UnityEngine;
using UnityEngine.InputSystem;

namespace GraveyardShift.Gameplay.Player
{
    /// <summary>
    /// Thin adapter: reads the "Player" action map and calls verbs on the motor / PlayerVerbs.
    /// Bindings: Move, Look, Jump, Sprint, Attack (= hold to keep swinging: dig / punch / chop / mine). E pick up, G toss, hold F the Grasp. Tool slots read keys 1-4 and the wheel.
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
            verbs.Swing(Time.deltaTime, _dig.IsPressed());
            verbs.Pull(Time.deltaTime, Keyboard.current != null && Keyboard.current.fKey.isPressed);

            // Tool slots: 1 hands, 2 digging tool (3 axe, 4 pickaxe later); the mouse wheel cycles.
            var kb = Keyboard.current;
            if (kb != null)
            {
                // E picks up what you're looking at (any tool in hand); the HUD's E for the counter and the mailman
                // only works in the day, pickup only at night. G throws the top of the stack.
                if (kb.eKey.wasPressedThisFrame && verbs.LookedAtLoot != null) verbs.PickUp();
                if (kb.gKey.wasPressedThisFrame) verbs.Toss();
                if (kb.digit1Key.wasPressedThisFrame) verbs.Select(Equip.Hands);
                if (kb.digit2Key.wasPressedThisFrame) verbs.Select(Equip.Digger);
                if (kb.digit3Key.wasPressedThisFrame) verbs.Select(Equip.Axe);
                if (kb.digit4Key.wasPressedThisFrame) verbs.Select(Equip.Pick);
            }
            var mouse = Mouse.current;
            if (mouse != null)
            {
                float wheel = mouse.scroll.ReadValue().y;
                if (wheel > 0.01f) verbs.Cycle(-1);
                else if (wheel < -0.01f) verbs.Cycle(1);
            }
        }
    }
}
