# Deadwood Thicket Greybox Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Move Deadwood Thicket into slot 3 (north-east of the yard, right of the Potter's Field) as a greybox: a real outline, gate, path, 40 tree spots and its own cart stop, with plain blocks for the shacks, log stacks and hollow tree.

**Architecture:** The layout asset is the data (`MapLayoutDefaults` writes it); the thicket gets its own builder function like `PottersField()`, reusing `FieldLayout.Paths`/`Scatter` for its path and tree spots. A new `Editor/DistrictGreybox.cs` builds the stand-in blocks from layout sites. Content (`DistrictContent`, `CoreLoopContent`, `en.csv`) moves to 40 trees: 12 open + four More Trees nodes of +7.

**Tech Stack:** Unity 6000.3.8f1, C#, NUnit EditMode/PlayMode, batch runs via `Tools/unity-batch.sh`.

**Spec:** `Docs/superpowers/specs/2026-12-08-deadwood-thicket-greybox-design.md`

## Global Constraints

- Thicket outline about 30 x 52 m, floor 0, within (5,20)-(36,72), west edge on the Potter's Field's east edge: (5,22) (10,20) (29,20) (36,30) (36,62) (28,72) (10,72) (6,60) (9,42).
- Gate at (24, 0, 20), opening south onto the spur.
- 40 tree spots; Open gives 12; four More Trees nodes of +7 each (ranks 2, 3, 4, 5). Tree mix unchanged (sapling 3, medium 2, large 1, pine 1).
- Hollow tree block at about (22, 65), 5 m wide, 12 m tall; two shacks about 5 x 3.5 m with a log-stack block each, beside the path.
- Its own cart stop, id **`Forest`** (keeps the id the cart tests use), just inside the gate at about (17, 25), serving only `DeadwoodThicket`; a new stop **`Grove`** at the old forest stop (75, 0, 0) serves `HollowGrove`, with the old forest tracks. Six stops in all.
- Greybox only: palette toon primitives, no new imports, no dressing; every block named for what it stands in for.
- Batch Unity only through `Tools/unity-batch.sh`; never `-nographics`; back up and restore `ProjectSettings/ProjectSettings.asset` around every run; never commit it. Player text only through `en.csv` keys; rerun `LocalizationTools.BuildPseudo` after an `en.csv` change.
- Commit messages end with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.

## Review Focus

1. A tree spot on the cart track or inside a shack/hollow tree: workers can't reach it or it pokes through. Pinned by Task 1's clearance test and Task 4's reach test.
2. The gate leaves (swing inward, 100 deg, hinged at x +-2.2) sweeping across the new track: pinned by the existing rail-vs-leaf build test, rerun in Task 3.
3. Tree spots in the strip where the thicket meets the Potter's Field's bank (a tree half over a 1 m drop): pinned by Task 1's edge-margin assertion (each spot's 2.5 m box inside the outline).
4. Hollow Grove losing its cart when the `Forest` stop moves: pinned by Task 1's stop test (`Grove` serves it, depot destination, its old tracks).
5. The More Trees chain's upgrade cards saying the wrong count: pinned by extending `GraveDistrictCards_SayHowManyGravesTheyGive` to forests and mines in Task 2.

---

### Task 1: The thicket's layout

**Files:**
- Modify: `Assets/_Game/Editor/MapLayoutDefaults.cs` (new `DeadwoodThicket()` replacing its `Nodes(...)` call; `Stops`; sites)
- Test: `Assets/_Game/Tests/EditMode/MapLayoutTests.cs`

**Interfaces:**
- Produces: layout entry `DeadwoodThicket` with `outline`, `gate`, `paths` (one path), 40 `nodeSpots` (y 0), `landmark` = the hollow tree's foot; sites `ThicketShackA`, `ThicketShackB`, `ThicketLogsA`, `ThicketLogsB` (`SiteEntry` position, yaw, size); stops `Forest` (serves DeadwoodThicket) and `Grove` (serves HollowGrove). Constants `ThicketTrees = 40`, `ThicketTreeFootprint = new Vector2(2.5f, 2.5f)`, `ThicketGap = 1.2f`, `ThicketSeed`.

- [ ] **Step 1: Write the failing tests** in `MapLayoutTests`:
  - `DeadwoodThicket_HasItsShape`: outline bounds within x 4..37, z 19..73; floor 0; gate (24, 0, 20) +-0.5; one path starting within 3 m of the gate, ending within 6 m of the landmark; landmark within 3 m of (22, 65).
  - `DeadwoodThicket_TreeSpots_AreClear`: 40 spots; each spot's 2.5 m box inside the outline (`Outline.BoxInside`); each at least `pathWidth/2 + 1.25` m from the path, 4 m from the gate, 3 m from every segment of the `Forest` track, clear of each site's box and 3.5 m from the landmark; spots at least 3.7 m apart.
  - Update `Stops`' expectations: 6 stops; `["Forest"] = { "DeadwoodThicket" }`, `["Grove"] = { "HollowGrove" }`; both depot-bound with an early track ending within 3 m of the east drop (21.5, 9.5).
  - Update `EveryNodeAndStationSpot_IsInsideItsDistrict`: DeadwoodThicket 40, the other three 9.
- [ ] **Step 2: Run and see them fail.** `Tools/unity-batch.sh 30 -batchmode -projectPath "$PWD" -runTests -testPlatform EditMode -testFilter "MapLayoutTests" -testResults <ws>/t1-red.xml -logFile <ws>/t1-red.log`. Expected: the new and updated tests FAIL (shape, 9 spots, 5 stops).
- [ ] **Step 3: Implement** `static MapLayout.DistrictEntry DeadwoodThicket()`: `District("DeadwoodThicket", DistrictKind.Forest, Footprint.Shallow, 0f, new(24, 0, 20), P(...))`; landmark (22, 0, 65); one path via `FieldLayout.Paths(outline, gate+2 m inward, new[]{ landmark }, ThicketSeed)` at width 2.5; sites for the two shacks beside the path (about (29,35) and (13,47), yaw facing the path) and a log block beside each; tree spots from `FieldLayout.Scatter(outline, ThicketTreeFootprint, ThicketGap, ThicketTrees, keepOff, discs, ThicketSeed)` with keep-offs = the path, gate-to-stop strip and the `Forest` track (half-width 1.5) and discs = landmark (3.5 + 2.5), each site (half its diagonal + 1); store as `Vector3(x, 0, z)`. Stops: `Forest` = track `(17,0,25) (24,0,23) (24,0,12) (26,0,10) (33,0,10)`, early `(17,0,25) (24,0,23) (24,0,14) (21.5,0,9.5)`; `Grove` = the old `ForestStop` + `RoadToDepot`/`RoadToDrop`. Adjust points only if a clearance test or the rail-leaf test needs it; ledger any change.
- [ ] **Step 4: Run the tests.** Same command. Expected: MapLayoutTests all PASS (and `LayoutChecks` problems empty).
- [ ] **Step 5: Commit** `MapLayoutDefaults.cs`, `MapLayoutTests.cs` ("Deadwood Thicket layout: slot 3, gate on the spur, 40 tree spots, its own cart stop").

### Task 2: Forty trees in the content

**Files:**
- Modify: `Assets/_Game/Editor/DistrictContent.cs` (row node count per district), `Assets/_Game/Editor/CoreLoopContent.cs` (Open 12; More Trees as a chain), `Assets/StreamingAssets/Localization/en.csv` (+ `qps.csv` regenerated)
- Test: `Assets/_Game/Tests/EditMode/LandWebTests.cs`, `Assets/_Game/Tests/EditMode/DistrictContentTests.cs`

**Interfaces:**
- Consumes: the 40 spots from Task 1.
- Produces: `District_DeadwoodThicket.nodeCount == 40`; nodes `Upgrade_OpenDeadwoodThicket` (districtAmount 12), `Upgrade_DeadwoodThicketMoreTrees`, `_2`, `_3`, `_4` (Nodes, +7, ranks 2..5, each needing Open and the previous one, family "Deadwood Thicket: More Trees"). Other forests and mines keep 9 / +3.

- [ ] **Step 1: Write the failing tests.**
  - `LandWebTests.TheWeb_Has374Nodes_...` (rename from 371; message adds "three more More Trees nodes for the thicket, 2026-12-08"); Land 53 ("14 Open + 27 Plots + 5 Older Dead + 7 More").
  - `MoreTreesAndRicherVeins_...`: split the thicket out: four nodes of 7 at ranks 2..5, unlock 12 + 4 x 7 = `nodeCount` 40; the other three as before.
  - `DistrictContentTests.GraveDistrictCards_SayHowManyGravesTheyGive` → `DistrictCards_SayHowManyTheyGive`: also forest and mine `Unlock` and `Nodes` cards must contain `districtAmount`.
- [ ] **Step 2: Run** `-testFilter "LandWebTests|DistrictContentTests"` after `GreyboxSetup.BatchCreateDefaultContent`. Expected: the new assertions FAIL (371, 50, 9, "6 trees").
- [ ] **Step 3: Implement**: a per-row node count in `DistrictContent` (thicket 40); in `CoreLoopContent` the thicket's row opens 12 and its More Trees is built with `C(...)` like the Plots chain (four ranks from `rank + 1`, capped at 5) when a district's more-node count is above 1; `en.csv`: "a forest with 12 trees to chop", "grows 7 more trees each night"; run `LocalizationTools.BuildPseudo`.
- [ ] **Step 4: Run** the same filter plus `UpgradeContentTests|UpgradeRankTests|TreeWebLayoutTests|LocKeyTests` after the content build. Expected: PASS.
- [ ] **Step 5: Commit** the code, tests, `en.csv`, `qps.csv` and the regenerated `Data/` assets this touches (not unrelated churn).

### Task 3: The greybox blocks in the scene

**Files:**
- Create: `Assets/_Game/Editor/DistrictGreybox.cs`
- Modify: `Assets/_Game/Editor/MapBuilder.cs` (call it for `DeadwoodThicket` beside the `FieldDressing.Dress` call)
- Test: `Assets/_Game/Tests/EditMode/MapSceneBuildTests.cs`

**Interfaces:**
- Consumes: layout sites `ThicketShackA/B`, `ThicketLogsA/B`, the thicket's `landmark` and `paths`.
- Produces: under `Graveyard/Map/Districts/.../DeadwoodThicket/Dressing/Greybox`: `Shack_A`, `Shack_B` (box 5 x 3 x 3.5 m on a palette wood copy, with a box collider), `LogStack_A`, `LogStack_B` (box about 3 x 1.2 x 1.5 m, collider), `HollowTree` (cylinder 5 m wide, 12 m tall, dark violet palette copy, collider), `Path` (a flat strip quad per segment at y 0.02, packed-earth palette, no collider) — `public static void DistrictGreybox.Build(Transform dressing, MapLayout layout, MapLayout.DistrictEntry e)`.

- [ ] **Step 1: Write the failing test** `DeadwoodThicket_GreyboxIsBuilt`: the five named blocks exist under the thicket's dressing, each with a collider and a renderer (path strips: renderer, no collider); the hollow tree's bounds about 5 m wide and at least 11 m tall, centred within 1 m of the landmark; no block's collider overlaps any node spot's 2.5 m box (`Physics.OverlapBox`); no light under it.
- [ ] **Step 2: Run** after `BuildGreyboxScene`: `-testFilter "MapSceneBuildTests.DeadwoodThicket_GreyboxIsBuilt"`. Expected: FAIL (no `Greybox` children).
- [ ] **Step 3: Implement** `DistrictGreybox.Build` with `GameObject.CreatePrimitive`, palette copies made once in `Art/Materials/Greybox/` (`M_Greybox_Wood`, `M_Greybox_HollowTree`, `M_Greybox_Path`), static flags like its siblings; hook it in `MapBuilder` for the thicket only.
- [ ] **Step 4: Run** `-testFilter "MapSceneBuildTests|OutlineFenceTests|GraveDigTests|SightLineTests"`. Expected: PASS, including the existing rail-versus-gate-leaf test with the new `Forest` track.
- [ ] **Step 5: Commit** (code, test, the three materials, the rebuilt `Graveyard.unity` and the regenerated map assets; revert the usual rebuild churn first).

### Task 4: Play checks

**Files:**
- Modify: `Assets/_Game/Tests/PlayMode/MapSceneTests.cs`, `Assets/_Game/Tests/PlayMode/CartSceneTests.cs` (only if a stop assertion breaks)

- [ ] **Step 1: Write the failing test** `DeadwoodThicket_AllFortyTrees_SpawnAndAreReachable`: grant Open + the four More Trees nodes; nightfall; 40 `Breakable`s of kind Wood inside the thicket's outline; each with a complete NavMesh path from `Portal.Active.BaseCentre` to within its work reach.
- [ ] **Step 2: Run** `-testPlatform PlayMode -testFilter "MapSceneTests.DeadwoodThicket_AllFortyTrees_SpawnAndAreReachable"`. Expected before Tasks 1-3: FAIL (9 spots); after: PASS. (Run it once with the More Trees nodes but no greybox if order allows; otherwise record that it passed first time as a ruling.)
- [ ] **Step 3: Run** `-testPlatform PlayMode -testFilter "MapSceneTests|CartSceneTests|DistrictGatePlayTests|GraveDigTests"`. Expected: PASS, including `Player_WalksThroughEveryOpenGate` and the forest-cart tests on the moved `Forest` stop (budget scales with track length). Fix the code, not a test's meaning; ledger any assertion change.
- [ ] **Step 4: Commit** the tests.

### Task 5: Hand-over

**Files:**
- Modify: `Assets/_Game/Tests/PlayMode/MapShotTests.cs` (a `DeadwoodThicketShots` Explicit test), `CLAUDE.md`

- [ ] **Step 1:** `DeadwoodThicketShots` writes `Review/map/deadwood_{gate,above,hollow}.png` (from the spur looking in; high over the slot; from the path toward the hollow tree), plus `_vs_concept` with `Docs/concepts/map-rework/07-deadwood-thicket.png`. Run it; look at every shot.
- [ ] **Step 2:** Full EditMode suite, then PlayMode `MapSceneTests|CartSceneTests|DistrictGatePlayTests|GraveDigTests|StationSceneTests`. Expected: green apart from the known worktree-only URP error (`FeedbackTests`), which is ledgered already.
- [ ] **Step 3:** `CLAUDE.md`: under The map (piece 4), a short "Deadwood Thicket (map rework, piece 2, greybox)" paragraph (slot, gate, 40 trees 12+4x7, the `Forest`/`Grove` stops, `DistrictGreybox`, the greybox-first flow and the target ring from the spec); update node counts (371 → 374, Land 50 → 53) and "five cart stops" → six.
- [ ] **Step 4:** `ReleaseBuilds.BuildWindowsSurvey` (60 min limit); confirm the exe exists.
- [ ] **Step 5: Commit and push** the branch (not `main`); the owner flies the survey build and signs off before any art.
