using System;
using System.IO;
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
        public const string OnboardQuestion = "Start with the intro and onboarding?";
        public const string OnboardYes = "Yes, onboard me", OnboardSkip = "Skip it";
        public const string NewShiftQuestion = "Start a new shift? Your current run will be lost.";
        public const string ContinueName = "Title_Continue", NewShiftName = "Title_NewShift", OptionsName = "Title_Options", QuitName = "Title_Quit";
        public const string Tagline = "Every night, the dead get a fresh start. So do you.";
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
        Button _continue, _newShift, _options, _quit;
        Label _continueLine;
        OptionsView _optionsView;
        SaveData _save;
        VideoPlayer _video;
        RenderTexture _videoTexture;
        Texture2D _shadeTexture;
        bool _leaving, _loadStarted, _videoShowing;
        string _targetScene = GameScene;
        float _fadeTime;
        int _lastMoveFrame = -1;

        public bool HasSave => _save != null;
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

        /// <summary>"Night 4 · 1 h 12 m": the night to play next and the time played (hours only once there is one).</summary>
        public static string ContinueLineFor(int nextNight, double playSeconds)
        {
            long minutes = (long)Math.Max(0.0, Math.Floor(playSeconds / 60.0));
            long h = minutes / 60, m = minutes % 60;
            return h > 0 ? $"Night {nextNight} · {h} h {m} m" : $"Night {nextNight} · {m} m";
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Active = null;
            SceneLoader = null;
            ForceWebGL = null;
        }

        void Awake() => _doc = GetComponent<UIDocument>();

        void OnEnable() => Active = this;

        void OnDisable()
        {
            if (Active == this) Active = null;
        }

        void Start()
        {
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
            // A bad save is set aside by TryRead; one from the other edition is left alone but not offered.
            if (SaveStore.TryRead(out var d) == LoadResult.Ok && RunSaver.Matches(d)) _save = d;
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
            if (_save != null) ConfirmDialog.Show(_ui, NewShiftQuestion, "New Shift", "Keep It", AskOnboard);
            else AskOnboard();
        }

        /// <summary>After the overwrite confirm (when there is one): intro and onboarding, or straight to the Graveyard. Esc leaves the menu as it was.</summary>
        void AskOnboard()
        {
            if (_leaving) return;
            ConfirmDialog.Show(_ui, OnboardQuestion, OnboardYes, OnboardSkip, () => StartNewRun(true), () => StartNewRun(false), focusYes: true, dangerYes: false);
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
            MenuStyle.UseMenuFont(_ui);
            _root.Add(_ui);

            _column = new VisualElement { name = "Title_Column" };
            _column.AddToClassList("gs-title-column");
            _ui.Add(_column);

            var logo = new VisualElement();
            logo.AddToClassList("gs-title-logo");
            _column.Add(logo);
            logo.Add(LogoLine("THE GRAVEYARD", "gs-title-logo-top"));
            logo.Add(LogoLine("SHIFT", "gs-title-logo-big"));
            var tagline = new Label(Tagline);
            tagline.AddToClassList("gs-title-tagline");
            _column.Add(tagline);

            var menu = new VisualElement();
            menu.AddToClassList("gs-title-menu");
            _column.Add(menu);
            _continue = Item(menu, "Continue", ContinueName, ContinueRun);
            _continueLine = new Label(_save != null ? ContinueLineFor(_save.nextNight, _save.playSeconds) : "") { name = "Title_ContinueLine" };
            _continueLine.AddToClassList("gs-title-line");
            menu.Add(_continueLine);
            _newShift = Item(menu, "New Shift", NewShiftName, NewShift);
            _options = Item(menu, "Options", OptionsName, OpenOptions);
            _quit = Item(menu, "Quit", QuitName, QuitGame);

            if (_save == null)
            {
                _continue.style.display = DisplayStyle.None;
                _continueLine.style.display = DisplayStyle.None;
            }
            if (IsWebGL) _quit.style.display = DisplayStyle.None;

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

        static Button Item(VisualElement parent, string text, string name, Action click)
        {
            var b = new Button(click) { name = name, text = "" };
            b.AddToClassList("gs-title-item");
            var left = new VisualElement { pickingMode = PickingMode.Ignore };
            left.AddToClassList("gs-title-mark");
            var label = new Label(text) { pickingMode = PickingMode.Ignore };
            label.AddToClassList("gs-title-item-text");
            var right = new VisualElement { pickingMode = PickingMode.Ignore };
            right.AddToClassList("gs-title-mark");
            b.Add(left);
            b.Add(label);
            b.Add(right);
            b.RegisterCallback<PointerEnterEvent>(_ => { if (b.enabledInHierarchy) b.Focus(); });
            parent.Add(b);
            return b;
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
