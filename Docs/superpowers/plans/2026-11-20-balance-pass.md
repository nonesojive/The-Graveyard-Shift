# Balance Pass Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** the full game wins at about 2 hours, the demo ends at about 20 minutes, the starting yard holds 12 graves, and tests lock that pacing.

**Architecture:** first extend the plain-C# `ProgressionSim` so it earns Wood and Metal the way the game does: trees, ore, the smelter, loggers and miners. Then tune the content numbers in `GreyboxSetup.CreateDefaultContent` against the long-run sim. Finally pin the pacing in `BalanceTests`.

**Tech Stack:** Unity 6000.3.8f1, C#, NUnit EditMode tests, batch-mode Unity (`-executeMethod`, `-runTests`).

**Spec:** `Docs/superpowers/specs/2026-11-20-balance-pass-design.md`

## Global Constraints

- **Time targets:** full-game win at 110-130 min (median over seeds 1-10); demo end (every node the demo sells owned) at 17-23 min.
- **Measuring time:** minutes = sum of (night timer + 45 s) per night, the `ProgressionSimMenu.LongRun` convention. The sim's efficiency stays 0.7.
- **Starting yard:** `GameConfig.startYardPlotCap` = 12. The yard's layout (29 cells, `YardPlotsArePinned`) is unchanged: that test keeps pinning the 29 positions but stops asserting cap == 29.
- **Existing `BalanceTests` stay green:** buy after night 1; helper or tool by night 2; More Plots by night 2 (or its replacement, see Task 2); the demo/full opening match; every helper kind in the demo.
- **Content is data:**
  - Numbers live in `GreyboxSetup.CreateDefaultContent`, which rewrites the assets on every scene build. Never hand-edit those assets.
  - Every node is bought once (`UpgradeNodeTests`).
  - `StatId` is append-only.
- **No new mechanics.** Gameplay code is unchanged except where a number must move into config.
- **Process:**
  - Unity runs in batch mode, one process at a time, and only on this project. Never pass `-nographics` to captures.
  - No commits; the owner commits.
  - After content changes, rebuild with `-executeMethod GraveyardShift.EditorTools.VisualReview.BatchBuildAndCapture -reviewLabel balance -quit`, which also rewrites the content.

## Review Focus

1. **Seed spread:** one lucky seed hits 2 h while others never win. Test the median *and* require every seed of 1-10 to win by 150 min.
2. **Dead nodes:** with the yard capped at 12, any More Plots node beyond 12 does nothing, and the greedy sim would still buy it. Test that no yard-plot node raises PlotCount past the cap.
3. **The demo cap hides the climb:** the demo's prices are the full game's, so tuning the late game must not stretch the demo's 20 minutes. The demo test runs on the same content.
4. **Sim blind spots:** a node the sim never buys may be broken or unaffordable. Report the sim's never-bought nodes in the long-run output, and test that every node it can model is bought by the win.
5. **Floating-point overflow and odd values:** costs or Power go huge and `NumberFormat.Short` shows nonsense. Test that the highest node cost and the win threshold sit below 1e12, and that every cost is positive and finite.

---

### Task 1: The sim earns Wood and Metal the way the game does

**Files:**
- Modify: `Assets/_Game/Scripts/Gameplay/Progression/ProgressionSim.cs`
- Modify: `Assets/_Game/Editor/ProgressionSimMenu.cs` (`LongRun`: per seed, add a "never bought" list and the minute the demo or the tree ran out)
- Test: `Assets/_Game/Tests/EditMode/ProgressionTests.cs` (or a new `ProgressionSimTests.cs`)

**Interfaces:**
- Produces:
  - `ProgressionSim.NightResult` gains `WoodFromTrees`, `MetalFromOre`, `IngotsSmelted` (int/double), for the report and tests.
  - `ProgressionSim.Settings` keeps its fields; add only what a new work model needs, with defaults in `Settings.Default`.
- Consumes: today's content. Trees:
  - the yard's nine dead trees, which stay broken for the run;
  - the district forests' respawning `Node_*` breakables;
  - the mines' `Node_IronVein`/`RichIronVein` (each drops `Loot_IronOre`).

  Read their work and drops from the `Breakable` prefabs or `DistrictKit`, the same way the game does. Smelter rules come from `SmelterCore`/`SmelterIntake` (8 ore and 8 fuel, 6 s / `SmeltSpeed`, crucibles, 3 Metal an ingot, contents lost at clock-off unless `SmelterKeep`).

- [ ] **Step 1: Write the failing tests**
  - `SimFellsYardTreesOnce`: with no districts open, the yard's trees pay Wood once over the run, not every night.
  - `SimMinesOreWithAPick`: with the Ore district open and a pickaxe, `MetalFromOre > 0`.
  - `SimSmeltsWhenBuilt`: with Build the Smelter owned and ore and wood coming in, `IngotsSmelted > 0`, and Metal per ore is above 1.
  - `SimBuysSmelterNodes`: the shopper no longer skips smelter nodes (this replaces `SimNeverBuysSmelterNodes`; delete that test and the `IsSmelterNode` skip in `Shop`).
  - `LoggersAndMinersWork`: owning Logger I or Miner I raises that night's Wood or Metal over a run without it, on the same seed.
- [ ] **Step 2: Run them; they fail.** `-runTests -testPlatform EditMode -testFilter ProgressionSim`.
- [ ] **Step 3: Implement.** Model each worker's night as today:
  - the next nearest target, its work time divided by power × swing, then walking and hauling;
  - the player takes graves first, then trees and ore once owning the tool;
  - loggers and miners only do their own job and leave the loot, which zombies or overtime haul, as for diggers;
  - the smelter turns ore plus fuel into ingots over the night's remaining time, up to its capacity.

  Keep it simple and documented in the class summary. Remove the "not modelled" caveats that no longer hold.
- [ ] **Step 4: Run the tests; they pass**, and the existing `BalanceTests` still pass.
- [ ] **Step 5: Run the long run** (`BatchLongRun -simNights 150 -simSeeds 10`, plus `-simDemo`) and write the numbers in the task report as the new baseline. No content changes yet.

### Task 2: Tune the content to the targets

**Files:**
- Modify: `Assets/_Game/Editor/GreyboxSetup.cs` (`CreateDefaultContent`, `DistrictBranch`, chain prices, `winPowerThreshold`, `startYardPlotCap`)
- Modify: `Assets/_Game/Scripts/Data/GameConfig.cs` (only defaults, if any must move)
- Modify: `Assets/_Game/Tests/PlayMode/SmelterSceneTests.cs` (`YardPlotsArePinned`: keep the 29 pinned positions; assert the generator's layout, not cap == 29)

**Interfaces:**
- Consumes: Task 1's sim and `LongRun`.
- Produces: the tuned content; `Docs/progression_long.txt` (full game) and `Docs/progression_long_demo.txt`.

- [ ] **Step 1:** Set `startYardPlotCap` to 12. Make sure `FitYardPlotCap` only lowers it and never raises it.
- [ ] **Step 2:** Re-purpose the More Plots chain so nothing raises PlotCount past the cap. Either cap the chain at 12 with fewer, cheaper nodes and make the next nodes the bridge into the first district, or something equivalent. Keep a Wood buy available by night 2: `BalanceTests.MorePlotsByNight2` must hold, or be renamed to the node that replaces it, with the same intent.
- [ ] **Step 3:** Iterate prices against the long run until the Global Constraints' time targets hold on seeds 1-10. Levers:
  - district unlock, plot and tier costs;
  - chain base cost and growth;
  - the late Power multipliers and grave or district tiers, so income keeps climbing;
  - `winPowerThreshold`, set where the median crosses about 120 min.

  Record each iteration's medians in the task report (one line each).
- [ ] **Step 4:** Rebuild the content (the batch capture command) and run the full EditMode suite and PlayMode `SmelterSceneTests|ClockOffTests`. All green.

### Task 3: Pin the pacing with tests and update the docs

**Files:**
- Modify: `Assets/_Game/Tests/EditMode/BalanceTests.cs`
- Modify: `CLAUDE.md` (Economy, Pacing, The upgrade tree, Tuning sections: new numbers, the long-run tool, the start yard of 12)

- [ ] **Step 1: Write the tests.** Seeds 1-10, full game, 300 nights max:
  - `FullGameWinsAtAboutTwoHours`: median win minute in [110, 130], and every seed wins by 150.
  - `TreeIsMostlyBoughtByTheWin`: at the win, at least 90% of the nodes the sim can buy are owned.
  - `NoLongDroughts`: before the win, never more than 2 nights in a row without a purchase.
  - `DemoEndsAtAboutTwentyMinutes`: median minute the last demo node is bought in [17, 23].
  - `NoYardPlotNodeGoesPastTheCap`: every node that adds PlotCount, summed with the base, stays at or under `startYardPlotCap`.
  - `CostsAreSane`: every node cost is finite and positive, the highest is below 1e12, and `winPowerThreshold` is below 1e12.
- [ ] **Step 2: Run them; they pass on the tuned content.** If any fails, go back to Task 2's levers, not to the test bounds.
- [ ] **Step 3:** Update `CLAUDE.md`, and run the full EditMode suite once more.
