# The map rebuilt: districts, tiers, ghost carts and the production quarter (core loop, piece 4): design

Branch `core-loop`, on top of ac591587 (piece 3).

- Owner-approved layout: the sketch in `Docs/concepts/map-piece4/anchors/layout-sketch.png`.
- Concept art to build toward: `Docs/concepts/map-piece4/01`-`10` (round 2, "good enough to start") and the owner's
  five picks in `anchors/` (gate, production quarter, mine, forest, terraced graveyard).
- The parent design is `2026-12-04-core-loop-web-design.md`. This document is its piece 4.
- "Owner" marks the owner's decisions. "My call" marks choices the owner can overturn.

## Why

The jam's map is a 30 x 40 m yard plus 13 identical 30 x 20 m blocks on a grid.

- The districts all look alike.
- The yard holds the portal and every station.
- Nothing reads from a distance.

The game is now a full Windows release on Steam and itch (owner, 2026-12-06). The map has to carry a long run (the parent spec's guide: **20-30 hours, not outliving its welcome**, found by playing):
- a small start that grows outward;
- quarters that each mean something: the dead to the west, the work to the east;
- distances that make moving goods a game of its own.

Districts and the yard's land nodes have been off the upgrade web since piece 1 ("until the map redesign"). They come
back here.

## Goals

- The owner's layout, built at full scale:
  - the start yard in the centre, the portal on its **west** side, the breakroom crypt on its **east** side;
  - graveyard districts west, in tiers, north and south of a row of crypts and mausoleums;
  - the production quarter and forest east, the mountain and mine at the far east.
- Districts unlock in the owner's order, through the upgrade web.
- Grave tiers per district (owner: "C, a mix"), plus two new grave kinds, **Crypt** and **Mausoleum**, broken open
  with the pick.
- Ghost minecarts carry goods from the outer districts. Graveyard carts run to the portal; forest and mine carts run
  to the production depot.
- The five stations get fixed homes in the production quarter.
- A hybrid layout (owner: "C"):
  - one layout asset is generated from code;
  - the scene build reads it;
  - the owner can drag any marker in the editor, and pinned edits survive rebuilds.
- Each district reads from afar: one landmark, its own dressing, a fence, and a chained gate while locked.

## Non-goals

- Final art for every building. Piece 4 builds the layout, the systems and greybox-plus-kit dressing that follows the
  concepts. Hero models (station buildings, crypt and mausoleum, ghost cart, gate) are listed under Art, below.
- Retuning the pacing sim. It stays off, as since piece 1. Prices here are first cuts on the existing log ladder.
- Removing the leftover WebGL and demo code (a separate follow-up).
- New grave tiers above Mausoleum. The Royal Tomb is scrapped (owner).

## Anti-goals

- A big map that eats the night in walking. If a mid-game night is mostly travel, the layout or the carts are wrong.
- Districts that look alike again.
- Random grave spots. Plots stay fixed and known per unlock (owner, 2026-11-17).
- A map that drops below 60 fps on this PC at the late game.

## The layout

Axes: +X is east, +Z is north, and the yard's centre is the origin. Sizes are first cuts (my call) and live in the
layout asset, so the owner can move them.

```
        N graveyard districts (terraces)        ╲     forest
  ┌─────────────────────────────────────┐ ┌──────┐ ╲  production quarter     mountain
  │ Mausoleums  │  Crypts               │P│ yard │C   (kiln, smelter, sawmill,   + mine
  └─────────────────────────────────────┘ └──────┘ ╱   nail press, coffin bench)
        S graveyard districts (terraces)        ╱     forest
```

- **The start yard:** about 36 m (east-west) by 30 m.
  - It holds 6 Shallow graves on fixed, scattered spots (owner: "very few graves scattered around (maybe just like
    6)"). Nothing in the web adds yard plots; the yard's More Plots and Deeper Records nodes are retired.
  - The portal is set in a stone gate wall on the west edge, and the breakroom crypt's stair is on the east edge.
  - **One dead tree** stands in the yard. It is broken and claimed during the intro and tutorial, and the yard's
    other dead trees are removed (owner).
  - No ready supply of wood is needed to progress. Early wood comes from the grave markers (the crosses), and
    quotas are balanced around that (owner). Real wood comes from the forest district.
- **The row:** a straight lantern-lit processional lane running west from the portal gate, about 140 m long. The
  first half is **Crypts**, the far half **Mausoleums** (owner).
- **The graveyard:** walled districts north and south of the row.
  - Each district is a flat terrace at its own height (0-3 m), linked by stairs and ramps (my call). Flat terraces
    keep the pit stencil, the NavMesh and the plots simple; the terraced look comes from retaining walls and steps.
  - Districts are 25-40 m across, with free outlines rather than grid blocks.
- **The production quarter:** a wedge east of the crypt, framed by dense dead forest, with one road through it.
  Station spots sit along the road, and the **production depot** is near its west end.
- **The forest districts:** clearings in the forest north and south of the production road.
- **The mine:** at the foot of the mountain, at the far east. The adit, the veins and the headframe are on its lower
  terraces; the mountain above is scenery.
- **Overall extent:** about 330 m east-west by 180 m north-south, versus about 90 x 140 m today.

## Districts and the unlock order (owner)

The list order is the unlock order. Names reuse the jam's districts where they fit (my call). Plot counts are the
maximum that each district's nodes open.

| # | District | Kind | Base tier → lift | Plots (open on unlock + per node) | Stage |
|---|---|---|---|---|---|
| 0 | Start Yard | graves | Shallow | 6 fixed | night 1 |
| 1 | Overflow Rows (NW of the yard) | graves | Shallow → Plain | 3, +3 x2 = 9 | first unlock |
| 2 | Potter's Field (SW) | graves | Shallow → Plain | 3, +3 x3 = 12 | early |
| 3 | Deadwood Thicket (forest, N of the road) | wood | — | trees | early |
| 4 | Open Quarry (mine foot) | ore | — | Iron Vein | early |
| 5 | Waiting List (NW, second terrace) | graves | Plain → Family | 3, +3 x3 = 12 | early |
| 6 | Production Yard (west half of the quarter) | stations | — | kiln, sawmill, smelter, depot | mid |
| 7 | Hollow Grove (forest, S of the road) | wood | — | trees, hollow-tree landmark | mid |
| 8 | Old Mine Entrance (mine terraces) | ore | — | Iron + Rich Iron Vein | mid |
| 9 | Chapel Ruin (SW, second terrace) | graves | Plain → Family | 3, +3 x3 = 12 | mid |
| 10 | Ossuary Garden (NW, third terrace) | graves | Plain → Family | 3, +3 x4 = 15 | late |
| 11 | Family Terraces (SW, third terrace) | graves | Family (no lift) | 3, +3 x4 = 15 | late |
| 12 | Workshop Row (east half of the quarter) | stations | — | nail press, coffin bench | late |
| 13 | Crypts (the row, first half) | crypts | Crypt (no lift) | 3, +3 x3 = 12 | late |
| 14 | Mausoleums (the row, far half) | mausoleums | Mausoleum (no lift) | 2, +2 x3 = 8 | last |

- **Production is split in two (my call)** to match "mid: unlocking the production things; later: full
  production".
  - The Production Yard opens the kiln, sawmill and smelter spots.
  - Workshop Row opens the nail press and coffin bench spots.
  - A station is still built by its own Build node (piece 3), and that node now also requires its district's Open
    node (owner: "mid is ... unlocking the production things").
    - The kiln, sawmill and smelter Build nodes require Open Production Yard, so they move from rank 1 to rank 2.
    - The nail press and coffin bench Build nodes require Open Workshop Row.
    - The piece-3 pads in the yard are removed.
    - Order pools follow, because a product is only asked for once its station could be built. Before the Production
      Yard, orders ask only for raw wood and ore.
- **Each district's nodes** (single-buy: every level is its own node):
  - **Open \<district\>**, which breaks the gate's chains and opens the first plots or spots;
  - **\<district\>: More Plots I..n** (graves districts);
  - **\<district\>: Older Dead**, the one tier lift (Shallow and Plain districts only, late);
  - **\<district\>: More Trees / Richer Veins**, one node each for the forest and ore districts (my call: they
    raise the node count, the same shape as More Plots).
- **The web:** a new area, **Land**, replaces the jam's district branch.
  - Its chains run in the unlock order above.
  - Each Open node needs the previous district's Open node, plus the rank the parent spec gives its ring.
  - First cut by stage: first unlock rank 0, early rank 1, mid rank 2, late rank 3-4, last rank 5.
- **Raise Dead is gated (owner):** the Raise Dead root node requires **Open Overflow Rows**, so the 6-grave yard is
  never summoned bare.
- **Tool gates (my call):**
  - Open Deadwood Thicket requires the Hatchet.
  - Open Open Quarry requires the Old Pick.
  - Open Crypts requires the pick upgrade that the parent spec's Tools area names as tier 2.

## Grave kinds

- **The tier ladder:** Shallow → Plain → Family Plot (pits, dug with the shovel), then Crypt → Mausoleum
  (structures, broken with the pick).
- **Crypt and Mausoleum** (owner: "you have to break it open with the pick"):
  - The stone door is a work target hit with the pick, like an ore vein. Its work comes from `GraveTypeDef`, which
    gets a `breakWork` and a `WorkKind.Metal` tool requirement (the pick's kind; there is no `WorkKind.Ore`) (my call: reuse the pick's work path rather than add a
    new verb).
  - At zero, the door shatters with rubble and green light, and the remains and goods spill out at the threshold.
  - A broken crypt counts as dug, and at nightfall its door is whole again, like every grave refills.
  - A Crypt is "single plot": one remains roll plus goods. A Mausoleum is the big version: several remains rolls,
    richer goods, slower to break.
  - Raise Dead may use an untouched crypt or mausoleum, which opens its door with no loot (my call: the same rule as
    a pit grave).
  - Plot footprints: a Crypt about 3 x 4 m, a Mausoleum about 6 x 7 m (first cut).
- **What a district digs (my call):**
  - Before its Older Dead node, a district digs only its base tier. After it, only the lifted tier.
  - There is no nightly roll between the two, so a district's worth is fixed and readable, and the node is a clear
    step up.
  - The global `GraveTier` stat and Deeper Records are retired. `DistrictProgress.Eligible` reads the district's
    tier.
- **Older Dead** lifts a district one step: Shallow → Plain, or Plain → Family. The district's plots are laid out at
  the size of the tier it can reach from the start.
- **Retired:** the Royal Tomb (owner) and the ladder comment "Crypt → Mausoleum → Royal Tomb later".

## Ghost minecarts (owner)

Spectral green carts on iron rails. A cart waits at its stop; you or your minions drop goods in. When it is full, it
glides along its track, tips its load at the end and glides back.

- **Five stops (my call):**
  1. **North graveyard:** a junction west of the yard serving districts 1, 5 and 10.
  2. **South graveyard:** serving 2, 9 and 11.
  3. **The row:** serving 13 and 14.
  4. **The forest:** serving 3 and 7.
  5. **The mine:** serving 4 and 8.
- **Unlocks:** a stop opens with the first district it serves, at no extra cost. Its track is visible from the start,
  greyed while locked (my call: it shows where the map is going).
- **Destinations:**
  - Graveyard and row carts tip into the portal. The load lands on the portal's base, so the portal pays and counts
    it exactly as if carried.
  - Forest and mine carts tip onto the **production depot**: a fenced stockpile pad in the Production Yard. Until the
    Production Yard opens, they run to a temporary drop by the yard's east gate (my call), so early wood and ore
    still reach the portal for orders.
- **Capacity and speed:**
  - Capacity is counted in carry units (`LootDef.slots`), 12 at first.
  - The cart leaves when the next item would not fit or when its stop sits full for 20 s. It travels at 6 m/s.
  - Nodes in a new **Carts** chain (Portal area): Bigger Carts I-III (+6 capacity each) and Faster Carts I-III
    (+2 m/s each), shared by every cart (my call: one chain, not per stop).
- **Clock-off (my call):** carts don't delay the walk down the stairs.
  - When the shift ends, everything still in a graveyard or row cart is paid and counted at once, the way
    `Portal.FlushOffered` settles the portal's base.
  - A forest or mine cart's load is added to the depot.
  - Nothing in a cart is lost at dawn.
- **The depot keeps its stock overnight (my call):** it is a stockpile, like a station's kept stock, not loose loot.
  Before the Production Yard opens, the temporary east-gate drop sits on the portal's side, so its loads are paid like
  the portal's base.
- **Haulers:** a hauler takes its load to the nearest stop that leads where the load is going, if the walk to the
  stop is shorter than the walk to the destination. Otherwise it walks the whole way. The order-first rule
  (`HaulPriority`) is unchanged.
- **The player:** drops into a cart the way they drop onto the portal's base. Tossing or setting loot in the cart's
  bin counts.
- **The depot:** haulers take from it as from loose loot. The order comes first, so a load that fills a short order
  line goes to the portal, and the rest goes to the stations (owner: wood and ore do go to the portal for quotas).

## The layout asset (owner: "the hybrid")

- **`Data/Map/MapLayout.asset`** (`MapLayout : ScriptableObject`, in the spirit of `TreeLayout`) holds every
  district:
  - id, kind, outline (a polygon), floor height;
  - gate position and facing, landmark spot;
  - plot spots (position, yaw, footprint class), resource node spots, station spots;
  - its cart stop, if any.
  It also holds the yard, the portal, the crypt, the row lane, every cart track (a polyline) and the depot pad.
- **The scene build** (`GreyboxSetup`, plus a new `MapBuilder`) writes the layout from code (`MapLayoutDefaults`) and
  then builds the ground, terraces, fences, gates, dressing, forest backdrop and mountain from it.
- **Pinning:** any entry with `pinned` ticked survives a rebuild unchanged.
- **Editing:** a scene-view editor for the asset draws every marker as a handle the owner can drag. Moving one pins
  it.
- **Replaced:** the jam's grid (`MapLayout` the C# table in `GreyboxSetup`, `DistrictBoundary`'s cell walls, the
  30 x 20 footprint). The ground shader's placement limit (`MaxTrackedDistricts` 16) rises to 32.
- **Tests on the layout:**
  - every plot fits its tier's largest footprint inside its outline;
  - no two plots overlap;
  - every plot, resource node, station spot, cart stop and gate can be reached on the NavMesh from the portal once
    its district is open;
  - every track is continuous from its stop to its end;
  - a pinned entry survives a rebuild.

## Gates and fences

- Every district has a fence along its outline and one gate on its route toward the yard.
- **While locked:** the gate wears green necromantic chains and a portal-sigil seal (concept `a1-gate`), and the
  district stays dormant (no graves, nodes or carts), as `DistrictMap` does today.
- **On unlock:** the chains burst in a green flash and the gate swings open.
- **Shared fences:** a fence shared by two open districts gets a passage, as today.

## The breakroom (owner)

The room under the crypt is **the breakroom**, not "the workshop".

- **Player text:** every English line in `en.csv` that says workshop (`hud.prompt.day`, `hud.day.title`,
  `power.why.not_now` and others) changes, and the other languages get the same edit.
- **Workshop Supply** (`upgrade.benchsupply.name`) keeps its name, because it supplies the stations' workshop, not
  the breakroom.
- **Code names** (`CryptWorkshop`, `WorkshopIdle`) stay (my call: a rename buys nothing for the player).
- The crypt above it moves to the yard's east edge. Its inside is unchanged.

## Art

The concept images are the target for each place. Piece 4 builds:
- every district's layout;
- terraces and retaining walls;
- fences and gates;
- the forest backdrop (instanced dead trees) and the mountain (rock kit pieces);
- landmarks from kit pieces;
- greybox-plus-kit versions of the carts, rails, crypts, mausoleums and station sheds.

These hero models go through AssetForge after the layout plays well (my call): the ghost cart, the chained gate, the
Crypt, the Mausoleum, and the station buildings in concept 05/`a2` style.

## Night 0 and the intro (owner)

Night 0, the intro and the tutorial are redone after the map and the core loop are stable.
- Piece 4 does not move their scripted spots.
- Their tests are `[Ignore]`d with "redone after the map and core loop are stable".
- The game only has to start a run on the new map; the intro may be broken in the meantime.

## Saves (owner)

No compatibility work. The owner is the only player with saves and starts fresh. Save fields change as the map
needs, old saves need not load, and no migration or "too old" handling is added beyond what exists.

## Performance

- Windows only, with the 60 fps floor on this PC.
- Locked districts stay dormant.
- The forest backdrop and the mountain are static and GPU-instanced.
- **Sight lines (owner: "silhouettes far, fog near"):**
  - The ground fog stays close (about today's 9-62 m), so the mood and the near-field cost are unchanged.
  - Tall landmarks and the skyline read far beyond it as dark, fogged silhouettes: the mine headframe, the chimneys,
    the bell tower, the hollow tree, the mausoleum domes, the mountain ridge and the forest's crown line.
  - Mechanism (my call): the far clip grows to about 350 m. Ordinary geometry past the fog end is culled by
    per-object cull distances, and only objects flagged as silhouettes draw there.
  - Silhouettes are drawn with height-aware fog, so they fade toward the sky colour but keep their outline.
  - Silhouette meshes are low-detail stand-ins where the full model is heavy.
- `LateGameStressTests` moves to the new map with everything open, and its lock (p99 and max frame) must hold.

## Tests

- **EditMode:** the layout checks above; the unlock order and node chains (`UpgradeContentTests`); Raise Dead needs
  Open Overflow Rows; the cart rules (capacity, departure, the clock-off run, the destination per kind); the hauler
  stop choice; the Crypt and Mausoleum break work and loot rolls; every English "workshop" line reads "breakroom".
- **PlayMode:**
  - a cart fills, runs, tips into the portal and is paid;
  - a forest cart reaches the depot and a hauler takes the wood to the kiln;
  - a crypt breaks with the pick and spills loot;
  - opening a district breaks its gate and its plots appear;
  - the stations stand on their spots and are reachable.
- **Review shots (Explicit):** the whole-map overview from the south, the yard at eye height, a cart stop, the depot,
  the row, compared side by side with concepts 01, 03, 04, 05 and 06.
- **Retired:** the grid-based layout tests (`PlotLayoutTests`' grid, `DistrictPlotTests`' 16 limit,
  `DistrictPassageSceneTests`' cell passages) are replaced by the layout checks.

## Left to the builder

- The exact outlines, heights and positions, inside the layout's first cuts.
- The dressing for each district, within the concept's look.
- The forest density and the mountain's shape.
- The cart's look in greybox: a translucent green box on a rail is enough to play.
- How the depot is drawn.

## Follow-ups (not this change)

- Hero art through AssetForge (above).
- The pacing sim rebuilt on the new map and the prices tuned (the parent spec's follow-up).
- Removing the WebGL, demo and Browser-tier leftovers.
