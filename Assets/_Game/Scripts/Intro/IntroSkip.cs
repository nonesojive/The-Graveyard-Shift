using GraveyardShift.Core.Localization;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace GraveyardShift.Intro
{
    /// <summary>
    /// Hold to skip, as plain logic: the hold fills over <see cref="Seconds"/> while the key is down and drains three
    /// times as fast when it is let go, so a tap never skips. <see cref="Tick"/> returns true once, on the frame it fills.
    /// </summary>
    public sealed class HoldToSkip
    {
        public const float Seconds = 1f;
        const float DrainRate = 3f;

        float _held;
        bool _fired;

        public float Fill => Mathf.Clamp01(_held / Seconds);
        public bool Fired => _fired;

        public bool Tick(bool down, float dt)
        {
            if (_fired) return false;
            _held = down ? _held + dt : Mathf.Max(0f, _held - dt * DrainRate);
            if (_held < Seconds) return false;
            _fired = true;
            return true;
        }
    }

    /// <summary>
    /// The intro's skip (intro/onboarding Task 10; spec "In-intro skip"): hold Interact (E by default; read through a
    /// copy of the project's Interact action, never the keyboard) for a second and the intro jumps to the Graveyard's
    /// load and activation (<see cref="IntroSequence.Skip"/>). Bottom right, the "intro.skip" line ("Hold E to skip") beside a small ring that
    /// fills while held, in the menus' static font (<see cref="MenuStyle"/>; the prompt is printable ASCII, a rebound
    /// key's name too or it falls back to E). Hidden at the hand-off. Allocates nothing per frame (the ring is redrawn
    /// only while its fill changes).
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class IntroSkip : MonoBehaviour
    {
        public const string PromptName = "IntroSkip_Prompt", RingName = "IntroSkip_Ring", LabelName = "IntroSkip_Label";
        public const float ShowAfter = 0.6f;
        const float IdleOpacity = 0.6f;

        [Tooltip("The shared input actions (Player/Interact is the hold).")]
        [SerializeField] InputActionAsset actions;
        [SerializeField] IntroSequence sequence;

        readonly HoldToSkip _hold = new();
        InputAction _interact;
        UIDocument _doc;
        VisualElement _prompt, _ring;
        Label _label;
        float _drawnFill = -1f;
        bool _shown, _bright;

        public Label Label => _label;
        public VisualElement Prompt => _prompt;
        public float Fill => _hold.Fill;

        void Awake()
        {
            _doc = GetComponent<UIDocument>();
            if (actions != null)
            {
                Rebinding.Load(actions);
                var source = actions.FindAction("Player/Interact", false);
                if (source != null) _interact = source.Clone(); // its own copy: the yard's adapter keeps the asset's
            }
            if (_interact == null) Debug.LogError("IntroSkip needs the InputSystem_Actions asset (Player/Interact).", this);
        }

        void OnEnable() => _interact?.Enable();

        void OnDisable() => _interact?.Disable();

        void OnDestroy() => _interact?.Dispose();

        void Start() => Build();

        void Update()
        {
            if (_prompt == null) return;
            bool live = sequence != null && !sequence.Activated && sequence.Time < IntroBeats.FlashStart && !sequence.Skipped;
            bool show = live && sequence.Time >= ShowAfter;
            if (show != _shown)
            {
                _shown = show;
                _prompt.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            }
            if (!live) return;
            bool down = _interact != null && _interact.IsPressed();
            if (_hold.Tick(down, Time.unscaledDeltaTime)) sequence.Skip();
            float fill = _hold.Fill;
            if (!Mathf.Approximately(fill, _drawnFill))
            {
                _drawnFill = fill;
                _ring.MarkDirtyRepaint();
            }
            bool bright = fill > 0f;
            if (bright != _bright)
            {
                _bright = bright;
                _prompt.style.opacity = bright ? 1f : IdleOpacity;
            }
        }

        /// <summary>"Hold E to skip", with the Interact key's current keyboard binding (ASCII only, else E).</summary>
        public static string PromptText(InputAction interact)
        {
            string key = "E";
            if (interact != null)
            {
                for (int i = 0; i < interact.bindings.Count; i++)
                {
                    var b = interact.bindings[i];
                    if (b.isComposite || b.isPartOfComposite || !b.effectivePath.StartsWith("<Keyboard>", System.StringComparison.Ordinal)) continue;
                    string s = interact.GetBindingDisplayString(i);
                    if (IsPlainAscii(s)) key = s.ToUpperInvariant();
                    break;
                }
            }
            return Loc.Format("intro.skip", ("key", key));
        }

        static bool IsPlainAscii(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length > 12) return false;
            foreach (char c in s) if (c < 32 || c > 126) return false;
            return true;
        }

        void Build()
        {
            if (_doc == null || _doc.rootVisualElement == null) return;
            var root = _doc.rootVisualElement;
            root.pickingMode = PickingMode.Ignore;
            root.style.position = Position.Absolute;
            root.style.left = 0; root.style.right = 0; root.style.top = 0; root.style.bottom = 0;
            MenuStyle.UseMenuFont(root);

            _prompt = new VisualElement { name = PromptName, pickingMode = PickingMode.Ignore };
            _prompt.style.position = Position.Absolute;
            _prompt.style.right = 28;
            _prompt.style.bottom = 22;
            _prompt.style.flexDirection = FlexDirection.Row;
            _prompt.style.alignItems = Align.Center;
            _prompt.style.opacity = IdleOpacity;
            _prompt.style.display = DisplayStyle.None;

            _ring = new VisualElement { name = RingName, pickingMode = PickingMode.Ignore };
            _ring.style.width = 26;
            _ring.style.height = 26;
            _ring.generateVisualContent += DrawRing;
            _prompt.Add(_ring);

            _label = new Label(PromptText(_interact)) { name = LabelName, pickingMode = PickingMode.Ignore };
            _label.style.marginLeft = 10;
            _label.style.fontSize = 20;
            _label.style.color = new Color(0.93f, 0.9f, 0.82f, 1f);
            _label.style.unityTextOutlineWidth = 0.15f;
            _label.style.unityTextOutlineColor = new Color(0f, 0f, 0f, 0.8f);
            _prompt.Add(_label);
            root.Add(_prompt);
        }

        void DrawRing(MeshGenerationContext ctx)
        {
            var r = _ring.contentRect;
            var c = r.center;
            float radius = Mathf.Min(r.width, r.height) * 0.5f - 3f;
            var p = ctx.painter2D;
            p.lineWidth = 3f;
            p.lineCap = LineCap.Round;
            p.strokeColor = new Color(1f, 1f, 1f, 0.28f);
            p.BeginPath();
            p.Arc(c, radius, 0f, 360f);
            p.Stroke();
            float fill = _hold.Fill;
            if (fill <= 0f) return;
            p.strokeColor = new Color(0.86f, 1f, 0.6f, 1f);
            p.BeginPath();
            p.Arc(c, radius, -90f, -90f + 360f * fill);
            p.Stroke();
        }
    }
}
