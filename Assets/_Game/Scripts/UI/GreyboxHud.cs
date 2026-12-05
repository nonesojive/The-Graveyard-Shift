using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Localization;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Orders;
using GraveyardShift.Data;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Powers;
using GraveyardShift.Gameplay.Progression;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GraveyardShift.UI
{
    /// <summary>
    /// TEMPORARY IMGUI HUD for the greybox week: timer, Power, carry, dig progress,
    /// shift report, shop and settings. Replace with real UI in the look-and-feel week.
    /// It only calls seams (NightController / UpgradeService / GameSettings) — no game logic here.
    /// </summary>
    public sealed class GreyboxHud : MonoBehaviour
    {
        [SerializeField] NightController night;
        [SerializeField] PlayerVerbs verbs;
        [Tooltip("The player's Spellbook: the HUD shows why a cast was refused or cut short. Found in the scene if left empty.")]
        [SerializeField] Spellbook spellbook;
        [SerializeField] CarryStack playerCarry;
        [Tooltip("The Necromancer's upgrade tree (UI Toolkit). Without one the old list shop is drawn.")]
        [SerializeField] UpgradeTreeView tree;
        [Tooltip("The Daily Grind as a sheet of paper (UI Toolkit). Without one the old IMGUI report is drawn.")]
        [SerializeField] ReportPaper paper;
        [Tooltip("The overtime prompt, top-centre (UI Toolkit). Without one the IMGUI overtime lines are drawn.")]
        [SerializeField] OvertimePrompt prompt;
        [Tooltip("Resource icons for the wallet (owner, 2026-11-21: icons instead of the words). Without them the words are drawn.")]
        [SerializeField] ResourceIconSet icons;

        [Tooltip("The Esc menu (UI Toolkit, pauses the game). Esc does nothing at the top level without one.")]
        [SerializeField] PauseMenu menu;

        [Tooltip("Night 0's director (intro/onboarding): its objective wins the top prompt while it runs; E advances Linda's lines.")]
        [SerializeField] OnboardingDirector onboarding;
        [Tooltip("Night 0's name sticker: the player is held and the cursor free while it is up.")]
        [SerializeField] NameSticker nameSticker;

        /// <summary>
        /// The night's title and timer line ("Night N  0:46") is drawn. Not during Night 0 while its timer is held (the
        /// spec: no timer on screen until Dawn's countdown starts; controller ruling, Task 6).
        /// </summary>
        public bool ShowsNightTitle(GameSession s) =>
            (onboarding == null || !onboarding.CountingDown) // Night 0's dawn countdown has its own big centre count
            && (s == null || s.Clock == null || night == null || !night.IsOnboardingNight || !s.Clock.TimerHeld);

        /// <summary>The Esc menu is up (it pauses the game and frees the cursor).</summary>
        bool Paused => menu != null && menu.IsOpen;
        /// <summary>The upgrade tree is wanted open (E at the counter).</summary>
        public bool ShopOpen => _shopOpen;
        bool _paperShown;
        bool _shopOpen;
        Vector2 _paperScroll;
        Vector2 _shopScroll;
        GUIStyle _big, _feedStyle, _gainStyle, _keyCapStyle, _promptStyle, _carryStyle, _centreLabel, _label, _walletLabel, _slotsStyle, _haulStyle, _raiseTypeStyle, _paperTitle, _paperEdition, _paperHeading, _paperBody;
        string _toast;
        float _toastTimer;

        void OnEnable()
        {
            Portal.Deposited += OnDeposited;
            if (tree != null) tree.LeaveRequested += LeaveShop;
        }

        void OnDisable()
        {
            Portal.Deposited -= OnDeposited;
            if (tree != null) tree.LeaveRequested -= LeaveShop;
        }

        /// <summary>The tree's Back button (owner's playtest, 2026-11-23): the same as E or Esc at the counter.</summary>
        void LeaveShop() => _shopOpen = false;

        void OnDeposited(ResourceSet gained, int count, CarryStack who)
        {
            if (who != playerCarry) return;
            if (gained.IsZero) return; // a coffin crate ships nothing the wallet shows
            ShowDeposit(gained, count);
        }

        // ───────────────────────────── the deposit feed ─────────────────────────────
        // Playtest 2026-11-22 (owner: "should just be the resource icon + x, does not need the number of items ... move
        // to the top left under the resources. Along with a small ... slight green flash with a little +x that floats up
        // next to it"): a row of "[icon] +x" under the wallet that sums the deposits landing while it is up, and on each
        // deposit the wallet entry that gained flashes green with a small "+x" floating up beside it. Strings are built
        // once per deposit, never in OnGUI.

        /// <summary>How long the feed row stays after the last deposit (it fades over the last <see cref="FeedFade"/> s).</summary>
        public const float FeedSeconds = 2.4f, FeedFade = 0.5f;
        /// <summary>The wallet entry's green flash and the floating "+x": how long each lasts and how far the number rises.</summary>
        public const float FlashSeconds = 0.6f, FloatSeconds = 1.1f, FloatRise = 18f;
        const float FeedIconSize = 18f, FeedIconGap = 4f, FeedSpacing = 16f;
        static readonly Color GainGreen = new(0.55f, 1f, 0.6f);

        bool _toastIcons;                                              // true: the feed is drawn as icons under the wallet
        readonly double[] _feedSum = new double[ResourceSet.Count];   // summed while the feed is up
        readonly string[] _toastText = new string[ResourceSet.Count]; // "+x" per resource; null = nothing gained
        readonly float[] _toastWidth = new float[ResourceSet.Count];
        bool _toastMeasured;
        readonly GUIContent _toastContent = new();
        // Per wallet entry: the flash and the floating "+x" of the latest deposit.
        readonly float[] _flash = new float[ResourceSet.Count];        // seconds left
        readonly float[] _float = new float[ResourceSet.Count];        // seconds left
        readonly string[] _floatText = new string[ResourceSet.Count];

        /// <summary>True while the toast is the icon form (no resource words); false for words or a debug line.</summary>
        public bool ToastUsesIcons => _toastIcons;
        /// <summary>The feed's text as drawn: in the icon form only the "+x" numbers, never a resource word or an item count.</summary>
        public string ToastText
        {
            get
            {
                if (!_toastIcons) return _toast;
                var sb = new System.Text.StringBuilder();
                foreach (var t in _toastText) if (t != null) { if (sb.Length > 0) sb.Append(' '); sb.Append(t); }
                return sb.ToString();
            }
        }
        /// <summary>The floating "+x" beside a wallet entry (null = none showing).</summary>
        public string FloatingGain(Resource r) => _float[(int)r] > 0f ? _floatText[(int)r] : null;
        /// <summary>0..1: how strongly a wallet entry is flashing green.</summary>
        public float WalletFlash(Resource r) => Mathf.Clamp01(_flash[(int)r] / FlashSeconds);

        /// <summary>
        /// A deposit landed: add it to the feed under the wallet (summed while the feed is up) and flash the wallet
        /// entries it paid. With icons wired the words Power / Metal / Wood are replaced by their icons; without them
        /// the old words line (centre screen). <paramref name="count"/> is no longer shown (playtest 2026-11-22).
        /// </summary>
        public void ShowDeposit(ResourceSet gained, int count)
        {
            if (!_toastIcons || _toastTimer <= 0f) System.Array.Clear(_feedSum, 0, _feedSum.Length);
            for (int i = 0; i < ResourceSet.Count; i++)
            {
                double v = gained[(Resource)i];
                if (v <= 0) continue;
                _feedSum[i] += v;
                _flash[i] = FlashSeconds;
                _float[i] = FloatSeconds;
                _floatText[i] = "+" + NumberFormat.Short(v);
            }
            if (icons != null)
            {
                _toastIcons = true;
                for (int i = 0; i < ResourceSet.Count; i++)
                    _toastText[i] = _feedSum[i] > 0 ? "+" + NumberFormat.Short(_feedSum[i]) : null;
                _toast = null;
                _toastMeasured = false;
            }
            else
            {
                _toastIcons = false;
                _toast = gained.ToGainString();
            }
            _toastTimer = FeedSeconds;
        }

        /// <summary>Debug and other plain-text toasts.</summary>
        void ShowToast(string text, float seconds)
        {
            _toastIcons = false;
            _toast = text;
            _toastTimer = seconds;
        }

        /// <summary>Advances the feed, the flashes and the floating numbers (Update; allocates nothing).</summary>
        void TickFeed(float dt)
        {
            _toastTimer -= dt;
            for (int i = 0; i < ResourceSet.Count; i++)
            {
                if (_flash[i] > 0f) _flash[i] -= dt;
                if (_float[i] > 0f) _float[i] -= dt;
            }
        }

        /// <summary>Plain-text toasts (debug, or the words fallback) in the centre; the icon feed under the wallet.</summary>
        void DrawToast(float w, float h)
        {
            if (_toastTimer <= 0f) return;
            if (!_toastIcons) { GUI.Label(new Rect(w * 0.5f - 150, h * 0.3f, 300, 40), _toast, _big); return; }
            if (!_toastMeasured)
            {
                for (int i = 0; i < ResourceSet.Count; i++)
                {
                    if (_toastText[i] == null) { _toastWidth[i] = 0f; continue; }
                    _toastContent.text = _toastText[i];
                    _toastWidth[i] = _feedStyle.CalcSize(_toastContent).x;
                }
                _toastMeasured = true;
            }
            var old = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, Mathf.Clamp01(_toastTimer / FeedFade));
            float x = 16f, y = FeedTop;
            for (int i = 0; i < ResourceSet.Count; i++)
            {
                if (_toastText[i] == null) continue;
                var tex = icons != null ? icons.Get((Resource)i) : null;
                if (tex != null) GUI.DrawTexture(new Rect(x, y + 2f, FeedIconSize, FeedIconSize), tex, ScaleMode.ScaleToFit, true);
                x += FeedIconSize + FeedIconGap;
                GUI.Label(new Rect(x, y, _toastWidth[i] + 4f, 24f), _toastText[i], _feedStyle);
                x += _toastWidth[i] + FeedSpacing;
            }
            GUI.color = old;
        }

        /// <summary>The feed row's top, just under the wallet.</summary>
        public const float FeedTop = WalletTop + WalletIconSize + 10f;

        // ───────────────────────────── the stamina bar ─────────────────────────────
        // Bottom centre, slim (spec 2026-11-21-stamina-design): shown while stamina is below full, fades out once full,
        // pulses while exhausted. State is advanced once a frame in Update; OnGUI only draws two cached-texture quads
        // (no strings, no allocation).

        // Bottom 64: above the mana bar, which sits clear of the slot bar's row (bottom right, 16 + 26), so neither
        // overlaps it on a narrow screen (final review I2, 2026-12-05; it was 50, with the mana bar touching the row at 4:3).
        public const float StaminaBarWidth = 240f, StaminaBarHeight = 8f, StaminaBarBottom = 64f;
        const float StaminaFadeOutSeconds = 0.6f, StaminaFadeInSeconds = 0.12f, StaminaFullHold = 0.5f, StaminaPulseHz = 2.2f;
        static readonly Color StaminaBack = new(0.05f, 0.06f, 0.05f, 0.55f);
        static readonly Color StaminaFillColor = new(0.86f, 0.84f, 0.62f, 0.95f);
        static readonly Color StaminaTiredColor = new(0.9f, 0.32f, 0.22f, 1f);
        float _staminaFullFor, _staminaPulseTime;

        /// <summary>The bar's opacity (0 = hidden: full for a moment).</summary>
        public float StaminaBarAlpha { get; private set; }
        /// <summary>How full it is drawn (Current / Max).</summary>
        public float StaminaBarFill { get; private set; } = 1f;
        /// <summary>0..1 pulse while exhausted (0 otherwise).</summary>
        public float StaminaBarPulse { get; private set; }

        /// <summary>Advances the bar's fade and pulse from the player's stamina. Called from Update; allocates nothing.</summary>
        public void TickStaminaBar(float dt)
        {
            var st = verbs != null ? verbs.Stamina : null;
            if (st == null) { StaminaBarAlpha = 0f; return; }
            StaminaBarFill = st.Max > 0f ? Mathf.Clamp01(st.Current / st.Max) : 1f;
            bool full = st.Current >= st.Max - 1e-3f;
            _staminaFullFor = full ? _staminaFullFor + dt : 0f;
            float target = full && _staminaFullFor >= StaminaFullHold ? 0f : 1f;
            float speed = target > StaminaBarAlpha ? 1f / StaminaFadeInSeconds : 1f / StaminaFadeOutSeconds;
            StaminaBarAlpha = Mathf.MoveTowards(StaminaBarAlpha, target, speed * dt);
            if (st.Exhausted)
            {
                _staminaPulseTime += dt;
                StaminaBarPulse = 0.5f + 0.5f * Mathf.Sin(_staminaPulseTime * StaminaPulseHz * 2f * Mathf.PI);
            }
            else
            {
                _staminaPulseTime = 0f;
                StaminaBarPulse = 0f;
            }
        }

        /// <summary>
        /// Where the bar goes and its colours, in HUD units (720 high): bottom centre, below everything. Shared by OnGUI
        /// and the review shots. Exhausted, the fill turns red and pulses in brightness and alpha.
        /// </summary>
        public static void StaminaBarLayout(float w, float h, float fill, float alpha, float pulse,
            out Rect back, out Rect bar, out Color backColor, out Color fillColor)
        {
            back = new Rect(w * 0.5f - StaminaBarWidth * 0.5f, h - StaminaBarBottom - StaminaBarHeight, StaminaBarWidth, StaminaBarHeight);
            const float inset = 1.5f;
            bar = new Rect(back.x + inset, back.y + inset, (back.width - inset * 2f) * Mathf.Clamp01(fill), back.height - inset * 2f);
            backColor = StaminaBack;
            backColor.a *= alpha;
            if (pulse > 0f)
            {
                fillColor = Color.Lerp(StaminaTiredColor * 0.55f, StaminaTiredColor, pulse);
                fillColor.a = alpha * Mathf.Lerp(0.55f, 1f, pulse);
                // The bar is empty when it runs out, so the track itself pulses red to say why the sprint is gone.
                backColor = Color.Lerp(StaminaBack, new Color(0.45f, 0.1f, 0.08f, 1f), pulse);
                backColor.a = alpha * Mathf.Lerp(0.55f, 0.9f, pulse);
            }
            else
            {
                fillColor = StaminaFillColor;
                fillColor.a *= alpha;
            }
        }

        // ───────────────────────────── the mana bar ─────────────────────────────
        // Under the stamina bar, same width and height, drawn through the night (the Running and Overtime view). Two
        // cached-texture quads, no strings and no per-frame state: the fill is read from the session's pool as it draws.
        // A pale necro blue-green, apart from the stamina bar's cream and the lantern's green.
        // Bottom 52 (final review I2, 2026-12-05; it was 38): the bar and the raise-type label beside it (24 high, centred
        // on the bar) end above the slot bar's row (16 + 26 from the bottom), so they cannot overlap it at any width; at
        // 1024x768 (960 units wide) the right-aligned slot line with every tool reaches well left of the bar's right edge.
        public const float ManaBarWidth = 240f, ManaBarHeight = 8f, ManaBarBottom = 52f;
        static readonly Color ManaBack = new(0.04f, 0.07f, 0.08f, 0.6f);
        static readonly Color ManaFillColor = new(0.55f, 0.93f, 0.86f, 0.95f);

        /// <summary>
        /// Where the mana bar goes and its colours, in HUD units: bottom centre, directly under the stamina bar.
        /// Shared by OnGUI and the tests. Allocates nothing.
        /// </summary>
        public static void ManaBarLayout(float w, float h, float fill, out Rect back, out Rect bar, out Color backColor, out Color fillColor)
        {
            back = new Rect(w * 0.5f - ManaBarWidth * 0.5f, h - ManaBarBottom - ManaBarHeight, ManaBarWidth, ManaBarHeight);
            const float inset = 1.5f;
            bar = new Rect(back.x + inset, back.y + inset, (back.width - inset * 2f) * Mathf.Clamp01(fill), back.height - inset * 2f);
            backColor = ManaBack;
            fillColor = ManaFillColor;
        }

        void DrawManaBar(GameSession s, float w, float h)
        {
            var mana = s.Mana;
            if (mana == null || mana.Max <= 0f) return;
            if (_white == null) _white = Texture2D.whiteTexture;
            ManaBarLayout(w, h, mana.Current / mana.Max, out var back, out var bar, out var backColor, out var fillColor);
            var old = GUI.color;
            GUI.color = backColor;
            GUI.DrawTexture(back, _white);
            GUI.color = fillColor;
            if (bar.width > 0f) GUI.DrawTexture(bar, _white);
            GUI.color = old;
        }

        Texture2D _white;

        // ───────────────────────────── the raise type ─────────────────────────────
        // Beside the mana bar, on its left (the slot bar takes the bottom right): the minion type Raise Dead will raise
        // (Q cycles it). Shown once Raise Dead is owned. Cached: rebuilt only when the type or the language changes.
        public const float RaiseTypeWidth = 220f, RaiseTypeGap = 10f;
        string _raiseTypeText;
        Gameplay.Minions.MinionRole _raiseTypeShown;
        int _raiseTypeGeneration = -1;

        /// <summary>Where the selected type's name goes: right-aligned, ending just left of the mana bar. Allocates nothing.</summary>
        public static Rect RaiseTypeRect(float w, float h)
        {
            ManaBarLayout(w, h, 1f, out var back, out _, out _, out _);
            return new Rect(back.x - RaiseTypeGap - RaiseTypeWidth, back.y + back.height * 0.5f - 12f, RaiseTypeWidth, 24f);
        }

        /// <summary>The selected minion type's name, or null while Raise Dead is not owned. Rebuilt only when it changes.</summary>
        public string RaiseTypeLine()
        {
            var s = GameSession.Current;
            if (s == null || !Core.Powers.PowerLevers.Owned(s.Stats, Core.Powers.Spell.RaiseDead)) return null;
            if (spellbook == null) spellbook = FindFirstObjectByType<Spellbook>();
            if (spellbook == null) return null;
            var type = spellbook.SelectedType;
            if (_raiseTypeText == null || type != _raiseTypeShown || Loc.Generation != _raiseTypeGeneration)
            {
                _raiseTypeShown = type;
                _raiseTypeGeneration = Loc.Generation;
                _raiseTypeText = Loc.Get(Core.Powers.MinionTypes.NameKey(type));
            }
            return _raiseTypeText;
        }

        void DrawRaiseType(float w, float h)
        {
            var line = RaiseTypeLine();
            if (line != null) GUI.Label(RaiseTypeRect(w, h), line, _raiseTypeStyle);
        }

        // The Spellbook's last refusal ("Not enough mana", "Cast on 2 of 5: Not enough mana"), cached: rebuilt only when
        // the key, the numbers or the language change (no string building in OnGUI).
        string _whyText, _whyKeyShown;
        int _whyTaken, _whyEligible, _whyGeneration = -1;

        /// <summary>The refusal line to show now, or null. Rebuilt only when what it shows changes.</summary>
        public string WhyNotLine()
        {
            if (spellbook == null) spellbook = FindFirstObjectByType<Spellbook>();
            var key = spellbook != null ? spellbook.WhyNot : null;
            if (key == null) { _whyKeyShown = null; return null; }
            int n = spellbook.WhyTaken, m = spellbook.WhyEligible;
            if (!ReferenceEquals(key, _whyKeyShown) || n != _whyTaken || m != _whyEligible || Loc.Generation != _whyGeneration)
            {
                _whyKeyShown = key;
                _whyTaken = n;
                _whyEligible = m;
                _whyGeneration = Loc.Generation;
                _whyText = n > 0 && m > n
                    ? Loc.Format("power.short", ("n", n), ("m", m), ("why", Loc.Get(key)))
                    : Loc.Get(key);
            }
            return _whyText;
        }

        /// <summary>The why-not line's width in HUD units: room for "Cast on 99 of 99: ..." in the pseudo-language (it was 420).</summary>
        public const float WhyNotWidth = 640f, WhyNotHeight = 24f;

        /// <summary>Where the why-not line goes: centred under the crosshair. Allocates nothing.</summary>
        public static Rect WhyNotRect(float w, float h) => new Rect(w * 0.5f - WhyNotWidth * 0.5f, h * 0.5f + 118, WhyNotWidth, WhyNotHeight);

        void DrawWhyNot(float w, float h)
        {
            var line = WhyNotLine();
            if (line != null) GUI.Label(WhyNotRect(w, h), line, _centreLabel);
        }

        void DrawStaminaBar(float w, float h)
        {
            if (StaminaBarAlpha <= 0.001f) return;
            if (_white == null) _white = Texture2D.whiteTexture;
            StaminaBarLayout(w, h, StaminaBarFill, StaminaBarAlpha, StaminaBarPulse, out var back, out var bar, out var backColor, out var fillColor);
            var old = GUI.color;
            GUI.color = backColor;
            GUI.DrawTexture(back, _white);
            GUI.color = fillColor;
            if (bar.width > 0f) GUI.DrawTexture(bar, _white);
            GUI.color = old;
        }

        [Tooltip("The shared input actions (the same asset the player's PlayerInputAdapter reads, so a rebind reaches both). Without it the adapter's is used.")]
        [SerializeField] InputActionAsset actions;
        InputAction _pause, _interact, _cast, _raise, _nextMinion;
        InputActionAsset _boundActions;

        /// <summary>The action asset the HUD reads Pause and Interact from (the adapter's, when none is wired).</summary>
        public InputActionAsset Actions { get { ResolveActions(); return _boundActions; } }

        void ResolveActions()
        {
            var want = actions != null ? actions : PlayerInputAdapter.SharedActions;
            if (want == null || want == _boundActions) return;
            _boundActions = want;
            var map = want.FindActionMap("Player", false);
            _pause = map?.FindAction("Pause", false);
            _interact = map?.FindAction("Interact", false);
            _cast = map?.FindAction("Cast", false);
            _raise = map?.FindAction("Raise", false);
            _nextMinion = map?.FindAction("NextMinionType", false);
            _firstUsePath = null; // the prompt names the binding: look it up again
            if (map != null && !map.enabled) map.Enable();
        }

        void Update()
        {
            var kb = Keyboard.current; // the debug F-keys only; Esc and E come from the Pause and Interact actions
            SyncLanguage();
            ResolveActions();
            bool pausePressed = _pause != null && _pause.WasPressedThisFrame();
            bool interactPressed = _interact != null && _interact.WasPressedThisFrame();
            var s = GameSession.Current;
            var phase = s != null && s.Clock != null ? s.Clock.Phase : NightPhase.Idle;
            if (phase != NightPhase.Day) _shopOpen = false;

            bool reading = night != null && night.ReportOpen;
            // F7: the feedback form (owner, 2026-11-25), over the Esc menu so the game pauses and typing never moves the
            // player. Not while the paper, the shop or another screen of the menu is up. A fixed key, like Esc.
            if (kb != null && kb.f7Key.wasPressedThisFrame && menu != null && !reading && !_shopOpen && !menu.OptionsOpen && !menu.FeedbackOpen
                && !Rebinding.InProgress) menu.OpenFeedback();
            else if (pausePressed) OnPausePressed();
            // E (the Interact action) talks to whoever is in front of you: the mailman with your newsletter after a
            // shift, the Necromancer at his counter during the day.
            else if (interactPressed && !Paused)
            {
                if (reading) night.CloseReport();
                else if (night != null && night.CanTakeReport) { night.TakeReport(); _paperScroll = Vector2.zero; }
                else if (_shopOpen) _shopOpen = false;
                // Night 0: E on Linda's lines is hers (the player's input adapter advances them, Task 7): the HUD does
                // nothing with it, whichever of the two runs first this frame.
                else if (onboarding != null && (onboarding.WaitingForE || onboarding.ConsumedEThisFrame)) { }
                else if (night != null && night.CanShop) _shopOpen = true;
            }
            TickFeed(Time.deltaTime);
            TickStaminaBar(Time.deltaTime);

            if (Debug.isDebugBuild && kb != null && s != null && s.Clock != null) HandleDebugKeys(kb, s);
            if (tree != null)
            {
                if (_shopOpen && !Paused && !tree.IsOpen) tree.Open();
                else if ((!_shopOpen || Paused) && tree.IsOpen) tree.Close();
            }
            // The paper follows the report: open while it is being read, gone once it is filed away.
            if (paper != null)
            {
                bool want = night != null && night.ReportOpen;
                if (want && !_paperShown)
                {
                    paper.Open(night.LastIssue, ReportExtras(s), night.CloseReport);
                    _paperShown = true;
                }
                else if (!want && _paperShown)
                {
                    paper.Close();
                    _paperShown = false;
                }
            }
            // The top-centre prompt: in overtime "Return to the crypt to end your shift" from the timer's end until the
            // player clocks off (the night ends at the stair foot, so it is gone in the workshop), the haul line with it
            // in the top right corner; in the Day "Climb the crypt stairs to start Night N" (playtest 4, 2026-11-21),
            // except at the counter, where the small centre hint offers the trade. Never over the Esc settings panel
            // (fix round 1), the shop or the report.
            if (prompt != null)
            {
                string line = PromptLine(s, phase);
                prompt.Show(line != null, line, phase == NightPhase.Overtime && line != null ? OvertimeLine() : null);
            }
            // The night HUD draws with GUI.* only; GUILayout (the fallback shop and report only) is never on screen
            // then. Without GUILayout, IMGUI skips its Layout event and the layout groups it builds every frame: with
            // it on, the HUD made ~3 KB of garbage a frame in the Windows bench (Task 4, the 60 fps floor), ~1.9 KB with it
            // off; the rest is IMGUI's own (the bench's HUD-off window allocates nothing).
            useGUILayout = phase != NightPhase.Running && phase != NightPhase.Overtime && phase != NightPhase.Generate;
            InputGate.Blocked = Paused || _shopOpen || (night != null && night.ReportOpen) || (nameSticker != null && nameSticker.IsOpen);
            // Browsers (and the editor's Game view after losing focus) only grant pointer lock on a click,
            // so re-request it on any mouse button.
            var mouse = Mouse.current;
            if (!InputGate.Blocked && mouse != null &&
                (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame || mouse.middleButton.wasPressedThisFrame))
                Cursor.lockState = CursorLockMode.Locked;
            // Esc matters to the cursor even when it closes nothing: the editor drops the lock on Esc by itself (playtest 4).
            InputGate.ApplyCursor(pausePressed);
        }

        /// <summary>
        /// Esc / the gamepad's Start (the Pause action), routed one screen at a time: the paper, then the shop, then the
        /// Esc menu's own screens (a question, Options), then the menu itself. Ignored while a rebind waits for a key and on
        /// the frame one ends: Esc cancels a rebind and fires Pause on that same frame.
        /// </summary>
        public void OnPausePressed()
        {
            if (Rebinding.EscIsSpoken) return;
            if (night != null && night.ReportOpen) night.CloseReport();
            else if (_shopOpen) _shopOpen = false;
            else if (menu != null) menu.Back();
        }

        /// <summary>The Day's stairs line (playtest 2026-11-22: no night number).</summary>
        public static string DayPromptText => Loc.Get("hud.prompt.day");

        /// <summary>
        /// The prompt's line this frame (null = hidden): the overtime line, or in the Day the stairs line. Hidden while
        /// paused and while the shop or the report is open. At the counter it stays (playtest 2026-11-22: the "talk to
        /// Gary" prompt used to hide it); the counter's own prompt sits at the centre.
        /// </summary>
        public string PromptLine(GameSession s, NightPhase phase)
        {
            if (Paused || _shopOpen || (night != null && night.ReportOpen)) return null;
            // Night 0: the step's objective wins while the director runs (cached there; null = the usual line).
            if (onboarding != null && onboarding.Active)
            {
                var objective = onboarding.Objective;
                if (objective != null) return objective;
                // Between objectives she is talking (her E-lines, Meet Gary's included): no stairs line in the Day
                // until she has vanished (following it would end the onboarding before her last line).
                if (phase != NightPhase.Overtime) return null;
            }
            if (phase == NightPhase.Overtime) return OvertimePrompt.Text;
            // A power's first-use prompt: only in the working night (timer running, orientation over, never Night 0).
            if (phase == NightPhase.Running) return FirstUseLine(s);
            if (phase != NightPhase.Day || s == null || s.Clock == null) return null;
            return DayPromptText;
        }

        // ───────────────────────────── first-use prompts ─────────────────────────────
        // Powers, Task 9: from the first night after buying Raise Dead, a spectral tool or a second minion type, the prompt
        // line names the key (its current binding) until the action has been used once (the Spellbook records that in the
        // session, the save keeps it). One at a time, the newest bought first. Cached: the string is rebuilt only when the
        // prompt, its binding or the language changes.

        readonly System.Collections.Generic.List<string> _boughtOrder = new();
        GameSession _purchaseSession;
        string _firstUseKey, _firstUsePath, _firstUseText;
        int _firstUseGeneration = -1;

        /// <summary>The prompt due now (a Loc key such as "prompt.raise"), or null. For tests and the HUD.</summary>
        public string FirstUsePromptKey(GameSession s)
        {
            if (s == null || s.Clock == null || s.Stats == null) return null;
            TrackPurchases(s);
            var clock = s.Clock;
            if (clock.Phase != NightPhase.Running || clock.Orienting || clock.NightIndex < 1) return null;
            if (night != null && night.IsOnboardingNight) return null;
            return Core.Powers.FirstUsePrompts.Pick(s.Stats, s.PromptsUsed, _boughtOrder);
        }

        /// <summary>The first-use prompt's text this frame (null = none). Allocates only when the prompt, its key binding or the language changes.</summary>
        public string FirstUseLine(GameSession s)
        {
            var key = FirstUsePromptKey(s);
            if (key == null) return null;
            var action = key == Core.Powers.FirstUsePrompts.Raise ? _raise
                : key == Core.Powers.FirstUsePrompts.NextMinion ? _nextMinion : _cast;
            string path = BindingPath(action, out int index);
            if (_firstUseText == null || key != _firstUseKey || path != _firstUsePath || Loc.Generation != _firstUseGeneration)
            {
                string name = index >= 0 ? action.GetBindingDisplayString(index) : null;
                _firstUseKey = key;
                _firstUsePath = path;
                _firstUseGeneration = Loc.Generation;
                _firstUseText = Loc.Format(key, ("key", string.IsNullOrEmpty(name) ? DefaultKeyName(key) : name));
            }
            return _firstUseText;
        }

        // The action's first keyboard or mouse binding (its effective path, so a rebind shows), -1 when it has none.
        static string BindingPath(InputAction action, out int index)
        {
            index = -1;
            if (action == null) return null;
            var bindings = action.bindings;
            for (int i = 0; i < bindings.Count; i++)
            {
                var b = bindings[i];
                if (b.isComposite || b.isPartOfComposite) continue;
                string path = b.effectivePath;
                if (path == null || !(path.StartsWith("<Keyboard>", System.StringComparison.Ordinal) || path.StartsWith("<Mouse>", System.StringComparison.Ordinal))) continue;
                index = i;
                return path;
            }
            return null;
        }

        // Shown only when the action or its binding is missing (a scene without the input actions): the shipped defaults.
        static string DefaultKeyName(string key) => key == Core.Powers.FirstUsePrompts.Raise ? "R"
            : key == Core.Powers.FirstUsePrompts.NextMinion ? "Q" : "RMB";

        // The order powers were bought in this session, from the shop's own purchases (a load or a test's SetLevel fires none: those
        // fall back to the prompts' fixed order).
        void TrackPurchases(GameSession s)
        {
            if (ReferenceEquals(s, _purchaseSession) || s.Upgrades == null) return;
            if (_purchaseSession != null && _purchaseSession.Upgrades != null) _purchaseSession.Upgrades.Purchased -= OnPurchasedForPrompts;
            _purchaseSession = s;
            _boughtOrder.Clear();
            s.Upgrades.Purchased += OnPurchasedForPrompts;
        }

        void OnPurchasedForPrompts(UpgradeDef def, int level)
        {
            var s = _purchaseSession;
            if (s == null) return;
            foreach (var key in Core.Powers.FirstUsePrompts.All)
                if (!_boughtOrder.Contains(key) && Core.Powers.FirstUsePrompts.IsOwned(s.Stats, key)) _boughtOrder.Add(key);
        }

        void OnDestroy()
        {
            if (_purchaseSession != null && _purchaseSession.Upgrades != null) _purchaseSession.Upgrades.Purchased -= OnPurchasedForPrompts;
        }

        /// <summary>The Day's stairs line (the night number is no longer part of it; kept for callers that pass one).</summary>
        public string DayPromptLine(int nightNumber) => DayPromptText;

        // ───────────────────────────── interaction prompts ─────────────────────────────
        // Playtest 2026-11-22 (owner: "It should just show the control for the interaction say [E] for the default
        // keybind (should show whatever the actual keybind is if the player changed it)"; "E- talk to Gary ... should be
        // reformatted to look more like a normal npc interaction"): the Interact key drawn as a key cap, alone for loot,
        // with "Talk to Gary" beside it at the counter. The key's name is read from the Interact action's first keyboard
        // or mouse binding and rebuilt only when its effective path changes (a rebind), never per frame.

        string _keyPath, _keyName = "E", _keyLabel = "[E]";

        /// <summary>The Interact key's name as the key cap shows it ("E", or the rebound key).</summary>
        public string InteractKeyName { get { RefreshKey(); return _keyName; } }
        /// <summary>The Interact key in brackets ("[E]"): the loot hint.</summary>
        public string InteractKeyLabel { get { RefreshKey(); return _keyLabel; } }

        void RefreshKey()
        {
            ResolveActions();
            if (_interact == null) return;
            var bindings = _interact.bindings;
            for (int i = 0; i < bindings.Count; i++)
            {
                var b = bindings[i];
                if (b.isComposite || b.isPartOfComposite) continue;
                string path = b.effectivePath;
                if (path == null || !(path.StartsWith("<Keyboard>", System.StringComparison.Ordinal) || path.StartsWith("<Mouse>", System.StringComparison.Ordinal))) continue;
                if (ReferenceEquals(path, _keyPath)) return;
                _keyPath = path;
                string name = _interact.GetBindingDisplayString(i);
                _keyName = string.IsNullOrEmpty(name) ? "E" : name.ToUpperInvariant();
                _keyLabel = "[" + _keyName + "]";
                _keyCapMeasured = false;
                return;
            }
        }

        static readonly Color KeyCapFill = new(0.07f, 0.08f, 0.08f, 0.82f);
        static readonly Color KeyCapRim = new(0.55f, 0.95f, 0.6f, 0.9f);
        static readonly Color PromptBack = new(0.05f, 0.055f, 0.06f, 0.6f);
        const float KeyCapHeight = 26f, KeyCapPad = 9f, PromptGap = 8f;
        float _keyCapWidth;
        bool _keyCapMeasured;
        readonly GUIContent _measure = new();
        string _promptTextMeasured;
        float _promptTextWidth;

        /// <summary>
        /// Draws the Interact key cap centred on <paramref name="cx"/> at <paramref name="y"/>, with <paramref name="text"/>
        /// beside it on a soft dark plate (null = the cap alone). Widths are measured only when a string changes.
        /// </summary>
        void DrawInteractPrompt(float cx, float y, string text)
        {
            RefreshKey();
            if (!_keyCapMeasured)
            {
                _measure.text = _keyName;
                _keyCapWidth = Mathf.Max(KeyCapHeight, _keyCapStyle.CalcSize(_measure).x + KeyCapPad * 2f);
                _keyCapMeasured = true;
            }
            if (text != null && !ReferenceEquals(text, _promptTextMeasured))
            {
                _measure.text = text;
                _promptTextWidth = _promptStyle.CalcSize(_measure).x;
                _promptTextMeasured = text;
            }
            float textW = text != null ? PromptGap + _promptTextWidth : 0f;
            float total = _keyCapWidth + textW;
            float x = cx - total * 0.5f;
            if (_white == null) _white = Texture2D.whiteTexture;
            if (text != null)
                GUI.DrawTexture(new Rect(x - 6f, y - 4f, total + 18f, KeyCapHeight + 8f), _white, ScaleMode.StretchToFill, true, 0f, PromptBack, 0f, 8f);
            var cap = new Rect(x, y, _keyCapWidth, KeyCapHeight);
            GUI.DrawTexture(cap, _white, ScaleMode.StretchToFill, true, 0f, KeyCapFill, 0f, 5f);
            GUI.DrawTexture(cap, _white, ScaleMode.StretchToFill, true, 0f, KeyCapRim, 1.5f, 5f);
            GUI.Label(cap, _keyName, _keyCapStyle);
            if (text != null)
                GUI.Label(new Rect(cap.xMax + PromptGap, y, _promptTextWidth + 6f, KeyCapHeight), text, _promptStyle);
        }

        void OnApplicationFocus(bool focused) => InputGate.NotifyFocus(focused);

        static readonly object DebugStressSource = new();
        const float SmelterHudRange = 4f; // metres from the hearth

        /// <summary>
        /// The smelter status line's rect (one 24 px line, 16 px text): wide enough for the longest Smelter.Status() at
        /// night, a full hearth smelting in overtime with Banked Coals (fix wave 2026-11-27; it was 460 and the overtime
        /// warning wrapped out of it). HudPolishTests measures it.
        /// </summary>
        public const float SmelterLineWidth = 600f, SmelterLineHeight = 24f, LabelFontSize = 16f;
        const float BenchHudRange = 4f;   // metres from the coffin bench's table
        // The bench status cache key packs 1 + wood into 5 bits and ingots into 4; a test ties both to CoffinCore's maxima.
        public const int BenchWoodBits = 5, BenchIngotBits = 4;

        /// <summary>Dev builds only (F3): raises 5 diggers and 5 haulers beside the player at once, through the same seam the tests use.</summary>
        void RaiseStressCrew()
        {
            var spawner = FindFirstObjectByType<Gameplay.Minions.MinionSpawner>();
            if (spawner == null) return;
            var at = verbs != null ? verbs.transform.position : Vector3.zero;
            for (int i = 0; i < 5; i++)
            {
                spawner.RaiseAt(Gameplay.Minions.MinionRole.Digger, at);
                spawner.RaiseAt(Gameplay.Minions.MinionRole.Hauler, at);
            }
        }

        /// <summary>Dev builds only. F1 +1000 Power, +100 Metal, +100 Wood · F2 skip to overtime · F3 toggle stress (+20 plots for the next night; while a night runs, raises 5 diggers and 5 haulers at once) · F4 open the next district · F5 open all districts.</summary>
        void HandleDebugKeys(Keyboard kb, GameSession s)
        {
            if (kb.f1Key.wasPressedThisFrame)
            {
                s.Wallet.Add(new ResourceSet(1000, 100, 100));
                ShowToast("[debug] +1000 Power +100 Metal +100 Wood", 1.5f);
            }
            if (kb.f2Key.wasPressedThisFrame && s.Clock.Phase == NightPhase.Running) s.Clock.Tick(s.Clock.Remaining + 1f);
            if (kb.f3Key.wasPressedThisFrame)
            {
                bool on = s.Stats.RemoveModifiersFromSource(DebugStressSource) == 0;
                if (on)
                {
                    s.Stats.AddModifier(new Core.Stats.StatModifier(Core.Stats.StatId.PlotCount, Core.Stats.StatOp.Add, 20, DebugStressSource));
                    // The nightly crew is retired (piece 2): the stress crew is raised at once, while a night runs.
                    if (s.Clock.Phase == NightPhase.Running) RaiseStressCrew();
                }
                ShowToast(on ? "[debug] stress ON (+20 plots next night; 5 diggers and 5 haulers raised now if a night is running)" : "[debug] stress OFF", 2f);
            }
            // F4 unlock the next district, F5 unlock them all. The fence moves at once; graves and nodes
            // in the new ground come with the next night's generation.
            if (kb.f4Key.wasPressedThisFrame || kb.f5Key.wasPressedThisFrame)
            {
                var map = FindAnyObjectByType<Gameplay.Districts.DistrictMap>();
                if (map == null) _toast = "[debug] no DistrictMap in the scene";
                else
                {
                    int before = map.UnlockedCount;
                    if (kb.f4Key.wasPressedThisFrame)
                    {
                        var next = map.Next;
                        map.UnlockNext();
                        _toast = next == null ? "[debug] every district is already open"
                            : $"[debug] opened {(next.def != null ? next.def.displayName : "district")} ({map.UnlockedCount}/{map.Count})";
                    }
                    else
                    {
                        map.UnlockAll();
                        _toast = $"[debug] opened {map.UnlockedCount - before} districts ({map.UnlockedCount}/{map.Count})";
                    }
                    if (map.UnlockedCount != before && s.Clock.Phase != NightPhase.Day) _toast += ", graves next night";
                }
                ShowToast(_toast, 2f);
            }
        }

        void OnGUI()
        {
            var s = GameSession.Current;
            if (s == null || s.Clock == null) return;
            EnsureStyles();
            if (Paused) return; // the Esc menu is the whole screen: nothing of the IMGUI HUD (crosshair included) shows over it

            float scale = Screen.height / 720f;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float w = Screen.width / scale, h = 720f;

            switch (s.Clock.Phase)
            {
                case NightPhase.Day:
                    if (_shopOpen) { if (tree == null) DrawShop(s, w, h); }
                    else DrawDay(s, w, h);
                    break;
                case NightPhase.Generate: // nightfall, spread over a few frames (the clock waits): the night HUD already
                case NightPhase.Running:
                case NightPhase.Overtime: DrawRunning(s, w, h, scale); break;
                case NightPhase.Report: DrawReport(s, w, h); break;
            }
        }

        void DrawDay(GameSession s, float w, float h)
        {
            int day = s.Clock.NightIndex + 1;
            if (_dayTitle == null || day != _dayTitleKey) { _dayTitleKey = day; _dayTitle = Loc.Format("hud.day.title", ("day", day)); }
            GUI.Label(new Rect(16, 12, 500, 40), _dayTitle, _big);
            DrawWallet(s, WalletTop);
            GUI.Label(new Rect(w * 0.5f - 6, h * 0.5f - 14, 20, 30), "+", _big);
            DrawStaminaBar(w, h); // the same rules in the workshop (spec: keep it simple)
            if (Paused) return;
            // At the counter an NPC prompt under the crosshair ("[E] Talk to Gary"); the stairs line stays top centre
            // (OvertimePrompt), drawn here only as the fallback for a scene without one.
            if (night != null && night.CanShop) DrawInteractPrompt(w * 0.5f, h * 0.5f + 30f, TalkToGaryText);
            else if (prompt == null) GUI.Label(new Rect(w * 0.5f - 220, h * 0.5f + 30, 440, 30), DayPromptText, _label);
            DrawToast(w, h);
            // No controls line (owner's night-6 playtest, 2026-11-21: "Controls at the bottom of the screen need to go away").
        }

        /// <summary>How long the "too full" line stays up after E was refused, once the crosshair is off the loot.</summary>
        const float RefusedLineSeconds = 1.5f;

        /// <summary>The counter's NPC prompt, beside the Interact key cap.</summary>
        public static string TalkToGaryText => Loc.Get("hud.prompt.talkToGary");
        /// <summary>The mailman's prompt, beside the Interact key cap.</summary>
        public static string TakeReportText => Loc.Get("hud.prompt.takeReport");

        /// <summary>
        /// The hint under the crosshair for loot (null = none): the Interact key alone, "[E]" (playtest 2026-11-22: no
        /// item name, no "pick up"; drawn as a key cap), or with no room for it "Too full — set your stack on the portal
        /// base" (post-playtest fix, 2026-11-21: E refuses, it no longer tosses your top item). After a refused E the
        /// line stays a moment even when the crosshair moves off.
        /// </summary>
        public string LootHint()
        {
            if (verbs == null) return null;
            var item = verbs.LookedAtLoot;
            // A tool in hand no longer matters: E puts it away and acts in the same press (playtest 2026-11-27).
            if (item != null) return verbs.WouldRefuse(item) ? PlayerVerbs.TooFullLine : InteractKeyLabel;
            return Time.time - verbs.LastRefusedAt < RefusedLineSeconds ? PlayerVerbs.TooFullLine : null;
        }

        // The 60 fps floor (Task 4): OnGUI runs twice a frame, so every HUD line is rebuilt only when what it shows
        // changes; in steady play the night HUD builds no strings. Keys are the values each line is made of.
        string _titleLine, _purseLine, _carryLine, _slotsLine, _targetLine, _smelterLine, _dayTitle;
        long _titleKey = long.MinValue, _carryKey = long.MinValue, _slotsKey = long.MinValue;
        int _dayTitleKey = int.MinValue;

        // Localization groundwork (Task 8): every converted line is cached with the language generation it was built
        // in. Loc.Generation moves on every language switch, and one check per frame (Update, and OvertimeLine for a
        // caller that asks between frames) forgets the lines so each is rebuilt once, in the new language.
        int _langGeneration = int.MinValue;

        /// <summary>The legacy body font for IMGUI text in <paramref name="set"/> (same TTF as the UI Toolkit body fallback); null = IMGUI's default font.</summary>
        public static Font BodyFontFor(FontSet set) => LanguageFonts.BodyFontFor(set);

        Font _imguiFont;
        GUIStyle[] _allStyles;

        // Every style takes the current script's body font (null puts the skin's default back).
        void ApplyFont()
        {
            // The array is made once, with the styles (EnsureStyles); a language change before that has nothing to set yet.
            if (_allStyles == null) return;
            for (int i = 0; i < _allStyles.Length; i++) _allStyles[i].font = _imguiFont;
        }

        void SyncLanguage()
        {
            int gen = Loc.Generation;
            if (gen == _langGeneration) return;
            _langGeneration = gen;
            LanguageFonts.Sync(); // the UI Toolkit fallbacks follow the language too
            _imguiFont = BodyFontFor(LanguageFonts.CurrentSet);
            ApplyFont();
            _titleLine = null; _titleKey = long.MinValue;
            _purseLine = null;
            _slotsLine = null; _slotsKey = long.MinValue;
            _targetLine = null; _targetKey = int.MinValue;
            _dayTitle = null; _dayTitleKey = int.MinValue;
            _haulLine = null; _haulShown = new HaulLeft(-1, -1);
            _graspLine = null;
        }

        string _graspLine;
        /// <summary>The label under the crosshair while the Grasp pulls, cached per language (no string building per frame).</summary>
        string GraspLine => _graspLine ?? (_graspLine = "<color=#7CFF9A>" + Loc.Get("hud.grasp") + "</color>");
        double _purseP = double.NaN;
        int _targetKey = int.MinValue, _smelterKey = int.MinValue, _benchKey = int.MinValue;
        string _benchLine;

        string TitleLine(GameSession s, bool overtime)
        {
            int secs = overtime ? -1 : (int)System.Math.Ceiling(Mathf.Max(0f, s.Clock.Remaining));
            long key = ((long)s.Clock.NightIndex << 32) | (uint)secs;
            if (_titleLine == null || key != _titleKey)
            {
                _titleKey = key;
                _titleLine = overtime
                    ? Loc.Format("hud.night.overtime", ("night", s.Clock.NightIndex))
                    : Loc.Format("hud.night.timer", ("night", s.Clock.NightIndex), ("time", NumberFormat.Clock(s.Clock.Remaining)));
            }
            return _titleLine;
        }

        string PurseLine(GameSession s)
        {
            double p = s.Wallet.Get(Resource.Power);
            if (_purseLine == null || p != _purseP)
            {
                _purseP = p;
                _purseLine = Purse(s);
            }
            return _purseLine;
        }

        /// <summary>
        /// The wallet icon's size in the HUD's 720-high units: 21 = ~32 px at 1080p, scaled with the HUD (playtest
        /// 2026-11-22: "slightly larger"; it was 17, with 16 pt numbers, now 19).
        /// </summary>
        public const float WalletIconSize = 21f;
        public const float WalletTop = 50f;
        const float WalletIconGap = 5f, WalletSpacing = 24f, WalletFont = 19f;
        readonly float[] _walletX = new float[3];   // each entry's left edge and full width, for the flash and the "+x"
        readonly float[] _walletW = new float[3];
        // Power only (core-loop rebuild, 2026-12-04): it is the one currency. Metal and Wood stay in the Wallet's storage
        // (the Resource enum is append-only and saved) but never reach it any more, so the HUD no longer shows them.
        static readonly Resource[] WalletOrder = { Resource.Power };
        readonly string[] _walletText = new string[3];
        readonly double[] _walletValue = { double.NaN, double.NaN, double.NaN };
        readonly float[] _walletWidth = new float[3];
        readonly GUIContent _walletContent = new();

        /// <summary>
        /// Top left: an icon and a number per resource (owner's night-6 playtest, 2026-11-21: icons instead of the words).
        /// Each number and its measured width are rebuilt only when that resource changes. Without icons, the old words.
        /// </summary>
        void DrawWallet(GameSession s, float y)
        {
            DrawWalletRow(s, y);
            // The contract count sits under the wallet and its deposit feed (only once the bench is built).
            var contract = ContractLine();
            if (contract != null) GUI.Label(new Rect(16f, y + ContractDrop, 320f, 24f), contract, _label);
            // The shift order, under the wallet (and the contract line): the night view only.
            var order = OrderLine();
            if (order != null) GUI.Label(new Rect(16f, y + OrderDrop, OrderLineWidth, OrderLineHeight), order, _label);
        }

        /// <summary>The order line's top (below the contract line's row), its width and its height (two lines of the label: a long order wraps), in the HUD's 720-high units.</summary>
        public const float OrderTop = ContractTop + 26f, OrderLineWidth = 640f, OrderLineHeight = 44f;
        const float OrderDrop = OrderTop - WalletTop;

        /// <summary>The contract line's top: under the deposit feed's row (FeedTop, 24 high) with a gap, in the HUD's 720-high units.</summary>
        public const float ContractTop = FeedTop + 24f + 6f;
        const float ContractDrop = ContractTop - WalletTop;

        void DrawWalletRow(GameSession s, float y)
        {
            if (icons == null) { GUI.Label(new Rect(16, y, 600, 30), PurseLine(s), _label); return; }
            float x = 16f;
            for (int i = 0; i < WalletOrder.Length; i++)
            {
                var r = WalletOrder[i];
                double v = s.Wallet.Get(r);
                if (_walletText[i] == null || v != _walletValue[i])
                {
                    _walletValue[i] = v;
                    _walletText[i] = NumberFormat.Short(v);
                    _walletContent.text = _walletText[i];
                    _walletWidth[i] = _walletLabel.CalcSize(_walletContent).x;
                }
                var tex = icons.Get(r);
                _walletX[i] = x;
                float flash = WalletFlash(r);
                if (flash > 0f)
                {
                    // The entry that just gained flashes a soft green behind it.
                    if (_white == null) _white = Texture2D.whiteTexture;
                    var glow = new Color(GainGreen.r, GainGreen.g, GainGreen.b, 0.32f * flash);
                    GUI.DrawTexture(new Rect(x - 5f, y - 2f, WalletIconSize + WalletIconGap + _walletWidth[i] + 12f, WalletIconSize + 8f),
                        _white, ScaleMode.StretchToFill, true, 0f, glow, 0f, 6f);
                }
                if (tex != null) GUI.DrawTexture(new Rect(x, y + 2f, WalletIconSize, WalletIconSize), tex, ScaleMode.ScaleToFit, true);
                x += WalletIconSize + WalletIconGap;
                var old = GUI.contentColor;
                if (flash > 0f) GUI.contentColor = Color.Lerp(Color.white, GainGreen, flash);
                GUI.Label(new Rect(x, y, _walletWidth[i] + 4f, 28f), _walletText[i], _walletLabel);
                GUI.contentColor = old;
                x += _walletWidth[i];
                _walletW[i] = x - _walletX[i];
                // The small "+x" floats up beside the number and fades.
                if (_float[(int)r] > 0f && _floatText[(int)r] != null)
                {
                    float t = 1f - _float[(int)r] / FloatSeconds;
                    var c = GUI.color;
                    GUI.color = new Color(GainGreen.r, GainGreen.g, GainGreen.b, 1f - t * t);
                    GUI.Label(new Rect(x + 3f, y - 4f - t * FloatRise, 80f, 22f), _floatText[(int)r], _gainStyle);
                    GUI.color = c;
                }
                x += WalletSpacing;
            }
        }

        /// <summary>
        /// The carry count above the tool slots, bottom right (playtest 2026-11-22: "Carrying x/3 in the top left needs to
        /// go, once you pick something up a simple x/y above the tool selection"): "2 / 3" while anything is carried,
        /// nothing when empty; red-tinted when full. Rebuilt only when a number changes.
        /// </summary>
        public string CarryLine()
        {
            if (playerCarry == null || playerCarry.UsedSlots <= 0) return null;
            long key = ((long)playerCarry.UsedSlots << 32) | ((long)playerCarry.Capacity << 1) | (playerCarry.IsFull ? 1L : 0L);
            if (_carryLine == null || key != _carryKey)
            {
                _carryKey = key;
                _carryLine = $"{playerCarry.UsedSlots} / {playerCarry.Capacity}";
            }
            return _carryLine;
        }

        void DrawCarry(float w, float h)
        {
            var line = CarryLine();
            if (line == null) return;
            var old = GUI.contentColor;
            if (playerCarry.IsFull) GUI.contentColor = new Color(1f, 0.62f, 0.5f);
            GUI.Label(new Rect(w - SlotsMargin - 200f, h - SlotsMargin - SlotsHeight - 26f, 200f, 24f), line, _carryStyle);
            GUI.contentColor = old;
        }

        // ───────────────────────────── the work bar ─────────────────────────────
        // Playtest 2026-11-22 (owner: "The health bars for the graves/trees etc are broken that are always just showing
        // as empty. Lets also have them float centered over the item itself"): the bar was two GUI.Boxes, the fill on a
        // 1x1 texture under the skin's 9-slice border, so it never drew; it is now two textured quads, and it floats
        // over the target (a point above its colliders' bounds, found once per target), shown once work has started.
        // The "Grave — hold LMB to dig" line is gone (the tutorial teaches it, the controls are in Options); only the
        // wrong-tool line stays, under the bar.

        public const float WorkBarWidth = 120f, WorkBarHeight = 9f;
        static readonly Color WorkBarBack = new(0.04f, 0.05f, 0.05f, 0.7f);
        static readonly Color WorkBarFill = new(0.55f, 0.9f, 0.45f, 0.95f);
        static readonly System.Collections.Generic.List<Collider> s_colliders = new();
        object _anchorRef;
        Vector3 _anchorLocal;   // in the target's local space, so a sinking mound or a summon does not leave it behind
        Camera _cam;

        /// <summary>The world point the work bar floats at for <paramref name="target"/> (cached per target).</summary>
        public Vector3 WorkBarAnchor(IWorkTarget target)
        {
            var t = target.transform;
            if (!ReferenceEquals(_anchorRef, target))
            {
                _anchorRef = target;
                t.GetComponentsInChildren(false, s_colliders);
                bool any = false;
                var b = new Bounds(t.position, Vector3.zero);
                foreach (var c in s_colliders)
                {
                    if (c == null || !c.enabled) continue;
                    if (!any) { b = c.bounds; any = true; } else b.Encapsulate(c.bounds);
                }
                s_colliders.Clear();
                // Just over the top of a grave's mound and headstone; on a tall tree, at about head height.
                float top = any ? Mathf.Min(b.max.y + 0.3f, b.min.y + 2.1f) : t.position.y + 1f;
                var world = new Vector3(any ? b.center.x : t.position.x, top, any ? b.center.z : t.position.z);
                _anchorLocal = t.InverseTransformPoint(world);
            }
            return t.TransformPoint(_anchorLocal);
        }

        /// <summary>
        /// The work bar's rect in HUD units for <paramref name="target"/> (false = behind the camera, not drawn):
        /// centred on the anchor's screen point, kept on screen.
        /// </summary>
        public bool WorkBarRect(IWorkTarget target, float scale, float w, float h, out Rect bar)
        {
            bar = default;
            if (_cam == null || !_cam.isActiveAndEnabled) _cam = Camera.main;
            if (_cam == null) return false;
            var sp = _cam.WorldToScreenPoint(WorkBarAnchor(target));
            if (sp.z <= 0.05f) return false;
            float x = sp.x / scale, y = (Screen.height - sp.y) / scale;
            x = Mathf.Clamp(x, WorkBarWidth * 0.5f + 8f, w - WorkBarWidth * 0.5f - 8f);
            y = Mathf.Clamp(y, 90f, h - 80f);
            bar = new Rect(x - WorkBarWidth * 0.5f, y - WorkBarHeight * 0.5f, WorkBarWidth, WorkBarHeight);
            return true;
        }

        void DrawRunning(GameSession s, float w, float h, float scale)
        {
            bool overtime = s.Clock.Phase == NightPhase.Overtime;
            if (ShowsNightTitle(s)) GUI.Label(new Rect(16, 12, 500, 40), TitleLine(s, overtime), _big);
            DrawWallet(s, WalletTop);

            // Crosshair
            GUI.Label(new Rect(w * 0.5f - 6, h * 0.5f - 14, 20, 30), "+", _big);

            var target = verbs != null ? verbs.Target : null;
            // An idle coffin bench under the crosshair is not work: say what it needs (under any loot hint) instead.
            var benchNeeds = BenchNeedsHint();
            if (target is Gameplay.Coffins.CoffinBench idle && !idle.IsWorkable) target = null;
            if (target != null)
            {
                bool wrong = verbs.WrongTool;
                if ((target.Progress > 0f || wrong) && WorkBarRect(target, scale, w, h, out var bar))
                {
                    if (_white == null) _white = Texture2D.whiteTexture;
                    GUI.DrawTexture(new Rect(bar.x - 1.5f, bar.y - 1.5f, bar.width + 3f, bar.height + 3f), _white, ScaleMode.StretchToFill, true, 0f, WorkBarBack, 0f, 4f);
                    float fill = Mathf.Clamp01(target.Progress);
                    if (fill > 0f) GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width * fill, bar.height), _white, ScaleMode.StretchToFill, true, 0f, WorkBarFill, 0f, 3f);
                }
                if (wrong)
                {
                    var proper = ToolRules.ToolFor(target.Kind);
                    bool has = verbs.Has(proper);
                    int key = (has ? 2 : 0) | ((int)proper << 2) | (s.Stats.GetInt(ToolTierStat(proper)) << 8);
                    if (_targetLine == null || key != _targetKey)
                    {
                        _targetKey = key;
                        _targetLine = has
                            ? Loc.Format("hud.target.needsHandsOr", ("tool", SlotName(s, proper)))
                            : Loc.Get("hud.target.needsHands");
                    }
                    GUI.Label(new Rect(w * 0.5f - 210, h * 0.5f + 24, 420, 24), _targetLine, _centreLabel);
                }
            }
            else
            {
                var line = LootHint();
                if (ReferenceEquals(line, _keyLabel)) DrawInteractPrompt(w * 0.5f, h * 0.5f + 22f, null);
                else if (line != null) GUI.Label(new Rect(w * 0.5f - 210, h * 0.5f + 24, 420, 24), line, _centreLabel);
                if (benchNeeds != null)
                    GUI.Label(new Rect(w * 0.5f - 210, h * 0.5f + (line != null ? 48 : 24), 420, 24), benchNeeds, _centreLabel);
            }
            if (verbs != null && verbs.IsPulling)
                GUI.Label(new Rect(w * 0.5f - 90, h * 0.5f - 50, 220, 24), GraspLine, _label);
            DrawSlots(s, w, h);
            DrawCarry(w, h);
            DrawStaminaBar(w, h);
            DrawManaBar(s, w, h);
            DrawRaiseType(w, h);
            DrawWhyNot(w, h);

            // Near the smelter: what's in it and what it needs.
            var smelter = Gameplay.Smelting.Smelter.Active;
            // Unbuilt, the site says nothing (playtest 2026-11-22: "doesnt need the explanation text").
            if (smelter != null && smelter.Built && playerCarry != null)
            {
                var d = playerCarry.transform.position - smelter.HearthCentre;
                d.y = 0f;
                if (d.sqrMagnitude <= SmelterHudRange * SmelterHudRange)
                {
                    // Status() reads the hearth, the phase and Banked Coals: rebuilt when any of them moves.
                    var c = smelter.Core;
                    int key = smelter.Built ? 1 + (c.Ore << 1) + (c.Fuel << 8) + (c.Smelting << 16) + ((int)s.Clock.Phase << 22) + ((c.OreRoom == 0 ? 1 : 0) << 26)
                                              + ((s.Stats.GetInt(Core.Stats.StatId.SmelterKeep) >= 1 ? 1 : 0) << 27) : 0;
                    if (_smelterLine == null || key != _smelterKey) { _smelterKey = key; _smelterLine = smelter.Status(); }
                    GUI.Label(new Rect(w * 0.5f - SmelterLineWidth * 0.5f, h * 0.5f + 70, SmelterLineWidth, SmelterLineHeight), _smelterLine, _label);
                }
            }

            // Near the coffin bench: its table and the craft under way (like the smelter's line; unbuilt, nothing).
            var line2 = BenchStatusLine();
            if (line2 != null) GUI.Label(new Rect(w * 0.5f - 230, h * 0.5f + 94, 460, 24), line2, _label);

            // The built scene draws the overtime prompt and its haul line in UI Toolkit (OvertimePrompt); this is the
            // fallback for a scene without one. The haul line sits top right (night-6 playtest, 2026-11-21).
            if (overtime && prompt == null)
            {
                GUI.Label(new Rect(w * 0.5f - 260, 14, 520, 30), $"<b>{OvertimePrompt.Text}</b>", _label);
                GUI.Label(new Rect(w - 16 - 520, 12, 520, 22), OvertimeLine(), _haulStyle);
            }

            if (Paused) return;
            DrawToast(w, h);
        }

        /// <summary>
        /// What the coffin bench under the crosshair still needs ("Needs 1 more wood"), or null: only while the aimed
        /// bench is built and not workable. Cached strings (<see cref="Gameplay.Coffins.CoffinBench.NeedsLine"/>).
        /// </summary>
        public string BenchNeedsHint()
        {
            if (verbs == null || !(verbs.Target is Gameplay.Coffins.CoffinBench bench) || bench.IsWorkable) return null;
            // After dark the table accepts nothing, so it must not say what it needs (Task 3 review): nightfall and overtime
            // show a fixed line, the Day nothing. Only the running night names what is missing.
            var s = GameSession.Current;
            var phase = s != null && s.Clock != null ? s.Clock.Phase : NightPhase.Day;
            if (phase == NightPhase.Generate || phase == NightPhase.Overtime) return bench.Built ? ContractCopy.BenchClosedHint : null;
            if (phase != NightPhase.Running) return null;
            return bench.NeedsLine();
        }

        /// <summary>
        /// "Coffins 128 / 6,969" under the wallet, once the bench is built (CoffinBenchBuilt >= 1); otherwise null. The string is
        /// rebuilt only when the count changes (thousands separators, invariant culture), so OnGUI allocates nothing.
        /// </summary>
        public string ContractLine()
        {
            var s = GameSession.Current;
            if (s == null || s.Stats == null || s.Stats.GetInt(Core.Stats.StatId.CoffinBenchBuilt) < 1) return null;
            long target = s.Config != null ? s.Config.contractTarget : ContractCopy.DefaultTarget;
            if (_contractLine == null || s.Contract != _contractShown || target != _contractTargetShown)
            {
                _contractShown = s.Contract; _contractTargetShown = target;
                _contractLine = ContractCopy.HudLine(s.Contract, target);
            }
            return _contractLine;
        }

        /// <summary>
        /// "Order: 3/4 Wood, 0/1 Ingot" under the wallet while the night runs (Running or Overtime) and there is an order, a
        /// met line in green (Task 10); otherwise null. Rebuilt only when the order, a delivered amount or the language
        /// changes, so OnGUI allocates nothing for it.
        /// </summary>
        public string OrderLine()
        {
            var s = GameSession.Current;
            if (s == null || s.Clock == null) return null;
            var order = s.Order;
            var phase = s.Clock.Phase;
            if (order == null || (phase != NightPhase.Running && phase != NightPhase.Overtime)) return null;
            SyncLanguage();
            var lines = order.Lines;
            bool changed = _orderLine == null || !ReferenceEquals(order, _orderShown) || _orderDelivered.Length != lines.Length || Loc.Generation != _orderGeneration;
            if (!changed)
                for (int i = 0; i < lines.Length; i++)
                    if (lines[i].delivered != _orderDelivered[i]) { changed = true; break; }
            if (changed)
            {
                _orderShown = order;
                _orderGeneration = Loc.Generation;
                if (_orderDelivered.Length != lines.Length) _orderDelivered = new double[lines.Length];
                for (int i = 0; i < lines.Length; i++) _orderDelivered[i] = lines[i].delivered;
                _orderLine = OrderCopy.HudLine(order);
            }
            return _orderLine;
        }

        string _orderLine;
        ShiftOrder _orderShown;
        double[] _orderDelivered = System.Array.Empty<double>();
        int _orderGeneration = -1;

        string _contractLine;
        long _contractShown = -1, _contractTargetShown = -1;

        /// <summary>
        /// The bench's status line while the player is within <see cref="BenchHudRange"/> of a built bench, else null.
        /// <see cref="Gameplay.Coffins.CoffinBench.Status"/> formats, so it is rebuilt only when a count, the craft's
        /// whole percent, the phase or Lumber Stockpile changes.
        /// </summary>
        public string BenchStatusLine()
        {
            var bench = Gameplay.Coffins.CoffinBench.Active;
            var s = GameSession.Current;
            if (bench == null || !bench.Built || playerCarry == null || s == null || s.Clock == null) return null;
            var d = playerCarry.transform.position - bench.TableCentre;
            d.y = 0f;
            if (d.sqrMagnitude > BenchHudRange * BenchHudRange) return null;
            var c = bench.Core;
            int pct = Mathf.RoundToInt(bench.ProgressShown() * 100f);
            int key = 1 + c.Wood + (c.Ingots << BenchWoodBits) + (pct << (BenchWoodBits + BenchIngotBits))
                      + ((int)s.Clock.Phase << 24) + ((s.Stats.GetInt(Core.Stats.StatId.CoffinKeep) >= 1 ? 1 : 0) << 28);
            if (_benchLine == null || key != _benchKey) { _benchKey = key; _benchLine = bench.Status(); }
            return _benchLine;
        }

        HaulLeft _haulShown = new(-1, -1);
        string _haulLine;

        /// <summary>
        /// Overtime: how much is still to haul ("3 lying · 5 on the way"), or that nothing is and the stairs are next.
        /// Information only. The string is rebuilt only when a count changes, so OnGUI allocates nothing per frame.
        /// </summary>
        public string OvertimeLine()
        {
            SyncLanguage();
            var left = HaulLeft.Count();
            if (_haulLine == null || left.Lying != _haulShown.Lying || left.OnTheWay != _haulShown.OnTheWay)
            {
                _haulShown = left;
                _haulLine = left.Line();
            }
            return _haulLine;
        }

        /// <summary>
        /// After a shift: the mailman waits in the workshop until you take the newsletter (E), then it opens
        /// as "The Daily Grind", Necromancer Industries' internal newsletter.
        /// </summary>
        void DrawReport(GameSession s, float w, float h)
        {
            if (night == null) return;
            if (!night.ReportOpen)
            {
                GUI.Label(new Rect(16, 12, 600, 40), $"Clocked off — Night {night.LastReport.Night}", _big);
                DrawWallet(s, WalletTop);
                GUI.Label(new Rect(w * 0.5f - 6, h * 0.5f - 14, 20, 30), "+", _big);
                if (Paused) return;
                if (night.CanTakeReport) DrawInteractPrompt(w * 0.5f, h * 0.5f + 30f, TakeReportText);
                else GUI.Label(new Rect(w * 0.5f - 260, h * 0.5f + 30, 520, 30), "The postman is waiting in the workshop with your shift report", _centreLabel);
                DrawToast(w, h);
                return;
            }

            // Drawn as a sheet of paper (ReportPaper). The built scene always wires the paper, so while the report is
            // open IMGUI draws nothing at all; the layout below is only a fallback for a scene without one.
            if (paper != null) return;

            var issue = night.LastIssue;
            var rect = new Rect(w * 0.5f - 300, 30, 600, h - 60);
            GUILayout.BeginArea(rect, GUI.skin.window);
            GUILayout.Label($"<size=34><b>{issue?.Masthead}</b></size>", _paperTitle);
            GUILayout.Label($"<i>{issue?.Edition}</i>", _paperEdition);
            GUILayout.Space(6);
            _paperScroll = GUILayout.BeginScrollView(_paperScroll);
            if (issue != null)
                foreach (var section in issue.Sections)
                {
                    GUILayout.Label($"<b>{section.Heading.ToUpperInvariant()}</b>", _paperHeading);
                    GUILayout.Label(section.Body, _paperBody);
                    GUILayout.Space(8);
                }
            foreach (var extra in ReportExtras(s))
            {
                GUILayout.Label($"<b>{extra.Heading.ToUpperInvariant()}</b>", _paperHeading);
                GUILayout.Label(extra.Body, _paperBody);
            }
            GUILayout.EndScrollView();
            if (GUILayout.Button("File it away (E)", GUILayout.Height(36))) night.CloseReport();
            GUILayout.EndArea();
        }

        /// <summary>Notices printed after the newsletter: the end of the browser demo, the win.</summary>
        public static System.Collections.Generic.List<NewsletterSection> ReportExtras(GameSession s)
        {
            var list = new System.Collections.Generic.List<NewsletterSection>();
            if (s == null) return list;
            if (s.DemoComplete && !s.HasWon)
                list.Add(new NewsletterSection("End Of The Demo",
                    "You've bought everything the Necromancer sells in the browser. The full graveyard (all thirteen " +
                    "districts, the deeper tools and the rest of the staff) is in the full game for Windows. " +
                    "You can keep digging here as long as you like."));
            if (s.HasWon)
                list.Add(new NewsletterSection("Special Announcement",
                    WinLine(s.PlayerName)));
            return list;
        }

        /// <summary>The win notice, naming the player (a blank name reads as the default).</summary>
        public static string WinLine(string playerName) => ContractCopy.WinLine(playerName);

        void DrawShop(GameSession s, float w, float h)
        {
            var rect = new Rect(w * 0.5f - 320, 40, 640, h - 80);
            GUILayout.BeginArea(rect, GUI.skin.window);
            GUILayout.Label("The Necromancer's Counter", _big);
            GUILayout.Label(Purse(s), _label);
            _shopScroll = GUILayout.BeginScrollView(_shopScroll);

            UpgradeBranch? lastBranch = null;
            foreach (var def in s.Config.upgrades)
            {
                if (def == null) continue;
                if (lastBranch != def.branch)
                {
                    lastBranch = def.branch;
                    GUILayout.Space(6);
                    GUILayout.Label(def.branch.ToString().ToUpperInvariant(), _label);
                }

                int level = s.Upgrades.LevelOf(def);
                var check = s.Upgrades.Check(def);
                GUILayout.BeginHorizontal(GUI.skin.box);
                // Tiered upgrades name the next thing you'd get ("Digging Tool: Wooden Shovel").
                string title = def.levelNames != null && def.levelNames.Length > 0
                    ? $"{UpgradeTree.Shown(def.displayName)}: {UpgradeTree.Shown(def.NameForLevel(level < def.maxLevel ? level + 1 : level))}"
                    : UpgradeTree.Shown(def.displayName);
                GUILayout.Label($"{title}  [{level}/{def.maxLevel}]\n<size=12>{UpgradeTree.Shown(def.description)}</size>", _label, GUILayout.Width(400));
                string label = check switch
                {
                    PurchaseCheck.MaxLevel => "MAX",
                    PurchaseCheck.Locked => "Locked",
                    // A promotion gate names what it needs, not a price nobody can pay yet ("Needs promotion: Foreman").
                    PurchaseCheck.NeedsRank => RankGateLabel(def, s.Upgrades),
                    PurchaseCheck.NotInEdition => "Full game",
                    _ => $"{NumberFormat.Short(s.Upgrades.NextCost(def))} {def.costResource}",
                };
                GUI.enabled = check == PurchaseCheck.Ok;
                if (GUILayout.Button(label, GUILayout.Height(40))) s.Upgrades.TryPurchase(def);
                GUI.enabled = true;
                GUILayout.EndHorizontal();
            }

            GUILayout.EndScrollView();
            if (GUILayout.Button("Leave the counter (E)", GUILayout.Height(40))) _shopOpen = false;
            GUILayout.EndArea();
        }

        /// <summary>The fallback shop button for a node behind a promotion gate: what it needs, else "Locked".</summary>
        static string RankGateLabel(UpgradeDef def, UpgradeService upgrades)
        {
            string need = UpgradeTree.Requirement(def, upgrades);
            return string.IsNullOrEmpty(need) ? "Locked" : need;
        }

        /// <summary>Tool slots in the bottom right: what you can switch to, the one in hand highlighted.</summary>
        void DrawSlots(GameSession s, float w, float h)
        {
            if (verbs == null) return;
            long key = (long)verbs.Equipped;
            for (int i = 0; i < 4; i++)
            {
                var tool = (Equip)i;
                if (verbs.Has(tool)) key |= (1L + s.Stats.GetInt(ToolTierStat(tool))) << (4 + i * 8);
            }
            if (_slotsLine == null || key != _slotsKey)
            {
                _slotsKey = key;
                var sb = new System.Text.StringBuilder();
                for (int i = 0; i < 4; i++)
                {
                    var tool = (Equip)i;
                    if (!verbs.Has(tool)) continue;
                    if (sb.Length > 0) sb.Append("    ");
                    string name = SlotName(s, tool);
                    sb.Append(verbs.Equipped == tool ? $"<b>[{i + 1}] {name}</b>" : $"<color=#9a9a9a>[{i + 1}] {name}</color>");
                }
                _slotsLine = sb.ToString();
            }
            // Bottom right, right-aligned, 16 units from the edges (owner's night-6 playtest, 2026-11-21).
            GUI.Label(SlotsRect(w, h), _slotsLine, _slotsStyle);
        }

        public const float SlotsMargin = 16f;
        public const float SlotsWidth = 760f, SlotsHeight = 26f;

        /// <summary>The tool slot line's rect (its text is right-aligned in it). Allocates nothing.</summary>
        public static Rect SlotsRect(float w, float h) => new Rect(w - SlotsMargin - SlotsWidth, h - SlotsMargin - SlotsHeight, SlotsWidth, SlotsHeight);

        /// <summary>The tier stat a slot's name is read from (Hands has none: ToolTier stands in, harmlessly).</summary>
        static Core.Stats.StatId ToolTierStat(Equip tool) => tool switch
        {
            Equip.Axe => Core.Stats.StatId.AxeTier,
            Equip.Pick => Core.Stats.StatId.PickTier,
            _ => Core.Stats.StatId.ToolTier,
        };

        static string SlotName(GameSession s, Equip tool) => tool switch
        {
            Equip.Hands => Loc.Get("tool.hands"),
            Equip.Digger => s.Stats.GetInt(Core.Stats.StatId.ToolTier) switch { 1 => Loc.Get("tool.gardenSpade"), 2 => Loc.Get("tool.woodenShovel"), _ => Loc.Get("tool.ironShovel") },
            Equip.Axe => s.Stats.GetInt(Core.Stats.StatId.AxeTier) switch { 1 => Loc.Get("tool.hatchet"), 2 => Loc.Get("tool.woodsmansAxe"), _ => Loc.Get("tool.ironAxe") },
            Equip.Pick => s.Stats.GetInt(Core.Stats.StatId.PickTier) switch { 1 => Loc.Get("tool.oldPick"), 2 => Loc.Get("tool.ironPick"), _ => Loc.Get("tool.steelPick") },
            _ => tool.ToString(),
        };

        // The wallet's words, drawn only when the resource icons are missing (and in the fallback shop). Power only.
        static string Purse(GameSession s) =>
            $"{Loc.Get("res.power")}  {NumberFormat.Short(s.Wallet.Get(Resource.Power))}";

        void EnsureStyles()
        {
            if (_big != null) return;
            _big = new GUIStyle(GUI.skin.label) { fontSize = 24, fontStyle = FontStyle.Bold, richText = true };
            _big.normal.textColor = new Color(0.95f, 0.92f, 0.8f);
            _label = new GUIStyle(GUI.skin.label) { fontSize = (int)LabelFontSize, richText = true, wordWrap = true };
            _label.normal.textColor = new Color(0.9f, 0.9f, 0.9f);
            _walletLabel = new GUIStyle(_label) { wordWrap = false, alignment = TextAnchor.UpperLeft, fontSize = (int)WalletFont };
            _feedStyle = new GUIStyle(_label) { wordWrap = false, alignment = TextAnchor.UpperLeft, fontSize = 16 };
            _feedStyle.normal.textColor = GainGreen;
            _gainStyle = new GUIStyle(_label) { wordWrap = false, alignment = TextAnchor.UpperLeft, fontSize = 15, fontStyle = FontStyle.Bold };
            _gainStyle.normal.textColor = Color.white; // tinted green by GUI.color
            _keyCapStyle = new GUIStyle(_label) { wordWrap = false, alignment = TextAnchor.MiddleCenter, fontSize = 15, fontStyle = FontStyle.Bold };
            _keyCapStyle.normal.textColor = new Color(0.92f, 1f, 0.92f);
            _promptStyle = new GUIStyle(_label) { wordWrap = false, alignment = TextAnchor.MiddleLeft, fontSize = 16 };
            _carryStyle = new GUIStyle(_label) { wordWrap = false, alignment = TextAnchor.MiddleRight, fontSize = 17, fontStyle = FontStyle.Bold };
            _centreLabel = new GUIStyle(_label) { alignment = TextAnchor.UpperCenter };
            _slotsStyle = new GUIStyle(_label) { wordWrap = false, alignment = TextAnchor.MiddleRight };
            _haulStyle = new GUIStyle(_label) { wordWrap = false, alignment = TextAnchor.UpperRight, fontSize = 13 };
            _raiseTypeStyle = new GUIStyle(_label) { wordWrap = false, alignment = TextAnchor.MiddleRight, fontSize = 13 };
            _raiseTypeStyle.normal.textColor = ManaFillColor;
            _paperTitle = new GUIStyle(GUI.skin.label) { richText = true, alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            _paperTitle.normal.textColor = new Color(0.95f, 0.9f, 0.75f);
            _paperEdition = new GUIStyle(GUI.skin.label) { richText = true, alignment = TextAnchor.MiddleCenter, fontSize = 13 };
            _paperEdition.normal.textColor = new Color(0.75f, 0.72f, 0.62f);
            _paperHeading = new GUIStyle(GUI.skin.label) { richText = true, fontSize = 15 };
            _paperHeading.normal.textColor = new Color(0.55f, 0.95f, 0.6f);
            _paperBody = new GUIStyle(GUI.skin.label) { richText = true, wordWrap = true, fontSize = 15 };
            _paperBody.normal.textColor = new Color(0.9f, 0.9f, 0.88f);
            _allStyles = new[] { _big, _feedStyle, _gainStyle, _keyCapStyle, _promptStyle, _carryStyle, _centreLabel, _label, _walletLabel, _slotsStyle, _haulStyle, _raiseTypeStyle, _paperTitle, _paperEdition, _paperHeading, _paperBody };
            ApplyFont();
        }
    }
}
