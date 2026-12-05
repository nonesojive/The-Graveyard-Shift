# Piece 2: the powers made real — design

Owner-approved choices: 2026-12-05 (controls, the Grasp's mana, the playback "looks right, write it up"). Parent
design: `Docs/superpowers/specs/2026-12-04-core-loop-web-design.md` (piece 1, committed as 572d14b on `core-loop`).
The spike that shaped the feel: `Docs/spike/necro-powers-spike.md`, code in `Assets/_Game/Scripts/Spike/`.

## Why

Piece 1 rebuilt the economy and the web, so most of the web can now be bought, but its 43 power stats (ids 77-119)
have no readers. The game also has no minions at all outside the spike, because the nightly crew is switched off.
Piece 2 makes the powers real: Mana, the Grasp as a spell, Raise Dead and the three spectral tools. They are built
on the stat sheet, so every web node does what its card says. Pieces 1 and 2 merge to `main` together.

The owner shaped the feel in the spike. Hold to charge a ring, release to hit every target in it. Green swirling magic
forms a ghost tool that does the work. Minions climb out of their graves and leave the pit open. Faint wisps reach
from the hand to the loot the Grasp draws in. What you carry swirls in a ball of necro energy. Piece 2 keeps that
feel and throws away the spike's code. The spike reads the keyboard, keeps numbers in statics, pulls models out by
reflection, and has a 2,500-line dev panel.

## Goals

- Every power node in the web changes play the way its card says.
- The casting feel matches the spike: the charge ring, the swirl, the ghost tools, the climb-out, the wisps and the
  carry orb.
- Raise Dead is the only way minions arrive. The nightly crew is retired.
- The powers follow the architecture rules:
  - Values are read from the stat sheet.
  - Input goes through `PlayerInputAdapter` and verbs, so tests and UI can cast.
  - There is no `UnityEngine.Random`, and the per-frame paths don't allocate.
  - Player text goes through `en.csv`.
  - The two-realtime-light budget holds.

## Non-goals

- New art. The ghost tools stay ghostly copies of the player's own tools until the art pass.
- Crafting stations and crafter types beyond today's Skeleton Carpenter (piece 3).
- The map (piece 4). Raising uses graves up, so the yard is small until then. Dev keys F4/F5 open districts.
- Pacing and the progression sim for the new loop (a follow-up from piece 1).
- Night 0's wood steps (a follow-up from piece 1).

## Anti-goals

- A power that only works with the keyboard, or that tests can't drive without simulating keys.
- Look and timing numbers buried in code where the owner can't tune them.
- A spell that silently does nothing. When a cast can't happen (no mana, cooldown, cap, nothing in the ring), the
  player is told why.

## Approaches

1. **Rebuild on the stat sheet as new modules, and port the spike's visuals (chosen).**
   - Plain-C# cores hold the rules: the mana pool, cooldowns, ring targeting and the Grasp's per-item cost.
   - Thin MonoBehaviours cast and play the effects.
   - Look and timing values move into ScriptableObject assets.
   - The spike folder and its hooks are deleted.
   - Costs more up front. It is the only route that meets the architecture rules and keeps the feel.
2. **Promote the spike in place.** Swap its statics for stat reads and keep the rest. Faster, but it keeps the direct
   keyboard reads, the reflection and the monolithic panel, which this design exists to remove.
3. **Rewrite the visuals too.** Throws away a look the owner already approved. Rejected.

## Controls (owner, 2026-12-05)

All of these are rebindable actions in the shared `InputActionAsset`, listed in Options' Controls tab.

| Action | Default | What it does |
|---|---|---|
| Cast (new) | Right mouse | Hold to charge the spectral tool for the tool **in your hand**; release to cast. Shovel out: the Spectral Shovel; axe out: the Spectral Axe; pick out: the Spectral Pick. Bare hands: nothing. |
| Raise (new) | R | Hold to charge Raise Dead; release to raise. |
| Next minion type (new) | Q | Cycle the minion type Raise Dead raises, through the types you own. Works at any time, also while charging. |
| Grasp (existing `Pull`) | F | Unchanged hold-to-pull, now paid in mana per item. |
| Swing (existing) | Left mouse | Unchanged. **While a cast or raise is charging, it cancels the charge** (my call: right-click cancelled in the spike, but right-click is now the cast). |

The owner chose to try "the cast follows the tool in hand". The alternative, one cast key with the aim deciding,
stays open if play shows it's needed. Because the cast follows the tool, the ring's targets follow the tool's
`ToolRules`:
- **Shovel:** graves.
- **Axe:** trees and wooden grave markers.
- **Pick:** ore and stone headstones.

So a grave with a headstone is never ambiguous.

## Casting (owner, from the spike)

- **Charge:** while the key is held, a rune ring lies on the ground where you aim. It follows the aim and grows from a
  tap-size ring to its full-charge size over the charge time. Markers show what the cast would take right now.
- **Release:** one spell per target, nearest the ring's centre first, a beat apart (the stagger). It takes no more
  than Max targets, what the mana pays for, and, for Raise Dead, the room left under the cap.
- **Aim reach:** fixed at about 20 m (my call). The upgrades spend Range on the ring's size.
- **Cooldown:** each spell has its own, starting when the cast is released.
- **Told why:** when a cast takes fewer targets than the ring holds, or none, a short HUD line says why ("Not enough
  mana", "Cooling down", "Minion cap reached", "Nothing here to dig"), as in the spike's skipped count.
- **Phases:**
  - The powers work while the night runs and in overtime.
  - There is no raising in overtime, because the graves are gone. Tools still work on what is left.
  - No casting by day or in the workshop.
  - Spells and summons are cleared at clock-off.
  - Night 0 has the Grasp only.

## The levers (owner-approved meanings)

| Stat | Spectral tools | Raise Dead | The Grasp |
|---|---|---|---|
| Range | The ring's full-charge radius (`ShovelRange`, `AxeRange`, `PickRange`) | `RaiseRange` | How far it reaches (`PullRange`, unchanged) |
| Max targets | Most targets per cast | Graves per cast (`RaiseMaxTargets`) | Pieces in flight at once (`GraspMaxTargets`) |
| Strength | Work per stroke (`*Strength`) | A small boost to every raised minion's walk and work speed (`RaiseStrength`, owner) | Slots' worth it can lift at once (`GraspStrength`) |
| Speed | Strokes per second (`ShovelSpeed`, `SpectralAxeSpeed`, `SpectralPickSpeed`) | — | Flight speed (`PullStrength`, unchanged) |
| Cost | Mana per target (`*Cost`) | Mana per grave (`RaiseCost`) | Mana per item pulled (`GraspCost`) |
| Cooldown | Seconds after a cast (`*Cooldown`) | `RaiseCooldown` | A short gap after you let go of F (`GraspCooldown`) |

Notes:
- Every cost is multiplied by `ManaCostMult` (Efficiency). A cost is never below 0.
- A spectral tool's work per second is Strength x Speed, on the same scale as a swing (bare hands 0.5).
- `*Owned` flags unlock each spectral tool. The cast also needs that manual tool in hand.
- `GraspCost` is "mana per item": the stat comment that says "per cast" is corrected.
- **Node cards follow these meanings** (my call). Piece 1's cards that say otherwise are rewritten in `en.csv`, and
  qps is rebuilt:
  - Raise Dead's and the spectral tools' Range cards say "a wider ring", not "reaches further".
  - Many Hands says "more pieces in flight at once", not "holds more items".
  - Every power card is checked against this table.

## Mana

- **The pool:** `ManaMax`. It is full at nightfall and refills to full whenever you are not in a night (the
  workshop, the newsletter), as in the spike.
- **Regen:** `ManaRegen` per second, only while the timer or overtime runs.
- **Mana per deposit:** `ManaPerDeposit` mana for each item the portal takes, from you or a hauler.
- **The bar:** a mana bar on the HUD, under the stamina bar, with the same look rules: two textured quads, no
  strings per frame (my call). It stays visible during the night.
- **Rules core:** a plain-C# `ManaPool` (spend, refill, regen, can-afford) with EditMode tests.

## The Grasp, a spell now (owner: pay per item)

- Hold F as today. Each piece of loot costs `GraspCost` x `ManaCostMult` mana **as it starts flying** to you.
- No mana means no new pieces start. Pieces already flying arrive.
- `GraspMaxTargets` caps the pieces in flight at once, and `GraspStrength` caps the slots' worth lifted at once.
- **An empty Grasp can always lift one piece, however big** (my call, the carry stack's own rule). `GraspStrength`
  limits the slots' worth in flight once a piece is already flying. Without this rule a corpse (4-5 slots) couldn't be
  pulled until about Firm Grasp II.
- `GraspCooldown` starts when you let go. F does nothing until it ends.
- It is owned from the start, as now. Night 0 teaches it, and the starting pool covers the lesson with room to spare
  (`ManaMax` 100, `GraspCost` 5).
- **Look:** the spike's faint green wisps from the hand to each piece drawn in. What the player carries hovers and
  swirls in a faint ball of necro energy low and a little right of centre, each piece at its stack size. It is the
  look only: carrying rules are unchanged (owner, spike).

## Raise Dead

- **Unlock:** the Raise Dead node, which gives Zombie Haulers.
- **Types:** Skeleton Digger, Logger, Miner, Carpenter and Intern each unlock by their own node (`Raise<Type>`
  flags). Q cycles the owned types, and the HUD shows the selected type beside the mana bar.
- **The ring:** takes **undug graves** only.
- **A raise, per grave:**
  - Costs `RaiseCost`.
  - Uses the grave up: it is left open and empty, its loot goes with the dead, and no dig is counted (owner, spike).
  - The minion climbs up out of the pit and steps onto the ground beside it.
- **Cap:** `RaiseCap` minions out at once. A minion that has sunk away frees its place.
- **Duration:**
  - A raised minion works for `RaiseDuration` seconds, then sets down what it carries at the portal and sinks away
    with the green banish.
  - `RaiseUntilClockOff` (the Graveyard Shift Contract node) makes them last until you go back down the stairs.
- **Strength:** `RaiseStrength` multiplies every raised minion's walk and work speed. Per-type chains (Brisk, Keen,
  carry) still apply.
- **Overtime (spec):**
  - Diggers, loggers and miners stop when the overtime grace (`MinionOvertime`, Overtime Pay) ends.
  - Haulers and carpenters work on until clock-off or their Duration, whichever comes first.
- **The newsletter's crew copy** (my call): it read the retired minion-count stats. Now:
  - "Employee of the Night" and the crew lines count the minions raised tonight, by type.
  - The "new hire" message fires on the first report after a minion type's node is bought.
- **Stoker and Bench Supply:** become teaching nodes for raised haulers, which route to the smelter and the bench by
  today's `DeliveryRules`.
- **The nightly crew is retired:**
  - `MinionSpawner`'s nightly spawn and the spike's `SuppressNightlyCrew` switch go.
  - The raise path is the only spawn.
  - The minion-count stats stay in the enum (append-only) but nothing writes or reads them.
  - Tests that needed a crew raise one through the same verb.

## The spectral tools

- **The cast:** right mouse with the tool in hand.
- **Each target, as in the spike:**
  1. Green magic swirls above it and morphs into the ghost tool.
  2. The tool works the target at Strength x Speed: the shovel stabs and flings, the axe chops from the side, the pick
     swings overhead point-first.
  3. Wisps and motes play round it.
  4. When the target is done, the tool rises and comes apart.
- **Loot stays where it falls.** You or a hauler carry it.
- **No targets:** the ring never takes a target a minion or another ghost tool is already working (the existing
  claim). It never takes graves in summon or banish either.

## Teaching the new keys (owner, 2026-12-05: a prompt, with a tip as backup)

- **A first-use prompt:** the first night after buying Raise Dead, a spectral tool or a second minion type, a short
  line shows near the top of the screen until the player uses that action once. For example: "Hold R to raise the
  dead", "Hold right mouse to cast the Spectral Shovel (shovel in hand)", "Q changes the minion type".
  - It reuses the overtime prompt's style.
  - It names the **current** binding, not a fixed key.
  - One prompt shows at a time, the newest first.
  - "Used once" is remembered in the save, so a prompt never comes back after a Continue (my call).
- **A newsletter tip as backup:** each of those powers gets a tip that names its action. The tip is fresh while the
  power is owned and has never been used.

## Look and timing data

- The spike's look and timing values become ScriptableObject assets in `Data/Powers/`:
  - one per spell (charge, swirl, morph, stroke beats, fade, size, glow);
  - one for the climb-out;
  - one for the Grasp wisps and carry orb.
- They are seeded with the spike's final defaults, so the owner tunes them in the Inspector.
- There is no in-game tuning panel and no sandbox scene (my call). The spike branch keeps them for reference.
- **Lights:** effects use additive particles and emissive materials, with no extra lights.

## Seams (rule 3)

- One `Spellbook` component on the player. Its verbs, which `PlayerInputAdapter`, tests and the HUD all use:
  - `BeginCharge(spell)`, `Release()`, `Cancel()`;
  - `CycleMinionType()`;
  - read-only state: charging, ring, targets, cooldowns, why not.
- Spells resolve targets through the existing registries (`Grave.All`, `WorkRegistry.Breakables`).
- Raise goes through `MinionSpawner`'s summon verb. Mana goes through `ManaPool`.

## Saves

- Mana is not saved: it refills by day, and summons and spells end at clock-off.
- The save gains which first-use prompts have been used. The field is new and additive: an older version-2 save
  reads it as empty, so no version bump.
- The selected minion type resets to Zombie Haulers each run (my call).

## Tests

- **EditMode:**
  - `ManaPool`: spend, refill, regen, cost multiplier.
  - Ring targeting: nearest first, the Max targets cap, the cap room, affordability, claimed targets skipped.
  - Cooldown.
  - The Grasp's per-item charge: never more than the pool, flying pieces finish.
  - Each lever's stat reaches its behaviour.
- **PlayMode:**
  - Cast each spectral tool on its target kind; a wrong-kind target is never taken.
  - Raise a hauler, which hauls, runs its Duration and sinks away.
  - The cap; a raised grave left open and empty.
  - No nightly crew at nightfall.
  - The Grasp spends mana per item and stops at 0.
  - Mana refills in the workshop.
  - Rebinding lists the new actions.
  - `TextFitTests` covers any new HUD text.
- **Tests that leaned on the crew** (`NightlyCrewSwitch`, the stress test's crew) raise minions through the new verb
  instead. The late-game stress test and the benches raise a full late crew, so the frame budget measures it.

## Left to the builder

- Charge times, stagger, aim reach, and the exact HUD wording for "why not" (copy in `en.csv`).
- How the ring is drawn (decal or particles), within the light budget.
- Where the selected-type label sits beside the mana bar.

## Follow-ups (not this change)

- One cast key with the aim deciding (owner: "will look into 3 if needs changing").
- Art for the ghost tools and the minion types.
- A gamepad layout for the new actions.
