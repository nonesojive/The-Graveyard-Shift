# Title screen, save and options — design

Owner request 2026-11-22 ("a good looking Title screen/main menu, save system, fully fleshed out options/settings and the tutorial"). The tutorial is a separate design (group 3); this covers the other three. Deadline Nov 30.

## Intent
The game should open like a finished game. You land on a title screen. Continue picks the run up where you left it. Options covers what players expect from a PC or browser game. Today the game drops you straight into the workshop with a new random run every launch, and the only settings are three sliders on a temporary IMGUI panel.

## Decisions (owner)
- **Title backdrop:** the browser demo shows a **painted still**; the Windows full game shows the **night drift** (a slow camera move over the yard while minions work).
  - The drift is a **pre-rendered video loop** for now. A live in-engine attract night is a later option if the video gets repetitive.
  - Drafts: `Review/title_draft/` (A painted, B drift).
- **Save slots:** **one** save slot.
- **Menu set:** Continue, New Shift, Options, Quit. Continue only shows with a save. Quit doesn't show in the browser. The draft layout has the title top right over the sky and the menu under it.

## Goals
1. **Save.**
   - One run per install (one per browser for the demo).
   - Written automatically. Continue restores it exactly: the same seed, so the same nights and papers.
2. **Options.** One screen, used from the title and from the Esc menu:
   - **Controls:** mouse sensitivity, invert Y, field of view, and key rebinding for every action, with reset to defaults.
   - **Graphics:**
     - quality (Windows: PC; browser: Browser only, no choice);
     - Windows only: resolution, display mode (fullscreen / borderless / windowed), vsync, frame cap;
     - brightness.
   - **Audio:** master, music, effects and ambience volumes. They drive an `AudioMixer` that's ready for sounds that don't exist yet.
   - **Comfort:** camera shake on/off (the blow kick), view-model sway on/off.
   - Stored in PlayerPrefs, applied at launch.
3. **Title screen.**
   - Its own small scene, loaded first.
   - The backdrop for the edition (still or looping video).
   - The game's logo type and a menu that works with mouse and keyboard.
   - New Shift asks before it overwrites a save.
4. **Esc menu** (replaces the IMGUI settings panel): Resume, Options, Return to Menu, Quit (Quit is Windows only).

## Non-goals
- More than one save slot.
- Cloud saves.
- Saving mid-night: a night always restarts from its Day.
- Gamepad rebinding UI (the gamepad keeps its default bindings).
- A live attract mode.
- The tutorial.
- Real sounds (the owner is gathering them; this only builds the mixer and sliders).

## Anti-goals
- **A save that silently desyncs.** A restored run must play the same next night as the run that wrote it. The test is the save round trip, and it never compares by eye.
- **Making the 60 fps floor worse.** The title video plays only on the title scene; nothing new runs per frame in the night.
- **Losing a player's progress to a schema change.** The save carries a version, and an unreadable save is kept aside, never deleted.

## The save

### When it writes
1. When a night ends: in `NightController.EndNight`, after the Ledger keeps loot and the smelter's `EndNight`.
2. After every purchase at the counter.
3. On Return to Menu or Quit while in the Day.

Quitting mid-night writes nothing. That night is lost, and Continue starts at its Day, like a dawn reset.

### What it holds
| Field | Contents |
|---|---|
| Version | the save's schema version |
| Edition | Demo or Full |
| Run seed | the run's seed |
| Night | `NightIndex` |
| Wallet | current, lifetime and this-night per resource |
| Owned nodes | upgrade ids and levels, restored through `UpgradeService.SetLevel`; stats, districts and the smelter follow from them |
| Grave-goods pity | per grave type, `PityRoll.CurrentChance` |
| Broken yard trees | stable ids, from the scene path or an index in `Decor` |
| Ledger's kept loot | each item's `LootDef` name, position and lying-still flag |
| Banked Coals | the smelter's queue, fuel and in-progress smelts |
| Last tip | the last night's tip id |
| Play time | minutes played, for the title's Continue line, e.g. "Night 14 · 1 h 12 m" |

### Where it lives
- **Windows:** JSON (`JsonUtility`) in `Application.persistentDataPath/save.json`, written to a temp file and then swapped in.
- **WebGL:** PlayerPrefs, which is IndexedDB-backed, under a single key.

### Loading
1. Continue loads the Graveyard scene with the save.
2. `GameSession` rebuilds from it before the first Day instead of rolling a new seed.
3. The player starts in the workshop and the mailman doesn't come.

New Shift deletes the save and starts fresh.

### Making the scene reload-safe
Return to Menu, then Continue, reloads the Graveyard scene, which the game has never done. Every static registry is reset on scene load, not only at play-mode entry (`SubsystemRegistration`). That covers `LootPickup`'s pool, `Loose` and `Kept`, `Grave.All`, `CarryStack.All`, `WorkRegistry`, `LootCue` and the others. This closes the known latent bug noted in CLAUDE.md.

### Tests
- Round trip: play to night N, save, load in a fresh scene, and the next night's graves, loot rolls, tip and wallet are identical to the run that never stopped.
- A save of every version is read or set aside.
- Two scene reloads leave no stale registry entries.

## The options
- **UI:** UI Toolkit, built in code like `UpgradeTreeView`, on `PS_UpgradeTree` with `GraveyardTheme.tss`. It uses the same graveyard look as the paper and the tree. There's one `OptionsView`, used by both the title and the Esc menu.
- **Store:** `GameSettings` grows from three values to the full set, each a PlayerPrefs key with a default, with an apply-at-launch step.
- **Rebinding.** Today E, F, 1-4, the mouse wheel and Esc are read straight from the devices in `PlayerInputAdapter`.
  - They move into `InputSystem_Actions` as actions: Interact, Grasp, Slot1-4, CycleTool, Pause.
  - Each action is rebound with the Input System's interactive rebind.
  - Overrides are saved as the action asset's override JSON.
  - Esc and Pause can't be rebound away (you always have a way out).
- **Brightness:** a post-exposure on the global Volume, from −1 to +1 EV. It's one value and costs nothing per frame.
- **Audio:** an `AudioMixer` with Master/Music/Effects/Ambience groups and exposed volume parameters, set in dB from the 0-100% sliders.

## The title screen
- **Scene and flow:** `Scenes/Title.unity` is first in the build. Continue and New Shift load `Graveyard` with an async load and a fade.
- **Backdrop:**
  - Demo: a full-screen image.
  - Full: a `VideoPlayer` looping an H.264 drift clip, filmed by a capture tool (the spike in `TitleDraftCapture` becomes an editor menu). The path is picked so nothing crosses behind the menu, and it's about 30 s with a crossfaded seam.
  - The still is a hero frame through the paint treatment. A hand or AI paint-over can replace it later; AI needs the owner's yes, since it spends Adobe credits.
- **Logo:** the title in a free display font (OFL, from Google Fonts; the download needs the owner's OK). It's placeholder Georgia until then.
- **Menu:**
  - Keyboard: arrows/WS and Enter.
  - Mouse: hover and click.
  - Gamepad: navigation through UI Toolkit.
- **Continue line:** under the button, e.g. "Night 14 · 1 h 12 m".

## Approaches considered
- **Title backdrop.** Chosen: (a) a pre-rendered video loop, which is smooth, instant and leaves the save untouched. Rejected for now: (b) a live attract night with a throwaway session, which costs a nightfall before the menu and is the riskiest code a week from the deadline.
- **Save format.** Chosen: (a) a JSON snapshot of run state at clock-off. Rejected: (b) recording the purchase history and replaying it, which is fragile once content prices change.
- **UI.** Chosen: (a) UI Toolkit, like the tree and the paper. Rejected: (b) uGUI, a second UI system; (c) the IMGUI that exists today, which is temporary.

## Rules settled after the builder check (designer's calls, owner may veto)
1. **New Shift writes at once.**
   - After the confirm, the old save is replaced by a fresh run's save: night 1 next, Day, empty wallet.
   - So Continue always exists once a run has started, and nothing is lost between the confirm and the first clock-off.
2. **The save's night** is the next night to play: `NightIndex` + 1 once a night has ended.
   - Quitting mid-night and pressing Continue replays that night with the same seed and pity, so it's the same graves and the same loot. This is accepted: it's a single-player game, and re-rolling a night gains nothing, since it's identical.
   - The round-trip test compares a run that saved at clock-off of night N and reloaded against one that never stopped, both playing night N+1.
3. **The paper** needs no history. Every pool is drawn from `NightRng.Events` for that night and from that night's own report, and only the tip remembers the last night (`_lastTip`, saved). Continue doesn't show a paper.
4. **Tutorial flag:** the save carries `tutorialDone` (per run). New Shift starts with it false, and the tutorial design decides what it triggers. An "experienced" skip toggle may live in PlayerPrefs; that's for the tutorial design. Adding the field now avoids a schema bump.
5. **Opening Graveyard directly** (editor, tests, dev builds) without a title hand-off starts a fresh run as today, and no PlayMode test changes. The title passes its choice through a static `RunRequest` (New or Continue with the loaded save), read and cleared by `GameSession.Awake`.
6. **Esc** closes whatever is open first: the shop, the paper or options. With nothing open, it opens the Esc menu.
   - The Esc menu pauses the game (`Time.timeScale` 0; the minions and the clock stop) and frees the cursor.
   - From the menu:
     - Return to Menu or Quit mid-night asks first: "Leave now? Tonight's work is lost."
     - In the Day they save and go.
7. **Quit** in the editor stops Play mode, and in the browser it's hidden.

## Left to the builder
- The exact JSON shape.
- Ids for broken trees.
- The options screen's tab layout.
- The video's encode settings: keep the Windows download growth around 15 MB.
- Which font, once approved.
