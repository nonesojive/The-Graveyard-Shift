using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Night;
using GraveyardShift.Data;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Player;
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
            s == null || s.Clock == null || night == null || !night.IsOnboardingNight || !s.Clock.TimerHeld;

        /// <summary>The Esc menu is up (it pauses the game and frees the cursor).</summary>
        bool Paused => menu != null && menu.IsOpen;
        /// <summary>The upgrade tree is wanted open (E at the counter).</summary>
        public bool ShopOpen => _shopOpen;
        bool _paperShown;
        bool _shopOpen;
        Vector2 _paperScroll;
        Vector2 _shopScroll;
        GUIStyle _big, _toastStyle, _label, _walletLabel, _slotsStyle, _haulStyle, _box, _paperTitle, _paperEdition, _paperHeading, _paperBody;
        string _toast;
        float _toastTimer;

        void OnEnable() => Portal.Deposited += OnDeposited;
        void OnDisable() => Portal.Deposited -= OnDeposited;

        void OnDeposited(ResourceSet gained, int count, CarryStack who)
        {
            if (who != playerCarry) return;
            ShowDeposit(gained, count);
        }

        /// <summary>The deposit toast drawn as icons (night-6 spec item 8): "[gem] +12  [log] +3  (2 items)".</summary>
        const float ToastIconSize = 24f, ToastIconGap = 4f, ToastSpacing = 14f;
        bool _toastIcons;                       // true: draw _toastText per resource with its icon, then _toastTail
        readonly string[] _toastText = new string[ResourceSet.Count]; // null = that resource gained nothing
        readonly float[] _toastWidth = new float[ResourceSet.Count];
        string _toastTail;
        float _toastTailWidth;
        bool _toastMeasured;
        readonly GUIContent _toastContent = new();

        /// <summary>True while the toast is the icon form (no resource words); false for words or a debug line.</summary>
        public bool ToastUsesIcons => _toastIcons;
        /// <summary>The toast's text as drawn: in the icon form the numbers and the item count, never a resource word.</summary>
        public string ToastText => _toastIcons ? string.Join(" ", _toastText) + " " + _toastTail : _toast;

        /// <summary>
        /// Sets the deposit toast. Strings are built here, once per deposit, never in OnGUI. With icons wired the words
        /// Power / Metal / Wood are replaced by their icons; without them the old words line.
        /// </summary>
        public void ShowDeposit(ResourceSet gained, int count)
        {
            _toastTail = $"({count} item{(count == 1 ? "" : "s")})";
            if (icons != null)
            {
                _toastIcons = true;
                for (int i = 0; i < ResourceSet.Count; i++)
                {
                    double v = gained[(Resource)i];
                    _toastText[i] = v > 0 ? "+" + NumberFormat.Short(v) : null;
                }
                _toast = null;
                _toastMeasured = false;
            }
            else
            {
                _toastIcons = false;
                _toast = $"{gained.ToGainString()}  {_toastTail}";
            }
            _toastTimer = 2f;
        }

        /// <summary>Debug and other plain-text toasts.</summary>
        void ShowToast(string text, float seconds)
        {
            _toastIcons = false;
            _toast = text;
            _toastTimer = seconds;
        }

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
                    _toastWidth[i] = _toastStyle.CalcSize(_toastContent).x;
                }
                _toastContent.text = _toastTail;
                _toastTailWidth = _toastStyle.CalcSize(_toastContent).x;
                _toastMeasured = true;
            }
            float total = _toastTailWidth;
            for (int i = 0; i < ResourceSet.Count; i++)
                if (_toastText[i] != null) total += ToastIconSize + ToastIconGap + _toastWidth[i] + ToastSpacing;
            float x = w * 0.5f - total * 0.5f, y = h * 0.3f;
            for (int i = 0; i < ResourceSet.Count; i++)
            {
                if (_toastText[i] == null) continue;
                var tex = icons != null ? icons.Get((Resource)i) : null;
                if (tex != null) GUI.DrawTexture(new Rect(x, y + 4f, ToastIconSize, ToastIconSize), tex, ScaleMode.ScaleToFit, true);
                x += ToastIconSize + ToastIconGap;
                GUI.Label(new Rect(x, y, _toastWidth[i] + 4f, 40f), _toastText[i], _toastStyle);
                x += _toastWidth[i] + ToastSpacing;
            }
            GUI.Label(new Rect(x, y, _toastTailWidth + 4f, 40f), _toastTail, _toastStyle);
        }

        // ───────────────────────────── the stamina bar ─────────────────────────────
        // Bottom centre, slim (spec 2026-11-21-stamina-design): shown while stamina is below full, fades out once full,
        // pulses while exhausted. State is advanced once a frame in Update; OnGUI only draws two cached-texture quads
        // (no strings, no allocation).

        // Bottom 50: just above the slot bar's row (bottom right, 16 + 26), so they never overlap on a narrow screen.
        public const float StaminaBarWidth = 240f, StaminaBarHeight = 8f, StaminaBarBottom = 50f;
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

        Texture2D _white;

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
        InputAction _pause, _interact;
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
            if (map != null && !map.enabled) map.Enable();
        }

        void Update()
        {
            var kb = Keyboard.current; // the debug F-keys only; Esc and E come from the Pause and Interact actions
            ResolveActions();
            bool pausePressed = _pause != null && _pause.WasPressedThisFrame();
            bool interactPressed = _interact != null && _interact.WasPressedThisFrame();
            var s = GameSession.Current;
            var phase = s != null && s.Clock != null ? s.Clock.Phase : NightPhase.Idle;
            if (phase != NightPhase.Day) _shopOpen = false;

            bool reading = night != null && night.ReportOpen;
            if (pausePressed) OnPausePressed();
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
            _toastTimer -= Time.deltaTime;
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

        string _dayPrompt;
        int _dayPromptNight = int.MinValue;

        /// <summary>
        /// The prompt's line this frame (null = hidden): the overtime line, or in the Day the stairs line (cached per
        /// night number, so no string is built per frame). Hidden while paused, while the shop or the report is open,
        /// and at the counter (the centre hint offers the trade there).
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
            if (phase != NightPhase.Day || s == null || s.Clock == null || (night != null && night.CanShop)) return null;
            return DayPromptLine(s.Clock.NightIndex + 1);
        }

        /// <summary>"Climb the crypt stairs to start Night N", rebuilt only when N changes.</summary>
        public string DayPromptLine(int nightNumber)
        {
            if (_dayPrompt == null || nightNumber != _dayPromptNight)
            {
                _dayPromptNight = nightNumber;
                _dayPrompt = $"Climb the crypt stairs to start Night {nightNumber}";
            }
            return _dayPrompt;
        }

        void OnApplicationFocus(bool focused) => InputGate.NotifyFocus(focused);

        static readonly object DebugStressSource = new();
        const float SmelterHudRange = 4f; // metres from the hearth

        /// <summary>Dev builds only. F1 +1000 Power, +100 Metal, +100 Wood · F2 skip to overtime · F3 toggle stress (+20 plots, +5/+5 skeletons) · F4 open the next district · F5 open all districts.</summary>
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
                    s.Stats.AddModifier(new Core.Stats.StatModifier(Core.Stats.StatId.MinionDiggers, Core.Stats.StatOp.Add, 5, DebugStressSource));
                    s.Stats.AddModifier(new Core.Stats.StatModifier(Core.Stats.StatId.MinionHaulers, Core.Stats.StatOp.Add, 5, DebugStressSource));
                }
                ShowToast(on ? "[debug] stress ON (applies next night)" : "[debug] stress OFF", 2f);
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
                case NightPhase.Overtime: DrawRunning(s, w, h); break;
                case NightPhase.Report: DrawReport(s, w, h); break;
            }
        }

        void DrawDay(GameSession s, float w, float h)
        {
            GUI.Label(new Rect(16, 12, 500, 40), $"Day {s.Clock.NightIndex + 1} — the workshop", _big);
            DrawWallet(s, 50);
            GUI.Label(new Rect(w * 0.5f - 6, h * 0.5f - 14, 20, 30), "+", _big);
            DrawStaminaBar(w, h); // the same rules in the workshop (spec: keep it simple)
            if (Paused) return;
            // At the counter the small centre hint offers the trade; elsewhere the stairs line is the top-centre prompt
            // (OvertimePrompt, playtest 4), drawn here only as the fallback for a scene without one.
            string hint = night != null && night.CanShop ? "E — talk to Gary"
                : prompt == null ? DayPromptLine(s.Clock.NightIndex + 1) : null;
            if (hint != null) GUI.Label(new Rect(w * 0.5f - 220, h * 0.5f + 30, 440, 30), hint, _label);
            DrawToast(w, h);
            // No controls line (owner's night-6 playtest, 2026-11-21: "Controls at the bottom of the screen need to go away").
        }

        /// <summary>How long the "too full" line stays up after E was refused, once the crosshair is off the loot.</summary>
        const float RefusedLineSeconds = 1.5f;

        /// <summary>
        /// The hint under the crosshair for loot (null = none): "Old Key — E pick up", or with no room for it
        /// "Old Key — Too full — set your stack on the portal base" (post-playtest fix, 2026-11-21: E refuses, it no
        /// longer tosses your top item). After a refused E the line stays a moment even when the crosshair moves off.
        /// </summary>
        string _lootHint;
        object _lootHintDef;
        bool _lootHintRefuse;

        public string LootHint()
        {
            if (verbs == null) return null;
            var item = verbs.LookedAtLoot;
            if (item != null)
            {
                if (!verbs.HandsFree) return PlayerVerbs.NeedHandsLine; // a tool in hand: loot is hands-only
                bool refuse = verbs.WouldRefuse(item);
                var def = item.Item.Def;
                if (_lootHint == null || !ReferenceEquals(def, _lootHintDef) || refuse != _lootHintRefuse)
                {
                    _lootHintDef = def;
                    _lootHintRefuse = refuse;
                    string name = def != null ? def.displayName : "loot";
                    _lootHint = name + (refuse ? "  — " + PlayerVerbs.TooFullLine : "  — E pick up");
                }
                return _lootHint;
            }
            if (Time.time - verbs.LastNeedHandsAt < RefusedLineSeconds) return PlayerVerbs.NeedHandsLine;
            return Time.time - verbs.LastRefusedAt < RefusedLineSeconds ? PlayerVerbs.TooFullLine : null;
        }

        // The 60 fps floor (Task 4): OnGUI runs twice a frame, so every HUD line is rebuilt only when what it shows
        // changes; in steady play the night HUD builds no strings. Keys are the values each line is made of.
        string _titleLine, _purseLine, _carryLine, _slotsLine, _targetLine, _smelterLine;
        long _titleKey = long.MinValue, _carryKey = long.MinValue, _slotsKey = long.MinValue;
        double _purseP = double.NaN, _purseM = double.NaN, _purseW = double.NaN;
        object _targetRef;
        int _targetKey = int.MinValue, _smelterKey = int.MinValue;

        string TitleLine(GameSession s, bool overtime)
        {
            int secs = overtime ? -1 : (int)System.Math.Ceiling(Mathf.Max(0f, s.Clock.Remaining));
            long key = ((long)s.Clock.NightIndex << 32) | (uint)secs;
            if (_titleLine == null || key != _titleKey)
            {
                _titleKey = key;
                _titleLine = overtime ? $"Night {s.Clock.NightIndex}   OVERTIME" : $"Night {s.Clock.NightIndex}   {NumberFormat.Clock(s.Clock.Remaining)}";
            }
            return _titleLine;
        }

        string PurseLine(GameSession s)
        {
            double p = s.Wallet.Get(Resource.Power), m = s.Wallet.Get(Resource.Metal), wd = s.Wallet.Get(Resource.Wood);
            if (_purseLine == null || p != _purseP || m != _purseM || wd != _purseW)
            {
                _purseP = p; _purseM = m; _purseW = wd;
                _purseLine = Purse(s);
            }
            return _purseLine;
        }

        /// <summary>The wallet icon's size in the HUD's 720-high units: 17 = ~25 px at 1080p, scaled with the HUD.</summary>
        public const float WalletIconSize = 17f;
        const float WalletIconGap = 5f, WalletSpacing = 22f;
        static readonly Resource[] WalletOrder = { Resource.Power, Resource.Metal, Resource.Wood };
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
                if (tex != null) GUI.DrawTexture(new Rect(x, y + 3f, WalletIconSize, WalletIconSize), tex, ScaleMode.ScaleToFit, true);
                x += WalletIconSize + WalletIconGap;
                GUI.Label(new Rect(x, y, _walletWidth[i] + 4f, 24f), _walletText[i], _walletLabel);
                x += _walletWidth[i] + WalletSpacing;
            }
        }

        string CarryLine()
        {
            long key = ((long)playerCarry.UsedSlots << 32) | ((long)playerCarry.Capacity << 1) | (playerCarry.IsFull ? 1L : 0L);
            if (_carryLine == null || key != _carryKey)
            {
                _carryKey = key;
                _carryLine = $"Carrying  {playerCarry.UsedSlots} / {playerCarry.Capacity}" + (playerCarry.IsFull ? "   FULL — set it on the portal base!" : "");
            }
            return _carryLine;
        }

        void DrawRunning(GameSession s, float w, float h)
        {
            bool overtime = s.Clock.Phase == NightPhase.Overtime;
            if (ShowsNightTitle(s)) GUI.Label(new Rect(16, 12, 500, 40), TitleLine(s, overtime), _big);
            DrawWallet(s, 50);
            if (playerCarry != null)
                GUI.Label(new Rect(16, 76, 500, 30), CarryLine(), _label);

            // Crosshair
            GUI.Label(new Rect(w * 0.5f - 6, h * 0.5f - 14, 20, 30), "+", _big);

            var target = verbs != null ? verbs.Target : null;
            if (target != null)
            {
                var bar = new Rect(w * 0.5f - 100, h * 0.5f + 24, 200, 14);
                GUI.Box(bar, GUIContent.none);
                GUI.Box(new Rect(bar.x, bar.y, bar.width * target.Progress, bar.height), GUIContent.none, _box);
                var proper = ToolRules.ToolFor(target.Kind);
                bool wrong = verbs.WrongTool, has = verbs.Has(proper);
                int key = (wrong ? 1 : 0) | (has ? 2 : 0) | ((int)proper << 2) | (s.Stats.GetInt(ToolTierStat(proper)) << 8);
                if (_targetLine == null || !ReferenceEquals(_targetRef, target) || key != _targetKey)
                {
                    _targetRef = target;
                    _targetKey = key;
                    string verb = target.Kind == WorkKind.Grave ? "dig" : "break it";
                    string hint = wrong
                        ? "needs bare hands (1)" + (has ? $" or your {SlotName(s, proper)}" : "")
                        : $"hold LMB to {verb}";
                    _targetLine = $"{target.Label}  — {hint}";
                }
                GUI.Label(new Rect(bar.x - 60, bar.y + 16, 420, 24), _targetLine, _label);
            }
            else
            {
                var line = LootHint();
                if (line != null) GUI.Label(new Rect(w * 0.5f - 160, h * 0.5f + 24, 420, 24), line, _label);
            }
            if (verbs != null && verbs.IsPulling)
                GUI.Label(new Rect(w * 0.5f - 90, h * 0.5f - 50, 220, 24), "<color=#7CFF9A>Necromancer's Grasp</color>", _label);
            DrawSlots(s, w, h);
            DrawStaminaBar(w, h);

            // Near the smelter: what's in it and what it needs.
            var smelter = Gameplay.Smelting.Smelter.Active;
            if (smelter != null && playerCarry != null)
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
                    GUI.Label(new Rect(w * 0.5f - 230, h * 0.5f + 70, 460, 24), _smelterLine, _label);
                }
            }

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

        HaulLeft _haulShown = new(-1, -1);
        string _haulLine;

        /// <summary>
        /// Overtime: how much is still to haul ("3 lying · 5 on the way"), or that nothing is and the stairs are next.
        /// Information only. The string is rebuilt only when a count changes, so OnGUI allocates nothing per frame.
        /// </summary>
        public string OvertimeLine()
        {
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
                DrawWallet(s, 50);
                GUI.Label(new Rect(w * 0.5f - 6, h * 0.5f - 14, 20, 30), "+", _big);
                if (Paused) return;
                string hint = night.CanTakeReport
                    ? "E — take your shift report from the postman"
                    : "The postman is waiting in the workshop with your shift report";
                GUI.Label(new Rect(w * 0.5f - 260, h * 0.5f + 30, 520, 30), hint, _label);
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
        public static string WinLine(string playerName) =>
            "The Necromancer's army rises. Congratulations on your promotion, " + Core.Onboarding.PlayerName.Sanitize(playerName) +
            ". You are now also dead.";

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
                    ? $"{def.displayName}: {def.NameForLevel(level < def.maxLevel ? level + 1 : level)}"
                    : def.displayName;
                GUILayout.Label($"{title}  [{level}/{def.maxLevel}]\n<size=12>{def.description}</size>", _label, GUILayout.Width(400));
                string label = check switch
                {
                    PurchaseCheck.MaxLevel => "MAX",
                    PurchaseCheck.Locked => "Locked",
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
            GUI.Label(new Rect(w - SlotsMargin - SlotsWidth, h - SlotsMargin - SlotsHeight, SlotsWidth, SlotsHeight), _slotsLine, _slotsStyle);
        }

        public const float SlotsMargin = 16f;
        const float SlotsWidth = 760f, SlotsHeight = 26f;

        /// <summary>The tier stat a slot's name is read from (Hands has none: ToolTier stands in, harmlessly).</summary>
        static Core.Stats.StatId ToolTierStat(Equip tool) => tool switch
        {
            Equip.Axe => Core.Stats.StatId.AxeTier,
            Equip.Pick => Core.Stats.StatId.PickTier,
            _ => Core.Stats.StatId.ToolTier,
        };

        static string SlotName(GameSession s, Equip tool) => tool switch
        {
            Equip.Hands => "Hands",
            Equip.Digger => s.Stats.GetInt(Core.Stats.StatId.ToolTier) switch { 1 => "Garden Spade", 2 => "Wooden Shovel", _ => "Iron Shovel" },
            Equip.Axe => s.Stats.GetInt(Core.Stats.StatId.AxeTier) switch { 1 => "Hatchet", 2 => "Woodsman's Axe", _ => "Iron Axe" },
            Equip.Pick => s.Stats.GetInt(Core.Stats.StatId.PickTier) switch { 1 => "Old Pick", 2 => "Iron Pick", _ => "Steel Pick" },
            _ => tool.ToString(),
        };

        static string Purse(GameSession s) =>
            $"Power  {NumberFormat.Short(s.Wallet.Get(Resource.Power))}     Metal  {NumberFormat.Short(s.Wallet.Get(Resource.Metal))}     Wood  {NumberFormat.Short(s.Wallet.Get(Resource.Wood))}";

        void EnsureStyles()
        {
            if (_big != null) return;
            _big = new GUIStyle(GUI.skin.label) { fontSize = 24, fontStyle = FontStyle.Bold, richText = true };
            _big.normal.textColor = new Color(0.95f, 0.92f, 0.8f);
            _toastStyle = new GUIStyle(_big) { wordWrap = false, alignment = TextAnchor.UpperLeft };
            _label = new GUIStyle(GUI.skin.label) { fontSize = 16, richText = true, wordWrap = true };
            _label.normal.textColor = new Color(0.9f, 0.9f, 0.9f);
            _walletLabel = new GUIStyle(_label) { wordWrap = false, alignment = TextAnchor.UpperLeft };
            _slotsStyle = new GUIStyle(_label) { wordWrap = false, alignment = TextAnchor.MiddleRight };
            _haulStyle = new GUIStyle(_label) { wordWrap = false, alignment = TextAnchor.UpperRight, fontSize = 13 };
            _paperTitle = new GUIStyle(GUI.skin.label) { richText = true, alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            _paperTitle.normal.textColor = new Color(0.95f, 0.9f, 0.75f);
            _paperEdition = new GUIStyle(GUI.skin.label) { richText = true, alignment = TextAnchor.MiddleCenter, fontSize = 13 };
            _paperEdition.normal.textColor = new Color(0.75f, 0.72f, 0.62f);
            _paperHeading = new GUIStyle(GUI.skin.label) { richText = true, fontSize = 15 };
            _paperHeading.normal.textColor = new Color(0.55f, 0.95f, 0.6f);
            _paperBody = new GUIStyle(GUI.skin.label) { richText = true, wordWrap = true, fontSize = 15 };
            _paperBody.normal.textColor = new Color(0.9f, 0.9f, 0.88f);
            _box = new GUIStyle(GUI.skin.box);
            var tex = new Texture2D(1, 1);
            tex.SetPixel(0, 0, new Color(0.55f, 0.9f, 0.45f));
            tex.Apply();
            _box.normal.background = tex;
        }
    }
}
