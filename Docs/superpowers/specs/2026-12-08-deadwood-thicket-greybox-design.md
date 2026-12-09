# Deadwood Thicket greybox (map rework, piece 2)

Owner decisions 2026-12-08. Plan drawing: `Review/map/deadwood_plan.png` (git-ignored; regenerate from this doc).

## Intent

The map is reworked one district at a time, **clockwise from the Potter's Field**. From this piece on each district
starts as a **greybox**: its outline, size, floor, gate, paths, work spots and cart stop are real; buildings and
landmarks are plain palette blocks; there is no dressing, no new art, no Tripo. The owner flies it in the survey
build and signs off the layout; the look comes in a later pass.

Deadwood Thicket is the first forest to unlock (unlock order 3, rank 1, needs the Hatchet). It moves from 75 m down
the east road to the land right of the Potter's Field, so the first forest sits off the yard's north-east corner.

## The target map (owner's sketch, 2026-12-08)

One ring round the yard, clockwise from north, each slot rough (sizes and shapes are settled in each district's own
round): 1 Potter's Field N (done), 3 Deadwood Thicket NE, 7 Hollow Grove, 4 Open Quarry (where the thicket is today),
8 Old Mine Entrance at the east road's end (survey note 9: a much bigger mountain there), 12 Workshop Row, 6
Production Yard SE (south of the road), 2 South Field S, 9 Chapel Ruin, 11 Family Terraces SW, 13 Crypts and 14
Mausoleums W (the lane stays), 10 Ossuary Garden and 5 Waiting List NW. The two far-east shapes go. Only Deadwood
Thicket moves this round; every other district stays where it is until its own round.

## Goals

- Outline about 30 x 52 m, flat at yard level (floor 0), between the Potter's Field's east bank and the Production
  Yard's west diagonal: roughly (5,22) (10,20) (29,20) (36,30) (36,62) (28,72) (10,72) (6,60) (9,42). Its west edge
  follows the Potter's Field's, so the sunken field's bank faces the thicket (no passage: different floors).
- **Gate** on its south edge at (24, 20), opening south onto the spur off the east road (owner's pick B: graves out
  the yard's north fence, work and materials out the east).
- **Trees: 40 spots**, 12 open at unlock and four More Trees nodes of +7 (Potter's Field's pattern; placeholders until
  playtesting). Mostly saplings and medium dead trees, as today's mix; big, tough trees are Hollow Grove's.
- One winding path from the gate to a **hollow tree** at the back (about (22, 65)); trees scattered off the path, kept
  clear of the gate, the stop, the path, the shacks and the hollow tree.
- **Cart stop** just inside the gate (about (17, 25)), its own stop serving only the thicket; the track runs out of the
  gate and down the spur to the east drop, and to the depot once the Production Yard is open (as the forest stop does).
  The old Forest stop on the road stays for Hollow Grove until its round.
- **Greybox blocks**, palette-coloured, no colliders where they would block work: two woodcutters' shacks (about 5 x
  3.5 m) each with a log-stack block, along the path; the hollow tree as a dark violet cylinder about 5 m wide and 12 m
  tall (colliders on shacks and the tree, so the NavMesh walks round them). Each block's name says what it stands in
  for (the survey build's crosshair names it).
- The old thicket land on the road becomes open outer ground (Open Quarry takes it in its round).

## Non-goals and anti-goals

- No dressing, materials, grass, VFX or models; no hollow-oak import (the owner's SM_HollowOak may go here in the look
  pass).
- No other district moves; no upgrade prices or ranks change beyond the thicket's node count.
- Anti-goal: a greybox that looks finished. Blocks stay obviously blocks.

## Approaches (tree layout)

1. **Path and scatter, as the Potter's Field (chosen).** `FieldLayout.Paths` and `Scatter` with a tree-sized footprint:
   proven code, tests already exist, deterministic. Spreads trees evenly rather than in clumps.
2. Clustered scatter (a few seeded clump centres, trees round them): reads more like a wood, but new code for a look
   question the greybox doesn't need to answer.
3. Hand-placed spots: full control, slow to change between survey rounds.

Clumping is a look question for the art pass; approach 1 is enough to judge size and density.

## Left to the builder

- Exact outline vertices within the slot, the tree footprint and gap (trees about 3.5 m apart), the path's width and
  wiggle, the stop's track points; `LayoutChecks` and the existing tests must pass.
- How the More Trees chain is expressed in `CoreLoopContent` (today forests have one More node; this needs four) and
  the Land node count that follows.
- Whether `Nodes()` keeps its spread picker for the other forests and mines (it should, until their rounds).

## Done means

- Tests: the thicket's 40 spots inside its outline and clear of path, gate, stop, shacks and tree; the gate walkable
  from the spur (`MapSceneTests.Player_WalksThroughEveryOpenGate` covers it); every tree reachable from the portal; the
  thicket's cart reaches the drop; Land content counts updated; the rest of EditMode and the map PlayMode tests green.
- A Windows survey build for the owner, and a top-down plus two eye-level shots in `Review/map/`.
