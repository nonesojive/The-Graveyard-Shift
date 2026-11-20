# The Smelter: ore → ingot → Metal

2026-11-19. Owner-approved shape (conversation); details marked *(call)* are the designer's calls, open to the owner's correction.

## Intent

The mine districts drop Iron Ore that pays a flat 1 Metal at the portal, a placeholder "until the smelting path exists". This adds that path: a **smelter in the yard** that turns ore into **Iron Ingots** worth more Metal, fed by hand and later by minions. It gives the mines a reason to exist, gives Wood a second use (fuel), and adds one more physical hauling decision to the game's "carry everything" loop (mine → smelter → portal) rather than a number change in the tree.

## Goals

- A physical smelter in the yard that takes loot **set down on its hearth**, the same way the portal takes loot set on its base (toss with E, or a minion sets it down). No menu, no button.
- Ore + fuel in, ingots out, on a timer, with visible feedback (glow, smoke) while it works.
- A short upgrade branch that starts the smelter **inefficient** and makes it better: build it, keep its contents overnight, faster, a second crucible, minions that feed it.
- Raw ore keeps working: carried straight to the portal it still pays 1 Metal.
- In both releases; the browser demo gets the first nodes (the Open Quarry, a mine, is a demo district).

## Non-goals

- Other ores, alloys, or smelting goods (rusty shovels etc.).
- A final art model. This pass builds the furnace from simple shapes in the yard's toon palette; an AssetForge model comes in the art pass and needs the owner's yes for paid calls.
- Teaching `ProgressionSim` about ore or the smelter (it already ignores trees, ore, loggers and miners).

## Anti-goals (a failure even if it works)

- Raw ore becoming worthless, so early mining feels wasted.
- A press-E-to-insert interaction; the set-it-down feel is the point.
- Touching or regressing the portal (it works and was just polished).
- The smelter looking greybox next to the polished yard: it must read as part of the scene in the review shots.

## Rules (owner's unless marked)

**Input.** Loose loot resting on the hearth (within its radius) is captured, like `Portal.CaptureFromBase`:
- **Iron Ore** joins the ore queue.
- **Fuel**: *(call)* any loot whose yields are only Wood counts as fuel, **1 Wood = 1 smelt**. A Dead Branch (2 Wood) smelts two ores, a Splintered Cross (1 Wood) one. (The owner agreed "one branch smelts two ores"; this generalises it.)
- Anything else set on the hearth is not taken; it stays where it lies.
- *(call)* The hearth holds at most **8 ore** and **8 fuel charges**; beyond that, loot stays on the ground.

**Smelting.** Each crucible smelts one ore at a time, using one fuel charge, taking `SmeltSeconds / SmeltSpeed` seconds (*(call)* base 6 s). Ore without fuel waits; fuel without ore waits. One crucible to start; Second Crucible adds one.

**Output.** A finished ore pops out as an **Iron Ingot** (`Loot_IronIngot`: Goods, 1 slot, **3 Metal**) as loose loot at the smelter's output side, outside the hearth so it isn't re-captured. You (or a hauler) carry it to the portal.

**Night phases** (owner):
- **Running**: the hearth accepts loot and smelts.
- **Overtime** (timer out, graves sinking): the hearth **takes nothing new**; what is already inside keeps smelting, and those ingots can still be hauled to the portal.
- **Clock-off** (down the stairs, `NightController.EndNight`): whatever is still in the smelter (queued ore, fuel, a smelt in progress) is **lost**, unless **Banked Coals** is owned, in which case it all waits for the next night. Ingots lying on the ground are lost like any loose loot.

**Values** (placeholders until the balance pass): raw ore 1 Metal at the portal; ingot 3 Metal. Two ores + one branch: 2 Metal + 2 Wood raw, 6 Metal smelted.

## Upgrades

Each level is its own node (owner's rule), built with `GreyboxSetup.Chain`/`Requires`/`Place`. New `StatId`s are appended after `PullStrength = 57` (append-only).

| Node | Needs | Cost *(call)* | Effect |
|---|---|---|---|
| Build the Smelter | Pickaxe I (Old Pick) | Wood | The smelter appears in the yard (`SmelterBuilt`). |
| Banked Coals | Build the Smelter | Wood | Contents wait overnight (`SmelterKeep`). |
| Bellows I, II | Build the Smelter → Bellows I | Metal | +35% smelt speed each (`SmeltSpeed`). |
| Second Crucible | Bellows I | Metal | +1 crucible (`SmelterCrucibles`, base 1). |
| Stoker | Bellows I **and** Zombie Hauler I | Power | Carriers feed the smelter (`SmelterStoker`). Hangs off Bellows I so it stays out of the demo. |

- Placement *(call)*: in the Tools sector, beside the pick chain, with its own `UpgradeBranch` if the tree colours by branch (builder's choice).
- The demo cap (depth ≤ 4 from the seal, demo districts only) decides what the demo sells. Intended: Build the Smelter (depth 3), Banked Coals and Bellows I (4) in the demo; the rest full game. Whatever the depth function says is right; a test pins the intended set.
- Prices are placeholders; Build the Smelter should be affordable around the time the Open Quarry opens.

## Minions

- **Before Stoker:** unchanged; carriers (interns and zombies) take ore to the portal as raw Metal.
- **With Stoker and the smelter built:** carriers deliver **ore to the smelter** (while the hearth has room), and **wood to the smelter only while its fuel is short of its ore** (otherwise wood goes to the portal as Wood). A carrier with smelter-bound items stops at the smelter first, then the portal with the rest. Ingots are ordinary loose loot, so carriers already pick them up and take them to the portal.
- Routing is plain C# beside `MinionJobs` with EditMode tests; `MinionBrain` gains a "move to smelter" leg.
- In overtime the hearth takes nothing, so carriers route everything to the portal.

## Feel and look

- **Placement (owner, after the builder check):** the yard's fixed plot grid leaves no free spot, so a **smelter pad** (a low stone foundation, the "build site") is reserved near the portal **from night 1**, on the route from the mine side, clear of the portal's clear radius and the lantern avenue. It takes about 2–4 of the starting yard's 30 plot cells, **fixed from the start**: the plot grid skips the pad's cells always, built or not, so grave spots never change when the smelter is bought (the "grave spots fixed per unlock" rule). The starting yard cap (`startYardPlotCap`, 30) drops to what the grid now yields; `BalanceTests` must still hit its targets (the planned balance-pass cut to ~12 yard graves would free the space anyway). Exact cells: builder, checked in a scene test.
- The smelter is a stone furnace with an iron door/chimney, toon-shaded with the yard's palette and outline. The pad shows from night 1 as an empty build site; the furnace is hidden until Build the Smelter is bought, then summoned onto the pad with the existing green summon effect (`GraveSummon`).
- **Working**: the mouth glows (emissive palette copy, bloom catches it), smoke puffs from the chimney, a small ember burst as each ingot pops out. **Idle**: cold, dark mouth. No new realtime lights (the scene keeps its two).
- The hearth is marked on the ground so you can see where to set things (like the portal's rune circle, smaller and warm-coloured).
- Looking at it, the HUD says what's inside and what it needs: e.g. "Smelter: 3 ore, fuel for 1" / "Needs fuel" / "Banked for tomorrow".
- Mining sparks, strokes and the rest are unchanged.

## Structure (agreed: option 1)

- **`SmelterCore`** (plain C#, no MonoBehaviour, EditMode tests): queue, fuel, crucibles, timers, capacity, phase rules, night-end keep/lose. Fed by stats; returns "ingots finished this tick".
- **`Smelter`** MonoBehaviour (thin): captures loose loot on its hearth (its own capture, mirroring the portal's; the portal is not refactored), feeds `SmelterCore`, spawns ingots, drives glow/smoke/HUD text.
- **`NightController.EndNight`** calls the smelter's night-end (keep or clear) next to `Portal.FlushOffered`.
- Content (the ingot `LootDef`, upgrade nodes, stats' base values) goes in `GreyboxSetup.CreateDefaultContent` / `DistrictKit`, which rewrite those assets; the smelter object is built by the scene builder (Build Greybox Scene).

## Tests and checks

- `SmelterCore` tests: fuel math (1 Wood = 1 smelt), waiting with no fuel/ore, two crucibles in parallel, speed scaling, caps, overtime takes nothing but keeps smelting, clock-off loses everything without Banked Coals and keeps it with.
- Routing tests: before/after Stoker, fuel only when short, overtime → portal.
- Demo-cap test: the intended demo smelter nodes are in, the rest out.
- Existing EditMode tests stay green; in particular `BalanceTests` (the sim must not spend early Wood on smelter nodes and miss the More Plots target; exclude smelter nodes from the sim's shopping if needed).
- Plot layout test: the pad's cells are never plots, at any plot count, and the yard's plot list is the same before and after the smelter is built.
- A review pass (shots) showing the smelter idle and working in the yard; the late-game stress test still passes with the smelter running.

## Left to the builder

Exact prices and timings, the smelter's spot and shape, node positions in the tree, the HUD wording, how the hearth marker is drawn, whether Stoker routing lives in `MinionJobs` or a sibling class, and the furnace's VFX details, all within the rules above.
