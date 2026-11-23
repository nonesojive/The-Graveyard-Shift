# Sound list vs the Ovani packs (2026-11-23)

These packs were added to `Game Dev Assets\sounds` on 2026-11-22: 21 SFX and music packs from Ovani Sound.
They are matched against [sound-list.md](sound-list.md).

**How the matching was done:** by file name only. Nothing has been auditioned yet.
**Abbreviations:** Air, Earth, Harvest(ing), Inv = Foley Inventory, Props = Foley Props, Sports = Foley Sports, Body = Body Horror, Magic = Simple Magic Vol 2, Medieval = Medieval Fantasy Vol 3, Retro = Retro Gaming Vol 2, Steam = Steampunk Vol 2, Env = Environmental Ambiences Vol 2.
**Variations:** most SFX come as several takes (`001`, `002`… or `A`, `B`…), so the ×3/×4 needs are mostly covered.

**Legend:**
- ✅ a likely fit
- 🟡 a partial fit, or needs layering
- ❌ nothing in the packs

## Licence: decide before importing
- The [Ovani terms](https://ovanisound.com/policies/terms-of-service) allow use in commercial games, and credit is optional.
- Raw files may not be distributed "on their own". The Ovani FAQ for open-source projects says to keep the audio out of public repos, with a `.gitignore`.
- **This repo is public.** So the Ovani WAVs need a git-ignored folder (e.g. `Assets/_Game/Audio/Ovani/`), kept outside git and backed up yourself.
- The terms are silent on **trailers**, so music in the marketing cuts is unconfirmed. Ask Ovani, or keep trailer music to tracks you're sure of.

## Player
| Sound | Pri | Match |
|---|---|---|
| Footsteps grass / dirt / stone / forest / gravel | P1/P2 | ❌ no footstep pack |
| Jump / land | P2 | ❌ |
| Heavy breathing (loop) | P1 | 🟡 Air: Breathe In Fast + Breathe Out Fast / Breathe Nose In Out Fast (chain them into a loop) |
| Catch-breath gasp | P2 | ✅ Air: Breathe In Long, Breathe Out |

## Digging and working
| Sound | Pri | Match |
|---|---|---|
| Swing whoosh ×3 | P1 | ✅ Air: Air Whoosh Fast / Tiny; Sports: Generic Swing Normal |
| Bare hands scooping dirt ×3 | P1 | ✅ Harvest: Forage, Mud Work; Earth: Sand Movement Short |
| Shovel into dirt ×4 | P1 | ✅ Harvest: Shovel, Dig |
| Grave dug out (final blow) | P1 | ✅ Harvest: Digging Crit (+ Earth: Gravel Pour for the settle) |
| Punch on wood ×3 | P1 | 🟡 Props: Wooden Crate Impact Normal; Harvest: Wood Chop Loose |
| Axe chop ×4 | P1 | ✅ Harvest: Wood Chop Solid; Medieval: Axe Hit |
| Pickaxe on rock / ore ×4 | P1 | ✅ Harvest: Mine Ore, Mine Medium Rock (ringing) |
| Cross splinters / breaks | P1 | ✅ Harvest: Wood Chop Break |
| Tree cracks and falls | P1 | 🟡 Harvest: Wood Chop Break for the crack; no fall or thud (Earth: Large Stones Impact could pass as the thud) |
| Ore vein breaks | P1 | ✅ Harvest: Mining Ore Crit; Earth: Crumbling Rock, Medium Stone Break |
| Tool switch / equip | P2 | ✅ Inv: Equip; Guns: Leather Unholster |

## Loot
| Sound | Pri | Match |
|---|---|---|
| Pick up: bones ×3 (rattle) | P1 | 🟡 nothing rattles; Body: Simple Bone Snap (quiet) or Retro: Stick Hit |
| Pick up: metal goods ×3 | P1 | ✅ Inv: Pick Up Metal, Pick Up Jewlery; Medieval: Coins Grab Table |
| Pick up: wood ×2 | P1 | ✅ Inv: Pick Up Wood |
| Pick up: body (heavy) ×2 | P1 | 🟡 Inv: Pick Up Organic, Pick Up Cloth (layer two) |
| Toss whoosh | P1 | ✅ Air: Air Whoosh Medium |
| Loot lands: bone / metal / wood / body | P1 | ✅ Inv: Drop Stone (bone), Drop Metal, Drop Wood, Drop Organic |
| Stack wobble creak | P2 | 🟡 Props: Door Hinge Creaking Door (quiet, slowed) |
| "Too full" refuse | P1 | ✅ Retro: UI Negative Signal / Bad Button; Inv: Drop Cloth for a dull bump |
| Loot pops out of the grave | P2 | 🟡 Earth: Earth Lift (short); Retro: Platform Bounce |
| Coin stack jingle | P2 | ✅ Medieval: Coins Pick Up Scale, Coins Handle Many; Retro: Coin Pickup |

## The portal
| Sound | Pri | Match |
|---|---|---|
| Portal hum (loop) | P1 | ✅ Magic: Arc Field Loop / Sparkling Wind Loop; Sci-Fi: Gravity Generator Loop |
| Loot drawn in | P1 | ✅ Air: Air Suck, Air Reverse Fast |
| Deposit chime: Power / Metal / Wood | P1 | 🟡 Metal: Medieval Gold Shimmer; Power: Magic Summon Sparkle / Bless; Wood: Retro UI Positive Signal (or pitch one chime three ways) |
| Big deposit | P2 | 🟡 Magic: Mana Break, Divine Restoration |
| The Grasp: pull (loop) | P1 | ✅ Air: Air Ball Spell Loop; Magic: Sparkling Wind Loop |
| The Grasp: catch | P2 | ✅ Air: Air Ball Spell Small |

## The smelter
| Sound | Pri | Match |
|---|---|---|
| Furnace roar (loop) | P1 | ✅ Medieval: Forge Loop |
| Ore / fuel goes in | P1 | ✅ Earth: Gravel Plunge; Steam: Large Steam Engine Stoke |
| Ingot pops out + hiss | P1 | ✅ Medieval: Water Quench, Forge Heat Up |
| Smelter summoned | P2 | ✅ reuse the grave summon; Medieval: Bellows as flavour |

## Minions
| Sound | Pri | Match |
|---|---|---|
| Skeleton rises | P1 | ✅ Body: Body Crackle / Bone Twist + Earth: Earth Lift |
| Skeleton footsteps (clacks) | P2 | 🟡 Retro: Stick Hit, very quiet |
| Skeleton jaw clack | P2 | 🟡 Body: Simple Bone Snap, quiet |
| Zombie groan ×4 | P1 | ❌ no creature voices (Ovani sells separate Voices packs) |
| Zombie shuffle | P2 | 🟡 Earth: Sand Movement Short |

## Graves and night magic
| Sound | Pri | Match |
|---|---|---|
| Grave summoned (rising) ×3 | P1 | ✅ Earth: Earth Lift, Earth Whoosh |
| Grave banished (sinking) ×2 | P1 | ✅ Earth: Sink Hole; Magic: Quicksand Loop (a slice) |

## Night flow
| Sound | Pri | Match |
|---|---|---|
| Nightfall sting | P1 | ✅ Magic: Unholy Bells, Hex, Curse |
| Clock ticking, last 10 s | P1 | ✅ Steam: Time Bomb Tick; Sports: Scoreboard Timer |
| Overtime bell / dawn toll | P1 | ✅ Medieval: Town Bell, Monestary Bell |
| Minions clock off | P2 | ✅ Sports: Whistle Long Blow; Sports: Boxing Bell Fight End |
| Back in the workshop | P1 | ✅ Medieval: Dungeon Door Close Dry |

## The workshop and the Necromancer
| Sound | Pri | Match |
|---|---|---|
| Mailman summoned | P1 | ✅ reuse the green summon |
| Mailman grumble / Necromancer voice | P2 | ❌ no voices |
| Paper unfold / fold | P1 | ✅ Inv: Open Map / Open Journal, Close Map; Inv: Pick Up Paper |
| CONFIDENTIAL stamp | P2 | 🟡 Props: Hole Punch Punching, Stapler Usage Stapling |
| Buy: Power / Metal / Wood | P1 | ✅ Medieval: Coins Drop Scale; Magic: Bless; Retro: UI Positive Signal |
| Can't afford | P1 | ✅ Steam: Metallic Error Button; Retro: Bad Button |
| Node hover tick | P2 | ✅ Steam: Steam UI Click; Props: Switch Clicks |
| Tree open / close | P1 | ✅ Inv: Open Journal / Close Journal, Flip Page Journal |

## Menus and UI
| Sound | Pri | Match |
|---|---|---|
| Hover / click / back | P1 | ✅ Steam: Steam UI Click; Retro: Single Button, UI Double Button; Props: Switch Clicks |
| Slider tick | P2 | ✅ Props: Dial Adjustment Clicks |
| Game saved | P2 | ✅ Props: Pen Clicks / Lens Cap Click |

## Ambience
| Sound | Pri | Match |
|---|---|---|
| Graveyard at night | P1 | 🟡 Air: Eerie Wind Loop / Hollow Wind Low Loop + Medieval: Campfire Crickets Loop (check it has no fire); no owl or crow |
| Workshop | P1 | 🟡 Medieval: Dungeon Drip, Dungeon Stream Loop, Forge Loop (very low); Inv: Brewing Potion for the cauldron; no torch crackle on its own |
| Forest districts | P2 | ✅ Env: Fairy Forest Calm Loop, Windy Field Loop |
| Mine districts | P2 | ✅ Earth: Shifting Cavern Ambience Loop + Medieval: Dungeon Drip |
| Wind gusts ×3 | P2 | ✅ Air: Big Wind Gust, Gust Fast; Medieval: High Mountain Wind Gust |

## Music
Every Ovani track comes as **Main**, **Intensity 1**, **Intensity 2**, and 30 s and 60 s cuts.
So **Night shift = Intensity 1** and **Overtime = Main / Intensity 2** of the *same* track: overtime comes for free.

| Track | Pri | Candidates to audition |
|---|---|---|
| Title theme (cutesy-grim) | P1 | Magical Vol2 Eyes Everywhere; Keys Dark Temple; Magical Vol2 Spell Casting |
| Night shift + Overtime | P1 | Casual Vol2 Beetle March; Magical Vol2 Professor Gum; Magical Vol2 Wand Class; Pirate Hooks and Stumps |
| Workshop / day (cosy) | P1 | Magical Vol2 Owl House; Keys Camp / Starry Night; Lo-Fi Wicker; Jazz Velvet Lounge |
| Win: promotion | P1 | Epic Triumphant; Fantasy Vol4 New World / Hopeful |
| End of demo sting | P2 | Retro Jingle Win; the 30 s cut of the win track |

## Still to find
- **Footsteps:** grass, dirt, stone (P1); forest and gravel (P2); and jump/land.
- **Zombie groans** (P1); the mailman and Necromancer gibberish voices (P2).
- **Ambience bits:** a bone rattle; owl and crow calls for the night loop; torch crackle for the workshop.
- **A tree-fall thud** (P1, partial now).
