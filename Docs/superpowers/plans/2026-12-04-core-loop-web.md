# Core loop web (piece 1) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Replace the jam game's three-currency economy and its 216 upgrade nodes with Power-only nodes, shift orders,
promotions gating rings of the web, and nodes for every power lever. Positions and links live in a layout asset that
hand placement can pin later.

**Architecture:** The rules are plain C# in `Core/Orders` (materials, the order, the roller, the promotion ladder), all
EditMode-tested. `UpgradeService` gains a rank gate and promotion seals. `TreeWebLayout` gains rank rings and pinned
cells. New content is built by a new `Editor/CoreLoopContent.cs` that replaces the upgrade half of
`GreyboxSetup.CreateDefaultContent`. The portal routes materials to the order instead of the wallet. The powers
themselves (piece 2) read the new stats later; this plan only adds and writes them.

**Tech Stack:** Unity 6000.3.8f1, C#, NUnit (EditMode / PlayMode), UI Toolkit (tree), IMGUI (HUD).

**Spec:** `Docs/superpowers/specs/2026-12-04-core-loop-web-design.md` (read it first; this plan argues from it).

## Global Constraints

- Branch `core-loop` from `main`. Pieces 1 and 2 merge together; this plan is piece 1.
- **Commit only when the owner asks.** Never commit `ProjectSettings/ProjectSettings.asset`, playtest PNGs or Ovani
  audio. Commit messages go in a BOM-free file, `git commit -F <file>`. Each "Checkpoint" step below means: stage the
  listed files; commit only if the owner has said to.
- Unity in batch only, with `UNITY_MCP_DISABLE_BATCH=1`, never `-nographics`; check no editor has the project open.
  EditMode: `Unity.exe -batchmode -projectPath "<game>" -runTests -testPlatform EditMode -testFilter <Name> -testResults <file.xml>`
  (no `-quit`). PlayMode: the same with `-testPlatform PlayMode`.
- `StatId` is append-only (the last is `CarpenterWorkSpeed = 76`). `TreeArea`, `PurchaseCheck`, `NodeState` and
  `Resource` are append-only too (serialized by index).
- Every player-facing string goes in `Assets/StreamingAssets/Localization/en.csv` under a dotted key with a context
  note, then rerun `LocalizationTools.BuildPseudo` (`-executeMethod GraveyardShift.EditorTools.LocalizationTools.BuildPseudo -quit`).
  Code holds keys only. Per-frame callers cache the string and rebuild when `Loc.Generation` moves.
- Never call `UnityEngine.Random` in gameplay; orders roll on `GameSession.NightRng.Events`.
- Every node is single-buy (`maxLevel` 1). Every price is Power. Your Apprenticeship stays the centre (`costsEverythingHeld`).
- Never rewrite a `.cs` file with PowerShell 5.1 `Get-Content -Raw` (it garbles box lines and dashes).
- No districts or yard-land nodes in the web (More Plots, Deeper Records, Older Dead, every "Open X"). While testing by
  hand, F4/F5 open districts.

## Review Focus

1. **An order the build can't fill:** a pool entry for a material no station in the build makes (planks, charcoal,
   nails) must never be rolled. Test `OrderRoller_NeverRollsAMaterialTheBuildCantMake` (Task 2).
2. **Higher-for-lower over-counting:** one ingot delivered to an order with both an Ingot line and a Metal line fills
   one line only, the most specific (Ingot) first. Test `Deliver_FillsTheMostSpecificLineFirst` (Task 1).
3. **A save from before the rebuild:** Continue must not load it or throw. Test
   `SaveStore_RejectsAVersion1Save` (Task 7).
4. **Buying a seal twice / out of order:** the rank-2 seal is Locked while rank is 0, even with 6 marks. Test
   `SealForRank2_LockedAtRank0_EvenWithMarks` (Task 3).
5. **A pinned node whose id left the content:** reported, and dropped from the layout written to the nodes, not
   silently drawn. Test `Layout_OrphanPinnedEntry_IsReportedAndNotApplied` (Task 5).

---

### Task 1: Materials and the shift order (plain C#)

**Files:**
- Create: `Assets/_Game/Scripts/Core/Orders/Material.cs`, `Assets/_Game/Scripts/Core/Orders/ShiftOrder.cs`
- Test: `Assets/_Game/Tests/EditMode/ShiftOrderTests.cs`

**Interfaces:**
- Produces:
  - `enum Material { None = 0, Wood = 1, Metal = 2, Ore = 3, Ingot = 4, Planks = 5, Charcoal = 6, Nails = 7, Coffin = 8 }`
  - `static class Materials { static bool CountsFor(Material item, Material line, out double unitsPerItem); static Material[] StandsInOrder(Material item); }`.
    `StandsInOrder` returns the item itself, then what it was made from, nearest first:
    Ingot → [Ingot, Metal]; Nails → [Nails, Ingot, Metal]; Planks → [Planks, Wood]; Charcoal → [Charcoal, Wood];
    Wood, Metal, Ore → [itself]; Coffin → [Coffin] (spec: coffins never stand in).
    Units are 1 per step for now (`Materials.StepUnits = 1`; piece 3 replaces this with recipe amounts).
  - `sealed class ShiftOrder { OrderLine[] Lines; double Bonus; int Rank; double Deliver(Material item, double units); bool Met; double Over; double Payout(); }`,
    `struct OrderLine { Material material; double wanted; double delivered; }`.
    `Deliver` fills lines along `StandsInOrder(item)` (first line still short takes the units, converted). Anything left
    after every line is full counts as `Over` (in the item's own units). It returns the units credited to lines.
  - `Payout()` = 0 if not `Met`; else `Bonus + Bonus * 0.5 * (1 - Math.Exp(-Over / TotalWanted))` (spec: over-delivery
    with diminishing returns; asymptote +50%).
  - `ShiftOrder.StillNeeds(Material item)`: true while a line in `StandsInOrder(item)` is short.

- [ ] **Step 1: Write the failing tests** in `ShiftOrderTests`:
  - `Deliver_RawWood_FillsTheWoodLine`: order Wood 30; `Deliver(Wood, 12)` → line delivered 12, `Met` false.
  - `Deliver_IngotFillsAMetalLine`: order Metal 10; `Deliver(Ingot, 3)` → Metal delivered 3.
  - `Deliver_NailsFillAnIngotLine_ThenMetal`: order Ingot 2, Metal 5; `Deliver(Nails, 4)` → Ingot 2, Metal 2.
  - `Deliver_FillsTheMostSpecificLineFirst`: order Ingot 1, Metal 1; `Deliver(Ingot, 1)` → Ingot 1, Metal 0.
  - `Deliver_CoffinsNeverStandIn`: order Planks 4; `Deliver(Coffin, 1)` → Planks 0, `Over` 1.
  - `Deliver_PastTheOrder_IsOver`: order Wood 10; `Deliver(Wood, 16)` → `Met`, `Over` 6.
  - `Payout_Missed_IsZero`, `Payout_MetExactly_IsTheBonus` (Bonus 100 → 100), `Payout_OverDelivery_Diminishes`
    (Wood 10, Bonus 100: Over 10 → 100 + 50·(1−e⁻¹) ≈ 131.6, Over 1000 → < 150).
- [ ] **Step 2: Run** `-testFilter ShiftOrderTests`. Expected: FAIL (types missing).
- [ ] **Step 3: Implement** `Material.cs` and `ShiftOrder.cs` (namespace `GraveyardShift.Core.Orders`) to the
  interfaces above.
- [ ] **Step 4: Run** `-testFilter ShiftOrderTests`. Expected: PASS.
- [ ] **Step 5: Checkpoint** (the three files and their `.meta`).

### Task 2: The order roller and the promotion ladder (plain C#)

**Files:**
- Create: `Assets/_Game/Scripts/Core/Orders/OrderRoller.cs`, `Assets/_Game/Scripts/Core/Orders/Promotions.cs`
- Test: `Assets/_Game/Tests/EditMode/OrderRollerTests.cs`, `Assets/_Game/Tests/EditMode/PromotionTests.cs`

**Interfaces:**
- Consumes: Task 1's `ShiftOrder`, `Material`; `Core.Rng.RngStream` (`Range(int,int)`, `NextDouble()`).
- Produces:
  - `sealed class OrderPool { int Rank; double Bonus; (Material m, int min, int max)[] Entries; int LinesMin, LinesMax; }`
  - `static class OrderRoller { static readonly OrderPool[] Default; static ShiftOrder Roll(int rank, RngStream rng, IReadOnlyCollection<Material> buildable, OrderPool[] pools = null); }`.
    Picks a line count in `[LinesMin, LinesMax]` and that many distinct entries, filtered to `buildable`, each amount in
    `[min, max]`. If the filter leaves nothing, it falls back to the highest lower rank's pool that has something.
  - `OrderRoller.Default`, the first cut (tuning later):

    | Rank | Bonus | Lines | Entries |
    |---|---|---|---|
    | 0 | 40 | 1-2 | Wood 12-20, Metal 4-8 |
    | 1 | 120 | 1-2 | Wood 25-40, Metal 10-16 |
    | 2 | 300 | 2 | Wood 30-50, Metal 14-22, Ingot 4-8, Planks 6-10 |
    | 3 | 700 | 2 | Ingot 8-14, Planks 12-20, Charcoal 10-16, Nails 6-10 |
    | 4 | 1500 | 2 | Nails 12-20, Ingot 12-20, Coffin 4-8 |
    | 5 | 3000 | 2-3 | Coffin 10-20, Nails 20-30, Ingot 20-30 |

  - `static class Materials` gains `static readonly Material[] BuildableToday = { Wood, Metal, Ore, Ingot, Coffin }` (the
    stations that exist now; piece 3 adds to it).
  - `sealed class Promotions { const int TopRank = 5; static int MarksNeeded(int nextRank) => 3; int Rank; int Marks; bool CanPromoteTo(int rank) => rank == Rank + 1 && Marks >= MarksNeeded(rank); void AddMark(); void Promote(); void Restore(int rank, int marks); }`.
    `Promote()` sets `Rank += 1`, `Marks = 0`; it throws if `!CanPromoteTo(Rank + 1)`.

- [ ] **Step 1: Write the failing tests:**
  - `OrderRoller_SameSeed_SameOrder` (two `RngStream(42)` give equal lines).
  - `OrderRoller_NeverRollsAMaterialTheBuildCantMake` (rank 3, buildable `BuildableToday`, 200 seeds: no Planks,
    Charcoal or Nails line).
  - `OrderRoller_AmountsWithinThePool` (rank 0, 200 seeds: Wood 12-20, Metal 4-8, 1-2 lines, Bonus 40).
  - `Promotions_ThreeMarks_OpenRank1`, `Promotions_PromoteResetsMarks`,
    `Promotions_CanPromoteToOnlyTheNextRank` (Rank 0, 6 marks: `CanPromoteTo(2)` false),
    `Promotions_PromoteWithoutMarks_Throws`.
- [ ] **Step 2: Run** `-testFilter "OrderRollerTests|PromotionTests"`. Expected: FAIL.
- [ ] **Step 3: Implement** both files to the interfaces.
- [ ] **Step 4: Run** the same filter. Expected: PASS.
- [ ] **Step 5: Checkpoint.**

### Task 3: Rank gate and promotion seals in the upgrade rules

**Files:**
- Modify: `Assets/_Game/Scripts/Data/UpgradeDef.cs` (fields), `Assets/_Game/Scripts/Gameplay/Progression/UpgradeService.cs` (`Check`, `TryPurchase`, ctor),
  `Assets/_Game/Scripts/Gameplay/Progression/UpgradeTree.cs` (`Requirement`)
- Test: `Assets/_Game/Tests/EditMode/UpgradeRankTests.cs` (style of `UpgradeWebTests`: `Make(...)` instances, destroyed in TearDown)

**Interfaces:**
- Consumes: Task 2's `Promotions`.
- Produces:
  - `UpgradeDef.rank` (int, default 0), `UpgradeDef.isPromotion` (bool). A seal's `baseCost` is 0.
  - `PurchaseCheck.NeedsRank` (appended after `NotInEdition`).
  - `UpgradeService(StatSheet, Wallet, EditionCap cap = null, Promotions promotions = null)` and
    `UpgradeService.Promotions { get; }` (null means no gate: every existing test keeps working).
  - `Check` order: MaxLevel → hard requirements → links → `def.rank > Promotions.Rank` (non-seal) ⇒ `NeedsRank` →
    seal: `!Promotions.CanPromoteTo(def.rank)` ⇒ `NeedsRank` → `OnlyBuyable` → the rest as today.
  - `TryPurchase` on a seal calls `Promotions.Promote()` after `SetLevel`.
  - `UpgradeTree.StateOf`: `NeedsRank` falls through to the link logic (Locked when a link is owned), as `Locked` does.
  - `UpgradeTree.Requirement` returns `Loc.Format("tree.needs_rank", ("rank", Loc.Get($"rank.{def.rank}.name")))` for
    a rank-gated node, and `Loc.Format("tree.needs_marks", ("have", m), ("need", n))` for a seal.
  - en.csv keys: `tree.needs_rank` "Needs promotion: {rank}", `tree.needs_marks` "Meet {need} shift orders ({have} so
    far)", `rank.0.name`..`rank.5.name`: Apprentice, Junior Gravedigger, Shift Lead, Foreman, Overseer, Regional
    Manager of the Dead.

- [ ] **Step 1: Write the failing tests:**
  - `RankedNode_LockedBelowItsRank_OpenAtIt` (rank-1 node linked to an owned node: `NeedsRank` at rank 0, `Ok` after a promotion).
  - `SealForRank1_NeedsThreeMarks` (2 marks `NeedsRank`; 3 marks `Ok`).
  - `SealForRank2_LockedAtRank0_EvenWithMarks`.
  - `BuyingTheSeal_Promotes_AndResetsMarks`.
  - `Seal_IsFree` (wallet at 0 Power, `TryPurchase` true).
  - `NoPromotions_NoGate` (null promotions, rank-3 node `Ok`).
  - `StateOf_NeedsRank_WithAnOwnedLink_IsLocked`.
- [ ] **Step 2: Run** `-testFilter UpgradeRankTests`. Expected: FAIL.
- [ ] **Step 3: Implement** the fields, the enum value, the ctor parameter, `Check`/`TryPurchase`, the `StateOf` case
  and `Requirement`. Add the en.csv rows and rebuild `qps.csv`.
- [ ] **Step 4: Run** `-testFilter "UpgradeRankTests|UpgradeWebTests|UpgradeNodeTests|LocKeyTests"`. Expected: PASS.
- [ ] **Step 5: Checkpoint.**

### Task 4: The power stats

**Files:**
- Modify: `Assets/_Game/Scripts/Core/Stats/StatId.cs` (append), the `Base(...)` list in `GreyboxSetup.CreateDefaultContent` (bases)
- Test: `Assets/_Game/Tests/EditMode/PowerStatTests.cs`

**Interfaces:**
- Produces (append from 77, comments as in the file):
  `ManaMax 77, ManaRegen 78, ManaCostMult 79, ManaPerDeposit 80,`
  `GraspStrength 81, GraspMaxTargets 82, GraspCost 83, GraspCooldown 84,` (reach and flight speed stay `PullRange` 56 and `PullStrength` 57)
  `RaiseDead 85, RaiseRange 86, RaiseStrength 87, RaiseCap 88, RaiseCost 89, RaiseCooldown 90, RaiseMaxTargets 91, RaiseDuration 92, RaiseUntilClockOff 93,`
  `RaiseDiggers 94, RaiseLoggers 95, RaiseMiners 96, RaiseCarpenters 97, RaiseInterns 98,`
  `ShovelOwned 99, ShovelRange 100, ShovelStrength 101, ShovelSpeed 102, ShovelMaxTargets 103, ShovelCost 104, ShovelCooldown 105,`
  `AxeOwned 106, AxeRange 107, AxeStrength 108, AxeSpeed 109, AxeMaxTargets 110, AxeCost 111, AxeCooldown 112,`
  `PickOwned 113, PickRange 114, PickStrength 115, PickSpeed 116, PickMaxTargets 117, PickCost 118, PickCooldown 119`.
  Flags (`RaiseDead`, `Raise<Type>`, `<Tool>Owned`, `RaiseUntilClockOff`) are 0/1.
- Bases (first cut, from the spike's defaults; costs and cooldowns are lowered by nodes, so those nodes use negative
  `PercentAdd`): ManaMax 100, ManaRegen 0, ManaCostMult 1, ManaPerDeposit 0; GraspStrength 3, GraspMaxTargets 3,
  GraspCost 5, GraspCooldown 1; RaiseRange 6, RaiseStrength 1, RaiseCap 2, RaiseCost 25, RaiseCooldown 1,
  RaiseMaxTargets 1, RaiseDuration 30; each spectral tool Range 6, Strength 1 (×the spike's per-kind `WorkSpeed`:
  shovel 1, axe 1.5, pick 1.5), Speed 1, MaxTargets 1, Cost 15, Cooldown 1.5. All flags 0.

- [ ] **Step 1: Write the failing test** `EveryPowerStat_HasABaseInTheConfig`: loads `Data/GameConfig.asset` and
  asserts a base for each new id with the values above.
- [ ] **Step 2: Run.** Expected: FAIL.
- [ ] **Step 3: Append the ids and the `Base(...)` entries**; add `public static void BatchCreateDefaultContent() => CreateDefaultContent();`
  to `GreyboxSetup` (it returns `GameConfig`, so it can't be an `-executeMethod` target itself) and run it in batch
  (`-executeMethod GraveyardShift.EditorTools.GreyboxSetup.BatchCreateDefaultContent -quit`). Later tasks rebuild
  content the same way.
- [ ] **Step 4: Run** `-testFilter PowerStatTests`. Expected: PASS.
- [ ] **Step 5: Checkpoint.**

### Task 5: Rings, pinned cells and the layout asset

**Files:**
- Modify: `Assets/_Game/Scripts/Core/Progression/TreeWebLayout.cs`, `Assets/_Game/Editor/GreyboxSetup.cs` (`WireTheWeb`)
- Create: `Assets/_Game/Scripts/Data/TreeLayout.cs` (ScriptableObject), asset `Assets/_Game/Data/UI/TreeLayout.asset` (made by the content build)
- Test: `Assets/_Game/Tests/EditMode/TreeWebLayoutTests.cs` (extend), `Assets/_Game/Tests/EditMode/TreeLayoutAssetTests.cs`

**Interfaces:**
- Produces:
  - `WebNode.Rank` (int). `TreeWebLayout.Build(..., int[] rankMinRing = null, IReadOnlyDictionary<string,(int x,int y)> pinned = null)`
    (new optional parameters at the end). The queue sorts by (Rank, Order); a node's cell must have Chebyshev ring
    ≥ `rankMinRing[Rank]` (in addition to the area's `minRing`). Pinned ids keep their cell, are placed first and count
    as occupied; the generator never puts another node there.
  - `TreeLayout : ScriptableObject { List<Entry> entries; List<LinkEntry> links; }`,
    `[Serializable] Entry { string id; Vector2Int cell; bool pinned; }`, `[Serializable] LinkEntry { string a, b; bool pinned; }`.
    `TreeLayout.Merge(WebResult generated, ICollection<string> liveIds, out List<string> orphans)`: replaces every
    unpinned entry and link with the generated ones, keeps pinned ones, drops entries and links whose id is not in
    `liveIds` and lists the pinned ones dropped in `orphans`.
  - `WireTheWeb` reads the asset, passes the pinned cells to `Build`, merges, logs each orphan with `Debug.LogWarning`,
    and writes `treePosition` (cell × `CellSize`) and `links` (both ends) onto the `UpgradeDef`s from the merged layout.
    So the tree screen and the open rule are unchanged; the asset is the source.
  - First-cut `rankMinRing`: { 2, 5, 8, 11, 14, 17 }.

- [ ] **Step 1: Write the failing tests:**
  - `Rings_NoNodeInsideARingBelowItsRank` (three areas, ranks 0-2, `rankMinRing` {2,4,6}).
  - `Pinned_CellIsKept_AndNotReused`.
  - `Layout_PinnedEntriesSurviveAMerge_GeneratedOnesAreReplaced`.
  - `Layout_OrphanPinnedEntry_IsReportedAndNotApplied`.
  - The existing `TreeWebLayoutTests` (no overlap, neighbour links, no crossing diagonals, reachable) stay green with
    ranks.
- [ ] **Step 2: Run** `-testFilter "TreeWebLayoutTests|TreeLayoutAssetTests"`. Expected: FAIL on the new ones.
- [ ] **Step 3: Implement** the layout changes, `TreeLayout` and `Merge`, then `WireTheWeb` (creating the asset if missing).
- [ ] **Step 4: Run** the same filter. Expected: PASS.
- [ ] **Step 5: Checkpoint.**

### Task 6: The new content

**Files:**
- Create: `Assets/_Game/Editor/CoreLoopContent.cs` (`static List<UpgradeDef> Build(GameConfig config, UpgradeDef apprenticeship)`)
- Modify: `Assets/_Game/Editor/GreyboxSetup.cs` (`CreateDefaultContent`: the upgrade part from `var sack = Chain(...)` to
  `config.upgrades = all.ToArray()` calls `CoreLoopContent.Build` instead; `DistrictBranch` is no longer called; every
  `Upgrade_*` asset not in the new list is deleted), `Assets/_Game/Scripts/Data/UpgradeDef.cs` (`TreeArea` append:
  `Mana = 7, Grasp = 8, RaiseDead = 9, Spectral = 10, Production = 11, Promotion = 12`),
  `Assets/_Game/Scripts/UI/UpgradeTreeView.cs` (`AreaColour` for the new areas; a seal drawn as the gold seal at the
  diamond's size; `Title` and the description read `Loc.Get(def.displayName)` / `Loc.Get(def.description)` when the
  value is a key), `Assets/_Game/Editor/TreeIcons.cs` (new glyph keys),
  `Assets/StreamingAssets/Localization/en.csv`.
- Test: rewrite `Assets/_Game/Tests/EditMode/UpgradeContentTests.cs`.

**Interfaces:**
- Consumes: Tasks 3-5 (`rank`, `isPromotion`, stats, `WebNode.Rank`).
- Produces: `GameConfig.upgrades` = the new nodes. Asset names `Upgrade_<Family>` / `Upgrade_<Family>_<n>` as
  `GreyboxSetup.Chain` makes them. `displayName` and `description` hold loc keys `upgrade.<family>.name` /
  `upgrade.<family>.desc` (one per family; levels share it). `Chain` keeps working; add an overload taking
  `int[] ranks` (rank per level) that sets `rank` on each node.
- **Content (first cut; lengths, effects and prices are tuning).** Ranks per level in brackets. Prices: a log ladder
  from 5 Power at rank 0 to about 60,000 at rank 5, each chain non-decreasing. Seals: `Upgrade_Promotion_1`..`_5`,
  `isPromotion`, area Promotion, rank = its number, linked to the previous seal (`_1` to the centre).

  | Area | Chain (levels) | Effect per level | Ranks |
  |---|---|---|---|
  | Mana | Deep Well (6) | ManaMax +25 | 0,0,1,2,3,4 |
  | Mana | Ley Line (5) | ManaRegen +0.5/s | 1,2,3,4,5 |
  | Mana | Thrift (5) | ManaCostMult −8% (PercentAdd) | 1,2,3,4,5 |
  | Mana | Soul Tithe (4) | ManaPerDeposit +1 | 2,3,4,5 |
  | Grasp | Long Grasp (5) | PullRange +1.5 | 0,1,2,3,4 |
  | Grasp | Firm Grasp (4) | GraspStrength +1 | 0,1,2,3 |
  | Grasp | Swift Grasp (4) | PullStrength +1.2 | 0,1,2,3 |
  | Grasp | Many Hands (4) | GraspMaxTargets +2 | 1,2,3,4 |
  | Grasp | Light Touch (4) | GraspCost −15% | 1,2,3,4 |
  | Grasp | Quick Reflexes (4) | GraspCooldown −15% | 1,2,3,4 |
  | Raise Dead | Raise Dead (1, diamond) | RaiseDead = 1 (Zombie Haulers) | 0 |
  | Raise Dead | Grave Reach (4), Dark Vigor (5), Legion (6), Cheap Labour (5), Restless Dead (4), Mass Grave (5), Long Shift (6) | Range +1.5 / RaiseStrength +6% / RaiseCap +1 / RaiseCost −10% / RaiseCooldown −15% / RaiseMaxTargets +1 / RaiseDuration +10 s | spread 0-5 |
  | Raise Dead | Graveyard Shift Contract (1, diamond) | RaiseUntilClockOff = 1; hard req: every Long Shift node | 4 |
  | Raise Dead | Skeleton Digger, Logger, Miner, Carpenter (1 each, diamonds) | Raise<Type> = 1 | 1, 2, 2, 3 |
  | Raise Dead | Per type, walk and work chains (3 each; haulers: Brisk Zombies 3 + Strong Backs 3) | the existing per-type stats (`ZombieMoveSpeed`, `MinionCarryCapacity`, `MinionMoveSpeed`/`MinionDigSpeed`, `Logger*`, `Miner*`, `Carpenter*`) +15% / +1 | from the type's rank up |
  | Raise Dead | Skeleton Intern (1, diamond) | RaiseInterns = 1; hard req: every other type and the first two nodes of each type's chains | 5 |
  | Raise Dead | Stoker, Bench Supply (1 each) | `SmelterStoker` / `BenchSupply` = 1; hard req Build the Smelter / Build the Coffin Bench | 2, 3 |
  | Raise Dead | Overtime Pay (5) | MinionOvertime +10/15/20/30/45 | 1-5 |
  | Spectral | Spectral Shovel / Axe / Pick (1 each, diamonds) | <Tool>Owned = 1; hard req Wooden Shovel + Sharper Shovel I / Woodsman's Axe + Keener Edge I / Iron Pick + Tempered Pick I | 1, 2, 2 |
  | Spectral | Per tool: Range, Strength, Speed, Max targets, Cost, Cooldown (4 each) | +1.5 m / +20% / +20% / +1 / −12% / −12%; hard req the tool's diamond | 1-5 |
  | Tools | Garden Spade → Wooden → Iron Shovel; Hatchet → Woodsman's → Iron Axe; Old Pick → Iron → Steel Pick | as today (+1 tier, +0.5 speed) | 0,1,2 per line |
  | Tools | Sharper Shovel (5), Keener Edge (5), Tempered Pick (5) | +20% swing; hard req the tool's first tier | 0-4 |
  | Tools | Bigger Sack (6), Grave-Robber Boots (3), Second Wind (3), Steady Breath (3) | as today | 0-4 |
  | Portal | Bone Appetit (7), Portal Pull (4), Portal Hunger (4) | as today | 0-5 |
  | Night | Slow Dawn (4), Night Watchman's Ledger (1) | as today | 0-3, 4 |
  | Production | Build the Smelter, Banked Coals, Bellows (3), Second Crucible; Build the Coffin Bench, Sharper Saws (5), Mass Production (5), Second Workbench, Lumber Stockpile | as today | smelter 1-3, bench 3-5 |

- Look: area colours: Mana deep blue-violet, Grasp pale green, Raise Dead purple (the old Minions colour), Spectral
  ghost teal, Production the old Wilds moss, Promotion gold; Tools, Portal and Night keep theirs. Icons: the existing
  model keys where they fit (Zombie, Digger, Logger, Miner, Carpenter, Intern, the tools, Smelter, CoffinBench, Loot_Skull,
  PortalFrame, PortalLogo, Lantern, glyph:moon/wind/boot/sack); new code glyphs `glyph:mana` (a drop), `glyph:hand`
  (the Grasp), `glyph:ghost` (a spectral badge drawn over a tool icon); seals use the centre's gold seal.
- en.csv: `upgrade.<family>.name` / `.desc` for every family above (owner reviews the copy), with context notes.

- [ ] **Step 1: Rewrite `UpgradeContentTests`** (load the built content):
  - `EveryNode_CostsPower_AndIsSingleBuy`
  - `NoDistrictOrYardLandNodes` (no `district` set; no `Upgrade_MorePlots*`, `Upgrade_NewGraveTypes*`)
  - `EveryPowerStat_IsWrittenByANode` (every `StatId` 77-119 appears in at least one node's `modifiersPerLevel`)
  - `Seals_OnePerRank_LinkedInARow`
  - `SpectralTools_NeedTheirManualToolAndASwingNode`
  - `Intern_NeedsEveryOtherTypeAndTwoOfEachTypesChain`
  - `UntilClockOff_NeedsEveryDurationNode`
  - `EveryNode_HasALocKeyThatExists` (name and desc in en.csv)
  - kept from today: no overlap, neighbour links, no crossings, every node reachable buying greedily with ranks raised
    one at a time, symmetric links.
- [ ] **Step 2: Run** `-testFilter UpgradeContentTests`. Expected: FAIL.
- [ ] **Step 3: Implement** `CoreLoopContent.Build`, the `CreateDefaultContent` change, `TreeArea` values, tree view
  colours/seal/loc lookup, icons, en.csv rows; rerun the content build, `Render Tree Icons` and `BuildPseudo`.
- [ ] **Step 4: Run** `-testFilter "UpgradeContentTests|TreeIconTests|LocKeyTests|TreeWebLayoutTests"`. Expected: PASS.
- [ ] **Step 5: Checkpoint** (code, `Data/Upgrades/*` additions and deletions with metas, `TreeLayout.asset`, icons, CSVs).

### Task 7: Orders and rank in the run (session, night, save)

**Files:**
- Modify: `Assets/_Game/Scripts/Gameplay/GameSession.cs`, `Assets/_Game/Scripts/Gameplay/NightController.cs`,
  `Assets/_Game/Scripts/Core/Save/SaveData.cs`, `Assets/_Game/Scripts/Core/Save/SaveStore.cs`,
  `Assets/_Game/Scripts/Gameplay/Save/RunSaver.cs`, `Assets/_Game/Scripts/UI/TitleScreen.cs`
- Test: `Assets/_Game/Tests/EditMode/SaveTests.cs` (extend), `Assets/_Game/Tests/PlayMode/ShiftOrderSceneTests.cs`

**Interfaces:**
- Consumes: Tasks 1-3.
- Produces:
  - `GameSession.Promotions` (passed to `UpgradeService`), `GameSession.Order` (`ShiftOrder`, null on Night 0 and Night 1).
  - `NightController`: at the start of each Day after Night 1 (i.e. for nights ≥ 2), `Order = OrderRoller.Roll(Promotions.Rank, NightRng(nextNight).Stream("order"), Materials.BuildableToday)`
    (its own named stream, so the Events stream's other draws don't move). At `EndNight` (after `Portal.FlushOffered`):
    if `Order.Met`, `Wallet.Add(Power, Order.Payout())` and `Promotions.AddMark()`; the result goes on `NightReport`
    (`OrderMet`, `OrderPayout`, `OrderLines`).
  - `SaveData`: `int rank, marks; OrderLineSave[] order` (`material`, `wanted`, `delivered`), `double orderBonus`.
    `SaveStore.Version = 2`; a file with `version < 2` is not loadable (`IsLoadable` false).
  - Title: with only an old-version file, Continue is hidden and the line `title.old_save` "Your last shift is from an
    older version of the job. Start a new shift." shows under the menu.

- [ ] **Step 1: Write the failing tests:** `SaveStore_RejectsAVersion1Save`; `Save_RoundTripsRankMarksAndTheOrder`;
  PlayMode `NoOrderOnNights0And1_OrderFromNight2`, `MetOrder_PaysTheBonus_AndAMark`, `MissedOrder_PaysNothing`,
  `SameSeed_SameOrders` (two runs, nights 2-4).
- [ ] **Step 2: Run** `-testFilter "SaveTests"` (EditMode) and `-testFilter ShiftOrderSceneTests` (PlayMode). Expected: FAIL.
- [ ] **Step 3: Implement** to the interfaces; add `title.old_save` to en.csv.
- [ ] **Step 4: Run** both filters plus `OnboardingSceneTests` and `SaveSceneTests`. Expected: PASS (Night 0 → Night 1
  unchanged: `SkipAndOnboarding_StartNight1Identically` green).
- [ ] **Step 5: Checkpoint.**

### Task 8: The portal takes materials for the order

**Files:**
- Modify: `Assets/_Game/Scripts/Data/LootDef.cs` (`material`, `materialUnits`), `Assets/_Game/Scripts/Gameplay/Portal.cs` (`Swallow`),
  `GreyboxSetup.CreateDefaultContent` (set the fields on every loot)
- Test: `Assets/_Game/Tests/PlayMode/ShiftOrderSceneTests.cs` (extend), `Assets/_Game/Tests/EditMode/LootMaterialTests.cs`

**Interfaces:**
- Consumes: Task 7's `GameSession.Order`.
- Produces:
  - `LootDef.material` (`Material`), `LootDef.materialUnits` (double). Content: goods with Metal yields → Metal,
    units = their Metal yield; wood-only loot (branches, grave markers, splinters) → Wood, units = Wood yield; iron ore →
    Ore 1; ingot → Ingot 1; the coffin crate → Coffin (units = its coffins, set at swallow time); remains → None.
  - `Portal.Swallow`: remains (and the Cursed Trinket's Power) → `Wallet.Add(Power, …)` exactly as today's Power part
    of `LootValue.Evaluate`; never Metal or Wood into the wallet. A material → `session.Order?.Deliver(material, units)`
    (no order: counted nowhere). A crate → the contract as today **and** `Order?.Deliver(Coffin, n)`.
  - `Portal.Deposited` keeps its signature; materials fire it with a zero `ResourceSet` (the HUD skips zero toasts).

- [ ] **Step 1: Write the failing tests:** EditMode `EveryLoot_HasAMaterialOrIsRemains`, `Ingot_IsOneIngot`;
  PlayMode `PortalTakesWood_CountsOnTheOrder_NotTheWallet`, `PortalTakesAnIngot_FillsAMetalLine`,
  `CrateShipsTheContract_AndCountsOnACoffinLine`, `RemainsStillPayPower`.
- [ ] **Step 2: Run** the filters. Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** the filters plus `ContractSceneTests`. Expected: PASS.
- [ ] **Step 5: Checkpoint.**

### Task 9: Haulers' priorities

**Files:**
- Create: `Assets/_Game/Scripts/Gameplay/Minions/HaulPriority.cs` (plain C#)
- Modify: `Assets/_Game/Scripts/Gameplay/Minions/MinionBrain.cs` (`NearestFreeLoot`)
- Test: `Assets/_Game/Tests/EditMode/HaulPriorityTests.cs`

**Interfaces:**
- Consumes: Task 1 (`ShiftOrder.StillNeeds`), Task 8 (`LootDef.material`).
- Produces: `static class HaulPriority { static int Of(LootKind kind, Material m, ShiftOrder order, bool anyRemainsFree, double alreadyCarriedFor); }`.
  Lower is sooner: 0 = a material the order still needs (counting units other carriers already hold, `alreadyCarriedFor`),
  1 = coffins and remains, 2 = other materials once the order is met **and** no remains lie free, `int.MaxValue` =
  leave it (a material the order doesn't need while the order is short, or while remains lie free). No order (Night
  0/1): remains 1, materials 2. `NearestFreeLoot` picks the lowest priority, then the nearest; the smelter's and bench's
  intake rules (`Smelter.Holds`, `CoffinBench.Holds`, Stoker, Bench Supply) run before it as today.

- [ ] **Step 1: Write the failing tests:** `OrderMaterialFirst`, `ThenRemains`, `MaterialsAfterTheOrderAndTheRemains`,
  `UnneededMaterialLeft_WhileTheOrderIsShort`, `NoOrder_RemainsThenMaterials`, `CarriedUnitsCountTowardTheOrder`.
- [ ] **Step 2: Run** `-testFilter HaulPriorityTests`. Expected: FAIL.
- [ ] **Step 3: Implement** `HaulPriority` and use it in `NearestFreeLoot` (no allocation per call).
- [ ] **Step 4: Run** `-testFilter "HaulPriorityTests|MinionJobTests"` (EditMode) and `HaulerStuckTests`,
  `SmelterSceneTests`, `CarpenterSceneTests` (PlayMode). Expected: PASS.
- [ ] **Step 5: Checkpoint.**

### Task 10: The order on screen

**Files:**
- Modify: `Assets/_Game/Scripts/UI/GreyboxHud.cs` (order line), `Assets/_Game/Scripts/Gameplay/Newsletter.cs` (front-page order and result),
  `Assets/_Game/Scripts/UI/UpgradeTreeView.cs` (header: rank and marks), en.csv
- Test: `Assets/_Game/Tests/PlayMode/HudPolishTests.cs`, `Assets/_Game/Tests/EditMode/NewsletterTests.cs`

**Interfaces:**
- Consumes: Task 7 (`GameSession.Order`, `Promotions`, `NightReport.Order*`).
- Produces:
  - HUD, during Running and Overtime with an order: under the wallet, `hud.order` "Order: {lines}", each line
    `hud.order_line` "{have}/{want} {material}" (`material.<name>` keys), green when met. Cached; rebuilt only when a
    delivered amount or `Loc.Generation` changes.
  - Newsletter: the next night's order on the front page (`paper.order.tonight`), last night's result in the summary
    (`paper.order.met` "Shift order met: +{power} Power and a promotion mark", `paper.order.missed`).
  - Tree header: `tree.rank` "{rank} · {marks}/{need} orders toward {next}" (top rank: just the title).

- [ ] **Step 1: Write the failing tests:** `OrderLine_ShowsAndTurnsGreenWhenMet`, `OrderLine_AllocatesNothingPerFrame`,
  `Paper_PrintsTomorrowsOrder_AndLastNightsResult`, `TreeHeader_ShowsRankAndMarks`; `TextFitTests` includes the order
  line and the paper in qps.
- [ ] **Step 2: Run** the filters. Expected: FAIL.
- [ ] **Step 3: Implement**; en.csv rows; `BuildPseudo`.
- [ ] **Step 4: Run** the filters plus `TextFitTests`, `LocKeyTests`, `HardcodedTextTests`. Expected: PASS.
- [ ] **Step 5: Checkpoint.**

### Task 11: Retire the jam content's tests, run everything, shots

**Files:**
- Modify: tests that pin jam nodes, prices or pacing (expected: `BalanceTests`, `ProgressionSimTests`,
  `ProgressionTests`, `SmelterBranchTests`, the demo parts of `StaminaTests`, `OvertimeTests` node checks,
  `UpgradeSweepTests`, `DistrictProgressTests` tree parts; confirm by running).
- Modify: `CLAUDE.md` (economy, the web, the smelter/bench node lists, Tuning: point at the new spec; the old sections
  marked "jam era, superseded").

- [ ] **Step 1: Run** the whole EditMode suite and the whole PlayMode suite.
- [ ] **Step 2: For each failure**, decide: a test of jam content or pacing → `[Ignore("core loop rebuilt; pacing sim rebuilt later")]`
  (pacing) or `[Ignore("jam content retired by the core loop rebuild")]` (node ids, prices); a test of behaviour that
  should still hold → fix the code. List every ignored test in the checkpoint message.
- [ ] **Step 3: Run** both suites again. Expected: PASS (ignored tests reported as ignored).
- [ ] **Step 4: Shots:** `-testFilter TreeWebShotTests` (fresh run, rank 2, all owned, 1280x720 and 2560x1440) into
  `Review/core_loop/`; an order line and a paper shot from the PlayMode tests' capture helpers. Send them to the owner.
- [ ] **Step 5: Update CLAUDE.md**; checkpoint.
