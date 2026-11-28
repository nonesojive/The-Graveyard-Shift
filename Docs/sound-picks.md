# Sound picks (owner's audition, 2026-11-23)

The owner listened to the Ovani candidates from [sound-matches.md](sound-matches.md) and marked each one **keep**, **drop** or left it **undecided**.
The 129 kept files (160 MB) were copied into `Assets/_Game/Audio/Ovani/<category>/<slot>/`, which is git-ignored (see the licence note in `CLAUDE.md`). They are wired in through `GameAudio` and `Resources/SoundBank.asset` (see "Sound wiring" in `CLAUDE.md`). Every open slot below is wired too: drop files into its folder and rebuild the bank.
The audition folder, with every candidate, is `Game Dev Assets\sounds\_audition\` (`audition.html`, served by the launch config `sound-audition`).

## Kept, by slot
| Slot | Kept |
|---|---|
| Swing whoosh | Air Whoosh Tiny A-C, Generic Swing Normal |
| Bare hands scooping | Forage A-C, Forage Fail A-B, Mud Work B-C |
| Shovel into dirt | Dig A-C, Shovel A-B |
| Punch on wood | Wood Chop Loose A-C, Wooden Crate Impact Normal |
| Axe chop | Axe Hit A-C, Wood Chop Solid A-C |
| Pickaxe on rock | Mine Ore A-C |
| Cross splinters | Wood Chop Break A-C |
| Tree fall thud | Large Stones Impact B-C |
| Ore vein breaks | Crumbling Rock C, Medium Stone Break A-C, Mining Ore Crit A-B |
| Tool equip | Leather Unholster 002-003 |
| Pick up: bones | Simple Bone Snap B |
| Pick up: metal | Coins Grab Table A, Pick Up Metal B-C, Pick Up Metal Dull B |
| Pick up: wood | Pick Up Wood B-C |
| Pick up: body | Pick Up Organic B-C |
| Loot lands | Drop Metal Dull A-C, Drop Organic A-C, Drop Stone A-C, Drop Wood A-C |
| Coin jingle | Coins Handle Many B |
| Loot drawn in (portal) | Air Reverse Fast A-C |
| Smelter bellows | Bellows A-C |
| Skeleton rises | Body Crackle, Bone Twist A-B, Earth Lift C |
| Grave summoned | Earth Whoosh A-C |
| Grave banished | Sink Hole A-C |
| Nightfall sting | Curse 002-003, Hex 003 |
| Overtime bell | Monestary Bell A-C |
| Back in the workshop | Dungeon Door Close Dry A-C |
| Paper unfold | Open Journal A-C, Open Map A-C, Pick Up Paper A-C |
| Paper fold | Close Map A-C |
| Stamp thunk | Hole Punch Punching A-C |
| Buy | Coins Drop Scale A-C |
| Can't afford | Metallic Error Button |
| Tree open / close | Close Journal A-C |
| Game saved | Pen Clicks B |
| Graveyard night ambience | Campfire Crickets Loop, Eerie Wind Loop A-C, Hollow Wind Low Loop |
| Workshop ambience | Brewing Potion A-C, Dungeon Drip A-C |
| Mine ambience | Shifting Cavern Ambience Loop |
| Wind gusts | High Mountain Wind Gust A-B |
| Title music | Keys Dark Temple (Main), Magical Vol2 Eyes Everywhere (Main) |
| Win music | Fantasy Vol4 New World (Main) |

## Still open: nothing kept yet
Some of these slots still have undecided candidates in the audition. The rest had every candidate dropped.

| Area | Slots |
|---|---|
| Player | Heavy breathing, Catch-breath gasp (and the footsteps and jump/land, which had no candidates) |
| Digging | Grave dug out (final blow, plus the dirt settle) |
| Loot | Toss whoosh, Too full refuse, Loot pops out, Stack wobble creak |
| Portal | Portal hum loop, Deposit chimes, Big deposit, Grasp pull loop, Grasp catch |
| Smelter | Furnace roar loop, Ore goes in, Ingot hiss |
| Minions | Skeleton clacks, Zombie shuffle (and the zombie groans, which had no candidates) |
| Night flow | Clock ticking (all dropped), Minions clock off |
| Workshop / UI | Node hover tick, UI hover / click / back, Slider tick (and the mailman and Necromancer voices, which had no candidates) |
| Ambience | Forest districts |
| Music | Night shift + Overtime, Workshop / day |

P1 slots with nothing yet:
- footsteps;
- heavy breathing;
- grave dug out;
- toss whoosh and too-full;
- the portal's hum, deposit chimes and Grasp loop;
- the smelter's three sounds;
- clock ticking;
- UI hover/click/back;
- zombie groans;
- the night and workshop music.

## Intro (owner's picks, 2026-11-23)
| Cue | Sound | Folder |
|---|---|---|
| Radio: Smooth Jazz 88.1 | Ovani Jazz "Swingin Stardust" (Main) | `Ovani/16 Intro/Radio jazz` |
| Radio: Squirrel Facts FM | Ovani Children's "Funny Bunny" (Main) | `Ovani/16 Intro/Radio squirrel` |
| Radio static (between stations) | OGA "Frequency Static" static1, first 6 s, mono | `CC0/16 Intro/Radio static` |
| Squirrel alert ("!") | Ovani Retro "UI Positive Signal 001" (replaced 2026-11-27, see below) | `Ovani/16 Intro/Squirrel alert` |
| Tyre squeal | Vehicles and Engines SFX Library (moneywithjj, royalty-free, no credit; AI-generated): brake-squeal-and-stop, emergency-brake-stop, tire-skid-stop, one at random | `VehiclePack/16 Intro/Tyre squeal` |
| Crash | "Crash E fatal (layered)": Crash C (below) plus the vehicle pack's car-crash-big (0.8), head-on-collision (40 ms late, 0.7) and metal-scrape-long (350 ms late, 0.55, fading from 1.0 s) | `Ovani/16 Intro/Crash` |

Crash C, the base of the crash (ffmpeg, all at 44.1 kHz stereo, summed without normalising, then limited to 0.89):
- Ovani Steampunk "Metallic Crash B" at 1.0;
- Ovani Foley Props "Breaking Glass Shatter", 90 ms late, at 0.75;
- Ovani Earth "Large Stones Impact A", low-passed at 1200 Hz, at 1.1;
- OGA "qubodup-crash" (CC0), 20 ms late, at 0.85;
- Ovani Steampunk "Metallic Explosion A" at 0.8;
- Ovani Explosives "Dynamite Close 001", low-passed at 500 Hz, at 0.9, fading out from 1.2 s over 1.6 s.

## Second audition (2026-11-27): playtest sound notes
Page: `Game Dev Assets\sounds\_audition\audition-2026-11-27.html` (launch config `sound-audition`, http://localhost:8767/audition-2026-11-27.html). Candidates are in `_audition\2026-11-27\`, and the builder script is `_audition\build_audition_2026-11-27.py`. It uses the packs added on 2026-11-26: six Ovani SFX packs (Cozy Casual, Cyberpunk Vol. 3, Fantasy UI, Foley Filmmaking, Superheroes Vol. 2, Urban Vampire) and the I Need Music packs (same rule as Ovani: git-ignored folders only, no credit needed, no AI training). It also uses older Ovani packs and the Polarsound Westminster preview (no redistribution, so git-ignored).
Sections, in order: axe chop without the metal ring; clock tick louder near 0; night and workshop ambience; the intro radio's static and songs; the intro's light tunnel; minions sinking at clock-off; then the slots still open from 11-23.
Note: `GameAudio` starts loops longer than 4 s at a random point and fades them in, so a "rising" tick file can't be baked. The tick has to get louder in code (volume follows the time left).

Section 6 after the gameplay fix of 2026-11-27: each minion going off duty plays `GraveBanished` (the graves' Sink Hole A-C) as it sinks. `MinionsClockOff` is now a once-per-night sting, so it has its own slot in the audition. A minions-only banish sound would need its own `SoundId`.

### Owner's picks (2026-11-27) and where they went
In slots where the owner kept what was already in the game, the new picks were added next to it; in slots where they didn't keep it, the new picks replaced it. Pack folders: `Ovani/` (Ovani SFX, including mixes made from them), `INeedMusic/` (I Need Music), both git-ignored.

| Slot | Picks | Folder | Note |
|---|---|---|---|
| Axe chop | Wood Chop Loose D-E; Wood Chop Solid B and C + low thunk (Wood Chop Solid with Wood Chop Crit low-passed at 600 Hz under it, 0.8) | `Ovani/02 Digging/Axe chop` | replaces Axe Hit A-C (metallic) and Wood Chop Solid A-C |
| Clock ticking | Westminster tick, kept; "louder near 0" chosen | `Polarsound/08 Night flow/Clock ticking` | the rise is a code change in `GameAudio` (asked of the gameplay session) |
| Graveyard night | kept Eerie Wind Loop A, Hollow Wind Low Loop, Campfire Crickets; added Urban Vampire Supernatural Ambience Loop 001-002, Nightmare Insects Loop, Adventurer Campfire Night Loop, I Need Music DarkAmbient "Ghost Town" Loop | `Ovani/` and `INeedMusic/11 Ambience/Graveyard night` | one non-cricket loop is picked at random each night |
| Workshop loop | Medieval Forge Loop, Earth Shifting Cavern Ambience Loop | `Ovani/11 Ambience/Workshop loop` | replaces the CC0 fire crackle (removed; noted in `CC0/SOURCES.md`) |
| Workshop drips | kept Brewing Potion and Dungeon Drip; added Cozy Item Gather Plop A | `Ovani/11 Ambience/Workshop` | |
| Intro radio | four more stations: Coffee Shop "Cappuccino Cadence", Funk "Bass Boogie", Easy Listening Vol. 2 "ASAP", 8-Bit "How Far" (20 s from 0:20, mono) | `INeedMusic/16 Intro/Radio coffee, funk, easy, 8bit` | owner: "there are only 2 stations and the last static lasts too long, it should cycle through more stations". New SoundIds 158-161; the station cycle is a code change in the intro (asked of the gameplay session) |
| Intro: pinpoint grows | Superheroes Space Transformation 001 and 003, Supernova 003; Air Reverse Slow A; Body Horror Painful Teleport | `Ovani/16 Intro/Swoosh` | |
| Intro: tunnel rush | Superheroes Whoosh Atmospheric Blur 001 and 004, Momentum Rush 001; Cyberpunk Armor Voltaic Surge 001 | `Ovani/16 Intro/Tunnel rush` | |
| Minion sinks (new) | Earth Sink Hole D-E, Gravel Plunge A; Urban Vampire Shadow Step 001; Sink Hole D/E + Shadow Step 001/002 (mixed, 1 : 0.6) | `Ovani/06 Minions/Minion sinks` | minions only; graves keep Sink Hole A-C. New `SoundId.MinionSinks` (82); playing it on a minion's sink is a code change (asked) |
| Footsteps | Cozy Grass Step A-B, Urban Vampire Movement Silent Step 001 | `Ovani/01 Player/Footsteps` | |
| Grave dug out | Earth Sand Impact A-B, Gravel Hit Big C | `Ovani/02 Digging/Grave dug out` | |
| Toss whoosh | Cozy Light Swing A-C | `Ovani/03 Loot/Toss whoosh` | |
| Loot pops out | Cozy Item Gather Plop B | `Ovani/03 Loot/Loot pops out` | |
| Deposit chimes | Urban Vampire Blood Point Gain 001-002 | `Ovani/04 Portal/Deposit chime` | |
| Big deposit | Urban Vampire UI New Level 001, UI Discipline Unlock 001 | `Ovani/04 Portal/Big deposit` | |
| Grasp pull loop | Urban Vampire Telekinesis 001-002 | `Ovani/04 Portal/Grasp pull loop` | |
| Grasp catch | Urban Vampire Telekinesis Throw 001 | `Ovani/04 Portal/Grasp catch` | |
| UI hover / click / back | Fantasy UI Hovers A-C 001; Urban Vampire UI Click 001, Fantasy UI Clicks C 001; Fantasy UI Back A 001 | `Ovani/10 UI/Hover, Click, Back` | |
| Slider tick, node hover | Urban Vampire UI Inventory Navigation 001 | `Ovani/10 UI/Slider tick`, `Ovani/09 Workshop/Node hover tick` | |
| Letter blip (Linda, mailman) | Cozy Text Scrawl Single A-B, Gibberish Grunts A | `Ovani/17 Dialogue/Letter blip` | not a bank slot: `LindaDialogue.letterBlip` is set where `GreyboxSetup` builds the dialogue (gameplay code) |
| Night music (night and overtime) | I Need Music DarkAmbient "Infiltration" Loop | `INeedMusic/12 Music/Night` | new slot folder feeding both `MusicNight` and `MusicOvertime` |
| Workshop music | I Need Music Lo-Fi "Ambient Embrace" Loop | `INeedMusic/12 Music/Workshop day` | |

Nothing picked for: radio static (stays OGA static1), the clock-off sting. Squirrel alert (revisited the same day, audition section 08): Retro 16-bit "Jingle Question 001" and a chatter made from Cozy Casual "Gibberish Grunts B" pitched up x2.2 (asetrate), combined into one file (owner: "not a random one, combine the two", then "play the chatter first, then the jingle"): the chatter, the jingle 0.25 s later at 0.85, limited to 0.9, 2.25 s, `Ovani/16 Intro/Squirrel alert/Squirrel alert - chatter then Jingle Question.wav`. They replace UI Positive Signal 001.
