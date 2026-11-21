# Playtest Fixes Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** fix the owner's first-playtest notes and retune to the new start, demo cap and win floor; fix the four open critic items.

**Architecture:** Visual fixes go in the editor builders (`YardDressing`, `Atmosphere`, `CryptWorkshop`, `NecroVfx`, `SmelterSetup`, `DistrictKit`/`Atmosphere.DistrictLand`) and in small runtime components. The report is drawn in the HUD. Balance is content data in `GreyboxSetup.CreateDefaultContent`, tuned against `ProgressionSimMenu.BatchTune` and locked by `BalanceTests`.

**Tech Stack:** Unity 6000.3.8f1 URP, C#, NUnit EditMode/PlayMode, batch Unity.

**Spec:** `Docs/superpowers/specs/2026-11-20-playtest-fixes-design.md`

## Global Constraints

- **Rendering:** no new realtime lights (the two-light budget). Use emissive, fog, `GraveyardShift/GlowDecal`, palette copies. The shared palette is append-only.
- **WebGL budget:** about 220 loose loot items must not add per-item lights or expensive per-item particle systems.
- **Generated content:** the scene and assets are generated. Change the builders and rebuild with `-executeMethod GraveyardShift.EditorTools.VisualReview.BatchBuildAndCapture -reviewLabel <label> -quit`, never by hand. Never edit forge outputs (`Art/Prefabs/PF_*` from AssetForge, `SM_*`, `ArtPipeline/`) or the owner's models.
- **Ground:** any new ground renderer or material must keep the pit stencil (`GroundCutout.MarkGround`) and cast no shadows.
- **Plots:** the yard's 29 plot positions stay pinned (`YardPlotsArePinned`), and `startYardPlotCap` stays 12.
- **Content rules:** every node is single-buy. `StatId` is append-only. No new mechanics. The dig feel is not touched.
- **Unity process:** batch only, one Unity process at a time, on this project only, and only while no editor has it open. Never pass `-nographics` to captures.
- **Tests:** the full EditMode suite and PlayMode `SmelterSceneTests|ClockOffTests` stay green.
- **Commits:** none; the owner commits.

## Review Focus

1. **The loot cue on pooled `LootPickup`s.** It must reset when the pool reuses an object, never show on buried loot or on loot claimed by the portal base or hearth, and follow the crosshair highlight.
2. **The mailman's new spot.** It must be on the workshop floor, off the NavMesh-free path to the counter and the stairs, and he must still face the player and be reachable for E.
3. **The paper report on small and large screens.** 1280×720 up to 2560×1440: the text must not clip or overflow, and E, Esc and "File it away" all close it.
4. **Locked-district dressing after an unlock.** When a district opens, its dormant markers and meadow paint must not cover its plots. Its graves and stencils must work.
5. **Night-1 and demo-cap tuning.** The early `BalanceTests` targets must still hold, and the demo must still contain every helper kind, or the report must say plainly that it can't.

---

### Task 1: Pit visibility and loot glow

**Files:**
- Modify: `Assets/_Game/Editor/YardDressing.cs` (`GraveSet`: pit walls and floor materials, any floor fill)
- Modify: `Assets/_Game/Scripts/Gameplay/LootPickup.cs`
- Create: a small loot-cue component or shader property under `Scripts/Gameplay/` if needed
- Modify: `Assets/_Game/Editor/NecroVfx.cs` if the cue uses a shared effect
- Test: `Assets/_Game/Tests/PlayMode/` (new `LootCueTests`) and `GraveDigTests`

**Steps:**
- [ ] **Step 1: Diagnose why a dug pit is black.** Check the materials, shadows, `_ShadowFloor`, the stencil and the lantern. Write the cause in the report, with a before shot. Use the review capture: a dug grave from standing height, about 2 m away.
- [ ] **Step 2: Write the failing tests.**
  - `LooseLootShowsTheCue`: a spawned loose item has its cue on.
  - `BuriedLootHasNoCue`: buried loot has no cue.
  - `LootOnThePortalBaseHasNoCue`: loot resting on the portal base has no cue.
  - `PooledLootResetsItsCue`: release, then re-spawn as buried, and the cue is off.
- [ ] **Step 3: Implement.**
  - Pit materials read as dark earth, and loot in the pit is visible.
  - The loot cue: a faint green rim or outline plus a small glint, stronger under the crosshair (`PlayerVerbs`' current pickup target).
- [ ] **Step 4: Check it.** Rebuild, run the tests, capture `pit_dug.png` and `loot_field.png` (loot at 3, 8 and 14 m at night), and state plainly whether each reads.

### Task 2: The mailman's spot and the paper report

**Files:**
- Modify: `Assets/_Game/Editor/CryptWorkshop.cs` (`MailmanSpot`, about line 270)
- Modify: `Assets/_Game/Scripts/UI/GreyboxHud.cs` (`DrawReport`, about line 234), or a new `UI/ReportPaper.cs` used by it
- Test: `Assets/_Game/Tests/PlayMode/ClockOffTests.cs`

**Steps:**
- [ ] **Step 1: Write the failing tests.**
  - `MailmanStandsOnTheWayIn`: the spot is within about 1.5 m of the line from the doorway to the counter, on the floor, and at least 1.2 m clear of the counter's shop zone and the stair foot.
  - Keep the existing mailman and report tests green.
- [ ] **Step 2: Move the spot.** Rebuild the scene.
- [ ] **Step 3: Draw the report as a paper.** Masthead, issue and date line, columns, headings, a stamp, an HR form box; the existing copy is unchanged. It scales with the screen.
- [ ] **Step 4: Capture and check.** Capture the report at 1280×720 and 1920×1080 (render the HUD to a texture, or a play-mode capture) plus a view from the stair foot showing the mailman. Run the tests.

### Task 3: Night 1, demo cap 2, win floor 2 h

**Files:**
- Modify: `Assets/_Game/Editor/GreyboxSetup.cs` (base `NightLength`, `demoMaxDepth`, prices, win threshold)
- Modify: `Assets/_Game/Scripts/Data/GameConfig.cs` (defaults)
- Modify: `Assets/_Game/Tests/EditMode/BalanceTests.cs`
- Modify: `Assets/_Game/Scripts/Gameplay/Progression/SimPacing.cs` (if the flow metrics live there)
- Modify: `CLAUDE.md` (Tuning, Pacing, Tech > demo cap)

**Steps:**
- [ ] **Step 1: Change the tests to the owner's new targets. They fail first.**
  - `FirstNightDigsAboutThreeAndAHalfGraves`: over seeds 1-10, night 1's graves dug average 3.0-4.0 and crosses broken average 2.5-3.5.
  - `FullGameWinsAfterTwoHours`: the median win is at least 120, and every seed wins by 240. Longer is fine; flow matters more (owner).
  - `NoBigShoppingDays`: after night 3, no day buys more than 8 nodes (full game).
  - `DemoLastsAtLeastFifteenMinutes` (replaces `DemoEndsAtAboutTwentyMinutes`): the median is at least 15 and at most 45. A longer demo is fine; flow decides (owner).
  - Keep `NoLongDroughts` at 2 or fewer, `TreeIsMostlyBoughtByTheWin`, `NoYardPlotNodeGoesPastTheCap` and `CostsAreSane`.
  - The sim must report crosses broken per night if it doesn't already.
- [ ] **Step 2: Set the content.**
  - Set the base `NightLength` from the bare-hand dig and cross time. Write the arithmetic in the report.
  - Set `demoMaxDepth` to 2.
  - Retune prices with `BatchTune` until every test passes.
- [ ] **Step 3: Rebuild and run everything.** Rebuild, run the full EditMode suite and PlayMode, and update `CLAUDE.md`.

### Task 4: The four critic items

**Files:**
- Modify: `Assets/_Game/Editor/Atmosphere.cs` (moonlight, ground hues, split toning, district land and grass, crypt grime)
- Modify: `Assets/_Game/Editor/CryptWorkshop.cs` and/or `YardDressing.cs` (crypt dressing: base course, coping, moss, step candles)
- Modify: `Assets/_Game/Editor/YardDressing.cs` (`IronMaterial`: the cold ingot)
- Modify: the district dormant markers wherever `Atmosphere.DistrictLand` / `DistrictGrass` live
- Test: the existing suites; add `LockedDistrictDressingStaysOffPlots` (EditMode or PlayMode): no dormant marker within a plot cell of any district

**Steps:**
- [ ] **Step 1: Capture the before shots.** `VisualReview` (label `pass18_before`, or reuse `Review/pass17`).
- [ ] **Step 2: Implement the four items** with the spec's values as starting points. Locked districts' plots are painted as meadow until unlocked; check how the ground map is repainted on unlock, and repaint on unlock if needed.
- [ ] **Step 3: Rebuild and check.** Rebuild with label `pass18`, run the tests, and say per item whether it reads. Give the critic's pass-17 notes (`Review/pass17/critique.md`) as the bar.
