/**
 * The Graveyard Shift: player feedback into this Google Sheet (owner, 2026-11-25).
 * Setup: Docs/feedback-setup.md. Paste this whole file into the Sheet's Extensions > Apps Script, deploy it as a
 * web app (Execute as: Me, Who has access: Anyone) and put the web app's /exec address in the game's
 * Resources/FeedbackConfig.asset.
 *
 * The game posts one JSON object (text/plain) per piece of feedback. Each becomes a row on the "Feedback" tab;
 * a screenshot, if sent, is saved to a Drive folder and linked from the row. The address ships inside a public
 * game, so: oversized or malformed posts are dropped, an id already stored is not stored twice (a retry after a
 * lost reply), and at most MAX_PER_MINUTE posts a minute are taken (the rest are refused; the game keeps them
 * and tries again next launch).
 */

var SHEET_NAME = 'Feedback';
var FOLDER_NAME = 'Graveyard Shift feedback screenshots';
var MAX_BODY_CHARS = 3000000;   // about 2 MB of screenshot
var MAX_TEXT_CHARS = 2000;
var MAX_PER_MINUTE = 30;

var COLUMNS = [
  'received', 'id', 'rating', 'category', 'text', 'contact',
  'version', 'edition', 'platform', 'os', 'gpu', 'screen', 'quality', 'fps',
  'scene', 'night', 'phase', 'playMinutes', 'owned', 'power', 'metal', 'wood', 'lifetimePower',
  'position', 'where', 'screenshot', 'createdUtc', 'format'
];

function doPost(e) {
  try {
    var raw = e && e.postData ? e.postData.contents : '';
    if (!raw || raw.length > MAX_BODY_CHARS) return reply(false, 'size');
    var d = JSON.parse(raw);
    if (!d || typeof d.id !== 'string' || !/^[0-9a-f]{32}$/.test(d.id)) return reply(false, 'id');
    var text = String(d.text || '').slice(0, MAX_TEXT_CHARS);
    var rating = Number(d.rating) || 0;
    if (!text.trim() && rating <= 0) return reply(false, 'empty');

    var lock = LockService.getScriptLock();
    lock.waitLock(20000);
    try {
      if (!underRateLimit()) return reply(false, 'busy');
      var sheet = feedbackSheet();
      if (alreadyStored(sheet, d.id)) return reply(true, 'duplicate');

      var link = '';
      if (d.screenshotJpgBase64) {
        try {
          var bytes = Utilities.base64Decode(String(d.screenshotJpgBase64));
          var blob = Utilities.newBlob(bytes, 'image/jpeg', d.id + '.jpg');
          link = screenshotFolder().createFile(blob).getUrl();
        } catch (err) { link = 'screenshot failed: ' + err; }
      }

      var row = COLUMNS.map(function (c) {
        switch (c) {
          case 'received': return new Date();
          case 'text': return clean(text);
          case 'contact': return clean(String(d.contact || '').slice(0, 120));
          case 'screenshot': return link;
          default: return d[c] === undefined || d[c] === null ? '' : (typeof d[c] === 'string' ? clean(d[c]).slice(0, 300) : d[c]);
        }
      });
      sheet.appendRow(row);
    } finally {
      lock.releaseLock();
    }
    return reply(true, 'stored');
  } catch (err) {
    return reply(false, 'error');
  }
}

/** Opening the address in a browser shows this, so you can check the deployment works. */
function doGet() {
  return ContentService.createTextOutput('The Graveyard Shift feedback endpoint is running.');
}

function reply(ok, why) {
  return ContentService.createTextOutput(JSON.stringify({ ok: ok, why: why }))
    .setMimeType(ContentService.MimeType.JSON);
}

/** A cell must never start a formula: player text is data, not instructions to the sheet. */
function clean(s) {
  s = String(s);
  return /^[=+\-@]/.test(s) ? "'" + s : s;
}

function feedbackSheet() {
  var ss = SpreadsheetApp.getActiveSpreadsheet();
  var sheet = ss.getSheetByName(SHEET_NAME) || ss.insertSheet(SHEET_NAME);
  if (sheet.getLastRow() === 0) {
    sheet.appendRow(COLUMNS);
    sheet.setFrozenRows(1);
    sheet.getRange(1, 1, 1, COLUMNS.length).setFontWeight('bold');
  }
  return sheet;
}

function alreadyStored(sheet, id) {
  var cache = CacheService.getScriptCache();
  if (cache.get('id:' + id)) return true;
  var last = sheet.getLastRow();
  if (last >= 2) {
    var from = Math.max(2, last - 500);
    var ids = sheet.getRange(from, 2, last - from + 1, 1).getValues();
    for (var i = 0; i < ids.length; i++) if (ids[i][0] === id) return true;
  }
  cache.put('id:' + id, '1', 21600);
  return false;
}

function underRateLimit() {
  var cache = CacheService.getScriptCache();
  var key = 'minute:' + Math.floor(Date.now() / 60000);
  var n = Number(cache.get(key) || 0) + 1;
  cache.put(key, String(n), 120);
  return n <= MAX_PER_MINUTE;
}

function screenshotFolder() {
  var it = DriveApp.getFoldersByName(FOLDER_NAME);
  return it.hasNext() ? it.next() : DriveApp.createFolder(FOLDER_NAME);
}
