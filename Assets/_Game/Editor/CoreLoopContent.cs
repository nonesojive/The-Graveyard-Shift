using System;
using System.Collections.Generic;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;
using UnityEditor;

namespace GraveyardShift.EditorTools
{
    /// <summary>
    /// The upgrade web of the rebuilt core loop (2026-12-04, spec 2026-12-04-core-loop-web-design): Mana, the Grasp, Raise
    /// Dead, the Spectral tools, the manual Tools, Portal, Night, Production and the five promotion seals. Every node is
    /// single-buy, priced in Power on one log ladder by its rank (5 Power at rank 0, 60,000 at rank 5, capped at 87,000), and gated by
    /// its promotion rank. Names and descriptions are loc keys (upgrade.&lt;family&gt;.name / .desc, one pair per family).
    /// Lengths, effects, ranks and prices are a first cut, tuned by playing. "As today" chains keep the jam's stats and
    /// amounts. Called by <see cref="GreyboxSetup.CreateDefaultContent"/>, which deletes every upgrade asset not returned.
    /// </summary>
    public static class CoreLoopContent
    {
        /// <summary>Clockwise from north: the seals first (a gold spine up the middle of the north), then the areas.</summary>
        /// <summary>How many More Trees / Richer Veins nodes a forest or mine has (one unless its map round says otherwise).</summary>
        static readonly Dictionary<string, int> MoreNodeCount = new() { ["DeadwoodThicket"] = 4, ["HollowGrove"] = 4, ["OpenQuarry"] = 4, ["OldMineEntrance"] = 4 };

        static readonly TreeArea[] AreaOrder =
        {
            TreeArea.Promotion, TreeArea.Mana, TreeArea.Grasp, TreeArea.RaiseDead, TreeArea.Production, TreeArea.Land, TreeArea.Tools,
            TreeArea.Spectral, TreeArea.Portal,
        };

        /// <summary>The Power price of a node at ladder step <paramref name="v"/> (its rank plus a small lift): 5 x 12,000^(v/5), two figures.</summary>
        public static double Price(double v)
        {
            double p = 5 * Math.Pow(12000, v / 5.0);
            double mag = Math.Pow(10, Math.Floor(Math.Log10(p)) - 1);
            return Math.Round(p / mag) * mag;
        }

        /// <summary>
        /// Prices for a chain's ranks: a level that shares its rank with the one before sits a fifth of a step dearer; no
        /// node goes more than 0.4 of a step past its rank, and nothing past step 5.2, so the dearest node costs 87,000
        /// (rank 5 itself is 60,000). A chain never gets cheaper.
        /// </summary>
        static double[] Prices(int[] ranks, double lift)
        {
            var costs = new double[ranks.Length];
            double last = double.MinValue;
            for (int k = 0; k < ranks.Length; k++)
            {
                double v = ranks[k] + lift;
                if (k > 0 && ranks[k] == ranks[k - 1]) v = Math.Max(v, last + 0.2);
                v = Math.Min(Math.Min(v, ranks[k] + 0.4), 5.2);
                v = Math.Max(v, last);
                last = v;
                costs[k] = Price(v);
            }
            return costs;
        }

        static string Name(string key) => $"upgrade.{key}.name";
        static string Desc(string key) => $"upgrade.{key}.desc";

        public static List<UpgradeDef> Build(GameConfig config, UpgradeDef apprenticeship)
        {
            var all = new List<UpgradeDef> { apprenticeship };

            UpgradeBranch BranchOf(TreeArea a) => a switch
            {
                TreeArea.RaiseDead => UpgradeBranch.Minions,
                TreeArea.Tools or TreeArea.Spectral or TreeArea.Production => UpgradeBranch.Tools,
                TreeArea.Portal => UpgradeBranch.Portal,
                TreeArea.Land => UpgradeBranch.Graveyard,
                _ => UpgradeBranch.Night,
            };
            void Look(UpgradeDef[] chain, TreeArea area, string icon, NodeBadge badge, bool big)
            {
                foreach (var d in chain)
                {
                    d.area = area; d.icon = icon; d.badge = badge; d.big = big;
                    EditorUtility.SetDirty(d);
                }
            }
            // A family: one loc key pair, ranks per level, prices from the ladder.
            UpgradeDef[] C(string file, string key, TreeArea area, string icon, NodeBadge badge, int[] ranks, double lift,
                params (StatId stat, StatOp op, float value)[] mods)
            {
                var chain = GreyboxSetup.Chain(file, Name(key), Desc(key), BranchOf(area), Prices(ranks, lift), ranks, null, mods);
                Look(chain, area, icon, badge, false);
                all.AddRange(chain);
                return chain;
            }
            // A single node, usually a diamond (a big moment).
            UpgradeDef One(string file, string key, TreeArea area, string icon, NodeBadge badge, int rank, double lift, bool big,
                params (StatId stat, StatOp op, float value)[] mods)
            {
                var d = C(file, key, area, icon, badge, new[] { rank }, lift, mods)[0];
                d.big = big;
                return d;
            }
            // Named tiers (the tools): each node its own name key, one description.
            UpgradeDef[] Tiers(string file, string descKey, string[] nameKeys, TreeArea area, string icon, int[] ranks, double lift,
                params (StatId stat, StatOp op, float value)[] mods)
            {
                var names = Array.ConvertAll(nameKeys, Name);
                var chain = GreyboxSetup.Chain(file, names[0], Desc(descKey), BranchOf(area), Prices(ranks, lift), ranks, names, mods);
                Look(chain, area, icon, NodeBadge.None, true);
                all.AddRange(chain);
                return chain;
            }
            void Needs(UpgradeDef[] chain, params UpgradeDef[] reqs)
            {
                var list = new (UpgradeDef, int)[reqs.Length];
                for (int i = 0; i < reqs.Length; i++) list[i] = (reqs[i], 1);
                foreach (var d in chain) GreyboxSetup.Requires(d, list);
            }

            const StatOp Add = StatOp.Add, Pct = StatOp.PercentAdd;

            // ── Promotion: five seals, free, bought with marks; each needs the one before (the first, the centre). ──
            var seals = new UpgradeDef[5];
            for (int r = 1; r <= 5; r++)
            {
                var s = GreyboxSetup.Upgrade($"Promotion_{r}", Name("promotion"), Desc("promotion"), UpgradeBranch.Night,
                    Core.Economy.Resource.Power, 1, 0, 1f);
                s.levelNames = Array.Empty<string>();
                s.rank = r;
                s.isPromotion = true;
                s.area = TreeArea.Promotion;
                s.big = true;
                GreyboxSetup.Requires(s, (r == 1 ? apprenticeship : seals[r - 2], 1));
                seals[r - 1] = s;
                all.Add(s);
            }

            // ── Mana ──
            const TreeArea M = TreeArea.Mana;
            C("DeepWell", "deepwell", M, "glyph:mana", NodeBadge.Plus, new[] { 0, 0, 1, 2, 3, 4 }, 0, (StatId.ManaMax, Add, 25f));
            C("LeyLine", "leyline", M, "glyph:mana", NodeBadge.Speed, new[] { 1, 2, 3, 4, 5 }, 0.1, (StatId.ManaRegen, Add, 0.5f));
            C("Thrift", "thrift", M, "glyph:mana", NodeBadge.Percent, new[] { 1, 2, 3, 4, 5 }, 0.2, (StatId.ManaCostMult, Pct, -0.08f));
            C("SoulTithe", "soultithe", M, "Loot_Skull", NodeBadge.Plus, new[] { 2, 3, 4, 5 }, 0, (StatId.ManaPerDeposit, Add, 1f));

            // ── The Grasp (owned from the start; these are its boosts) ──
            const TreeArea G = TreeArea.Grasp;
            C("LongGrasp", "longgrasp", G, "glyph:hand", NodeBadge.Reach, new[] { 0, 1, 2, 3, 4 }, 0, (StatId.PullRange, Add, 1.5f));
            C("FirmGrasp", "firmgrasp", G, "glyph:hand", NodeBadge.Plus, new[] { 0, 1, 2, 3 }, 0.1, (StatId.GraspStrength, Add, 1f));
            C("SwiftGrasp", "swiftgrasp", G, "glyph:hand", NodeBadge.Speed, new[] { 0, 1, 2, 3 }, 0.2, (StatId.PullStrength, Add, 1.2f));
            C("ManyHands", "manyhands", G, "glyph:hand", NodeBadge.Plus, new[] { 1, 2, 3, 4 }, 0, (StatId.GraspMaxTargets, Add, 2f));
            C("LightTouch", "lighttouch", G, "glyph:hand", NodeBadge.Percent, new[] { 1, 2, 3, 4 }, 0.1, (StatId.GraspCost, Pct, -0.15f));
            C("QuickReflexes", "quickreflexes", G, "glyph:hand", NodeBadge.Time, new[] { 1, 2, 3, 4 }, 0.2, (StatId.GraspCooldown, Pct, -0.15f));

            // ── Production (the five stations: kiln, smelter, sawmill, nail press, coffin bench; in Power) ──
            const TreeArea P = TreeArea.Production;
            // Each station: a build diamond, a speed chain, an extra slot or work spot, and a keep node (stock stays overnight).
            var buildKiln = One("BuildKiln", "buildkiln", P, "Kiln", NodeBadge.None, 2, 0, true, (StatId.KilnBuilt, Add, 1f));
            var kilnSpeed = C("KilnSpeed", "kilnspeed", P, "Kiln", NodeBadge.Swing, new[] { 2, 3, 3 }, 0.1, (StatId.KilnSpeed, Pct, 0.35f));
            var kilnSlots = C("KilnSlots", "kilnslots", P, "Kiln", NodeBadge.Plus, new[] { 2 }, 0, (StatId.KilnSlots, Add, 1f));
            var kilnKeep = C("KilnKeep", "kilnkeep", P, "Kiln", NodeBadge.None, new[] { 2 }, 0.2, (StatId.KilnKeep, Add, 1f));
            var buildSawmill = One("BuildSawmill", "buildsawmill", P, "Sawmill", NodeBadge.None, 2, 0, true, (StatId.SawmillBuilt, Add, 1f));
            var sawmillSpeed = C("SawmillSpeed", "sawmillspeed", P, "Sawmill", NodeBadge.Speed, new[] { 2, 3, 4 }, 0.1, (StatId.SawmillSpeed, Pct, 0.30f));
            var sawmillSpots = C("SawmillSpots", "sawmillspots", P, "Sawmill", NodeBadge.Plus, new[] { 3 }, 0, (StatId.SawmillSpots, Add, 1f));
            var sawmillKeep = C("SawmillKeep", "sawmillkeep", P, "Sawmill", NodeBadge.None, new[] { 3 }, 0.2, (StatId.SawmillKeep, Add, 1f));
            var buildPress = One("BuildNailPress", "buildnailpress", P, "NailPress", NodeBadge.None, 4, 0, true, (StatId.NailPressBuilt, Add, 1f));
            var pressSpeed = C("NailPressSpeed", "nailpressspeed", P, "NailPress", NodeBadge.Speed, new[] { 4, 4, 5 }, 0.1, (StatId.NailPressSpeed, Pct, 0.30f));
            var pressSpots = C("NailPressSpots", "nailpressspots", P, "NailPress", NodeBadge.Plus, new[] { 4 }, 0, (StatId.NailPressSpots, Add, 1f));
            var pressKeep = C("NailPressKeep", "nailpresskeep", P, "NailPress", NodeBadge.None, new[] { 4 }, 0.2, (StatId.NailPressKeep, Add, 1f));
            var buildSmelter = One("BuildSmelter", "buildsmelter", P, "Smelter", NodeBadge.None, 2, 0, true, (StatId.SmelterBuilt, Add, 1f));
            var bankedCoals = C("BankedCoals", "bankedcoals", P, "IronIngot", NodeBadge.None, new[] { 2 }, 0.2, (StatId.SmelterKeep, Add, 1f));
            var bellows = C("Bellows", "bellows", P, "Smelter", NodeBadge.Swing, new[] { 2, 3, 3 }, 0.2, (StatId.SmeltSpeed, Pct, 0.35f));
            var crucible = C("SecondCrucible", "secondcrucible", P, "IronIngot", NodeBadge.Plus, new[] { 3 }, 0, (StatId.SmelterCrucibles, Add, 1f));
            var bench = One("CoffinBench", "buildbench", P, "CoffinBench", NodeBadge.None, 4, 0, true, (StatId.CoffinBenchBuilt, Add, 1f));
            var saws = C("SharperSaws", "sharpersaws", P, "CoffinBench", NodeBadge.Speed, new[] { 4, 4, 4, 5, 5 }, 0.1, (StatId.CraftSpeed, Pct, 0.3f));
            var mass = C("MassProduction", "massproduction", P, "CoffinCrate", NodeBadge.Plus, new[] { 4, 4, 5, 5, 5 }, 0.2, (StatId.CoffinsPerCraft, Add, 1f));
            var amounts = GreyboxSetup.MassProductionAmounts;
            for (int k = 0; k < mass.Length; k++)
                mass[k].modifiersPerLevel = new[] { new StatModifierSpec { stat = StatId.CoffinsPerCraft, op = Add, valuePerLevel = amounts[k] } };
            var workbench = C("SecondWorkbench", "secondworkbench", P, "CoffinBench", NodeBadge.Plus, new[] { 4 }, 0, (StatId.CoffinSpots, Add, 1f));
            var lumber = C("LumberStockpile", "lumberstockpile", P, "CoffinCrate", NodeBadge.None, new[] { 4 }, 0.2, (StatId.CoffinKeep, Add, 1f));
            Needs(kilnSpeed, buildKiln); Needs(kilnSlots, buildKiln); Needs(kilnKeep, buildKiln);
            Needs(sawmillSpeed, buildSawmill); Needs(sawmillSpots, buildSawmill); Needs(sawmillKeep, buildSawmill);
            Needs(pressSpeed, buildPress); Needs(pressSpots, buildPress); Needs(pressKeep, buildPress);
            Needs(new[] { buildSmelter }, buildKiln); // the smelter burns the kiln's charcoal
            Needs(new[] { buildPress }, buildKiln, buildSmelter); // the press makes nails from the smelter's ingots (the kiln listed too, so the layout's link to it is a requirement link)
            Needs(bankedCoals, buildSmelter); Needs(bellows, buildSmelter); Needs(crucible, buildSmelter);
            Needs(new[] { bench }, buildSawmill, buildPress); // the bench takes planks and nails
            Needs(saws, bench); Needs(mass, bench); Needs(lumber, bench);
            Needs(workbench, bench, saws[0]);

            // ── Raise Dead: one node raises Zombie Haulers; its chains; the other types further out ──
            const TreeArea R = TreeArea.RaiseDead;
            var raise = One("RaiseDead", "raisedead", R, "Zombie", NodeBadge.None, 0, 0, true, (StatId.RaiseDead, Add, 1f));
            Needs(C("GraveReach", "gravereach", R, "Zombie", NodeBadge.Reach, new[] { 0, 1, 3, 4 }, 0.1, (StatId.RaiseRange, Add, 1.5f)), raise);
            Needs(C("DarkVigor", "darkvigor", R, "Zombie", NodeBadge.Swing, new[] { 1, 2, 3, 4, 5 }, 0, (StatId.RaiseStrength, Pct, 0.06f)), raise);
            Needs(C("Legion", "legion", R, "Zombie", NodeBadge.Plus, new[] { 0, 1, 2, 3, 4, 5 }, 0.2, (StatId.RaiseCap, Add, 1f)), raise);
            Needs(C("CheapLabour", "cheaplabour", R, "Zombie", NodeBadge.Percent, new[] { 1, 2, 3, 4, 5 }, 0.1, (StatId.RaiseCost, Pct, -0.10f)), raise);
            Needs(C("RestlessDead", "restlessdead", R, "Zombie", NodeBadge.Time, new[] { 0, 2, 3, 4 }, 0.2, (StatId.RaiseCooldown, Pct, -0.15f)), raise);
            Needs(C("MassGrave", "massgrave", R, "Gravestone", NodeBadge.Plus, new[] { 1, 2, 3, 4, 5 }, 0.2, (StatId.RaiseMaxTargets, Add, 1f)), raise);
            var longShift = C("LongShift", "longshift", R, "Lantern", NodeBadge.Time, new[] { 0, 1, 2, 2, 3, 4 }, 0, (StatId.RaiseDuration, Add, 10f));
            Needs(longShift, raise);
            var contract = One("GraveyardShiftContract", "shiftcontract", R, "Coffin", NodeBadge.Time, 4, 0.4, true, (StatId.RaiseUntilClockOff, Add, 1f));
            Needs(new[] { contract }, longShift);
            // Zombie Haulers (the default type): walk and carry.
            var briskZombies = C("BriskZombies", "briskzombies", R, "Zombie", NodeBadge.Speed, new[] { 0, 1, 2 }, 0.1, (StatId.ZombieMoveSpeed, Pct, 0.15f));
            var strongBacks = C("StrongBacks", "strongbacks", R, "Zombie", NodeBadge.Plus, new[] { 0, 1, 2 }, 0, (StatId.MinionCarryCapacity, Add, 1f));
            Needs(briskZombies, raise); Needs(strongBacks, raise);
            // The other types, each its own diamond, with a walk and a work chain from its own rank up.
            (UpgradeDef type, UpgradeDef[] walk, UpgradeDef[] work) Raised(string file, string key, string icon, StatId flag, int rank,
                string walkFile, string walkKey, StatId walkStat, string workFile, string workKey, StatId workStat)
            {
                var t = One(file, key, R, icon, NodeBadge.None, rank, 0, true, (flag, Add, 1f));
                Needs(new[] { t }, raise);
                var walk = C(walkFile, walkKey, R, icon, NodeBadge.Speed, new[] { rank, rank + 1, Math.Min(5, rank + 2) }, 0.1, (walkStat, Pct, 0.15f));
                var work = C(workFile, workKey, R, icon, NodeBadge.Swing, new[] { rank, rank + 1, Math.Min(5, rank + 2) }, 0.2, (workStat, Pct, 0.15f));
                Needs(walk, t); Needs(work, t);
                return (t, walk, work);
            }
            var digger = Raised("SkeletonDigger", "skeletondigger", "Digger", StatId.RaiseDiggers, 1,
                "BriskDiggers", "briskdiggers", StatId.MinionMoveSpeed, "KeenDiggers", "keendiggers", StatId.MinionDigSpeed);
            var logger = Raised("SkeletonLogger", "skeletonlogger", "Logger", StatId.RaiseLoggers, 2,
                "BriskLoggers", "briskloggers", StatId.LoggerMoveSpeed, "KeenLoggers", "keenloggers", StatId.LoggerChopSpeed);
            var miner = Raised("SkeletonMiner", "skeletonminer", "Miner", StatId.RaiseMiners, 2,
                "BriskMiners", "briskminers", StatId.MinerMoveSpeed, "KeenMiners", "keenminers", StatId.MinerSwingSpeed);
            var carpenter = Raised("Carpenter", "skeletoncarpenter", "Carpenter", StatId.RaiseCarpenters, 4,
                "BriskCarpenters", "briskcarpenters", StatId.CarpenterMoveSpeed, "SteadyHands", "steadyhands", StatId.CarpenterWorkSpeed);
            // A carpenter works the bench: it waits for it (the in-area need listed last anchors it on the web).
            GreyboxSetup.Requires(carpenter.type, (bench, 1), (raise, 1));
            // A sawyer works the sawmill, a smith the nail press, the same way.
            var sawyer = Raised("SkeletonSawyer", "skeletonsawyer", "Sawyer", StatId.RaiseSawyers, 2,
                "BriskSawyers", "brisksawyers", StatId.SawyerMoveSpeed, "SteadySaws", "steadysaws", StatId.SawyerWorkSpeed);
            GreyboxSetup.Requires(sawyer.type, (buildSawmill, 1), (raise, 1));
            var smith = Raised("SkeletonSmith", "skeletonsmith", "Smith", StatId.RaiseSmiths, 4,
                "BriskSmiths", "brisksmiths", StatId.SmithMoveSpeed, "SteadyForge", "steadyforge", StatId.SmithWorkSpeed);
            GreyboxSetup.Requires(smith.type, (buildPress, 1), (raise, 1));
            // The Skeleton Intern comes last (owner): every other type and the first two nodes of each type's chains.
            var intern = One("SkeletonIntern", "skeletonintern", R, "Intern", NodeBadge.None, 5, 0, true, (StatId.RaiseInterns, Add, 1f));
            var internNeeds = new List<UpgradeDef> { raise, digger.type, logger.type, miner.type, carpenter.type, sawyer.type, smith.type };
            foreach (var chain in new[] { briskZombies, strongBacks, digger.walk, digger.work, logger.walk, logger.work,
                                          miner.walk, miner.work, carpenter.walk, carpenter.work, sawyer.walk, sawyer.work, smith.walk, smith.work })
            { internNeeds.Add(chain[0]); internNeeds.Add(chain[1]); }
            Needs(new[] { intern }, internNeeds.ToArray());
            // Zombies feed the stations: the Stoker the kiln and the smelter, Workshop Supply (Bench Supply) the sawmill, press and bench.
            var stoker = C("Stoker", "stoker", R, "Zombie", NodeBadge.None, new[] { 2 }, 0, (StatId.SmelterStoker, Add, 1f));
            GreyboxSetup.Requires(stoker[0], (buildKiln, 1), (raise, 1));
            var benchSupply = C("BenchSupply", "benchsupply", R, "Zombie", NodeBadge.None, new[] { 3 }, 0.1, (StatId.BenchSupply, Add, 1f));
            GreyboxSetup.Requires(benchSupply[0], (buildSawmill, 1), (raise, 1));
            // Overtime Pay (as today: +10, +15, +20, +30, +45 s of minion grace after the timer).
            var overtime = C("OvertimePay", "overtimepay", R, "Goods_Coin_Stack", NodeBadge.Time, new[] { 1, 2, 3, 4, 5 }, 0.3, (StatId.MinionOvertime, Add, 10f));
            for (int k = 0; k < overtime.Length; k++) overtime[k].modifiersPerLevel[0].valuePerLevel = GreyboxSetup.OvertimePaySeconds[k];
            Needs(overtime, raise);

            // ── Manual tools (you start with fists) and the player's body ──
            const TreeArea T = TreeArea.Tools;
            var spade = Tiers("DiggingTool", "diggingtool", new[] { "gardenspade", "woodenshovel", "ironshovel" }, T, "Shovel",
                new[] { 0, 1, 2 }, 0, (StatId.ToolTier, Add, 1f), (StatId.DigSpeed, Add, 0.5f));
            spade[0].icon = "Tool_Garden_Spade";
            var axe = Tiers("Axe", "axe", new[] { "hatchet", "woodsmansaxe", "ironaxe" }, T, "Goods_Axe",
                new[] { 0, 1, 2 }, 0.1, (StatId.AxeTier, Add, 1f), (StatId.AxeSpeed, Add, 0.5f));
            var pick = Tiers("Pickaxe", "pickaxe", new[] { "oldpick", "ironpick", "steelpick" }, T, "Tool_Pickaxe",
                new[] { 0, 1, 2 }, 0.2, (StatId.PickTier, Add, 1f), (StatId.PickSpeed, Add, 0.5f));
            foreach (var tiers in new[] { spade, axe, pick })
                for (int k = 1; k < tiers.Length; k++) GreyboxSetup.Requires(tiers[k], (tiers[k - 1], 1));
            var sharper = C("SharperShovel", "sharpershovel", T, "Shovel", NodeBadge.Swing, new[] { 0, 1, 2, 3, 4 }, 0.1, (StatId.SwingSpeed, Pct, 0.2f));
            var keener = C("KeenerEdge", "keeneredge", T, "Goods_Axe", NodeBadge.Swing, new[] { 0, 1, 2, 3, 4 }, 0.2, (StatId.AxeSwing, Pct, 0.2f));
            var temper = C("TemperedPick", "temperedpick", T, "Tool_Pickaxe", NodeBadge.Swing, new[] { 0, 1, 2, 3, 4 }, 0.3, (StatId.PickSwing, Pct, 0.2f));
            Needs(sharper, spade[0]); Needs(keener, axe[0]); Needs(temper, pick[0]);
            C("BiggerSack", "biggersack", T, "glyph:sack", NodeBadge.Plus, new[] { 0, 0, 1, 2, 3, 4 }, 0, (StatId.CarryCapacity, Add, 1f));
            C("GraveRobberBoots", "graverobberboots", T, "glyph:boot", NodeBadge.Speed, new[] { 0, 1, 2 }, 0.2, (StatId.MoveSpeed, Pct, 0.1f));
            C("SecondWind", "secondwind", T, "glyph:wind", NodeBadge.Plus, new[] { 0, 1, 2 }, 0.1, (StatId.StaminaMax, Add, 25f));
            C("SteadyBreath", "steadybreath", T, "glyph:wind", NodeBadge.Speed, new[] { 2, 3, 4 }, 0, (StatId.StaminaCost, Pct, -0.15f));

            // ── Spectral tools: each after its manual tool and that tool's first swing node; six chains of four each ──
            const TreeArea S = TreeArea.Spectral;
            void Spectral(string tool, string key, int rank, UpgradeDef manual, UpgradeDef swing, StatId owned, StatId range,
                StatId strength, StatId speed, StatId targets, StatId cost, StatId cooldown, int[][] ranks)
            {
                string icon = "Spectral_" + tool;
                var d = One("Spectral" + tool, key, S, icon, NodeBadge.None, rank, 0, true, (owned, Add, 1f));
                GreyboxSetup.Requires(d, (manual, 1), (swing, 1));
                Needs(C($"Spectral{tool}Range", key + "range", S, icon, NodeBadge.Reach, ranks[0], 0.1, (range, Add, 1.5f)), d);
                Needs(C($"Spectral{tool}Strength", key + "strength", S, icon, NodeBadge.Percent, ranks[1], 0.2, (strength, Pct, 0.2f)), d);
                Needs(C($"Spectral{tool}Speed", key + "speed", S, icon, NodeBadge.Swing, ranks[2], 0.3, (speed, Pct, 0.2f)), d);
                Needs(C($"Spectral{tool}Targets", key + "targets", S, icon, NodeBadge.Plus, ranks[3], 0.1, (targets, Add, 1f)), d);
                Needs(C($"Spectral{tool}Cost", key + "cost", S, icon, NodeBadge.Percent, ranks[4], 0.2, (cost, Pct, -0.12f)), d);
                Needs(C($"Spectral{tool}Cooldown", key + "cooldown", S, icon, NodeBadge.Time, ranks[5], 0.3, (cooldown, Pct, -0.12f)), d);
            }
            var lowSpread = new[] { new[] { 1, 2, 3, 4 }, new[] { 1, 2, 3, 5 }, new[] { 2, 3, 4, 5 }, new[] { 1, 2, 4, 5 }, new[] { 2, 3, 4, 5 }, new[] { 2, 3, 4, 5 } };
            var highSpread = new[] { new[] { 2, 3, 4, 5 }, new[] { 2, 3, 4, 5 }, new[] { 2, 3, 4, 5 }, new[] { 2, 3, 4, 5 }, new[] { 3, 4, 5, 5 }, new[] { 3, 4, 5, 5 } };
            Spectral("Shovel", "spectralshovel", 1, spade[1], sharper[0], StatId.ShovelOwned, StatId.ShovelRange, StatId.ShovelStrength,
                StatId.ShovelSpeed, StatId.ShovelMaxTargets, StatId.ShovelCost, StatId.ShovelCooldown, lowSpread);
            Spectral("Axe", "spectralaxe", 2, axe[1], keener[0], StatId.AxeOwned, StatId.AxeRange, StatId.AxeStrength,
                StatId.SpectralAxeSpeed, StatId.AxeMaxTargets, StatId.AxeCost, StatId.AxeCooldown, highSpread);
            Spectral("Pick", "spectralpick", 2, pick[1], temper[0], StatId.PickOwned, StatId.PickRange, StatId.PickStrength,
                StatId.SpectralPickSpeed, StatId.PickMaxTargets, StatId.PickCost, StatId.PickCooldown, highSpread);

            // ── Portal and Night (as today) ──
            const TreeArea O = TreeArea.Portal, N = TreeArea.Night;
            C("BoneAppetit", "boneappetit", O, "Loot_Skull", NodeBadge.Percent, new[] { 0, 1, 2, 3, 3, 4, 5 }, 0, (StatId.PowerMult_Bones, StatOp.Multiply, 1.5f));
            C("PortalPull", "portalpull", O, "PortalFrame", NodeBadge.Reach, new[] { 0, 1, 2, 4 }, 0.1, (StatId.PortalRadius, Add, 0.75f));
            C("PortalHunger", "portalhunger", O, "PortalFrame", NodeBadge.Speed, new[] { 1, 2, 3, 5 }, 0.2, (StatId.PortalSuck, Pct, 0.35f));
            var slowDawn = C("LongerNight", "slowdawn", N, "glyph:moon", NodeBadge.Time, new[] { 0, 1, 2, 3 }, 0, (StatId.NightLength, Add, 15f));
            One("NightWatchmansLedger", "ledger", N, "Lantern", NodeBadge.None, 4, 0.3, true, (StatId.LootPersists, Add, 1f));

            // ── Land (piece 4, the map): each district's Open node, its More Plots chain, Older Dead, and More Trees / Richer
            // Veins. Open nodes run in the unlock order, each needing the one before; the tools gate the forest, the first
            // quarry and the crypts. The Raise Dead, Carts and station Build nodes wait on the districts they serve. ──
            const TreeArea L = TreeArea.Land;
            DistrictDef District(string id)
            {
                var def = AssetDatabase.LoadAssetAtPath<DistrictDef>($"Assets/_Game/Data/Districts/District_{id}.asset");
                if (def == null) throw new InvalidOperationException($"District_{id}.asset is missing: run Create Default Content once more"); // loc-ok
                return def;
            }
            // id, icon, open rank, plots on unlock, plot nodes, plots per node, Older Dead rank (0 = none), More amount (0 = none).
            var districts = new (string id, string icon, int rank, int first, int plotNodes, int per, int older, int more)[]
            {
                ("PottersField", "Gravestone", 0, 12, 4, 7, 3, 0), // 40 plots: 12 open, four nodes of +7 (placeholders until the upgrade redo)
                ("SouthField", "Gravestone", 1, 12, 4, 7, 3, 0), // 40 plots, like the Potter's Field (placeholders until playtesting)
                ("DeadwoodThicket", "Tree_Dead_Large", 1, 12, 0, 0, 0, 7), // 40 trees: 12 open, four More Trees nodes of +7 (placeholders until playtesting)
                ("OpenQuarry", "Node_IronVein", 1, 12, 0, 0, 0, 7), // 40 veins: 12 open, four Richer Veins nodes of +7 (placeholders until playtesting)
                ("DrownedAcre", "Gravestone", 1, 8, 4, 5, 4, 0), // 28 plots: 8 open, four nodes of +5 (placeholders until playtesting)
                ("ProductionYard", "Kiln", 2, 1, 0, 0, 0, 0),
                ("HollowGrove", "Tree_Dead_Large", 2, 8, 0, 0, 0, 4),
                ("OldMineEntrance", "Node_IronVein", 2, 8, 0, 0, 0, 6), // 32 veins: 8 open, four Richer Veins nodes of +6 (placeholders until playtesting)
                ("ChapelRuin", "Gravestone", 2, 8, 4, 6, 4, 0), // 32 plots: 8 open, four nodes of +6; the crypt's six come last (placeholders until playtesting)
                ("OssuaryGarden", "GraveMarker_A", 3, 8, 4, 5, 4, 0), // 28 plots: 8 open, four nodes of +5 (placeholders until playtesting)
                ("FamilyTerraces", "GraveMarker_A", 3, 8, 4, 4, 0, 0), // 24 plots: 8 open (the bottom ledge), four nodes of +4, two to a ledge (placeholders until playtesting)
                ("WorkshopRow", "NailPress", 4, 1, 0, 0, 0, 0),
                ("Crypts", "Coffin", 4, 6, 3, 6, 0, 0), // 24: 6 open, three nodes of +6 (placeholders until playtesting)
                ("Mausoleums", "Coffin", 5, 4, 3, 2, 0, 0), // 10: 4 open, three nodes of +2
            };
            var opens = new Dictionary<string, UpgradeDef>();
            UpgradeDef previousOpen = null;
            foreach (var (id, icon, rank, first, plotNodes, per, older, more) in districts)
            {
                string key = id.ToLowerInvariant();
                var def = District(id);
                var open = One("Open" + id, "open" + key, L, icon, NodeBadge.None, rank, 0, true);
                open.district = def; open.districtEffect = DistrictUpgrade.Unlock; open.districtAmount = first;
                if (previousOpen != null) Needs(new[] { open }, previousOpen);
                opens[id] = open;
                previousOpen = open;
                if (plotNodes > 0)
                {
                    var ranks = new int[plotNodes];
                    for (int k = 0; k < plotNodes; k++) ranks[k] = Math.Min(5, rank + k + 1);
                    var plots = C(id + "Plots", key + "plots", L, icon, NodeBadge.Plus, ranks, 0);
                    for (int k = 0; k < plots.Length; k++)
                    {
                        plots[k].district = def; plots[k].districtEffect = DistrictUpgrade.Plots; plots[k].districtAmount = per;
                        if (k == 0) Needs(new[] { plots[k] }, open); else Needs(new[] { plots[k] }, open, plots[k - 1]);
                    }
                }
                if (older > 0)
                {
                    var tier = One(id + "OlderDead", key + "olderdead", L, icon, NodeBadge.None, older, 0, false);
                    tier.district = def; tier.districtEffect = DistrictUpgrade.Tier; tier.districtAmount = 1;
                    Needs(new[] { tier }, open);
                }
                if (more > 0)
                {
                    bool forest = def.kind == DistrictKind.Forest;
                    string file = id + (forest ? "MoreTrees" : "RicherVeins");
                    string moreKey = key + (forest ? "moretrees" : "richerveins");
                    int count = MoreNodeCount.TryGetValue(id, out var c) ? c : 1;
                    if (count == 1)
                    {
                        var extra = One(file, moreKey, L, icon, NodeBadge.Plus, rank + 1, 0, false);
                        extra.district = def; extra.districtEffect = DistrictUpgrade.Nodes; extra.districtAmount = more;
                        Needs(new[] { extra }, open);
                    }
                    else
                    {
                        // A chain like the grave districts' Plots nodes, one rank apart from the next rank up (capped at 5).
                        var ranks = new int[count];
                        for (int k = 0; k < count; k++) ranks[k] = Math.Min(5, rank + k + 1);
                        var extras = C(file, moreKey, L, icon, NodeBadge.Plus, ranks, 0);
                        for (int k = 0; k < extras.Length; k++)
                        {
                            extras[k].district = def; extras[k].districtEffect = DistrictUpgrade.Nodes; extras[k].districtAmount = more;
                            if (k == 0) Needs(new[] { extras[k] }, open); else Needs(new[] { extras[k] }, open, extras[k - 1]);
                        }
                    }
                }
            }
            // The tools gate the districts that need them: the hatchet the first forest, the old pick the first quarry, the iron pick the crypts.
            GreyboxSetup.AlsoRequires(opens["DeadwoodThicket"], (axe[0], 1));
            GreyboxSetup.AlsoRequires(opens["OpenQuarry"], (pick[0], 1));
            GreyboxSetup.AlsoRequires(opens["Crypts"], (pick[1], 1));
            // Raise Dead wants the first graveyard district open; the stations want theirs.
            GreyboxSetup.AlsoRequires(raise, (opens["PottersField"], 1));
            foreach (var station in new[] { buildKiln, buildSawmill, buildSmelter }) GreyboxSetup.AlsoRequires(station, (opens["ProductionYard"], 1));
            foreach (var station in new[] { buildPress, bench }) GreyboxSetup.AlsoRequires(station, (opens["WorkshopRow"], 1));
            // The carts (Portal area): capacity and speed, three nodes each, once Potter's Field is open.
            Needs(C("BiggerCarts", "biggercarts", O, "CoffinCrate", NodeBadge.Plus, new[] { 1, 2, 3 }, 0, (StatId.CartCapacity, Add, 6f)), opens["PottersField"]);
            Needs(C("FasterCarts", "fastercarts", O, "glyph:boot", NodeBadge.Speed, new[] { 1, 2, 3 }, 0, (StatId.CartSpeed, Add, 2f)), opens["PottersField"]);

            foreach (var d in all) EditorUtility.SetDirty(d);

            // ── The web ──
            GreyboxSetup.WireTheWeb(apprenticeship, all, AreaOrder,
                minRing: new Dictionary<TreeArea, int> { [TreeArea.Production] = 3, [TreeArea.Spectral] = 3 },
                familyWeight: null,
                gates: new Dictionary<TreeArea, UpgradeDef> { [TreeArea.Production] = opens["ProductionYard"], [TreeArea.Spectral] = spade[1] },
                // Night (five nodes) is too thin for a sector of its own: it shares the Portal's and keeps its colour.
                layoutArea: new Dictionary<TreeArea, TreeArea> { [TreeArea.Night] = TreeArea.Portal });
            return all;
        }
    }
}
