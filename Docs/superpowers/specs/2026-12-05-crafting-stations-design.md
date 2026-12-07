# The crafting stations (core loop, piece 3) — design

Decided with the owner in conversation, 2026-12-05. Piece 3 of the core-loop rebuild (spec
`2026-12-04-core-loop-web-design.md`, "The work is four pieces"). Built on branch `core-loop` on top of piece 2
(692ef01, the powers).

## Why

The core loop pulls the player down the production chain one promotion at a time: early orders ask for raw Wood and
Metal, middle ranks for planks, charcoal, ingots and nails, the top ranks for coffins (`OrderRoller.Default`). Today only
two stations exist (the smelter and the coffin bench), so orders from rank 2 up are filtered down to raw materials
(`Materials.BuildableToday`) and promotions stop pulling the player anywhere new. Piece 3 builds the whole chain so every
rank's orders mean something, and so that each night the player chooses where their mana and their raised crew go:
graves, or production.

## The chain (owner-approved)

| Station | Takes | Makes | How it runs |
|---|---|---|---|
| Charcoal kiln (new) | wood | charcoal | on its own once fed (timed) |
| Smelter (rebuilt) | ore + charcoal | ingots | on its own once fed (timed) |
| Sawmill (new) | wood | planks | worked |
| Nail press (new) | ingots | nails | worked |
| Coffin bench (rebuilt) | planks + nails | coffin crates | worked |

- **The smelter burns charcoal only** (owner). Wood is no longer smelter fuel.
- **Build the Smelter needs Build the Kiln** (owner): the kiln comes first on the web.
- **The bench takes planks and nails only**, no wood-and-ingot fallback. Coffins sit at the end of the whole chain.
- **Ore to ingot is one step.** Grave goods (coins, swords) still count as Metal on orders by `LootDef.yields`; there is
  no ore-to-Metal step.
- **Recipe amounts** (first cut, tuning later):
  - kiln: 1 wood unit → 1 charcoal;
  - smelter: 1 ore + 1 charcoal unit of fuel → 1 ingot, where **1 charcoal = 2 smelts** (my call: with the kiln's
    1 : 1 a wood unit ends up worth two smelts, a little better than today's 1 : 1, so the extra station is a step,
    not a tax);
  - sawmill: 2 wood → 3 planks;
  - nail press: 1 ingot → 4 nails;
  - bench: 4 planks + 4 nails → 1 crate (holding `CoffinsPerCraft` coffins, as today).
- **Wood units** are counted as today: an item's Wood yield is its units (a Dead Branch is 2).
- **Orders count a product toward what it was made from at its recipe amount** (piece 1's "higher counts for lower"):
  `Materials.StepUnits` (1 today) is replaced by each step's real amount: a plank fills ⅔ Wood, a charcoal 1 Wood, a nail
  ¼ Ingot (and ¼ Metal), an ingot 1 Metal. Coffins still never stand in for anything.
- `Materials.BuildableToday` grows to the whole list, so planks, charcoal and nails enter the order pools. An order only
  asks for a product once its station could be built at the player's rank (the web's ring for it); see Left to the
  builder.

## How stations play (owner: a mix)

- **Timed stations** (kiln, smelter) work like today's smelter: set their input on the hearth (or have it hauled
  there) and they process on a clock while the night runs, one job per slot. No worker.
- **Worked stations** (sawmill, nail press, bench) work like today's bench: a job advances only while someone works it,
  the player with any tool (strokes and stamina as for digging, at hand speed × the station's speed stat) or a raised
  crafter standing at a work spot.
- **Crafters** (owner-approved): each worked station has its own raised minion type with its own unlock node and its
  own walk-speed and work-speed chains, like the other raised types:
  - **Skeleton Carpenter** works the bench (as today);
  - **Skeleton Sawyer** (new) works the sawmill;
  - **Skeleton Smith** (new) works the nail press;
  - the **Skeleton Intern** works every station too, a bit slower (new: today it does not craft).
  - Each crafter claims a work spot, walks to it and works it; nothing workable, it waits beside the spot. Overtime as
    today's carpenter: it works on while the station is workable, then goes off duty.
- **Feeding** (owner-approved): two hauler routes, not five.
  - **Stoker** teaches raised haulers to feed the **kiln and the smelter** (wood to the kiln, ore and charcoal to the
    smelter).
  - **Bench Supply** becomes **Workshop Supply** (same node id `Upgrade_BenchSupply`, renamed on its card) and feeds
    the **sawmill, the nail press and the bench** (wood to the sawmill, ingots to the press, planks and nails to the
    bench).
  - Output lands beside each station as loose loot, like ingots and crates today. Haulers carry it on through the same
    rules, so a fed chain runs end to end without the player carrying anything.
- **The order comes first** (my call, from the owner's hauler priorities in piece 1: "what tonight's order still needs"
  is first): an item that itself fills a still-short order line goes **to the portal**, never into a station. Only
  what the order doesn't need (or already has enough of, counting what carriers hold) is routed to a station. So
  owning a supply node can never eat the ore, planks or nails a promotion needs. A material that feeds a station on
  the way to a short line still ranks first for pickup (as `HaulPriority` does today) and is then routed to that
  station.
- **Splitting wood** (my call): the kiln is fed only while the smelter is short of fuel for the ore it holds and the
  kiln's own queue (today's `FuelBudget` rule, moved one step up the chain: charcoal on hand plus charcoal coming,
  against ore on the hearth); every other piece of wood that no order line takes goes to the sawmill while it has
  room, then the portal.
- **The Intern crafts last** (my call, like `MarkersLast`): it works a station only when no grave, tree or ore is free
  for it, so raised Interns aren't pulled off the work they were raised for. A loaded Intern follows the Stoker and
  Workshop Supply routes like a hauler when those are owned.
- **Units, not items** (my call): stations count their stock in units and keep leftovers (a 3-plank bundle into a
  4-plank craft leaves 2 planks on the table). An item is refused only when its units don't fit the room left.
  Outputs are items that may carry several units (`materialUnits`), and order lines count units, as they do today.

## How it's built: approaches

- **A. One shared station system — picked (owner).** Each station is a data asset (`StationDef`): its inputs and
  units, its output item and amount, timed or worked, how much it holds, job time, slots or work spots, which stats
  scale it, which node keeps its stock overnight. One plain-C# core runs any of them; one MonoBehaviour hosts any of
  them in the scene. **The smelter and the bench move onto it**, so feeding, haul routing, the HUD status line, saving
  and overnight keeping are written once. Their special rules (below) are carried over and their existing tests are
  the safety net. Fits the project's "content is data" rule and the owner's "the chain may grow".
- B. A shared core for the three new stations only, the smelter and bench left as they are with new recipes. Less risk
  to what works, but two ways of doing one thing, and the next station has to pick one.
- C. One class per station, copying the smelter. Ruled out: three more copies of the same logic to keep in step.

## What carries over from today (must keep working)

From the smelter (CLAUDE.md, The Smelter):
- the fixed pad under the yard's `Decor` from night 1, so plots never move when it is built;
- set down on the hearth by hand; the forgiving set-down (capture radius, the porch-side toss snap,
  `TossLandsOnHearth`);
- a load that doesn't fit whole is refused and stays lying there; nobody ping-pongs it (`Holds`);
- outputs land beside the station, off the hearth, off the portal's base, off graves;
- phases: Running accepts and processes; Overtime starts no new timed job and accepts only with the station's keep
  node; jobs under way finish; dawn loses the stock unless the keep node is owned;
- the look: mouth glow, smoke, ember burst, hot ingot; no new lights.

From the bench (CLAUDE.md, The Coffin Contract):
- worked, not timed; claims and work spots; `CraftSpeed` applied once inside the station;
- the crate and shipping, `CoffinsPerCraft`, `AddCoffins`, the contract and the win, unchanged;
- the bench status and needs lines on the HUD, its copy, the newsletter's bench messages.

**One rule unifies** (my call): today the bench takes nothing in overtime even with Lumber Stockpile, while the
smelter takes loads in overtime with Banked Coals. Every station follows the smelter's rule: in overtime it accepts
input only if its keep node is owned. Worked stations still work on in overtime either way.

## The web

The Production area grows. First cut (the builder places by rank ring as piece 1 does; prices and ranks are tuning):
- The Production area keeps piece 1's gate (it opens off the Old Pick) and its minimum ring.
- **Build the Kiln** (diamond, rank 1), **Build the Smelter** (rank 1, now also needs the kiln), **Build the Sawmill** (rank 2), **Build the Nail Press** (rank 3, needs the smelter), **Build the Coffin
  Bench** (rank 3-4, needs the sawmill and the nail press).
- Each station gets the same three kinds of node: a **speed** chain, an **extra slot or work spot**, and a **keep**
  node (keeps its stock overnight and lets it accept in overtime). The smelter's and bench's existing nodes keep their
  ids and roles (Bellows, Second Crucible, Banked Coals; Sharper Saws, Second Workbench, Lumber Stockpile, Mass
  Production). New stations get new nodes.
- **Raise Dead area:** Skeleton Sawyer and Skeleton Smith (each needs its station and Raise Dead), each with Brisk and
  Keen-style chains. The Intern's requirements add them like the other types.
- **Stoker** needs the kiln (it needed the smelter); **Workshop Supply** needs the sawmill.
- New stats, raise types and icons are appended (`StatId`, `MinionRole`, append only).

## Where stations stand

- Each new station gets a fixed pad in the yard under `Decor` from night 1, like the smelter's and bench's, so the
  first 12 grave plots never change. Cells beyond the 12 are pinned for "the day the cap moves"
  (`YardPlotsArePinned`); a pad may take them (my call: the yard cap stays 12 and piece 4 redoes the map), only by
  updating that list on purpose and saying which cells went. Keep the lantern avenue, the
  passages (x = ±15 at z = ±10; the south side at x = ±9.5) and the portal and spawn clearances free.
- Piece 4 (the map) gives the stations proper homes; here the pads only have to fit and be reachable on the NavMesh.

## Art

- Greybox first from kits on disk (KayKit, Kenney Survival Kit's workbench-anvil and resource-planks, the dungeon
  pieces), wrapped like the smelter and bench, palette materials, no new lights.
- New loot items: **Charcoal**, **Planks**, **Nails** (`LootDef` with `material` and `materialUnits`; output items may
  carry several units, e.g. one plank bundle = 3 planks).
- AssetForge models and paid generation only with the owner's yes. The owner judges the look later.

## Saves

The core loop has not shipped, so no migration: `SaveData.smelter` and `SaveData.bench` are replaced by one list of
station states keyed by the station's id (my call). `benchAnnounced` stays.

## Goals

- All five stations work in the scene: by hand, by crafters, fed by haulers.
- Orders from every rank can ask for every product, and a hauled chain can meet them.
- A new station needs a new `StationDef` and its art, not new runtime code.

## Non-goals

- Pacing and the progression sim (still `[Ignore]`d since piece 1). `ProgressionSim`'s smelter and bench model is
  left as it is or switched off, not rebuilt.
- The demo cap (dropped 2026-12-06: the jam is over; full Windows game on Steam and itch, no browser demo).
- Final art.
- The map and the stations' final positions (piece 4).
- Night 0's wood steps (still a piece-1 follow-up).

## Anti-goals

- Smelter or bench behaviour that changes without a rule here saying so (the carried-over list is the contract).
- A station whose output nobody can move: every output must be haulable and routable.
- A chain that needs the player to carry every step by hand at the top ranks.
- Breaking the 60 fps lock: the late-game stress test and the Windows bench build every station.

## Tests

- **EditMode:** the station core (timed and worked, refusals, phases, keep), every recipe's amounts, the new stand-in
  amounts in `Materials`, order pools rolling planks/charcoal/nails, hauler routing and `HaulPriority` across the whole
  chain (a material that feeds a station on the way to a short line ranks 0), the web's new requirements (smelter
  needs kiln, bench needs sawmill and press, Stoker and Workshop Supply), save round trip.
- **PlayMode:** the existing smelter and bench scene tests pass with the new recipes (updated where the rule changed:
  fuel is charcoal, the bench takes planks and nails), plus one scene test per new station (by hand, by its crafter,
  fed by haulers), a whole-chain test (wood and ore in, a crate shipped), every pad reachable from the portal, plots
  identical built and unbuilt.
- **Perf:** `LateGameStressTests` and `WindowsBench` build and feed every station; the editor lock still passes.
- **Shots:** each station idle, working and its output (`Review/stations/`, git-ignored).

## Left to the builder

- Exact `StationDef` shape, file layout, names of new stats.
- Pad positions within the rules above.
- Holding sizes, job times, slot and spot counts, node prices and ranks (first cut).
- Over-delivery and order sizes for the new products (`OrderRoller.Default` already lists them).
- Which old smelter/bench tests are rewritten and which keep their names.
