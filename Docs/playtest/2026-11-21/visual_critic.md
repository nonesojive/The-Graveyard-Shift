# The Visual Critic (visual_critic)

**Outcome:** stopped at night 8 (night limit 8, not the wall cap) · lifetime Power 38 (Metal 5, Wood 34) · nodes owned 8 of 28 (demo) · game time 0:11:37 · estimated real time 0:15:12 (night timer played + overtime + 45 s per day; the bot's days last about 10 s)

## Fun
**Fun score: 6/10** (as this persona). I came to look, and the look carried the run: the portal wall, the lantern avenue, the crypt glowing at the end of a path and the little workshop all read as one cohesive, finished, cutesy-grim place. What held the score down is what I saw happen in it: 2-3 graves a night, a first shop visit that sold nothing, and on night 8 an opened Thicket and Quarry that I never saw. The look is ahead of the loop in these first 15 minutes.

| Area | Score /10 | Why (one line) |
|---|---|---|
| Digging and work feel | 6 | Dirt chunks and a green-outlined loot cue read well in stills; the stroke itself is inferred (26-39 blows a night). |
| Carrying and loot | 6 | Toss-onto-the-base shots look great; loot is readable on the ground; the cue helps in the dark pits. |
| Minions | 5 | One hooded intern from night 5; he is cute but I barely saw him (night 4 shot is a huge top-down hood). |
| The upgrade tree | 7 | Clean node web with colour-coded borders; the "?" nodes tease well. |
| Economy and prices | 5 | Night 1 earned 2 Power against a 3 Power first item, so the first visit sold nothing. |
| Night/day pacing | 6 | 46 s then 61 s nights are short but fine; 10-14 s of overtime a night is mostly the walk-down. |
| The map and districts | 5 | I bought two districts and never saw them (bot never went); the yard and fence look great. |
| Look and atmosphere | 8 | Moon, fog, banners, jack-o'-lanterns, the lit mausoleum: one consistent style. Sky blobs and a green haze hold it back from a 9. |
| UI and readability | 7 | Newsletter and tree are well made; HUD not judgeable (no IMGUI in shots). |
| Theme ("Shift") | 8 | Night shift, the newsletter, "Employee Of The Night", the stairs up and down. |

## My goals
Judge whether it looks like one finished game and list every visual glitch with where it was seen. The game let me: 64 shots, nights 1-8, the workshop, the yard, the pits, the portal and the paper. What got in the way was reach, not the game: the bot stayed in the yard, so the two districts I opened (Open Deadwood Thicket after night 5, t=416; Open Quarry after night 7, t=599) never appear in a shot. The "district" shots (n06_t0426, n08_t0609) are yard views.

## What took too long
Night 1. It is 46 s and I dug 2 graves and punched 2 crosses (4 items, +2 Power, +2 Wood). The first shop visit (t=2.5, before the first night; again at t=70.6 after it) said "nothing affordable". Slow Dawn I costs 3 Power; I had 2. This is partly my skill 0.45 (the sim shows 3 graves and 3 Power on seed 1), but a mid-skill player can miss it too. Nothing was bought until after night 2 (t=142.8), and the Skeleton Intern only after night 4 (t=323.5), so he rose at night 5, later than the designed "intern by night 3".

## What was over too quickly
Overtime, because I used `leaveAtTimer`: 9-14 s every night, with nothing left to see. The nights themselves feel brief for a place this nice to look at. Also the paper: it is one screen of jokes, read in seconds.

## What confused me
- The dug-out dirt pile beside each pit: a flat, glossy brown oval with a nub, lying like a lid (n01_t0022, n06_t0454, n08_t0622). From above it reads as a manhole cover or a pizza, not a heap.
- A big green haze top left behind the floating lantern, seen at n01_t0006, n03_t0216, n05_t0330/t0395 and n08_t0662. I cannot tell if it is the lantern's halo or a far summon beam; it reads as aurora over the horizon.
- Huge flat dark swooshes across the sky (n05_t0395, n07_t0540, n08_t0609/t0662): hard-edged cloud shapes that look like mountains hanging in the sky, much larger than the pass-9 wisps.

## Best moment
n01_t0006, the first look at the yard at night: moon, banners on the north wall, the green portal and its eye keystone, lanterns on the avenue, a pumpkin at each pier. A close second: n07_t0540 and n08_t0662, where the lit mausoleum glows at the end of the path, with fence, lamps and a skull-on-a-post along the way.

## Worst moment
n08_t0662, after seven nights: a skull-and-bone pile on the left of the screen, a bone intersecting a cross, a big green haze and a dark blob in the sky, all at once. It is not broken, but it is the one frame where the polish slips.

## Bugs and oddities
1. **Sky cloud blobs** (visual). Large hard-edged dark shapes over the horizon. Seen n05_t0395, n07_t0540, n08_t0609, n08_t0662; most noticeable when looking up-left of the portal axis. Repro: play past night 5 and look at the sky above the yard.
2. **Green haze** (visual). See above; n01_t0006, n03_t0216, n05_t0330, n08_t0662. Looks like it sits in the sky, not on the lantern. Could not tell which object makes it.
3. **Bright green rectangle on the left horizon** (visual, n08_t0609). A hard-edged green slab beyond the fence, at the Quarry shot. Probably a summon beam or dormant marker seen edge-on; not confirmed.
4. **Dirt pile reads as a lid** (visual). See above.
5. **Loot clips the cross** (visual). n08_t0662: a bone lies through the Splintered Cross at the pit's edge; n07_t0565 a bone sits across a cross beside a trowel-shaped item. Loot drops land on top of each other.
6. **Pit interior very dark** (visual). n01_t0037 and n04_t0258: the pit floor is near black; loot is only visible because of the cue. In n03_t0166 the loot sits in a black gap under the rim. Not a black-patch bug, but a readability one.
7. **Newsletter page is half empty** (visual/text, n01_t0067, n08_t0688). The bottom 40% of the paper is blank between the content and "File it away". Looks unfinished.
8. **botException night 6, t=489 (Overtime).** A destroyed Grave was accessed. Bot-side: stale reference after `ClearGraves`; not a game fault.
9. **Explore "Unreachable"** (night 7, t=553 and t=570, stopped at x=-13.8 / -14.0). Bot navigation to a locked cell behind the yard's fence; expected.
10. 4 warnings logged by the run (not itemised in the events). 0 errors, 0 stuck, 0 lost on the stairs.

I saw no z-fighting, no floating props, no black patches and no fog popping in the stills. The pit stencil works (clean holes with rim stones, nothing covering them).

## My decisions
- **Shop `cheapest`, order districts > graveyard > night > minions > portal > tools > smelter.** Slow Dawn I (3 Power) first because nothing else was affordable; More Plots I (5 Wood) after night 3, Intern (5 Power) after night 4. The order put districts first, so Deadwood Thicket (8 Wood) was bought the same day as the Garden Spade (2 Metal). It bought me nothing visible: a forest adds trees and the bot never felled one. Turned out as I expected for the shop, not for the benefit: the next night showed 7 graves opened, mostly from the intern.
- **Open The Open Quarry (10 Wood)** at night 7 before Keen Interns I (12 Power): a mine; never mined. Again, no gain I could see.
- **Overtime `leaveAtTimer`.** I walked down at the timer, nothing was lost on the stairs (0 / 0). Confirmed on every night.
- **Carry `depositWhenFull`.** Items went on the base by toss (4 of 4 on night 1). No misses.

## Top 3 changes I would make
1. Make the first shop visit sell something for a below-average player: Slow Dawn I at 2 Power, or a 2-Power freebie on night 1. A weak night 1 (2 graves, +2 Power) leaves a bare counter and a night 2 with no reward.
2. Fix the sky and haze: shrink the dark cloud swooshes and soften their edges, and find the green haze (tint or cap its halo) so the horizon stays a deep blue.
3. Make the dug pile read as a heap, not a lid: a lumpier cone or domed mound with clods, and lift the pit's floor tone a notch so loot reads in the hole without the cue.

## Persona-specific section
The surveyFocus: every visual glitch with place and time. See Bugs 1-7 above for the list. In short: the look holds together; the pits are clean (no ground over holes, no black outline hulls), the portal and mausoleum are the best-looking things in the game, and the workshop is a cosy contrast. Distinct from my list: nothing I saw looks like a clipped prop, ground seam or popping fog. The nicest unplanned touch is the focus cue (a green outline on rare loot, n05_t0395 and n07_t0525). The things that read as "prototype" are the pile (the lid), the blank half of the newsletter and the sky blobs.

## Confidence
Judged well: the look of the yard, the pits, the portal, the crypt workshop, the paper and the tree, from 64 stills across 8 nights. Inferred only: hand feel, the swing pacing, minion behaviour (I saw one intern, up close once), and the HUD (no IMGUI in batch shots). Not judged: the districts (never visited), the smelter (not demo content), frame rate in a real browser (wall-clock frames p50 was about 0.9 ms in batch, which says nothing about WebGL), and the sky, which looks different in motion.
