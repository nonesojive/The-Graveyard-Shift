# Marketing: The Graveyard Shift

Everything for the store pages and the trailers. itch.io first (by Nov 29, for GitHub Game Off 2026), Steam after the jam.
Every file below has been through `python tools/check_sizes.py` (exact sizes, formats, durations, bitrates).

## Trailers (`trailers/`)

Three trailers, each in a **demo** cut (only what the browser demo has) and a **full** cut (the full game's late-game
footage). Every cut is 1920x1080, 30 fps, H.264 High at about 7 Mbps, AAC 256 kbps, 40-45 s, -14 LUFS, true peak -1 dB.

| File | What it is | Where it goes |
|---|---|---|
| `recruitment_demo.mp4` | The fake job ad ("Afterlife Necromancer Industries is hiring") | itch: the page's gameplay video (upload to YouTube, paste the link); jam page |
| `recruitment_full.mp4` | The same, full-game footage | Steam: first trailer |
| `growth_demo.mp4` / `growth_full.mp4` | Night 1 alone to Night 9 / Night 40 with a crew | itch: a second video or a social post / Steam: second trailer |
| `spooky_demo.mp4` / `spooky_full.mp4` | Creepy open, then "Relax. It's just the Graveyard Shift." | Social posts, Halloween-style promo / Steam: third trailer |
| `shorts/<name>_<cut>_short.mp4` (6) | The same six cuts reframed to 1080x1920 for YouTube Shorts (each capture's crop is in `trailers/shorts.json`; UI shots are zoomed over a blurred fill, and the cards sit high, clear of the Shorts buttons and caption) | YouTube Shorts; also TikTok, Instagram Reels; `python tools/cut.py <name> --cut demo|full --vertical` rebuilds one |
| `*_thumb.png` (6) | 1920x1080 thumbnails, no text | YouTube thumbnails, one per cut |
| `review/*_preview720.mp4` | 720p review copies | For review only; don't upload |
| `<name>/edl.json` | Each trailer's edit list (shots in beats, cards, music edit) | Source; `python tools/cut.py <name> --cut demo|full` rebuilds a cut |

Music and sound effects: Ovani Sound (the owner cleared trailer use, 2026-11-23). The raw Ovani files stay out of git
(`Marketing/music/`, `Assets/_Game/Audio/Ovani/`).

**Before publishing:** upload one cut as an unlisted YouTube video first and check it gets no Content ID claim.

## itch.io (`store/itch/`, `screenshots/itch/`, `gifs/`, `copy/itch.md`)

| File | Size | Where it goes on itch |
|---|---|---|
| `store/itch/cover.png` | 630x500 | Edit game > Cover image |
| `store/itch/banner.png` | 960x300, transparent | Edit theme > Banner (the logo across the page top) |
| `store/itch/background.png` | 1920x1080 | Edit theme > Background image (no repeat, centred) |
| `screenshots/itch/01-06*.png` | 1920x1080 | Edit game > Screenshots, in this order |
| `gifs/dig_and_deliver.gif`, `into_the_portal.gif`, `the_crew.gif` | 640 wide, under 5 MB | In the description body (itch plays GIFs inline) or as extra screenshots |
| `copy/itch.md` | | Title, short description, page body, tags, genre, credits |

## Steam (`screenshots/steam/`, `copy/steam.md`; capsules after the jam)

| File | Where it goes |
|---|---|
| `screenshots/steam/01-10*.png` (1920x1080) | Store page screenshots (Steam needs at least 5) |
| `copy/steam.md` | Short description, About This Game, tags, content notes |
| `store/steam/*` | Not made yet (after the jam): header 920x430, small 462x174, main 1232x706, vertical 748x896, page background 1438x810, library capsule 600x900, library header 920x430, library hero 3840x1240, library logo 1280 wide, icons 512 and 184, event cover 800x450 and header 1920x622. `check_sizes.py` lists them. |

## Copy (`copy/`)

`tagline.md` (tagline, one-liner, social post, ad line), `itch.md`, `steam.md`. Bracketed bits are for the owner to
fill: the credit name, the AI-assistance wording the jam asks for, the YouTube link.

## Sources and tools (`tools/`, `captures/`)

- `captures/stills/{demo,full}/` 3840x2160 stills (screenshot sources; `contact_*.png` sheets them).
- `captures/raw/` the captured frames of every shot (git-ignored, large).
- Capture tests: `Assets/_Game/Tests/PlayMode/Marketing/` (Explicit; run through `tools/queue_capture.ps1` and, for the
  HUD shots, `tools/queue_windowed.ps1`, under the shared Unity lock).
- `tools/cut.py` (cuts), `sfx.py` (the sound-effects stem), `edl.py`, `brand.py` (logo, cards), `screens.py`
  (screenshot picks), `gifs.py`, `itch_art.py`, `thumbs.py`, `check_sizes.py` + `sizes.json` (every store rule).
  Tests: `python -m pytest tools -q`.
