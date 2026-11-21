# Post-playtest pass: design

These are the owner's decisions after the 14-persona playtest (`Docs/playtest/2026-11-21/SUMMARY.md`), 2026-11-21.

## Part A: bugs (approved: "fix all the bugs")

1. **Swing timing depends on frame rate.** `StrokeTimer` throws away the overshoot when a stroke finishes. Carry the overshoot into the next stroke, so strokes take exactly 1/rate at any frame rate.
   - Test: 15, 30, 60 and 144 fps give the same number of blows in 10 s, ±1.
2. **The newsletter's "Dropped on the stairs" counts minions' stacks.**
   - Count only what the player carried down the stairs.
   - Add an honest "Left in the yard at dawn: N items (≈X Power)" line.
   - Minion-carried items still on their way are counted with "left at dawn".
3. **E on loot that doesn't fit tosses your top item.** E aimed at loot that doesn't fit now refuses, with a HUD line ("Too full: set your stack on the portal base"). E tosses only when it isn't aimed at loot.
4. **Forest and mine districts spawn fewer nodes than their data asks for.** Make the data honest: set each district's `nodeCount` to what its `nodeAreas` fit, or widen the areas where the kit has room. The sim then reads the true numbers. Retune only if the balance tests fail.
5. **Grave mounds are on the minion NavMesh.** Exclude each mound's collider from the NavMesh bake. Minions route around graves.
6. **Loot lands overlapping other loot.** When dropped, tossed or popped loot lands, nudge it off any loose loot within 0.3 m.

## Part B: overtime redesign (owner's design)

- **Minions stop working shortly after the timer.** By default, minions keep working and hauling for **10 s after the night timer ends**, then stop and stand idle (or head back to the portal) until the player clocks off.
  - A new stat, `MinionOvertime`, base 10 s, holds this time.
  - A chain of single-buy nodes, **Overtime Pay I-V**, adds to it: +10, +15, +20, +30, +45 s.
  - The chain sits in the minion branch, after Zombie Hauler I.
  - Prices are set by the existing tuning tools. The demo sells what falls within depth 2.
- **A loot-keeping upgrade.** A late, expensive node, **Night Watchman's Ledger** (name to confirm):
  - loose loot is no longer cleared at clock-off;
  - it persists into the next night where it lay (graves, buried loot and loot in pits still reset);
  - it sits deep in the tree (full game only) and is priced as a late-game Power sink.
- **Prompt.** When the night timer ends, a top-middle HUD prompt says **"Return to the crypt to end your shift"**.
  - It pulses (scale and alpha), with a necro-green glow and a few drifting motes, matching the game's look.
  - It stays until the player clocks off.
  - It is built in UI Toolkit or IMGUI, whichever the HUD already uses for top-centre text. It has no realtime lights and allocates nothing per frame.
  - The overtime "N lying · M on the way" line stays below it.
- **No forced end.** Players may wander, keep hauling by hand, or leave whenever they like.
- **The sim follows the design.** `ProgressionSim` and `SimPacing` model minion overtime and loot carry-over. The balance tests stay green: the opening, flow, the demo end and the win at 120 minutes or more.
  - Win time may move. If it falls below the floor, retune the threshold.
  - Experts under 2 hours are fine.

## Part C: newspaper tips

The Daily Grind gets a short **"Tip of the Night"** item, written in the same corporate voice.
- It is picked from a pool by night and by what the player owns. Examples:
  - graves pay Power, crosses and trees pay Wood, goods pay Metal;
  - set loot on the portal base;
  - the counter's tree shows the next things you can buy;
  - districts open more plots;
  - Return to the crypt to clock off.
- Early nights get the basics. Later nights get tips the player hasn't acted on, for example "you have never used the Grasp".
- It is deterministic per seed, like the rest of the paper.

## Part D: 60 fps floor in the Windows full game (on this PC)

**Goal:** no frame over 16.7 ms in the late full game, with everything bought, all minions, all graves and districts, and a lot of loose loot.

**The work, in this order:**
1. **Measure.** The late-game stress test, `LateGameStress_EverythingUnlocked`, plus a Windows player build, profiled with the Profiler (Unity MCP or a Development build connection). Today the editor shows 3–24 MB of garbage allocated per frame, with spikes up to 586 ms, and 6,000–7,000 draw calls.
2. **Remove per-frame allocations.** Look in LINQ in Update, `GetComponent` calls, closures, strings, list copies, `FindObjectsByType`, physics queries without NonAlloc, and coroutines. Target near-zero garbage per frame in steady play.
3. **Rendering.** Cut draw calls and SetPass calls:
   - GPU instancing or the SRP batcher for repeated props;
   - culling for the district dressing;
   - the outline pass cost;
   - shadow casters;
   - LOD or impostors for far districts if needed.

   **No duller visuals:** the reviewed look stays.
4. **Simulation.** Minion AI, NavMesh pathing frequency and loot registries, with many items and agents.
5. **Lock it.** The stress test fails if any measured frame goes over 16.7 ms. Add a Windows-player bench run of the same scene, like the browser bench, to confirm in a real build.

## Order and process

1. A (bugs)
2. B and C (features)
3. D (performance), measured on the final feature set

Each part is a subagent-driven task with reviews; commits only on the owner's word.
