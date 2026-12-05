using System.Collections.Generic;
using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Localization;
using GraveyardShift.Core.Onboarding;
using GraveyardShift.Core.Powers;
using GraveyardShift.Gameplay.Minions;
using GraveyardShift.Core.Rng;

namespace GraveyardShift.Gameplay
{
    /// <summary>Everything the newsletter can talk about after a shift.</summary>
    public struct NewsletterContext
    {
        public NightReport Report;
        // The crew copy counts the minions raised tonight, by type (Report.RaisedByType), not a standing crew: Raise Dead
        // retired the nightly crew (piece 2).
        /// <summary>Minion types whose node was bought since the last report, a bit mask keyed on the role (bit <c>1 &lt;&lt; (int)MinionRole</c>): the "new hire".</summary>
        public int NewHires;
        /// <summary>No minion type had been welcomed before this report (the first hire reads differently from the later ones).</summary>
        public bool FirstHire;
        public int TreesFelled;        // tonight
        public ResourceSet Holding;    // what you hold after the shift
        /// <summary>The night's seed (run seed plus night), for the Tip of the Night's own stream.</summary>
        public ulong TipSeed;
        /// <summary>Edition, what is reachable but unused, and last night's tip (post-playtest pass, 2026-11-21).</summary>
        public TipState Tips;
        /// <summary>The player's name for the {name} lines (null or blank reads as <see cref="Core.Onboarding.PlayerName.Default"/>). It is
        /// substituted into the finished strings only; it never changes which pool entry a seed picks.</summary>
        public string PlayerName;
        /// <summary>The coffin bench is built (the contract rows show only then).</summary>
        public bool BenchBuilt;
        /// <summary>The bench is on the books for the first time tonight: the Necromancer announces the order.</summary>
        public bool BenchNew;
        /// <summary>Coffins shipped toward the contract so far, and the target (0 = <see cref="ContractCopy.DefaultTarget"/>).</summary>
        public long Contract, ContractTarget;
        /// <summary>The order for the night to play next (null before Night 2): printed on the front page.</summary>
        public Core.Orders.ShiftOrder NextOrder;
    }

    public struct NewsletterSection
    {
        public string Heading;
        public string Body;
        public NewsletterSection(string heading, string body) { Heading = heading; Body = body; }
    }

    public sealed class NewsletterIssue
    {
        public string Masthead;
        public string Edition;
        public readonly List<NewsletterSection> Sections = new();
        /// <summary>Index into <see cref="NewsletterTips.All"/> of tonight's Tip of the Night.</summary>
        public int TipIndex;
    }

    /// <summary>
    /// "The Daily Grind", Afterlife Necromancer Industries' internal newsletter, handed to you by the mailman at the
    /// bottom of the crypt stairs after every shift. The shift report plus tongue-in-cheek messages from the
    /// Necromancer and HR about the free trial you signed up for at some point. Things that happened tonight
    /// (3+ items the player carried down the stairs, a new skeleton hire, felled trees, an empty night) get their own
    /// messages first; otherwise the copy is picked from pools with the night's Events stream, so a seed
    /// always prints the same paper.
    /// </summary>
    public static class NewsletterWriter
    {
        public static NewsletterIssue Write(in NewsletterContext c, RngStream rng)
        {
            var r = c.Report;
            var issue = new NewsletterIssue
            {
                Masthead = "THE DAILY GRIND",
                Edition = $"Afterlife Necromancer Industries · Internal Newsletter · Shift #{r.Night}",
            };

            // The front page: the order for the night to play next (Task 10; none before Night 2).
            if (c.NextOrder != null)
                issue.Sections.Add(new NewsletterSection(Loc.Get("paper.order.heading"), OrderCopy.Tonight(c.NextOrder)));

            string orderRow = OrderCopy.ResultRow(r);
            issue.Sections.Add(new NewsletterSection("Shift Summary",
                $"Graves opened: {r.GravesOpened}\n" +
                $"Items delivered to the portal: {r.ItemsDeposited}\n" +
                $"Earned: {r.Earned.ToGainString()}\n" +
                // Last night's shift order: met (the bonus and the mark) or missed.
                (orderRow != null ? orderRow + "\n" : "") +
                (r.ItemsLost > 0 ? $"Dropped on the stairs: {r.ItemsLost}\n" : "") +
                // Two ledger rows (fix round 1: as one, the long figure squeezed the label into four lines on the paper).
                (r.ItemsLeft > 0 ? $"Left in the yard at dawn: {r.ItemsLeft}\n" : "") +
                // Power only (core-loop rebuild): the only part of loot the portal pays.
                (r.ItemsLeft > 0 && r.LeftValue.power > 0 ? $"Worth about: {Worth(r.LeftValue)}\n" : "") +
                (r.CoffinsLeft > 0 ? ContractCopy.LeftRow(r.CoffinsLeft) + "\n" : "") +
                // The Night Watchman's Ledger (overtime redesign, 2026-11-21): kept for tomorrow night, not lost.
                (r.ItemsKept > 0 ? $"Kept by the Ledger: {r.ItemsKept}\n" : "") +
                // The Coffin Contract (once the bench is built): tonight's count and the running total.
                (c.BenchBuilt ? ContractCopy.ShippedRow(r.CoffinsShipped) + "\n" + ContractCopy.ContractRow(c.Contract, c.ContractTarget) + "\n" : "") +
                // Power only (core-loop rebuild, 2026-12-04): the one currency; Metal and Wood never reach the wallet now.
                $"In your pockets: {NumberFormat.Short(c.Holding.power)} Power"));

            issue.Sections.Add(new NewsletterSection("Your Free Trial", Pick(TrialStatus, rng)));
            issue.Sections.Add(new NewsletterSection("A Word From The Necromancer", NecromancerMessage(c, rng)));
            if (rng.Chance(0.6)) issue.Sections.Add(new NewsletterSection("HR Corner", Pick(HrNotices, rng)));
            issue.Sections.Add(new NewsletterSection("Employee Of The Night", EmployeeOfTheNight(c, rng)));
            // Its own stream (the night's seed), so the tip never shifts the other picks and a seed prints the same one.
            issue.TipIndex = NewsletterTips.Pick(r.Night, c.TipSeed, c.Tips);
            issue.Sections.Add(new NewsletterSection("Tip Of The Night", NewsletterTips.All[issue.TipIndex].Text));
            issue.Sections.Add(new NewsletterSection("The Small Print", Pick(SmallPrint, rng)));
            // After every pick: the name goes into the strings, never into the choosing.
            string name = PlayerName.Sanitize(c.PlayerName);
            for (int i = 0; i < issue.Sections.Count; i++)
            {
                var sec = issue.Sections[i];
                if (sec.Body.Contains("{name}")) { sec.Body = sec.Body.Replace("{name}", name); issue.Sections[i] = sec; }
            }
            return issue;
        }

        /// <summary>What happened tonight gets the Necromancer's attention first.</summary>
        static string NecromancerMessage(in NewsletterContext c, RngStream rng)
        {
            var r = c.Report;
            if (r.Night == 1)
                return "Welcome aboard! Your onboarding is complete. Your offboarding is not scheduled. " +
                       "Remember: every bone you bring me is a bone that isn't lying around doing nothing.";
            if (c.BenchNew) return ContractCopy.BenchNightMessage;
            if (c.NewHires != 0)
                return c.FirstHire
                    ? "Please join me in welcoming our newest team member! They come highly recommended by their previous " +
                      "employer, who is also them. Do not ask about the gap in their CV. It is about four hundred years."
                    : "Our skeleton crew grows! I am told this is 'a figure of speech'. I am told wrong.";
            if (r.ItemsDeposited == 0)
                return "I noticed you delivered nothing tonight. I am not angry. I am simply reviewing your contract. " +
                       "Out loud. In the dark.";
            // The player's own stack only (post-playtest fix, 2026-11-21): minions' loads are "left in the yard".
            if (r.ItemsLost >= 3)
                return $"You carried {r.ItemsLost} items down the stairs and dropped them there. The stairs are not a filing system. " +
                       "Those remains belonged to someone, and now, legally, they belonged to me.";
            if (c.TreesFelled > 0)
                return "Facilities would like to remind staff that the trees were already dead. " +
                       "Carry on. Bring the wood.";
            return Pick(NecromancerGeneric, rng);
        }

        static string EmployeeOfTheNight(in NewsletterContext c, RngStream rng)
        {
            if (c.Report.RaisedTotal > 0 && rng.Chance(0.5))
                return $"Your raised crew: {CrewList(c.Report)}! For outstanding commitment to the role (they cannot leave). " +
                       "Your own nomination has been filed under 'eventually'.";
            return Pick(EmployeeYou, rng);
        }

        /// <summary>"3 Zombie Haulers", "3 Zombie Haulers and 2 Skeleton Diggers": the minions raised tonight, by type, in cycle order.</summary>
        public static string CrewList(in NightReport r)
        {
            var parts = new List<string>();
            foreach (var role in MinionTypes.Order)
            {
                int n = r.Raised(role);
                if (n > 0) parts.Add($"{n} {MinionJobs.Title(role)}{(n == 1 ? "" : "s")}");
            }
            if (parts.Count == 0) return "";
            if (parts.Count == 1) return parts[0];
            return string.Join(", ", parts.GetRange(0, parts.Count - 1)) + " and " + parts[parts.Count - 1];
        }

        /// <summary>
        /// "12 Power": what it would have paid. Power only (core-loop rebuild, 2026-12-04): the portal pays only the Power
        /// part of loot, so Metal and Wood in <paramref name="v"/> are ignored. Empty when it is worth no Power.
        /// </summary>
        public static string Worth(in ResourceSet v) => v.power > 0 ? $"{NumberFormat.Short(v.power)} Power" : "";

        static string Pick(string[] pool, RngStream rng) => pool[rng.Range(0, pool.Length)];

        static readonly string[] TrialStatus =
        {
            "Your complimentary trial of Eternal Employment™ continues! Days remaining: [REDACTED].",
            "Good news: your free trial has been automatically renewed. Bad news: see 'Good news'.",
            "Thank you for choosing Afterlife Necromancer Industries! To cancel your free trial, please visit us in person, during the day, alive.",
            "Your trial includes unlimited graves, a lantern, and one (1) soul, already collected.",
            "Reminder: there is no premium tier. You are the premium tier. Congratulations.",
        };

        static readonly string[] NecromancerGeneric =
        {
            "Another fine shift. The portal hums with gratitude, or indigestion. Either way, keep feeding it.",
            "Some of you have asked when the night ends. The night ends when the timer says. The job does not end.",
            "I have been asked to 'show more appreciation'. Consider yourself appreciated. That will be all.",
            "Productivity is up. Morale is unmeasured. We find that keeps both numbers healthy.",
            "Please stop asking the skeletons for directions. They only know one way, and it is down.",
            "The portal wishes me to say it is 'peckish'. Please interpret this as a performance target.",
        };

        static readonly string[] HrNotices =
        {
            "Wellness Week is cancelled. Wellness is not a priority for staff who are largely unwell.",
            "Dental is now included in your benefits. It is the gold teeth. You give them to us.",
            "Lost property: one (1) femur, left by the crypt stairs. If it's yours, you have bigger problems.",
            "Mandatory fun is scheduled for midnight. Attendance is mandatory. Fun is not guaranteed.",
            "Please remember to clock off by walking down the stairs. Clocking off by any other method is called 'dying' and is handled by a different department.",
            "The suggestion box has been moved to the bottom of an open grave, where we can give it our full attention.",
            "Reminder: hard hats are not provided. Hard skulls are encouraged.",
            "Exit interviews are available on request. There is no exit. The interview is very short.",
            "RE: {name}\nYour Form 27-B (Request for Time Off) has been received. It has been filed under 'Cute'.",
            "RE: {name}\nYour performance review is ready. It is one line long and the line is 'Still here.' Congratulations.",
            "RE: {name}\nYou have been selected for a random wellness check. The wellness is random. The check is not.",
        };

        static readonly string[] EmployeeYou =
        {
            "You! (You are the only employee.)",
            "You, again. The committee (the Necromancer) is very impressed with your attendance (mandatory).",
            "You! Your prize is another shift. Please collect it at the top of the stairs.",
            "This week's Employee of the Night: {name}! There were no other nominees.",
            "Employee of the Night: {name}. The vote was unanimous. The vote was also one.",
        };

        static readonly string[] SmallPrint =
        {
            "Clause 13(b): 'Free' refers to the trial, not the employee.",
            "Clause 66.6: This agreement may be terminated by either party. Only one party can terminate.",
            "Clause 7: The employee agrees that 'overtime' is a state of mind and a state of the timer.",
            "Clause 21(c): Remains are paid on delivery. Remains dropped on the stairs are paid to the stairs.",
            "Clause 4: By reading this newsletter you have agreed to receive this newsletter.",
            "Clause 9: Any resemblance to persons living is purely temporary.",
        };
    }
}
