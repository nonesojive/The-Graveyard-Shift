# Intro Cutscene and Night 0 Onboarding Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** New Shift offers an in-engine car-crash intro and a guided, untimed Night 0 with Linda Cryptkeeper-Hale, or a skip straight to today's start; both paths begin Night 1 identically.

**Architecture:** The intro is its own small scene (`Intro.unity`, Unity Timeline) whose wormhole hides the async load of `Graveyard`. Night 0 runs in the real Graveyard scene on the real clock, generator, graves, loot, portal, breakables, overtime and stairs; a plain-C# `OnboardingFlow` (step list, EditMode-tested) is driven by a MonoBehaviour `OnboardingDirector` that listens to events the game already raises. Linda's lines show in a UI Toolkit bubble (near) or bottom box (away).

**Tech Stack:** Unity 6000.3.8f1, URP, new Input System, UI Toolkit, Unity Timeline 1.8.10, NUnit EditMode/PlayMode tests, AssetForge for art.

**Spec:** `Docs/superpowers/specs/2026-11-22-intro-tutorial-design.md` (owner-approved 2026-11-22). Read it with this plan; it holds the full step table, the draft lines, Linda's look and the intro timeline.

**Execution (owner, 2026-11-22):** subagent-driven (superpowers:subagent-driven-development).

## Gate (before any task)

**Do not start until the owner says the title/save/options work has landed** (plan `2026-11-22-title-save-options.md`). It edits `GreyboxHud.cs`, `NightController.cs`, `GameSession.cs`, `PlayerInputAdapter.cs`, the save and the UI files. When it has: re-read those files (line numbers below are from 2026-11-22 and will have moved) and run the whole EditMode and PlayMode suites once to get a green baseline.

## Global Constraints

- Nothing is committed unless the owner asks. Each task ends at "report"; commit only on the owner's word, with the attribution line from the session.
- Night 1 is unchanged: 46 s, `BalanceTests` untouched and green. Night 0 is outside `ProgressionSim`.
- Skip and onboarding start Night 1 identically (wallet current and lifetime, owned nodes, night index, pity, Night 1's layout and loot). Allowed differences: one broken yard tree, `playerName`.
- Two realtime lights in the Graveyard scene (lantern, portal; workshop swap as today). Markers, Linda and dialogue add none. At most two in `Intro.unity`.
- 60 fps floor: no per-frame allocation, no `FindObjectsByType`, LINQ or string formatting in per-frame paths; set UI text only when it changes.
- Gameplay code never reads `Keyboard`/`Mouse`; input goes through `PlayerInputAdapter` (or the HUD) and `InputGate`.
- Every new static gets a `ResetStatics` and a line in `SceneStatics`.
- No `UnityEngine.Random`; Night 0 uses night index 0's `NightRng`, so Night 1's streams are untouched.
- Company name: **Afterlife Necromancer Industries**. Trainer: **Linda Cryptkeeper-Hale**, Onboarding Coordinator, HR. Necromancer: **Gary**. Default player name: **"Intern #4471"**; names up to 16 characters, letters, digits and spaces.
- Fonts: IM Fell English (lines), Creepster (Linda's name). Use the menu font rule (`MenuStyle.UseMenuFont`, `.gs-menu-font`). The font atlases are static: any new non-ASCII character in UI copy (e.g. "—", curly quotes) goes into `TitleSetup.MenuCharacters` and is rebaked with *Graveyard Shift/Bake Menu Fonts*.
- From the title work (CLAUDE.md "Title, save and options"): static events are cleared on every `GameSession.Awake`, so subscribe after scene load; the Esc menu is `PauseMenu` (`Time.timeScale` 0), so the director, typing and the intro's hold-E use scaled time or pause with it; `Title` is build index 0.
- Art through AssetForge (read `%USERPROFILE%\Desktop\Game Projects\AssetForge\AGENTS.md`); never approve a checkpoint or spend money without the owner's yes.
- Unity MCP: check `Application.dataPath` first (the bridge has latched onto another project before).
- Batch tests: `"C:\Program Files\Unity\Hub\Editor\6000.3.8f1\Editor\Unity.exe" -batchmode -projectPath "<game folder>" -runTests -testPlatform EditMode|PlayMode -testFilter <Name> -testResults <file>.xml`, with `UNITY_MCP_DISABLE_BATCH=1` set; no `-nographics` for anything that renders.

## Review Focus

1. **The player quits (Esc → Return to Menu or closes the game) mid-Night 0**: Continue must land at the Day before Night 1 as Skip would, never in a half Night 0. Test in Task 2.
2. **A step's item is lost** (the bone tossed into the pit after digging, off the map, carried down the stairs is impossible because of the wall): the director re-spawns it at its marker within 3 s; Night 0 can never stall. Test in Task 6.
3. **The player does things out of order** (punches the cross first, carries both branches in, deposits bone and coin together): steps are marked done early and skipped; the last-branch drop still gives the clean-up step something. Tests in Tasks 4 and 6.
4. **The player walks into the stairs before Clock off**: blocked by the wall, "Not yet, hon." shown at most once per 4 s, no night end. Test in Task 6.
5. **A name with odd input** (empty, only spaces, 40 characters, emoji, `<b>` rich-text tags): sanitized to the allowed set, trimmed, cut to 16, blank → default; never breaks the newsletter layout. Tests in Tasks 4 and 10.

---

### Task 1: The clock can run an uncounted, held night; the wallet can be zeroed

**Files:**
- Modify: `Assets/_Game/Scripts/Core/Night/NightClock.cs`
- Modify: `Assets/_Game/Scripts/Core/Economy/Wallet.cs`
- Test: `Assets/_Game/Tests/EditMode/OnboardingCoreTests.cs` (new)

**Interfaces:**
- Produces: `NightClock.BeginNight(float duration, bool counts = true)` (when `counts` is false, `NightIndex` is not incremented); `bool NightClock.TimerHeld { get; set; }` (while true, `Tick` in Running does not reduce `Remaining`); `void NightClock.StartCountdown(float seconds)` (Running only: `Duration = Remaining = max(1, seconds)`, `TimerHeld = false`); `void Wallet.ResetAll()` (current, lifetime and this-night totals to zero, raises `Changed`).

- [ ] **Step 1: Write the failing tests** in `OnboardingCoreTests`:
  - `UncountedNight_KeepsTheIndex`: fresh clock, `EnterDay`, `BeginNight(46f, counts: false)` → `NightIndex == 0`; `StartRunning`, `EndNight`, `EnterDay`, `BeginNight(46f)` → `NightIndex == 1`.
  - `HeldTimer_DoesNotRunOut`: Running with `TimerHeld = true`, `Tick(1000f)` → `Phase == Running`, `Remaining == 46f`.
  - `Countdown_ReachesOvertime`: held, then `StartCountdown(5f)` → `TimerHeld == false`; `Tick(5.01f)` → `Phase == Overtime`.
  - `StartCountdown_OutsideRunning_Throws` (`InvalidOperationException`).
  - `Wallet_ResetAll_ZeroesEverything`: add 3 Power, 1 Metal, 5 Wood → after `ResetAll`, `Current`, `LifetimeEarned(r)` and `EarnedThisNight` are all zero for every resource; `Changed` fired once.
- [ ] **Step 2: Run** `-testPlatform EditMode -testFilter OnboardingCoreTests` → FAIL (members missing).
- [ ] **Step 3: Implement** the four members above. `BeginNight`'s existing callers keep `counts` default true.
- [ ] **Step 4: Run** `OnboardingCoreTests` and `CoreTests`, `OvertimeTests` → PASS.
- [ ] **Step 5: Report.**

### Task 2: The run carries the onboarding choice, the name and Gary's greeting

**Files:**
- Modify: `Assets/_Game/Scripts/Core/Save/SaveData.cs` (add `public string playerName = ""; public bool garyGreeted;`)
- Modify: `Assets/_Game/Scripts/Gameplay/Save/RunRequest.cs`, `RunSaver.cs`
- Modify: `Assets/_Game/Scripts/Gameplay/GameSession.cs`
- Create: `Assets/_Game/Scripts/Core/Onboarding/PlayerName.cs`
- Test: `Assets/_Game/Tests/EditMode/SaveTests.cs`, `OnboardingCoreTests.cs`

**Interfaces:**
- Produces: `RunRequest.StartNew(ulong seed = 0, bool onboard = false)`; `static bool RunRequest.Onboard`; `RunRequest.Take(out SaveData data, out ulong newSeed, out bool onboard)` (internal; update its one caller). `GameSession.Onboarding { get; }` (true only for a New request with `onboard`), `GameSession.PlayerName { get; set; }`, `GameSession.GaryGreeted { get; set; }`. `PlayerName.Default = "Intern #4471"`, `PlayerName.MaxLength = 16`, `static string PlayerName.Sanitize(string raw)` (keeps letters, digits, spaces; collapses runs of spaces; trims; cuts to 16; empty → `Default`). `RunSaver` writes/reads `playerName` (sanitized on read) and `garyGreeted`.
- Rule: a New request with `onboard: true` sets `TutorialDone = false`; with `onboard: false` sets `TutorialDone = true` and `PlayerName = Default`. **A save is only written at night boundaries, so the New-at-once save during onboarding must be written as if the onboarding were already finished**: `tutorialDone = true`, wallet zero, `nextNight = 1`, `playerName` as known (Default until the sticker is confirmed). This is how quitting mid-Night 0 makes Continue equal Skip (Review Focus 1).

- [ ] **Step 1: Failing tests.** `SaveTests`: `PlayerNameAndGaryGreeted_RoundTrip`; `OldSaveWithoutName_ReadsAsDefault` (JSON without the fields → `PlayerName.Default`, `garyGreeted` false); `NewOnboardingSave_IsASkipSave` (capture during onboarding → `tutorialDone` true, `nextNight` 1, wallet all zero). `OnboardingCoreTests`: `Sanitize_Cases` with `("", Default)`, `("   ", Default)`, `("Sam", "Sam")`, `("  Sam   Ray ", "Sam Ray")`, `("<b>Sam</b>", "bSamb")`, `("Sam😀", "Sam")`, 40 × `"a"` → 16 × `"a"`.
- [ ] **Step 2: Run** `SaveTests`, `OnboardingCoreTests` → FAIL.
- [ ] **Step 3: Implement.** Keep `SaveStore.Version` unless the title work's schema rule says a new field needs a bump; an old save must read (defaults).
- [ ] **Step 4: Run** `SaveTests`, `OnboardingCoreTests`, PlayMode `SaveSceneTests` → PASS.
- [ ] **Step 5: Report.**

### Task 3: New Shift asks "intro and onboarding?" and routes to the intro or the game

**Files:**
- Modify: `Assets/_Game/Scripts/UI/TitleScreen.cs` (`NewShift` / `StartNewRun`)
- Modify: `Assets/_Game/Editor/TitleSetup.cs` (add `Intro.unity` to build settings after Title, before Graveyard)
- Test: `Assets/_Game/Tests/EditMode/TitleBuildTests.cs` (and the title's PlayMode tests if the title work added some)

**Interfaces:**
- Consumes: `RunRequest.StartNew(seed, onboard)` (Task 2), `ConfirmDialog.Show(host, text, yes, no, onYes)`.
- Produces: `TitleScreen.OnboardQuestion = "Start with the intro and onboarding?"`, buttons `"Yes, onboard me"` / `"Skip it"`; `TitleScreen.IntroScene = "Intro"`. Yes → `RunRequest.StartNew(onboard: true)` and load `Intro`; Skip → `StartNew(onboard: false)` and load `Graveyard` (today's path). The question comes after the overwrite confirm when there is a save. `ConfirmDialog` needs a "no" callback for Skip: add `Show(host, text, yes, no, onYes, onNo)`; Esc/dismiss = back to the menu, nothing started.

- [ ] **Step 1: Failing tests:** `NewShift_AsksToOnboard_AfterTheOverwriteConfirm`; `Skip_RequestsANewRunWithoutOnboarding_LoadsGraveyard` (`SceneLoader` hook records `"Graveyard"`, `RunRequest.Onboard == false`); `Yes_RequestsOnboarding_LoadsIntro`; `Dismiss_StartsNothing`; `BuildSettings_ListTitleIntroGraveyardInOrder`.
- [ ] **Step 2: Run** → FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** the title tests → PASS.
- [ ] **Step 5: Report.**

### Task 4: `OnboardingFlow`, the steps, objectives and Linda's lines (plain C#)

**Files:**
- Create: `Assets/_Game/Scripts/Core/Onboarding/OnboardingFlow.cs`, `OnboardingLines.cs`
- Test: `Assets/_Game/Tests/EditMode/OnboardingFlowTests.cs`

**Interfaces:**
- Produces:
  - `enum OnboardingStep { Arrival, Terms, WalkOver, Dig, PickUpBone, DepositBone, DepositCoin, BreakCross, BreakTree, DepositWood, Dawn, CleanUp, ClockOff, MeetGary, Done }` (the spec's 14 steps; Done is terminal).
  - `sealed class OnboardingFlow`: `OnboardingStep Current { get; }`; `event Action<OnboardingStep, OnboardingStep> StepChanged` (from, to); `void Complete(OnboardingStep step)` (completing `Current` advances to the next step not already done; completing a later step marks it done without moving; completing an earlier or done step is a no-op); `bool IsDone(OnboardingStep step)`. Steps that may complete early: PickUpBone, DepositBone, DepositCoin, BreakCross, BreakTree, DepositWood. Arrival, Terms, Dawn, ClockOff, MeetGary only complete when current.
  - `readonly struct DialogueLine { string Id; string Text; bool WaitsForE; }`.
  - `static class OnboardingLines`: `IReadOnlyList<DialogueLine> For(OnboardingStep step)` (the spec's draft lines, ids `linda.<step>.<nn>`, e.g. `linda.arrival.01`; Arrival, Terms and MeetGary lines `WaitsForE = true`, all others false); `string Objective(OnboardingStep step)` (the spec's step-table prompts, null where the spec says none); `DialogueLine NotYet` (`"Not yet, hon."`, id `linda.stairs.notyet`); `DialogueLine Keen` (`"Oh, keen. I'll drop one myself."`, id `linda.wood.keen`); `string Format(string text, string name)` (replaces `{name}`; name sanitized).
- The name sticker sits between the first and second Arrival line: `OnboardingLines.NameStickerAfter = "linda.arrival.01"`.

- [ ] **Step 1: Failing tests:** `Steps_RunInOrder`; `LaterStepDoneEarly_IsSkipped` (Complete BreakCross at Dig, then Dig…DepositCoin → Current is BreakTree); `DepositBeforePickUp_CompletesBoth` (Complete DepositBone at PickUpBone → Current DepositCoin); `GatedSteps_IgnoreEarlyCompletion` (Complete Dawn at Dig → still Dig, `IsDone(Dawn)` false); `LineIds_AreUniqueAndPrefixed`; `EveryStepBeforeDone_HasLinesOrAnObjective`; `Format_ReplacesName_AndSanitizes` (`"<i>x"` → `"ix"`); `CopyUsesTheFullCompanyName` (some Arrival line contains `"Afterlife Necromancer Industries"`); `NoLineIsLongerThan160Characters`.
- [ ] **Step 2: Run** `OnboardingFlowTests` → FAIL.
- [ ] **Step 3: Implement.** Lines copied from the spec's Lines section, tidied as there.
- [ ] **Step 4: Run** → PASS.
- [ ] **Step 5: Report.**

### Task 5: Night 0 in the Graveyard scene (clock, one fixed grave, no report, zeroed wallet, stair wall)

**Files:**
- Modify: `Assets/_Game/Scripts/Gameplay/NightController.cs`
- Modify: `Assets/_Game/Scripts/Gameplay/GraveyardGenerator.cs`, `Grave.cs`
- Modify: `Assets/_Game/Editor/GreyboxSetup.cs` (scene: `OnboardingStairWall` box collider at the stair top, off by default, not under the baked yard root; `Systems/Onboarding` object for Task 6; the onboarding grave plot and tree references)
- Test: `Assets/_Game/Tests/PlayMode/OnboardingSceneTests.cs` (new)

**Interfaces:**
- Consumes: Task 1 clock/wallet members; `GameSession.Onboarding`, `TutorialDone`.
- Produces:
  - `void Grave.SetFixedLoot(IReadOnlyList<LootDef> loot)`: `Bury` lays exactly these instead of rolling (no `GraveLootRoller` call, so no pity change).
  - `Grave GraveyardGenerator.SpawnOnboardingGrave(GraveTypeDef type, int yardPlot, IReadOnlyList<LootDef> loot)`: clears, spawns one grave of `type` at fixed yard plot index `yardPlot` (from `PlotLayout`, one of the first 12; pick the plot nearest the stair-top → portal walk and pin it as a constant `OnboardingPlot`), summons it in, rebakes as `ClearGraves` expects; no districts, no nodes.
  - `NightController.IsOnboardingNight { get; }`; `void BeginOnboardingNight()`: requires Day; `Clock.BeginNight(NightLength, counts: false)`, `TimerHeld = true`, `BeginNightRng(0)`, `Wallet.BeginNight()`, spawns the onboarding grave (`Grave_Shallow`, loot `Loot_Bones` + `Loot_Coin`), no minions, `StartRunning` when ready (`IsNightReady`/`NightReady` as today).
  - `bool NightController.StairsLocked { get; set; }` (enables `OnboardingStairWall`; while true, `workshopZone` does not end the night); `event Action NightController.StairsRefused` (raised when the player is within 0.6 m of the wall, at most once per 4 s).
  - `EndNight` on an onboarding night: flush the base, drop stacks, clear, `Clock.EndNight()` then `Clock.EnterDay()` at once (no `NightReport`, no newsletter, no mailman, `ReportReady` not raised), `Wallet.ResetAll()`, `TutorialDone = true`, `Save()`. Raises `event Action NightController.OnboardingNightEnded`.
  - `NightController.Start`: when `S.Onboarding` (and not `TutorialDone`), place the player at `StairTop` facing north and call `BeginOnboardingNight()` after `EnterDay`.
  - The tutorial tree: `Breakable NightController.OnboardingTree` = the nearest yard sapling (2 Dead Branches) to the onboarding plot, resolved once at Start; it is a normal yard tree (saved broken via `RunSaver.TreeId`).

- [ ] **Step 1: Failing tests** in `OnboardingSceneTests` (load the built scene with `RunRequest.StartNew(seed: 7, onboard: true)`):
  - `NightZero_HasOneShallowGrave_BoneAndCoin`: after `UntilNightReady`, `Grave.All.Count == 1`, type shallow; dig it out with `ApplyDig` → exactly a `Loot_Bones` and a `Loot_Coin` lie in the pit; the session's goods pity is unchanged.
  - `NightZero_IsUntimed`: step 200 s of frames → still Running.
  - `NightZero_CountsAsNoNight`: `Clock.NightIndex == 0` during it; after `EndNight`, Day, and the Day prompt says `"Climb the crypt stairs to start Night 1"`.
  - `NightZero_HasNoMailmanOrReport`: after `EndNight`, no `Mailman` in the scene, `LastReport` is null, phase Day.
  - `NightZero_ZeroesTheWallet`: deposit the bone and coin → wallet non-zero; `EndNight` → current and lifetime zero.
  - `StairsLocked_BlocksTheWayDownAndRaisesRefused` (move the player into the wall: no night end, `StairsRefused` once, again only after 4 s).
  - `NoRequest_StartsAsToday` (scene opened with no request: no onboarding night, Day before Night 1).
- [ ] **Step 2: Run** `-testPlatform PlayMode -testFilter OnboardingSceneTests` → FAIL.
- [ ] **Step 3: Implement.** Rebuild the scene with *Graveyard Shift/Build Greybox Scene*.
- [ ] **Step 4: Run** `OnboardingSceneTests`, then all PlayMode `ClockOffTests`, `SaveSceneTests`, `NightfallTests`, `OvertimeSceneTests` and EditMode `BalanceTests` → PASS.
- [ ] **Step 5: Report.**

### Task 6: `OnboardingDirector` runs Night 0 (steps, markers, prompt, dawn, clean-up, teleports, recovery)

**Files:**
- Create: `Assets/_Game/Scripts/Gameplay/Onboarding/OnboardingDirector.cs`, `OnboardingMarker.cs`
- Modify: `Assets/_Game/Scripts/UI/GreyboxHud.cs` (`PromptLine`: while the director is active, its objective wins; the counter hint is suppressed while Linda is downstairs)
- Modify: `Assets/_Game/Scripts/Gameplay/SceneStatics.cs` (if the director keeps statics)
- Modify: `Assets/_Game/Editor/GreyboxSetup.cs` (wire `Systems/Onboarding`: director, marker prefab, Linda spots: `StairTop`, grave side, portal side, tree side, counter side outside `shopZone`)
- Test: `Assets/_Game/Tests/PlayMode/OnboardingSceneTests.cs`

**Interfaces:**
- Consumes: `OnboardingFlow`, `OnboardingLines` (Task 4); Task 5's night members; `Grave.Opened`, `Breakable.Broke`, `CarryStack.Changed`, `LootPickup.IsOffered`, `HaulLeft.Count`; `GraveSummon.Appear/Banish`; `LindaDialogue` (Task 7, through an interface below so this task tests without UI).
- Produces:
  - `OnboardingDirector.Flow { get; }`; `bool Active { get; }`; `string Objective { get; }` (cached; changes only on step change).
  - `interface IOnboardingSpeaker { void Say(DialogueLine line, string name); void SayOnce(DialogueLine line, string name); bool WaitingForE { get; } void AskName(Action<string> onConfirmed); }`; the director is given one in `Init(IOnboardingSpeaker speaker, Transform linda)`; tests pass a recording fake.
  - `void OnboardingDirector.Advance()` (the E press while `WaitingForE`; called by `PlayerInputAdapter`/HUD).
- Behaviour (from the spec's step table): track the bone, coin, cross, tree and branch pickups by reference; a deposit counts when the tracked pickup `IsOffered`; WalkOver completes within 3 m of the grave; Dawn calls `Clock.StartCountdown(5f)`; CleanUp completes when the left branch `IsOffered` or `HaulLeft` is zero; ClockOff sets `StairsLocked = false` and banishes Linda; `OnboardingNightEnded` → MeetGary (Linda appears beside the counter, shop locked until she vanishes) → Done (Linda banished, director inactive). `StairsRefused` → `SayOnce(NotYet)`. If both branches are deposited before Dawn: `Say(Keen)` and spawn one `Loot_DeadBranch` with `LootPickup.Spawn` from Linda's clipboard to a resting spot near the grave. Linda teleports (`GraveSummon.Banish` + `Appear`) to each step's spot, never walks.
  - **Recovery:** a tracked item that is pooled/inactive or more than 25 m from its marker, or below y = -3, is re-spawned at its marker within 3 s (`Review Focus 2`).
  - Marker: green bobbing arrow (emissive palette cell, no light) + `GlowDecal` pool; loot targets also get `LootCue` Focus.
- [ ] **Step 1: Failing tests** (fake speaker; drive the player with verbs: `FirstPersonMotor.Teleport`, `PlayerVerbs.Work/Interact`, set-down on the base):
  - `Onboarding_RunsStartToFinish_ToTheNight1Day` (all 14 steps in order, ends Day, `TutorialDone`, wallet zero, director inactive, Linda gone).
  - `OutOfOrder_CrossFirst_StillFinishes`.
  - `BothBranchesEarly_LindaDropsOne_CleanUpStillHasWork` (speaker recorded `linda.wood.keen`; a Dead Branch lies loose at Dawn).
  - `LostBone_IsRespawnedAtItsMarker` (toss the bone 30 m away / below the map → back within 3 s).
  - `StairsBeforeClockOff_SaysNotYetOnce`.
  - `Objective_ShowsInTheTopPrompt` (`GreyboxHud.PromptLine` returns `OnboardingLines.Objective(Dig)` at Dig).
  - `ShopLockedWhileLindaIsDownstairs`.
  - `Director_AllocatesNothingPerFrame` (GC.Alloc over 120 frames mid-step is 0).
- [ ] **Step 2: Run** → FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** `OnboardingSceneTests` → PASS.
- [ ] **Step 5: Report.**

### Task 7: Linda's dialogue (bubble near, box away) and the name sticker

**Files:**
- Create: `Assets/_Game/Scripts/UI/LindaDialogue.cs` (implements `IOnboardingSpeaker`), `Assets/_Game/Scripts/UI/NameSticker.cs`
- Modify: `Assets/_Game/Scripts/Gameplay/Player/PlayerInputAdapter.cs` (E → `OnboardingDirector.Advance()` when `WaitingForE`, before pick-up/shop)
- Modify: `Assets/_Game/Editor/GreyboxSetup.cs` (its `UIDocument` under `Systems/LindaDialogue`, on the tree's panel like `OvertimePrompt`)
- Test: `Assets/_Game/Tests/PlayMode/OnboardingUiTests.cs`

**Interfaces:**
- Consumes: `IOnboardingSpeaker` (Task 6), `PlayerName.Sanitize` (Task 2), `InputGate`.
- Produces: `LindaDialogue.Mode { get; }` (`enum DialogueMode { Hidden, Bubble, Box }`); `const float NearDistance = 5f`, `FarDistance = 6f` (hysteresis: Bubble while within 5 m and Linda on screen; Box once past 6 m or off screen); `const float CharsPerSecond = 40f`; `const float AutoAdvanceAfter = 2.5f` (for lines that don't wait for E); E/click finishes typing early. Fonts: IM Fell English for text, Creepster for "Linda". `NameSticker`: "HELLO my name is" sticker, `TextField` max 16, Enter or button confirms, cursor unlocked while up and re-locked after (`InputGate`), confirms `PlayerName.Sanitize(text)` into `GameSession.PlayerName`.
- Every line's `Id` keeps an optional `AudioClip` slot (`LindaDialogue.voiceClips`, a serialized id→clip list, empty now) and a per-letter blip cue (silent until a clip is assigned).
- [ ] **Step 1: Failing tests:** `Near_ShowsBubble_Away_ShowsBox_WithHysteresis` (5.5 m after being near stays Bubble; 6.5 m → Box; back to 4 m → Bubble); `OffScreen_ShowsBox`; `Typing_Finishes_OnE`; `StepLine_AutoAdvances`; `NameSticker_SanitizesAndSetsTheName` (`"  <b>Sam  "` → `"bSam"`), `NameSticker_Blank_GivesDefault`; `Text_IsSetOnlyOnChange_NoAllocPerFrame`; `ReviewShots` (Explicit: bubble, box, sticker to `Review/onboarding/`).
- [ ] **Step 2: Run** `OnboardingUiTests` → FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** `OnboardingUiTests`, `OnboardingSceneTests`, `InputGateTests` → PASS.
- [ ] **Step 5: Report** with the review shots.

### Task 8: Linda's model (`PF_Linda`)

**Files:**
- Create: `Assets/_Game/Editor/LindaSetup.cs` (menu *Graveyard Shift/Art/Build Linda*, also run by the scene builder)
- Create: `Assets/_Game/Scripts/Gameplay/Onboarding/Linda.cs` (watches the player like `Mailman.Watch`; plays idle / talk while a line types / clipboard flip on Terms / wave before a banish)
- Modify: `Assets/_Game/Editor/Atmosphere.cs` (a `PaletteVariant("Linda")`: clothes cells to dusty mauve; the mailman keeps navy)
- Test: `Assets/_Game/Tests/EditMode/LindaPrefabTests.cs`

**Interfaces:**
- Consumes: `PF_CorpseBasic` (nested like `MailmanSetup` does), KayKit character animation clips.
- Produces: `Art/Prefabs/Game/PF_Linda` with `Linda` component, props from simple shapes in the palette (cat-eye glasses, lanyard + ID badge, clipboard held in front, hair bun), upright, scale 1.05× the mailman's; no collider the player can catch on (a trigger-free empty is fine), excluded from NavMesh sources and decor checks. If a KayKit clip retargets badly she idles (acceptable per spec).
- [ ] **Step 1: Failing tests:** `Linda_UsesTheCorpseBodyWithHerOwnPalette` (material differs from the mailman's), `Linda_HasGlassesLanyardClipboardBun`, `Linda_HasNoBlockingCollider`, `Linda_HasNoLights`.
- [ ] **Step 2: Run** → FAIL.
- [ ] **Step 3: Implement**; render review shots next to the mailman (`Review/onboarding/linda_*.png`).
- [ ] **Step 4: Run** → PASS. **Show the owner the shots; their call on the look.**
- [ ] **Step 5: Report.**

### Task 9: Intro art in (KayKit City Builder, the squirrel, the car interior)

**Files:**
- Create: `ArtPipeline/batches/kaykit-city-wave1.toml` (the pieces the street needs: road straights and a corner, sidewalk, street lamps, a few buildings and parked cars, one tree; scale like the other KayKit waves)
- Create: `ArtPipeline/assets/squirrel-zenthrall/` via `forge new` (inbox: the Eastern Grey Squirrel FBX/GLB from `%USERPROFILE%\Desktop\Game Dev Assets\Zenthrall_PSX_Woodland_Wildlife_FREE_Sample\PSX_Woodland_Wildlife_FREE_Sample.zip`), style `flat-palette`, keep the rig and clips (Alert, Hop, Idle)
- Raw sources: `KayKit_City_Builder_Bits_1.0_FREE.zip` (and `_EXTRA` if a needed piece is only there; it is the owner's paid copy, so it stays out of the public repo) from `%USERPROFILE%\Desktop\Game Dev Assets\KayKit\`; the Zenthrall zip and `LICENSE.txt` copied to a git-ignored folder (`Assets/_ThirdPartyPaid/Zenthrall/` or `ArtSource/` if git-ignored), never committed.
- Create: car interior pieces (dashboard, wheel, seat edge, windscreen frame, radio display quad) as simple palette meshes in an editor builder (`Editor/IntroSetup.cs`, used by Task 10).
- Modify: credits text wherever the game lists credits: "Wildlife by Zenthrall Games"; KayKit (CC0) as for the other KayKit packs.

- [ ] **Step 1:** Read AssetForge `AGENTS.md`; run the batch and the squirrel asset through cleanup and style.
- [ ] **Step 2:** **Owner checkpoint:** show `renders/style_sheet.png` for the city wave and the squirrel; wait for their yes. Never approve on their behalf.
- [ ] **Step 3:** Import (AssetForge → Import Pending); confirm prefabs under `Art/Prefabs/PF_City_*` and `PF_Squirrel`, and that the squirrel's Alert and Hop clips play in a test scene.
- [ ] **Step 4:** Check `git status` shows no raw Zenthrall or KayKit EXTRA files.
- [ ] **Step 5: Report.**

### Task 10: `Intro.unity`, the Timeline, the tunnel effect, the load hand-off and hold-E skip

**Files:**
- Create: `Assets/_Game/Editor/IntroSetup.cs` (menu *Graveyard Shift/Build Intro Scene*; builds `Scenes/Intro.unity`: the street, the car on its route, the squirrel, at most two realtime lights, the Timeline asset `Data/Intro/TL_Intro.playable`)
- Create: `Assets/_Game/Scripts/Intro/IntroSequence.cs` (plays the timeline; at the black cut starts `SceneManager.LoadSceneAsync("Graveyard")` with `allowSceneActivation = false`; the tunnel loops until the load is at 0.9 and at least its own length has played; activates under the white flash), `IntroSkip.cs` (hold E 1 s, radial fill and "Hold E to skip" bottom right → jumps to activation), `RadioDisplay.cs` (station text flips: "SMOOTH JAZZ 88.1", "STATIC", "SQUIRREL FACTS FM", "STATIC")
- Create: `Assets/_Game/Art/Shaders/WormholeTunnel.shader` + a URP fullscreen pass or camera-facing quad: growing radial light mask, chromatic rainbow fringe at its edge, scrolling tunnel; no lights
- Create: `Assets/_Game/Scripts/Intro/IntroCues.cs` (named sound cues: radio tuning, squirrel squeak, tyre screech, crash, swoosh, tunnel rush; silent until clips are assigned)
- Test: `Assets/_Game/Tests/PlayMode/IntroTests.cs`

**Interfaces:**
- Consumes: `RunRequest.Onboard` (Task 2) is already set by the title; the Graveyard side (Task 5) takes it in `GameSession.Awake`.
- Produces: `IntroSequence.Length` about 25 s with the spec's beats (0-2 fade in, 2-8 radio, 8-10 squirrel, 10-11 "!" + Alert + Hop, 11-12.5 swerve into the tree, 12.5-15 black, 15-19 pinpoint + rainbow, 19-23 tunnel, 23-25 flash into the yard); `static Action<string> IntroSequence.SceneLoader` test hook like the title's.
- [ ] **Step 1: Failing tests:** `Intro_LoadsGraveyard_WithOnboarding` (the request survives into `GameSession.Onboarding == true`); `HoldE_Skips_ToGraveyard`; `ShortTap_DoesNotSkip`; `Intro_HasAtMostTwoRealtimeLights`; `SlowLoad_TunnelLoops` (a fake loader that takes 10 s → still in the tunnel, no hitch frame over 16.67 ms on the intro's own frames).
- [ ] **Step 2: Run** `IntroTests` → FAIL.
- [ ] **Step 3: Implement**; render the key frames to `Review/intro/` (dashboard, squirrel "!", swerve, pinpoint, tunnel, flash).
- [ ] **Step 4: Run** `IntroTests`, the title tests → PASS. **Show the owner the key frames.**
- [ ] **Step 5: Report.**

### Task 11: Copy: Afterlife Necromancer Industries, Gary, and the player's name

**Files:**
- Modify: `Assets/_Game/Scripts/Gameplay/Newsletter.cs` (6 "Necromancer Industries" strings across the code; Employee Of The Night pool gets `"This week's Employee of the Night: {name}! There were no other nominees."` among others; HR Corner forms say `"RE: {name}"`), `NewsletterContext` gains `PlayerName`
- Modify: `Assets/_Game/Scripts/UI/GreyboxHud.cs` (counter hint `"E — talk to Gary"`; win line `"Congratulations on your promotion, {name}. You are now also dead."`)
- Modify: `Assets/_Game/Scripts/UI/UpgradeTreeView.cs` (header line `"Ah. {name}. Linda's new one."` the first time the shop opens in a run while `!GaryGreeted`; set `GaryGreeted = true` when the shop closes; saved)
- Modify: `Assets/_Game/Editor/MailmanSetup.cs` / any UI that prints the company name
- Test: `NewsletterTests.cs`, `ClockOffTests.cs` (the win-line expectation at line ~401), `OnboardingSceneTests.cs`

**Interfaces:**
- Consumes: `GameSession.PlayerName`, `GaryGreeted` (Task 2).
- [ ] **Step 1: Failing tests:** `NoCopySaysTheOldCompanyName` (scan `Newsletter` pools and the masthead: no `"Necromancer Industries"` without `"Afterlife "` before it); `EmployeeOfTheNight_SometimesNamesThePlayer` (over seeds 1-50 at least one issue contains the name, picks identical to a run with another name: the name changes strings, not picks); `HrCorner_FormsSayRE_Name`; `LongestName_FitsTheReport` (16 × `"W"` in `Report_FitsTheScreen_720pTo1440p`); `GaryGreets_OncePerRun_OnBothPaths`; win line uses the name.
- [ ] **Step 2: Run** → FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** `NewsletterTests`, `ClockOffTests`, `OnboardingSceneTests` → PASS.
- [ ] **Step 5: Report.**

### Task 12: Both paths match; perf; review; the guide

**Files:**
- Test: `Assets/_Game/Tests/PlayMode/OnboardingSceneTests.cs` (`PathsMatch`)
- Modify: `CLAUDE.md` (a short "Intro and Night 0" section: the flow, `OnboardingFlow`/`OnboardingDirector`, Night 0's rules, the stair wall, where Linda's lines live and how to add voice clips)

- [ ] **Step 1: Write `SkipAndOnboarding_StartNight1Identically`:** seed 7, run A = New + Skip, run B = New + onboarding driven through all steps (as in Task 6); at the Day before Night 1 compare wallet current + lifetime, owned nodes, `NightIndex`, pity; then begin Night 1 in both and compare the `SaveSceneTests` fingerprint (layout, dug loot). Allowed diffs: one broken yard tree, `PlayerName`.
- [ ] **Step 2: Run** → PASS (fix the owning task if not).
- [ ] **Step 3: Run everything:** all EditMode and PlayMode suites (`BalanceTests` green and untouched); `LateGameStress_EverythingUnlocked` and `LateGameStress_DemoCap` on a quiet machine; the Windows bench (*Build Windows Bench*) for no regression; then play `Intro` + Night 0 in a WebGL demo build and a Windows build and check no frame over 16.67 ms on this PC (Profiler or the bench's frame log).
- [ ] **Step 4:** Update `CLAUDE.md`; collect review shots (`Review/intro/`, `Review/onboarding/`) for the owner.
- [ ] **Step 5: Report** to the owner with the shots and the test results; commit only if they ask.
