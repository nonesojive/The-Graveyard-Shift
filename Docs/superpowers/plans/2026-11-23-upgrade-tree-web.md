# Upgrade Tree Web Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Turn the upgrade tree into a Can 'Em All-style web: grid layout, any-neighbour unlocking with a few hard
requirements, six coloured areas, icon nodes (own-model silhouettes + code-drawn badges), no text on the tree.

**Architecture:** `UpgradeDef` gains `links` (stored on both ends), `area`, `family`, `icon`, `badge`, `big`.
`UpgradeService.Check` applies the rule (all hard prerequisites + any owned link). A plain-C# `TreeWebLayout` places
nodes on a grid and makes the links; `GreyboxSetup.CreateDefaultContent` feeds it and writes the results into the
assets. An editor `TreeIcons` renders white silhouettes into a `TreeIconSet`; `UpgradeTreeView` draws discs/diamonds,
icons, badges and states, with all text in the popup.

**Tech Stack:** Unity 6000.3.8f1, UI Toolkit (code-built), NUnit EditMode/PlayMode tests, batch-mode Unity.

**Spec:** `Docs/superpowers/specs/2026-11-23-upgrade-tree-web-design.md`

## Global Constraints

- Every upgrade level is its own single-buy node (`maxLevel` 1). No new `StatId`s.
- Content changes go in `GreyboxSetup.CreateDefaultContent` (it rewrites the upgrade assets); never hand-edit assets.
- Node ids (asset names) unchanged, so saves load.
- Art CC0 or own work only: icons come from the project's own prefabs; badges/glyphs are drawn in code.
- Keep `GameAudio.Play` calls in `UpgradeTreeView` (TreeOpen, TreeClose, Buy, CantAfford, NodeHover).
- Your Apprenticeship stays the centre (0,0) and the onboarding's lesson (`UpgradeService.OnlyBuyable`).
- Balance: feel first (owner, 2026-11-23). Flow checks stay strict; the 2 h floor may be loosened a little, openly.
- Unity runs: one Unity process for this project at a time, batch only, never `-nographics`, `UNITY_MCP_DISABLE_BATCH=1`,
  and take the shared lock `%USERPROFILE%\AppData\Local\Claude-Data\claude_pzs8sxrjxfjjc\side-session-notes\local_d441a38b-9347-4f43-abcb-add270c35342\unity.lock`
  (absent + no Unity.exe for this project → write it, run, delete it in `finally`; pattern in `Marketing/tools/run_capture.ps1`).
  A helper `run_unity.ps1` in the session scratchpad wraps this for `-executeMethod` and `-runTests` runs.
- Don't touch or revert the main session's uncommitted sound work (GameAudio, SoundBank, UpgradeTreeView sound calls).
- Commit only when the owner asks. Never commit ProjectSettings.asset, Assets/_Recovery*, results/, playtest PNGs or
  Assets/_Game/Audio (except CC0/).

## Review Focus

1. **An old save** owning e.g. Bone Appetit III but not II: the tree must show it owned and open its neighbours, not
   crash or relock it. (Task 1 test: `Owned_NodeOpensNeighbours_WhateverItsFamilyOrder`.)
2. **A run that skipped the onboarding** (Your Apprenticeship owned from the start): every area root is open on night 1.
   (Task 3 test: `CentreOwned_OpensEveryAreaRoot`.)
3. **The onboarding shop** (`OnlyBuyable` set): every node but Your Apprenticeship stays locked under the new rule.
   (Task 1 test: `OnlyBuyable_StillLocksEverythingElse`.)
4. **A node with a hard requirement met but no owned link**, and the reverse: must not be buyable in either case.
   (Task 1 tests.)
5. **Hover on a "?" or hidden neighbour** in the popup, and zoomed far out: no names leak, the popup stays on screen.
   (Task 5 test: `MysteryPopup_ShowsNoName`.)

---

### Task 1: The rule — links, area, family on UpgradeDef; any-link unlocking

**Files:**
- Modify: `Assets/_Game/Scripts/Data/UpgradeDef.cs`
- Modify: `Assets/_Game/Scripts/Gameplay/Progression/UpgradeService.cs` (`Check`)
- Modify: `Assets/_Game/Scripts/Gameplay/Progression/UpgradeTree.cs` (`StateOf`, `Requirement`, new `FamilyCount`)
- Test: `Assets/_Game/Tests/EditMode/UpgradeWebTests.cs` (new)

**Interfaces:**
- Produces on `UpgradeDef`: `public UpgradeDef[] links` (neighbours, written on both ends);
  `public TreeArea area` (new enum in UpgradeDef.cs: `Centre, Minions, Night, Portal, Graveyard, Wilds, Tools`);
  `public string family` (e.g. "Bone Appetit"; empty = the node's own name); `public bool big` (diamond);
  `public string icon` (icon key); `public NodeBadge badge` (new enum: `None, Speed, Swing, Plus, Percent, Reach, Time`).
- Produces: `UpgradeService.Check(def)` returns `Locked` unless every prerequisite is owned AND (`links` is empty OR any
  linked node has level ≥ 1). A node with empty `links` and no prerequisites (only Your Apprenticeship) is open.
- Produces: `UpgradeTree.StateOf` — open → Affordable/TooExpensive/Maxed/FullGame as today; any link owned but a hard
  requirement missing → `Locked`; else any link visible (state ≥ Locked, not FullGame) → `Mystery`; else `Hidden`.
  Recurse through `links` only (not prerequisites), with the existing `visiting` guard.
- Produces: `UpgradeTree.Requirement(def, svc)` lists missing hard requirements; for the yard pair it returns
  "Needs the yard full: More Plots II and Deeper Records I" when both More Plots II and Deeper Records I are among them
  (match by asset name `Upgrade_MorePlots_2`, `Upgrade_NewGraveTypes`).
- Produces: `UpgradeTree.FamilyCount(def, svc, IEnumerable<UpgradeDef> all) -> (int owned, int total)` over nodes
  sharing `def.family` (non-empty).

- [ ] **Step 1: Write the failing tests** in `UpgradeWebTests` using in-memory `UpgradeDef`s (ScriptableObject.CreateInstance) and a real `UpgradeService` with a funded `Wallet`:
  - `LinkedToOwned_IsBuyable` (A owned, B links A, no prereqs → `Check(B) == Ok`)
  - `NoOwnedLink_IsLocked` (B links unowned A → `Locked`)
  - `HardMissing_EvenWithOwnedLink_IsLocked` and `StateOf == NodeState.Locked`
  - `HardMet_NoOwnedLink_IsLocked`
  - `LinksWorkBothWays` (links written on both ends; owning either opens the other)
  - `Owned_NodeOpensNeighbours_WhateverItsFamilyOrder` (family "X", nodes X1..X3 linked in a line, only X3 owned via `SetLevel` → X2 buyable, X1 Mystery)
  - `OnlyBuyable_StillLocksEverythingElse`
  - `MysteryAndHidden` (C two links past an owned node → Hidden; one link past a visible node → Mystery)
  - `YardRequirement_ReadsAsTheYardFull`
  - `FamilyCount_CountsOwnedInFamily` ((1, 3) after owning one of three)
- [ ] **Step 2: Run** `run_unity.ps1 -Tests EditMode -Filter UpgradeWebTests` → FAIL (fields missing).
- [ ] **Step 3: Implement** the fields, `Check`, `StateOf`, `Requirement`, `FamilyCount` as above. Update the
  `treePosition` tooltip ("links come from `links`").
- [ ] **Step 4: Run** `UpgradeWebTests` → PASS.

### Task 2: TreeWebLayout — grid placement and links (plain C#)

**Files:**
- Create: `Assets/_Game/Scripts/Core/Progression/TreeWebLayout.cs` (namespace `GraveyardShift.Core.Progression`, no Unity types beyond none — use `(int x, int y)` tuples)
- Test: `Assets/_Game/Tests/EditMode/TreeWebLayoutTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  public sealed class WebNode { public string Id; public int Area; public string Family; public double Order;
      public string[] Hard; public string Gate; /* a node in another area to start next to (the Wilds' Hatchet) */ }
  public sealed class WebResult { public Dictionary<string,(int x,int y)> Cells; public List<(string a,string b)> Links; }
  public static class TreeWebLayout {
      public static WebResult Build(string centreId, IReadOnlyList<WebNode> nodes, int[] areaOrderClockwiseFromNorth,
                                    IReadOnlyDictionary<int,int> minRing, double linkShare = 0.34, double diagShare = 0.22, int seed = 1);
  }
  ```
- Algorithm: port `tree_web.py` (session scratchpad; copy it next to the plan as reference if the scratchpad is gone,
  it is described here). Sectors sized by node count, clockwise from north, Minions centred on north. Per area, place
  nodes in `Order` with hard requirements inside the area first; each node takes the free sector cell adjacent to an
  occupied one (or ring `minRing` start; a node with a `Gate` placed in another area starts next to the gate) minimising
  `dist(centre) + w·dist(family anchor) − 0.25·(alignment with sector mid-axis)`, `w` 1.6 (3.0 Graveyard, 2.6 Wilds),
  ring 1 kept empty. Links: spanning tree (each node to an earlier same-area neighbour, preferring a hard requirement,
  then same family, then straight, then earliest; area roots to the centre, or to the gate for gated areas), then
  extras: straight neighbour pairs at `linkShare`, diagonal at `diagShare`, chosen by a stable hash of the two ids with
  `seed`; never two crossing diagonals.

- [ ] **Step 1: Failing tests** in `TreeWebLayoutTests` on a synthetic 60-node, 6-area input and on a 192-node input built
  from the spec's family list (a static helper in the test):
  - `NoTwoNodesShareACell`
  - `EveryLinkIsBetweenNeighbours` (Chebyshev 1; a link to the centre ≤ 2 with the middle cell empty)
  - `NoCrossingDiagonals`
  - `Ring1StaysEmpty`
  - `EveryNodeReachable_UnderAnyLinkPlusHard` (greedy buy from the centre owns all)
  - `SameInputSameOutput`
  - `GatedArea_StartsNextToItsGate`
- [ ] **Step 2: Run** → FAIL. **Step 3: Implement.** **Step 4: Run** → PASS.

### Task 3: Content — areas, families, hard requirements, layout, icons keys

**Files:**
- Modify: `Assets/_Game/Editor/GreyboxSetup.cs` (`CreateDefaultContent`, `Chain`, `DistrictBranch`, remove `Column`/`PlaceChain`/`Place` use)
- Modify tests that pin old prerequisites/positions: `ProgressionTests`, `ApprenticeshipTests`, `StaminaTests`,
  `OvertimeTests`, `SmelterBranchTests`, `UpgradeNodeTests`, `DistrictProgressTests`, `BalanceTests` (demo test), any
  other EditMode failure the run shows
- Test: `Assets/_Game/Tests/EditMode/UpgradeContentTests.cs` (new)

**Interfaces:**
- Consumes: Task 1 fields, Task 2 `TreeWebLayout.Build`.
- `Chain(...)` no longer adds `Requires(prev)`; it sets `family = display` and `displayName = display` (no numeral)
  for numbered chains; named chains (tools) keep their level names as `displayName` and get `family` empty.
- Hard requirements exactly as the spec's list (tool tiers chained; boosts → hub; Long/Firm → Grasp; every Open →
  More Plots II + Deeper Records I (+ Hatchet for Deadwood Thicket, + Old Pick for the Open Quarry); Hollow Grove →
  Deadwood, Lantern Orchard → Hollow Grove, Old Mine → Quarry, Collapsed Vault → Old Mine; plots/Older Dead → their
  Open; Logger I → Deadwood open; Miner I → Quarry open; Build the Smelter → Quarry open; smelter nodes → Build the Smelter).
  Overtime Pay and Stoker lose their old requirements (spec).
- Areas per the spec's table; `big` per the spec's diamond list; `icon`/`badge` keys per the spec's mapping table
  (keys are prefab names without `PF_`, or `glyph:moon|wind|boot|sack`).
- Layout: `TreeWebLayout.Build` with area order `Minions, Night, Portal, Graveyard, Wilds, Tools`, `minRing` Wilds 3,
  Wilds gate = Hatchet; `Order` = price × (Power 1, Metal 8, Wood 8; Logger/Miner families ×4) with districts after the
  yard (as in `tree_web.py`). `treePosition = cell * CellSize` with `public const float CellSize = 92f`.
  Write `links` on both ends.
- District nodes: `DistrictBranch` keeps ids, prices and effects, drops map-shaped placement.

- [ ] **Step 1: Failing tests** `UpgradeContentTests` (load `GameConfig` from `Assets/_Game/Data/GameConfig.asset`):
  - `Has192Nodes_AllSingleBuy`
  - `CentreOwned_OpensEveryAreaRoot` (fresh service, Apprenticeship level 1 → at least one open node per area other than Wilds)
  - `EveryDistrictNeedsTheYardFull` and `DeadwoodNeedsHatchet_QuarryNeedsOldPick`
  - `ToolTiersInOrder` (Iron Shovel needs Wooden Shovel, etc.)
  - `NoNumeralsOnFamilyNodes` (`displayName` has no " II"/" IV" suffix where `family` is set)
  - `EveryNodeHasAnIconKeyAndArea`
  - `LinksAreSymmetric`
- [ ] **Step 2:** run `-executeMethod GraveyardShift.EditorTools.GreyboxSetup.CreateDefaultContent` (check the menu
  method's exact name first) then `UpgradeContentTests` → FAIL before the change.
- [ ] **Step 3: Implement**, re-run content creation, then run **all EditMode tests**. Fix tests pinning the old
  graph to the new rules; mark demo-slice tests `[Ignore("demo slice re-decided after the tree revamp (owner, 2026-11-23)")]`.
- [ ] **Step 4:** all EditMode green except the ignored demo tests.

### Task 4: Icons — silhouettes from our own models

**Files:**
- Create: `Assets/_Game/Editor/TreeIcons.cs` (menu `Graveyard Shift/Art/Render Tree Icons`; called from the scene build next to `ResourceIcons.Render()`)
- Create: `Assets/_Game/Scripts/UI/TreeIconSet.cs` (ScriptableObject: `[Serializable] struct Entry { string key; Texture2D texture; }`, `Entry[] entries`, `Texture2D Get(string key)`)
- Output: `Assets/_Game/Art/Textures/UI/TreeIcons/T_TreeIcon_<key>.png`, `Assets/_Game/Data/UI/TreeIcons.asset`
- Test: `Assets/_Game/Tests/EditMode/TreeIconTests.cs`

**Interfaces:**
- Produces: `TreeIconSet.Get(string key) -> Texture2D` (null if missing).
- Rendering: as `ResourceIcons` (preview scene, offscreen camera, 4× supersample to 128 px, transparent), but every
  renderer drawn with one unlit pure-white material (silhouette) and framed by its bounds, three-quarter view tuned per
  key where needed. Skeleton+tool icons: the skeleton prefab with the tool prefab parented in its hand. Glyph keys
  (`glyph:*`) are not rendered here (Task 5 draws them).
- [ ] **Step 1: Failing test** `TreeIconTests.EveryNodeIconKey_HasATexture` (every non-glyph `icon` in GameConfig has a
  texture in `TreeIcons.asset`) and `IconsAreWhiteSilhouettes` (every opaque pixel has r,g,b ≥ 0.95).
- [ ] **Step 2: Run** → FAIL. **Step 3: Implement**, run the menu method in batch. **Step 4: Run** → PASS.
- [ ] **Step 5:** look at a contact sheet of all icons (write `Review/tree_web/icons_sheet.png` from the editor tool);
  swap any unreadable model for a better prefab or a glyph.

### Task 5: The view — nodes, icons, badges, states, lines, popup

**Files:**
- Modify: `Assets/_Game/Scripts/UI/UpgradeTreeView.cs`
- Create: `Assets/_Game/Scripts/UI/TreeGlyphs.cs` (Painter2D drawing for badges and `glyph:*` icons)
- Modify: `Assets/_Game/Editor/GreyboxSetup.cs` (wire `TreeIconSet` into the view's serialized field in the scene build)
- Test: extend the existing PlayMode tree tests (find them: grep `UpgradeTreeView` in `Tests/PlayMode`), add `UpgradeTreeWebViewTests`

**Interfaces:**
- Consumes: Task 1 fields/`StateOf`/`Requirement`/`FamilyCount`; Task 4 `TreeIconSet.Get`.
- Node element named `"Node_" + id` (tests rely on it). Size 60 px (diamond: 64 px rotated square), seal unchanged.
  Area colours: Minions #A06EE1, Night #507DE1, Portal #3CC373, Graveyard #CD8C4B, Wilds #78AF3C, Tools #8CA0BE.
- States (spec): owned = full area colour + gold rim; affordable = area-colour ring + bright icon + slow pulse
  (scale/alpha, no allocation per frame); too expensive = dark disc, ring, icon 50%; locked = grey disc, dim icon,
  padlock badge; mystery = dark disc with "?" (the only text on the tree); hidden = not shown.
- Lines from `links` only (draw each pair once), area colour, lit when either end is owned; seal-to-root lines lit once
  Your Apprenticeship is owned.
- No `Name`/`Pips` labels on nodes. Popup: title = `displayName`; "n of N owned" line when `family` is set; description;
  cost row as today; `Requirement` text when Locked; mystery text unchanged and no name.
- Keep all `GameAudio.Play` calls; keep pan (drag), zoom (wheel, `MinZoom`/`MaxZoom` re-tuned so the full web fits at min).
- [ ] **Step 1: Failing PlayMode tests** `UpgradeTreeWebViewTests`:
  - `NodesHaveNoTextLabels` (no `Label` under any `Node_*` except the "?" on Mystery nodes and the seal's)
  - `NodeShowsItsIcon` (an `Image` with the `TreeIconSet` texture, or a glyph element)
  - `MysteryPopup_ShowsNoName`
  - `Popup_ShowsFamilyCount_AndNeeds`
  - `BuyingOpensNeighbours` (click an affordable node → a linked hidden/mystery node becomes Affordable/TooExpensive)
  - `SoundsStillPlay` (existing sound test if any; else assert `GameAudio` was asked for Buy)
- [ ] **Step 2: Run** (PlayMode, filter `UpgradeTreeWebViewTests`) → FAIL. **Step 3: Implement.** **Step 4:** PASS, then
  run the whole PlayMode tree/onboarding set (`OnboardingSceneTests`, `ApprenticeshipTests`, `HudPolishTests`,
  `ResourceIconTests`, `SaveSceneTests`) and fix fallout.

### Task 6: Balance for feel

**Files:**
- Modify: `Assets/_Game/Editor/GreyboxSetup.cs` (prices only)
- Possibly modify: `Assets/_Game/Tests/EditMode/BalanceTests.cs` (only the 2 h floor, only if needed, with a comment quoting the owner)

- [ ] **Step 1:** run `ProgressionSimMenu.BatchTune` (and the long run with `-simVerbose`) on the new tree; read
  `Docs/progression_sim.txt` / `progression_long.txt`: what is bought each day, when the first district opens, dead nights.
- [ ] **Step 2:** re-price for feel: something to buy most days, districts the day or two after the yard is full, no
  day after night 3 over 8 nodes, no 3 nights without a buy. Re-run until the flow tests pass.
- [ ] **Step 3:** run `BalanceTests`. If only the 2 h floor fails and the feel is right, loosen that bound by the
  smallest step and note the owner's words beside it; report it in the summary.

### Task 7: Screenshots for the owner, docs

**Files:**
- Create: `Assets/_Game/Tests/PlayMode/TreeWebShotTests.cs` (`[Explicit]`, renders the tree panel like `ReportShotTests`)
- Modify: `CLAUDE.md` (the upgrade-tree section and the tree bits of the demo/district sections that no longer hold)

- [ ] **Step 1:** shots into `Review/tree_web/`: `fresh_1280x720` (just after onboarding), `mid_1280x720` (about
  night 8 from the sim's purchases), `all_owned_2560x1440`, `states_closeup` (one node in each state + every badge),
  `popup_family` and `popup_locked`.
- [ ] **Step 2:** look at every shot; fix anything unreadable; re-shoot.
- [ ] **Step 3:** rewrite the CLAUDE.md upgrade-tree section for the web (rule, areas, layout generator, icons, popup,
  demo pending).
- [ ] **Step 4:** run all EditMode tests and the PlayMode sets from Task 5; send the shots to the owner. No commit until
  the owner asks.
