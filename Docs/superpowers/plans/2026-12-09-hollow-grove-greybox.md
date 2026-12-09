# Hollow Grove Greybox Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans (native). 

**Goal:** Swap the Production Yard south of the road and lay Hollow Grove out in its slot as a greybox.

**Architecture:** `MapLayoutDefaults` writes the layout; content in `DistrictKit`/`DistrictContent`/`CoreLoopContent`; blocks in `DistrictGreybox`.

**Spec:** `Docs/superpowers/specs/2026-12-09-hollow-grove-greybox-design.md`

## Global Constraints
As the thicket's plan (batch script, never `-nographics`, ProjectSettings restored, text through `en.csv` + BuildPseudo).

## Review Focus
1. A cart clipping a gate leaf, the breakroom crypt or a fence on its new track: MapSceneBuildTests' rail test; the Grove cart play test.
2. A tree in the thicket passage, the gate, the track, the path or a giant: `HollowGrove_TreeSpots_AreClear`.
3. Haulers and crafters cut off from the moved stations: the existing cart and station play tests.
4. Upgrade cards saying the wrong count: `DistrictCards_SayHowManyTheyGive`.
5. Test views and spots that assumed the old places: `StressViews_*`, `ProductionRoadView_*`, the depot shot.

### Task 1: The swap and the Grove's layout
Files: `MapLayoutDefaults.cs`, `MapBuilder.cs` (spur end, silhouette), `LateGameSetup.cs`, `MapLayoutTests.cs`, `SightLineTests.cs`.
- [ ] Tests: `ProductionYard_IsSouthOfTheRoad` (outline, gate, depot, stations z < -4; gate yaw north), `HollowGrove_HasItsShape`, `HollowGrove_TreeSpots_AreClear`; Grove 24 spots. See them fail.
- [ ] Implement. `MapLayoutTests` pass. Commit.

### Task 2: The trees
Files: `DistrictKit.cs`, `DistrictContent.cs`, `CoreLoopContent.cs`, `en.csv`/`qps.csv`; tests `LandWebTests` (377 nodes, Open 8, four of +4 at ranks 3,4,5,5), `DistrictContentTests` (24 nodes, Great Dead Tree 12 work / 6 branches).
- [ ] Tests fail, implement, content build, tests pass. Commit.

### Task 3: Blocks and scene
Files: `DistrictGreybox.cs`, `MapSceneBuildTests.HollowGrove_GreyboxIsBuilt`, scene rebuild.
- [ ] Test fails, implement, rebuild, EditMode map tests pass. Commit.

### Task 4: Play checks
`MapSceneTests.HollowGrove_AllTrees_SpawnAndAreReachable`, `CartSceneTests.GroveCart_ReachesTheDepot`, `MapShotTests.HollowGroveShots`; then the full suite once, the review, the survey build, CLAUDE.md.
