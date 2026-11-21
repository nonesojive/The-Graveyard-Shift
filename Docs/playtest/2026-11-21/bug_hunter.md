# The Bug Hunter (bug_hunter)

**Outcome:** stopped at night 9 (night limit, not the wall-clock cap, so the run is complete for 9 nights) · lifetime Power 5 (Wood 63, Metal 0) · nodes owned 6 of 28 · game time 22:08 (1328 s) · estimated real time 26:15 (1575 s at 45 s a day, 4x bot time scale)

## Fun
**Fun score: 5/10** (as this persona). I set out to break it and could not. Nine nights, 0 errors, 0 stuck (botNav or game), no softlock, no lost or duplicated loot. For a bug hunter that is a good sign for the game and a dull evening for me. The most interesting thing I found is not a bug but a shape: my "mixed" target policy picked bare-handed trees over graves 13 to 3, and the game let me live on Wood alone for nine nights, which exposes how thin that path is. The look carries the run: the portal, the lantern and the newsletter paper all land.

| Area | Score /10 | Why (one line) |
|---|---|---|
| Digging and work feel | 6 | Inferred only: 263 blows and 67 slips, but the pit shots (n06 t755, n08 t1047) read well: stone rim, dark floor, bone in the hole. |
| Carrying and loot | 7 | Every pickup (38) was matched by a toss (38); 36 landed on the base, 2 were `miss` throws, nothing vanished. |
| Minions | n/a | I never bought one (Skeleton Intern I costs 5 Power; I held 0-2). Max minions 0. |
| The upgrade tree | 5 | Clear and pretty, but the district branch hangs off-screen and I bought four district unlocks I did not need. |
| Economy and prices | 5 | Every price and wallet change checks out; Wood is easy, Power is starved if you do not dig. |
| Night/day pacing | 5 | 46 s nights are fine; my own stayToCap made each night about 82 s of overtime with nothing left to carry. |
| The map and districts | 5 | Opened 4 districts; saw only the yard and the Deadwood Thicket saplings. Fences and the district seam read fine in the shots. |
| Look and atmosphere | 8 | Moon, portal swirl, glowing lantern with wisps, lantern avenue, the daily-grind paper. Strong. |
| UI and readability | 6 | The tree and paper read well. Cannot judge the HUD from batch shots. |
| Theme ("Shift") | 7 | Night shift, newsletter, "Employee of the night" all sell it. |

## My goals
Crash it, softlock it, get stuck, find wrong behaviour. The game gave me nothing: no crash, no stuck spot (0 botNav, 0 game, 0 nudges), 0 errors. Not tested: the run never carried loot onto the stairs (every `clockOff` shows carrying 0, `lostOnStairs` 0/0), never walked into the kerb on purpose, and never mined. So the stairs-loss path and the fence edges are untested by this run, not proven fine.

## What took too long
Overtime. With stayToCap every night ran its 46 s timer then about 82 s of overtime, though the overtime logs show nothing left to haul on 8 of 9 nights (`lying`/`onTheWay` 0 at the cap, e.g. n4 t489 `lying 0, onTheWay 0`). That is my policy's choice (a real player would walk down), but note the game never ends the night itself when the haul is done. Each night cost ~173 s real, so over half of it was waiting.
Also the first buy: night 1 earned only Wood, and the only affordable thing was More Plots I, which a tree-cutter does not use.

## What was over too quickly
Nothing. A tree (4 Wood for a sapling, 6 for a tree, about 16 s bare-handed in the logs) is worth more per second than a shallow grave (1-3 Power, 7 s plus 2.5 s for the cross), so my bot never had a reason to dig.

## What confused me
- On the tree screen the district nodes are off the bottom of the view (long lines run off the screen in the n01 t143 and n09 t1323 shots). A player has to pan to find them. Inferred from the shots.
- Why does Open The Open Quarry exist in the demo for someone with no pickaxe? I paid 10 Wood for a mine I could not use (the bot never mines; a real player could with Old Pick).
- At night start the `nightStart` breakables count (17, 17, 16, 16, 17...) does not include the forest nodes the bot was cutting by night 3 (Dead Sapling at 36.6, 6.8). I think the count is taken before the district nodes finish summoning; I could not confirm.

## Best moment
Night 1 t62: the first branch spinning down into the portal's rune circle with green leaf-motes, then the Daily Grind issue 1 ("Your complimentary trial of Eternal Employment continues").

## Worst moment
Night 3: a whole night for 2 branches and 4 Wood (the Dead Tree at 33,15 was not finished when the timer ended), then no purchase. Two nights in a row (3 and 6-7) with no buy. The sim's longest dry stretch for this persona is 1; mine was 2 (nights 6 and 7 bought nothing, also night 3).

## Bugs and oddities
None found that I would call a game bug. Details:
1. **Wallet and prices all consistent.** Wood: 8-5=3 (More Plots I), 3+6-8=1 (Deadwood Thicket), 5+12-15=2 (Potter's Field), 2+8-10=0 (Open Quarry), 13-12=1 (Overflow Rows); Power 5-3=2 (Slow Dawn I). Lifetime Wood 63 and Power 5 match the per-night report totals. Slow Dawn I gave the +15 s (night 9 timer 61).
2. **Loot conserved.** 38 picked, 38 tossed, 36 deposited plus 2 deliberate misses that were picked back up (n4 t503). No vanish or duplicate seen.
3. **Eight warnings** in `run.json` (`warnings: 8`) with no event text in the log. I cannot say what they are. Worth a look at the Editor log. Severity unknown.
4. **Design oddity (not a bug):** E with an empty stack and loot not under the crosshair returns `none` (4 times, 2 of them `miss`): harmless. The known case, E on loot that does not fit throwing your top item, was never hit (capacity 3, my stack never overfilled).
5. **Overtime never ends on its own** when nothing is left (see above). Wrong only if the doc's "head down the stairs" prompt is meant to be skipped; the HUD text itself I cannot see.
6. The target log shows the bot walking 25-49 m to single Dead Branches in the Deadwood Thicket in overtime (n9 t1253 at 49 m). Bot omniscience, not a game fault.

No stuck reports this run (0 botNav, 0 game).

## My decisions
- **Shop random:** bought More Plots I (n1), Open Deadwood Thicket (n2), Open Potter's Field (n4), Open Open Quarry (n5), Slow Dawn I and Open Overflow Rows (n8). Fits a hunter who clicks at random. It was a bad run for my Power: four of six buys were districts (45 Wood), none helped a Wood-only bot except Deadwood, which gave a forest to cut. Next nights I did get more trees (n3 onward), but Power stayed at 0-5.
- **Mixed target:** chose trees (13 felled) over graves (3 dug, nights 6 and 8). Expected a mix; the values in the log (tree 4-6, grave 2.5) explain why it never mixed.
- **Greedy carry:** hauled when full (3 slots) or at overtime. Worked every time.
- **stayToCap:** waited the full 75 s overtime on all 9 nights for nothing. Expected to catch late loot; there was none.

## Top 3 changes I would make
1. Make the first Power purchase reachable without digging, or tell a tree-cutter plainly that Power comes from graves: my night-1 shop had only More Plots I affordable (Slow Dawn I costs 3 Power and I held 0).
2. Let overtime end once there is nothing left to haul (or make the stairs prompt impossible to miss), so the wait is not 80 s of nothing.
3. Put the district nodes in view when the tree opens (or add a "districts" jump), and say what a locked mine or forest gives before charging 10 Wood.

## Persona-specific section
Crashes: none (0 errors, 0 bot exceptions, 8 unexplained warnings). Softlocks: none; every night ended, every report was taken (9 of 9), every Day started. Stuck spots: none (0/0). Loot that vanishes or duplicates: none seen. Wrong prices: none; all six buys charged the documented amounts (More Plots I 5 Wood, Slow Dawn I 3 Power) and the district costs matched what the wallet showed. Behaves unlike the docs: nothing definite. Two soft points: the `nightStart` breakables count and the "Nothing left to haul" overtime that does not close itself. Untested (my profile asked for it, the run did not do it): carrying onto the stairs, fence and kerb walking, shopping in odd orders under pressure, and swinging at air (that is only `slip`/`miss`, which are bot noise).

Bot navigation versus game: nothing in this run counted as either.

## Confidence
Good: the economy arithmetic, loot conservation, the night flow and the report, from the events log. Medium: the look and the tree layout from 14 shots. Inferred only: dig feel (judged from blow counts and pit stills), the HUD (no text in batch shots) and anything about minions, mining, the smelter and the stairs, which this run never touched. The sim for this persona (10 seeds) averages 13 nodes and 77 Power in 9 nights because it digs nearest first, so my 6 nodes and 5 Power come from the bot's tree choice, not from the game.
