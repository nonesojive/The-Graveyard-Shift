# The Speedrunner (speedrunner)

**Outcome:** won at night 52 · lifetime Power 37,259 (threshold crossed during night 52, win fires on the Day after) · nodes owned 154 of 179 · game time 1:24:20 (5,060 s) · estimated real time 1:53:36 (SimPacing clock: timer + overtime + 45 s a day). Not capped (wall 2.0 min of 90).

## Fun
**Fun score: 6/10** (as this persona). The route is clean and the game never fought me: 0 stuck, 0 errors, nothing lost on the stairs, a purchase every single day. The first 12 nights are a good ramp (an intern on night 3, a district on night 4, the Grasp and Portal Pull by night 9). After about night 13 the player stops being the engine: I dug 119 graves in 52 nights (0-5 a night, 1-2 from night 30 on) while 22 minions did the rest. From there my job was to shop and press E on loot, and nights 25-52 blur together. Ending on "Open The Collapsed Vault" with 1,402 Power unspent says it: the last 10 nights had nothing I needed.

| Area | Score /10 | Why (one line) |
|---|---|---|
| Digging and work feel | 6 | Inferred only: 39 blows for 3 graves on night 1 looks fine; digging stops being my job by night 13. |
| Carrying and loot | 6 | tripEarly never hit "no room" (0 refusals), but carrying barely matters once minions haul. |
| Minions | 8 | The real game: 22 minions by night 51 and most of the Power (player deposits earned 14.8k of 37.3k). Strong sense of growth. |
| The upgrade tree | 7 | Readable radial web, every early pick was a new number. Several late chains are filler (see traps). |
| Economy and prices | 7 | Nights 1-12 buy 1-3 nodes each, never a dry day. Late game is flat. |
| Night/day pacing | 6 | 46 s then 61 s nights are tight; the later 76-106 s nights feel the same to a player who clocks off at the timer. |
| The map and districts | 5 | 12 districts opened, but nothing told me why; they were a Wood sink (I never explore). |
| Look and atmosphere | 8 | Moon, portal, workshop, lantern: cohesive and readable at a glance in every shot. |
| UI and readability | 7 | Paper and tree read well; stills carry no HUD so the rest is untested. |
| Theme ("Shift") | 7 | Night shift, the newsletter, "clock off by walking down the stairs": the joke lands. |

## My goals
Win in the least game time, never explore, clock off at the timer. The game allowed it: won at 84.3 game min / 113.6 est. real min, under the 120 min target. The sim for this exact persona over 10 seeds: median 122.9 min (109.6-131.9), so my run was about 9 min faster than the median. Nothing got in my way; if anything the game let me ignore most of itself.

## What took too long
- **Nights 1-8.** Eight nights for 12 nodes, with 2-4 graves a night. Fine as a tutorial, but a speedrunner feels these first minutes most (about 17 est. real min).
- **The last 10 nights (43-52).** Power is 2-3k a night against a 36k goal, so each night buys 1-3 nodes that do not change the pace (Bone Appetit VII, Keen/Brisk x4 chains, district Plots III-IV). None of it was needed to win.
- **Overtime was not the problem for me:** 445 s of overtime in 52 nights (about 9 s a night, 10% of play time), because I leave at the timer.

## What was over too quickly
The ramp from night 12 to 22 (income 52 -> 243 -> 250 -> 105 -> 327 Power a night). Several nodes landed in the same few days (Bone Appetit III, Intern II, Logger and Miner, Strong Backs) and I could not tell which one caused the jump. By night 22 the game had stopped surprising me.

## What confused me
- Why the Portal branch (Bone Appetit, Slow Dawn) matters more than the Tools branch. I never used Sharper Shovel past III (bot never mined ore either, so that is bot-limited). A real speedrunner would want that spelled out.
- Whether a district is worth opening. Opening cost 8-110 Wood each and nothing on screen says what it gives.

## Best moment
Night 13 (t about 1,014): the paper says 12 graves, 21 items, +243 Power; the night before it was +52. First time the minions clearly outran me. Close second: the night 1 paper, "In your pockets 3 Power, 0 Metal, 3 Wood", which tells a new player exactly where they stand.

## Worst moment
Nights 38-52. I cleared the shop each day, got bigger numbers, and nothing changed. And the end: the win fires on the Day after night 52 while I was still buying Wood nodes with 1.4k Power in the wallet.

## Bugs and oddities
- **Loot lost at the timer (policy, not a bug).** 376 items lost over the run, 0-5 a night early, 10-27 a night from night 36 (night 40 at clock-off: 96 lying, 7 on the way). The game handled it correctly. Design point: leaving at the timer is optimal for a speedrunner, so lost loot is free.
- **Minions crowd graves.** 38 `aimFail` events, all class botNav, mostly from night 11 on. Bot noise.
- **`warnings: 98` in run.json.** Not found in the event log; not investigated.
- **One possible first buy.** Night 1 earned 3 Power and 3 Wood; only Slow Dawn I (3 Power) was affordable (More Plots I costs 5 Wood). As designed, but every speedrun opens identically.
- Otherwise none found: 0 stuck (botNav or game), 0 errors, 0 lost on the stairs, 0 refused purchases.

## My decisions
- **Shop: branchPriority portal > minions > night > tools > graveyard > smelter > districts.** Night 1: Slow Dawn I (only option). Night 2: Skeleton Intern I and More Plots I. Nights 5-9 went on Portal Hunger/Pull and the Grasp before Diggers (night 6). The Grasp collected only 122 items in 86 uses, so it mattered less than I expected; the portal chain was not what made me fast, the minions were.
- **Districts last.** 12 opened anyway, because "cheapest in branch" buys them whenever other branches are unaffordable. That caused the late Wood spending (nights 41-52).
- **Smelter:** Build night 13, Bellows night 14, Stoker night 42, Second Crucible night 51. I never saw ingot totals in the log; for a speedrun it was a trap.
- **Carry: tripEarly.** 265 deposit trips, 0 "no room" refusals. Worked as expected.
- **Overtime: leaveAtTimer.** Every night ended `timer's up, hands empty`; overtime stayed 4-14 s. The sim run agrees it is the fastest policy for time.

## Top 3 changes I would make
1. **Make the endgame matter.** After about night 25 the player digs 1-4 graves a night and nothing new unlocks except bigger numbers. Give late nodes a visible effect (a new grave type, a district event) or shorten the tree.
2. **Show what a district gives.** Opening costs Wood and shows nothing. A tooltip line ("+3 plots, better dead") would turn it from a Wood sink into a choice.
3. **Win the moment the threshold is crossed, and show Power-to-win on the tree.** I crossed 36,000 during night 52 and the win only fired after the report; a speedrunner wants that number on screen.

## Persona-specific section
**The shortest route.** Win at night 52, 84.3 game / 113.6 est. real min. Sim for this persona: 49-59 nights, 109.6-131.9 min, median 122.9. So the 120 minute target sits right at the speedrunner's median; the fastest practical route is probably not far below 110 min.

**Skips and ordering.** No skip broke pacing. Power-first shopping kept everything affordable: no dry day, busiest day 6 nodes (night 22) against the cap of 8; the sim agrees (busiest 5-7, longest dry stretch 0-1).

**Mandatory nodes (by my run):** Slow Dawn I (only first buy), Skeleton Intern I (night 2), Skeleton Digger I, Zombie Hauler I-II (nights 10 and 21), Logger and Miner (night 12, income jumps the next night), Bone Appetit I-III, Slow Dawn II-IV (timer 61 -> 76 -> 91 -> 106 s), Strong Backs and Brisk Zombies.

**Traps for a speedrunner (judged from the tree and what bought nothing visible, not tested without them):** the Smelter branch (about 8 nodes), Banked Coals, Keener Edge, Boots, Bigger Sack IV-V, district Plots II-IV and Tier nodes, Bone Appetit past IV (up to 3,000 Power at VII), Brisk/Keen chains past II. I finished with 25 nodes unowned and 1.4k Power left.

**Overtime dead time.** About 445 s of roughly 4,475 s of play (10%) with my policy. The real cost of leaving at the timer is lost loot: 376 items, about 15% of the 2,435 deposited, up to 27 a night near the end. Waiting would have cost more time than it earned, so the game rewards leaving.

## Confidence
Good: the route, pacing numbers, prices and purchase order (summaries and purchase log) and the look (shots). Inferred: dig and carry feel (no hands on the mouse), the cause of the night 13 jump, and which nodes are traps. Not judged: the HUD (stills carry none), audio, hand mining (the bot never mines).
