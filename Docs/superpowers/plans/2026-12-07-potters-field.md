# The Potter's Field Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Rebuild the district north of the start yard as the sunken, muddy Potter's Field with 40 graves in clumps between mud paths and a landmark tree, and hand the owner a survey build of it.

**Architecture:** The district stays layout data (`MapLayout` + `MapLayoutDefaults.Generate`) built by `MapBuilder` and dressed in the editor; the new pieces are a deterministic plain-C# path-and-scatter generator (`Core/Map/FieldLayout`), path and puddle data on `MapLayout.DistrictEntry`, and the sunken-floor case in `MapBuilder` (banks, an inside ramp, a hole in the outer ground). The rename comes first, on its own, so every later task uses the final ids.

**Tech Stack:** Unity 6000.3.8f1, URP, C#, NUnit EditMode/PlayMode, the project's `Tools/unity-batch.sh`.

**Spec:** `Docs/superpowers/specs/2026-12-07-potters-field-design.md`

## Global Constraints

- Ids: the north district is `PottersField`; today's south district is `SouthField`, display "South Field". No `OverflowRows` anywhere in code, data, keys or tests when done (CLAUDE.md history lines may keep it as history).
- The field: floorY **-1.0**; outline from the yard's north edge (z 15) to about z 72, keeping the shared edge with the Waiting List from (-40, 28) to (-36, 42); gate stays at (-9, 0, 15).
- 40 plots, every spot spaced for `Footprints.Of(Footprint.Plain)` (2.8 x 4.0 m); `baseGrave` Shallow, `liftedGrave` Plain; Open opens 12, a Plots chain of 4 nodes adds 7 each (placeholders).
- Landmark tree on a ~1.5 m rise at about (-17, 66).
- No new realtime lights (two only: lantern and portal). Glow through emission and `GlowDecal`.
- Every new ground material or ground renderer goes through `GroundCutout.MarkGround`.
- Player-facing text lives in `Assets/StreamingAssets/Localization/en.csv`; rerun the pseudo-language after any `en.csv` change (`-executeMethod GraveyardShift.EditorTools.LocalizationTools.BuildPseudo -quit`).
- Batch Unity only through `Tools/unity-batch.sh <minutes> ...` with `UNITY_MCP_DISABLE_BATCH=1`; never `-nographics`; never while an editor has the project open. Restore `ProjectSettings/ProjectSettings.asset` from a copy taken before each batch run and never commit it.
- Content and scene are generated: after code changes rebuild with `-executeMethod GraveyardShift.EditorTools.GreyboxSetup.BatchCreateDefaultContent -quit`, then `-executeMethod GraveyardShift.EditorTools.GreyboxSetup.BuildGreyboxScene -quit`.
- Commits end with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`, written with `-F` from a file without a BOM. Never rewrite `.cs` files with PowerShell `Get-Content -Raw`.

Test command shapes used below (run from the worktree root; `$S` = the session scratchpad):
- EditMode: `UNITY_MCP_DISABLE_BATCH=1 Tools/unity-batch.sh 30 -batchmode -projectPath "$PWD" -runTests -testPlatform EditMode -testFilter "<filter>" -testResults $S/em.xml -logFile $S/em.log`
- PlayMode: same with `-testPlatform PlayMode` and 40 minutes.
- Read results: `grep -o 'total="[0-9]*" passed="[0-9]*" failed="[0-9]*"' $S/em.xml | head -1`

## Review Focus

1. **A grave nobody can reach.** With all 40 open, every grave must have NavMesh within reach joined to the portal, including those beside the Waiting List's long ramp and on the tree's rise edge: `EveryGraveAndNodeIsReachableFromThePortal` covers it (Task 6).
2. **Seeing through the ground.** The outer ground's hole, the slab, the banks and the ramp must leave no gap where the sky or the void shows, from the yard and from inside the field: the build test's ray grid (Task 3).
3. **Pits under a sunken floor.** Graves at floor -1 dig down to about -1.9; the pit stencil and the dirt fill must work at that height: a dig in the field in Play mode opens a visible pit (Task 6).
4. **Carts on the ramp.** A cart leaving the moved `NorthGraves` stop climbs the ramp and reaches the portal without clipping the gate leaves or the banks: `CartSceneTests` plus the rail build test (Task 4).
5. **The rename leaves nothing behind.** Stale assets (`District_OverflowRows.asset`, `Upgrade_*OverflowRows*`, tree-layout cells) must be gone and the node count right: grep plus `UpgradeContentTests` (Task 1).

---

### Task 1: Rename the districts

**Files:**
- Modify: `Assets/_Game/Editor/MapLayoutDefaults.cs` (district factories, unlock order, `Stops`), `Assets/_Game/Editor/DistrictContent.cs:36-37`, `Assets/_Game/Editor/CoreLoopContent.cs:310-311,367,371-372`, `Assets/_Game/Editor/MapBuilder.cs:378-379` (`Landmarks`), `Assets/StreamingAssets/Localization/en.csv` (keys `district.overflowrows.*`, `upgrade.openoverflowrows.*`, `upgrade.overflowrowsplots.*`, `upgrade.overflowrowsolderdead.*`, and the `pottersfield` ones), `Assets/StreamingAssets/Localization/qps.csv` (regenerated), any other language CSV with those keys, every test file that names either id (`grep -rl "OverflowRows\|PottersField" Assets/_Game/Tests`).
- Delete: `Assets/_Game/Data/Districts/District_OverflowRows.asset(.meta)`, `Assets/_Game/Data/Upgrades/Upgrade_*OverflowRows*.asset(.meta)`, and any stale `PottersField` upgrade assets the rebuild does not rewrite.

**Interfaces:**
- Produces: district ids `PottersField` (north, first unlock, unlock index 1) and `SouthField` (south, unlock index 2); node ids `Upgrade_OpenPottersField`, `Upgrade_PottersFieldPlots[_N]`, `Upgrade_PottersFieldOlderDead`, `Upgrade_OpenSouthField`, `Upgrade_SouthFieldPlots[_N]`, `Upgrade_SouthFieldOlderDead`; Loc keys `district.pottersfield.name` = "Potter's Field", `district.southfield.name` = "South Field".

- [ ] **Step 1:** Rename in three passes so the two ids never collide: `OverflowRows` -> `TmpNorthField`, then `PottersField` -> `SouthField` (and the display string "Potter's Field" in the south row to "South Field"), then `TmpNorthField` -> `PottersField` (display "Potter's Field"). Same for lower-case keys (`overflowrows`, `pottersfield`). Keep the factory method names matching the ids (`PottersField()` north, `SouthField()` south).
- [ ] **Step 2:** Delete the stale assets listed above; rerun the pseudo-language build.
- [ ] **Step 3:** Rebuild content then the scene (Global Constraints commands).
Expected: both exit 0; `grep -rn "OverflowRows" Assets/_Game Assets/StreamingAssets | grep -v "\.meta"` prints nothing; `ls Assets/_Game/Data/Districts | grep -c Overflow` is 0.
- [ ] **Step 4:** Run EditMode, whole suite (filter omitted).
Expected: same pass count as before the task (700 passed, 0 failed on 2026-12-07), `UpgradeContentTests`, `LandWebTests`, `DistrictContentTests`, `LocKeyTests` green.
- [ ] **Step 5:** Run PlayMode `MapSceneTests|CartSceneTests|RaiseDeadSceneTests`.
Expected: all pass.
- [ ] **Step 6:** Commit: "Map rework: rename Overflow Rows to Potter's Field, the old Potter's Field to South Field".

---

### Task 2: The field's layout data (outline, paths, scatter, puddles, rise)

**Files:**
- Create: `Assets/_Game/Scripts/Core/Map/FieldLayout.cs` (plain C#, no UnityEngine object APIs beyond `Vector2`/`Mathf`)
- Modify: `Assets/_Game/Scripts/Data/MapLayout.cs` (`DistrictEntry` gains path and puddle data; `Merge` carries them), `Assets/_Game/Editor/MapLayoutDefaults.cs` (`PottersField()`), `Assets/_Game/Editor/LayoutChecks.cs` (or wherever `LayoutChecks` lives: new checks), `Assets/_Game/Editor/DistrictContent.cs` (row: plots 40), `Assets/_Game/Editor/CoreLoopContent.cs` (Land row: first 12, plotNodes 4, per 7)
- Test: `Assets/_Game/Tests/EditMode/FieldLayoutTests.cs` (new), `Assets/_Game/Tests/EditMode/MapLayoutTests.cs`

**Interfaces:**
- Produces on `MapLayout.DistrictEntry`:
  - `[Serializable] public class PathEntry { public List<Vector2> points = new(); public float width; }`
  - `public List<PathEntry> paths = new();`
  - `public List<Vector4> puddles = new();` (x, floorY, z, radius)
  - `public Vector2 rise; public float riseRadius;` (riseRadius 0 = none)
- Produces in `GraveyardShift.Core.Map.FieldLayout`:
  - `public static List<List<Vector2>> Paths(IReadOnlyList<Vector2> outline, Vector2 from, IReadOnlyList<Vector2> ends, uint seed)`: one winding polyline from `from` to each end (points every ~2 m, sideways wander a few metres, hashed from `seed`), each kept inside the outline.
  - `public static List<(Vector2 at, float yaw)> Scatter(IReadOnlyList<Vector2> outline, Vector2 footprint, float gap, int count, IReadOnlyList<(Vector2 a, Vector2 b, float halfWidth)> keepOff, IReadOnlyList<(Vector2 c, float r)> discsOff, uint seed)`: deterministic Poisson-disc style; every footprint box (turned by its yaw) inside the outline with 1 m margin, clear of each `keepOff` segment by its half-width + 0.5 m and each disc; boxes never overlap with `gap` between them; yaw faces the nearest `keepOff` segment, plus hashed jitter of up to 12 degrees. Returns at most `count` (fewer only if the land is full).
- Consumes: `Outline.Contains`, `Outline.BoxInside` (existing).

- [ ] **Step 1: Write the failing tests** in `FieldLayoutTests`:
  - `Scatter_IsDeterministic`: two calls with the same inputs return identical lists.
  - `Scatter_Returns40_InTheFieldOutline_NoOverlapAtThePlainFootprint`: using the field's real outline and paths from `MapLayoutDefaults.Generate()`'s `PottersField` entry, 40 results; every pair of turned 2.8 x 4.0 boxes separated (SAT or sampled corners) by at least the gap; every box inside the outline.
  - `Scatter_KeepsOffPathsAndDiscs`: no result's box within its path's half-width of any path segment, none inside the rise or a puddle disc.
  - `Paths_StayInsideTheOutline_AndReachTheirEnds`.
  - In `MapLayoutTests`: `PottersField_HasItsShape`: floorY -1, 40 plots, plots ordered nearest the gate first, `rise` within 2 m of (-17, 66) with `riseRadius` > 0, 2-4 paths each 2-2.5 m wide, 5-8 puddles, the outline's max z in 68..76, the shared edge (-40,28)-(-36,42) present.
- [ ] **Step 2: Run** EditMode `FieldLayoutTests|MapLayoutTests`.
Expected: FAIL (FieldLayout missing / shape assertions).
- [ ] **Step 3: Implement** `FieldLayout`, the new `DistrictEntry` fields (and `Merge` carrying them for pinned entries), and `MapLayoutDefaults.PottersField()`: the outline, `rise`, `Paths` from the ramp foot (the gate pushed ~7 m in, the ramp's length at 1 m drop, see Task 3) to the rise and the far corners, puddles beside the paths (hashed), `Scatter` with the paths, the rise, the puddles, the ramp's footprint, the Waiting List's ramp (Task 3: from its gate (-38, 1.5, 35) running into the field about 7 m) and the cart track as keep-offs, then the plots nearest the gate first. Content counts: `DistrictContent` row 40 plots; `CoreLoopContent` Land row `("PottersField", "Gravestone", 0, 12, 4, 7, 3, 0)`.
- [ ] **Step 4: Run** EditMode `FieldLayoutTests|MapLayoutTests|MapLayoutAssetTests|DistrictContentTests|LandWebTests|UpgradeContentTests`.
Expected: PASS.
- [ ] **Step 5: Commit** "Potter's Field layout: outline, mud paths, 40 scattered plots, puddles, the rise".

---

### Task 3: Sunken floors in the map builder

**Files:**
- Modify: `Assets/_Game/Editor/MapBuilder.cs` (`Build`, `TerraceSides`, `Ramp`, `OuterGround`), `Assets/_Game/Scripts/Gameplay/Districts/DistrictMap.cs:355` (fence height)
- Test: `Assets/_Game/Tests/EditMode/MapSceneBuildTests.cs`

**Interfaces:**
- Produces: for any district with floorY < -0.01: `Map/Terraces/Bank_<id>` (stone faces from the floor up to the ground outside each edge: 0, or the neighbour's floor where it is higher), `Map/Terraces/Ramp_<id>` + `RampLanding_<id>` running **inward** from the gate down to the floor at 20 degrees or less; the outer ground no longer covers any sunken outline; fences of a sunken district stand at y = max(floorY, 0). Raised districts' terrace sides reach down to the lowest neighbouring floor.

- [ ] **Step 1: Write the failing tests** in `MapSceneBuildTests` (built scene, as the existing tests load it):
  - `SunkenField_FloorBanksAndRamp`: a ray down at 20 points on a grid inside the PottersField outline (off the rise and plots' mounds) hits a collider within 0.05 of y -1; `Bank_PottersField` exists and is marked ground-like stone; `Ramp_PottersField` exists, its top within 0.1 m of the gate at y 0 and its bottom within 0.1 m of y -1, its slope at most 20 degrees.
  - `SunkenField_NoHoleAndNoRoof`: rays down at points just outside the field's outline (1 m out, 24 points, skipping the yard core and other districts) hit ground within 0.15 m of y 0; rays inside hit the field (no outer-ground slab above -0.9 inside the outline).
  - `WaitingList_TerraceSide_ReachesTheSunkenField`: the Waiting List terrace mesh's lowest vertex on the shared edge is at or below -1.
  - `SunkenField_FenceStandsAtYardLevel`: the field's fence pillars are within 0.1 of y 0.
  - Extend `GraveDigTests.SceneGroundRenderers_AreMarkedGround` (or its list) to include the new slab, banks and ramp if they are ground renderers.
- [ ] **Step 2: Run** EditMode `MapSceneBuildTests` after a scene rebuild with Task 2's data.
Expected: the four new tests FAIL.
- [ ] **Step 3: Implement**: in `Build`, the sunken branch (banks, inside ramp); `OuterGround` cuts every sunken outline out of the slabs north/south of the yard (a polygon-with-hole mesh, or rectangles round the outline's bounds plus a fill between bounds and outline: the builder's choice; marked ground); `TerraceSides`' bottom becomes the lowest floor among neighbours minus 0.3; `DistrictMap` fences at `Mathf.Max(e.floorY, 0f)`. Rebuild content and scene.
- [ ] **Step 4: Run** EditMode `MapSceneBuildTests|OutlineFenceTests|GraveDigTests`.
Expected: PASS.
- [ ] **Step 5: Commit** "Map builder: sunken districts (banks, an inside ramp, the outer ground cut round them)".

---

### Task 4: The north cart stop in the sunken field

**Files:**
- Modify: `Assets/_Game/Editor/MapLayoutDefaults.cs` (`NorthTrack`, `Stops`)
- Test: `Assets/_Game/Tests/PlayMode/CartSceneTests.cs`, `Assets/_Game/Tests/EditMode/MapSceneBuildTests.cs` (`NoRail_CrossesAFenceAWallOrAnOpenGateLeaf` already runs)

**Interfaces:**
- Produces: `NorthTrack[0]` (the stop) on the field floor (y -1) near the ramp foot, clear of plots; the points follow the ramp's surface up to y 0 at the gate, then the existing route to the portal. `NorthGraves` still serves `PottersField`, `WaitingList`, `OssuaryGarden`.

- [ ] **Step 1: Write the failing test** `CartSceneTests.NorthCart_FromTheSunkenField_ReachesThePortal`: open PottersField, set a full load at the `NorthGraves` stop, run until the cart tips; assert it reached the portal's base within its expected travel time + 50% and that every frame its position was within 0.2 m above the ramp/floor surface under it (raycast down from the cart).
- [ ] **Step 2: Run** PlayMode `CartSceneTests`.
Expected: FAIL (stop at y 0 outside the floor / cart in the air).
- [ ] **Step 3: Implement** the new `NorthTrack` with y values and the stop position; make sure `Scatter`'s keep-offs read the new track (Task 2's `NearATrack` path). Rebuild content and scene.
- [ ] **Step 4: Run** PlayMode `CartSceneTests` and EditMode `MapSceneBuildTests`.
Expected: PASS.
- [ ] **Step 5: Commit** "North cart stop moves into the sunken Potter's Field".

---

### Task 5: Dressing: paths, puddles, the tree on its rise, urns, candles

**Files:**
- Modify: `Assets/_Game/Editor/Atmosphere.cs` (ground map: paint each district's `paths` as path, R channel, at their width; skip grass tufts on paths and puddles), `Assets/_Game/Editor/MapBuilder.cs` (`Landmarks` entry for PottersField replaced by the built tree; a `FieldDressing(...)` step for the field), or a new `Assets/_Game/Editor/FieldDressing.cs` if MapBuilder grows too long (builder's call)
- Test: `Assets/_Game/Tests/EditMode/MapSceneBuildTests.cs`, `Assets/_Game/Tests/EditMode/SightLineTests.cs`

**Interfaces:**
- Produces under `District_PottersField/Dressing`: `Rise` (a stone-edged mound, radius `riseRadius`, top ~1.5 m above the floor, with a collider so the NavMesh walks it), `Landmark` (the stand-in tree from `PF_Dressing_ForestTree` at about 4x, trunk collider, never `Breakable`; its crown renderers also on layer 10 `Silhouette`), 3-4 `PF_*` hanging lanterns (the gates' KayKit lantern) on its branches with a warm `GlowDecal` wash below each, emissive mushrooms (palette glow cell, no lights) round its roots, 5-8 puddle quads on `M_District_Puddle` at `puddles`, clay urns and candles (owned prefabs only; `PF_Candle`, `PF_Candle_Melted`, `PF_Candle_Triple`, KayKit Halloween urns) near graves but never on a plot's footprint. Static scenery through `StaticMerge.Optimize(dressing, "PottersField")`.

- [ ] **Step 1: Write the failing tests**:
  - `MapSceneBuildTests.PottersField_IsDressed`: `Rise`, `Landmark` (with a collider, no `Breakable` in it), at least 3 lanterns, 5-8 puddles, at least 10 candles or urns exist under the district's `Dressing`; no dressing collider overlaps a plot's footprint box; no `Light` component anywhere under it.
  - `MapSceneBuildTests.PottersField_PathsArePainted`: sampling the ground map at the centre of each path segment reads path (R > 0.5); at each plot centre reads not-path.
  - `SightLineTests.PottersFieldTree_ShowsFromTheYard`: a renderer of the tree is on layer `Silhouette` and visible (ray unobstructed by terrain) from the stair top.
- [ ] **Step 2: Run** EditMode `MapSceneBuildTests|SightLineTests` after a scene rebuild.
Expected: the new tests FAIL.
- [ ] **Step 3: Implement** the dressing and the ground-map painting; rebuild content and scene.
- [ ] **Step 4: Run** EditMode `MapSceneBuildTests|SightLineTests|GraveDigTests|OutlineFenceTests`.
Expected: PASS.
- [ ] **Step 5: Commit** "Potter's Field dressing: mud paths, puddles, the great tree on its rise, urns and candles".

---

### Task 5b: The hero tree (Tripo through AssetForge)

The owner has Tripo available for the tree (2026-12-07). Done through AssetForge (`%USERPROFILE%\Desktop\Game Projects\AssetForge`; read its `AGENTS.md` and use the `assetforge` skill first); this game's style is `ArtPipeline/style.toml`.

**Files:**
- Create: `ArtPipeline/assets/potters-tree/` (the brief), the forge outputs `Art/Models/SM_PottersTree.fbx` and `Art/Prefabs/PF_PottersTree.prefab` (AssetForge writes them; wrap, never edit, the forge prefab)
- Modify: the Task 5 tree step to use `PF_PottersTree` when it exists, `PF_Dressing_ForestTree` at 4x otherwise

- [ ] **Step 1:** Write the brief from concept 06: one enormous gnarled dead tree, thick twisted trunk with roots spilling over a small rise, long crooked bare branches spreading wide, low poly, class `landmark`; branches strong enough to hang lanterns from. Generate with Tripo through AssetForge (one generation; its credit estimate goes in the report).
- [ ] **Step 2:** Run the pipeline to the style checkpoint and **stop for the owner's approval** of `renders/style_sheet.png` (never approve a checkpoint yourself). Tasks 6's checks can run on the stand-in meanwhile.
- [ ] **Step 3:** After the owner approves: `forge approve`, `forge run` (import), swap it into the field's `Landmark`, re-run Task 5's tests and the shots, commit "Potter's Field: the hero tree".

---

### Task 6: Play checks, perf, shots and the survey build

**Files:**
- Modify: `Assets/_Game/Tests/PlayMode/MapSceneTests.cs`, `Assets/_Game/Tests/PlayMode/MapShotTests.cs`, `CLAUDE.md` (The map (piece 4): a "Potter's Field (map rework, piece 1)" paragraph; the district list and the Land counts updated)
- Test: as listed.

- [ ] **Step 1: Write the failing tests** in `MapSceneTests`:
  - `PottersField_AllFortyPlots_AreDugAndReachable`: open PottersField and buy its Plots chain; at nightfall exactly 40 graves stand in the field on its layout spots; every one has NavMesh within its reach joined to the portal (the existing reachability helper).
  - `PottersField_ADigOpensAVisiblePit`: dig one field grave out with the player verbs; its `Plot/Opening` and pit renderers are active and the mound is hidden (as `GraveDigTests` checks in the yard), and the loot lands at y below -1.
  - `Player_WalksThroughEveryOpenGate` already covers the field's gate and ramp: it must stay green.
  - `MapShotTests.PottersFieldShots` (Explicit): `Review/map/potters_field_{gate,above,tree}.png` and `_vs_concept` beside `Docs/concepts/map-rework/06-potters-field.png`.
- [ ] **Step 2: Run** PlayMode `MapSceneTests`.
Expected: the new tests FAIL only if something above is wrong; fix the cause in its task's code (systematic debugging), not in the test.
- [ ] **Step 3: Run** the full EditMode and PlayMode suites.
Expected: 0 failed (known flake: `TitleTests.Continue_LoadsGraveyardInTheDay` at 1.14 s vs 1 s passes alone).
- [ ] **Step 4: Run** the perf lock: PlayMode `-testFilter LateGameStress_EverythingUnlocked`, Unity at High priority on a quiet machine.
Expected: PASS (p99 and max at or under 16.67 ms per view, second nightfall too); note the numbers.
- [ ] **Step 5: Run** the shots (`-testFilter MapShotTests.PottersFieldShots`) and look at them beside the concept.
- [ ] **Step 6: Build** the survey exe (`-executeMethod GraveyardShift.EditorTools.ReleaseBuilds.BuildWindowsSurvey -quit`) and smoke-run it (boots, `Surveys/<time>/path.csv` gets rows, no exceptions in Player.log).
- [ ] **Step 7: Update CLAUDE.md, commit** "Potter's Field: play checks, perf, shots; CLAUDE.md", push the branch.
