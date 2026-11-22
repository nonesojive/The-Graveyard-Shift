# Stamina — design

Owner-approved 2026-11-21 (playtest to night 6: "Stamina system needed so you can't just sprint forever, with upgrades to improve your max stamina and the rate at which it is consumed. Your swings should also use your stamina." Owner chose: running out slows you, never stops you).

## Intent
Make sprinting and swinging a resource the player manages, with upgrades that loosen it, without breaking the balanced pacing.

## Rules
- Pool `StaminaMax` 100. Refills at `StaminaRegen` 25/s once nothing has spent stamina for 0.75 s.
- Sprint costs 20/s (≈5 s from full). Every blow (hands, shovel, axe, pick) costs 4.
- All costs × `StaminaCost` (base 1).
- At 0 ("exhausted"): no sprint until stamina is back to 30% of max; blows come at 60% of the normal stroke rate until it is back to 30%. Work never stops. While exhausted, blows and sprinting cost nothing and stamina refills at `StaminaRegen` with no rest delay, so nonstop swinging (at 60%) still recovers; from 30% the normal rules resume (costs, and the 0.75 s rest delay after each spend). (Controller ruling 2026-11-21, Task 2 fix: under the old rule, bare-handed swings 0.56 s apart never rested and stayed exhausted for about 70 s.)
- Minions have no stamina. The Grasp, E, toss, walking and jumping cost nothing.
- Stamina refills fully at nightfall; it doesn't matter in the Day (no work, sprint free in the workshop is fine either way — builder's call, keep it simple: same rules all the time).

## Upgrades (single-buy nodes, `GreyboxSetup.Chain`)
- **Second Wind I-III**: +25 `StaminaMax` each, Power. Second Wind I hangs off Slow Dawn I (depth 2: in the demo); II-III follow it.
- **Steady Breath I-III**: −15% `StaminaCost` each (PercentAdd −0.15), Power. Steady Breath I hangs off Second Wind I (depth 3: full game only).
- Prices placed on the existing Power ladder by the balance pass; StatIds appended (65 `StaminaMax`, 66 `StaminaCost`, 67 `StaminaRegen`).

## HUD
A slim bar at the bottom centre, above nothing else; fades out when full, pulses when exhausted. Cached, no per-frame allocation.

## Balance
`ProgressionSim` models stamina for the player's work (blow cost, rest refills between graves while walking, exhausted slowdown) and the upgrades. Retune so `BalanceTests` stay green (night 1 3.0-4.0 graves; full win ≥ 2 h median, every seed by 4 h; demo end median 15-45 min; flow rules). Retune content, never widen the tests.

## Non-goals
No stamina for minions, no carry-weight effect, no change to stroke timing at full stamina, the dig feel stays parked, walking speed unchanged.

## Approaches
(a) Pure `StaminaCore` (plain C#, tested) owned by `PlayerVerbs`, read by `FirstPersonMotor` (sprint gate) and `StrokeTimer` rate (chosen: fits the seams, testable, the sim can reuse it); (b) stamina inside `FirstPersonMotor` — rejected: swings live in `PlayerVerbs`; (c) a stamina MonoBehaviour on the player — rejected: harder to share with the sim.
