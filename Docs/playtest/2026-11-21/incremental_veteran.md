# The Incremental Veteran (incremental_veteran)

**Outcome:** won at night 49 · lifetime Power 37,542 (Metal 2,160, Wood 3,269) · nodes owned 168 of 179 · game time 2:10:08 (7,808 s) · estimated real time about 2:34:30 (9,272 s at 1x; the bot's days are about 10 s, SimPacing's clock charges 45 s a day). Not capped (wall 3.8 min), 0 errors, 0 stuck.

## Fun
**Fun score: 7/10** (as this persona). The curve is a real incremental curve: nights 1-3 are hand-fed trickles (3 Power a night), the first helper arrives at night 4, and from night 9 on something opens almost every day. Lifetime Power climbs roughly 100x between night 10 and night 49, and the shop was never dry for more than one night. What stops it being an 8-9 is the middle (nights 20-45), where a night is the same night with bigger numbers, and the ending, which is one paragraph of newsletter text on a win that arrives mid-shop. There is also no hook to go again.

| Area | Score /10 | Why (one line) |
|---|---|---|
| Digging and work feel | 6 | Only 3 graves a night for the player all run; the work stays a small verb (inferred from shots and blow logs, not felt). |
| Carrying and loot | 7 | Bot deposited 788 items by hand, 2 pickups refused for room, the base-and-toss loop is clear; E does two jobs. |
| Minions | 8 | The automation handover is the best part: 0 helpers to 22 by night 49, roles all visible. |
| The upgrade tree | 8 | Legible web, single-buy nodes, "?" teasers; the late chains (Bone Appetit VII, Digger V) are number bumps. |
| Economy and prices | 7 | Smooth ladder, no flat spots, but a +500% Power jump at night 19 and slower later nights. |
| Night/day pacing | 6 | Timer rises 46 to 106 s; overtime is 60-90 s of waiting from night 23 on, which feels like dead time. |
| The map and districts | 7 | 13 district unlocks give the "something new opened" beat; I felt it most at nights 4, 8-9, 27-45. |
| Look and atmosphere | 8 | The shots read as one game: lantern, runes, newsletter paper, crypt workshop. |
| UI and readability | 7 | Tree and paper are good; the paper's "dropped on the stairs" count is wrong (see bugs). |
| Theme ("Shift") | 8 | The Daily Grind and the free-trial gag carry the night-shift fantasy. |

## My goals
Reach the end and judge the curve, noting every flat stretch. The game let me: I won at night 49 with the cheapest-first shop and no night with zero purchases (summaries.json shows 1-8 nodes bought after every night). The flat stretches I found are the ones in the section below, not a dry shop.

## What took too long
- **Nights 1-3.** The player earned 3 Power a night (3 graves, 6-8 items), bought Slow Dawn I, then More Plots I plus Intern I on day 2, and the Deadwood district on day 3. That is the designed opening (sim: 3-4 graves), and as an idle veteran I accept it, but nights 2 and 3 repeat night 1's 3 Power with a slightly longer timer.
- **Overtime from night 23.** Overtime ran 77-92 s on most nights from night 23 to 37 and hit the 75 s cap often (night 40 clock-off reason "overtime cap", 23 lying and 27 on the way). My policy was haulThenLeave and I still waited a minute a night while zombies walked. Idle seconds a night rose from 5 to about 11.
- **The middle, nights 20-45.** Per-night Power went 500, 236, 415, 236, 313, 367, 398 (nights 20-26), 450-1,070 (27-39), then 1,300-3,700. Ten nights of the 500 band reads as flat even though 3-5 nodes were bought each day, because most were +20% swing or walk nodes (Brisk/Keen x Digger/Logger/Miner) that I cannot feel.
- **Late chains.** Bone Appetit V-VII, Digger IV-V, Miner IV-V at the end are purchases for the sake of the number.

## What was over too quickly
- **Nights 19-20, the only big step.** Night 18 earned 83 Power, night 19 earned 469 and night 20 506. That follows Bone Appetit III on day 18 and the Brisk/Keen worker wave on day 19 (7 nodes), then 8 nodes on day 20. I loved it and wanted more steps like it, spaced out, instead of one jump and a plateau.
- **The ending.** The win fires at night 49's paper at t 7,802 s: a boxed "Special Announcement: The Necromancer's army rises. Congratulations on your promotion. You are now also dead." Then the run goes straight to the shop and the bot bought Skeleton Digger V. No scene, no army, no pause.
- **The final 20% of the tree.** 168 of 179 owned; the last 11 are the most expensive and I never missed them.

## What confused me
- Whether the player still matters late. At night 49 the player deposited 17 items out of 159 (about 11%); the minions did the rest. That is the idle-game handover working, but nothing tells the player when the job changes from "dig" to "manage" and there is no new verb at the handover (the Grasp came at night 12 and did little: grasp events log `got:0`).
- The newsletter reports "28 items dropped on the stairs" at night 49 (and 21-32 on 9 nights from 36 on). The player was carrying 0 and `lostOnStairs` is 0.

## Best moment
Night 4: the first intern appears while Power jumps 3 to 12 and Deadwood Thicket and Open Quarry open on the same day (t 392-394, shots `n05_t0401`, `n05_t0402`). The "I have a helper and new land" beat is exactly the incremental itch. Second: night 19-20 (above). Third: reading the free-trial joke that got worse as I got richer.

## Worst moment
Night 49: 108 items lying and 28 on the way when I clocked off, 2.9K Power earned, then a newsletter telling me off for dropping 28 things I never held. The win came in the same minute, so the game's last act was a grumble.

## Bugs and oddities
- **"Dropped on the stairs" count is wrong (text/wrong behaviour).** Night 49, t 7,793-7,798: `clockOff` carrying 0, lying 108, onTheWay 28; `nightEnd lostOnStairs:0` but `reportLost:28`, and the paper prints "Dropped on the stairs 28" and the Necromancer says "28 items left on the stairs. The stairs are not a filing system." Same on nights 36, 37, 40, 41, 43, 45, 47, 48. Repro: clock off in overtime with minions still carrying. Looks like the report counts items still in minion stacks or on the way as the player's stair losses. Severity: text, but it blames the player for something they did not do.
- **Overtime loss is large and invisible (design).** 108 lying at night 49's end; summaries show `reportLost` 20-32 per night from night 36. The player has no way to know hauling is the bottleneck, other than the HUD line (not visible in shots).
- **Grasp does little (inferred).** 101 `grasp` events, early ones `got:0, carrying:1, range:4`, which suggests loot was usually already in hand or out of range; the bot knows where loot is, so this is probably bot noise. I mention it only as a question of whether F is felt.
- Minions crowd graves (the 56 `aimFail` are all Family Plot targets, botNav, not a game block).
- Stuck: 0 botNav, 0 game.

## My decisions
- **Shop cheapest-first, branch order minions, portal, night, tools, graveyard, districts, smelter.** Night 1 Slow Dawn I (3), night 2 More Plots I plus Intern I, night 3 Deadwood Thicket (the cheapest thing left). It worked: no dry night, and by night 12 I owned 30 nodes. Cost: I bought Open Deadwood on night 3 before Brisk Interns I, delaying the first speed node. Weaker side: cheapest-first buys many +20% nodes before the big Bone Appetit steps, so the 500-Power plateau (nights 20-26) was partly my own ordering; the persona would have pulled Bone Appetit IV-V earlier.
- **Smelter last.** I bought Bellows, Banked Coals and Build the Smelter at night 12 only because they were cheap. I never felt the smelter; it did not change my income curve (the bot never mined by hand).
- **depositWhenFull carry.** Deposits per night rose from 6 to about 25 by hand; no losses on stairs from policy. It fit, and the next nights showed no stack waste.
- **haulThenLeave in overtime.** Nights 1-18 ended in 2-68 s of overtime; from night 23 I hit 80-90 s or the 75 s cap, so I left with 20-30 items on the way every night. I expected a clean haul; the result was a hard cap and a rebuke from the paper. I would now clock off earlier on those nights.
- **exploreRate 0.25.** 15 explores, 13 districts opened. Exploring is only the bot walking; it does not change the economy.

## Top 3 changes I would make
1. **Earn the ending.** A win that stops the run with a boxed paragraph is the weakest beat. Give the army a short scene (minions pour out of the portal, or a count-up of "your army: 22"), then offer to keep playing or restart.
2. **Add a prestige or "New Hire" loop.** The thing I want after night 49 is a second run with a reason: a "clocked out, promoted" reset that keeps one or two tree nodes or a district. The tree already has 13 districts and a seal; a re-seal at 36,000 Power is a ready hook.
3. **Break the night 20-45 plateau with bigger, rarer steps.** Replace some of the 4-5 +20% speed nodes per day with fewer, visible ones (a new grave tier, a new minion kind, a new verb such as the smelter doing something), and cut overtime from 75-90 s to a shorter clock-off so the minions' hauling is not a minute of waiting.

## Persona-specific section
**Is the growth curve satisfying?** Mostly yes. Early game (nights 1-19) is excellent: the first purchase at t 68 s, first helper night 4, something affordable every day, per-night Power 3 to 83. Night 19 is a jump to 469 and the curve is then roughly 3x every 10 nights (about 1,000 at night 35, 3,700 at night 47). It is a power curve, not a plateau, but the log-linear price ladder keeps the "number go up" ratio steady, so it feels like walking up a long ramp instead of an exponential spike; the sim backs this up (10 seeds: wins at 160-175 min, longest dry stretch 1 night, busiest day 5-6 nodes). My run (about 154 min est.) is a little under the sim's median (167), consistent with exploring and a skill 0.75 player.

**When did it start running itself?** Around night 9-10, when minions went to 3-5 and their deposits passed the player's (night 9: 25 deposited, 9 by me). By night 19 the minions were 8 and by night 49, 22, with me at 11% of deposits. It was good: that handover is the genre's payoff and the Zombie Hauler/Logger/Miner split makes it visible. It would be better with a verb that keeps me involved late (a bigger Grasp, a boss grave).

**Is the ending a payoff?** No. It is on-brand text ("You are now also dead") but it arrives as one line in the paper, mid-shop, and the run just carries on buying the next node. As a veteran I expected a counter-roll, an army, or at least a "what's next".

**Prestige / second run?** Yes, I would want one. A promotion reset would also fix the long middle, since a second run could start with a district or helper kept. The seed-fixed grave spots and a tree this big (179 nodes) are ready for it.

## Confidence
Good: the number curve, purchase cadence, minion handover and flat stretches (from `summaries.json`, `sim.txt` and the purchase events), and the newsletter text (from the paper shots). Weaker: hand feel of digging and the stroke, which I could only infer from blow counts and stills (the bot's `blows` and `slips`); the HUD (no IMGUI in batch shots, so I could not judge it); the late-night visuals (the shots show the yard at night 39 with a few graves, not the full 77-grave crowd). The Grasp conclusion is a guess from the log. The paper's "dropped on the stairs" figure is observed; the cause (minion stacks counted as the player's) is my inference.
