# Playtest survey

Fill this in as your persona, after your run, from what you saw: your profile (`Docs/playtest/profiles/<id>.json`), the
run folder `Docs/playtest/2026-11-21/<id>/` (`events.jsonl`, `summaries.json`, `shots/`, `sim.txt`) and the game's
`CLAUDE.md` if you need numbers (Tuning has the pacing targets, the economy and the tree).

Be honest about what you could and could not judge. You did not hold the mouse: a bot played the real game, with your
profile's skill, waste, target, carry, overtime and shopping policies choosing for you. You chose the policies; the bot
did the digging and walking. Judge hand feel, carrying and the look from the log and the screenshots, and say when a
judgement is inferred rather than observed. Separate "the bot got stuck" (navigation) from "the game blocked me"
(a real bug), and say which you think each stuck report is. If the run hit its wall-clock cap, say so: the results are
partial.

Save as `Docs/playtest/2026-11-21/<profile id>.md`.

```markdown
# <Persona name> (<profile id>)

**Outcome:** won / demo ended / stopped at night N (cap or night limit) · lifetime Power X · nodes owned N of M
· game time <h:mm:ss> · estimated real time <h:mm:ss> (time scale used)

## Fun
**Fun score: N/10** (as this persona). One paragraph on why.

| Area | Score /10 | Why (one line) |
|---|---|---|
| Digging and work feel | | |
| Carrying and loot | | |
| Minions | | |
| The upgrade tree | | |
| Economy and prices | | |
| Night/day pacing | | |
| The map and districts | | |
| Look and atmosphere | | |
| UI and readability | | |
| Theme ("Shift") | | |

## My goals
What I set out to do (from my profile), whether the game let me, and what got in the way.

## What took too long
## What was over too quickly
## What confused me
## Best moment
## Worst moment

## Bugs and oddities
Each one: what happened, where (place, night, event time `t`), how to reproduce (steps), and severity
(crash / softlock / wrong behaviour / visual / text). Mark each stuck report as bot navigation or game block. Include
refused purchases that should have worked and anything in the log that looks wrong. Write "None found" if so.

## My decisions
Each shopping, carrying and overtime decision my policies made: what happened, why that fits me, and whether it turned
out as I expected on the next night.

## Top 3 changes I would make
1.
2.
3.

## Persona-specific section
(Your profile's `surveyFocus` asks for something particular: answer it here in full.)

## Confidence
What I could judge well, and what I could only infer from logs and stills.
```
