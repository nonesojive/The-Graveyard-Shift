# Cautious Newcomer (newcomer)

**Outcome:** stopped at night 7 (night limit, not the demo's end; wall 13 s, no cap hit, so the run is complete for what it was set to do) · lifetime Power 10 (Metal 2, Wood 18) · nodes owned 5 of 28 · game time 10:15 (615 s) · estimated real time 13:15 (795 s; bot clock at 4x, day = 45 s, SimPacing's convention)

## Fun
**Fun score: 5/10** (as this persona). The first minutes taught me everything I needed with no help: the workshop, up the stairs, a rune-ringed hole with a bone in it, the portal eating things, a postman who hands me a funny paper, a tree of round nodes. I was never lost. But the game then asked very little of me and gave very little back. Seven nights bought five nodes, and the first thing that changed how I play (a skeleton) arrived at the start of night 7, about nine minutes in. For someone who does not know incrementals, "nothing happens for a long time" reads as "I am doing it wrong", and the game does not tell me otherwise.

| Area | Score /10 | Why (one line) |
|---|---|---|
| Digging and work feel | 5 | Inferred only: 26 blows a night, bare hands, 2 graves and 2 crosses every night; clear but slow, and I never saw an upgrade change it |
| Carrying and loot | 6 | 3 slots never filled up (0 refusals, 0 tosses off the base); a bone and a splinter is a tiny haul |
| Minions | 4 | One Intern, first seen night 7; it opened up the night (6 graves vs my 2) but I met it far too late |
| The upgrade tree | 7 | Readable, friendly "?" nodes, colour-coded costs; prices are not visible in the shots (hover only) |
| Economy and prices | 4 | 1-2 Power a night against 3-5 Power prices; Metal was 0 until night 7 |
| Night/day pacing | 5 | The 46 s night 1 is fine; the dry days after nights 1, 4 and 5 are the problem |
| The map and districts | 5 | A district was opened on the last day, never entered; the yard looked nice but I stayed on 2 plots |
| Look and atmosphere | 8 | Moon, lantern, wall banners, rune circle and the workshop all read as one cute-grim place |
| UI and readability | 6 | Paper and tree are clear; shots carry no HUD, so prompts are not judged |
| Theme ("Shift") | 8 | Night shift, clocking off, a newsletter that is an HR memo: the joke lands |

## My goals
Understand what to do and why without being told, and get through the demo without feeling stupid. The first half worked. By t=17 (night 1) I had broken a cross, by t=32 dug a grave, by t=59 set a bone on the portal's base, and by t=71 I was reading the paper. Good orientation. The second half did not: I did not get "through the demo". I owned 5 of 28 nodes after seven nights; the sim says my persona gets 6-8 (median 7) in this many nights, so a little slow but typical. The demo should take about 15-45 minutes; at this pace I would need far more than 7 nights.

## What took too long
- **Getting to a first helper.** Skeleton Intern I (5 Power) was bought only after night 6 (t=520). Income was 1-2 Power a night. Slow Dawn I (3 Power) came after night 2 as intended, but it only stretched nights 3+ from 46 s to 61 s, and I still dug exactly 2 graves a night; the extra 15 s went to idling (28-34 s idle on nights 3-6). Partly persona (skill 0.25, 22 s a minute of waste), but nothing visible told me the extra time was worth using.
- **Metal.** Garden Spade costs 2 Metal and I had none until night 7 (it comes only from goods). Nothing I saw says so. A newcomer sees "2 Metal" next to a wallet reading Metal 0 and cannot guess how to earn it. I never felled a tree (0 felled all run, 17-19 present), so I never learned where Wood comes from beyond crosses.
- **Nights 4 and 5**: wallet 3-4 Power, 3-5 Wood, nothing affordable (More Plots II costs 17 Wood).

## What was over too quickly
Overtime: 0-16 s, then "timer's up, hands empty" ended it. On night 1 my first deposit landed in overtime (timer ended t=53, clock-off t=59), so the first reward arrived after the bell. The paper itself is a quick read; I would have wanted more of it.

## What confused me
- **What is the cross for?** I punched a wooden cross off every shallow grave (14 `broke` events, 2 a night). It pays 1 Wood. Nothing I saw explains it.
- **Why does More Plots not change my night?** Bought on night 3 (5 Wood); nights 4-7 were still 2 graves. It opens more plots; my 2-grave limit was my speed. The game does not say "you have more plots than you used".
- **Three currencies** (Power green, Metal steel, Wood brown borders): I could not tell what each is for until I own a node of each.
- **The "?" nodes.** Charming, but by night 7 there are 15+ with no hint what they are.
- The paper's "In your pockets: 1 Power, 0 Metal, 2 Wood" is easy to misread as what I lost.

## Best moment
Night 1, t=59: setting a bone on the green rune circle and watching it get pulled in (`n01_t0059_first_deposit`). Close second: the mailman and the paper (`n01_t0066_mailman`, `n01_t0071_paper`). "Wellness Week is cancelled" and "Employee Of The Night: You! (You are the only employee.)" are the best-written things in the game.

## Worst moment
Nights 4-5, opening the tree with 3-4 Power and 3-5 Wood and being able to buy nothing, again (shopVisit at t=336: bought 0, 13 visible). A dozen "?" circles and nothing I can afford is the "am I doing it wrong" moment.

## Bugs and oddities
- **Night 4: `overtime` and `clockOff` at the same t (321.13), 0 s overtime, 2 items left lying.** Policy `leaveAtTimer`, so not a bug. For a newcomer the HUD says "2 lying" and I walk away from them; text could say whether that is fine. Text only.
- **Night 5 explore, t=379: target (-65.7, 0, 78.8), result `Unreachable`**, bot ended at (-13.7, 18.6). Bot navigation (probe to a far point, likely past a locked district edge), not a game block.
- `fumble` x4 and 50 swing slips: bot noise at skill 0.25, not findings.
- Night 7 report: graves 6, deposited 9, my own earnings 1 Power; the Intern did the rest. Consistent, just notable that the paper pools everyone.
- 0 errors, 0 warnings, 0 stuck (botNav 0 / game 0), 0 lost on the stairs. No refused purchases (5 of 5 ok). Otherwise: none found.

## My decisions
- **Shop "cheapest" (minions, night, tools, portal, graveyard, districts, smelter).** Night 1: nothing affordable. After night 2: Slow Dawn I (3 Power). After night 3: More Plots I (5 Wood). After night 6: Skeleton Intern I (5 Power). After night 7: Garden Spade (2 Metal) and Open Deadwood Thicket (8 Wood). Fits a hesitant buyer who takes the smallest number. Outcomes: Slow Dawn lengthened the night as promised, More Plots I changed nothing I could feel, the Intern is the one that clearly worked (night 7: 6 graves vs my usual 2).
- **Carry "deposit when full" and overtime "leave at timer".** My 3 slots held everything I dug (3-4 items a night), so I made 9 deposit trips in 7 nights and clocked off with empty hands. It cost me 1-2 items lying on nights 1, 4 and 6 (about 1 Power). As expected.
- **Explore 15%**: one wander (night 5), failed. I never learned the map.

## Top 3 changes I would make
1. **Make the first purchase land earlier.** Skeleton Intern at 5 Power vs 1-2 Power a night means a slow player gets it on night 6 (the design aims at night 2 for most seeds). Lower the opening prices a notch, or let the paper say "Skeleton Intern is 5 Power, you have 3".
2. **Show costs and where each currency comes from.** Put the price on nodes without hovering, a "you can buy: X" or "closest: X, 2 short" line on the Daily Grind, and a hint that Metal comes from goods and Wood from crosses and trees.
3. **Make More Plots and Slow Dawn felt.** After buying More Plots, say "8 plots open, you dug 2"; make the extra Slow Dawn seconds visibly matter (a nearby third grave), so the upgrade feels like something.

## Persona-specific section
**What was unclear? Where was I lost?**
- *The stairs:* not lost. Day to night 1 in 7 s, 7 `walkUp` events, nothing carried down (`lostOnStairs` 0/0). The top of the stairs shows the portal, graves and crosses clearly (`n01_t0025_play`). Whether a prompt said "go up" cannot be judged from stills.
- *The counter:* found every day (8 `shopVisit`). The first two visits are empty ("nothing affordable") and nothing tells a newcomer to come back after a night.
- *The mailman and paper:* clear. He stands mid-workshop with a green pool, the paper opens, reads and closes (7 `takeReport`, 7 `closeReport`). The gap is that it does not tell me what to buy.
- *The tree:* a good layout, but "?" nodes with no visible price make it a puzzle. The "Click a node to buy" line is enough to act once I can afford something.
- *Carrying:* no refusals and the stack never filled, so I never felt the "carry" part. The E-picks-up-or-tosses design question stands for a newcomer who presses it twice; it did not happen here (4 E misses, 0 tosses off the base).
- *The portal base:* the eye-rune circle is a very clear "put it here". Best explained thing in the game.
- *Did every prompt say enough?* Cannot judge: shots carry no HUD text. From the paper and tree alone, Metal and Wood are not explained.

## Confidence
Good: the look, the paper's copy, the tree layout, the numbers (nights, purchases, wallet), and the sim comparison (my 5 nodes vs median 7). Inferred: the feel of digging and carrying, the HUD prompts, whether the extra Slow Dawn time felt wasted. Not seen: districts (only the unlock on the last day), any plot beyond the first two, tree felling, the Grasp, the Garden Spade in use.
