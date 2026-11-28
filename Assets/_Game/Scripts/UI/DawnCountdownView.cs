using GraveyardShift.Core.Onboarding;
using GraveyardShift.Gameplay;
using UnityEngine;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace GraveyardShift.UI
{
    /// <summary>
    /// Night 0's big Dawn countdown (owner playtest 2026-11-22: "Now watch this" with the small timer running out was very
    /// missable): centre screen, 5-4-3-2-1 in Creepster, each number popping in and settling, then "DAWN" while the graves
    /// sink, fading out (<see cref="DawnCountdownBeat"/>; the director says when through
    /// <see cref="OnboardingDirector.CountingDown"/> and the frame's text, scale and alpha). Bone-white with a green
    /// outline and a soft dark shadow, so it reads over the lit yard. UI Toolkit, built once in code on its own
    /// <see cref="UIDocument"/> (the tree's panel); a label's text is set only when the number changes (the strings are
    /// <see cref="DawnCountdownBeat.Texts"/>), so a frame allocates nothing. Every string is drawn once, invisible, at
    /// load, so the first number costs nothing.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class DawnCountdownView : MonoBehaviour
    {
        public const float DigitSize = 168f, DawnSize = 132f;
        /// <summary>The text's centre, as a fraction of the screen height from the top (a little above the crosshair).</summary>
        public const float CentreY = 0.4f;

        static readonly Color Bone = new(0.96f, 0.93f, 0.85f, 1f);
        static readonly Color Rim = new(0.3f, 0.85f, 0.42f, 1f);

        [Tooltip("Night 0's director (CountingDown and the frame's text, scale and alpha).")]
        [SerializeField] OnboardingDirector director;
        [Tooltip("Creepster (FA_Creepster), the logo font: digits and DAWN are in its static atlas.")]
        [SerializeField] FontAsset font;
        [Tooltip("The night: its orientation countdown at the stair top (3-2-1, GO) plays here too (every night but Night 0).")]
        [SerializeField] NightController night;

        UIDocument _doc;
        VisualElement _root, _holder;
        Label _label, _warm;
        bool _shown;
        int _text = -1;
        int _prewarmFrames;

        public bool Showing => _shown;
        public Label Label => _label;
        public VisualElement Root => _root;
        public string Text => _text >= 0 ? DawnCountdownBeat.Texts[_text] : null;
        public float CurrentScale { get; private set; } = 1f;
        public float CurrentAlpha { get; private set; }

        public void Use(OnboardingDirector d) => director = d;
        public void Use(NightController n) => night = n;

        void Awake() => _doc = GetComponent<UIDocument>();

        void OnEnable() => _root = null;

        void Start()
        {
            if (night == null) night = FindFirstObjectByType<NightController>(); // once; the built scene wires it
            Build();
            if (_root == null) return;
            _warm = new Label("5 4 3 2 1 DAWN GO") { name = "Warmup", pickingMode = PickingMode.Ignore };
            _warm.style.position = Position.Absolute;
            _warm.style.opacity = 0f;
            _warm.style.fontSize = DigitSize;
            if (font != null) _warm.style.unityFontDefinition = new StyleFontDefinition(FontDefinition.FromSDFFont(font));
            _root.Add(_warm);
            _prewarmFrames = 2;
        }

        void LateUpdate()
        {
            if (_prewarmFrames > 0 && --_prewarmFrames == 0)
            {
                _warm?.RemoveFromHierarchy();
                _warm = null;
            }
            Tick();
        }

        /// <summary>One frame: shows what the director says. Allocates nothing.</summary>
        public void Tick()
        {
            if (_root == null || _root.panel == null)
            {
                Build();
                if (_root == null) return;
            }
            bool show = director != null && director.CountingDown;
            int text = 0;
            float scale = 1f, alpha = 0f;
            if (show)
            {
                text = director.CountdownText;
                scale = director.CountdownScale;
                alpha = director.CountdownAlpha;
            }
            // The stair top's orientation countdown (3-2-1, GO) on every night but Night 0 (2026-11-27).
            else if (night != null) show = night.OrientationFrame(out text, out scale, out alpha);
            if (show)
            {
                if (text != _text)
                {
                    _text = text;
                    _label.text = DawnCountdownBeat.Texts[text];
                    _label.style.fontSize = text >= DawnCountdownBeat.Dawn ? DawnSize : DigitSize;
                }
                CurrentScale = scale;
                CurrentAlpha = alpha;
                _holder.style.scale = new StyleScale(new Scale(new Vector3(CurrentScale, CurrentScale, 1f)));
                _holder.style.opacity = CurrentAlpha;
            }
            if (show == _shown) return;
            _shown = show;
            _holder.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
        }

        void Build()
        {
            if (_root != null && _root.panel != null) return;
            if (_doc == null) _doc = GetComponent<UIDocument>();
            var host = _doc != null ? _doc.rootVisualElement : null;
            if (host == null) return;
            host.Clear();
            host.pickingMode = PickingMode.Ignore;

            _root = new VisualElement { name = "DawnCountdown", pickingMode = PickingMode.Ignore };
            _root.style.position = Position.Absolute;
            _root.style.left = 0; _root.style.right = 0; _root.style.top = 0; _root.style.bottom = 0;
            host.Add(_root);

            // A full-width row centred on CentreY; the label in it scales about its own centre.
            _holder = new VisualElement { name = "CountdownHolder", pickingMode = PickingMode.Ignore };
            _holder.style.position = Position.Absolute;
            _holder.style.left = 0; _holder.style.right = 0;
            _holder.style.top = Length.Percent(CentreY * 100f);
            _holder.style.height = 0;
            _holder.style.alignItems = Align.Center;
            _holder.style.justifyContent = Justify.Center;
            _holder.style.overflow = Overflow.Visible;
            _root.Add(_holder);

            _label = new Label(DawnCountdownBeat.Texts[4]) { name = "CountdownText", pickingMode = PickingMode.Ignore };
            if (font != null) _label.style.unityFontDefinition = new StyleFontDefinition(FontDefinition.FromSDFFont(font));
            _label.style.fontSize = DigitSize;
            _label.style.color = Bone;
            _label.style.unityTextAlign = TextAnchor.MiddleCenter;
            _label.style.unityTextOutlineColor = Rim;
            _label.style.unityTextOutlineWidth = 0.18f;
            _label.style.textShadow = new StyleTextShadow(new TextShadow { offset = new Vector2(0f, 6f), blurRadius = 14f, color = new Color(0f, 0f, 0f, 0.75f) });
            _label.style.letterSpacing = 4f;
            _label.style.flexShrink = 0;
            _label.style.whiteSpace = WhiteSpace.NoWrap;
            _holder.Add(_label);

            _holder.style.display = DisplayStyle.None;
            _shown = false;
            _text = 4;
        }
    }
}
