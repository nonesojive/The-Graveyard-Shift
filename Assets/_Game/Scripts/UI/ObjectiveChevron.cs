using GraveyardShift.Gameplay;
using UnityEngine;
using UnityEngine.UIElements;

namespace GraveyardShift.UI
{
    /// <summary>
    /// Night 0's off-screen pointer (owner playtest 2026-11-22: "if the tutorial objective is off screen, should have an
    /// indicator at the edge of your screen for the direction it is"). When the current objective's target (the
    /// director's first marker, <see cref="OnboardingDirector.TryGetObjectiveTarget"/>) is off screen or behind the
    /// camera, a chevron in a dark disc with a green ring sits on the screen's edge (<see cref="Margin"/> px in) and points
    /// toward it; hidden when the target is on screen, when there is none, while the game is paused, and once the
    /// onboarding is over. <see cref="Place"/> is the geometry, plain and tested.
    /// UI Toolkit, built once in code on its own <see cref="UIDocument"/> (the tree's panel, like
    /// <see cref="LindaDialogue"/>); moved with translate and rotate only, so a frame lays nothing out and allocates
    /// nothing.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class ObjectiveChevron : MonoBehaviour
    {
        public const float Size = 58f, Margin = 46f;
        /// <summary>How far inside the viewport's edge a target still counts as on screen (a fraction of the view).</summary>
        public const float OnScreenInset = 0.04f;

        static readonly Color Disc = new(0.03f, 0.035f, 0.05f, 0.62f);
        static readonly Color Ring = new(0.42f, 0.95f, 0.5f, 0.95f);
        static readonly Color Bone = new(0.95f, 0.92f, 0.84f, 1f);

        [Tooltip("Night 0's director: the current objective's target.")]
        [SerializeField] OnboardingDirector director;
        [Tooltip("The player's camera. Camera.main when unset.")]
        [SerializeField] Camera viewCamera;
        [SerializeField] float pulseHz = 1.4f;

        UIDocument _doc;
        VisualElement _root, _anchor, _disc, _arrow;
        bool _shown;
        float _t;

        public bool Showing => _shown;
        /// <summary>The chevron's centre in panel pixels (top-left origin) and the way it points (degrees, 0 = right, 90 = down: screen rotation).</summary>
        public Vector2 ScreenPoint { get; private set; }
        public float Degrees { get; private set; }
        /// <summary>The panel size the last frame used.</summary>
        public Vector2 PanelSize { get; private set; }
        public VisualElement Root => _root;
        public VisualElement Chevron => _anchor;

        /// <summary>Tests: points this at another director or camera.</summary>
        public void Use(OnboardingDirector d, Camera cam)
        {
            director = d;
            viewCamera = cam;
        }

        void Awake() => _doc = GetComponent<UIDocument>();

        void OnEnable() => _root = null;

        void LateUpdate() => Tick(Time.deltaTime);

        /// <summary>
        /// Where the chevron goes for a target at <paramref name="camLocal"/> (camera space: +z ahead) whose viewport
        /// point is <paramref name="viewport"/>, on a panel of <paramref name="size"/> px. False when the target is on
        /// screen (inside <see cref="OnScreenInset"/>): no chevron. Otherwise <paramref name="centre"/> is on the edge of
        /// the panel inset by <paramref name="margin"/>, in the target's direction from the screen centre (camera-space x
        /// and y, so a target behind still turns the right way; one straight behind points down), and
        /// <paramref name="degrees"/> is that direction as a screen rotation (y down).
        /// </summary>
        public static bool Place(Vector3 camLocal, Vector3 viewport, Vector2 size, float margin, out Vector2 centre, out float degrees)
        {
            centre = default;
            degrees = 0f;
            bool ahead = camLocal.z > 0.05f;
            if (ahead && viewport.x > OnScreenInset && viewport.x < 1f - OnScreenInset &&
                viewport.y > OnScreenInset && viewport.y < 1f - OnScreenInset) return false;
            float dx = camLocal.x, dy = camLocal.y;
            if (ahead)
            {
                // In front but off the view: the projected direction (square pixels: x/z and y/z scale alike).
                dx = (viewport.x - 0.5f) * size.x;
                dy = (viewport.y - 0.5f) * size.y;
            }
            else if (dx * dx + dy * dy < 1e-6f) dy = -1f; // straight behind: point down
            float halfW = Mathf.Max(1f, size.x * 0.5f - margin), halfH = Mathf.Max(1f, size.y * 0.5f - margin);
            float sx = Mathf.Abs(dx) > 1e-6f ? halfW / Mathf.Abs(dx) : float.MaxValue;
            float sy = Mathf.Abs(dy) > 1e-6f ? halfH / Mathf.Abs(dy) : float.MaxValue;
            float s = Mathf.Min(sx, sy);
            centre = new Vector2(size.x * 0.5f + dx * s, size.y * 0.5f - dy * s);
            degrees = Mathf.Atan2(-dy, dx) * Mathf.Rad2Deg;
            return true;
        }

        /// <summary>One frame (LateUpdate, after the camera moved). Allocates nothing.</summary>
        public void Tick(float dt)
        {
            if (_root == null || _root.panel == null)
            {
                Build();
                if (_root == null) return;
            }
            _t += dt;
            var cam = viewCamera != null ? viewCamera : Camera.main;
            bool show = false;
            // Hidden while the Dawn countdown is up (review follow-up, 2026-11-22): the big centre count is the thing to watch.
            if (director != null && cam != null && Time.timeScale > 0f && !director.CountingDown && director.TryGetObjectiveTarget(out var target))
            {
                var size = _root.panel.visualTree.layout.size;
                if (float.IsNaN(size.x) || size.x <= 1f || size.y <= 1f) size = new Vector2(Screen.width, Screen.height);
                PanelSize = size;
                var local = cam.transform.InverseTransformPoint(target);
                var vp = cam.WorldToViewportPoint(target);
                if (Place(local, vp, size, Margin, out var centre, out float deg))
                {
                    show = true;
                    ScreenPoint = centre;
                    Degrees = deg;
                    _anchor.style.translate = new StyleTranslate(new Translate(new Length(centre.x, LengthUnit.Pixel), new Length(centre.y, LengthUnit.Pixel)));
                    _arrow.style.rotate = new StyleRotate(new Rotate(new Angle(deg, AngleUnit.Degree)));
                    float p = 1f + 0.08f * Mathf.Sin(_t * pulseHz * 2f * Mathf.PI);
                    _disc.style.scale = new StyleScale(new Scale(new Vector3(p, p, 1f)));
                }
            }
            if (show == _shown) return;
            _shown = show;
            _anchor.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
        }

        void Build()
        {
            if (_root != null && _root.panel != null) return;
            if (_doc == null) _doc = GetComponent<UIDocument>();
            var host = _doc != null ? _doc.rootVisualElement : null;
            if (host == null) return;
            host.Clear();
            host.pickingMode = PickingMode.Ignore;

            _root = new VisualElement { name = "ObjectiveChevron", pickingMode = PickingMode.Ignore };
            _root.style.position = Position.Absolute;
            _root.style.left = 0; _root.style.right = 0; _root.style.top = 0; _root.style.bottom = 0;
            host.Add(_root);

            // A zero-size anchor moved by translate; the disc centred on it; the chevron (">") turned inside the disc.
            _anchor = new VisualElement { name = "ChevronAnchor", pickingMode = PickingMode.Ignore };
            _anchor.style.position = Position.Absolute;
            _anchor.style.left = 0; _anchor.style.top = 0;
            _anchor.style.width = 0; _anchor.style.height = 0;
            _root.Add(_anchor);

            _disc = new VisualElement { name = "Disc", pickingMode = PickingMode.Ignore };
            _disc.style.position = Position.Absolute;
            _disc.style.width = Size; _disc.style.height = Size;
            _disc.style.left = -Size * 0.5f; _disc.style.top = -Size * 0.5f;
            _disc.style.backgroundColor = Disc;
            float r = Size * 0.5f;
            _disc.style.borderTopLeftRadius = r; _disc.style.borderTopRightRadius = r;
            _disc.style.borderBottomLeftRadius = r; _disc.style.borderBottomRightRadius = r;
            _disc.style.borderLeftWidth = 3; _disc.style.borderRightWidth = 3; _disc.style.borderTopWidth = 3; _disc.style.borderBottomWidth = 3;
            _disc.style.borderLeftColor = Ring; _disc.style.borderRightColor = Ring; _disc.style.borderTopColor = Ring; _disc.style.borderBottomColor = Ring;
            _anchor.Add(_disc);

            // The chevron: two bone-white bars meeting at a point on the right (rotation 0 = pointing right), turned
            // about the disc's centre.
            _arrow = new VisualElement { name = "Arrow", pickingMode = PickingMode.Ignore };
            _arrow.style.position = Position.Absolute;
            _arrow.style.left = 0; _arrow.style.top = 0; _arrow.style.right = 0; _arrow.style.bottom = 0;
            _disc.Add(_arrow);
            const float barLength = 22f, barThick = 6f;
            for (int i = 0; i < 2; i++)
            {
                var bar = new VisualElement { name = i == 0 ? "BarUpper" : "BarLower", pickingMode = PickingMode.Ignore };
                bar.style.position = Position.Absolute;
                bar.style.width = barLength;
                bar.style.height = barThick;
                bar.style.backgroundColor = Bone;
                bar.style.borderTopLeftRadius = 3; bar.style.borderTopRightRadius = 3;
                bar.style.borderBottomLeftRadius = 3; bar.style.borderBottomRightRadius = 3;
                // Each bar's right end sits at the tip (a little right of the disc's centre), angled back 45 degrees.
                float inner = Size - 6f; // inside the border
                float tipX = inner * 0.5f + 8f, midY = inner * 0.5f;
                bar.style.left = tipX - barLength;
                bar.style.top = midY - barThick * 0.5f;
                bar.style.transformOrigin = new TransformOrigin(new Length(100, LengthUnit.Percent), new Length(50, LengthUnit.Percent));
                bar.style.rotate = new StyleRotate(new Rotate(new Angle(i == 0 ? 45f : -45f, AngleUnit.Degree)));
                _arrow.Add(bar);
            }

            _anchor.style.display = DisplayStyle.None;
            _shown = false;
        }
    }
}
