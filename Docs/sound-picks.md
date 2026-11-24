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
| Squirrel alert ("!") | Ovani Retro "UI Positive Signal 001" | `Ovani/16 Intro/Squirrel alert` |
| Tyre squeal | Vehicles and Engines SFX Library (moneywithjj, royalty-free, no credit; AI-generated): brake-squeal-and-stop, emergency-brake-stop, tire-skid-stop, one at random | `VehiclePack/16 Intro/Tyre squeal` |
| Crash | "Crash E fatal (layered)": Crash C (below) plus the vehicle pack's car-crash-big (0.8), head-on-collision (40 ms late, 0.7) and metal-scrape-long (350 ms late, 0.55, fading from 1.0 s) | `Ovani/16 Intro/Crash` |

Crash C, the base of the crash (ffmpeg, all at 44.1 kHz stereo, summed without normalising, then limited to 0.89):
- Ovani Steampunk "Metallic Crash B" at 1.0;
- Ovani Foley Props "Breaking Glass Shatter", 90 ms late, at 0.75;
- Ovani Earth "Large Stones Impact A", low-passed at 1200 Hz, at 1.1;
- OGA "qubodup-crash" (CC0), 20 ms late, at 0.85;
- Ovani Steampunk "Metallic Explosion A" at 0.8;
- Ovani Explosives "Dynamite Close 001", low-passed at 500 Hz, at 0.9, fading out from 1.2 s over 1.6 s.
