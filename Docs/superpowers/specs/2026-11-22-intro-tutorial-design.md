# Intro cutscene and Night 0 onboarding — design

Owner request 2026-11-22: an intro cutscene (car, squirrel, crash, wormhole) and a guided first night that teaches the loop, from the owner's rough script. Designed with the owner in one session. Deadline Nov 30. Status: **draft, awaiting owner approval.**

**No game code, scenes or assets until the owner says the title/save/options work has landed** (spec `2026-11-22-title-save-options-design.md`, plan `2026-11-22-title-save-options.md`). That work is editing `GreyboxHud.cs`, `NightController.cs`, `GameSession.cs`, `PlayerInputAdapter.cs`, the save and the UI files in the same checkout, and this design hooks into all of them.

## Intent

A jam player presses New Shift and, inside about five minutes, learns the whole loop by doing it once: move, dig, pick up, set loot on the portal, break wood, watch dawn take the graves, clean up in overtime, go down the stairs, meet the upgrade-giver. The intro sets up the running gag (you died, and you are now bound by terms you agreed to) before the player touches anything. Returning players can skip all of it and start exactly where the game starts today.

## Goals

- A short in-engine intro (about 20-25 s): driving, a squirrel, a swerve, a crash, a light that grows into a wormhole, arrival in the graveyard.
- Night 0: an untimed, guided night in the real Graveyard scene with the real systems, led by the trainer, **Linda Cryptkeeper-Hale** (Onboarding Coordinator, HR).
- Name entry; the name is used a little afterwards (see Name).
- A skip choice on every New Shift that starts at the Day before Night 1, identical to today's start.
- Plays in both editions (browser demo and full game) at the 60 fps floor.

## Non-goals

- Voice acting. Planned later, out of scope now; lines carry ids so recordings can be attached (see Dialogue).
- Audio of any kind beyond hooks. There is no audio in the game yet; the owner is gathering sounds. Every sound in this doc is a named cue that plays nothing until a clip is assigned.
- Teaching tools, minions, the Grasp, districts, the smelter or the upgrade tree's details. Night 1 onward and the newsletter's Tip of the Night already cover those.
- A resumable mid-tutorial save.
- Replaying the onboarding from Options.

## Anti-goals (failure even if it works)

- Night 1's balance changes. Night 1 stays 46 s and `BalanceTests` stays green untouched. Night 0 is outside the sim.
- The skip and onboarding paths start Night 1 differently (wallet, night index, upgrades). They must be identical apart from the one broken yard tree and the name.
- The tutorial can soft-lock (a step the player can no longer complete).
- A tutorial built on copies of systems, so it drifts from the real game.
- More than two realtime lights in the Graveyard scene, or a frame over 16.67 ms.

## Settled with the owner

| Question | Answer |
|---|---|
| How the car/wormhole is made | **In engine.** KayKit City Builder kit (owner will grab it; Kenney Car Kit / City Kits are on disk as a fallback). Plays in both editions (Claude's call, owner did not object). |
| Skip | On **every New Shift**: "Start with the intro and onboarding?" Yes / Skip. Skip = the Day before Night 1, exactly today's start. |
| Night 0 | The tutorial is Night 0. **No mailman, no newsletter after it**; the mailman starts after Night 1, no changes. |
| Tree | Breaking one yard tree in Night 0 is fine; it stays gone for the run like any broken tree. |
| Trainer | A junior HR hire, **Linda Cryptkeeper-Hale**, calls everyone "hon". The upgrade-giver stays the Necromancer at the counter, now named **Gary**. |
| Company | **Afterlife Necromancer Industries** (full name). Existing copy that says "Necromancer Industries" changes to it. |
| Linda's model | Asset Forge's **corpse-basic** (the half-rotted corpse / the mailman's body), dressed distinctly (see Linda). An AssetForge-made character is a possible art-pass upgrade, not now. |
| Dialogue display | Hybrid: **near Linda, a speech bubble over her head; when you walk away, it moves to a dialogue box at the bottom.** The current objective sits in the existing top-centre prompt. |
| Voice | Recorded voice lines later, out of scope now. |
| Night 0 earnings | **Zeroed** at clock-off with a joke ("training bones, company property"). |
| Name use | Employee of the Night now and then, HR Corner forms "RE: name", Gary once on Night 1, the win line. Not in the HUD, not everywhere. |

## Approaches

1. **Chosen: the intro in its own scene, Night 0 in the real Graveyard scene.** `Intro.unity` is a small car scene sequenced with Unity Timeline (`com.unity.timeline` 1.8.10 is installed); the wormhole hides the async load of `Graveyard`. Night 0 runs on the real clock, generator, graves, loot, portal, breakables, overtime and stairs, driven by a small onboarding director that walks a fixed list of steps and waits on events the game already raises. What it teaches cannot drift from what Night 1 does. Trade-off: it hooks into `NightController`, `GameSession`, the save and the HUD, so it waits for the title/save/options work to land.
2. Rejected: one Timeline for the intro and Night 0, paused at each step. Timeline is good at watching and poor at waiting on a player (a half-dug grave, a branch that rolled away); gating bugs and soft-locks are likely.
3. Rejected: a separate tutorial yard with scripted stand-ins. Isolated from the other session's edits, but it duplicates the yard and teaches the old behaviour the first time a dig or the portal changes.

## The flow

```
Title: New Shift
  → (a save exists?) "Start over? Your current shift will be lost." Yes / No     [title/save/options work]
  → "Start with the intro and onboarding?"  [ Yes, onboard me ]  [ Skip it ]
       Skip → RunRequest.StartNew(...), onboarding off → Graveyard: Day before Night 1 (today's start)
       Yes  → Intro.unity (car → crash → wormhole) → Graveyard with onboarding on → Night 0 → Day before Night 1
```

- The skip question is a second small dialog in the title's menu, after the overwrite confirm, in the same UI Toolkit style.
- `RunRequest` gains an onboarding flag (or a kind) that `GameSession.Awake` reads. With no request (tests, the scene opened directly) nothing changes: no onboarding.
- **Save:** New Shift already writes at once. `SaveData.tutorialDone` is **true** for Skip, **false** while onboarding, and set true when Night 0 ends. Add `SaveData.playerName` (string; default when skipped, see Name). Quitting mid-onboarding: Continue starts at the Day before Night 1 as if skipped, with `tutorialDone` true, the wallet zero and the name as entered (or the default). Claude's call: a one-slot mid-tutorial save is not worth the risk this week. If the onboarding never started the save is identical to a Skip save except the name.
- **In-intro skip:** hold E for about 1 s (a small radial fill and "Hold E to skip", bottom right) skips the car and wormhole and lands at the start of Night 0. Night 0 itself has no skip button; the New Shift choice is the way to skip it. Esc during Night 0 opens the pause menu from the title/save/options work as usual.

## The intro scene (`Intro.unity`)

About 20-25 s, first person from the driver's seat, night, low-poly city street in the game's toon look.

| t (s) | Beat |
|---|---|
| 0-2 | Fade in. Inside the car: dashboard, steering wheel, a small radio display. Driving down a city street, street lamps passing, a few parked cars. |
| 2-8 | The radio display flips through stations as text: "SMOOTH JAZZ 88.1", "STATIC", "SQUIRREL FACTS FM", "STATIC", ... (the tuning sound is a cue). |
| 8-10 | A squirrel runs into the road and freezes in the headlights. |
| 10-11 | The squirrel is surprised: a big "!" pops over it and it hops. |
| 11-12.5 | The wheel turns hard, the camera swings, a tree fills the windscreen. (A tree, not oncoming traffic: softer for the tone, and a nod to the graveyard's dead trees. Claude's call.) |
| 12.5-15 | Cut to black. Crash cue. Hold black. |
| 15-19 | A small pinpoint of light in the middle grows until it fills the screen, rainbow fringes at the edges (swoosh cue). |
| 19-23 | Briefly, flying very fast down a wormhole tunnel. |
| 23-25 | White flash, fade into the graveyard at the stair top, Linda in front of you. |

- **Built with Timeline** in its own scene: a camera track, the car on a spline or animated transform, the squirrel's animation, the radio text, and a full-screen effect for the pinpoint, rainbow fringe and tunnel.
- **The pinpoint/rainbow/tunnel is one full-screen effect** (a URP fullscreen pass or a camera-facing mesh with a shader): a radial mask that grows, chromatic fringe at the edge of the light, and a scrolling tunnel texture. No lights.
- **Load handoff:** at the black cut, `Graveyard` starts loading asynchronously with activation held; the tunnel plays until it is ready (at least its own length), then the scene activates under the white flash. If the load is slow the tunnel loops. Night 0's nightfall (staged, `IsNightReady`) runs under the flash and fade.
- **Lights:** at most two realtime lights in the intro scene (for example the car's headlight cone and one street/moon light). Street lamps glow through emission and `GlowDecal`, like the yard. It must hold 60 fps in both editions.
- **Art:** the KayKit City Builder kit (CC0) goes through AssetForge as a batch like the other KayKit waves (`kaykit-city-wave1`), at the scale the batch sets; Kenney Car Kit / City Kits (CC0, on disk) are the fallback. The car interior is a few simple pieces (dashboard, wheel, seat edge, windscreen frame) in the palette. The squirrel is Zenthrall Games' Eastern Grey Squirrel (see Open items for its licence).
- **Browser size:** the intro adds only meshes and textures from kits already in the palette style; no video.

## Night 0

Night 0 runs in the real Graveyard scene on the real `NightClock`, with these differences, all applied only while onboarding is on:

- **One grave, fixed:** a shallow grave on a fixed yard plot (one of the 12 opened plots near the stair-top-to-portal walk), with its wooden cross. Its loot is fixed: **a Bone and a coin** (the existing shallow-grave coin `LootDef`), not rolled, and the dig does not move any pity roll.
- **No timer** on screen and none running until the Dawn step. No minions (none are owned), no districts.
- **Wallet zeroed** at clock-off: current, lifetime (win progress) and per-night totals all back to zero, so Night 1 starts with exactly what Skip starts with.
- **The night does not count:** after Night 0 the clock's night index is such that the next night is Night 1 (newsletter issue 1, Night 1's 46 s timer, Night 1's onboarding copy).
- **No Report phase, no mailman:** going down the stairs ends Night 0 and goes straight to the Day.
- **The tree:** the nearest dead sapling to the grave (about 8 s bare-handed, 2 Dead Branches). It stays broken for the run and is saved like any broken tree.
- **Graves vanish at dawn** using the normal overtime path (`ClearGraves`, the banish effect, the overtime prompt).
- **Linda is not workable, not pickable, has no collider the player can get stuck on**, and is ignored by grave placement and the NavMesh.

### Steps

Each step shows its objective in the top-centre prompt (the `OvertimePrompt` UI the stairs line uses) and puts a **marker** on its target: a green bobbing arrow (emissive material, no light) over it, plus the `GlowDecal` pool under it; loot targets also get the `LootCue` focus look. Each step completes on an event the game already raises (or a small new one where noted). Linda's lines for each step are under Dialogue.

| # | Step | Objective prompt | Completes when |
|---|---|---|---|
| 1 | Arrival and name | (none) | The name is confirmed. |
| 2 | Terms | (none) | The clipboard lines are read through. |
| 3 | Walk over | "Walk over to Linda" | The player is within ~3 m of the grave. (WASD and the mouse are taught by this prompt; sprint is mentioned in a line.) |
| 4 | Dig | "Hold the left mouse button to dig" | `Grave.Opened` for the tutorial grave. |
| 5 | Pick up the bone | "Press E to pick up the bone" | The bone is in the player's stack (`CarryStack.Changed`). |
| 6 | Deposit | "Set it on the portal's base" | `Portal.Deposited` includes the bone. |
| 7 | The coin | "Now the coin" | `Portal.Deposited` includes the coin. (Picking both up first and depositing together also completes 5-7.) |
| 8 | The cross | "Punch the cross" | `Breakable.Broke` for the tutorial grave's cross. |
| 9 | The tree | "Punch the dead tree" | `Breakable.Broke` for the tutorial tree. |
| 10 | Wood | "Take the wood to the portal" | `Portal.Deposited` has taken the Splintered Cross and one Dead Branch. One branch is left lying on purpose (Linda says not to carry it yet). |
| 11 | Dawn | (Linda: "Now watch this") | The timer appears, runs a short countdown (about 5 s), and the clock goes to Overtime: the grave banishes, the overtime prompt shows. |
| 12 | Clean up | "Clean up after yourself: take the last branch to the portal" | The last branch is deposited (or nothing is left lying: `HaulLeft` reaches zero). |
| 13 | Clock off | "Return to the crypt to end your shift" (the normal overtime prompt) | Linda teleports away (the summon beam). The player walks down the stairs: `workshopZone` ends Night 0. |
| 14 | Meet Gary | (none) | Linda appears beside the counter (summon beam), says her lines, vanishes. The Day before Night 1 begins: the normal Day prompt "Climb the crypt stairs to start Night 1". |

- **The stairs before step 13** (owner): an **invisible wall** at the stair top blocks the way down during Night 0 until the Clock off step. Walking into it makes Linda say "Not yet, hon." (in the bubble or box, with a short cooldown so it doesn't repeat every frame). It is removed at step 13. It must not affect grave placement or the NavMesh (no minions in Night 0, but keep it off the baked sources anyway).
- **Where Linda stands** (Claude's call): she arrives at the stair top in front of the player (steps 1-2), then teleports with the summon beam to stand beside the grave (step 3; the prompt and arrow point at her there), to the portal's side for steps 5-7, beside the cross and tree for 8-10, back by the grave for Dawn, then away (13) and beside the counter (14). She never walks; teleports are her movement.
- **E and dialogue** (Claude's call): Linda's lines never need E while a step uses E. Step lines auto-advance (after their typing ends plus about 2.5 s, or when the step completes); E or a click only finishes the typing early. Only the arrival lines (steps 1-2) and the Gary lines (14) wait for E, and nothing else uses E there: at step 14 Linda stands outside `shopZone` and the shop is locked until she vanishes.
- **The last branch** (Claude's call): the portal is not changed. If the player carries both branches in at step 10, Linda has a line for it ("Oh, keen. I'll drop one myself.") and the director knocks one loose Dead Branch off her clipboard onto the ground near the grave before Dawn, so the clean-up step always has something to haul. If something else is lying around at Dawn instead, that counts too.
- Steps wait for the player; nothing times out. If something leaves a step impossible (the bone rolled into a pit it can't leave, a branch fell off the map), the director re-spawns that item at its marker. **No soft-locks** is a test (see Testing).
- Order is enforced loosely: doing a later thing early (breaking the cross before digging) is fine; the director marks that step done and skips it when it comes up.
- Stamina, tools and the Grasp behave normally (the player has none of the upgrades).
- **Downstairs:** after step 14 the Day is exactly the skip start: the same wallet (zero), no upgrades, night index pointing at Night 1, `tutorialDone` true, the save written.

## Linda

- **Model:** `PF_CorpseBasic` (Asset Forge's corpse-basic, rigged; the mailman's body), built into a game wrapper prefab `PF_Linda` by an editor setup like `MailmanSetup`.
- **Not the mailman's twin** (Claude's call, owner may change): her own palette variant with the clothes as a dusty mauve cardigan (the mailman keeps navy); simple-shape props in the palette: cat-eye reading glasses, a lanyard with an ID badge, a clipboard, a hair bun; she stands upright, a touch taller, the clipboard held in front.
- **Animation:** an idle, a talk loop while a line types, a clipboard flip for the terms beat, a wave goodbye. KayKit's character animations work on this rig (they posed the baked corpse). If a clip does not retarget well, she stands in idle; that is acceptable.
- **Teleport:** `GraveSummon.Appear/Banish` with the green summon material, like the mailman ("teleports away like the graves").
- She turns to watch the player (like the mailman's `Watch`).
- An AssetForge-made Linda is a possible art-pass upgrade if a day frees up; not in this plan.

## Dialogue

- **Near Linda** (within about 5 m and she is on screen): her line in a **speech bubble over her head**, in world space, facing the camera.
- **Away from her:** the line moves to a **dialogue box at the bottom of the screen** with her name.
- Either way the line types out (about 40 characters a second); E or a click finishes typing, then E advances lines that need advancing. Lines tied to a step stay up until the step changes. The player can always move while she talks (except during the name sticker).
- Fonts: IM Fell English for the line, Creepster for her name (the owner's fonts).
- UI Toolkit, like `OvertimePrompt` and the report paper, on the same panel. Nothing allocates per frame; text is set only when a line changes.
- **Every line has an id** (`linda.arrival.01`) and an optional audio clip slot, so recorded voice can be attached later without code changes. A per-letter "blip" cue is a hook (nothing plays until a clip is assigned).
- **Name entry:** a "HELLO my name is" sticker in the middle of the screen: a text field, up to 16 characters, letters, digits and spaces; Enter or a button confirms; blank confirms the default. Mouse unlocked while it is up, re-locked after (`InputGate`).

### Lines (draft copy; the owner's script lines kept, tidied)

Arrival (step 1-2):
- "Welcome to Afterlife Necromancer Industries! What should be put on your nametag?"
- (name sticker)
- "OK, {name}, now let's see here... which terms did you agree to..." (clipboard flip)
- "Aaah, the World Takeover Apprenticeship! Good choice. Let's begin your onboarding."
- "I'm Linda, Onboarding Coordinator. Hon, I've done this four thousand times, so just follow the glowing arrow."

Walk (3): "Come on over here, hon. WASD to walk, Shift if you're in a hurry. Nobody here is in a hurry."

Dig (4): "This is a grave. Hold the left mouse button to dig it up. Bare hands for now; tools are a perk."

Bone (5-6): "A bone! Press E to pick it up, then set it on the portal's base over there. The portal takes everything."

Coin (7): "And the coin. Metal's for tools. The portal takes that too. The portal takes everything."

Cross (8): "That cross is wood, hon. Punch it."

Tree (9): "See that dead tree? Also wood. Also punchable. It won't grow back, so no pressure."

Wood (10): "Wood goes in the portal too. Leave that last branch where it is, I'm making a point."

Dawn (11): "Now watch this." ... "When the night ends, the graves go back where they came from. Every night, the dead get a fresh start."

Clean up (12): "But anything you dug up is still lying around. You can stay to clean up after yourself. Go on, that branch."

Clock off (13): "Lovely. Head down the stairs to end your shift. Anything you're still holding when you go down is lost, so don't." (she teleports away)

Meet Gary (14):
- "That over there is Gary. He'll help you grow your abilities. Go back up the stairs when you're ready for your next shift."
- "Oh, and tonight's haul? Training bones, hon. Company property."
- "And that completes your onboarding. Congratulations! We look forward to our future together." (she vanishes)

## Name

- Stored in `SaveData.playerName`. Skipped or blank: the default **"Intern #4471"** (Claude's call; a fixed number keeps seeded copy reproducible).
- Used in: **Employee of the Night** sometimes names the player (a pool entry, e.g. "This week's Employee of the Night: {name}! There were no other nominees."); **HR Corner** forms say "RE: {name}"; **Gary** once, the first time the shop opens in a run (the Day before Night 1, on both paths): "Ah. {name}. Linda's new one." as a line in the upgrade tree's header, shown until the shop closes, then never again (a `SaveData` flag, e.g. `garyGreeted`; Claude's call); the **win line**: "Congratulations on your promotion, {name}. You are now also dead."
- Not in the HUD or the tips. The newsletter stays seeded: the name is substituted into strings, it does not change picks.
- Options: changing the name is not in this plan (owner did not ask); the default can be kept.

## Copy edits

- "Necromancer Industries" becomes "Afterlife Necromancer Industries" everywhere it appears (the newsletter, the Free Trial lines, the mailman's text, any UI). Fitting check: `ClockOffTests.Report_FitsTheScreen_720pTo1440p` still passes.
- The Necromancer is named **Gary** where the copy names him (the counter hint can stay "E — trade with the Necromancer", or become "E — trade with Gary": Claude's call is "E — talk to Gary").
- Night 1's onboarding copy ("Welcome aboard! Your onboarding is complete...") stays; it reads right for both paths.

## Constraints

- Unity 6000.3.8f1, URP, new Input System. Gameplay code never reads `Keyboard`/`Mouse`; the director uses events and verbs, and input for E/hold-E comes through `PlayerInputAdapter` (or the HUD) like everything else.
- Two realtime lights in the Graveyard scene (lantern and portal; the workshop light swaps as today). Markers and Linda add none.
- 60 fps floor; nothing new allocates per frame; no `FindObjectsByType`, LINQ or string formatting in per-frame paths.
- Statics: anything new and static gets a `ResetStatics` and a line in `SceneStatics`.
- Deterministic RNG: Night 0 draws nothing from `NightRng` streams that would change Night 1 (or, if the generator must draw, Night 1's streams are re-derived from the seed as today, so Night 1 is the same on both paths).
- Art through AssetForge; never approve a checkpoint or spend money without the owner's yes.
- Nothing committed unless the owner asks.

## Testing

- **Paths match:** a PlayMode test runs New + Skip and New + onboarding (driven through Night 0 by verbs) on the same seed and compares the Day before Night 1: wallet (current and lifetime), owned nodes, night index, pity, and then Night 1's layout and dug loot (the `SaveSceneTests` fingerprint). Only the broken tree and the name may differ.
- **No soft-locks:** each step's target can be lost (item thrown off the base, into a pit, out of reach) and the director restores it.
- **Night 0 ends cleanly:** no mailman, no report, the save has `tutorialDone` true and the name.
- **Quit mid-onboarding:** Continue lands at the Day before Night 1 as Skip would.
- **No request:** opening the Graveyard scene directly and every existing test behave exactly as today.
- **Balance:** `BalanceTests` untouched and green.
- **Perf:** the intro scene and Night 0 hold under 16.67 ms per frame on the Windows bench machine and in the browser build.
- Review shots: the intro's key frames, Linda (bubble and box), the name sticker, each step's marker.

## Left to the builder

- How the director is structured (a plain-C# step list with EditMode tests is expected), and where the onboarding flag lives on `RunRequest`.
- How the generator is told "one fixed grave, fixed loot" for Night 0, and how the clock runs untimed then counts down at Dawn.
- The tunnel effect's exact technique, the Timeline's exact timings, the car's route.
- Bubble/box switch distances and hysteresis, arrow size and bob.

## Open items

- **The squirrel (owner, 2026-11-22): Zenthrall Games' Eastern Grey Squirrel** from the free [PSX Woodland Wildlife Free Sample](https://zenthrall.itch.io/psx-woodland-wildlife-free-sample): 1,738 tris, 256 px texture, rigged, 10 in-place clips (Idle, Hop, Run, Jump, Climb, Eat, Sit, Sniff, Alert, Death), FBX/GLB/Blend, 1 unit = 1 m. The surprise beat is Alert + Hop with the "!" pop. Licence: free for commercial use; the model files may not be redistributed, so the raw download lives in a git-ignored folder (like `_ThirdPartyPaid`), not the public repo; credit optional, give it anyway in the credits ("Wildlife by Zenthrall Games"). It goes through AssetForge's flat-palette style so it matches the toon look. The owner has downloaded it: `%USERPROFILE%\Desktop\Game Dev Assets\Zenthrall_PSX_Woodland_Wildlife_FREE_Sample\` (the zip and its `LICENSE.txt`, 2026-11-22); copy both into the git-ignored source folder before AssetForge.
- **Future possibility (owner):** Pulsar Bytes' [Low Poly Mammal: Squirrel](https://assetstore.unity.com/packages/3d/characters/animals/mammals/low-poly-mammal-squirrel-128985) on the Unity Asset Store ($12, rigged, 24 animations, 3 styles) if the Zenthrall one doesn't hold up.
- **KayKit City Builder kit:** the owner is grabbing it; until it is in, the Kenney kits are the fallback.
- **Sounds:** radio tuning, squirrel squeak, tyre screech, crash, swoosh, tunnel rush, Linda's blip, teleport. Hooks only until the owner's sounds arrive.
