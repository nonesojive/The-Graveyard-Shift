# Playtest fixes (owner's first playtest, 2026-11-20): design

Owner notes, verbatim in intent:
1. A dug grave is pitch black inside, so you can't see the loot in it.
2. Loot you can pick up needs an effect or glow. It's hard to see on the ground unless you're right on top of it.
3. The mailman should stand more in the middle of the workshop. Right now it's easy to run down the stairs straight past him.
4. The report he hands you should look like a paper, a corporate report. Today it's bland text.
5. The first night feels a bit long. Ideally you can dig about **3.5 graves and break about 3 crosses** on night 1, and prices are set from that start.
6. **The demo is capped at 2 steps from the seal** (was 4).
7. Winning may take longer than 2 hours: **2 hours is the minimum**. Good balance and a nice flow matter more than the exact length.
8. Fix the 4 open critic items:
   - the flat purple mid-ground;
   - locked districts reading as empty fields;
   - the crypt reading as greybox;
   - the cold ingot reading pale.

## Goals and decisions

### Pit and loot visibility
- **The pit (1).** A dug pit shows its loot at night from standing height. Its walls and floor are dark earth, not black. The darkness comes from the pit materials and shadows, which the builder diagnoses, plus at most a faint fake fill at the floor. No realtime lights, and the ground stencil must keep working.
- **Loot glow (2).** Loose loot you can pick up gets a soft readable cue in the game's necro language: a faint green rim or outline and a small ground glint or mote. It must be visible from about 10-15 m at night, and stronger on the item under the crosshair.
- **Where the cue appears.** Buried loot (not yet takeable) and loot on the portal base or hearth (already claimed) get no cue.
- **Budget.** It must stay within the WebGL budget at about 220 loose items: no per-item realtime lights, no per-item particle systems that cost much. A shared material property, or one combined effect, is fine.

### The mailman and the report
- **The mailman (3).** He stands where the player walking down the stairs must pass him: in the workshop's middle, on the line from the doorway to the counter, facing the doorway. He must not block the way to the shop counter or the stairs, and stays on the walkable floor.
- **The Daily Grind (4).** It is a sheet of paper:
  - an off-white page on the screen, slightly rotated, with a masthead "THE DAILY GRIND — Necromancer Industries Internal Newsletter", issue number and date line;
  - ruled columns, section headings and a memo or stamp feel (e.g. "APPROVED" / "CONFIDENTIAL" stamp, an HR form box);
  - the existing copy, unchanged.

  It is built in the HUD's existing UI tech, IMGUI or UI Toolkit, whichever the report already uses, with fonts and textures made in code or from what the project has. E, Esc and "File it away" still close it.

### Balance
- **Night 1 (5).** With bare hands and today's player model, night 1 lets the sim's player dig about 3.5 shallow graves and break about 3 crosses. The shorter `NightLength` base sets that (Slow Dawn adds time). Prices are re-derived from this start: the early buys stay one per night or so, with something affordable after night 1.
- **Demo cap (6).** `demoMaxDepth` is 2. The demo still has every helper kind (the existing test) if the tree allows. If depth 2 can't reach a helper kind, say so and propose the smallest fix: the owner's choice, not silently moved nodes. Owner (2026-11-20, on approval): times matter less than balance and flow, and a longer demo is fine too. The demo's length is a soft aim of about 20 minutes or more: a median of at least 15 and at most 45. Flow decides. No dry stretches (at most 2 nights without a purchase).
- **The win (7).** The median win is at **least 120 minutes**, and longer is fine: the owner says times matter less than balance and flow. Every seed wins by 240. "Flow" is tested:
  - at most 2 nights in a row without a purchase before the win;
  - purchases spread out, so no day buys more than about 8 nodes after night 3 in the full game;
  - the tree mostly owned at the win.

  The `BalanceTests` bounds change to these owner targets (this is a target change, not a widened bound).

### The open critic items (8)
- **Flat purple mid-ground.** Separate the values: a cooler, paler moonlight (about #B8C4FF, intensity about 1.1); ground shadows toward teal-grey and lit ground toward grey-green; slight warm split-toning in highlights; stone at least about 15% lighter than the ground behind it. Keep the night mood, and don't brighten it into day.
- **Locked districts.** Over the fence they read as dormant land, not stains:
  - paint their plots as meadow, not turned earth, until unlocked;
  - put denser grass near the fences;
  - add a few cheap dormant markers (sunken slab, toppled cross) as one combined mesh per district;
  - no colliders, and nothing on a plot that will open.
- **The crypt.** A darker base course, lighter coping on its edges, moss at the column feet, candles or jack-o'-lanterns on its steps (KayKit pieces already in the project). Keep within the crypt's palette variant.
- **Cold ingot.** It reads as dark iron, not soap: remove its cool emission, darken the bar toward #6E7688, keep the stamp darker, a thicker outline.

## Non-goals
- No new mechanics or upgrade kinds.
- No dig-feel changes (still parked for the owner).
- No portal revamp.
- The owner's models are not edited.

## Left to the builder
Exact colours and sizes, the glow's technique, the paper's layout details, the price numbers.
