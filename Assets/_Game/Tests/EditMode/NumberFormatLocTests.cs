using System.Collections.Generic;
using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Localization;
using NUnit.Framework;

namespace GraveyardShift.Tests
{
    public class NumberFormatLocTests
    {
        sealed class FakeSource : ILocSource
        {
            public readonly Dictionary<string, string> Files = new Dictionary<string, string>();
            public bool TryRead(string code, out string csv) => Files.TryGetValue(code, out csv);
        }

        static string Csv(params string[] rows) => "key,text,context\n" + string.Join("\n", rows) + "\n";

        const string EnglishNumbers =
            "num.group,\",\",\nnum.decimal,.,\nnum.suffix.k,K,\nnum.suffix.m,M,\nnum.suffix.b,B,\nnum.suffix.t,T,";

        [SetUp] public void SetUp() => Loc.ResetForTests();
        [TearDown] public void TearDown() => Loc.ResetForTests();

        static void InitGerman(string deRows)
        {
            var s = new FakeSource();
            s.Files["en"] = Csv(EnglishNumbers);
            s.Files["de"] = Csv(deRows.Split('\n'));
            Loc.Init(s, "de");
        }

        [Test] public void Thousands_UsesTheLanguagesGroupSeparator()
        {
            InitGerman("num.group,.,");
            Assert.AreEqual("6.969", NumberFormat.Thousands(6969));
            Assert.AreEqual("-1.234.567", NumberFormat.Thousands(-1234567));
            Assert.AreEqual("999", NumberFormat.Thousands(999));
        }

        [Test] public void Thousands_AlsoFeedsLocFormat()
        {
            var s = new FakeSource();
            s.Files["en"] = Csv(EnglishNumbers, "k,{n} coffins,");
            s.Files["de"] = Csv("num.group,.,", "k,{n} Särge,");
            Loc.Init(s, "de");
            Assert.AreEqual("6.969 Särge", Loc.Format("k", ("n", 6969)));
        }

        [Test] public void Short_UsesTheLanguagesSuffixAndDecimal()
        {
            InitGerman("num.decimal,\",\",\nnum.suffix.m,Mio,");
            Assert.AreEqual("1,2Mio", NumberFormat.Short(1234000));
            Assert.AreEqual("12,9Mio", NumberFormat.Short(12_900_000));
            Assert.AreEqual("999", NumberFormat.Short(999)); // below 1000: no suffix, no decimal
        }

        [Test] public void Short_OtherSuffixesFollowTheirKeys()
        {
            InitGerman("num.suffix.k,Tsd,\nnum.suffix.b,Mrd,\nnum.suffix.t,Bio,");
            Assert.AreEqual("1.5Tsd", NumberFormat.Short(1500));
            Assert.AreEqual("2.5Mrd", NumberFormat.Short(2.5e9));
            Assert.AreEqual("3Bio", NumberFormat.Short(3e12));
        }

        [Test] public void MissingKeys_FallBackToInvariantDefaults_NeverBracketedKeys()
        {
            // A table with no num.* rows at all, English included.
            var s = new FakeSource();
            s.Files["en"] = Csv("a,Hello,");
            Loc.Init(s, "en");
            Assert.AreEqual("6,969", NumberFormat.Thousands(6969));
            Assert.AreEqual("1.2M", NumberFormat.Short(1234000));
        }

        [Test] public void English_IsUnchanged()
        {
            var s = new FakeSource();
            s.Files["en"] = Csv(EnglishNumbers);
            Loc.Init(s, "en");
            Assert.AreEqual("0", NumberFormat.Short(0));
            Assert.AreEqual("999", NumberFormat.Short(999.9));
            Assert.AreEqual("1K", NumberFormat.Short(1000));
            Assert.AreEqual("1.2K", NumberFormat.Short(1234));
            Assert.AreEqual("34.5M", NumberFormat.Short(34_567_000));
            Assert.AreEqual("123B", NumberFormat.Short(123_456_000_000));
            Assert.AreEqual("1.5T", NumberFormat.Short(1.5e12));
            Assert.AreEqual("-1.2K", NumberFormat.Short(-1234));
            Assert.AreEqual("6,969", NumberFormat.Thousands(6969));
        }

        [Test] public void Clock_IsUnchanged() => Assert.AreEqual("1:05", NumberFormat.Clock(65f));

        [Test] public void SwitchingLanguage_UpdatesTheCache()
        {
            var s = new FakeSource();
            s.Files["en"] = Csv(EnglishNumbers);
            s.Files["de"] = Csv("num.group,.,");
            Loc.Init(s, "en");
            Assert.AreEqual("6,969", NumberFormat.Thousands(6969));
            Loc.SetLanguage("de");
            Assert.AreEqual("6.969", NumberFormat.Thousands(6969));
            Loc.SetLanguage("en");
            Assert.AreEqual("6,969", NumberFormat.Thousands(6969));
        }

        [Test] public void ResetAndReInit_DoesNotLeaveAStaleCache()
        {
            InitGerman("num.group,.,");
            Assert.AreEqual("6.969", NumberFormat.Thousands(6969));
            Loc.ResetForTests();
            var s = new FakeSource();
            s.Files["en"] = Csv(EnglishNumbers);
            Loc.Init(s, "en");
            Assert.AreEqual("6,969", NumberFormat.Thousands(6969));
        }
    }
}
