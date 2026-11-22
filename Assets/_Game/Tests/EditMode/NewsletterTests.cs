using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Rng;
using GraveyardShift.Gameplay;
using NUnit.Framework;

namespace GraveyardShift.Tests
{
    public class NewsletterTests
    {
        static NewsletterContext Context(int night, int deposited = 6, int lost = 0, int minions = 0, int minionsBefore = 0, int trees = 0) => new()
        {
            Report = new NightReport(night, new ResourceSet(7, 2, 3), graves: 5, deposited: deposited, lost: lost),
            Minions = minions,
            MinionsLastNight = minionsBefore,
            TreesFelled = trees,
            Holding = new ResourceSet(12, 4, 6),
        };

        static string Section(NewsletterIssue issue, string heading)
        {
            foreach (var s in issue.Sections) if (s.Heading == heading) return s.Body;
            return null;
        }

        [Test]
        public void Summary_CarriesTheShiftNumbers()
        {
            var issue = NewsletterWriter.Write(Context(3, lost: 2), new RngStream(1));
            StringAssert.Contains("Shift #3", issue.Edition);
            var summary = Section(issue, "Shift Summary");
            StringAssert.Contains("Graves opened: 5", summary);
            StringAssert.Contains("Items delivered to the portal: 6", summary);
            StringAssert.Contains("+7 Power", summary);
            StringAssert.Contains("Dropped on the stairs: 2", summary);
        }

        [Test]
        public void WhatHappenedTonight_GetsTheNecromancersAttention()
        {
            StringAssert.Contains("onboarding", Section(NewsletterWriter.Write(Context(1), new RngStream(1)), "A Word From The Necromancer"));
            StringAssert.Contains("newest team member", Section(NewsletterWriter.Write(Context(2, minions: 1), new RngStream(1)), "A Word From The Necromancer"));
            StringAssert.Contains("delivered nothing", Section(NewsletterWriter.Write(Context(4, deposited: 0), new RngStream(1)), "A Word From The Necromancer"));
            StringAssert.Contains("stairs", Section(NewsletterWriter.Write(Context(4, lost: 3), new RngStream(1)), "A Word From The Necromancer"));
            StringAssert.Contains("trees", Section(NewsletterWriter.Write(Context(4, trees: 2), new RngStream(1)), "A Word From The Necromancer"));
        }

        /// <summary>Post-playtest fix (2026-11-21): loot left in the yard has its own line, valued; nothing left, no line.</summary>
        [Test]
        public void Summary_SaysWhatWasLeftInTheYard()
        {
            var c = Context(3, lost: 1);
            c.Report = new NightReport(3, new ResourceSet(7, 2, 3), 5, 6, 1, 4, new ResourceSet(11, 0, 4));
            var summary = Section(NewsletterWriter.Write(c, new RngStream(1)), "Shift Summary");
            StringAssert.Contains("Dropped on the stairs: 1", summary);
            StringAssert.Contains("Left in the yard at dawn: 4\n", summary);
            StringAssert.Contains("Worth about: 11 Power, 4 Wood\n", summary);
            StringAssert.DoesNotContain("Left in the yard", Section(NewsletterWriter.Write(Context(3), new RngStream(1)), "Shift Summary"));
            // Two dropped is not "3+ on the stairs", whatever the minions left lying.
            var two = Context(4, lost: 2);
            two.Report = new NightReport(4, new ResourceSet(7, 2, 3), 5, 6, 2, 9, new ResourceSet(30, 0, 0));
            StringAssert.DoesNotContain("down the stairs", Section(NewsletterWriter.Write(two, new RngStream(1)), "A Word From The Necromancer"));
        }

        // ───────────── The company name and the player's name (intro/onboarding Task 11) ─────────────

        const string NameA = "Quillfeather", NameB = "Bartholomew";

        static NewsletterContext Named(string name, int night = 3, int minions = 0)
        {
            var c = Context(night, minions: minions, minionsBefore: minions);
            c.PlayerName = name;
            return c;
        }

        static bool OldCompanyName(string text)
        {
            const string old = "Necromancer Industries";
            for (int i = text.IndexOf(old, System.StringComparison.Ordinal); i >= 0; i = text.IndexOf(old, i + 1, System.StringComparison.Ordinal))
                if (i < "Afterlife ".Length || string.CompareOrdinal(text, i - "Afterlife ".Length, "Afterlife ", 0, "Afterlife ".Length) != 0) return true;
            return false;
        }

        [Test]
        public void NoCopySaysTheOldCompanyName()
        {
            int pools = 0;
            foreach (var f in typeof(NewsletterWriter).GetFields(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public))
                if (f.GetValue(null) is string[] pool)
                {
                    pools++;
                    foreach (var line in pool) Assert.IsFalse(OldCompanyName(line), $"{f.Name}: \"{line}\"");
                }
            Assert.GreaterOrEqual(pools, 5, "the pools were found");
            for (ulong seed = 1; seed <= 40; seed++)
            {
                var issue = NewsletterWriter.Write(Named(NameA), new RngStream(seed));
                Assert.IsFalse(OldCompanyName(issue.Masthead), issue.Masthead);
                Assert.IsFalse(OldCompanyName(issue.Edition), issue.Edition);
                StringAssert.Contains("Afterlife Necromancer Industries", issue.Edition);
                foreach (var sec in issue.Sections) Assert.IsFalse(OldCompanyName(sec.Body), sec.Body);
            }
            bool trial = false;
            for (ulong seed = 1; seed <= 80 && !trial; seed++)
                trial = Section(NewsletterWriter.Write(Named(NameA), new RngStream(seed)), "Your Free Trial").Contains("Afterlife Necromancer Industries");
            Assert.IsTrue(trial, "the Free Trial line that names the company says it in full");
        }

        [Test]
        public void EmployeeOfTheNight_SometimesNamesThePlayer()
        {
            int named = 0;
            for (ulong seed = 1; seed <= 50; seed++)
            {
                var a = NewsletterWriter.Write(Named(NameA), new RngStream(seed));
                var b = NewsletterWriter.Write(Named(NameB), new RngStream(seed));
                Assert.AreEqual(a.Sections.Count, b.Sections.Count, $"seed {seed}: the name does not change which sections print");
                Assert.AreEqual(a.TipIndex, b.TipIndex);
                for (int i = 0; i < a.Sections.Count; i++)
                {
                    // Same pick, only the name differs.
                    Assert.AreEqual(a.Sections[i].Body.Replace(NameA, "{n}"), b.Sections[i].Body.Replace(NameB, "{n}"), $"seed {seed} section {a.Sections[i].Heading}");
                    StringAssert.DoesNotContain("{name}", a.Sections[i].Body);
                }
                if (Section(a, "Employee Of The Night").Contains(NameA)) named++;
            }
            Assert.Greater(named, 0, "some issue names the player");
            Assert.Less(named, 50, "but not every issue");
        }

        [Test]
        public void HrCorner_FormsSayRE_Name()
        {
            int forms = 0;
            for (ulong seed = 1; seed <= 150; seed++)
            {
                var body = Section(NewsletterWriter.Write(Named(NameA), new RngStream(seed)), "HR Corner");
                if (body == null) continue;
                StringAssert.DoesNotContain("{name}", body);
                if (body.StartsWith("RE: " + NameA)) forms++;
            }
            Assert.Greater(forms, 0, "an HR Corner form is headed RE: and the name");
        }

        [Test]
        public void TheDefaultName_FillsInWhenTheContextHasNone()
        {
            for (ulong seed = 1; seed <= 150; seed++)
                foreach (var sec in NewsletterWriter.Write(Context(3), new RngStream(seed)).Sections)
                    StringAssert.DoesNotContain("{name}", sec.Body);
        }

        // ───────────── Tip of the Night (post-playtest pass, 2026-11-21, spec Part C) ─────────────

        static NewsletterContext TipContext(int night, ulong seed, bool full, TipFeature fresh = TipFeature.None, int last = -1)
        {
            var c = Context(night);
            c.TipSeed = seed;
            c.Tips = new TipState { FullGame = full, Fresh = fresh, LastTip = last };
            return c;
        }

        static NewsletterTip TipOf(NewsletterIssue issue) => NewsletterTips.All[issue.TipIndex];

        const TipFeature AllFresh = TipFeature.Grasp | TipFeature.Districts | TipFeature.Smelter | TipFeature.DiggingTool |
                                    TipFeature.Axe | TipFeature.Pick | TipFeature.OvertimePay | TipFeature.Ledger;

        [Test]
        public void EveryPaperCarriesATip()
        {
            for (int night = 1; night <= 12; night++)
                foreach (bool full in new[] { false, true })
                {
                    var issue = NewsletterWriter.Write(TipContext(night, 7, full), new RngStream(3));
                    var body = Section(issue, "Tip Of The Night");
                    Assert.IsFalse(string.IsNullOrWhiteSpace(body), $"night {night} full={full}");
                    Assert.AreEqual(NewsletterTips.All[issue.TipIndex].Text, body);
                }
        }

        [Test]
        public void TheTip_IsDeterministicPerSeedAndNight_AndSeedsDiffer()
        {
            var a = NewsletterWriter.Write(TipContext(2, 99, true), new RngStream(1));
            var b = NewsletterWriter.Write(TipContext(2, 99, true), new RngStream(8)); // the paper's other rolls do not move it
            Assert.AreEqual(a.TipIndex, b.TipIndex);
            var seen = new System.Collections.Generic.HashSet<int>();
            for (ulong seed = 1; seed <= 60; seed++) seen.Add(NewsletterWriter.Write(TipContext(2, seed, true), new RngStream(1)).TipIndex);
            Assert.GreaterOrEqual(seen.Count, 5, "different seeds print different tips");
        }

        [Test]
        public void EarlyNights_DrawFromTheBasicsOnly_EvenWithFreshFeatures()
        {
            for (int night = 1; night <= 3; night++)
                for (ulong seed = 1; seed <= 80; seed++)
                {
                    var issue = NewsletterWriter.Write(TipContext(night, seed, true, AllFresh), new RngStream(1));
                    var tip = TipOf(issue);
                    Assert.IsTrue(tip.Basic, $"night {night} seed {seed}: '{tip.Text}' is not a basic");
                    Assert.AreEqual(TipFeature.None, tip.Feature);
                }
        }

        [Test]
        public void LaterNights_PreferTipsAboutWhatIsAvailableAndUnused()
        {
            for (int night = 4; night <= 9; night++)
                for (ulong seed = 1; seed <= 60; seed++)
                {
                    var tip = TipOf(NewsletterWriter.Write(TipContext(night, seed, true, TipFeature.Grasp | TipFeature.Smelter), new RngStream(1)));
                    Assert.IsTrue(tip.Feature == TipFeature.Grasp || tip.Feature == TipFeature.Smelter, $"night {night} seed {seed}: '{tip.Text}'");
                }
            // Both tools-and-districts tips come up for a player who has done neither.
            var hit = new System.Collections.Generic.HashSet<TipFeature>();
            for (ulong seed = 1; seed <= 80; seed++)
                hit.Add(TipOf(NewsletterWriter.Write(TipContext(6, seed, true, TipFeature.Districts | TipFeature.DiggingTool), new RngStream(1))).Feature);
            CollectionAssert.AreEquivalent(new[] { TipFeature.Districts, TipFeature.DiggingTool }, hit);
        }

        [Test]
        public void LaterNights_WithNothingFresh_FallBackToGeneralTips()
        {
            for (ulong seed = 1; seed <= 60; seed++)
            {
                var tip = TipOf(NewsletterWriter.Write(TipContext(7, seed, true), new RngStream(1)));
                Assert.AreEqual(TipFeature.None, tip.Feature, tip.Text);
            }
        }

        [Test]
        public void TheDemo_NeverMentionsTheSmelterTheLedgerOrOvertimePay()
        {
            // Even a (wrongly) fresh full-game feature never reaches a demo paper...
            for (int night = 1; night <= 12; night++)
                for (ulong seed = 1; seed <= 60; seed++)
                {
                    var tip = TipOf(NewsletterWriter.Write(TipContext(night, seed, false, AllFresh), new RngStream(1)));
                    Assert.IsFalse(tip.FullOnly, $"night {night} seed {seed}: '{tip.Text}'");
                }
            // ...and nothing a demo tip says names content past the demo's cap.
            foreach (var tip in NewsletterTips.All)
            {
                if (tip.FullOnly) continue;
                foreach (var word in new[] { "smelter", "smelt", "ingot", "ledger", "overtime pay", "iron shovel", "sharper", "steel", "iron pick", "iron axe", "bellows", "stoker", "banked" })
                    StringAssert.DoesNotContain(word, tip.Text.ToLowerInvariant(), $"a demo-visible tip names '{word}'");
            }
        }

        [Test]
        public void FullOnlyTips_AreTheSmelterOvertimePayAndTheLedger()
        {
            foreach (var f in new[] { TipFeature.Smelter, TipFeature.OvertimePay, TipFeature.Ledger })
            {
                bool found = false;
                foreach (var tip in NewsletterTips.All) if (tip.Feature == f) { found = true; Assert.IsTrue(tip.FullOnly, tip.Text); }
                Assert.IsTrue(found, $"a tip for {f}");
            }
        }

        [Test]
        public void ATipNeverRepeatsOnConsecutiveNights()
        {
            for (ulong seed = 1; seed <= 25; seed++)
                foreach (var fresh in new[] { TipFeature.None, TipFeature.Grasp, AllFresh })
                {
                    int last = -1;
                    for (int night = 1; night <= 30; night++)
                    {
                        var issue = NewsletterWriter.Write(TipContext(night, seed * 1000 + (ulong)night, true, fresh, last), new RngStream(1));
                        Assert.AreNotEqual(last, issue.TipIndex, $"seed {seed} night {night} repeated the tip");
                        last = issue.TipIndex;
                    }
                }
        }

        [Test]
        public void TheTipPool_IsBigEnough_ShortAndCoversTheTopics()
        {
            var all = NewsletterTips.All;
            Assert.GreaterOrEqual(all.Count, 20);
            var texts = new System.Collections.Generic.HashSet<string>();
            foreach (var tip in all)
            {
                Assert.IsTrue(texts.Add(tip.Text), "duplicate tip: " + tip.Text);
                Assert.LessOrEqual(tip.Text.Length, 220, "short enough to fit the paper: " + tip.Text);
                int sentences = 0;
                foreach (char ch in tip.Text) if (ch == '.' || ch == '!' || ch == '?') sentences++;
                Assert.LessOrEqual(sentences, 2 + 2, tip.Text); // a couple of quoted HUD lines may carry their own stops
            }
            string joined = string.Join("\n", System.Linq.Enumerable.Select(all, t => t.Text)).ToLowerInvariant();
            foreach (var topic in new[] { "portal", "overtime", "grace", "crypt", "district", "smelter", "grasp", "tool", "cross", "grave", "too full", "ledger", "overtime pay" })
                StringAssert.Contains(topic, joined, $"the pool covers '{topic}'");
            foreach (var tip in all) Assert.LessOrEqual(tip.Text.Length, NewsletterTips.Longest.Text.Length);
        }

        [Test]
        public void SameSeed_SamePaper()
        {
            var a = NewsletterWriter.Write(Context(5), new RngStream(42));
            var b = NewsletterWriter.Write(Context(5), new RngStream(42));
            Assert.AreEqual(a.Sections.Count, b.Sections.Count);
            for (int i = 0; i < a.Sections.Count; i++) Assert.AreEqual(a.Sections[i].Body, b.Sections[i].Body);
        }
    }
}
