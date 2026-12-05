using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Localization;
using GraveyardShift.Core.Orders;
using GraveyardShift.Core.Rng;
using GraveyardShift.Gameplay;
using NUnit.Framework;

namespace GraveyardShift.Tests
{
    public class NewsletterTests
    {
        // raised: minions raised tonight by type, in MinionTypes.Order order (hauler, digger, logger, miner, carpenter, intern).
        static NewsletterContext Context(int night, int deposited = 6, int lost = 0, int newHires = 0, bool firstHire = false, int trees = 0, int[] raised = null) => new()
        {
            Report = new NightReport(night, new ResourceSet(7, 2, 3), graves: 5, deposited: deposited, lost: lost, raisedByType: raised),
            NewHires = newHires,
            FirstHire = firstHire,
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
            // Power is the only currency (final fix wave, core loop): the pockets row names nothing else.
            StringAssert.Contains("In your pockets: 12 Power", summary);
            StringAssert.DoesNotContain("Metal", summary.Substring(summary.IndexOf("In your pockets", System.StringComparison.Ordinal)));
            StringAssert.DoesNotContain("Wood", summary.Substring(summary.IndexOf("In your pockets", System.StringComparison.Ordinal)));
        }

        [Test]
        public void WhatHappenedTonight_GetsTheNecromancersAttention()
        {
            StringAssert.Contains("onboarding", Section(NewsletterWriter.Write(Context(1), new RngStream(1)), "A Word From The Necromancer"));
            StringAssert.Contains("newest team member", Section(NewsletterWriter.Write(Context(2, newHires: 1, firstHire: true), new RngStream(1)), "A Word From The Necromancer"));
            StringAssert.Contains("delivered nothing", Section(NewsletterWriter.Write(Context(4, deposited: 0), new RngStream(1)), "A Word From The Necromancer"));
            StringAssert.Contains("stairs", Section(NewsletterWriter.Write(Context(4, lost: 3), new RngStream(1)), "A Word From The Necromancer"));
            StringAssert.Contains("trees", Section(NewsletterWriter.Write(Context(4, trees: 2), new RngStream(1)), "A Word From The Necromancer"));
        }

        /// <summary>
        /// Piece 2 (powers): the crew copy counts the minions raised tonight, by type (kept on the night's report), not a standing
        /// crew; the "new hire" message fires on the first report after a type's node is bought (once per type).
        /// </summary>
        [Test]
        public void CrewCopyCountsRaisedMinions_NewHireOnFirstOwnedType()
        {
            const string Necro = "A Word From The Necromancer", Employee = "Employee Of The Night";
            // The report remembers each type, in cycle order, even for a minion that sank away before dawn.
            var r = new NightReport(5, new ResourceSet(1, 0, 0), 2, 3, 0, raisedByType: new[] { 3, 2, 0, 0, 1, 0 });
            Assert.AreEqual(3, r.Raised(GraveyardShift.Gameplay.Minions.MinionRole.Hauler));
            Assert.AreEqual(2, r.Raised(GraveyardShift.Gameplay.Minions.MinionRole.Digger));
            Assert.AreEqual(1, r.Raised(GraveyardShift.Gameplay.Minions.MinionRole.Carpenter));
            Assert.AreEqual(0, r.Raised(GraveyardShift.Gameplay.Minions.MinionRole.Intern));
            Assert.AreEqual(6, r.RaisedTotal);
            Assert.AreEqual(0, new NightReport(5, default, 0, 0, 0).RaisedTotal, "nobody raised: no count");
            Assert.AreEqual("3 Zombie Haulers, 2 Skeleton Diggers and 1 Skeleton Carpenter", NewsletterWriter.CrewList(r));
            Assert.AreEqual("1 Zombie Hauler", NewsletterWriter.CrewList(new NightReport(5, default, 0, 0, 0, raisedByType: new[] { 1, 0, 0, 0, 0, 0 })));

            // Employee of the Night names the raised crew by type (some seed takes the crew line), and nothing when none rose.
            bool crewLine = false;
            for (ulong seed = 1; seed <= 40 && !crewLine; seed++)
            {
                var c = Context(5, raised: new[] { 3, 2, 0, 0, 1, 0 });
                crewLine = Section(NewsletterWriter.Write(c, new RngStream(seed)), Employee).Contains("3 Zombie Haulers, 2 Skeleton Diggers and 1 Skeleton Carpenter");
            }
            Assert.IsTrue(crewLine, "a raised crew is named, by type");
            for (ulong seed = 1; seed <= 40; seed++)
                StringAssert.DoesNotContain("raised crew", Section(NewsletterWriter.Write(Context(5), new RngStream(seed)), Employee));

            // The new hire: the first type ever, then a later one, then nothing (no type bought since the last report).
            StringAssert.Contains("newest team member", Section(NewsletterWriter.Write(Context(3, newHires: 1, firstHire: true), new RngStream(1)), Necro));
            StringAssert.Contains("skeleton crew grows", Section(NewsletterWriter.Write(Context(4, newHires: 2, firstHire: false), new RngStream(1)), Necro));
            var quiet = Section(NewsletterWriter.Write(Context(5, raised: new[] { 3, 0, 0, 0, 0, 0 }), new RngStream(1)), Necro);
            StringAssert.DoesNotContain("newest team member", quiet);
            StringAssert.DoesNotContain("skeleton crew grows", quiet);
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
            // Power only (final fix wave, core loop): the Wood part is never paid, so the row leaves it out.
            StringAssert.Contains("Worth about: 11 Power\n", summary);
            // Loot worth only Metal or Wood is worth no Power: no row at all.
            var noPower = Context(3, lost: 1);
            noPower.Report = new NightReport(3, new ResourceSet(7, 2, 3), 5, 6, 1, 4, new ResourceSet(0, 6, 2));
            var none = Section(NewsletterWriter.Write(noPower, new RngStream(1)), "Shift Summary");
            StringAssert.Contains("Left in the yard at dawn: 4\n", none);
            StringAssert.DoesNotContain("Worth about", none);
            StringAssert.DoesNotContain("Left in the yard", Section(NewsletterWriter.Write(Context(3), new RngStream(1)), "Shift Summary"));
            // Two dropped is not "3+ on the stairs", whatever the minions left lying.
            var two = Context(4, lost: 2);
            two.Report = new NightReport(4, new ResourceSet(7, 2, 3), 5, 6, 2, 9, new ResourceSet(30, 0, 0));
            StringAssert.DoesNotContain("down the stairs", Section(NewsletterWriter.Write(two, new RngStream(1)), "A Word From The Necromancer"));
        }

        // ───────────── The Coffin Contract (Task 8) ─────────────

        static NewsletterContext Bench(int night, int shipped, long contract, bool isNew = false)
        {
            var c = Context(night);
            c.Report = new NightReport(night, new ResourceSet(7, 2, 3), 5, 6, 0, coffinsShipped: shipped);
            c.BenchBuilt = true; c.BenchNew = isNew; c.Contract = contract; c.ContractTarget = 6969;
            return c;
        }

        [Test]
        public void Summary_ShowsTheContract()
        {
            var summary = Section(NewsletterWriter.Write(Bench(5, 12, 1234), new RngStream(1)), "Shift Summary");
            StringAssert.Contains("Coffins shipped tonight: 12\n", summary);
            StringAssert.Contains("Contract: 1,234 / 6,969\n", summary);
            // No bench, no contract rows.
            var none = Section(NewsletterWriter.Write(Context(5), new RngStream(1)), "Shift Summary");
            StringAssert.DoesNotContain("Coffins shipped", none);
            StringAssert.DoesNotContain("Contract:", none);
        }

        [Test]
        public void Summary_NamesTheCoffinsLeftInTheYard_OnlyWhenThereAre()
        {
            var c = Bench(5, 1234, 1234);
            c.Report = new NightReport(5, new ResourceSet(7, 2, 3), 5, 6, 0, left: 1, coffinsShipped: 1234, coffinsLeft: 1500);
            var summary = Section(NewsletterWriter.Write(c, new RngStream(1)), "Shift Summary");
            StringAssert.Contains("Coffins left in the yard: 1,500\n", summary);
            StringAssert.Contains("Coffins shipped tonight: 1,234\n", summary);
            StringAssert.DoesNotContain("Worth about", summary, "a crate is worth nothing");
            StringAssert.DoesNotContain("Coffins left", Section(NewsletterWriter.Write(Bench(5, 12, 1234), new RngStream(1)), "Shift Summary"));
        }

        [Test]
        public void TheNecromancer_AnnouncesTheBulkOrder_TheNightTheBenchComesOn()
        {
            var said = Section(NewsletterWriter.Write(Bench(6, 0, 0, isNew: true), new RngStream(1)), "A Word From The Necromancer");
            Assert.AreEqual(ContractCopy.BenchNightMessage, said);
            StringAssert.Contains("6,969 coffins", said);
            StringAssert.DoesNotContain("bulk order", Section(NewsletterWriter.Write(Bench(7, 3, 3), new RngStream(1)), "A Word From The Necromancer"));
        }

        [Test]
        public void Tips_ContractTipsAreFullGameOnly()
        {
            int found = 0;
            foreach (var tip in NewsletterTips.All)
                if (tip.Text == NewsletterTips.ContractTipBench || tip.Text == NewsletterTips.ContractTipCarpenters)
                {
                    found++;
                    Assert.IsTrue(tip.FullOnly, tip.Text);
                    Assert.IsFalse(tip.Basic, "not an early-night tip");
                }
            Assert.AreEqual(2, found);
            // A demo paper never prints them, whatever the state claims; the full game does (while the bench is new).
            var seen = new System.Collections.Generic.HashSet<string>();
            for (int night = 4; night <= 12; night++)
                for (ulong seed = 1; seed <= 80; seed++)
                {
                    Assert.AreNotEqual(NewsletterTips.ContractTipBench, TipOf(NewsletterWriter.Write(TipContext(night, seed, false, AllFresh | TipFeature.CoffinBench), new RngStream(1))).Text);
                    seen.Add(TipOf(NewsletterWriter.Write(TipContext(night, seed, true, TipFeature.CoffinBench), new RngStream(1))).Text);
                }
            CollectionAssert.AreEquivalent(new[] { NewsletterTips.ContractTipBench, NewsletterTips.ContractTipCarpenters }, seen);
            // Not before the bench exists: with nothing fresh, neither is a general tip.
            for (ulong seed = 1; seed <= 80; seed++)
            {
                var text = TipOf(NewsletterWriter.Write(TipContext(7, seed, true), new RngStream(1))).Text;
                Assert.AreNotEqual(NewsletterTips.ContractTipBench, text);
                Assert.AreNotEqual(NewsletterTips.ContractTipCarpenters, text);
            }
        }

        [Test]
        public void ContractCopy_NamesTheCompanyInFull_AndFillsTheName()
        {
            Assert.IsFalse(OldCompanyName(ContractCopy.WinText));
            Assert.IsFalse(OldCompanyName(ContractCopy.BenchNightMessage));
            StringAssert.DoesNotContain("{name}", ContractCopy.WinLine("Sam"));
            StringAssert.Contains("Sam", ContractCopy.WinLine("Sam"));
            Assert.AreEqual("Coffins 128 / 6,969", ContractCopy.HudLine(128, 6969));
            Assert.AreEqual("Coffins 0 / 6,969", ContractCopy.HudLine(0, 6969));
            Assert.AreEqual("6,969", GraveyardShift.Core.Economy.NumberFormat.Thousands(6969));
        }

        /// <summary>The copy hard-codes the target as the brief wrote it; it must agree with GameConfig's default.</summary>
        [Test]
        public void ContractCopy_TargetLiteral_MatchesTheConfigDefault()
        {
            var cfg = UnityEngine.ScriptableObject.CreateInstance<GraveyardShift.Data.GameConfig>();
            try
            {
                string target = GraveyardShift.Core.Economy.NumberFormat.Thousands(cfg.contractTarget);
                Assert.AreEqual(cfg.contractTarget, ContractCopy.DefaultTarget);
                StringAssert.Contains(target + " coffins", ContractCopy.WinText);
                StringAssert.Contains(target + " coffins", ContractCopy.BenchNightMessage);
            }
            finally { UnityEngine.Object.DestroyImmediate(cfg); }
        }

        // ───────────── The company name and the player's name (intro/onboarding Task 11) ─────────────

        const string NameA = "Quillfeather", NameB = "Bartholomew";

        static NewsletterContext Named(string name, int night = 3)
        {
            var c = Context(night);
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
            // Both tool tips come up for a player who has neither tool.
            var hit = new System.Collections.Generic.HashSet<TipFeature>();
            for (ulong seed = 1; seed <= 80; seed++)
                hit.Add(TipOf(NewsletterWriter.Write(TipContext(6, seed, true, TipFeature.Axe | TipFeature.DiggingTool), new RngStream(1))).Feature);
            CollectionAssert.AreEquivalent(new[] { TipFeature.Axe, TipFeature.DiggingTool }, hit);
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

        /// <summary>The Grasp is owned from the first shift (owner's playtest, 2026-11-27): no tip says to learn or buy it.</summary>
        [Test]
        public void Tips_NeverSayToLearnOrBuyTheGrasp()
        {
            bool basic = false;
            foreach (var tip in NewsletterTips.All)
            {
                string t = tip.Text.ToLowerInvariant();
                if (!t.Contains("grasp")) continue;
                StringAssert.DoesNotContain("learn", t, tip.Text);
                StringAssert.DoesNotContain("buy the", t, tip.Text);
                StringAssert.DoesNotContain("hangs off", t, tip.Text);
                if (tip.Basic && t.Contains("hold f")) basic = true;
            }
            Assert.IsTrue(basic, "an early-night tip says to hold F");
        }

        /// <summary>
        /// Final fix wave (core loop web): Power is the only currency and materials fill the shift order, so no tip names
        /// Metal or Wood as a price ("(Metal, ...)", "costs Wood") or a payout ("pays Metal"), and none pitches a district's
        /// Open node (gone with the web). A sentence may still name a material ("2 Wood each"), just not with a price word.
        /// </summary>
        [Test]
        public void Tips_NameNoMetalOrWoodPriceOrPayout_AndNoOpenNode()
        {
            var material = new System.Text.RegularExpressions.Regex(@"\b(metal|wood)\b");
            var money = new System.Text.RegularExpressions.Regex(@"\b(pay|pays|paid|payout|cost|costs|price|priced|spend|spent|buy|buys|worth)\b");
            var priceTag = new System.Text.RegularExpressions.Regex(@"\((metal|wood)\b");
            foreach (var tip in NewsletterTips.All)
            {
                string t = tip.Text.ToLowerInvariant();
                Assert.IsFalse(priceTag.IsMatch(t), $"a tip tags a price in Metal or Wood: '{tip.Text}'");
                foreach (var sentence in t.Split('.', '!', '?', ';'))
                    Assert.IsFalse(material.IsMatch(sentence) && money.IsMatch(sentence), $"a tip prices or pays in Metal or Wood: '{tip.Text}'");
                StringAssert.DoesNotContain("open node", t, tip.Text);
                Assert.AreNotEqual(TipFeature.Districts, tip.Feature, $"the districts' Open nodes are gone: '{tip.Text}'");
            }
            // The basic tip says where materials go now.
            bool orders = false;
            foreach (var tip in NewsletterTips.All)
                if (tip.Basic && tip.Text.Contains("shift order") && tip.Text.Contains("promotion mark")) orders = true;
            Assert.IsTrue(orders, "an early-night tip says materials fill the shift order, for Power and a promotion mark");
        }

        /// <summary>Final fix wave (core loop web): a tip never pitches a node the promotion rank still holds.</summary>
        [Test]
        public void TipReachable_NeedsTheNodesRank()
        {
            var def = UnityEngine.ScriptableObject.CreateInstance<GraveyardShift.Data.UpgradeDef>();
            try
            {
                def.rank = 1;
                var promo = new Promotions();
                var svc = new GraveyardShift.Gameplay.Progression.UpgradeService(new GraveyardShift.Core.Stats.StatSheet(), new Wallet(), null, promo);
                Assert.IsFalse(TipStateBuilder.Reachable(svc, def), "rank 0 cannot buy a rank-1 node, so no tip pitches it");
                promo.Restore(1, 0);
                Assert.IsTrue(TipStateBuilder.Reachable(svc, def), "once promoted it may be pitched");
                def.rank = 0;
                Assert.IsTrue(TipStateBuilder.Reachable(new GraveyardShift.Gameplay.Progression.UpgradeService(new GraveyardShift.Core.Stats.StatSheet(), new Wallet()), def),
                    "no promotions tracked: rank is not checked");
            }
            finally { UnityEngine.Object.DestroyImmediate(def); }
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

        /// <summary>
        /// Piece 2 (powers): Raise Dead, the spectral tools and a second minion type each get a tip that names its action; it is
        /// pitched while the power is owned and unused (the builder clears the flag once the player has used it).
        /// </summary>
        [Test]
        public void PowerTipsFreshWhileUnused()
        {
            var want = new[]
            {
                (TipFeature.RaiseDead, "Hold R"), (TipFeature.SpectralTools, "right mouse"), (TipFeature.MinionTypes, "Press Q"),
            };
            foreach (var (feature, action) in want)
            {
                int tips = 0;
                foreach (var tip in NewsletterTips.All)
                    if (tip.Feature == feature) { tips++; StringAssert.Contains(action, tip.Text, "the tip names its action"); Assert.IsFalse(tip.Basic); }
                Assert.AreEqual(1, tips, $"one tip for {feature}");
                // Fresh, from night 4: every seed pitches it.
                for (ulong seed = 1; seed <= 40; seed++)
                {
                    var tip = TipOf(NewsletterWriter.Write(TipContext(6, seed, true, feature), new RngStream(1)));
                    Assert.AreEqual(feature, tip.Feature, $"seed {seed}");
                    // The demo gets them too: they are not full-game-only.
                    Assert.AreEqual(feature, TipOf(NewsletterWriter.Write(TipContext(6, seed, false, feature), new RngStream(1))).Feature);
                }
                // Not fresh (used or not owned): never pitched.
                for (ulong seed = 1; seed <= 40; seed++)
                    Assert.AreNotEqual(feature, TipOf(NewsletterWriter.Write(TipContext(6, seed, true, TipFeature.None), new RngStream(1))).Feature);
                // Nights 1-3 stay on the basics.
                for (ulong seed = 1; seed <= 40; seed++)
                    Assert.AreEqual(TipFeature.None, TipOf(NewsletterWriter.Write(TipContext(2, seed, true, feature), new RngStream(1))).Feature);
            }
            // The flags are appended, so older values keep theirs.
            Assert.AreEqual(1 << 8, (int)TipFeature.CoffinBench);
            Assert.AreEqual(1 << 9, (int)TipFeature.RaiseDead);
            Assert.AreEqual(1 << 10, (int)TipFeature.SpectralTools);
            Assert.AreEqual(1 << 11, (int)TipFeature.MinionTypes);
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
            foreach (var topic in new[] { "portal", "overtime", "grace", "crypt", "shift order", "promotion", "smelter", "grasp", "tool", "grave marker", "grave", "too full", "ledger", "overtime pay" })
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

        /// <summary>Task 10: tomorrow's order on the front page (first section), last night's result in the summary.</summary>
        [Test]
        public void Paper_PrintsTomorrowsOrder_AndLastNightsResult()
        {
            Loc.SetLanguage(Languages.English);
            var next = new ShiftOrder(1, 40, new OrderLine(MaterialKind.Wood, 5), new OrderLine(MaterialKind.Ingot, 2));
            var lines = new[] { new OrderLine(MaterialKind.Wood, 4) { delivered = 4 } };
            var c = Context(4);
            c.NextOrder = next;
            c.Report = new NightReport(4, new ResourceSet(7, 2, 3), 5, 6, 0, orderMet: true, orderPayout: 12.0, orderLines: lines);
            var issue = NewsletterWriter.Write(c, new RngStream(1));

            Assert.AreEqual(Loc.Get("paper.order.heading"), issue.Sections[0].Heading, "the front page leads with the order");
            StringAssert.Contains("5 Wood", issue.Sections[0].Body);
            StringAssert.Contains("2 Ingots", issue.Sections[0].Body);
            StringAssert.Contains("Shift order met: +12 Power and a promotion mark", Section(issue, "Shift Summary"));
            StringAssert.DoesNotContain(Loc.Get("paper.order.missed"), Section(issue, "Shift Summary"));

            c.Report = new NightReport(4, new ResourceSet(7, 2, 3), 5, 6, 0, orderMet: false, orderPayout: 0, orderLines: lines);
            var missed = NewsletterWriter.Write(c, new RngStream(1));
            StringAssert.Contains(Loc.Get("paper.order.missed"), Section(missed, "Shift Summary"));
            StringAssert.DoesNotContain("promotion mark", Section(missed, "Shift Summary"));

            // Nights 0 and 1 have no order: no section, no row.
            var none = NewsletterWriter.Write(Context(1), new RngStream(1));
            Assert.AreNotEqual(Loc.Get("paper.order.heading"), none.Sections[0].Heading);
            StringAssert.DoesNotContain("Shift order", Section(none, "Shift Summary"));
        }
    }
}
