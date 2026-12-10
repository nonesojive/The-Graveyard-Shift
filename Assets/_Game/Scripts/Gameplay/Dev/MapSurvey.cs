#if GS_SURVEY || UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using GraveyardShift.Core.Map;
using GraveyardShift.Core.Night;
using GraveyardShift.Gameplay.Districts;
using GraveyardShift.Gameplay.Feedback;
using GraveyardShift.Gameplay.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace GraveyardShift.Gameplay.Dev
{
    /// <summary>
    /// The map survey build (owner, 2026-12-07: "a build that I can walk / fly around the map. It tracks/records me doing
    /// so and I can hit a button (maybe T) and that brings up a dialog box that I can type stuff into ... Then you will
    /// have the ref points of where and what I'm talking about with each note"). Only in the survey build
    /// (ReleaseBuilds.BuildWindowsSurvey defines GS_SURVEY; compiled in the editor for its tests, booted only with the
    /// define). It skips the title and opens the Graveyard straight away (a fresh run that never saves, so the real save
    /// slot is untouched), starts flying, and holds the night timer once a night has started, so dawn never comes.
    /// <para>Keys (dev tool, read straight from the keyboard): V fly on/off (noclip: no collision, no gravity), Space up,
    /// Ctrl down, Shift faster; T writes a note; N starts a night (graves and nodes come up); F4 opens the next district,
    /// F5 opens all; H hides the help line.</para>
    /// <para>Output, next to the exe: Surveys/&lt;yyyy-MM-dd_HH-mm-ss&gt;/ with notes.md (for reading), notes.jsonl
    /// (one note a line: text, position, view, what the crosshair was on and where, the district of each), path.csv
    /// (where the player was every half second) and shots/note_NNN.jpg (the view when T was pressed).</para>
    /// </summary>
    public sealed class MapSurvey : MonoBehaviour
    {
        public const string GraveyardScene = "Graveyard";
        public const float PathEvery = 0.5f, AimReach = 600f;
        const float FlushSeconds = 2f;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        /// <summary>Tests point the output somewhere else; null = Surveys/ next to the exe (the project folder in the editor).</summary>
        public static string OverrideDir;
        public static MapSurvey Instance { get; private set; }

        /// <summary>Tests turn the keyboard off and drive the verbs themselves.</summary>
        public bool ReadKeys { get; set; } = true;
        public string Dir { get; private set; }
        public int NoteCount => _notes.Count;
        public bool IsNoteOpen { get; private set; }
        public string LastNoteJson { get; private set; }

        struct Marker { public int n; public Vector3 at; }
        readonly List<Marker> _notes = new();

        StreamWriter _path, _jsonl;
        float _start, _nextPath, _nextFlush, _toastUntil;
        string _toast;
        bool _help = true;

        FirstPersonMotor _motor;
        NightController _night;
        DistrictMap _map;

        // The pending note: its context is taken when T is pressed, before the box covers anything.
        string _pendingContextJson, _pendingContextMd, _pendingDistrict;
        Vector3 _pendingMarker;
        byte[] _pendingJpg;

        // The note box (UI Toolkit on a borrowed panel).
        UIDocument _doc;
        VisualElement _box;
        TextField _field;
        Label _title;

#if GS_SURVEY
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Instance != null) return;
            var go = new GameObject("MapSurvey");
            DontDestroyOnLoad(go);
            go.AddComponent<MapSurvey>();
            if (SceneManager.GetActiveScene().name != GraveyardScene) SceneManager.LoadScene(GraveyardScene);
        }
#endif

        public static void ResetForTests()
        {
            if (Instance != null) Destroy(Instance.gameObject);
            Instance = null;
            InputGate.DevOverlay = false;
        }

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            _start = Time.realtimeSinceStartup;
            string root = OverrideDir ?? Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "Surveys");
            Dir = Path.Combine(root, DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss", Inv));
            Directory.CreateDirectory(Path.Combine(Dir, "shots"));
            var utf8 = new UTF8Encoding(false);
            _path = new StreamWriter(Path.Combine(Dir, "path.csv"), false, utf8);
            _path.WriteLine("t,x,y,z,yaw,pitch,district,flying,phase");
            _jsonl = new StreamWriter(Path.Combine(Dir, "notes.jsonl"), false, utf8);
            File.WriteAllText(Path.Combine(Dir, "notes.md"),
                "# Map survey " + DateTime.Now.ToString("yyyy-MM-dd HH:mm", Inv) + "\n\n" +
                "Build " + Application.version + ". Positions are world metres: +X east, +Z north, the yard's centre at the origin.\n", utf8);
            Toast("Map survey: recording to " + Dir, 8f);
        }

        void OnDestroy()
        {
            if (Instance != this) return;
            if (IsNoteOpen) CancelNote();
            Close();
            Instance = null;
        }

        void OnApplicationQuit() => Close();

        bool _closed;
        void Close()
        {
            if (_closed || _path == null) return;
            _closed = true;
            _path.Flush(); _path.Dispose();
            _jsonl.Flush(); _jsonl.Dispose();
        }

        float Now => Time.realtimeSinceStartup - _start;

        void Bind()
        {
            if (_motor == null)
            {
                _motor = FindFirstObjectByType<FirstPersonMotor>();
                if (_motor != null) _motor.Flying = true; // the survey starts in the air: go anywhere
            }
            if (_night == null) _night = FindFirstObjectByType<NightController>();
            if (_map == null) _map = FindFirstObjectByType<DistrictMap>();
        }

        void Update()
        {
            if (_closed) return;
            Bind();
            var s = GameSession.Current;

            // No timer: once a night has started, its clock holds (the countdown and the night's work still happen).
            if (s != null && s.Clock != null && _night != null && _night.IsNightStarted
                && s.Clock.Phase == NightPhase.Running && !s.Clock.TimerHeld)
                s.Clock.TimerHeld = true;

            var kb = ReadKeys ? Keyboard.current : null;
            if (kb != null && !IsNoteOpen)
            {
                if (kb.vKey.wasPressedThisFrame && _motor != null)
                {
                    _motor.Flying = !_motor.Flying;
                    Toast(_motor.Flying ? "Flying (no collision)" : "Walking", 1.5f);
                }
                if (kb.tKey.wasPressedThisFrame) OpenNote();
                if (kb.hKey.wasPressedThisFrame) _help = !_help;
                if (kb.nKey.wasPressedThisFrame) StartNight();
                if ((kb.f4Key.wasPressedThisFrame || kb.f5Key.wasPressedThisFrame) && !Debug.isDebugBuild) OpenDistricts(kb.f5Key.wasPressedThisFrame);
            }
            if (_motor != null && _motor.Flying && kb != null)
            {
                float v = IsNoteOpen ? 0f : (kb.spaceKey.isPressed ? 1f : 0f) - (kb.leftCtrlKey.isPressed || kb.rightCtrlKey.isPressed ? 1f : 0f);
                _motor.SetFlyVertical(v);
            }

            if (Now >= _nextPath && _motor != null)
            {
                _nextPath = Now + PathEvery;
                var p = _motor.transform.position;
                _path.WriteLine(string.Format(Inv, "{0:0.0},{1:0.00},{2:0.00},{3:0.00},{4:0},{5:0},{6},{7},{8}",
                    Now, p.x, p.y, p.z, Yaw(), Pitch(), DistrictAt(p), _motor.Flying ? 1 : 0, s != null && s.Clock != null ? s.Clock.Phase.ToString() : ""));
            }
            if (Now >= _nextFlush) { _nextFlush = Now + FlushSeconds; _path.Flush(); _jsonl.Flush(); }
        }

        float Yaw() => _motor != null ? Mathf.Repeat(_motor.transform.eulerAngles.y, 360f) : 0f;

        float Pitch()
        {
            var cam = _motor != null ? _motor.Camera : null;
            if (cam == null) return 0f;
            float x = cam.transform.localEulerAngles.x;
            return -(x > 180f ? x - 360f : x); // up is positive
        }

        /// <summary>The district (layout id) a point lies in on XZ; "Breakroom" under the yard, "Outside" past every outline.</summary>
        public string DistrictAt(Vector3 world)
        {
            if (world.y < NightController.BreakroomBelowY && Mathf.Abs(world.x) < 40f && Mathf.Abs(world.z) < 40f) return "Breakroom";
            var layout = _map != null ? _map.Layout : null;
            if (layout == null) return "Unknown";
            var local = _map.transform.InverseTransformPoint(world);
            var p = new Vector2(local.x, local.z);
            foreach (var d in layout.districts)
                if (d != null && d.outline != null && d.outline.Count >= 3 && Outline.Contains(d.outline, p)) return d.id;
            return "Outside";
        }

        void StartNight()
        {
            var s = GameSession.Current;
            if (_night == null || s == null || s.Clock == null) return;
            if (s.Clock.Phase != NightPhase.Day) { Toast("A night is already on (the timer is held)", 2f); return; }
            _night.BeginNight();
            Toast("Night started: graves and nodes are coming up (no timer)", 2.5f);
        }

        void OpenDistricts(bool all)
        {
            if (_map == null) { Toast("No district map in the scene", 2f); return; }
            int before = _map.UnlockedCount;
            if (all) _map.UnlockAll(); else _map.UnlockNext();
            Toast($"Opened {_map.UnlockedCount - before} district(s) ({_map.UnlockedCount}/{_map.Count}); press N for their graves", 2.5f);
        }

        void Toast(string text, float seconds)
        {
            _toast = text;
            _toastUntil = Time.realtimeSinceStartup + seconds;
        }

        // ───────────────────────────── notes ─────────────────────────────

        /// <summary>T: takes the view and where everything is now, then opens the box for the words.</summary>
        public void OpenNote()
        {
            if (IsNoteOpen || _closed) return;
            Bind();
            var cam = _motor != null ? _motor.Camera : Camera.main;
            var p = _motor != null ? _motor.transform.position : cam != null ? cam.transform.position : Vector3.zero;
            var s = GameSession.Current;
            string phase = s != null && s.Clock != null ? s.Clock.Phase.ToString() : "";
            int n = _notes.Count + 1;
            string here = DistrictAt(p);

            var json = new StringBuilder(512);
            var md = new StringBuilder(512);
            json.Append("\"t\":").Append(Num(Now))
                .Append(",\"time\":\"").Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", Inv)).Append('"')
                .Append(",\"player\":").Append(Vec(p))
                .Append(",\"district\":\"").Append(Esc(here)).Append('"')
                .Append(",\"yaw\":").Append(Num(Yaw())).Append(",\"pitch\":").Append(Num(Pitch()))
                .Append(",\"flying\":").Append(_motor != null && _motor.Flying ? "true" : "false")
                .Append(",\"phase\":\"").Append(phase).Append('"')
                .Append(",\"openDistricts\":").Append(_map != null ? _map.UnlockedCount : 0);
            md.Append("- **Where:** ").Append(here).Append(", player at ").Append(VecMd(p))
                .Append(", facing yaw ").Append(Yaw().ToString("0", Inv)).Append("° (0 = north, 90 = east), pitch ").Append(Pitch().ToString("0", Inv)).Append("°\n");

            _pendingMarker = p;
            if (cam != null)
            {
                json.Append(",\"camera\":").Append(Vec(cam.transform.position)).Append(",\"lookDir\":").Append(Vec(cam.transform.forward));
                if (Physics.Raycast(cam.transform.position, cam.transform.forward, out var hit, AimReach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                {
                    string path = PathOf(hit.collider.transform);
                    string at = DistrictAt(hit.point);
                    json.Append(",\"aim\":{\"point\":").Append(Vec(hit.point)).Append(",\"distance\":").Append(Num(hit.distance))
                        .Append(",\"object\":\"").Append(Esc(path)).Append("\",\"district\":\"").Append(Esc(at)).Append("\"}");
                    md.Append("- **Aimed at:** `").Append(path).Append("` at ").Append(VecMd(hit.point)).Append(", ")
                        .Append(hit.distance.ToString("0.0", Inv)).Append(" m away, in ").Append(at).Append('\n');
                    _pendingMarker = hit.point;
                }
                else
                {
                    json.Append(",\"aim\":null");
                    md.Append("- **Aimed at:** nothing within ").Append(AimReach.ToString("0", Inv)).Append(" m (sky)\n");
                }
            }
            md.Append("- **Phase:** ").Append(phase).Append(", ").Append(_map != null ? _map.UnlockedCount : 0).Append(" districts open\n");

            _pendingContextJson = json.ToString();
            _pendingContextMd = md.ToString();
            _pendingDistrict = here;
            _pendingJpg = FeedbackService.CaptureView();

            IsNoteOpen = true;
            InputGate.DevOverlay = true;
            ShowBox(n, here);
        }

        /// <summary>The words in the box (tests set it).</summary>
        public string NoteText
        {
            get => _field != null ? _field.value : _testText;
            set { if (_field != null) _field.value = value; else _testText = value; }
        }
        string _testText = "";

        /// <summary>Enter / Save: writes the note (an empty box is kept too: the view and the place may be the point).</summary>
        public void SaveNote()
        {
            if (!IsNoteOpen) return;
            string text = (NoteText ?? "").Trim();
            int n = _notes.Count + 1;
            string shot = null;
            if (_pendingJpg != null && _pendingJpg.Length > 0)
            {
                shot = "shots/note_" + n.ToString("000", Inv) + ".jpg";
                try { File.WriteAllBytes(Path.Combine(Dir, shot), _pendingJpg); }
                catch (Exception ex) { Debug.LogWarning("[MapSurvey] screenshot: " + ex.Message); shot = null; }
            }
            LastNoteJson = "{\"n\":" + n + ",\"text\":\"" + Esc(text) + "\"," + _pendingContextJson
                           + ",\"shot\":" + (shot != null ? "\"" + shot + "\"" : "null") + "}";
            _jsonl.WriteLine(LastNoteJson);
            _jsonl.Flush();
            var md = new StringBuilder(512);
            md.Append("\n## Note ").Append(n).Append(" (").Append(_pendingDistrict).Append(", ")
                .Append(DateTime.Now.ToString("HH:mm:ss", Inv)).Append(")\n\n");
            foreach (var line in (text.Length > 0 ? text : "(no text)").Split('\n')) md.Append("> ").Append(line.TrimEnd('\r')).Append('\n');
            md.Append('\n').Append(_pendingContextMd);
            if (shot != null) md.Append("- **Screenshot:** ").Append(shot).Append("\n\n![note ").Append(n).Append("](").Append(shot).Append(")\n");
            File.AppendAllText(Path.Combine(Dir, "notes.md"), md.ToString(), new UTF8Encoding(false));
            _notes.Add(new Marker { n = n, at = _pendingMarker });
            CloseBox();
            Toast("Note " + n + " saved", 2f);
        }

        /// <summary>Esc / Cancel: nothing is written.</summary>
        public void CancelNote()
        {
            if (!IsNoteOpen) return;
            CloseBox();
            Toast("Note cancelled", 1.2f);
        }

        void CloseBox()
        {
            IsNoteOpen = false;
            InputGate.DevOverlay = false;
            InputGate.DevOverlayClosedFrame = Time.frameCount;
            _pendingJpg = null;
            _testText = "";
            if (_field != null) { _field.value = ""; _field.Blur(); }
            if (_box != null) _box.style.display = DisplayStyle.None;
        }

        void ShowBox(int n, string where)
        {
            if (!BuildBox()) return; // no panel to borrow (a bare test scene): the note still saves through the verbs
            _title.text = "Note " + n + "  ·  " + where + "  ·  Enter saves, Shift+Enter new line, Esc cancels";
            _field.value = "";
            _box.style.display = DisplayStyle.Flex;
            _field.schedule.Execute(() => { if (IsNoteOpen) _field.Focus(); }).StartingIn(30);
        }

        bool BuildBox()
        {
            if (_box != null) return true;
            PanelSettings panel = null;
            foreach (var d in FindObjectsByType<UIDocument>(FindObjectsSortMode.None))
                if (d != null && d.panelSettings != null) { panel = d.panelSettings; break; }
            if (panel == null) return false;
            _doc = gameObject.AddComponent<UIDocument>();
            _doc.panelSettings = panel;
            _doc.sortingOrder = 50;
            var root = _doc.rootVisualElement;
            root.pickingMode = PickingMode.Ignore;
            root.style.position = Position.Absolute;
            root.style.left = root.style.right = root.style.top = root.style.bottom = 0;

            _box = new VisualElement();
            _box.style.position = Position.Absolute;
            _box.style.left = Length.Percent(20); _box.style.right = Length.Percent(20);
            _box.style.top = Length.Percent(30);
            _box.style.backgroundColor = new Color(0.06f, 0.07f, 0.09f, 0.94f);
            _box.style.borderTopWidth = _box.style.borderBottomWidth = _box.style.borderLeftWidth = _box.style.borderRightWidth = 2;
            _box.style.borderTopColor = _box.style.borderBottomColor = _box.style.borderLeftColor = _box.style.borderRightColor = new Color(0.55f, 0.85f, 0.45f);
            _box.style.paddingTop = _box.style.paddingBottom = _box.style.paddingLeft = _box.style.paddingRight = 14;
            root.Add(_box);

            _title = new Label();
            _title.style.color = new Color(0.8f, 0.95f, 0.75f);
            _title.style.fontSize = 16;
            _title.style.marginBottom = 8;
            _box.Add(_title);

            _field = new TextField { multiline = true };
            _field.style.minHeight = 140;
            _field.style.fontSize = 18;
            _field.style.whiteSpace = WhiteSpace.Normal;
            _field.RegisterCallback<KeyDownEvent>(OnKey, TrickleDown.TrickleDown);
            _box.Add(_field);

            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.justifyContent = Justify.FlexEnd;
            row.style.marginTop = 8;
            var save = new Button(SaveNote) { text = "Save note" };
            var cancel = new Button(CancelNote) { text = "Cancel" };
            row.Add(cancel); row.Add(save);
            _box.Add(row);
            _box.style.display = DisplayStyle.None;
            return true;
        }

        void OnKey(KeyDownEvent e)
        {
            if (!IsNoteOpen) return;
            bool enter = e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter || e.character == '\n';
            if (enter && !e.shiftKey)
            {
                e.StopImmediatePropagation();
                if (e.keyCode != KeyCode.None) SaveNote(); // the Return key itself; its '\n' character event is only swallowed
                return;
            }
            if (e.keyCode == KeyCode.Escape)
            {
                e.StopImmediatePropagation();
                CancelNote();
            }
        }

        // ───────────────────────────── overlay ─────────────────────────────

        GUIStyle _style, _shadow, _mark;

        void OnGUI()
        {
            if (_closed) return;
            GUI.depth = -50;
            if (_style == null)
            {
                _style = new GUIStyle(GUI.skin.label) { fontSize = 15, wordWrap = true };
                _style.normal.textColor = new Color(0.85f, 1f, 0.8f);
                _shadow = new GUIStyle(_style);
                _shadow.normal.textColor = new Color(0f, 0f, 0f, 0.85f);
                _mark = new GUIStyle(GUI.skin.box) { fontSize = 14, alignment = TextAnchor.MiddleCenter };
                _mark.normal.textColor = Color.yellow;
            }

            // Earlier notes, where they were pinned.
            var cam = _motor != null ? _motor.Camera : null;
            if (cam != null && !IsNoteOpen)
                foreach (var m in _notes)
                {
                    var sp = cam.WorldToScreenPoint(m.at);
                    if (sp.z <= 0f || sp.z > 250f) continue;
                    GUI.Box(new Rect(sp.x - 18, Screen.height - sp.y - 12, 36, 24), "#" + m.n, _mark);
                }

            float y = Screen.height - 100;
            if (_help && _motor != null)
            {
                var p = _motor.transform.position;
                string line = string.Format(Inv,
                    "MAP SURVEY   {0}   ({1:0.0}, {2:0.0}, {3:0.0})  yaw {4:0}   notes {5}\n" +
                    "V fly/walk ({6})  ·  Space up / Ctrl down  ·  Shift fast  ·  T note  ·  N start night  ·  F4/F5 open districts  ·  H hide",
                    DistrictAt(p), p.x, p.y, p.z, Yaw(), _notes.Count, _motor.Flying ? "flying" : "walking");
                Shadowed(new Rect(16, y, Screen.width - 32, 48), line);
            }
            if (_toast != null && Time.realtimeSinceStartup < _toastUntil)
                Shadowed(new Rect(16, y - 30, Screen.width - 32, 28), _toast);
        }

        void Shadowed(Rect r, string text)
        {
            GUI.Label(new Rect(r.x + 1, r.y + 1, r.width, r.height), text, _shadow);
            GUI.Label(r, text, _style);
        }

        // ───────────────────────────── text ─────────────────────────────

        static string PathOf(Transform t)
        {
            var parts = new List<string>(6);
            for (int i = 0; t != null && i < 6; i++, t = t.parent) parts.Add(t.name);
            parts.Reverse();
            return string.Join("/", parts);
        }

        static string Num(float v) => v.ToString("0.##", Inv);
        static string Vec(Vector3 v) => "[" + v.x.ToString("0.00", Inv) + "," + v.y.ToString("0.00", Inv) + "," + v.z.ToString("0.00", Inv) + "]";
        static string VecMd(Vector3 v) => "(" + v.x.ToString("0.0", Inv) + ", " + v.y.ToString("0.0", Inv) + ", " + v.z.ToString("0.0", Inv) + ")";

        static string Esc(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var b = new StringBuilder(s.Length + 8);
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': b.Append("\\\""); break;
                    case '\\': b.Append("\\\\"); break;
                    case '\n': b.Append("\\n"); break;
                    case '\r': break;
                    case '\t': b.Append("\\t"); break;
                    default: if (c < ' ') b.Append("\\u").Append(((int)c).ToString("x4")); else b.Append(c); break;
                }
            }
            return b.ToString();
        }
    }
}
#endif
