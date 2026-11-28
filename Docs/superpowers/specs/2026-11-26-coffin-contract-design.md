# The Coffin Contract — design

Owner's idea, 2026-11-26 (brainstormed the same day). Status: draft for the owner's approval.

## Intent

Afterlife Necromancer Industries sells **coffins**. Your "free trial" contract is fulfilled when you have produced
**6,969** of them; the company then releases you. That is the game's real win condition and replaces today's
lifetime-Power win. Production starts by hand and is handed over to minions as you grow, so the late game becomes
scaling a production line instead of buying ever-pricier multipliers.

Why now: the owner wanted it after the jam, but the economy is being rebalanced anyway (the ~5-hour win, the
2026-11-26 playtest fixes), and a production goal gives the long game a purpose the Power counter doesn't.

## Decisions (the owner's)

- The product is **coffins**, made from **wood and iron ingots**.
- **A finished coffin only counts toward the contract.** It pays nothing. Power, Metal and Wood stay the currencies
  for upgrades and keep coming from graves, trees and ore. (Noted for later, if playtesting asks for it: coffins
  shipped through the portal also pay something, making production the late-game income.)
- **6,969** coffins fulfil the contract: the win.
- **Made by hand first, then by minions.**
- **Approach C** (below): one physical Coffin Bench, built the way the smelter works.
- **The browser demo is decided later.** (It has no smelter today, so no ingots; this design is full game only.)
- **The contract starts late:** the bench comes after the smelter (around nights 7-9, roughly an hour into a 5-hour
  run). The early game stays graves and growth; coffins are the mid-to-late game.
- **How much of the tree the win needs:** a very focused player can win having skipped parts of the tree, but the
  average player reaches the win **shortly after finishing the whole tree**. (The sim's greedy player is the average
  player: the win should land a little after its "all owned" minute.)

## Goals

- A visible, physical production line: things are carried to a bench, a coffin comes off it, it is carried to the
  portal, a counter goes up.
- A real trade-off each night: wood and ingots set on the bench are used up instead of paying Wood and Metal.
- The full game still wins in about 5 hours (the owner's 2026-11-26 target), with purchases flowing (at most 2
  nights in a row with nothing to buy, the existing `BalanceTests` rule).

## Non-goals (for now)

- The three-station chain (sawhorse for planks, anvil for fittings, coffin bench). A natural later addition.
- Coffins paying anything.
- The browser demo.

## Anti-goals (would make it a failure even if it works)

- Production that is mostly tedious clicking, or that only works if the player babysits the bench.
- Minion traffic jams or haulers that stop clearing loot (the overtime problem the playtest just fixed).
- Moving the fixed yard plots (`YardPlotsArePinned`; the owner wants grave spots fixed).
- Dropping below 60 fps in the late full game on the owner's PC.

## Constraints

- Jam deadline Nov 30, submit Nov 29: about 1.5-2 days of work for this.
- Existing rules from CLAUDE.md: `StatId` and `SoundId` append-only; every tunable a stat; upgrades are single-level
  nodes on the web; content rebuilt by `GreyboxSetup.CreateDefaultContent`; everything a night reads goes in the
  save; two realtime lights only; no per-frame allocation in hot paths; tests pass before commit.

## Approaches considered

- **A. The full chain** (sawhorse, anvil, bench; planks, fittings and coffins as items; a Carpenter role and routing
  for each step). The whole idea, but 2-3 days: no room left before the deadline.
- **B. One abstract workshop** (Wood and Metal taken straight from the wallet; minions are just a rate). About a day,
  but it loses the physical line, which is the fun.
- **C. One physical bench, the smelter's way** (picked). Reuses the smelter's tested pattern: items set on a table,
  a plain-C# core that crafts over time, items out, minions and haulers feeding it. About 1.5 days. Planks and
  fittings can become extra stations later.

## The design (approach C)

### The Coffin Bench

- A station in the yard on its own pad, like the smelter's: present from night 1 under the yard's `Decor` (so the
  plot grid never changes when it is built), hidden until bought.
- **Inputs, set on its table by hand or by haulers** (like ore and fuel on the hearth): **wood** (any loot whose
  yields are only Wood; 1 Wood = 1 charge, the smelter's rule) and **iron ingots**. It holds a capped number of each
  and refuses the rest, which stays on the table until there is room (the smelter's full-hearth behaviour).
- **Recipe (my call, tuned by the sim):** one craft uses **2 wood charges + 1 ingot** and takes a base amount of work.
- **Worked, not timed (my call, builder check):** a craft only advances while someone works it, the player by hand
  or a Skeleton Carpenter (the owner's "by hand first, then minions"); unlike the smelter, it never crafts by itself.
  - **By hand:** the player holds the work button on the bench (strokes and stamina, like digging); each blow advances
    the current craft. The bench is an `IWorkTarget` (kind: a new `WorkKind.Craft`), worked with any tool at hand
    speed.
  - **By minions:** **Skeleton Carpenters**, a new specialist, work the bench like diggers work graves. So nobody has
    to babysit it late on, **carpenters work through overtime** like the haulers (they are the production crew), and
    finish crafts started before overtime.
  - **Second Workbench** adds a second work spot (a second craft at once, for a second worker).
- **Output: a coffin crate (my call, builder check).** 6,969 single coffins carried one by one would swamp the haulers
  and the frame rate, so each finished craft drops **one crate** holding **N coffins** (N starts at 1; Mass Production
  raises it). A crate is ordinary loot (`Loot_CoffinCrate`, the KayKit coffin stacked on a pallet, a few carry slots);
  its count rides on the pickup.
- **Shipping:** a crate counts when it goes into the portal (set on the base, like any deposit): the contract goes up
  by its N. It pays nothing.
- **Phases:** works while Running and in overtime; in overtime the table accepts nothing new (the smelter's rule).
  What is on the table at dawn is lost unless Lumber Stockpile is owned.

### Minions

- **Skeleton Carpenter** (new `MinionRole`): works the bench, carries nothing.
- **Zombie haulers** already carry everything loose; with a **"Bench Supply"** upgrade (the smelter's Stoker
  pattern, `DeliveryRules`) they take wood and ingots to the bench while it is short, everything else to the portal.
  Finished crates are ordinary loose loot, so haulers already bring them to the portal.
- **Who gets the wood and the ingots (my call, builder check):** wood goes to the smelter's fuel first (no fuel, no
  ingots), the rest to the bench. With Bench Supply, ingots go to the bench while it has room instead of paying
  Metal at the portal: the owner's upgrades-or-contract trade-off. Without Bench Supply only the player decides.

### Upgrades (single-level nodes; prices set by the balance pass)

- **Build the Coffin Bench** (needs Build the Smelter: no ingots without it).
- **Skeleton Carpenter I-V** (+1 carpenter each), and their walk and work-speed chains like the other specialists.
- **Sharper Saws I-V** (craft speed).
- **Mass Production I-V** (+coffins per craft): the main scaling lever, so 6,969 is reachable without 6,969 ingots.
- **Second Workbench** (+1 craft at a time, like the smelter's Second Crucible).
- **Bench Supply** (haulers feed the bench).
- **Lumber Stockpile** (what's on the table keeps overnight, like Banked Coals).

### The contract and the win

- `GameSession` keeps a **contract count** (saved). `HasWon` becomes "contract count ≥ 6,969"
  (`GameConfig.contractTarget`); the lifetime-Power win is removed.
- The HUD shows the contract, for example "Coffins 128 / 6,969", once the bench is built (before that, the newsletter
  explains the contract exists).
- **A new ending:** the contract is fulfilled and the company releases you. Copy to be written with the owner's
  humour (the free-trial gag), replacing "Congratulations on your promotion. You are now also dead."
- The newsletter gets a contract progress line and a couple of tips.

### Balance

- `ProgressionSim` models the bench (inputs from the night's wood and ingots, crafts by the player and carpenters, the
  coffins per crate) and the new win; `BalanceTests` switch from lifetime Power to the contract and keep the ~5-hour
  median and the 2-night flow rule, and add the owner's shape: **the sim's average player wins a little after owning
  the whole tree** (the win minute within roughly 0-30 min after "all owned"). The price stretch from 2026-11-26 is
  re-tuned around the new win.

## Left to the builder

- Exact recipe numbers, craft time, caps and node prices (the sim decides).
- Where the bench pad goes in the yard (anywhere the pinned plots and passages stay clear).
- The bench model (a KayKit workbench or the existing workshop bench wrapped like the smelter) and its VFX.
- The crate's carry slots and stack height.

## The builder's calls (marked "my call" above, for the owner to check)

- Coffins ship as crates of N, not one item per coffin.
- The bench is worked (by hand or carpenters), never timed; carpenters work through overtime.
- Wood feeds the smelter's fuel first; with Bench Supply, ingots go to the bench instead of paying Metal.
- Recipe 2 wood charges + 1 ingot per craft (tuned by the sim).
- How the HUD line and newsletter copy read (owner reviews).
