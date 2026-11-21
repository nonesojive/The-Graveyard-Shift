using UnityEngine;
using UnityEngine.UIElements;

namespace GraveyardShift.UI
{
    /// <summary>
    /// The overtime prompt (owner's overtime redesign, 2026-11-21): when the night timer ends, "Return to the crypt to end
    /// your shift" sits top-centre until the player clocks off, pulsing in scale and alpha over a soft necro-green glow,
    /// with a few green motes drifting up round it. The overtime haul line ("3 lying · 5 on the way",
    /// <see cref="GreyboxHud.OvertimeLine"/>) sits under it. UI Toolkit, built once in code on the upgrade tree's panel
    /// (so batch-mode tests can render it into a RenderTexture; IMGUI never draws in batch); the glow and mote textures
    /// are made in code. No lights. <see cref="Tick"/> animates with struct styles only and sets the haul text only when
    /// its (cached) string changes, so it allocates nothing per frame. <see cref="GreyboxHud"/> shows and hides it.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class OvertimePrompt : MonoBehaviour
    {
        public const string Text = "Return to the crypt to end your shift";

        static readonly Color TextColour = new(0.86f, 1f, 0.88f);
        static readonly Color GlowGreen = new(0.32f, 1f, 0.45f);
        static readonly Color HaulColour = new(0.82f, 0.9f, 0.84f);
        const int MoteCount = 7;
        const float PulseHz = 0.55f;   // a slow breath
        const float GlowWidth = 620f, GlowHeight = 120f;

        UIDocument _doc;
        VisualElement _root, _pulse, _glow;
        Label _label, _haul;
        readonly VisualElement[] _motes = new VisualElement[MoteCount];
        float _time;
        static Texture2D s_glow, s_mote;

        public bool IsShown { get; private set; }
        /// <summary>The prompt's label (for tests and shots).</summary>
        public Label Label => _label;
        /// <summary>The overtime haul line under it.</summary>
        public Label HaulLabel => _haul;
        public VisualElement Root => _root;

        void Awake() => _doc = GetComponent<UIDocument>();

        void OnEnable()
        {
            // UI Toolkit rebuilds the document's root when it is enabled again: build afresh.
            _root = null;
        }

        /// <summary>Show or hide it; the haul line under it (pass the HUD's cached string: set only when it changes).</summary>
        public void Show(bool on, string haulLine = null)
        {
            if (on) Build();
            if (_root == null) return;
            if (on != IsShown)
            {
                IsShown = on;
                _root.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
                if (on) _time = 0f;
            }
            if (on && haulLine != null && !ReferenceEquals(haulLine, _haul.text)) _haul.text = haulLine;
        }

        int _prewarmFrames;

        /// <summary>
        /// Draws the prompt once, invisible, at load (Task 4, the 60 fps floor): its first showing used to make the text
        /// system load the font face and rasterise the bold glyphs on the timer's last frame (about 50 ms in the
        /// editor profile, part of a 100 ms overtime frame). Opacity 0, never IsShown, hidden again after two frames.
        /// </summary>
        void Start()
        {
            Build();
            if (_root == null || IsShown) return;
            _root.style.opacity = 0f;
            _root.style.display = DisplayStyle.Flex;
            _haul.text = "0 lying · 0 on the way — Nothing left to haul, head down the stairs 123456789";
            _prewarmFrames = 2;
        }

        void Update()
        {
            if (_prewarmFrames > 0 && --_prewarmFrames == 0 && _root != null)
            {
                _root.style.opacity = 1f;
                if (!IsShown) { _root.style.display = DisplayStyle.None; _haul.text = ""; }
            }
            if (IsShown) Tick(Time.unscaledDeltaTime);
        }

        /// <summary>One frame of the pulse and the motes (struct styles only: no allocation).</summary>
        public void Tick(float dt)
        {
            if (_root == null) return;
            _time += dt;
            float breath = 0.5f + 0.5f * Mathf.Sin(_time * PulseHz * Mathf.PI * 2f);
            float s = 1f + 0.045f * breath;
            _pulse.style.scale = new StyleScale(new Scale(new Vector3(s, s, 1f)));
            _label.style.opacity = 0.78f + 0.22f * breath;
            _glow.style.opacity = 0.65f + 0.35f * breath; // 0.65-1.0 (fix round 1: it barely read in the shot)
            for (int i = 0; i < MoteCount; i++)
            {
                // Each mote rises from under the text and fades, on its own period and lane (no RNG: fixed hashes).
                float period = 2.6f + 0.37f * i;
                float t = Mathf.Repeat(_time / period + i * 0.173f, 1f);
                float lane = (i + 0.5f) / MoteCount - 0.5f;
                float x = lane * (GlowWidth * 0.82f) + Mathf.Sin(_time * (0.9f + 0.13f * i) + i) * 14f;
                float y = 30f - t * 70f;
                var m = _motes[i];
                m.style.translate = new StyleTranslate(new Translate(new Length(x, LengthUnit.Pixel), new Length(y, LengthUnit.Pixel)));
                m.style.opacity = Mathf.Sin(t * Mathf.PI); // peak alpha 1
            }
        }

        void Build()
        {
            if (_root != null && _root.panel != null) return;
            if (_doc == null) _doc = GetComponent<UIDocument>();
            var host = _doc != null ? _doc.rootVisualElement : null;
            if (host == null) return;
            host.Clear();
            host.pickingMode = PickingMode.Ignore;

            _root = new VisualElement { name = "OvertimePrompt", pickingMode = PickingMode.Ignore };
            _root.style.position = Position.Absolute;
            _root.style.left = 0; _root.style.right = 0; _root.style.top = 14;
            _root.style.alignItems = Align.Center;
            _root.style.display = DisplayStyle.None;
            host.Add(_root);
            IsShown = false;

            _pulse = new VisualElement { name = "Pulse", pickingMode = PickingMode.Ignore };
            _pulse.style.alignItems = Align.Center;
            _pulse.style.justifyContent = Justify.Center;
            _pulse.style.width = GlowWidth; _pulse.style.height = GlowHeight * 0.62f;
            _root.Add(_pulse);

            _glow = new VisualElement { name = "Glow", pickingMode = PickingMode.Ignore };
            _glow.style.position = Position.Absolute;
            _glow.style.width = GlowWidth; _glow.style.height = GlowHeight;
            _glow.style.left = 0; _glow.style.top = -(GlowHeight * 0.19f);
            _glow.style.backgroundImage = Background.FromTexture2D(GlowTexture);
            _glow.style.unityBackgroundImageTintColor = GlowGreen;
            _pulse.Add(_glow);

            for (int i = 0; i < MoteCount; i++)
            {
                var m = new VisualElement { name = "Mote", pickingMode = PickingMode.Ignore };
                float size = 8f + (i % 3) * 2f; // 8-12 px (fix round 1: 5-9 px vanished in the shot)
                m.style.position = Position.Absolute;
                m.style.width = size; m.style.height = size;
                m.style.left = GlowWidth * 0.5f - size * 0.5f; m.style.top = GlowHeight * 0.31f;
                m.style.backgroundImage = Background.FromTexture2D(MoteTexture);
                m.style.unityBackgroundImageTintColor = new Color(0.62f, 1f, 0.66f);
                m.style.opacity = 0f;
                _pulse.Add(m);
                _motes[i] = m;
            }

            _label = new Label(Text) { name = "PromptText", pickingMode = PickingMode.Ignore };
            _label.style.fontSize = 26;
            _label.style.unityFontStyleAndWeight = FontStyle.Bold;
            _label.style.color = TextColour;
            _label.style.letterSpacing = 0.6f;
            _label.style.unityTextAlign = TextAnchor.MiddleCenter;
            _label.style.unityTextOutlineColor = new Color(0.03f, 0.12f, 0.05f, 0.9f);
            _label.style.unityTextOutlineWidth = 0.18f;
            _label.style.textShadow = new TextShadow { color = new Color(GlowGreen.r, GlowGreen.g, GlowGreen.b, 0.85f), offset = Vector2.zero, blurRadius = 10f };
            _pulse.Add(_label);

            _haul = new Label("") { name = "HaulLine", pickingMode = PickingMode.Ignore };
            _haul.style.fontSize = 16;
            _haul.style.color = HaulColour;
            _haul.style.unityTextAlign = TextAnchor.MiddleCenter;
            _haul.style.marginTop = 2;
            _haul.style.textShadow = new TextShadow { color = new Color(0f, 0f, 0f, 0.8f), offset = new Vector2(1f, 1f), blurRadius = 2f };
            _root.Add(_haul);
            _time = 0f;
            Tick(0f);
        }

        /// <summary>A soft ellipse, brightest in the middle (tinted green by the element).</summary>
        // Fix round 1: a fuller glow (power 1.3, was 2.2) and a mote with a solid core (power 0.8, was 1.6).
        static Texture2D GlowTexture => s_glow != null ? s_glow : s_glow = MakeSoft(256, 64, 1.3f, "OvertimeGlow");
        static Texture2D MoteTexture => s_mote != null ? s_mote : s_mote = MakeSoft(16, 16, 0.8f, "OvertimeMote");

        static Texture2D MakeSoft(int w, int h, float power, string name)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave,
            };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = (x + 0.5f) / w * 2f - 1f, v = (y + 0.5f) / h * 2f - 1f;
                float d = Mathf.Clamp01(1f - Mathf.Sqrt(u * u + v * v));
                byte a = (byte)(Mathf.Pow(d, power) * 255f);
                px[y * w + x] = new Color32(255, 255, 255, a);
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }
    }
}
