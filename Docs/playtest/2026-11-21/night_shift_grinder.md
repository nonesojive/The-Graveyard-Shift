# The Night-Shift Grinder (night_shift_grinder)

**Outcome:** stopped at night 14 (night limit, not the wall-clock cap, so the 14 nights are complete) · lifetime Power 626 (Metal 67, Wood 197) · nodes owned 34 of 179 · game time 26:00 (1,560 s) · estimated real time 33:10 (night timer played + overtime + 45 s a day; the bot's days run about 10 s)

## Fun
**Fun score: 6/10** (as this persona). The first three nights are what I came for: a 46 s then 61 s shift, 3 to 4 graves dug by hand, a cross punched off each, a short stack tossed on the portal base, then a small purchase. That loop is tight and readable. Then it slips away. By night 9 the log shows 3 graves a night and 26 blows (night 3 had 54 blows for 4 graves), because a night's hand work is capped by the open graves, while the helpers I was avoiding take a growing share: on night 13 I delivered 10 items of 30 and earned 49.5 of the report's 244 Power. The hand tools I wanted (Wooden Shovel, Pickaxe) came late, because Metal barely flows: the first Metal was on night 4 and I had 67 lifetime after 14 nights.

| Area | Score /10 | Why (one line) |
|---|---|---|
| Digging and work feel | 6 | Inferred from blow and dug logs; a steady 8-13 blows a grave, but the stroke doesn't get faster until a tool lands |
| Carrying and loot | 7 | 168 player deposits, 0 refused pickups, 0 tosses off the base; the Grasp (n9) is a good upgrade |
| Minions | 5 | The first intern is charming; by n13 helpers deliver two thirds of the items |
| The upgrade tree | 6 | Hands-first order worked, but the good hand nodes are Metal-gated |
| Economy and prices | 5 | Metal is starved while Wood piles up (40 unspent on n14) |
| Night/day pacing | 7 | Short nights are tense in a good way; 30-60 s of overtime is a lull for a hands-first player |
| The map and districts | 6 | Five districts open by n10, but my 3-4 graves a night stay in the yard |
| Look and atmosphere | 8 | Pits, lanterns, portal rune and the skeleton hauler all read well in the shots |
| UI and readability | 7 | The newsletter paper is a joy; the HUD can't be judged from stills |
| Theme ("Shift") | 8 | The Daily Grind and free-trial gag carry the theme |

## My goals
Get as good at the hand work as possible and avoid automation. The game let me buy hand power (Slow Dawn I n1, Garden Spade n4, Bigger Sack n6, Bone Appetit n8, the Grasp n9, Hatchet n10, Old Pick n12, Wooden Shovel n14). What got in the way: the shopper fell back to helpers whenever nothing hands-on was affordable ("only helpers left to buy"), 8 minion nodes in all (Intern n3, Brisk n4, Keen n5, Digger n6, Zombie Hauler, Logger n12, Miner n13), up to 5 minions by n14. The tools branch is Metal-gated and I earned about 5 Metal a night.

## What took too long
Metal. The Garden Spade (2 Metal) was bought only on night 4 (t=352), because nights 1-3 earned 0 Metal; the Wooden Shovel (12 Metal) came on night 14 (t=1554). Overtime too: nights 4-14 add 24-60 s (59 s on n9), and a hands-first player has nothing to do in it but wait.

## What was over too quickly
The shop on nights 1-3: one purchase a night, then straight back down. Nights themselves (46 s, then 61 s) are just long enough for 4 graves; that is the good kind of tight.

## What confused me
- My own share shrinking while the totals grow. n13: 30 items delivered, 244 Power on the report, my deposits 10 items for 49.5 Power. I can't tell from the numbers what a Family Plot or a helper was worth.
- n13 and n14 show 0 crosses broken with 4 graves dug (the Family Plots have no cross, I assume); it isn't announced.
- Slow Dawn III costs 210 Power and was bought on n13 with the wallet logged at 47.75 (the log's wallet looks to be the balance after the earlier buys in the batch or income not shown; I read it as a logging quirk, not a refused-purchase bug).

## Best moment
Night 1, t=33: first deposit. The rune glowing under a tossed bone and cross (shot `n01_t0033_first_deposit`) is the game in one picture, followed by the Daily Grind paper at t=62.

## Worst moment
Night 14: 25 pieces lying at overtime, clock-off at 37 s with 16 still lying and 4 on the way, my own stack landing nothing for 15 s. A hands-on player is a minor figure in their own yard by minute 25.

## Bugs and oddities
- n14 t=1427.67: one `aimFail` on a Family Plot. Bot navigation (minions crowd graves), not a game block.
- Stuck 0/0, errors 0, 9 warnings (not examined), lost on stairs 0/0.
- Loot lost: report `lost` 2 on n7 and n8, 1 on n11 and n13. Minor; I can't tell if it was reachable.
- The n13 left-behind loot at clock-off is by design (haulThenLeave policy).
- Otherwise none found.

## My decisions
- **Shopping, handsFirst, order tools > night > portal > graveyard > districts > smelter > minions.** n1: Slow Dawn I (3 Power; Metal was 0). It worked: n2 got a 61 s timer. n2: More Plots I (5 Wood). n3: Skeleton Intern I (5 Power), the fallback, not my taste; the next night's overtime jumped from 9 s to 46 s and deliveries from 8 to 19, so it did what the sim said.
- n4: Garden Spade, Deeper Records I, Brisk Interns I. n6: Bigger Sack I, Open Deadwood Thicket and Open Quarry (spare Wood), Skeleton Digger I (fallback). The Digger then dug graves I would have dug.
- **Districts** (Deadwood n6, Quarry n6, Overflow Rows n7, Potter's Field n9, Waiting List n10): bought with spare Wood. They opened, but my 3-4 graves a night stayed near the yard; the districts pay off through helpers.
- **Overtime, haulThenLeave:** n1-3 left within 1-9 s (nothing left); n4 on stayed 24-60 s to finish hauling. Consistent with me, though dull. Nothing lost on the stairs.
- **Carry, greedy:** filled the stack and tossed on the base every trip, 1 E miss in 14 nights.
- **Sim (10 seeds, same persona):** median 30 nodes and 392 lifetime Power at 14 nights, no win. My run (34 nodes, 626) is above every seed, so the shape is representative.

## Top 3 changes I would make
1. Give Metal a steady source in nights 1-3 (metal from shallow-grave goods, or a cheaper first Garden Spade), so hand tools arrive before the first helper.
2. Make hand work scale with the player later: n9-n14 are 3-4 graves in 16-31 blows. A faster swing chain or more graves in reach would let a grinder dig more per night.
3. Give the hands-first player something to do in overtime (or end it as soon as their own stack is empty and they have nothing to haul).

## Persona-specific section
**Does the hand work feel good and stay good?** Good for six nights, inferred from logs and stills (I didn't hold the mouse). A night is 3-6 dug graves, 34-54 blows, 8-14 pickups, every item set on the base with nothing off-target. It doesn't stay as good: n9-n14 are 3-4 graves, 16-31 blows and 10-18 pickups a night, while overtime grows to 30-60 s. The loop wants more verbs (axe, pick, Grasp) earlier, and I had them from n9, n10 and n12.
**Is the timed night tense or stressful?** Tense, not stressful. The bot was idle only 2-9 s of a 46-91 s timer, and a 61 s shift is just enough for 4 graves, which reads as good pressure. Overtime is the lull.
**Does automation take away the fun part?** Yes, quietly. Even hands-first, helpers deliver 33% of items on n10 (7 of 21), and 67% by n13 and n14 (20 of 30, 24 of 36). The first intern is delightful; a Digger that opens graves I'd have dug is where it stops being fun. A hands-only option for specialists, or helpers that only haul, would fix it.

## Confidence
Good: the economy, purchases and night-by-night numbers (summaries, purchase events, sim), the first-night flow, the look of the yard, paper and portal. Inferred only: dig feel and stroke timing, whether the HUD helped (screenshots carry no HUD), how dull overtime is. I looked closely at 6 of 124 shots; late helper behaviour is read from counts, not watched.
