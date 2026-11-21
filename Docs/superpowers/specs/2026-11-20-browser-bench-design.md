# Browser bench: late-demo performance in the real WebGL build

The owner wants to test browser performance near the end of the demo, with the demo's unlocks, loot and minions. The editor's `LateGameStress_DemoCap` measures this in the editor, which isn't WebGL. The real browser build ships without debug keys, so the late demo can only be reached by playing for about 30 minutes.

## Goal

A **bench build** of the WebGL demo that starts in the late demo and reports frame-time numbers, served locally and driven from the built-in browser.

- **Build:** `ReleaseBuilds.BuildWebGLBench`, output in `Builds/WebGL_Bench`. It is the same as `BuildWebGLDemo` (same quality tier, compression, demo cap) plus the scripting define `GS_BENCH`. It is not a Development build, so the numbers are representative. The shipping `BuildWebGLDemo` must not contain any bench code: everything is inside `#if GS_BENCH`.
- **What `?bench=1` sets up**, from the page URL. Without the parameter, the bench build plays like the demo.
  - Every node the demo sells is owned, through `UpgradeService`, as `LateGameStress_DemoCap` does.
  - The demo's districts are open.
  - A night starts.
  - Every other grave is dug out, and every other tree, cross and ore vein is broken, as the stress test does, so the loot lies about.
  - The smelter is fed, if the demo owns it.
  - The player stands at the stair top looking north.
  - Reuse the stress test's setup logic by moving it into a shared runtime helper that both use, not a copy.
- **Overlay:** an on-screen readout (top right, small) shows live FPS and the frame-time p50/p95/p99 over the last 300 frames. It also shows the loose-loot count, minion count and grave count.
- **Results to read back:**
  - Each 300-frame window is logged to the browser console as one JSON line: `{"bench":true,...}`.
  - `?bench=1&views=1` steps through the stress test's three views (stairtop north, yard west into districts, portal south over the map), 300 frames each, logs each, then logs `{"bench":"done"}`.
- **Night length:** the bench night doesn't end during the run. Use a long night via a stat modifier, only in bench mode.

## Process

1. Build it, serve it with the existing `.claude/launch.json` pattern (a new config for `Builds/WebGL_Bench`), and run `?bench=1&views=1` in the built-in browser.
2. Read the console JSON. Compare it with the editor's `Review/perf/lategame_demo.txt`.
3. Shut the server and the tab down afterwards.

## Non-goals

- No gameplay changes.
- Nothing that ships in the demo or the full build.
- No profiler hookup.
