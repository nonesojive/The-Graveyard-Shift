# Feedback: setting up the Google Sheet

The game's **Feedback** button (title screen, Esc menu, F7 in the game) saves every piece of feedback on the
player's machine and posts it to a Google Sheet you own. These steps make the Sheet and give you the address the
game posts to. About 10 minutes, once.

## 1. Make the Sheet and add the script

1. Go to <https://sheets.new> (signed in to the Google account that should own the feedback). Name it, for example
   *Graveyard Shift feedback*.
2. In the Sheet: **Extensions → Apps Script**. A script editor opens in a new tab.
3. Delete the little `function myFunction() {}` that is there, and paste the whole of
   `Tools/feedback/FeedbackSheet.gs` from this repository. Click **Save** (the disk icon).

## 2. Deploy it as a web app

1. In the script editor: **Deploy → New deployment**.
2. Next to *Select type*, click the gear and choose **Web app**.
3. Set:
   - *Description*: `feedback v1`
   - *Execute as*: **Me**
   - *Who has access*: **Anyone** (players are not signed in to Google; "Anyone" is what lets the game post)
4. Click **Deploy**. Google asks you to **Authorize access**: choose your account. It warns that the app isn't
   verified (it's your own script): **Advanced → Go to … (unsafe) → Allow**. It needs the Sheet (to add rows) and
   Drive (to keep screenshots in a folder of their own).
5. Copy the **Web app URL**. It looks like `https://script.google.com/macros/s/…/exec`.
6. Check it: open that URL in a browser. It should say *The Graveyard Shift feedback endpoint is running.*

## 3. Put the address in the game

1. In Unity: **Graveyard Shift → Feedback → Select Feedback Config**.
2. Paste the URL into **Endpoint Url** and save the project (Ctrl+S).
3. Rebuild (the browser demo for itch.io, the Windows build). Each build logs where its feedback goes; a build
   without an address logs a warning and keeps feedback on the player's machine only.

Or send the URL to Claude and it will put it in, check a test post reaches the Sheet, and rebuild.

## What you get

- A **Feedback** tab in the Sheet: one row per piece of feedback (time, rating, category, text, optional contact)
  and the game's context (version, demo or full, platform, OS, graphics card, screen, quality, fps, scene, night,
  phase, play time, upgrades owned, wallet, lifetime Power, position, area).
- Screenshots (when the player leaves "include a screenshot" on) in the Drive folder
  *Graveyard Shift feedback screenshots*, linked from the row.
- Player text is stored as text: a cell never turns into a formula.

## Changing the script later

Edit it, then **Deploy → Manage deployments → (pencil) → Version: New version → Deploy**. The URL stays the same,
so the game doesn't need rebuilding. A **new deployment** instead would make a new URL.

## Limits and abuse

The address ships inside the game, so anyone could find it. The script drops posts that are too big, malformed or
empty, stores each feedback id once (a retry never makes a second row), and takes at most 30 posts a minute.
Google's free quotas are far above what a jam game will see. If it ever gets spammed: deploy a new version under a
**new deployment** (new URL), put that in the game, and delete the old deployment.

## Where the player's own copy is

- Windows: `%USERPROFILE%\AppData\LocalLow\<company>\The Graveyard Shift\feedback\` (`pending\` until sent,
  `sent\` after), each as `<id>.json` plus `<id>.jpg`.
- Browser: in the browser's storage for the page (unsent ones only, without the screenshot), sent on the next visit.
