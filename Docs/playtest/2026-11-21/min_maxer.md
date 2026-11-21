# The Min-Maxer (min_maxer)

**Outcome:** won at night 38 · lifetime Power 36,873 (plus 1,365 Metal, 2,299 Wood) · nodes owned 157 of 179 · game time 1:37:24 (5,844 s) · estimated real time 1:56:41 (night timer + overtime played + 45 s per day; the bot ran at 4x, 175 s wall, cap not hit, 0 errors, 0 stuck)

## Fun
**Fun score: 6/10** (as this persona). The first twenty nights are a satisfying number ladder: 3 Power on night 1, 166 on night 12, 531 on night 18, 4,818 on night 38. It is easy to see which node pays. From about night 25 the optimal play becomes "queue purchases and watch 15-23 minions work": the player digs 0-3 graves a night and the win falls out of whichever Power multiplier is cheapest. I found no hard exploit, but I found a dominant Power chain, a win slightly under the 2-hour target and several late sinks that buy nothing.

| Area | Score /10 | Why (one line) |
|---|---|---|
| Digging and work feel | 6 | Inferred from shots: pit, rim stones and bone read well; late on minions do most of the digging. |
| Carrying and loot | 6 | Toss-on-base works; 17-35 items lost a night from night 31; one `pickupNoRoom`. |
| Minions | 7 | Five roles grow to 23 minions and drive the economy; not optional after night 12. |
| The upgrade tree | 7 | Clear web, gold on owned; late nodes are long chains of near-identical percentages. |
| Economy and prices | 5 | Power ladder is smooth, but Metal and Wood stop mattering after about night 20. |
| Night/day pacing | 5 | Overtime is 80-97 s of a roughly 190 s late night; the day is a shopping stop. |
| The map and districts | 5 | 12 districts opened (night 5 to 36); I felt them in the numbers, not as places. |
| Look and atmosphere | 8 | Night-1 portal, lantern and moon are charming; workshop dim but readable. |
| UI and readability | 7 | Tree and paper are clear (paper and tree shots only; HUD not judged). |
| Theme ("Shift") | 6 | Night shift and the "Shift #1" paper fit; the mechanic is a reset loop more than a shift. |

## My goals
Win by the most efficient route and find the exploit. The game let me: 97 game minutes, 116.7 estimated real minutes. The persona sim over 10 seeds agrees (median 116.5 min, range 109.6-122.5), so this is the persona's real speed, not luck. `saveForBig` never had more than one dry night in a row.

## What took too long
- Overtime. From night 26 the timer is 91-106 s and overtime is 21-92 s, mostly 80-93 s. `clockOff` reasons late are "overtime cap" (night 38 t=5828: 36 lying, 35 on the way). Night 31 lost 28 items, night 38 lost 35.
- Nights 1-4 are 3-4 graves each with 23-32 s of overtime and no minion until night 3. By design, but flat.

## What was over too quickly
- The win. 36,873 Power at night 38 is under the 2-hour target (est. 1:56:41; sim seed 10 hit 109.6).
- Nights 11 to 18: Power per night went 28, 166, 121, 246, 216, 354, 256, 531 as Bone Appetit II-IV, Zombie Hauler II-III and Portal Pull landed.

## What confused me
- The "win" shot (`n38_t5837_win.png`) is the workshop with no victory art. Screenshots carry no HUD, so I can't say whether an ending showed.
- Seven Bone Appetit nodes and long Brisk/Keen/Strong Backs chains: which levels matter is not obvious from the names.

## Best moment
Night 12 (t=1159-1302): the shop after night 11 bought Bone Appetit II-III, Zombie Hauler II and Portal Pull in one visit, and the report jumped from 28.5 to 166.5 Power. That is the incremental click I came for.

## Worst moment
Night 38 end (t=5828): 36 items lying, 35 on the way at the overtime cap, 35 items lost, with Zombie Hauler V already owned. Nothing I could buy fixed it.

## Bugs and oddities
- **Late loot loss** (balance, not a crash): nights 29-38 lose 3-35 items a night to the overtime cap (night 38 t=5828). Repro: own all haulers, open 8+ districts, play to overtime.
- **Win payoff not visible in the log shots** (inconclusive, no HUD in batch).
- `pickupNoRoom` 1; 17 `fumble`, 13 slips, 8 E misses are my profile's skill (not findings); `aimFail` 29 only "minions crowd graves".
- 78 warnings in the run total; I did not read them in detail.
- No stuck reports (0 bot nav, 0 game), 0 lost on the stairs, 0 errors.

## My decisions
- **Night 1 Garden Spade (2 Metal):** the only affordable item. Night 2 then bought Intern I and More Plots I. Turned out as expected (night 3: 1 minion, 6 graves).
- **Night 3 Slow Dawn I (3 Power):** night 4 timer 61 s as expected.
- **Nights 5-8 Digger, Zombie Hauler, Logger, Miner:** the minion row filled in about four nights. Ore broke 0 times by hand (bot limit).
- **Night 9 big day (7 nodes):** Banked Coals, Bone Appetit I, the Grasp, Portal Hunger I, Axe II and two districts after two nights of saving. Night 10 bought one node and held 45 Power; night 11 bought 3; night 12 was the jump.
- **Night 24 bought nothing** with 481 Power held; nights 25-27 bought 4-6 nodes each. A one-night dip, as the sim says.
- **Night 33 held 2,498 Power** for Bone Appetit VII (3,000), bought night 34; the next night earned 4,545, almost double. The wait paid.
- **Overtime `haulThenLeave`:** I left when pieces trickled in; late nights hit the cap with 36 items lying anyway.
- **Stoker (night 20) and Second Crucible (night 22):** no ore ever reached the smelter in this run, so I can't confirm their payback.

## Top 3 changes I would make
1. Break the Bone Appetit line: it is the best score per cost from night 12 to 35 and VII at 3,000 Power gave the biggest single jump. Give it diminishing steps, or give the Power chain a rival worth saving for.
2. Fix late hauling loss: 17-35 items lost a night on nights 29-38. More carrying or a gentler overtime cap, so the biggest Power nights are not wasted.
3. Give late Metal and Wood a sink: the run ended on 156 Metal and 247 Wood unspent, while Miner V (2,000 Power) and Logger V (1,600 Power) still buy more of them.

## Persona-specific section
**Dominant chain:** Bone Appetit I-VII, with Zombie Hauler, Digger and Intern chains behind it. My portal-first priority and the value score picked Bone Appetit almost every time it was affordable. Of the 10 nodes bought for 1,000+ Power, 2 were Bone Appetit and 8 were minion chains (scores 0.04-0.07); late Power is driven by minion count and haul speed.
**Underpriced:** the opening. Garden Spade 2 Metal (score 0.64), Skeleton Intern I 5 Power, Slow Dawn I 3 Power and the first district Opens (8, 10, 12 Wood) all pay back within a night or two. Opening a district is cheap in Wood; its Plots nodes were bought freely too.
**Dead or useless:** (a) the smelter chain (Build, Banked Coals, Bellows, Second Crucible, Stoker) never processed ore here because the bot never mined; payback unknown. (b) Metal and Wood pile up late, so V-level miners and loggers (Power for resources nothing sells) are weak. (c) 22 nodes were never bought; I did not need them to win.
**Scales out of control:** Power per night 3 to 4,818 (about 1,600x) in 38 nights, which stays near the 36,000 target rather than running away.
**Never pays back:** the last purchases (night 38: Brisk Miners IV 1,300, Keen Diggers IV 2,400) can't pay back, since the run ended the same day.
**Rule check:** busiest day after night 3 in my run was 9 nodes (night 9 bought 7, night 22 bought 9, night 31 bought 10): above the "at most 8 nodes" flow target of the full game (the sim also shows 9, max 11, for this persona).

## Confidence
Good: purchase order, income curve, loss and overtime counts (from `summaries.json`, `events.jsonl`) and the sim medians. Inferred: dig and swing feel, how crowded the graves look, whether the ending plays. I looked at about 8 shots in detail (night-1 yard, first dug grave, paper, tree at night 1 and at the end, a late night view, the win shot, a district). Not judged: audio, HUD text, smelter payback.
