# Upgrade tree revamp: the web — design

Owner's playtest note, 2026-11-23: "Upgrade tree needs revamped. Rework the interconnected webs and the order of the
nodes. Nodes themselves should be some kind of icons or something, more interesting than just circles."
Decided with the owner in conversation the same day. Mockups: `upgrade-tree-mockup-v2-web.png` (the web, approved as the
direction: "so much better") in the session notes folder; generator `tree_web.py` (scratchpad) is the reference algorithm.

## Why

- **Messy and hard to see what to buy next.** Today's tree is spokes from the centre with long lines: four specialist
  minions hang off Intern I and cross the tree, Stoker and the boots cross other branches, and 48 district nodes sit
  far below everything on five long lines from More Plots I.
- **Order is off.** Districts open two steps from the centre, far too early.
- **Nodes are plain circles with words.** They should be icons.

Inspiration, in order: **Can 'Em All** (main), Keep on Mining (strong), Sir, We Have an Orc Problem (weakest).
What we take from Can 'Em All: a square grid, links only between neighbours, one colour per area (node and line),
white icon on a coloured disc, bigger diamonds for big moments, and a web: a node opens when any linked neighbour is
owned, so each area has several ways in.

## Goals

- The tree reads at a glance: no line crosses another or runs across the tree; what you can buy next is next to what
  you own.
- Sensible order: the yard first, districts only once the yard is full.
- Every node is an icon in its area's colour; big moments are diamonds.
- No text on the tree itself: nodes, icons and colours only. Everything else is in the hover popup.
- Still pannable and zoomable; still bought by clicking; the tree's sounds (TreeOpen/TreeClose/Buy/CantAfford/NodeHover)
  stay.

## Non-goals

- **The demo.** Owner: "completely forget about the demo for now, design it how it should be and then after we are
  happy we can figure out where the demo stops." The demo's cap (depth 2, five districts) is decided afterwards.
- New upgrades or new stats. The 192 nodes and their effects stay; only links, layout, order (prerequisites), names on
  screen and some prices change.

## Anti-goals

- A web so dense it looks like a circuit board, or so sparse it is spokes again.
- Lines that cross or long lines across the tree.
- Icons that are muddy at node size (why the full-colour 3D renders used for the resource icons are not reused as-is).
- Any art that isn't CC0 or our own (standing rule; this ruled out game-icons.net, which is CC BY).
- Breaking saves, the onboarding (Your Apprenticeship as the centre) or the ~2 h balance target.

## Constraints (standing rules)

- Every upgrade level is its own single-buy node. `StatId` is append-only (no new stats needed).
- `GreyboxSetup.CreateDefaultContent` rewrites the upgrade assets; content changes go there, not into the assets.
- Balance targets locked by `BalanceTests` (full game at least 2 h, every seed by 4 h, at most 2 nights without a
  purchase, no day after night 3 buys more than 8 nodes). `ProgressionSim` buys through `UpgradeService`, so it follows
  the new rules automatically.
- Your Apprenticeship stays the centre node and the onboarding's lesson.
- Node ids (asset names) stay, so saves keep working.

## Approaches considered (how the layout is made)

1. **A layout generator in C# run by the content build (chosen, my call).** The Python mockup's algorithm ported:
   areas are pie sectors round the centre; each area grows outward from the centre (cheapest first), each family
   clustered round its hub; links are a spanning tree plus about a third of the remaining neighbour pairs (straight
   links favoured, no crossing diagonals). Deterministic, so the same content gives the same tree; a content change
   re-lays it without hand work. A per-node override (fixed cell) lets us hand-fix any spot.
2. A hand-authored grid table (every node's cell and links typed out). Most control, but 192 nodes by hand and every
   content change is manual; mockup v1 showed how much fiddling that is.
3. Export the Python mockup's result as JSON and import it. Fast once, but two sources of truth and no way to re-lay.

## The design

### Rules: links and hard requirements

- `UpgradeDef` gains **`links`**: web links to neighbouring nodes, undirected (stored once, read both ways).
  `prerequisites` keep their meaning as **hard requirements** (all needed).
- A node is **open** when every hard requirement is owned **and** at least one linked node is owned. Your
  Apprenticeship (owned from the end of Night 0) opens the six area roots. Applied in `UpgradeService.Check`, so the
  shop, the sim, the tips and every test see the same rule.
- **Visibility** (`UpgradeTree.StateOf`): open → Affordable / TooExpensive; a linked node owned but a hard requirement
  missing → Locked (the popup says what it needs); a linked node visible but not owned → "?"; else hidden.
- **Hard requirements** (the only ones):
  - Minion boosts need their minion: Brisk/Keen Interns → Skeleton Intern I; Brisk/Keen Diggers → Skeleton Digger I;
    Brisk Zombies, Strong Backs → Zombie Hauler I; Brisk/Keen Loggers → Skeleton Logger I; Brisk/Keen Miners →
    Skeleton Miner I.
  - Long and Firm Grasp → Necromancer's Grasp.
  - Tool tiers in order (each changes the tool in hand): Garden Spade → Wooden Shovel → Iron Shovel; Hatchet →
    Woodsman's Axe → Iron Axe; Old Pick → Iron Pick → Steel Pick. Sharper Shovel → Iron Shovel; Keener Edge → Iron Axe;
    Tempered Pick → Steel Pick.
  - **Districts open once the yard is full:** every "Open X" needs More Plots II and Deeper Records I. Deadwood
    Thicket also needs the Hatchet; the Open Quarry also needs the Old Pick. Hollow Grove → Deadwood Thicket, Lantern
    Orchard → Hollow Grove; Old Mine → Open Quarry, Collapsed Vault → Old Mine. A grave district's Plots I-IV and Older
    Dead need it open.
  - Skeleton Logger I needs Deadwood Thicket open; Skeleton Miner I needs the Open Quarry open.
  - The smelter's nodes need Build the Smelter; Build the Smelter needs the Open Quarry open.
- **Order changes from today** (all owner-seen in the mockups): districts after the yard is full (today: off More
  Plots I); Logger and Miner move from the minion area to the Wilds, after their first forest/mine; the smelter after the
  first mine (today: after Old Pick); Overtime Pay sits in Night (today: off Zombie Hauler I, no longer required);
  Stoker needs only Build the Smelter (today: Bellows I and Zombie Hauler I).
- Within a family, nodes can be bought in any order the web allows. Their effects add up the same either way
  (Add/PercentAdd are linear, Multiply compounds the same in any order), so nothing breaks; tool tiers are the
  exception and keep their hard order.

### Areas, colours and layout

Six areas, clockwise from north, sector size by node count:

| Area | Colour | Holds |
|---|---|---|
| Minions | purple | Interns, Digger, Zombie Hauler and their boosts (35) |
| Night | blue | Slow Dawn, the Ledger, Overtime Pay, Second Wind, Steady Breath (16) |
| Portal | green | Bone Appetit, Portal Pull, Portal Hunger, the Grasp, Long/Firm Grasp (22) |
| Graveyard | brown | More Plots, Deeper Records, the seven grave districts and their plots (46) |
| The Wilds | moss | the three forests, three mines, Logger, Miner, the smelter (39) |
| Tools | steel | digging tools, Sharper Shovel, Bigger Sack, Boots, axes, picks and their sharpening (33) |

- Square grid, one cell per node. Links only to one of the eight neighbours; a root's link to the centre may be two
  cells. No crossing diagonals.
- The Wilds starts at ring 3 next to the Hatchet (between Tools and the Graveyard), linked to it, so no line runs to
  it from the centre.
- The generator lives in plain C# (testable) and writes `treePosition` and `links` during `CreateDefaultContent`.
- Line colour = the area's colour; a line is lit once either end is owned.

### Node look

- **Disc in the area colour with a white silhouette icon** and, where it applies, a **small corner badge** for the
  kind of upgrade. **Diamonds** for big moments: Your Apprenticeship stays the gold seal; the new minions (Intern,
  Digger, Zombie Hauler, Logger, Miner), the Grasp, the Ledger, each tool tier, each district's Open node, Build the
  Smelter.
- **States:** hidden; "?" (dark disc, grey "?"); locked (dark grey disc, dimmed icon, small padlock badge); too
  expensive (dark disc, area-colour ring, icon at half brightness); affordable (area-colour ring, bright icon, a slow
  glow pulse); owned (full area-colour disc, white icon, gold rim). Exact values are the builder's call, checked in
  screenshots.
- **No text on the tree.** The header (title, purse, help line, Gary's greeting) stays.

### Icons: our own models, badges in code

- **Silhouettes rendered from our own models** (CC0 KayKit / Asset Forge / the owner's), flat white on transparent,
  by an editor tool like `ResourceIcons` (`Graveyard Shift/Art/Render Tree Icons`, also run by the scene build), into
  `Art/Textures/UI/TreeIcons/`, collected in a `TreeIconSet` asset the tree reads.
- **Badges and the few abstract glyphs drawn in code** (Painter2D): chevrons = speed (Brisk, Boots), spark = swing speed
  (Keen, Sharper, Keener, Tempered, Bellows), "+" = more (Plots, Strong Backs, Bigger Sack, Second Crucible, Overtime
  Pay), "%" = a multiplier (Bone Appetit), a ring = reach (Pull, Long Grasp), a clock = time (Slow Dawn, Overtime Pay).
  Glyphs for what has no model: a moon (Slow Dawn), wind (Second Wind / Steady Breath), a boot (Boots), a sack (Bigger
  Sack).
- First mapping (builder may swap models that read badly at node size):

| Node / family | Icon | Badge |
|---|---|---|
| Skeleton Intern | PF_Intern | + |
| Brisk / Keen Interns | PF_Intern | speed / spark |
| Skeleton Digger | PF_SkeletonMinion with the shovel | + |
| Brisk / Keen Diggers | same | speed / spark |
| Zombie Hauler | PF_Zombie | + |
| Brisk Zombies / Strong Backs | PF_Zombie | speed / + |
| Skeleton Logger / Miner (+ boosts) | skeleton with the axe / pick | + / speed / spark |
| Bone Appetit | PF_Loot_Skull | % |
| Portal Pull / Hunger | PF_PortalSwirl | ring / speed |
| Necromancer's Grasp, Long / Firm | PF_PortalLogo (the eye) | — / ring / speed |
| Slow Dawn | moon glyph | clock |
| Night Watchman's Ledger | PF_Lantern | — |
| Overtime Pay | PF_Goods_Coin_Stack | clock |
| Second Wind / Steady Breath | wind glyph | + / speed |
| Garden Spade / Wooden / Iron Shovel | PF_Tool_Garden_Spade / PF_Shovel | — |
| Sharper Shovel | PF_Shovel | spark |
| Bigger Sack / Boots | sack / boot glyph | + / speed |
| Hatchet, axes, Keener Edge | PF_Goods_Axe | — / spark |
| Old Pick, picks, Tempered Pick | PF_Tool_Pickaxe | — / spark |
| More Plots / Plots I-IV | PF_Gravestone | + |
| Deeper Records / Older Dead | PF_Coffin | — |
| Open (grave district) | PF_GraveMarker_A | — |
| Open (forest) | PF_Tree_Dead_Large | — |
| Open (mine) | PF_Node_IronVein | — |
| Build the Smelter, Banked Coals, Second Crucible, Bellows, Stoker | PF_Smelter / PF_IronIngot | — / + / spark / + |

### The hover popup (all the text)

Name without the roman numeral ("Bone Appetit"), "2 of 7 owned" for a family, the description (with the effect),
the cost with its resource icon (and what you hold if you can't afford it), and what it still needs ("Needs Skeleton
Digger", "Needs the yard full: More Plots II and Deeper Records I"). "?" nodes keep their mystery line; owned says
"Owned". Your Apprenticeship's popup is unchanged.

### Pacing

Owner, approving this design (2026-11-23): "prices can move for sure but dont get too hung up on the 2 hour thing,
feel and balance are way more important than time." So: re-tune prices in `CreateDefaultContent` for feel (something
to buy most days, no dead stretches, the web opening up steadily, districts landing once the yard is full); use
`ProgressionSim` and the flow checks (at most 2 nights without a purchase, no day after night 3 buys more than 8) as the
guide. If the 2 h floor then fails by a little, loosen that one assertion rather than bending the feel to hit it, and
say so to the owner.

## Tests

- `UpgradeTreeTests` (new or extended): the open rule (any link + all hard), "?"/hidden visibility, links read both
  ways, the centre opens the roots.
- Layout tests: no two nodes on a cell, every link between neighbours (roots to the centre within two cells), no
  crossing diagonals, every node reachable by buying greedily from the centre, every area connected.
- `UpgradeNodeTests` (no multi-buy nodes) stays; `BalanceTests`, `OnboardingSceneTests`, `ApprenticeshipTests`,
  `ProgressionTests`, `StaminaTests`, `SmelterBranchTests` updated to the new prerequisites and kept green.
- **Demo tests** (`BalanceTests.Demo_SellsASliceOfTheTree`, the demo checks in `StaminaTests` and `SmelterBranchTests`):
  marked `[Ignore("demo slice re-decided after the tree revamp")]` until the owner picks where the demo stops. (Owner
  set the demo aside; deciding it is the follow-up.)
- Shots: the tree at a fresh run, mid-game and everything owned, 1280x720 and 2560x1440, plus a close-up of the node
  states and badges, into `Review/tree_web/`, sent to the owner.

## Left to the builder

- Exact colours, sizes (node about 60-64 px, cell about 90 units), glow and badge drawing.
- Which model/angle reads best per icon; swapping a model for a glyph where a silhouette is unclear.
- The generator's tuning (link density, sector weights) as long as the layout tests pass and it looks like mockup v2.
- The start view (zoom and pan) so the opening tree fills the screen.

## Follow-ups (not this change)

- Where the browser demo stops on the new tree (owner decides after this lands).
- CLAUDE.md's upgrade-tree section rewritten for the web.
