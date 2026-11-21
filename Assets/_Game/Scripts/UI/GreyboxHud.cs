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

        bool _paused;
        bool _paperShown;
        bool _shopOpen;
        Vector2 _paperScroll;
        Vector2 _shopScroll;
        GUIStyle _big, _label, _box, _paperTitle, _paperEdition, _paperHeading, _paperBody;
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

            bool reading = night != null && night.ReportOpen;
            if (kb != null && kb.escapeKey.wasPressedThisFrame)
            {
                if (reading) night.CloseReport();
                else if (_shopOpen) _shopOpen = false;
                else _paused = !_paused;
            }
            // E talks to whoever is in front of you: the mailman with your newsletter after a shift, the
            // Necromancer at his counter during the day.
            else if (kb != null && kb.eKey.wasPressedThisFrame && !_paused)
            {
                if (reading) night.CloseReport();
                else if (night != null && night.CanTakeReport) { night.TakeReport(); _paperScroll = Vector2.zero; }
                else if (_shopOpen) _shopOpen = false;
                else if (night != null && night.CanShop) _shopOpen = true;
            }
            _toastTimer -= Time.deltaTime;

            if (Debug.isDebugBuild && kb != null && s != null && s.Clock != null) HandleDebugKeys(kb, s);
            if (tree != null)
            {
                if (_shopOpen && !_paused && !tree.IsOpen) tree.Open();
                else if ((!_shopOpen || _paused) && tree.IsOpen) tree.Close();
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
            // The overtime prompt (2026-11-21): from the timer's end until the player clocks off (the night ends at the
            // stair foot, so it is gone in the workshop); the haul line rides under it.
            if (prompt != null)
            {
                bool overtime = phase == NightPhase.Overtime;
                bool show = overtime && !_paused; // not over the Esc settings panel (fix round 1)
                prompt.Show(show, show ? OvertimeLine() : null);
            }
            // The night HUD draws with GUI.* only; GUILayout (settings, the fallback shop and report) is never on screen
            // then. Without GUILayout, IMGUI skips its Layout event and the layout groups it builds every frame: with
            // it on, the HUD made ~3 KB of garbage a frame in the Windows bench (Task 4, the 60 fps floor), ~1.9 KB with it
            // off; the rest is IMGUI's own (the bench's HUD-off window allocates nothing).
            useGUILayout = _paused || (phase != NightPhase.Running && phase != NightPhase.Overtime && phase != NightPhase.Generate);
            InputGate.Blocked = _paused || _shopOpen || (night != null && night.ReportOpen);
            // Browsers (and the editor's Game view after losing focus) only grant pointer lock on a click,
            // so re-request it on any mouse button.
            var mouse = Mouse.current;
            if (!InputGate.Blocked && mouse != null &&
                (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame || mouse.middleButton.wasPressedThisFrame))
                Cursor.lockState = CursorLockMode.Locked;
            InputGate.ApplyCursor();
        }

        static readonly object DebugStressSource = new();
        const float SmelterHudRange = 4f; // metres from the hearth

        /// <summary>Dev builds only. F1 +1000 Power, +100 Metal, +100 Wood · F2 skip to overtime · F3 toggle stress (+20 plots, +5/+5 skeletons) · F4 open the next district · F5 open all districts.</summary>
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
                    if (_shopOpen) { if (tree == null) DrawShop(s, w, h); }
                    else DrawDay(s, w, h);
                    break;
                case NightPhase.Generate: // nightfall, spread over a few frames (the clock waits): the night HUD already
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
            GUI.Label(new Rect(16, 12, 500, 40), TitleLine(s, overtime), _big);
            GUI.Label(new Rect(16, 50, 600, 30), PurseLine(s), _label);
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
            // fallback for a scene without one.
            if (overtime && prompt == null)
            {
                GUI.Label(new Rect(w * 0.5f - 260, 14, 520, 30), $"<b>{OvertimePrompt.Text}</b>", _label);
                GUI.Label(new Rect(w * 0.5f - 260, 44, 520, 26), OvertimeLine(), _label);
            }

            if (_paused) return;
            if (_toastTimer > 0f) GUI.Label(new Rect(w * 0.5f - 150, h * 0.3f, 300, 40), _toast, _big);
            GUI.Label(new Rect(16, h - 30, 960, 24), "WASD move · Shift sprint · Space jump · hold LMB swing · E pick up / toss · F grasp · 1-4 or wheel: tool · Set loot on the portal base · Crypt stairs: end the night · Esc settings", _label);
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
                GUI.Label(new Rect(16, 50, 600, 30), Purse(s), _label);
                GUI.Label(new Rect(w * 0.5f - 6, h * 0.5f - 14, 20, 30), "+", _big);
                if (_paused) return;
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
                    "The Necromancer's army rises. Congratulations on your promotion. You are now also dead."));
            return list;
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

        /// <summary>Tool slots along the bottom: what you can switch to, the one in hand highlighted.</summary>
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
                    string name = SlotName(s, tool);
                    sb.Append(verbs.Equipped == tool ? $"<b>[{i + 1}] {name}</b>    " : $"<color=#9a9a9a>[{i + 1}] {name}</color>    ");
                }
                _slotsLine = sb.ToString();
            }
            GUI.Label(new Rect(w * 0.5f - 220, h - 64, 440, 26), _slotsLine, _label);
        }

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
