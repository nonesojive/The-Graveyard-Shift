# Trailer plan (opengame-trailer-plan, carried over to Unity)

Spec: `Marketing/spec.md`. Edit lists: `trailers/<name>/edl.json`. Shots: `Marketing/shotlist.md`.

## The brief, in the owner's words
- "Trailer for itch and itch pages first, steam page, wishlist and general trailer after."
- "I like all three, make all three we can use them for various different things."
- "The recruitment should be very tongue in cheek so more casual/ambient/like a commercial. Pure growth should be exciting."
- "lets do 2 versions of each trailer, 1 demo and 1 full."
- HUD: "1. but lets wait to film the HUD on footage until the most recent round of fixes and changes are done."
- Intro cutscene: "2" (not in the trailers).

## Format
1920x1080, **30 fps** (spec, approved; the skill's 60 fps default is a departure the owner approved via the spec), H.264 + AAC, 40-45 s, six cuts. Slow motion is captured from the simulation (smaller `captureDeltaTime`), never interpolated.

## Departures from the method (logged; my calls)
- **Cards are flat 2D text, not 3D objects in the world.** The recruitment ad parodies a corporate commercial, and flat lower-third cards *are* that language; the other two use cards sparingly. The logo is the game's own 2D logo (the title screen's), so it matches the game.
- **No voice.** The game has no voice lines; the jokes are written on screen (and must work muted, Steam's rule).
- **Six cuts in six days, solo:** the loop is gates + one blind critic per trailer per round, capped at 2 rounds before the 29th unless the owner asks for more.
- **No references measured from other studios' trailers** this round; the bar is the gates and the owner's eye.

## Music (measured: `Marketing/music/chosen/*.beats.json`)
| Trailer | Track | BPM | Edit |
|---|---|---|---|
| Recruitment | Beetle March (Cut 60) | 80 (beat 0.75 s, bar 3.0 s) | 0-35.5 s, 0.5 s designed silence, ending from 53.99 s, cut on the button |
| Growth | Epic Underworld (Cut 60) | 91 (beat 0.659 s, bar 2.64 s) | 0-36.3 s, 0.6 s silence, ending from 60.65 s |
| Spooky | Phobia (Cut 60) | 72.5 (beat 0.828 s, bar 3.31 s) | 0-35.8 s, 0.6 s silence, ending from 49.65 s |
The tracks are game loops at near-constant loudness (measured per bar: ±1-2 dB), so contrast comes from the designed silence before each title and from the ending. Downbeat phase is the least certain number: checked by ear on the animatic.

## Stories
**Recruitment ad** (tongue-in-cheek commercial). Hook: a calm, pretty graveyard and a corporate line ("Afterlife Necromancer Industries is hiring."), a question: who hires for this? Promise: the job, sold like any job (light digging, some lifting, a customer-facing role). Escalation: the "benefits" are the crew growing (a supportive team rising out of the ground). Turn: meet the boss, the training budget, the weekly review, a newspaper. Payoff: the busiest yard. Title, then the **button**: the small print stamped CONFIDENTIAL, "*Free trial. Terms apply. Forever."
**Growth montage** (exciting). Hook: one worker, one grave, bare hands, "Night 1". Promise: dig, carry, feed the portal. Escalation: the first skeleton rises, then more, haulers, a district opens, the portal floods. **Count-up:** "Night 1" → "Night 9" (demo) / "Night 40" (full). Silence, title. Button: a stack topples off a zombie's head.
**Spooky first** (moody, then the joke). Hook: fog, a headstone, the moon. Promise: something is under there. Turn: the mound breaks, a skeleton climbs out... and cheerfully carries a sack of bones to the portal. Payoff: the silly, busy night shift; the newspaper; the boss. Title. Button: the zombie mailman arrives with the paper.

Character moment: the Necromancer (Gary) at his counter (recruitment, spooky); signature moment only this game has: the wobbling stack fed into the portal. Beyond-10 items designed in: a **silence drop** before every title, a **count-up build** (growth), a **tone-clash button** (every trailer).

## The one language
Cuts on beats; no crossfades except into and out of the designed silence; every shot moves (eased camera, never locked off); HUD per the spec (on for first-person gameplay, off for wides); cards in IM Fell English, cream with a green subline, on a soft dark band in the lower third (recruitment), centred (others); the logo only at the end; colour script: recruitment warm-lantern then green portal; growth cool night to green flood; spooky near-monochrome blue fog to lantern warmth at the reveal.

## Shot lists
Durations are in beats of each track; the edit lists hold the exact values. Demo and full cuts share every shot id; where they differ the edit list names both.
