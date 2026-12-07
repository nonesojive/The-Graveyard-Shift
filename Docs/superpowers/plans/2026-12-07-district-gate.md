# District Gate Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Every district gate looks like concept 12 while locked, and the player can walk through it once it opens.

**Architecture:** `DistrictGate` (runtime, `Scripts/Gameplay/Districts/DistrictGate.cs`) keeps building its own children in code, now as pillars, arch, iron leaves, chains, seal, rune and blocker from toon palette primitives plus optional prefab and material references. `GreyboxSetup.ConfigureMap` (around line 425) wires those references for every placed gate, as it already wires `sealMaterial` and `openBurst`. Open/close stays `SetOpen(open, animate)`.

**Tech Stack:** Unity 6000.3.8f1, URP, `GraveyardShift/Toon` palette material, NUnit EditMode + PlayMode tests run through `Tools/unity-batch.sh`.

**Spec:** `Docs/superpowers/specs/2026-12-07-district-gate-design.md`

## Global Constraints
- No new realtime lights; glow is emission (bloom) and `GlowDecal` quads only.
- Gap width stays `OutlineFences.GateWidth` = 5 m; pillars stand outside it; clear width when open >= 3.6 m.
- Leaves open **inward** (toward local -Z; local +Z points out of the district).
- No paid AssetForge/Tripo work; owned prefabs only (`PF_Lantern_Hanging`, `PF_Dungeon_Banner_Green`).
- Child names kept: `LeafLeft`, `LeafRight`, `Chains` (links named `Link`), `Seal`, `Blocker`; new: `Frame` (pillars + arch, always shown), `Rune` (locked only).
- Nothing per frame allocates; the seal's swirl turns only while locked and only in Play mode.
- Batch Unity only via `Tools/unity-batch.sh` with `UNITY_MCP_DISABLE_BATCH=1`, never `-nographics`.

## Review Focus
- A gate on a raised district (ramp outside): open leaves must not hang over the ramp or poke through the terrace — swinging inward covers it; the walk test includes raised districts.
- A gate built in edit mode and saved with the scene, then woken in Play: must reuse its children, not double them (existing `Build()` reuse path must find the new names) — EditMode test `RebuiltGate_ReusesItsChildren`.
- Fence blocker ends: the fence `Blocker` extends `blockerThickness/2` (0.3 m) into the gap; pillars must cover that so nothing invisible narrows the walkway below 3.6 m — EditMode test on clear width.
- Opening while the player stands in the gap: the blocker turns off at once; leaves sweep inward with no colliders, so nothing shoves the player.
- Rebuilding the boundary (`RebuildBoundary`) mid-run keeps an open gate open with no dressing shown — existing `MapSceneTests.OpenDistrict_*` covers it.

---

### Task 1: The new gate model in `DistrictGate`

**Files:**
- Modify: `Assets/_Game/Scripts/Gameplay/Districts/DistrictGate.cs`
- Modify: `Assets/_Game/Editor/GreyboxSetup.cs:~425-437` (wire references; the seal is now a group, so set the swirl renderer's material via the new field instead of `Seal`'s renderer)
- Test: `Assets/_Game/Tests/EditMode/OutlineFenceTests.cs` (update `ClosedGate_PutsTheChainsAndSealOnTheOutwardSide` to use `LeafLeft` instead of `LeafLeft/Plank`; add the tests below)

**Interfaces:**
- Produces: `DistrictGate.Width` (5, unchanged), `DistrictGate.PillarWidth` (const float, ~0.9), `DistrictGate.ClearWidth` (property: the open gap between pillar inner faces), `DistrictGate.RuneName = "Rune"`, `DistrictGate.FrameName = "Frame"`; serialized optional fields `lanternPrefab`, `bannerPrefab` (GameObject), `swirlMaterial`, `runeMaterial`, `stoneMaterial`, `ironMaterial` (Material).

- [ ] **Step 1: Write failing EditMode tests** in `OutlineFenceTests`:
  - `LockedGate_HasFrameChainsSealRuneAndBlocker`: new GameObject + `AddComponent<DistrictGate>()`, `SetOpen(false,false)`; assert `Frame`, `Chains/Link`, `Seal`, `Rune` active, `Blocker` collider enabled; `Chains` has >= 8 `Link` children.
  - `OpenGate_HidesTheSealAndLeavesNoColliderInTheGap`: `SetOpen(true,false)`; `Chains`, `Seal`, `Rune` inactive; `Frame` active; `Physics.OverlapBox` (after `Physics.SyncTransforms`) of a 3.6 x 1.8 x 1.0 m box centred 0.9 m up on the gate returns no collider belonging to the gate.
  - `OpenGate_LeavesSwingInward`: open; each `LeafLeft`/`LeafRight` renderer bounds centre has local z < -0.3.
  - `RebuiltGate_ReusesItsChildren`: build, then add a second `DistrictGate`-free clone path: destroy component, re-add, `SetOpen(false,false)`; child count unchanged.
- [ ] **Step 2: Run** `Tools/unity-batch.sh 20 -batchmode -projectPath "$PWD" -runTests -testPlatform EditMode -testFilter OutlineFenceTests -testResults "$PWD/results/gate_edit.xml" -logFile "$PWD/results/gate_edit.log"` — expect the new tests to FAIL.
- [ ] **Step 3: Implement.** Build in local space (+X along fence, +Z outward): `Frame` = two pillars (base plinth, shaft, cap, both centred at x = ±(Width/2 + PillarWidth/2 − 0.3) so they cover the fence blocker ends, ~3.4 m tall) in stone; a block arch over them (7-9 wedge blocks on a semicircle, springing at pillar tops, keystone with an emissive green eye: a small `runeMaterial`/emissive disc); a lantern (`lanternPrefab`) on an iron arm on each pillar's +Z face, a `GlowDecal`-free emissive glow (the prefab's palette emission), banner (`bannerPrefab`) below it. Leaves: hinge at x = ±ClearWidth/2, each a frame of iron bars (top rail arching up toward the centre, 2 cross rails, 7 vertical bars with spear-tip finials), ~3.0 m tall, no colliders. `Chains`: two diagonals of alternating flat/edge-on links (emissive green, `Link`) from pillar anchors through the centre, on the +Z face. `Seal`: group at the crossing on +Z — a stone ring (flattened cylinder), the swirl quad (`swirlMaterial`) turning at 30°/s in `Update` only while locked, four emissive diamond studs. `Rune`: a flat ground quad (`runeMaterial`, 2.6 m) 1.6 m out on +Z plus a thin emissive line from seal down to it. Open rotation: left leaf `Euler(0, +angle, 0)`, right `Euler(0, -angle, 0)` so both swing to -Z. Keep the missing-reference greybox fallbacks. Update `GreyboxSetup` wiring: assign the new fields from `AssetDatabase` (`PF_Lantern_Hanging`, `PF_Dungeon_Banner_Green`, `M_Toon_Palette` variants, `NecroVfx.GateSeal()` for rune, the portal swirl material for the swirl), then `RebuildBoundary` so built gates use them (the gate rebuilds its children when a reference changes: expose `public void Rebuild()` that destroys and rebuilds).
- [ ] **Step 4: Run** the same command — expect PASS, including the updated outward-side test.

### Task 2: Prove the player walks through every open gate

**Files:**
- Test: `Assets/_Game/Tests/PlayMode/MapSceneTests.cs` (new test `Player_WalksThroughEveryOpenGate`)

**Interfaces:**
- Consumes: `DistrictGate.IsOpen`, `FirstPersonMotor.Teleport(Vector3, Quaternion)`, `FirstPersonMotor.SetMoveInput(Vector2, bool)`, `LateGameSetup.BuyEverything`, the fixture's `LoadScene`/`Nightfall`/`Layout()` helpers.

- [ ] **Step 1: Write the test:** load, `BuyEverything`, `LongNight`, `Nightfall()`; for each non-StartYard layout district: assert its gate `IsOpen`; teleport the player 3 m outside (`e.gate + outward*3` at the floor height under it, found by a downward raycast), facing inward; hold `SetMoveInput(Vector2.up, false)` for up to 4 s; pass when the player's flat distance to `e.gate - outward*3` < 1 m. Collect failures; assert none.
- [ ] **Step 2: Run** `Tools/unity-batch.sh 30 ... -testPlatform PlayMode -testFilter MapSceneTests ...` — expect PASS (if any gate fails, fix the cause in Task 1 code or the ramp in `MapBuilder.Ramp`, then re-run).

### Task 3: Shots and independent critics

**Files:**
- Modify: `Assets/_Game/Tests/PlayMode/MapShotTests.cs` (add `GateShots`: `Review/map/gate_locked.png`, `gate_open.png`, `gate_walk.png`, and `gate_locked_vs_concept.png` beside `Docs/concepts/map-rework/12-locked-district-gate.png`)

- [ ] **Step 1:** Add the shot test (Explicit), night lighting, player-eye camera ~6 m out from the Overflow Rows gate (locked), then the same after opening, then mid-walk.
- [ ] **Step 2: Run** `-testFilter GateShots` and look at the PNGs.
- [ ] **Step 3:** Dispatch two fresh critic subagents with only the shots and the concept (not this plan); collect findings; fix the real ones in Task 1 code; re-shoot; repeat until no blocking finding (max 3 rounds).

### Task 4: Full suites and docs

- [ ] **Step 1:** Run EditMode (`-testPlatform EditMode`, limit 30) and PlayMode (limit 60) suites; expect 0 failures.
- [ ] **Step 2:** Update `CLAUDE.md` "The map (piece 4)" gate wording (the new parts, inward swing, walk test).
- [ ] **Step 3:** Report to the owner with the shots; commit only when asked.
