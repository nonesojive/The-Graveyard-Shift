# The Graveyard Shift

*Every night, the dead get a fresh start. So do you.*

A first-person, low-poly timed-run incremental made for [GitHub Game Off 2026](https://itch.io/jam/game-off-2026) (theme: **Shift**).
You work the night shift in a graveyard: dig up the residents, carry them in a teetering stack, and feed them to the Necromancer's portal before dawn resets everything. Spend the Power on bigger sacks, more plots, and a growing crew of skeleton workers.

## Running it

- Unity **6000.3.8f1** (URP).
- Open `Assets/_Game/Scenes/Graveyard.unity` and press Play.
  - If the scene is missing, run **Graveyard Shift → Build Greybox Scene** from the menu bar.

**Controls:** WASD to move · Shift to sprint · Space to jump · hold Left Mouse to dig · walk into the portal to deposit · Esc for settings

## Tests

Window → General → Test Runner → EditMode → Run All.

## Assets and licensing

- Code: MIT (see `LICENSE`, to be added).
- Third-party art and audio used in this repo are CC0 unless listed otherwise under Credits below.
- Paid Asset Store content can't be redistributed in a public repo. It lives in `Assets/_ThirdPartyPaid/`, which is gitignored. Builds include it, but the repo doesn't.
- AI-assisted assets will be disclosed per the jam rules.

## Credits

- **KayKit** by Kay Lousberg (kaylousberg.itch.io), CC0: Skeletons, Character Animations, Dungeon Pack, Halloween Bits, RPG Tools Bits, Forest Nature, Resource Bits, and City Builder Bits (the intro's street).
- **Wildlife by Zenthrall Games** (zenthrall.itch.io): the intro's squirrel, from the PSX Woodland Wildlife free sample. Not CC0: its licence forbids redistributing the model files, so they live only in the git-ignored `Assets/_ThirdPartyPaid/Zenthrall/` and ship inside builds.
- Fonts: Creepster and IM Fell English, SIL Open Font License 1.1 (`Assets/_Game/Art/Fonts/OFL.txt`).
- Language fonts, each SIL Open Font License 1.1 (licence next to the font in `Assets/_Game/Art/Fonts/<Family>/OFL.txt`), from the Google Fonts repository: Rubik Wet Paint (Cyrillic and Polish titles), EB Garamond (Cyrillic text), Zhi Mang Xing (Chinese titles), ZCOOL XiaoWei (Chinese text), Reggae One (Japanese titles), Zen Old Mincho (Japanese text), Gugi (Korean titles), Nanum Myeongjo (Korean text).
