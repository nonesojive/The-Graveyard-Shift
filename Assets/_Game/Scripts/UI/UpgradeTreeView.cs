using System.Collections.Generic;
using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Localization;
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
        // Tree revamp (2026-11-23): nodes on a 92-unit grid; a diamond is a rotated square of DiamondSide x its box.
        const float NodeSize = 60f, BigSize = 70f, SealSize = 120f, BadgeSize = 22f, DiamondSide = 0.72f;
        const float StartZoom = 0.8f;
        static readonly Vector2 StartPan = new(0f, 30f);
        const float MinZoom = 0.3f, MaxZoom = 1.8f;

        static readonly Color Ink = new(0.05f, 0.04f, 0.07f, 0.94f);
        static readonly Color Paper = new(0.92f, 0.9f, 0.82f);
        static readonly Color Dim = new(0.55f, 0.54f, 0.6f);
        static readonly Color Gold = new(1f, 0.82f, 0.32f);
        static readonly Color PowerColor = new(0.37f, 0.94f, 0.54f);
        static readonly Color MetalColor = new(0.6f, 0.68f, 0.84f);
        static readonly Color WoodColor = new(0.78f, 0.56f, 0.34f);

        [Tooltip("Resource icons for the purse and the costs (owner, 2026-11-21: icons instead of the words). Without them the words are shown.")]
        [SerializeField] ResourceIconSet icons;
        [Tooltip("The node icons: white silhouettes of our own models (tree revamp, 2026-11-23). Without them the glyphs alone are drawn.")]
        [SerializeField] TreeIconSet treeIcons;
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
        Label _purse, _rankLine, _tipTitle, _tipBody, _tipCost, _tipCostAfter;
        Image _tipIcon;
        VisualElement _tipPrice; // Your Apprenticeship's price: the Power held (the only currency shown)
        readonly Label[] _tipPriceAmounts = new Label[3];
        UpgradeDef _apprenticeship;
        readonly Label[] _purseAmounts = new Label[3];
        // Power only (core-loop rebuild, 2026-12-04): the one currency. Metal and Wood stay in the Wallet's storage but are never paid.
        static readonly Resource[] PurseOrder = { Resource.Power };
        readonly Dictionary<UpgradeDef, VisualElement> _nodes = new();
        readonly Dictionary<UpgradeDef, NodeState> _states = new();
        Vector2 _pan = StartPan;
        float _zoom = StartZoom;
        bool _dragging;
        Vector2 _dragStart, _panStart;
        UpgradeDef _hover;

        public bool IsOpen { get; private set; }
        /// <summary>The header's rank line as shown (tests).</summary>
        public string RankLine => _rankLine != null ? _rankLine.text : null;
        /// <summary>The tooltip's cost line as shown (tests).</summary>
        public string TooltipCost => _tipCost != null ? _tipCost.text : null;
        /// <summary>Pan and zoom the open tree (review shots; the pointer does the same).</summary>
        public void SetView(Vector2 pan, float zoom)
        {
            _pan = pan;
            _zoom = Mathf.Clamp(zoom, MinZoom, MaxZoom);
            if (_canvas != null) ApplyView();
        }
        /// <summary>The tooltip's title and body as shown (tests).</summary>
        public string TooltipTitle => _tipTitle != null ? _tipTitle.text : null;
        public string TooltipBody => _tipBody != null ? _tipBody.text : null;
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

        /// <summary>The Back button was pressed: whoever opened the tree closes it (the HUD's shop state).</summary>
        public event System.Action LeaveRequested;

        /// <summary>What the Back button does (tests press it here).</summary>
        public void PressBack()
        {
            if (LeaveRequested != null) LeaveRequested();
            else Close();
        }

        /// <summary>The Back button, while the tree is open (tests).</summary>
        public Button BackButton => _doc != null && _doc.rootVisualElement != null ? _doc.rootVisualElement.Q<Button>("Back") : null;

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
                // Promotion seals (core-loop rebuild, 2026-12-04) are drawn as the centre's gold seal at a diamond's size.
                var node = def == _apprenticeship ? BuildSeal(def) : def.isPromotion ? BuildSeal(def, BigSize) : BuildNode(def);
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
            // A dark card behind the header so the web can pan under it and stay readable (tree revamp, 2026-11-23).
            header.style.left = 0; header.style.top = 0;
            header.style.paddingLeft = 24; header.style.paddingRight = 28; header.style.paddingTop = 18; header.style.paddingBottom = 12;
            header.style.backgroundColor = new Color(0.05f, 0.04f, 0.07f, 0.9f);
            header.style.borderBottomRightRadius = 14;
            var title = new Label("THE NECROMANCER'S COUNTER");
            Style(title, 26, Paper, true);
            header.Add(title);
            // The job rank and the shift orders met toward the next promotion (Task 10).
            _rankLine = new Label { name = "RankLine", pickingMode = PickingMode.Ignore };
            Style(_rankLine, 16, Gold, false);
            header.Add(_rankLine);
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
            // No how-to line (owner's playtest, 2026-11-23): the controls explain themselves; a Back button top right
            // leaves, and so do E and Esc.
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

            // Back, top right (owner's playtest, 2026-11-23). E and Esc still leave too.
            // The HUD owns whether the shop is open (it reopens the tree while it thinks it is), so Back asks it to leave.
            var back = new Button(PressBack) { name = "Back", text = "Back" };
            back.AddToClassList("gs-btn");
            back.style.position = Position.Absolute;
            back.style.top = 18; back.style.right = 24;
            back.style.minWidth = 120;
            back.style.fontSize = 18;
            // Not a pan: the web's drag starts on a pointer-down that bubbles up to the root.
            back.RegisterCallback<PointerDownEvent>(e => e.StopPropagation());
            MenuStyle.UseMenuSounds(back);
            _root.Add(back);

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
            _root.schedule.Execute(Pulse).Every(33);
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

        /// <summary>"Apprentice · 2/3 orders toward Junior Gravedigger"; at the top rank just the title.</summary>
        static string RankText(Core.Orders.Promotions promo)
        {
            if (promo == null) return "";
            if (promo.Rank >= Core.Orders.Promotions.TopRank) return UpgradeTree.RankName(promo.Rank);
            int next = promo.Rank + 1;
            return Loc.Format("tree.rank", ("rank", UpgradeTree.RankName(promo.Rank)), ("marks", promo.Marks),
                ("need", Core.Orders.Promotions.MarksNeeded(next)), ("next", UpgradeTree.RankName(next)));
        }

        void Refresh()
        {
            var svc = S.Upgrades;
            if (_rankLine != null) _rankLine.text = RankText(S.Promotions);
            if (icons != null)
                for (int i = 0; i < PurseOrder.Length; i++)
                    _purseAmounts[i].text = NumberFormat.Short(S.Wallet.Get(PurseOrder[i]));
            else
                _purse.text = $"Power {NumberFormat.Short(S.Wallet.Get(Resource.Power))}";
            foreach (var pair in _nodes)
            {
                var def = pair.Key;
                var node = pair.Value;
                var state = UpgradeTree.StateOf(def, svc);
                _states[def] = state;
                node.style.display = state == NodeState.Hidden ? DisplayStyle.None : DisplayStyle.Flex;
                if (def == _apprenticeship) { StyleSeal(node, state); continue; }
                if (def.isPromotion) { StylePromotionSeal(node, state); continue; }
                StyleNode(def, node, state);
            }
            _lines.MarkDirtyRepaint();
            if (_hover != null) ShowTip(_hover);
        }

        // ---- Nodes (tree revamp, 2026-11-23): a disc (or a diamond for a big moment) in the area's colour, a white
        // silhouette icon from our own models (or a glyph drawn in code), a small badge for the kind of upgrade. No text
        // but the "?" of a node not yet known; everything else is in the popup.

        VisualElement BuildSeal(UpgradeDef def, float size = SealSize)
        {
            var seal = Circle(size, Gold, new Color(0.12f, 0.2f, 0.12f));
            seal.name = "Node_" + def.Id;
            seal.style.left = def.treePosition.x - size * 0.5f;
            seal.style.top = def.treePosition.y - size * 0.5f;
            // The centre names itself; a promotion seal shows its rank as gold pips, one per rank (nodes carry no text:
            // the rank's name is in the popup).
            if (def.isPromotion)
            {
                seal.Add(RankPips(def.rank));
                return seal;
            }
            var name = new Label(ApprenticeshipLabel) { name = "Name" };
            Style(name, 11, Gold, true);
            name.style.unityTextAlign = TextAnchor.MiddleCenter;
            name.style.whiteSpace = WhiteSpace.Normal;
            name.style.width = size - 10;
            seal.Add(name);
            return seal;
        }

        const float PipSize = 9f, PipGap = 3f;

        /// <summary>A row of <paramref name="rank"/> small gold discs (at most three a row, so rank 5 is three over two).</summary>
        static VisualElement RankPips(int rank)
        {
            var pips = new VisualElement { name = "Pips", pickingMode = PickingMode.Ignore };
            pips.style.flexDirection = FlexDirection.Row;
            pips.style.flexWrap = Wrap.Wrap;
            pips.style.justifyContent = Justify.Center;
            pips.style.width = 3 * (PipSize + 2 * PipGap);
            for (int i = 0; i < Mathf.Max(1, rank); i++)
            {
                var pip = new VisualElement { name = "Pip", pickingMode = PickingMode.Ignore };
                pip.style.width = PipSize; pip.style.height = PipSize;
                pip.style.marginLeft = PipGap; pip.style.marginRight = PipGap;
                pip.style.marginTop = PipGap; pip.style.marginBottom = PipGap;
                pip.style.backgroundColor = Gold;
                SetBorder(pip, 0, Gold, PipSize * 0.5f);
                pips.Add(pip);
            }
            return pips;
        }

        /// <summary>A promotion seal: green and bright when it can be taken, gold once taken, dim before that.</summary>
        void StylePromotionSeal(VisualElement node, NodeState state)
        {
            bool buy = state == NodeState.Affordable, owned = state == NodeState.Maxed;
            bool dim = state == NodeState.Locked || state == NodeState.Mystery || state == NodeState.TooExpensive;
            SetBorder(node, buy ? 5 : 3, dim ? new Color(Gold.r * 0.55f, Gold.g * 0.55f, Gold.b * 0.55f) : Gold, BigSize * 0.5f);
            node.style.backgroundColor = buy ? new Color(0.16f, 0.36f, 0.18f) : owned ? new Color(0.42f, 0.33f, 0.1f) : new Color(0.1f, 0.1f, 0.1f);
            var pipColour = dim ? new Color(Gold.r * 0.55f, Gold.g * 0.55f, Gold.b * 0.55f) : Gold;
            var pips = node.Q("Pips");
            if (pips != null) foreach (var pip in pips.Children()) pip.style.backgroundColor = pipColour;
        }

        void StyleSeal(VisualElement node, NodeState state)
        {
            // The seal: gold always, glowing green until bought.
            bool buy = state == NodeState.Affordable;
            SetBorder(node, buy ? 6 : 3, Gold, SealSize * 0.5f);
            node.style.backgroundColor = buy ? new Color(0.16f, 0.36f, 0.18f) : new Color(0.12f, 0.2f, 0.12f);
        }

        VisualElement BuildNode(UpgradeDef def)
        {
            float size = def.big ? BigSize : NodeSize;
            var node = new VisualElement { name = "Node_" + def.Id };
            node.style.position = Position.Absolute;
            node.style.width = size; node.style.height = size;
            node.style.left = def.treePosition.x - size * 0.5f;
            node.style.top = def.treePosition.y - size * 0.5f;
            node.style.alignItems = Align.Center;
            node.style.justifyContent = Justify.Center;

            var shape = new VisualElement { name = "Shape", pickingMode = PickingMode.Ignore };
            shape.style.position = Position.Absolute;
            if (def.big)
            {
                float side = size * DiamondSide;
                shape.style.width = side; shape.style.height = side;
                shape.style.left = (size - side) * 0.5f; shape.style.top = (size - side) * 0.5f;
                shape.style.rotate = new Rotate(45f);
            }
            else { shape.style.left = 0; shape.style.top = 0; shape.style.right = 0; shape.style.bottom = 0; }
            node.Add(shape);

            float iconSize = size * (def.big ? 0.62f : 0.7f);
            VisualElement icon;
            var tex = treeIcons != null ? treeIcons.Get(def.icon) : null;
            if (tex != null) icon = new Image { image = tex, scaleMode = ScaleMode.ScaleToFit };
            else icon = new TreeGlyph(def.icon);
            icon.name = "Icon";
            icon.pickingMode = PickingMode.Ignore;
            icon.style.width = iconSize; icon.style.height = iconSize;
            node.Add(icon);

            var badge = new TreeGlyph(null, def.badge) { name = "Badge" };
            badge.style.position = Position.Absolute;
            badge.style.width = BadgeSize; badge.style.height = BadgeSize;
            badge.style.right = def.big ? -2 : -4; badge.style.bottom = def.big ? -2 : -4;
            badge.style.backgroundColor = new Color(0.08f, 0.07f, 0.1f, 0.95f);
            SetBorder(badge, 1.5f, Dim, BadgeSize * 0.5f);
            badge.style.paddingLeft = 2; badge.style.paddingRight = 2; badge.style.paddingTop = 2; badge.style.paddingBottom = 2;
            node.Add(badge);

            var mystery = new Label("?") { name = "Mystery" };
            Style(mystery, 26, Dim, true);
            mystery.style.position = Position.Absolute;
            mystery.style.left = 0; mystery.style.right = 0; mystery.style.top = 0; mystery.style.bottom = 0;
            mystery.style.unityTextAlign = TextAnchor.MiddleCenter;
            node.Add(mystery);
            return node;
        }

        void StyleNode(UpgradeDef def, VisualElement node, NodeState state)
        {
            var colour = AreaColour(def.area);
            var shape = node.Q("Shape");
            var icon = node.Q("Icon");
            var badge = node.Q<TreeGlyph>("Badge");
            var mystery = node.Q("Mystery");
            float size = def.big ? BigSize * DiamondSide : NodeSize;
            float radius = def.big ? 7f : size * 0.5f;
            bool known = state != NodeState.Mystery;
            icon.style.display = known ? DisplayStyle.Flex : DisplayStyle.None;
            mystery.style.display = known ? DisplayStyle.None : DisplayStyle.Flex;
            NodeBadge shownBadge = state == NodeState.Locked || state == NodeState.FullGame ? TreeGlyph.Padlock : known ? def.badge : NodeBadge.None;
            badge.SetBadge(shownBadge);
            badge.style.display = shownBadge == NodeBadge.None ? DisplayStyle.None : DisplayStyle.Flex;
            Color fill, edge, ink;
            float width;
            switch (state)
            {
                case NodeState.Mystery:
                    fill = new Color(0.08f, 0.07f, 0.1f); edge = new Color(0.36f, 0.35f, 0.4f); ink = Dim; width = 2; break;
                case NodeState.Locked:
                case NodeState.FullGame:
                    fill = new Color(0.14f, 0.13f, 0.16f); edge = state == NodeState.FullGame ? FullGameEdge : new Color(0.38f, 0.37f, 0.42f);
                    ink = new Color(1f, 1f, 1f, 0.3f); width = 2; break;
                case NodeState.TooExpensive:
                    fill = new Color(0.1f, 0.09f, 0.13f); edge = colour * 0.85f; ink = new Color(1f, 1f, 1f, 0.5f); width = 3; break;
                case NodeState.Affordable:
                    fill = new Color(colour.r * 0.38f, colour.g * 0.38f, colour.b * 0.38f); edge = colour; ink = Color.white; width = 4; break;
                default: // owned
                    fill = colour; edge = Gold; ink = Color.white; width = 3; break;
            }
            edge.a = 1f;
            shape.style.backgroundColor = fill;
            SetBorder(shape, width, edge, radius);
            if (icon is Image img) img.tintColor = ink; else if (icon is TreeGlyph g) g.SetColour(ink);
            badge.SetColour(state == NodeState.Locked || state == NodeState.FullGame ? new Color(0.8f, 0.78f, 0.84f) : Color.white);
            SetBorder(badge, 1.5f, state == NodeState.Maxed ? Gold : edge, BadgeSize * 0.5f);
            if (state != NodeState.Affordable) { shape.style.scale = new Scale(Vector2.one); icon.style.scale = new Scale(Vector2.one); }
        }

        /// <summary>
        /// Affordable nodes breathe a little (scale), so what you can buy now catches the eye. No allocation. Only the
        /// shape and icon inside (children 0 and 1) scale, never the picked node, so its hover area stays still (a pointer
        /// on the rim would otherwise enter and leave every pulse, replaying the hover sound; review fix).
        /// </summary>
        void Pulse()
        {
            if (!IsOpen) return;
            float k = 1f + 0.06f * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 3.2f));
            var sc = new Scale(new Vector2(k, k));
            foreach (var pair in _nodes)
                if (pair.Key != _apprenticeship && !pair.Key.isPromotion && _states.TryGetValue(pair.Key, out var st) && st == NodeState.Affordable)
                { pair.Value.ElementAt(0).style.scale = sc; pair.Value.ElementAt(1).style.scale = sc; }
        }

        /// <summary>
        /// The areas' colours (spec 2026-11-23): Minions purple, Night blue, Portal green, Graveyard brown, the Wilds moss,
        /// Tools steel. The powers web (2026-12-04): Mana deep blue-violet, the Grasp pale green, Raise Dead purple (the old
        /// Minions colour), Spectral ghost teal, Production the old Wilds moss, the promotion seals gold.
        /// </summary>
        public static Color AreaColour(TreeArea a) => a switch
        {
            TreeArea.Mana => new Color32(0x6A, 0x55, 0xE0, 0xFF),
            TreeArea.Grasp => new Color32(0xA6, 0xE3, 0x9C, 0xFF),
            TreeArea.RaiseDead => new Color32(0xA0, 0x6E, 0xE1, 0xFF),
            TreeArea.Spectral => new Color32(0x5C, 0xD6, 0xC8, 0xFF),
            TreeArea.Production => new Color32(0x78, 0xAF, 0x3C, 0xFF),
            TreeArea.Promotion => Gold,
            TreeArea.Land => new Color32(0x8F, 0x7A, 0x42, 0xFF), // earthy moss-brown, apart from Production moss and the Graveyard orange
            TreeArea.Minions => new Color32(0xA0, 0x6E, 0xE1, 0xFF),
            TreeArea.Night => new Color32(0x50, 0x7D, 0xE1, 0xFF),
            TreeArea.Portal => new Color32(0x3C, 0xC3, 0x73, 0xFF),
            TreeArea.Graveyard => new Color32(0xCD, 0x8C, 0x4B, 0xFF),
            TreeArea.Wilds => new Color32(0x78, 0xAF, 0x3C, 0xFF),
            TreeArea.Tools => new Color32(0x8C, 0xA0, 0xBE, 0xFF),
            _ => Gold,
        };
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
            // A family's nodes share a name (tree revamp, 2026-11-23): say how many of it are owned.
            if (!string.IsNullOrEmpty(def.family))
            {
                var (owned, total) = UpgradeTree.FamilyCount(def, svc, S.Config.upgrades);
                _tipBody.text = $"{owned} of {total} owned. {UpgradeTree.Shown(def.description)}";
            }
            else _tipBody.text = UpgradeTree.Shown(def.description);
            if (def.costsEverythingHeld)
            {
                if (state == NodeState.Maxed) { SetCost("Owned", null, null); return; }
                if (state != NodeState.Affordable) { SetCost("Gary sells this one at the end of your onboarding.", null, null); return; }
                // It costs exactly what you hold (whatever Night 0 paid): you end on zero of everything. Only Power is shown.
                var price = svc.PriceOf(def);
                SetCost(icons != null ? "Click to buy: everything you hold" :
                    $"Click to buy: everything you hold ({NumberFormat.Short(price.power)} Power)", null, null);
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
        static string Title(UpgradeDef def, int level) => UpgradeTree.Shown(
            def.levelNames != null && def.levelNames.Length > 0
                ? def.NameForLevel(level < def.maxLevel ? level + 1 : level)
                : def.displayName);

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
                var svc = S.Upgrades;
                foreach (var pair in _view._states)
                {
                    var def = pair.Key;
                    if (pair.Value == NodeState.Hidden || def == _view._apprenticeship) continue;
                    if (def.links != null && def.links.Length > 0)
                    {
                        // The web (tree revamp, 2026-11-23): each link once, in the area's colour, lit when either end
                        // is owned; a link to the centre always (lit once the centre is owned).
                        foreach (var l in def.links)
                        {
                            if (l == null) continue;
                            bool toCentre = l.links == null || l.links.Length == 0;
                            if (!toCentre)
                            {
                                // Drawn once: by the shown end of a "?" link, else by the end with the smaller id.
                                if (!_view._states.TryGetValue(l, out var ls) || ls == NodeState.Hidden) continue;
                                if (pair.Value == NodeState.Mystery) continue;
                                if (ls != NodeState.Mystery && string.CompareOrdinal(def.Id, l.Id) > 0) continue;
                            }
                            bool lit = svc.LevelOf(def) > 0 || svc.LevelOf(l) > 0;
                            WebLine(p, l.treePosition, def.treePosition, lit, def.area);
                        }
                        continue;
                    }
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

            static void WebLine(Painter2D p, Vector2 from, Vector2 to, bool lit, TreeArea area)
            {
                var c = AreaColour(area);
                p.strokeColor = lit ? new Color(c.r, c.g, c.b, 0.9f) : new Color(c.r * 0.45f, c.g * 0.45f, c.b * 0.45f, 0.55f);
                p.BeginPath();
                p.MoveTo(from);
                p.LineTo(to);
                p.Stroke();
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
