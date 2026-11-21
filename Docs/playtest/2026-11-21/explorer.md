# The Explorer (explorer)

**Outcome:** stopped at night 9 (night limit, not capped, not the demo's end) · lifetime Power 28 (Metal 6, Wood 41) · nodes owned 8 of 28 · game time 12:11 (730.7 s) · estimated real time 16:21 (980.9 s, 45 s a day plus timer plus overtime)

## Fun
**Fun score: 5/10** (as this persona). I wanted to see the whole map. For nine nights I saw a yard, a crypt and a set of fences, and the first district only opened at the end of night 6. The yard is pretty and the loop reads clearly, but the reward for curiosity is a fence. What I did see looks good; there is just not much of it for someone who walks away from the graves.

| Area | Score /10 | Why (one line) |
|---|---|---|
| Digging and work feel | 6 | Inferred from shots: the grave opens to a clear pit with rim stones and a bone inside; 2-4 graves a night at skill 0.5 felt slow. |
| Carrying and loot | 6 | Loot lies visibly in the pit and tossing onto the rune dais works (61 deposits, 0 missed tosses); nothing tested at scale. |
| Minions | 3 | The first intern arrives at night 6 (bought end of night 5, t=383). Nights 1-5 are entirely solo. |
| The upgrade tree | 6 | Readable ring with "?" nodes hinting at more; the district nodes are what I wanted, but they sit behind cheaper nodes. |
| Economy and prices | 4 | Night 1 paid 1 Power, so Slow Dawn I (3 Power) was not affordable after night 1. First purchase at t=137 (end of night 2). |
| Night/day pacing | 5 | 46 s first night, then 61 s; overtime 5-14 s. Tidy, but with 2 graves a night it feels thin. |
| The map and districts | 4 | Locked land is visible but unreachable; only three districts opened in 9 nights (see Persona section). |
| Look and atmosphere | 8 | Moon, fog, lantern avenue, green portal and workshop read as one place (shots n00, n01, n03). |
| UI and readability | 7 | The tree and the newsletter paper (n01_t0065) are clear and charming. HUD not judged (shots carry none). |
| Theme ("Shift") | 6 | The night shift and the Daily Grind newsletter land; the night/day loop is clean. |

## My goals
Reach every corner I could, find dead or unfinished areas and walk to the horizon. The game let me see the yard, stairs, workshop and fence line. It did not let me leave: all four explore walks that finished ended `Unreachable` at the yard's edge, 50-60 m short of the target, at about x = ±14, z = -19 or +19 (events at t=117, 256, 434, 535). That matches the yard walls. A fifth (t=624, night 8) was cut off by overtime. Opening districts is what widens the map, and my shopper bought the first one only after night 6.

## What took too long
- Nine nights for three districts: Deadwood Thicket after night 6, Open Quarry after night 7, Overflow Rows after night 9. The first came at about game minute 7.8.
- Nights 1-5: 2-3 graves a night solo. Bot skill and waste factor in, so I do not blame dig speed itself, but 26 graves in 9 nights is small.
- The first intern only after night 5.

## What was over too quickly
Nights. A 46 s first night with 2 graves dug, then 61 s. I was back in the workshop before I had settled in.

## What confused me
- The fence is see-through (n04_t0277), so it looks like land I can walk to. Nothing says it is a locked district.
- Slow Dawn is `Upgrade_LongerNight` in the log; just an id mismatch.

## Best moment
The first deposit (n01_t0039): the eye rune on the dais, green leaves spiralling in, the lantern bobbing. Second: opening the pit on night 1 and seeing the bone lying in the hole.

## Worst moment
Walking 60 m toward a far corner and stopping at the fence, five times, with nothing there but more fence.

## Bugs and oddities
- 4 explore walks ended `Unreachable` at the yard walls (t=117.2, 256.3, 434.5, 535.1). **Bot navigation / expected game behaviour**, not a game block. Severity: none.
- One explore `Aborted` by overtime (t=624.8). Bot, not game.
- Night 1 earned 1 Power from 4 items (plus 3 Wood), and nothing was bought after night 1. The sim persona gets Slow Dawn I after night 1 on seed 1. Balance rather than a bug.
- 3 warnings and 0 errors in the run summary; I did not find what the warnings were.
- Night 6 and 9 reports say "lost 2" and "lost 1" items with 0 stairs losses; presumably overtime loot left at the timer by my policy. Not verified.
- Stuck: 0 botNav, 0 game.

## My decisions
- **Shop: cheapest, districts first.** Night 1: nothing affordable. Night 2: More Plots I (5 Wood), the only affordable thing; it added plots I could not use (I dug 2 graves a night). Night 3: Slow Dawn I (3 Power); night 4 ran 61 s and I dug 3, as hoped. Night 5: Garden Spade (2 Metal) and Skeleton Intern I (5 Power). Night 6: Open Deadwood Thicket (8 Wood). Night 7: Brisk Interns I (10 Power) and Open Quarry (10 Wood). Night 9: Open Overflow Rows (12 Wood). That is simply the cheapest order; the district priority only matters once Wood is on hand, and Wood sat unused (18 at the end of night 9 before the last purchase).
- **Carry: deposit when full.** 61 deposits, 19 trips, nothing lost on the stairs.
- **Overtime: leave at the timer.** Fine, 0 stairs losses. An explorer would have wandered in overtime, but the policy walks down.
- Next-night result: districts opened, but my dig counts barely moved (night 7: 3, night 8: 4) because the one intern and I were the only diggers.

## Top 3 changes I would make
1. Open one district by night 3 or 4: a cheap, visible "Open Deadwood Thicket" (about 5 Wood) would give an explorer something to walk to. Wood competes with More Plots for little gain early.
2. Make the fence say what it is: a locked-district marker or glow at the edge, so a player does not walk 60 m and stop. The see-through fence promises a walk.
3. Give night 1 a little more Power: 4 items for 1 Power leaves the first shop empty for a slow player, missing the "something to buy after night 1" target.

## Persona-specific section
**What is there to find?** In nine nights, only what is near the portal: yard, crypt, workshop, lantern avenue, fence. The district shots after unlocking (`n07_t0480`, `n08_t0564`) show yard-like views (a lantern post, the crypt, the fence), not the new land, so I saw nothing of Deadwood Thicket or the Quarry. I cannot say whether those districts feel finished. **Dead or unfinished areas:** none found, because I never got in. **Empty districts:** not reached. **Edges you can see over:** the iron fence is open, so graves and tree silhouettes show beyond it (n04_t0277); the pine skyline and moon sell distance well. **Walls that feel wrong:** the north wall with the portal looks solid and good; the crypt side wall (n03_t0183) looked fine. The `Unreachable` stops land at the same x/z each time, so the invisible blockers look consistent. The main finding for an explorer: the open world is mostly promise, because the reachable space for the first several nights is one yard.

Sim over 10 seeds (my profile): 9 nights = 15.8-16.3 min, 11-14 nodes owned, 61-97 lifetime Power, never the demo's end. This run (8 nodes, 28 Power) is below that, mostly because night 1 paid little and the first shop was empty.

## Confidence
Good: the purchase order, district opening times, the explore log, and the shots of the yard, portal, crypt, paper and tree. Weak: the feel of digging and carrying (inferred from stills and counts), the look of the districts (no shot shows them), what the 3 warnings were, and whether district land is dead or full. The run was not capped (15.8 s wall).
