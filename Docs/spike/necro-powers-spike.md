# Necro powers spike (throwaway)

Branch `spike/necro-powers`, cut from `optimization` on 2026-12-02. **Do not merge.** This is a playable sketch so the owner
can feel the choices before the real design is written. The code breaks the architecture rules on purpose: it reads
the keyboard directly, keeps its numbers in statics instead of the stat sheet, and pulls the tool models out of the view
model by reflection.

## The sandbox (start here)

Open `Scenes/Spike/NecroSandbox.unity` and press Play (or menu *Graveyard Shift/Spike/Play Necro Sandbox*). It loads the
game scene and drops you at the top of the crypt stairs in an endless night (timer held), with every district open
and **infinite mana** on. **F6** (or the panel's big button) puts every grave back.

**Charging (hold G, V, B or R):** a rune ring appears on the ground where you aim, follows your aim and grows the longer you
hold (from "ring at a tap" to "ring fully charged" over "hold to full charge"). Green G (V, B, R) markers show what it covers,
up to "most targets per cast" (the game would start with a small ring and few targets and upgrade them). Release: one
spell per target, nearest the centre first, a beat apart. Right-click while holding cancels. A tap is about one grave.
Each power has its own ring, target cap and cooldown. G takes graves only, V trees and wooden grave markers, B ore and
stone headstones (each panel can turn the markers off), R undug graves only, and no more than the room left
under the minion cap. Each kind has its own power (owner, 2026-12-02). Aimed at a grave's marker, V or B takes that
marker first; G and R still take the grave.

Aim at a grave and hold/tap **G**: the **Spectral Shovel** (green magic swirls above the grave,
its motes fly onto the shape of a shovel, the ghost shovel digs the grave itself with wisps and motes round it, then
rises and comes apart). Aim at a tree and hold/tap **V**: the **Spectral Axe** (the same swirl forms a ghost axe beside the trunk,
which swings back and chops it sideways with chips flying until it falls). Aim at an ore vein (the mine districts, east) and hold/tap **B**: the **Spectral Pick** (raised overhead beside the pile, swung down onto
its near shoulder with sparks, wrenched out, again until the vein breaks). The line under the crosshair says what G, V, B and R would do. **Tab** opens the dev panel:

- *Sandbox*: infinite mana, time scale (slow-mo x0.25 / x0.5 to judge the look), hold the timer, open every district,
  **Put every grave back**, clear every spell.
- *Spectral Shovel*: cooldown, mana cost, dig power; timing (swirl, morph, settle, strokes per second, fade, and the
  beats inside one stroke: stab, hit, pry, fling); motion (heights, depth, angles, spin); look (size, ghost glow and
  opacity, a model fix-up rotation in case the blade faces wrong, swirl, core, ground rune, wisps, motes, dirt).
  Values marked "next cast" apply to the next shovel; the rest apply live.
- *Spectral Axe*: the same sliders, named for the chop (swing back, chop height, bite depth, follow through), plus a
  toggle to let the ring take wooden grave markers too. If the axe head faces the wrong way, use its *Model fix* sliders.
- *Spectral Pick*: the same again, named for the overhead swing (raised overhead, strikes down at, grip height), plus a
  toggle to let the ring take stone headstones. Its starting model rotation is a guess: fix it with *Model fix* if the head is wrong.
- *Raise Dead*: the minion type (buttons, or **Q** at any time, even while charging), cooldown, cost per grave, lifetime,
  cap on minions out, the nightly-crew switch, and the same charge sliders.
  The climb-out sliders set how long a raised minion takes to come up out of its pit and step over the rim.
- *Grasp wisps and carry orb*: the Grasp (hold F) sends faint green wisps from your hand to each piece of loot it draws
  in (opacity, width, writhe, reach-out time, strands). What you carry no longer stacks in your arms: it hovers and
  swirls round in a faint ball of necro energy low and a little right of centre, each piece at the size it had in
  the stack (radius, swirl speed, item size, glow, motes, and
  where the ball sits). Turn the orb off to compare with the old stack. Looks only: carrying works as before.
- Mana and casting have their own sections.

The sandbox scene is made by `Editor/Spike/NecroSandboxScene.cs` the first time the editor compiles it (menu
*Graveyard Shift/Spike/Rebuild Necro Sandbox Scene* remakes it).

## How to try it in a normal run

1. Open this worktree's project in Unity (`.claude/worktrees/necro-powers-spike`), open `Scenes/Title.unity` (or
   `Graveyard.unity`) and press Play. Continue a save, or start a run and skip the intro.
2. Walk up the crypt stairs to start a night. The spike adds itself to the game scene (`NecroPowersSpike` object). Its
   panel sits bottom left.
3. Mana is full at nightfall. It refills to full whenever you are not in a night (the workshop, the newsletter).

Ore veins and district trees only exist once their districts are open. In the editor, **F4** opens the next district
and **F5** opens them all (they generate at the next nightfall). **F1** adds 1,000 Power, **F2** skips to overtime.

## Keys

| Key | What it does |
|---|---|
| **R** | Raise Dead: hold to charge a ring over undug graves, release to raise a minion of the selected type from each (a beat apart, while the cap and mana last). Each grave raised costs mana and is left open and empty (its loot went with the dead; no dig is counted); the minion climbs up out of the pit and steps onto the ground beside it. A minion works for its lifetime, then sets down anything it carries at the portal and sinks away. |
| **Q** | Cycle the minion type: Skeleton Digger, Zombie Hauler, Skeleton Logger, Skeleton Miner. |
| **G** | Spectral Shovel: hold to charge a ring over graves, release to dig each one (see the sandbox above). Loot stays where it falls; you or a hauler carry it. |
| **V** | Spectral Axe: the same for trees. |
| **B** | Spectral Pick: the same for ore. |
| **F6** | Sandbox only: put every grave back. |
| **Tab** | Open or close the tuning panel. The mouse is freed while it is open, and the player doesn't move. |

Markers show what each cast would hit right now: a green **R** over each grave a raise would take, a blue **G** over
each target a tool cast would take. If you can't afford every target, or the minion cap is near, the cast takes as many
as it can (nearest first) and says how many it skipped.

Everything else plays as before: dig, carry, the Grasp, deposit at the portal, overtime, clock-off. Summoned minions
follow the overtime rules too: diggers, loggers and miners stop when the overtime grace ends; haulers work until you
clock off.

## Tuning panel (Tab)

Every value applies at once. **Reset to defaults** puts them back; **Refill mana now** fills the pool.

| Value | Default | What it does |
|---|---|---|
| Pool size | 100 | Most mana you can hold. |
| Regenerate during the night | off | When on, mana comes back during the night at the rate below. |
| Regen per second | 2 | Mana per second while regen is on (only while the timer or overtime runs). |
| Mana back per item deposited | off | When on, each item the portal takes (from you or a hauler) gives mana. |
| Mana per item | 2 | Mana per deposited item while that is on. |
| Cost per grave | 25 | Mana for each grave a raise uses. |
| Minion lifetime (s) | 30 | How long a raised minion works before it sinks away. The night timer is 46 s at the start of a run. |
| Cap on minions out | 4 | Most raised minions at once. One that has sunk away frees its place. |
| No nightly crew | on | Minions bought in the upgrade tree no longer rise every night (takes effect at the next nightfall). Turn off to compare with the old crew. |
| Cost per target (tools) | 15 | Mana for each tool sent. |
| Tool work speed | 0.5 | Work per second, on the same scale as a swing speed: bare hands are 0.5, the garden spade 1, a Skeleton Digger 0.5. A plain grave takes a few seconds of work at 1. |
| Strokes per second | 1.6 | How fast the tool swings and makes its sound (looks only; the work speed above sets the pace). |
| Multi-target radius (m) | 6 | How far from the aim point a multi-target cast reaches. |
| Aim range (m) | 30 | How far away you can aim a cast. |

## What is faked or left out

- The powers aren't upgrades: the numbers live in the panel, not the stat sheet or the tree. Minion types are all
  available from the start (Q), and the cap and each ring's target count are sliders.
- Power is not yet the only currency, and there are no quotas or promotions: this spike is the powers only.
- Raised minions use the existing minion brains, speeds and carry stats (base values unless you bought upgrades).
- The mage tools have no art of their own: they are copies of the player's own shovel, axe and pick, with a faint green
  ring under them and no dirt or chip effects. No new sounds; the dig, chop and pick sounds play at the target.
- No raising in overtime (the graves are gone by then); tools still work on trees and ore in overtime.
- Summons and tools are cleared at clock-off; nothing carries over.
- Night 0 (the intro night) has no powers.

## Files

`Assets/_Game/Scripts/Spike/` (`NecroPowers.cs`, `SpectralTool.cs` (both spells and their `SpellTuning`), `NecroSandbox.cs`,
`MageTool.cs` (the old flying tool; nothing casts it now but the capture test's fallback), `NecroCarryLook.cs` (the Grasp's
wisps and the carry orb)), small hooks marked `SPIKE` in `PlayerVerbs.Pulling` (what the Grasp is drawing in), `MinionSpawner`
(`SpawnSummoned`, the nightly-crew switch), `MinionBrain.EndSummon`, `Grave.EmptyOut` (a raised grave is left open and empty) and `GreyboxHud` (the panel blocks input), and an
explicit capture test, `Tests/PlayMode/Spike/NecroPowersSpikeShots.cs` (`-testFilter NecroPowersSpikeShots`; frames go to
`Review/necro-spike/` or the folder in the `SPIKE_SHOTS` environment variable).
