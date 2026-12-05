using System.Collections;
using System.IO;
using GraveyardShift.Gameplay.Feedback;
using GraveyardShift.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The feedback button (owner, 2026-11-25): the Esc menu opens the form over the paused game with a screenshot of
    /// the view; Send keeps a local copy, posts it (a fake send here, never the network), files the copy as sent, and
    /// closes the form; with no address it is kept for later; an empty form and a second send within the guard are
    /// refused. Local copies go to a temp folder.
    /// </summary>
    public class FeedbackTests
    {
        string _dir;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "gs_feedback_" + System.Guid.NewGuid().ToString("N"));
            FeedbackService.OverrideDir = _dir;
            FeedbackService.OverrideEndpoint = ""; // no address: nothing here may reach the owner's real sheet (see NoNetwork)
            FeedbackService.FakeSend = null;
            FeedbackService.ForgetLastSubmit();
        }

        [TearDown]
        public void TearDown()
        {
            FeedbackService.OverrideDir = null;
            FeedbackService.FakeSend = null;
            FeedbackService.ForgetLastSubmit();
            Time.timeScale = 1f;
            try { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); } catch { }
        }

        [UnityTest]
        public IEnumerator EscMenuForm_SendsWithContextAndScreenshot_ThenCloses()
        {
            yield return ClockOffTests.LoadScene();
            var menu = PauseMenu.Active;
            Assert.IsNotNull(menu, "the Esc menu is in the scene");
            menu.OpenFeedback();
            yield return null;
            Assert.IsTrue(menu.IsOpen && menu.FeedbackOpen, "F7 / the Feedback button opens the form over the Esc menu");
            Assert.AreEqual(0f, Time.timeScale, "the game is paused while the form is open");

            string body = null;
            FeedbackService.FakeSend = b => { body = b; return true; };
            var view = menu.Feedback;
            view.SetRating(4);
            view.SetCategory(1);
            view.TextBox.value = "Night 1 felt long. =SUM(A1)";
            var r = view.Send();
            Assert.AreEqual(FeedbackService.Result.Sent, r);
            StringAssert.Contains("Thank you", view.Status.text);
            yield return null;
            yield return null;

            Assert.IsNotNull(body, "posted");
            StringAssert.Contains("\"rating\":4", body);
            StringAssert.Contains("\"category\":\"Balance\"", body);
            StringAssert.Contains("Night 1 felt long", body);
            StringAssert.Contains("\"scene\":\"Graveyard\"", body);
            StringAssert.Contains("\"hasScreenshot\":true", body);
            StringAssert.Contains("\"screenshotJpgBase64\":\"/9j/", body); // a JPEG, base64
            var sent = Directory.GetFiles(Path.Combine(_dir, "sent"), "*.json");
            Assert.AreEqual(1, sent.Length, "the local copy is filed as sent");
            Assert.AreEqual(1, Directory.GetFiles(Path.Combine(_dir, "sent"), "*.jpg").Length, "with its screenshot");
            Assert.IsFalse(File.ReadAllText(sent[0]).Contains("screenshotJpgBase64\": \"/9j"), "the local copy keeps the picture as its own file");

            float t0 = Time.realtimeSinceStartup;
            while (view.IsOpen && Time.realtimeSinceStartup - t0 < 4f) yield return null;
            Assert.IsFalse(view.IsOpen, "the form closes itself after sending");
            Assert.IsTrue(menu.IsOpen, "back on the Esc menu");
            menu.Close();
            Assert.AreEqual(1f, Time.timeScale);
        }

        [UnityTest]
        public IEnumerator EscBack_ClosesTheFormFirst_ThenTheMenu()
        {
            yield return ClockOffTests.LoadScene();
            var menu = PauseMenu.Active;
            menu.OpenFeedback();
            yield return null;
            yield return null;
            menu.Back();
            Assert.IsFalse(menu.FeedbackOpen, "Esc closes the form");
            Assert.IsTrue(menu.IsOpen, "and leaves the menu");
            yield return null;
            menu.Back();
            Assert.IsFalse(menu.IsOpen);
        }

        [Test]
        public void NoAddress_KeepsItForLater()
        {
            var e = FeedbackService.NewEntry();
            e.text = "Saved for later";
            var r = FeedbackService.Submit(e, null);
            Assert.AreEqual(FeedbackService.Result.SavedForLater, r, "no address (the endpoint is overridden to empty), so it is kept for later");
            Assert.IsTrue(File.Exists(Path.Combine(_dir, "pending", e.id + ".json")));
            Assert.AreEqual(1, FeedbackService.Pending().Count);
        }

        [Test]
        public void EmptyAndTooSoon_AreRefused()
        {
            Assert.AreEqual(FeedbackService.Result.Empty, FeedbackService.Submit(FeedbackService.NewEntry(), null), "no rating and no text");
            var a = FeedbackService.NewEntry(); a.rating = 3;
            Assert.AreEqual(FeedbackService.Result.SavedForLater, FeedbackService.Submit(a, null));
            var b = FeedbackService.NewEntry(); b.rating = 5;
            Assert.AreEqual(FeedbackService.Result.TooSoon, FeedbackService.Submit(b, null), "a second within the guard");
        }
    }
}
