# Playtest 3 Bugs and HUD Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Fix the seven bugs from the owner's night-6 playtest and turn the HUD's text labels and debug lines into a game HUD.

**Architecture:** Gameplay rules change at their seams (`PlayerVerbs` for the hands rule, `InputGate` for the cursor); visuals change in the editor builders that generate them (`Atmosphere`, `CryptWorkshop`, `ViewModelSetup`, `MinionSetup`, `DistrictKit`) and the scene is rebuilt, never hand-edited. New models (three Resource Bits icons, one Forest Nature tree) come in through AssetForge in one batch at the start, because its checkpoint waits on the owner.

**Tech Stack:** Unity 6000.3.8f1, URP, UI Toolkit + IMGUI (`GreyboxHud`), NUnit EditMode/PlayMode, AssetForge.

**Spec:** `Docs/superpowers/specs/2026-11-21-playtest3-fixes-hud-design.md`

## Global Constraints

- 60 fps floor: `LateGameStress_EverythingUnlocked` p99 and max ≤ 16.67 ms; no string building, LINQ or `FindObjectsByType` in per-frame paths; `GreyboxHud` lines stay cached.
- Two realtime lights only (player lantern, portal/workshop swap). No new lights.
- AssetForge for every model (`%USERPROFILE%\Desktop\Game Projects\AssetForge\AGENTS.md`); never approve a checkpoint — the owner approves; no project-local art scripts; palette append-only.
- StatId append-only (no new stats expected).
- The scene is generated: change `GreyboxSetup`/`Atmosphere`/`YardDressing`/etc. and rebuild (`Graveyard Shift/Build Greybox Scene`), don't hand-edit `Graveyard.unity`.
- Unity: no batch mode while an editor has the project open; one Unity process on this project; never touch other projects' Unity processes; set `UNITY_MCP_DISABLE_BATCH=1` for batch runs; never `-nographics` for captures. With the editor open, run tests by reflection over the Unity MCP (see CLAUDE.md "Agent verification via Unity MCP").
- Never commit `ProjectSettings/ProjectSettings.asset`, `Assets/_Recovery*`, AssetForge `forge.toml`. Commit messages end with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`. Commit locally per task; push only when the owner asks.
- The dig feel (stroke, `StrikeEffects` dirt colour/arc) stays parked; Task 4 fixes the pit's dirt *render*, not the strike spray.
- Copy: "Switch to hands (1) to pick up" (exact).
- Icons: `Gem_Medium` = Power, `Iron_Bar` = Metal, `Wood_Log_A` = Wood (KayKit Resource Bits 1.0 EXTRA, `%USERPROFILE%\Desktop\Game Dev Assets\KayKit\KayKit_ResourceBits_1.0_EXTRA.zip`).

## Review Focus

1. Player holding a tool presses E aimed at nothing with a full stack — must not toss (the stack is in the hands). Test in Task 2.
2. Player switches to a tool while the Grasp (F) is pulling loot — pulled loot drops, as on letting go. Test in Task 2.
3. Overtime begins while the player stands near loot — loot cue/glints rise to full strength on the first Overtime frame and stay there to clock-off; the next night starts dim. Test in Task 9.
4. Cursor after closing the shop/report/settings with Esc vs E, and after alt-tab back — locked and hidden without a click in the Windows build. Test in Task 3.
5. Minions at all three walk speeds (intern 2.4, zombie 2.6, specialists 3, plus Brisk boosts) — stepping, not gliding. Test in Task 6.

---

### Task 1: AssetForge batch — resource icons and the Deadwood dressing tree

**Files:**
- Create: `ArtPipeline/batches/kaykit-resources-wave1.toml` (Gem_Medium, Iron_Bar, Wood_Log_A, and one gnarled/dead tree from `KayKit_Forest_Nature_Pack_1.0_FREE.zip` that is not used by any `Node_*` prefab and reads clearly different from `Node_DeadSapling/DeadTreeMedium/DeadTree/AutumnPine`)
- Output (by AssetForge): `Art/Models/*`, `Art/Prefabs/PF_Res_Gem`, `PF_Res_IronBar`, `PF_Res_WoodLog`, `PF_Dressing_ForestTree` (names per AssetForge's conventions; record the actual names in the report)

**Interfaces:**
- Produces: the four forge prefabs above, consumed by Task 7 (dressing tree) and Task 8 (icons).

- [ ] **Step 1:** Read AssetForge `AGENTS.md` in full; unzip the needed source files into a new empty folder under `ArtSource/` (untrusted-download rule: no scripts run from inside it).
- [ ] **Step 2:** Write the batch file following the existing `kaykit-*-wave1.toml` batches (scale ×0.553 for props as in the goods wave; the tree at the forest wave's scale).
- [ ] **Step 3:** `forge run` to the style checkpoint. STOP: report the `renders/style_sheet.png` paths to the controller, who shows the owner. Do not approve.
- [ ] **Step 4 (after the owner's yes, controller relays):** `forge approve`, `forge run` to import; confirm the prefabs exist and open in Unity without errors.
- [ ] **Step 5:** Commit the batch file, models and prefabs (not `forge.toml`).

The controller dispatches Tasks 2-6 while this task waits on the owner; Tasks 7-8 wait for it.

### Task 2: Hands-only loot verbs

**Files:**
- Modify: `Assets/_Game/Scripts/Gameplay/Player/PlayerVerbs.cs` (`PickUp`, `Interact`, `Toss`, `Pull`)
- Modify: `Assets/_Game/Scripts/UI/GreyboxHud.cs` (loot hint)
- Test: `Assets/_Game/Tests/PlayMode/LootCueTests.cs`

**Interfaces:**
- Produces: `public const string NeedHandsLine = "Switch to hands (1) to pick up";` and `public bool HandsFree => <current Equip> == Equip.Hands;` on `PlayerVerbs`; `public float LastNeedHandsAt { get; private set; }` (Time.time of an E refused for a tool, like `LastRefusedAt`).

- [ ] **Step 1: Failing tests** in `LootCueTests`:
  - `EWithAToolRefusesLoot_AndSaysSwitchToHands`: buy the Garden Spade, `Select(Equip.Dig)`, aim at fitting loot, `Interact()` → false, stack count unchanged, `LastNeedHandsAt == Time.time`; HUD loot hint equals `NeedHandsLine`.
  - `EWithAToolAimedAtNothingDoesNotToss` (Review Focus 1): stack of 2, tool selected, aim at sky, `Interact()` → false, stack count 2.
  - `GraspWithAToolDoesNothing_AndSwitchingDropsPulled` (Review Focus 2): Grasp learned, hands, `Pull(dt, true)` until one item is in flight, `Select(Equip.Dig)`, `Pull(dt, true)` → `IsPulling` false and the item is loose again.
  - `EWithHandsStillPicksUp`: existing behaviour unchanged with `Equip.Hands`.
- [ ] **Step 2:** Run → the first three fail.
- [ ] **Step 3:** Gate `PickUp`, `Interact` (both pick-up and toss branches) and `Pull` on `HandsFree`; minions and `CarryStack` unaffected. `GreyboxHud`'s loot hint shows `NeedHandsLine` for 1.5 s after `LastNeedHandsAt`, and while aiming at loot with a tool (cached string, no per-frame building).
- [ ] **Step 4:** Run `LootCueTests` + `ClockOffTests` → pass. Also re-run the playtest bot tests if they press E with a tool; fix the bot to select hands first.
- [ ] **Step 5:** Commit.

### Task 3: Cursor locks itself when no screen needs it

**Files:**
- Modify: `Assets/_Game/Scripts/Gameplay/Player/GameSettings.cs` (`InputGate`)
- Modify: `Assets/_Game/Scripts/UI/GreyboxHud.cs:107-114`
- Test: `Assets/_Game/Tests/EditMode/InputGateTests.cs` (create)

- [ ] **Step 1: Diagnose** in the Windows build (`ReleaseBuilds.BuildWindowsFull`) and the editor: close the shop (E and Esc), the report, settings, and alt-tab back; record when the cursor stays free or visible and why (e.g. `ApplyCursor` only sets lock when the state differs while the OS dropped it on focus loss; the paper's UI Toolkit panel keeping it; `Cursor.visible` ordering). Write findings in the report.
- [ ] **Step 2: Failing EditMode test** for the decision as plain C#: `InputGate.WantsLock(bool blocked, bool focused)` → true only when not blocked and focused; and `InputGate.ShouldReapply(CursorLockMode current, bool wantsLock)` → true when wantsLock and current != Locked (every frame, not only on a state change).
- [ ] **Step 3:** Implement; re-apply the lock every frame it's wanted and on `OnApplicationFocus(true)`; keep the click re-request for WebGL (browser rule). Cursor hidden whenever locked.
- [ ] **Step 4:** Tests pass; re-check the four cases of Review Focus 4 in a Windows build and note results in the report.
- [ ] **Step 5:** Commit.

### Task 4: Dug dirt stays dirt-coloured

**Files:** diagnosis decides; likely `Assets/_Game/Editor/YardDressing.cs` (`GraveSet`: `Plot/DirtFill`, `PitWall*`, `PitFloor`) and/or `Assets/_Game/Scripts/Gameplay/Grave.cs` (`DirtLevel`)
**Test:** `Assets/_Game/Tests/EditMode/GraveDigTests.cs`

- [ ] **Step 1: Reproduce and diagnose:** dig a shallow and a plain grave stroke by stroke (`Grave.ApplyDig`), render the player camera after each blow (CLAUDE.md MCP recipe), find the blow where it turns black and why (fill below the stencil opening showing the black pit floor/walls, outline hull, lighting/shadow on the fill, material swap). Save shots `Review/playtest3/dig_before_*.png`.
- [ ] **Step 2: Failing test** pinning the cause (e.g. `DirtFill_UsesTheDirtMaterialAtEveryLevel`, or pit wall/floor colour within N of the dirt colour) — name it after the root cause found.
- [ ] **Step 3:** Fix in the builder; rebuild prefabs and scene.
- [ ] **Step 4:** Test passes; shots `Review/playtest3/dig_after_*.png` at 1..8 blows show brown dirt to the floor. `GraveDigTests` all pass.
- [ ] **Step 5:** Commit.

### Task 5: No yellow haze at the top of the crypt stairs

**Files:** `Assets/_Game/Editor/Atmosphere.cs` and/or `Assets/_Game/Editor/CryptWorkshop.cs` (stairwell glow decal, `CryptLights` doorway glow)

- [ ] **Step 1: Diagnose:** render from the owner's two viewpoints (stair top looking down; stair top looking at the crypt door, overtime) and toggle candidates (stairwell `GlowDecal`, doorway warm glow, hanging lanterns' halos, the workshop light leaking up while y > -1.5) to find which makes the yellow haze filling the stairwell and doorway. Shots `Review/playtest3/stairs_before_*.png`.
- [ ] **Step 2:** Remove or tone down the culprit (keep the doorway lanterns' own glow; no new lights). If it is the workshop light, fix the swap threshold.
- [ ] **Step 3:** Rebuild; shots `stairs_after_*.png` from the same views. Run `ClockOffTests` (light swap) → pass.
- [ ] **Step 4:** Commit.

### Task 6: Minions hold tools in hand and walk properly

**Files:** `Assets/_Game/Editor/MinionSetup.cs`, `Assets/_Game/Scripts/Gameplay/Minions/MinionAnimator.cs`, `Art/Animations/AC_Minion` (regenerated by `MinionSetup`)
**Test:** `Assets/_Game/Tests/PlayMode/MinionAnimTests.cs` (create)

- [ ] **Step 1: Diagnose the slide:** in Play mode log `Animator` Speed parameter, current state and normalized time for a walking intern, zombie and digger over 3 s; check the blend tree thresholds vs agent speeds (2.4/2.6/3), clip loop time, root motion, and whether `Awaken`/`HoldFor` leaves a layer stuck.
- [ ] **Step 2: Failing test** `WalkingMinion_PlaysItsWalkCycle` (Review Focus 5): spawn each role, send it 10 m, assert after 1 s the animator is in the locomotion state, Speed ≥ 0.5 × agent speed, and normalized time advanced by ≥ 0.5 over 1 s (it cycles).
- [ ] **Step 3: Fix** the cause; **re-seat tools**: shovel, axe (`PF_Goods_Axe`) and pick (`PF_Tool_Pickaxe`) parented to the right hand bone with grip offsets measured from each model so the haft sits in the closed hand, blade out and forward (screenshots 3-4 show the tool floating upright beside the hand). Same for `PF_Intern` (rogue rig).
- [ ] **Step 4:** Test passes; shots `Review/playtest3/minion_{intern,digger,logger,miner}_{walk,work}.png` from the side and from behind-above (the owner's view).
- [ ] **Step 5:** Commit.

### Task 7: Deadwood Thicket dressing trees — inert and distinct

**Files:** `Assets/_Game/Editor/DistrictKit.cs` (forest dressing), `Art/Prefabs/Districts/*` (rebuilt)
**Test:** `Assets/_Game/Tests/EditMode/DistrictPlotTests.cs`
**Interfaces:** Consumes Task 1's `PF_Dressing_ForestTree` (actual name from its report).

- [ ] **Step 1: Diagnose** what makes dressing trees "interactable" (a `Breakable` on dressing, the HUD naming any collider, or the player mistaking them for nodes) — note in report.
- [ ] **Step 2: Failing test** `NoDistrictDressing_IsWorkable`: for every district prefab, no `Breakable`/`IWorkTarget` under `Dressing`; and `ForestDressingTrees_DoNotUseNodeModels`: no renderer under a forest's `Dressing` shares a mesh with any `Node_*` prefab.
- [ ] **Step 3:** Swap Deadwood Thicket's (and any forest's) dressing trees to the new model, keep their trunk colliders; rebuild the kit (`Build District Kit`, `FitNodeCounts`) and scene.
- [ ] **Step 4:** Tests pass incl. `EveryForestAndMine_SpawnsItsWholeNodeCount`; shot `Review/playtest3/deadwood_*.png`.
- [ ] **Step 5:** Commit.

### Task 8: Resource icons, slot bar bottom right, no controls bar

**Files:**
- Create: `Assets/_Game/Editor/ResourceIcons.cs` (menu *Graveyard Shift/Art/Render Resource Icons*, also run by the scene build) → `Art/Textures/UI/T_Icon_Power.png`, `T_Icon_Metal.png`, `T_Icon_Wood.png` (128 px, transparent, the models in the Toon shader with outline, three-quarter view, lit like the yard)
- Create: `Assets/_Game/Scripts/UI/ResourceIconSet.cs` (ScriptableObject `Data/UI/ResourceIcons.asset`: `Texture2D Get(Resource r)`)
- Modify: `Assets/_Game/Scripts/UI/GreyboxHud.cs` (wallet line :524, `DrawSlots` :481, controls lines :205 and :350), `Assets/_Game/Scripts/UI/UpgradeTreeView.cs` (purse :194, node costs/tooltips)
- Test: `Assets/_Game/Tests/EditMode/ResourceIconTests.cs`

**Interfaces:** Consumes Task 1's `PF_Res_Gem/IronBar/WoodLog`. Produces `ResourceIconSet.Get(Resource) -> Texture2D`.

- [ ] **Step 1: Failing tests:** `EveryResourceHasAnIcon` (asset exists, three non-null readable textures, alpha in corners = 0); `HudShowsNoControlsLine` (reflection over `GreyboxHud` for the "WASD move" strings → none).
- [ ] **Step 2:** Implement the icon render (offscreen camera, editor only) and the asset.
- [ ] **Step 3:** HUD: top-left wallet draws icon + number for each resource (GUI.DrawTexture, cached strings); slot bar moved to the bottom right (right-aligned, 16 px margin); both controls lines deleted (Day and Night). Tree: purse and every cost show the icon instead of the word (UI Toolkit `Image`/background).
- [ ] **Step 4:** Tests pass; shots of the night HUD at 1280x720 and 2560x1440 and of the tree (`Review/playtest3/hud_*.png`, `tree_*.png`).
- [ ] **Step 5:** Commit.

### Task 9: Overtime prompt mist, haul line top right, greener lantern, night-dim loot glow

**Files:**
- Modify: `Assets/_Game/Scripts/UI/OvertimePrompt.cs`, `Assets/_Game/Scripts/UI/GreyboxHud.cs` (haul line placement), `Assets/_Game/Editor/ViewModelSetup.cs` (`LanternFloat` position), `Assets/_Game/Editor/NecroVfx.cs` (lantern halo/wisps), `Atmosphere.PaletteVariant("HandLantern")` glass cells, lantern `Light` colour, `Assets/_Game/Scripts/Gameplay/LootCue.cs` + `LootGlints.cs`
- Test: `Assets/_Game/Tests/PlayMode/OvertimeSceneTests.cs`, `LootCueTests.cs`

**Interfaces:** Produces `public static float LootCue.Strength { get; }` (night 0..1 scale applied to rim and glints) driven by phase: Running → `NightStrength` (const, ~0.45), Overtime → 1.

- [ ] **Step 1: Failing tests:**
  - `LootGlow_DimDuringTheTimer_FullInOvertime` (Review Focus 3): Running → `LootCue.Strength == NightStrength`; skip to Overtime → 1 on the first Overtime frame; next night's Running → `NightStrength` again.
  - `Prompt_IsSmallerAndHaulLineIsTopRight`: prompt root's resolved width ≤ 70% of today's (record today's in the test), haul label right edge within 24 px of the panel's right, font size ≤ 14.
  - `Prompt_TickAllocatesNothing` stays green.
- [ ] **Step 2:** Implement: prompt text smaller (~70%), glow replaced by a softer, wider, low-alpha mist (opacity ~0.25-0.45 pulse, feathered edges) with 10-14 small motes (4-8 px) drifting through it; haul line moved to top right, smaller, same cached string. Loot rim and glint alpha/size scaled by `LootCue.Strength` (no per-item allocation; cached materials updated once per phase change).
- [ ] **Step 3:** Lantern: glass cells and halo shifted from warm yellow toward necro green (keep it a light source the eye reads as warm-green, not the portal's green), the realtime lantern light's colour matched; `LanternFloat` moved left ~0.06-0.1 camera units. Rebuild.
- [ ] **Step 4:** Tests pass; shots at the owner's viewpoints (stair top overtime, crypt door overtime, loot field Running vs Overtime) `Review/playtest3/prompt_*.png`, `lantern_*.png`, `lootglow_*.png`.
- [ ] **Step 5:** Commit.

### Task 10: Verification sweep and CLAUDE.md

- [ ] **Step 1:** Full EditMode and PlayMode runs → all pass (record counts).
- [ ] **Step 2:** `LateGameStress_EverythingUnlocked` on a quiet machine (check no other Unity first; `UNITY_MCP_DISABLE_BATCH=1`) → p99/max ≤ 16.67 ms.
- [ ] **Step 3:** Update CLAUDE.md: hands-only loot rule, cursor rule, icons (`ResourceIcons`), HUD layout, prompt mist, lantern colour, `LootCue.Strength`, dressing tree, minion anim fix; remove the controls-bar mention in "Greybox workflow"/"Tool switching".
- [ ] **Step 4:** Commit.
