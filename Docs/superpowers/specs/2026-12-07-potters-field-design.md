# The Potter's Field: the first district, rebuilt (map rework, piece 1)

Date: 2026-12-07. Owner-approved direction; branch `claude/map-followup-fe1488`.
Sources: the owner's first survey (`Builds/Windows_Survey/Surveys/2026-12-07_18-16-38/notes.md`, notes 6 and 7), concept
`Docs/concepts/map-rework/06-potters-field.png` (in the main checkout, not this branch; copy it into this branch's
`Docs/concepts/map-rework/` with this work), and the conversation of 2026-12-07.

## Intent

The map is reworked **one piece at a time**: the owner flies the survey build, leaves notes, we design one piece, build
it, and hand back a fresh survey build. This is the first piece: the first district a player opens, north of the start
yard, becomes **the Potter's Field**: a sunken, muddy paupers' burial ground with graves in loose clumps between winding
mud paths and one enormous gnarled tree at the back (concept 06).

Why: two reasons, both the owner's. **Look**: a graveyard should be packed with graves, not a few plots on an empty
slab. **Play**: today a player with the powers (Raise Dead crews, spectral tools) clears the map in short order and the
rest of the night is empty; districts need **20-40 graves each** so there is work right through the night even with the
powers maxed. This district sets the pattern every later grave district copies: how 20-40 graves are laid out, opened and
drawn at 60 fps.

## Goals

1. The district north of the yard is the Potter's Field: id `PottersField` in all code, data, keys and tests.
2. Its land runs from the yard's north fence (z 15) north to about z 72, about 43 x 57 m (today's Overflow Rows ends at
   z ~45).
3. Its floor is **sunken about 1 m** below the yard (floorY -1), with low stone banks round its edge and a ramp down from
   the gate.
4. **40 grave spots**, shallow graves (wooden markers) that the district's one-tier upgrade lifts to plain graves.
   Every spot is spaced for the **plain** footprint, so the field works at either tier.
5. Graves sit in **grass patches between winding mud paths** (approach 1 below), not in rows.
6. Dressing per concept 06: puddles, clay urns, candles; the landmark tree on a small rise at the back (owner: about
   (-17, 66)), lanterns hanging from its branches, glowing mushrooms at its roots.
7. The owner gets a survey build to fly it.

## Non-goals

- **Upgrade and pacing tuning.** The owner will redo the upgrades after the map. Only make the existing Land nodes
  (Open / Plots / Older Dead) work with 40 plots; prices and node counts are placeholders.
- **Saves.** The owner does not care about saves right now: rename freely, no migration.
- **Any other piece.** The portal tomb, the breakroom crypt's east side, the mountain and mine, the south district
  (note 8's gate move) and every other district wait for their own rounds. The only change outside this field is the
  rename of today's south district (below) and whatever the field's new edges force on its neighbours.
- Final art for the small dressing: mushrooms and urns may be stand-ins built from owned assets (below). The **tree** gets
  a hero model: the owner has Tripo available for it (2026-12-07), made through AssetForge with the owner approving its
  style sheet; the stand-in carries the field until then.

## Anti-goals

- Graves that read as a grid or as evenly sprinkled dots. The concept's look is clumps with mud running between.
- A field the haulers, carts or the player get stuck in. 40 graves dug at once must stay walkable.
- Dropping under the 60 fps floor (the late-game lock, `LateGameStress_EverythingUnlocked`).

## Decisions

### Names (owner: "name it properly in the code")
- Today's `OverflowRows` (north of the yard, first unlock) becomes **`PottersField`**: layout id, `DistrictDef` asset,
  `Upgrade_Open<id>` / `<id>Plots` / `<id>OlderDead` node ids, Loc keys (`district.<id>.name` and the node keys), cart
  stop membership, tests, CLAUDE.md.
- Today's `PottersField` (south of the yard, behind the crypt) becomes the working id **`SouthField`**, display name
  "South Field", until its own round names it properly. Its land, plots and gate are otherwise unchanged in this piece.
- Do the rename as one mechanical step (both ids, in a safe order so the two never collide), before any other change,
  with the suite green after it.

### Land
- Outline: the yard's north edge (z 15, x about -38 .. 3, as today) north to about z 72. The west side keeps the shared
  edge with the Waiting List from z 28 to 42 (its gate at (-38, 1.5, 35) still opens into this field) and runs on north
  past the Waiting List's corner; the north and east sides are free to shape (nothing else is there today). Keep the
  outline a simple polygon that `LayoutChecks` accepts.
- Floor: **floorY -1.0** (sunken). `MapBuilder` today only builds terraces and ramps for floorY > 0; this piece adds the
  sunken case:
  - **banks**: stone retaining faces from the floor up to the surrounding ground on every outline edge (like
    `TerraceSides`, mirrored), and where a raised neighbour (the Waiting List, floor 1.5) meets it the neighbour's
    terrace side must reach down to -1;
  - **ramp**: from the gate (at yard level, y 0) down into the field, inside the outline (a raised district's ramp runs
    outside, down from the gate; this one runs inside, down from the gate), wide enough for the cart track, haulers and
    the player;
  - the fence stays at the yard level along the bank top, and the gate stays where it is today at (-9, 0, 15).
- Every ground material and renderer is marked with `GroundCutout.MarkGround` (pits must show through the floor).
- Graves' pits go 0.65-0.9 m below the floor (to about -1.9); nothing under this field is in the way (the breakroom is
  under the yard).

### Paths and patches (approach 1)
- 2-4 winding mud paths, generated deterministically: from the ramp foot, one to the tree's rise at the back, and
  branches to the field's far corners, about 2-2.5 m wide. Painted into the ground map as path (as the district path
  strips are today), not separate meshes.
- The grass between the paths is the grave patches. Grave spots: a deterministic blue-noise (Poisson-disc style)
  scatter inside the patches, each spot clear of every path, puddle, the tree's rise, the ramp and the cart track, at the
  **plain** footprint's spacing (`Footprints.Of(Footprint.Plain)`, 2.8 x 4.0 m, plus a gap so a minion can stand beside
  each grave), yaw roughly facing the nearest path with a few degrees of hashed jitter.
- The spots are written into the layout asset like every district's (`PlotSpot`s), so the owner can drag one in the
  layout editor and pin it.
- Opening order: nearest the gate first (the generator spawns the first `OpenPlots`).

### Graves and counts
- `DistrictDef`: `baseGrave` Shallow, `liftedGrave` Plain, `footprint` Plain, 40 plots.
- Placeholder counts until the upgrade redo: Open opens **12**; the Plots chain adds the other 28 (for example 4 nodes
  of +7). Older Dead lifts the field one tier (Shallow to Plain), as every district's does (owner: each district's graves
  can be upgraded exactly one tier).

### Dressing (concept 06; within the lighting budget: no new realtime lights)
- Puddles: 5-8 dark water pools on the paths and patch edges (the existing puddle look).
- Clay urns and candles scattered by graves (owned: KayKit Halloween Bits, the dungeon candles `PF_Candle*`; check
  `BrokenHopeVault/Asset Catalog` before adding anything new). Candles glow through emission only.
- The landmark tree on a rise (about 1.5 m mound, stone-edged) at about (-17, 66): a stand-in built from an owned bare
  tree (`PF_Dressing_ForestTree`, KayKit Forest) at large scale, 3-4 hanging lanterns from its branches (the gates'
  KayKit hanging lantern with a warm `GlowDecal` wash), emissive glowing mushrooms at its roots. Put its crown on the
  `Silhouette` layer so it reads from the yard as the field's landmark. It is never a `Breakable`.
- Low stone banks per concept; a few steps down at the corners are optional dressing.
- Static scenery goes through `StaticMerge.Optimize` (as `DistrictKit.BuildDistrict` does) and small pieces onto the
  `SmallProps` layer.

### Carts
- The `NorthGraves` stop and its track (today through the field to the portal) keep working: the stop sits in the field
  near the ramp foot, the track climbs the ramp and runs out through the gate. It still serves the Waiting List and the
  Ossuary Garden.

## Tests (each must exist and pass)
- Layout: the field has 40 plots; none overlaps another at the plain footprint, none touches a path, puddle, the rise,
  the ramp or the track; all inside the outline (`MapLayoutTests` / `LayoutChecks`).
- Build: the field's slab is at -1, banks close every edge, the ramp joins the gate to the floor
  (`MapSceneBuildTests`); ground marked (`GraveDigTests.SceneGroundRenderers_AreMarkedGround` covers the new slab and
  banks).
- Play: with the field open and all 40 plots, every grave has NavMesh within reach joined to the portal
  (`EveryGraveAndNodeIsReachableFromThePortal` / `MapSceneTests`); the player walks in through the gate and down the
  ramp (`Player_WalksThroughEveryOpenGate`); a cart from the stop reaches the portal (`CartSceneTests`).
- Content: `DistrictContentTests` / `DistrictProgressTests` / `LandWebTests` updated for the rename and the counts.
- Perf: the late-game lock passes with the field full (40 graves) (`LateGameStress_EverythingUnlocked`; quiet machine,
  High priority, `UNITY_MCP_DISABLE_BATCH=1`).
- Shots: a review shot from the gate and one from above (`MapShotTests`), beside concept 06.

## Approaches considered (owner picked 1)
1. **Patches between generated mud paths** (picked): matches concept 06's clumps; the paths double as walking and
   hauling lines through a crowded field. Cost: path and patch shapes need tuning to read natural.
2. Even scatter with paths drawn through the gaps afterwards: simpler, but reads as random dots and the paths look
   left over.
3. Hand-placed coordinates: full control, but slow and rigid to change between survey rounds.

## Builder notes (from the builder check, 2026-12-07)
- `MapBuilder.OuterGround` lays one slab at about y -0.13 over the land north of the yard (`OuterNorth`): cut it round
  the field's outline, or it covers the sunken floor.
- The Waiting List's gate ramp now drops 2.5 m (1.5 to -1) and reaches about 7 m into the field at today's slope: keep
  the grave scatter clear of it and include it in the reach test.
- The `NorthTrack` points get y values so the track follows the ramp (`GhostCart.Pose` uses them), and the scatter's
  `NearATrack` check reads the track, so set the new track before the scatter runs.
- Rename through a temporary id (OverflowRows to a temp id, PottersField to SouthField, the temp id to PottersField):
  the unlock order, the Land table in `CoreLoopContent`, the `DistrictContent` rows, the cart stops' `serves` lists and
  the Raise Dead and cart gates (`opens["OverflowRows"]`) all name districts by id.

## Left to the builder
Exact outline vertices, path curves, scatter parameters and seed, dressing density, ramp width and slope (walkable by
the CharacterController and the NavMesh agent), bank height details where neighbours differ, the Plots chain's node
count, and how the stand-in tree is assembled. Each choice goes in the implementation report.

## Afterwards
A Windows survey build (`ReleaseBuilds.BuildWindowsSurvey`) for the owner's next round, and the review shots.
