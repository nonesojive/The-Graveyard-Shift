using GraveyardShift.Core.Powers;
using GraveyardShift.Gameplay.Powers;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GraveyardShift.Gameplay.Player
{
    /// <summary>
    /// Thin adapter: reads the "Player" action map and calls verbs on the motor / PlayerVerbs.
    /// Actions: Move, Look, Jump, Sprint, Attack (= hold to keep swinging: dig / punch / chop / mine), Interact (pick up or
    /// toss), Grasp (hold), Cast and Raise (held), NextMinionType (press), Slot1-4 and CycleTool (the wheel). Every key goes through an action, so the Options screen can
    /// rebind it (<see cref="Rebinding"/>); nothing here reads a device directly. The saved overrides are applied on Awake.
    /// </summary>
    public sealed class PlayerInputAdapter : MonoBehaviour
    {
        [SerializeField] InputActionAsset actions;

        /// <summary>The action asset the player plays on, set by the adapter's Awake. The HUD reads the same instance, so a rebind reaches both.</summary>
        public static InputActionAsset SharedActions { get; private set; }

        /// <summary>This adapter's asset.</summary>
        public InputActionAsset Actions => actions;
        [SerializeField] FirstPersonMotor motor;
        [SerializeField] PlayerVerbs verbs;
        [Tooltip("The player's Spellbook: Cast and Raise charge and release it; Attack pressed while charging cancels. Found on this object if left empty.")]
        [SerializeField] Spellbook spellbook;
        [Tooltip("Degrees/sec-ish scale for gamepad right stick, converted to pixel-equivalent delta.")]
        [SerializeField] float stickLookScale = 600f;

        InputActionMap _map;
        InputAction _move, _look, _jump, _sprint, _dig, _interact, _grasp, _cycle;
        InputAction _slot1, _slot2, _slot3, _slot4;
        InputAction _cast, _raise, _nextMinion;

        bool _prevCast, _prevRaise;

        /// <summary>True while the Cast button is held (right mouse by default).</summary>
        public bool CastHeld { get; private set; }

        /// <summary>True while the Raise button is held (R by default).</summary>
        public bool RaiseHeld { get; private set; }

        /// <summary>True for the one frame the Next minion type button went down (Q by default).</summary>
        public bool NextMinionPressed { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => SharedActions = null;

        void Awake()
        {
            if (motor == null) motor = GetComponent<FirstPersonMotor>();
            if (verbs == null) verbs = GetComponent<PlayerVerbs>();
            if (spellbook == null) spellbook = GetComponent<Spellbook>();
            if (actions == null)
            {
                Debug.LogError("PlayerInputAdapter needs the InputSystem_Actions asset.", this);
                enabled = false;
                return;
            }
            Rebinding.Load(actions);
            SharedActions = actions;
            _map = actions.FindActionMap("Player", true);
            _interact = _map.FindAction("Interact", true);
            _grasp = _map.FindAction("Grasp", true);
            _cycle = _map.FindAction("CycleTool", true);
            _slot1 = _map.FindAction("Slot1", true);
            _slot2 = _map.FindAction("Slot2", true);
            _slot3 = _map.FindAction("Slot3", true);
            _slot4 = _map.FindAction("Slot4", true);
            _cast = _map.FindAction("Cast", true);
            _raise = _map.FindAction("Raise", true);
            _nextMinion = _map.FindAction("NextMinionType", true);
            _move = _map.FindAction("Move", true);
            _look = _map.FindAction("Look", true);
            _jump = _map.FindAction("Jump", true);
            _sprint = _map.FindAction("Sprint", true);
            _dig = _map.FindAction("Attack", true);
        }

        [Tooltip("Night 0's director: E goes to Linda's lines first while one waits for it.")]
        [SerializeField] OnboardingDirector onboarding;

        /// <summary>
        /// One E press (Interact). Night 0 first: while Linda's line waits for E (or such a line is still typing), E is
        /// hers and does nothing else this frame (<see cref="OnboardingDirector.PressE"/>); otherwise it picks up or
        /// tosses as always.
        /// </summary>
        public void PressInteract()
        {
            if (onboarding != null && onboarding.PressE()) return;
            verbs.Interact();
        }

        /// <summary>
        /// Cast (right mouse) holds a charge for the tool in hand and releases it; Raise (R) does the same for Raise Dead;
        /// Attack pressed while charging cancels the charge.
        /// </summary>
        void DriveSpellbook()
        {
            bool cast = CastHeld, raise = RaiseHeld;
            if (spellbook != null)
            {
                if (_dig.WasPressedThisFrame() && spellbook.IsCharging) spellbook.Cancel();
                if (cast && !_prevCast) spellbook.BeginCast();
                else if (!cast && _prevCast && spellbook.IsCharging && spellbook.Charging != Spell.RaiseDead) spellbook.Release();
                if (raise && !_prevRaise) spellbook.BeginCharge(Spell.RaiseDead);
                else if (!raise && _prevRaise && spellbook.IsCharging && spellbook.Charging == Spell.RaiseDead) spellbook.Release();
            }
            _prevCast = cast;
            _prevRaise = raise;
        }

        void OnEnable() => _map?.Enable();
        void OnDisable() => _map?.Disable();

        void Update()
        {
            if (InputGate.Blocked)
            {
                motor.SetMoveInput(Vector2.zero, false);
                CastHeld = RaiseHeld = NextMinionPressed = false;
                _prevCast = _prevRaise = false; // the Spellbook drops its own charge while input is blocked
                return;
            }

            CastHeld = _cast.IsPressed();
            RaiseHeld = _raise.IsPressed();
            NextMinionPressed = _nextMinion.WasPressedThisFrame();
            // Q cycles the minion type Raise Dead raises, at any time (also while charging).
            if (NextMinionPressed && spellbook != null) spellbook.CycleMinionType();
            DriveSpellbook();

            motor.SetMoveInput(_move.ReadValue<Vector2>(), _sprint.IsPressed());

            var look = _look.ReadValue<Vector2>();
            if (_look.activeControl != null && _look.activeControl.device is Gamepad)
                look *= stickLookScale * Time.deltaTime;
            motor.Look(look);

            if (_jump.WasPressedThisFrame()) motor.Jump();
            // A click also finishes a line Linda is typing (and still swings).
            if (onboarding != null && _dig.WasPressedThisFrame()) onboarding.SkipTyping();
            verbs.Swing(Time.deltaTime, _dig.IsPressed());
            verbs.Pull(Time.deltaTime, _grasp.IsPressed());

            // Interact picks up what you're looking at (any tool in hand), or throws the top of the stack if you're
            // looking at nothing. The HUD's use of the same action (the counter and the mailman) only works in the day,
            // this only at night.
            if (_interact.WasPressedThisFrame()) PressInteract();
            // Tool slots: 1 hands, 2 digging tool, 3 axe, 4 pickaxe; the mouse wheel cycles.
            if (_slot1.WasPressedThisFrame()) verbs.Select(Equip.Hands);
            if (_slot2.WasPressedThisFrame()) verbs.Select(Equip.Digger);
            if (_slot3.WasPressedThisFrame()) verbs.Select(Equip.Axe);
            if (_slot4.WasPressedThisFrame()) verbs.Select(Equip.Pick);
            float wheel = _cycle.ReadValue<float>();
            if (wheel > 0.01f) verbs.Cycle(-1);
            else if (wheel < -0.01f) verbs.Cycle(1);
        }
    }
}
