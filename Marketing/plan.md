# Marketing implementation plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Screenshots, six 40-45 s trailers and the itch.io store art by Nov 29; the Steam asset set after the jam.

**Architecture:** Shots are code: Explicit PlayMode capture tests set a game state, move a director camera (or drive the player through the real verbs) on a fixed `Time.captureDeltaTime`, and write PNG frames. Python (PIL, pytest) makes the logo, cards, key-art crops and the size check; ffmpeg assembles each trailer from an edit list (JSON) plus the music. Owner-gated drafts sit between stages.

**Tech Stack:** Unity 6000.3.8f1 URP (PlayMode NUnit, Explicit), Python 3.13 + Pillow 12 + numpy + pytest, ffmpeg 8.1.2 (WinGet path below).

**Spec:** `Marketing/spec.md` (approved 2026-11-22). Read it with this plan.

## Global Constraints

- Captures at the **PC** quality level (`QualitySettings.SetQualityLevel` by name "PC"), post-processing on, FXAA; never the Browser tier.
- Demo cuts and the itch screenshots show only demo-reachable content: `Edition.Current = EditionKind.Demo` before `LateGameSetup.BuyEverything` (it respects the cap: no smelter, no district Plots nodes, depth ≤ 2).
- Trailers: 1920x1080, 30 fps, H.264 `yuv420p` + AAC 48 kHz, 8-12 Mbps, `-movflags +faststart`, 40.0-45.0 s; every joke and the call to action on screen as text.
- Store sizes exactly as the spec's tables (one source of truth: `Marketing/tools/sizes.json`, Task 1).
- Capsules and library art: no text but the game's name; the library hero: no text.
- Fonts: Creepster (logo), IM Fell English (cards), from `Assets/_Game/Art/Fonts/`.
- Music: `Marketing/music/` only, never committed. Recruitment: Casual Vol2 Beetle March; growth: Epic Underworld; spooky: Horror Vol5 Phobia (WAV stems extracted from the Ovani zips in `%USERPROFILE%\Desktop\Game Dev Assets\sounds`).
- Unity: before any Unity run, SendMessage the main session (`local_d441a38b-9347-4f43-abcb-add270c35342`) and confirm no editor or batch Unity has the project open; batch runs with `UNITY_MCP_DISABLE_BATCH=1`, never `-nographics`; check `Application.dataPath` before state-changing MCP commands. Never edit the intro-tutorial session's files.
- HUD-on shots only after the owner says the fixes are in.
- No commits unless the owner asks. Never commit `ProjectSettings/ProjectSettings.asset`, `Assets/_Recovery*`, `results/`, playtest PNGs, `forge.toml`.
- ffmpeg: `%USERPROFILE%\AppData\Local\Microsoft\WinGet\Packages\Gyan.FFmpeg_Microsoft.Winget.Source_8wekyb3d8bbwe\ffmpeg-8.1.2-full_build\bin\ffmpeg.exe` (ffprobe beside it). Shell: PowerShell.

## Review Focus

1. A demo-state capture that quietly shows a full-game thing (a smelter left in the scene, a district beyond the five) → `MarketingStates.Demo` asserts no `Smelter` is active and the open district set ⊆ the demo's five (Task 2).
2. Frames rendered before the night is ready or while summons are mid-air look broken → capture starts only after `night.UntilNightReady()` plus a settle count; the proof shot's contact sheet is checked by eye (Task 2).
3. A trailer that reads wrong muted or whose first 6 s mean nothing alone → the review step plays the first 6 s on their own and the whole cut muted (Task 6).
4. An asset that is the right size but the wrong format (alpha on the JPG app icon, no alpha on the library logo) → `check_sizes.py` checks mode and format too (Task 1).
5. A YouTube Content ID claim on the Ovani track on launch day → the first finished cut is uploaded unlisted by the owner by Nov 27 (Task 6 step).

---

### Task 1: Size manifest and checker

**Files:** Create `Marketing/tools/sizes.json`, `Marketing/tools/check_sizes.py`, `Marketing/tools/test_check_sizes.py`.

**Interfaces:** Produces `check(root: Path, manifest: dict) -> list[str]` (problems; empty = pass) and CLI `python Marketing/tools/check_sizes.py [--store itch|steam|all]` exiting 1 on any problem. `sizes.json` entries: `{"path": "store/steam/header_capsule.png", "w": 920, "h": 430, "formats": ["png","jpg"], "alpha": null|true|false, "max_mb": null}`; video entries: `{"path": "trailers/recruitment_demo.mp4", "video": {"w":1920,"h":1080,"fps":30,"min_s":40,"max_s":45,"min_kbps":5000,"vcodec":"h264","acodec":"aac"}}`; screenshot globs: `{"glob": "screenshots/steam/*.png", "w":1920, "h":1080, "min_count":5}`.

- [ ] Write tests: `test_wrong_size_reported` (a 921x430 PNG at the header path → one problem naming expected 920x430); `test_jpg_app_icon_rejects_alpha`; `test_logo_requires_alpha`; `test_missing_file_reported`; `test_screenshot_glob_counts` (4 files, min 5 → problem); `test_video_probe` (a 2 s 1920x1080 test clip made with ffmpeg `testsrc` in a tmp dir against `min_s: 1, max_s: 3` → no problems; against `min_s: 40` → problem).
- [ ] Run `python -m pytest Marketing/tools -q` → fails.
- [ ] Implement with Pillow for images (size, `format`, `mode` has alpha) and ffprobe JSON for video.
- [ ] Fill `sizes.json` with every row of the spec's Steam and itch tables (Steam rows marked `"store": "steam"`, itch rows `"store": "itch"`; trailers `"store": "both"`).
- [ ] Tests pass.

### Task 2: Capture harness and the proof shot

**Files:** Create `Assets/_Game/Tests/PlayMode/Marketing/MarketingStates.cs`, `MarketingShot.cs`, `MarketingProofCapture.cs` (all in the existing `GraveyardShift.Tests.PlayMode` assembly; no asmdef changes).

**Interfaces:**
- `static class MarketingStates`: `IEnumerator Night1(NightController night)`, `IEnumerator Demo(GameSession s, NightController night)`, `IEnumerator Full(GameSession s, NightController night)`; each loads nothing (the caller loads `Assets/_Game/Scenes/Graveyard.unity` with `EditorSceneManager.LoadSceneAsyncInPlayMode`), sets `Edition.Current`, buys (`LateGameSetup.BuyEverything`), `LateGameSetup.LongNight`, `night.BeginNight()`, `yield return night.UntilNightReady()`, then `settleFrames` (default 150). `Demo` asserts the Review Focus #1 rule.
- `sealed class CamKey { float t; Vector3 pos; Vector3 lookAt; float fov; }` and `static class MarketingShot`: `IEnumerator Render(string outDir, int w, int h, float seconds, IReadOnlyList<CamKey> keys, float fps = 30, bool hidePlayerModel = true)`: Catmull-Rom through positions, smoothstep-eased time, a new Camera copied from the player camera (`renderPostProcessing = true`, FXAA), PC quality, writes `f0000.png...`; `void Still(string path, int w, int h, CamKey key)`.
- Owns the `Time.captureDeltaTime` set/reset (reset in a `finally`).

- [ ] Before anything: message the main session, confirm Unity is free.
- [ ] `MarketingProofCapture.Proof_PortalPush`: Full state, a 5 s push toward the portal at 1920x1080 into `Marketing/captures/raw/proof/`.
- [ ] Run it: batch `Unity.exe -batchmode -projectPath "<game>" -runTests -testPlatform PlayMode -testFilter MarketingProofCapture -testResults <scratch>/proof.xml` (env `UNITY_MCP_DISABLE_BATCH=1`), or by reflection over MCP if the editor is open and the main session says so.
- [ ] Contact sheet: `ffmpeg -i f%04d.png -vf "select=not(mod(n\,15)),scale=480:-1,tile=5x2" proof_sheet.png`; check by eye: 150 frames, smooth motion, nothing half-summoned, PC look (bloom, fog, outlines).
- [ ] Encode a test MP4, send the sheet and MP4 to the owner (proof of method, no approval gate).

### Task 3: Screenshots

**Files:** Create `Marketing/shotlist.md`, `Assets/_Game/Tests/PlayMode/Marketing/MarketingStillsCapture.cs`; output `Marketing/captures/stills/{itch,steam}/*.png` (3840x2160), `Marketing/screenshots/{itch,steam}/*.png` (1920x1080 Lanczos), `Marketing/screenshots/contact_sheet.png`.

**Interfaces:** Consumes `MarketingStates`, `MarketingShot.Still`. Produces named stills `NN_slug.png` used by Tasks 4 and 7.

- [ ] Write `shotlist.md`: the spec's ten screenshot candidates, each with state (Night1/Demo/Full), camera key (pos, lookAt, fov), HUD off, which set(s). First-person shots (3, 4) pose the player through `PlayerVerbs`/`CarryStack` and render the player camera with the view-model on.
- [ ] `MarketingStillsCapture.Stills_Demo` and `.Stills_Full`; run; downscale.
- [ ] Contact sheet (numbered thumbnails, both sets) → SendUserFile → **owner picks** (gate). Record picks in `shotlist.md`.
- [ ] `check_sizes.py --store itch` passes for screenshots.

### Task 4: Trailer plans and storyboards

Use `opengame-trailer-plan` (carry the method over; skip browser parts).

**Files:** Create `Marketing/trailers/<name>/plan.md` and `Marketing/trailers/<name>/edl.json` for `recruitment`, `growth`, `spooky`; `Marketing/tools/beats.py`; `Marketing/tools/cards.py`; `Marketing/tools/animatic.py`; output `Marketing/trailers/<name>/storyboard.png` and `animatic.mp4`.

**Interfaces:**
- `beats.py <wav> -> beats.json` (`{"bpm": float, "beats": [s...], "downbeats": [s...]}`, onset/autocorrelation with numpy; check against a click track by ear in the animatic).
- `cards.py`: `render_card(text: str, small: str|None, size=(1920,1080), style="ad"|"logo"|"cta") -> Image` (RGBA, transparent background, IM Fell English, Creepster for the logo).
- `edl.json`: `{"track": "music/<file>.wav", "fps": 30, "cuts": [{"start": s, "end": s, "shot": "shot_id", "cut": "demo"|"full"|"both", "card": {...}|null}]}`; every cut boundary on a beat from `beats.json`.
- `animatic.py <edl> --cut demo|full` → MP4 of stills (from Task 3 or the proof frames, placeholders where missing) with cards, on the music.

- [ ] Extract the three chosen tracks (Main + Intensity 1/2 WAV) into `Marketing/music/chosen/`.
- [ ] Beat-map them; write each `plan.md` from the spec's beat sheets, timed to bars; list every shot with state, camera and length in `shotlist.md`.
- [ ] Build storyboards (contact sheet of shot stills with timecodes and card text) and animatics for all six cuts → SendUserFile → **owner approves beats** (gate).

### Task 5: Trailer captures

**Files:** Create `Assets/_Game/Tests/PlayMode/Marketing/MarketingTrailerCapture.cs` (one `[UnityTest, Explicit]` per shot group: `Wides_Night1`, `Wides_Demo`, `Wides_Full`, `FirstPerson_Demo`, `FirstPerson_Full`), `Marketing/tools/fp_actor.md` (how the scripted player moves).

**Interfaces:** Consumes `MarketingStates`, `MarketingShot.Render`. Produces `Marketing/captures/raw/<shot_id>/f%04d.png` for every `shot` id in the EDLs, each 0.5 s longer at both ends than its EDL use (handles).

- [ ] Wide/cinematic shots (HUD off) for all three trailers first.
- [ ] First-person shots: drive `FirstPersonMotor.SetMoveInput/Look` and `PlayerVerbs.Dig`, pick-ups and portal deposits through the real verbs; add a small hand-held sway (≤ 0.4° at ~0.7 Hz).
- [ ] **Wait for the owner's "fixes are in"** before HUD-on shots; the HUD is IMGUI, so HUD-on shots run in the open editor's Game view and grab with `ScreenCapture.CaptureScreenshotAsTexture()` per stepped frame (confirm the Game view is set to 1920x1080 first).
- [ ] Contact sheet per shot (every 10th frame), check: no pops, no half-summoned graves, nothing demo-forbidden in demo shots.
- [ ] If a scripted first-person shot looks stiff, ask the owner for a played take (fallback).

### Task 6: Cuts

Use `opengame-trailer-make`, then `opengame-trailer-review-and-improve`.

**Files:** Create `Marketing/tools/cut.py`; output `Marketing/trailers/<name>_<demo|full>.mp4` (6), `Marketing/trailers/<name>_<cut>_thumb.png` (a 1920x1080 frame, no text), `Marketing/trailers/review/<name>_<cut>_sheet.png`.

**Interfaces:** `cut.py <edl> --cut demo|full --out <mp4>`: builds an ffmpeg filter graph from the EDL (frame sequences, card overlays from `cards.py`, music with the Intensity layer switches the plan names, a light SFX bed from the owner's Ovani SFX packs, -14 LUFS integrated, fades on the last bar).

- [ ] Cut the recruitment demo cut first; review (contact sheet every second, muted watch, first 6 s alone, ffprobe read-back, `check_sizes.py`); send to the owner.
- [ ] Owner uploads it unlisted to YouTube by Nov 27 to test for a Content ID claim; if claimed, switch to Vimeo or a shortlist track (re-cut).
- [ ] Cut the other five; review each the same way; send.
- [ ] Owner notes → revise → re-review.

### Task 7: GIFs, itch art and copy

**Files:** Create `Marketing/tools/gif.py`, `Marketing/tools/logo.py`, `Marketing/tools/keyart.py`; output `Marketing/gifs/*.gif` (2-3, 640 wide, < 5 MB), `Marketing/store/source/logo.png` (1280 wide, transparent), `Marketing/store/itch/cover.png` (630x500), `Marketing/store/itch/banner.png` (960x300, transparent), `Marketing/store/itch/background.png` (1920x1080), `Marketing/copy/{itch,steam}.md`, `Marketing/copy/tagline.md`.

- [ ] Logo: Creepster, green with a darker drip shadow, styled like the title screen (`Review/title/title_full.png`); transparent PNG.
- [ ] Key-art render (a new still in `MarketingStillsCapture`, `KeyArt_Full` at 3840x2160 plus a 3840x1240 framing), composed with the logo; one sheet showing every crop (itch cover, banner, and the Steam shapes) → SendUserFile → **owner approves key art** (gate).
- [ ] GIFs from capture frames (palette-gen two-pass ffmpeg): dig→carry→deposit, skeletons rising, the yard filling.
- [ ] Copy: tagline, itch one-line summary, itch long description (with controls, credits, the AI-assistance disclosure), Steam short (≤ 300 chars) and long descriptions, tag suggestions → **owner edits** (gate).
- [ ] `check_sizes.py --store itch` passes.

### Task 8: README and the itch hand-off (by Nov 29)

**Files:** Create `Marketing/README.md`.

- [ ] Table: every file → which store, which field on the page (itch: Cover image, Banner, Background, Screenshots, Trailer URL, description embeds; Steam: each asset slot), with its size.
- [ ] `check_sizes.py --store itch` and the six trailers pass; ask the owner which exports to commit.

### Task 9: Steam assets (after the jam)

**Files:** output `Marketing/store/steam/{header_capsule,small_capsule,main_capsule,vertical_capsule,page_background,library_capsule,library_header,library_hero,library_logo,shortcut_icon,app_icon,event_cover,event_header}.{png|jpg}`, `Marketing/screenshots/steam/` final picks.

- [ ] Crops and layouts from the approved key art (`keyart.py`); small capsule: the logo nearly fills it, checked at 184x69 and 120x45; hero: no text, subject inside the 860x380 safe area at 1920x620; library logo: logotype only, transparent; app icon JPG without alpha; shortcut icon 512 PNG.
- [ ] Sheet of all Steam assets → **owner approves**.
- [ ] `check_sizes.py --store steam` passes; README updated.
