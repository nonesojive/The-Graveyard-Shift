using System;
using System.Collections.Generic;
using GraveyardShift.Core.Onboarding;
using GraveyardShift.Gameplay;
using UnityEngine;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace GraveyardShift.UI
{
    /// <summary>Where Linda's line is on screen.</summary>
    public enum DialogueMode { Hidden, Bubble, Box }

    /// <summary>
    /// Linda's voice on screen (intro/onboarding Task 7; the director's <see cref="IOnboardingSpeaker"/>). Near her
    /// (within <see cref="NearDistance"/> m, flat, and she is on screen) the line is a speech bubble over her head, placed
    /// each frame from the camera so it always faces it; away from her (past <see cref="FarDistance"/> m, off screen, or
    /// hidden) it is the dialogue box at the bottom of the screen with her name in Creepster. The gap between the two
    /// distances keeps it from flickering. Lines type out at <see cref="CharsPerSecond"/>; E (through the director, from
    /// <c>PlayerInputAdapter</c>) or a click finishes the typing. A line that waits for E then waits
    /// (<see cref="WaitingForE"/>); any other line settles <see cref="AutoAdvanceAfter"/> s after it has typed (an
    /// interjection, <see cref="SayOnce"/>, then gives the step's line back, whole) and a step's line stays up until the
    /// director says another. Hidden once the director is done. The same box speaks for Gary over the shop (owner,
    /// 2026-11-22: a second instance, <see cref="speakerName"/> "Gary", <see cref="boxOnly"/>, <see cref="boxTopRight"/>,
    /// on a document above the tree's).
    /// UI Toolkit, built once in code on the upgrade tree's panel (like <see cref="OvertimePrompt"/>), text in the menu
    /// font (<see cref="MenuStyle.UseMenuFont"/>, IM Fell English). Typing never builds a string per frame: every step of a
    /// line (the typed part, then the rest at alpha 0 so the layout never moves) is made once when the line changes, and a
    /// label's text is set only when a letter appears (<see cref="TextSets"/>). Each line's id can carry a recorded clip
    /// (<see cref="voiceClips"/>, empty for now) and a per-letter blip (<see cref="letterBlip"/>, silent until assigned).
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class LindaDialogue : MonoBehaviour, IOnboardingSpeaker, IOnboardingTypist, IOnboardingQuiet
    {
        public const float NearDistance = 5f, FarDistance = 6f, CharsPerSecond = 40f, AutoAdvanceAfter = 2.5f;
        /// <summary>Where the bubble's tail points above her feet when she has no <see cref="Gameplay.Linda"/> model on her
        /// (PF_Linda says its own, from the top of her bun: <see cref="HeadOf"/>).</summary>
        public const float HeadHeight = 2.15f;
        const float BubbleWidth = 360f, BoxWidth = 760f, BoxBottom = 58f;
        /// <summary>The top-right box (Gary's over the shop): clear of the tree's header (top left) and its tooltip (bottom centre).</summary>
        public const float CornerBoxWidth = 500f, CornerTop = 18f, CornerRight = 24f;

        static readonly Color Paper = new(0.925f, 0.905f, 0.824f, 0.97f);
        static readonly Color Ink = new(0.13f, 0.1f, 0.14f);
        static readonly Color Edge = new(0.16f, 0.13f, 0.17f);
        static readonly Color BoxBack = new(0.035f, 0.035f, 0.06f, 0.86f);
        static readonly Color BoxText = new(0.91f, 0.89f, 0.84f);
        static readonly Color NameGreen = new(0.67f, 0.94f, 0.43f);
        static readonly Color HintColour = new(0.62f, 0.6f, 0.56f);

        /// <summary>A recorded line for one line id (none yet; the hook for voice later).</summary>
        [Serializable]
        public struct VoiceClip
        {
            public string id;
            public AudioClip clip;
        }

        [Tooltip("The name on the box (Creepster): Linda, or Gary over the shop.")]
        [SerializeField] string speakerName = "Linda";
        [Tooltip("Always the box, never a bubble over Linda (Gary, who speaks over the shop screen).")]
        [SerializeField] bool boxOnly;
        [Tooltip("The box in the top-right corner instead of the bottom centre (Gary: the tree's tooltip is at the bottom).")]
        [SerializeField] bool boxTopRight;
        [Tooltip("Night 0's director: Linda (moved by her teleports) and whether the onboarding is still running.")]
        [SerializeField] OnboardingDirector director;
        [Tooltip("The player's camera (the bubble's placement and the on-screen check). Camera.main when unset.")]
        [SerializeField] Camera viewCamera;
        [Tooltip("Creepster (FA_Creepster): her name on the box. The line text uses the menu font (IM Fell English).")]
        [SerializeField] FontAsset nameFont;
        [Tooltip("The \"HELLO my name is\" sticker (AskName).")]
        [SerializeField] NameSticker sticker;
        [Tooltip("Recorded voice per line id (optional; empty until voice is recorded).")]
        [SerializeField] List<VoiceClip> voiceClips = new();
        [Tooltip("Played for each letter as it types (optional; nothing plays until a clip is assigned).")]
        [SerializeField] AudioClip letterBlip;
        [SerializeField, Range(0f, 1f)] float blipVolume = 0.35f;

        UIDocument _doc;
        VisualElement _root, _anchor, _bubble, _box;
        Label _bubbleText, _boxText, _name, _bubbleHint, _boxHint;
        AudioSource _audio;
        Transform _lindaOverride;
        int _prewarmFrames;
        Label _warm;

        // The line up now, and the step's line behind an interjection.
        struct Shown
        {
            public DialogueLine Line;
            public string[] Steps; // Steps[n] = n letters typed (the rest at alpha 0); Steps[len] = the plain line
            public float Typed;    // letters typed, fractional
            public int Visible;
            public float Held;     // seconds since it finished typing
            public bool Settled;
        }

        Shown _cur, _main;
        bool _hasLine, _once, _mainEmpty;
        DialogueMode _mode = DialogueMode.Hidden;
        bool _hintShown;
        string _applied;

        public DialogueMode Mode => _mode;
        /// <summary>Flat metres from the camera to Linda (the last frame's).</summary>
        public float Distance { get; private set; }
        public string CurrentId => _hasLine ? _cur.Line.Id : null;
        /// <summary>The line as it reads once typed ({name} filled in).</summary>
        public string FullText => _hasLine ? _cur.Steps[_cur.Steps.Length - 1] : null;
        public bool Typing => _hasLine && _cur.Visible < Len;
        /// <summary>A line that doesn't wait for E has typed and held <see cref="AutoAdvanceAfter"/> s.</summary>
        public bool Settled => _hasLine && _cur.Settled;
        /// <summary>How many times the shown text changed (tests: only when a letter appears or the line changes).</summary>
        public int TextSets { get; private set; }
        public VisualElement Bubble => _bubble;
        public VisualElement Box => _box;
        public Label BubbleLabel => _bubbleText;
        public Label BoxLabel => _boxText;
        public Label NameLabel => _name;
        public bool WaitingForE => _hasLine && !_once && _cur.Line.WaitsForE && !Typing && (sticker == null || !sticker.IsOpen);

        int Len => _cur.Steps.Length - 1;

        Transform Linda => _lindaOverride != null ? _lindaOverride : director != null ? director.Linda : null;

        /// <summary>Talks over another Transform (tests; the director's Linda otherwise).</summary>
        public void Follow(Transform linda) => _lindaOverride = linda;

        void Awake() => _doc = GetComponent<UIDocument>();

        void OnEnable() => _root = null; // UI Toolkit rebuilds the document's root when it is enabled again

        // ───────────────────────────── IOnboardingSpeaker ─────────────────────────────

        public void Say(DialogueLine line, string name)
        {
            _cur = Make(line, name);
            _hasLine = true;
            _once = false;
            Begin();
        }

        public void SayOnce(DialogueLine line, string name)
        {
            if (_hasLine && !_once) { _main = _cur; _mainEmpty = false; }
            // Over no line at all (her line hushed, the shop steps): the interjection goes once it has settled.
            else if (!_hasLine) _mainEmpty = true;
            _once = true;
            _cur = Make(line, name);
            _hasLine = true;
            Begin();
        }

        public void AskName(Action<string> onConfirmed)
        {
            // Her nametag question stays up over the sticker.
            if (sticker != null) sticker.Open(onConfirmed);
            else onConfirmed?.Invoke("");
        }

        /// <summary>Takes the line down (IOnboardingQuiet): nothing shows until the next <see cref="Say"/>.</summary>
        public void Hush()
        {
            _hasLine = false;
            _once = false;
            if (_root == null) return;
            SetMode(DialogueMode.Hidden);
            if (_hintShown)
            {
                _hintShown = false;
                _bubbleHint.style.display = DisplayStyle.None;
                _boxHint.style.display = DisplayStyle.None;
            }
        }

        public string SpeakerName => speakerName;

        public void FinishTyping()
        {
            if (!Typing) return;
            _cur.Typed = _cur.Visible = Len;
            ApplyText();
        }

        // ───────────────────────────── the frame ─────────────────────────────

        void Start()
        {
            Build();
            if (_root == null) return;
            // Draw both fonts once, invisible, at load (as OvertimePrompt does): the first line's showing then costs nothing.
            _warm = new Label("Linda Welcome to Afterlife Necromancer Industries! 0123456789 HELLO my name is") { name = "Warmup", pickingMode = PickingMode.Ignore };
            _warm.style.position = Position.Absolute;
            _warm.style.opacity = 0f;
            _box.Add(_warm);
            if (_mode == DialogueMode.Hidden)
            {
                _root.style.opacity = 0f;
                _box.style.display = DisplayStyle.Flex;
            }
            _prewarmFrames = 2;
        }

        void LateUpdate()
        {
            if (_prewarmFrames > 0 && --_prewarmFrames == 0 && _root != null)
            {
                _warm?.RemoveFromHierarchy();
                _warm = null;
                _root.style.opacity = 1f;
                ApplyMode(true);
            }
            // After the camera has moved (the bubble follows her head). Scaled time: the Esc menu stops the typing.
            Tick(Time.deltaTime);
        }

        /// <summary>One frame: typing, the settle timer, near or away, the bubble's place. Allocates nothing.</summary>
        public void Tick(float dt)
        {
            if (_root == null || _root.panel == null)
            {
                Build();
                if (_root == null) return;
            }
            if (!_hasLine || (director != null && !director.Active && _lindaOverride == null))
            {
                SetMode(DialogueMode.Hidden);
                return;
            }
            if (Typing)
            {
                _cur.Typed = Mathf.Min(Len, _cur.Typed + dt * CharsPerSecond);
                int n = (int)_cur.Typed;
                if (n != _cur.Visible)
                {
                    for (int i = _cur.Visible; i < n; i++) Letter(FullText[i]);
                    _cur.Visible = n;
                    ApplyText();
                }
            }
            else if (!_cur.Settled && !_cur.Line.WaitsForE)
            {
                _cur.Held += dt;
                if (_cur.Held >= AutoAdvanceAfter)
                {
                    _cur.Settled = true;
                    if (_once) Restore();
                }
            }
            SetMode(Decide());
            if (_mode == DialogueMode.Bubble) PlaceBubble();
            bool hint = WaitingForE;
            if (hint != _hintShown)
            {
                _hintShown = hint;
                var d = hint ? DisplayStyle.Flex : DisplayStyle.None;
                _bubbleHint.style.display = d;
                _boxHint.style.display = d;
            }
        }

        Transform _headFor;
        float _head = HeadHeight;

        /// <summary>The bubble's height over <paramref name="linda"/>: her model's own, else <see cref="HeadHeight"/>. Looked up
        /// only when she changes (TryGetComponent does not allocate).</summary>
        public float HeadOf(Transform linda)
        {
            if (linda != _headFor)
            {
                _headFor = linda;
                _head = linda != null && linda.TryGetComponent(out Gameplay.Linda model) ? model.HeadHeight : HeadHeight;
            }
            return _head;
        }

        DialogueMode Decide()
        {
            var linda = Linda;
            var cam = viewCamera != null ? viewCamera : Camera.main;
            if (boxOnly || linda == null || cam == null || !linda.gameObject.activeInHierarchy) { Distance = float.PositiveInfinity; return DialogueMode.Box; }
            var flat = linda.position - cam.transform.position;
            flat.y = 0f;
            Distance = flat.magnitude;
            var v = cam.WorldToViewportPoint(linda.position + Vector3.up * (HeadOf(linda) * 0.6f));
            bool onScreen = v.z > 0.1f && v.x > 0.04f && v.x < 0.96f && v.y > 0f && v.y < 1f;
            float reach = _mode == DialogueMode.Bubble ? FarDistance : NearDistance;
            return onScreen && Distance <= reach ? DialogueMode.Bubble : DialogueMode.Box;
        }

        /// <summary>Over her head, from the camera's viewport (resolution-independent: the panel covers the whole view).</summary>
        void PlaceBubble()
        {
            var linda = Linda;
            var cam = viewCamera != null ? viewCamera : Camera.main;
            if (linda == null || cam == null) return;
            var v = cam.WorldToViewportPoint(linda.position + Vector3.up * HeadOf(linda));
            var size = _root.panel.visualTree.layout.size;
            if (float.IsNaN(size.x) || size.x <= 0f) return;
            float h = _bubble.resolvedStyle.height;
            if (float.IsNaN(h)) h = 120f;
            float x = Mathf.Clamp(v.x * size.x, BubbleWidth * 0.5f + 12f, size.x - BubbleWidth * 0.5f - 12f);
            float y = Mathf.Clamp((1f - v.y) * size.y, h + 30f, size.y - 12f);
            _anchor.style.translate = new StyleTranslate(new Translate(new Length(x, LengthUnit.Pixel), new Length(y, LengthUnit.Pixel)));
        }

        void SetMode(DialogueMode mode)
        {
            if (mode == _mode) return;
            _mode = mode;
            ApplyMode(false);
        }

        void ApplyMode(bool force)
        {
            if (_root == null || (_prewarmFrames > 0 && !force)) return;
            _anchor.style.display = _mode == DialogueMode.Bubble ? DisplayStyle.Flex : DisplayStyle.None;
            _box.style.display = _mode == DialogueMode.Box ? DisplayStyle.Flex : DisplayStyle.None;
        }

        // ───────────────────────────── lines ─────────────────────────────

        static Shown Make(DialogueLine line, string name)
        {
            string text = line.Text == null ? "" : line.Text.IndexOf("{name}", StringComparison.Ordinal) >= 0 ? OnboardingLines.Format(line.Text, name) : line.Text;
            var steps = new string[text.Length + 1];
            for (int i = 0; i < text.Length; i++) steps[i] = string.Concat(text.Substring(0, i), "<alpha=#00>", text.Substring(i));
            steps[text.Length] = text;
            return new Shown { Line = line, Steps = steps };
        }

        void Begin()
        {
            _cur.Typed = 0f;
            _cur.Visible = 0;
            _cur.Held = 0f;
            _cur.Settled = false;
            ApplyText();
            PlayVoice(_cur.Line.Id);
            // A step that has a line shows it at once (not a frame late).
            if (_root != null && _prewarmFrames == 0) SetMode(Decide());
        }

        /// <summary>The interjection is over: the step's line back, as it was (whole if it had finished typing).</summary>
        void Restore()
        {
            _once = false;
            if (_mainEmpty) { Hush(); return; }
            _cur = _main;
            ApplyText();
        }

        void ApplyText()
        {
            if (_root == null) return;
            var s = _cur.Steps[_cur.Visible];
            if (ReferenceEquals(s, _applied)) return;
            _applied = s;
            _bubbleText.text = s;
            _boxText.text = s;
            TextSets++;
        }

        void PlayVoice(string id)
        {
            if (id == null) return;
            for (int i = 0; i < voiceClips.Count; i++)
            {
                if (voiceClips[i].id != id || voiceClips[i].clip == null) continue;
                var a = Audio();
                a.Stop();
                a.clip = voiceClips[i].clip;
                a.Play();
                return;
            }
        }

        /// <summary>The per-letter cue: silent until a blip is assigned (and never over a recorded line).</summary>
        void Letter(char c)
        {
            if (letterBlip == null || c == ' ') return;
            var a = Audio();
            if (a.isPlaying && a.clip != null && a.clip != letterBlip) return;
            a.PlayOneShot(letterBlip, blipVolume);
        }

        AudioSource Audio()
        {
            if (_audio == null)
            {
                _audio = gameObject.AddComponent<AudioSource>();
                _audio.playOnAwake = false;
                _audio.spatialBlend = 0f;
            }
            return _audio;
        }

        // ───────────────────────────── build ─────────────────────────────

        void Build()
        {
            if (_root != null && _root.panel != null) return;
            if (_doc == null) _doc = GetComponent<UIDocument>();
            var host = _doc != null ? _doc.rootVisualElement : null;
            if (host == null) return;
            host.Clear();
            host.pickingMode = PickingMode.Ignore;

            _root = new VisualElement { name = "LindaDialogue", pickingMode = PickingMode.Ignore };
            _root.style.position = Position.Absolute;
            _root.style.left = 0; _root.style.right = 0; _root.style.top = 0; _root.style.bottom = 0;
            MenuStyle.UseMenuFont(_root);
            host.Add(_root);

            // The bubble: a zero-size anchor moved by translate (no layout per frame), the bubble above it, tail down.
            _anchor = new VisualElement { name = "BubbleAnchor", pickingMode = PickingMode.Ignore };
            _anchor.style.position = Position.Absolute;
            _anchor.style.left = 0; _anchor.style.top = 0;
            _anchor.style.width = 0; _anchor.style.height = 0;
            _root.Add(_anchor);

            _bubble = new VisualElement { name = "Bubble", pickingMode = PickingMode.Ignore };
            _bubble.style.position = Position.Absolute;
            _bubble.style.width = BubbleWidth;
            _bubble.style.left = -BubbleWidth * 0.5f;
            _bubble.style.bottom = 16f;
            _bubble.style.backgroundColor = Paper;
            Border(_bubble, 2f, Edge, 14f);
            _bubble.style.paddingLeft = 16; _bubble.style.paddingRight = 16;
            _bubble.style.paddingTop = 10; _bubble.style.paddingBottom = 12;
            _anchor.Add(_bubble);

            var tail = new VisualElement { name = "Tail", pickingMode = PickingMode.Ignore };
            tail.style.position = Position.Absolute;
            tail.style.width = 16; tail.style.height = 16;
            tail.style.left = BubbleWidth * 0.5f - 10f;
            tail.style.bottom = -10f;
            tail.style.backgroundColor = Paper;
            tail.style.borderRightWidth = 2f; tail.style.borderBottomWidth = 2f;
            tail.style.borderRightColor = Edge; tail.style.borderBottomColor = Edge;
            tail.style.rotate = new StyleRotate(new Rotate(45f));
            _bubble.Add(tail);

            _bubbleText = Line("BubbleText", 17f, Ink);
            _bubble.Add(_bubbleText);
            _bubbleHint = Hint("BubbleHint", new Color(0.36f, 0.33f, 0.3f));
            _bubble.Add(_bubbleHint);

            // The box: bottom centre, her name, the line.
            var row = new VisualElement { name = "BoxRow", pickingMode = PickingMode.Ignore };
            row.style.position = Position.Absolute;
            if (boxTopRight)
            {
                row.style.top = CornerTop; row.style.right = CornerRight;
                row.style.alignItems = Align.FlexEnd;
            }
            else
            {
                row.style.left = 0; row.style.right = 0; row.style.bottom = BoxBottom;
                row.style.alignItems = Align.Center;
            }
            _root.Add(row);

            _box = new VisualElement { name = "Box", pickingMode = PickingMode.Ignore };
            _box.style.width = boxTopRight ? CornerBoxWidth : BoxWidth;
            _box.style.maxWidth = Length.Percent(92);
            _box.style.minHeight = 92;
            _box.style.backgroundColor = BoxBack;
            Border(_box, 1.5f, new Color(0.55f, 0.6f, 0.5f, 0.55f), 8f);
            _box.style.paddingLeft = 22; _box.style.paddingRight = 22;
            _box.style.paddingTop = 8; _box.style.paddingBottom = 12;
            row.Add(_box);

            _name = new Label(string.IsNullOrEmpty(speakerName) ? "Linda" : speakerName) { name = "Name", pickingMode = PickingMode.Ignore };
            if (nameFont != null) _name.style.unityFontDefinition = new StyleFontDefinition(FontDefinition.FromSDFFont(nameFont));
            _name.style.fontSize = 26;
            _name.style.color = NameGreen;
            _name.style.letterSpacing = 1.5f;
            _name.style.marginBottom = 2;
            _name.style.paddingLeft = 0; _name.style.paddingRight = 0;
            _box.Add(_name);
            _boxText = Line("BoxText", 19f, BoxText);
            _box.Add(_boxText);
            _boxHint = Hint("BoxHint", HintColour);
            _box.Add(_boxHint);

            _anchor.style.display = DisplayStyle.None;
            _box.style.display = DisplayStyle.None;
            _mode = DialogueMode.Hidden;
            _hintShown = false;
            // A line said before the document was built (the director's first line, or a panel swap) goes in now.
            _applied = null;
            if (_hasLine) ApplyText();
        }

        static Label Line(string name, float size, Color colour)
        {
            var l = new Label("") { name = name, pickingMode = PickingMode.Ignore, enableRichText = true };
            l.style.fontSize = size;
            l.style.color = colour;
            l.style.whiteSpace = WhiteSpace.Normal;
            l.style.unityTextAlign = TextAnchor.UpperLeft;
            l.style.paddingLeft = 0; l.style.paddingRight = 0;
            return l;
        }

        static Label Hint(string name, Color colour)
        {
            var l = new Label("E") { name = name, pickingMode = PickingMode.Ignore };
            l.style.position = Position.Absolute;
            l.style.right = 10; l.style.bottom = 4;
            l.style.fontSize = 14;
            l.style.color = colour;
            l.style.unityFontStyleAndWeight = FontStyle.Bold;
            l.style.display = DisplayStyle.None;
            return l;
        }

        static void Border(VisualElement e, float width, Color colour, float radius)
        {
            e.style.borderLeftWidth = width; e.style.borderRightWidth = width;
            e.style.borderTopWidth = width; e.style.borderBottomWidth = width;
            e.style.borderLeftColor = colour; e.style.borderRightColor = colour;
            e.style.borderTopColor = colour; e.style.borderBottomColor = colour;
            e.style.borderTopLeftRadius = radius; e.style.borderTopRightRadius = radius;
            e.style.borderBottomLeftRadius = radius; e.style.borderBottomRightRadius = radius;
        }
    }
}
