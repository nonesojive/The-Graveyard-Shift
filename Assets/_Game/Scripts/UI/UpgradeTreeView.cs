using System.Collections.Generic;
using GraveyardShift.Core.Economy;
using GraveyardShift.Data;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Progression;
using UnityEngine;
using UnityEngine.UIElements;

namespace GraveyardShift.UI
{
    /// <summary>
    /// The Necromancer's upgrade tree, opened at his counter (E). The seal sits in the middle; every upgrade
    /// is a round node at its UpgradeDef.treePosition, linked to its prerequisites (or to the seal if it has
    /// none). Nodes are coloured by what they cost (Power green, Metal steel, Wood brown), show their level as
    /// pips, glow when you can afford them, go gold when maxed, and show "?" one step past what you can see.
    /// Drag to pan, wheel to zoom, hover for details, click to buy. Built in code (no UXML); the rules for
    /// what's visible live in UpgradeTree so they can be tested.
    /// The centre is Your Apprenticeship (owner, 2026-11-22; it was the seal "THE NECROMANCER"): a real node, drawn as
    /// the seal, whose price is everything held (<see cref="UpgradeService.PriceOf"/>); the five roots link to it. On
    /// the onboarding path the tree tells the director it opened and closed, Gary explains it in his own box (so the
    /// one-time header greeting is left out) and every other node is locked (<see cref="UpgradeService.OnlyBuyable"/>).
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class UpgradeTreeView : MonoBehaviour
    {
        const float NodeSize = 82f, SealSize = 120f;
        const float StartZoom = 0.72f;
        static readonly Vector2 StartPan = new(0f, 36f);
        const float MinZoom = 0.45f, MaxZoom = 1.8f;

        static readonly Color Ink = new(0.05f, 0.04f, 0.07f, 0.94f);
        static readonly Color Paper = new(0.92f, 0.9f, 0.82f);
        static readonly Color Dim = new(0.55f, 0.54f, 0.6f);
        static readonly Color Gold = new(1f, 0.82f, 0.32f);
        static readonly Color PowerColor = new(0.37f, 0.94f, 0.54f);
        static readonly Color MetalColor = new(0.6f, 0.68f, 0.84f);
        static readonly Color WoodColor = new(0.78f, 0.56f, 0.34f);

        [Tooltip("Resource icons for the purse and the costs (owner, 2026-11-21: icons instead of the words). Without them the words are shown.")]
        [SerializeField] ResourceIconSet icons;
        [Tooltip("Night 0's director: told when the shop opens and closes (the onboarding's Your Apprenticeship steps).")]
        [SerializeField] OnboardingDirector onboarding;

        /// <summary>The centre node's label (two lines, inside the seal).</summary>
        public const string ApprenticeshipLabel = "YOUR\nAPPRENTICESHIP";
        /// <summary>Another node's tooltip while only Your Apprenticeship can be bought (the onboarding's shop).</summary>
        public const string OnlyApprenticeshipLine = "Not yet. Your Apprenticeship first.";

        /// <summary>Icon size in the panel's 720-high units, next to 16 px text (purse) and 14 px text (costs).</summary>
        public const float PurseIconSize = 20f, CostIconSize = 18f;

        UIDocument _doc;
        VisualElement _root, _canvas, _tooltip;
        TreeLines _lines;
        Label _purse, _tipTitle, _tipBody, _tipCost, _tipCostAfter;
        Image _tipIcon;
        VisualElement _tipPrice; // Your Apprenticeship's price: what is held of all three
        readonly Label[] _tipPriceAmounts = new Label[3];
        UpgradeDef _apprenticeship;
        readonly Label[] _purseAmounts = new Label[3];
        static readonly Resource[] PurseOrder = { Resource.Power, Resource.Metal, Resource.Wood };
        readonly Dictionary<UpgradeDef, VisualElement> _nodes = new();
        readonly Dictionary<UpgradeDef, NodeState> _states = new();
        Vector2 _pan = StartPan;
        float _zoom = StartZoom;
        bool _dragging;
        Vector2 _dragStart, _panStart;
        UpgradeDef _hover;

        public bool IsOpen { get; private set; }
        /// <summary>The tooltip's cost line as shown (tests).</summary>
        public string TooltipCost => _tipCost != null ? _tipCost.text : null;
        /// <summary>The node's element on the open tree (named "Node_" + its id), or null.</summary>
        public VisualElement NodeOf(UpgradeDef def) => def != null && _nodes.TryGetValue(def, out var n) ? n : null;
        /// <summary>The state the open tree shows for the node (Hidden when it is not on the tree).</summary>
        public NodeState ShownState(UpgradeDef def) => def != null && _states.TryGetValue(def, out var st) ? st : NodeState.Hidden;
        /// <summary>A click on the node (tests; the pointer does the same).</summary>
        public void Click(UpgradeDef def) { if (IsOpen && def != null && _nodes.ContainsKey(def)) Buy(def); }
        /// <summary>The pointer over the node (tests; the pointer does the same).</summary>
        public void Hover(UpgradeDef def) { _hover = def; ShowTip(def); }

        static GameSession S => GameSession.Current;

        void Awake()
        {
            _doc = GetComponent<UIDocument>();
        }

        public void Open()
        {
            if (IsOpen || S == null) return;
            IsOpen = true;
            _pan = StartPan;
            _zoom = StartZoom;
            // First, so the onboarding's step is Gary's lesson before the header is built (no greeting line then).
            if (onboarding != null) onboarding.OnShopOpened();
            Build();
            Refresh();
            Gameplay.Audio.GameAudio.Play(Core.Audio.SoundId.TreeOpen);
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            Gameplay.Audio.GameAudio.Play(Core.Audio.SoundId.TreeClose);
            if (S != null) S.GaryGreeted = true; // the greeting (header, or Gary's first line in his box) was up this visit; saved by the next save
            if (onboarding != null) onboarding.OnShopClosed();
            _dragging = false;
            ReleasePointerAndFocus(_doc.rootVisualElement);
            _doc.rootVisualElement.Clear();
            _nodes.Clear();
            _hover = null;
        }

        /// <summary>
        /// Before a screen's elements go (playtest 4, the cursor re-lock): give back any pointer capture (a pan drag) and
        /// keyboard focus (a clicked button) the panel holds, so nothing in UI Toolkit still owns the pointer when the
        /// HUD locks it again.
        /// </summary>
        internal static void ReleasePointerAndFocus(VisualElement root)
        {
            var panel = root?.panel;
            if (panel == null) return;
            var captured = panel.GetCapturingElement(PointerId.mousePointerId);
            captured?.ReleasePointer(PointerId.mousePointerId);
            panel.focusController?.focusedElement?.Blur();
        }

        void Build()
        {
            var host = _doc.rootVisualElement;
            host.Clear();
            _root = new VisualElement { name = "UpgradeTree" };
            _root.style.position = Position.Absolute;
            _root.style.left = 0; _root.style.top = 0; _root.style.right = 0; _root.style.bottom = 0;
            _root.style.backgroundColor = Ink;
            _root.style.overflow = Overflow.Hidden;
            host.Add(_root);

            // The pannable, zoomable canvas: its origin is the middle of the screen (the seal).
            _canvas = new VisualElement { name = "Canvas", pickingMode = PickingMode.Ignore };
            _canvas.style.position = Position.Absolute;
            _canvas.style.left = Length.Percent(50);
            _canvas.style.top = Length.Percent(50);
            _canvas.style.width = 0; _canvas.style.height = 0;
            _canvas.style.overflow = Overflow.Visible;
            _root.Add(_canvas);
            _lines = new TreeLines(this) { pickingMode = PickingMode.Ignore };
            _canvas.Add(_lines);

            _apprenticeship = S.Config.Apprenticeship;
            if (_apprenticeship == null)
            {
                // Content without the centre node: the old seal.
                var seal = Circle(SealSize, Gold, new Color(0.12f, 0.2f, 0.12f));
                seal.style.left = -SealSize * 0.5f; seal.style.top = -SealSize * 0.5f;
                var sealLabel = new Label("THE\nNECROMANCER");
                Style(sealLabel, 11, Gold, true);
                sealLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
                seal.Add(sealLabel);
                _canvas.Add(seal);
            }

            foreach (var def in S.Config.upgrades)
            {
                if (def == null) continue;
                bool centre = def == _apprenticeship;
                float size = centre ? SealSize : NodeSize;
                var node = Circle(size, centre ? Gold : Dim, new Color(0.1f, 0.09f, 0.13f));
                node.name = "Node_" + def.Id;
                node.style.left = def.treePosition.x - size * 0.5f;
                node.style.top = def.treePosition.y - size * 0.5f;
                var name = new Label { name = "Name" };
                Style(name, centre ? 11 : 12, Paper, true);
                name.style.unityTextAlign = TextAnchor.MiddleCenter;
                name.style.whiteSpace = WhiteSpace.Normal;
                name.style.width = size - 10;
                node.Add(name);
                var pips = new Label { name = "Pips" };
                Style(pips, 11, Paper, false);
                pips.style.position = Position.Absolute;
                pips.style.top = NodeSize + 4;
                pips.style.left = -20; pips.style.right = -20;
                pips.style.unityTextAlign = TextAnchor.UpperCenter;
                node.Add(pips);
                var captured = def;
                node.RegisterCallback<PointerEnterEvent>(_ => { _hover = captured; ShowTip(captured); Gameplay.Audio.GameAudio.Play(Core.Audio.SoundId.NodeHover); });
                node.RegisterCallback<PointerLeaveEvent>(_ => { if (_hover == captured) { _hover = null; ShowTip(null); } });
                node.RegisterCallback<PointerDownEvent>(e => { e.StopPropagation(); Buy(captured); });
                _canvas.Add(node);
                _nodes[def] = node;
            }

            // Header: the purse and how to use it.
            var header = new VisualElement();
            header.style.position = Position.Absolute;
            header.style.left = 24; header.style.top = 18; header.style.right = 24;
            var title = new Label("THE NECROMANCER'S COUNTER");
            Style(title, 26, Paper, true);
            header.Add(title);
            _purse = new Label();
            Style(_purse, 16, Paper, false);
            if (icons != null)
            {
                // The purse as icon + amount per resource (owner's night-6 playtest, 2026-11-21).
                var row = new VisualElement { name = "Purse", pickingMode = PickingMode.Ignore };
                row.style.flexDirection = FlexDirection.Row;
                row.style.alignItems = Align.Center;
                row.style.marginTop = 2; row.style.marginBottom = 2;
                for (int i = 0; i < PurseOrder.Length; i++)
                {
                    var icon = Icon(PurseOrder[i], PurseIconSize);
                    icon.style.marginRight = 5;
                    if (i > 0) icon.style.marginLeft = 22;
                    row.Add(icon);
                    var amount = new Label { name = "Amount" + PurseOrder[i] };
                    Style(amount, 16, Paper, false);
                    amount.style.paddingLeft = 0; amount.style.marginLeft = 0;
                    _purseAmounts[i] = amount;
                    row.Add(amount);
                }
                header.Add(row);
            }
            else header.Add(_purse);
            var help = new Label("Click a node to buy · drag to look around · wheel to zoom · E or Esc to leave");
            Style(help, 13, Dim, false);
            header.Add(help);
            header.pickingMode = PickingMode.Ignore;
            // Gary's one-time greeting (intro Task 11): shown until the shop closes, then never again in this run. On the
            // onboarding path it is his first line in the dialog box instead (owner, 2026-11-22).
            if (!S.GaryGreeted && (onboarding == null || !onboarding.GaryExplainsTheTree))
            {
                var hello = new Label(Core.Onboarding.OnboardingLines.Format(Core.Onboarding.OnboardingLines.GaryGreeting, S.PlayerName)) { name = "GaryGreeting", pickingMode = PickingMode.Ignore };
                Style(hello, 18, Gold, true);
                hello.style.marginTop = 4;
                header.Add(hello);
            }
            _root.Add(header);

            // Details for the node under the pointer.
            _tooltip = new VisualElement();
            _tooltip.style.position = Position.Absolute;
            _tooltip.style.left = Length.Percent(50);
            _tooltip.style.bottom = 24;
            _tooltip.style.width = 460;
            _tooltip.style.marginLeft = -230;
            _tooltip.style.paddingLeft = 16; _tooltip.style.paddingRight = 16; _tooltip.style.paddingTop = 10; _tooltip.style.paddingBottom = 12;
            _tooltip.style.backgroundColor = new Color(0.12f, 0.1f, 0.15f, 0.96f);
            SetBorder(_tooltip, 2, Dim, 10);
            _tipTitle = new Label(); Style(_tipTitle, 18, Paper, true);
            _tipBody = new Label(); Style(_tipBody, 14, Paper, false); _tipBody.style.whiteSpace = WhiteSpace.Normal;
            // The cost line: "Click to buy: 12 [icon]" / "Costs 40 [icon] (you have 12)" / a plain line.
            _tipCost = new Label(); Style(_tipCost, 14, Gold, true);
            _tipCostAfter = new Label(); Style(_tipCostAfter, 14, Gold, true);
            var costRow = new VisualElement { name = "CostRow", pickingMode = PickingMode.Ignore };
            costRow.style.flexDirection = FlexDirection.Row;
            costRow.style.alignItems = Align.Center;
            costRow.style.flexWrap = Wrap.Wrap;
            _tipIcon = icons != null ? Icon(Resource.Power, CostIconSize) : new Image();
            _tipIcon.style.marginLeft = 2; _tipIcon.style.marginRight = 2;
            _tipCost.style.whiteSpace = WhiteSpace.Normal;
            _tipCost.style.flexShrink = 1;
            costRow.Add(_tipCost); costRow.Add(_tipIcon); costRow.Add(_tipCostAfter);
            // Your Apprenticeship's price: icon + amount for each resource held (only shown on that node).
            _tipPrice = new VisualElement { name = "PriceRow", pickingMode = PickingMode.Ignore };
            _tipPrice.style.flexDirection = FlexDirection.Row;
            _tipPrice.style.alignItems = Align.Center;
            _tipPrice.style.marginTop = 2;
            for (int i = 0; i < PurseOrder.Length; i++)
            {
                if (icons != null)
                {
                    var icon = Icon(PurseOrder[i], CostIconSize);
                    icon.style.marginRight = 3;
                    if (i > 0) icon.style.marginLeft = 14;
                    _tipPrice.Add(icon);
                }
                var amount = new Label { name = "Price" + PurseOrder[i] };
                Style(amount, 14, Gold, true);
                _tipPriceAmounts[i] = amount;
                _tipPrice.Add(amount);
            }
            _tipPrice.style.display = DisplayStyle.None;
            _tooltip.Add(_tipTitle); _tooltip.Add(_tipBody); _tooltip.Add(costRow); _tooltip.Add(_tipPrice);
            _tooltip.pickingMode = PickingMode.Ignore;
            _root.Add(_tooltip);
            ShowTip(null);

            // Pan and zoom.
            _root.RegisterCallback<PointerDownEvent>(e => { _dragging = true; _dragStart = e.position; _panStart = _pan; _root.CapturePointer(e.pointerId); });
            _root.RegisterCallback<PointerMoveEvent>(e => { if (_dragging) { _pan = _panStart + (Vector2)e.position - _dragStart; ApplyView(); } });
            _root.RegisterCallback<PointerUpEvent>(e => { _dragging = false; _root.ReleasePointer(e.pointerId); });
            _root.RegisterCallback<WheelEvent>(e =>
            {
                _zoom = Mathf.Clamp(_zoom * (e.delta.y > 0 ? 0.9f : 1.1f), MinZoom, MaxZoom);
                ApplyView();
                e.StopPropagation();
            });
            ApplyView();
        }

        void ApplyView()
        {
            _canvas.style.translate = new Translate(_pan.x, _pan.y);
            _canvas.style.scale = new Scale(new Vector2(_zoom, _zoom));
        }

        void Buy(UpgradeDef def)
        {
            if (S.Upgrades.TryPurchase(def))
            {
                Refresh();
                Gameplay.Audio.GameAudio.Play(Core.Audio.SoundId.Buy);
            }
            else Gameplay.Audio.GameAudio.Play(Core.Audio.SoundId.CantAfford);
            ShowTip(def);
        }

        void Refresh()
        {
            var svc = S.Upgrades;
            if (icons != null)
                for (int i = 0; i < PurseOrder.Length; i++)
                    _purseAmounts[i].text = NumberFormat.Short(S.Wallet.Get(PurseOrder[i]));
            else
                _purse.text = $"Power {NumberFormat.Short(S.Wallet.Get(Resource.Power))}     " +
                              $"Metal {NumberFormat.Short(S.Wallet.Get(Resource.Metal))}     " +
                              $"Wood {NumberFormat.Short(S.Wallet.Get(Resource.Wood))}";
            foreach (var pair in _nodes)
            {
                var def = pair.Key;
                var node = pair.Value;
                var state = UpgradeTree.StateOf(def, svc);
                _states[def] = state;
                int level = svc.LevelOf(def);
                var name = node.Q<Label>("Name");
                var pips = node.Q<Label>("Pips");
                node.style.display = state == NodeState.Hidden ? DisplayStyle.None : DisplayStyle.Flex;
                var colour = ColourOf(def.costResource);
                switch (state)
                {
                    case NodeState.Mystery:
                        name.text = "?";
                        name.style.fontSize = 30;
                        SetBorder(node, 2, new Color(0.44f, 0.43f, 0.48f), NodeSize * 0.5f);
                        node.style.backgroundColor = new Color(0.08f, 0.07f, 0.1f);
                        name.style.color = Dim;
                        pips.text = "";
                        break;
                    default:
                        if (def == _apprenticeship)
                        {
                            // The seal: gold always, glowing green until bought.
                            name.text = ApprenticeshipLabel;
                            name.style.fontSize = 11;
                            name.style.color = Gold;
                            pips.text = "";
                            bool buy = state == NodeState.Affordable;
                            SetBorder(node, buy ? 6 : 3, Gold, SealSize * 0.5f);
                            node.style.backgroundColor = buy ? new Color(0.16f, 0.36f, 0.18f) : new Color(0.12f, 0.2f, 0.12f);
                            break;
                        }
                        name.text = Title(def, level);
                        name.style.fontSize = 12;
                        pips.text = Pips(level, def.maxLevel);
                        float bright = state == NodeState.Locked || state == NodeState.FullGame ? 0.45f : state == NodeState.TooExpensive ? 0.75f : 1f;
                        name.style.color = Color.Lerp(Ink, Paper, bright);
                        var edge = state == NodeState.Maxed ? Gold : state == NodeState.FullGame ? FullGameEdge : colour;
                        SetBorder(node, state == NodeState.Affordable ? 5 : 3,
                            new Color(edge.r * bright, edge.g * bright, edge.b * bright), NodeSize * 0.5f);
                        node.style.backgroundColor = state == NodeState.Affordable
                            ? new Color(colour.r * 0.3f, colour.g * 0.3f, colour.b * 0.3f)
                            : new Color(0.1f, 0.09f, 0.13f);
                        break;
                }
            }
            _lines.MarkDirtyRepaint();
            if (_hover != null) ShowTip(_hover);
        }

        void ShowTip(UpgradeDef def)
        {
            if (_tooltip == null) return;
            if (def == null || !_states.TryGetValue(def, out var state) || state == NodeState.Hidden)
            {
                _tooltip.style.display = DisplayStyle.None;
                return;
            }
            _tooltip.style.display = DisplayStyle.Flex;
            _tipPrice.style.display = DisplayStyle.None;
            var svc = S.Upgrades;
            if (state == NodeState.Mystery)
            {
                _tipTitle.text = "???";
                _tipBody.text = "The Necromancer hasn't told you about this one yet. Buy what leads to it.";
                SetCost("", null, null);
                return;
            }
            int level = svc.LevelOf(def);
            _tipTitle.text = def.maxLevel > 1 ? $"{Title(def, level)}   {level}/{def.maxLevel}" : Title(def, level);
            _tipBody.text = def.description;
            if (def.costsEverythingHeld)
            {
                if (state == NodeState.Maxed) { SetCost("Owned", null, null); return; }
                if (state != NodeState.Affordable) { SetCost("Gary sells this one at the end of your onboarding.", null, null); return; }
                // It costs exactly what you hold, all three (whatever Night 0 paid): you end on zero of everything.
                var price = svc.PriceOf(def);
                SetCost(icons != null ? "Click to buy: everything you hold" :
                    $"Click to buy: everything you hold ({NumberFormat.Short(price.power)} Power, {NumberFormat.Short(price.metal)} Metal, {NumberFormat.Short(price.wood)} Wood)", null, null);
                if (icons != null)
                {
                    for (int i = 0; i < PurseOrder.Length; i++) _tipPriceAmounts[i].text = NumberFormat.Short(price[PurseOrder[i]]);
                    _tipPrice.style.display = DisplayStyle.Flex;
                }
                return;
            }
            if (state == NodeState.Locked && svc.OnlyBuyable != null && def != svc.OnlyBuyable)
            {
                SetCost(OnlyApprenticeshipLine, null, null);
                return;
            }
            var r = def.costResource;
            string cost = NumberFormat.Short(svc.NextCost(def));
            switch (state)
            {
                case NodeState.Maxed: SetCost(def.maxLevel > 1 ? "Fully upgraded" : "Owned", null, null); break;
                case NodeState.Locked: SetCost(UpgradeTree.Requirement(def, svc), null, null); break;
                case NodeState.FullGame: SetCost("In the full game (Windows). The browser demo stops here.", null, null); break;
                case NodeState.Affordable: SetCost($"Click to buy: {cost}", r, ""); break;
                default: SetCost($"Costs {cost}", r, $"(you have {NumberFormat.Short(S.Wallet.Get(r))})"); break;
            }
        }

        /// <summary>The tooltip's cost line: text, then the resource's icon and what follows it (or the word, without icons).</summary>
        void SetCost(string text, Resource? r, string after)
        {
            if (r == null || icons == null)
            {
                _tipCost.text = r == null ? text : $"{text} {r.Value}" + (string.IsNullOrEmpty(after) ? "" : " " + after);
                _tipIcon.style.display = DisplayStyle.None;
                _tipCostAfter.style.display = DisplayStyle.None;
                return;
            }
            _tipCost.text = text;
            _tipIcon.image = icons.Get(r.Value);
            _tipIcon.style.display = DisplayStyle.Flex;
            _tipCostAfter.text = after;
            _tipCostAfter.style.display = string.IsNullOrEmpty(after) ? DisplayStyle.None : DisplayStyle.Flex;
        }

        Image Icon(Resource r, float size)
        {
            var img = new Image { image = icons.Get(r), scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
            img.style.width = size; img.style.height = size;
            img.style.flexShrink = 0;
            return img;
        }

        static readonly Color FullGameEdge = new(0.55f, 0.5f, 0.62f); // muted violet: past the demo's edge

        /// <summary>Tiered upgrades name the next thing you'd get ("Wooden Shovel").</summary>
        static string Title(UpgradeDef def, int level) =>
            def.levelNames != null && def.levelNames.Length > 0
                ? def.NameForLevel(level < def.maxLevel ? level + 1 : level)
                : def.displayName;

        static string Pips(int level, int max)
        {
            if (max <= 1) return ""; // single-buy nodes (every node now, owner 2026-11-17): gold when owned
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < max; i++) sb.Append(i < level ? "●" : "○");
            return sb.ToString();
        }

        static Color ColourOf(Resource r) => r switch
        {
            Resource.Metal => MetalColor,
            Resource.Wood => WoodColor,
            _ => PowerColor,
        };

        static VisualElement Circle(float size, Color border, Color fill)
        {
            var e = new VisualElement();
            e.style.position = Position.Absolute;
            e.style.width = size; e.style.height = size;
            e.style.backgroundColor = fill;
            e.style.alignItems = Align.Center;
            e.style.justifyContent = Justify.Center;
            SetBorder(e, 3, border, size * 0.5f);
            return e;
        }

        static void SetBorder(VisualElement e, float width, Color colour, float radius)
        {
            e.style.borderTopWidth = width; e.style.borderBottomWidth = width;
            e.style.borderLeftWidth = width; e.style.borderRightWidth = width;
            e.style.borderTopColor = colour; e.style.borderBottomColor = colour;
            e.style.borderLeftColor = colour; e.style.borderRightColor = colour;
            e.style.borderTopLeftRadius = radius; e.style.borderTopRightRadius = radius;
            e.style.borderBottomLeftRadius = radius; e.style.borderBottomRightRadius = radius;
        }

        static void Style(Label l, int size, Color colour, bool bold)
        {
            l.style.fontSize = size;
            l.style.color = colour;
            l.style.unityFontStyleAndWeight = bold ? FontStyle.Bold : FontStyle.Normal;
            l.pickingMode = PickingMode.Ignore;
        }

        /// <summary>The links: from each visible node to its prerequisites (or the seal), lit once the far end is owned.</summary>
        sealed class TreeLines : VisualElement
        {
            readonly UpgradeTreeView _view;

            public TreeLines(UpgradeTreeView view)
            {
                _view = view;
                style.position = Position.Absolute;
                style.left = 0; style.top = 0; style.width = 0; style.height = 0;
                style.overflow = Overflow.Visible;
                generateVisualContent += Draw;
            }

            void Draw(MeshGenerationContext ctx)
            {
                if (S == null) return;
                var p = ctx.painter2D;
                p.lineWidth = 4f;
                p.lineCap = LineCap.Round;
                foreach (var pair in _view._states)
                {
                    var def = pair.Key;
                    if (pair.Value == NodeState.Hidden || def == _view._apprenticeship) continue;
                    bool any = false;
                    foreach (var req in def.prerequisites)
                    {
                        if (req.upgrade == null) continue;
                        any = true;
                        Line(p, req.upgrade.treePosition, def.treePosition, S.Upgrades.LevelOf(req.upgrade) > 0, def.costResource);
                    }
                    // A root hangs off the centre: Your Apprenticeship (lit once it is owned) or the old seal.
                    var centre = _view._apprenticeship;
                    if (!any) Line(p, Vector2.zero, def.treePosition, centre == null || S.Upgrades.LevelOf(centre) > 0, def.costResource);
                }
            }

            static void Line(Painter2D p, Vector2 from, Vector2 to, bool lit, Resource r)
            {
                var c = ColourOf(r);
                p.strokeColor = lit ? new Color(c.r, c.g, c.b, 0.75f) : new Color(0.5f, 0.5f, 0.55f, 0.3f);
                p.BeginPath();
                p.MoveTo(from);
                p.LineTo(to);
                p.Stroke();
            }
        }
    }
}
