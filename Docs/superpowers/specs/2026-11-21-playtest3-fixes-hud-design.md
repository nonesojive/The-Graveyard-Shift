# Playtest 3 (night 6): bugs and HUD — design

Owner-approved 2026-11-21. Source: the owner's playtest notes to night 6 (`Untitled document (1).txt`) and four screenshots (overtime prompt at the stair top and crypt door, an intern holding its tool from the top). This is groups 1 and 2 of five; the guided first night (3), balance and newsletter jokes (4) and the world look (5) get their own designs later.

## Intent

Fix what the playtest showed was broken or confusing, and make the HUD read like a game instead of a debug overlay, before the tutorial work replaces the controls bar.

## Goals

### Bugs
1. **Cursor:** the game locks and centres the cursor itself whenever no screen needs it (after the shop, the report, settings, and when the window regains focus). In the browser the first click is the browser's own rule; the game requests the lock as soon as it is allowed.
2. **Dirt turns black after three digs:** diagnose first (dirt fill dropping past the ground cut-out, the pit walls, or the stencil), then fix so the dirt reads as dirt to the pit floor.
3. **Pick-up with a tool in hand:** E picks loot up only with hands (slot 1) equipped. With a tool, E on loot shows "Switch to hands (1) to pick up". The Grasp (F) follows the same rule. Toss and setting loot on the portal base follow it too (the stack is carried in the hands).
4. **Yellow light at the top of the crypt stairs** (screenshots 1-2: a warm haze filling the stairwell and the crypt doorway): find which glow decal or lantern makes it and tone it down or remove it.
5. **Minion tools:** shovel, axe and pick sit in the right hand's grip in every pose (screenshots 3-4: the intern's tool floats beside the hand, upright).
6. **Minion slide:** find why minions hold the first walk pose and glide (speed not reaching the animator, clip not looping, or a blend-tree threshold), and fix it so steps match speed.
7. **Deadwood Thicket dressing trees:** not breakable (no `Breakable`, not in `WorkRegistry`) and a visibly different model from the spawned resource trees (a gnarled tree from the KayKit Forest Nature pack, through AssetForge).

### HUD and effects
8. **Resource icons:** small icons rendered once from KayKit Resource Bits models replace the words Power, Metal, Wood in the HUD and on the upgrade tree's costs: `Gem_Medium` (blue) = Power, `Iron_Bar` = Metal, `Wood_Log_A` = Wood. Imported through AssetForge.
9. **Tool slot bar** moves to the bottom right.
10. **Controls bar** at the bottom is removed (the guided first night replaces it later).
11. **Overtime prompt:** smaller; the solid green glow becomes a more transparent green mist with small particles/motes. The haul line ("3 lying · 0 on the way") moves to the top right, smaller.
12. **Hand lantern:** glow shifted from yellow toward green; the lantern sits slightly further left.
13. **Loot glow:** the loot cue and glints are toned down while the timer runs and return to today's strength in overtime.

## Non-goals
- No balance changes, no tutorial, no newsletter copy, no district art (later designs).
- The dig feel stays parked.

## Constraints
- 60 fps floor stays (stress test and Windows bench); no per-frame allocation added to the HUD or prompt.
- No new realtime lights. No duller visuals beyond what's asked (the loot glow dims only during the timer).
- AssetForge for every model; never approve a checkpoint without the owner. Palette append-only.
- StatId append-only (none expected).
- Tests pass before commit; commit/push only when the owner asks.

## Approaches
- **Icons:** (a) render the KayKit models to PNG sprites once in an editor step — chosen: same models and palette as the world, one source; (b) hand-drawn 2D icons — off-style and needs art; (c) live 3D icons in the HUD — needs a camera per icon, costs frames.
- **Pick-up rule:** (a) require hands for E/F/toss — chosen (owner); (b) auto-switch to hands on E — rejected: silent tool swaps fight the 1-4 keys.
- **Dressing trees:** inert and distinct (owner's pick) rather than breakable and paying.

## Left to the builder
Exact icon size and placement, the mist's look within "more transparent, small motes", how far left the lantern moves and its green, how much the loot glow dims, and the root causes of items 2, 4, 5, 6 (each diagnosed before it is fixed, with a test or a review shot as proof).
