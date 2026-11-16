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
