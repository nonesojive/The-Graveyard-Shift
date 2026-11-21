# The Completionist (completionist)

**Outcome:** won at night 61 · lifetime Power 38,654 · nodes owned 174 of 179 · game time 2:34:22 (9,262 s) · estimated real time 3:03:17 (SimPacing clock: night timer + overtime + 45 s a day). Not capped; 0 errors, 0 stuck.

## Fun
**Fun score: 7/10** (as this persona). I got what I wanted: all 13 districts opened, all three grave types dug (24 Shallow, 54 Plain, 55 Family Plot), every helper kind, and the smelter bought at night 17. The first 8 nights were thin, though, and the late game becomes watching a swarm haul. The tree is a joy to open up, but the ring of "?" nodes is more tease than guide.

| Area | Score /10 | Why (one line) |
|---|---|---|
| Digging and work feel | 6 | Inferred only: 133 digs, 873 blows, nothing odd; but I spent nights 1-3 on trees because wood bought my first nodes. |
| Carrying and loot | 7 | Capacity grew 3 to 7; only 6 "no room" refusals all run. 180+ loose items lie around by night 61. |
| Minions | 7 | Five kinds, 22 at once by night 61; my first minion came only at night 8. |
| The upgrade tree | 8 | Great web, easy to read; 5 nodes unowned at the win. |
| Economy and prices | 6 | Wood-first routing made nights 1-7 earn about 7 Power in total. |
| Night/day pacing | 7 | 46 s opener right; from night 24 most nights run 60-100 s of overtime. |
| The map and districts | 8 | 13 openings spread over 53 nights, so something new kept showing. |
| Look and atmosphere | 8 | Moon, portal, floating lantern, crypt workshop read as one game. |
| UI and readability | 7 | Newsletter and tree clear; HUD not judged (shots carry none). |
| Theme ("Shift") | 7 | Night shift, newsletter and HR gags carry it. |

## My goals
Own every node, and see every grave type, district, minion kind and the smelter. The game let me do nearly all of it: 13 `districtOpened` events (Deadwood Thicket night 2, Open Quarry 3, Overflow Rows 5, Potter's Field 6, Waiting List 10, Hollow Grove 27, Old Mine Entrance 31, Chapel Ruin 33, Ossuary Garden 38, Lantern Orchard 39, Mausoleum Lane 45, Collapsed Vault 46, Family Terraces 53). Interns, Diggers, Zombie Haulers, Loggers and Miners all appeared (22 minions by night 61: 3 / 4 / 5 / 5 / 5). Build the Smelter night 17, Stoker 38, Second Crucible 49. I missed 5 nodes because I won first; the tree shot at the win (`n61_t9257_tree`) shows chain ends still unowned (Bellows III, Bone Appetit VII, Sharper Shovel V, Bigger Sack VI). Nothing got in my way except my own ordering.

## What took too long
- Nights 1-7: 0 minions and 0-3 graves a night. First dig at night 4 (t 307.8). Power earned in seven nights: 7. That is my policy (mixed targets, wood-first districts), but the game allowed it, and the pacing note says a helper by night 3; mine came at night 8 (Skeleton Intern I).
- Late overtime: nights 28-39 and 51-56 run 66-106 s over; 182 items were still loose in the last overtime log (night 61, t 9218).
- About 3 h estimated overall. The tree never goes dull, but nights 40-60 are the same night with bigger numbers.

## What was over too quickly
- Districts opened fast but held only 3 plots each, so the early ones (Thicket night 2, Quarry 3, Overflow Rows 5) changed almost nothing about what I dug.
- Smelter: bought at night 17, but I cannot tell how much it ran; the bot never mined ore.

## What confused me
- 21 of 62 explores ended `Unreachable` and 8 `Aborted` (33 arrived). The first (night 3, t 235) stopped at x 44 on the way to a locked area. I cannot tell fences from bot navigation. A locked district can be seen over the fence but not visited.
- At night 2 (`n02_t0195_tree`) every root already has a ring of "?" nodes. That is good for curiosity, but nothing says which branch, resource or district a "?" belongs to until it is one step away.
- Fresh districts looked nearly empty: 3 plots on unlock, and my dug count stayed 1-5 a night through nights 12-60 (the minions did the rest).

## Best moment
The tree at the win (`n61_t9257_tree`): Skeleton Intern, Grasp and Bone Appetit chains all gold. Second best: the first dug grave at night 4 (`n04_t0307_dug`), a clean pit with the bones lit green.

## Worst moment
Night 7 (t 576-689): 43 s of overtime, 0 Power, 3 trees, 14 Wood, to buy Deeper Records I. Nothing broke; it just felt empty.

## Bugs and oddities
- `nightStart` logs `graves: 0` every night, but the `minions` event 30 s later shows 8 graves (night 1) up to 104 (night 61). Most likely the summon wave had not yet run. Log oddity, not a game bug.
- Night 1 paper says "Graves opened 0 ... +10 Wood" with the "Welcome aboard!" message and no hint that graves pay Power and trees pay Wood. A missing nudge, not a defect. Text oddity: "Employee Of The Night: You, again." on issue 1.
- 58 `aimFail` on Family Plots, all class `botNav`: minions crowd graves. Bot limit.
- E on loot that does not fit: 6 `pickupNoRoom` and 4 tosses off the base. Known design question; I did not see it hurt.
- No game stuck reports, no stairs losses.

## My decisions
- **Shop order districts > graveyard > minions:** night 1 More Plots I (5 Wood), night 2 Open Deadwood Thicket, 3 Open Quarry, 4 Slow Dawn I, 5 Overflow Rows, 6 Potter's Field, 7 Deeper Records I, 8 Skeleton Intern I. It fits a completionist, but it was not what I expected: I thought each district would bring more to dig, and instead it delayed my first helper to night 8 (the sim's seed 1 buys one on day 3).
- **Mixed targets:** I felled trees on nights 1-3, 5-7 and 10. Wood paid the districts, so it served my goal, but it starved Power.
- **Overtime haulThenLeave:** left when my stack was in and little was landing (night 1, t 73.7: "nothing left for me to haul"). No stairs losses; late nights still ended with dozens of items lying.
- **Explore 0.6:** 62 explores, 33 arrived. Fine for sightseeing; they cost time.
- Sim, 10 seeds, my persona: win median 191.9 min (188-203), 170-174 nodes, longest dry stretch 1 night, busiest day 4-6 nodes. My real run won at 154 game / 183 est. real min, so my order is slower than the game's own median (162 min) but within the 4-hour limit.

## Top 3 changes I would make
1. Make a freshly opened district feel like content: either more than 3 plots on unlock, or a line on the paper ("The Thicket: 3 new plots tonight") and a tree marker. Early districts opened nights 2-6 but changed little.
2. Give a first Power route that does not need digging, or a night-1 paper hint that graves pay Power and trees pay Wood. A wood-first player sits at 0 Power until night 4.
3. Show completion on the tree: an owned count ("174/179") at the counter, and a hint of branch or resource on each "?" node.

## Persona-specific section
**Did I see everything?** Nearly. Grave types: Shallow, Plain, Family Plot all dug. Districts: all 13 opened. Helpers: all five kinds. Smelter: built, with Stoker and Second Crucible. I ended with 5 nodes unbought (end-of-chain upgrades), not hidden ones.
**Hidden or "?" too long:** the "?" ring shows from night 2, but deeper chains (Bigger Sack, Sharper Shovel, Bone Appetit) stay "?" until their parent is owned, so I could not plan ahead. By the end nothing was hidden.
**Unreachable:** 21 explores ended Unreachable. I cannot tell which were fences and which bot navigation, so I do not call it a bug.
**Content that never showed up:** none I can name. The known fact that forest and mine districts spawn fewer nodes than their data asks for was not visible in my logs. Ore and mine nodes: not judged, because the bot never mined.

## Confidence
Good: shopping order, pacing, economy, district and helper timeline (full 61-night log, sim over 10 seeds). Inferred only: digging and carrying feel, crowding, the HUD, whether failed explores were fences or nav. Shots viewed: first night, paper, trees at night 2 and 61, a dug grave, a mid-game yard, the workshop at the win.
