# Balance pass: design

Owner decisions, 2026-11-20:
- The full game (Windows) reaches its ending in **about 2 hours**.
- The browser demo reaches "end of the demo" in **about 20 minutes**.
- The starting yard holds **about 12 graves**, not 29 (said 2026-11-17, settled here). Growth comes from districts.

## Why

The progression sim with today's content (long run, 150 nights, 3 seeds, 45 s of day per night) shows:

| Minutes | Lifetime Power (win at 1,000,000) | Nodes owned (of 179) |
|---|---|---|
| 46 | ~1,900 | 97 |
| 74 | ~8,300 | 139 |
| 156 | ~96,000 | 163 |
| 404 | ~540,000 | 173 |

The full game never wins. Income flattens at about 5,000 Power a night once the tree runs out, about an hour before any reachable ending. The demo owns all 88 of its nodes after about 55 minutes. Every price is still a placeholder.

## Goals

1. **Full game:** the win (`winPowerThreshold`) arrives at **110-130 minutes** (median over the sim's seeds). Most of the tree is bought by then (target: at least 90% of the nodes the sim can buy, owned by the win). There are no long stretches with nothing to buy: at most 2 nights in a row without a purchase before the win. Income keeps climbing to the end; late nodes stay worth buying.
2. **Demo:** every node the demo sells is owned at **17-23 minutes** (median), which shows the end-of-demo report. The demo's opening stays the full game's opening, as `BalanceTests` already checks.
3. **Early game unchanged in feel:** the existing targets still hold. These are something to buy after night 1, a helper or tool by night 2, and More Plots by night 2. The first skeleton arrives by about minute 5-7, and the first night is about 60 s.
4. **Starting yard 12:** `startYardPlotCap` is 12, the 12 plots nearest the portal. The yard's fixed layout (29 cells, pinned by `YardPlotsArePinned`) does not change; only the cap does. Yard growth past 12 is gone; More Plots nodes are re-purposed or re-priced so none sits useless. The district branch is where plots come from next.
5. **Pacing locked by tests:** EditMode tests on the sim pin the goals above, so a future content change that breaks pacing fails a test.

## Non-goals

- No new systems, mechanics or upgrade kinds. This pass changes numbers, chains and costs in `GreyboxSetup.CreateDefaultContent` (plus the config fields), not gameplay code, except the sim.
- No change to the demo cap rules (`demoMaxDepth` 4, the five demo districts) unless tuning prices alone cannot hit 20 minutes. If so, record the call and say why.
- No changes to the art or to the dig feel, which stays parked for the owner's playtest.

## Anti-goals

- A "2 hour" game that is 1 hour of play plus 1 hour of waiting with nothing to buy.
- An opening slower than today's.
- A demo that ends before the player has seen every helper kind. `BalanceTests` already checks this; keep it.

## Approach (chosen)

1. **Make the sim see the whole economy first.** Today it leaves out:
   - dead trees in the yard and forest nodes in the districts (Wood);
   - ore veins (Metal);
   - the smelter and its nodes, Stoker included;
   - loggers and miners;
   - walk and swing boosts beyond the intern's and digger's.

   Without these, Metal and Wood income is wrong, and any prices would be guesses. Model them simply, in the same style as graves: a node's work time over the worker's power times swing, plus walking and hauling. The shopper may then buy every node, smelter nodes included.
2. **Then tune the content** against the long-run sim, iterating:
   - start yard 12;
   - district unlock, plot and tier costs;
   - chain prices and growth;
   - the late-game multipliers (`PowerMult_*`, grave tier, district tiers);
   - the win threshold, set where the curve crosses about 2 hours.
3. **Lock the goals with tests**, and write `Docs/progression_long.txt` (the long-run report) for the record.

Rejected:
- **Only lower the win threshold.** It is cheap, but the last hour would still have nothing to buy.
- **Tune with today's sim.** Metal and Wood would be wrong, because trees, ore and the smelter are missing.

## The sim's player

The existing worker model keeps its 70% efficiency. A day costs 45 s (`ProgressionSimMenu.DayOverheadSeconds`). The shopper stays greedy: it buys the cheapest affordable node by share of its wallet. A real player is smarter and slower, so the owner's playtest after this pass is the real check.

## Left to the builder

- The exact numbers, and how the More Plots chain is re-purposed. One option: fewer, cheaper nodes up to 12, then a bridge into the first district.
- How far the sim's new work models go; simple and honest beats detailed.
- Whether the late climb comes from multipliers, tiers or district plots, as long as the curve keeps rising.
