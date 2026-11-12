# Handoff: 2026-11-09 (scaffold + greybox pass 1)

## Done
- Scaffold: runtime/editor/test asmdefs, core systems (StatSheet, PowerBank, RNG streams, NightClock, UpgradeService), data SOs, gameplay MonoBehaviours, temporary IMGUI HUD. See `CLAUDE.md` for the architecture rules.
- Removed the URP template's TutorialInfo/Readme. Ignored `Assets/_ThirdPartyPaid/`. Turned on Run In Background in Player Settings.
- Content via **Graveyard Shift → Create Default Content**: 3 loot types (Bones / Gold Tooth / Cursed Trinket), 3 grave types (Shallow t0, Plain t1, Family Plot t2), and 10 upgrades across all 5 branches.
- Scene via **Graveyard Shift → Build Greybox Scene**: `Assets/_Game/Scenes/Graveyard.unity`, the only scene in Build Settings.

## Verified (Unity 6000.3.8f1, driven through MCP)
- 30/30 EditMode tests pass.
- Night 1 starts with 12 graves and a baked NavMesh.
- `PlayerVerbs.Dig` raycast → grave opens → loot pops and lands → walking over it collects it → the portal deposits it → Power +1.
- Dawn → report (graves/deposited/lost correct) → shop purchases apply stats → night 2 has 16 graves plus 1 digger and 1 hauler. Skeletons dig, collect, haul and deposit.
- Stress: 32 graves + 10 skeletons, 750 frames in about 1.7 s wall time in the editor (about 2.3 ms/frame, rendering included). This is **not** a WebGL measurement.

## Fixed during the playtest
- Scene builder lost the GameConfig reference (an asset loaded before `NewScene` gets unloaded).
- A digger that filled up on its way to a grave kept digging; it now goes and deposits first.
- The loot arc lands about 2 m from where you dig, outside the 1.4 m pickup radius. The player's pickup radius is now 2.4 m.
- The first-person carry stack covered the view. Carried items are now scaled to 0.55, and the anchor sits lower and to the right.
- The lantern blew out the stack, so it moved to the off-hand. The portal is now an emissive egg instead of an edge-on disc.

## Not verified / open
- **Not played by a human yet**: mouse feel, sensitivity, the sway spring and HUD layout are all untested by hand. Please play for 10 minutes.
- **No WebGL build yet.** The week-1 exit criterion is a WebGL stress build (F3 in a dev build).
- No PlayMode tests. Gameplay was only verified through scripted MCP sessions.
- Balance hasn't been tuned. 5 diggers clear the yard fast. Night-1 earnings with 12 graves of mostly bones are roughly 15–25 Power, so Bigger Sack (10) and Sharper Shovel (15) are the first buys. Build the progression sim before tuning further.
- Portal emission has no bloom yet (the art week adds a URP Volume with Bloom).
- Gamepad look scale is a guess (`stickLookScale`).

## Suggested next steps
1. Play it yourself, then decide on dig feel (hold-to-dig speed, camera shake, dirt particles).
2. WebGL dev build with F3 stress, measured in Chrome.
3. Progression sim (a headless greedy buyer over `UpgradeService` + `PowerBank`) to hit the pacing targets.
4. Initial git commit, then the GitHub repo (nothing is committed yet).
