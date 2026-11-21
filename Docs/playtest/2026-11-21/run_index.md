# Persona playtest runs (2026-11-21)

Real-game bot runs at 4x (Task 4), one per profile. Folders: `Docs/playtest/2026-11-21/<id>/` with `events.jsonl`, `summaries.json`, `run.json`, `shots/` and `sim.txt` (the sim persona mode, 10 seeds).
Game minutes are the bot's game time (its days are short, about 10 s); estimated real minutes at 1x use SimPacing's clock (night timer played + overtime + 45 s a day).
Stuck: botNav = the bot's own navigation failed; game = the game blocked progress. Lost on the stairs: policy = the persona chose to walk down holding loot; game = the night ended under it.

| Profile | Outcome | Nights | Game / est. real min | Nodes | Lifetime Power | Stuck botNav / game | Errors | Lost on stairs policy / game | Shots | Notable |
|---|---|---|---|---|---|---|---|---|---|---|
| achiever | won at night 52 (143 game min) | 52 | 142.6 / 168.5 | 176/179 | 40148 | 0 / 0 (nudges 0) | 0 | 0 / 0 | 335 | Rerun after the overtime-cap fix. Most nights end at the 75 s overtime cap, with 100+ loose items lying late. 90 pickups refused for lack of room. |
| casual_couch | stopped at night 8 (night limit 8) | 8 | 12.2 / 15.6 | 8/28 | 28 | 0 / 0 (nudges 0) | 0 | 0 / 0 | 69 | The random shop bought nothing on night 4. About 18-28 s idle a night. 68 swing slips at skill 0.35. |
| newcomer | stopped at night 7 (night limit 7) | 7 | 10.3 / 13.2 | 5/28 | 10 | 0 / 0 (nudges 0) | 0 | 0 / 0 | 57 | 2 graves a night at skill 0.25 with 22 s/min waste. Only 5 nodes bought in 7 nights (sim: about 7). |
| completionist | won at night 61 (154 game min) | 61 | 154.4 / 183.3 | 174/179 | 38654 | 0 / 0 (nudges 0) | 0 | 0 / 0 | 397 | Rerun. 62 explores, 25 trees. |
| min_maxer | won at night 38 (97 game min) | 38 | 97.4 / 116.7 | 157/179 | 36873 | 0 / 0 (nudges 0) | 0 | 0 / 0 | 239 | Rerun. saveForBig won in 97 game min (116.7 est. real min), second only to speedrunner. |
| speedrunner | won at night 52 (84 game min) | 52 | 84.3 / 113.6 | 154/179 | 37259 | 0 / 0 (nudges 0) | 0 | 0 / 0 | 300 | Won in 84 game min (about 114 est. real min), under the 120 min target. Never explored. Each night ends at the timer. |
| risk_taker | won at night 35 (106 game min), played on to night 40 | 40 | 123.4 / 141.4 | 167/179 | 59584 | 0 / 0 (nudges 0) | 0 | 35 / 0 | 277 | Won at night 35 and played on to 40. stayToCap: every night ends at the 75 s cap. 35 items carried down the stairs by choice. |
| explorer | stopped at night 9 (night limit 9) | 9 | 12.2 / 16.3 | 8/28 | 28 | 0 / 0 (nudges 0) | 0 | 0 / 0 | 69 | 5 explores in 9 nights (explore only fires on work decisions). 2-4 graves a night. |
| bug_hunter | stopped at night 9 (night limit 9) | 9 | 22.1 / 26.2 | 6/28 | 5 | 0 / 0 (nudges 0) | 0 | 0 / 0 | 92 | The mixed target picked bare-handed trees: 13 trees and only 3 graves in 9 nights. Lifetime Power 5. |
| visual_critic | stopped at night 8 (night limit 8) | 8 | 11.6 / 15.2 | 8/28 | 38 | 0 / 0 (nudges 0) | 0 | 0 / 0 | 64 | A plain demo run: 21 graves in 8 nights. |
| jam_judge | stopped at night 6 (night limit 6) | 6 | 11.5 / 14.2 | 12/28 | 40 | 0 / 0 (nudges 0) | 0 | 0 / 0 | 66 | Rerun. Bought helpers first: 12 of 28 nodes in 6 nights. |
| incremental_veteran | won at night 49 (130 game min) | 49 | 130.1 / 154.5 | 168/179 | 37542 | 0 / 0 (nudges 0) | 0 | 0 / 0 | 313 | Rerun. Cheapest shop. Won at night 49. |
| graveyard_manager | won at night 75 (134 game min) | 75 | 133.8 / 168.4 | 167/179 | 36725 | 0 / 0 (nudges 0) | 0 | 0 / 0 | 441 | helpersFirst: up to 22 minions. Won at night 75 with the fewest player deposits of the winners (451). 72 aimFail events in crowded late yards. |
| night_shift_grinder | stopped at night 14 (night limit 14) | 14 | 26.0 / 33.2 | 34/179 | 626 | 0 / 0 (nudges 0) | 0 | 0 / 0 | 124 | handsFirst, full game, 14 nights: 34 nodes. Tools and the Grasp come before helpers. |

## Detail

- **achiever**: dug 135, player items deposited 889, all items deposited 5280, max minions 23, explores 19, slips 54, E misses 16, tosses off the base 7, aimFail 64, pickups refused for no room 90, wall 3.3 min, stop: won
- **casual_couch**: dug 20, player items deposited 39, all items deposited 51, max minions 1, explores 3, slips 68, E misses 2, tosses off the base 0, aimFail 0, pickups refused for no room 0, wall 0.3 min, stop: night limit 8
- **newcomer**: dug 14, player items deposited 23, all items deposited 29, max minions 1, explores 1, slips 50, E misses 4, tosses off the base 0, aimFail 0, pickups refused for no room 0, wall 0.2 min, stop: night limit 7
- **completionist**: dug 133, player items deposited 760, all items deposited 4878, max minions 22, explores 62, slips 92, E misses 33, tosses off the base 4, aimFail 58, pickups refused for no room 6, wall 3.6 min, stop: won
- **min_maxer**: dug 87, player items deposited 624, all items deposited 2971, max minions 23, explores 7, slips 13, E misses 8, tosses off the base 5, aimFail 29, pickups refused for no room 1, wall 2.9 min, stop: won
- **speedrunner**: dug 119, player items deposited 482, all items deposited 2435, max minions 22, explores 0, slips 0, E misses 0, tosses off the base 2, aimFail 38, pickups refused for no room 0, wall 2.0 min, stop: won
- **risk_taker**: dug 75, player items deposited 584, all items deposited 3744, max minions 23, explores 12, slips 54, E misses 36, tosses off the base 4, aimFail 36, pickups refused for no room 25, wall 2.9 min, stop: night limit 40
- **explorer**: dug 26, player items deposited 45, all items deposited 61, max minions 1, explores 5, slips 50, E misses 4, tosses off the base 0, aimFail 0, pickups refused for no room 0, wall 0.3 min, stop: night limit 9
- **bug_hunter**: dug 3, player items deposited 36, all items deposited 36, max minions 0, explores 2, slips 67, E misses 4, tosses off the base 0, aimFail 0, pickups refused for no room 0, wall 0.4 min, stop: night limit 9
- **visual_critic**: dug 21, player items deposited 45, all items deposited 63, max minions 1, explores 2, slips 42, E misses 4, tosses off the base 0, aimFail 0, pickups refused for no room 0, wall 0.2 min, stop: night limit 8
- **jam_judge**: dug 21, player items deposited 56, all items deposited 74, max minions 1, explores 1, slips 36, E misses 0, tosses off the base 0, aimFail 1, pickups refused for no room 0, wall 0.4 min, stop: night limit 6
- **incremental_veteran**: dug 145, player items deposited 788, all items deposited 4225, max minions 22, explores 15, slips 56, E misses 25, tosses off the base 2, aimFail 56, pickups refused for no room 2, wall 3.8 min, stop: won
- **graveyard_manager**: dug 143, player items deposited 451, all items deposited 3980, max minions 22, explores 30, slips 144, E misses 30, tosses off the base 3, aimFail 72, pickups refused for no room 2, wall 4.1 min, stop: won
- **night_shift_grinder**: dug 55, player items deposited 168, all items deposited 276, max minions 5, explores 3, slips 15, E misses 1, tosses off the base 0, aimFail 1, pickups refused for no room 0, wall 0.5 min, stop: night limit 14
