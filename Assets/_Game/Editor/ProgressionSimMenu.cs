using System.IO;
using System.Linq;
using System.Text;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Progression;
using UnityEditor;
using UnityEngine;

namespace GraveyardShift.EditorTools
{
    /// <summary>Runs the progression bench on the real content and writes Docs/progression_sim.txt.</summary>
    public static class ProgressionSimMenu
    {
        [MenuItem("Graveyard Shift/Dev/Run Progression Sim", priority = 101)]
        public static void RunMenu() => Debug.Log(Run(3));

        /// <summary>
        /// Batch: <c>-executeMethod GraveyardShift.EditorTools.ProgressionSimMenu.BatchLongRun [-simNights N] [-simSeeds S] [-simOut file]</c>.
        /// Plays N nights per seed and writes one line per night (graves dug, night length and overtime, minutes played so
        /// far on <see cref="SimPacing"/>'s clock, lifetime Power against the win threshold, nodes owned, loot lost).
        /// </summary>
        public static void BatchLongRun()
        {
            var args = System.Environment.GetCommandLineArgs();
            string Arg(string name, string fallback)
            {
                int i = System.Array.IndexOf(args, name);
                return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
            }
            int nights = int.Parse(Arg("-simNights", "120"));
            int seeds = int.Parse(Arg("-simSeeds", "3"));
            bool demo = System.Array.IndexOf(args, "-simDemo") >= 0;
            string output = Arg("-simOut", "Docs/progression_long.txt");
            File.WriteAllText(output, LongRun(nights, seeds, demo));
            Debug.Log($"[ProgressionSim] long run written to {Path.GetFullPath(output)}");
        }

        /// <summary>
        /// Batch, for the balance pass: rewrites the content (<see cref="GreyboxSetup.CreateDefaultContent"/>; the
        /// scene-written fields such as <c>GameConfig.yardTrees</c> keep what the last scene build wrote), then writes
        /// both editions' long runs and a node price table.
        /// <c>-executeMethod GraveyardShift.EditorTools.ProgressionSimMenu.BatchTune -simNights N -simSeeds S -simOut prefix [-simVerbose]</c>
        /// writes prefix_full.txt, prefix_demo.txt and prefix_nodes.txt.
        /// </summary>
        public static void BatchTune()
        {
            var args = System.Environment.GetCommandLineArgs();
            string Arg(string name, string fallback)
            {
                int i = System.Array.IndexOf(args, name);
                return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
            }
            int nights = int.Parse(Arg("-simNights", "150"));
            int seeds = int.Parse(Arg("-simSeeds", "10"));
            bool verbose = System.Array.IndexOf(args, "-simVerbose") >= 0;
            string prefix = Arg("-simOut", "Temp/tune");
            var config = GreyboxSetup.CreateDefaultContent();
            var nodes = new StringBuilder();
            var probe = new UpgradeService(new Core.Stats.StatSheet(), new Core.Economy.Wallet(), EditionCap.For(EditionKind.Demo, config));
            foreach (var u in config.upgrades)
                if (u != null) nodes.AppendLine($"{u.name,-44} {u.costResource,-6} {u.baseCost,10:0} {(probe.InEdition(u) ? "demo" : "")}");
            File.WriteAllText(prefix + "_nodes.txt", nodes.ToString());
            File.WriteAllText(prefix + "_full.txt", LongRun(nights, seeds, false, verbose));
            File.WriteAllText(prefix + "_demo.txt", LongRun(nights, seeds, true, verbose));
            Debug.Log($"[ProgressionSim] tune runs written to {Path.GetFullPath(prefix)}_*.txt");
        }

        /// <summary>Seconds a day costs a real player (walk down, mailman, shop, walk up) on top of the night timer.</summary>
        public const float DayOverheadSeconds = SimPacing.DayOverheadSeconds;

        /// <summary>
        /// A second, more honest clock (balance pass fix round 1): each purchase also costs this many seconds at the
        /// counter, on top of <see cref="DayOverheadSeconds"/>. Reported beside the plan's 45 s convention, which the
        /// targets and tests keep using.
        /// </summary>
        public const float PurchaseSeconds = 3f;

        /// <summary>Minutes the summary reports lifetime Power and nodes owned at (the last night ending by then).</summary>
        public static readonly float[] SummaryMinutes = { 20f, 60f, 120f };

        /// <summary>Minutes the contract line reports coffins shipped at (the last night ending by then; Task 7).</summary>
        public static readonly float[] ContractMinutes = { 120f, 180f, 240f, 300f, 360f };

        /// <summary>
        /// The long-run report. The win, the end (tree owned / demo end), the longest dry stretch, the sellable count
        /// and the overtime come from <see cref="SimPacing.Analyze"/>, the same definition the pacing tests use; only
        /// the per-night text, the @-minute summary and the second clock (<see cref="PurchaseSeconds"/>) live here.
        /// </summary>
        public static string LongRun(int nights, int seeds, bool demo = false, bool verbose = false)
        {
            var config = AssetDatabase.LoadAssetAtPath<GameConfig>("Assets/_Game/Data/GameConfig.asset");
            var sb = new StringBuilder();
            sb.AppendLine($"Long run{(demo ? " (browser demo)" : "")}: {nights} nights, win at {config.contractTarget:N0} coffins shipped, " +
                          $"a night = timer + overtime (cap {ProgressionSim.DefaultOvertimeCap:0} s) + {DayOverheadSeconds} s per day + {SimPacing.OrientationSeconds} s stair-top countdown");
            var power = new System.Collections.Generic.List<double>[SummaryMinutes.Length];
            var owned = new System.Collections.Generic.List<double>[SummaryMinutes.Length];
            for (int i = 0; i < SummaryMinutes.Length; i++) { power[i] = new(); owned[i] = new(); }
            var wins = new System.Collections.Generic.List<double>();
            var outs = new System.Collections.Generic.List<double>();
            var dries = new System.Collections.Generic.List<double>();
            var winsShop = new System.Collections.Generic.List<double>();
            var outsShop = new System.Collections.Generic.List<double>();
            var overtimes = new System.Collections.Generic.List<double>();
            var lostShares = new System.Collections.Generic.List<double>();
            var busiest = new System.Collections.Generic.List<double>();
            var n1Graves = new System.Collections.Generic.List<double>();
            var n1Crosses = new System.Collections.Generic.List<double>();
            var ownedAtWin = new System.Collections.Generic.List<double>();
            var overtimeShares = new System.Collections.Generic.List<double>(); // overtime minutes / minutes to the win (demo: its end)
            var summary = new StringBuilder();
            var contractLines = new StringBuilder();
            var gaps = new System.Collections.Generic.List<double>();
            var contractAt = new System.Collections.Generic.List<double>[ContractMinutes.Length];
            for (int i = 0; i < ContractMinutes.Length; i++) contractAt[i] = new();
            var districtNights = new System.Collections.Generic.List<double>();
            var districtMinutes = new System.Collections.Generic.List<double>();
            for (ulong seed = 1; seed <= (ulong)seeds; seed++)
            {
                var settings = ProgressionSim.Settings.Default;
                settings.seed = seed;
                settings.nights = nights;
                if (demo) settings.edition = EditionKind.Demo;
                var sim = new ProgressionSim(config, settings);
                sim.Run();
                var pace = SimPacing.Analyze(sim, config, demo);
                bool won = pace.WinNight > 0, ranOut = pace.EndNight > 0;
                sb.AppendLine($"Seed {seed}");
                double minutes = 0, shopMinutes = 0; // shopMinutes: with PurchaseSeconds per node bought
                double winAtShop = -1, outAtShop = -1;
                var at = new (double power, int owned)[SummaryMinutes.Length];
                var coffinsAt = new long[ContractMinutes.Length];
                var lastBought = new System.Collections.Generic.List<string>(); // the last nodes bought, up to the whole tree
                var benchAt = new System.Collections.Generic.List<string>();    // when each coffin node was bought
                int firstDistrictNight = -1; // the night whose day bought the first district's Open node (mid-game pacing)
                double firstDistrictMinute = -1;
                foreach (var r in sim.Results)
                {
                    minutes += SimPacing.NightMinutes(r);
                    if (firstDistrictNight < 0)
                        foreach (var id in r.BoughtIds)
                            if (id.StartsWith("Upgrade_District_") && id.IndexOf('_', "Upgrade_District_".Length) < 0)
                            { firstDistrictNight = r.Night; firstDistrictMinute = minutes; break; }
                    if (!ranOut || r.Night <= pace.EndNight)
                        foreach (var id in r.BoughtIds)
                        {
                            lastBought.Add(id.Replace("Upgrade_", ""));
                            if (lastBought.Count > 5) lastBought.RemoveAt(0);
                            if (id.Contains("MassProduction") || id.Contains("Carpenter") || id.Contains("CoffinBench") || id.Contains("SecondWorkbench") || id.Contains("BenchSupply"))
                                benchAt.Add($"{id.Replace("Upgrade_", "")}@{minutes:0}");
                        }
                    shopMinutes += SimPacing.NightMinutes(r) + PurchaseSeconds * r.Bought.Count / 60.0;
                    for (int i = 0; i < SummaryMinutes.Length; i++)
                        if (minutes <= SummaryMinutes[i]) at[i] = (r.LifetimePower, r.Owned);
                    for (int i = 0; i < ContractMinutes.Length; i++)
                        if (minutes <= ContractMinutes[i]) coffinsAt[i] = r.Contract;
                    sb.AppendLine($"  night {r.Night,3}  dug {r.GravesDug,3}  crosses {r.CrossesBroken,2}  bought {r.Bought.Count,2}  night {r.NightSeconds,5:0}s +{r.OvertimeSeconds,3:0}s overtime  t {minutes,6:0.0} min  contract {r.Contract,6:N0} (+{r.CoffinsMade} made)  lifetime Power {r.LifetimePower,12:N0}  owned {r.Owned,3}  earned {r.Earned.ToGainString()}" +
                                  $"  trees {r.TreesFelled} (+{r.WoodFromTrees:0} Wood)  ore {r.OreMined} (+{r.MetalFromOre:0} Metal, {r.IngotsSmelted} ingots)  lost {r.LootLost} ({r.PowerLost:0} Power)" + (r.LootKept > 0 ? $"  kept {r.LootKept} ({r.PowerKept:0} Power)" : ""));
                    if (verbose) sb.AppendLine($"    exact earned {r.Earned.power:0.#} {r.Earned.metal:0.#} {r.Earned.wood:0.#} t {minutes:0.00}");
                    if (verbose && r.Bought.Count > 0) sb.AppendLine($"    bought {string.Join(", ", r.Bought)}");
                    if (verbose && r.BoughtIds.Count > 0) sb.AppendLine($"    ids {string.Join(" ", r.BoughtIds)}");
                    if (r.Night == pace.WinNight)
                    {
                        winAtShop = shopMinutes;
                        sb.AppendLine($"  WIN at night {r.Night}, {pace.WinMinute:0.0} min ({shopMinutes:0.0} min with {PurchaseSeconds:0} s a purchase)");
                    }
                    if (r.Night == pace.EndNight)
                    {
                        outAtShop = shopMinutes;
                        sb.AppendLine($"  {(demo ? "DEMO END" : "TREE OWNED")}: all {pace.Sellable} nodes owned at night {r.Night}, {pace.EndMinute:0.0} min ({shopMinutes:0.0} min with {PurchaseSeconds:0} s a purchase)");
                    }
                }
                if (!won) sb.AppendLine($"  no win in {nights} nights ({minutes:0.0} min)");
                var never = new System.Collections.Generic.List<string>();
                foreach (var u in config.upgrades)
                    if (u != null && sim.Upgrades.InEdition(u) && sim.Upgrades.LevelOf(u) == 0) never.Add(u.name);
                sb.AppendLine($"  never bought ({never.Count} of {pace.Sellable}): {(never.Count > 0 ? string.Join(", ", never) : "none")}");

                double lostShare = pace.PowerLost / System.Math.Max(1.0, pace.PowerLost + pace.PowerEarned);
                for (int i = 0; i < SummaryMinutes.Length; i++) { power[i].Add(at[i].power); owned[i].Add(at[i].owned); }
                if (won) { wins.Add(pace.WinMinute); winsShop.Add(winAtShop); }
                if (ranOut) { outs.Add(pace.EndMinute); outsShop.Add(outAtShop); }
                dries.Add(pace.LongestDry);
                overtimes.Add(pace.OvertimeMinutes);
                lostShares.Add(lostShare);
                busiest.Add(pace.BusiestDay);
                n1Graves.Add(pace.Night1Graves);
                n1Crosses.Add(pace.Night1Crosses);
                if (won) ownedAtWin.Add(pace.OwnedAtWin);
                double upTo = demo ? pace.EndMinute : pace.WinMinute;
                if (upTo > 0) overtimeShares.Add(pace.OvertimeMinutes / upTo);
                double gap = won && ranOut ? pace.WinMinute - pace.AllOwnedMinute : double.NaN;
                if (!double.IsNaN(gap)) gaps.Add(gap);
                for (int i = 0; i < ContractMinutes.Length; i++) contractAt[i].Add(coffinsAt[i]);
                contractLines.Append($"  contract seed {seed,2}: win {(won ? pace.WinMinute.ToString("0.0") : "none")} all-owned {(ranOut ? pace.AllOwnedMinute.ToString("0.0") : "never")} gap {(double.IsNaN(gap) ? "-" : gap.ToString("0.0"))} dry {pace.LongestDry} busiest {pace.BusiestDay}");
                for (int i = 0; i < ContractMinutes.Length; i++) contractLines.Append($" @{ContractMinutes[i]:0} {coffinsAt[i]}");
                contractLines.Append($" first-district night {firstDistrictNight} ({firstDistrictMinute:0.0} min)");
                if (firstDistrictNight > 0) { districtNights.Add(firstDistrictNight); districtMinutes.Add(firstDistrictMinute); }
                if (won && pace.UnownedAtWin.Count > 0) contractLines.Append($" unowned-at-win {string.Join(",", pace.UnownedAtWin)}");
                contractLines.AppendLine();
                if (verbose) contractLines.AppendLine($"    last bought {string.Join(" ", lastBought)}; bench nodes {string.Join(" ", benchAt)}");
                summary.Append($"  seed {seed,2}: win {(won ? $"{pace.WinMinute:0.0} min" : "none"),-10} all owned {(ranOut ? $"{pace.EndMinute:0.0} min" : "no"),-10}");
                for (int i = 0; i < SummaryMinutes.Length; i++) summary.Append($"  @{SummaryMinutes[i]:0}m {at[i].power,12:N0} Power {at[i].owned,3} owned");
                summary.AppendLine($"  never bought {never.Count}  night 1 {pace.Night1Graves} graves {pace.Night1Crosses} crosses  busiest day after night 3 {pace.BusiestDay}  owned at win {(won ? pace.OwnedAtWin.ToString() : "-")}  longest dry {pace.LongestDry} nights  overtime {pace.OvertimeMinutes:0.0} min  Power lost {lostShare:P1}" +
                                   $"  (with {PurchaseSeconds:0} s a purchase: win {(won ? $"{winAtShop:0.0} min" : "none")}, all owned {(ranOut ? $"{outAtShop:0.0} min" : "no")})");
            }

            sb.AppendLine();
            sb.AppendLine("Summary (per seed; values at a minute are after the last night that ends by then; overtime and Power lost are up to the win, the demo's up to its end)");
            sb.Append(summary);
            sb.Append("  median:");
            sb.Append($" win {(wins.Count > 0 ? $"{Median(wins):0.0} min ({wins.Count}/{seeds} won, max {wins.Max():0.0})" : $"none (0/{seeds})")};");
            sb.Append($" all owned {(outs.Count > 0 ? $"{Median(outs):0.0} min ({outs.Count}/{seeds})" : $"never (0/{seeds})")}");
            for (int i = 0; i < SummaryMinutes.Length; i++)
                sb.Append($"; @{SummaryMinutes[i]:0}m {Median(power[i]):N0} Power, {Median(owned[i]):0} owned");
            sb.Append($"; longest dry {Median(dries):0} nights (max {(dries.Count > 0 ? dries.Max() : 0):0})");
            sb.Append($"; overtime {Median(overtimes):0.0} min ({Median(overtimeShares):P1} of the minutes); Power lost {Median(lostShares):P1}");
            sb.Append($"; night 1 {n1Graves.Average():0.00} graves, {n1Crosses.Average():0.00} crosses (mean); busiest day after night 3 {Median(busiest):0} (max {(busiest.Count > 0 ? busiest.Max() : 0):0})");
            sb.Append($"; owned at win {(ownedAtWin.Count > 0 ? Median(ownedAtWin).ToString("0") : "-")}");
            sb.AppendLine();
            sb.AppendLine("Contract (per seed: minutes, win - all owned, longest dry, busiest day after night 3, coffins shipped at each minute)");
            sb.Append(contractLines);
            sb.Append($"  contract median: win {(wins.Count > 0 ? Median(wins).ToString("0.0") : "-")} (range {(wins.Count > 0 ? wins.Min().ToString("0.0") : "-")}-{(wins.Count > 0 ? wins.Max().ToString("0.0") : "-")})" +
                      $" all-owned {(outs.Count > 0 ? Median(outs).ToString("0.0") : "-")} gap {(gaps.Count > 0 ? Median(gaps).ToString("0.0") : "-")} (range {(gaps.Count > 0 ? gaps.Min().ToString("0.0") : "-")}..{(gaps.Count > 0 ? gaps.Max().ToString("0.0") : "-")})" +
                      $" dry max {(dries.Count > 0 ? dries.Max() : 0):0} busiest max {(busiest.Count > 0 ? busiest.Max() : 0):0} overtime {Median(overtimeShares):P1} lost {Median(lostShares):P1}");
            for (int i = 0; i < ContractMinutes.Length; i++) sb.Append($" @{ContractMinutes[i]:0} {Median(contractAt[i]):0}");
            if (districtNights.Count > 0)
                sb.Append($" first-district night {Median(districtNights):0.#} (range {districtNights.Min():0}-{districtNights.Max():0}, {Median(districtMinutes):0.0} min)");
            sb.AppendLine();
            sb.AppendLine($"  median with {PurchaseSeconds:0} s a purchase: win {(winsShop.Count > 0 ? $"{Median(winsShop):0.0} min (max {winsShop.Max():0.0})" : "none")};" +
                          $" all owned {(outsShop.Count > 0 ? $"{Median(outsShop):0.0} min (max {outsShop.Max():0.0})" : "never")}");
            return sb.ToString();
        }

        static double Median(System.Collections.Generic.List<double> values) => SimPacing.Median(values);

        // ───────────────────────────── persona sims (playtest bots, Task 3) ─────────────────────────────

        [System.Serializable]
        sealed class PersonaProfile
        {
            public string id, name, edition, gameMinutesTarget;
            public int nights;
            public bool untilWin;
            public PersonaKnobs bot = new();
        }

        [System.Serializable]
        sealed class PersonaKnobs
        {
            public float skill = 0.7f, wasteSeconds, exploreRate;
            public string targetPolicy = "nearest", carryPolicy = "depositWhenFull", overtimePolicy = "leaveAtTimer", shopPolicy = "cheapest";
            public string[] branchPriority = new string[0];
            public int seed = 1;
        }

        /// <summary>
        /// Batch: <c>-executeMethod GraveyardShift.EditorTools.ProgressionSimMenu.BatchPersonaSims [-simSeeds 10] -quit</c>.
        /// For every profile in Docs/playtest/profiles (ids starting with _ are skipped), runs the sim with the persona's
        /// edition, shop policy (PersonaShop), clock-off policy and efficiency (PersonaSim) over seeds 1..N, for the
        /// profile's nights (or until the win, at most 300 nights) cut at its gameMinutesTarget, and writes
        /// Docs/playtest/2026-11-21/&lt;id&gt;/sim.txt: what the sim can't model, medians, and seed 1's first ten days.
        /// </summary>
        public static void BatchPersonaSims()
        {
            var args = System.Environment.GetCommandLineArgs();
            int i0 = System.Array.IndexOf(args, "-simSeeds");
            int seeds = i0 >= 0 && i0 + 1 < args.Length ? int.Parse(args[i0 + 1]) : 10;
            var config = AssetDatabase.LoadAssetAtPath<GameConfig>("Assets/_Game/Data/GameConfig.asset");
            var written = new System.Collections.Generic.List<string>();
            foreach (var path in Directory.GetFiles("Docs/playtest/profiles", "*.json").OrderBy(p => p))
            {
                var p = JsonUtility.FromJson<PersonaProfile>(File.ReadAllText(path));
                if (string.IsNullOrEmpty(p.id)) p.id = Path.GetFileNameWithoutExtension(path);
                if (p.id.StartsWith("_")) continue;
                var dir = Path.Combine("Docs/playtest/2026-11-21", p.id);
                Directory.CreateDirectory(dir);
                File.WriteAllText(Path.Combine(dir, "sim.txt"), PersonaReport(p, config, seeds));
                written.Add(p.id);
            }
            Debug.Log($"[ProgressionSim] persona sims written for {written.Count} profiles: {string.Join(", ", written)}");
        }

        static string PersonaReport(PersonaProfile p, GameConfig config, int seeds)
        {
            bool demo = !string.Equals(p.edition, "full", System.StringComparison.OrdinalIgnoreCase);
            int nights = p.nights > 0 ? p.nights : 300;
            float minutesCap = 0f;
            if (!string.IsNullOrWhiteSpace(p.gameMinutesTarget))
                float.TryParse(p.gameMinutesTarget.Split('-').Last().Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out minutesCap);
            var b = p.bot ?? new PersonaKnobs();
            var sb = new StringBuilder();
            sb.AppendLine($"Persona sim: {p.name} ({p.id}), {(demo ? "browser demo" : "full game")}, seeds 1-{seeds}");
            sb.AppendLine($"Policies: shop {b.shopPolicy} (order {string.Join(" > ", b.branchPriority ?? new string[0])}), clock-off {b.overtimePolicy}, skill {b.skill}, waste {b.wasteSeconds} s/min");
            sb.AppendLine($"Length: {(p.untilWin ? "until the win (at most 300 nights)" : $"{nights} nights")}{(minutesCap > 0 ? $", cut at {minutesCap:0} min (gameMinutesTarget {p.gameMinutesTarget})" : "")}; minutes on SimPacing's clock (timer + overtime + 45 s a day)");
            PersonaSim.Mapping(b.targetPolicy, b.carryPolicy, b.shopPolicy, b.exploreRate, b.overtimePolicy, b.skill, b.wasteSeconds, out var flags, out var notes);
            if (flags.Count == 0) sb.AppendLine("Maps cleanly onto the sim (shop, clock-off and edition as the bot plays them).");
            else
            {
                sb.AppendLine("DOES NOT MAP CLEANLY onto the sim (these change outcomes):");
                foreach (var l in flags) sb.AppendLine("  - " + l);
            }
            sb.AppendLine("Notes (time only):");
            foreach (var l in notes) sb.AppendLine("  - " + l);
            sb.AppendLine();

            var win = new System.Collections.Generic.List<double>();
            var end = new System.Collections.Generic.List<double>();
            var busiest = new System.Collections.Generic.List<double>();
            var dry = new System.Collections.Generic.List<double>();
            var owned = new System.Collections.Generic.List<double>();
            var played = new System.Collections.Generic.List<double>();
            var power = new System.Collections.Generic.List<double>();
            var perSeed = new StringBuilder();
            System.Collections.Generic.List<string> reasons1 = null;
            ProgressionSim sim1 = null;
            for (int seed = 1; seed <= seeds; seed++)
            {
                var settings = PersonaSim.Settings(demo, nights, (ulong)seed, b.overtimePolicy, b.skill, b.wasteSeconds);
                var reasons = new System.Collections.Generic.List<string>();
                settings.shopPicker = PersonaSim.Picker(new PersonaShop(b.shopPolicy, b.branchPriority, b.seed + seed), config, reasons);
                var sim = new ProgressionSim(config, settings);
                sim.Run();
                // Cut at the persona's minutes (the night that crosses it is the last played).
                double minutes = 0;
                int keep = sim.Results.Count;
                for (int n = 0; n < sim.Results.Count; n++)
                {
                    minutes += SimPacing.NightMinutes(sim.Results[n]);
                    if (minutesCap > 0 && minutes >= minutesCap) { keep = n + 1; break; }
                }
                var pace = SimPacing.Analyze(sim, config, demo);
                if (p.untilWin && pace.WinNight > 0) keep = System.Math.Min(keep, pace.WinNight);
                if (keep < sim.Results.Count) sim.Results.RemoveRange(keep, sim.Results.Count - keep);
                pace = SimPacing.Analyze(sim, config, demo);
                double total = sim.Results.Sum(r => SimPacing.NightMinutes(r));
                var last = sim.Results.Count > 0 ? sim.Results[sim.Results.Count - 1] : default;
                if (pace.WinNight > 0) win.Add(pace.WinMinute);
                if (pace.EndNight > 0) end.Add(pace.EndMinute);
                busiest.Add(pace.BusiestDay);
                dry.Add(pace.LongestDry);
                owned.Add(last.Owned);
                played.Add(total);
                power.Add(last.LifetimePower);
                perSeed.AppendLine($"  seed {seed,2}: {sim.Results.Count,3} nights, {total,6:0.0} min, owned {last.Owned,3} of {pace.Sellable}, lifetime Power {last.LifetimePower,9:N0}" +
                                   $"  win {(pace.WinNight > 0 ? $"{pace.WinMinute:0.0} min" : "-")}  all owned {(pace.EndNight > 0 ? $"{pace.EndMinute:0.0} min" : "-")}  busiest day {pace.BusiestDay}  longest dry {pace.LongestDry}");
                int randomStops = reasons.Count(x => x.Contains(": stop: random: stopped"));
                if (b.shopPolicy == "random") perSeed.AppendLine($"           random-stop days (the shopper chose to stop): {randomStops}");
                if (seed == 1) { reasons1 = reasons; sim1 = sim; }
            }
            string M(System.Collections.Generic.List<double> l, string fmt) => l.Count > 0 ? Median(l).ToString(fmt) : "-";
            sb.AppendLine("Medians");
            sb.AppendLine($"  {(demo ? "demo end (every demo node owned)" : "win")}: {(demo ? (end.Count > 0 ? $"{Median(end):0.0} min ({end.Count}/{seeds} seeds)" : $"not reached (0/{seeds})") : (win.Count > 0 ? $"{Median(win):0.0} min ({win.Count}/{seeds} seeds)" : $"not reached (0/{seeds})"))}");
            if (!demo) sb.AppendLine($"  whole tree owned: {(end.Count > 0 ? $"{Median(end):0.0} min ({end.Count}/{seeds})" : $"not reached (0/{seeds})")}");
            sb.AppendLine($"  minutes played: {M(played, "0.0")}; nodes owned at the end: {M(owned, "0")}; lifetime Power: {M(power, "N0")}");
            sb.AppendLine($"  busiest day after night 3: {M(busiest, "0")} nodes (max {(busiest.Count > 0 ? busiest.Max() : 0):0}); longest dry stretch: {M(dry, "0")} nights (max {(dry.Count > 0 ? dry.Max() : 0):0})");
            sb.AppendLine();
            sb.AppendLine("Per seed");
            sb.Append(perSeed);
            sb.AppendLine();
            sb.AppendLine("Seed 1, the first ten days (bought the day after each night)");
            if (sim1 != null)
                foreach (var r in sim1.Results.Take(10))
                {
                    bool randomStop = reasons1 != null && reasons1.Any(x => x.StartsWith($"day {r.Night}: stop: random: stopped"));
                    sb.AppendLine($"  night {r.Night,2} ({r.NightSeconds:0}s +{r.OvertimeSeconds:0}s overtime, dug {r.GravesDug}, earned {r.Earned.ToGainString()}): {(r.Bought.Count > 0 ? string.Join(", ", r.Bought) : "nothing")}{(randomStop ? "  [random stop]" : "")}");
                }
            if (reasons1 != null && reasons1.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("Seed 1, the shopper's reasons (first 30 decisions)");
                foreach (var r in reasons1.Take(30)) sb.AppendLine("  " + r);
            }
            return sb.ToString();
        }

        public static string Run(int seeds)
        {
            var config = AssetDatabase.LoadAssetAtPath<GameConfig>("Assets/_Game/Data/GameConfig.asset");
            var sb = new StringBuilder();
            for (ulong seed = 1; seed <= (ulong)seeds; seed++)
            {
                var settings = ProgressionSim.Settings.Default;
                settings.seed = seed;
                var sim = new ProgressionSim(config, settings);
                sim.Run();
                sb.AppendLine(sim.Report());
            }
            File.WriteAllText("Docs/progression_sim.txt", sb.ToString());
            return sb.ToString();
        }
    }
}
