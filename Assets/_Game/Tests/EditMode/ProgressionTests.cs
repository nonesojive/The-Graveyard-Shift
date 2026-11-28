using System.Collections.Generic;
using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Rng;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Progression;
using NUnit.Framework;
using UnityEngine;

namespace GraveyardShift.Tests
{
    public class UpgradeServiceTests
    {
        StatSheet _stats;
        Wallet _wallet;
        UpgradeService _svc;
        UpgradeDef _sack;

        [SetUp]
        public void SetUp()
        {
            _stats = new StatSheet();
            _stats.SetBase(StatId.CarryCapacity, 3f);
            _wallet = new Wallet();
            _svc = new UpgradeService(_stats, _wallet);
            _sack = MakeUpgrade("Sack", 2, 10, 2f, StatId.CarryCapacity, StatOp.Add, 1f);
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_sack);

        static UpgradeDef MakeUpgrade(string name, int max, double cost, float growth, StatId stat, StatOp op, float v,
            Resource resource = Resource.Power)
        {
            var d = ScriptableObject.CreateInstance<UpgradeDef>();
            d.name = name;
            d.maxLevel = max;
            d.baseCost = cost;
            d.costGrowth = growth;
            d.costResource = resource;
            d.modifiersPerLevel = new[] { new StatModifierSpec { stat = stat, op = op, valuePerLevel = v } };
            return d;
        }

        [Test]
        public void CostCurve_Grows()
        {
            Assert.AreEqual(10, _sack.CostForLevel(0));
            Assert.AreEqual(20, _sack.CostForLevel(1));
            Assert.AreEqual(40, _sack.CostForLevel(2));
        }

        [Test]
        public void Purchase_SpendsAndAppliesModifier()
        {
            _wallet.Add(Resource.Power, 100);
            Assert.IsTrue(_svc.TryPurchase(_sack));
            Assert.AreEqual(90, _wallet.Get(Resource.Power));
            Assert.AreEqual(4, _stats.GetInt(StatId.CarryCapacity));
            Assert.IsTrue(_svc.TryPurchase(_sack));
            Assert.AreEqual(70, _wallet.Get(Resource.Power));
            Assert.AreEqual(5, _stats.GetInt(StatId.CarryCapacity));
        }

        [Test]
        public void Purchase_PaysInTheUpgradesOwnResource()
        {
            var shovel = MakeUpgrade("Shovel", 3, 5, 1f, StatId.DigSpeed, StatOp.Add, 1f, Resource.Metal);
            _wallet.Add(Resource.Power, 1000);
            Assert.AreEqual(PurchaseCheck.TooExpensive, _svc.Check(shovel), "Power can't buy a Metal upgrade");
            _wallet.Add(Resource.Metal, 5);
            Assert.IsTrue(_svc.TryPurchase(shovel));
            Assert.AreEqual(0, _wallet.Get(Resource.Metal));
            Assert.AreEqual(1000, _wallet.Get(Resource.Power));
            Object.DestroyImmediate(shovel);
        }

        [Test]
        public void Purchase_BlockedByCostMaxLevelAndPrereq()
        {
            Assert.AreEqual(PurchaseCheck.TooExpensive, _svc.Check(_sack));
            _wallet.Add(Resource.Power, 1000);
            _svc.TryPurchase(_sack);
            _svc.TryPurchase(_sack);
            Assert.AreEqual(PurchaseCheck.MaxLevel, _svc.Check(_sack));

            var gated = MakeUpgrade("Gated", 1, 1, 1f, StatId.DigSpeed, StatOp.Add, 1f);
            var other = MakeUpgrade("Other", 1, 1, 1f, StatId.DigSpeed, StatOp.Add, 1f);
            gated.prerequisites = new[] { new UpgradePrerequisite { upgrade = other, minLevel = 1 } };
            Assert.AreEqual(PurchaseCheck.Locked, _svc.Check(gated));
            _svc.TryPurchase(other);
            Assert.AreEqual(PurchaseCheck.Ok, _svc.Check(gated));
            Object.DestroyImmediate(gated);
            Object.DestroyImmediate(other);
        }

        [Test]
        public void MultiplyModifier_Compounds()
        {
            var mult = MakeUpgrade("Mult", 3, 1, 1f, StatId.PowerMult_Bones, StatOp.Multiply, 1.5f);
            _stats.SetBase(StatId.PowerMult_Bones, 1f);
            _svc.SetLevel(mult, 2);
            Assert.AreEqual(2.25f, _stats.Get(StatId.PowerMult_Bones), 1e-5f);
            _svc.SetLevel(mult, 0);
            Assert.AreEqual(1f, _stats.Get(StatId.PowerMult_Bones), 1e-5f);
            Object.DestroyImmediate(mult);
        }
    }

    public class LootValueTests
    {
        static LootDef Make(LootKind kind, int slots, params (Resource r, double a)[] yields)
        {
            var d = ScriptableObject.CreateInstance<LootDef>();
            d.kind = kind;
            d.slots = slots;
            d.yields = new ResourceAmount[yields.Length];
            for (int i = 0; i < yields.Length; i++) d.yields[i] = new ResourceAmount(yields[i].r, yields[i].a);
            return d;
        }

        [Test]
        public void Remains_PayPowerWithTheRemainsAndGlobalMultipliers()
        {
            var stats = new StatSheet();
            stats.SetBase(StatId.PowerMult_Bones, 2f);
            stats.SetBase(StatId.PowerMult_All, 1.5f);
            var corpse = Make(LootKind.Remains, 5, (Resource.Power, 50));
            var v = LootValue.Evaluate(new LootItem(corpse), stats);
            Assert.AreEqual(50 * 2 * 1.5, v.power, 1e-6);
            Assert.AreEqual(0, v.metal);
            Object.DestroyImmediate(corpse);
        }

        [Test]
        public void Goods_PayEachResourceWithItsOwnMultiplier()
        {
            var stats = new StatSheet();
            stats.SetBase(StatId.PowerMult_Bones, 2f); // must not touch goods
            stats.SetBase(StatId.PowerMult_All, 1f);
            stats.SetBase(StatId.MetalMult, 3f);
            stats.SetBase(StatId.WoodMult, 1f);
            var shovel = Make(LootKind.Goods, 2, (Resource.Metal, 3), (Resource.Wood, 2));
            var trinket = Make(LootKind.Goods, 1, (Resource.Power, 15));
            var v = LootValue.Evaluate(new LootItem(shovel), stats);
            Assert.AreEqual(9, v.metal, 1e-6);
            Assert.AreEqual(2, v.wood, 1e-6);
            Assert.AreEqual(15, LootValue.Evaluate(new LootItem(trinket), stats).power, 1e-6, "remains bonus is for remains only");
            Object.DestroyImmediate(shovel);
            Object.DestroyImmediate(trinket);
        }
    }

    public class GraveLootTests
    {
        LootDef _bone, _skeleton, _coin;
        GraveTypeDef _grave;

        [SetUp]
        public void SetUp()
        {
            _bone = ScriptableObject.CreateInstance<LootDef>();
            _bone.kind = LootKind.Remains;
            _skeleton = ScriptableObject.CreateInstance<LootDef>();
            _skeleton.kind = LootKind.Remains;
            _coin = ScriptableObject.CreateInstance<LootDef>();
            _coin.kind = LootKind.Goods;
            _grave = ScriptableObject.CreateInstance<GraveTypeDef>();
            _grave.remainsTable = new[] { new LootEntry { loot = _bone, weight = 85 }, new LootEntry { loot = _skeleton, weight = 15 } };
            _grave.goodsTable = new[] { new LootEntry { loot = _coin, weight = 1 } };
            _grave.goodsRolls = 1;
            _grave.goodsChance = 0.1f;
            _grave.goodsPityStep = 0.04f;
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_bone);
            Object.DestroyImmediate(_skeleton);
            Object.DestroyImmediate(_coin);
            Object.DestroyImmediate(_grave);
        }

        [Test]
        public void EveryGrave_HasExactlyOneSetOfRemains()
        {
            var roller = new GraveLootRoller();
            var rng = new RngStream(7);
            var got = new List<LootDef>();
            for (int i = 0; i < 2000; i++)
            {
                got.Clear();
                roller.Roll(_grave, rng, got);
                Assert.AreEqual(1, got.FindAll(d => d.kind == LootKind.Remains).Count);
                Assert.LessOrEqual(got.Count, 1 + _grave.goodsRolls);
            }
        }

        [Test]
        public void Goods_AreRareButPityEndsDryStreaks()
        {
            var roller = new GraveLootRoller();
            var rng = new RngStream(11);
            var got = new List<LootDef>();
            int finds = 0, streak = 0, longest = 0;
            const int graves = 4000;
            for (int i = 0; i < graves; i++)
            {
                got.Clear();
                roller.Roll(_grave, rng, got);
                bool found = got.Contains(_coin);
                finds += found ? 1 : 0;
                streak = found ? 0 : streak + 1;
                longest = Mathf.Max(longest, streak);
            }
            // 10% base climbing 4% per miss: chance reaches 100% after 23 misses, so a streak can't pass 23.
            Assert.LessOrEqual(longest, 23);
            float rate = finds / (float)graves;
            Assert.Greater(rate, 0.1f, "pity lifts the rate above the base chance");
            Assert.Less(rate, 0.3f, "but goods stay uncommon in shallow graves");
        }

        [Test]
        public void SameSeed_SameLoot()
        {
            var a = new List<LootDef>();
            var b = new List<LootDef>();
            var ra = new RngStream(99);
            var rb = new RngStream(99);
            var rollerA = new GraveLootRoller();
            var rollerB = new GraveLootRoller();
            for (int i = 0; i < 200; i++)
            {
                rollerA.Roll(_grave, ra, a);
                rollerB.Roll(_grave, rb, b);
            }
            CollectionAssert.AreEqual(a, b);
        }
    }

    public class UpgradeTreeTests
    {
        static UpgradeDef Make(string name, int max, double cost, params (UpgradeDef up, int lvl)[] reqs)
        {
            var d = ScriptableObject.CreateInstance<UpgradeDef>();
            d.name = name;
            d.displayName = name;
            d.maxLevel = max;
            d.baseCost = cost;
            d.costGrowth = 1f;
            d.prerequisites = new UpgradePrerequisite[reqs.Length];
            for (int i = 0; i < reqs.Length; i++) d.prerequisites[i] = new UpgradePrerequisite { upgrade = reqs[i].up, minLevel = reqs[i].lvl };
            return d;
        }

        [Test]
        public void Nodes_RevealOneStepPastWhatYouOwn()
        {
            var wallet = new Wallet();
            var svc = new UpgradeService(new StatSheet(), wallet);
            var root = Make("Root", 3, 5);
            var child = Make("Child", 1, 5, (root, 1));
            var grandchild = Make("Grandchild", 1, 5, (child, 1));
            var gated = Make("Gated", 1, 5, (root, 3));

            Assert.AreEqual(NodeState.TooExpensive, UpgradeTree.StateOf(root, svc), "roots are always visible");
            Assert.AreEqual(NodeState.Mystery, UpgradeTree.StateOf(child, svc), "one step past: a '?'");
            Assert.AreEqual(NodeState.Hidden, UpgradeTree.StateOf(grandchild, svc), "two steps past: hidden");

            wallet.Add(Resource.Power, 100);
            Assert.AreEqual(NodeState.Affordable, UpgradeTree.StateOf(root, svc));
            svc.TryPurchase(root);
            Assert.AreEqual(NodeState.Affordable, UpgradeTree.StateOf(child, svc));
            Assert.AreEqual(NodeState.Mystery, UpgradeTree.StateOf(grandchild, svc));
            Assert.AreEqual(NodeState.Locked, UpgradeTree.StateOf(gated, svc), "owned, but not to the level it needs");
            StringAssert.Contains("Root 3", UpgradeTree.Requirement(gated, svc));

            svc.TryPurchase(root);
            svc.TryPurchase(root);
            Assert.AreEqual(NodeState.Maxed, UpgradeTree.StateOf(root, svc));
            Assert.AreEqual(NodeState.Affordable, UpgradeTree.StateOf(gated, svc));
            foreach (var d in new[] { root, child, grandchild, gated }) Object.DestroyImmediate(d);
        }

        [Test]
        public void DemoCap_StopsAtDepthAndForeignDistricts()
        {
            var demoDistrict = ScriptableObject.CreateInstance<DistrictDef>();
            var fullDistrict = ScriptableObject.CreateInstance<DistrictDef>();
            var wallet = new Wallet();
            wallet.Add(Resource.Power, 1000);
            var svc = new UpgradeService(new StatSheet(), wallet, new EditionCap(2, new[] { demoDistrict }));
            var root = Make("Root", 1, 5);
            var second = Make("Second", 1, 5, (root, 1));
            var third = Make("Third", 1, 5, (second, 1));
            var past = Make("PastThird", 1, 5, (third, 1));
            var open = Make("OpenDemoDistrict", 1, 5, (root, 1));
            open.district = demoDistrict;
            var closed = Make("OpenFullDistrict", 1, 5, (root, 1));
            closed.district = fullDistrict;

            Assert.AreEqual(3, svc.Cap.Depth(third));
            Assert.IsTrue(svc.TryPurchase(root));
            Assert.IsTrue(svc.TryPurchase(second));
            Assert.IsTrue(svc.TryPurchase(open), "a demo district inside the depth cap");
            Assert.AreEqual(PurchaseCheck.NotInEdition, svc.Check(closed), "a district the demo doesn't open");
            Assert.IsFalse(svc.TryPurchase(closed));
            Assert.AreEqual(PurchaseCheck.NotInEdition, svc.Check(third), "one step past the depth cap");
            Assert.AreEqual(NodeState.FullGame, UpgradeTree.StateOf(third, svc), "the demo's edge shows as full game");
            Assert.AreEqual(NodeState.Hidden, UpgradeTree.StateOf(past, svc), "nothing past the edge, not even a '?'");

            svc.Cap = null; // the full game
            Assert.AreEqual(PurchaseCheck.Ok, svc.Check(third));
            Assert.AreEqual(PurchaseCheck.Ok, svc.Check(closed));
            foreach (var o in new Object[] { root, second, third, past, open, closed, demoDistrict, fullDistrict }) Object.DestroyImmediate(o);
        }
    }

    public class ToolRulesTests
    {
        [Test]
        public void HandsWorkOnEverything_ToolsOnlyOnTheirOwnKind()
        {
            foreach (GraveyardShift.Gameplay.WorkKind k in System.Enum.GetValues(typeof(GraveyardShift.Gameplay.WorkKind)))
                Assert.IsTrue(GraveyardShift.Gameplay.ToolRules.CanWork(GraveyardShift.Gameplay.Equip.Hands, k));
            Assert.IsTrue(GraveyardShift.Gameplay.ToolRules.CanWork(GraveyardShift.Gameplay.Equip.Digger, GraveyardShift.Gameplay.WorkKind.Grave));
            Assert.IsFalse(GraveyardShift.Gameplay.ToolRules.CanWork(GraveyardShift.Gameplay.Equip.Digger, GraveyardShift.Gameplay.WorkKind.Wood));
            Assert.IsTrue(GraveyardShift.Gameplay.ToolRules.CanWork(GraveyardShift.Gameplay.Equip.Axe, GraveyardShift.Gameplay.WorkKind.Wood));
            Assert.IsFalse(GraveyardShift.Gameplay.ToolRules.CanWork(GraveyardShift.Gameplay.Equip.Axe, GraveyardShift.Gameplay.WorkKind.Grave));
            Assert.IsTrue(GraveyardShift.Gameplay.ToolRules.CanWork(GraveyardShift.Gameplay.Equip.Pick, GraveyardShift.Gameplay.WorkKind.Metal));
            Assert.IsFalse(GraveyardShift.Gameplay.ToolRules.CanWork(GraveyardShift.Gameplay.Equip.Pick, GraveyardShift.Gameplay.WorkKind.Wood));
        }
    }

    public class CarryRulesTests
    {
        [Test]
        public void Slots_FillTheStack()
        {
            Assert.IsTrue(CarryRules.CanFit(usedSlots: 0, itemCount: 0, capacity: 3, itemSlots: 1));
            Assert.IsTrue(CarryRules.CanFit(2, 2, 3, 1));
            Assert.IsFalse(CarryRules.CanFit(2, 1, 3, 2), "a partial skeleton won't fit beside two bones in three slots");
            Assert.IsTrue(CarryRules.IsFull(3, 3, 3));
            Assert.IsFalse(CarryRules.IsFull(2, 2, 3));
        }

        [Test]
        public void AnEmptyStack_CanAlwaysTakeOneItem()
        {
            Assert.IsTrue(CarryRules.CanFit(0, 0, 3, 5), "a fresh corpse can be carried alone before any upgrades");
            Assert.IsTrue(CarryRules.IsFull(5, 1, 3), "and then nothing else fits");
            Assert.IsFalse(CarryRules.CanFit(5, 1, 3, 1));
        }
    }

    /// <summary>The smelter branch against the real content: the demo's slice and the sim's blind spot.</summary>
    public class SmelterBranchTests
    {
        static GameConfig Config() => UnityEditor.AssetDatabase.LoadAssetAtPath<GameConfig>("Assets/_Game/Data/GameConfig.asset");

        static UpgradeDef Node(GameConfig config, string name)
        {
            foreach (var u in config.upgrades) if (u != null && u.name == name) return u;
            Assert.Fail($"{name} is not in the config's upgrade list");
            return null;
        }

        [Test]
        public void IngotLootUsesTheForgeModel()
        {
            var def = UnityEditor.AssetDatabase.LoadAssetAtPath<LootDef>("Assets/_Game/Data/Loot/Loot_IronIngot.asset");
            Assert.IsNotNull(def, "Loot_IronIngot is missing");
            Assert.IsNotNull(def.prefab, "Loot_IronIngot has no prefab (greybox block)");
            Assert.AreEqual("PF_LootSet_IronIngot", def.prefab.name);
            var forge = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Art/Prefabs/PF_IronIngot.prefab");
            bool nested = false;
            foreach (Transform child in def.prefab.transform)
                if (UnityEditor.PrefabUtility.GetCorrespondingObjectFromSource(child.gameObject) == forge) nested = true;
            Assert.IsTrue(nested, "PF_LootSet_IronIngot does not hold the forge's PF_IronIngot");
        }

        /// <summary>
        /// Critic pass 16: the ingot reads at night. The wrapper scales the forge bar 1.5x, draws it in the steel loot
        /// material (lighter swatches, a faint emission, a thinner outline) and carries a disabled HotIngot that only
        /// the smelter switches on; the stack height matches the bigger bar.
        /// </summary>
        [Test]
        public void IngotWrapperIsBiggerSteelAndStartsCold()
        {
            var def = UnityEditor.AssetDatabase.LoadAssetAtPath<LootDef>("Assets/_Game/Data/Loot/Loot_IronIngot.asset");
            Assert.IsNotNull(def);
            Assert.IsNotNull(def.prefab, "Loot_IronIngot has no prefab");
            var iron = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Art/Materials/M_Toon_Loot_Iron.mat");
            Assert.IsNotNull(iron, "M_Toon_Loot_Iron exists");

            Transform model = null;
            foreach (Transform child in def.prefab.transform) model = child;
            Assert.IsNotNull(model);
            Assert.AreEqual(1.5f, model.localScale.x, 0.001f, "the forge bar at 1.5x");
            Assert.AreEqual(1.5f, model.localScale.y, 0.001f);
            Assert.AreEqual(1.5f, model.localScale.z, 0.001f);
            var renderers = def.prefab.GetComponentsInChildren<Renderer>(true);
            Assert.Greater(renderers.Length, 0);
            foreach (var r in renderers)
                foreach (var m in r.sharedMaterials)
                    Assert.AreEqual(iron, m, $"{r.name} draws in M_Toon_Loot_Iron");

            // Iron grey, not dark iron and not white: the bar's swatch (cell 14); the skull stamp's (cell 31) a little
            // darker (a recess), but nowhere near the forge's near-black iron_dark (the "black hole").
            var baseMap = iron.GetTexture("_BaseMap");
            Assert.IsNotNull(baseMap);
            var copy = new Texture2D(2, 2);
            copy.LoadImage(System.IO.File.ReadAllBytes(UnityEditor.AssetDatabase.GetAssetPath(baseMap)));
            Color Cell(int cell) => copy.GetPixel((cell % 8) * copy.width / 8 + copy.width / 16, (cell / 8) * copy.height / 4 + copy.height / 8);
            Assert.Greater(Cell(14).grayscale, 0.42f, $"the bar is iron grey, not dark iron ({Cell(14)})");
            Assert.Less(Cell(14).grayscale, 0.65f, $"the bar is iron grey, not white ({Cell(14)})");
            Assert.Less(Cell(31).grayscale, Cell(14).grayscale, "the stamp is a little darker than the bar (a recess)");
            Assert.Greater(Cell(31).grayscale, 0.3f, "the stamp is not near-black (not a hole)");
            Assert.Less(Cell(14).grayscale, 0.5f, $"dark iron, not pale steel ({Cell(14)})");
            Object.DestroyImmediate(copy);
            // Critic pass 17: dark iron, not soap. No cold glow (findable by value, like other loot), a dark iron bar,
            // and the palette's full outline so it has a dark edge; HotIngot still drives the emission orange when hot.
            var e = iron.GetColor("_EmissionColor");
            Assert.AreEqual(0f, e.maxColorComponent, 1e-4f, "no cool emission when cold");
            Assert.IsNotNull(iron.GetTexture("_EmissionMap"), "the emission map stays, so HotIngot can glow it");
            Assert.GreaterOrEqual(iron.GetFloat("_OutlineWidth"), 0.004f - 1e-5f, "a dark edge like every other loot item");

            var hot = def.prefab.GetComponent<GraveyardShift.Gameplay.Smelting.HotIngot>();
            Assert.IsNotNull(hot, "the wrapper carries HotIngot");
            Assert.IsFalse(hot.enabled, "cold unless the smelter heats it");
            Assert.AreEqual(0.15f, def.stackHeight, 0.001f, "stack height matches the 1.5x bar");
        }

        /// <summary>
        /// The owner's demo cap of 2 steps from the seal (playtest 2026-11-20) ends at the Old Pick (Garden Spade, then
        /// Old Pick), so Build the Smelter (one step past the pick) and everything after it is full game only. At the old
        /// cap of 4 the demo sold Build, Banked Coals and Bellows I (this test was DemoSellsTheFirstSmelterNodes).
        /// </summary>
        [Test]
        [Ignore("demo slice re-decided after the tree revamp (owner, 2026-11-23: forget the demo for now; 2026-11-26: the Old Pick now needs the Open Quarry)")]
        public void DemoCapLeavesTheSmelterToTheFullGame()
        {
            var config = Config();
            var cap = EditionCap.For(EditionKind.Demo, config);
            Assert.IsTrue(cap.Allows(Node(config, "Upgrade_Pickaxe")), "the Old Pick is the demo's last tool step");
            foreach (var n in new[] { "Upgrade_BuildSmelter", "Upgrade_BankedCoals", "Upgrade_Bellows", "Upgrade_Bellows_2", "Upgrade_SecondCrucible", "Upgrade_Stoker" })
                Assert.IsFalse(cap.Allows(Node(config, n)), n);
        }

        // SimNeverBuysSmelterNodes went with the balance pass: the sim now models ore and smelting and buys
        // smelter nodes (ProgressionSimTests.SimBuysSmelterNodes).
    }
}
