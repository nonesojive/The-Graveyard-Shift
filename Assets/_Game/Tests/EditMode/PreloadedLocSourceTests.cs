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

        [Test] public void Load_AsksEachCodeOnce_InOrder_AndSkipsEmptyCodes()
        {
            var f = new FakeFetcher();
            f.Files["en"] = "key,text,context\n";
            Run(f, "en", "en", "", null, "qps");
            CollectionAssert.AreEqual(new[] { "en", "qps" }, f.Asked);
        }
    }
}
