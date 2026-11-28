# The Graveyard Shift: marketing spec

Status: **approved by the owner 2026-11-22** (builder check done, owner's answers folded in). Decisions below marked *owner* were made with the owner in the brainstorm. Items marked *my call* are proposals the owner can overrule.

## Intent

The game goes on itch.io on **Nov 29** as a free browser demo for GitHub Game Off 2026. A Steam page follows in a few weeks; the full game keeps being developed after the jam and has no release date. The store pages need to make a jam player or a Steam browser get the joke and the loop in seconds: *you work the night shift in a graveyard, dig up the dead, haul them to a portal, and grow a crew of skeleton workers*, told with the game's running gag (you signed a free trial with Afterlife Necromancer Industries and now work for them).

**Order (owner):** the itch trailer and itch page come first; the Steam page, wishlist assets and the full-game trailers come after.

## Goals

1. **Screenshots** for both stores (Steam: at least 5 at 1920x1080 or larger, 16:9; itch: 3-5).
2. **Trailers:** three trailers, each in **two cuts** (owner), so **six videos**, 40-45 s each, 1920x1080 MP4:
   - **Recruitment ad** (tongue-in-cheek corporate commercial): the itch trailer.
   - **Growth montage** (exciting, almost no text): Steam's first trailer (Steam asks for it to be "primarily gameplay").
   - **Spooky atmosphere first** (moody, then the comedy reveal): teaser for social posts and Steam's second slot.
   - Each trailer has a **demo cut** (only what the browser demo reaches; ends on "Play free in your browser" + the itch link) and a **full cut** (the whole game: smelter, every district, the big crew; ends on the logo, "Coming to Steam", "Wishlist now").
3. **Every store asset** at the exact required sizes (table below), checked by a script.
4. **Copy:** tagline, short and long descriptions for each store, tags.
5. **GIFs** for the itch page body and social posts.
6. `Marketing/README.md`: every file and where it goes on each store page.

## Non-goals

- The intro cutscene (car, squirrel, crash, wormhole, Linda) never appears in a trailer (owner: new players should see it fresh).
- No new 3D art for marketing. If a shot needs a new model, it goes through AssetForge with the owner's approval, never generated here.
- No Photoshop generative fill or any paid generation without the owner's yes.
- No in-game sound work: the trailers carry their own mix; the game's audio (`Docs/sound-list.md`) is separate.
- No Steam page setup or itch page publishing: this produces the files and the copy; the owner uploads them.

## Anti-goals (failure even if it works)

- Visuals duller than the game: every capture runs at the **PC** quality level, post-processing and FXAA on, never the Browser tier.
- A demo cut showing anything the demo can't reach (the smelter, district Plots nodes, nodes past depth 2, more than the demo's crew).
- Capsule or library art with any text besides the game's name (Steam rule), or a hero with any text at all.
- A trailer that only works with sound on (Steam: it must work muted; itch plays it from YouTube).
- Raw licensed audio or large raw video committed to the public repo.
- Touching the intro-tutorial session's files, or running Unity in a way that collides with its editor.

## Constraints

- **Unity:** one Unity process for this project at a time; no batch mode while an editor has it open (`UNITY_MCP_DISABLE_BATCH=1` on batch runs); never `-nographics`; never touch other projects' Unity processes; check `Application.dataPath` before every state-changing Unity MCP command. The intro-tutorial session (`local_dba98a11...`) shares this checkout and may have the editor open: check for a running Unity first and wait rather than collide.
- **Files:** don't edit the intro-tutorial session's files (its spec: `Docs/superpowers/specs/2026-11-22-intro-tutorial-design.md`). Capture code goes in new files only.
- **Licences:** CC0, OFL, the owner's own work, or the owner's Ovani Sound licence (Humble Bundle). Ovani terms (https://ovanisound.com/policies/terms-of-service, updated 2026-10-30): games and films OK, credit not required, raw files never redistributed, no AI training.
- **Git:** commit only when the owner asks. Never commit `ProjectSettings/ProjectSettings.asset`, `Assets/_Recovery*`, `results/`, playtest PNGs, AssetForge `forge.toml`. `Marketing/music/` and raw captures are git-ignored (`Marketing/.gitignore`). The owner decides which exports get committed.
- **The Bash tool is broken here:** PowerShell, or `& "C:\Program Files\Git\bin\bash.exe" script`. ffmpeg 8.1.2 is installed (WinGet). Python/PIL for image composition.
- **The owner is often on Remote Control:** drafts go out with SendUserFile; each turn ends with a plain-text question.

## Approaches (capture)

1. **Chosen (owner): scripted capture in Unity.** Explicit PlayMode tests, built like `Tests/PlayMode/TitleVideoCapture.cs`: load the Graveyard scene, set a game state, drive a director camera (and a scripted first-person "player" through the real verbs), step the game at a fixed `Time.captureDeltaTime`, render each frame to a RenderTexture, write PNGs, encode with ffmpeg. Repeatable to the frame, so any shot can be re-filmed after a fix and the cut stays on the music.
2. **Fallback (owner): the owner plays while it records**, only for a shot whose scripted version looks stiff (a messy dig, a toppling stack).
3. Rejected: the owner plays everything. Authentic, but every take and re-take costs the owner's time, and takes don't repeat for a cut timed to music.

## Decided with the owner

| Question | Answer |
|---|---|
| Priority | itch trailer + itch page first; Steam later |
| Trailers | all three tones, each in a demo cut and a full cut (six videos) |
| Itch trailer | the recruitment ad (demo cut) |
| Music | Ovani Sound, owner's packs. Recruitment ad: **Casual Vol2 Beetle March**. Growth montage: **Epic Underworld**. Spooky: **Horror Vol5 Phobia**. "For now": the shortlist stays open (`Marketing/music-choices.md`) |
| HUD | **on** for first-person gameplay shots, **off** for wide/cinematic shots and the screenshots. HUD-on shots are filmed **only after the current round of fixes lands**; ask the owner before filming them |
| Intro cutscene | not in any trailer |
| Capture | scripted capture in Unity; owner's play as a fallback |
| Dates | itch live Nov 29. Steam page in a few weeks; no release date. Full cuts end on "Coming to Steam" + "Wishlist now", no date |
| Due by Nov 29 | **all six trailers and all the itch material** (cover, banner, screenshots, GIFs, itch copy). Steam assets (capsules, library, icons, Steam screenshots set, Steam copy) after the jam |
| Fixes before HUD-on shots | halfway done, expected by the morning of Nov 23. Then the HUD-on shots can be filmed (still confirm with the owner) |
| Look changing later | not planned; if the art pass changes it, new marketing material gets made then. One capture pass now |
| Music changes | go with the picks; re-cutting later is fine if a track doesn't work once heard against the cut |
| Unity editor time | ask the main session (`local_d441a38b...`, the session that started this one) before each capture run; expected free from the owner's morning (Nov 23). Never collide with an open editor |

## Store asset specs (read from the official docs 2026-11-22)

Sources: https://partner.steamgames.com/doc/store/assets (and /standard, /libraryassets, /community, /rules), https://partner.steamgames.com/doc/store/trailer, https://itch.io/docs/creators/getting-started, https://itch.io/docs/creators/design, https://itch.io/docs/creators/html5. Steam's page notes (Aug 2024) that the older, smaller capsule sizes are no longer accepted.

### Steam

| Asset | Size | Format | Rules |
|---|---|---|---|
| Header capsule | 920x430 | PNG/JPG | art + game name only, logo legible |
| Small capsule | 462x174 | PNG/JPG | logo should nearly fill it (auto-scales to 184x69, 120x45: check legibility there) |
| Main capsule | 1232x706 | PNG/JPG | art + name only |
| Vertical capsule | 748x896 | PNG/JPG | art + name only |
| Page background | 1438x810 | PNG/JPG | optional; ambient, must not compete with content |
| Screenshots | min 1920x1080, 16:9 | PNG/JPG | at least 5; gameplay only; at least 4 "all ages" |
| Library capsule | 600x900 | PNG | logo required, no other text |
| Library header | 920x430 | PNG | logo legible, no other text |
| Library hero | 3840x1240 | PNG | **no text at all**; key content inside the centred 860x380 safe area (at 1920x620 display scale) |
| Library logo | 1280 wide and/or 720 tall | PNG, transparent | logotype only; placement chosen in Steam's preview tool |
| Shortcut icon | 256x256 or 512x512 | PNG (Steam makes the .ico) | alpha becomes black if it is used to generate the app icon |
| App icon | 184x184 | JPG | |
| Event cover | 800x450 | PNG/JPG | for announcements |
| Event header | 1920x622 | PNG/JPG | optional |
| Trailer | up to 1920x1080, 30 or 60 fps, 5,000+ kbps | MP4, H.264 + AAC 44.1/48 kHz | first trailer mostly gameplay, HUD if possible; must work muted; first ~6 s become the auto microtrailer |
| Trailer thumbnail | 1920x1080 | PNG/JPG | a frame from the video, avoid text |

All capsules: PG-13; no review scores, awards, discount text, calls to action or other text.

### itch.io

| Asset | Size | Notes |
|---|---|---|
| Cover image | 630x500 (315:250; 315x250 minimum) | also what the jam's entry grid shows (*my call*: the docs don't say; assume so) |
| Banner | width not documented | replaces the title above the description; transparent PNG or animated GIF allowed. *My call:* 960x300 transparent PNG of the logo with a little art, checked on the live page before the 29th |
| Page background | not documented | *my call:* a dark ambient 1920x1080 still, optional |
| Screenshots | any size, 3-5 recommended | *my call:* the same 1920x1080 files, demo-reachable content only |
| Trailer | YouTube/Vimeo URL only | the owner uploads the MP4 to YouTube (unlisted or public). *My call:* upload the first finished cut unlisted at least two days before the 29th to see whether YouTube flags the Ovani track (Ovani's terms forbid users registering claims, but don't say whether Ovani registers Content ID itself); if it is claimed, use Vimeo or a shortlist track that passes |
| GIFs | not documented | *my call:* 2-3 short loops embedded in the description, each under 5 MB at 640 wide |

## The deliverables

### Screenshots (*my call* on the list; the owner approves a contact sheet first)

Rendered at 3840x2160, downscaled to 1920x1080 (keep the 4K masters). HUD off. Two sets: **itch** (demo-reachable only) and **Steam** (full game). Candidate shots (about 10, pick 5-8 per store):
1. Stair-top view at nightfall: the yard, the lantern avenue, the portal glowing at the far end.
2. Close on the portal with loot spiralling in and minions setting stacks on the dais.
3. First person mid-dig: shovel, mound sinking, a skull surfacing.
4. First person carrying a tall wobbling stack (bones, a cross, a lantern) toward the portal.
5. Skeletons rising from the ground (the summon VFX).
6. A busy late-night yard: diggers, zombie haulers with stacks on their heads (full set only, or the demo-cap crew for itch).
7. The workshop: the Necromancer (Gary) at his counter, the upgrade tree open.
8. The newspaper report (The Daily Grind) on screen: shows the humour.
9. A district (forest or quarry) with loggers or miners.
10. The smelter (full set only).

### Trailers

Six cuts, 40-45 s, 1920x1080, 30 fps, H.264 + AAC, 8-12 Mbps, `-movflags +faststart`. Cards use the game's fonts (Creepster for the logo, IM Fell English for text). Every joke and the call to action is on screen as text, so it works muted. Sound: the chosen track, plus *my call*: a light layer of effects from the owner's Ovani SFX packs (Harvesting: digging; Simple Magic: the portal and summons; Foley Props: loot), same licence. The opening 6 s of each must stand alone (Steam's microtrailer).

Beat sheets (drafts; `opengame-trailer-plan` turns them into a shot list timed to the track's beats):

**Recruitment ad** (Beetle March):
- 0-6 s: corporate cold open over a calm wide of the yard: "Afterlife Necromancer Industries is hiring." "Position: Night Shift."
- 6-16 s: "Responsibilities:" over first-person shots: dig (card "Light digging"), carry a wobbly stack ("Some lifting"), set it on the portal ("Customer-facing role").
- 16-26 s: "Benefits:" over the growth: skeleton interns rising ("A supportive team"), zombie haulers ("Room to grow"), a new district opening ("Flexible locations").
- 26-34 s: the Necromancer's workshop and the upgrade tree ("Generous training budget*"); the newspaper ("Weekly feedback").
- 34-38 s: the busiest yard shot (demo cut: the demo's cap; full cut: the "In the full game" beat).
- 38-45 s: logo + tagline ("Every night, the dead get a fresh start. So do you."); demo cut: "Play free in your browser" + itch URL; full cut: "Coming to Steam. Wishlist now." Small print: "*Free trial. Terms apply. Forever."

**Growth montage** (Epic Underworld, Main into Intensity 2 as the army grows):
- 0-6 s: one player, bare hands, one grave, a near-empty yard.
- 6-20 s: the loop speeding up: dig, carry, portal, the night timer, the first skeleton rising.
- 20-36 s: the yard filling: minions, haulers, districts opening, the portal swallowing a flood of loot (the full cut: smelter, every district).
- 36-45 s: the widest, busiest shot, a hard cut to the logo; call to action as above. Text: two or three short cards at most.

**Spooky atmosphere first** (Horror Vol5 Phobia):
- 0-15 s: slow, dark: fog, moonlight, a headstone, a mound twitching, the portal's green glow through the fog.
- 15-22 s: something rises: a skeleton... carrying a bag of bones to the portal, cheerfully.
- 22-38 s: the reveal: the busy, silly night shift; the newspaper; the Necromancer.
- 38-45 s: logo + call to action.

### Store art

Key art is made from in-engine renders (scripted camera, PC quality, rendered large) composed in Python/PIL with the logo. No generative fill unless the owner says yes.
- **The logo:** "THE GRAVEYARD SHIFT" in Creepster (OFL), set like the title screen (green, the drippy SHIFT larger), exported as a transparent PNG at 1280 wide; the same art on every capsule.
- **The key art render:** one composition that crops to every shape: the portal on one side, the yard and the crew in the middle, open sky for the logo. Rendered at 3840x2160 and, for the hero, a 3840x1240 framing with the subject inside the 860x380 safe area.
- **Icons:** the portal's eye keystone or a skull in a grave as a simple, bold mark that reads at 32 px.

### Copy (*my call*, drafted for the owner to edit)

Tagline: *Every night, the dead get a fresh start. So do you.* Short descriptions (itch's one-line summary; Steam's short description), a long description for each store, and tags (itch, up to 10; Steam's user-facing tags are chosen on the Steam page; check both limits when filling them in). Credits on both pages: KayKit (CC0), the fonts (OFL), Ovani Sound (music, credit optional but kind), Zenthrall (the squirrel), and the AI-assistance disclosure per the jam rules.

## Process and drafts the owner sees

1. Spec approved, then an implementation plan (superpowers:writing-plans).
2. **Capture tool first**, proven on one shot (a 5 s camera move at 1080p, checked frame by frame) before any batch.
3. **Screenshot contact sheet** (thumbnails of all candidates, demo and full) → the owner picks.
4. **Trailer storyboards/animatics** (stills on the music with the cards, per `opengame-trailer-plan`) before any full cut → the owner approves the beats.
5. Full cuts, reviewed with `opengame-trailer-review-and-improve` (contact sheets of every second, muted check, the first 6 s alone, sizes and bitrate read back) before sending.
6. Key art draft (one render + logo, cropped to all shapes on one sheet) → the owner approves → the rest of the asset set.
7. Copy draft → the owner edits.
8. HUD-on gameplay shots wait for the owner's "fixes are in".

## Layout

```
Marketing/
  spec.md                this file
  README.md              every file and where it goes on each store page
  music-choices.md       chosen tracks, the shortlist, licence notes
  shotlist.md            shots for screenshots and trailers, with the state and camera of each
  .gitignore             music/, captures/raw/, *.mov
  music/                 (ignored) auditions, shortlist, the chosen WAV stems
  captures/raw/          (ignored) PNG frame sequences
  captures/stills/       4K screenshot masters
  trailers/              final MP4s (6), thumbnails, storyboards
  screenshots/itch/  screenshots/steam/
  store/steam/  store/itch/  store/source/   capsules, library, icons, cover, banner (+ layered sources)
  gifs/
  copy/                  descriptions, tagline, tags
  tools/                 ffmpeg and PIL scripts, check_sizes.py
```

Capture code: new Explicit PlayMode tests under `Assets/_Game/Tests/PlayMode/Marketing/`, never run by the normal test suite.

## Done means

- This spec approved.
- The final screenshot set, six trailers (MP4, 1080p) and every store asset in the tables above, each at the exact required size, checked by `Marketing/tools/check_sizes.py` (dimensions, format, alpha where required, file size, trailer resolution/fps/codec/bitrate/duration via ffprobe).
- `Marketing/README.md` listing each file and its place on each store page.

## Left to the builder

The capture test's structure; camera paths and timing; which game seed; the card typography and animation; the encode settings within the limits above; GIF tooling; the size-check script.
