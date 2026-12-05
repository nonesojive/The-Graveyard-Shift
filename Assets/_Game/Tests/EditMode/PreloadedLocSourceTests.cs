using System;
using System.Collections;
using System.Collections.Generic;
using GraveyardShift.Core.Localization;
using GraveyardShift.Gameplay.Localization;
using NUnit.Framework;

namespace GraveyardShift.Tests
{
    /// <summary>The WebGL path (Ruling G): the tables are fetched before the title builds and served from memory.</summary>
    public class PreloadedLocSourceTests
    {
        sealed class FakeFetcher : ILocFetcher
        {
            public readonly Dictionary<string, string> Files = new Dictionary<string, string>();
            public readonly List<string> Asked = new List<string>();
            public IEnumerator Fetch(string code, Action<string> done)
            {
                Asked.Add(code);
                yield return null; // a frame, like a web request
                done(Files.TryGetValue(code, out string text) ? text : null);
            }
        }

        static PreloadedLocSource Run(FakeFetcher f, params string[] codes)
        {
            PreloadedLocSource result = null;
            var it = PreloadedLocSource.Load(f, codes, s => result = s);
            int guard = 0;
            while (it.MoveNext()) Assert.Less(++guard, 100);
            return result;
        }

        [SetUp] public void SetUp() => Loc.ResetForTests();
        [TearDown] public void TearDown() => Loc.ResetForTests();

        [Test] public void Load_ServesWhatWasFetched_AndHasOnlyThose()
        {
            var f = new FakeFetcher();
            f.Files["en"] = "key,text,context\na,Hello,\n";
            f.Files["ru"] = "key,text,context\na,Privet,\n";
            var s = Run(f, "en", "ru", "de");
            Assert.IsTrue(s.TryRead("en", out string en));
            StringAssert.Contains("Hello", en);
            Assert.IsTrue(s.Has("ru"));
            Assert.IsFalse(s.Has("de"), "a fetch that found nothing is not a table");
            Assert.IsFalse(s.TryRead("de", out _));
            Assert.IsFalse(s.Has("fr"), "never asked for");
        }

        [Test] public void Load_FeedsLoc_EnglishAndTheChosenLanguage()
        {
            var f = new FakeFetcher();
            f.Files["en"] = "key,text,context\na,Hello,\nb,Only English,\n";
            f.Files["ru"] = "key,text,context\na,Privet,\n";
            Loc.Init(Run(f, "en", "ru"), "ru");
            Assert.AreEqual("Privet", Loc.Get("a"));
            Assert.AreEqual("Only English", Loc.Get("b"));
            Assert.IsTrue(Loc.HasTable("ru"));
            Assert.IsFalse(Loc.HasTable("de"));
        }

        /// <summary>Fails (null) the first <c>failures</c> times it is asked for English; answers normally after. <c>NeverAnswers</c>: yields forever.</summary>
        sealed class FlakyFetcher : ILocFetcher
        {
            public int Failures, EnglishAsks;
            public bool NeverAnswers;
            public IEnumerator Fetch(string code, Action<string> done)
            {
                if (code == "en") EnglishAsks++;
                if (NeverAnswers) { while (true) yield return null; }
                yield return null;
                if (code == "en" && EnglishAsks <= Failures) { done(null); yield break; }
                done("key,text,context\na,Hello,\n");
            }
        }

        // A clock that moves one second per look, so a 10 s timeout takes ~10 steps, not 10 real seconds.
        static Func<float> Ticking() { float t = 0f; return () => t += 1f; }

        static PreloadedLocSource RunWith(ILocFetcher f, params string[] codes)
        {
            PreloadedLocSource result = null;
            var it = PreloadedLocSource.Load(f, codes, s => result = s, 10f, Ticking());
            int guard = 0;
            while (it.MoveNext()) Assert.Less(++guard, 1000, "Load must end by itself");
            return result;
        }

        [Test] public void Load_RetriesEnglishOnceAfterAFailure()
        {
            var f = new FlakyFetcher { Failures = 1 };
            var s = RunWith(f, "en");
            Assert.AreEqual(2, f.EnglishAsks);
            Assert.IsTrue(s.Has("en"), "the retry got English");
        }

        [Test] public void Load_GivesUpOnEnglishAfterOneRetry_AndStillFinishes()
        {
            var f = new FlakyFetcher { Failures = 5 };
            var s = RunWith(f, "en", "ru");
            Assert.AreEqual(2, f.EnglishAsks, "one try and one retry, no more");
            Assert.IsFalse(s.Has("en"));
            Assert.IsTrue(s.Has("ru"), "the other languages are still asked");
        }

        [Test] public void Load_AFetchThatNeverAnswers_TimesOut_AndTheTitleCanOpen()
        {
            var f = new FlakyFetcher { NeverAnswers = true };
            PreloadedLocSource s = null;
            Assert.DoesNotThrow(() => s = RunWith(f, "en"));
            Assert.IsNotNull(s, "done is still called, with whatever arrived");
            Assert.AreEqual(2, f.EnglishAsks, "the stall counted as a failure, then one retry");
            Assert.IsFalse(s.Has("en"));
        }

        [Test] public void Load_AFailedOtherLanguage_WarnsOnce_AndIsNotRetried()
        {
            var f = new FakeFetcher();
            f.Files["en"] = "key,text,context\n";
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Warning, new System.Text.RegularExpressions.Regex("could not fetch.*de"));
            Run(f, "en", "de");
            Assert.AreEqual(1, f.Asked.FindAll(c => c == "de").Count);
        }

        [Test] public void Load_AsksEachCodeOnce_InOrder_AndSkipsEmptyCodes()
        {
            var f = new FakeFetcher();
            f.Files["en"] = "key,text,context\n";
            Run(f, "en", "en", "", null, "qps");
            CollectionAssert.AreEqual(new[] { "en", "qps" }, f.Asked);
        }

        /// <summary>A fetch that is never answered and never yields anything useful (a stalled request); records that Load disposed it.</summary>
        sealed class StalledOpFetcher : ILocFetcher
        {
            public int Asks;
            public bool Disposed;
            public IEnumerator Fetch(string code, Action<string> done)
            {
                Asks++;
                try { while (true) yield return null; }
                finally { Disposed = true; }
            }
        }

        [Test] public void Load_AFetcherThatYieldsAnOperationThatNeverCompletes_StillEndsWithinTheTimeout()
        {
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Warning, new System.Text.RegularExpressions.Regex("could not fetch.*ru"));
            var f = new StalledOpFetcher();
            float now = 0f;
            PreloadedLocSource result = null;
            var it = PreloadedLocSource.Load(f, new[] { "en", "ru" }, s => result = s, 10f, () => now);
            int frames = 0;
            while (it.MoveNext())
            {
                now += 1f; // one second a frame
                Assert.Less(++frames, 40, "Load must end by itself");
            }
            Assert.IsNotNull(result);
            Assert.LessOrEqual(now, 24f, "two 10 s timeouts at most (the English retry), fetched together not one after another");
            Assert.AreEqual(3, f.Asks, "en, ru together, then one English retry");
            Assert.IsTrue(f.Disposed, "the abandoned request is disposed");
            Assert.IsFalse(result.Has("en"));
        }

        [Test] public void Load_FetchesAllCodesAtTheSameTime()
        {
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Warning, new System.Text.RegularExpressions.Regex("could not fetch.*qps"));
            var f = new FakeFetcher();
            f.Files["en"] = "key,text,context\n"; f.Files["ru"] = "key,text,context\n";
            var it = PreloadedLocSource.Load(f, new[] { "en", "ru", "qps" }, s => { });
            it.MoveNext();
            CollectionAssert.AreEqual(new[] { "en", "ru", "qps" }, f.Asked, "all started in the first frame");
            while (it.MoveNext()) { }
        }    }
}
