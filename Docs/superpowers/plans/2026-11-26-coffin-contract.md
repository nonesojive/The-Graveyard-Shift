# The Coffin Contract Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Replace the lifetime-Power win with a 6,969-coffin contract made at a physical Coffin Bench (wood + iron ingots), worked by hand and then by Skeleton Carpenters, shipped through the portal as crates.

**Architecture:** The smelter's pattern again. A plain-C# `CoffinCore` holds the table and the crafts. A thin `CoffinBench` MonoBehaviour captures loot set on its table, is an `IWorkTarget` (new `WorkKind.Craft`), and drops a `Loot_CoffinCrate` whose coffin count rides on the `LootPickup`. `Portal.Swallow` ships crates into `GameSession.Contract` (saved), and `HasWon` reads it. Carpenters are a new `MinionRole`, and Bench Supply is a new `DeliveryStop`. `ProgressionSim` models all of it so `BalanceTests` can hold the ~5-hour win.

**Tech Stack:** Unity 6000.3.8f1, URP, C#, NUnit (EditMode + PlayMode), batch-mode Unity runs.

**Spec:** `Docs/superpowers/specs/2026-11-26-coffin-contract-design.md` (owner-approved 2026-11-26)

## Global Constraints

- The win: **6,969** coffins (`GameConfig.contractTarget = 6969`). The lifetime-Power win is removed. Coffins pay nothing.
- `StatId`, `SoundId`, `MinionRole` and `WorkKind` are **append-only**: new stats start at 68, `MinionRole.Carpenter = 5`, `WorkKind.Craft = 3`.
- Every tunable is a stat with a base in `GameConfig`. Only `UpgradeService` writes modifiers. Upgrades are single-level nodes (`GreyboxSetup.Chain`), and content is rebuilt by `CreateDefaultContent`.
- Yard plots never move: `YardPlotsArePinned` stays unchanged, and the bench pad sits under `Graveyard/Decor` from night 1, like `SmelterPad`.
- Everything a night reads goes in the save (`SaveSceneTests.Continue_NextNightIsIdentical` must still pass).
- There are two realtime lights only, no per-frame allocation in hot paths, and no `FindObjectsByType`, LINQ or string formatting per frame.
- Every new static registry gets a `ResetStatics` and a line in `SceneStatics`.
- The full game is the target. The demo has no smelter, so there is no bench in it; its tests stay as they are.
- **Commit only when the owner asks.** Each task ends at a green checkpoint, not a commit. Never commit `ProjectSettings.asset`, `UnityConnectSettings.asset`, `_Recovery`, `results/` or playtest PNGs.
- Unity runs: batch only, never `-nographics`. Respect the side-session `unity.lock`, set `UNITY_MCP_DISABLE_BATCH=1`, and wait while any Unity.exe has this project open.
- Edit `.cs` files with the Edit tool or `[IO.File]` UTF-8 without a BOM, never PowerShell 5.1 `Get-Content -Raw` (see the memory note on mojibake).
- Pacing: the full game's median win is 270-330 min and every seed wins by 390 min. There are at most 2 nights in a row with nothing to buy. The sim's win comes 0-30 min after its "all owned" minute.

## Review Focus

1. **A crate's count survives every hand-off.** That covers the player's stack, a toss, a minion's head, the Grasp, pooling and reuse, the Ledger keeping it overnight, and a save and Continue. A crate of 8 must never ship as 1, and a pooled pickup must never come back as an old crate of 8. Tests are in Task 2 (pool, Ledger, save) and Task 3 (carry and toss).
2. **Vacuous "wood-only" yields.** The crate yields nothing, so a check like "every yield is Wood" is true for it, and it would be eaten as smelter fuel or bench wood. `SmelterIntake` and `CoffinIntake` must both say None for a crate. Tests are in Task 1 and Task 3.
3. **Old saves.** A save without `contract` loads as 0, and a run with ≥150k lifetime Power but no coffins has **not** won. Tests are in Task 2.
4. **An empty bench.** Working it with too few inputs does nothing and says what is missing. Partial progress survives into overtime. At dawn the table and any half-made craft are lost unless Lumber Stockpile is owned. Tests are in Task 1 (core) and Task 3 (scene and HUD text).
5. **Carpenters in overtime.** They keep working the bench until clock-off, as haulers do (their crafts drop crates that haulers carry on). They never clock out at the grace and never stand off duty while a craft is workable. Tests are in Task 4.

---

### Task 1: CoffinCore, the stats and the intake (plain C#)

**Files:**
- Create: `Assets/_Game/Scripts/Core/Coffins/CoffinCore.cs`
- Create: `Assets/_Game/Scripts/Gameplay/Coffins/CoffinIntake.cs`
- Modify: `Assets/_Game/Scripts/Core/Stats/StatId.cs` (append 68-76)
- Modify: `Assets/_Game/Scripts/Gameplay/Work.cs` (append `WorkKind.Craft = 3`; `ToolRules.CanWork(Craft, any equip) = true`, `ToolFor(Craft) = Hands` speed `HandSpeed`)
- Modify: `Assets/_Game/Scripts/Gameplay/Smelting/SmelterIntake.cs` (empty yields are None)
- Modify: `Assets/_Game/Scripts/Data/GameConfig.cs` (bases for the new stats, `contractTarget`, `coffinCrate` LootDef ref)
- Test: `Assets/_Game/Tests/EditMode/CoffinCoreTests.cs`

**Interfaces:**
- Produces:
  - **Stats** (append): `CoffinBenchBuilt = 68`, `CoffinKeep = 69` (Lumber Stockpile), `CraftSpeed = 70` (base 1), `CoffinSpots = 71` (base 1), `CoffinsPerCraft = 72` (base 1), `BenchSupply = 73`, `MinionCarpenters = 74` (base 0), `CarpenterMoveSpeed = 75` (base 3), `CarpenterWorkSpeed = 76` (base 0.5).
  - **`CoffinCore`** (namespace `GraveyardShift.Core.Coffins`):
    - Constants: `MaxWood = 8` (charges), `MaxIngots = 4`, `WoodPerCraft = 2`, `IngotsPerCraft = 1`, `CraftWork = 10f` (work-seconds at speed 1).
    - Members:
      - `int Wood, Ingots`
      - `bool TryAddWood(int charges)` (all or nothing, like the smelter's fuel)
      - `bool TryAddIngot()`
      - `bool Accepting` (set by the caller: false in overtime)
      - `int Spots`
      - `float SpotProgress(int spot)` (0..1)
      - `bool CanWork(int spot)` (that spot has a craft in progress, or inputs to start one)
      - `int Work(int spot, float seconds, float speed, int perCraft)`: starts a craft by taking 2 wood + 1 ingot when idle, advances it by seconds × speed / CraftWork, and returns the coffins finished (0 or perCraft).
      - `void EndNight(bool keep)` (keep false clears wood, ingots and progress)
      - `void Restore(int wood, int ingots)`
      - `(int wood, int ingots) Capture()`
  - **`CoffinIntake.Classify(LootDef def, GameConfig cfg, out int charges) → BenchRole {None, Wood, Ingot}`**:
    - Wood: the def has at least one yield and every yield is Wood; charges = total Wood.
    - Ingot: `def == cfg.smelterIngot`.
    - The crate (`def == cfg.coffinCrate`) is None.

- [ ] **Step 1: Write the failing tests** in `CoffinCoreTests`:
  - `Craft_Takes2Wood1Ingot_AndFinishesAfterCraftWork`: add 2 wood + 1 ingot; `Work(0, 5, 1, 1)` returns 0 at 0.5 progress; `Work(0, 5, 1, 1)` returns 1; Wood 0, Ingots 0.
  - `NoInputs_NoProgress`: 1 wood + 1 ingot, so `CanWork(0)` is false and `Work` returns 0 with progress 0.
  - `Caps_RefuseExtras_AllOrNothing`: 7 wood then `TryAddWood(2)` is false (still 7); the 5th ingot is false.
  - `InProgressCraft_KeepsGoing_WhenNotAccepting`: start a craft, `Accepting = false`; `Work` still finishes it; `TryAddIngot` is false.
  - `TwoSpots_CraftAtOnce`: Spots 2, 4 wood + 2 ingots, both spots return 1 after 10 s.
  - `EndNight_LosesTable_UnlessKept`: keep false → all 0; keep true → wood/ingots/progress kept.
  - `PerCraft_ReturnsN`: `Work(..., perCraft: 8)` returns 8.
  - `Intake_CrateIsNone_IngotIsIngot_BranchIsWood2`, and `SmelterIntake_CrateIsNotFuel` (Review Focus 2).
- [ ] **Step 2: Run them to see them fail.** Run: `Unity.exe -batchmode -projectPath "<game>" -runTests -testPlatform EditMode -testFilter CoffinCoreTests -testResults <scratch>\t1.xml` (the usual lock and wait wrapper). Expected: compile failure (no `CoffinCore`).
- [ ] **Step 3: Implement** `CoffinCore`, `CoffinIntake`, the stats, `WorkKind.Craft`, the `SmelterIntake` empty-yields guard, and the `GameConfig` fields (`contractTarget = 6969`, the bases above). `CoffinCore` allocates nothing in `Work`; spots are a fixed array of size 4 (`MaxSpots`), and `Spots` is clamped to it.
- [ ] **Step 4: Run** `CoffinCoreTests`, `SmelterTests` and `MinionJobTests`. Expected: all pass.
- [ ] **Step 5: Checkpoint.** EditMode is green; note it in the ledger (no commit).

### Task 2: The contract, the crate's count, the save and the win

**Files:**
- Modify: `Assets/_Game/Scripts/Gameplay/GameSession.cs:166` (`HasWon`), add `Contract`
- Modify: `Assets/_Game/Scripts/Gameplay/LootPickup.cs` (`int Coffins`, reset to 1 on spawn and release, kept through `Keep`/`SpawnKept`)
- Modify: `Assets/_Game/Scripts/Gameplay/Portal.cs` (`Swallow`: crate ships, pays nothing, `Deposited` still fires with gained zero)
- Modify: `Assets/_Game/Scripts/Core/Save/SaveData.cs` (`public long contract;`, `KeptItem.coffins` int, default 0 read as 1)
- Modify: `Assets/_Game/Scripts/Gameplay/Save/RunSaver.cs` (write and read both)
- Modify: `Assets/_Game/Scripts/Gameplay/Progression/SimPacing.cs:59` (win on `r.Contract >= config.contractTarget`; keep `PowerEarned`)
- Modify: `Assets/_Game/Editor/GreyboxSetup.cs` (`Loot_CoffinCrate`: Goods, 3 slots, no yields; `config.coffinCrate`; delete `WinPower`/`winPowerThreshold` writes and the `GS_WIN_POWER` env)
- Test: `Assets/_Game/Tests/EditMode/ContractTests.cs`, `Assets/_Game/Tests/PlayMode/ContractSceneTests.cs`

**Interfaces:**
- Consumes: `GameConfig.contractTarget`, `GameConfig.coffinCrate` (Task 1).
- Produces:
  - `GameSession.Contract` (`long`, read-only property)
  - `GameSession.AddCoffins(int n)`, which raises the static `GameSession.CoffinsShipped(int n)` event (cleared in `SceneStatics` like `Portal.Deposited`)
  - `bool HasWon => Contract >= config.contractTarget`
  - `LootPickup.Coffins` (int, ≥1)
  - `ProgressionSim.NightResult.Contract` (long): the field exists here, and Task 7 fills it.
  - `winPowerThreshold` is deleted from `GameConfig`. Its readers are `SimPacing`, `GreyboxSetup`, `ProgressionSimMenu.BatchTune` and the tests; fix every one.

- [ ] **Step 1: Write the failing tests:**
  - EditMode `ContractTests.OldSave_WithoutContract_LoadsZero`: JSON without `contract` gives 0.
  - EditMode `ContractTests.KeptCrate_RoundTripsItsCount`: `KeptItem{loot="Loot_CoffinCrate", coffins=8}` round-trips 8, and a missing field reads 1.
  - PlayMode `ContractSceneTests.CrateOnTheBase_ShipsItsCount_PaysNothing`: spawn a crate with `Coffins = 8` on the base; after the suck, `Contract == 8` and the wallet is unchanged.
  - PlayMode `ContractSceneTests.PowerAlone_DoesNotWin`: give 1,000,000 lifetime Power; `HasWon` is false. Then `AddCoffins(6969)` makes `HasWon` true.
  - PlayMode `ContractSceneTests.PooledCrate_ComesBackAsOne`: release a crate of 8, and the next spawn of the crate def has Coffins 1.
  - PlayMode `ContractSceneTests.LedgerKeepsACrateOfEight`: with `LootPersists`, clock off, next nightfall, the crate is restored with 8.
  - PlayMode `ContractSceneTests.Continue_KeepsContractAndKeptCrate`: save in the Day, Continue, `Contract` equal, kept crate 8.
  - Update `OnboardingSceneTests` (line ~1580) to win through `AddCoffins`.
- [ ] **Step 2: Run them to see them fail.** Run: EditMode `-testFilter ContractTests`, PlayMode `-testFilter ContractSceneTests`. Expected: compile failure.
- [ ] **Step 3: Implement** it all. `Portal.Swallow` checks `p.Def == cfg.coffinCrate` before `LootValue.Evaluate`.
- [ ] **Step 4: Run** EditMode in full and PlayMode `ContractSceneTests|SaveSceneTests|OnboardingSceneTests|SceneReloadTests`. Expected: all pass **except** `BalanceTests.FullGameWinsAfterAboutFiveHours`, which is red from here until Task 7 (the sim makes no coffins yet, so nothing wins). Mark it `[Ignore("Coffin contract: re-enabled in Task 7")]` rather than leaving it red, and Task 7 removes the Ignore.
- [ ] **Step 5: Checkpoint** (no commit).

### Task 3: The Coffin Bench in the scene

**Files:**
- Create: `Assets/_Game/Scripts/Gameplay/Coffins/CoffinBench.cs` (MonoBehaviour, `IWorkTarget`, `static CoffinBench Active`, `ResetStatics`)
- Create: `Assets/_Game/Editor/CoffinBenchSetup.cs` (pad, bench visual, anchors `Table`, `Output`, `WorkSpot0/1`; idle and working VFX; review shots `bench_*`)
- Modify: `Assets/_Game/Scripts/Gameplay/SceneStatics.cs`, `NightController.cs` (`EndNight` calls `CoffinBench.EndNight` after `Smelter.EndNight`; overtime sets `Accepting = false`)
- Modify: `Assets/_Game/Scripts/Gameplay/Save/RunSaver.cs` (`SaveData.bench {wood, ingots}` when `CoffinKeep`)
- Modify: `Assets/_Game/Scripts/UI/GreyboxHud.cs` (bench status line like the smelter's, cached; the bench's needs line for the aimed bench)
- Modify: `Assets/_Game/Editor/GreyboxSetup.cs` (calls `CoffinBenchSetup.Build` beside `SmelterSetup`)
- Test: `Assets/_Game/Tests/PlayMode/CoffinBenchSceneTests.cs`

**Interfaces:**
- Consumes: `CoffinCore`, `CoffinIntake` (Task 1), `LootPickup.Coffins` (Task 2), the stats `CoffinBenchBuilt/CraftSpeed/CoffinSpots/CoffinsPerCraft/CoffinKeep`.
- Produces:
  - `CoffinBench`:
    - `Kind => WorkKind.Craft`
    - `IsWorkable` (built, `CanWork` on any spot, phase Running or Overtime)
    - `ApplyWork(seconds, speed)`: works the first workable spot whose claim is free or held by the caller
    - `int ClaimSpot(object who)`, which returns -1 when none is free (minions); `ReleaseSpot(object who)`
    - `bool Holds(LootPickup p)` (wood or ingot resting on an accepting, built table: the `Smelter.Holds` guard)
    - `bool WantsWood/WantsIngot` (room left, accepting)
    - `string Status()` ("Bench: 3/8 wood · 1/4 ingots · 40%")
    - `string NeedsLine()` ("Needs 1 more wood" / "Needs an iron ingot"; cached strings, no formatting per frame)
    - `EndNight()`
    - `(int,int) CaptureCore()`, `RestoreCore(int,int)`
  - Crate drop: `LootPickup.Spawn(cfg.coffinCrate, Output ± spread)` with `Coffins = CoffinsPerCraft` at the moment it finished; `LootLanding.Nudge` applies.
- Placement (my call, the builder's to verify): the pad sits in the yard's south-west, mirroring the smelter (west of the lantern avenue, south of the 12 open plots), clear of `yardMargin`, the passages (x = ±15 at z = ±10, the south side at x = 0) and the 29 pinned cells. If no clear spot exists outside the pinned cells, stop and report rather than move a plot.

- [ ] **Step 1: Write the failing tests** in `CoffinBenchSceneTests`:
  - `PlotsIdenticalBeforeAndAfterBuilding` (copy of the smelter's, plus `YardPlotsArePinned` unchanged).
  - `WoodAndIngotOnTheTable_PlayerWorks_CrateDrops`: build, set a branch (2 wood) + an ingot on the table, `PlayerVerbs.Work(10)` aimed at the bench, then one crate lands at `Output`, off the portal base, with Coffins 1.
  - `MassProduction_CrateHoldsN`: `CoffinsPerCraft` 8 → the crate has 8.
  - `FullTable_RefusesAndLeavesItLying`: 5 ingots → 1 lies on the table, `Holds` is true, and a carrier ignores it.
  - `CrateIsNotTakenByTheTableOrTheHearth` (Review Focus 2).
  - `Overtime_AcceptsNothing_ButFinishesTheCraft`; `Dawn_LosesTheTable_UnlessLumberStockpile`.
  - `EmptyBench_SaysWhatItNeeds` (`NeedsLine` text, Review Focus 4).
  - `PlayerCarriesAndTossesACrateOfEight_ShipsEight` (Review Focus 1).
  - `BuiltByDay_SummonsAtNightfall_AndBakesIntoTheNavMesh` (bench collider on the NavMesh; `EveryGraveAndNodeIsReachableFromThePortal` still passes).
- [ ] **Step 2: Run them to see them fail.** Run: PlayMode `-testFilter CoffinBenchSceneTests`. Expected: FAIL (no `CoffinBench`).
- [ ] **Step 3: Implement** the bench and the setup. The model comes from what is already owned (`Asset Catalog`): the workshop's KayKit workbench wrapped like `SmelterSetup` wraps `PF_Smelter`, with a KayKit coffin on a pallet as the crate's prefab `PF_LootSet_CoffinCrate` (`YardDressing.BuildGamePrefabs`). It gets no lights; its glow comes from emissive palette cells.
- [ ] **Step 4: Run** PlayMode `CoffinBenchSceneTests|SmelterSceneTests|SaveSceneTests|ClockOffTests|SceneReloadTests` and EditMode `GraveFitTests|PlotLayoutTests`. Expected: all pass.
- [ ] **Step 5: Checkpoint.** Render `bench_idle/bench_built/bench_working` shots to `Review/coffins/` for the owner (no commit).

### Task 4: Skeleton Carpenters

**Files:**
- Modify: `Assets/_Game/Scripts/Gameplay/Minions/MinionJobs.cs` (append `Carpenter = 5`: `Works(Carpenter, Craft)` only, `Carries` false, `CountStat MinionCarpenters`, `MoveStat CarpenterMoveSpeed`, `WorkStat CarpenterWorkSpeed`, `Title "Skeleton Carpenter"`; `WorksAnything` and `Works(Intern, Craft)` stay **false**: the intern doesn't craft)
- Modify: `Assets/_Game/Scripts/Gameplay/Minions/MinionBrain.cs` (targets the bench via `CoffinBench.Active.ClaimSpot`; stands at `WorkSpotN`; overtime: like haulers, never clocks out at the grace)
- Modify: `Assets/_Game/Scripts/Gameplay/Minions/MinionSpawner.cs` (spawns carpenters; tint; plain skeleton prefab with a hammer, `MinionSetup` adds the KayKit hammer seat; `MinionAnimator` reuses the `Chop` state for sawing)
- Test: `Assets/_Game/Tests/EditMode/MinionJobTests.cs` (add), `Assets/_Game/Tests/PlayMode/CarpenterSceneTests.cs`

**Interfaces:**
- Consumes: `CoffinBench.ClaimSpot/ReleaseSpot/IsWorkable/ApplyWork` (Task 3).
- Produces: `MinionRole.Carpenter`. The overtime rule becomes "Haulers and Carpenters ignore the grace" (`MinionBrain`'s clock-out check; one helper `MinionJobs.WorksThroughOvertime(role)`).

- [ ] **Step 1: Write the failing tests:**
  - EditMode `MinionJobTests.Carpenter_OnlyCrafts_CarriesNothing_WorksThroughOvertime`; `Intern_DoesNotCraft`.
  - PlayMode `CarpenterSceneTests.CarpenterWorksTheBench_CrateDrops_HaulerShipsIt` (1 carpenter, 1 zombie, inputs on the table, then `Contract` rises).
  - PlayMode `CarpenterSceneTests.CarpenterKeepsCraftingThroughOvertime` (past the grace: not off duty while `IsWorkable`; goes off duty once nothing is workable).
  - PlayMode `CarpenterSceneTests.TwoCarpenters_OneSpot_SecondWaits` and `SecondWorkbench_BothWork`.
- [ ] **Step 2: Run them to see them fail.** Run: EditMode `MinionJobTests`, PlayMode `CarpenterSceneTests`. Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** PlayMode `CarpenterSceneTests|OvertimeSceneTests|MinionAnimTests|SmelterSceneTests` and EditMode `MinionJobTests|OvertimeTests`. Expected: all pass.
- [ ] **Step 5: Checkpoint** (no commit).

### Task 5: Bench Supply routing

**Files:**
- Modify: `Assets/_Game/Scripts/Gameplay/Minions/DeliveryRules.cs` (`DeliveryStop.Bench` appended; `Plan` gains bench room)
- Modify: `Assets/_Game/Scripts/Gameplay/Minions/MinionBrain.cs` (a third set-down stop)
- Test: `Assets/_Game/Tests/EditMode/MinionJobTests.cs` (routing), `Assets/_Game/Tests/PlayMode/CarpenterSceneTests.cs`

**Interfaces:**
- Consumes: `CoffinBench.WantsWood/WantsIngot` and its room (Task 3); `SmelterCore.FuelBudget`.
- Produces: the routing order. With `BenchSupply` ≥ 1 and the bench accepting:
  - **wood** goes to the smelter first while `FuelBudget > 0` (the Stoker rule unchanged), then to the bench while it has wood room;
  - **ingots** go to the bench while it has ingot room;
  - everything else, and everything in overtime, goes to the portal.

  Without `BenchSupply`, nothing goes to the bench. Routing within one load counts what that load already sends, as the Stoker does.

- [ ] **Step 1: Write the failing tests:**
  - `Routing_WoodFeedsTheSmelterFirst_ThenTheBench`
  - `Routing_IngotsToTheBench_WhileRoom_ElsePortal`
  - `Routing_NoBenchSupply_NothingToTheBench`
  - `Routing_Overtime_AllToPortal`
  - `Routing_MixedLoad_CountsItself`
  - PlayMode `BenchSupplyHaulerFeedsTheBench`
- [ ] **Step 2: Run them to see them fail.**
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** EditMode `MinionJobTests` and PlayMode `CarpenterSceneTests|SmelterSceneTests` (the Stoker test unchanged). Expected: all pass.
- [ ] **Step 5: Checkpoint** (no commit).

### Task 6: The upgrade nodes on the web

**Files:**
- Modify: `Assets/_Game/Editor/GreyboxSetup.cs` (after the smelter chains, ~line 149; links and hard requirements; `UpgradeBranch.Tools` area, the Wilds side, next to the smelter)
- Modify: `Assets/_Game/Editor/TreeIcons.cs` (icon keys `CoffinBench`, `Carpenter`, `CoffinCrate`)
- Test: `Assets/_Game/Tests/EditMode/UpgradeContentTests.cs`, `TreeWebLayoutTests` (counts)

**Interfaces:**
- Consumes: the stats (Task 1).
- Produces (ids are stable, so saves rely on them). The prices below are starting values before `StretchPrice`; Task 7 tunes them.

  | Id | Name | Resource | Starting prices | Effect | Requires |
  |----|------|----------|-----------------|--------|----------|
  | `Upgrade_CoffinBench` | Build the Coffin Bench | Wood | 60 | `CoffinBenchBuilt` +1 | Build the Smelter |
  | `Upgrade_Carpenter[_2.._5]` | Skeleton Carpenter I-V | Power | 300, 700, 1400, 2600, 4500 | `MinionCarpenters` +1 | the bench |
  | `Upgrade_BriskCarpenters[_2,_3]` | Brisk Carpenters I-III | Power | 400, 900, 1800 | `CarpenterMoveSpeed` +15% | Carpenter I |
  | `Upgrade_SteadyHands[_2,_3]` | Steady Hands I-III | Power | 500, 1100, 2200 | `CarpenterWorkSpeed` +25% | Carpenter I |
  | `Upgrade_SharperSaws[_2.._5]` | Sharper Saws I-V | Metal | 40, 80, 140, 220, 320 | `CraftSpeed` +30% | the bench |
  | `Upgrade_MassProduction[_2.._5]` | Mass Production I-V | Wood | 80, 160, 300, 520, 850 | `CoffinsPerCraft` +1, +2, +4, +8, +16 (N up to 32) | the bench |
  | `Upgrade_SecondWorkbench` | Second Workbench | Metal | 150 | `CoffinSpots` +1 | Sharper Saws I |
  | `Upgrade_BenchSupply` | Bench Supply | Power | 600 | `BenchSupply` +1 | the bench, Zombie Hauler I |
  | `Upgrade_LumberStockpile` | Lumber Stockpile | Wood | 70 | `CoffinKeep` +1 | the bench |

  That is 25 new nodes, so **192 becomes 217**. Diamonds (big moments): the bench and Carpenter I.

  > **Note (Task 7 retune, 2026-11-26):** the table above is the starting point, not the shipped content. Task 7 retuned Mass Production to **+1, +1, +1, +3, +30** `CoffinsPerCraft` (2, 3, 4, 7, 37 coffins a craft), its prices to 40, 80, 130, 190, 340 Wood before the stretch (**MP V 340 Wood**, 390 after), and the price stretch to **cap 3.5 / MW 0.05** (it was 4.5 / 0.1). The carpenter, Brisk, Steady Hands, Sharper Saws and Bench Supply prices moved too; the final prices are in `GreyboxSetup.CreateDefaultContent` and CLAUDE.md's "The Coffin Contract" section.

  The copy, one line each: "A bench in the yard. Two wood and an ingot make a coffin." / "+1 Skeleton Carpenter: works the bench, all night and through overtime." / "+30% crafting speed." / "Each craft makes more coffins." / "A second spot at the bench." / "Zombies bring wood and ingots to the bench." / "What's on the bench keeps till tomorrow night."

- [ ] **Step 1: Write the failing test:** update `UpgradeContentTests` to expect 217 nodes and the hard requirements above (`CoffinBench_NeedsTheSmelter`, `BenchNodes_NeedTheBench`, `BenchSupply_NeedsAZombie`). The web checks must still pass: no overlap, symmetric links, no crossings, all reachable.
- [ ] **Step 2: Run it to see it fail.** Run: EditMode `-testFilter UpgradeContentTests`. Expected: FAIL (192 ≠ 217).
- [ ] **Step 3: Implement** the nodes, then rebuild content and the scene (`GreyboxSetup.BuildGreyboxScene` in batch) and the tree icons.
- [ ] **Step 4: Run** EditMode in full. Expected: all pass. Write the tree shots (`TreeWebShotTests`) to check the Tools/Wilds sector by eye.
- [ ] **Step 5: Checkpoint** (no commit).

### Task 7: The sim, the balance tests and the retune

**Files:**
- Modify: `Assets/_Game/Scripts/Gameplay/Progression/ProgressionSim.cs` (a real `CoffinCore`; the class summary documents the model)
- Modify: `Assets/_Game/Scripts/Gameplay/Progression/SimPacing.cs` (`AllOwnedMinute`)
- Modify: `Assets/_Game/Editor/ProgressionSimMenu.cs` (`BatchTune` prints Contract at 120/180/240/300/360 min and the all-owned minute)
- Modify: `Assets/_Game/Editor/GreyboxSetup.cs` (retuned prices, `PriceStretch*` constants, and the Task 6 prices)
- Test: `Assets/_Game/Tests/EditMode/BalanceTests.cs`, `ProgressionSimTests.cs`

**Interfaces:**
- Consumes: everything above.
- Produces: `NightResult.Contract`, `NightResult.CoffinsMade`, and `SimPacing` results `WinMinute` and `AllOwnedMinute`.
- The model (decided here):
  - **Inputs:** each night's ingots and Wood-only loot that the smelter's fuel budget leaves over. Before Bench Supply, the player puts on the bench `BenchShare = 0.5` of the night's ingots and spare wood (a sim constant). With Bench Supply, `DeliveryRules`' order applies, up to the caps, refilled as crafts consume them.
  - **Work:** carpenters work from nightfall to the end of overtime, at `CarpenterWorkSpeed × CraftSpeed` per spot, up to `CoffinSpots`. The player crafts by hand at `HandSpeed × CraftSpeed` only in overtime, after their own stack is in and before `ClockOff`. Crates ship if a zombie or the player hauls them before the overtime cap; otherwise they are lost like loot.
  - **The win:** the first night whose `Contract ≥ 6969`.

- [ ] **Step 1: Write the failing tests:**
  - `BalanceTests.FullGameWinsAfterAboutFiveHours` now reads the contract: median 270-330, every seed ≤ 390.
  - New `BalanceTests.WinComesShortlyAfterTheWholeTree`: for each seed 1-10, `WinMinute - AllOwnedMinute` is within [0, 30]. If the tree isn't all owned at the win, the test fails and names the unowned nodes.
  - Keep `NoLongDroughts` (≤2 dry nights, full game).
  - `ProgressionSimTests.Sim_BenchCraftsFromTheNightsIngots`, `Sim_NoCarpenter_PlayerCraftsInOvertime`, `Sim_CratesUnhauledAreLost`.
- [ ] **Step 2: Run them to see them fail.** Run: EditMode `-testFilter BalanceTests|ProgressionSimTests`. Expected: FAIL.
- [ ] **Step 3: Implement the model, then tune** with `scratchpad\tune.ps1` (extend it to parse Contract). The levers, in order: Mass Production amounts, `CraftWork`, the carpenter prices and count, the bench-node prices, then `PriceStretch`/`PriceStretchCap`.

  The goal shape: the contract is mostly made after the tree's last nodes, so its last ~10% comes from Mass Production V and the full crew. If the sim wins **before** owning the tree by more than a node or two, either raise `contractTarget`'s cost per coffin (`CraftWork`, lower Mass Production) or make the late nodes cheaper; never change 6,969.
- [ ] **Step 4: Run** EditMode in full. Expected: all pass. Record the new medians (win, dry, busiest day, all-owned minute, overtime %, Power lost) for the docs.
- [ ] **Step 5: Checkpoint** (no commit).

### Task 8: The HUD line, the ending and the newsletter

**Files:**
- Modify: `Assets/_Game/Scripts/UI/GreyboxHud.cs:953-967` (the contract line, `WinLine`)
- Modify: `Assets/_Game/Scripts/Gameplay/Newsletter.cs` (a contract progress line in the shift summary once the bench is built; the Necromancer's message the night the bench is bought; Special Announcement on the win)
- Modify: `Assets/_Game/Scripts/Gameplay/NewsletterTips.cs` (+2 tips: full game only, after the smelter)
- Modify: `Assets/_Game/Scripts/Gameplay/Audio/GameAudio.cs:441` (unchanged logic; it reads `HasWon`)
- Test: `Assets/_Game/Tests/PlayMode/HudPolishTests.cs`, `NewsletterTests.cs`, `OnboardingSceneTests.cs:1569`

**Interfaces:**
- Consumes: `GameSession.Contract`, `HasWon`, `CoffinBenchBuilt`.
- Produces this copy. It is my draft; the owner reviews it, so keep it in one place: `ContractCopy` constants in `GreyboxHud`/`Newsletter`.
  - HUD (under the wallet, only once the bench is built): `"Coffins 128 / 6,969"`. Use `NumberFormat` with thousands separators, rebuilt only when the count changes.
  - Win line: `"Contract fulfilled: 6,969 coffins. Afterlife Necromancer Industries thanks you for completing your free trial, {name}. You are released. (Terms may renew.)"`
  - Newsletter, the bench night: `"Sales has signed us to a bulk order. 6,969 coffins. You'll find a bench in the yard. Your free trial ends when the order ships."`
  - Shift summary row: `"Coffins shipped tonight: N"` and `"Contract: N / 6,969"`.
  - Tips: `"Two wood and an ingot make a coffin. Set them on the bench and get sawing."` and `"Carpenters work the bench through overtime. Haulers will take the crates in."`

- [ ] **Step 1: Write the failing tests:**
  - `HudPolishTests.ContractLine_ShowsOnceTheBenchIsBuilt_AllocatesNothing`.
  - `NewsletterTests.Summary_ShowsTheContract`, `Tips_ContractTipsAreFullGameOnly`, and `NoCopySaysTheOldCompanyName` (still).
  - Update the `OnboardingSceneTests` win-line assertion to the new copy.
  - `ClockOffTests.Report_FitsTheScreen_720pTo1440p` still fits.
- [ ] **Step 2: Run them to see them fail.**
- [ ] **Step 3: Implement.** Check that every new character is in `TitleSetup.MenuCharacters` (the paper uses TMP fonts) and rebuild the font assets if one is not.
- [ ] **Step 4: Run** PlayMode `HudPolishTests|NewsletterTests|OnboardingSceneTests|ClockOffTests|ReportShotTests` (shots for the owner). Expected: all pass.
- [ ] **Step 5: Checkpoint** (no commit).

### Task 9: The whole-game check and the docs

**Files:**
- Modify: `CLAUDE.md` (a "Coffin Contract" section in the smelter's style: rules, stats 68-76, nodes, routing, the win, the sim medians. Update the intro paragraph's win sentence, "Winning is lifetime Power", and the ~5-hour Tuning paragraph)
- Modify: `Tests/PlayMode/LateGameStressTests.cs` (the bench is built, fed and worked by carpenters in the stress setup; `LateGameSetup` gains `FeedBench`)
- Modify: `Scripts/Gameplay/Dev/PlaytestRecorder.cs` (a `coffinsShipped` event; Contract in `nights.json`)

- [ ] **Step 1:** Run all of EditMode and PlayMode. Expected: 0 failures (the same skips as today plus none new).
- [ ] **Step 2:** Run `LateGameStress_EverythingUnlocked` and the Windows bench (`run_perf.ps1 -tag coffins`). Expected: p99 and max ≤ 16.67 ms in the editor lock; the bench has no new spikes against `Review/perf/bench_windows_*` from the optimization branch.
- [ ] **Step 3:** Rebuild the playtest exe (`BuildWindowsPlaytest`) so the owner's next session records the contract.
- [ ] **Step 4:** Update `CLAUDE.md` and the memory note `balance-targets.md` (the win is the contract now).
- [ ] **Step 5: Hand over** to the owner: the shots (`Review/coffins/`, tree, report), the sim medians, the copy to review, and the open question of the demo. Commit only on the owner's word.
