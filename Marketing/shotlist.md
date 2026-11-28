# Shot list

States: **N1** = Night 1 (nothing bought), **D** = the demo at its cap, **F** = the full late game (`MarketingStates`).
HUD: **off** for wides and screenshots; **on** for first-person gameplay (filmed after the owner's fixes; HUD capture route TBD, see the note at the end).
Camera numbers are filled in after the scouting stills (`Marketing/captures/scout/`).

## Screenshots (Task 3)
| # | id | State (itch / Steam) | What | Camera |
|---|---|---|---|---|
| 1 | SS_stairtop | D / F | Stair top at nightfall: the yard, the lantern avenue, the portal at the far end | eye height at the stair top, looking north |
| 2 | SS_portal | D / F | Close on the portal: loot spiralling in, minions setting stacks on the dais | low, 9 m out, slightly off-axis |
| 3 | SS_dig_fp | N1 or D / F | First person mid-dig, mound sinking, a skull surfacing (view-model on, HUD off) | player camera |
| 4 | SS_carry_fp | D / F | First person carrying a tall wobbling stack toward the portal | player camera |
| 5 | SS_rise | D / F | Skeletons rising out of the ground (summon VFX) | low, close, at nightfall |
| 6 | SS_busy | D / F | The busy yard: diggers, zombie haulers with stacks on their heads | high three-quarter |
| 7 | SS_workshop | D / F | The workshop: Gary at his counter | in the doorway |
| 8 | SS_newspaper | D / F | The Daily Grind on screen | the report panel |
| 9 | SS_district | D / F | A district with loggers or miners | over the fence |
| 10 | SS_smelter | - / F | The smelter burning | front three-quarter |

## Trailer shots (Task 5; ids match the edit lists)
| id | State | Trailers | What | Notes |
|---|---|---|---|---|
| W_yard_dusk | N1 | recruitment | calm wide drift over the yard, graves summoning in | slow, high |
| W_stairtop_push | D/F | recruitment, growth | push from the crypt door down the lantern avenue to the portal | eye height to 3 m |
| W_lonely_grave | N1 | growth | one worker, one grave, a near-empty yard | wide, the player as a small figure |
| W_rise / W_rise_close | D/F | all | skeletons rising at nightfall | low, close; slow motion option |
| W_minions_dig | D/F | growth | interns digging graves | side track |
| W_zombies_haul | D/F | recruitment, growth, spooky | zombies carrying stacks on their heads to the portal | side dolly following them |
| W_district_open | D/F | recruitment, growth | crane up over a fence into a working district | |
| W_portal_flood | F (D for demo) | growth | the portal swallowing a flood of loot | low, long lens |
| W_busy_top | D/F | growth | bird's-eye over the busy yard | top-down, slow rotate |
| W_busy_yard / W_busy_full | D / F | recruitment, spooky | the busiest yard | high three-quarter |
| W_yard_dusk_busy | D/F | growth | the widest, busiest shot before the title | high, pull back |
| W_logger / W_smelter | D / F | growth | a logger at work / the smelter burning | |
| W_workshop_gary | any | recruitment, spooky | dolly toward Gary at his counter | workshop light on |
| W_fog_headstone | N1 | spooky | macro on a headstone in fog, moonlight | |
| W_moon_sky | any | spooky | slow tilt up to the moon | |
| W_portal_fog | N1 | spooky | the portal's glow through fog, long lens | |
| W_mound_twitch | N1 | spooky | a mound at summon time, close | |
| W_skeleton_cheerful | D | spooky | a skeleton carrying bones to the portal, follow cam | |
| UI_tree | any | recruitment | the upgrade tree open at the counter | UI Toolkit panel into a RenderTexture |
| UI_newspaper | any | recruitment, spooky | the newspaper | ReportShotTests route |
| FP_dig / FP_dig_bare | N1/D | all | first-person digging | HUD on (after fixes) |
| FP_carry | D | recruitment, growth | first-person carrying a stack | HUD on |
| FP_deposit | D | recruitment, growth | setting the stack on the portal | HUD on |
| BUTTON_smallprint | any | recruitment | the newspaper's small print with the stamp | |
| BUTTON_topple | D | growth | a stack toppling off a zombie's head | |
| BUTTON_mailman | any | spooky | the zombie mailman arriving | workshop |

## HUD capture note
The HUD is IMGUI (`GreyboxHud.OnGUI`), which draws into the game view, not into a camera's RenderTexture, and batch mode has no game view. Batch only (the MCP bridge is off), so HUD-on shots need another route: candidates are rendering the HUD's own textures/strings in a capture overlay, or a non-batch editor run with `ScreenCapture`. Decide before filming the FP shots.
