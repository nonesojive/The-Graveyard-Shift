# Persona playtests: design

Owner, 2026-11-20:
- Run a batch of playtests with different player-type profiles. Each profile fills in a survey, then we discuss the results and decide where to go.
- Run both kinds of test, leaning heavier on the real-game bots.
- Add 3 profiles specific to this game's gameplay and genre.

## Why

We have tuned the game with a simulation and one short owner playtest. The bots should find what a simulation can't:
- whether the loop reads and feels good;
- where players get stuck or confused;
- softlocks and visual bugs;
- how different kinds of players experience the balance.

The Director's Cut kit (`EpicMegaJam2026-DirectorsCut/docs/playtest`) is the model. An in-engine bot plays while each profile makes the decisions, and the profile writes a survey from the event log and screenshots.

## Profiles

### Adapted from the Director's Cut kit

| Profile | Who | Plays | Survey focus |
|---|---|---|---|
| **Achiever** | Wants the win and every upgrade. | Full game, to the win. | Is the goal clear, reachable, worth chasing? Any dominant strategy? |
| **Casual Couch** | 20 minutes after work. | Demo, about 20 min. | Is it fun right away without thinking? |
| **Cautious Newcomer** | Rarely plays, reads every prompt, slow. | Demo, about 20 min. | What was unclear? Where were they lost? |
| **Completionist** | Wants every grave type, district, helper and node. | Full game, as long as it takes. | Did they see everything? What was hidden? |
| **Min-Maxer** | Value per Power, exploits. | Full game. | Dominant strategies, broken prices, dead nodes. |
| **Speedrunner** | Fastest route to the win. | Full game. | Shortest route; does any skip break pacing? |
| **Risk Taker** | Stays in overtime and carries big stacks to the stairs. | Full game, partway. | Is the risk of losing the stack meaningful? |
| **Explorer** | Wanders the yard, districts, fences and edges. | Demo. | What is there to find? Dead or unfinished areas? |
| **Bug Hunter** | Odd orders, tossing loot everywhere, walking into things. | Demo. | Crashes, softlocks, stuck spots, wrong behaviour. |
| **Visual Critic** | An art director. | Demo. | Every visual glitch, with where it was seen. |
| **Jam Judge** | A Game Off judge with dozens to play. | Demo, about 15 min. | Scores against the Game Off criteria and the theme "Shift". |

### New, specific to The Graveyard Shift (draft, for the owner)

| Profile | Who | Plays | Survey focus |
|---|---|---|---|
| **The Incremental Veteran** | Has finished Cookie Clicker, Universal Paperclips and a dozen idle games. Judges the number curve, how often something new opens, and when automation takes over. Wants the "one more upgrade" itch, and is bored by flat stretches. | Full game, to the win. | Is the growth curve satisfying? When did it start running itself, and was that good? Is the ending a payoff? Would they want a prestige or second run? |
| **The Graveyard Manager** | Plays to build a machine: rushes every helper, then watches skeletons dig and zombies haul. Judges minion behaviour (idle or stuck minions, hauling gaps, pathing) and whether managing them is engaging. | Full game. | Are the minions readable and competent? Is automation a reward or a chore? Where does the machine break? |
| **The Night-Shift Grinder** | Loves the hands-on loop: the dig strokes, the wobbly stack, the walk to the portal, punching crosses. Hates when the game plays itself. | Demo, then a few full-game nights. | Does the hand work feel good and stay good? Is the timed night tense or stressful? Does automation take away the fun part? |

## Approach: both kinds of test, weighted to the real-game bot

### 1. Real-game bot (main)

A `PlaytestBot` drives the real scene in the editor, in batch PlayMode. It uses the same seams players use: `FirstPersonMotor.SetMoveInput/Look`, `PlayerVerbs` swing, interact, pull and tool select, the stair zones, and the counter (`UpgradeService.TryPurchase`).

- **Navigation:** it walks NavMesh path corners with the CharacterController, not by teleporting.
- **Profile knobs:**
  - **hand skill:** wasted time, pauses, missed pickups;
  - **target choice:** nearest, most valuable, or trees and ore;
  - **carry policy:** deposit when full, or keep stacking;
  - **overtime and clock-off policy**;
  - **shopping policy:** cheapest, a branch priority, save-up, or helpers first;
  - **exploration rate.**
- **Records:**
  - `events.jsonl`: every dig, pickup, toss, deposit, purchase, minion spawn, stairs and loss;
  - `summary.json`, one per night;
  - stuck and softlock detection: no progress for 10 s, a target it can't reach, minions idle while work remains;
  - frame stats;
  - screenshots every ~15 s of game time and at key moments: first dig, first purchase, each district opening, the mailman and paper, the win.
- **Time:** time scale up to about 4× where physics and AI stay stable. The bot reports game time and estimated real time.
- **Output:** `Docs/playtest/2026-11-21/<profile>/`.
- **Runs:** one Unity process at a time, so the 14 profiles run one after another in the background.

### 2. Sim runs (support)

The progression sim gains the same profile shopping and clock-off policies and runs each profile over 10 seeds. It answers balance-and-flow questions for every profile, including the long full-game ones, cheaply.

### 3. Surveys

Each profile's survey is written by an agent playing that persona. It works only from that profile's bot log, its screenshots, its sim numbers and the game's docs. It is honest about what it inferred rather than saw: the bot played, the persona chose.

The template is the Director's Cut survey, adapted. Areas scored out of 10:
- digging and work feel;
- carrying and loot;
- minions;
- the upgrade tree;
- economy and prices;
- night/day pacing;
- the map and districts;
- look and atmosphere;
- UI and readability;
- theme ("Shift").

Plus:
- goals;
- what took too long, what was too quick, what confused them;
- best and worst moment;
- bugs (with time and place);
- decisions;
- top 3 changes;
- the persona-specific section;
- confidence.

### 4. Discussion

One summary across all profiles:
- what most of them agree on;
- the split opinions;
- the bugs;
- the top changes ranked by how many profiles raised them.

This is for the owner to discuss before any change is made.

## Non-goals

No game changes in this pass. It ends at the discussion.
