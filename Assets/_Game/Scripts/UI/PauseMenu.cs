using System;
using GraveyardShift.Core.Localization;
using GraveyardShift.Core.Night;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Save;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace GraveyardShift.UI
{
    /// <summary>
    /// The Esc menu (title/save/options Task 5; it replaces the IMGUI settings panel): Resume, Options, Return to Menu and
    /// Quit (Quit is Windows only). UI Toolkit, built in code on first use, in its own <see cref="UIDocument"/> under
    /// <c>Systems/PauseMenu</c> that sorts above the tree's, the paper's and the prompt's. Open, it freezes the game with
    /// <c>Time.timeScale = 0</c> (the clock, minions and the stroke timer stop; UI Toolkit runs on unscaled time) and
    /// <see cref="GreyboxHud"/> frees the cursor because <see cref="IsOpen"/> blocks input; Resume gives the time and the lock
    /// back. Mid-night, Return to Menu and Quit first ask "Leave now? Tonight's work is lost."; in the Day and the Report
    /// they save (<see cref="RunSaver.Save"/>) and go. Closed, it is <c>display:none</c> and has no per-frame code at all
    /// (the HUD reads the Pause action and calls <see cref="Back"/>).
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class PauseMenu : MonoBehaviour
    {
        public const string ResumeName = "Pause_Resume", OptionsName = "Pause_Options", FeedbackName = "Pause_Feedback", ReturnName = "Pause_Return", QuitName = "Pause_Quit";

        /// <summary>The "Leave now?" question in the current language (a property: the text lives in the table).</summary>
        public static string LeaveText => Loc.Get("menu.pause.leave");

        public static PauseMenu Active { get; private set; }

        /// <summary>Test hook: replaces <see cref="SceneManager.LoadScene(string)"/> when leaving.</summary>
        public static Action<string> SceneLoader;

        /// <summary>Test hook: forces the "running in a browser" answer (Quit hidden, no Windows-only graphics).</summary>
        public static bool? ForceWebGL;

        static bool IsWebGL => ForceWebGL ?? Application.platform == RuntimePlatform.WebGLPlayer;

        [Tooltip("The shared input actions (for the key bindings in Options). Without it the player adapter's are used.")]
        [SerializeField] InputActionAsset actions;

        UIDocument _doc;
        VisualElement _root, _menu;
        Button _resume, _options, _feedback, _return, _quit;
        OptionsView _optionsView;
        FeedbackView _feedbackView;
        LocBinder _binder;
        int _lastBackFrame = -1;

        public bool IsOpen { get; private set; }
        public bool OptionsOpen => _optionsView != null && _optionsView.IsOpen;
        public OptionsView Options => _optionsView;
        public bool FeedbackOpen => _feedbackView != null && _feedbackView.IsOpen;
        public FeedbackView Feedback => _feedbackView;

        /// <summary>The document's root: the menu card, the Options screen and any confirm dialog live under it.</summary>
        public VisualElement Root => _root;
        public Button ResumeButton => _resume;
        public Button QuitButton => _quit;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Active = null;
            SceneLoader = null;
            ForceWebGL = null;
        }

        void Awake() => _doc = GetComponent<UIDocument>();

        void OnEnable()
        {
            Active = this;
            _root = null; // UI Toolkit rebuilds the document's root when it is enabled again
            _menu = null;
            _optionsView = null;
            _feedbackView = null;
        }

        void OnDisable()
        {
            if (Active == this) Active = null;
            _binder?.Dispose();
            Unfreeze();
        }

        void OnDestroy()
        {
            _binder?.Dispose();
            Unfreeze();
        }

        /// <summary>A scene change must never leave the game frozen.</summary>
        void Unfreeze()
        {
            if (!IsOpen) return;
            IsOpen = false;
            Time.timeScale = 1f;
        }

        // ───────────────────────── open and close ─────────────────────────

        public void Open()
        {
            if (IsOpen) return;
            Build();
            if (_root == null) return;
            IsOpen = true;
            _binder.Attach();
            _binder.Refresh(); // the language may have changed while the menu was closed
            _lastBackFrame = Time.frameCount; // the Esc that opened it must not also close it this frame
            _menu.style.display = DisplayStyle.Flex;
            _quit.style.display = IsWebGL ? DisplayStyle.None : DisplayStyle.Flex;
            Time.timeScale = 0f;
            FocusResume();
        }

        public void Close()
        {
            if (!IsOpen) return;
            ConfirmDialog.Dismiss(_root);
            _optionsView?.Close();
            _feedbackView?.Close();
            IsOpen = false;
            _binder.Dispose();
            _menu.style.display = DisplayStyle.None;
            UpgradeTreeView.ReleasePointerAndFocus(_root);
            Time.timeScale = 1f;
        }

        public void Resume() => Close();

        public void OpenOptions()
        {
            if (!IsOpen) Open();
            if (_optionsView == null || _optionsView.IsOpen) return;
            _menu.style.display = DisplayStyle.None;
            _optionsView.Open(() =>
            {
                if (!IsOpen) return;
                _menu.style.display = DisplayStyle.Flex;
                FocusResume();
            });
        }

        /// <summary>
        /// The feedback form (owner, 2026-11-25), over the paused game. F7 calls this from the HUD, the menu's Feedback
        /// button too. The screenshot is the world camera's view, taken now (menus are UI Toolkit, not in it).
        /// </summary>
        public void OpenFeedback()
        {
            var shot = Gameplay.Feedback.FeedbackService.CaptureView();
            if (!IsOpen) Open();
            if (_feedbackView == null || _feedbackView.IsOpen || OptionsOpen) return;
            _menu.style.display = DisplayStyle.None;
            _feedbackView.Open(() =>
            {
                if (!IsOpen) return;
                _menu.style.display = DisplayStyle.Flex;
                FocusResume();
            }, shot);
        }

        /// <summary>
        /// One step back, in order: a question (answered no), the Options screen, the menu itself; with the menu shut, open
        /// it. The HUD's Pause routing (Esc, the gamepad's Start) calls it once the paper and the shop are closed. A second
        /// call on the same frame does nothing (Esc may also arrive as a cancel event inside the screen).
        /// </summary>
        public void Back()
        {
            // Esc that cancels a rebind: the rebind ended in the Input System update, so by the time UI Toolkit's cancel event
            // arrives the Options view's own flag is already clear. Only the rebind is cancelled.
            if (Rebinding.EscIsSpoken) return;
            if (!IsOpen) { Open(); return; }
            if (Time.frameCount == _lastBackFrame || Time.frameCount == ConfirmDialog.LastDismissFrame) return; // Esc already answered a question this frame
            _lastBackFrame = Time.frameCount;
            if (ConfirmDialog.Dismiss(_root)) { FocusResume(); return; }
            if (OptionsOpen) { _optionsView.Close(); return; }
            if (FeedbackOpen) { _feedbackView.Close(); return; }
            Close();
        }

        void FocusResume()
        {
            _root?.schedule.Execute(() =>
            {
                if (IsOpen && !OptionsOpen && !FeedbackOpen && !ConfirmDialog.IsShowing(_root)) _resume.Focus();
            }).StartingIn(0);
        }

        // ───────────────────────── leaving ─────────────────────────

        static bool MidNight
        {
            get
            {
                var s = GameSession.Current;
                if (s == null || s.Clock == null) return false;
                var p = s.Clock.Phase;
                return p == NightPhase.Generate || p == NightPhase.Running || p == NightPhase.Overtime;
            }
        }

        public void ReturnToMenu()
        {
            if (MidNight) { Ask(() => Leave(false)); return; }
            Leave(true);
        }

        public void QuitGame()
        {
            if (IsWebGL) return;
            if (MidNight) { Ask(() => Exit(false)); return; }
            Exit(true);
        }

        void Ask(Action onYes) => ConfirmDialog.ShowKeys(_root, L.Key("menu.pause.leave"), L.Key("menu.pause.leave.yes"), L.Key("menu.pause.leave.no"), onYes);

        void Leave(bool save)
        {
            if (save) RunSaver.Save();
            Close(); // time and the lock come back before the scene changes
            string next = Application.CanStreamedLevelBeLoaded("Title") ? "Title" : "Graveyard";
            if (next == "Graveyard") RunRequest.Clear(); // no Title scene yet: a fresh run, never saved
            if (SceneLoader != null) SceneLoader(next);
            else SceneManager.LoadScene(next);
        }

        void Exit(bool save)
        {
            if (save) RunSaver.Save();
            Close();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // ───────────────────────── building ─────────────────────────

        void Build()
        {
            if (_menu != null && _menu.panel != null) return;
            if (_doc == null) _doc = GetComponent<UIDocument>();
            _root = _doc != null ? _doc.rootVisualElement : null;
            if (_root == null) return;
            _root.Clear();
            _binder?.Dispose();
            _binder = new LocBinder();
            _root.RegisterCallback<DetachFromPanelEvent>(_ => _binder?.Dispose()); // a scene unloaded with the menu open
            MenuStyle.UseMenuFont(_root); MenuStyle.UseMenuSounds(_root); // the menu, Options and the question in the menus' font (IM Fell English)
            _root.pickingMode = PickingMode.Ignore;
            _root.style.position = Position.Absolute;
            _root.style.left = 0; _root.style.right = 0; _root.style.top = 0; _root.style.bottom = 0;

            _menu = new VisualElement { name = "PauseMenu" };
            _menu.AddToClassList("gs-scrim");
            _menu.style.display = DisplayStyle.None;
            _root.Add(_menu);

            var card = new VisualElement();
            card.AddToClassList("gs-panel");
            card.AddToClassList("gs-menu");
            _menu.Add(card);

            var title = new Label();
            title.AddToClassList("gs-title");
            _binder.Bind(title, L.Key("menu.pause.title"));
            card.Add(title);
            var sub = new Label();
            sub.AddToClassList("gs-dim");
            sub.AddToClassList("gs-subtitle");
            _binder.Bind(sub, L.Key("menu.pause.subtitle"));
            card.Add(sub);

            _resume = MenuButton(card, L.Key("menu.pause.resume"), ResumeName, Resume);
            _options = MenuButton(card, L.Key("menu.pause.options"), OptionsName, OpenOptions);
            _feedback = MenuButton(card, L.Key("menu.pause.feedback"), FeedbackName, OpenFeedback);
            _return = MenuButton(card, L.Key("menu.pause.return"), ReturnName, ReturnToMenu);
            _quit = MenuButton(card, L.Key("menu.pause.quit"), QuitName, QuitGame);

            var map = actions != null ? actions : PlayerInputAdapter.SharedActions;
            _optionsView = new OptionsView(_root, map, !IsWebGL) { CloseOnCancel = false };
            _feedbackView = new FeedbackView(_root) { CloseOnCancel = false };
            // Esc / B inside the menu card: one step back (the HUD does the same for the Pause action).
            _menu.RegisterCallback<NavigationCancelEvent>(e => { Back(); e.StopPropagation(); });
            _root.RegisterCallback<NavigationCancelEvent>(e => { if (IsOpen) { Back(); e.StopPropagation(); } });
        }

        Button MenuButton(VisualElement card, string key, string name, Action click)
        {
            var b = new Button(click) { name = name };
            _binder.Bind(b, key);
            b.AddToClassList("gs-btn");
            b.AddToClassList("gs-menu-btn");
            b.AddToClassList(LocBinder.FitClass);
            card.Add(b);
            return b;
        }
    }
}
