# Critic pass: the portal crypt and the districts (2026-11-23)

Independent art-direction pass. Images: `Review/crypt9/` (crypt, night game lighting) and `Review/districts_crit/` (district kit preview scene). Code read: `Editor/CryptFacade.cs`, `Editor/DistrictKit.cs`, `Editor/Atmosphere.cs` (WallStains).

## Scores

**Portal crypt: 6/10.** The portal itself is the best thing on screen. The crypt around it still reads as a wall with a pediment glued on top, and the building behind it hardly shows.

**Districts overall: 5/10** (preview scene). They read better in the night game (`crypt9/8_districts.png`, about 6/10 there), because the ground map, grass, fences and fog carry a lot.

| District | Score | One line |
|---|---|---|
| Overflow Rows | 5 | Neat rows, but half the footprint is bare lawn and the props hug the corners. |
| The Potter's Field | 4 | The puddles read as black holes in the path. It is the emptiest district, and the clay pots are too small to read. |
| The Waiting List | 5.5 | The best joke (desk, coffin queue, "take a number"), told with props too small to see from the path. |
| Chapel Ruin | 6 | A real landmark, but it is pushed into the far corner and is too low to carry over a fence. |
| Mausoleum Lane | 7 | The strongest silhouettes on the map, but they are five copies of one crypt in a row. |
| The Ossuary Garden | 7 | The best composition: arches on every path, a centrepiece and skull walls. The skulls are the loot skull, though. |
| Family Crypt Terraces | 6 | The terrace walls give structure, but the "hill" is flat and the obelisks stand alone in empty corners. |
| Deadwood Thicket | 4.5 | A forest of about 20 sticks: no undergrowth, no canopy, no edge. |
| The Hollow Grove | 6 | The hollow stump and the fairy ring are charming. The rest is as sparse as the Thicket. |
| The Lantern Orchard | 5.5 | A good idea, but the lanterns are pin-pricks and the posts read as bare poles. |
| The Old Mine | 6.5 | The adit, rails and cart make a clear landmark. The east half is just two boxes. |
| The Open Quarry | 5 | Nothing has been quarried: the outcrops are box piles on flat ground. |
| The Collapsed Vault | 5 | The hex floor looks new and clean. Nothing has collapsed. |

## What works

- **The portal** (`1_stairtop`, `4_portal`): the painted swirl, the stone ring and the eye keystone make a clear focal point with the right necro-green. The rune dais, kerb and skull posts frame it well.
- **The stair-top composition** (`1_stairtop`): the lantern avenue leads the eye straight to the portal. The warm lantern pools against the cool night and the moon off-axis all work.
- **The palette holds:** purple/slate stone, necro-green accents and warm lantern glow, with nothing off-palette in the crypt shots.
- **The districts in the game** (`8_districts`): the dark fences, the grass and the ground map make the land over the fence look like part of the world.
- **Story props:** the Waiting List's admissions desk and coffin queue, the Hollow Grove's eyes in the stump, the Old Mine's rails and tipped cart, and the Ossuary's skull centrepiece. These are the right kind of joke for this game.

## Problems

### Crypt

1. **It still reads as a wall** (`1_stairtop`, `2_yard_eye`). From the first view each night, the facade (#3B3953), the flanking north wall and the towers are all one value and one plane. The only depth cue is the gable. The 7 m hall and the roof behind it never show from the yard: the roof rises 2.8 m over a 9 m run (`GableRise + 0.2` in `Body`), so it sits entirely behind the front gable.
2. **No skyline** (`1_stairtop`, `7c_crypt_roof`). The top edge is a flat triangle and two square towers with small skull candles. Nothing breaks the sky the way a mausoleum's cupola, spire or bell-cote would.
3. **The columns fight the portal** (`4_portal`, `2_yard_eye`). `FitHeight` scales `PF_Dungeon_Pillar` uniformly to about 8.8 m, so the columns come out about 2 m thick, pale grey and the brightest stone on screen. They read as the portal's own jambs and pull the eye off the ring.
4. **The crest is the loot skull** (`1_stairtop`, `4_portal`, `7c`). `CrestSkull` is `PF_Loot_Skull` at 1.5 m, white bone: the same object the player picks up all night. It reads as "a giant loot item on the roof", not carving. The back crest, the tower skull candles and the Ossuary's skull walls repeat it.
5. **The faces are dead flat** (`4_portal`, `7c`). The north wall has mortar courses, stains and moss (WallCourses/WallStains). The facade, towers and hall have none, so the newest building looks like the greybox.
6. **The portal throws no light** (`4_portal`). The green core is the brightest thing in the yard, but the columns, jambs and lintel right next to it stay flat blue-grey. Nothing says the glow reaches them.
7. **The opening has no depth** (`4_portal`). `OpeningShadow` sits 0.05 m behind the face, so the ring stands against flat stone and nothing reads as a void behind it.
8. **The roof is a black slab** (`7e_crypt_full`, `7d_crypt_back`). `M_Toon_CryptRoof` #2B2A3A with no tiles, rim, eaves line or ridge detail reads as a hole in the image from any high angle.
9. **The back and sides are unbuilt** (`7d_crypt_back`, `7e`). A near-black box with one door: no buttresses, no windows, no grime. The Waiting List side is the view a player gets once that district is open.
10. **A stray green plane** (`7d_crypt_back`): a huge translucent green rectangle rises from the crypt into the sky when seen from the north. It looks like a transparent stain or glow quad seen from behind or edge-on: `WallStains` is a Particles/Unlit transparent quad with no culling set, and the green banner streaks are another candidate. Whatever it is, it shows from the Waiting List.
11. **The towers are thin cards** (`7c`, `7e`). At 1.8 m deep they read as cut-outs from the side. The shallow facade plus a narrower set-back hall makes a visible step.
12. **No base** (`1_stairtop`, `4_portal`). The facade meets the lawn without a step, a moss line or any clutter except the small column candles. A monument this size wants a stylobate.

### Districts

13. **Lighting in the preview is off** (every `_34`/`_eye` shot, `district_overview`). The preview has no ground map, no `DistrictGrass`/litter, exp² fog instead of the game's linear 9-62 m, no sky and no post volume. Ground reads as flat teal or near-black, and the mine and forest ground is almost black (`OldMineEntrance_34`, `DeadwoodThicket_34`). Judge density with care: `8_districts` shows the game hides a lot. Still, nothing in it changes the problems below.
14. **Half of every grave district is empty** (`OverflowRows_34`, `PottersField_34`, `ChapelRuin_34`, `WaitingList_34`, `FamilyTerraces_34`). The 15 plots fill about half the two-cell footprint, and the "dressing cell" puts its props in the outer columns (|x| > 12), so the cell centres are bare lawn. The `_eye` shots show a wide empty foreground every time.
15. **One layout everywhere** (`district_overview`). All 13 districts are a "+" (or "++") of straight strips with hard rectangular edges. From the overview they are hard to tell apart except by props.
16. **No tall silhouette per district** (`8_districts`, `PottersField_eye`, `OverflowRows_eye`). Apart from Mausoleum Lane, Family Terraces and the Chapel walls, nothing stands taller than about 2 m. Seen over the fence from the yard, the locked land is a flat row of headstones.
17. **Forests are sparse sticks** (`DeadwoodThicket_34/_eye`, `HollowGrove_34`). Nine node trees (straight poles), about 12 orange dressing trees, two logs and a few bushes on 600 m². No edge mass, no undergrowth, no ground clutter in the preview. It reads as an orchard of dead posts, not a thicket.
18. **The Lantern Orchard's lanterns are too small** (`LanternOrchard_34/_eye`). A 0.07 m glow cube in a 0.6 m lantern at 2 m up reads as dots. The bare 0.18 m posts look like fence stakes.
19. **The mines are box piles** (`OpenQuarry_34/_eye`, `OldMineEntrance_eye`). The outcrops are tilted cubes in 2-3 values, readable but with no strata, ledges, cut faces or dug pit. The ore nodes and the outcrops share a scale and value, so the nodes stand out only by their glints.
20. **The Collapsed Vault isn't collapsed** (`CollapsedVault_34/_eye`). Five pristine lavender hex tiles laid flat and level are the brightest surface in the district, and they read as a new patio. The broken walls are plain boxes.
21. **The Potter's Field puddles look like holes** (`PottersField_34/_eye`). `mPuddle` #1F2438 cylinders on the mud path, with no rim or highlight, read as pits, which is confusing in a game about holes.
22. **Mausoleum Lane repeats one crypt** (`MausoleumLane_34`). Five identical `PF_Crypt`s in a row. The roofs show orange-rust in the preview: in the game (`8_districts`) they are slate, so the preview may be missing the `CryptRoof` patch. Worth checking.
23. **The terrace "hill" is flat** (`FamilyTerraces_eye`). The terrace walls step nothing up, and both mausoleums sit on the same level as the lane.
24. **Lantern posts read as black sticks** at range (`ChapelRuin_eye`, `WaitingList_eye`), the same note as the yard before critic pass 12. The districts use `PF_Post_Lantern` without the `LanternPosts` palette copy.

## Fix list (most visual payoff first)

1. **A cupola on the crypt's ridge (M)**, `CryptFacade.Body`. A bell-cote/lantern centred on the ridge, about 2.5 m behind the front gable so it rises above the gable from the stair top:
   - a 2.4 x 2.4 x 2.2 m box (body #3B3953) on a 3.0 x 0.3 x 3.0 m cap course (#5C5A76);
   - four 0.35 x 1.3 m slit windows, one per face, in a Toon material with glow #6CFF8A (emission x1.4);
   - a pyramid cap from the existing `Gable` diamond trick (two crossed diamonds, rise 2.4 m, roof material);
   - a 0.6 m finial (a small `PF_Dungeon_Pillar` or the stone skull from fix 4).
   Top at about y 18. It gives the yard a skyline and says "building" from the first frame; the green slits tie it to the portal. No light; one static batch.
2. **Green spill from the portal onto its frame (S)**, `CryptFacade.Build`:
   - `GlowDecal` quads (the stairwell's additive material, a green copy #5CFF7A, alpha 0.14-0.2): one 3 x 7 m on each column's inner face, angled toward the ring;
   - one 7 x 2 m under the lintel;
   - a 9 x 9 m soft disc on the facade behind the ring at alpha 0.1.
   The single biggest "lit" cue for about 5 quads. It makes the portal light its frame without a realtime light.
3. **Give the opening depth (S).** Move `OpeningShadow` back to `face + 0.45` and add two reveal boxes (0.45 deep, recess #1E1D27) on the opening's sides and top, so a dark void frames the ring. The swirl then pops against black, not stone.
4. **A stone skull, not the loot skull (S).** Add `Atmosphere.PaletteVariant("StoneSkull")` that maps the bone cells to #6A6788 (light) / #4C4A68 (shadow), and use it for:
   - `CrestSkull` and `BackCrestSkull`;
   - the Ossuary `SkullWall` and centrepiece (`DistrictKit.SkullWall`, `OssuaryGarden`).
   Give the crest a green emissive in its eye sockets (one small Toon glow cube #6CFF8A in each socket) so it reads as carved and enchanted. Bone-white skulls then mean loot again.
5. **Slimmer, darker columns (S).** After `FitHeight` in `Column`, scale localScale x and z by 0.65 and swap the pillar's renderers to `M_Toon_CryptTrim` (#4C4A68) with `cap` (#5C5A76) only on the top block. The ring becomes the brightest stone again.
6. **Separate the facade from the wall, then texture it (M).**
   - Lift the facade body to #46435F and the trim to #5A5780 (keep the north wall where it is), so the crypt steps forward one value.
   - Run a `WallCourses`-style combined mortar mesh (0.6 m courses, 1.1 m blocks, darker blocks about 14%) over FacadeLeft/Right/Top and the towers.
   - Call `CryptGrime` over the facade and towers too (eave streaks under the cornice and tower caps).
   - Add a 0.6 m moss strip at the foot (the north wall's moss material).
   Two combined meshes plus decals.
7. **A readable roof from above (M)**, `CryptFacade.Body`.
   - Rise 4.0 m instead of 2.8 so it shows over the gable from the dais.
   - Roof colour #35334C with the Crypt palette's cool rim.
   - Tile courses: 0.08 x 0.06 strips every 0.55 m down each slope, one combined mesh, colour #2A2840.
   - A 0.35 m eave overhang.
   - Iron cresting along the ridge: 0.06 x 0.5 m spikes every 0.8 m, combined.
   - A finial at each gable end.
8. **Build the sides and back (M)**, `CryptFacade.Body`.
   - Three stepped buttresses per side (0.9 x 8 x 1.2 m, a 0.9 x 2 x 1.6 m foot).
   - Two lancet windows per side (0.7 x 2.6 m recess #1E1D27 with a green-glow glass pane inset 0.05 m).
   - Mortar and grime as in fix 6.
   - Two `PF_Skull_Candle` at the back door plus a faint green `GlowDecal` on the back step.
   - Deepen the towers to 2.6 m (`Depth + 1.6`) so they stop reading as cards.
9. **Find and fix the stray green plane (S)** (`7d_crypt_back`). Check `WallStains` (Particles/Unlit, transparent, no `_Cull` set), the banner moss streaks and any glow-decal quad above y 9. Set `_Cull` to Back on the stain material, or hide the quads behind the wall (they sit on the front face at `face - 0.03`, so back-face culling is enough). Free.
10. **Fill the empty half of every grave district with a set piece (L)**, in `OverflowRows`, `PottersField`, `WaitingList`, `ChapelRuin`, `FamilyTerraces`. `Reserve` the unused quarter centres explicitly (so `DistrictPlots` can never pick them, and check `DistrictPlotTests` still fits 15), then build one cluster in each quarter's middle, not its outer column:
    - **Overflow Rows:** an open trench line, three `Mound`s in a row, planks across (`Block` 0.3 x 0.05 x 2.4 m, `mWood`), the shovel, a stack of 6 `PF_GraveMarker_A/B` and a `PF_Post_Lantern`.
    - **Potter's Field:** a `PF_Tree_Dead_Large_Decorated` at scale 1.6 over a heap of 8-10 pots (`Pot`, sizes 0.5-0.9, two tipped) and a tipped `PF_Coffin`.
    - **Waiting List:** extend the coffin queue into a 10-coffin S-curve with `PF_Goods_Grave_Sign` "now serving" posts.
    - **Chapel Ruin:** the bell-tower stump from fix 11 plus `PF_Bench` pews.
    - **Family Terraces:** raise the north band 0.6 m with a `Block` platform (#555270 top) under the two mausoleums, with 3 steps, so the "hill" is real.
    Payoff: no more empty foreground in any `_eye` view.
11. **One tall silhouette per district, near the yard edge (M).** Each `DistrictKit` build function gets one piece of 4 m or more:
    - **Chapel Ruin:** a broken bell tower, a 2.4 x 6.5 x 2.4 m `mStone` box with a jagged top (3 tilted 0.6 m cubes) and a `PF_Lantern` hung inside with `mLanternGlow`.
    - **Overflow Rows:** a leaning 4.5 m wooden "PLOTS AVAILABLE" signpost (`mWood` box plus `PF_Goods_Grave_Sign` at scale 3).
    - **Potter's Field:** the decorated tree from fix 10.
    - **Waiting List:** a 4 m ticket-number pole with a hanging lantern.
    - **Mines:** a timber headframe (4 `TimberFrame` posts to 5 m plus a wheel from a flattened `mWoodDark` cylinder 1.6 m across).
    - **Forests:** one huge `PF_Dressing_ForestTree` at scale 2.4.
    Seen from the yard, the locked land then has landmarks that sell the purchase.
12. **Forest mass (M)**, `DeadwoodThicket`, `HollowGrove`, `LanternOrchard`.
    - Make the outer edge 2-deep: a second ring of `DarkTree` at |x| 13.6 / |z| 8.6 (inside the 1.5 m border, clear of the gates), scale 1.5-2.0.
    - Add a `PF_Tree_Pine_Orange_*`/`Yellow_*` cluster of 3 in two opposite corners (dressing only, never `Node_*` models).
    - Add 6-8 `Bush` per district along the trunks' feet, 3 `Stump`s of "felled" trees and 2 more `Log`s.
    - Lantern Orchard: bulb cube 0.07 to 0.16; a warm `GlowDecal` pool (#FFB45A, alpha 0.12, 1.6 m) under each lantern string (24 quads, combine them); `LinePost` swapped for dark-wood posts with a 0.6 m crossbar at the top.
13. **Quarry and vault shapes (M)**, `OpenQuarry`, `CollapsedVault`.
    - **Quarry:** two stepped ledges at each outcrop (flat `Block`s 0.5 / 1.0 m high, cut-stone #7A7488 tops, `mRockDark` sides) so faces look worked, plus a wooden hoist (two 3 m `mWood` posts, a beam, a hanging `PF_Goods_Bucket_Metal`).
    - **Vault:** tilt two floor tiles 5-8 degrees and sink them 0.12 m. Tint the tiles #4A4760 (a palette tint copy). Put 3 `Rocks` heaps of `mStone` on the tiles' edges, off the path centreline. Replace two plain wall boxes with a `PF_Arch_Gate` tilted 12 degrees and half-buried (y -0.6), and a fallen `PF_Crypt` roof piece if it separates.
14. **Mausoleum Lane variety (S)**, `MausoleumLane`/`Mausoleum`:
    - scales 1.0 / 1.15 / 1.3 alternating, yaw jitter of +/-3 degrees;
    - an iron plot fence (`PF_Fence` x 4 plus pillars) round one crypt, on the dressing side, not on plots;
    - a `PF_Dungeon_Banner_Green` on one crypt's front and two `PF_Pumpkin_*_Jackolantern` on another's step;
    - verify the `CryptRoof` slate patch is applied to the prefab (the preview shows rust roofs).
15. **Small read fixes (S):**
    - Puddles get a 0.04 m lighter rim ring (#3B4766) and the material the yard's ground-map water uses (#2A3450, rim 0.12, power 4), so they read as water, not holes.
    - The districts' `PF_Post_Lantern` use the yard's lifted `M_Toon_Palette_Post` (`LanternPosts`) so posts aren't black sticks.
    - Render the kit preview with `Atmosphere.Apply`'s fog, ground map and `DistrictGrass`, so the next critic pass judges what the player sees.

## Re-check (crypt11, districts_crit3)

### Scores

**Portal crypt: 7/10** (was 6). **Districts overall: 5.5/10 in the preview** (was 5), about 6.5 as they would look in the night game.

| District | Score | Was | What changed |
|---|---|---|---|
| Overflow Rows | 5.5 | 5 | The signpost gives a skyline. The near cell is still empty lawn (`OverflowRows_34`, `_eye`). |
| The Potter's Field | 5.5 | 4 | The pot heap under the tree with a lantern is a real focal point. The puddles have rims now but still read as dark holes at eye level (`PottersField_eye`). |
| The Waiting List | 6 | 5.5 | The coffin queue reads from range. The near-left quarter is still bare. |
| Chapel Ruin | 6.5 | 6 | The bell tower is the best new silhouette, but it is still in the far corner. The south cell is empty. |
| Mausoleum Lane | 7 | 7 | The variety helps a little. The roofs are still rust-orange in the preview. |
| The Ossuary Garden | 7.5 | 7 | The stone skulls stop it reading as a loot pile. |
| Family Crypt Terraces | 6.5 | 6 | The plinths and steps lift the crypts. The south band and the lone obelisks are unchanged. The roofs are still orange. |
| Deadwood Thicket | 5.5 | 4.5 | The edge clumps make a real treeline (`DeadwoodThicket_34`). The middle is still bare poles on black. |
| The Hollow Grove | 6.5 | 6 | Edge mass helps the stump and fairy ring. |
| The Lantern Orchard | 6 | 5.5 | The bigger bulbs read as strings of lights from range. Up close the posts are still bare stakes. |
| The Old Mine | 7 | 6.5 | The headframe gives a landmark. |
| The Open Quarry | 5.5 | 5 | The headframe helps. The ledge steps hardly read, and the node count dropped from 8 to 7. |
| The Collapsed Vault | 6 | 5 | The arch and the tilted, tinted tiles help. The floor still reads as one slab. |

### What improved

- **The crypt is now a building.** From the high views (`7e_crypt_full`) the tiled roof, cresting, finials, cupola, buttresses and deeper towers all read as a mausoleum.
- **The portal is the focus again** (`1_stairtop`, `4_portal`, `2_yard_eye`). The slimmer trim-stone columns and the facade's mortar courses make the ring the brightest stone, and the facade stops looking like greybox.
- **The stone crest skull reads as carving**, not loot.
- **Districts have landmarks.** The bell tower, headframes, signpost and Potter's tree all give the land over the fence something to point at. The forests now have edges.

### Agree on the green plane

I agree it is most likely the locked-district boundary curtain. In `7d_crypt_back` the camera stands in the locked Waiting List, and the vertical stripes line up with the fence line. That is fine as long as it is never visible from inside open land.

### Still weak

- **The cupola is invisible from the first view.** At the stair top (`1_stairtop`) only its tip shows, clipped at the frame edge. Its green slits don't read even from above (`7c`, `7e`): no glow is visible.
- **The back and sides are still near-black** (`7d_crypt_back`). The lancets, buttresses and back candles barely register. Grime and moss are still to do.
- **The glow washes are too faint.** The columns beside the ring hardly turn green (`4_portal`), and the opening void still reads as lit stone, not black.
- **The grave districts' second cell is still empty** in the preview (Overflow Rows, Chapel Ruin, the Family Terraces south band). The set pieces landed in the dressing cell's edge strip again.
- **Rust roofs** on the district mausoleums in the preview (Mausoleum Lane, Family Terraces).
- **The quarry ledges don't read**, and the vault floor still reads as one slab.

### Next 5 fixes (ranked)

1. **Make the cupola show from the stair top (S).** Raise its drum about 1.5 m so the windows clear the gable apex (about y 13.5) inside the stair-top frame. Make the slits 0.5 x 1.8 m with emission about x3, so they bloom past the 0.8 threshold. Also try the cupola 1 m further forward on the ridge.
2. **Strengthen the portal's glow (S).** Double the alpha of the column and lintel glow washes (to about 0.3). Darken the opening's reveals to #15141C so the ring sits in a real void.
3. **Light the back and sides (S-M).** Lift the hall's back and side faces one value (#3E3B58). Add the mortar courses and the deferred grime and moss strip. Brighten the lancet glass (emission x2) and add a green glow decal at each lancet sill. Scale the back skull candles up 1.6x.
4. **Fill the empty plot-district cells (M).** First check where the 15 runtime plots actually land in Overflow Rows, Chapel Ruin and Family Terraces, using `DistrictPlots`, not the preview's 3 m grid. Whichever cell is truly free should get its set piece in the centre of a quarter, not its edge strip. While there, fix the rust mausoleum roofs: check the `CryptRoof` slate patch on the `PF_Crypt` prefab.
5. **Mines read as worked ground (M).** In the quarry, paint a darker sunken floor (ground map or a thin decal, #2A2733) inside the outcrops instead of blocks, so ore room returns to 8. Put cut-stone tops on the existing ledge only. In the vault, add 3 small rubble heaps and dark crack strips (0.05 m `mVoid` slivers) across the tiles, off the walking line.

Performance notes: everything above is static boxes, nested KayKit prefabs and additive quads. Combine the new strip and course meshes as `WallCourses` does. No lights, no particles. The crypt adds roughly 6-8 draw calls after batching; each district adds about 10-25 static props.

## Re-check 2 (crypt17, districts_crit9)

### Scores

**Portal crypt: 7.5/10** (was 7). **Districts overall: 6/10 in the preview** (was 5.5), about 7 in the night game.

| District | Score | Was | Note |
|---|---|---|---|
| Overflow Rows | 6.5 | 5.5 | The coffin pallet reads. The trench is a flat black slot (`OverflowRows_34`). |
| The Potter's Field | 5.5 | 5.5 | Unchanged. Its south quarters are still empty and its ground still near-black. |
| The Waiting List | 6 | 6 | Unchanged. The east cell's south quarter is bare lawn. |
| Chapel Ruin | 7 | 6.5 | The lych-gate is the best new piece. |
| Mausoleum Lane | 7.5 | 7 | The slate roofs fix the rust. |
| The Ossuary Garden | 7.5 | 7.5 | Unchanged. |
| Family Crypt Terraces | 7 | 6.5 | Slate roofs and real south pieces, but the pergola reads as a bare scaffold. |
| Deadwood Thicket | 5.5 | 5.5 | Not changed. It looks good in the game (`11_passage_east`). |
| The Hollow Grove | 6.5 | 6.5 | Not changed. |
| The Lantern Orchard | 6 | 6 | Not changed. |
| The Old Mine | 7 | 7 | Not changed. |
| The Open Quarry | 5.5 | 5.5 | Still boulders on flat black ground (`OpenQuarry_34`). |
| The Collapsed Vault | 6.5 | 6 | The cracks read from above. At eye level the floor is still one clean slab and the rubble is chips. |

### What improved

- **The cupola works from every high or side view** (`7c_crypt_roof`, `7e_crypt_full`, `7d_crypt_back`). The green slits glow, and it is the skyline mark I asked for.
- **The back is now a building** (`7d`). It is a value lighter, the plinth moss line reads, the candles are visible, and the grime shows under the eaves.
- **The portal void.** A dark green-black band now separates the swirl from the stone ring (`4_portal`), so the ring sits in an opening.
- **The south quarters have content.** The lych-gate, the coffin pallet, the Terraces' planter and pergola, and the slate roofs everywhere are all improvements.

### Still weak / new problems

- **The first view has hardly changed.** A pixel diff of `1_stairtop` against crypt11 changes under 1% of the frame, almost all of it below 20/255. The gable apex sits at about y 55 of 900, so **nothing above the gable can ever be in this frame**. The cupola can't fix the stair-top skyline, however tall it is.
- **The grime is invisible from the front** (`1_stairtop`, `4_portal`, `2_yard_eye`: no streaks on the facade or the towers). On the back (`7d`, x 640-1000, y 280-480) the drips are hard-edged near-black rectangles that read as slots or missing faces, not stains.
- **The west hall side is still a black slab** (`7d`, left third).
- **The Overflow trench** is a black rectangle with mounds beside it. It reads as a void, the same problem the puddles had.
- **The same prop repeats.** A dead tree with a hanging lantern and skull is the Potter's centrepiece, the Chapel SE piece and the Terraces planter (`ChapelRuin_34`, `FamilyTerraces_34`, `PottersField_34`).
- **The `_eye` foregrounds are still empty lawn** (`OverflowRows_eye`, `ChapelRuin_eye`, `FamilyTerraces_eye`). The pieces sit in the quarter centres, outside a camera on the centre path. That is acceptable, since players enter by the edge passages, but the path edges themselves are bare.

### Next 5 fixes (ranked)

1. **A skyline where the frame has room (S).** Stop growing the cupola. On each tower cap (the frame shows them at y 75-215), add a stone brazier: a 0.9 x 0.5 x 0.9 m bowl (#5C5A76) on a 0.5 m stem, holding a 0.45 m flame of 3 tilted cubes (Toon glow #6CFF8A, emission x3). Add a `GlowDecal` 2 x 3 m (#5CFF7A, alpha 0.18) down the tower's front face. That gives two green points flanking the gable in the first frame. No light.
2. **Rework the grime (S).**
   - Back and sides: replace the opaque drips with a tapered alpha texture (full at the top, 0 at the bottom), colour #23222F at alpha 0.35-0.5, width 0.25-0.6 m, length 1.5-4 m, starting under the cornice.
   - Front: add 6-8 streaks under the pediment cornice and 2 under each tower cap at alpha 0.3, kept clear of the ring's glow washes.
   - West hall side: lift it to #3E3B58 like the back.
3. **Make the trench earth, not a void (S).** Replace the black quad with a 0.5 m-deep box trough: walls #4A3324, floor #2E2219, the yard's `_ShadowFloor` 1.0 pit materials. Add 3 planks across (`Block` 0.3 x 0.05 x 1.6 m, `mWood`), a spoil heap along one side (2 `Mound`s), and the shovel stuck upright in it.
4. **Fill Potter's Field and the Waiting List east cell (M).** Use the same `Reserve` check, so 15 plots stay.
   - **Potter's Field, south quarter centre:** a kiln, a 2.2 m dome from 3 stacked cylinders (2.0 / 1.5 / 0.8 m wide, #6B4A3A), with an arched mouth glowing #FF9A2E (the smelter's hot palette) and a 2 m `GlowDecal` in front. Beside it, a 3-shelf rack (`mWood`) of 9 `Pot`s.
   - **Waiting List east quarter:** a "now serving" pole 4 m high (`mWood` 0.2 m post), with `PF_Goods_Grave_Sign` at scale 2.5 and a hanging lantern. Add 2 `PF_Bench` rows facing it, with 3 upright `PF_Coffin`s "seated" on them.
5. **Break the repeated tree, finish the pergola (S).**
   - **Chapel SE:** swap the lantern tree for a fallen bell: a flattened, flared cylinder 1.4 m across, #7A6A48 with a #5C5A76 rim, tipped 70 degrees and sunk 0.3 m among the leaning stones, plus a broken 2 m beam (`mWoodDark`) across it.
   - **Terraces pergola:** add 6 roof slats (0.12 x 0.08 x 2.6 m, `mWood`) and 4 ivy strips (#3E5A3A, 0.3 x 1.2 m quads) hanging off the beams.

Performance: all of this is static boxes, cylinders and additive quads. No lights, no particles, about 10 draw calls in total after batching.

## Re-check 3 (crypt18, districts_crit10)

### Scores

**Portal crypt: 7.5/10** (was 7.5). **Districts overall: 6.5/10 in the preview** (was 6), about 7 in the night game (was 7).

| District | Score | Was | Note |
|---|---|---|---|
| Overflow Rows | 7 | 6.5 | The trench reads as earth and planks now, no longer a void (`8_districts`, right foreground). |
| The Potter's Field | 6 | 5.5 | The kiln is a good joke, but it sits in the far corner. Its glow is a tiny orange smear (`PottersField_34`) and it doesn't show in `_eye`. |
| The Waiting List | 6.5 | 6 | The coffins seated on benches read well in `7d`. In the preview the group is small, in the far NE corner, and the SE quarter is still bare. |
| Chapel Ruin | 7 | 7 | The "bell" reads as an upright barrel or drum (`ChapelRuin_34`). |
| Mausoleum Lane | 7.5 | 7.5 | Not changed. |
| The Ossuary Garden | 7.5 | 7.5 | Not changed. |
| Family Crypt Terraces | 7 | 7 | The pergola slats help. The ivy doesn't show (`FamilyTerraces_34`). |
| Forests and mines | as before | | Not changed. The quarry is still the weakest at 5.5. |

### What improved

- **The braziers work from above** (`7e_crypt_full`, `7c_crypt_roof`). The green crystal flames on the tower caps echo the cupola slits and give the roofline four green points.
- **The back stains no longer read as slots** (`7d`). A crop comparison shows the hard black bars are gone.
- **The trench** is a believable dig site. The planks and the upright shovel give it the right story.
- **The coffin waiting room** is the funniest set piece so far (`7d` foreground).

### Still weak / regressions

- **The first view is still essentially unchanged.** A diff of `1_stairtop` against crypt17 touches 0.5% of the frame. At that size, each brazier is about 20 x 10 px of dull teal on the cap edge (x 545 and 1050, y 50). It reads as a moss tuft, not a flame: it stays under the 0.8 bloom threshold and its colour looks nearer #2E9A6A than #6CFF8A. The 2 x 3 m tower wash doesn't show at all.
- **The front grime is still invisible** (`1_stairtop`, `4_portal`). #23222F at alpha 0.3 over #46435F stone is a 6-8 level shift, below what reads at night.
- **The back is plain again** (`7d`). The new stains are too faint to see. That is acceptable, but the back now carries only the lancets and the moss line.
- **The new pieces landed in far corners again.** The kiln and the now-serving group sit at the outer corners of their quarters, so neither shows from the centre path or the `_eye` cameras.
- **The Potter's puddles still read as manholes** (`PottersField_eye`): a near-black ellipse with a pale even rim.
- **The Chapel bell** has no bell silhouette: no flare, no crown, and the mouth points away.

### Next 5 fixes (ranked)

1. **Make the braziers read from the stair top (S).**
   - Make the flame 0.8 m tall from 5 cubes (0.22-0.35 m), core #A8FFB4 and outer #6CFF8A, with emission x5 so it clears the 0.8 bloom threshold.
   - Add a camera-facing additive quad behind it, 1.0 x 1.4 m (#5CFF7A, alpha 0.35).
   - Move the tower wash to the cap's front face only: 1.6 x 1.2 m at alpha 0.3, just under the bowl.
   - Target: a bloom blob of about 40 px at 1600 wide in `1_stairtop`.
2. **Move the kiln and the now-serving group toward the path (S).** Put each at about 4 m from the centre path's edge, not at the quarter's outer corner, if `Reserve` allows (check `DistrictPlotTests`). Turn the kiln mouth to face the path and double its glow pool to 3.5 m (#FF7A2A, alpha 0.2). Add a second "now serving" lantern at the path edge.
3. **Give the bell a bell shape (S).**
   - Build it from a cone frustum (1.4 m mouth to 0.8 m crown, 1.2 m tall) with a 0.12 m flared lip ring and a crown loop (two 0.3 m boxes as an arch).
   - Lay it fully on its side, mouth toward the path, the mouth's inside #1E1D27.
   - Lift the bronze to #8A7A50 and add two verdigris streak quads (#4E7A62, alpha 0.6).
4. **Replace the front stains with a shadow line (S).** Remove the front grime quads. Add an opaque 0.35 m band (#2E2C40) directly under the pediment cornice and under each tower cap's overhang. A crisp contact shadow reads at night where faint streaks can't, and it costs one combined mesh.
5. **Puddles, not manholes (S).** In `PottersField`, drop the even rim ring.
   - Build each puddle from 3 overlapping flattened discs (0.6-1.1 m, random squash 0.6-1.0), tinted #2A3450.
   - Add one thin highlight quad per puddle (#7A8BB8, alpha 0.35, 0.08 x 0.5 m) on the moon side.
   - Fill the dressing cell's empty south quarter with a second pot heap or a potter's wheel (a 0.9 m `mWood` disc on a 0.6 m stand) beside a 4-pot drying board.

Performance: unchanged class, static meshes and additive quads only, under 10 extra draw calls.

## Re-check 4 (crypt19, districts_crit11)

### Scores

**Portal crypt: 8/10** (was 7.5). **Districts overall: 6.5/10 in the preview** (was 6.5), about 7 in the night game (was 7).

| District | Score | Was | Note |
|---|---|---|---|
| The Potter's Field | 6.5 | 6 | The puddles read as water. The wheel and drying board fill the south quarter (`PottersField_34`, `_eye`). |
| Chapel Ruin | 7.5 | 7 | The bell reads as a bell from above, ribbed and bronze (`ChapelRuin_34`). |
| The Waiting List | 6.5 | 6.5 | The group sits nearer the crossing, but the east cell's south quarter is still bare (`WaitingList_34`). |
| Others | as before | | Not changed. |

### What improved

- **The first view finally changed** (`1_stairtop`). Each tower head now carries a soft green glow, and the 0.35 m band under the cornice gives the entablature a crisp shadow line. The facade reads as layered stone, not one plane. This is the first fix since the columns that moved the stair-top frame.
- **The braziers give a four-point green roofline from above** (`7e_crypt_full`): cupola slits plus the two flames.
- **The Potter's puddles** are irregular blobs, no longer manhole rings (`PottersField_eye`).

### Still weak

- **The brazier flames don't glow.** In a 2x crop of `1_stairtop` (x 520-560 and 1040-1080, y 20-45), the flame cubes are flat dull teal (about #2E9A6A) with no bloom. What reads as "glow" is the cap-face wash about 1.2 m below them, so flame and glow look like two separate things. The emission x5 isn't reaching the screen.
- **The halo quads float** (`7e`, about (880, 375) and (1050, 270)). Seen from above they hang beside the towers as faint green smudges.
- **The Potter's puddle glint** (`PottersField_eye`, x 280-380) reads as a stray stick lying in the water.
- **The Waiting List** east cell's south quarter is the last bare quarter in a grave district.

### Remaining fixes (worth doing)

1. **Make the flame actually emit (S).** Check the flame material:
   - Does `_EmissionMap` survive on disk? (See the known `Texture2D.whiteTexture` serialisation bug in `YardDressing.LootMaterial`.)
   - Is `_EmissionColor` HDR and above 1? Use (0.6, 1.6, 0.8) x 3.
   Then move the halo so it is centred on the flame, not on the cap face, and make it face the camera (or two crossed quads) so it never floats edge-on in high views. Pass test: in `1_stairtop` each flame blooms to a blob of about 30-40 px.
2. **Fix the puddle glint (S).** Make it 0.03 x 0.35 m at #6A7BA8, additive alpha 0.25 instead of opaque, or drop it. The puddles read fine without it.
3. **Optional: the last bare quarter (M)** in the Waiting List's east cell, south. A "please take a number" ticket dispenser: a 1.2 m `mStone` pedestal with a red-brown #7A3A2E box and a hanging paper strip (#D8D0B8 quad). Add a queue rope of 4 posts with a sagging line (`mWoodDark` 0.06 m). Use the same `Reserve` check.

After fix 1, I'd call the crypt done for the jam. Further crypt gains would come from a new model, not more decals.
