# Persona Playtests Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 14 persona playtests of The Graveyard Shift: a real-game bot plays each profile, sim runs back it up, and each persona fills in a survey. A summary follows for the owner to discuss.

**Architecture:**
- **The bot:** a PlayMode-driven `PlaytestBot` plays the generated scene through the player seams (`FirstPersonMotor`, `PlayerVerbs`, stair zones, `UpgradeService`). Profile knobs come from JSON.
- **Output:** it writes an event log, per-night summaries and screenshots per profile.
- **Sim runs:** `ProgressionSim` gains the same shopping and clock-off policies for cheap 10-seed runs.
- **Surveys:** persona agents write them from the artefacts.

**Tech Stack:** Unity 6000.3.8f1 (batch PlayMode tests), C#, JSON profiles.

**Spec:** `Docs/superpowers/specs/2026-11-21-playtest-bots-design.md`

## Global Constraints

- **No game changes.** Gameplay code changes only where a read-only seam or a test hook is needed. Any such hook says so in a comment.
- **Bot code location:** test or editor assemblies, or runtime code under `#if UNITY_EDITOR || GS_PLAYTEST`. Nothing ships in either release build.
- **Real play only.** The bot plays through the same verbs a player uses. No teleporting to targets, and no calling `Grave.ApplyDig` directly; dig through `PlayerVerbs` swings. The one allowed shortcut is time scale.
- **Unity:** batch mode only, one process at a time, on this project only, never with `-nographics`. Long runs go in the background.
- **Output:** everything goes under `Docs/playtest/2026-11-21/`. This includes the profile JSONs in `Docs/playtest/profiles/` and the survey template in `Docs/playtest/survey.md`.
- **Commits:** none; the owner commits.
- **Tests:** the existing EditMode and PlayMode suites stay green.

## Review Focus

1. **The bot gets stuck on geometry,** for example the stairwell, fences, the dais kerb or graves, and reports "softlock" when the bot itself is the cause. Stuck reports must separate "bot navigation failed" from "the game blocked progress".
2. **The time scale changes behaviour,** for example `NavMesh` agents, physics loot or `StrokeTimer` timing. The bot must check that 4× and 1× give similar results on one short profile.
3. **Shopping picks nodes the tree doesn't show,** or that are locked. The bot must buy only what `UpgradeTree.StateOf` shows as buyable.
4. **Runs that never end:** each profile has a wall-clock cap, writes partial results when the cap is hit, and says so.
5. **Screenshot cost slows the run:** capture at most about every 15 s of game time, plus key moments.

---

### Task 1: Profiles and survey template

**Files:** create `Docs/playtest/profiles/*.json` (14), `Docs/playtest/survey.md`.

- [ ] **Step 1: Write the 14 profiles.** For each, adapt `EpicMegaJam2026-DirectorsCut/docs/playtest/profiles/<id>.json`, or write it new for incremental_veteran, graveyard_manager and night_shift_grinder, using the spec's table. Fields:
  - `id`, `name`, `persona`, `goals`, `surveyFocus`
  - `edition`: demo or full
  - `nights` or `untilWin`
  - `wallClockCapMinutes`
  - `bot` knobs: `skill` (0-1), `wasteSeconds`, `targetPolicy`, `carryPolicy`, `overtimePolicy`, `shopPolicy`, `branchPriority`, `exploreRate`, `seed`
- [ ] **Step 2: Write the survey template,** adapted from the Director's Cut `survey.md` with the spec's areas.
- [ ] **Step 3: Review.** Each profile's knobs must express its persona: a Casual player doesn't plan, a Grinder doesn't buy helpers early, and so on.

### Task 2: PlaytestBot core

**Files:**
- Create: `Assets/_Game/Tests/PlayMode/Playtest/PlaytestBot.cs`, `PlaytestRunner.cs` (the `[UnityTest]` entry `PlaytestRunner.RunProfile`, which reads env `GS_PLAYTEST_PROFILE`), `PlaytestLog.cs`
- Modify: runtime code only for read-only accessors, if needed.

**Behaviour:**
- **Load:** load the scene, apply the profile's edition, and set the time scale (default 4).
- **Day:** shop at the counter by the profile's policy, buying only nodes that are buyable now. Walk up the stairs to start the night.
- **Night:** loop over these:
  - pick a target by policy: graves, crosses, trees, ore, loose loot;
  - path to it with `NavMesh.CalculatePath` corners, steering with `SetMoveInput` and `Look`;
  - work it with swings, using the right tool slot;
  - pick up the loot it can reach;
  - carry by carry policy, setting loot down on the portal base;
  - use the Grasp if owned.
- **Overtime and the end of the night:** decide by policy when to walk down. Take the mailman's report (E), close it, and go to the next day.
- **Explore:** with probability `exploreRate`, wander to random reachable points, including the districts and the fence line.
- **Log:** `events.jsonl` covers:
  - every verb result;
  - purchases, with name and cost;
  - deposits, with value;
  - loot lost on the stairs;
  - minion counts;
  - stuck detection, with position and the "bot nav" or "game" classification;
  - errors from `Application.logMessageReceived`.
- **Per-night summary:** dug, crosses broken, items carried and deposited, earned, owned, night length, overtime used, and real time at 1×.
- **Screenshots:** at most every 15 s of game time, plus key moments. Save PNGs into `Docs/playtest/2026-11-21/<id>/shots/`.
- **Frame stats** per night.
- **Wall-clock cap:** write partial results and a `"capped"` flag when it is hit.

**Steps:**
- [ ] **Step 1: A smoke profile.** It plays 2 demo nights. Check that it digs at least 2 graves on night 1, deposits loot, buys something, and reaches night 2 through the real stairs, mailman and report.
- [ ] **Step 2: Time-scale check.** The same profile at 1× and 4× gives similar per-night results (graves within ±1). Report both.
- [ ] **Step 3: Keep the suites green.** Run the existing EditMode suite and PlayMode `SmelterSceneTests|ClockOffTests|LootCueTests`.

### Task 3: Profile policies, plus the sim persona mode

**Files:**
- Modify: `PlaytestBot.cs` (all policies)
- Modify: `ProgressionSim.cs` + `ProgressionSimMenu.cs` (persona shopping and clock-off policies, `BatchPersonaSims`)
- Test: EditMode tests for the sim policies

**Steps:**
- [ ] **Step 1: Every knob in Task 1's profiles changes the bot's behaviour,** each in a testable way. For example, `carryPolicy=greedy` keeps stacking into overtime, and `shopPolicy=helpersFirst` buys minions first.
- [ ] **Step 2: Sim persona mode.** Run each profile's shop and clock-off policy over 10 seeds. Write `Docs/playtest/2026-11-21/<id>/sim.txt` with medians: win or end minute, the busiest day, dry stretches, and what was bought when.
- [ ] **Step 3: Run the tests.**

### Task 4: Run all 14 profiles

Run each profile with the bot, in the background, one at a time. Then run the sim persona batch.
- Collect a `run_index.md`: per profile, the outcome, nights played, game and real time, capped or not, stuck and error counts, and shot count.
- Re-run any profile whose run failed for bot reasons, after fixing the bot. Note it in the index.

### Task 5: Surveys

One persona agent per profile. It reads `profiles/<id>.json`, the survey template, its folder (`events.jsonl`, `summaries`, `shots`, `sim.txt`) and `CLAUDE.md`, and writes `Docs/playtest/2026-11-21/<id>.md`.

### Task 6: Summary for the owner

Write `Docs/playtest/2026-11-21/SUMMARY.md` with:
- scores per profile and area;
- where they agree;
- where they split;
- the bugs, deduplicated, with severity;
- the top changes ranked by how many profiles raised them.

No game changes.
