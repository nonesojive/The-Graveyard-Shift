# Post-Playtest Pass Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:**
- Fix the playtest's confirmed bugs.
- Redesign overtime as the owner specified.
- Add tips to the newspaper.
- Hold 60 fps in the late Windows full game on this PC.

**Architecture:**
- **Tasks 1-3** change gameplay code and content through the usual seams. That means the stat sheet, `GreyboxSetup.CreateDefaultContent`, plain-C# rules with EditMode tests, and the scene tests.
- **Task 4** profiles first, then removes per-frame allocations and render cost, then locks a frame budget in the stress test.

**Tech Stack:** Unity 6000.3.8f1 URP, C#, NUnit EditMode/PlayMode, Unity Profiler, and batch Unity.

**Spec:** `Docs/superpowers/specs/2026-11-21-post-playtest-design.md`

## Global Constraints

- **Architecture rules (CLAUDE.md):**
  - Tunables are `StatId`s, append-only.
  - Only `UpgradeService` writes stat modifiers.
  - Content lives in `GreyboxSetup.CreateDefaultContent`.
  - Every upgrade node is bought once.
  - Deterministic RNG: never call `UnityEngine.Random` in gameplay.
  - Registries, not physics triggers.
  - Pool bulk spawns.
- **Rendering:**
  - No new realtime lights.
  - No duller visuals: the reviewed look stays.
  - Ground materials go through `GroundCutout.MarkGround`.
- **Balance:** the `BalanceTests` targets hold.
  - Win median at least 120 min. Experts under 2 h are fine.
  - Demo median 15-45 min.
  - At most 2 dry nights, both editions.
  - No more than 8 buys a day after night 3.
  - At least 90% of the tree owned at the win.
  - Night 1: about 3.8 graves and 3 crosses.

  Retune with `BatchTune` if a change moves them. Never widen a bound.
- **Demo cap:** 2 steps from the seal, no smelter.
- **The dig feel stays parked,** except the StrokeTimer timing fix. That fix makes the timing exact and does not change its intent.
- **Unity process rules:**
  - Batch mode only, one process at a time, on this project only.
  - Never pass `-nographics` to captures.
- **Testing:**
  - Full EditMode suite.
  - PlayMode: `SmelterSceneTests|ClockOffTests|LootCueTests|PlaytestPolicyTests|PlaytestSkillTests`.
  - Run `LateGameStress_EverythingUnlocked` where performance is involved.
- **No commits;** the owner commits.

## Review Focus

1. **Overtime minion grace:**
   - When the grace ends while minions are carrying, they must still finish setting their stack down. Otherwise loot is stranded on their heads.
   - When the grace ends while a minion is mid-dig, it stops cleanly.
2. **Persistent loot:**
   - Loot that persists must not be inside a grave pit that resets, and must not be buried.
   - It must survive the NavMesh rebake and the new night's grave summon. It must not overlap new graves.
3. **The fixed "dropped on the stairs" count:**
   - It counts only the player's stack.
   - "Left at dawn" includes minion-carried items that never land.
   - Both numbers reconcile with the wallet and the loot registry.
4. **The 16.7 ms budget test:** it fails reliably on a known spike, and does not flake from editor noise. Use p99 plus a max with a documented tolerance on the first frames.
5. **E no longer tosses when aimed at loot that doesn't fit:** tossing still works when aimed at nothing. The bot's `pickupNoRoom` handling still matches.

---

### Task 1: Confirmed bugs

**Files:**
- `Scripts/Gameplay/Player/StrokeTimer.cs`
- `Scripts/Gameplay/NightController.cs`
- `Scripts/Gameplay/Newsletter.cs` (or wherever the report is built)
- `Scripts/Gameplay/Player/PlayerVerbs.cs`
- `Scripts/UI/GreyboxHud.cs`
- District node data, through `Editor/DistrictKit.cs` and `GreyboxSetup`
- `Editor/YardDressing.cs`, plus a NavMeshModifier on the mound
- The loot landing code: `LootPickup` and the callers of `Breakable.Break`, `Grave.PopLootOut` and `Toss`
- Tests: `StrokeTimerTests`, `NewsletterTests`, `ClockOffTests`, `GraveDigTests`, `DistrictPlotTests`, and new tests as needed

**Steps:**
- [ ] **Step 1: StrokeTimer carries the overshoot.**
  - Test: at 15, 30, 60 and 144 fps, 10 s of holding at the same rate lands the same number of blows, ±1. The impact frame logic stays correct when the overshoot passes the impact point.
- [ ] **Step 2: Fix the newsletter's stair count.**
  - "Dropped on the stairs" counts only the player's own carried stack.
  - Add "Left in the yard at dawn: N (≈X Power/Metal/Wood)". N is loose loot not on the base, plus minion-carried items that never land.
  - Test both counts in a scene test.
  - Update the copy and the "3+ dropped" trigger to use the player's own count.
- [ ] **Step 3: E aimed at loot that doesn't fit refuses.**
  - Show a HUD line: "Too full — set your stack on the portal base".
  - E aimed at no loot still tosses.
  - Tests in PlayMode.
- [ ] **Step 4: District node counts match what fits.** Set each forest and mine district's `nodeCount` to what its `nodeAreas` actually fit, or widen the areas where there is room. Add a test that no district's spawner logs a shortfall (spawned equals `nodeCount`).
- [ ] **Step 5: Exclude grave mounds from the minion NavMesh** (NavMeshModifier, not walkable). Test that the NavMesh doesn't cover a grave's footprint.
- [ ] **Step 6: Landing loot keeps 0.3 m clear of other loose loot.** It is nudged on a deterministic spiral. Test with a crowded drop.
- [ ] **Step 7: Rebuild, then run all suites and `BatchTune`.** Report the medians. Retune if node counts moved the balance.

### Task 2: Overtime redesign

**Files:**
- `StatId` (append `MinionOvertime`, `LootPersists`)
- `GameConfig` base values
- `GreyboxSetup` (Overtime Pay I-V and the Ledger node: prices and placement)
- `MinionBrain`/`MinionSpawner` (the grace timer)
- `NightController`/`LootPickup` (persist instead of clear)
- `GreyboxHud` (the prompt)
- `NecroVfx` (prompt motes, if particles)
- `ProgressionSim`/`SimPacing` (model both)
- Tests

**Steps:**
- [ ] **Step 1: Write the failing tests.**
  - Minions stop working at timer + `MinionOvertime`, finishing any set-down.
  - Overtime Pay adds to the grace.
  - With `LootPersists`, loose loot survives clock-off and reappears next night where it lay. It stays off new graves and is not buried.
  - Without it, loot clears as today.
  - The prompt shows from the timer's end until clock-off and allocates nothing per frame.
- [ ] **Step 2: Implement.** The prompt is a top-centre pulsing label with a green glow and drifting motes, in the HUD's tech. No realtime lights.
- [ ] **Step 3: Update the sim.** Model minion grace, so specialists' loot after the grace waits for the player or is lost, and model loot carry-over. Rerun `BatchTune`. Retune prices and the threshold so all balance targets hold.
- [ ] **Step 4: Rebuild, run all suites, capture the prompt** (PlayMode shot), and update `CLAUDE.md`.

### Task 3: Tip of the Night

**Files:** `Newsletter.cs`, `ReportPaper.cs`, `NewsletterTests`

- [ ] **Step 1: Write the tests.** A tip appears on every paper. It is deterministic per seed. Early nights draw from the basics pool. Later nights prefer tips about things not yet used: the Grasp, districts, the smelter, tools. A tip never repeats on consecutive nights.
- [ ] **Step 2: Implement.** Write about 20 tips in the paper's corporate voice. Fit them in `ReportPaper`; the fit test passes at 720p to 1440p.

### Task 4: 60 fps floor (Windows full game, this PC)

**Files:** found by profiling. A new `WindowsBench`, mirroring `BrowserBench` under `GS_BENCH` for a Windows build, plus the stress test's budget assert.

- [ ] **Step 1: Profile.** Run `LateGameStress_EverythingUnlocked` with the Profiler recording (deep profile if needed) and the GC allocation call stacks.
  - List the top allocators per frame and the top CPU and render costs.
  - Record the baseline: p50/p95/p99/max frame ms, GC KB per frame, draw calls and SetPass.
- [ ] **Step 2: Remove steady-state per-frame allocations.** Target under 1 KB per frame of GC in steady play.
- [ ] **Step 3: Cut render cost** without changing the look: SRP Batcher compatibility, GPU instancing, culling, shadow caster trims and the outline pass. Re-measure after each change.
- [ ] **Step 4: Cut simulation cost** if it is still significant: minion brains, NavMesh queries, registry scans.
- [ ] **Step 5: Windows bench build.** Add `BuildWindowsBench` (`GS_BENCH`, non-development), with the late-game setup and an overlay logging p50/p95/p99/max to a file. Run it on this PC and report the numbers.
- [ ] **Step 6: Lock it.** The stress test asserts p99 ≤ 16.7 ms and max ≤ 16.7 ms after a warm-up of N frames (document N). Run it twice to check it doesn't flake.
