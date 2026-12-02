using UnityEngine;
using UnityEngine.UIElements;

namespace GraveyardShift.UI
{
    /// <summary>
    /// The top-centre prompt: one line that breathes slowly in scale and alpha over a very light haze with small motes
    /// drifting through it. It carries whichever line the HUD gives it (cached strings): in overtime "Return to the
    /// crypt to end your shift" (owner's overtime redesign, 2026-11-21) with the haul line ("3 lying · 5 on the way",
    /// <see cref="GreyboxHud.OvertimeLine"/>) small in the top right corner; in the Day "Climb the crypt stairs to start
    /// Night N" (playtest 4, owner 2026-11-21: "should be same as the message to go down the stairs, top middle pulsing
    /// w/ effects. The green glow it has should be removed replaced with some small particles and a very light haze
    /// behind"). So there is no green glow any more: no green mist, no green text shadow; behind the text a single
    /// feathered, near-neutral dark wash at low alpha (just enough for the text to read on bright sky) and 16 motes of
    /// 2-4 px with a faint necro-green tint. Text 18 px in a 420 px box. UI Toolkit, built once in code on the upgrade
    /// tree's panel (so batch-mode tests can render it into a RenderTexture; IMGUI never draws in batch); the haze and
    /// mote textures are made in code. No lights. <see cref="Tick"/> animates with struct styles only and
    /// <see cref="Show"/> sets a label's text only when the (cached) string it is handed is a different one, so neither
    /// allocates per frame. <see cref="GreyboxHud"/> shows and hides it (hidden while paused, the shop or the report is open).
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class OvertimePrompt : MonoBehaviour
    {
        /// <summary>The overtime line.</summary>
        public static string Text => Core.Localization.Loc.Get("hud.prompt.overtime");

        static readonly Color TextColour = new(0.93f, 0.97f, 0.92f);
        static readonly Color HazeTint = new(0.05f, 0.055f, 0.065f); // near-neutral dark: no saturated green
        static readonly Color MoteTint = new(0.78f, 0.95f, 0.76f);    // a faint necro-green
        static readonly Color HaulColour = new(0.82f, 0.9f, 0.84f);
        public const int MoteCount = 16;
        public const float MaxMoteSize = 4f;
        /// <summary>The haze's opacity never goes above this (barely there).</summary>
        public const float MaxHazeOpacity = 0.3f;
        // Playtest 2026-11-22 (owner: "should have more of a pulse. Maybe some green dropshadow or a bit of a glow (... the
        // old one was too obstructive/aggressive)"): a quicker, deeper breath and a soft green drop shadow under the
        // text that swells with it. The shadow is small and below the glyphs, never a halo round them.
        const float PulseHz = 0.8f;
        /// <summary>How far the box scales up at the top of a breath (1 + this).</summary>
        public const float PulseScale = 0.07f;
        /// <summary>The drop shadow's green at the top of a breath; its alpha never goes above <see cref="MaxShadowAlpha"/>.</summary>
        public static readonly Color ShadowGreen = new(0.36f, 0.92f, 0.46f);
        public const float MaxShadowAlpha = 0.6f;
        const float BoxWidth = 420f, BoxHeight = 52f;
        const float HazeWidth = 460f, HazeHeight = 84f; // wider than the box: its feathered edges spill past the text
        const float HaulFont = 13f, HaulMargin = 16f;

        UIDocument _doc;
        VisualElement _root, _pulse, _haze;
        Label _label, _haul, _warm;
        readonly VisualElement[] _motes = new VisualElement[MoteCount];
        float _time;
        static Texture2D s_haze, s_mote;

        /// <summary>Rule 6: every static is reset on Play entry (no domain reload). The code-made textures are rebuilt on demand.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        internal static void ResetStatics()
        {
            if (s_haze != null) Object.DestroyImmediate(s_haze);
            if (s_mote != null) Object.DestroyImmediate(s_mote);
            s_haze = s_mote = null;
        }

        public bool IsShown { get; private set; }
        /// <summary>The prompt's label (for tests and shots).</summary>
        public Label Label => _label;
        /// <summary>The overtime haul line (top right; empty outside overtime).</summary>
        public Label HaulLabel => _haul;
        public VisualElement Root => _root;
        /// <summary>The prompt's own box (haze, motes and text), top centre.</summary>
        public VisualElement Box => _pulse;
        /// <summary>The haze behind the text.</summary>
        public VisualElement Haze => _haze;
        /// <summary>The motes drifting through it.</summary>
        public VisualElement[] Motes => _motes;

        void Awake() => _doc = GetComponent<UIDocument>();

        void OnEnable()
        {
            // UI Toolkit rebuilds the document's root when it is enabled again: build afresh.
            _root = null;
        }

        /// <summary>The overtime prompt (kept for callers that only show and hide it).</summary>
        public void Show(bool on, string haulLine = null) => Show(on, Text, haulLine);

        /// <summary>
        /// Show <paramref name="text"/> (or hide); the haul line top right (null = none). Pass cached strings: a label's
        /// text is set only when the string handed in is a different object, so a steady call allocates nothing.
        /// </summary>
        public void Show(bool on, string text, string haulLine)
        {
            if (on) Build();
            if (_root == null) return;
            if (on != IsShown)
            {
                IsShown = on;
                _root.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
                if (on) _time = 0f;
            }
            if (!on) return;
            if (text != null && !ReferenceEquals(text, _label.text)) _label.text = text;
            string haul = haulLine ?? "";
            if (!ReferenceEquals(haul, _haul.text)) _haul.text = haul;
        }

        int _prewarmFrames;

        /// <summary>
        /// Draws the prompt once, invisible, at load (Task 4, the 60 fps floor): its first showing used to make the text
        /// system load the font face and rasterise the bold glyphs on the timer's last frame (about 50 ms in the
        /// editor profile, part of a 100 ms overtime frame). A transparent warm-up label holds the overtime line and a
        /// sample haul line (the Day line may already be showing in the real label), removed after two frames.
        /// </summary>
        void Start()
        {
            Build();
            if (_root == null) return;
            _warm = new Label(Text + "\n" + Core.Localization.Loc.Get("hud.haul.none") + " " + Core.Localization.Loc.Get("hud.prompt.day") + " 0123456789")
                { name = "Warmup", pickingMode = PickingMode.Ignore };
            _warm.style.position = Position.Absolute;
            _warm.style.fontSize = 18;
            _warm.style.unityFontStyleAndWeight = FontStyle.Bold;
            _warm.style.opacity = 0f;
            _pulse.Add(_warm);
            if (!IsShown)
            {
                _root.style.opacity = 0f;
                _root.style.display = DisplayStyle.Flex;
            }
            _prewarmFrames = 2;
        }

        void Update()
        {
            if (_prewarmFrames > 0 && --_prewarmFrames == 0 && _root != null)
            {
                _root.style.opacity = 1f;
                if (!IsShown) _root.style.display = DisplayStyle.None;
                _warm?.RemoveFromHierarchy();
                _warm = null;
            }
            if (IsShown) Tick(Time.unscaledDeltaTime);
        }

        /// <summary>One frame of the breath, the haze and the motes (struct styles only: no allocation).</summary>
        public void Tick(float dt)
        {
            if (_root == null) return;
            _time += dt;
            float breath = 0.5f + 0.5f * Mathf.Sin(_time * PulseHz * Mathf.PI * 2f);
            float s = 1f + PulseScale * breath;
            _pulse.style.scale = new StyleScale(new Scale(new Vector3(s, s, 1f)));
            _label.style.opacity = 0.72f + 0.28f * breath;
            var shadow = ShadowGreen;
            shadow.a = Mathf.Lerp(0.3f, MaxShadowAlpha, breath);
            _label.style.textShadow = new TextShadow { color = shadow, offset = new Vector2(0f, 2f), blurRadius = 3f + 3f * breath };
            _haze.style.opacity = MaxHazeOpacity - 0.06f * breath; // 0.24-0.3: breathes against the text, barely
            for (int i = 0; i < MoteCount; i++)
            {
                // Each mote drifts sideways behind the text, rising a little, and fades in and out on its own period
                // and lane (no RNG: fixed hashes).
                float period = 3.1f + 0.37f * i;
                float t = Mathf.Repeat(_time / period + i * 0.137f, 1f);
                float dir = (i & 1) == 0 ? 1f : -1f;
                float lane = Mathf.Repeat(i * 0.3819f, 1f) - 0.5f;
                float x = lane * (HazeWidth * 0.85f) + dir * (t - 0.5f) * 50f + Mathf.Sin(_time * (0.9f + 0.13f * i) + i) * 5f;
                float y = (Mathf.Repeat(i * 0.618f, 1f) - 0.5f) * (HazeHeight * 0.6f) - t * 18f;
                var m = _motes[i];
                m.style.translate = new StyleTranslate(new Translate(new Length(x, LengthUnit.Pixel), new Length(y, LengthUnit.Pixel)));
                m.style.opacity = 0.75f * Mathf.Sin(t * Mathf.PI);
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
            _pulse.style.width = BoxWidth; _pulse.style.minHeight = BoxHeight; // grows when a longer language wraps the line
            _root.Add(_pulse);

            _haze = new VisualElement { name = "Haze", pickingMode = PickingMode.Ignore };
            _haze.style.position = Position.Absolute;
            _haze.style.width = HazeWidth; _haze.style.height = HazeHeight;
            _haze.style.left = (BoxWidth - HazeWidth) * 0.5f; _haze.style.top = (BoxHeight - HazeHeight) * 0.5f;
            _haze.style.backgroundImage = Background.FromTexture2D(HazeTexture);
            _haze.style.unityBackgroundImageTintColor = HazeTint;
            _pulse.Add(_haze);

            for (int i = 0; i < MoteCount; i++)
            {
                var m = new VisualElement { name = "Mote", pickingMode = PickingMode.Ignore };
                float size = 2f + (i % 3); // 2-4 px
                m.style.position = Position.Absolute;
                m.style.width = size; m.style.height = size;
                m.style.left = BoxWidth * 0.5f - size * 0.5f; m.style.top = BoxHeight * 0.5f - size * 0.5f;
                m.style.backgroundImage = Background.FromTexture2D(MoteTexture);
                m.style.unityBackgroundImageTintColor = MoteTint;
                m.style.opacity = 0f;
                _pulse.Add(m);
                _motes[i] = m;
            }

            _label = new Label(Text) { name = "PromptText", pickingMode = PickingMode.Ignore };
            _label.style.fontSize = 18;
            _label.style.unityFontStyleAndWeight = FontStyle.Bold;
            _label.style.color = TextColour;
            _label.style.letterSpacing = 0.4f;
            _label.style.unityTextAlign = TextAnchor.MiddleCenter;
            _label.style.whiteSpace = WhiteSpace.Normal; // the Day line in a longer language takes two lines inside the box's 420 px
            _label.style.maxWidth = BoxWidth;
            _label.style.unityTextOutlineColor = new Color(0.02f, 0.02f, 0.03f, 0.85f);
            _label.style.unityTextOutlineWidth = 0.18f;
            _label.style.textShadow = new TextShadow { color = new Color(0f, 0f, 0f, 0.6f), offset = new Vector2(0f, 1f), blurRadius = 4f };
            _pulse.Add(_label);

            // The haul line: small, in the top right corner (out of the prompt's breath and scale).
            _haul = new Label("") { name = "HaulLine", pickingMode = PickingMode.Ignore };
            _haul.style.position = Position.Absolute;
            _haul.style.right = HaulMargin;
            _haul.style.top = -2;
            _haul.style.fontSize = HaulFont;
            _haul.style.color = HaulColour;
            _haul.style.unityTextAlign = TextAnchor.UpperRight;
            _haul.style.whiteSpace = WhiteSpace.NoWrap;
            _haul.style.textShadow = new TextShadow { color = new Color(0f, 0f, 0f, 0.85f), offset = new Vector2(1f, 1f), blurRadius = 2f };
            _root.Add(_haul);
            _time = 0f;
            Tick(0f);
        }

        static Texture2D HazeTexture => s_haze != null ? s_haze : s_haze = MakeHaze(256, 64, "PromptHaze");
        static Texture2D MoteTexture => s_mote != null ? s_mote : s_mote = MakeMote(16, "PromptMote");

        static Texture2D NewTexture(int w, int h, string name) => new(w, h, TextureFormat.RGBA32, false)
        {
            name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave,
        };

        /// <summary>A soft feathered ellipse, smooth all the way to zero at the rim (no wisps, no edge).</summary>
        static Texture2D MakeHaze(int w, int h, string name)
        {
            var tex = NewTexture(w, h, name);
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = (x + 0.5f) / w * 2f - 1f, v = (y + 0.5f) / h * 2f - 1f;
                float d = Mathf.Clamp01(1f - Mathf.Sqrt(u * u + v * v));
                float a = d * d * (3f - 2f * d);
                px[y * w + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        static Texture2D MakeMote(int size, string name)
        {
            var tex = NewTexture(size, size, name);
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size * 2f - 1f, v = (y + 0.5f) / size * 2f - 1f;
                float d = Mathf.Clamp01(1f - Mathf.Sqrt(u * u + v * v));
                px[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Pow(d, 0.8f) * 255f));
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }
    }
}
