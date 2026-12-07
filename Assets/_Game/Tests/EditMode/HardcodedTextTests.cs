using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// Reads C# source the way the localization tests need it: one pass that blanks comments (keeping line breaks and
    /// string contents) and lists every string literal with its line. Regular, verbatim (<c>@""</c>) and interpolated
    /// (<c>$""</c>) strings count; an interpolated string comes back as one literal with each hole replaced by <c>x</c>,
    /// and literals inside a hole are listed on their own. A <c>//</c> inside a string is not a comment.
    /// </summary>
    internal static class LocSourceScan
    {
        public struct Literal
        {
            public int Line;
            public string Text;
            public string LineText;
        }

        static readonly string[] ExcludedLineMarkers =
            { "Debug.Log", "[Tooltip(", "AddToClassList(", "Q<", "Q(", "#if" };

        // `name = "Foo"` assigns an element name, which a player never sees; only that literal is exempt, not its line.
        static readonly Regex NameAssign = new Regex(@"\bname\s*=\s*""((?:[^""\\]|\\.)*)""");
        static readonly Regex LocOk = new Regex(@"//\s*loc-ok");
        static readonly Regex Sentence = new Regex(@"^[A-Z][a-z']+( [A-Za-z'.,!?—-]+)+$");
        static readonly Regex LowerWord = new Regex(@"\b[a-z]{2,}\b");

        /// <summary>The source with every comment removed; strings, line breaks and everything else are kept.</summary>
        public static string StripComments(string source) => Run(source, new List<Literal>());

        public static List<Literal> Literals(string source)
        {
            var list = new List<Literal>();
            Run(source, list);
            return list;
        }

        /// <summary>True for a line the literal scan skips: logging, UI Toolkit names and queries, a #if, a tooltip, or a trailing <c>// loc-ok</c>.</summary>
        public static bool LineExcluded(string lineText)
        {
            for (int i = 0; i < ExcludedLineMarkers.Length; i++)
                if (lineText.Contains(ExcludedLineMarkers[i])) return true;
            return LocOk.IsMatch(lineText);
        }

        public static bool IsNameLiteral(Literal lit)
        {
            foreach (Match m in NameAssign.Matches(lit.LineText))
                if (m.Groups[1].Value == lit.Text) return true;
            return false;
        }

        /// <summary>A sentence-shaped literal (capital, then words) or one with a space and a lowercase word.</summary>
        public static bool LooksEnglish(string literal) =>
            Sentence.IsMatch(literal) || (literal.IndexOf(' ') >= 0 && LowerWord.IsMatch(literal));

        /// <summary>"line:literal" for every English-looking literal on a line that is not excluded.</summary>
        public static List<string> EnglishLiterals(string source)
        {
            var found = new List<string>();
            foreach (var lit in Literals(source))
            {
                if (lit.Text.Length == 0 || LineExcluded(lit.LineText) || IsNameLiteral(lit)) continue;
                if (LooksEnglish(lit.Text)) found.Add(lit.Line + ":\"" + lit.Text + "\"");
            }
            return found;
        }

        static string Run(string source, List<Literal> literals)
        {
            var code = new StringBuilder(source.Length);
            int i = 0, line = 1;
            ScanCode(source, ref i, ref line, code, literals, source.Split('\n'), false);
            return code.ToString();
        }

        static void ScanCode(string s, ref int i, ref int line, StringBuilder code, List<Literal> lits, string[] lines, bool hole)
        {
            int depth = 0;
            while (i < s.Length)
            {
                char c = s[i];
                if (c == '\n') { line++; code.Append(c); i++; continue; }
                if (c == '/' && i + 1 < s.Length && s[i + 1] == '/')
                {
                    while (i < s.Length && s[i] != '\n') i++;
                    continue;
                }
                if (c == '/' && i + 1 < s.Length && s[i + 1] == '*')
                {
                    i += 2;
                    while (i < s.Length && !(s[i] == '*' && i + 1 < s.Length && s[i + 1] == '/'))
                    {
                        if (s[i] == '\n') { line++; code.Append('\n'); }
                        i++;
                    }
                    i = System.Math.Min(i + 2, s.Length);
                    continue;
                }
                if (c == '\'')
                {
                    code.Append(c); i++;
                    while (i < s.Length && s[i] != '\'' && s[i] != '\n')
                    {
                        if (s[i] == '\\' && i + 1 < s.Length) { code.Append(s[i]); i++; }
                        code.Append(s[i]); i++;
                    }
                    if (i < s.Length && s[i] == '\'') { code.Append('\''); i++; }
                    continue;
                }
                if (c == '"' || c == '$' || c == '@')
                {
                    int j = i;
                    bool interp = false, verbatim = false;
                    while (j < s.Length && (s[j] == '$' || s[j] == '@'))
                    {
                        if (s[j] == '$') interp = true; else verbatim = true;
                        j++;
                    }
                    if (j < s.Length && s[j] == '"')
                    {
                        ReadString(s, ref i, j, interp, verbatim, ref line, code, lits, lines);
                        continue;
                    }
                    code.Append(c); i++;
                    continue;
                }
                if (hole)
                {
                    if (c == '{') depth++;
                    else if (c == '}')
                    {
                        if (depth == 0) { code.Append('}'); i++; return; }
                        depth--;
                    }
                }
                code.Append(c); i++;
            }
        }

        static void ReadString(string s, ref int i, int quote, bool interp, bool verbatim, ref int line,
            StringBuilder code, List<Literal> lits, string[] lines)
        {
            int startLine = line;
            code.Append(s, i, quote - i + 1);
            i = quote + 1;
            var lit = new StringBuilder();
            while (i < s.Length)
            {
                char ch = s[i];
                if (verbatim)
                {
                    if (ch == '"')
                    {
                        if (i + 1 < s.Length && s[i + 1] == '"') { lit.Append('"'); code.Append("\"\""); i += 2; continue; }
                        break;
                    }
                }
                else
                {
                    if (ch == '\\' && i + 1 < s.Length)
                    {
                        lit.Append(ch).Append(s[i + 1]);
                        code.Append(ch).Append(s[i + 1]);
                        i += 2;
                        continue;
                    }
                    if (ch == '"' || ch == '\n') break; // closing quote, or an unterminated string: stop either way
                }
                if (interp && ch == '{')
                {
                    if (i + 1 < s.Length && s[i + 1] == '{') { lit.Append('{'); code.Append("{{"); i += 2; continue; }
                    lit.Append('x');
                    code.Append('{');
                    i++;
                    ScanCode(s, ref i, ref line, code, lits, lines, true);
                    continue;
                }
                if (interp && ch == '}' && i + 1 < s.Length && s[i + 1] == '}') { lit.Append('}'); code.Append("}}"); i += 2; continue; }
                if (ch == '\n') line++;
                lit.Append(ch); code.Append(ch); i++;
            }
            if (i < s.Length && s[i] == '"') { code.Append('"'); i++; }
            lits.Add(new Literal { Line = startLine, Text = lit.ToString(), LineText = lines[startLine - 1] });
        }
    }

    /// <summary>
    /// Player-facing text lives in <c>StreamingAssets/Localization/en.csv</c> under a key. Every script in
    /// <see cref="Converted"/> has been moved over and must hold no English literal; a new screen is added to the list
    /// when it is converted.
    /// </summary>
    public class HardcodedTextTests
    {
        /// <summary>Script paths under <c>Assets/_Game/Scripts</c> that must hold no English string literals. Each task that converts a screen appends its files.</summary>
        public static readonly string[] Converted =
        {
            "Core/Localization/CsvWriter.cs",
            "Core/Localization/ILocSource.cs",
            "Core/Localization/LanguagePick.cs",
            "Core/Localization/Languages.cs",
            "Core/Localization/Loc.cs",
            "Core/Localization/LocTable.cs",
            "Core/Localization/PluralRules.cs",
            "Core/Localization/PseudoLoc.cs",
            "Gameplay/Localization/LocBoot.cs",
            "Gameplay/Localization/StreamingLocSource.cs",
            "UI/OptionsView.cs",
            "UI/LocBinder.cs",
            "UI/TitleScreen.cs",
            "UI/PauseMenu.cs",
            "UI/ConfirmDialog.cs",
            "UI/FeedbackView.cs",
            "UI/OvertimePrompt.cs",
            "Intro/IntroSkip.cs",
            "Core/Powers/FirstUsePrompts.cs",
        };

        internal static string ScriptsDir => Application.dataPath + "/_Game/Scripts";

        [Test]
        public void ConvertedFiles_HaveNoEnglishLiterals()
        {
            var failures = new List<string>();
            foreach (var rel in Converted)
            {
                string path = ScriptsDir + "/" + rel;
                if (!File.Exists(path)) { failures.Add(rel + ": file not found"); continue; }
                foreach (var hit in LocSourceScan.EnglishLiterals(File.ReadAllText(path)))
                    failures.Add(rel + ":" + hit);
            }
            Assert.IsEmpty(failures,
                "English literals in converted files (move the text to en.csv under a key, or end the line with // loc-ok if a player never sees it):\n  "
                + string.Join("\n  ", failures));
        }

        // ---- the scan can fail: each of these feeds it bad input ----

        [Test] public void Scan_FlagsASentenceLiteral()
        {
            var hits = LocSourceScan.EnglishLiterals("class A { void F() { Show(\"Dig up the grave\"); } }");
            Assert.AreEqual(1, hits.Count);
            StringAssert.Contains("Dig up the grave", hits[0]);
        }

        [Test] public void Scan_FlagsSentenceShapes()
        {
            Assert.IsTrue(LocSourceScan.LooksEnglish("Continue now"));
            Assert.IsTrue(LocSourceScan.LooksEnglish("Don't stop!"));
            Assert.IsTrue(LocSourceScan.LooksEnglish("Night over — well done"));
            Assert.IsTrue(LocSourceScan.LooksEnglish("press E to dig"));
        }

        [Test] public void Scan_IgnoresIdentifiersAndCodes()
        {
            foreach (var s in new[] { "key,text,context", "num.group", ".", "en", "{0} / {1}", "pt-BR", "Deutsch", "x y" })
                Assert.IsFalse(LocSourceScan.LooksEnglish(s), s);
        }

        [Test] public void Scan_HonoursTheLineExclusions()
        {
            string[] lines =
            {
                "Debug.Log(\"Something went wrong here\");",
                "[Tooltip(\"How fast the thing goes\")]",
                "el.AddToClassList(\"big red button\");",
                "var b = root.Q<Button>(\"close the window\");",
                "var b = root.Q(\"close the window\");",
                "#if UNITY_EDITOR && \"some long define text\"",
                "problems.Add(\"line 1: bad row here\"); // loc-ok",
                "problems.Add(\"line 1: bad row here\");//loc-ok dev text",
            };
            foreach (var l in lines)
                Assert.IsEmpty(LocSourceScan.EnglishLiterals(l), l);
            Assert.AreEqual(1, LocSourceScan.EnglishLiterals("problems.Add(\"line 1: bad row here\");").Count, "no marker, no exclusion");
        }

        [Test] public void Scan_ExemptsOnlyTheLiteralAssignedToName()
        {
            Assert.IsEmpty(LocSourceScan.EnglishLiterals("root.name = \"Pause menu root\";"));
            var hits = LocSourceScan.EnglishLiterals("var b = new Button(OnClick) { text = \"New Shift\", name = \"X\" };");
            Assert.AreEqual(1, hits.Count, "the text literal on a line with name = is still flagged");
            StringAssert.Contains("New Shift", hits[0]);
            Assert.IsEmpty(LocSourceScan.EnglishLiterals("new Button { name = \"Pause menu root\" };"));
        }

        [Test] public void Scan_IgnoresComments()
        {
            string src = "/// <summary>Shows \"Hello there friend\" on screen.</summary>\n"
                       + "// Show(\"Another line of text\");\n"
                       + "/* Show(\"Block comment text\"); */\n"
                       + "int x = 1;";
            Assert.IsEmpty(LocSourceScan.EnglishLiterals(src));
        }

        [Test] public void Scan_SlashSlashInsideAStringIsNotAComment()
        {
            // If the scan took the // in the URL as a comment it would never see the second literal on the line.
            var hits = LocSourceScan.EnglishLiterals("var u = \"http://a.b/c\"; Show(\"Open the door\");");
            Assert.AreEqual(1, hits.Count);
            StringAssert.Contains("Open the door", hits[0]);
        }

        [Test] public void Scan_ReadsVerbatimInterpolatedAndEscapedStrings()
        {
            Assert.AreEqual(1, LocSourceScan.EnglishLiterals("Show(@\"Open \"\"the\"\" door\");").Count);
            Assert.AreEqual(1, LocSourceScan.EnglishLiterals("Show($\"You have {n} coffins\");").Count);
            Assert.AreEqual(1, LocSourceScan.EnglishLiterals("Show($@\"Dig {n} graves\");").Count);
            Assert.AreEqual(1, LocSourceScan.EnglishLiterals("Show(\"Say \\\"hello there\\\" now\");").Count);
            Assert.AreEqual(0, LocSourceScan.EnglishLiterals("Show($\"{a}/{b}\"); var c = '\"'; var d = '\\'';").Count);
            // A literal inside an interpolation hole is its own literal.
            var inHole = LocSourceScan.EnglishLiterals("Show($\"{(ok ? \"All good here\" : \"x\")}\");");
            Assert.AreEqual(1, inHole.Count);
            StringAssert.Contains("All good here", inHole[0]);
        }

        [Test] public void Scan_ReportsTheRightLine()
        {
            var hits = LocSourceScan.EnglishLiterals("a;\nb;\nShow(\"Third line text\");\n");
            Assert.AreEqual(1, hits.Count);
            StringAssert.StartsWith("3:", hits[0]);
        }

        [Test] public void Converted_ListsRealFilesOnly()
        {
            foreach (var rel in Converted)
                Assert.IsTrue(File.Exists(ScriptsDir + "/" + rel), rel);
        }
    }
}
