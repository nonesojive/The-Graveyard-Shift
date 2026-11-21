// Persona playtests (Docs/superpowers/specs/2026-11-21-playtest-bots-design.md): the shopping and clock-off policies
// of the playtest profiles, shared by the real-game bot (Tests/PlayMode/Playtest) and the sim's persona mode
// (ProgressionSimMenu.BatchPersonaSims). Test and editor tooling only: compiled in the editor and GS_PLAYTEST builds,
// never in the demo or the full game.
#if UNITY_EDITOR || GS_PLAYTEST
using System;
using System.Collections.Generic;
using System.Linq;
using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;

namespace GraveyardShift.Gameplay.Progression
{
    /// <summary>
    /// A persona's shopping, by the profile's shopPolicy and branchPriority. Picks one node at a time from what the
    /// tree shows as buyable now (<see cref="UpgradeService.Check"/> Ok, which is <see cref="UpgradeTree.StateOf"/>
    /// Affordable) and says why.
    /// <list type="bullet">
    /// <item>cheapest: the cheapest buyable node.</item>
    /// <item>branchPriority: the first branch in the profile's order with something buyable, cheapest first.</item>
    /// <item>helpersFirst: minions first, then the profile's order.</item>
    /// <item>handsFirst: tools, portal and night first (the hands-on upgrades), minions last; ties by the profile's order.</item>
    /// <item>saveForBig: saves for the best value-per-cost node in view for each resource (value = how much its stat
    /// changes move, weighted by the profile's branch order; cost in nights of that resource's income), buying it when
    /// affordable; after two days without a purchase it stops saving and buys the best-value node it can afford.</item>
    /// <item>random: anything buyable at random (seeded), stopping at random one time in five.</item>
    /// </list>
    /// </summary>
    public sealed class PersonaShop
    {
        public const int MaxDryDays = 2;

        public readonly string Policy;
        readonly string[] _priority;
        readonly Random _rng;

        public PersonaShop(string policy, string[] branchPriority, int seed)
        {
            Policy = string.IsNullOrEmpty(policy) ? "cheapest" : policy;
            _priority = branchPriority ?? Array.Empty<string>();
            _rng = new Random(seed);
        }

        /// <summary>The profile's branch names: minions, night, tools, portal, graveyard, districts, smelter.</summary>
        public static string BranchOf(UpgradeDef u)
        {
            if (u.district != null) return "districts";
            if (u.modifiersPerLevel != null && u.modifiersPerLevel.Any(m => m.stat >= StatId.SmelterBuilt && m.stat <= StatId.SmelterStoker)) return "smelter";
            return u.branch switch
            {
                UpgradeBranch.Minions => "minions",
                UpgradeBranch.Night => "night",
                UpgradeBranch.Tools => "tools",
                UpgradeBranch.Portal => "portal",
                _ => "graveyard",
            };
        }

        /// <summary>Index in the profile's branch order (unlisted branches after every listed one).</summary>
        public int PriorityRank(UpgradeDef u)
        {
            int i = Array.IndexOf(_priority, BranchOf(u));
            return i < 0 ? _priority.Length : i;
        }

        /// <summary>How much the persona wants a branch: 1 for its first, down 0.12 a place, 0.3 unlisted (all 1 with no order).</summary>
        public double BranchWeight(UpgradeDef u)
        {
            if (_priority.Length == 0) return 1.0;
            int i = Array.IndexOf(_priority, BranchOf(u));
            return i < 0 ? 0.3 : Math.Max(0.2, 1.0 - 0.12 * i);
        }

        /// <summary>
        /// A node's value, as the relative change its modifiers make to the stats now (each capped at 2: a first minion
        /// or a learned Grasp counts as a big step); district nodes count 0.6; a node that changes nothing 0.3.
        /// </summary>
        public static double Value(UpgradeDef u, StatSheet stats)
        {
            double g = 0;
            if (u.modifiersPerLevel != null)
                foreach (var m in u.modifiersPerLevel)
                {
                    double before = stats.Get(m.stat);
                    double v = m.valuePerLevel;
                    double after = m.op switch
                    {
                        StatOp.Add => before + v,
                        StatOp.PercentAdd => before * (1 + v),
                        _ => before * v,
                    };
                    g += Math.Min(2.0, Math.Abs(after - before) / Math.Max(Math.Abs(before), 1.0));
                }
            if (u.district != null) g += 0.6;
            return g > 0 ? g : 0.3;
        }

        /// <summary>Value per cost, with cost in nights of that resource's income so far (at least one unit a night).</summary>
        public double Score(UpgradeDef u, UpgradeService svc, Wallet wallet, StatSheet stats, int nightsPlayed)
        {
            double income = wallet.LifetimeEarned(u.costResource) / Math.Max(1, nightsPlayed);
            double nights = svc.NextCost(u) / Math.Max(1.0, income);
            return BranchWeight(u) * Value(u, stats) / (nights + 0.5);
        }

        /// <summary>
        /// The next node to buy, or null to stop for today. <paramref name="dryDays"/>: days in a row that ended without
        /// a purchase; <paramref name="nightsPlayed"/>: for the income estimate. <paramref name="reason"/> says why
        /// (logged with each purchase, or why it stopped).
        /// </summary>
        public UpgradeDef Pick(IEnumerable<UpgradeDef> all, UpgradeService svc, Wallet wallet, StatSheet stats,
            int dryDays, int nightsPlayed, out string reason)
        {
            // A new day (the caller's night count moved on): today's picks start again.
            if (nightsPlayed != _day) { _day = nightsPlayed; _picksToday = 0; _gaveInToday = false; }
            LastWasRandomStop = false;
            var u = PickCore(all, svc, wallet, stats, dryDays, nightsPlayed, out reason);
            if (u != null) _picksToday++;
            return u;
        }

        int _day = int.MinValue, _picksToday;
        bool _gaveInToday;

        /// <summary>The last Pick was the random policy choosing to stop (a "random stop" day if nothing was bought).</summary>
        public bool LastWasRandomStop { get; private set; }

        UpgradeDef PickCore(IEnumerable<UpgradeDef> all, UpgradeService svc, Wallet wallet, StatSheet stats,
            int dryDays, int nightsPlayed, out string reason)
        {
            var buyable = new List<UpgradeDef>();
            var visible = new List<UpgradeDef>();
            foreach (var u in all)
            {
                if (u == null) continue;
                var st = UpgradeTree.StateOf(u, svc);
                if (st == NodeState.Affordable) { buyable.Add(u); visible.Add(u); }
                else if (st == NodeState.TooExpensive) visible.Add(u);
            }
            if (buyable.Count == 0) { reason = "nothing affordable"; return null; }
            string Cost(UpgradeDef u) => $"{svc.NextCost(u):0} {u.costResource}";
            IOrderedEnumerable<UpgradeDef> Cheapest(IEnumerable<UpgradeDef> l) =>
                l.OrderBy(u => svc.NextCost(u)).ThenBy(u => u.Id, StringComparer.Ordinal);

            switch (Policy)
            {
                case "branchPriority":
                {
                    var u = buyable.OrderBy(PriorityRank).ThenBy(x => svc.NextCost(x)).ThenBy(x => x.Id, StringComparer.Ordinal).First();
                    reason = $"branch {BranchOf(u)} is #{PriorityRank(u) + 1} in my order; cheapest there ({Cost(u)})";
                    return u;
                }
                case "helpersFirst":
                {
                    var u = buyable.OrderBy(x => BranchOf(x) == "minions" ? 0 : 1).ThenBy(PriorityRank)
                        .ThenBy(x => svc.NextCost(x)).ThenBy(x => x.Id, StringComparer.Ordinal).First();
                    reason = BranchOf(u) == "minions" ? $"helpers first ({Cost(u)})" : $"no helper buyable; {BranchOf(u)} next in my order ({Cost(u)})";
                    return u;
                }
                case "handsFirst":
                {
                    int Hands(UpgradeDef x) => BranchOf(x) switch { "tools" or "portal" or "night" => 0, "minions" => 2, _ => 1 };
                    var u = buyable.OrderBy(Hands).ThenBy(PriorityRank).ThenBy(x => svc.NextCost(x)).ThenBy(x => x.Id, StringComparer.Ordinal).First();
                    reason = Hands(u) == 0 ? $"hands-on upgrade first ({BranchOf(u)}, {Cost(u)})"
                        : Hands(u) == 2 ? $"only helpers left to buy ({Cost(u)})" : $"nothing hands-on buyable; {BranchOf(u)} ({Cost(u)})";
                    return u;
                }
                case "saveForBig":
                {
                    double S(UpgradeDef x) => Score(x, svc, wallet, stats, nightsPlayed);
                    // Per resource, the best value-per-cost node in view (affordable or not) is what I save for.
                    var targets = visible.GroupBy(x => x.costResource).ToDictionary(g => g.Key, g => g.OrderByDescending(S).First());
                    var ready = buyable.Where(x => targets.TryGetValue(x.costResource, out var t) && t == x).OrderByDescending(S).FirstOrDefault();
                    if (ready != null)
                    {
                        reason = $"best value for its cost in view (score {S(ready):0.###}, {Cost(ready)})";
                        return ready;
                    }
                    if (dryDays >= MaxDryDays && !_gaveInToday)
                    {
                        // Give in for one purchase, then go back to saving.
                        _gaveInToday = true;
                        var best = buyable.OrderByDescending(S).First();
                        reason = $"saved {dryDays} days without buying; the best affordable step instead (score {S(best):0.###}, {Cost(best)})";
                        return best;
                    }
                    var waiting = targets.Values.Where(t => !buyable.Contains(t)).OrderByDescending(S).FirstOrDefault();
                    reason = waiting != null ? $"saving for {waiting.Id} ({Cost(waiting)}, have {wallet.Get(waiting.costResource):0})" : "saving";
                    return null;
                }
                case "random":
                {
                    bool stop = _rng.NextDouble() < 0.2;
                    // Never stop before the day's first purchase after a dry day (that would invent dry stretches).
                    if (stop && !(_picksToday == 0 && dryDays >= 1)) { LastWasRandomStop = true; reason = "random: stopped"; return null; }
                    var sorted = buyable.OrderBy(x => x.Id, StringComparer.Ordinal).ToList();
                    var u = sorted[_rng.Next(sorted.Count)];
                    reason = $"random pick ({Cost(u)})";
                    return u;
                }
                default:
                {
                    var u = Cheapest(buyable).First();
                    reason = $"cheapest buyable ({Cost(u)})";
                    return u;
                }
            }
        }
    }

    /// <summary>
    /// A persona's policies mapped onto the sim (as closely as it allows; <see cref="Limits"/> says what it can't model).
    /// </summary>
    public static class PersonaSim
    {
        /// <summary>
        /// Sim settings for a persona: its edition, its shop policy as the sim's shopper, its overtime policy as the
        /// sim's clock-off rule (leaveAtTimer: walk down once your own stack is in; haulThenLeave: the sim's own trickle
        /// rule; stayToCap: wait for every haul to the cap), and skill and waste as the sim's worker efficiency.
        /// </summary>
        public static ProgressionSim.Settings Settings(bool demo, int nights, ulong seed, string overtimePolicy, float skill, float wasteSeconds)
        {
            var s = ProgressionSim.Settings.Default;
            s.seed = seed;
            s.nights = nights;
            s.edition = demo ? EditionKind.Demo : EditionKind.Full;
            switch (overtimePolicy)
            {
                case "leaveAtTimer": s.clockOffPace = 1e6f; break;   // never worth waiting: leave once your own stack is in
                case "stayToCap": s.clockOffWindowSeconds = 0f; break; // a zero window waits for every haul (to the cap)
            }
            // The sim's worker is 70% efficient; a slower or idler hand is less (skill 0.8 and no waste = the default).
            float eff = s.efficiency * (1f + 0.25f * (skill - 0.8f)) * (1f - Math.Max(0f, Math.Min(0.8f, wasteSeconds / 60f)));
            s.efficiency = Math.Max(0.2f, Math.Min(0.9f, eff));
            return s;
        }

        /// <summary>The sim's shopper for a persona: <see cref="PersonaShop.Pick"/> on the sim's own tree, wallet and stats.</summary>
        public static ProgressionSim.ShopPicker Picker(PersonaShop shop, GameConfig config, List<string> reasons = null) =>
            (sim, dryDays) =>
            {
                var u = shop.Pick(config.upgrades, sim.Upgrades, sim.Wallet, sim.Stats, dryDays, sim.Results.Count, out var why);
                reasons?.Add($"day {sim.Results.Count + 1}: " + (u != null ? $"{u.Id}: {why}" : $"stop: {why}"));
                return u;
            };

        /// <summary>
        /// How a persona maps onto the sim (top of its sim.txt). <paramref name="flags"/>: knobs that change outcomes
        /// and that the sim models differently from the bot (target, carry, a random shop, an overtime divergence);
        /// <paramref name="notes"/>: approximations that only shift time (skill and waste as efficiency, exploring).
        /// </summary>
        public static void Mapping(string targetPolicy, string carryPolicy, string shopPolicy, float exploreRate, string overtimePolicy,
            float skill, float wasteSeconds, out List<string> flags, out List<string> notes)
        {
            flags = new List<string>();
            notes = new List<string>();
            if (targetPolicy != "nearest") flags.Add($"targetPolicy {targetPolicy}: the sim always digs nearest first (and fells trees once it owns an axe)");
            if (carryPolicy != "depositWhenFull") flags.Add($"carryPolicy {carryPolicy}: the sim always hauls when full");
            if (shopPolicy == "random") flags.Add("shopPolicy random: one seeded random sequence per sim seed, not the bot's");
            if (overtimePolicy == "stayToCap") flags.Add("stayToCap: the sim waits for every haul to the cap but its player never walks down holding a stack; the bot does (and loses it)");
            notes.Add($"skill {skill} and wasteSeconds {wasteSeconds} are folded into the sim's worker efficiency (70% at skill 0.8, no waste); aim, slips, misses and pauses are not modelled");
            if (exploreRate > 0f) notes.Add($"exploreRate {exploreRate}: wandering is not modelled (it only costs time)");
        }
    }
}
#endif
