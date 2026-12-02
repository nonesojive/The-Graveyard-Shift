using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using GraveyardShift.Core.Localization;
using NUnit.Framework;
using UnityEngine;

namespace GraveyardShift.Tests
{
    /// <summary>The checks behind <see cref="LocKeyTests"/>, as plain functions of table text so a test can feed them a bad table.</summary>
    internal static class LocTableChecks
    {
        public struct KeyUse
        {
            public string Key;
            public bool Plural;
            public int Line;
        }

        static readonly Regex LocCall = new Regex(@"\bLoc\.(Get|Format|Plural|Has)\(\s*""([^""]+)""");
        static readonly Regex BinderCall = new Regex(@"\bL\.Key\(\s*""([^""]+)""");
        static readonly Regex Placeholder = new Regex(@"\{([A-Za-z_][A-Za-z0-9_]*)\}");

        /// <summary>Every key named in a <c>Loc.Get/Format/Plural/Has("...")</c> or <c>L.Key("...")</c> call. Pass comment-free source.</summary>
        public static List<KeyUse> KeysUsed(string codeWithoutComments)
        {
            var uses = new List<KeyUse>();
            foreach (Match m in LocCall.Matches(codeWithoutComments))
                uses.Add(new KeyUse { Key = m.Groups[2].Value, Plural = m.Groups[1].Value == "Plural", Line = LineOf(codeWithoutComments, m.Index) });
            foreach (Match m in BinderCall.Matches(codeWithoutComments))
                uses.Add(new KeyUse { Key = m.Groups[1].Value, Plural = false, Line = LineOf(codeWithoutComments, m.Index) });
            return uses;
        }

        static int LineOf(string s, int index)
        {
            int line = 1;
            for (int i = 0; i < index; i++) if (s[i] == '\n') line++;
            return line;
        }

        /// <summary>The table has the key; a plural key is also there when its <c>#other</c> variant is.</summary>
        public static bool Has(LocTable table, KeyUse use) =>
            table.TryGet(use.Key, out _) || (use.Plural && table.TryGet(use.Key + "#other", out _));

        /// <summary>Keys in <paramref name="other"/> that English lacks. A plural variant (<c>k#few</c>) is fine when English has <c>k</c> or <c>k#other</c>.</summary>
        public static List<string> KeysEnglishLacks(LocTable en, LocTable other)
        {
            var bad = new List<string>();
            foreach (var key in other.Keys)
            {
                if (en.TryGet(key, out _)) continue;
                int hash = key.IndexOf('#');
                if (hash > 0)
                {
                    string baseKey = key.Substring(0, hash);
                    if (en.TryGet(baseKey, out _) || en.TryGet(baseKey + "#other", out _)) continue;
                }
                bad.Add(key);
            }
            return bad;
        }

        /// <summary>Keys whose <c>{name}</c> set differs from English's (a dropped or misspelt placeholder). A plural variant English lacks is compared with English's <c>#other</c>.</summary>
        public static List<string> PlaceholderMismatches(LocTable en, LocTable other)
        {
            var bad = new List<string>();
            foreach (var key in other.Keys)
            {
                string enText;
                if (!en.TryGet(key, out enText))
                {
                    int hash = key.IndexOf('#');
                    if (hash <= 0 || !en.TryGet(key.Substring(0, hash) + "#other", out enText)) continue; // not in English: KeysEnglishLacks reports it
                }
                other.TryGet(key, out var text);
                var want = Names(enText);
                var have = Names(text);
                if (!want.SetEquals(have))
                    bad.Add(key + ": English {" + string.Join(",", want.OrderBy(n => n)) + "}, this table {" + string.Join(",", have.OrderBy(n => n)) + "}");
            }
            return bad;
        }

        static HashSet<string> Names(string text)
        {
            var set = new HashSet<string>();
            foreach (Match m in Placeholder.Matches(text)) set.Add(m.Groups[1].Value);
            return set;
        }

        /// <summary>Keys of <paramref name="table"/> that carry no translator note.</summary>
        public static List<string> KeysWithoutContext(LocTable table) =>
            table.Keys.Where(k => string.IsNullOrWhiteSpace(table.ContextOf(k))).ToList();

        /// <summary>Every language CSV in <paramref name="folder"/> except English and the pseudo-language, parsed.</summary>
        public static List<KeyValuePair<string, LocTable>> OtherTables(string folder) => OtherTables(folder, out _);

        /// <summary>As above; <paramref name="problems"/> lists every parse problem of every table as "code: problem".</summary>
        public static List<KeyValuePair<string, LocTable>> OtherTables(string folder, out List<string> problems)
        {
            problems = new List<string>();
            var list = new List<KeyValuePair<string, LocTable>>();
            if (!Directory.Exists(folder)) return list;
            foreach (var path in Directory.GetFiles(folder, "*.csv").OrderBy(p => p))
            {
                string code = Path.GetFileNameWithoutExtension(path);
                if (code == Languages.English || code == Languages.Pseudo) continue;
                list.Add(new KeyValuePair<string, LocTable>(code, LocTable.Parse(File.ReadAllText(path), out var found)));
                foreach (var f in found) problems.Add(code + ": " + f);
            }
            return list;
        }
    }

    public class LocKeyTests
    {
        static string TablesDir => Application.dataPath + "/StreamingAssets/Localization";

        static LocTable Table(params string[] rows)
        {
            var t = LocTable.Parse("key,text,context\n" + string.Join("\n", rows) + "\n", out var problems);
            Assert.IsEmpty(problems, "fixture table");
            return t;
        }

        static LocTable English(out List<string> problems) =>
            LocTable.Parse(File.ReadAllText(TablesDir + "/en.csv"), out problems);

        [SetUp] public void SetUp() => Loc.ResetForTests();
        [TearDown] public void TearDown() => Loc.ResetForTests();

        // ---- the real tables ----

        [Test] public void EnglishTable_ParsesClean()
        {
            var en = English(out var problems);
            Assert.IsEmpty(problems, "en.csv problems:\n  " + string.Join("\n  ", problems));
            Assert.Greater(en.Count, 0);
            var noContext = LocTableChecks.KeysWithoutContext(en);
            Assert.IsEmpty(noContext, "en.csv keys with no context (translators need one):\n  " + string.Join("\n  ", noContext));
            // Loc with no Init reads the same shipped file itself (editor tools and edit-mode tests never run LocBoot).
            Loc.ResetForTests();
            Assert.AreEqual(",", Loc.Get("num.group"));
            Assert.AreEqual("en", Loc.Language);
        }

        [Test] public void PseudoTable_IsCurrent()
        {
            string path = TablesDir + "/qps.csv";
            Assert.IsTrue(File.Exists(path), "qps.csv is missing: run Graveyard Shift > Localization > Build Pseudo Language");
            string expected = PseudoLoc.MakeTable(English(out _)).Replace("\r\n", "\n");
            string actual = File.ReadAllText(path).Replace("\r\n", "\n");
            Assert.AreEqual(expected, actual, "qps.csv is out of date with en.csv: run Graveyard Shift > Localization > Build Pseudo Language (batch: -executeMethod GraveyardShift.EditorTools.LocalizationTools.BuildPseudo -quit) and commit it");
        }

        [Test] public void EveryKeyUsedInCode_IsInEnglish()
        {
            var en = English(out _);
            var missing = new List<string>();
            foreach (var path in Directory.GetFiles(HardcodedTextTests.ScriptsDir, "*.cs", SearchOption.AllDirectories))
            {
                string code = LocSourceScan.StripComments(File.ReadAllText(path));
                foreach (var use in LocTableChecks.KeysUsed(code))
                    if (!LocTableChecks.Has(en, use))
                        missing.Add(path.Substring(HardcodedTextTests.ScriptsDir.Length + 1).Replace('\\', '/') + ":" + use.Line + " " + use.Key);
            }
            Assert.IsEmpty(missing, "Keys used in code but not in en.csv:\n  " + string.Join("\n  ", missing));
        }

        [Test] public void OtherTables_HaveNoParseProblems()
        {
            LocTableChecks.OtherTables(TablesDir, out var problems);
            Assert.IsEmpty(problems, "a translation CSV that does not parse cleanly:\n  " + string.Join("\n  ", problems));
        }

        [Test] public void OtherTables_ReportsAParseProblem_ForABrokenCsv()
        {
            string dir = Path.Combine(Path.GetTempPath(), "gs_loc_broken_" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                File.WriteAllText(Path.Combine(dir, "ru.csv"), "key,text,context\nonly.one.column\na,\"unterminated,\n");
                LocTableChecks.OtherTables(dir, out var problems);
                Assert.IsNotEmpty(problems, "the check must be able to fail");
                StringAssert.StartsWith("ru: ", problems[0]);
            }
            finally { Directory.Delete(dir, true); }
        }

        [Test] public void OtherTables_HaveNoKeysEnglishLacks()
        {
            var en = English(out _);
            foreach (var kv in LocTableChecks.OtherTables(TablesDir))
            {
                var bad = LocTableChecks.KeysEnglishLacks(en, kv.Value);
                Assert.IsEmpty(bad, kv.Key + ".csv has keys English lacks:\n  " + string.Join("\n  ", bad));
            }
        }

        [Test] public void OtherTables_HaveTheSamePlaceholdersAsEnglish()
        {
            var en = English(out _);
            foreach (var kv in LocTableChecks.OtherTables(TablesDir))
            {
                var bad = LocTableChecks.PlaceholderMismatches(en, kv.Value);
                Assert.IsEmpty(bad, kv.Key + ".csv changes placeholders:\n  " + string.Join("\n  ", bad));
            }
        }

        // ---- each check can fail: these feed it bad input ----

        [Test] public void KeyScan_FindsEveryCallShape_AndSkipsComments()
        {
            string src = LocSourceScan.StripComments(
                "var a = Loc.Get(\"menu.a\");\n"
              + "// Loc.Get(\"commented.out\")\n"
              + "/// <see cref=\"x\"/> Loc.Has(\"doc.comment\")\n"
              + "var b = Loc.Format(\"menu.b\", (\"n\", 1)); var c = Loc.Plural(\"menu.c\", 3);\n"
              + "var d = Loc.Has( \"menu.d\" ); label.text = L.Key(\"menu.e\");\n"
              + "var f = GameLoc.Get(\"not.ours\");");
            var keys = LocTableChecks.KeysUsed(src).Select(u => u.Key).ToList();
            CollectionAssert.AreEquivalent(new[] { "menu.a", "menu.b", "menu.c", "menu.d", "menu.e" }, keys);
            Assert.AreEqual(4, LocTableChecks.KeysUsed(src).First(u => u.Key == "menu.c").Line);
        }

        [Test] public void KeyCheck_FlagsAKeyEnglishLacks_AndAcceptsPluralOther()
        {
            var en = Table("a,Hello,note", "k#other,{count} things,note");
            Assert.IsTrue(LocTableChecks.Has(en, new LocTableChecks.KeyUse { Key = "a" }));
            Assert.IsFalse(LocTableChecks.Has(en, new LocTableChecks.KeyUse { Key = "typo.key" }));
            Assert.IsTrue(LocTableChecks.Has(en, new LocTableChecks.KeyUse { Key = "k", Plural = true }));
            Assert.IsFalse(LocTableChecks.Has(en, new LocTableChecks.KeyUse { Key = "k", Plural = false }), "a non-plural call needs the exact key");
        }

        [Test] public void OtherTableCheck_FlagsKeysEnglishLacks()
        {
            var en = Table("a,Hello,note", "k#one,{count} thing,note", "k#other,{count} things,note");
            var ru = Table("a,Privet,", "zz.extra,Lishnee,", "k#few,{count} veshchi,", "orphan#few,{count} x,");
            var bad = LocTableChecks.KeysEnglishLacks(en, ru);
            CollectionAssert.AreEquivalent(new[] { "zz.extra", "orphan#few" }, bad);
        }

        [Test] public void PlaceholderCheck_FlagsARenamedDroppedOrAddedPlaceholder()
        {
            var en = Table("night,Night {number} of {total},note", "plain,Hello,note", "k#other,{count} things,note");
            var renamed = Table("night,Nacht {nigth} von {total},");
            var dropped = Table("night,Nacht {number},");
            var added = Table("plain,Hallo {name},");
            var pluralDropped = Table("k#few,Dinge,");
            Assert.AreEqual(1, LocTableChecks.PlaceholderMismatches(en, renamed).Count);
            StringAssert.Contains("nigth", LocTableChecks.PlaceholderMismatches(en, renamed)[0]);
            Assert.AreEqual(1, LocTableChecks.PlaceholderMismatches(en, dropped).Count);
            Assert.AreEqual(1, LocTableChecks.PlaceholderMismatches(en, added).Count);
            Assert.AreEqual(1, LocTableChecks.PlaceholderMismatches(en, pluralDropped).Count);
        }

        [Test] public void PlaceholderCheck_AllowsAnyOrder_AndPluralVariants()
        {
            var en = Table("night,Night {number} of {total},note", "k#other,{count} things,note");
            var de = Table("night,\"{total} Naechte, Nacht {number}\",","k#few,{count} Dinge,");
            Assert.IsEmpty(LocTableChecks.PlaceholderMismatches(en, de));
        }

        [Test] public void ContextCheck_FlagsARowWithNoNote()
        {
            var t = Table("a,Hello,a note", "b,World,", "c,Again,   ");
            CollectionAssert.AreEquivalent(new[] { "b", "c" }, LocTableChecks.KeysWithoutContext(t));
        }

        [Test] public void OtherTables_AreFoundInTheFolder_WithoutEnglishOrPseudo()
        {
            string dir = Path.Combine(Path.GetTempPath(), "loc_keytests_" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                File.WriteAllText(Path.Combine(dir, "en.csv"), "key,text,context\na,Hello,note\n");
                File.WriteAllText(Path.Combine(dir, "qps.csv"), "key,text,context\na,[Hello],note\n");
                File.WriteAllText(Path.Combine(dir, "zz.csv"), "key,text,context\na,Hallo {oops},\nextra,Nur hier,\n");
                var others = LocTableChecks.OtherTables(dir);
                Assert.AreEqual(1, others.Count);
                Assert.AreEqual("zz", others[0].Key);
                var en = LocTable.Parse(File.ReadAllText(Path.Combine(dir, "en.csv")), out _);
                CollectionAssert.AreEqual(new[] { "extra" }, LocTableChecks.KeysEnglishLacks(en, others[0].Value));
                Assert.AreEqual(1, LocTableChecks.PlaceholderMismatches(en, others[0].Value).Count);
            }
            finally { Directory.Delete(dir, true); }
        }

        [Test] public void OtherTables_MissingFolder_IsEmpty() =>
            Assert.IsEmpty(LocTableChecks.OtherTables(Path.Combine(Path.GetTempPath(), "loc_no_such_folder_" + System.Guid.NewGuid().ToString("N"))));
    }
}
