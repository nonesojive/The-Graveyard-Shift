using System.Linq;
using GraveyardShift.Core.Localization;
using NUnit.Framework;

namespace GraveyardShift.Tests
{
    public class LocTableTests
    {
        [Test] public void Parse_SimpleRows() { var t = LocTable.Parse("key,text,context\na.b,Hello,note\n", out var p);
            Assert.IsEmpty(p); Assert.IsTrue(t.TryGet("a.b", out var s)); Assert.AreEqual("Hello", s); Assert.AreEqual("note", t.ContextOf("a.b")); }
        [Test] public void Parse_QuotedCellWithCommaQuoteAndNewline() { var t = LocTable.Parse("key,text,context\nk,\"a, \"\"b\"\"\nc\",\n", out _);
            t.TryGet("k", out var s); Assert.AreEqual("a, \"b\"\nc", s); }
        [Test] public void Parse_ToleratesBomAndCrlf() { var t = LocTable.Parse("\uFEFFkey,text,context\r\nk,v,\r\n", out var p); Assert.IsEmpty(p); t.TryGet("k", out var s); Assert.AreEqual("v", s); }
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
    }
}
