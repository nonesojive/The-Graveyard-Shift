using System;
using System.IO;
using GraveyardShift.Core.Localization;
using GraveyardShift.Core.Save;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Progression;
using GraveyardShift.Gameplay.Save;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;
using UnityEngine.Video;

namespace GraveyardShift.UI
{
    /// <summary>
    /// The title screen (title/save/options Task 6), the first scene of every build. UI Toolkit, built in code at Start
    /// on the tree's panel settings with <c>GraveyardTheme.tss</c> (the <c>gs-title-*</c> classes).
    /// <para><b>Backdrop:</b> the browser demo (<see cref="Edition.IsDemo"/>) shows the painted still
    /// (<c>Art/Textures/UI/T_TitleStill.png</c>), scaled and cropped to the screen. The full game plays the night drift,
    /// <c>StreamingAssets/title_drift.mp4</c> (made by <c>TitleVideoCapture</c>), through a <see cref="VideoPlayer"/> that
    /// loops it with no audio track into a RenderTexture drawn as the background; the still stays underneath until the
    /// video's first frame, and for good if the video can't play. The video lives in this scene only.</para>
    /// <para><b>Menu</b> (top right over the sky, like <c>Review/title_draft/overlay.png</c>): "THE GRAVEYARD" over "SHIFT"
    /// in Creepster, the tagline in IM Fell English, then Continue (only for a readable save from this edition, with
    /// "Night N · H h M m" under it), New Shift (asks first when there is a run to lose), Options (the shared
    /// <see cref="OptionsView"/>) and Quit (not in the browser). The first item has the focus; arrows or W/S move,
    /// Enter, a click or the gamepad's A picks. A save that can't be read is set aside by <see cref="SaveStore.TryRead"/>
    /// and counts as none; so does one from the other edition (New Shift then overwrites it without asking).</para>
    /// <para><b>Leaving:</b> Continue or New Shift sets the <see cref="RunRequest"/>, fades to black and loads the
    /// Graveyard with <see cref="SceneManager.LoadSceneAsync(string)"/>. Settings and the audio bus are applied by the
    /// scene's <c>SettingsApplier</c>. <see cref="Update"/> does nothing (and allocates nothing) until the fade.</para>
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class TitleScreen : MonoBehaviour
    {
        public const string VideoFile = "title_drift.mp4";
        public const string GameScene = "Graveyard";
        public const string IntroScene = "Intro";
        public const string ContinueName = "Title_Continue", NewShiftName = "Title_NewShift", OptionsName = "Title_Options", FeedbackName = "Title_Feedback", QuitName = "Title_Quit";

        /// <summary>The questions and the tagline in the current language (properties: the text lives in the table).</summary>
        public static string OnboardQuestion => Loc.Get("menu.title.onboard.question");
        public static string NewShiftQuestion => Loc.Get("menu.title.newShift.confirm");
        public static string Tagline => Loc.Get("menu.title.tagline");
        public const float FadeSeconds = 0.45f;
        const int VideoWidth = 1280, VideoHeight = 720;

        public static TitleScreen Active { get; private set; }

        /// <summary>Test hook: replaces <see cref="SceneManager.LoadSceneAsync(string)"/> when leaving.</summary>
        public static Action<string> SceneLoader;

        /// <summary>Test hook: forces the "running in a browser" answer (Quit hidden, no Windows-only graphics).</summary>
        public static bool? ForceWebGL;

        static bool IsWebGL => ForceWebGL ?? Application.platform == RuntimePlatform.WebGLPlayer;

        [Tooltip("The shared input actions (for the key bindings in Options).")]
        [SerializeField] InputActionAsset actions;
        [Tooltip("The painted still: the demo's backdrop, and the full game's until the video's first frame.")]
        [SerializeField] Texture2D still;
        [Tooltip("Creepster (FA_Creepster): the title. The menu font (IM Fell English) comes from the theme, MenuStyle.")]
        [SerializeField] FontAsset titleFont;

        UIDocument _doc;
        VisualElement _root, _backdrop, _videoLayer, _ui, _column, _fade;
        Button _continue, _newShift, _options, _feedback, _quit;
        Label _continueLine;
        OptionsView _optionsView;
        FeedbackView _feedbackView;
        LocBinder _binder;
        SaveData _save;
        /// <summary>The slot holds a save from an older version of the job (not loadable): the title says so.</summary>
        bool _oldSave;
        Label _oldSaveLine;
        VideoPlayer _video;
        RenderTexture _videoTexture;
        Texture2D _shadeTexture;
        bool _leaving, _loadStarted, _videoShowing;
        string _targetScene = GameScene;
        float _fadeTime;
        int _lastMoveFrame = -1;

        public bool HasSave => _save != null;
        public bool HasOldSave => _oldSave;
        public Label OldSaveLine => _oldSaveLine;
        public bool UsesVideo => _video != null;
        /// <summary>True once the video's first frame is on screen (the still is only the fallback from then on).</summary>
        public bool VideoShowing => _videoShowing;
        public bool IsLeaving => _leaving;
        public VideoPlayer Video => _video;
        public Texture2D StillTexture => still;
        public VisualElement Root => _root;
        /// <summary>The bottom layer: the still (scale-and-crop).</summary>
        public VisualElement Backdrop => _backdrop;
        public Button ContinueButton => _continue;
        public Button NewShiftButton => _newShift;
        public Button OptionsButton => _options;
        public Button QuitButton => _quit;
        public Label ContinueLine => _continueLine;
        public OptionsView Options => _optionsView;
        public FeedbackView Feedback => _feedbackView;
        public Button FeedbackButton => _feedback;

        /// <summary>"Night 4 · 1 h 12 m": the night to play next and the time played (hours only once there is one), in the current language.</summary>
        public static string ContinueLineFor(int nextNight, double playSeconds)
        {
            long minutes = (long)Math.Max(0.0, Math.Floor(playSeconds / 60.0));
            long h = minutes / 60, m = minutes % 60;
            return h > 0
                ? Loc.Format("menu.title.continueInfo", ("night", nextNight), ("hours", h), ("minutes", m))
                : Loc.Format("menu.title.continueInfoShort", ("night", nextNight), ("minutes", m));
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Active = null;
            SceneLoader = null;
            ForceWebGL = null;
            ResetPlateTextures();
        }

        void Awake() => _doc = GetComponent<UIDocument>();

        void OnEnable() => Active = this;

        void OnDisable()
        {
            if (Active == this) Active = null;
        }

        // A coroutine so a WebGL build can wait for the language tables (LocBoot's preload) before the first build; elsewhere
        // Pending is never true and it runs through in the first frame, as before.
        System.Collections.IEnumerator Start()
        {
            while (GraveyardShift.Gameplay.Localization.LocBoot.Pending) yield return null;
            Time.timeScale = 1f;
            UnityEngine.Cursor.lockState = CursorLockMode.None;
            UnityEngine.Cursor.visible = true;
            if (actions != null) Rebinding.Load(actions);
            ReadSave();
            Build();
            if (!Edition.IsDemo) StartVideo();
            FocusFirst();
        }

        void OnDestroy()
        {
            _binder?.Dispose();
            if (_video != null)
            {
                _video.prepareCompleted -= OnVideoPrepared;
                _video.frameReady -= OnVideoFirstFrame;
                _video.errorReceived -= OnVideoError;
                _video.Stop();
            }
            if (_videoTexture != null)
            {
                _videoTexture.Release();
                Destroy(_videoTexture);
            }
            if (_shadeTexture != null) Destroy(_shadeTexture);
        }

        void Update()
        {
            if (!_leaving || _loadStarted) return;
            _fadeTime += Time.unscaledDeltaTime;
            float a = Mathf.Clamp01(_fadeTime / FadeSeconds);
            _fade.style.opacity = a;
            if (a < 1f) return;
            _loadStarted = true;
            if (SceneLoader != null) SceneLoader(_targetScene);
            else SceneManager.LoadSceneAsync(_targetScene);
        }

        // ───────────────────────── the save ─────────────────────────

        void ReadSave()
        {
            _save = null;
            _oldSave = false;
            // A bad save is set aside by TryRead; one from the other edition is left alone but not offered; one from an
            // older version of the job (before orders and ranks) is left alone and explained, never loaded.
            var result = SaveStore.TryRead(out var d);
            if (result == LoadResult.Ok && RunSaver.Matches(d)) _save = d;
            else if (result == LoadResult.TooOld) _oldSave = true;
        }

        // ───────────────────────── the menu ─────────────────────────

        public void ContinueRun()
        {
            if (_leaving || _save == null) return;
            RunRequest.Continue(_save);
            Leave();
        }

        public void NewShift()
        {
            if (_leaving) return;
            if (_save != null) ConfirmDialog.ShowKeys(_ui, L.Key("menu.title.newShift.confirm"), L.Key("menu.title.newShift.yes"), L.Key("menu.title.newShift.no"), AskOnboard);
            else AskOnboard();
        }

        /// <summary>After the overwrite confirm (when there is one): intro and onboarding, or straight to the Graveyard. Esc leaves the menu as it was.</summary>
        void AskOnboard()
        {
            if (_leaving) return;
            ConfirmDialog.ShowKeys(_ui, L.Key("menu.title.onboard.question"), L.Key("menu.title.onboard.yes"), L.Key("menu.title.onboard.skip"),
                () => StartNewRun(true), () => StartNewRun(false), focusYes: true, dangerYes: false);
        }

        void StartNewRun(bool onboard)
        {
            if (_leaving) return;
            RunRequest.StartNew(0, onboard);
            _targetScene = onboard ? IntroScene : GameScene;
            Leave();
        }

        public void OpenOptions()
        {
            if (_leaving || _optionsView == null || _optionsView.IsOpen) return;
            _column.style.display = DisplayStyle.None;
            _optionsView.Open(() =>
            {
                _column.style.display = DisplayStyle.Flex;
                _root?.schedule.Execute(() => { if (!_leaving) _options.Focus(); }).StartingIn(0);
            });
        }

        /// <summary>The feedback form (owner, 2026-11-25): no screenshot here, the title has no world to show.</summary>
        public void OpenFeedback()
        {
            if (_leaving || _feedbackView == null || _feedbackView.IsOpen || (_optionsView != null && _optionsView.IsOpen)) return;
            _column.style.display = DisplayStyle.None;
            _feedbackView.Open(() =>
            {
                _column.style.display = DisplayStyle.Flex;
                _root?.schedule.Execute(() => { if (!_leaving) _feedback.Focus(); }).StartingIn(0);
            }, null);
        }

        public void QuitGame()
        {
            if (_leaving || IsWebGL) return;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        void Leave()
        {
            _leaving = true;
            _root?.panel?.focusController?.focusedElement?.Blur();
            _fade.style.display = DisplayStyle.Flex; // also swallows clicks from here on
            _fade.style.opacity = 0f;
        }

        void FocusFirst()
        {
            var first = _save != null ? _continue : _newShift;
            first.Focus();
            _root.schedule.Execute(() =>
            {
                if (!_leaving && !(_optionsView?.IsOpen ?? false) && !ConfirmDialog.IsShowing(_ui)) first.Focus();
            }).StartingIn(0);
        }

        /// <summary>Up/down (arrows, W/S, the stick or d-pad) steps through the items that show, wrapping round.</summary>
        void Step(int dir)
        {
            if (_lastMoveFrame == Time.frameCount) return; // the same press as a key and as a navigation event
            _lastMoveFrame = Time.frameCount;
            var items = _column.Query<Button>(className: "gs-title-item").ToList();
            items.RemoveAll(b => b.resolvedStyle.display == DisplayStyle.None || b.style.display == DisplayStyle.None);
            if (items.Count == 0) return;
            var focused = _root.panel?.focusController?.focusedElement as Button;
            int i = items.IndexOf(focused);
            i = i < 0 ? 0 : (i + dir + items.Count) % items.Count;
            items[i].Focus();
        }

        // ───────────────────────── building ─────────────────────────

        void Build()
        {
            if (_doc == null) _doc = GetComponent<UIDocument>();
            _root = _doc.rootVisualElement;
            _root.Clear();
            _binder?.Dispose();
            _binder = new LocBinder();
            _root.RegisterCallback<DetachFromPanelEvent>(_ => _binder?.Dispose()); // the scene is leaving
            _root.style.position = Position.Absolute;
            _root.style.left = 0; _root.style.right = 0; _root.style.top = 0; _root.style.bottom = 0;
            _root.style.backgroundColor = Color.black;

            _backdrop = Fill("Title_Backdrop");
            if (still != null) _backdrop.style.backgroundImage = new StyleBackground(still);
            Cover(_backdrop);
            _root.Add(_backdrop);

            _videoLayer = Fill("Title_Video");
            Cover(_videoLayer);
            _videoLayer.style.display = DisplayStyle.None;
            _root.Add(_videoLayer);

            // A soft dark ramp under the title column, so the type reads over any frame.
            var shade = Fill("Title_Shade");
            _shadeTexture = ShadeTexture();
            shade.style.backgroundImage = new StyleBackground(_shadeTexture);
            shade.style.backgroundSize = new BackgroundSize(Length.Percent(100), Length.Percent(100));
            _root.Add(shade);

            // The menu, Options and the question all live under this layer and inherit the menus' font from it.
            _ui = Fill("Title_UI");
            MenuStyle.UseMenuFont(_ui); MenuStyle.UseMenuSounds(_ui);
            _root.Add(_ui);

            _column = new VisualElement { name = "Title_Column" };
            _column.AddToClassList("gs-title-column");
            _ui.Add(_column);

            var logo = new VisualElement();
            logo.AddToClassList("gs-title-logo");
            _column.Add(logo);
            // The logo is the game's name in its own display font (Creepster): a brand, not table text.
            logo.Add(LogoLine("THE GRAVEYARD", "gs-title-logo-top"));
            logo.Add(LogoLine("SHIFT", "gs-title-logo-big"));
            var tagline = new Label();
            tagline.AddToClassList("gs-title-tagline");
            _binder.Bind(tagline, L.Key("menu.title.tagline"));
            _column.Add(tagline);

            var menu = new VisualElement();
            menu.AddToClassList("gs-title-menu");
            _column.Add(menu);
            _continue = Item(menu, L.Key("menu.title.continue"), ContinueName, ContinueRun);
            _continueLine = new Label { name = "Title_ContinueLine" };
            _binder.BindText(_continueLine, () => _save != null ? ContinueLineFor(_save.nextNight, _save.playSeconds) : "");
            _continueLine.AddToClassList("gs-title-line");
            menu.Add(_continueLine);
            _newShift = Item(menu, L.Key("menu.title.newShift"), NewShiftName, NewShift);
            _options = Item(menu, L.Key("menu.title.options"), OptionsName, OpenOptions);
            _feedback = Item(menu, L.Key("menu.title.feedback"), FeedbackName, OpenFeedback);
            _quit = Item(menu, L.Key("menu.title.quit"), QuitName, QuitGame);

            if (_save == null)
            {
                _continue.style.display = DisplayStyle.None;
                _continueLine.style.display = DisplayStyle.None;
            }
            if (IsWebGL) _quit.style.display = DisplayStyle.None;

            // Only an old-version file on disk: no Continue, and a line under the menu says why.
            _oldSaveLine = new Label { name = "Title_OldSaveLine", pickingMode = PickingMode.Ignore };
            _binder.Bind(_oldSaveLine, L.Key("title.old_save"));
            _oldSaveLine.AddToClassList("gs-title-line");
            _oldSaveLine.style.marginTop = 12;
            menu.Add(_oldSaveLine);
            if (!_oldSave) _oldSaveLine.style.display = DisplayStyle.None;

            _column.RegisterCallback<NavigationMoveEvent>(e =>
            {
                if (e.direction == NavigationMoveEvent.Direction.Up) { Step(-1); e.StopPropagation(); }
                else if (e.direction == NavigationMoveEvent.Direction.Down) { Step(1); e.StopPropagation(); }
            });
            _column.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.W || e.keyCode == KeyCode.UpArrow) { Step(-1); e.StopPropagation(); }
                else if (e.keyCode == KeyCode.S || e.keyCode == KeyCode.DownArrow) { Step(1); e.StopPropagation(); }
            });

            _optionsView = new OptionsView(_ui, actions != null ? actions : PlayerInputAdapter.SharedActions, !IsWebGL);
            _feedbackView = new FeedbackView(_ui);

            _fade = Fill("Title_Fade");
            _fade.style.backgroundColor = Color.black;
            _fade.style.opacity = 0f;
            _fade.style.display = DisplayStyle.None;
            _fade.pickingMode = PickingMode.Position;
            _root.Add(_fade);
        }

        static VisualElement Fill(string name)
        {
            var e = new VisualElement { name = name, pickingMode = PickingMode.Ignore };
            e.style.position = Position.Absolute;
            e.style.left = 0; e.style.right = 0; e.style.top = 0; e.style.bottom = 0;
            return e;
        }

        /// <summary>Scale-and-crop: the image covers the element, centred, its aspect kept.</summary>
        static void Cover(VisualElement e)
        {
            e.style.backgroundSize = BackgroundPropertyHelper.ConvertScaleModeToBackgroundSize(ScaleMode.ScaleAndCrop);
            e.style.backgroundPositionX = BackgroundPropertyHelper.ConvertScaleModeToBackgroundPosition(ScaleMode.ScaleAndCrop);
            e.style.backgroundPositionY = BackgroundPropertyHelper.ConvertScaleModeToBackgroundPosition(ScaleMode.ScaleAndCrop);
            e.style.backgroundRepeat = BackgroundPropertyHelper.ConvertScaleModeToBackgroundRepeat(ScaleMode.ScaleAndCrop);
        }

        Label LogoLine(string text, string cls)
        {
            var l = new Label(text) { pickingMode = PickingMode.Ignore };
            l.AddToClassList("gs-title-logo-line");
            l.AddToClassList(cls);
            if (titleFont != null) l.style.unityFontDefinition = new StyleFontDefinition(FontDefinition.FromSDFFont(titleFont));
            return l;
        }

        Button Item(VisualElement parent, string key, string name, Action click)
        {
            var b = new Button(click) { name = name, text = "" };
            // Playtest 2026-11-22 (owner: "hover highlight ... currently just a grey/white box. Maybe like a gravestone
            // textured backplate with a slight green glow"): the theme's own button look (its grey hover and focus box)
            // is dropped, and a carved stone plate with a soft green glow behind it shows on the focused item (hover
            // focuses, so it is the same item). Both fade in through the theme (gs-title-plate, gs-title-glow).
            b.RemoveFromClassList(Button.ussClassName);
            b.AddToClassList("gs-title-item");
            var glow = new VisualElement { name = "Glow", pickingMode = PickingMode.Ignore };
            glow.AddToClassList("gs-title-glow");
            glow.style.backgroundImage = Background.FromTexture2D(GlowTexture);
            b.Add(glow);
            var plate = new VisualElement { name = "Plate", pickingMode = PickingMode.Ignore };
            plate.AddToClassList("gs-title-plate");
            plate.style.backgroundImage = Background.FromTexture2D(PlateTexture);
            b.Add(plate);
            var left = new VisualElement { pickingMode = PickingMode.Ignore };
            left.AddToClassList("gs-title-mark");
            var label = new Label { pickingMode = PickingMode.Ignore };
            label.AddToClassList("gs-title-item-text");
            label.AddToClassList(LocBinder.FitClass);
            _binder.Bind(label, key);
            var right = new VisualElement { pickingMode = PickingMode.Ignore };
            right.AddToClassList("gs-title-mark");
            b.Add(left);
            b.Add(label);
            b.Add(right);
            b.RegisterCallback<PointerEnterEvent>(_ => { if (b.enabledInHierarchy) b.Focus(); });
            parent.Add(b);
            return b;
        }

        static Texture2D s_plate, s_glow;

        /// <summary>The code-made plate and glow textures, rebuilt on demand (from <see cref="ResetStatics"/>).</summary>
        static void ResetPlateTextures()
        {
            if (s_plate != null) UnityEngine.Object.DestroyImmediate(s_plate);
            if (s_glow != null) UnityEngine.Object.DestroyImmediate(s_glow);
            s_plate = s_glow = null;
        }

        /// <summary>The focused item's backplate: a carved headstone slab (made once, in code).</summary>
        public static Texture2D PlateTexture => s_plate != null ? s_plate : s_plate = MakePlate(384, 72);
        /// <summary>The soft green glow behind the plate (made once, in code; tinted by the theme).</summary>
        public static Texture2D GlowTexture => s_glow != null ? s_glow : s_glow = MakeGlow(256, 64);

        static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 2147483647);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
            }
        }

        /// <summary>Smooth value noise at (x, y) with cells of <paramref name="cell"/> pixels.</summary>
        static float Noise(float x, float y, float cell, int seed)
        {
            x /= cell; y /= cell;
            int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y);
            float fx = x - xi, fy = y - yi;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            float a = Mathf.Lerp(Hash(xi, yi, seed), Hash(xi + 1, yi, seed), fx);
            float b = Mathf.Lerp(Hash(xi, yi + 1, seed), Hash(xi + 1, yi + 1, seed), fx);
            return Mathf.Lerp(a, b, fy);
        }

        /// <summary>
        /// A weathered grey-violet stone slab: a low arch along the top like a headstone's shoulder, chamfered lower
        /// corners, a lit upper bevel and a shadowed lower one, mottling, specks, two hairline cracks and moss at the
        /// foot. Transparent outside the slab. Deterministic (hashed noise, no RNG).
        /// </summary>
        static Texture2D MakePlate(int w, int h)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                name = "TitlePlate", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave,
            };
            var px = new Color32[w * h];
            var stone = new Color(0.33f, 0.32f, 0.37f);
            var light = new Color(0.52f, 0.5f, 0.56f);
            var dark = new Color(0.17f, 0.16f, 0.2f);
            var moss = new Color(0.27f, 0.36f, 0.22f);
            const float chamfer = 9f, bevel = 4f, arch = 7f;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                // y = 0 is the bottom row. Distance inside the slab's outline (top edge arched).
                float u = (x + 0.5f) / w * 2f - 1f;
                float top = h - 1 - arch * (u * u);               // the shoulder: highest in the middle
                float dTop = top - y, dBottom = y, dLeft = x, dRight = w - 1 - x;
                float dCornerL = (x + y) - chamfer, dCornerR = ((w - 1 - x) + y) - chamfer;
                float inside = Mathf.Min(Mathf.Min(dTop, dBottom), Mathf.Min(Mathf.Min(dLeft, dRight), Mathf.Min(dCornerL, dCornerR) * 0.7071f));
                if (inside < -0.5f) { px[y * w + x] = new Color32(0, 0, 0, 0); continue; }
                float alpha = Mathf.Clamp01(inside + 0.5f);

                float mottle = Noise(x, y, 22f, 3) * 0.6f + Noise(x, y, 7f, 5) * 0.4f;
                var c = Color.Lerp(stone * 0.85f, stone * 1.12f, mottle);
                float speck = Hash(x, y, 9);
                if (speck > 0.985f) c = Color.Lerp(c, light, 0.5f);
                else if (speck < 0.012f) c = Color.Lerp(c, dark, 0.6f);
                // Bevel: lit along the arched top and the left, shadowed along the bottom and the right.
                if (dTop < bevel || dLeft < bevel) c = Color.Lerp(c, light, 0.55f * (1f - Mathf.Min(dTop, dLeft) / bevel));
                if (dBottom < bevel || dRight < bevel) c = Color.Lerp(c, dark, 0.6f * (1f - Mathf.Min(dBottom, dRight) / bevel));
                // Two hairline cracks (fixed polylines).
                float crack1 = Mathf.Abs(y - (h * 0.62f - (x - w * 0.12f) * 0.35f + Mathf.Sin(x * 0.4f) * 1.2f));
                if (x > w * 0.08f && x < w * 0.2f && crack1 < 0.8f) c = Color.Lerp(c, dark, 0.7f);
                float crack2 = Mathf.Abs(y - (h * 0.3f + (x - w * 0.8f) * 0.5f + Mathf.Sin(x * 0.5f) * 1f));
                if (x > w * 0.8f && x < w * 0.9f && crack2 < 0.7f) c = Color.Lerp(c, dark, 0.65f);
                // Moss creeping along the foot.
                float m = Noise(x, y, 9f, 11) - y / (h * 0.45f);
                if (m > 0.2f) c = Color.Lerp(c, moss, Mathf.Clamp01((m - 0.2f) * 2.2f) * 0.75f);
                c.a = alpha;
                px[y * w + x] = c;
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        /// <summary>A soft feathered ellipse, white (the theme tints it green).</summary>
        static Texture2D MakeGlow(int w, int h)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                name = "TitleGlow", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave,
            };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = (x + 0.5f) / w * 2f - 1f, v = (y + 0.5f) / h * 2f - 1f;
                float d = Mathf.Clamp01(1f - Mathf.Sqrt(u * u + v * v));
                px[y * w + x] = new Color32(255, 255, 255, (byte)(d * d * 255f));
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        /// <summary>A horizontal ramp, clear on the left half, darkening toward the right edge (made once).</summary>
        static Texture2D ShadeTexture()
        {
            const int w = 256;
            var t = new Texture2D(w, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "TitleShade" };
            var px = new Color32[w];
            for (int x = 0; x < w; x++)
            {
                float u = x / (w - 1f);
                float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.34f, 0.86f, u)) * 0.66f;
                px[x] = new Color32(6, 6, 14, (byte)(a * 255f));
            }
            t.SetPixels32(px);
            t.Apply(false, true);
            return t;
        }

        // ───────────────────────── the video ─────────────────────────

        void StartVideo()
        {
            _videoTexture = new RenderTexture(VideoWidth, VideoHeight, 0, RenderTextureFormat.ARGB32) { name = "TitleDrift" };
            _videoTexture.Create();
            var go = new GameObject("TitleVideo");
            go.transform.SetParent(transform, false);
            _video = go.AddComponent<VideoPlayer>();
            _video.playOnAwake = false;
            _video.source = VideoSource.Url;
            _video.url = Path.Combine(Application.streamingAssetsPath, VideoFile);
            _video.isLooping = true;
            _video.audioOutputMode = VideoAudioOutputMode.None;
            _video.renderMode = VideoRenderMode.RenderTexture;
            _video.targetTexture = _videoTexture;
            _video.skipOnDrop = true;
            _video.waitForFirstFrame = true;
            _video.sendFrameReadyEvents = true; // only until the first frame
            _video.prepareCompleted += OnVideoPrepared;
            _video.frameReady += OnVideoFirstFrame;
            _video.errorReceived += OnVideoError;
            _video.Prepare();
        }

        void OnVideoPrepared(VideoPlayer v) => v.Play();

        void OnVideoFirstFrame(VideoPlayer v, long frame)
        {
            v.frameReady -= OnVideoFirstFrame;
            v.sendFrameReadyEvents = false;
            if (_videoLayer == null) return;
            _videoLayer.style.backgroundImage = new StyleBackground(Background.FromRenderTexture(_videoTexture));
            _videoLayer.style.display = DisplayStyle.Flex;
            _videoShowing = true;
        }

        void OnVideoError(VideoPlayer v, string message)
        {
            Debug.LogWarning("Title: the drift video can't play, keeping the still: " + message);
            _videoShowing = false;
            if (_videoLayer != null) _videoLayer.style.display = DisplayStyle.None;
            v.Stop();
        }
    }
}
