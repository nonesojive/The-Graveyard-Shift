# Task 7 report: title, Esc menu, confirm dialogs, feedback form, skip-intro question

Status: DONE. Commit 83ec9694 (branch localization).

## What changed
- `en.csv`: 46 new rows with contexts (menu.title.*, menu.pause.*, feedback.*); `qps.csv` regenerated with BuildPseudo.
- `ConfirmDialog.ShowKeys(host, textKey, yesKey, noKey, onYes, onNo = null, focusYes = false, dangerYes = true)`: binds its three texts with a LocBinder kept on the scrim state, disposed in `Dismiss` and on DetachFromPanel. `Show` unchanged for other callers.
- `TitleScreen`: all texts bound (items, tagline, Continue line via `ContinueLineFor` -> `menu.title.continueInfo` / `continueInfoShort` for under an hour). The overwrite and onboarding questions use `ShowKeys`. `OnboardQuestion`, `NewShiftQuestion`, `Tagline` are now static properties (Loc.Get). Logo ("THE GRAVEYARD" / "SHIFT") is left as the game's name.
- `PauseMenu`: binder created at Build, attached+refreshed on Open, disposed on Close/OnDisable/OnDestroy/Detach; the leave question uses `ShowKeys`; `LeaveText` is a property.
- `FeedbackView`: all labels, rating words, category display text, toggle label (set via `Toggle.label`, since the element only joins the hierarchy when it has text), status line (key stored so it refreshes). `Categories` (the payload words) stay English data. Binder attached on Open, disposed on Close.
- Skip-intro question lives in TitleScreen (no separate file). Converted list: TitleScreen, PauseMenu, ConfirmDialog, FeedbackView.
- Existing tests: three English literal asserts switched to `Loc.Get/Format` (PauseMenuTests, TitleTests).

## Tests
- RED (before conversion, ShowKeys stub only): LocalizedMenusTests 7 run, 1 passed, 6 failed.
- GREEN: LocalizedMenusTests 7/7 (Title_ButtonsComeFromTheTable, Title_ContinueInfo_IsFormatted, Title_SwitchingLanguage_RefreshesTheTitleAndTheQuestion, PauseMenu_SwitchingLanguage_RefreshesThePauseMenu, PauseMenu_SwitchedWhileClosed_ShowsOnTheNextOpen, ConfirmDialog_ShowKeys_RefreshesOnChange, Feedback_LabelsComeFromTheTable).
- EditMode full: 519 total, 515 passed, 0 failed, 4 skipped (same as before).
- PlayMode LocalizedMenusTests, LocalizedOptionsTests, TitleTests, PauseMenuTests, FeedbackTests, SaveSceneTests, SceneReloadTests, OnboardingUiTests, OnboardingPolishTests, MenuShotTests, TitleShotTests: 74 run, 72 passed, 2 failed.
  - The 2 failures are `FeedbackTests.NoAddress_KeepsItForLater` and `EmptyAndTooSoon_AreRefused`: they assume the feedback config has no address, but commit 98394dc8 ("Point the in-game feedback form at the feedback sheet's web app") put one in `Resources/FeedbackConfig.asset`, so `Submit` returns Sent. Unrelated to this task (they call FeedbackService only), but they also look like they post to the real sheet when run; they need `FakeSend` or a config override.

## Concerns
- Logo lines are exempt in the pseudo checks (Creepster atlas, game name); if the owner wants a translated logo it needs table keys and glyph coverage in that font.
- The two stale FeedbackTests above (pre-existing).
- OnboardingSceneTests and the other big scene classes were not rerun (they don't touch these texts); only the title/pause/feedback/save/reload/onboarding-UI classes were.

## Fix (Controller Ruling L): no test may reach the network

- Cause: Resources/FeedbackConfig.asset holds the real endpointUrl (commit 98394dc8), and FeedbackTests.NoAddress_KeepsItForLater and EmptyAndTooSoon_AreRefused ran Submit with FakeSend null, so each made a real POST.
- Added FeedbackService.OverrideEndpoint (null = config, empty = no address; reset in ResetStatics). The two tests set it to empty (in SetUp); their assertions are unchanged, only the stale message was reworded.
- Guard: new [SetUpFixture] Tests/PlayMode/NoNetwork.cs sets OverrideEndpoint to empty for the whole PlayMode assembly. Chosen over a failing global FakeSend because the Send button in UI tests legitimately submits, and a failing fake would break them; with no address a real post is impossible (Submit keeps the entry locally, retry has nothing to send to), and a test that wants a sent answer sets its own FakeSend, which takes precedence.
- Grep: the only Submit callers in tests are FeedbackTests and LocalizedMenusTests (an empty form, refused before anything is sent); FeedbackView.Send is the only runtime caller; no EditMode test submits.
- Run: FeedbackTests;LocalizedMenusTests;PauseMenuTests;TitleTests, PlayMode: 37 run, 37 passed (results fix.xml).
- Runs made while the tests could still post: 1, the PlayMode run with filter LocalizedMenusTests;LocalizedOptionsTests;TitleTests;PauseMenuTests;FeedbackTests;SaveSceneTests;SceneReloadTests;OnboardingUiTests;OnboardingPolishTests;MenuShotTests;TitleShotTests (about 2000-0012 UTC 2026-12-02, results pm.xml). Only the two FeedbackTests rows posted: entry text 'Saved for later' (NoAddress_KeepsItForLater) and the rating-3 entry from EmptyAndTooSoon_AreRefused (the third Submit there was refused as too soon). The earlier RED/green runs of LocalizedMenusTests did not post (empty form). Any launch may also have retried older pending entries from the PC's feedback folder; that is the game's own retry, not a test.
