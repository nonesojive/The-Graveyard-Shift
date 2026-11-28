using System.IO;
using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;
using GraveyardShift.Core.Map;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Districts;
using GraveyardShift.Gameplay.Minions;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.UI;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace GraveyardShift.EditorTools
{
    /// <summary>
    /// One-click greybox setup. Both commands are idempotent-ish: content creation skips
    /// assets that already exist; the scene builder overwrites the greybox scene.
    /// </summary>
    public static class GreyboxSetup
    {
        const string DataRoot = "Assets/_Game/Data";
        /// <summary>The portal's deposit point sits this far south of the yard's north wall.</summary>
        public const float PortalApronDepth = 3.5f;
        const string ScenePath = "Assets/_Game/Scenes/Graveyard.unity";
        const string InputActionsPath = "Assets/InputSystem_Actions.inputactions";

        // ───────────────────────────── Content ─────────────────────────────

        /// <summary>Seconds of work at speed 1 to break a plain or family-plot headstone (three Old Pick blows).</summary>
        public const float HeadstoneWork = 2.8f;

        [MenuItem("Graveyard Shift/Create Default Content", priority = 0)]
        public static GameConfig CreateDefaultContent()
        {
            EnsureFolder($"{DataRoot}/Loot");
            EnsureFolder($"{DataRoot}/Graves");
            EnsureFolder($"{DataRoot}/Upgrades");

            // Remains: every grave holds exactly one. Fresher and more intact pays more Power and takes more room.
            var bone = Loot("Bones", "Bone", LootKind.Remains, 1, 0.25f, new Color(0.93f, 0.9f, 0.8f), (Resource.Power, 1));
            var partial = Loot("PartialSkeleton", "Partial Skeleton", LootKind.Remains, 2, 0.35f, new Color(0.88f, 0.84f, 0.72f), (Resource.Power, 3));
            var skeleton = Loot("FullSkeleton", "Full Skeleton", LootKind.Remains, 3, 0.35f, new Color(0.95f, 0.93f, 0.85f), (Resource.Power, 8));
            var rotted = Loot("HalfRottedCorpse", "Half-Rotted Corpse", LootKind.Remains, 4, 0.4f, new Color(0.55f, 0.6f, 0.42f), (Resource.Power, 20));
            var fresh = Loot("FreshCorpse", "Fresh Corpse", LootKind.Remains, 5, 0.45f, new Color(0.62f, 0.72f, 0.5f), (Resource.Power, 50));

            // Grave goods: Metal and Wood (the Cursed Trinket is a rare bit of Power for the Necromancer's magic).
            // Coins, helmets, armour and swords arrive with the goods art batch.
            var tooth = Loot("GoldTooth", "Gold Tooth", LootKind.Goods, 1, 0.25f, new Color(1f, 0.8f, 0.2f), (Resource.Metal, 3));
            // Display names say "grave marker", not "cross" (owner, 2026-11-27); the asset ids stay (saves, tests).
            var cross = Loot("WoodenCross", "Wooden Grave Marker",LootKind.Goods, 1, 0.3f, new Color(0.45f, 0.3f, 0.2f), (Resource.Wood, 3));
            var oldLantern = Loot("OldLantern", "Old Lantern", LootKind.Goods, 1, 0.3f, new Color(0.6f, 0.55f, 0.45f), (Resource.Metal, 2), (Resource.Wood, 1));
            var shovelGoods = Loot("RustyShovel", "Rusty Shovel", LootKind.Goods, 2, 0.25f, new Color(0.55f, 0.4f, 0.3f), (Resource.Metal, 3), (Resource.Wood, 2));
            var graveLantern = Loot("GraveLantern", "Grave Lantern", LootKind.Goods, 2, 0.4f, new Color(0.35f, 0.35f, 0.4f), (Resource.Metal, 6));
            // Wood you break out of the yard with bare hands (later an axe): dead trees and grave crosses.
            var branch = Loot("DeadBranch", "Dead Branch", LootKind.Goods, 1, 0.15f, new Color(0.4f, 0.3f, 0.22f), (Resource.Wood, 2));
            var splinters = Loot("SplinteredCross", "Splintered Grave Marker",LootKind.Goods, 1, 0.12f, new Color(0.45f, 0.32f, 0.22f), (Resource.Wood, 1));
            // What a broken headstone drops (owner's playtest, 2026-11-27: "use a pick on stone gravestones, and they drop a
            // single power"): remains-category, so Bone Appetit and the Power multipliers apply; in no grave's table.
            var chips = Loot("StoneChips", "Headstone Chips", LootKind.Remains, 1, 0.14f, new Color(0.52f, 0.52f, 0.58f), (Resource.Power, 1));
            var cursed = Loot("CursedTrinket", "Cursed Trinket", LootKind.Goods, 1, 0.25f, new Color(0.6f, 0.3f, 0.9f), (Resource.Power, 15));
            // KayKit goods wave 1 (2026-11-11).
            var coin = Loot("Coin", "Coin", LootKind.Goods, 1, 0.1f, new Color(1f, 0.8f, 0.2f), (Resource.Metal, 2));
            var coinStack = Loot("CoinStack", "Coin Stack", LootKind.Goods, 1, 0.3f, new Color(1f, 0.8f, 0.2f), (Resource.Metal, 8));
            coinStack.onePerGrave = true; // owner: one coin stack per grave (two don't fit a family plot)
            EditorUtility.SetDirty(coinStack);
            var key = Loot("OldKey", "Old Key", LootKind.Goods, 1, 0.15f, new Color(0.8f, 0.65f, 0.4f), (Resource.Metal, 2));
            var bucket = Loot("MetalBucket", "Metal Bucket", LootKind.Goods, 2, 0.42f, new Color(0.5f, 0.55f, 0.65f), (Resource.Metal, 4));
            var dagger = Loot("Dagger", "Rusty Dagger", LootKind.Goods, 1, 0.15f, new Color(0.5f, 0.55f, 0.65f), (Resource.Metal, 4));
            var blade = Loot("OldSword", "Old Sword", LootKind.Goods, 2, 0.15f, new Color(0.5f, 0.55f, 0.65f), (Resource.Metal, 6));
            var shield = Loot("Shield", "Dented Shield", LootKind.Goods, 2, 0.15f, new Color(0.5f, 0.4f, 0.3f), (Resource.Metal, 5), (Resource.Wood, 1));
            var brokenArms = Loot("BrokenArms", "Broken Sword and Shield", LootKind.Goods, 3, 0.2f, new Color(0.5f, 0.55f, 0.65f), (Resource.Metal, 8), (Resource.Wood, 2));
            var knightsArms = Loot("KnightsArms", "Knight's Gilded Arms", LootKind.Goods, 3, 0.2f, new Color(1f, 0.8f, 0.2f), (Resource.Metal, 25));
            // What the smelter makes: worth 3 Metal, against 1 for the raw ore. Stack height 0.15: the bar at 1.5x (YardDressing.IngotScale).
            var ingot = Loot("IronIngot", "Iron Ingot", LootKind.Goods, 1, 0.15f, new Color(0.62f, 0.66f, 0.72f), (Resource.Metal, 3));
            // The coffin crate (Coffin Contract, 2026-11-26): what the bench packs its coffins into. Pays nothing; the portal
            // ships its LootPickup.Coffins toward the contract. In no grave's table. Its model is PF_LootSet_CoffinCrate
            // (YardDressing.CoffinCrate: the KayKit coffin, 0.95 m, on two log skids); stack height = that model's height.
            var coffinCrate = Loot("CoffinCrate", "Coffin Crate", LootKind.Goods, 3, 0.48f, new Color(0.45f, 0.3f, 0.2f));
            var hammer = Loot("Hammer", "Hammer", LootKind.Goods, 1, 0.15f, new Color(0.5f, 0.55f, 0.65f), (Resource.Metal, 2), (Resource.Wood, 2));
            var axe = Loot("Axe", "Woodcutter's Axe", LootKind.Goods, 2, 0.15f, new Color(0.45f, 0.3f, 0.2f), (Resource.Wood, 3), (Resource.Metal, 2));
            var pitchfork = Loot("Pitchfork", "Pitchfork", LootKind.Goods, 2, 0.12f, new Color(0.45f, 0.3f, 0.2f), (Resource.Wood, 4), (Resource.Metal, 1));
            var sign = Loot("GraveSign", "Grave Sign", LootKind.Goods, 2, 0.15f, new Color(0.45f, 0.3f, 0.2f), (Resource.Wood, 5));

            var shallow = GraveType("Shallow", "Shallow Grave", 0, 10, 2f, new Color(0.5f, 0.5f, 0.52f), Color.black,
                remains: new[] { (bone, 85f), (partial, 15f) },
                goodsRolls: 1, goodsChance: 0.08f, pityStep: 0.01f, // ~13% of shallow graves hold anything (pity included)
                goods: new[] { (coin, 6f), (key, 3f), (tooth, 3f), (cross, 5f), (sign, 3f), (oldLantern, 2f), (hammer, 2f) });
            // Shallow graves are marked with a wooden cross you can punch apart for a little wood.
            shallow.markerLoot = splinters;
            // Five bare-handed punches (owner, 2026-11-18: two was too few, wanted 4-5). A punch is
            // 1 / BaseStrokeRate(Hands) x HandSpeed = 0.28 of work, so 1.25 needs five; an axe takes two.
            shallow.markerWork = 1.25f;
            shallow.markerKind = WorkKind.Wood;
            shallow.markerLabel = Grave.MarkerLabel;
            EditorUtility.SetDirty(shallow);
            var plain = GraveType("Plain", "Plain Grave", 1, 6, 3.5f, new Color(0.62f, 0.62f, 0.66f), new Color(0.3f, 0.5f, 1f),
                // Owner's playtest (2026-11-26): "feels bad to dig the higher tier graves and there only be a single bone".
                // A plain grave never holds a lone bone any more, and holds goods about half the time.
                remains: new[] { (partial, 50f), (skeleton, 40f), (rotted, 10f) },
                goodsRolls: 1, goodsChance: 0.45f, pityStep: 0.05f, // ~50%
                goods: new[] { (coin, 5f), (coinStack, 2f), (key, 3f), (tooth, 3f), (cross, 3f), (sign, 3f), (oldLantern, 3f), (hammer, 3f),
                               (dagger, 2f), (bucket, 2f), (shovelGoods, 2f), (pitchfork, 2f), (axe, 2f), (graveLantern, 1f) });
            var family = GraveType("FamilyPlot", "Family Plot", 2, 4, 5f, new Color(0.7f, 0.68f, 0.6f), new Color(0.8f, 0.4f, 1f),
                // Owner's playtest (2026-11-26): a family plot always pays well: no partial skeletons, and goods on almost
                // every one (two rolls at 70%: ~91% hold at least one, ~49% two).
                remains: new[] { (skeleton, 45f), (rotted, 40f), (fresh, 15f) },
                goodsRolls: 2, goodsChance: 0.70f, pityStep: 0.05f,
                goods: new[] { (coinStack, 4f), (coin, 3f), (dagger, 3f), (blade, 3f), (shield, 3f), (bucket, 2f), (axe, 3f), (pitchfork, 2f),
                               (sign, 2f), (shovelGoods, 2f), (graveLantern, 3f), (brokenArms, 2f), (knightsArms, 0.5f), (cursed, 1f) });
            // Plain and family-plot headstones break too (owner's playtest, 2026-11-27): stone, so hands or a pick
            // (ToolRules, kind Metal), for Headstone Chips (1 Power). A pick blow is 1 / BaseStrokeRate(Pick) = 0.95 s of
            // work at the Old Pick's PickSpeed 1.0, so 2.8 takes three blows (~2.5 s); bare hands (0.5) take eleven
            // punches (~6 s). They come back every night with the graves, like the wooden marker.
            foreach (var stoneGrave in new[] { plain, family })
            {
                stoneGrave.markerLoot = chips;
                stoneGrave.markerWork = HeadstoneWork;
                stoneGrave.markerKind = WorkKind.Metal;
                stoneGrave.markerLabel = Grave.HeadstoneLabel;
                EditorUtility.SetDirty(stoneGrave);
            }
            // Standard grave sizes (owner, 2026-11-17), pit inside in metres: everything each type can roll fits,
            // goods on and around the body (GraveFitTests). Districts lay plots out for the biggest.
            StandardPit(shallow, 0.8f, 1.4f, 0.65f);
            StandardPit(plain, 0.9f, 2.1f, 0.9f);
            StandardPit(family, 1.3f, 2.2f, 1.0f);

            // Every upgrade level is its own node (owner, 2026-11-17: no node you click five times; five nodes).
            // Each chain lists one price per node (GreyboxSetup.Chain).
            // Playtest fixes (2026-11-20): night 1 is 46 s (NightSeconds) and the demo stops 2 steps from the seal, so
            // every price was re-laid (BatchTune, seeds 1-10). The opening is set by hand (Slow Dawn I 3 Power, Skeleton
            // Intern I 5, More Plots I 5 Wood, Garden Spade 2 Metal), and the rest of the demo's 28 nodes are spread so
            // nights 2-6 buy one or two (fix round 1): Power 10-40 (Brisk Interns I 10, Keen Interns I 12, the Grasp 13,
            // Digger I 14, Portal Hunger I 15, Zombie Hauler I 16, Portal Pull I 18, Logger I 20, Miner I 23, Bone Appetit
            // I-II 26/30, Intern II 34, Slow Dawn II 40), Metal 5-12, Wood 8-19. The full game's nodes follow in the old
            // order, with the engine (Bone Appetit III, Intern III, Digger/Zombie II-III) and the hauling (Strong Backs,
            // Brisk Zombies, Zombie Hauler IV-V) pulled forward and the late diggers pushed back, on one log-linear
            // ladder per resource: Power 42 -> 170 -> 320 -> 650 -> 3,000; Metal 14 -> 65 -> 330; Wood 21 -> 78 -> 230.
            // Rounded to two figures, each chain never cheaper than the node before it. The ladders are steep enough that
            // no day buys more than about 7 nodes after night 3 (BalanceTests.NoBigShoppingDays).
            var sack = Chain("BiggerSack", "Bigger Sack", "+1 carry slot.", UpgradeBranch.Tools, Resource.Metal, new double[] { 5, 21, 30, 44, 110, 300 }, null,
                (StatId.CarryCapacity, StatOp.Add, 1));
            // You start digging with your bare hands. Each tool is a better one in hand and +0.5 dig speed. The Iron Shovel
            // is 28 (29 stretched; it was 33, review fix wave 2026-11-27): at 35 it and Sharper Shovel I fell on seed 3's
            // night-20 day with six others, 8 nodes, at the NoBigShoppingDays limit; now a day earlier (busiest max 7).
            var tool = Chain("DiggingTool", "Digging Tool", "Dig faster with a proper tool.", UpgradeBranch.Tools, Resource.Metal, new double[] { 2, 12, 28 },
                new[] { "Garden Spade", "Wooden Shovel", "Iron Shovel" },
                (StatId.ToolTier, StatOp.Add, 1), (StatId.DigSpeed, StatOp.Add, 0.5f));
            // Strokes (owner, 2026-11-18): a tool's power (DigSpeed etc., the tool tiers) is how big a chunk a stroke
            // takes; the swing chains make the strokes come faster.
            var shovel = Chain("SharperShovel", "Sharper Shovel", "+20% shovel swing speed.", UpgradeBranch.Tools, Resource.Metal, new double[] { 17, 40, 65, 150, 330 }, null,
                (StatId.SwingSpeed, StatOp.PercentAdd, 0.2f));
            // The axe and the pickaxe (owner, 2026-11-18): three tools each like the digging tool, and a swing-speed
            // chain once you have the best one (Sharper Shovel is the shovel's).
            var axeTool = Chain("Axe", "Axe", "Chop wood faster with a proper axe.", UpgradeBranch.Tools, Resource.Metal, new double[] { 6, 19, 27 },
                new[] { "Hatchet", "Woodsman's Axe", "Iron Axe" },
                (StatId.AxeTier, StatOp.Add, 1), (StatId.AxeSpeed, StatOp.Add, 0.5f));
            var pickTool = Chain("Pickaxe", "Pickaxe", "Mine ore faster with a proper pick.", UpgradeBranch.Tools, Resource.Metal, new double[] { 9, 25, 37 },
                new[] { "Old Pick", "Iron Pick", "Steel Pick" },
                (StatId.PickTier, StatOp.Add, 1), (StatId.PickSpeed, StatOp.Add, 0.5f));
            // The smelter (2026-11-19): ore + wood fuel in, iron ingots out.
            var buildSmelter = Chain("BuildSmelter", "Build the Smelter", "A hearth in the yard. Set iron ore and wood on it; ingots come out.",
                UpgradeBranch.Tools, Resource.Wood, new double[] { 22 }, null, (StatId.SmelterBuilt, StatOp.Add, 1));
            var bankedCoals = Chain("BankedCoals", "Banked Coals", "What's left in the smelter keeps till tomorrow night.",
                UpgradeBranch.Tools, Resource.Wood, new double[] { 21 }, null, (StatId.SmelterKeep, StatOp.Add, 1));
            var bellows = Chain("Bellows", "Bellows", "+35% smelting speed.", UpgradeBranch.Tools, Resource.Metal, new double[] { 14, 72, 210 }, null,
                (StatId.SmeltSpeed, StatOp.PercentAdd, 0.35f));
            var secondCrucible = Chain("SecondCrucible", "Second Crucible", "The smelter melts two at once.",
                UpgradeBranch.Tools, Resource.Metal, new double[] { 100 }, null, (StatId.SmelterCrucibles, StatOp.Add, 1));
            // Stoker is the smelter's first add-on (owner's playtest, 2026-11-28: it was 340 (1,200 stretched) and sat deep
            // in the web, so the smelter and the bench were bought with nothing feeding them). Every smelter boost and the
            // bench wait for it (see the hard requirements below).
            var stoker = Chain("Stoker", "Stoker", "Zombie haulers carry ore and wood to the smelter.",
                UpgradeBranch.Tools, Resource.Power, new double[] { 80 }, null, (StatId.SmelterStoker, StatOp.Add, 1));
            // The Coffin Bench and its carpenters (Coffin Contract, 2026-11-26): 25 single-buy nodes past the smelter. These
            // are starting prices; the StretchPrice pass at the end of this method stretches them like every other.
            var coffinBench = Chain("CoffinBench", "Build the Coffin Bench", "A bench in the yard. Two wood and an ingot make a coffin.",
                UpgradeBranch.Tools, Resource.Wood, new double[] { 60 }, null, (StatId.CoffinBenchBuilt, StatOp.Add, 1));
            var carpenters = Chain("Carpenter", "Skeleton Carpenter", "+1 Skeleton Carpenter: works the bench, all night and through overtime.",
                UpgradeBranch.Tools, Resource.Power, new double[] { 100, 200, 400, 700, 1100 }, null, (StatId.MinionCarpenters, StatOp.Add, 1));
            var carpenterWalk = Chain("BriskCarpenters", "Brisk Carpenters", "+15% carpenter walking speed.",
                UpgradeBranch.Tools, Resource.Power, new double[] { 100, 200, 400 }, null, (StatId.CarpenterMoveSpeed, StatOp.PercentAdd, 0.15f));
            var carpenterWork = Chain("SteadyHands", "Steady Hands", "+25% carpenter work speed.",
                UpgradeBranch.Tools, Resource.Power, new double[] { 150, 300, 600 }, null, (StatId.CarpenterWorkSpeed, StatOp.PercentAdd, 0.25f));
            var saws = Chain("SharperSaws", "Sharper Saws", "+30% crafting speed.",
                UpgradeBranch.Tools, Resource.Metal, new double[] { 40, 80, 160, 350, 650 }, null, (StatId.CraftSpeed, StatOp.PercentAdd, 0.3f));
            // Each Mass Production node adds its own amount (MassProductionAmounts), so one chain, one family, five
            // different modifiers.
            var mass = Chain("MassProduction", "Mass Production", "Each craft makes more coffins.",
                UpgradeBranch.Tools, Resource.Wood, MassProductionCosts, null, (StatId.CoffinsPerCraft, StatOp.Add, 1));
            for (int k = 0; k < mass.Length; k++)
            {
                mass[k].modifiersPerLevel = new[] { new StatModifierSpec { stat = StatId.CoffinsPerCraft, op = StatOp.Add, valuePerLevel = MassProductionAmounts[k] } };
                EditorUtility.SetDirty(mass[k]);
            }
            var secondWorkbench = Chain("SecondWorkbench", "Second Workbench", "A second spot at the bench.",
                UpgradeBranch.Tools, Resource.Metal, new double[] { 150 }, null, (StatId.CoffinSpots, StatOp.Add, 1));
            var benchSupply = Chain("BenchSupply", "Bench Supply", "Zombies bring wood and ingots to the bench.",
                UpgradeBranch.Tools, Resource.Power, new double[] { 120 }, null, (StatId.BenchSupply, StatOp.Add, 1)); // 200 until 2026-11-28: the bench's first add-on now
            var lumber = Chain("LumberStockpile", "Lumber Stockpile", "What's on the bench keeps till tomorrow night.",
                UpgradeBranch.Tools, Resource.Wood, new double[] { 70 }, null, (StatId.CoffinKeep, StatOp.Add, 1));
            var edge = Chain("KeenerEdge", "Keener Edge", "+20% axe swing speed.", UpgradeBranch.Tools, Resource.Metal, new double[] { 54, 81, 120, 170, 240 }, null,
                (StatId.AxeSwing, StatOp.PercentAdd, 0.2f));
            var temper = Chain("TemperedPick", "Tempered Pick", "+20% pickaxe swing speed.", UpgradeBranch.Tools, Resource.Metal, new double[] { 59, 90, 140, 190, 270 }, null,
                (StatId.PickSwing, StatOp.PercentAdd, 0.2f));
            var boots = Chain("GraveRobberBoots", "Grave-Robber Boots", "+10% move speed.", UpgradeBranch.Tools, Resource.Metal, new double[] { 15, 23, 49 }, null,
                (StatId.MoveSpeed, StatOp.PercentAdd, 0.1f));
            // The starting yard holds 12 graves (owner, balance pass 2026-11-20): you start on 8 and More Plots
            // I-II fill it to 12. Past that, plots come from the districts, whose Open nodes hang off More Plots I.
            var plots = Chain("MorePlots", "More Plots", "+2 graves each night.", UpgradeBranch.Graveyard, Resource.Wood, new double[] { 5, 17 }, null,
                (StatId.PlotCount, StatOp.Add, 2));
            var tier = Chain("NewGraveTypes", "Deeper Records", "Unlocks the next grave type.", UpgradeBranch.Graveyard, Resource.Wood, new double[] { 14, 33 }, null,
                (StatId.GraveTier, StatOp.Add, 1));
            // Minions (owner, 2026-11-18): the first node is the Skeleton Intern, who does every job a bit slower
            // and carries what it frees. Then the specialists, who only do their own job and leave the loot lying:
            // skeleton diggers, loggers and miners; zombies carry everything. Each type has a walking-speed chain
            // (Brisk), the skeletons a swing-speed chain (Keen), the zombies a carry chain (Strong Backs).
            var interns = Chain("SkeletonIntern", "Skeleton Intern", "A skeleton that does every job, a bit slower, and carries what it frees.",
                // 5 (playtest fixes 2026-11-20; it was 6, and 7 before 2026-11-18): night 1 is shorter, and the intern
                // must still be affordable after night 2 (BalanceTests.HelperOrFirstTool_ByTheEndOfNightTwo).
                UpgradeBranch.Minions, Resource.Power, new double[] { 5, 34, 66 }, null, (StatId.MinionInterns, StatOp.Add, 1));
            var internWalk = Chain("BriskInterns", "Brisk Interns", "+10% intern walking speed.", UpgradeBranch.Minions, Resource.Power, new double[] { 10, 120, 230 }, null,
                (StatId.InternMoveSpeed, StatOp.PercentAdd, 0.1f));
            var internSwing = Chain("KeenInterns", "Keen Interns", "+20% intern swing speed.", UpgradeBranch.Minions, Resource.Power, new double[] { 12, 170, 230 }, null,
                (StatId.InternWorkSpeed, StatOp.PercentAdd, 0.2f));
            var diggers = Chain("SkeletonDigger", "Skeleton Digger", "A skeleton that only digs graves. It leaves the loot for the zombies.",
                UpgradeBranch.Minions, Resource.Power, new double[] { 14, 51, 210, 1800, 2700 }, null, (StatId.MinionDiggers, StatOp.Add, 1));
            var diggerWalk = Chain("BriskDiggers", "Brisk Diggers", "+10% digger walking speed.", UpgradeBranch.Minions, Resource.Power, new double[] { 70, 120, 490, 2200 }, null,
                (StatId.MinionMoveSpeed, StatOp.PercentAdd, 0.1f));
            var diggerSwing = Chain("KeenDiggers", "Keen Diggers", "+20% digger swing speed.", UpgradeBranch.Minions, Resource.Power, new double[] { 90, 160, 510, 2400 }, null,
                (StatId.MinionDigSpeed, StatOp.PercentAdd, 0.2f));
            var zombies = Chain("ZombieHauler", "Zombie Hauler", "A zombie that carries loose loot to the portal.",
                // Owner's playtest (2026-11-26): one zombie couldn't keep up with several gatherers and the second cost
                // 58 (more than a night's Power then). Haulers come cheaper and sooner, and their boosts with them.
                UpgradeBranch.Minions, Resource.Power, new double[] { 12, 22, 40, 75, 140 }, null, (StatId.MinionHaulers, StatOp.Add, 1));
            var zombieWalk = Chain("BriskZombies", "Brisk Zombies", "+10% zombie walking speed.", UpgradeBranch.Minions, Resource.Power, new double[] { 22, 38, 140, 380 }, null,
                (StatId.ZombieMoveSpeed, StatOp.PercentAdd, 0.1f));
            var zombieBack = Chain("StrongBacks", "Strong Backs", "+1 zombie carry slot.", UpgradeBranch.Minions, Resource.Power, new double[] { 24, 40, 150, 400 }, null,
                (StatId.MinionCarryCapacity, StatOp.Add, 1));
            // Overtime (owner's redesign, 2026-11-21): minions work 10 s past the timer (MinionOvertime), then go off duty.
            // Overtime Pay I-V add +10, +15, +20, +30, +45 s; it hangs off Zombie Hauler I, so the browser demo (depth 2)
            // sells none of it (Intern I -> Zombie Hauler I -> Overtime Pay I is depth 3).
            var overtimePay = Chain("OvertimePay", "Overtime Pay", "Minions keep working longer after the night timer ends.",
                UpgradeBranch.Minions, Resource.Power, OvertimePayCosts, null, (StatId.MinionOvertime, StatOp.Add, 10f));
            for (int k = 0; k < overtimePay.Length; k++)
            {
                float secs = OvertimePaySeconds[k];
                overtimePay[k].modifiersPerLevel[0].valuePerLevel = secs;
                overtimePay[k].description = $"Minions keep working {secs:0} s longer after the night timer ends.";
                EditorUtility.SetDirty(overtimePay[k]);
            }
            var loggers = Chain("SkeletonLogger", "Skeleton Logger", "A skeleton that only chops trees. It leaves the wood for the zombies.",
                UpgradeBranch.Minions, Resource.Power, new double[] { 20, 260, 280, 800, 1600 }, null, (StatId.MinionLoggers, StatOp.Add, 1));
            var loggerWalk = Chain("BriskLoggers", "Brisk Loggers", "+10% logger walking speed.", UpgradeBranch.Minions, Resource.Power, new double[] { 74, 160, 350, 980 }, null,
                (StatId.LoggerMoveSpeed, StatOp.PercentAdd, 0.1f));
            var loggerSwing = Chain("KeenLoggers", "Keen Loggers", "+20% logger swing speed.", UpgradeBranch.Minions, Resource.Power, new double[] { 96, 180, 370, 1100 }, null,
                (StatId.LoggerChopSpeed, StatOp.PercentAdd, 0.2f));
            var miners = Chain("SkeletonMiner", "Skeleton Miner", "A skeleton that only mines ore. It leaves the ore for the zombies.",
                UpgradeBranch.Minions, Resource.Power, new double[] { 23, 270, 290, 880, 2000 }, null, (StatId.MinionMiners, StatOp.Add, 1));
            var minerWalk = Chain("BriskMiners", "Brisk Miners", "+10% miner walking speed.", UpgradeBranch.Minions, Resource.Power, new double[] { 79, 175, 390, 1300 }, null,
                (StatId.MinerMoveSpeed, StatOp.PercentAdd, 0.1f));
            var minerSwing = Chain("KeenMiners", "Keen Miners", "+20% miner swing speed.", UpgradeBranch.Minions, Resource.Power, new double[] { 100, 180, 410, 1500 }, null,
                (StatId.MinerSwingSpeed, StatOp.PercentAdd, 0.2f));
            var boneApp = Chain("BoneAppetit", "Bone Appetit", "x1.5 Power from remains.", UpgradeBranch.Portal, Resource.Power, new double[] { 26, 30, 61, 260, 720, 1200, 3000 }, null,
                (StatId.PowerMult_Bones, StatOp.Multiply, 1.5f));
            // The portal draws in what is set on its base (owner, 2026-11-18): Portal Pull widens the base's reach,
            // Portal Hunger draws faster.
            var pull = Chain("PortalPull", "Portal Pull", "+0.75 m reach round the portal's base.", UpgradeBranch.Portal, Resource.Power, new double[] { 18, 200, 250, 420 }, null,
                (StatId.PortalRadius, StatOp.Add, 0.75f));
            var hunger = Chain("PortalHunger", "Portal Hunger", "The portal draws in what's on its base 35% faster.", UpgradeBranch.Portal, Resource.Power, new double[] { 15, 190, 240, 470 }, null,
                (StatId.PortalSuck, StatOp.PercentAdd, 0.35f));
            // The Necromancer's Grasp (owner, 2026-11-18): hold F to draw loose loot near you into your hands. Owned from the
            // start of every run since the owner's playtest (2026-11-27: "Start with the F pull ability and work it into
            // the tutorial"): its base reach and pull are in the base stats below and its node (Upgrade_NecroGrasp) is gone;
            // an old save that owns it loads (RunSaver skips ids the tree no longer has). Its boosts need nothing now.
            foreach (var guid in AssetDatabase.FindAssets("Upgrade_NecroGrasp t:UpgradeDef", new[] { $"{DataRoot}/Upgrades" }))
                AssetDatabase.DeleteAsset(AssetDatabase.GUIDToAssetPath(guid));
            var reach = Chain("LongGrasp", "Long Grasp", "+1.5 m Grasp range.", UpgradeBranch.Portal, Resource.Power, new double[] { 110, 190, 540 }, null,
                (StatId.PullRange, StatOp.Add, 1.5f));
            var firm = Chain("FirmGrasp", "Firm Grasp", "Loot flies to you 40% faster.", UpgradeBranch.Portal, Resource.Power, new double[] { 84, 170, 560 }, null,
                (StatId.PullStrength, StatOp.Add, 1.2f));
            var night = Chain("LongerNight", "Slow Dawn", "+15 s night length.", UpgradeBranch.Night, Resource.Power, new double[] { 3, 40, 210, 300 }, null,
                (StatId.NightLength, StatOp.Add, 15));
            // The Night Watchman's Ledger (owner's redesign, 2026-11-21): loose loot is no longer cleared at clock-off; it
            // lies where it was next night. Full game only, a late Power sink at the end of the Night branch.
            var ledger = Chain("NightWatchmansLedger", "Night Watchman's Ledger",
                "Loose loot left lying in the yard at clock-off is still there next night (not what's carried, in the air or in a grave).",
                UpgradeBranch.Night, Resource.Power, new[] { LedgerCost }, null, (StatId.LootPersists, StatOp.Add, 1f));
            // Stamina (owner, 2026-11-21, spec 2026-11-21-stamina-design): Second Wind I-III (+25 max each) off Slow Dawn I,
            // so Second Wind I is depth 2 and in the browser demo; Steady Breath I-III (-15% cost each) off Second Wind I,
            // full game only. Prices on the Power ladder (SecondWindCosts / SteadyBreathCosts, tuned with BatchTune).
            var secondWind = Chain("SecondWind", "Second Wind", "+25 max stamina.", UpgradeBranch.Night, Resource.Power, SecondWindCosts, null,
                (StatId.StaminaMax, StatOp.Add, 25f));
            var steadyBreath = Chain("SteadyBreath", "Steady Breath", "Sprinting and every blow cost 15% less stamina.", UpgradeBranch.Night, Resource.Power, SteadyBreathCosts, null,
                (StatId.StaminaCost, StatOp.PercentAdd, -0.15f));

            // Balance targets (owner, 2026-11-11): something to buy after night 1 (Slow Dawn, 3 Power), and a
            // helper (Skeleton Intern, 5 Power) or the first tool (Garden Spade, 2 Metal) by the end of night 2,
            // and More Plots I (5 Wood) by night 2. BalanceTests checks them against the progression sim.
            // The upgrade tree is a web (tree revamp, 2026-11-23, spec 2026-11-23-upgrade-tree-web-design): a node opens
            // through any owned node it is linked to (TreeWebLayout makes the links, WireTheWeb below). These are the only
            // hard requirements: a minion's boosts need the minion, tool tiers in order (each changes the tool in hand),
            // the sharpening needs the best tool (the Grasp's boosts needed the Grasp until it became owned from the start,
            // 2026-11-27). The districts' are in DistrictBranch.
            foreach (var (hub, boosts) in new[] { (interns[0], new[] { internWalk, internSwing }), (diggers[0], new[] { diggerWalk, diggerSwing }),
                         (zombies[0], new[] { zombieWalk, zombieBack }), (loggers[0], new[] { loggerWalk, loggerSwing }),
                         (miners[0], new[] { minerWalk, minerSwing }) })
                foreach (var chain in boosts)
                    foreach (var node in chain) Requires(node, (hub, 1));
            foreach (var tiers in new[] { tool, axeTool, pickTool })
                for (int k = 1; k < tiers.Length; k++) Requires(tiers[k], (tiers[k - 1], 1));
            foreach (var node in shovel) Requires(node, (tool[2], 1));    // sharpen the iron shovel
            foreach (var node in edge) Requires(node, (axeTool[2], 1));   // sharpen the iron axe
            foreach (var node in temper) Requires(node, (pickTool[2], 1)); // temper the steel pick
            // The production chain unlocks in the order it works (owner's playtest, 2026-11-28: "ones that are needed for
            // other need to come/be unlocked first"): the smelter, then Stoker (zombies feed it), then everything that
            // makes the smelter better and the bench (its ingots); the bench, then Bench Supply (zombies feed it), then
            // the carpenters and everything that makes the bench better. List a node's in-area requirement last: the
            // layout anchors a node beside the last placed requirement (TreeWebLayout), so it sits by what it follows.
            Requires(stoker[0], (zombies[0], 1), (buildSmelter[0], 1));
            foreach (var node in new[] { bankedCoals[0], bellows[0], bellows[1], bellows[2], secondCrucible[0] })
                Requires(node, (stoker[0], 1));
            Requires(coffinBench[0], (stoker[0], 1));
            Requires(benchSupply[0], (zombies[0], 1), (coffinBench[0], 1));
            foreach (var chain in new[] { carpenters, saws, mass, lumber })
                foreach (var node in chain) Requires(node, (benchSupply[0], 1));
            foreach (var chain in new[] { carpenterWalk, carpenterWork })
                foreach (var node in chain) Requires(node, (carpenters[0], 1));
            Requires(secondWorkbench[0], (saws[0], 1));
            var configPath = $"{DataRoot}/GameConfig.asset";
            var config = AssetDatabase.LoadAssetAtPath<GameConfig>(configPath);
            if (config == null)
            {
                config = ScriptableObject.CreateInstance<GameConfig>();
                AssetDatabase.CreateAsset(config, configPath);
            }

            config.baseStats = new[]
            {
                Base(StatId.DigSpeed, 0.5f), // bare hands
                Base(StatId.ToolTier, 0f),
                Base(StatId.HandSpeed, 0.5f), // bare hands, on anything
                Base(StatId.CarryCapacity, 3f),
                Base(StatId.MoveSpeed, 4.5f),
                Base(StatId.NightLength, NightSeconds), // night 1: about 3.5 bare-handed graves and 3 crosses (playtest 2026-11-20)
                Base(StatId.PlotCount, 8f), // More Plots I-II make it the yard's 12 (startYardPlotCap)
                Base(StatId.GraveTier, 0f),
                Base(StatId.PortalRadius, 2.5f),
                Base(StatId.PowerMult_Bones, 1f),
                Base(StatId.PowerMult_Gold, 1f),
                Base(StatId.PowerMult_Cursed, 1f),
                Base(StatId.PowerMult_All, 1f),
                Base(StatId.MetalMult, 1f),
                Base(StatId.WoodMult, 1f),
                Base(StatId.AxeTier, 0f),
                Base(StatId.AxeSpeed, 0.5f),   // the hatchet makes it 1.0 (bare hands chop at HandSpeed)
                Base(StatId.PickTier, 0f),
                Base(StatId.PickSpeed, 0.5f),
                // Strokes and the portal's draw (2026-11-18): x1 until upgraded. The Grasp is owned from the start
                // (owner's playtest, 2026-11-27; it was 0 = not learned until its node): 4 m at 3 m/s.
                Base(StatId.SwingSpeed, 1f),
                Base(StatId.AxeSwing, 1f),
                Base(StatId.PickSwing, 1f),
                Base(StatId.PortalSuck, 1f),
                Base(StatId.PullRange, GraspRange),
                Base(StatId.PullStrength, GraspStrength),
                // The smelter (2026-11-19): not built, nothing banked, one crucible at x1 speed.
                Base(StatId.SmelterBuilt, 0f),
                Base(StatId.SmelterKeep, 0f),
                Base(StatId.SmeltSpeed, 1f),
                Base(StatId.SmelterCrucibles, 1f),
                Base(StatId.SmelterStoker, 0f),
                // Overtime (2026-11-21): minions work 10 s past the timer; loose loot is cleared at clock-off.
                Base(StatId.MinionOvertime, MinionOvertimeSeconds),
                Base(StatId.LootPersists, 0f),
                // Stamina (2026-11-21): sprint and blows spend it; Second Wind and Steady Breath loosen it.
                Base(StatId.StaminaMax, 100f),
                Base(StatId.StaminaCost, 1f),
                Base(StatId.StaminaRegen, 25f),
                // The coffin bench (2026-11-26): not built, one spot, one coffin a craft, no carpenters.
                Base(StatId.CoffinBenchBuilt, 0f),
                Base(StatId.CoffinKeep, 0f),
                Base(StatId.CraftSpeed, 1f),
                Base(StatId.CoffinSpots, 1f),
                Base(StatId.CoffinsPerCraft, 1f),
                Base(StatId.BenchSupply, 0f),
                Base(StatId.MinionCarpenters, 0f),
                Base(StatId.CarpenterMoveSpeed, 3f),
                Base(StatId.CarpenterWorkSpeed, 0.5f),
                // Minions (2026-11-18). The intern is a bit slower than the specialists at everything.
                Base(StatId.MinionInterns, 0f),
                Base(StatId.InternWorkSpeed, 0.35f),
                Base(StatId.InternMoveSpeed, 2.4f),
                Base(StatId.InternCarryCapacity, 2f),
                Base(StatId.MinionDiggers, 0f),
                Base(StatId.MinionDigSpeed, 0.5f),
                Base(StatId.MinionMoveSpeed, 3f),
                Base(StatId.MinionHaulers, 0f),     // zombies
                Base(StatId.MinionCarryCapacity, 4f), // 3 until the owner's playtest (2026-11-26)
                Base(StatId.ZombieMoveSpeed, 3.0f),   // 2.6 until the owner's playtest (2026-11-26)
                Base(StatId.MinionLoggers, 0f),
                Base(StatId.LoggerChopSpeed, 0.5f),
                Base(StatId.LoggerMoveSpeed, 3f),
                Base(StatId.MinionMiners, 0f),
                Base(StatId.MinerSwingSpeed, 0.5f),
                Base(StatId.MinerMoveSpeed, 3f),
            };
            var all = new System.Collections.Generic.List<UpgradeDef>();
            // Your Apprenticeship (owner, 2026-11-22): the centre of the tree, where the seal was, in both editions (no
            // prerequisites: depth 1). No effect; its price is everything held (UpgradeService.PriceOf), bought at the
            // end of the onboarding with Night 0's haul, owned from the start on every other run.
            var apprenticeship = Upgrade("Apprenticeship", "Your Apprenticeship",
                "The World Takeover Apprenticeship, signed and stamped. It does nothing; it proves you showed up. It costs everything you hold.",
                UpgradeBranch.Night, Resource.Power, 1, 0, 1f);
            apprenticeship.costsEverythingHeld = true;
            apprenticeship.levelNames = System.Array.Empty<string>();
            apprenticeship.prerequisites = System.Array.Empty<UpgradePrerequisite>();
            apprenticeship.treePosition = Vector2.zero;
            EditorUtility.SetDirty(apprenticeship);
            all.Add(apprenticeship);
            var chains = new[] { plots, tier, tool, sack, shovel, boots, axeTool, pickTool, edge, temper,
                buildSmelter, bankedCoals, bellows, secondCrucible, stoker,
                coffinBench, carpenters, carpenterWalk, carpenterWork, saws, mass, secondWorkbench, benchSupply, lumber,
                interns, internWalk, internSwing, diggers, diggerWalk, diggerSwing, zombies, zombieWalk, zombieBack, overtimePay,
                loggers, loggerWalk, loggerSwing, miners, minerWalk, minerSwing, boneApp, pull, hunger, reach, firm, night, ledger,
                secondWind, steadyBreath };
            foreach (var chain in chains) all.AddRange(chain);
            // Skeleton haulers became zombies (2026-11-18): their old node assets go.
            foreach (var guid in AssetDatabase.FindAssets("Upgrade_SkeletonHauler t:UpgradeDef", new[] { $"{DataRoot}/Upgrades" }))
                AssetDatabase.DeleteAsset(AssetDatabase.GUIDToAssetPath(guid));
            var districtNodes = DistrictBranch(plots[1], tier[0], axeTool[0], pickTool[0]);
            all.AddRange(districtNodes);
            // The Wilds' minions and the smelter wait for their first forest / mine (tree revamp, 2026-11-23).
            UpgradeDef OpenOf(string id) => districtNodes.Find(d => d.name == $"Upgrade_District_{id}");
            var deadwood = OpenOf("DeadwoodThicket"); var quarry = OpenOf("OpenQuarry");
            // Every Logger / Miner node, not just the first: a web link must never sell a miner with no mine (review fix).
            // Loggers and miners only fell and mine and leave the loot lying (specialists), so they wait for a zombie to
            // carry it too (owner's playtest, 2026-11-28: needed things unlock first). The district is listed last (anchor).
            if (deadwood != null) foreach (var n in loggers) Requires(n, (zombies[0], 1), (deadwood, 1));
            if (quarry != null) { foreach (var n in miners) Requires(n, (zombies[0], 1), (quarry, 1)); Requires(buildSmelter[0], (quarry, 1)); }
            // The Old Pick waits for ore to use it on (owner's playtest, 2026-11-26): the Open Quarry, the first mine.
            if (quarry != null) AlsoRequires(pickTool[0], (quarry, 1));
            // The Wilds open beside the Hatchet, forest first: the quarry follows the Deadwood Thicket (owner's playtest,
            // 2026-11-28: needed things unlock first; the quarry sat hidden behind the forest anyway, now it says so).
            if (quarry != null && deadwood != null) AlsoRequires(quarry, (deadwood, 1));

            // Areas, diamonds, icons and badges (the spec's mapping table), then the layout and links.
            var look = new System.Collections.Generic.Dictionary<UpgradeDef, (TreeArea area, string icon, NodeBadge badge)>();
            void Look(TreeArea area, string icon, NodeBadge badge, params UpgradeDef[][] chainsOf)
            {
                foreach (var c in chainsOf) foreach (var d in c) look[d] = (area, icon, badge);
            }
            Look(TreeArea.Minions, "Intern", NodeBadge.Plus, interns);
            Look(TreeArea.Minions, "Intern", NodeBadge.Speed, internWalk);
            Look(TreeArea.Minions, "Intern", NodeBadge.Swing, internSwing);
            Look(TreeArea.Minions, "Digger", NodeBadge.Plus, diggers);
            Look(TreeArea.Minions, "Digger", NodeBadge.Speed, diggerWalk);
            Look(TreeArea.Minions, "Digger", NodeBadge.Swing, diggerSwing);
            Look(TreeArea.Minions, "Zombie", NodeBadge.Plus, zombies);
            Look(TreeArea.Minions, "Zombie", NodeBadge.Speed, zombieWalk);
            Look(TreeArea.Minions, "Zombie", NodeBadge.Plus, zombieBack);
            Look(TreeArea.Night, "glyph:moon", NodeBadge.Time, night);
            Look(TreeArea.Night, "Lantern", NodeBadge.None, ledger);
            Look(TreeArea.Night, "Goods_Coin_Stack", NodeBadge.Time, overtimePay);
            Look(TreeArea.Night, "glyph:wind", NodeBadge.Plus, secondWind);
            Look(TreeArea.Night, "glyph:wind", NodeBadge.Speed, steadyBreath);
            Look(TreeArea.Portal, "Loot_Skull", NodeBadge.Percent, boneApp);
            Look(TreeArea.Portal, "PortalFrame", NodeBadge.Reach, pull);
            Look(TreeArea.Portal, "PortalFrame", NodeBadge.Speed, hunger);
            Look(TreeArea.Portal, "PortalLogo", NodeBadge.Reach, reach);
            Look(TreeArea.Portal, "PortalLogo", NodeBadge.Speed, firm);
            Look(TreeArea.Graveyard, "Gravestone", NodeBadge.Plus, plots);
            Look(TreeArea.Graveyard, "Coffin", NodeBadge.None, tier);
            Look(TreeArea.Tools, "Tool_Garden_Spade", NodeBadge.None, new[] { tool[0] });
            Look(TreeArea.Tools, "Shovel", NodeBadge.None, new[] { tool[1], tool[2] });
            Look(TreeArea.Tools, "Shovel", NodeBadge.Swing, shovel);
            Look(TreeArea.Tools, "glyph:sack", NodeBadge.Plus, sack);
            Look(TreeArea.Tools, "glyph:boot", NodeBadge.Speed, boots);
            Look(TreeArea.Tools, "Goods_Axe", NodeBadge.None, axeTool);
            Look(TreeArea.Tools, "Goods_Axe", NodeBadge.Swing, edge);
            Look(TreeArea.Tools, "Tool_Pickaxe", NodeBadge.None, pickTool);
            Look(TreeArea.Tools, "Tool_Pickaxe", NodeBadge.Swing, temper);
            Look(TreeArea.Wilds, "Logger", NodeBadge.Plus, loggers);
            Look(TreeArea.Wilds, "Logger", NodeBadge.Speed, loggerWalk);
            Look(TreeArea.Wilds, "Logger", NodeBadge.Swing, loggerSwing);
            Look(TreeArea.Wilds, "Miner", NodeBadge.Plus, miners);
            Look(TreeArea.Wilds, "Miner", NodeBadge.Speed, minerWalk);
            Look(TreeArea.Wilds, "Miner", NodeBadge.Swing, minerSwing);
            Look(TreeArea.Wilds, "Smelter", NodeBadge.None, buildSmelter);
            Look(TreeArea.Wilds, "IronIngot", NodeBadge.None, bankedCoals);
            Look(TreeArea.Wilds, "Smelter", NodeBadge.Swing, bellows);
            Look(TreeArea.Wilds, "IronIngot", NodeBadge.Plus, secondCrucible);
            Look(TreeArea.Wilds, "Zombie", NodeBadge.Plus, stoker);
            Look(TreeArea.Wilds, "CoffinBench", NodeBadge.None, coffinBench);
            Look(TreeArea.Wilds, "Carpenter", NodeBadge.Plus, carpenters);
            Look(TreeArea.Wilds, "Carpenter", NodeBadge.Speed, carpenterWalk);
            Look(TreeArea.Wilds, "Carpenter", NodeBadge.Swing, carpenterWork);
            Look(TreeArea.Wilds, "CoffinBench", NodeBadge.Speed, saws);
            Look(TreeArea.Wilds, "CoffinCrate", NodeBadge.Plus, mass);
            Look(TreeArea.Wilds, "CoffinBench", NodeBadge.Plus, secondWorkbench);
            Look(TreeArea.Wilds, "Zombie", NodeBadge.None, benchSupply);
            Look(TreeArea.Wilds, "CoffinCrate", NodeBadge.None, lumber);
            foreach (var d in districtNodes)
            {
                bool graves = d.district == null || d.district.kind == DistrictKind.Graves;
                var area = graves ? TreeArea.Graveyard : TreeArea.Wilds;
                string icon = d.districtEffect switch
                {
                    DistrictUpgrade.Unlock => d.district != null && d.district.kind == DistrictKind.Forest ? "Tree_Dead_Large"
                        : d.district != null && d.district.kind == DistrictKind.Mine ? "Node_IronVein" : "GraveMarker_A",
                    DistrictUpgrade.Plots => "Gravestone",
                    _ => "Coffin",
                };
                look[d] = (area, icon, d.districtEffect == DistrictUpgrade.Plots ? NodeBadge.Plus : NodeBadge.None);
            }
            var bigs = new System.Collections.Generic.List<UpgradeDef> { interns[0], diggers[0], zombies[0], loggers[0], miners[0],
                ledger[0], buildSmelter[0], coffinBench[0], carpenters[0] };
            bigs.AddRange(tool); bigs.AddRange(axeTool); bigs.AddRange(pickTool);
            bigs.AddRange(districtNodes.FindAll(d => d.districtEffect == DistrictUpgrade.Unlock));
            WireTheWeb(apprenticeship, all, look, bigs, axeTool[0]);
            // The long game (owner, 2026-11-26: the win "should go to like ~5 hours"): every price past the opening is
            // stretched, more the dearer it is, so the late tree lasts as long as the climb to the win.
            foreach (var u in all)
                if (u != null && !u.costsEverythingHeld)
                {
                    // While tuning, GS_PRICE_<asset name> (e.g. GS_PRICE_Upgrade_BenchSupply=1500) sets a node's price before the stretch.
                    u.baseCost = StretchPrice(EnvDouble("GS_PRICE_" + u.name, u.baseCost), u.costResource);
                    EditorUtility.SetDirty(u);
                }
            config.upgrades = all.ToArray();
            // A chain that got shorter (More Plots, balance pass 2026-11-20) leaves its old tail nodes behind: they go.
            // Only a chain's own tail (Upgrade_{X}_N past its length) is ever deleted, never "whatever isn't in the
            // tree", so a district node whose DistrictDef failed to load keeps its asset and GUID.
            var lengths = new System.Collections.Generic.List<(string firstNode, int length)>();
            foreach (var chain in chains) lengths.Add((chain[0].name, chain.Length));
            var existing = new System.Collections.Generic.List<string>();
            foreach (var guid in AssetDatabase.FindAssets("t:UpgradeDef", new[] { $"{DataRoot}/Upgrades" }))
                existing.Add(AssetDatabase.GUIDToAssetPath(guid));
            foreach (var path in StaleChainTails(lengths, existing))
            {
                Debug.Log($"[Graveyard Shift] {path} is past the end of its chain: deleted.");
                AssetDatabase.DeleteAsset(path);
            }
            config.graveTypes = new[] { shallow, plain, family };
            // The starting yard's graves (owner, balance pass 2026-11-20: about 12, not the grid's 29). The scene
            // build's FitYardPlotCap only ever lowers this to what the grid holds.
            config.startYardPlotCap = YardPlotCap;
            config.demoMaxDepth = DemoMaxDepth;
            config.smelterIngot = ingot; // the same asset SmelterSetup gives the scene's Smelter (for ProgressionSim)
            config.coffinCrate = coffinCrate; // what the coffin bench packs (the portal ships its coffins, pays nothing)
            EditorUtility.SetDirty(config);
            AssetDatabase.SaveAssets();
            Debug.Log("[Graveyard Shift] Default content ready at " + DataRoot);
            return config;
        }

        /// <summary>
        /// The Necromancer's green magic (grave summon / banish): URP Particles/Unlit, additive, so the rune disc
        /// and beam glow and see-through; GraveSummon fades them per grave through _BaseColor alpha.
        /// </summary>
        internal static Material SummonMaterial()
        {
            const string path = "Assets/_Game/Art/Materials/M_Summon_Additive.mat";
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(shader);
                AssetDatabase.CreateAsset(m, path);
            }
            m.shader = shader;
            m.SetFloat("_Surface", 1f);   // transparent
            m.SetFloat("_Blend", 2f);     // additive
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
            m.SetFloat("_ZWrite", 0f);
            m.SetFloat("_Cull", 0f);      // both sides of the beam
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            m.SetColor("_BaseColor", new Color(0.35f, 1f, 0.55f, 0.75f));
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>
        /// Where the district kit goes on the grid, in unlock order (2026-11-17). A first arrangement to play
        /// in: the owner will decide the real order and how districts are bought later. Ring 1 first (grave
        /// fields, a forest and a quarry beside the yard), then ring 2. Cells are the south-west cell of each
        /// footprint (x east, z north; the yard is (0,-1) and (0,0); (0,1) is behind the portal wall).
        /// </summary>
        static readonly (string def, int x, int z)[] MapLayout =
        {
            // Every grave district is two cells (owner, 2026-11-17), so the map was re-laid round them.
            ("District_OverflowRows", -1, -1),    // 1 x 2: west of the yard, (-1,-1) and (-1,0)
            ("District_DeadwoodThicket", 1, 0),
            ("District_PottersField", -1, -2),    // 2 x 1: south, (-1,-2) and (0,-2)
            ("District_OpenQuarry", 1, -1),
            ("District_WaitingList", -1, 1),      // 2 x 1: north, (-1,1) and (0,1) behind the portal wall
            ("District_HollowGrove", 1, 1),
            ("District_OldMineEntrance", 1, -2),
            ("District_ChapelRuin", -2, 0),       // 1 x 2: (-2,0) and (-2,1)
            ("District_OssuaryGarden", -2, -2),   // 1 x 2: (-2,-2) and (-2,-1)
            ("District_MausoleumLane", -1, -3),   // 2 x 1: (-1,-3) and (0,-3)
            ("District_LanternOrchard", 1, 2),    // 2 x 1: (1,2) and (2,2)
            ("District_FamilyTerraces", -2, 2),   // 1 x 2: (-2,2) and (-2,3)
            ("District_CollapsedVault", 2, -1),
        };

        /// <summary>
        /// Which district each district's unlock node hangs off (null = More Plots I: the first expansion past the
        /// yard). Roughly "the district you walk through to get there".
        /// </summary>
        internal static readonly System.Collections.Generic.Dictionary<string, string> DistrictVia = new()
        {
            ["District_OverflowRows"] = null,
            ["District_DeadwoodThicket"] = null,
            // Owner's playtest (2026-11-26): the Potter's Field touches the yard only along its south edge, whose middle is
            // the crypt and its stairwell, and the Waiting List only along the portal wall, so both opened off Overflow Rows.
            // Owner's playtest (2026-11-27: "connectors beside the crypt to the area behind it"): that edge has a passage
            // each side of the crypt (DistrictMap.passagesBeside), so the Potter's Field is a first district again, opening
            // straight off the yard once it is full. The Waiting List still opens off Overflow Rows (DistrictReachTests).
            ["District_PottersField"] = null,
            ["District_OpenQuarry"] = null,
            ["District_WaitingList"] = "District_OverflowRows",
            ["District_HollowGrove"] = "District_DeadwoodThicket",
            ["District_OldMineEntrance"] = "District_OpenQuarry",
            ["District_ChapelRuin"] = "District_OverflowRows",
            ["District_OssuaryGarden"] = "District_OverflowRows",
            ["District_MausoleumLane"] = "District_PottersField",
            ["District_LanternOrchard"] = "District_HollowGrove",
            ["District_FamilyTerraces"] = "District_ChapelRuin",
            ["District_CollapsedVault"] = "District_OldMineEntrance",
        };

        /// <summary>
        /// What each district's nodes cost in Wood (balance pass 2026-11-20): the unlock, Plots I-IV and Older Dead
        /// (resource districts have only the unlock). The browser demo (2 steps from the seal since the playtest fixes,
        /// 2026-11-20) sells only the five near districts' unlocks, so those are cheap; the rest is the full game's climb.
        /// </summary>
        static readonly System.Collections.Generic.Dictionary<string, (double unlock, double[] plots, double tier)> DistrictCosts = new()
        {
            ["District_OverflowRows"] = (12, new double[] { 24, 28, 35, 44 }, 55),
            ["District_DeadwoodThicket"] = (8, System.Array.Empty<double>(), 0),
            ["District_PottersField"] = (15, new double[] { 25, 30, 37, 47 }, 62),
            ["District_OpenQuarry"] = (10, System.Array.Empty<double>(), 0),
            ["District_WaitingList"] = (19, new double[] { 26, 31, 39, 49 }, 70),
            ["District_HollowGrove"] = (42, System.Array.Empty<double>(), 0),
            ["District_OldMineEntrance"] = (52, System.Array.Empty<double>(), 0),
            ["District_ChapelRuin"] = (59, new double[] { 66, 74, 86, 100 }, 130),
            ["District_OssuaryGarden"] = (78, new double[] { 90, 95, 120, 140 }, 160),
            ["District_MausoleumLane"] = (100, new double[] { 120, 130, 160, 180 }, 200),
            ["District_LanternOrchard"] = (82, System.Array.Empty<double>(), 0),
            ["District_FamilyTerraces"] = (150, new double[] { 170, 190, 210, 220 }, 230),
            ["District_CollapsedVault"] = (110, System.Array.Empty<double>(), 0),
        };

        const float DistrictTreeScale = 10f;      // tree units per metre of map
        const float DistrictTreeTop = 1350f;      // tree Y of the yard's centre (the map hangs below the seal)
        const int PlotsOnUnlock = 3, PlotsPerNode = 3, PlotNodes = 4; // owner, 2026-11-17: 3 open, +3 a node, up to 15

        /// <summary>
        /// The district branch (owner, 2026-11-17, "like Can 'Em All's conveyor section"): laid out like the map,
        /// each district's nodes where the district is. An unlock node opens the district with 3 plots; a grave
        /// district then has four plot nodes (+3 each, up to 15) and a tier node (its graves a tier better).
        /// Costs are Wood, from <see cref="DistrictCosts"/>. Needs the district kit built first.
        /// </summary>
        static System.Collections.Generic.List<UpgradeDef> DistrictBranch(UpgradeDef yardPlots, UpgradeDef yardRecords,
            UpgradeDef hatchet, UpgradeDef oldPick)
        {
            var nodes = new System.Collections.Generic.List<UpgradeDef>();
            var unlocks = new System.Collections.Generic.Dictionary<string, UpgradeDef>();
            foreach (var (defName, cx, cz) in MapLayout)
            {
                var def = AssetDatabase.LoadAssetAtPath<DistrictDef>($"Assets/_Game/Data/Districts/{defName}.asset");
                if (def == null) { Debug.LogWarning($"[Graveyard Shift] {defName} missing: build the district kit, then Create Default Content again."); continue; }
                string id = defName.Replace("District_", "");
                var size = new Vector2Int(Mathf.Max(1, def.footprint.x), Mathf.Max(1, def.footprint.y));
                // Footprint centre on the map (metres, yard-local), then on the tree (+y is down, north up).
                float mx = (cx + (size.x - 1) * 0.5f) * 30f, mz = cz * 20f + size.y * 10f;
                var centre = new Vector2(mx * DistrictTreeScale, DistrictTreeTop - mz * DistrictTreeScale);
                if (!DistrictCosts.TryGetValue(defName, out var price))
                    throw new System.InvalidOperationException($"{defName} has no prices in DistrictCosts");
                // How far its middle is from the portal's deposit point (the yard's north edge is z = 20, the top of
                // cell (0,0)), for the progression sim's walks and haul trips.
                def.portalDistance = Vector2.Distance(new Vector2(mx, mz), new Vector2(0f, 20f - PortalApronDepth));
                EditorUtility.SetDirty(def);

                bool graves = def.kind == DistrictKind.Graves;
                var open = Upgrade($"District_{id}", $"Open {def.displayName}",
                    graves ? $"Opens {def.displayName} with {PlotsOnUnlock} of its {def.plotCount} plots." : $"Opens {def.displayName}.",
                    UpgradeBranch.Graveyard, Resource.Wood, 1, price.unlock, 1f);
                SetDistrict(open, def, DistrictUpgrade.Unlock, graves ? PlotsOnUnlock : 0);
                // Districts open once the yard is full (tree revamp, 2026-11-23; owner: "districts available way too
                // early"): a first district needs More Plots II and Deeper Records I, the first forest the Hatchet too (the
                // yard's trees use it first); the rest need the district they are reached through (DistrictVia). The first
                // mine no longer needs the Old Pick (owner's playtest, 2026-11-26: "weird to unlock the pickaxe before you
                // have anything to use it on"): the Old Pick needs the mine instead (CreateDefaultContent), bare hands mine.
                DistrictVia.TryGetValue(defName, out var via);
                if (via != null && unlocks.TryGetValue(via, out var parent)) Requires(open, (parent, 1));
                else if (def.kind == DistrictKind.Forest) Requires(open, (yardPlots, 1), (yardRecords, 1), (hatchet, 1));
                else Requires(open, (yardPlots, 1), (yardRecords, 1));
                unlocks[defName] = open;
                nodes.Add(open);

                // Where each node sits round the district's centre: tall districts stack, wide ones run along.
                Vector2[] spots = size.y > 1
                    ? new[] { new Vector2(0f, -130f), new Vector2(-55f, -25f), new Vector2(55f, -25f), new Vector2(-55f, 80f), new Vector2(55f, 80f), new Vector2(0f, 175f) }
                    : size.x > 1
                        ? new[] { new Vector2(-270f, 0f), new Vector2(-160f, 0f), new Vector2(-50f, 0f), new Vector2(60f, 0f), new Vector2(170f, 0f), new Vector2(280f, 0f) }
                        : new[] { Vector2.zero };
                open.treePosition = centre + spots[0];
                if (!graves) continue;

                var prev = open;
                for (int k = 1; k <= PlotNodes; k++)
                {
                    var more = Upgrade($"District_{id}_Plots_{k}", $"Plots {Roman(k)}",
                        $"Opens {PlotsPerNode} more plots in {def.displayName}.",
                        UpgradeBranch.Graveyard, Resource.Wood, 1, price.plots[k - 1], 1f);
                    SetDistrict(more, def, DistrictUpgrade.Plots, PlotsPerNode);
                    Requires(more, (open, 1));
                    more.family = $"{def.displayName}: Plots";
                    more.displayName = $"{def.displayName}: More Plots";
                    more.treePosition = centre + spots[k];
                    nodes.Add(more);
                    prev = more;
                }
                var older = Upgrade($"District_{id}_Tier", "Older Dead",
                    $"{def.displayName}'s graves are a grave tier better.",
                    UpgradeBranch.Graveyard, Resource.Wood, 1, price.tier, 1f);
                SetDistrict(older, def, DistrictUpgrade.Tier, 1);
                Requires(older, (open, 1));
                older.displayName = $"{def.displayName}: Older Dead";
                older.treePosition = centre + spots[PlotNodes + 1];
                nodes.Add(older);
            }
            return nodes;
        }

        static void SetDistrict(UpgradeDef node, DistrictDef def, DistrictUpgrade effect, int amount)
        {
            node.district = def;
            node.districtEffect = effect;
            node.districtAmount = amount;
            node.levelNames = System.Array.Empty<string>();
            EditorUtility.SetDirty(node);
        }

        static DistrictMap BuildDistrictMap(GameObject yard)
        {
            var map = yard.AddComponent<DistrictMap>();
            var so = new SerializedObject(map);
            var list = so.FindProperty("placements");
            list.arraySize = 0;
            foreach (var (defName, x, z) in MapLayout)
            {
                var def = AssetDatabase.LoadAssetAtPath<DistrictDef>($"Assets/_Game/Data/Districts/{defName}.asset");
                if (def == null || def.prefab == null) { Debug.LogWarning($"[Map] {defName} missing or has no prefab; skipped."); continue; }
                var go = (GameObject)PrefabUtility.InstantiatePrefab(def.prefab, yard.transform);
                go.name = def.prefab.name;
                int i = list.arraySize;
                list.InsertArrayElementAtIndex(i);
                var e = list.GetArrayElementAtIndex(i);
                e.FindPropertyRelative("def").objectReferenceValue = def;
                e.FindPropertyRelative("cell").vector2IntValue = new Vector2Int(x, z);
                e.FindPropertyRelative("instance").objectReferenceValue = go.GetComponent<District>();
            }
            so.FindProperty("startUnlocked").intValue = 0; // the yard alone; F4/F5 open districts in dev builds
            so.FindProperty("fencePrefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Art/Prefabs/PF_Fence.prefab");
            so.FindProperty("brokenFencePrefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Art/Prefabs/PF_Fence_Broken.prefab");
            so.FindProperty("fencePillarPrefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Art/Prefabs/PF_Fence_Pillar.prefab");
            so.ApplyModifiedPropertiesWithoutUndo();
            map.EnsureInstances();
            map.ApplyActive();
            map.RebuildBoundary();
            return map;
        }

        const string UiFolder = "Assets/_Game/Data/UI";

        /// <summary>The upgrade tree's panel: scales with screen height from 1280x720, over the IMGUI HUD.</summary>
        static UnityEngine.UIElements.PanelSettings UpgradeTreePanel()
        {
            if (!AssetDatabase.IsValidFolder(UiFolder)) AssetDatabase.CreateFolder("Assets/_Game/Data", "UI");
            string themePath = UiFolder + "/GraveyardTheme.tss";
            if (!System.IO.File.Exists(themePath))
            {
                System.IO.File.WriteAllText(themePath, "@import url(\"unity-theme://default\");\n");
                AssetDatabase.ImportAsset(themePath);
            }
            var theme = AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.ThemeStyleSheet>(themePath);
            string path = UiFolder + "/PS_UpgradeTree.asset";
            var ps = AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.PanelSettings>(path);
            if (ps == null)
            {
                ps = ScriptableObject.CreateInstance<UnityEngine.UIElements.PanelSettings>();
                AssetDatabase.CreateAsset(ps, path);
            }
            ps.themeStyleSheet = theme;
            ps.scaleMode = UnityEngine.UIElements.PanelScaleMode.ScaleWithScreenSize;
            ps.referenceResolution = new Vector2Int(1280, 720);
            ps.screenMatchMode = UnityEngine.UIElements.PanelScreenMatchMode.MatchWidthOrHeight;
            ps.match = 1f;
            ps.sortingOrder = 10;
            EditorUtility.SetDirty(ps);
            AssetDatabase.SaveAssets();
            return ps;
        }


        /// <summary>
        /// The upgrade assets past the end of a chain: Upgrade_{X}_N with N greater than chain X's length, given each
        /// chain's first node name ("Upgrade_MorePlots") and length. Nothing else is ever returned (district nodes,
        /// other chains' nodes, unknown assets), so a sweep with it cannot delete a node that is merely missing from
        /// this build's tree. Plain logic over asset paths, tested in UpgradeSweepTests.
        /// </summary>
        public static System.Collections.Generic.List<string> StaleChainTails(
            System.Collections.Generic.IEnumerable<(string firstNode, int length)> chains,
            System.Collections.Generic.IEnumerable<string> existingPaths)
        {
            var lengths = new System.Collections.Generic.Dictionary<string, int>();
            foreach (var (first, length) in chains) lengths[first] = length;
            var stale = new System.Collections.Generic.List<string>();
            foreach (var path in existingPaths)
            {
                string name = System.IO.Path.GetFileNameWithoutExtension(path);
                int cut = name.LastIndexOf('_');
                if (cut <= 0 || !int.TryParse(name.Substring(cut + 1), out int k) || name.Substring(cut + 1) != k.ToString()) continue;
                if (lengths.TryGetValue(name.Substring(0, cut), out int len) && k > len) stale.Add(path);
            }
            return stale;
        }

        /// <summary>Graves the starting yard opens (base PlotCount + More Plots); the grid itself holds 29.</summary>
        public const int YardPlotCap = 12;
        /// <summary>
        /// How hard prices past the opening are stretched (owner, 2026-11-26: the win at about 5 hours, the tree lasting as
        /// long): a price c over its resource's floor becomes c x (c / floor)^stretch, rounded to two figures. The opening
        /// (everything under the floor: Slow Dawn I, the first intern, the spade, More Plots I, ...) is untouched, and the
        /// order of every chain is kept. GS_PRICE_STRETCH overrides it while tuning.
        /// </summary>
        public static double PriceStretch => EnvDouble("GS_PRICE_STRETCH", PriceStretchDefault);
        const double PriceStretchDefault = 0.75;
        /// <summary>The most any price is multiplied by the stretch. GS_PRICE_STRETCH_CAP overrides it while tuning.</summary>
        public static double PriceStretchCap => EnvDouble("GS_PRICE_STRETCH_CAP", PriceStretchCapDefault);
        // 3.5 since the Coffin Contract (Task 7; it was 4.5): the 25 coffin nodes are bought on top of the old tree, and the
        // whole tree must be owned a little before the ~5 hour win.
        const double PriceStretchCapDefault = 3.5;
        /// <summary>The stretch for Metal and Wood prices. GS_PRICE_STRETCH_MW overrides it while tuning.</summary>
        public static double PriceStretchMetalWood => EnvDouble("GS_PRICE_STRETCH_MW", PriceStretchMetalWoodDefault);
        // 0.05 since the Coffin Contract (Task 7; it was 0.1): the bench eats the late wood and ingots, so Metal and Wood
        // stretch less again, or the last Wood and Metal nodes leave nights with nothing to buy.
        // (It was 0.15 for a day, 2026-11-27, to hold back the overtime smelter's faster coffins; that made the whole
        // Metal/Wood mid game dearer, so the fix wave put it back and retuned at the coffins instead: see
        // MassProductionAmountsDefault / MassProductionCostsDefault.)
        const double PriceStretchMetalWoodDefault = 0.05;
        /// <summary>
        /// What Mass Production I-V each add to CoffinsPerCraft (Coffin Contract, Task 7 retune). GS_MASS_AMOUNTS
        /// ("1,2,4,8,16") overrides it while tuning.
        /// </summary>
        public static float[] MassProductionAmounts => EnvFloats("GS_MASS_AMOUNTS", MassProductionAmountsDefault);
        // Most of a craft's coffins come with the last node (it was +1, +2, +4, +8, +16 in Task 6): the contract is mostly
        // made after the tree, on Mass Production V and the full crew (BalanceTests.WinComesShortlyAfterTheWholeTree).
        // V +36 since 2026-11-27 (was +30): the headstones' breaking costs the sim's player time and the contract a little
        // pace, and seed 1 won 31.3 min after the whole tree; +36 brings every seed back inside 30 (BatchTune: gap 6.8-25.4).
        static readonly float[] MassProductionAmountsDefault = { 1, 1, 1, 3, 36 };

        /// <summary>Mass Production I-V prices, Wood, before the stretch (Task 7 retune). GS_MASS_PRICES overrides them while tuning.</summary>
        public static double[] MassProductionCosts => System.Array.ConvertAll(EnvFloats("GS_MASS_PRICES", MassProductionCostsDefault), x => (double)x);
        // Mass Production V is the dearest Wood node, bought near the end of the tree (the contract's last stretch). 1,400
        // (1,700 Wood after the stretch) since the fix wave, 2026-11-27 (it was 340, 390 after the stretch): Banked Coals
        // keeping the overtime hearth makes ingots and so coffins faster, and at 340 Mass Production V's +30 came up to
        // 44 min before the last Power nodes. Dearer, it lands at the end of the tree again, with the Metal/Wood stretch
        // back at 0.05 so the mid game is unchanged (seeds 1-10: win median 306.1, 298.0-314.6; tree 292.5; win minus
        // all-owned 3.4-21.7 min; dry max 2; @20/60/120 min 30/96/155 owned; first district night 7).
        static readonly float[] MassProductionCostsDefault = { 40, 80, 130, 190, 1400 };

        static float[] EnvFloats(string name, float[] fallback)
        {
            var s = System.Environment.GetEnvironmentVariable(name);
            if (string.IsNullOrWhiteSpace(s)) return fallback;
            var parts = s.Split(',');
            if (parts.Length != fallback.Length) return fallback;
            var v = new float[parts.Length];
            for (int i = 0; i < parts.Length; i++)
                if (!float.TryParse(parts[i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v[i])) return fallback;
            return v;
        }

        static double StretchFloor(Resource r) => r switch { Resource.Power => 40, Resource.Metal => 12, _ => 20 };

        public static double StretchPrice(double cost, Resource r)
        {
            // Metal and Wood income stays near flat late on (about 100-150 Metal a night), while Power compounds; so they
            // stretch far less (the sim's 6-9 dry nights were all Metal nodes at Power's stretch).
            double floor = StretchFloor(r), s = r == Resource.Power ? PriceStretch : PriceStretchMetalWood;
            if (s <= 0 || cost <= floor) return cost;
            // Capped, so the top of a ladder (Bone Appetit VII, the last diggers) doesn't run away from the rest: the
            // sim saw 4-8 nights with nothing to buy before those, without the cap.
            double v = cost * System.Math.Min(PriceStretchCap, System.Math.Pow(cost / floor, s));
            double mag = System.Math.Pow(10, System.Math.Floor(System.Math.Log10(v)) - 1); // two significant figures
            return System.Math.Round(v / mag) * mag;
        }

        static double EnvDouble(string name, double fallback) =>
            double.TryParse(System.Environment.GetEnvironmentVariable(name), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : fallback;
        /// <summary>The base night timer in seconds (playtest fixes 2026-11-20; it was 60): night 1 digs about 3.5
        /// shallow graves bare-handed and breaks about 3 crosses at the sim's 70% (CLAUDE.md Tuning has the sum). The
        /// night-1 grave count is a step function of the timer: the fourth grave fits from about 45.8 s, so 45.5 s gives
        /// 3.1 graves on seeds 1-10 and 46 s gives 3.8 (crosses 3.0 either way).</summary>
        public const float NightSeconds = 46f;
        /// <summary>The Necromancer's Grasp, owned from the start (owner's playtest, 2026-11-27): its base reach (m) and pull (m/s).</summary>
        public const float GraspRange = 4f, GraspStrength = 3f;
        /// <summary>The browser demo sells nodes up to this many steps from the seal (owner, 2026-11-20; it was 4).</summary>
        public const int DemoMaxDepth = 2;
        /// <summary>Seconds minions keep working after the night timer (owner, 2026-11-21).</summary>
        public const float MinionOvertimeSeconds = 10f;
        /// <summary>What Overtime Pay I-V each add to MinionOvertime (owner, 2026-11-21).</summary>
        public static readonly float[] OvertimePaySeconds = { 10f, 15f, 20f, 30f, 45f };
        /// <summary>Overtime Pay I-V prices, Power (tuned with BatchTune, 2026-11-21).</summary>
        public static readonly double[] OvertimePayCosts = { 60, 190, 330, 700, 1400 };
        /// <summary>The Night Watchman's Ledger, Power: a late sink (tuned with BatchTune, 2026-11-21).</summary>
        public const double LedgerCost = 1900;
        /// <summary>Second Wind I-III prices, Power (stamina, 2026-11-21; I is in the demo; tuned with BatchTune).</summary>
        public static readonly double[] SecondWindCosts = { 22, 150, 330 };
        /// <summary>Steady Breath I-III prices, Power (full game; tuned with BatchTune).</summary>
        public static readonly double[] SteadyBreathCosts = { 180, 340, 700 };

        /// <summary>
        /// One upgrade as a chain of single-buy nodes: Upgrade_{file} is the first (so its id and asset survive),
        /// Upgrade_{file}_2 the second, and so on. Each needs the one before; names come from <paramref name="names"/>
        /// or are numbered ("Sharper Shovel II"). Call Requires on the first node for what the chain hangs off.
        /// </summary>
        static UpgradeDef[] Chain(string file, string display, string desc, UpgradeBranch branch, Resource costResource,
            int count, double baseCost, float growth, string[] names, params (StatId stat, StatOp op, float value)[] mods)
        {
            // The web (tree revamp, 2026-11-23): a numbered chain is a family of same-named nodes ("Bone Appetit", the
            // popup says "2 of 7 owned") bought in any order the web allows, so no node needs the one before; named
            // chains (the tools) are separate names. Hard requirements and links are set afterwards (WireTheWeb).
            var chain = new UpgradeDef[count];
            bool named = names != null;
            for (int k = 0; k < count; k++)
            {
                string node = k == 0 ? file : $"{file}_{k + 1}";
                var def = Upgrade(node, named && k < names.Length ? names[k] : display,
                    desc, branch, costResource, 1, System.Math.Round(baseCost * System.Math.Pow(growth, k)), 1f, mods);
                def.levelNames = System.Array.Empty<string>();
                def.family = !named && count > 1 ? display : "";
                def.prerequisites = System.Array.Empty<UpgradePrerequisite>();
                chain[k] = def;
            }
            return chain;
        }

        /// <summary>
        /// A chain with an explicit price per node (balance pass 2026-11-20): node k costs costs[k-1]. The browser
        /// demo sells a chain's first nodes and the full game the rest, so one growth rate cannot price both.
        /// </summary>
        static UpgradeDef[] Chain(string file, string display, string desc, UpgradeBranch branch, Resource costResource,
            double[] costs, string[] names, params (StatId stat, StatOp op, float value)[] mods)
        {
            var chain = Chain(file, display, desc, branch, costResource, costs.Length, 1, 1f, names, mods);
            for (int k = 0; k < chain.Length; k++)
            {
                chain[k].baseCost = costs[k];
                EditorUtility.SetDirty(chain[k]);
            }
            return chain;
        }

        static string Roman(int n) => n switch { 1 => "I", 2 => "II", 3 => "III", 4 => "IV", 5 => "V", 6 => "VI", 7 => "VII", 8 => "VIII", _ => n.ToString() };


        /// <summary>Tree units per grid cell on the web (tree revamp, 2026-11-23).</summary>
        public const float CellSize = 92f;

        /// <summary>
        /// Lays the tree out as a web (tree revamp, 2026-11-23): sets each node's area, icon, badge and diamond, places it
        /// on the grid with <see cref="TreeWebLayout"/> (areas clockwise from north: Minions, Night, Portal, Graveyard,
        /// the Wilds, Tools; the Wilds start at ring 3 beside the Tools, gated on the Hatchet), and writes the links on
        /// both ends. The centre gets no links of its own (it is always open); the area roots link to it.
        /// </summary>
        static void WireTheWeb(UpgradeDef centre, System.Collections.Generic.List<UpgradeDef> all,
            System.Collections.Generic.Dictionary<UpgradeDef, (TreeArea area, string icon, NodeBadge badge)> look,
            System.Collections.Generic.List<UpgradeDef> bigs, UpgradeDef wildsGate)
        {
            centre.area = TreeArea.Centre;
            centre.big = true;
            var nodes = new System.Collections.Generic.List<GraveyardShift.Core.Progression.WebNode>();
            var byName = new System.Collections.Generic.Dictionary<string, UpgradeDef> { [centre.name] = centre };
            foreach (var d in all)
            {
                if (d == centre) continue;
                if (!look.TryGetValue(d, out var l)) throw new System.InvalidOperationException($"{d.name} has no area/icon (WireTheWeb's look table)");
                d.area = l.area; d.icon = l.icon; d.badge = l.badge; d.big = bigs.Contains(d);
                byName[d.name] = d;
                double factor = d.costResource == Resource.Power ? 1 : 8;
                if (d.area == TreeArea.Wilds && d.costResource == Resource.Power) factor = 4; // Logger, Miner, Stoker: after their district
                bool late = d.area == TreeArea.Wilds || d.district != null;                    // districts after the yard
                var hard = new string[d.prerequisites.Length];
                for (int i = 0; i < hard.Length; i++) hard[i] = d.prerequisites[i].upgrade.name;
                nodes.Add(new GraveyardShift.Core.Progression.WebNode
                {
                    Id = d.name, Area = (int)d.area, Order = d.baseCost * factor + (late ? 300 : 0), Hard = hard,
                    Family = d.district != null ? d.district.displayName : !string.IsNullOrEmpty(d.family) ? d.family : d.name,
                    Gate = d.area == TreeArea.Wilds ? wildsGate.name : null,
                });
            }
            var result = GraveyardShift.Core.Progression.TreeWebLayout.Build(centre.name, nodes,
                new[] { (int)TreeArea.Minions, (int)TreeArea.Night, (int)TreeArea.Portal, (int)TreeArea.Graveyard, (int)TreeArea.Wilds, (int)TreeArea.Tools },
                new System.Collections.Generic.Dictionary<int, int> { [(int)TreeArea.Wilds] = 3 },
                new System.Collections.Generic.Dictionary<int, double> { [(int)TreeArea.Graveyard] = 3.0, [(int)TreeArea.Wilds] = 2.6 });
            var links = new System.Collections.Generic.Dictionary<UpgradeDef, System.Collections.Generic.List<UpgradeDef>>();
            foreach (var d in all) links[d] = new System.Collections.Generic.List<UpgradeDef>();
            foreach (var (a, b) in result.Links)
            {
                var da = byName[a]; var db = byName[b];
                if (da != centre) links[da].Add(db);
                if (db != centre) links[db].Add(da);
            }
            // A gate (a node others need) shows as soon as what it needs is owned (owner's playtest, 2026-11-28: Stoker and
            // Bench Supply sat hidden behind unrelated buys). The layout puts most gates beside what they need; any that
            // still has no link to its needs gets one to its requirement, even across cells (a "requirement link").
            var gates = new System.Collections.Generic.HashSet<UpgradeDef>();
            foreach (var d in all) foreach (var p in d.prerequisites) if (p.upgrade != null) gates.Add(p.upgrade);
            foreach (var d in all)
            {
                if (!gates.Contains(d) || d.prerequisites.Length == 0) continue;
                var needs = new System.Collections.Generic.HashSet<UpgradeDef>();
                var stack = new System.Collections.Generic.Stack<UpgradeDef>(); stack.Push(d);
                while (stack.Count > 0) foreach (var p in stack.Pop().prerequisites) if (p.upgrade != null && needs.Add(p.upgrade)) stack.Push(p.upgrade);
                if (links[d].Exists(needs.Contains)) continue;
                var (dx, dy) = result.Cells[d.name];
                UpgradeDef to = null; double best = double.MaxValue;
                foreach (var p in d.prerequisites)
                {
                    var (px, py) = result.Cells[p.upgrade.name];
                    double dist = System.Math.Sqrt((px - dx) * (px - dx) + (py - dy) * (py - dy)) + (p.upgrade.area == d.area ? 0 : 1000);
                    if (dist < best) { best = dist; to = p.upgrade; }
                }
                links[d].Add(to); links[to].Add(d);
            }
            foreach (var d in all)
            {
                var (x, y) = result.Cells[d.name];
                d.treePosition = new Vector2(x * CellSize, y * CellSize);
                d.links = links[d].ToArray();
                EditorUtility.SetDirty(d);
            }
        }

        /// <summary>Adds hard requirements to the ones a node already has (Requires replaces them).</summary>
        static void AlsoRequires(UpgradeDef def, params (UpgradeDef upgrade, int level)[] reqs)
        {
            var list = new System.Collections.Generic.List<UpgradePrerequisite>(def.prerequisites ?? System.Array.Empty<UpgradePrerequisite>());
            foreach (var (u, l) in reqs)
                if (!list.Exists(p => p.upgrade == u)) list.Add(new UpgradePrerequisite { upgrade = u, minLevel = l });
            def.prerequisites = list.ToArray();
            EditorUtility.SetDirty(def);
        }

        static void Requires(UpgradeDef def, params (UpgradeDef upgrade, int level)[] reqs)
        {
            def.prerequisites = new UpgradePrerequisite[reqs.Length];
            for (int i = 0; i < reqs.Length; i++)
                def.prerequisites[i] = new UpgradePrerequisite { upgrade = reqs[i].upgrade, minLevel = reqs[i].level };
            EditorUtility.SetDirty(def);
        }


        static StatBaseValue Base(StatId id, float v) => new() { stat = id, value = v };

        static LootDef Loot(string file, string display, LootKind kind, int slots, float stackHeight, Color color,
            params (Resource resource, double amount)[] yields)
        {
            var def = LoadOrCreate<LootDef>($"{DataRoot}/Loot/Loot_{file}.asset", out _);
            def.displayName = display;
            def.kind = kind;
            def.slots = slots;
            def.stackHeight = stackHeight;
            def.greyboxColor = color;
            def.yields = new ResourceAmount[yields.Length];
            for (int i = 0; i < yields.Length; i++) def.yields[i] = new ResourceAmount(yields[i].resource, yields[i].amount);
            EditorUtility.SetDirty(def);
            return def;
        }

        static GraveTypeDef GraveType(string file, string display, int tier, float weight, float digTime, Color color, Color glow,
            (LootDef loot, float weight)[] remains, int goodsRolls, float goodsChance, float pityStep, (LootDef loot, float weight)[] goods)
        {
            var def = LoadOrCreate<GraveTypeDef>($"{DataRoot}/Graves/Grave_{file}.asset", out _);
            def.displayName = display;
            def.tier = tier;
            def.spawnWeight = weight;
            def.digTime = digTime;
            def.greyboxColor = color;
            def.rarityGlow = glow;
            def.remainsTable = Table(remains);
            def.goodsRolls = goodsRolls;
            def.goodsChance = goodsChance;
            def.goodsPityStep = pityStep;
            def.goodsTable = Table(goods);
            EditorUtility.SetDirty(def);
            return def;
        }

        static void StandardPit(GraveTypeDef def, float width, float length, float depth)
        {
            def.pitSize = new Vector2(width, length);
            def.pitDepth = depth;
            EditorUtility.SetDirty(def);
        }

        static LootEntry[] Table((LootDef loot, float weight)[] rows)
        {
            var t = new LootEntry[rows.Length];
            for (int i = 0; i < rows.Length; i++) t[i] = new LootEntry { loot = rows[i].loot, weight = rows[i].weight };
            return t;
        }

        static UpgradeDef Upgrade(string file, string display, string desc, UpgradeBranch branch, Resource costResource,
            int maxLevel, double baseCost, float growth, params (StatId stat, StatOp op, float value)[] mods)
        {
            var def = LoadOrCreate<UpgradeDef>($"{DataRoot}/Upgrades/Upgrade_{file}.asset", out _);
            def.displayName = display;
            def.costResource = costResource;
            def.description = desc;
            def.branch = branch;
            def.maxLevel = maxLevel;
            def.baseCost = baseCost;
            def.costGrowth = growth;
            def.modifiersPerLevel = new StatModifierSpec[mods.Length];
            for (int i = 0; i < mods.Length; i++)
                def.modifiersPerLevel[i] = new StatModifierSpec { stat = mods[i].stat, op = mods[i].op, valuePerLevel = mods[i].value };
            // The web's fields start clean every build; WireTheWeb fills them in.
            def.links = System.Array.Empty<UpgradeDef>();
            def.family = "";
            def.big = false;
            def.icon = "";
            def.badge = NodeBadge.None;
            def.area = TreeArea.Centre;
            EditorUtility.SetDirty(def);
            return def;
        }

        static T LoadOrCreate<T>(string path, out bool created) where T : ScriptableObject
        {
            var existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (existing != null) { created = false; return existing; }
            var asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            created = true;
            return asset;
        }

        // ───────────────────────────── Scene ─────────────────────────────

        [MenuItem("Graveyard Shift/Build Greybox Scene", priority = 1)]
        public static void BuildGreyboxScene()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            CreateDefaultContent(); // rewrites loot, graves and upgrades from the numbers in this file
            // Forest and mine nodeCount = what the runtime spawner lands on every seed (post-playtest fix, 2026-11-21).
            DistrictKit.FitNodeCounts();
            // Grave / loot wrapper prefabs around the AssetForge KayKit models (needs the forge batch imported).
            YardDressing.BuildGamePrefabs();
            MinionSetup.Build();
            MailmanSetup.Build();
            LindaSetup.Build(); // intro/onboarding Task 8: PF_Linda on the mailman's body
            PortalSetup.Build();
            // The HUD's and the tree's resource icons from the forge models (owner's night-6 playtest, 2026-11-21).
            ResourceIcons.Render();
            TreeIcons.Render(); // the upgrade tree's node icons (tree revamp, 2026-11-23)

            EnsureFolder("Assets/_Game/Scenes");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            // Load AFTER NewScene: switching scenes unloads unreferenced assets, nulling earlier handles.
            var config = AssetDatabase.LoadAssetAtPath<GameConfig>($"{DataRoot}/GameConfig.asset");

            var fogColor = new Color(0.07f, 0.07f, 0.13f);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.16f, 0.17f, 0.3f);
            RenderSettings.ambientEquatorColor = new Color(0.1f, 0.1f, 0.18f);
            RenderSettings.ambientGroundColor = new Color(0.04f, 0.04f, 0.06f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            // Thin enough that the portal at the far wall still reads from the other end (~35 m).
            RenderSettings.fogDensity = 0.022f;
            RenderSettings.fogColor = fogColor;
            RenderSettings.skybox = null;

            // Moonlight: the only directional light. Moonlit blue, not pitch black.
            var moon = new GameObject("Moonlight").AddComponent<Light>();
            moon.type = LightType.Directional;
            // Toon shading reads best with a bright, nearly white key; the blue lives in ambient and fog.
            moon.color = new Color(0.85f, 0.88f, 1f);
            moon.intensity = 0.9f;
            moon.shadows = LightShadows.Soft;
            moon.transform.rotation = Quaternion.Euler(40f, -35f, 0f);

            // Graveyard root: NavMeshSurface bakes only its children (ground, graves, portal).
            var yard = new GameObject("Graveyard");
            var surface = yard.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.Children;
            surface.useGeometry = UnityEngine.AI.NavMeshCollectGeometry.PhysicsColliders;

            // Yard: a walled rectangle sized after Can 'Em All's factory floor (GameConfig.yardSize).
            // +Z is north. The portal is set into the tall north wall, like their can tube.
            float w = config.yardSize.x, l = config.yardSize.y;
            float northZ = l * 0.5f;

            BuildGround(yard.transform, w, l);

            BuildWalls(yard.transform, w, l);

            var graves = new GameObject("Graves").transform;
            graves.SetParent(yard.transform, false);
            // Fixed set dressing (KayKit via AssetForge). The generator keeps graves clear of its colliders.
            var decor = new GameObject("Decor").transform;
            decor.SetParent(yard.transform, false);
            YardDressing.DressYard(yard.transform, decor, w, l, northZ);
            // The big crypt facing the portal, its stairs, and the workshop underneath.
            var crypt = CryptWorkshop.Build(yard.transform, decor, l * 0.5f);

            // Portal. The GameObject is the deposit point on the floor in front of the north wall;
            // the glowing ring (Visual) sits in the wall. Light #1 of the two realtime lights.
            const float portalDiameter = 5.6f, apronDepth = PortalApronDepth;
            var portalGo = new GameObject("Portal");
            portalGo.transform.SetParent(yard.transform, false);
            portalGo.transform.localPosition = new Vector3(0f, 0f, northZ - apronDepth);

            var apron = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            apron.name = "DepositRing";
            Object.DestroyImmediate(apron.GetComponent<Collider>());
            apron.transform.SetParent(portalGo.transform, false);
            apron.transform.localPosition = new Vector3(0f, 0.01f, 0f);
            apron.transform.localScale = new Vector3(5f, 0.01f, 5f); // = 2 x base PortalRadius
            SetColor(apron, new Color(0.15f, 0.35f, 0.2f), new Color(0.1f, 0.45f, 0.2f));

            // The owner's portal models (2026-11-18, PortalSetup) when they're imported; else the greybox ring.
            Transform visual;
            Vector3 spinAxis;
            float spinSpeed;
            var portalArt = AssetDatabase.LoadAssetAtPath<GameObject>(PortalSetup.PrefabPath);
            if (portalArt != null)
            {
                var art = (GameObject)PrefabUtility.InstantiatePrefab(portalArt, portalGo.transform);
                art.name = "PortalArt";
                visual = art.transform.Find("Visual");
                spinAxis = Vector3.forward; // the swirl faces the yard along z
                spinSpeed = 10f;            // slow: the stone ring turns with the vortex
                Object.DestroyImmediate(apron); // the rune dais marks the deposit point now
            }
            else
            {
                visual = BuildGreyboxPortal(portalGo.transform, portalDiameter, apronDepth);
                spinAxis = Vector3.up; // the disc's own axis (faces the yard)
                spinSpeed = 30f;
            }

            var portalLight = new GameObject("PortalLight").AddComponent<Light>();
            portalLight.transform.SetParent(portalGo.transform, false);
            // In front of the swirl (the model's frame fills the old spot).
            portalLight.transform.localPosition = portalArt != null ? new Vector3(0f, 4.3f, 0.4f) : new Vector3(0f, 3f, apronDepth - 1.8f);
            portalLight.type = LightType.Point;
            portalLight.color = new Color(0.45f, 1f, 0.6f);
            portalLight.range = 20f;
            portalLight.intensity = 5f;
            portalLight.shadows = LightShadows.None;
            var portal = portalGo.AddComponent<Portal>();
            SetRef(portal, "visual", visual);
            var portalSo = new SerializedObject(portal);
            portalSo.FindProperty("spinAxis").vector3Value = spinAxis;
            portalSo.FindProperty("spinSpeed").floatValue = spinSpeed;
            // The necro energy (owner, 2026-11-18): motes drawn into the swirl, embers off the dais, the swallow
            // burst, and the green trail on loot being drawn in.
            var swirlAt = visual != null ? visual.position : portalGo.transform.position + Vector3.up * 3f;
            var vfx = NecroVfx.Portal(portalGo.transform, swirlAt, Quaternion.identity, portalDiameter * 0.5f,
                portalGo.transform.position + Vector3.up * (portalArt != null ? 0.3f : 0.02f),
                portalArt != null ? new Vector2(6f, 4f) : new Vector2(5f, 5f));
            portalSo.FindProperty("baseTop").floatValue = portalArt != null ? 0.3f : 0.02f;
            portalSo.FindProperty("swallowBurst").objectReferenceValue = vfx.SwallowBurst;
            portalSo.FindProperty("trailMaterial").objectReferenceValue = vfx.Trail;
            portalSo.ApplyModifiedPropertiesWithoutUndo();

            // The portal's wall as the front of a big crypt (playtest 2026-11-23).
            CryptFacade.Build(yard.transform, portalGo.transform, l);

            // The smelter's pad (2026-11-19): yard dressing from night 1, by the portal toward the mines.
            SmelterSetup.Build(yard.transform, decor, portalGo.transform);
            // The coffin bench's pad (Coffin Contract, 2026-11-26): yard dressing from night 1, in the south-west.
            CoffinBenchSetup.Build(yard.transform, decor);

            // The player starts (and spends every day) in the workshop under the crypt.
            var spawn = crypt.PlayerSpawn;

            var generator = yard.AddComponent<GraveyardGenerator>();
            SetRef(generator, "graveRoot", graves);
            SetRef(generator, "portal", portalGo.transform);
            SetRef(generator, "playerSpawn", crypt.StairTop); // keep the top of the stairs clear
            SetRef(generator, "decorRoot", decor);
            SetRef(generator, "navSurface", surface);
            SetRef(generator, "summonMaterial", SummonMaterial());
            var map = BuildDistrictMap(yard);
            SetRef(generator, "districts", map);
            FitYardPlotCap(generator, config);

            var player = BuildPlayer(spawn.position, out var motor, out var verbs, out var carry);

            var systems = new GameObject("Systems");
            var session = systems.AddComponent<GameSession>();
            SetRef(session, "config", config);
            var minions = systems.AddComponent<MinionSpawner>();
            SetRef(minions, "portal", portalGo.transform);
            SetRef(minions, "summonMaterial", SummonMaterial()); // off-duty minions sink away with it
            // Loaded after NewScene: handles from before it get unloaded.
            var minionPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Art/Prefabs/Game/PF_Minion.prefab");
            if (minionPrefab != null) SetRef(minions, "prefab", minionPrefab.GetComponent<MinionBrain>());
            var zombiePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(MinionSetup.ZombiePath);
            if (zombiePrefab != null) SetRef(minions, "zombiePrefab", zombiePrefab.GetComponent<MinionBrain>());
            var internPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(MinionSetup.InternPath);
            if (internPrefab != null) SetRef(minions, "internPrefab", internPrefab.GetComponent<MinionBrain>());
            var nightCtl = systems.AddComponent<NightController>();
            SetRef(nightCtl, "generator", generator);
            SetRef(nightCtl, "minions", minions);
            SetRef(nightCtl, "player", motor);
            SetRef(nightCtl, "playerSpawn", spawn);
            SetRef(nightCtl, "surfaceZone", crypt.SurfaceZone);
            SetRef(nightCtl, "workshopZone", crypt.WorkshopZone);
            SetRef(nightCtl, "shopZone", crypt.ShopZone);
            // The postman with the shift newsletter (loaded after NewScene, like the minion prefab).
            var mailman = AssetDatabase.LoadAssetAtPath<GameObject>(MailmanSetup.PrefabPath);
            if (mailman != null) SetRef(nightCtl, "mailmanPrefab", mailman.GetComponent<Mailman>());
            SetRef(nightCtl, "mailmanSpot", crypt.MailmanSpot);
            SetRef(nightCtl, "summonMaterial", SummonMaterial());
            var lightsSo = new SerializedObject(nightCtl);
            var wl = lightsSo.FindProperty("workshopLights");
            wl.arraySize = 1;
            wl.GetArrayElementAtIndex(0).objectReferenceValue = crypt.WorkshopLight;
            var sl = lightsSo.FindProperty("surfaceLights");
            sl.arraySize = 1;
            sl.GetArrayElementAtIndex(0).objectReferenceValue = portalLight;
            lightsSo.ApplyModifiedPropertiesWithoutUndo();
            var onboardingDirector = BuildOnboarding(systems.transform, yard.transform, nightCtl, crypt, l * 0.5f, generator, motor, carry, portalGo.transform);
            var hud = systems.AddComponent<GreyboxHud>();
            SetRef(hud, "night", nightCtl);
            SetRef(hud, "verbs", verbs);
            SetRef(hud, "playerCarry", carry);
            SetRef(hud, "onboarding", onboardingDirector);
            // The same action asset as the player's adapter, so a rebind reaches the HUD's Esc and E too.
            SetRef(hud, "actions", AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputActionsPath));
            var treeGo = new GameObject("UpgradeTree");
            treeGo.transform.SetParent(systems.transform, false);
            var treeDoc = treeGo.AddComponent<UnityEngine.UIElements.UIDocument>();
            treeDoc.panelSettings = UpgradeTreePanel();
            var treeView = treeGo.AddComponent<GraveyardShift.UI.UpgradeTreeView>();
            SetRef(hud, "tree", treeView);
            var resourceIcons = AssetDatabase.LoadAssetAtPath<GraveyardShift.UI.ResourceIconSet>(ResourceIcons.AssetPath);
            SetRef(hud, "icons", resourceIcons);
            SetRef(treeView, "icons", resourceIcons);
            // The node icons: white silhouettes of our own models (tree revamp, 2026-11-23).
            SetRef(treeView, "treeIcons", AssetDatabase.LoadAssetAtPath<GraveyardShift.UI.TreeIconSet>(TreeIcons.AssetPath));
            // The Daily Grind as a sheet of paper (playtest, 2026-11-20), on the same panel as the tree.
            var paperGo = new GameObject("ReportPaper");
            paperGo.transform.SetParent(systems.transform, false);
            var paperDoc = paperGo.AddComponent<UnityEngine.UIElements.UIDocument>();
            paperDoc.panelSettings = treeDoc.panelSettings;
            paperDoc.sortingOrder = 1;
            SetRef(hud, "paper", paperGo.AddComponent<GraveyardShift.UI.ReportPaper>());
            // The overtime prompt (2026-11-21), top-centre on the same panel, under the tree and the paper.
            var promptGo = new GameObject("OvertimePrompt");
            promptGo.transform.SetParent(systems.transform, false);
            var promptDoc = promptGo.AddComponent<UnityEngine.UIElements.UIDocument>();
            promptDoc.panelSettings = treeDoc.panelSettings;
            promptDoc.sortingOrder = -1;
            SetRef(hud, "prompt", promptGo.AddComponent<GraveyardShift.UI.OvertimePrompt>());
            // The Esc menu (title/save/options Task 5): its own document above the paper, the Options screen inside it.
            var pauseGo = new GameObject("PauseMenu");
            pauseGo.transform.SetParent(systems.transform, false);
            var pauseDoc = pauseGo.AddComponent<UnityEngine.UIElements.UIDocument>();
            pauseDoc.panelSettings = treeDoc.panelSettings;
            pauseDoc.sortingOrder = 5;
            var pauseMenu = pauseGo.AddComponent<GraveyardShift.UI.PauseMenu>();
            SetRef(pauseMenu, "actions", AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputActionsPath));
            SetRef(hud, "menu", pauseMenu);
            // Linda's dialogue (intro/onboarding Task 7): the bubble over her head and the bottom box, its own document on
            // the tree's panel between the top prompt and the tree; the "HELLO my name is" sticker on its own document
            // (`Systems/NameSticker`, a sibling: a UIDocument under another's GameObject becomes a child document inside
            // that one's root) above the paper, under the Esc menu. The director speaks through it from its first line;
            // E reaches her lines through the player's input adapter.
            var dialogueGo = new GameObject("LindaDialogue");
            dialogueGo.transform.SetParent(systems.transform, false);
            var dialogueDoc = dialogueGo.AddComponent<UnityEngine.UIElements.UIDocument>();
            dialogueDoc.panelSettings = treeDoc.panelSettings;
            dialogueDoc.sortingOrder = -0.5f;
            var dialogue = dialogueGo.AddComponent<GraveyardShift.UI.LindaDialogue>();
            var stickerGo = new GameObject("NameSticker");
            stickerGo.transform.SetParent(systems.transform, false);
            var stickerDoc = stickerGo.AddComponent<UnityEngine.UIElements.UIDocument>();
            stickerDoc.panelSettings = treeDoc.panelSettings;
            stickerDoc.sortingOrder = 2;
            var sticker = stickerGo.AddComponent<GraveyardShift.UI.NameSticker>();
            SetRef(dialogue, "director", onboardingDirector);
            SetRef(dialogue, "viewCamera", player.GetComponentInChildren<Camera>());
            SetRef(dialogue, "nameFont", AssetDatabase.LoadAssetAtPath<UnityEngine.TextCore.Text.FontAsset>(TitleSetup.CreepsterAsset));
            SetRef(dialogue, "sticker", sticker);
            SetRef(dialogue, "letterBlip", LoadLetterBlip());
            SetRef(onboardingDirector, "speakerSource", dialogue);
            // Gary's dialog box (owner, 2026-11-22, Your Apprenticeship): the same box with his name, top right over the
            // shop, its own document just above the tree's (sorting 0.5: over the tree at 0, under the paper at 1).
            var garyGo = new GameObject("GaryDialogue");
            garyGo.transform.SetParent(systems.transform, false);
            var garyDoc = garyGo.AddComponent<UnityEngine.UIElements.UIDocument>();
            garyDoc.panelSettings = treeDoc.panelSettings;
            garyDoc.sortingOrder = 0.5f;
            var garyBox = garyGo.AddComponent<GraveyardShift.UI.LindaDialogue>();
            SetRef(garyBox, "director", onboardingDirector);
            SetRef(garyBox, "nameFont", AssetDatabase.LoadAssetAtPath<UnityEngine.TextCore.Text.FontAsset>(TitleSetup.CreepsterAsset));
            SetRef(garyBox, "letterBlip", LoadLetterBlip());
            var garySo = new SerializedObject(garyBox);
            garySo.FindProperty("speakerName").stringValue = Core.Onboarding.OnboardingLines.GaryName;
            garySo.FindProperty("boxOnly").boolValue = true;
            garySo.FindProperty("boxTopRight").boolValue = true;
            garySo.ApplyModifiedPropertiesWithoutUndo();
            SetRef(onboardingDirector, "garySource", garyBox);
            SetRef(treeView, "onboarding", onboardingDirector);
            SetRef(hud, "nameSticker", sticker);
            SetRef(player.GetComponent<PlayerInputAdapter>(), "onboarding", onboardingDirector);
            // Night 0's polish (owner playtest 2026-11-22): the edge chevron toward an off-screen objective and the big
            // Dawn countdown, each its own document on the tree's panel, under Linda's dialogue, over the top prompt.
            var chevronGo = new GameObject("ObjectiveChevron");
            chevronGo.transform.SetParent(systems.transform, false);
            var chevronDoc = chevronGo.AddComponent<UnityEngine.UIElements.UIDocument>();
            chevronDoc.panelSettings = treeDoc.panelSettings;
            chevronDoc.sortingOrder = -0.6f;
            var chevron = chevronGo.AddComponent<GraveyardShift.UI.ObjectiveChevron>();
            SetRef(chevron, "director", onboardingDirector);
            SetRef(chevron, "viewCamera", player.GetComponentInChildren<Camera>());
            var countdownGo = new GameObject("DawnCountdown");
            countdownGo.transform.SetParent(systems.transform, false);
            var countdownDoc = countdownGo.AddComponent<UnityEngine.UIElements.UIDocument>();
            countdownDoc.panelSettings = treeDoc.panelSettings;
            countdownDoc.sortingOrder = -0.7f;
            var countdown = countdownGo.AddComponent<GraveyardShift.UI.DawnCountdownView>();
            SetRef(countdown, "director", onboardingDirector);
            SetRef(countdown, "night", nightCtl); // the stair top's orientation 3-2-1 (2026-11-27)
            SetRef(countdown, "font", AssetDatabase.LoadAssetAtPath<UnityEngine.TextCore.Text.FontAsset>(TitleSetup.CreepsterAsset));
            // The loot cue's shared glints (playtest, 2026-11-20): one particle system for every loose item.
            NecroVfx.LootGlints(systems.transform);

            var cam = player.GetComponentInChildren<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = fogColor;
            // The visual pass (2026-11-18): sky, fog, post, painted ground, grass, light pools, mist.
            Atmosphere.Apply(yard.transform, generator, config, cam, portalGo.transform, crypt.StairTop.position, w, l);
            OptimizeStaticScenery(yard.transform, generator.transform, cam);
            FeedbackSetup.EnsureConfig();

            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log("[Graveyard Shift] Greybox scene built at " + ScenePath);
            // The title scene (title/save/options Task 6) and the build list (Title first, then Graveyard); the Graveyard
            // scene is opened again afterwards.
            TitleSetup.Build(true);
        }

        /// <summary>
        /// Night 0's scene pieces (intro/onboarding Task 5): `Systems/Onboarding` (the director's home, Task 6), the
        /// invisible `OnboardingStairWall` over the stairwell's open mouth (a lid from the lawn up 3 m, parapets
        /// included, so nobody can hop in beside it; a scene-root object, so neither the yard's NavMesh bake nor the
        /// generator's Decor check sees it; its collider is off until the director locks the stairs), and the night's
        /// fixed grave type and loot on the NightController.
        /// </summary>
        static OnboardingDirector BuildOnboarding(Transform systems, Transform yard, NightController nightCtl, CryptWorkshop.Result crypt, float hl,
            GraveyardGenerator generator, FirstPersonMotor motor, CarryStack carry, Transform portal)
        {
            var onboarding = new GameObject("Onboarding");
            onboarding.transform.SetParent(systems, false);

            float top = CryptWorkshop.StairTopZ(hl), front = CryptWorkshop.CryptFrontZ(hl);
            var wall = new GameObject("OnboardingStairWall");
            wall.transform.SetPositionAndRotation(yard.TransformPoint(new Vector3(0f, 1.5f, (top + front) * 0.5f)), yard.rotation);
            var box = wall.AddComponent<BoxCollider>();
            // The parapets sit at x = ±(PitHalfWidth + 0.25), 0.6 m wide: the lid covers them to their outer edge.
            box.size = new Vector3((CryptWorkshop.PitHalfWidth + 0.25f + 0.3f) * 2f, 3f, top - front + 0.1f);
            box.enabled = false;

            SetRef(nightCtl, "stairTop", crypt.StairTop);
            SetRef(nightCtl, "stairWall", box);
            SetRef(nightCtl, "onboardingGraveType", AssetDatabase.LoadAssetAtPath<GraveTypeDef>($"{DataRoot}/Graves/Grave_Shallow.asset"));
            var so = new SerializedObject(nightCtl);
            var loot = so.FindProperty("onboardingLoot");
            loot.arraySize = 2;
            loot.GetArrayElementAtIndex(0).objectReferenceValue = AssetDatabase.LoadAssetAtPath<LootDef>($"{DataRoot}/Loot/Loot_Bones.asset");
            loot.GetArrayElementAtIndex(1).objectReferenceValue = AssetDatabase.LoadAssetAtPath<LootDef>($"{DataRoot}/Loot/Loot_Coin.asset");
            so.ApplyModifiedPropertiesWithoutUndo();

            // Task 6: the director, Linda (PF_Linda since Task 8), her fixed spots and two markers. The
            // grave-side and tree-side spots are worked out at runtime from the grave and the tree themselves.
            var director = onboarding.AddComponent<OnboardingDirector>();
            SetRef(director, "night", nightCtl);
            SetRef(director, "generator", generator);
            SetRef(director, "player", motor);
            SetRef(director, "playerCarry", carry);
            SetRef(director, "summonMaterial", SummonMaterial());
            SetRef(director, "linda", PlaceLinda(onboarding.transform, motor.transform));

            var fwd = yard.forward;
            var right = yard.right;
            // In front of the player at the stair top (Night 0 starts there facing north), facing back at them.
            SetRef(director, "arrivalSpot", Spot(onboarding.transform, "LindaSpot_StairTop", crypt.StairTop.position + fwd * 2.6f, -fwd));
            // On the lawn west of the dais, toward the stairs, facing the walk in.
            SetRef(director, "portalSpot", Spot(onboarding.transform, "LindaSpot_Portal", portal.position - right * 3.9f - fwd * 0.8f, -fwd + right * 0.5f));
            // Beside the counter, outside the shop zone (west of it), facing the stairs.
            var shop = crypt.ShopZone;
            var counter = shop.transform.TransformPoint(new Vector3(-(shop.Size.x * 0.5f + 0.8f), -shop.Size.y * 0.5f + 0.05f, -0.4f));
            SetRef(director, "counterSpot", Spot(onboarding.transform, "LindaSpot_Counter", counter, fwd));
            SetRef(director, "stairsSpot", crypt.StairTop);

            // Owner playtest 2026-11-22: bone-white in a green rim (the green arrow vanished into the portal's green),
            // 1.5x the size. Cell 6 is plain white on the variant; the marker tints it bone through a property block.
            var arrowMesh = OnboardingArrowMesh();
            var rimMesh = OnboardingArrowRimMesh();
            var arrowMat = Atmosphere.PaletteVariant("Marker", (6, Color.white, Color.white));
            arrowMat.SetColor("_OutlineColor", Atmosphere.H("#1E5A2C"));
            arrowMat.SetFloat("_RimStrength", 0f);
            EditorUtility.SetDirty(arrowMat);
            var rimMat = MarkerRimMaterial();
            var poolMat = MarkerGlowMaterial();
            var markersSo = new SerializedObject(director);
            var markers = markersSo.FindProperty("markers");
            markers.arraySize = 2;
            for (int i = 0; i < 2; i++)
                markers.GetArrayElementAtIndex(i).objectReferenceValue = BuildMarker(onboarding.transform, "Marker_" + i, arrowMesh, arrowMat, rimMesh, rimMat, poolMat);
            markersSo.ApplyModifiedPropertiesWithoutUndo();

            SetRef(director, "boneLoot", AssetDatabase.LoadAssetAtPath<LootDef>($"{DataRoot}/Loot/Loot_Bones.asset"));
            SetRef(director, "coinLoot", AssetDatabase.LoadAssetAtPath<LootDef>($"{DataRoot}/Loot/Loot_Coin.asset"));
            SetRef(director, "branchLoot", AssetDatabase.LoadAssetAtPath<LootDef>($"{DataRoot}/Loot/Loot_DeadBranch.asset"));
            return director;
        }

        static Transform Spot(Transform parent, string name, Vector3 position, Vector3 facing)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            facing.y = 0f;
            t.SetPositionAndRotation(position, Quaternion.LookRotation(facing.normalized));
            return t;
        }

        /// <summary>
        /// Linda (Task 8): a PF_Linda instance named "Linda" under Systems/Onboarding, watching the player. No collider
        /// (nothing to get stuck on, not workable or pickable), no light; outside the yard root and ignored by the NavMesh
        /// build, so neither the bake nor grave placement sees her. Starts hidden: the director summons her in.
        /// </summary>
        static Transform PlaceLinda(Transform parent, Transform player)
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(LindaSetup.PrefabPath);
            if (src == null) throw new System.InvalidOperationException($"[GreyboxSetup] missing {LindaSetup.PrefabPath} (LindaSetup.Build)");
            var go = (GameObject)PrefabUtility.InstantiatePrefab(src, parent);
            go.name = "Linda";
            SetRef(go.GetComponent<Linda>(), "watch", player);
            go.SetActive(false);
            return go.transform;
        }

        static OnboardingMarker BuildMarker(Transform parent, string name, Mesh arrowMesh, Material arrowMat, Mesh rimMesh, Material rimMat, Material poolMat)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            var arrow = new GameObject("Arrow", typeof(MeshFilter), typeof(MeshRenderer));
            arrow.transform.SetParent(root.transform, false);
            arrow.GetComponent<MeshFilter>().sharedMesh = arrowMesh;
            var ar = arrow.GetComponent<MeshRenderer>();
            ar.sharedMaterial = arrowMat;
            ar.shadowCastingMode = ShadowCastingMode.Off;
            // The green rim: a shell round the arrow drawn back faces only, so it shows as an edge round the body.
            var rim = new GameObject("Rim", typeof(MeshFilter), typeof(MeshRenderer));
            rim.transform.SetParent(arrow.transform, false);
            rim.GetComponent<MeshFilter>().sharedMesh = rimMesh;
            var rr = rim.GetComponent<MeshRenderer>();
            rr.sharedMaterial = rimMat;
            rr.shadowCastingMode = ShadowCastingMode.Off;
            rr.receiveShadows = false;
            var pool = GameObject.CreatePrimitive(PrimitiveType.Quad);
            pool.name = "GlowPool";
            Object.DestroyImmediate(pool.GetComponent<Collider>());
            pool.transform.SetParent(root.transform, false);
            pool.transform.localPosition = new Vector3(0f, 0.04f, 0f);
            pool.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            pool.transform.localScale = Vector3.one * 1.7f;
            var pr = pool.GetComponent<MeshRenderer>();
            pr.sharedMaterial = poolMat;
            pr.shadowCastingMode = ShadowCastingMode.Off;
            pr.receiveShadows = false;
            var marker = root.AddComponent<OnboardingMarker>();
            SetRef(marker, "arrow", arrow.transform);
            SetRef(marker, "pool", pool.transform);
            SetRef(marker, "body", ar);
            SetRef(marker, "rim", rr);
            root.SetActive(false);
            return marker;
        }

        /// <summary>The marker arrow's size (owner playtest 2026-11-22: 1.5x the first 0.8 m arrow).</summary>
        public const float MarkerArrowScale = 1.5f;
        /// <summary>How far the green rim's shell stands off the arrow (m, before the pulse).</summary>
        const float MarkerRimThickness = 0.055f;

        /// <summary>
        /// The marker arrow (<c>SM_OnboardingArrow</c>): a four-sided head pointing down under a square shaft, 1.2 m
        /// (0.8 m x <see cref="MarkerArrowScale"/>), flat-shaded, every UV on palette cell 6 (white on the marker variant).
        /// </summary>
        static Mesh OnboardingArrowMesh() => ArrowMesh("SM_OnboardingArrow", 0f);

        /// <summary>
        /// The arrow's rim shell (<c>SM_OnboardingArrowRim</c>): the same arrow grown by <see cref="MarkerRimThickness"/>
        /// on every side (the apex pushed down along the head's slope), drawn back faces only by
        /// <c>M_OnboardingArrowRim</c>, so it shows as a green edge round the body.
        /// </summary>
        static Mesh OnboardingArrowRimMesh() => ArrowMesh("SM_OnboardingArrowRim", MarkerRimThickness);

        static Mesh ArrowMesh(string name, float grow)
        {
            string path = $"Assets/_Game/Art/Atmosphere/{name}.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            bool create = mesh == null;
            if (create) mesh = new Mesh { name = name };
            mesh.Clear();
            var verts = new System.Collections.Generic.List<Vector3>();
            var tris = new System.Collections.Generic.List<int>();
            void Tri(Vector3 a, Vector3 b, Vector3 c) { int i = verts.Count; verts.Add(a); verts.Add(b); verts.Add(c); tris.Add(i); tris.Add(i + 1); tris.Add(i + 2); }
            // Unity front faces wind clockwise: the quads below are listed anticlockwise from outside, so flipped here.
            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d) { Tri(a, c, b); Tri(a, d, c); }
            const float k = MarkerArrowScale;
            float hw = 0.24f * k + grow, head = 0.38f * k, sw = 0.085f * k + grow, top = 0.82f * k + grow, under = head - grow;
            // The head's faces slope at atan(head / half-width): pushed out by `grow`, the apex drops by grow / cos.
            float slope = Mathf.Atan2(0.38f, 0.24f);
            var apex = new Vector3(0f, -grow / Mathf.Cos(slope), 0f);
            Vector3 H(float x, float z) => new(x, head, z);
            Vector3 S(float x, float y, float z) => new(x, y, z);
            // Head: four faces down to the apex, and its top (wound so faces point outward).
            Tri(apex, H(-hw, -hw), H(hw, -hw));
            Tri(apex, H(hw, -hw), H(hw, hw));
            Tri(apex, H(hw, hw), H(-hw, hw));
            Tri(apex, H(-hw, hw), H(-hw, -hw));
            Quad(H(-hw, -hw), H(hw, -hw), H(hw, hw), H(-hw, hw));
            // Shaft: four sides and a cap (the shell's shaft starts inside the head, so no gap shows at the neck).
            Quad(S(-sw, under, -sw), S(sw, under, -sw), S(sw, top, -sw), S(-sw, top, -sw));
            Quad(S(sw, under, -sw), S(sw, under, sw), S(sw, top, sw), S(sw, top, -sw));
            Quad(S(sw, under, sw), S(-sw, under, sw), S(-sw, top, sw), S(sw, top, sw));
            Quad(S(-sw, under, sw), S(-sw, under, -sw), S(-sw, top, -sw), S(-sw, top, sw));
            Quad(S(-sw, top, -sw), S(sw, top, -sw), S(sw, top, sw), S(-sw, top, sw));
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            var uv = new Vector2[verts.Count];
            for (int i = 0; i < uv.Length; i++) uv[i] = new Vector2(6.5f / 8f, 0.5f / 4f);
            mesh.uv = uv;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            if (create) AssetDatabase.CreateAsset(mesh, path);
            else EditorUtility.SetDirty(mesh);
            return mesh;
        }

        /// <summary>
        /// <c>M_OnboardingArrowRim</c>: URP Unlit, opaque, front faces culled (so only the shell's inside shows, round
        /// the body), in an HDR green the marker scales with its pulse (bloom softens its edge). No light.
        /// </summary>
        static Material MarkerRimMaterial()
        {
            const string path = "Assets/_Game/Art/Atmosphere/M_OnboardingArrowRim.mat";
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            else if (m.shader != shader) m.shader = shader;
            m.SetColor("_BaseColor", new Color(0.3f, 1.9f, 0.55f, 1f));
            m.SetFloat("_Cull", (float)CullMode.Front);
            m.SetFloat("_Surface", 0f);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary><c>M_GlowPool_Marker</c>: the marker's additive GlowDecal pool, in the summon magic's green.</summary>
        static Material MarkerGlowMaterial()
        {
            const string path = "Assets/_Game/Art/Atmosphere/M_GlowPool_Marker.mat";
            var shader = Shader.Find("GraveyardShift/GlowDecal");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            else if (m.shader != shader) m.shader = shader;
            m.SetColor("_Color", new Color(0.4f, 1f, 0.5f, 0.3f));
            m.SetFloat("_Falloff", 2.0f);
            m.SetFloat("_Wobble", 0.05f);
            EditorUtility.SetDirty(m);
            return m;
        }

        static GameObject BuildPlayer(Vector3 position, out FirstPersonMotor motor, out PlayerVerbs verbs, out CarryStack carry)
        {
            var player = new GameObject("Player");
            player.transform.position = position;
            var cc = player.AddComponent<CharacterController>();
            cc.height = 1.8f;
            cc.radius = 0.35f;
            cc.center = new Vector3(0f, 0.9f, 0f);
            cc.stepOffset = 0.4f;

            var pivot = new GameObject("CameraPivot");
            pivot.transform.SetParent(player.transform, false);
            pivot.transform.localPosition = new Vector3(0f, 1.6f, 0f);
            var cam = pivot.AddComponent<Camera>();
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 120f;
            pivot.tag = "MainCamera";
            pivot.AddComponent<AudioListener>();

            // Player lantern: realtime light #2 of 2. Warm, short range — mood, not necessity.
            var lantern = new GameObject("Lantern").AddComponent<Light>();
            lantern.transform.SetParent(pivot.transform, false);
            // Just behind the floating lantern (top left, owner 2026-11-18), so the light comes from it and stays
            // clear of the carry stack low in the middle.
            lantern.transform.localPosition = ViewModelSetup.LanternFloat + new Vector3(0.05f, 0.02f, -0.45f);
            lantern.type = LightType.Point;
            // Warm necro green, matched to the lantern's glass (night-6 playtest, 2026-11-21; it was a warm orange).
            lantern.color = new Color(0.85f, 1f, 0.6f); // hue ~82 deg, soft: it tints the stairwell, not floods it
            lantern.range = 9f;
            lantern.intensity = 1.35f; // 1.6 when orange: the green carries more luminance, so the pool keeps its brightness
            lantern.shadows = LightShadows.None;

            var anchor = new GameObject("StackAnchor").transform;
            anchor.SetParent(pivot.transform, false);
            anchor.localPosition = ViewModelSetup.StackAnchor; // centre, between the hands

            // First-person arms (ViewModelSetup): the lantern hangs from the left glove, the right glove holds
            // the current digging tool. The realtime light stays where it was tuned (above-left) so it
            // doesn't blow out the stack.
            var vm = ViewModelSetup.Build(pivot.transform);
            ViewModelSetup.OverlayCamera(cam);

            motor = player.AddComponent<FirstPersonMotor>();
            SetRef(motor, "cameraPivot", pivot.transform);
            SetRef(motor, "cam", cam);

            verbs = player.AddComponent<PlayerVerbs>();
            SetRef(verbs, "cam", cam);

            carry = player.AddComponent<CarryStack>();
            SetRef(carry, "stackAnchor", anchor);
            // Loot pops ~1–1.6 m from the grave; the player stands ~2 m back to dig. A generous
            // pickup radius means "dig, take a step, it's yours" instead of hunting for bones.
            var carrySo = new SerializedObject(carry);
            carrySo.FindProperty("collectRadius").floatValue = 2.4f;
            // Owner, 2026-11-18: nothing is picked up by walking over it; E picks up, or tosses when not looking at loot (PlayerVerbs.Interact).
            carrySo.FindProperty("autoCollect").boolValue = false;
            carrySo.FindProperty("carriedScale").floatValue = 0.55f;
            carrySo.ApplyModifiedPropertiesWithoutUndo();

            SetRef(vm, "verbs", verbs);

            // Dirt, chips and sparks where a blow lands, and the camera's nod (StrikeEffects, owner 2026-11-18).
            var strikes = NecroVfx.StrikeBursts(player.transform);
            var fx = player.AddComponent<StrikeEffects>();
            SetRef(fx, "verbs", verbs);
            SetRef(fx, "motor", motor);
            SetRef(fx, "dirt", strikes.Dirt);
            SetRef(fx, "chips", strikes.Chips);
            SetRef(fx, "sparks", strikes.Sparks);

            var input = player.AddComponent<PlayerInputAdapter>();
            SetRef(input, "actions", AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputActionsPath));
            SetRef(input, "motor", motor);
            SetRef(input, "verbs", verbs);
            return player;
        }

        /// <summary>
        /// The ground: four slabs around the hole the crypt stairs go down through, reaching 10 m past
        /// every wall so the edges never show void. Slabs (not a plane) so they also roof the workshop.
        /// </summary>
        static void BuildGround(Transform yard, float w, float l)
        {
            var root = new GameObject("Ground").transform;
            root.SetParent(yard, false);
            var toonGround = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Art/Materials/M_Toon_Ground.mat");
            if (toonGround != null && toonGround.HasProperty("_OutlineWidth"))
            {
                toonGround.SetFloat("_OutlineWidth", 0f); // slab edges would otherwise draw seam lines across the yard
                EditorUtility.SetDirty(toonGround);
            }
            GroundCutout.MarkGround(toonGround); // open graves cut real holes in it
            // The yard's slabs stop at the yard (2026-11-17): districts bring their own ground, and the
            // OuterGround (outside the yard root, so it isn't baked) shows bare earth under locked cells.
            float x0 = -w * 0.5f, x1 = w * 0.5f, z0 = -l * 0.5f, z1 = l * 0.5f;
            float hx = CryptWorkshop.PitHalfWidth, hz0 = CryptWorkshop.CryptFrontZ(l * 0.5f), hz1 = CryptWorkshop.StairTopZ(l * 0.5f);
            void Slab(string name, float ax, float bx, float az, float bz)
            {
                var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
                g.name = name;
                g.transform.SetParent(root, false);
                g.transform.localPosition = new Vector3((ax + bx) * 0.5f, -0.05f, (az + bz) * 0.5f);
                g.transform.localScale = new Vector3(bx - ax, 0.1f, bz - az);
                if (toonGround != null) g.GetComponent<Renderer>().sharedMaterial = toonGround;
                else SetColor(g, new Color(0.16f, 0.22f, 0.14f));
                GroundCutout.MarkGround(g);
            }
            Slab("GroundNorth", x0, x1, hz1, z1);
            Slab("GroundSouth", x0, x1, z0, hz0);
            Slab("GroundWest", x0, -hx, hz0, hz1);
            Slab("GroundEast", hx, x1, hz0, hz1);

            // Under the whole map plus a margin, a few cm lower so district slabs win where they overlap.
            // Four slabs framing the yard, never one under it: a single slab roofed over the crypt stair
            // opening and stopped the player at the top step (2026-11-17).
            const float margin = 40f;
            float mx = DistrictGrid.CellWidth * (DistrictGrid.MaxRing + 0.5f) + margin;
            float mz0 = -DistrictGrid.CellDepth * (DistrictGrid.MaxRing + 1) - margin;
            float mz1 = DistrictGrid.CellDepth * (DistrictGrid.MaxRing + 1) + margin;
            var outer = new GameObject("OuterGround").transform;
            outer.position = yard.position;
            outer.rotation = yard.rotation;
            void Outer(string name, float ax, float bx, float az, float bz)
            {
                var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
                g.name = name;
                g.transform.SetParent(outer, false);
                g.transform.localPosition = new Vector3((ax + bx) * 0.5f, -0.13f, (az + bz) * 0.5f);
                g.transform.localScale = new Vector3(bx - ax, 0.2f, bz - az);
                if (toonGround != null) g.GetComponent<Renderer>().sharedMaterial = toonGround;
                else SetColor(g, new Color(0.16f, 0.22f, 0.14f));
                GroundCutout.MarkGround(g);
            }
            Outer("OuterNorth", -mx, mx, z1, mz1);
            Outer("OuterSouth", -mx, mx, mz0, z0);
            Outer("OuterWest", -mx, x0, z0, z1);
            Outer("OuterEast", x1, mx, z0, z1);
        }

        /// <summary>
        /// Low cemetery wall on three sides, a tall end wall on the north side that holds the portal.
        /// Children of the yard root, so the NavMesh bakes them as obstacles.
        /// </summary>
        /// <summary>
        /// Draw-call pass (optimization branch, 2026-11-24): last in the scene build, after Atmosphere has finished
        /// restyling, the static scenery of the portal crypt, the yard's decor, the north wall and the workshop is merged
        /// per material and area (see <see cref="StaticMerge"/>; the districts are merged in their own prefabs by the
        /// district kit), and the player camera stops drawing the SmallProps layer past its cull distance.
        /// </summary>
        static void OptimizeStaticScenery(Transform yard, Transform generator, Camera cam)
        {
            var roots = new (Transform root, string prefix)[]
            {
                (yard.Find("PortalCrypt"), "Scene_PortalCrypt"),
                (generator.Find("Decor"), "Scene_Decor"),
                (yard.Find("Walls"), "Scene_Walls"),
                (GameObject.Find("Workshop")?.transform, "Scene_Workshop"),
            };
            foreach (var (root, prefix) in roots)
            {
                if (root == null) { Debug.LogWarning("[Graveyard Shift] static merge: no " + prefix); continue; }
                Debug.Log($"[Graveyard Shift] static merge {prefix}: {StaticMerge.Optimize(root, prefix)}");
            }
            if (cam != null && !cam.TryGetComponent<Gameplay.Rendering.LayerCullDistances>(out _))
                cam.gameObject.AddComponent<Gameplay.Rendering.LayerCullDistances>();
        }

        static void BuildWalls(Transform yard, float w, float l)
        {
            var walls = new GameObject("Walls").transform;
            walls.SetParent(yard, false);
            const float t = 0.6f, low = 1.3f, tall = 9f;
            var stone = new Color(0.3f, 0.29f, 0.36f);
            float wallZ = l * 0.5f + t * 0.5f;
            Block("Wall", walls, new Vector3(0f, tall * 0.5f, wallZ), new Vector3(w + t * 2f, tall, t), stone);
            // Break up the slab: a darker plinth, a coping course on top and buttress piers, so it reads
            // as a mausoleum wall rather than a box. Piers skip the portal frame in the middle.
            var plinth = new Color(0.22f, 0.21f, 0.27f);
            var coping = new Color(0.38f, 0.36f, 0.44f);
            Block("WallPlinth", walls, new Vector3(0f, 0.45f, wallZ - 0.2f), new Vector3(w + t * 2f, 0.9f, t + 0.4f), plinth);
            Block("WallCoping", walls, new Vector3(0f, tall + 0.2f, wallZ), new Vector3(w + t * 2f + 0.4f, 0.4f, t + 0.5f), coping);
            const float pierSpacing = 5f, portalGap = 5.2f;
            for (float x = -w * 0.5f; x <= w * 0.5f + 0.01f; x += pierSpacing)
            {
                if (Mathf.Abs(x) < portalGap) continue;
                float shade = 0.92f + 0.08f * Mathf.Sin(x * 1.7f); // a little variation per pier
                Block("WallPier", walls, new Vector3(x, (tall + 0.6f) * 0.5f, wallZ - 0.35f),
                    new Vector3(1f, tall + 0.6f, t + 0.5f), stone * shade);
                Block("WallPierCap", walls, new Vector3(x, tall + 0.75f, wallZ - 0.35f),
                    new Vector3(1.3f, 0.3f, t + 0.8f), coping);
            }
            // The wall's back either side of the crypt (critic re-check 2: a black slab from the Waiting List): a facing
            // a value lighter (#4A4768), since it faces away from the moon, with a darker footing.
            float cryptHalf = CryptFacade.HalfWidth + 1.6f, end = w * 0.5f + t;
            for (int side = -1; side <= 1; side += 2)
            {
                float cx = side * (cryptHalf + end) * 0.5f, span = end - cryptHalf;
                Block("WallBack", walls, new Vector3(cx, tall * 0.5f, wallZ + t * 0.5f + 0.02f), new Vector3(span, tall, 0.04f), new Color(0.29f, 0.278f, 0.408f));
                Block("WallBackFooting", walls, new Vector3(cx, 0.45f, wallZ + t * 0.5f + 0.15f), new Vector3(span, 0.9f, 0.3f), plinth);
            }
            // The three low sides (south, east, west) are gone since the map (2026-11-17): DistrictMap fences
            // and blocks every edge between open and locked ground, including the yard's.
            _ = low;
        }

        /// <summary>The greybox portal (before the owner's models): stone pillars, lintel and step, and an
        /// emissive disc with spokes so the spin reads. Returns the spinning Visual.</summary>
        static Transform BuildGreyboxPortal(Transform portal, float portalDiameter, float apronDepth)
        {
            float frameHalf = portalDiameter * 0.5f + 0.6f, frameTop = portalDiameter + 1.4f;
            var frameColor = new Color(0.32f, 0.3f, 0.38f);
            for (int side = -1; side <= 1; side += 2)
                Block("PortalPillar", portal, new Vector3(side * frameHalf, frameTop * 0.5f, apronDepth - 0.3f),
                    new Vector3(1.2f, frameTop, 1.4f), frameColor);
            Block("PortalLintel", portal, new Vector3(0f, frameTop + 0.5f, apronDepth - 0.3f),
                new Vector3(frameHalf * 2f + 1.2f, 1f, 1.4f), frameColor);
            Block("PortalStep", portal, new Vector3(0f, 0.15f, apronDepth - 0.9f),
                new Vector3(frameHalf * 2f, 0.3f, 1.2f), frameColor);

            var visual = new GameObject("Visual").transform;
            visual.SetParent(portal, false);
            visual.localPosition = new Vector3(0f, portalDiameter * 0.5f + 0.5f, apronDepth - 0.5f);
            visual.localRotation = Quaternion.Euler(90f, 0f, 0f); // cylinder axis now points along Z
            var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            disc.name = "Disc";
            Object.DestroyImmediate(disc.GetComponent<Collider>());
            disc.transform.SetParent(visual, false);
            disc.transform.localScale = new Vector3(portalDiameter, 0.05f, portalDiameter);
            SetColor(disc, new Color(0.45f, 1f, 0.55f), new Color(0.4f, 1.6f, 0.6f));
            for (int i = 0; i < 3; i++)
            {
                var spoke = GameObject.CreatePrimitive(PrimitiveType.Cube);
                spoke.name = "Spoke";
                Object.DestroyImmediate(spoke.GetComponent<Collider>());
                spoke.transform.SetParent(visual, false);
                spoke.transform.localPosition = new Vector3(0f, -0.07f, 0f); // just in front of the disc
                spoke.transform.localRotation = Quaternion.Euler(0f, i * 60f, 0f);
                spoke.transform.localScale = new Vector3(portalDiameter * 0.92f, 0.04f, 0.3f);
                SetColor(spoke, new Color(0.1f, 0.5f, 0.25f), new Color(0.05f, 0.7f, 0.3f));
            }
            return visual;
        }

        static void ColliderOnly(string name, Transform parent, Vector3 localPos, Vector3 size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.AddComponent<BoxCollider>().size = size;
        }

        internal static GameObject Block(string name, Transform parent, Vector3 localPos, Vector3 scale, Color color)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            SetColor(go, color);
            return go;
        }

        /// <summary>
        /// The yard's plot cap is never more than its fixed grid holds (2026-11-19: the smelter pad took a cell, so
        /// 30 became what the grid yields with the pad). Never raises the cap; the balance pass may set it lower.
        /// </summary>
        static void FitYardPlotCap(GraveyardGenerator generator, GameConfig config)
        {
            int cap = config.startYardPlotCap;
            config.startYardPlotCap = 1000;
            int fits = generator.YardPlotPositions(config).Count;
            config.startYardPlotCap = Mathf.Min(cap, fits);
            if (config.startYardPlotCap != cap)
                Debug.Log($"[GreyboxSetup] startYardPlotCap {cap} -> {config.startYardPlotCap} (the yard's grid holds {fits})");
            EditorUtility.SetDirty(config);
            AssetDatabase.SaveAssets();
        }

        // ───────────────────────────── Helpers ─────────────────────────────

        const string LetterBlipFolder = "Assets/_Game/Audio/Ovani/17 Dialogue/Letter blip";

        /// <summary>The first clip in the (git-ignored) Ovani letter-blip folder, or null with no warning when it is missing.</summary>
        static AudioClip LoadLetterBlip()
        {
            if (!AssetDatabase.IsValidFolder(LetterBlipFolder)) return null;
            var guids = AssetDatabase.FindAssets("t:AudioClip", new[] { LetterBlipFolder });
            string first = null;
            foreach (var g in guids)
            {
                var p = AssetDatabase.GUIDToAssetPath(g);
                if (first == null || string.CompareOrdinal(p, first) < 0) first = p;
            }
            return first == null ? null : AssetDatabase.LoadAssetAtPath<AudioClip>(first);
        }

        static void SetRef(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(field);
            if (prop == null)
            {
                Debug.LogError($"[GreyboxSetup] {target.GetType().Name} has no serialized field '{field}'");
                return;
            }
            prop.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        internal static void SetColor(GameObject go, Color color, Color? emission = null)
        {
            const string folder = "Assets/_Game/Art/Materials/Greybox";
            EnsureFolder(folder);
            var r = go.GetComponent<Renderer>();
            var path = $"{folder}/M_Greybox_{go.name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(r.sharedMaterial);
                AssetDatabase.CreateAsset(mat, path);
            }
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            mat.color = color;
            if (emission.HasValue)
            {
                mat.EnableKeyword("_EMISSION");
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                mat.SetColor("_EmissionColor", emission.Value);
            }
            EditorUtility.SetDirty(mat);
            r.sharedMaterial = mat;
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
