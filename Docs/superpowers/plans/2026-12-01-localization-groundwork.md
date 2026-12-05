# Localization Groundwork Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Every surviving player-facing line comes from per-language CSV tables with English fallback, a language setting,
themed per-script fonts, a pseudo-language, and tests that keep text fitting and out of the code.

**Architecture:** Plain C# in `Core/Localization` (CSV table, lookup, plurals, number formatting, pseudo-language)
tested in EditMode; a thin loader and boot hook in `Gameplay/Localization`; converted UI screens bind labels to keys and
refresh on `Loc.Changed`; fonts are fallback chains on the two existing static `FontAsset`s, baked from the CSVs'
characters.

**Tech Stack:** Unity 6000.3.8f1, URP, UI Toolkit (built in code), IMGUI HUD, NUnit (Unity Test Framework).

**Spec:** `Docs/superpowers/specs/2026-12-01-localization-groundwork-design.md` (approved 2026-12-01). Read it first.

## Global Constraints

- Language codes, exactly: `en`, `zh-Hans`, `ru`, `de`, `fr`, `es`, `ko`, `ja`, `pt-BR`, `pl`, `qps`.
- Tables: `Assets/StreamingAssets/Localization/<code>.csv`, columns `key,text,context`, UTF-8 without BOM written, BOM
  tolerated on read, RFC 4180 quoting. `en.csv` is the source of truth; code holds keys only, never the English text.
- Keys: dotted lowercase ids naming the place (`menu.title.continue`); never renamed once shipped.
- Placeholders are named, `{name}`; plural variants are `key#one`, `key#few`, `key#many`, `key#other`.
- Missing line: current language, then `en`, then `[key]`, with one `LogWarning` per missing key per session.
- No per-frame string building or allocation: cache formatted strings, rebuild on input or language change
  (`CLAUDE.md`, "Keep" list). No LINQ in per-frame paths.
- Fonts stay **static** atlases (`TitleSetup.MakeStatic`); every new font is OFL or equally free, licence file in
  `Assets/_Game/Art/Fonts`, credited in `README.md`.
- Never commit `ProjectSettings/ProjectSettings.asset`. Work on branch `localization` cut from `optimization`.
- Commit messages end with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`; write them to a file, `git commit -F`.
- Unity runs in batch only, never `-nographics`, with env `UNITY_MCP_DISABLE_BATCH=1`, and only when no editor or other
  batch Unity has the project open. Tests:
  `Unity.exe -batchmode -projectPath "<game>" -runTests -testPlatform EditMode -testFilter <Name> -testResults <file.xml> -logFile <log>`
  (PlayMode the same with `-testPlatform PlayMode`; no `-quit`). Pass = the results XML has `failed="0"` and the test ran.

## Review Focus

1. A CSV cell with a comma, a quote and a line break in it (translators will write them): it must round-trip exactly.
   Test in Task 1 (`Parse_QuotedCellWithCommaQuoteAndNewline`).
2. A translation that drops or renames a placeholder (`{nigth}`): the line must not show raw braces silently; the key
   check flags it in CI. Test in Task 5 (`OtherTables_HaveTheSamePlaceholdersAsEnglish`).
3. Switching language mid-game, with the Esc menu or Options open: every visible label updates, nothing is stale or
   doubled. Test in Task 6 (`SwitchingLanguage_RefreshesTheOpenOptions`) and Task 7 (`..._RefreshesThePauseMenu`).
4. A system language the game doesn't ship (e.g. Italian, Traditional Chinese): English, not a crash or `qps`.
   Test in Task 2 (`FromSystem_Unsupported_IsEnglish`, `FromSystem_ChineseTraditional_IsEnglish`).
5. A missing or unreadable `<code>.csv` (a partial install, a typo in a mod): the game still starts in English with one
   error logged. Test in Task 2 (`Load_MissingFile_FallsBackToEnglish`).

---

### Task 1: The CSV table and plural rules

**Files:**
- Create: `Assets/_Game/Scripts/Core/Localization/LocTable.cs`, `Core/Localization/PluralRules.cs`,
  `Core/Localization/Languages.cs`
- Test: `Assets/_Game/Tests/EditMode/LocTableTests.cs`

**Interfaces:**
- Produces: `sealed class LocTable { static LocTable Parse(string csv, out List<string> problems); bool TryGet(string key, out string text); int Count { get; } IEnumerable<string> Keys { get; } string ContextOf(string key); }`
- Produces: `enum PluralCategory { One, Few, Many, Other }`; `static class PluralRules { static PluralCategory For(string code, long n); }`
- Produces: `readonly struct LanguageInfo { string Code; string NativeName; SystemLanguage System; string Steam; FontSet Fonts; }`, `enum FontSet { Latin, LatinExtended, Cyrillic, SimplifiedChinese, Japanese, Korean }`, `static class Languages { static IReadOnlyList<LanguageInfo> All; static bool TryGet(string code, out LanguageInfo info); const string English = "en", Pseudo = "qps"; }`

Rows for `Languages.All`, in this order (native names verbatim):

| code | native | SystemLanguage | Steam | FontSet |
|---|---|---|---|---|
| en | English | English | english | Latin |
| zh-Hans | 简体中文 | ChineseSimplified | schinese | SimplifiedChinese |
| ru | Русский | Russian | russian | Cyrillic |
| de | Deutsch | German | german | Latin |
| fr | Français | French | french | Latin |
| es | Español | Spanish | spanish | Latin |
| ko | 한국어 | Korean | koreana | Korean |
| ja | 日本語 | Japanese | japanese | Japanese |
| pt-BR | Português (Brasil) | Portuguese | brazilian | Latin |
| pl | Polski | Polish | polish | LatinExtended |
| qps | [Ṕšéúðó] | Unknown | (none) | Latin |

- [ ] **Step 1: Write the failing tests**

```csharp
[Test] public void Parse_SimpleRows() { var t = LocTable.Parse("key,text,context\na.b,Hello,note\n", out var p);
  Assert.IsEmpty(p); Assert.IsTrue(t.TryGet("a.b", out var s)); Assert.AreEqual("Hello", s); Assert.AreEqual("note", t.ContextOf("a.b")); }
[Test] public void Parse_QuotedCellWithCommaQuoteAndNewline() { var t = LocTable.Parse("key,text,context\nk,\"a, \"\"b\"\"\nc\",\n", out _);
  t.TryGet("k", out var s); Assert.AreEqual("a, \"b\"\nc", s); }
[Test] public void Parse_ToleratesBomAndCrlf() { var t = LocTable.Parse("﻿key,text,context\r\nk,v,\r\n", out var p); Assert.IsEmpty(p); t.TryGet("k", out var s); Assert.AreEqual("v", s); }
[Test] public void Parse_ReportsDuplicateAndEmptyAndMalformed() { LocTable.Parse("key,text,context\nk,a,\nk,b,\ne,,\n\"bad\n", out var p);
  Assert.That(p, Has.Some.Contains("duplicate").And.Some.Contains("empty").And.Some.Contains("malformed")); }
[Test] public void Parse_MissingHeader_IsAProblem() { LocTable.Parse("k,v,\n", out var p); Assert.That(p, Has.Some.Contains("header")); }
[TestCase("en",1,PluralCategory.One)] [TestCase("en",2,PluralCategory.Other)] [TestCase("en",0,PluralCategory.Other)]
[TestCase("ru",1,PluralCategory.One)] [TestCase("ru",3,PluralCategory.Few)] [TestCase("ru",5,PluralCategory.Many)]
[TestCase("ru",11,PluralCategory.Many)] [TestCase("ru",21,PluralCategory.One)] [TestCase("ru",22,PluralCategory.Few)]
[TestCase("pl",1,PluralCategory.One)] [TestCase("pl",4,PluralCategory.Few)] [TestCase("pl",5,PluralCategory.Many)]
[TestCase("pl",21,PluralCategory.Many)] [TestCase("pl",22,PluralCategory.Few)]
[TestCase("ja",1,PluralCategory.Other)] [TestCase("zh-Hans",1,PluralCategory.Other)] [TestCase("ko",1,PluralCategory.Other)]
[TestCase("fr",0,PluralCategory.One)] [TestCase("fr",1,PluralCategory.One)] [TestCase("fr",2,PluralCategory.Other)]
[TestCase("pt-BR",0,PluralCategory.One)] [TestCase("de",1,PluralCategory.One)]
public void PluralRules_MatchCldrForIntegers(string code, long n, PluralCategory want) => Assert.AreEqual(want, PluralRules.For(code, n));
[Test] public void Languages_HasTheElevenCodesInOrder() => Assert.AreEqual(new[]{"en","zh-Hans","ru","de","fr","es","ko","ja","pt-BR","pl","qps"}, Languages.All.Select(l => l.Code).ToArray());
```

- [ ] **Step 2: Run them, expect compile failure** (`-testFilter LocTableTests`).
- [ ] **Step 3: Implement `LocTable.Parse`, `PluralRules.For` (integer CLDR rules for the codes above; unknown code -> English rule), `Languages`.** Parser: a hand-written RFC 4180 state machine (no regex), header row must be `key,text,context`; a row with an empty key is skipped and reported as malformed. Problems are human-readable strings with the 1-based line number.
- [ ] **Step 4: Run, expect PASS.**
- [ ] **Step 5: Commit** `Core/Localization/*`, the test.

### Task 2: Loc lookup, loading and the language setting

**Files:**
- Create: `Core/Localization/Loc.cs`, `Core/Localization/ILocSource.cs`, `Core/Localization/LanguagePick.cs`,
  `Gameplay/Localization/StreamingLocSource.cs`, `Gameplay/Localization/LocBoot.cs`,
  `Assets/StreamingAssets/Localization/en.csv` (header only plus the keys this task needs)
- Modify: `Gameplay/Player/GameSettings.cs` (add `Language`)
- Test: `Tests/EditMode/LocTests.cs`

**Interfaces:**
- Consumes: Task 1's `LocTable`, `PluralRules`, `Languages`.
- Produces: `interface ILocSource { bool TryRead(string code, out string csv); }` (sync). `StreamingLocSource` reads `Path.Combine(Application.streamingAssetsPath, "Localization", code + ".csv")` with `File.ReadAllText` (UTF-8). On WebGL it returns false with one `LogWarning` and the game stays English: the retail release is Windows; a preloading `UnityWebRequest` source for the browser demo is later work, behind this same interface.
- Produces: `static class Loc { static string Language { get; } static event Action Changed; static void Init(ILocSource src, string code); static void SetLanguage(string code); static string Get(string key); static string Format(string key, params (string name, object value)[] args); static string Plural(string key, long count, params (string name, object value)[] args); static bool Has(string key); internal static void ResetForTests(); }`. `Format` replaces `{name}` with `value` formatted invariantly (numbers through Task 3's `NumberFormat`); `{count}` is filled by `Plural` automatically. `SetLanguage` to the current language does not raise `Changed`.
- Produces: `static class LanguagePick { static string FromSystem(SystemLanguage lang); static Func<string> SteamLanguage; static string Resolve(string saved, SystemLanguage system); }`. `Resolve`: saved non-empty and known -> saved; else Steam's (mapped through `Languages.Steam`) if `SteamLanguage` is set and returns a known name; else `FromSystem`. `SystemLanguage.ChineseTraditional`, `Chinese` (ambiguous) and unlisted languages -> `en`.
- Produces: `GameSettings.Language` (string, `""` = Auto), PlayerPrefs key `gs.opt.language`, saved like the other settings.
- Produces: `LocBoot` with `[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]` calling `Loc.Init(new StreamingLocSource(), LanguagePick.Resolve(GameSettings.Language, Application.systemLanguage))`.

- [ ] **Step 1: Write the failing tests** (a fake `ILocSource` from a dictionary of code -> csv):
  `Get_CurrentLanguage`, `Get_FallsBackToEnglish`, `Get_MissingEverywhere_ShowsBracketedKey_AndWarnsOnce` (`LogAssert.Expect` once for two calls),
  `Format_NamedPlaceholders_AnyOrder` (`"{b} then {a}"` with a=1, b=2 -> `"2 then 1"`), `Format_UnknownPlaceholder_IsLeftAsIs`,
  `Plural_PicksCategoryVariant_AndFillsCount` (ru `k#one/k#few/k#many` with 1, 3, 5), `Plural_MissingVariant_UsesOther_ThenBareKey`,
  `SetLanguage_RaisesChangedOnce_AndNotForTheSameLanguage`, `Load_MissingFile_FallsBackToEnglish` (source has only `en`; `Init(src,"ru")`; `Language == "en"`; one `LogError`),
  `FromSystem_Maps` (Russian->ru, Portuguese->pt-BR, ChineseSimplified->zh-Hans), `FromSystem_Unsupported_IsEnglish` (Italian), `FromSystem_ChineseTraditional_IsEnglish`,
  `Resolve_SavedWins_ThenSteam_ThenSystem`, `Resolve_UnknownSaved_IsIgnored`.
- [ ] **Step 2: Run, expect compile failure** (`-testFilter LocTests`).
- [ ] **Step 3: Implement.** `Loc` holds two `LocTable`s (current, English). Missing-key warnings tracked in a `HashSet<string>` cleared by `ResetForTests`/`Init`. `Format`/`Plural` may allocate (callers cache); `Get` does not.
- [ ] **Step 4: Run, expect PASS.** Also run the whole EditMode suite once (nothing else should change).
- [ ] **Step 5: Commit.**

### Task 3: Numbers follow the language

**Files:**
- Modify: `Core/Economy/NumberFormat.cs`; `en.csv` (add `num.group` `,`, `num.decimal` `.`, `num.suffix.k` `K`, `num.suffix.m` `M`, `num.suffix.b` `B`, `num.suffix.t` `T` with contexts)
- Test: `Tests/EditMode/NumberFormatLocTests.cs` (and keep the existing NumberFormat tests green)

**Interfaces:**
- Consumes: `Loc.Get`, `Loc.Changed`.
- Produces: `NumberFormat.Short(double)` and `NumberFormat.Thousands(long)` keep their signatures; separators and suffixes come from `Loc`, cached in statics refreshed on `Loc.Changed` (no lookups per call). `NumberFormat.Clock` unchanged.

- [ ] **Step 1: Failing tests:** `Thousands_UsesTheLanguagesGroupSeparator` (de table `num.group` `.` -> `6.969`), `Short_UsesTheLanguagesSuffixAndDecimal` (de `num.decimal` `,`, 1,234,000 -> `1,2M` in the same rounding the English version uses), `English_IsUnchanged` (the existing expected strings).
- [ ] **Step 2: Run, expect FAIL.** **Step 3: Implement.** **Step 4: Run all NumberFormat tests, expect PASS.** **Step 5: Commit.**

### Task 4: The pseudo-language

**Files:**
- Create: `Core/Localization/PseudoLoc.cs`, `Editor/LocalizationTools.cs` (menu *Graveyard Shift/Localization/Build Pseudo Language*, also batch `-executeMethod GraveyardShift.EditorTools.LocalizationTools.BuildPseudo -quit`)
- Test: `Tests/EditMode/PseudoLocTests.cs`

**Interfaces:**
- Produces: `static class PseudoLoc { static string Make(string english); static string MakeTable(LocTable english); }` -> CSV text for `qps.csv`.
- Rules: wrap in `[` `]`; map ASCII letters to accented look-alikes from a fixed table limited to characters **both** current fonts draw (Latin-1 plus Latin Extended-A letters IM Fell has; e.g. a->á, e->é, i->í, o->ö, u->ü, n->ñ, c->ç, A->Á, E->É, O->Ö, U->Ü, N->Ñ, C->Ç; others unchanged); leave `{placeholder}` spans and `\n` untouched; pad with `~` to `ceil(len * 1.4)` visible characters before the closing bracket. `num.*` keys are copied unchanged.

- [ ] **Step 1: Failing tests:** `Make_WrapsAccentsAndPads40Percent` (`"New Shift"` -> starts `[Ñéw`, ends `~]`, length `ceil(9*1.4)+2`), `Make_KeepsPlaceholders` (`"Night {night}"` keeps `{night}`), `Make_KeepsNewlines`, `MakeTable_KeepsNumberKeys`, `EveryPseudoCharacter_IsInBothFonts` (EditMode: load the two TTFs' `Font` assets and `HasCharacter` each mapped char).
- [ ] **Step 2-4:** run fail, implement, run pass; then run the menu in batch and check `qps.csv` exists with the same key count as `en.csv`.
- [ ] **Step 5: Commit** (including the generated `qps.csv`).

### Task 5: Keeping text in the tables

**Files:**
- Create: `Tests/EditMode/LocKeyTests.cs`, `Tests/EditMode/HardcodedTextTests.cs`
- Modify: `CLAUDE.md` (new short section **Localization** under Architecture rules: rule 11, "Player-facing text lives in `StreamingAssets/Localization/en.csv` under a key; code holds keys only. New screens are added to `HardcodedTextTests.Converted`." plus where the tables live and the qps menu)

**Interfaces:**
- Produces: `HardcodedTextTests.Converted` — a `static readonly string[]` of script paths under `Assets/_Game/Scripts` that must hold no English literals; each later task appends its files. Starts with the Core/Localization files.

- [ ] **Step 1: Write the tests:**
  - `EveryKeyUsedInCode_IsInEnglish`: scan `Assets/_Game/Scripts/**/*.cs` source for `Loc.(Get|Format|Plural|Has)\("([^"]+)"` and `L.Key("...")` (Task 6's binder), assert each key is in `en.csv` (for `Plural`, `key#other` or `key`).
  - `OtherTables_HaveNoKeysEnglishLacks` and `OtherTables_HaveTheSamePlaceholdersAsEnglish`: for every CSV in the folder but `en` and `qps`, set equality of keys ⊆ English and of `{…}` names per key.
  - `EnglishTable_ParsesClean`: no problems, every row has a non-empty context.
  - `ConvertedFiles_HaveNoEnglishLiterals`: for each file in `Converted`, every string literal matching `^[A-Z][a-z']+( [A-Za-z'.,!?—-]+)+$` or containing a space and a lowercase word fails, **except** literals on lines containing `Debug.Log`, `[Tooltip(`, `AddToClassList(`, `name =`, `Q<`, `Q(`, `#if`, or inside `///` and `//` comments. Failure message lists file:line:literal.
- [ ] **Step 2: Run, expect PASS** (nothing converted yet; the key test finds Task 2/3 keys in `en.csv`). Then temporarily add a bad literal to a Converted file, run, expect FAIL, remove it.
- [ ] **Step 3: Commit** tests and `CLAUDE.md`.

### Task 6: Options, with the Language row

**Files:**
- Create: `UI/LocBinder.cs`
- Modify: `UI/OptionsView.cs`, `en.csv`, `HardcodedTextTests.Converted` (+ `UI/OptionsView.cs`, `UI/LocBinder.cs`)
- Test: `Tests/PlayMode/LocalizedOptionsTests.cs`

**Interfaces:**
- Consumes: `Loc`, `Languages`, `GameSettings.Language`, `LanguagePick.Resolve`.
- Produces: `sealed class LocBinder : IDisposable { LocBinder(); T Bind<T>(T element, string key) where T : TextElement; void BindFormat(TextElement e, string key, Func<(string,object)[]> args); void Refresh(); void Dispose(); }` — subscribes to `Loc.Changed`, sets each bound element's `text`; `Dispose` unsubscribes. Static helper `L.Key(string key) => key` marks literal keys for the key scan where a key is stored in a table before binding.
- Keys (all in `en.csv` with contexts): `options.title`, `options.tab.controls|graphics|audio|comfort`, `options.reset`, `options.back`, `options.language`, `options.language.auto`, every row label, heading, note, value name (`On`, `Off`, display modes) and rebinding prompt now in `OptionsView` (`ActionLabel`, `PartLabel`, the reset confirm text). Element `name`s and USS classes do not change.
- Language row: first row of the Controls tab (my placement; Options' first tab), a stepper like the existing value rows showing `options.language.auto` then each `Languages.All` native name (skip `qps` unless `Application.isEditor || Debug.isDebugBuild`); choosing sets `GameSettings.Language` (`""` for Auto) and calls `Loc.SetLanguage(LanguagePick.Resolve(...))`. Native names are **not** keys (they never translate).

- [ ] **Step 1: Failing PlayMode tests:** `Options_ShowsEnglishFromTheTable` (title label text == `Loc.Get("options.title")`), `SwitchingLanguage_RefreshesTheOpenOptions` (open Options, `Loc.SetLanguage("qps")`, every `Label`/`Button` under the root with non-empty text starts with `[` or is a language native name or a key cap), `LanguageRow_SetsAndSavesTheSetting` (step to `Deutsch` -> `GameSettings.Language == "de"`, `Loc.Language == "de"`), `LanguageRow_Auto_UsesTheSystem`.
- [ ] **Step 2: Run, expect FAIL.** **Step 3: Implement** (`LocBinder` + convert every literal; build `qps.csv` again). **Step 4: Run these plus the existing Options PlayMode tests, expect PASS; run `HardcodedTextTests`, `LocKeyTests`, expect PASS.** **Step 5: Commit.**

### Task 7: Title screen, Esc menu, confirm dialogs, feedback form, skip-intro question

**Files:**
- Modify: `UI/TitleScreen.cs`, `UI/PauseMenu.cs`, `UI/ConfirmDialog.cs` (callers pass keys' text via `Loc.Get`), `UI/FeedbackView.cs`, the skip-intro question's file (find it with `rg "intro" UI/TitleScreen.cs`), `en.csv`, `Converted`
- Test: `Tests/PlayMode/LocalizedMenusTests.cs`

**Interfaces:**
- Consumes: `LocBinder`, `Loc.Format` (Continue's sub-line: key `menu.title.continueInfo` = `Night {night} · {hours} h {minutes} m`).
- `ConfirmDialog.Show` signature unchanged; it re-reads its texts on `Loc.Changed` only if given keys: add overload `ShowKeys(VisualElement host, string textKey, string yesKey, string noKey, Action onYes, Action onNo = null)`; callers in converted files use it.

- [ ] **Step 1: Failing tests:** `Title_ButtonsComeFromTheTable`, `Title_ContinueInfo_IsFormatted` (night 3, 1 h 5 m), `PauseMenu_SwitchingLanguage_RefreshesThePauseMenu` (with the confirm open too), `ConfirmDialog_ShowKeys_RefreshesOnChange`, `Feedback_LabelsComeFromTheTable`.
- [ ] **Step 2-4:** fail, convert, pass; plus the existing `SaveSceneTests`, `SceneReloadTests`, title and pause tests. **Step 5: Commit.**

### Task 8: The surviving HUD lines

**Files:**
- Modify: `UI/GreyboxHud.cs` (only these: `DayPromptText` -> key `hud.prompt.day`; overtime prompt text `hud.prompt.overtime`; `TalkToGaryText` `hud.prompt.talkToGary`; `TakeReportText` `hud.prompt.takeReport`; the title line `hud.night.timer` `Night {night}   {time}` and `hud.night.overtime`; `Day {day} — the workshop` `hud.day.title`; target-hand hints (`needs bare hands (1)…` -> `hud.target.needsHands`, `hud.target.needsHandsOr` with `{tool}`); `Too full — set your stack on the portal base` `hud.loot.tooFull`; the haul line keys (`HaulLeft` strings: `hud.haul.counts` with `{lying}` `{coming}`, `hud.haul.none`); tool slot names `tool.hands`, `tool.gardenSpade`, `tool.woodenShovel`, `tool.ironShovel`, `tool.hatchet`, `tool.woodsmansAxe`, `tool.ironAxe`, `tool.oldPick`, `tool.ironPick`, `tool.steelPick`; the wallet words fallback `res.power|metal|wood`), `UI/OvertimePrompt.cs`, `PlayerVerbs.TooFullLine`, `en.csv`
- Not converted (spec Non-goals): the IMGUI fallback shop and report, `End Of The Demo`/`Special Announcement` sections, smelter/bench/contract lines, debug lines. Leave them; do **not** add `GreyboxHud.cs` to `Converted` (it still holds those) — add `OvertimePrompt.cs` only, and add the converted HUD lines to a separate `HudKeysTests` that asserts each named constant/method returns `Loc.Get` of its key.
- Every converted HUD string stays cached: rebuilt when its inputs change **or** on `Loc.Changed` (bump a language generation int the caches compare).

- [ ] **Step 1: Failing tests** (`Tests/PlayMode/HudKeysTests.cs`): `DayPrompt_IsTheTableLine`, `ToolSlotNames_AreTableLines` (each tier), `TooFullLine_IsTheTableLine`, `HaulLine_IsFormattedFromTheTable`, `HudLines_RebuildOnLanguageChange` (switch to `qps`, next frame the cached day prompt starts with `[`), `HudLines_AllocateNothingPerFrame` (the existing allocation check pattern from `OvertimeSceneTests`, steady state, 60 frames, `GC.GetAllocatedBytesForCurrentThread` delta 0 for the prompt tick).
- [ ] **Step 2-4:** fail, convert, pass; plus `OvertimeSceneTests`, `LootCueTests`, `HudPolishTests`, `ClockOffTests`. **Step 5: Commit.**

### Task 9: Room for longer text, proved in the pseudo-language

**Files:**
- Modify: `Data/UI/GraveyardTheme.tss`/the USS the menus use (min-widths instead of fixed widths, `white-space: normal` on wrapping labels, flex on button rows), `MenuStyle.cs` if it sets fixed sizes, the converted screens where a fixed width is set in code
- Create: `Tests/PlayMode/TextFitTests.cs`

**Interfaces:**
- Produces: `static class TextFit { static IEnumerable<string> Overflows(VisualElement root); }` (test helper in the PlayMode test assembly): for every visible `TextElement` with text, `MeasureTextSize(text, width, MeasureMode.Exactly or Undefined for non-wrapping, …)` larger than its `contentRect` by more than 1 px -> `"<path>: <text>"`.
- Buttons and tabs that can't wrap shrink their font one step (to a floor of 0.8 x) before overflowing: a `ShrinkToFit(TextElement e, float floor = 0.8f)` helper in `UI/LocBinder.cs`, applied by the binder on refresh to elements marked with USS class `gs-fit`.

- [ ] **Step 1: Failing tests:** `[TestCase(1280,720)] [TestCase(1920,1080)] EveryConvertedScreen_FitsInPseudo(int w, int h)`: set `qps`, open in turn the title, the title's confirm, Options (each tab), the Esc menu, its confirm, the feedback form, the Day and overtime prompts; assert `TextFit.Overflows(root)` is empty for each; and the same in `en` (must already pass).
- [ ] **Step 2: Run, expect FAIL** with a list of overflows. **Step 3: Fix layouts** until both pass; take a screenshot of each screen in `qps` at 1280x720 into `Review/loc/qps_*.png` (render the panel into a RenderTexture as `ReportShotTests` does). **Step 4: PASS.** **Step 5: Commit** (not the `Review/` PNGs).

### Task 10: Themed fonts per script (owner checkpoint)

**Files:**
- Create: `Docs/localization/font-shortlist.md`, `Review/loc/fonts/*.png`
- Later (Step 4 on): `Assets/_Game/Art/Fonts/<Family>/` (TTF + licence), `Editor/LocalizationTools.cs` (`BakeLanguageFonts`), `Editor/TitleSetup.cs` (`MakeStatic` reads the CSVs), `UI/MenuStyle.cs`/`GreyboxHud.cs` (IMGUI font per language), `README.md` credits

**Interfaces:**
- Consumes: `Languages` (`FontSet`), the CSVs.
- Produces: `FontAsset` fallbacks on `FA_Creepster` (title) and `FA_IMFellEnglish` (body), one per `FontSet` the base font can't draw; `static Font GreyboxHud.BodyFontFor(FontSet)` for IMGUI (legacy dynamic `Font` from the same TTF).
- Slots to fill (title, body): Cyrillic (both), SimplifiedChinese (both), Japanese (both), Korean (both), LatinExtended (title only; body stays IM Fell).

- [ ] **Step 1: Shortlist.** For each slot find 2-3 fonts that are OFL (or a licence allowing commercial embedding and redistribution in a game), match the mood (title: horror/handmade display; body: old-style serif or brush), and cover the script fully (CJK: at least GB 2312 / JIS X 0208 Level 1 / KS X 1001 Hangul). Download each into its own new folder under the scratchpad (untrusted files), read its licence.
- [ ] **Step 2: Render samples** (`Review/loc/fonts/<slot>_<font>.png`): the game's title "THE GRAVEYARD SHIFT" equivalent and three menu lines in that language (use machine-drafted sample text marked "sample, not a translation"), rendered with the font at the game's sizes over the menu's background colour. Write `font-shortlist.md` (slot, candidates, licence, coverage, file size, one line on the look).
- [ ] **Step 3: STOP. Show the owner the shortlist and samples; the owner picks one per slot.** Record the picks in `font-shortlist.md`.
- [ ] **Step 4: Import the picks** (TTF + licence into `Art/Fonts/<Family>/`), create static `FontAsset`s via `BakeLanguageFonts`: each atlas from the union of characters in the CSVs of the languages using that `FontSet` plus ASCII digits and punctuation (`qps` characters for Latin); 1024 or 2048 px, SDFAA, padding 9 as today; add them as fallbacks; IMGUI picks `BodyFontFor(current FontSet)` on `Loc.Changed`.
- [ ] **Step 5: Tests** (`Tests/EditMode/LanguageFontTests.cs`): `EveryCharacterInEveryTable_IsInItsFontChain` (for each CSV, each character resolves through title and body chains via `FontAsset.HasCharacter(c, searchFallbacks: true)`), `FallbackAtlases_AreStatic`. Run with sample CSVs for `ru`, `zh-Hans`, `ja`, `ko`, `pl` containing a pangram-like test line each under key `test.fontCoverage` (kept in those CSVs, context "font coverage test, not shown").
- [ ] **Step 6: Credits and commit** (`README.md` credits each new font with its licence).

### Task 11: Wrap-up checks

- [ ] Run the full EditMode and PlayMode suites; all pass.
- [ ] Build `ReleaseBuilds.BuildWindowsFull`; launch it, switch to `qps` and to `ru` (sample table) in Options, screenshot the title, Options and the Day prompt into `Review/loc/build_*.png`.
- [ ] Update `CLAUDE.md`'s Localization section with anything learned (where fonts are baked, how to add a language: CSV + `Languages` row + rebake).
- [ ] Commit; report to the owner with the screenshots. Do not push unless asked.
