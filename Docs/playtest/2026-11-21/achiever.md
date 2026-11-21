# The Achiever (achiever)

**Outcome:** won at night 52 · lifetime Power 40,148 (threshold 36,000 per CLAUDE.md; the win fired in the day after night 52, t 8551) · nodes owned 176 of 179 · game time 2:22:37 (8,557 s) · estimated real time 2:48:27 (SimPacing clock, 45 s a day; the bot's days were about 10 s). Not capped (3.3 min of wall time). 0 stuck, 0 errors, 0 lost on the stairs. Full edition, seed 1034.

## Fun
**Fun score: 7/10** (as this persona). I got what I wanted: a clear ladder, a checklist that shrank night after night, and a win at 2:48 that sits inside the designer's 2 h to 4 h target (the sim for my policies says a 176 min median, so this run was typical). The first ten nights are properly satisfying: something to buy every day, minions arriving one role at a time. The back half is a long unlock treadmill where I stopped doing anything with my hands. From night 40 on I dug 0-3 graves a night while 68-86 graves a night were opened by minions, and the Power that finally ends the game arrives in the last dozen nights from Bone Appetit V-VII. I would still chase the 3 missing nodes, which is the persona's own verdict on the game.

| Area | Score /10 | Why (one line) |
|---|---|---|
| Digging and work feel | 6 | Inferred from blows and shots: reads well early, but the player stops digging by night 40. |
| Carrying and loot | 6 | Slots and the portal base are clear; 90 "no room" refusals, 78 of them one Woodcutter's Axe (night 11). |
| Minions | 8 | The best part: a new role per day for 10 days, up to 23 minions. Late they do everything. |
| The upgrade tree | 8 | Readable web, "?" teasers, gold maxed nodes; Bone Appetit VII glowing at the end of its line is a good last goal. |
| Economy and prices | 6 | Smooth early; income x3 in the last 8 nights makes the win feel back-loaded. |
| Night/day pacing | 6 | 46 s opener is tight. From night 25 almost every night ends at 90 s of overtime. |
| The map and districts | 7 | 13 districts opened one by one is a good checklist; the unlock moment is visible but quiet. |
| Look and atmosphere | 8 | Moon, portal, lanterns, newsletter paper all land (from shots). |
| UI and readability | 7 | Paper and tree shots are clear. HUD not judged (no HUD in shots). |
| Theme ("Shift") | 8 | Night shift, reset each dawn, "clock off by walking down the stairs" all fit. |

## My goals
Win and own the tree. The game let me: 176 of 179 nodes, win at night 52. The shop order (minions > portal > night > tools > graveyard > districts > smelter) never stalled: 0 refused purchases, 176 purchases, "nothing affordable" most days after the first one or two buys. What got in the way was that the three remaining nodes were not bought before the win ended the run; I could not tell which three, and the tree shot at night 52 showed Bone Appetit VII as the last bright node. Judging by the 2.5 h run time I could not have finished everything much sooner.

## What took too long
- Nights 1-3: 3 graves a night, 4-8 items. Power earned 4, 3, 7. The opener is slow by an incremental player's standards, but it is the owner's tuned 46 s, so I only note it.
- Overtime. From night 25 the overtime ran 80-96 s nearly every night (night 33 94 s, night 52 95 s) with 100-200 items lying late (`overtime` event night 52: lying 202, on the way 21). Each night is about 106 s timer + 90 s overtime + a day. The run is mostly waiting for zombies. My `haulThenLeave` policy chose this, but it chose it because the loot was still landing.
- Mid-game stretch, nights 14-40: 1-3 nodes a night, each worth very little visible change.

## What was over too quickly
- The first 10 nights buy 27 nodes. It felt fast and good.
- The last 10 nights: Power per night went 1,300 (night 46) to 3,100, 2,600, 3,300, 3,300, 4,300 (night 48-52) after Bone Appetit V, VI, VII. The ending sprinted.

## What confused me
- Wood and Metal. Night 1 paper shows "+4 Power +3 Wood" and the tree header shows Power, Metal, Wood, but nothing in my footage says Metal comes from goods and ore, Wood from crosses and trees, or that only Power wins. I knew from the profile; a new player may not (inferred; the first paper does say bones are for the Necromancer).
- E picks up or tosses. 90 refusals while carrying 3 of 4 (the axe is 2 slots) is the known "E on loot that doesn't fit throws your top item" design question; this run shows it is common mid-game (night 11: 42 refusals in one night).
- Where the win goes. The win shot (n52 t8551) shows the workshop and the counter; I cannot judge the army-rising ending from stills.

## Best moment
Night 6 to 10: Zombie Hauler, Logger, Miner, each a new role walking out of the portal ring, and the first district opening at night 4 (Deadwood Thicket, t 417) with the fence moving. Also the first deposit shot (n01 t35): the glowing eye rune with a cross sucked up into the swirl.

## Worst moment
Night 49-52: I dug 0-2 graves a night, 20 items deposited by me out of 190+, and spent the shift walking behind a crowd of 22 minions. The player is nearly irrelevant to the power curve by then (see persona section).

## Bugs and oddities
- **Overtime exceeds the stated 75 s cap** (wrong behaviour or sim-vs-game mismatch, low). Night 52 overtimeSeconds 95, night 33 94. The run index says "75 s overtime cap". Here the bot's clock is at 4x with 10 s days, so the cap may be in different units; I could not tell. Repro: let the run go to night 30+, read `overtimeSeconds` in `summaries.json`.
- **Loot lost every night in the late game**: `report.lost` 24-27 items per night from night 45 (of about 190 delivered). Matches the sim's "about 40% of Power lost to hauling". It is the game's design (zombie capacity), not a bug, but visible.
- **Purchase after the win**: `win` fires at t 8551.27 (night 52 Day); Bone Appetit VII is bought at t 8553.67, after it. Probably just the order of the bot's checks. Severity: none.
- 64 `aimFail`: minions crowd graves (bot limit, not a finding). 0 stuck either way.
- Nothing else found. 149 warnings in the run, not examined individually.

## My decisions
- **Shop order, `branchPriority`:** day 1 bought Slow Dawn I (3 Power) because "night" outranks "graveyard" and it was the only thing affordable; night 2 it bought Intern I plus More Plots I. It worked: nights 2-3 ran 61 s, and the intern joined at night 4 (`minionsAtStart` 1).
- **Minions first:** 6 nodes of the minion branch by night 10. Night 4 income jumped to 20 delivered items from 8. It turned out as expected.
- **Districts last-ish:** I opened Deadwood Thicket on night 4 and Open Quarry at night 5, only after the minions were in. District wood costs were never a blocker.
- **Smelter last:** Build the Smelter at night 23 (22 Wood), Stoker at night 44 (t 6944). I never mined ore myself, so I cannot say if the smelter loop pays.
- **Overtime, `haulThenLeave`:** I left when my stack was in and nothing was landing near me (`clockOff` events, e.g. night 1 t 52.9 with 0.7 s of overtime). From night 4 on the zombies kept hauling for 60+ s so I stayed. Loot lost to my choice: none (0 on the stairs).
- **Carrying, `depositWhenFull`:** 264 trips; tossed 889 items by hand onto the base. The Grasp (88 uses) fills a stack quickly; I bought Firm and Long Grasp I-III but the minions had the stack work by then.

## Top 3 changes I would make
1. Flatten the late income spike and give the player a job in the late game: Bone Appetit V-VII more than triple the nightly Power (1,300 to 4,300 in 6 nights) and my own deposits stay at about 20 items a night. Either spread Bone Appetit's late levels or give player digging a multiplier that scales with the tree.
2. Cut late overtime: 80-96 s of waiting, 24 items lost a night, from night 25 on. More zombie capacity earlier, or let the portal pull loot faster once the night is over.
3. Tell me what earns Metal and Wood, and what the win is, on the first night's paper or counter: a one-line goal ("Lifetime Power: 12 / 36,000") would have made my goal explicit from night 1.

## Persona-specific section
**Is the goal (lifetime Power to the win) clear from the first night?** Not from anything I saw. The newsletter says "Welcome aboard", "every bone you bring me" and the tree says Power/Metal/Wood, but no goal or progress bar appears in the paper (night 1) or the tree header. The win threshold is invisible in my stills (HUD not shown, so a HUD counter could exist; I can only say the paper and tree do not carry it).

**Reachable?** Yes, and on a good clock: 2:48 estimated real time, 52 nights, 176 of 179 nodes. The sim over 10 seeds says 164-190 min and 171-176 nodes, which matches the designer's target. The shop never stalled (the longest gap with no purchase was one night; 0 refused buys), and nights 2-6 each bought 1-3 nodes, as designed.

**Worth chasing?** The early game, yes: the minion web and districts. The tail, only because the checklist is still there. From night 25 on I mostly watched numbers rise; nights 40-52 earned 1,100-4,300 Power each versus 5-90 in nights 1-13, so the "win" is mostly set by the last few Bone Appetit nodes (Power per night x3.3 from night 46 to 52).

**Is it obvious what earns Power, Metal and Wood?** Partly. Power from remains (clear, the paper says bones), Wood from crosses, trees, branches (clear once you punch a cross: 3 Wood on night 1). Metal arrives late: 0 on nights 1-2, 2 on night 3, never above 106 a night; goods drop rarely. I bought tools mostly with Metal and was never starved, but Metal is the least legible resource. The bot never mined, so ore is untested here.

**Is there a dominant strategy that makes other branches pointless?** In this run, yes, in two places:
- Minions plus Portal Pull/Hunger/Bone Appetit carry the game. From night 40, 1-3 player-dug graves vs 68-86 total. Tools and the player's own branches (Sharper Shovel I-V, Boots, Bigger Sack) are almost irrelevant to the win time. They are in the checklist because I wanted the tree complete, not because they speed anything up.
- Bone Appetit: the multiplier nodes dominate late income. A min-maxer would skip the tools branch entirely. The sim for my shop order is 176 min; min_maxer won in 97 game min (117 est. real) in this same batch with a different order, so my balanced order is not the strongest. That is a point about balance, not a bug: ordering matters by a factor of 1.5.

## Confidence
Good: the economy over 52 nights (summaries and purchases are complete), the tree and the shop flow, the pacing numbers, the comparison with the sim. Inferred: dig and carry feel, the late-game visuals, the HUD, how the win screen plays out (the win shot shows only the workshop), and ore/smelter value (the bot never mined). I did not examine all 335 shots; about 12 were read.
