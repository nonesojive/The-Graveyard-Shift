# Localization groundwork: design

Date: 2026-12-01. Status: draft for the owner's approval.

## Intent and why

After the jam, The Graveyard Shift goes to a full retail Windows release on Steam and itch.io, translated from launch into
Simplified Chinese, Russian, German, French, Spanish, Korean, Japanese, Portuguese and Polish. The owner was advised to
design for localization early (per-language text files, not hardcoded text; layouts that take longer text) and agreed.

A large redesign comes next (mana and summoning powers, Power as the only currency, quotas, promotions, then a new map).
It will rewrite most of the game's text. So this project builds the **plumbing** and converts only the text that survives
the redesign; from then on every new line is written into the text files, and the rest is converted when the redesign
rewrites it (owner's pick, option A, 2026-12-01). No translators are hired in this project.

## Goals

1. A text system: every player-facing line comes from a key looked up in the current language's table, falling back to
   English.
2. One CSV file per language, editable by translators and spreadsheet tools.
3. A language setting in Options, saved with the other settings; the default follows the system language.
4. Fonts: every UI font can draw every target language, with **themed fonts per script** (owner's pick, 2026-12-01),
   not one plain fallback.
5. A pseudo-language for testing fit before any translator is paid.
6. Room in the UI for text 30-40% longer than English.
7. The surviving screens converted: title screen, Esc menu, Options, confirm dialogs, the core HUD lines.
8. A rule and a test that keep new hardcoded text out of converted files.

## Non-goals

- Translating anything (English plus the pseudo-language only).
- Converting text the redesign will rewrite: the newsletter (`Newsletter`, `NewsletterTips`), Linda's and Gary's lines
  (`OnboardingLines`), the upgrade names and descriptions (`GreyboxSetup`), `ContractCopy`, the smelter and bench status
  lines, the report paper. They are converted in the projects that rewrite them.
- Steam integration (no Steamworks SDK in the project yet). Leave one seam for it.
- Voice, localized images or textures with words in them.
- Right-to-left scripts.

## Anti-goals (a failure even if it works)

- Text that is cut off or overflows in any target language on any converted screen.
- Hitches or garbage from text lookup in per-frame paths (the 60 fps floor and the "no allocation per frame" rules in
  `CLAUDE.md` stand).
- Titles in Russian, Polish or the CJK languages that lose the game's spooky look.
- Two copies of any English string (one in code, one in the CSV) that can drift apart.

## Constraints

- Unity 6000.3.8f1, URP. UI is UI Toolkit built in code (title, Esc menu, Options, confirm dialog, the tree, the paper,
  Linda's dialogue, the overtime prompt) plus the temporary IMGUI HUD (`GreyboxHud`).
- Fonts today: Creepster (titles) and IM Fell English (body), both OFL, as **static** UI Toolkit `FontAsset`s baked from
  `TitleSetup.MenuCharacters` (static because a dynamic atlas writes back into the asset and renders differently between
  sessions; see `TitleSetup.MakeStatic`). Checked 2026-12-01:

  | Font | Western (fr/es/pt/de) | Polish | Russian | CJK |
  |---|---|---|---|---|
  | Creepster | yes | missing a/c/e/n/s/z with ogonek/acute/dot | no | no |
  | IM Fell English | yes | yes | no | no |

- Every new font must be OFL or equally free for commercial redistribution, and its licence goes in `Art/Fonts` and the
  README credits (the project only ships CC0, OFL or the owner's own work, plus the listed exceptions).
- Build size: CJK fonts are 10-20 MB each as source files; the shipped atlases must stay reasonable.
- Code rules from `CLAUDE.md`: no per-frame string building, no LINQ in hot paths, plain C# logic gets EditMode tests,
  tests pass before committing, `ProjectSettings.asset` is never committed.

## Approaches considered

**Scope** (decided by the owner): A, plumbing plus surviving text now (picked); B, convert all ~750 lines now (wasted work:
most are rewritten by the redesign); C, all localization after the redesign (new text would be hardcoded in the meantime).

**Fonts** (decided by the owner): 1, themed fonts per script (picked); 2, one plain fallback family (Noto) for every
non-Latin script.

**Text system** (my call): 
- *Own CSV tables* (picked): a small loader, per-language CSV in `StreamingAssets/Localization/`, a static `Loc` lookup.
  Matches the advice the owner was given, is easy to diff, test and hand to translators, and fits the code-built UI.
- *Unity Localization package*: string tables, smart strings, CSV import and export. Rejected: a large dependency built
  around inspector-wired `LocalizedString` fields and the uGUI/TMP workflow, while this game builds its UI in code; its
  asset tables are harder to diff and review.

## The design

### Keys and tables

- A key is a dotted lowercase id naming the place, not the words: `menu.title.continue`, `options.tab.controls`,
  `confirm.newShift.body`. Keys never change once shipped; retired keys are deleted, not reused.
- `StreamingAssets/Localization/<code>.csv`, codes: `en`, `zh-Hans`, `ru`, `de`, `fr`, `es`, `ko`, `ja`, `pt-BR`, `pl`,
  and `qps` (pseudo). Portuguese is **Brazilian** (my call: Steam's "Portuguese - Brazil" is by far the larger audience;
  `pt-PT` can be added later as its own file).
- CSV columns: `key,text,context`. `context` is a note for translators (where it shows, how much room, what a placeholder
  is) and is only read from `en.csv`. UTF-8 without BOM, RFC 4180 quoting (commas, quotes and newlines inside quotes).
- `en.csv` is the source of truth. English strings are not also written in code: the code holds keys only.
- Placeholders are named: `{name}`, `{night}`, `{count}` (not positional), so translators can reorder them.
  `Loc.Format(key, ("night", n))` fills them; the same no-allocation rule applies where a line is per-frame (cache the
  formatted string and rebuild only when its inputs change, as the HUD does today).
- Plurals: `key` plus `key#one` / `key#few` / `key#many` / `key#other` variants chosen by a small per-language plural rule
  table (CLDR categories; Russian and Polish need one/few/many/other, CJK only other). Only lines with a count need it.

### Runtime

- `Core/Localization/LocTable` (plain C#): parses a CSV text into a key -> text map; reports duplicate keys, empty texts
  and malformed rows. EditMode-tested.
- `Core/Localization/Loc` (plain C#, static): `Language` (current code), `Get(key)`, `Format(key, ...)`,
  `Plural(key, count, ...)`, event `Changed`. Lookup order: current language, then `en`, then the key itself wrapped in
  brackets (`[menu.title.continue]`) so a missing line is visible, plus one `LogWarning` per missing key per session.
- Loading: at startup (before the title screen draws) the chosen language and English are read from StreamingAssets
  (`File.ReadAllText` on Windows; the WebGL demo needs `UnityWebRequest`, so the loader is behind one interface).
- The language is a `GameSettings` value (`GameSettings.Language`, PlayerPrefs key, saved like the rest). Unset means
  "auto": `LanguagePick.FromSystem(Application.systemLanguage)`, with a `SteamLanguage` seam (a static `Func<string>` that
  returns null until the Steamworks SDK goes in and sets it). Unsupported system languages fall back to English.
- Changing the language in Options applies at once: `Loc.Changed` makes every converted screen re-read its keys (each
  screen keeps its own list of label -> key bindings and refreshes them; no scene reload).

### Options

- A **Language** row at the top of Options' first tab: a dropdown listing each language **in its own name and script**
  (English, 简体中文, Русский, Deutsch, Français, Español, 한국어, 日本語, Português (Brasil), Polski), plus "Auto" first.
  `qps` is listed only in the editor and development builds.
- The list is data (`Core/Localization/Languages`: code, native name, plural rule, font set, the matching
  `SystemLanguage` and Steam language name such as `schinese`, `brazilian`, `koreana`), so adding a language is a CSV
  plus a row.

### Fonts

- Per script, two roles like today: **title** (Creepster's role) and **body** (IM Fell English's role).
- Latin (en, de, fr, es, pt-BR): unchanged. Polish: body unchanged (IM Fell covers it); title needs a themed Latin
  Extended font with the same horror-display feel, or Creepster extended with the missing glyphs (OFL allows it; my call
  to try finding a font first).
- Cyrillic, Simplified Chinese, Japanese, Korean: a themed title font and a readable body font each, chosen by the owner
  from shortlists (see What's left). Candidates must be OFL or similar.
- Wiring: UI Toolkit `FontAsset` **fallback lists** on the two existing assets (title and body), so code that names the
  font today keeps working and missing glyphs come from the script's font. The IMGUI HUD gets the same through a font per
  language set on its `GUIStyle`s (IMGUI has no fallback chain).
- Atlases stay **static**: an editor step bakes each fallback font's atlas from exactly the characters used in that
  language's CSV (plus digits and punctuation), extending `TitleSetup.MakeStatic` to read the tables. Rebaking is part of
  importing a new translation. This keeps CJK atlases to the few thousand characters actually used.
- Player-typed text: the nametag (`PlayerName`) is ASCII-only today. Keep it so in this project (my call); revisit when
  translations arrive (a Chinese player would want a Chinese name, which needs dynamic glyphs).

### The pseudo-language

`qps` is generated, not translated: an editor menu (*Graveyard Shift/Localization/Build Pseudo Language*) writes
`qps.csv` from `en.csv`, replacing letters with accented look-alikes (a -> á, o -> ö ...), padding each line by 40% and
wrapping it in brackets (`[Ńéw Śhíft ~~~~]`), leaving `{placeholders}` intact. Accents used must exist in the Latin
fonts. Picking it shows at a glance which lines are still hardcoded (no brackets) and which overflow.

### Room for longer text

- Converted screens size buttons, tabs and rows to their content with minimums, not fixed widths; long labels wrap
  where a line can wrap and shrink a step (down to a floor size) where it can't (tabs, buttons).
- A PlayMode test opens each converted screen in `qps` at 1280x720 and 1920x1080 and fails if any label's text is
  clipped (laid-out text width or height larger than its element, read from UI Toolkit's measured text). The same check
  as `ClockOffTests.Report_FitsTheScreen_720pTo1440p`, generalized.

### What gets converted now

Title screen (`TitleScreen`, including Continue's "Night N · H h M m" line), Esc menu (`PauseMenu`), Options
(`OptionsView`, every tab, row, value name and the rebinding prompts), `ConfirmDialog` and its callers' texts, the
skip-intro question, and the HUD lines that survive the redesign: the aimed-target name and tool hints, the overtime and
Day prompts (`OvertimePrompt` texts), the haul line and the tool slot names. Debug keys and dev-only text stay English.
Key names on screen (`E`, `F`, `LMB`) come from the Input System's display strings (they follow the keyboard layout, and
words like "Shift" stay English; my call, as most localized PC games do).

### Numbers

`NumberFormat.Short` (Power, Metal, Wood, the contract) and every grouped number ("6,969") read their separators and
suffixes from the table (`num.group`, `num.decimal`, `num.suffix.k`, `num.suffix.m` ...), so German shows "6.969" and a
Chinese translator can use 万. Digits stay Western Arabic in every language. The cached-string rule stands: the formatted
text is rebuilt only when the number or the language changes.

### Keeping hardcoded text out

- A rule in `CLAUDE.md`: player-facing text goes in `en.csv` with a key; never a string literal in code.
- An EditMode test scans the converted files' IL (like `HudShowsNoControlsLine`) or source for string literals that look
  like English sentences and fails, with an allow-list for USS class names, element names and log text. Files are added
  to the scan as each later project converts them.
- An EditMode test checks every key used in code (literal arguments to `Loc.Get`/`Format`/`Plural`) exists in `en.csv`,
  and that no other language's CSV has keys `en.csv` doesn't, or a placeholder set that differs from English.

### Tests

EditMode: CSV parsing (quotes, commas, newlines, BOM tolerated on read), fallback order, missing-key marker, named
placeholders, plural rules for ru/pl/en/ja, pseudo-language generation keeps placeholders, `LanguagePick.FromSystem`, the
literal scan, the key check. PlayMode: switching language refreshes every converted screen without reload; the `qps` fit
test; the settings round-trip.

## What's left to the builder

- Exact layout tweaks per screen to pass the fit test.
- The CSV writer and reader details, the plural rule table's code, the IL/source scan method.
- Which HUD lines count as "core" at the edges: lean toward converting anything not named in Non-goals.

## Open for the owner (before or during the build)

1. **Font shortlists.** For Cyrillic, Chinese, Japanese and Korean (title and body each) and a Polish-capable title font,
   I'll gather 2-3 free candidates per slot with sample renders of the game's own lines; the owner picks.
2. **Portuguese:** Brazilian (my call) unless the owner wants European.
