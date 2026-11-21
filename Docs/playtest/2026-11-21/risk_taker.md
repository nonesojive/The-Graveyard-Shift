# The Risk Taker (risk_taker)

**Outcome:** won at night 35 (t=6355, lifetime Power 37,361), played on to the night limit of 40 · lifetime Power 59,584 · nodes owned 167 of 179 · game time 2:03:26 (7,406 s) · estimated real time about 2:21:25 for all 40 nights (8,485 s, 4x time scale, SimPacing clock of timer + overtime + 45 s a day); the win itself is at roughly 2:04 by proportion (inferred). Not capped (174 s wall of 60 min). 0 errors, 0 stuck.

## Fun
**Fun score: 6/10** (as this persona). The loop is charming and the portal, lantern and newsletter sell the tone. But my whole identity was "stay and push", and the game gave that very little to push against. For 25 nights my stack was 2-3 slots and then 7; the stairs loss that is supposed to bite cost 1-6 Power until night 21, and overtime was a clock I watched run out. The real risk, a hundred loose items lost at dawn, belongs to the minions, not to me.

| Area | Score /10 | Why (one line) |
|---|---|---|
| Digging and work feel | 6 | Inferred from stills and 425 blow events. The shovel-in-pit shot (n34) reads well; by the late game I dug 0-3 graves a night because minions took over. |
| Carrying and loot | 5 | Stacks cap at 7-8 items (79 trips at 7). "Huge stacks" never exist; the E pick-up-or-toss design showed up as 25 refused pickups (Grave Signs at 6/7, n31). |
| Minions | 7 | 23 minions by night 33; they carry the economy (3,744 deposits, 584 by me). Strong, but it makes the player marginal. |
| The upgrade tree | 7 | 167 purchases, 0 refused. Always something to buy; the order was my profile's, so I could not judge the tree's readability. |
| Economy and prices | 6 | 0 dry nights, but Power per night goes 5 to about 4,000, so late prices barely register. |
| Night/day pacing | 4 | Every night ends in about 80 s of overtime. Early on that is dead air. |
| The map and districts | 6 | 13 districts opened. They show up as new shots; I could not see in the log that I ever needed to walk there. |
| Look and atmosphere | 8 | Moon, portal, lantern with wisps, pit with its bone (n01 dug shot) and the paper all look finished. |
| UI and readability | 6 | Only the paper and the portal shots count, since shots carry no HUD. The newsletter is clear and funny. |
| Theme ("Shift") | 7 | Night shift, clocking off, HR forms and "overtime is a state of mind" all land. |

## My goals
My goal was to push every night to the limit: biggest stack, longest overtime, never the safe walk down. The game let me do it mechanically: all 40 nights ended in a `stayToCap` clock-off at 75-102 s of overtime, and 35 items (17 events) were lost on the stairs by my own choice. What got in the way was that nothing was at stake for most of the run. The stairs loss was 0-2 Power through night 20. Only from night 27 did I carry something worth losing: 34 Power at night 28, 478 at night 34, 683 at night 40, always 1-5 items. The risk only exists once the economy has inflated past the point where it matters.

## What took too long
- **Overtime on nights 1-12.** Night 1: at the clock-off I carried 0, 0 lay, 0 were on the way, and I stood there until t=127.7 (about 75 s) anyway. Nights 3 and 4 were the same (0/0/0). By the game's own text the HUD says "Nothing left to haul". That is partly my policy, but it shows overtime only matters once there are minions and loot to haul.
- The 12 nights before the first big purchase wave (night 12: 9 nodes, 336 Power) were slow at 3 graves a night.

## What was over too quickly
- The 46 s first night. I got 3 graves, 6 items, 5 Power in the first 135 s of the run. A first purchase (Skeleton Intern I) came at t=142. That is a good hook, not a complaint.
- The win itself (night 35, t=6355) had no beat: the shot is the workshop with the lantern. I could not tell from the log whether the "army rises" ending showed, and played on without it stopping me (inferred: the run kept going to night 40).

## What confused me
- E picks up and tosses. 25 `pickupNoRoom` events at 6/7 slots show the player stuck beside loot that does not fit; the known E-tosses-your-top-item rule makes that worse. Also 36 E misses (bot noise, but it is the same design question).
- "Lost" in the nightly report is large late (26-33 items most nights from night 34) and I could not tell if the paper tells the player that loose loot is the loss, not the carried stack.

## Best moment
Night 1, t=38: the first deposit. The rune circle on the dais, the green streaks and the lantern in the corner of the frame are a great payoff for six slow minutes of nothing (shot `n01_t0038_first_deposit`). Close second: the mailman in the workshop with the green pool under his feet, and the newsletter "Clause 7: overtime is a state of mind", which is a joke aimed at exactly my playstyle.

## Worst moment
Night 40, t=7397: two items worth 683 Power lost on the stairs with 123 items lying and 12 on the way when I walked down. A 683-Power loss is real, but it is invisible: nothing in the log tells me it was a big deal, and the loose loot dwarfs it.

## Bugs and oddities
- **Stuck:** none (0 botNav, 0 game).
- **Overtime ends only at the cap with no way to say "done":** the persona waits 75 s with nothing happening (nights 1, 3, 4). Wrong behaviour? Not a bug, a design gap (see top changes). Repro: night 1, do not walk down once the HUD says there is nothing left to haul.
- **pickupNoRoom spam:** the same Grave Sign refused at t=5409.87, 5410.53, 5411.2 on night 31 (6/7 slots). Wrong behaviour only in the sense of design: the same press fails repeatedly without telling you what to do. Mark: game design, not bot navigation.
- **Forest and mine districts spawn fewer nodes than their data asks for** (known game fact). `oreBroken` was 0 on all 40 nights and `treesFelled` 4 in total, so I did not touch it; the bot never mines ore.
- 102 warnings were logged (0 errors) and I did not trace them.
- Minions crowd graves (the 36 `aimFail`s).

## My decisions
- **Shop `saveForBig`, order tools > portal > night > minions > graveyard > districts > smelter.** Night 1: nothing affordable. Night 2: Skeleton Intern I (5 Power), then Slow Dawn I (3) and More Plots I (5 Wood). The "best value" scorer overrode my tools-first order on the first days, as the 5 Power intern was the best deal. Night 3: Garden Spade, Skeleton Digger I, Deeper Records I, Open Deadwood Thicket (4 buys). The next nights confirmed it: from night 4 to 11 I bought 1-6 nodes a night and never had a dry night. By night 12, 9 buys in a day. I did not hit the demo cap, so the full tree is what I saw: 167 of 179 at night 40.
- **Carry `greedy`:** trips at "stack full" (95) or "overtime: haul what I hold" (105). Night 1 the first trip was at t=34.9 with 3 of 3 slots, so I hauled as soon as I filled. Expected: bigger stack, bigger risk. What happened: my stack was never bigger than 8, so greedy meant a lot of short trips.
- **Overtime `stayToCap`:** every night, 40 of 40. Expected: more loot. Early: nothing came of it. Late: 20-30 items per night landed in the last 15 s (night 38: 30), so it was worth it from about night 25.
- **Stairs losses (35 items):** expected and accepted; none were a surprise because they were my policy.

## Top 3 changes I would make
1. Let overtime end sooner when nothing is left, or pay a reason to stay: tell the player the lying/on-the-way count at the cap, or run overtime only while something is moving. The 75 s of dead standing on nights 1-12 is the worst pacing in the run.
2. Make the stairs loss mean something early: scale it with the carried stack (bigger capacity upgrades earlier, or a visible multiplier on a full stack) so a risk-taker has something to gamble from night 3, not night 27.
3. Make E harmless when loot does not fit (refuse with a message rather than toss) and show "N items lost at dawn" on the paper so the real loss, the loose loot, is visible.

## Persona-specific section
**Is the risk of losing the stack meaningful?** Not for most of the run. Of 17 stairs-loss events, 12 cost 6 Power or less, and the first one worth 17 was night 21. The first loss over 30 Power was night 28 (34), 29 (36) and the top three came at nights 34 (478), 38 (273) and 40 (683). The stack is 2-3 slots to night 12 and 7-8 after, so it can never become a "huge stack that I could lose". The loss I should be afraid of, loose loot at dawn, was 7-33 items a night, but that belongs to the minions' hauling, not to my choice. As a design, the threat only becomes real when the player is carrying 1-3 big pieces (corpses) late.

**Is overtime worth staying for?** From about night 20 on, yes: nights 25-40 landed 105-195 items per night in total, with 20-30 landing in the last 15 s of the cap, and I won at night 35 rather than 38-40. Before about night 15, no: the log shows clock-offs with 0 carried, 0 lying, 0 on the way. The sim agrees: this persona does not win within 40 nights on SimPacing's clock (0 of 10 seeds, median 25,635 lifetime Power) because its player never walks down holding a stack, so the live bot's win at night 35 is better than the sim's model.

**Is the wobble of a big stack fun or a tax?** I cannot say. The bot has no wobble, and the stills (n25) show a 2-3 item stack of wood pieces and glowing loot in the arms that looks good. A max stack of 7-8 would be the test, and I saw none of it.

## Confidence
Judged well: pacing, counts, purchases, overtime and stairs-loss logic, from events and summaries. Inferred only: dig and stack feel, whether the HUD shows what is left to haul, whether the win screen appeared. Not judged: the HUD (shots carry none), mining, the smelter.
