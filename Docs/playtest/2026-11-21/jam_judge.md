# The Jam Judge (jam_judge)

**Outcome:** stopped at night 6 (night limit, not the demo's end) · lifetime Power 40 (Metal 14, Wood 50) · nodes owned 12 of 28 · game time 11:30 (690 s) · estimated real time 14:09 (849 s, SimPacing's clock: night timer + overtime + 45 s a day). That matches my fifteen-minute budget, so this is a fair first-impression slice. The wall cap was not hit.

## Fun
**Fun score: 6/10** (as this persona). In fifteen minutes I understood the loop (dig, carry, drop on the portal, spend, repeat). The art and mood are well above jam average, and the newsletter and the necromancer's "free trial" gag gave me a line to remember. What held it back: my first 6 nights were thin. 3-4 graves a night by hand, 7-12 items, 3-11 Power a night, and the first helper arrived only at night 4. I never saw the game's hook (a crowd of minions) in the time I had. The loop is clear but the payoff comes after the point where a judge stops.

| Area | Score /10 | Why (one line) |
|---|---|---|
| Digging and work feel | 6 | Inferred: 39 blows on night 1; dirt and the pit read well in the dug shot; I could not feel it. |
| Carrying and loot | 6 | Every item went onto the portal base by hand (7/7, 8/8, 11/11); fine, nothing refused or lost. |
| Minions | 5 | One intern from night 4; graves per night doubled (4 to 8, 7) but one skeleton is no spectacle yet. |
| The upgrade tree | 7 | Reads at a glance (seal, branches, "?" nodes); 12 buys in 6 shops, always something to buy. |
| Economy and prices | 6 | Cheap early buys (3, 2, 5) feel good; by night 4 it is about one real purchase a night. |
| Night/day pacing | 5 | Overtime was 35, 9, 30, 54, 60, 41 s, as long as the 46-61 s nights. Real nights about 2-3 min. |
| The map and districts | 6 | Deadwood (night 3 buy), Quarry and Overflow Rows opened, but I never walked into any. |
| Look and atmosphere | 8 | Moon, fog, lanterns, glowing portal, hex-tiled crypt workshop: it looks designed. |
| UI and readability | 7 | Tree and newsletter are clear; the HUD can't be judged from stills. |
| Theme ("Shift") | 8 | The night shift is the game; see below. |

## My goals
Decide fast: fun, original, on theme, polished. The game let me. The title, premise and first night explain themselves. What got in the way: I judge on the first 15 minutes and the progression curve keeps the exciting parts (skeleton crews, districts in use) past that.

## What took too long
- Overtime. Night 4 (54 s) and night 5 (60 s) ran longer than the night itself with a single intern hauling, while I had nothing to do. A judge would walk away here. (Policy was haulThenLeave; whether the HUD's "nothing left to haul" line is obvious I can't see in stills.)
- The first helper: Skeleton Intern I (5 Power) was bought at t 293 (night 3 shop), because Slow Dawn, Garden Spade and More Plots came first (helpers weren't affordable yet).
- Idle time: 9-13 s a night.

## What was over too quickly
Night 1 (46 s, 3 graves). Fine as a tutorial, but I left it with 3 Power and no real decision.

## What confused me
- After night 1 the counter shows mostly "?" nodes. I couldn't tell whether Slow Dawn or the Spade mattered (bot didn't read tooltips; judged from the tree shot).
- Three of my 12 buys were district unlocks I never visited (Deadwood, Quarry, Overflow Rows). As a judge I would not know why they were worth Wood.
- The garden spade is a small trowel in the lower right; the tool never fills the frame, so dig feedback relies on the dirt and pit.

## Best moment
First deposit (n01 t37): the spinning rune on the portal's base with green streaks and loot pulled into the swirl. Close second: the mailman skeleton in his little cap, with a glow at his feet, handing over "The Daily Grind" ("Your prize is another shift"). That is what I would tell other judges about.

## Worst moment
Night 5: 60 s of overtime for 7 Power earned by me and 9 in the report, 0 crosses broken and one intern. It felt like the game was waiting for me.

## Bugs and oddities
- One `aimFail` on a Plain Grave, night 6 t 587.7: bot navigation (the bot's ray), not a game block.
- 5 `fumble` events: bot skill 0.6, not game faults.
- Stuck: 0 botNav / 0 game. Errors 0, warnings 4 (not examined). Lost on stairs: 0.
- Batch frame max spikes of 74-340 ms (night 5: 340 ms) with p95 under 3.1 ms. Batch timing, so inferred only, low severity.
- Night 5 has `dug 3, crossesBroken 0` while other nights break one cross per grave; likely Deeper Records I (bought day 4) gave non-cross graves. Plausible, not a bug.
- Nothing else found.

## My decisions
- **Day 1, Slow Dawn I (3 Power), then Garden Spade (2 Metal):** no helper affordable, so the cheapest in my branch order. Night 2 was 61 s as expected and dug 4 instead of 3.
- **Day 2, More Plots I (5 Wood):** same reason. It did nothing for me; I never filled my plots. Low value in a 15-minute run.
- **Day 3, Skeleton Intern I, then Open Deadwood Thicket (8 Wood):** helpers-first fired as soon as 5 Power existed. Night 4 doubled the graves (8 vs 4), as I expected. The district did nothing visible.
- **Day 4, Brisk Interns I (10 Power), Deeper Records I (14 Wood):** helpers kept winning. Night 5 graves went 8 to 7; no clear gain.
- **Day 5, Bigger Sack I (5 Metal), Open the Open Quarry (10 Wood):** the log shows no refused pickups, so the sack wasn't needed yet.
- **Day 6, Keen Interns I, Hatchet, Open Overflow Rows:** three buys, 12 nodes owned; the run ended before I could see any result.
- **Overtime, haulThenLeave:** all my items were in (lost 0), as expected. The cost was 30-60 s of waiting on nights 3-6.

## Top 3 changes I would make
1. **Get a crowd on screen within 10 minutes.** The first helper at game-minute 4.9 (night 3's shop, t 293) and one intern for four nights is too slow for a judge. Make the first intern buyable after night 1 or 2 and add a second early minion.
2. **Cut dead overtime.** It ran 35-60 s on nights 1 and 3-6 with one intern. Make the "go down the stairs" prompt loud, or shorten early overtime.
3. **Make the first district an event.** Three districts opened in 6 nights and I never entered one. Add a short "new area open" moment, a marker and a reason to cross the fence.

## Persona-specific section
**Scores against the Game Off criteria:**
- **Fun 6/10.** Clear loop, quick start, slow ramp.
- **Innovation 7/10.** Dig, carry a wobbly stack by hand, set it on a portal base, lose what you hold at dawn, plus an incremental tree and the necromancer's HR humour. Minions as the engine are standard; the handheld loot and the newsletter are distinctive.
- **Theme 8/10.** See below.
- **Presentation 8/10.** Consistent low-poly style, strong atmosphere, a real paper newsletter with writing, a readable tree. Nothing broken in 66 stills.

**How clearly it uses "Shift":** very directly. The player works the **night shift**: each run is one shift with a timer, you clock off by walking down the stairs, and the newsletter says "Shift #1". It **shifts between night and day**: you walk up the stairs from the workshop to start the night and down to shop. The third reading, **shifting from digger to boss** (tools and hands giving way to skeletons), is the strongest long-term idea, but in my 6 nights I was still the one digging (21 graves in total, most by me, a few by the one intern). A judge sees the first two readings at once and has to be told the third. The graveyard also **shifts every night** (it resets: "the dead get a fresh start"), and "Slow Dawn" literally lengthens the shift.

**One sentence from the judge:** "A gorgeous, funny night-shift incremental that nails its theme, but I clocked off before the skeletons took over the work."

## Confidence
Good on: purchases, earnings, night structure, theme, the look (66 stills, including first night, first dig, first deposit, mailman, paper, tree, two district openings). Inferred only: how digging and carrying feel, the HUD (stills carry none), district interiors (never entered) and whether the late game delivers. Balance beyond my run is from `sim.txt` (10 seeds, 6 nights): median 10 nodes and 53 lifetime Power, so my 12 nodes and 40 Power are typical; no seed reached the demo end by the 15-minute cut.
