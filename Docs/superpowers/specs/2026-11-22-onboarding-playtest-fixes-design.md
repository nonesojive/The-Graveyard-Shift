# Intro and onboarding: playtest fixes — design

Owner playtest, 2026-11-22 (after `d32d36f`). Short design: the six notes that belong to the intro and Night 0; the other twelve went to the main session. Owner-approved in conversation ("Yes, she stays"). Builds on `2026-11-22-intro-tutorial-design.md`; where this differs, this wins.

## Changes

1. **Crash cut (intro).** Cut to black on the frame the car meets the tree; no beat after impact. The crash cue fires on that frame. The rest of the timeline shifts earlier by the removed beat (total stays about 25 s or shorter; the load hand-off rules are unchanged).
2. **Arrow colour.** The Night 0 marker arrow is bone-white with a green rim everywhere (it blended into the portal's green). The glow pool under it stays.
3. **Arrow size and motion.** About 1.5x bigger, a stronger bob and a scale/brightness pulse.
4. **Off-screen indicator.** When the current objective's target is off screen (or behind the player), a small chevron sits on the screen edge pointing toward it; hidden when the target is on screen. UI Toolkit, no allocation per frame.
5. **Dawn countdown.** At "Now watch this" a big centre-screen 5-4-3-2-1 that pulses each second, then "DAWN" while the graves sink. It replaces the small timer as the thing to watch.
6. **Your Apprenticeship.**
   - The tree's centre seal ("THE NECROMANCER") becomes a real, buyable node named **Your Apprenticeship**. It has no stat effect.
   - Its price is exactly what the player holds of each resource (Power, Metal, Wood) when the shop opens, so buying it always leaves zero of everything. Buying it also resets lifetime earnings to zero, so both paths start Night 1 identically. This replaces the "training bones" wallet zeroing at clock-off.
   - **Flow (owner: Linda stays):** Night 0 ends at the stairs as now (no report, no mailman), but the wallet is no longer zeroed there. Downstairs, Linda introduces Gary (her lines, minus the "training bones" one) and stays. The objective says to talk to Gary (E at the counter). The shop opens with Gary explaining the tree in the dialog box (his name on it, his own short lines); every node but Your Apprenticeship is locked during this. The player buys it and closes the shop; Linda then says "And that completes your onboarding. Congratulations! We look forward to our future together." and vanishes. That is the official end of onboarding (`tutorialDone`).
   - **Skip** starts with Your Apprenticeship owned. A quit before the purchase continues as a Skip save (owned, wallet zero).
   - The node is in both editions (demo node count 29 → 30; the pinned test changes). The five root nodes stay visible and linked to it.
   - Gary's lines (draft, ids `gary.tree.nn`): "So. You're Linda's new one." / "This is the tree. Everything you can become, if you keep showing up." / "You pay in Power, Metal and Wood. The portal pays you; I take it back." / "Start with this one. Your Apprenticeship. It costs everything you have. Fitting." The one-time greeting "Ah. {name}. Linda's new one." becomes his first line here on the onboarding path; Skip keeps the header greeting.

## Constraints

As the original spec: Night 1 unchanged and BalanceTests' other targets untouched, the parity test still passes (allowed differences: one tree, the name), no per-frame allocation, two realtime lights, ASCII copy within the font atlases.

## Coordination

Item 6 touches files the main session may edit for its own notes (`UpgradeTreeView.cs`, `GreyboxSetup.cs` content, `GreyboxHud.cs`). Items 1-5 touch only intro/onboarding files. Build 1-5 first; check with the main session before item 6's shared-file edits.
