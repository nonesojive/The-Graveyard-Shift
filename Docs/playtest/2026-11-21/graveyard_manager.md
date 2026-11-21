# The Graveyard Manager (graveyard_manager)

**Outcome:** won at night 75 · lifetime Power 36,725 (threshold 36,000) · nodes owned 167 of 179 · game time 2:13:48 (8,028 s) · estimated real time 2:48:26 (10,106 s; night timer played + overtime + 45 s per day). Not capped (4.1 wall minutes of 90). Full game, seed 13397, 4x time.

## Fun
**Fun score: 6/10** (as this persona). I came to build a machine and the game gave me one that works, and it was satisfying to watch the crew grow from nothing to 22. The first three nights are a bad opening for a crew-first player, though. Nights 1-3 earned 0 Power and only Wood, and the first skeleton rose on night 6 (about t=390). Late on, the machine becomes a spreadsheet. I did 1-3 digs a night, and my hauler crew did the work. The 75-night run is mostly 70 near-identical nights of "buy the next node". The win came with 167 nodes owned, and about 70 of the nights could have been the same night. The bot never held the controls, so I can't judge feel. The machine's visible behaviour is judged from the sampled minion counts, `overtime` events and stills.

| Area | Score /10 | Why (one line) |
|---|---|---|
| Digging and work feel | 5 | Inferred only: 837 blows logged, I barely dug after the crew arrived (1-3 graves a night). |
| Carrying and loot | 6 | Only 2 `pickupNoRoom`, 3 off-base tosses. Fine, but I stopped carrying and hauling is handed off. |
| Minions | 7 | A real crew arc, but 18% of workers sampled idle by day and 43% in overtime; hauling is the cap. |
| The upgrade tree | 6 | 167 nodes bought, 61 of them minion nodes. Many are the same node with a bigger number. |
| Economy and prices | 6 | Long dry opening, then smooth. Night 1 earned 12 Wood and 0 Power. |
| Night/day pacing | 6 | The 46 s first night and the growing timer (46 -> 106 s) are fine. Overtime hauling is about 10 s a night, short. |
| The map and districts | 6 | 13 districts opened, but I wasn't there to use them; the crew works them. |
| Look and atmosphere | 8 | The portal base, the lantern, the stars and the Daily Grind paper all read well. |
| UI and readability | 6 | The paper is clear. Crew status I could only see as counts in the logs, not on screen (HUD isn't in shots). |
| Theme ("Shift") | 7 | Shift work, clocking off, and the Necromancer's newsletter fit well. |

## My goals
Build the biggest automated crew and let it run the graveyard. The game let me. Max 22 minions (night 75: 3 interns, 4 diggers, 5 zombie haulers, 5 loggers, 5 miners), and the crew made nearly all the income. Minions deposited 3,529 of 3,980 items (zombies 2,873, interns 656) against my 451, about 89%, and the player's own dug graves were only 143 of the run. What got in the way was the start (no Power for three nights) and the end (hauler throughput capped the crew).

## What took too long
- **Nights 1-3.** Nights 1-3 earned 12/6/6 Wood and no Power. The bot's `mixed` target felled 2 trees a night and dug 0 graves, which is partly bot choice. But as a crew-first player I had nothing to spend until after night 4 (Slow Dawn I), and the first Intern was bought after night 5. That is about 6 nights before any minion exists.
- **The long middle.** Nights 20-60 are alike. Interns and haulers go from 8 to 18 over 40 nights, one or two nodes at a time. Per the sim, the win is median 200 min over 10 seeds for this persona (my run 168 est.). It is long for a game whose point is that the crew runs itself.
- **Hauling after the timer.** Overtime is only ~5-16 s of bot time a night, yet `overtime` events show 169-185 items lying and 24-31 on the way at the end. The rest is lost: 818 items of ~4,800 (17%) across the run, 25 on night 75 alone.

## What was over too quickly
The opening reward. When the first Intern finally rose (night 6) there was one worker for three nights, then two at night 10, then six at night 15. That ramp was the best stretch of the run and it was over by night 20.

## What confused me
- Why I had zero Power for three nights. The paper only said "+12 Wood" with 0 graves, and nothing told me a grave pays Power while a tree pays Wood. (This is partly the bot's tree choice, but a real new player could do the same.)
- Whether specialists leave loot lying for the zombies. Loose loot peaked at 172 (night 74-75). That tells me hauling can't keep up, but nothing on screen would tell me why.

## Best moment
Night 15-20: six, then eight minions, all five roles present, loose loot being cleared and graves vanishing, a graveyard that visibly runs. The n30 and n74 shots show skeletons and zombies carrying stacks on their heads with the portal behind, and they read clearly. A skeleton carrying a corpse across a yard is a funny image.

## Worst moment
Night 75, the win night. The night report said 75 graves and 107 delivered, with 25 lost, and I had one of the biggest crews. The win itself was a Day-phase popup after a 3,700-Power Digger V purchase, not a moment the crew earned. The crew wasn't in the win shot at all (workshop, no minions).

## Bugs and oddities
- **None that blocked progress.** 0 errors, 0 stuck (botNav 0, game 0), 192 warnings in the log.
- **72 `aimFail` on Family Plots (nights 17-74), classed botNav.** That is "minions crowd graves": my own crew stood where my crosshair needed to be. A real player would hit this too, since the Family Plot is the most valuable grave and the crew likes it. Severity: low, bot-flagged.
- **Idle minions at night start.** The first `minions` sample of nights 30, 40, 50 and 70 shows 5-9 idle, 0 working, 0 graves and 0 loose loot (`t` at nightStart): the crew spends the opening seconds waiting for graves to be summoned. This is expected (graves rise in a wave), but 9 of 9 idle at night 30 is notable. Severity: visual/readability.
- **Overtime idle.** The overtime samples show 43% of the crew idle and none "working" (the sampler's `working` counts digging/chopping/mining, not hauling, so this is not necessarily wrong). With 169+ items lying, diggers and loggers have nothing left to do and only the 5 zombies carry. Wrong-ish behaviour: the crew is not "stuck", the game simply has no role for the other 17.
- **Two `pickupNoRoom` for a Grave Sign at night 38 (carrying 6 of 7 slots).** That is the known fact: E on loot that doesn't fit throws your top item. Design question only.

## My decisions
- **`helpersFirst`** (order minions > portal > graveyard > night > districts > smelter > tools). Night 1: nothing affordable. Night 1-3 ended on More Plots I / Open Deadwood Thicket / Open The Open Quarry (Wood, no helper buyable), which fit me poorly: I would have wanted the 3-5 Power Intern, but there was none to buy. It paid off from night 6.
- **Helper order:** Intern I (night 5, 5 Power), Digger I (9), Zombie Hauler I (10), Logger I (11), Miner I (12), Intern II (14), Strong Backs I (16), Zombie Hauler II (19). That is five roles by night 12. It matched my plan. By night 40 the crew was 15 and by 70 it was 20.
- **`leaveAtTimer`:** I walk down when the timer ends. With 169-185 items lying, I abandoned them to the zombies, and the 17% loss across the run is what that choice costs. The next night, nothing changed: I never regretted it because the crew's overtime still took ~5-16 s. For a manager this feels right, but the game gave no signal that waiting longer would pay.
- **Grasp after Bone Appetit** (night 17, 106 uses by night 75): mostly noise to a crew player. Spent 540 + 560 Power on Long/Firm Grasp III at nights 62-63, a poor pick for my persona.
- **Stoker (night 58, 340 Power) and the smelter (Build the Smelter night 25):** both were bought late because they rank low. I don't know whether the Stoker routed ore well; I did not see it in the log.
- **Sim cross-check** (`sim.txt`): the same persona wins in 79-89 nights, median 200 min, 168-171 nodes, 5 nodes on the busiest day, longest dry stretch 1 night. So my run (75 nights, 168 est. min) is a little quick. The sim's pacing is healthy. It does not model the haulers' real overtime losses.

## Top 3 changes I would make
1. **Give a crew-first player something to buy on night 1.** Power does not arrive until a grave is dug, and 3 nights of Wood (More Plots, a district) is a bad start. Make the first Intern (or a half-price one) buyable after night 1, or tell the player on the paper that graves pay Power and trees pay Wood.
2. **Fix the hauling cap.** Loose loot reached 172 and 17% of everything dug was lost, with 5 zombies carrying for 17 other workers. Raise zombie count/capacity earlier or let interns haul, and let overtime run until the pile is cleared (up to the cap) for a crew-led player.
3. **Make the late game a different game.** Nodes 60-167 are more of the same ("Digger IV", "Brisk Diggers IV"). Fold some into bigger "shift" milestones, or add one new crew behaviour late (a foreman who sends idle workers where loot is) so the 43% idle in overtime has a use.

## Persona-specific section
**Are the minions readable and competent?** Readable: yes in stills. Interns wear a hood, zombies are green, skeletons carry heads-up stacks, and the n30 and n74 shots show them clearly against the portal and graves. I never saw them on a HUD, so crew status is judged from counts. Competent: mostly. 0 stuck minions of any kind appear in the log and nobody went missing in 75 nights. The one pathing note is "minions crowd graves": 72 `aimFail` hits on Family Plots, which are the richest graves, so the crew blocks the player's best swing.

**Idle and hauling gaps.** In `Running` samples, about 19% of minions were idle and 31% were working (the rest are mid-walk or carrying). In `Overtime` 43% were idle, and the zombies are the only hauling role. At the end of nights 74-75, 169-179 items were lying and 24-31 on the way (`overtime` events). About 40% of the sim's Power is lost to hauling, per `CLAUDE.md`, and this run's 17% of items lost is in the same range.

**Is automation a reward or a chore?** A reward for about 20 nights (nights 6-25), a chore afterwards. The decisions become a menu click per night, and my own part shrank to 1-3 digs and ~10 deposits. The machine is only a reward if it keeps changing.

**Where does the machine break?** (1) The start, where no crew can exist for 5-6 nights. (2) Hauling, where 5 zombies feed everyone and 17% is dropped. (3) Overtime, where diggers and loggers have nothing to do once the graves are banished. (4) The late tree, where each new node is just a bigger number.

## Confidence
Judged well: the shop and crew arc (full purchase log), crew size and role counts per night, loot lost, deposits by who, and the pacing against the sim. Inferred only: feel of digging and carrying (the bot swung and walked; blows and slips are bot noise), what the crew looks like in motion (stills only), the HUD, and whether the Stoker and smelter helped. The `working` count in minion samples probably excludes hauling, so "idle 43% in overtime" may overstate idleness. Bot noise (`miss`, `slip`, nav) is not counted against the game.
