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

        bool _paused;
        bool _shopOpen;
        Vector2 _shopScroll;
        GUIStyle _big, _label, _box;
        string _toast;
        float _toastTimer;

        void OnEnable() => Portal.Deposited += OnDeposited;
        void OnDisable() => Portal.Deposited -= OnDeposited;

        void OnDeposited(ResourceSet gained, int count, CarryStack who)
        {
            if (who != playerCarry) return;
            _toast = $"{gained.ToGainString()}  ({count} item{(count == 1 ? "" : "s")})";
            _toastTimer = 2f;
        }

        void Update()
        {
            var kb = Keyboard.current;
            var s = GameSession.Current;
            var phase = s != null && s.Clock != null ? s.Clock.Phase : NightPhase.Idle;
            if (phase != NightPhase.Day) _shopOpen = false;

            if (kb != null && kb.escapeKey.wasPressedThisFrame)
            {
                if (_shopOpen) _shopOpen = false;
                else _paused = !_paused;
            }
            // The shop is the Necromancer's counter in the workshop: walk up to it and press E.
            if (kb != null && kb.eKey.wasPressedThisFrame && !_paused)
            {
                if (_shopOpen) _shopOpen = false;
                else if (night != null && night.CanShop) _shopOpen = true;
            }
            _toastTimer -= Time.deltaTime;

            if (Debug.isDebugBuild && kb != null && s != null && s.Clock != null) HandleDebugKeys(kb, s);
            InputGate.Blocked = _paused || _shopOpen || phase == NightPhase.Report;
            // Browsers (and the editor's Game view after losing focus) only grant pointer lock on a click,
            // so re-request it on any mouse button.
            var mouse = Mouse.current;
            if (!InputGate.Blocked && mouse != null &&
                (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame || mouse.middleButton.wasPressedThisFrame))
                Cursor.lockState = CursorLockMode.Locked;
            InputGate.ApplyCursor();
        }

        static readonly object DebugStressSource = new();

        /// <summary>Dev builds only. F1 +1000 Power, +100 Metal, +100 Wood · F2 skip to overtime · F3 toggle stress (+20 plots, +5/+5 skeletons).</summary>
        void HandleDebugKeys(Keyboard kb, GameSession s)
        {
            if (kb.f1Key.wasPressedThisFrame)
            {
                s.Wallet.Add(new ResourceSet(1000, 100, 100));
                _toast = "[debug] +1000 Power +100 Metal +100 Wood";
                _toastTimer = 1.5f;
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
                _toast = on ? "[debug] stress ON (applies next night)" : "[debug] stress OFF";
                _toastTimer = 2f;
            }
        }

        void OnGUI()
        {
            var s = GameSession.Current;
            if (s == null || s.Clock == null) return;
            EnsureStyles();

            float scale = Screen.height / 720f;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float w = Screen.width / scale, h = 720f;

            switch (s.Clock.Phase)
            {
                case NightPhase.Day:
                    if (_shopOpen) DrawShop(s, w, h);
                    else DrawDay(s, w, h);
                    break;
                case NightPhase.Running:
                case NightPhase.Overtime: DrawRunning(s, w, h); break;
                case NightPhase.Report: DrawReport(s, w, h); break;
            }

            if (_paused) DrawSettings(w, h);
        }

        void DrawDay(GameSession s, float w, float h)
        {
            GUI.Label(new Rect(16, 12, 500, 40), $"Day {s.Clock.NightIndex + 1} — the workshop", _big);
            GUI.Label(new Rect(16, 50, 600, 30), Purse(s), _label);
            GUI.Label(new Rect(w * 0.5f - 6, h * 0.5f - 14, 20, 30), "+", _big);
            if (_paused) return;
            string hint = night != null && night.CanShop
                ? "E — trade with the Necromancer"
                : $"Climb the crypt stairs to start Night {s.Clock.NightIndex + 1}";
            GUI.Label(new Rect(w * 0.5f - 220, h * 0.5f + 30, 440, 30), hint, _label);
            if (_toastTimer > 0f) GUI.Label(new Rect(w * 0.5f - 150, h * 0.3f, 300, 40), _toast, _big);
            GUI.Label(new Rect(16, h - 30, 600, 24), "WASD move · Shift sprint · Space jump · E trade · Esc settings", _label);
        }

        void DrawRunning(GameSession s, float w, float h)
        {
            bool overtime = s.Clock.Phase == NightPhase.Overtime;
            GUI.Label(new Rect(16, 12, 500, 40), overtime
                ? $"Night {s.Clock.NightIndex}   OVERTIME"
                : $"Night {s.Clock.NightIndex}   {NumberFormat.Clock(s.Clock.Remaining)}", _big);
            GUI.Label(new Rect(16, 50, 600, 30), Purse(s), _label);
            if (playerCarry != null)
                GUI.Label(new Rect(16, 76, 500, 30), $"Carrying  {playerCarry.UsedSlots} / {playerCarry.Capacity}" +
                                                     (playerCarry.IsFull ? "   FULL — go to the portal!" : ""), _label);

            // Crosshair
            GUI.Label(new Rect(w * 0.5f - 6, h * 0.5f - 14, 20, 30), "+", _big);

            var target = verbs != null ? verbs.Target : null;
            if (target != null)
            {
                var bar = new Rect(w * 0.5f - 100, h * 0.5f + 24, 200, 14);
                GUI.Box(bar, GUIContent.none);
                GUI.Box(new Rect(bar.x, bar.y, bar.width * target.Progress, bar.height), GUIContent.none, _box);
                GUI.Label(new Rect(bar.x, bar.y + 16, 300, 24), $"{target.Type.displayName}  — hold LMB to dig", _label);
            }

            if (overtime)
                GUI.Label(new Rect(16, 102, 520, 50), "The graves have closed. Haul what's left to the portal,\nthen head back down the crypt stairs to clock off.", _label);

            if (_paused) return;
            if (_toastTimer > 0f) GUI.Label(new Rect(w * 0.5f - 150, h * 0.3f, 300, 40), _toast, _big);
            GUI.Label(new Rect(16, h - 30, 700, 24), "WASD move · Shift sprint · Space jump · LMB dig · Crypt stairs: end the night · Esc settings", _label);
        }

        void DrawReport(GameSession s, float w, float h)
        {
            var r = night.LastReport;
            var rect = new Rect(w * 0.5f - 220, h * 0.5f - 170, 440, 340);
            GUILayout.BeginArea(rect, GUI.skin.window);
            GUILayout.Label($"Clocked off — Shift Report, Night {r.Night}", _big);
            GUILayout.Space(8);
            GUILayout.Label($"Graves opened: {r.GravesOpened}", _label);
            GUILayout.Label($"Items deposited: {r.ItemsDeposited}", _label);
            GUILayout.Label($"Items dropped on the stairs: {r.ItemsLost}", _label);
            GUILayout.Label($"Earned: {r.Earned.ToGainString()}", _label);
            GUILayout.Label($"Now holding: {Purse(s)}", _label);
            if (s.HasWon)
            {
                GUILayout.Space(8);
                GUILayout.Label("The Necromancer's army rises.\nCongratulations on your promotion. You are now also dead.", _label);
            }
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Continue", GUILayout.Height(36))) night.ContinueToDay();
            GUILayout.EndArea();
        }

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

        static string Purse(GameSession s) =>
            $"Power  {NumberFormat.Short(s.Wallet.Get(Resource.Power))}     Metal  {NumberFormat.Short(s.Wallet.Get(Resource.Metal))}     Wood  {NumberFormat.Short(s.Wallet.Get(Resource.Wood))}";

        void DrawSettings(float w, float h)
        {
            var rect = new Rect(w * 0.5f - 200, h * 0.5f - 120, 400, 240);
            GUILayout.BeginArea(rect, GUI.skin.window);
            GUILayout.Label("Settings", _big);
            GUILayout.Label($"Mouse sensitivity: {GameSettings.MouseSensitivity:0.00}", _label);
            GameSettings.MouseSensitivity = GUILayout.HorizontalSlider(GameSettings.MouseSensitivity, 0.1f, 5f);
            GUILayout.Label($"Field of view: {GameSettings.FieldOfView:0}", _label);
            GameSettings.FieldOfView = Mathf.Round(GUILayout.HorizontalSlider(GameSettings.FieldOfView, 60f, 110f));
            GameSettings.InvertY = GUILayout.Toggle(GameSettings.InvertY, " Invert Y");
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Resume", GUILayout.Height(32))) _paused = false;
            GUILayout.EndArea();
        }

        void EnsureStyles()
        {
            if (_big != null) return;
            _big = new GUIStyle(GUI.skin.label) { fontSize = 24, fontStyle = FontStyle.Bold, richText = true };
            _big.normal.textColor = new Color(0.95f, 0.92f, 0.8f);
            _label = new GUIStyle(GUI.skin.label) { fontSize = 16, richText = true, wordWrap = true };
            _label.normal.textColor = new Color(0.9f, 0.9f, 0.9f);
            _box = new GUIStyle(GUI.skin.box);
            var tex = new Texture2D(1, 1);
            tex.SetPixel(0, 0, new Color(0.55f, 0.9f, 0.45f));
            tex.Apply();
            _box.normal.background = tex;
        }
    }
}
