# The core loop rebuilt: Power, quotas, promotions and the powers web — design

Decided with the owner in conversation, 2026-12-04. Follows the necro powers spike (`Docs/spike/necro-powers-spike.md`,
merged to `main` at e35e404c) and replaces the economy and the upgrade content of the jam game. The web's look and
machinery (spec `2026-11-23-upgrade-tree-web-design.md`) stay.

## Why

The jam game is "on rails": you buy a crew that rises every night and does the work, and three currencies buy three
kinds of upgrade. The retail game (Steam and itch.io, Windows, 9 languages) is rebuilt round **choice and agency,
"active instead of on rails"**: every night you decide how to spend a limited pool of mana. A few minions or mass
digging; only haulers one night, only diggers the next. Several big casts a night are fine.

This is a new core loop, not a re-skin. Do not measure it against the jam content or try to keep the jam's nodes,
prices or pacing (owner: "you trying to compare and fit into what we have already isn't going to work").

## The work is four pieces, in this order

1. **This design:** the web, Power as the only currency, shift orders (quotas) and promotions. It also lists every
   power and station node, so pieces 2 and 3 slot in without reshaping the web.
2. **The powers made real.** The spike's code is throwaway (it reads the keyboard, keeps numbers in statics, uses
   reflection). Mana, Raise Dead, the Grasp and the three spectral tools are rebuilt on the stat sheet, reading the
   stats this design adds. Its own spec.
3. **The crafting stations.** The production chain below, one station at a time. Its own spec (owner: the chain may
   grow).
4. **The map**, redesigned round the powers and the web (summoning uses graves up, so the yard must be bigger). Its
   own spec. **Districts and the yard's land nodes (More Plots, Deeper Records, Older Dead) are left out of the web
   until then**, with no stopgap (owner: nobody plays it before the map revamp). While building, the dev keys (F4/F5)
   open districts so orders, the axe and the pick have something to work on.

Pieces 1 and 2 land on one branch (`core-loop`, from `main`) and merge together (my call): power nodes that change
nothing would be a broken build to play.

## Goals

- **Power is the only currency.** Every node costs Power.
- **Materials are things, not money.** Wood, Metal, ore, planks, charcoal, ingots, nails and coffins go to production
  and to shift orders. None buys a node.
- **Quotas gate tiers, they don't replace the open web.** A player who ignores orders and grinds Power can upgrade up
  to a point, then spends a few nights meeting orders to be promoted to the next tier.
- **The powers are the spine of the web**, with a chain for every lever the owner named.
- **The web keeps its look and rules:** a square grid, icons, area colours, single-buy nodes, a node opens when every
  hard requirement is owned and any linked neighbour is owned, Your Apprenticeship at the centre.
- **The layout can be hand-crafted later.** Positions and links live apart from the node list so a hand-placement tool
  can be added without reworking anything.

## Non-goals

- Districts and map nodes (piece 4).
- How the stations work (piece 3); this design only reserves their nodes.
- How each power behaves on screen (piece 2); this design names the levers and their stats.
- Pacing targets and the progression sim. The old ~5 h target is gone; the owner's guide is **20-30 hours, not
  outliving its welcome**, found by playing. `ProgressionSim` and `BalanceTests` are rebuilt later (owner: "work for
  later").
- The browser demo's cap (still undecided) (dropped 2026-12-06: the jam is over; full Windows game on Steam and itch, no browser demo).
- The hand-placement tool itself (a follow-up once the node list settles).

## Anti-goals

- A web where one branch is the "real" one and quotas are optional forever: promotions must gate every area.
- Promotions that feel like a wall with nothing to do: when a ring is bought out, the order and the marks needed are
  always shown.
- Materials as money: they never pay Power one by one, only through a met order's bonus.
- Hand edits to the layout lost on a content rebuild.

## The economy

### Power

Remains pay Power at the portal as today (the freshness ladder, Bone Appetit). A met shift order pays bonus Power.
Nothing else makes Power (my call: the Cursed Trinket keeps its rare Power payout as a remains-like oddity).

### Materials

Carried items, slot-based like today's loot. The starting production chain (owner; may grow):

| Input | Station | Output |
|---|---|---|
| Ore | smelter (fuelled by charcoal) | Metal |
| Metal | smelter / foundry (piece 3 decides) | Ingots |
| Ingots | nail press | Nails |
| Wood | sawmill | Planks |
| Wood | charcoal kiln | Charcoal (smelter fuel) |
| Nails + Planks | coffin bench | Coffins |

- **Metal** is an item, not a currency: what the orders ask for and what ingots are made from. Grave goods (coins,
  swords, shields) count as Metal by their current `LootDef.yields` Metal (my call; piece 3 may give them their own
  scrap step).
- **Higher counts for lower** (owner): a material further down a chain fills an order for anything it was made from,
  at what it took to make it. An order for Metal takes ingots and nails; an order for Wood takes planks and charcoal;
  an order for ingots takes nails. E.g. if an ingot is made from 2 Metal, one ingot fills 2 Metal of the order. The
  recipe amounts come from piece 3; until then each step is 1 to 1. Coffins always ship the contract and never stand
  in for planks or nails (my call).
- **Coffins** still count toward the Coffin Contract (6,969 shipped through the portal), which is still the win.

### The portal

- **Takes everything** (owner): remains pay Power, coffins count the contract, materials count on tonight's order.
- Materials past what the order asks are **over-delivery** (owner: "some kind of extra bonus if you over deliver"):
  counted on the order and paid as an extra Power bonus with the order's bonus at clock-off, only if the order is met.
  Materials never pay Power one by one, so they stay things, not money. The bonus's size is tuning (first cut: each
  item over the order pays a share of one ordered item's part of the bonus, with diminishing returns so the order
  stays the point).
- Nothing goes in the wallet from materials except through the order's bonus. On Night 0 (no order) materials count
  for nothing, and the onboarding plays unchanged.

### Haulers' priorities (owner)

Raised haulers pick what to carry in this order:
1. **What tonight's order still needs** (counting what other carriers already hold, and higher materials standing in
   for lower).
2. **Once the order is met: Power** (remains).
3. **Once the order is met and every remains is collected: materials again** (over-delivery).

Coffins always go to the portal. Station intakes (the Stoker / Bench Supply routes, extended by piece 3) slot in
before the portal for what a station takes. Materials nobody hauled are lost at dawn like any loose loot (the Ledger
keeps them as today).

### No nightly crew

The crew bought in the tree and rising every night is gone (owner, with the spike: "stops the bought crew from
rising"). Every minion is raised by Raise Dead and lasts its Duration. Consequences:
- `MinionSpawner`'s nightly spawn and the minion-count stats (`MinionInterns`, `MinionDiggers`, `MinionHaulers`,
  `MinionCarpenters`, ...) are retired; the spike's summon path becomes the only spawn.
- **Overtime Pay** keeps its meaning as the overtime grace for gatherers (diggers, loggers, miners stop at it; haulers
  and crafters work on until clock-off or their Duration ends, whichever is first), as in the spike.
- **Stoker** and **Bench Supply** become Raise Dead nodes that teach summoned haulers those routes.
- The carpenter-count nodes are cut; the Skeleton Carpenter is a raised type (the crafter for the bench).

## Shift orders (quotas) and promotions

- **The order:** each Day the company posts one shift order for the coming night, e.g. "Tonight: 30 Wood, 12 Metal".
  It shows on the newsletter's front page and on a line on the HUD during the night ("Order: 18/30 Wood, 12/12
  Metal"). Rolled from the current rank's pool with `NightRng.Events`, so a seed posts the same orders.
- **Handing in:** into the portal, during the night (overtime included).
- **Met:** pays bonus Power (scaled to the rank) and **one promotion mark**. The newsletter says so.
- **Missed:** no bonus, no mark, nothing else lost. A Power grinder is capped, never punished.
- **What gets asked for grows with rank:** early ranks raw Wood and Metal; middle ranks planks, charcoal, ingots,
  nails; the top ranks coffins (an order's coffins also count toward the contract). Each promotion pulls the player one
  step down the production chain. Until a station exists in the build (piece 3), its product is not in any pool.
- **Promotion:** each rank needs a number of marks (not consecutive; about 3, tuned by playing). With the marks, the
  rank's **seal node** opens on the web: free, clicked to accept. Owning it is the rank.
- **Ranks:** five or six company titles, e.g. Apprentice (start), Junior Gravedigger, Shift Lead, Foreman, Overseer,
  Regional Manager of the Dead. Names and count are tuning; the copy is the owner's to review.
- **No orders on Night 0.** The first order is posted after Night 1 (my call: Night 1 is the first night with fists
  and the Grasp; an order then would crowd it).

## Mana

- A pool (`ManaMax`). **No regen to start**; it refills to full in the workshop (whenever you are not in a night), as
  in the spike.
- Nodes: pool size, regen (rate while the night runs), efficiency (all spells cheaper), mana per item deposited.

## The web

### Rules (unchanged from the web spec unless stated)

- One node per level, each bought once, all priced in Power.
- **Open** = every hard requirement owned **and** any linked node owned **and** the node's rank held (new).
- Below its rank a node with an owned link shows **Locked** with "Needs promotion: Shift Lead" in the popup.
- `UpgradeDef` gains `rank` (int, 0 = Apprentice). Seal nodes are ordinary nodes with a flag (`isPromotion`), no
  price, buyable only with the marks (`UpgradeService.Check`).

### Rings

Your Apprenticeship is the centre. **Each rank is a ring:** rank 0 nodes in the inner ring, rank 1 beyond it, and so
on. Each promotion's seal sits on the inner edge of its ring, linked to the ring below. **Every area reaches into
every ring**, so each promotion opens a bit of everything, not one branch. The generator places nodes by area (pie
sector) and rank (ring); within a ring, by price.

### Areas and chains

Each chain's levels spread across the rings (its first levels in rank 0 or 1, its last in the top ranks). Lengths are
the builder's first guess, tuned by playing. "Chain" = a family of single-buy nodes.

**Mana (new area)**
- Pool size, Regen (the first level turns regen on), Efficiency (every spell's cost down), Mana per deposit.

**The Grasp** (owned from the start, a spell now: it costs mana; owner)
- Range, Strength, Speed, Max targets, Cost, Cooldown. Piece 2 fixes their meaning; my first reading: range = reach,
  strength = slots pulled at once, speed = flight speed, targets = items per cast.

**Raise Dead** (one node unlocks it, with **Zombie Haulers** as the default type; owner)
- Range, Strength (a small boost to summoned minions' work and walk speed; owner), Cap (minions out at once), Cost,
  Cooldown, Max targets (graves per cast), Duration (how long a minion lasts).
- **Graveyard Shift Contract** (working name; owner): one late-mid to late-game node, after the whole Duration chain
  (hard requirement: every Duration node), that makes raised minions last until you go back down the stairs.
- **Per type:** each minion type has its own walk speed and work speed chains (haulers: walk speed and carry), like
  today's Brisk and Keen nodes. Strength boosts every type on top.
- **Minion types**, each its own unlock further out: Skeleton Digger, Skeleton Logger, Skeleton Miner, and a crafter
  type per station (piece 3; e.g. Skeleton Carpenter at the bench).
- **Skeleton Intern, the last type** (owner): the all-rounder (does every job a bit slower and carries what it frees,
  as today). Hard requirements: every other type and a few of each type's own upgrades (first cut: two nodes of
  each type's chains; tuning may move it).
- A raised minion uses its grave up (the grave's loot goes with it); the spike's rule.

**Spectral Shovel, Spectral Axe, Spectral Pick** (three sub-areas)
- Each: Range, Strength (work per stroke), Speed (strokes per second), Max targets, Cost, Cooldown.
- **Each unlocks only after its manual tool and a few of that tool's upgrades** (owner). First cut: the Spectral
  Shovel needs the Wooden Shovel and Sharper Shovel I; the Axe the Woodsman's Axe and Keener Edge I; the Pick the Iron
  Pick and Tempered Pick I (hard requirements; tuning may move them).

**Manual tools** (you start with fists)
- Digging tool tiers (Garden Spade → Wooden Shovel → Iron Shovel), axe tiers (Hatchet → Woodsman's → Iron Axe), pick
  tiers (Old Pick → Iron → Steel Pick), each tier a hard requirement for the next.
- Each tool's swing chain (Sharper Shovel, Keener Edge, Tempered Pick), now available from its first tier (my call:
  the spectral unlock needs one, so they can't wait for the last tier).
- The player's body sits here too (my call): Bigger Sack (carry), Grave-Robber Boots (move), Second Wind and Steady
  Breath (stamina).

**Portal and Night**
- Bone Appetit (Power from remains), Portal Pull, Portal Hunger, Slow Dawn (night length), Overtime Pay (minion grace),
  the Night Watchman's Ledger.

**Production** (nodes reserved; piece 3 fills them)
- A "Build the X" diamond per station (smelter, charcoal kiln, sawmill, nail press, coffin bench) and that station's
  upgrades. In piece 1 only the stations that exist today (the smelter and the coffin bench) keep their build node,
  with their current upgrades re-priced in Power; the rest are added by piece 3.

### Node look

As the web spec: disc or diamond in the area colour, white icon, corner badge. New icons for mana, the spells and the
seals (the builder picks models or glyphs; the seal reuses Your Apprenticeship's gold seal look). New area colours for
Mana and the spell areas, chosen to read apart from the six today.

## The layout lives apart from the content (for the hand-placement tool)

- A new asset, `Data/UI/TreeLayout.asset`: per node id, its cell and its links, each entry flagged **pinned** (placed
  by hand) or **generated**.
- `CreateDefaultContent` writes nodes only (effects, prices, requirements, rank). `WireTheWeb` then runs the generator
  **only for nodes without a pinned entry** and writes its result as generated entries; pinned cells and pinned links
  are never touched. Removing a node drops its entry; a pinned entry whose node is gone is reported, not silently
  kept.
- The tree screen and the open rule read positions and links from the layout asset.
- The tool (follow-up, not this change): an editor window over the tree that drags nodes to cells and adds or removes
  links, writing pinned entries, with the layout tests (no overlap, no crossings, everything reachable) shown live.

## The start of a run

- Night 0 (the onboarding) and Night 1: fists and the Grasp, a small mana pool. Nothing else.
- Your Apprenticeship stays the centre and the onboarding's lesson; its price is still "everything held" (Power only
  now).
- The onboarding's steps that deposit wood need a new reason (an order, or the first station); updating Night 0 is a
  follow-up, not this change (my call). Until then Night 0's wood steps stay as they are (the portal takes
  everything).

## Saves

The rebuilt loop can't load a jam save. Bump `SaveData` version; a save from before it is offered as "From an older
version: start a new shift" on the title (Continue hidden). My call.

## Tests

- Kept and updated: `TreeWebLayoutTests` (now with rings: no node inside a ring below its rank), the open rule with
  rank, `UpgradeNodeTests` (single-buy), icons.
- New: shift orders (rolled per seed, met/missed, marks, the seal opens only with the marks), over-delivery (counted past the order, paid only
  when it is met), the haulers' priorities (order, then remains, then materials), layout asset (pinned entries survive a rebuild, generated ones are
  replaced, orphans reported), every power stat is written by at least one node.
- `BalanceTests`, `ProgressionSim`-based tests and the demo tests are `[Ignore]`d with "core loop rebuilt; pacing sim
  rebuilt later" until the sim is redone.
- Shots: the tree at a fresh run, at rank 2 and all owned (`TreeWebShotTests`), plus the order line on the HUD and the
  newsletter.

## Left to the builder

- Chain lengths, effect sizes and Power prices (first cut, tuned by playing).
- Ring widths, sector weights, area colours, icons.
- The order pools per rank, order sizes, marks per rank, bonus Power.
- Which existing tests die with the jam content and which are rewritten.

## Follow-ups (not this change)

- A loot pass (owner): variety, rarity and when each item becomes available.

- The hand-placement tool.
- Night 0's wood steps against the new loop.
- The progression sim and pacing tests for the new loop.
- The demo's cap (dropped 2026-12-06: the jam is over; full Windows game on Steam and itch, no browser demo).
- Districts on the web (with the map).
