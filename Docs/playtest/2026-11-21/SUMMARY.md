# Persona playtest summary (2026-11-21)

**What was run:**
- 14 bot runs on the real game: one per profile, one seed each, at 4× speed.
- Every run finished with 0 errors and 0 stuck: no bot-navigation stalls, no game blocks, no softlocks.
- Run data is in `run_index.md`, and each profile's survey is in `<id>.md`.

## 1. Headline

The game holds together. Every profile rated the look, the newsletter and the night-shift theme highly, and all 7 full-game runs won (5 of them between 2 and 4 hours).

The weak spots are the opening and the late game:
- **Slow start:** slow or off-route players (newcomer, casual, explorer, visual critic, bug hunter, wood-first builds) earned 0–2 Power on night 1. They got their first helper on nights 4–8, against a target of night 3.
- **Idle late game:** from about night 25 the minions do roughly 90% of the work while the player waits through overtime that has nothing in it.
- **Dawn loss:** a lot of loot is lost at dawn, and the paper reports the loss wrongly.

## 2. Scores

Scores are out of 10. Profiles are in order of fun score.

| Profile | Fun | Dig | Carry | Minions | Tree | Econ | Pacing | Map | Look | UI | Theme |
|---|---|---|---|---|---|---|---|---|---|---|---|
| achiever (won night 52, 2:48) | 7 | 6 | 6 | 8 | 8 | 6 | 6 | 7 | 8 | 7 | 8 |
| completionist (won night 61, 3:03) | 7 | 6 | 7 | 7 | 8 | 6 | 7 | 8 | 8 | 7 | 7 |
| incremental_veteran (won night 49, 2:34) | 7 | 6 | 7 | 8 | 8 | 7 | 6 | 7 | 8 | 7 | 8 |
| min_maxer (won night 38, 1:57) | 6 | 6 | 6 | 7 | 7 | 5 | 5 | 5 | 8 | 7 | 6 |
| speedrunner (won night 52, 1:54) | 6 | 6 | 6 | 8 | 7 | 7 | 6 | 5 | 8 | 7 | 7 |
| risk_taker (won night 35, ~2:04) | 6 | 6 | 5 | 7 | 7 | 6 | 4 | 6 | 8 | 6 | 7 |
| graveyard_manager (won night 75, 2:48) | 6 | 5 | 6 | 7 | 6 | 6 | 6 | 6 | 8 | 6 | 7 |
| night_shift_grinder (14 nights) | 6 | 6 | 7 | 5 | 6 | 5 | 7 | 6 | 8 | 7 | 8 |
| casual_couch (demo, 8 nights) | 6 | 6 | 7 | 4 | 6 | 5 | 6 | 5 | 8 | 7 | 7 |
| visual_critic (demo, 8 nights) | 6 | 6 | 6 | 5 | 7 | 5 | 6 | 5 | 8 | 7 | 8 |
| jam_judge (demo, 6 nights) | 6 | 6 | 6 | 5 | 7 | 6 | 5 | 6 | 8 | 7 | 8 |
| newcomer (demo, 7 nights) | 5 | 5 | 6 | 4 | 7 | 4 | 5 | 5 | 8 | 6 | 8 |
| explorer (demo, 9 nights) | 5 | 6 | 6 | 3 | 6 | 4 | 5 | 4 | 8 | 7 | 6 |
| bug_hunter (demo, 9 nights) | 5 | 6 | 7 | n/a | 5 | 5 | 5 | 5 | 8 | 6 | 7 |
| **Average** | **6.0** | **5.9** | **6.3** | **6.0** | **6.8** | **5.5** | **5.6** | **5.7** | **8.0** | **6.7** | **7.3** |

Times are estimated real time at 1× speed.

- **Strongest:** Look (8.0) and Theme (7.3).
- **Weakest:** Economy (5.5), Pacing (5.6), Map (5.7) and Digging (5.9). The digging score is inferred, since no bot can feel the dig.
- **Minions split by edition:** full-game runs scored them 7–8, demo runs 3–5.

## 3. What most profiles agree on

**A slow first week for weak or unusual builds (9 profiles).**
- Night 1 earned 0–2 Power, so Slow Dawn I (3 Power) was out of reach.
- The first intern came on nights 4–8.
- Lower skill and the profiles' policies cause part of this. Even so, nothing in the game catches a player who digs fewer than the sim's 3.5 graves a night.

**Minions take over and the player stops mattering (8 profiles).**
- From about night 25 the player digs 0–3 graves a night against the minions' 68–86.
- The player makes about 11% of the deposits.
- Even the hands-first grinder's helpers delivered 67% of items by night 13.

**A late hauling backlog and lost loot (7 profiles).**
- 100–200 items lie in the yard at clock-off.
- Hauling is capped at 5 zombies, who carry for 17 other workers.
- The paper's loss figure is wrong; see bug 1.

**Long, empty overtime (6 profiles).**
- Late nights spend 60–95 s waiting.
- The jam judge's overtime on nights 4–5 was longer than the night itself.
- The risk taker and bug hunter waited by their own policy, but they asked for the same fix.

**Districts feel thin when they open (9 profiles).**
- An Open node doesn't show what it gives.
- A new district has only 3 plots.
- A locked fence looks like you can walk through it.

**No visible goal, progress or ending (7 profiles).**
- Nothing shows the 36,000 lifetime Power target.
- The win fires on the paper after the night's report.

**Resources are unexplained, and Metal is scarce early (8 profiles).**
- Nothing tells the player that graves pay Power, crosses and trees pay Wood, and goods pay Metal.
- Metal stayed at 0 until night 4–7.
- Both Metal and Wood pile up unspent late in the game.

**The late tree is just bigger numbers (6 profiles).**
- Nights 20–45 are a plateau of +20% Brisk/Keen nodes.
- Bone Appetit V–VII triples income in the last 6–8 nights.

## 4. Where they split

- **Automation, reward or loss?** The Manager wanted more crew and better hauling. The Grinder wanted helpers that only haul.
- **Win time:** the min-maxer won in 1:57 and the speedrunner in 1:54, under the 2-hour floor. The others took 2:34–3:03.
- **Is overtime worth staying for?** The risk taker said yes from about night 20. The speedrunner said leaving at the timer is optimal.
- **Bone Appetit:** the min-maxer wanted to break it up, the veteran wanted more of it, and the achiever wanted it spread out.
- **Minions in the demo:** demo profiles called them late and few. Full-game profiles called them the best part.

## 5. Bugs and oddities (verified)

| # | Issue | Status | Severity | Fix idea |
|---|---|---|---|---|
| 1 | Newsletter "Dropped on the stairs" counts minions' stacks | **CONFIRMED**: `NightController.EndNight` adds up `DropAll()` over every `CarryStack.All`, minions included, and `Newsletter.cs` prints it as the player's loss. Loot left lying at dawn is never counted. | Medium | Split into "you dropped N on the stairs" and "N left in the yard at dawn" |
| 2 | Overtime ran past 75 s | **NOT A BUG**: 75 s is the sim and bot cap. The game has none; the night ends only at the stair foot. | Design note | Decide how overtime ends (Q2) |
| 3 | `nightStart` logs 0 graves | **NOT A BUG**: the bot logs during the summon wave. | None | Log after the wave |
| 4 | Forest and mine districts spawn fewer nodes than their data asks | **CONFIRMED** (warnings from `ResourceNodeSpawner.cs:77`): Deadwood Thicket gets 9–11 of 16 (a demo district), Hollow Grove 7–8 of 12, Collapsed Vault 9 of 12, Old Mine 8–9 of 10, Lantern Orchard 18–19 of 20. The sim overstates Wood and Metal because of it. | Medium-low | Lower `nodeCount`, or widen `nodeAreas` |
| 5a | Large hard-edged dark sky shapes | **NOT A BUG**: these are the NightSky clouds, drawn too big. | Visual | Smaller scale and higher cover threshold (art pass) |
| 5b | Green haze top left | **NOT A BUG**: the lantern's green halo, there from night 1. | Visual | Shrink or dim the halo |
| 5c | Green slab on the left horizon (n08_t0609) | UNVERIFIED | Visual | Look in the editor |
| 6 | A bone lying through a cross at a pit edge | **CONFIRMED** (code): loot landing spots never check for other loot. | Low | Nudge the landing off any loot within 0.3 m |
| 7a | StrokeTimer drops the overshoot | **CONFIRMED** (`StrokeTimer.cs:38`): strokes get slower at low frame rates and with swing upgrades. | Low-medium | `Phase -= 1` (touches the parked dig feel) |
| 7b | Pressing E on loot that doesn't fit tosses your top item | **CONFIRMED** (`PlayerVerbs.Interact`): a real achiever would have thrown away about 90 items. | Medium | Refuse with a HUD line instead |
| 7c | Grave mounds are on the minion NavMesh | **CONFIRMED** (`YardDressing.cs:263`) | Low | NavMeshModifier to exclude the mound |

**Other visual notes** (visual critic):
- the dug-dirt pile reads as a lid;
- pit floors are near-black;
- the bottom 40% of the newsletter is blank.

**Kept out as bot artefacts:**
- `aimFail`: minions crowd the Family Plots, which may still annoy real players;
- swing slips and E misses;
- explore walks that ended "Unreachable" at fences.

## 6. Ranked changes

Ordered by how many profiles raised each, weighted by severity. Size is S, M or L.

1. **Fix the opening for slow players.** Raised by 9. Guarantee 3 Power on night 1 (the first grave always holds a Partial Skeleton, or drop Slow Dawn I to 2), and add a night-1 paper line on what pays what. **S.**
2. **Show and cut the dawn loss.** Raised by 7, plus bug 1.
   - Fix the paper (S).
   - Let interns collect specialists' loot, or bring hauling in earlier (M).
   - Clashes with the 2-hour floor: recovering about 40% more Power shortens the win.
3. **End empty overtime.** Raised by 6. Either auto-end after 10 s of "nothing left to haul", or add a clock-off sweep that banks loot at a cut. **S–M.**
4. **Give the player a late-game job.** Raised by 8. Options: a foreman bonus on the player's own deposits, a late grave type only the player can dig, or a helpers-only-haul option. **M–L.** Touches the parked dig feel.
5. **Show the goal and earn the ending.** Raised by 7.
   - Show lifetime Power against 36,000 on the tree and the paper (S).
   - Fire the win at the threshold with an army-rising scene (M). This is already on the Nov 23–28 schedule.
6. **Explain the resources and feed Metal early.** Raised by 8. **S.**
7. **Make opening a district an event.** Raised by 9.
   - Put an effect line on Open nodes, a paper line when a district unlocks, and a marker on locked fences. **S.**
   - More plots in demo districts would clash with demo cap 2.
8. **Break up the late plateau.** Raised by 6. Fewer, bigger steps (each still bought once), and spread Bone Appetit V–VII. **M.**
9. **Hold the 2-hour floor for experts.** Raised by 2. Raise the win threshold, or damp Bone Appetit VI–VII. **S.**
10. **E never throws when the item doesn't fit.** Raised by 4. **S.**
11. **The visual list:** sky clouds, the dirt pile, the pit floor tone, the blank half of the newsletter, loot overlap. **S.** Art pass.

## 7. What worked

- **The look:** all 14 profiles scored it 8.
- **The first deposit:** the eye rune pulling loot into the swirl was the best moment for 7 profiles.
- **The Daily Grind:** almost every profile quoted its jokes.
- **The theme:** the night shift, clocking off down the stairs, and the arc from digger to boss.
- **The full game's first 10–20 nights:** something to buy every day, at most 1 dry night, and minions arriving one role at a time.
- **Stability:** 0 errors, loot conserved, and prices charged exactly as documented.

## 8. Caveats

**What bots can't tell us:**
- how anything feels: digging, carrying, the stack wobble;
- the HUD;
- audio;
- real mouse and keyboard input.

Each profile is also one seed, at 4× speed, with a bot that knows where all the loot is.

**Never exercised:**
- ore and mining, so the smelter is untested;
- the inside of districts in the demo;
- the demo's ending;
- big stacks lost on the stairs;
- the ending scene.

## Questions for the owner

1. **The 2-hour floor:** expert routes won in about 1:55. Should we (a) raise the threshold, (b) damp Bone Appetit VI–VII, or (c) accept experts under 2 hours?
2. **How overtime ends:** (a) the game ends the night when nothing is left to haul, (b) keep the walk-down and add a clock-off sweep that banks loot at a cut, or (c) keep it, with a louder HUD prompt?
3. **The dawn loss:** (a) just show it honestly, or (b) also shrink it and retune the threshold?
4. **The late-game player:** (a) accept the idle handover as the genre payoff and trim the late tree, (b) add a player-only late verb or multiplier, or (c) add a helpers-only-haul option?
5. **The opening:** (a) guarantee night-1 income, (b) lower the first prices, or (c) change only the paper's guidance?
