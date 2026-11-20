using System;
using System.Collections.Generic;
using System.Text;
using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Rng;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Districts;
using GraveyardShift.Gameplay.Smelting;

namespace GraveyardShift.Gameplay.Progression
{
    /// <summary>
    /// Headless progression bench: plays nights with the real content (grave tables, loot values, upgrades,
    /// wallet, grave roller) and a simple model of how fast people dig and haul, then a greedy shopper spends
    /// everything each day. Used by the balance test and the "Run Progression Sim" menu.
    ///
    /// The worker model (per night): each worker (the player, then any skeleton interns and diggers) takes the
    /// next nearest grave, walks to it, digs it (digTime / dig speed), picks up what comes out, and walks to the
    /// portal and back whenever their stack is full. Diggers never carry (zombies or the player haul their loot,
    /// in overtime at worst), and an intern makes no trips while there is a zombie for it. Loggers, miners,
    /// and the swing / walk boosts other than the intern's and digger's, are not modelled. Graves are nearest-first, so later graves are further
    /// from the portal. The player also punches apart the wooden cross on each grave they dig. Dead trees are
    /// not modelled (a bonus a real player can take). Only the night timer limits work; loot already dug is
    /// all hauled in overtime.
    /// <see cref="Settings.efficiency"/> stands in for a real person's wasted time (looking around, missed
    /// pickups, the walk up the stairs).
    /// </summary>
    public sealed class ProgressionSim
    {
        [Serializable]
        public struct Settings
        {
            public int nights;
            public EditionKind edition; // Demo: shop only what the browser demo sells
            public ulong seed;
            public float efficiency;          // share of the night spent usefully (0-1)
            public float walkBetweenGraves;   // metres
            public float firstGraveDistance;  // metres from the portal
            public float distancePerPlot;     // each further grave is this much further out
            public float minionWakeSeconds;   // skeletons climb out of the ground first

            public static Settings Default => new()
            {
                nights = 10, seed = 1, efficiency = 0.7f, walkBetweenGraves = 3f,
                firstGraveDistance = 6f, distancePerPlot = 0.4f, minionWakeSeconds = 2.2f,
            };
        }

        public struct NightResult
        {
            public int Night;
            public int GravesDug;
            public ResourceSet Earned;
            public List<string> Bought;  // purchases made the day after this night
            public ResourceSet Holding;  // after shopping
        }

        readonly GameConfig _config;
        readonly Settings _settings;

        public StatSheet Stats { get; }

        // A swing stat (strokes x, 2026-11-18): work per second is power x swing. Older content without it: x1.
        float Swing(StatId id)
        {
            float v = Stats.Get(id);
            return v > 0f ? v : 1f;
        }
        public Wallet Wallet { get; }
        public UpgradeService Upgrades { get; }
        public List<NightResult> Results { get; } = new();

        public ProgressionSim(GameConfig config, Settings settings)
        {
            _config = config;
            _settings = settings;
            Stats = new StatSheet();
            foreach (var b in config.baseStats) Stats.SetBase(b.stat, b.value);
            Wallet = new Wallet();
            Upgrades = new UpgradeService(Stats, Wallet, EditionCap.For(settings.edition, config));
        }

        public List<NightResult> Run()
        {
            var run = new RunRng(_settings.seed);
            var roller = new GraveLootRoller();
            // Day 0: there is nothing to buy with an empty purse, but let the shopper try anyway.
            Shop();
            for (int n = 1; n <= _settings.nights; n++)
            {
                var rng = run.ForNight(n);
                Wallet.BeginNight();
                int dug = PlayNight(rng, roller);
                var r = new NightResult { Night = n, GravesDug = dug, Earned = Wallet.EarnedThisNight };
                r.Bought = Shop();
                r.Holding = Wallet.Current;
                Results.Add(r);
            }
            return Results;
        }

        sealed class Worker
        {
            public float time, digSpeed, moveSpeed;
            public int capacity, used, count;
            public float stackDistance; // furthest grave in the current stack (trip length back to the portal)
            public bool freeTrips;      // someone else carries this worker's loot (diggers always; interns with a zombie)
        }

        int PlayNight(RunRng rng, GraveLootRoller roller)
        {
            float night = Stats.Get(StatId.NightLength) * _settings.efficiency;

            // The night's graves, typed like GraveyardGenerator does: the yard's (nearest the portal first, at most
            // startYardPlotCap), then every open district's open plots (further out).
            int plots = Math.Min(Math.Max(0, Stats.GetInt(StatId.PlotCount)), _config.startYardPlotCap);
            int tier = Stats.GetInt(StatId.GraveTier);
            var eligible = new List<GraveTypeDef>();
            foreach (var t in _config.graveTypes)
                if (t != null && t.tier <= tier && t.spawnWeight > 0f) eligible.Add(t);
            var tonight = new List<GraveTypeDef>();
            if (eligible.Count > 0)
                for (int g = 0; g < plots; g++) tonight.Add(WeightedPicker.Pick(eligible, t => t.spawnWeight, rng.Map));
            var districts = new DistrictProgress(Upgrades, _config.upgrades);
            var seen = new HashSet<DistrictDef>();
            var types = new List<GraveTypeEntry>();
            foreach (var node in _config.upgrades)
            {
                var d = node != null ? node.district : null;
                if (d == null || !seen.Add(d) || !districts.IsUnlocked(d)) continue;
                DistrictProgress.Eligible(d, tier + districts.TierBonus(d), types);
                if (types.Count == 0) continue;
                for (int g = 0, open = districts.OpenPlots(d); g < open; g++)
                    tonight.Add(WeightedPicker.Pick(types, e => e.weight, rng.Map).type);
            }
            if (tonight.Count == 0) return 0;

            var workers = new List<Worker>
            {
                new() { digSpeed = Stats.Get(StatId.DigSpeed) * Swing(StatId.SwingSpeed), moveSpeed = Stats.Get(StatId.MoveSpeed), capacity = Math.Max(1, Stats.GetInt(StatId.CarryCapacity)) },
            };
            int interns = Stats.GetInt(StatId.MinionInterns), diggers = Stats.GetInt(StatId.MinionDiggers);
            int zombies = Stats.GetInt(StatId.MinionHaulers);
            for (int i = 0; i < interns; i++)
                workers.Add(new Worker
                {
                    time = _settings.minionWakeSeconds,
                    digSpeed = Stats.Get(StatId.InternWorkSpeed), moveSpeed = Stats.Get(StatId.InternMoveSpeed),
                    capacity = Math.Max(1, Stats.GetInt(StatId.InternCarryCapacity)), freeTrips = i < zombies,
                });
            for (int i = 0; i < diggers; i++)
                workers.Add(new Worker
                {
                    time = _settings.minionWakeSeconds,
                    digSpeed = Stats.Get(StatId.MinionDigSpeed), moveSpeed = Stats.Get(StatId.MinionMoveSpeed),
                    capacity = 1, freeTrips = true,
                });

            var loot = new List<LootDef>();
            int dug = 0;
            for (int g = 0; g < tonight.Count; g++)
            {
                var type = tonight[g];
                float distance = _settings.firstGraveDistance + g * _settings.distancePerPlot;

                // The worker who is free first takes the next grave.
                Worker w = workers[0];
                foreach (var x in workers) if (x.time < w.time) w = x;
                float finish = w.time + _settings.walkBetweenGraves / w.moveSpeed + type.digTime / Math.Max(0.01f, w.digSpeed);
                if (finish > night) continue; // nobody gets to this one in time

                w.time = finish;
                dug++;
                loot.Clear();
                roller.Roll(type, rng.Loot, loot);
                // The player (not the skeletons) also punches the grave's wooden cross apart, if it has one.
                if (w == workers[0] && type.markerLoot != null && type.markerWork > 0f)
                {
                    float punch = type.markerWork / Math.Max(0.01f, Stats.Get(StatId.HandSpeed));
                    if (w.time + punch <= night)
                    {
                        w.time += punch;
                        loot.Add(type.markerLoot);
                    }
                }
                foreach (var def in loot)
                {
                    var item = new LootItem(def);
                    if (!CarryRules.CanFit(w.used, w.count, w.capacity, item.Slots)) Deposit(w);
                    w.used += item.Slots;
                    w.count++;
                    w.stackDistance = Math.Max(w.stackDistance, distance);
                    Wallet.Add(LootValue.Evaluate(item, Stats));
                    if (CarryRules.IsFull(w.used, w.count, w.capacity)) Deposit(w);
                }
            }
            return dug;
        }

        static void Deposit(Worker w)
        {
            if (!w.freeTrips) w.time += 2f * w.stackDistance / w.moveSpeed;
            w.used = 0;
            w.count = 0;
            w.stackDistance = 0f;
        }

        /// <summary>Greedy: buy the cheapest affordable upgrade (by share of what you hold) until nothing fits.</summary>
        List<string> Shop()
        {
            var bought = new List<string>();
            for (int guard = 0; guard < 50; guard++)
            {
                UpgradeDef best = null;
                double bestShare = double.MaxValue;
                foreach (var def in _config.upgrades)
                {
                    if (def == null || Upgrades.Check(def) != PurchaseCheck.Ok) continue;
                    if (SmelterIntake.IsSmelterNode(def)) continue; // the sim models no ore
                    double share = Upgrades.NextCost(def) / Math.Max(1, Wallet.Get(def.costResource));
                    if (share < bestShare) { bestShare = share; best = def; }
                }
                if (best == null) break;
                int level = Upgrades.LevelOf(best) + 1;
                double cost = Upgrades.NextCost(best);
                Upgrades.TryPurchase(best);
                bought.Add($"{best.NameForLevel(level)} ({cost} {best.costResource})");
            }
            return bought;
        }

        public string Report()
        {
            var sb = new StringBuilder();
            sb.AppendLine($"Progression sim, seed {_settings.seed}, efficiency {_settings.efficiency:P0}");
            foreach (var r in Results)
            {
                sb.Append($"Night {r.Night,2}: dug {r.GravesDug,2}  earned {r.Earned.ToGainString(),-32}");
                sb.Append(r.Bought.Count > 0 ? $" bought {string.Join(", ", r.Bought)}" : " bought nothing");
                sb.AppendLine();
            }
            return sb.ToString();
        }
    }
}
