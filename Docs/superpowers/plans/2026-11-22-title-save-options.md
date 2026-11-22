# Title Screen, Save and Options Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** The game opens on a title screen (painted still in the demo, a looping drift video in the full game), Continue restores a one-slot autosave exactly, and one UI Toolkit Options screen (controls with rebinding, graphics, audio, comfort) serves both the title and a new Esc menu.

**Architecture:**
- Persistence:
  - Run state goes through a plain-C# `SaveData` snapshot (`Core/Save`).
  - `SaveStore` writes it as JSON: a file on Windows, PlayerPrefs on WebGL.
  - `RunSaver` (Gameplay) captures it from the session and scene and restores it into them.
  - `RunRequest` (static) carries New/Continue from the title scene to `GameSession.Awake`.
- Statics: every static registry is reset on scene load, so the Graveyard scene can be reloaded.
- UI: built in code with UI Toolkit, like `UpgradeTreeView`, on the existing panel settings and theme.

**Tech Stack:** Unity 6000.3.8f1 URP, new Input System (interactive rebinding), UI Toolkit, VideoPlayer, NUnit EditMode/PlayMode, ffmpeg (offline encode only).

**Spec:** `Docs/superpowers/specs/2026-11-22-title-save-options-design.md`

## Global Constraints
- **One save slot.** It writes in three places:
  - at the end of `NightController.EndNight`, after the Ledger keeps loot and `Smelter.EndNight`;
  - after every purchase while the clock is in Day;
  - on Return to Menu or Quit while in Day.

  Quitting mid-night writes nothing.
- **New Shift** (after the confirm) writes a fresh run's save at once: night 1 next, in Day.
- **The save's night** is the next night to play. Continue starts in the workshop in Day, with no mailman and no paper.
- **Save storage:**
  - Windows: `Application.persistentDataPath/save.json`, written to `save.json.tmp` then swapped in (`File.Replace`, or move if no file yet).
  - WebGL: PlayerPrefs key `gs.save`, then `PlayerPrefs.Save()`.
  - The save carries `version` (start at 1) and `edition`.
  - An unreadable save, or a version newer than the code, is set aside (`save.bad-<UTC ticks>.json` / key `gs.save.bad`), never deleted, and the title shows no Continue.
- **The save holds:**
  - run seed, next night index, play seconds, `tutorialDone`;
  - wallet current and lifetime per resource;
  - owned node ids and levels;
  - grave-goods pity chance per `GraveTypeDef` name;
  - broken yard-tree ids;
  - the Ledger's kept loot (`LootDef` name, position, still flag);
  - the smelter's ore, fuel and crucible progress;
  - `_lastTip` and `_minionsLastNight`.
- **Opening `Graveyard` directly** without a `RunRequest` starts a fresh run exactly as today; no existing test changes.
- **Esc** closes the open screen first (paper, shop, options). With nothing open, it toggles the Esc menu.
  - Esc menu: Resume, Options, Return to Menu, Quit.
  - It pauses with `Time.timeScale = 0` and frees the cursor; Resume restores timeScale 1 and the lock (`InputGate`).
  - Mid-night, Return to Menu or Quit first asks "Leave now? Tonight's work is lost."
  - Quit is hidden on WebGL; in the editor it stops Play mode.
- **Title menu:** Continue (only with a readable save; line under it "Night N · H h M m"), New Shift (asks "Start a new shift? Your current run will be lost." when a save exists), Options, Quit (hidden on WebGL).
  - Title layout: the title top right over the sky, the menu under it (as `Review/title_draft/overlay.png`).
- **Options:** controls, graphics, audio and comfort settings, with these ranges:

  | Group | Setting | Range / values |
  |---|---|---|
  | Controls | Mouse sensitivity | 0.1-5 |
  | Controls | Invert Y | on/off |
  | Controls | Field of view | 60-110 |
  | Controls | Rebinding | every keyboard/mouse action except Pause; Reset to defaults |
  | Graphics, Windows only | Display mode | fullscreen / borderless / windowed |
  | Graphics, Windows only | Resolution | the display's list |
  | Graphics, Windows only | Vsync | on/off |
  | Graphics, Windows only | Frame cap | Off / 60 / 120 / 144 |
  | Graphics, both | Brightness | −1..+1 EV post exposure on the global Volume |
  | Audio | Master, Music, Effects, Ambience | 0-100% |
  | Comfort | Camera shake | on/off; off = `FirstPersonMotor.Kick` does nothing |
  | Comfort | View-model sway | on/off; off = `PlayerViewModel` walk sway and turn lag are 0 |

  - Every value is in PlayerPrefs under a `gs.opt.*` key, with the defaults above (the current sensitivity, FOV and invert keys keep their keys).
  - Values are applied at launch from the first scene.
- **Audio (ruling against the spec's "AudioMixer", see Task 4):** a plain-C# `AudioBus` holds the four volumes. Master is applied to `AudioListener.volume`; the others are multipliers that future sound code reads. No sounds exist yet.
- **Title backdrop:**
  - Demo: `Art/Textures/UI/T_TitleStill.png` (the painted treatment).
  - Full: `StreamingAssets/title_drift.mp4`, played by `VideoPlayer.url` into a RenderTexture behind the UI, looping, about 30 s, crossfaded seam, about 15 MB or less, H.264. `ReleaseBuilds.BuildWebGLDemo` deletes it from the WebGL build output.
- **Fonts (owner approved the download):** Creepster (title) and IM Fell English (menus and options), both OFL, from github.com/google/fonts.
  - Each goes in `Assets/_Game/Art/Fonts/` with its OFL.txt, and gets a UI Toolkit `FontAsset` made in the editor.
  - Fallback is Georgia-free: the default UI font.
- **Process:**
  - No git commits (the owner commits on request); snapshot the working tree after each task instead.
  - Never commit or keep changes to `ProjectSettings/ProjectSettings.asset`; restore it after builds and batch runs.
- **Unity:**
  - With the editor open, use the Unity MCP and check `Application.dataPath` before every state-changing command.
  - With the editor closed, use batch with `UNITY_MCP_DISABLE_BATCH=1`, one Unity process per project, never touch another project's Unity, and never pass `-nographics`.
- **The 60 fps floor stands:** nothing new runs per frame during a night, and no per-frame allocation in the HUD or menus while hidden. Deterministic: no `UnityEngine.Random` in gameplay.
- The scene is generated: wire new scene objects in `GreyboxSetup.BuildGreyboxScene` and the new title builder, never by hand.

## Review Focus
1. **Continue after buying in the Day.** Buy two nodes at the counter, Return to Menu, Continue: both are owned, the wallet matches to the unit, and the next night's graves are the same as without quitting. Test in Task 3.
2. **A corrupt or newer-version save** on launch: the title shows New Shift only, the bad file is kept aside, and New Shift works. Test in Task 2.
3. **Return to Menu, then Continue, twice in one session:** no stale graves, loot, carry stacks or minions from the first load; the night after works. Test in Task 1.
4. **A rebind conflict:** binding Interact to a key already used by Jump swaps them (no action left unbound), and the bindings survive a restart. Test in Task 4.
5. **The Esc menu opened mid-night:** the timer and minions stop (timeScale 0). Resume restores the cursor lock and the timer runs on with nothing lost. Esc with the shop open closes the shop, not opens the menu. Test in Task 5.

---

### Task 1: Scene reload safety

**Files:**
- Create: `Assets/_Game/Scripts/Gameplay/SceneStatics.cs`
- Modify: each `ResetStatics` owner listed below (make it `internal static`), `GameSession.cs` (call it first in `Awake`)
- Test: `Assets/_Game/Tests/PlayMode/SceneReloadTests.cs`

**Interfaces — Produces:** `public static class SceneStatics { public static void ResetForNewScene(); }`. It calls the scene-registry resets of:
- `Breakable`, `CarryStack`, `Grave`, `GraveLayout`, `GraveSummon`
- `LootCue`, `LootLanding`, `LootPickup`
- `Portal`, `WorkRegistry` (Work.cs), `MinionBrain`, `Smelter`, `OvertimePrompt`

It does **not** call `GameSettings`, `Edition` or the cursor-lock state: those belong to the session, not the scene.

- [ ] Failing test `ReloadTwice_LeavesNoStaleRegistries`:
  - load `Graveyard`, `BeginNight`, wait `UntilNightReady`, `LateGameSetup.BreakHalf`, wait 60 frames;
  - load `Graveyard` again, then again;
  - assert `Grave.All`, `LootPickup.Loose`, `LootPickup.Kept`, `CarryStack.All` (except the player's) and `WorkRegistry.Breakables` hold only live (non-null, in the active scene) objects, and `Grave.All.Count == 0` in the Day;
  - then `BeginNight` succeeds and `UntilNightReady` returns.
- [ ] Run → fail. Implement. Run → pass, plus `ClockOffTests`, `SmelterSceneTests`, `NightfallTests`.
- [ ] Remove the CLAUDE.md "latent bug if a reload is ever added" note under rule 10, and say statics reset on every `GameSession.Awake`. Snapshot.

### Task 2: Save data, store and restore hooks

**Files:**
- Create: `Assets/_Game/Scripts/Core/Save/SaveData.cs`, `Core/Save/SaveStore.cs`
- Modify (add restore methods): `Core/Economy/Wallet.cs`, `Core/Rng/PityRoll.cs`, `Gameplay/Progression/GraveLootRoller.cs`, `Core/Night/NightClock.cs`, `Core/Smelting/SmelterCore.cs`
- Test: `Tests/EditMode/SaveTests.cs`

**Interfaces — Produces:**
```csharp
[Serializable] public sealed class SaveData {
  public int version = SaveStore.Version; public string edition; public ulong seed; public int nextNight;
  public double playSeconds; public bool tutorialDone;
  public double[] walletCurrent, walletLifetime;            // indexed by (int)Resource
  public List<OwnedNode> nodes; public List<PityEntry> pity; public List<string> brokenTrees;
  public List<KeptItem> kept; public SmelterState smelter; public int lastTip, minionsLastNight;
}
// OwnedNode {string id; int level}  PityEntry {string graveType; float chance}
// KeptItem {string loot; float x,y,z; bool still}  SmelterState {int ore, fuel; float[] crucibles}
public enum LoadResult { None, Ok, SetAside }
public static class SaveStore {
  public const int Version = 1;
  public static bool Exists { get; }
  public static void Write(SaveData d);
  public static LoadResult TryRead(out SaveData d);   // unreadable or version > Version → set aside, SetAside
  public static void Delete();
  public static string PathOverride;                   // tests: a temp folder; null = persistentDataPath
}
Wallet.Restore(in ResourceSet current, in ResourceSet lifetime)   // this-night = 0; raises Changed once
PityRoll.SetChance(float chance)                                   // clamped to [BaseChance, MaxChance]
GraveLootRoller.CapturePity() -> List<(GraveTypeDef, float)>; RestorePity(GraveTypeDef, float)
NightClock.RestoreNightIndex(int completedNights)                  // only in Idle; next BeginNight runs night completed+1
SmelterCore.Capture() -> (int ore, int fuel, float[] crucibles); Restore(int ore, int fuel, float[] crucibles)
```
- `ulong` doesn't survive `JsonUtility` unchanged (it serializes as a number that can lose precision). Store the seed as a string, in a `seed` field with a `ulong` property.
- On WebGL, `SaveStore` uses PlayerPrefs (`#if UNITY_WEBGL && !UNITY_EDITOR`), and the file path everywhere else.

- [ ] Failing tests:
  - `RoundTrip_EveryFieldSurvives`, including a seed above 2^53;
  - `Corrupt_IsSetAside_NotDeleted`, using garbage bytes; the bad file exists afterwards and `Exists` is false (Review Focus 2);
  - `NewerVersion_IsSetAside`;
  - `Write_IsAtomic`: a leftover `.tmp` from a crashed write doesn't break the next read;
  - `Wallet_Restore_KeepsLifetimeForTheWin`;
  - `Pity_RestoredChanceRollsTheSame`: same RngStream seed, captured vs restored roller give the same 50 rolls;
  - `Clock_RestoreNightIndex_NextNightIsPlusOne`;
  - `Smelter_RestoreKeepsQueueAndProgress`.
- [ ] Run → fail. Implement. Run → pass with all EditMode tests. Snapshot.

### Task 3: Run saver, run request and the write triggers

**Files:**
- Create: `Gameplay/Save/RunRequest.cs`, `Gameplay/Save/RunSaver.cs`
- Modify:
  - `GameSession.cs`: restore from the request, and add `PlaySeconds`, ticked with unscaled time in `Update` while not paused;
  - `NightController.cs`: save at the end of `EndNight`, skip the mailman on restore, `RestoreMemory`;
  - `Breakable.cs`: `RestoreBroken()`;
  - `LootPickup.cs`: `SpawnKept(LootItem item, Vector3 pos, bool still)`;
  - `Smelting/Smelter.cs`: capture and restore its core;
  - `DistrictMap` sync on restore.
- Test: `Tests/PlayMode/SaveSceneTests.cs`

**Interfaces — Consumes:** Task 2 (all of it), Task 1 (reload). **Produces:**
```csharp
public static class RunRequest { public enum Kind { None, New, Continue }
  public static Kind Pending; public static SaveData Data;           // read and cleared by GameSession.Awake
  public static void StartNew(); public static void Continue(SaveData d); }
public static class RunSaver {
  public static SaveData Capture(GameSession s, NightController n);   // only valid in Day
  public static void Save();                                          // Capture + SaveStore.Write; no-op outside Day
  public static void ApplySession(GameSession s, SaveData d);         // seed, wallet, nodes (UpgradeService.SetLevel), pity, clock, play time
  public static void ApplyScene(SaveData d);                          // trees, kept loot, smelter, districts, NightController memory
}
NightController.RestoreMemory(int lastTip, int minionsLastNight)
Breakable.RestoreBroken()                     // broken look, no drops, no Broke event
LootPickup.SpawnKept(LootItem item, Vector3 position, bool still)
```
- **Broken yard-tree id:** the tree's GameObject path under `Graveyard/Decor` (stable, since the scene is generated). The implementer confirms it's unique and adds an assert in the test.
- **Restore order:**
  - `GameSession.Awake` → `ApplySession`;
  - `NightController.Start` → `ApplyScene`, after `EnterDay`, before the player can move.
- **Write triggers:**
  - end of `EndNight`;
  - `Upgrades.Purchased` while Day;
  - the Esc menu's Return/Quit in Day (Task 5 calls `RunSaver.Save()`);
  - after New, once `NightController.Start` has entered Day.
- [ ] Failing tests:
  - `Continue_NextNightIsIdentical`:
    - seed 12345; play night 1 (BeginNight, ready, BreakHalf, wait, EndNight, CloseReport);
    - buy two affordable nodes (F1 money via `Wallet.Add`) and `Save()`;
    - record a fingerprint of night 2: each grave's type and position, each node's position, kept-loot positions, and the loot rolled by digging every grave in `Grave.All` order;
    - reload with `RunRequest.Continue(SaveStore read)`, play night 2 the same way;
    - fingerprints equal, wallet and owned levels equal (Review Focus 1).
  - `New_WritesASaveAtOnce`: after the request and the first Day frame, `SaveStore.Exists` and `nextNight == 1`.
  - `QuitMidNight_WritesNothing`: the save's `nextNight` is unchanged after a BeginNight and a scene reload.
  - `Ledger_KeptLootSurvivesContinue`.
  - `BankedCoals_SmelterQueueSurvivesContinue`.
  - `BrokenYardTree_StaysBrokenAfterContinue`.
  - `DirectLoad_IsAFreshRun`: no request, so a random seed and no save written.
- [ ] Run → fail. Implement. Run → pass, plus `ClockOffTests`, `OvertimeSceneTests`, `SmelterSceneTests`. `SaveStore.PathOverride` points at a temp folder in every test. Snapshot.

### Task 4: Input actions, rebinding and settings

**Files:**
- Modify:
  - `Assets/InputSystem_Actions.inputactions`: add Player actions `Interact` (E), `Grasp` (F, hold), `Slot1`-`Slot4` (1-4), `CycleTool` (scroll Y, axis), `Pause` (Esc, keyboard; Start on gamepad);
  - `PlayerInputAdapter.cs` and `GreyboxHud.cs`: read actions only, no `Keyboard.current` keys except the debug F-keys;
  - `GameSettings.cs`: the full set plus apply;
  - `FirstPersonMotor.cs` (shake), `PlayerViewModel` (sway).
- Create: `Gameplay/Player/Rebinding.cs`, `Core/Audio/AudioBus.cs`, `Gameplay/Settings/SettingsApplier.cs` (applies display, vsync, frame cap, brightness and master volume; one instance, `DontDestroyOnLoad`, created by the first scene)
- Test: `Tests/EditMode/SettingsTests.cs`, `Tests/PlayMode/RebindTests.cs`

**Interfaces — Produces:**
```csharp
public static class GameSettings { // existing three, plus:
  public static float Brightness; public static bool CameraShake, ViewSway, VSync; public static int FrameCap; // 0 = off
  public static FullScreenMode DisplayMode; public static int ResolutionIndex;
  public static string BindingOverridesJson; public static void ResetToDefaults(); }
public static class AudioBus { public enum Channel { Master, Music, Effects, Ambience }
  public static float Get(Channel c); public static void Set(Channel c, float v01); public static float Volume(Channel c); } // Volume = channel x master
public static class Rebinding {
  public static void Start(InputAction a, int bindingIndex, Action onDone);   // interactive; Esc cancels; swaps on conflict
  public static void ResetAll(InputActionAsset asset); public static void Load(InputActionAsset asset); public static void Save(InputActionAsset asset); }
```
- **Ruling:** `AudioBus` replaces the spec's AudioMixer. A mixer asset can't be made from code without internal editor API, the game has no sounds yet, and the bus gives the same four sliders. If wrong: a mixer is added later and the bus forwards to its exposed parameters.
- **Brightness** sets `ColorAdjustments.postExposure` on the global Volume's profile instance (`VP_Night`), once per change.
- **Frame cap and vsync:** off means `targetFrameRate -1`; vsync on ignores the cap.
- **Pause can't be rebound:** it's left out of the rebind list.
- [ ] Failing tests:
  - `Defaults_MatchTheSpec`: sensitivity 1, FOV 75, invert off, brightness 0, shake on, sway on, vsync on, cap off, volumes 1.
  - `Settings_SurviveARestart`, simulated by clearing the statics and reloading from PlayerPrefs.
  - `AudioBus_MasterScalesChannels`.
  - `Rebind_ConflictSwaps` (Review Focus 4): rebind Interact to Space; Jump is now on E.
  - `Rebind_SurvivesReload`.
  - `Rebind_ResetAllRestoresDefaults`.
  - `PlayerInput_ReadsActionsNotKeys`: an IL scan of `PlayerInputAdapter` for `eKey`, `fKey`, `digit1Key` and `escapeKey`, like `ResourceIconTests` scans the HUD.
  - `CameraShakeOff_KickDoesNothing`.
- [ ] Run → fail. Implement. Run → pass, plus `LootCueTests` (E and F through actions), `InputGateTests`, `StaminaSceneTests`. Snapshot.

### Task 5: Options screen and the Esc menu

**Files:**
- Create: `UI/OptionsView.cs` (UI Toolkit, built in code, tabs Controls / Graphics / Audio / Comfort), `UI/PauseMenu.cs` (its own `UIDocument` under `Systems/PauseMenu`, sorting above the tree's panel), `UI/ConfirmDialog.cs` (shared yes/no)
- Modify:
  - `GreyboxHud.cs`: remove `DrawSettings` and `_paused` drawing. The HUD asks `PauseMenu.IsOpen`, and Esc routing goes paper, then shop, then options, then the menu toggle.
  - `GameSettings`/`InputGate` usage.
  - `GreyboxSetup.cs`: build and wire the menu in the scene.
  - `Data/UI/GraveyardTheme.tss`: classes for the menu, the options rows and the dialog.
- Test: `Tests/PlayMode/PauseMenuTests.cs`

**Interfaces — Consumes:** Task 4 (`GameSettings`, `AudioBus`, `Rebinding`), Task 3 (`RunSaver.Save`). **Produces:**
```csharp
public sealed class OptionsView { public OptionsView(VisualElement host, InputActionAsset actions, bool showWindowsGraphics);
  public void Open(Action onClose); public void Close(); public bool IsOpen { get; } }
public sealed class PauseMenu : MonoBehaviour { public bool IsOpen { get; } public void Open(); public void Close(); public static PauseMenu Active; }
public static class ConfirmDialog { public static void Show(VisualElement host, string text, string yes, string no, Action onYes); }
```
- **Look:** the paper and tree style (off-white paper panel, ink text, IM Fell English once Task 6 adds the font; the UI default until then).
- **Navigation:** keyboard and gamepad through UI Toolkit focus. Every control is reachable with arrows/Tab and Enter.
- **Return to Menu:** `SceneManager.LoadScene("Title")`, or reload `Graveyard` as a fresh run if Title isn't in the build yet (Task 6 adds it).
- **Hidden menu cost:** the pause menu is display:none and has no per-frame code while closed.
- [ ] Failing tests:
  - `Esc_ClosesShopFirst_ThenOpensMenu` (Review Focus 5).
  - `Menu_PausesTimerAndMinions_ResumeRestoresLock` (Review Focus 5): the clock's Remaining doesn't change over 30 frames with the menu open; after Resume, `InputGate.Blocked` is false and timeScale is 1.
  - `ReturnMidNight_AsksFirst`: the confirm is shown and no save is written until yes.
  - `ReturnInDay_SavesAndLeaves`.
  - `Options_ChangeSensitivity_AppliesAndPersists`.
  - `QuitHiddenOnWebGL`: the flag forced through a test hook.
- [ ] Run → fail. Implement. Run → pass, plus `OvertimeSceneTests` (prompt hidden while paused), `ClockOffTests`.
- [ ] Shots `Review/menus/pause.png`, `options_{controls,graphics,audio,comfort}.png`, rendered like `ReportShotTests` (Explicit `MenuShotTests`). Snapshot.

### Task 6: Fonts, title scene and backdrops

**Files:**
- Create:
  - `Editor/TitleSetup.cs`: menu *Graveyard Shift/Build Title Scene*; also run by `BuildGreyboxScene`. It builds `Scenes/Title.unity` (camera, UIDocument, `TitleScreen`, `SettingsApplier`) and sets the build scenes to `Title` first, then `Graveyard`.
  - `UI/TitleScreen.cs`.
  - `Art/Fonts/` (both TTFs, OFL.txt, `FA_Creepster`, `FA_IMFellEnglish`).
  - `Art/Textures/UI/T_TitleStill.png`.
  - `StreamingAssets/title_drift.mp4`.
  - `Tests/PlayMode/TitleVideoCapture.cs`: rename the spike `TitleDraftCapture.cs`; it stays Explicit.
- Modify:
  - `Editor/ReleaseBuilds.cs`: the WebGL build deletes `StreamingAssets/title_drift.mp4` from its output; both builds include both scenes.
  - `Data/UI/GraveyardTheme.tss`: title classes.
- Test: `Tests/PlayMode/TitleTests.cs`

**Interfaces — Consumes:** Task 3 (`RunRequest`, `SaveStore`), Task 5 (`OptionsView`, `ConfirmDialog`).

**Fonts:**
- Download `ofl/creepster/Creepster-Regular.ttf` and `ofl/imfellenglish/IMFellEnglish-Regular.ttf`, plus each folder's `OFL.txt`, from `https://github.com/google/fonts` (raw files). Each goes in its own new folder first, and the file type is checked as TrueType before copying into Assets.
- If a path has moved, find the file in that folder of the repo, never another site.
- Make each `FontAsset` with `FontAsset.CreateFontAsset` (dynamic) in `TitleSetup`.

**Still:** the painted treatment of a hero frame, with no text, 1920x1080.
- Use `Review/title_draft/painted_base.png` (made by the throwaway `title_draft.py` in the session scratchpad) until the owner supplies a paint-over.
- Copy it into `T_TitleStill.png` (sRGB, no mips, clamp).

**Video:**
- `TitleVideoCapture` renders 33 s of drift at 1280x720 / 30 fps along a path chosen so nothing passes behind the menu column (x > 0.55 of the screen, y < 0.75):
  - start 5 s after nightfall, everything bought;
  - player out of shot with the view-model hidden, as the spike does.
- Encode with ffmpeg (offline, documented in CLAUDE.md): a 3 s crossfade of the end into the start (`xfade`), H.264 CRF 23, `yuv420p`, faststart. The target is 15 MB or less: if it's bigger, raise the CRF, never above 28.

**TitleScreen:**
- Backdrop:
  - `Edition.IsDemo` → the still as the root background (scale-and-crop);
  - else a `VideoPlayer` (url, isLooping, no audio track) into a RenderTexture shown as the background, with the still as the fallback until the first frame (`prepareCompleted`) or on an error.
- Title: "THE GRAVEYARD" over "SHIFT" in Creepster, green #AAF06E with a soft glow, top right. The tagline "Every night, the dead get a fresh start. So do you." in IM Fell English italic-like (regular is fine).
- Menu items as listed in the Global Constraints, the first focused, a fade to black, and `SceneManager.LoadSceneAsync("Graveyard")` after `RunRequest`.
- `GameSettings` and the `AudioBus` are applied here at launch.

- [ ] Failing tests:
  - `NoSave_ShowsNewShiftOnly`.
  - `Save_ShowsContinueWithNightAndTime`: "Night 4 · 1 h 12 m".
  - `CorruptSave_ShowsNewShiftOnly` (Review Focus 2).
  - `NewShift_WithSave_AsksFirst`.
  - `Continue_LoadsGraveyardInTheDay`.
  - `Demo_UsesTheStill_FullUsesTheVideo`.
  - `BuildScenes_TitleFirst`: an EditMode check of `EditorBuildSettings.scenes`.
- [ ] Run → fail. Implement. Run → pass.
- [ ] Shots `Review/title/title_{demo,full}.png`.
- [ ] Build the WebGL demo and the Windows full game:
  - the WebGL output has no `title_drift.mp4`;
  - the Windows output has it;
  - restore `ProjectSettings.asset`.
- [ ] Snapshot.

### Task 7: Docs and the whole suite
- [ ] Update CLAUDE.md:
  - a new "Title, save and options" section: flow, save fields and triggers, `RunRequest`, `SaveStore` paths, the static reset, settings keys, `AudioBus`, rebinding, the title backdrops, the video capture and encode commands, fonts and licence;
  - the Layout block;
  - the controls line under Greybox workflow 3: Esc menu.
- [ ] Delete `Tests/PlayMode/TitleDraftCapture.cs` if Task 6 didn't rename it.
- [ ] Full EditMode and PlayMode suites green.
- [ ] `LateGameStress_EverythingUnlocked` passes its lock: nothing new runs per frame at night.
- [ ] Snapshot.
