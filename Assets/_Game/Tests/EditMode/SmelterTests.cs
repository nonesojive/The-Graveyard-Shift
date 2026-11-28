using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Smelting;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Smelting;
using NUnit.Framework;
using UnityEngine;

namespace GraveyardShift.Tests
{
    /// <summary>The smelter's rules (plain C#): ore + wood fuel in, iron ingots out, one smelt per crucible.</summary>
    public class SmelterTests
    {
        static SmelterCore Open() => new SmelterCore { Accepting = true };

        [Test]
        public void OneFuelSmeltsOneOre()
        {
            var s = Open();
            s.TryAddOre(); s.TryAddOre(); s.TryAddFuel(1);
            // A smelt starts on the first tick and finishes on it too (6 s); the second tick has no fuel left.
            int total = s.Tick(6f, 1f, 1) + s.Tick(6f, 1f, 1);
            Assert.AreEqual(1, total);
            Assert.AreEqual(1, s.Ore);
            Assert.AreEqual(0, s.Fuel);
            Assert.AreEqual(0, s.Tick(6f, 1f, 1));
            Assert.AreEqual(0, s.Smelting);
        }

        [Test]
        public void WaitsWithoutFuel()
        {
            var s = Open();
            s.TryAddOre();
            Assert.AreEqual(0, s.Tick(6f, 1f, 1));
            Assert.AreEqual(0, s.Tick(6f, 1f, 1));
            Assert.AreEqual(1, s.Ore);
            Assert.AreEqual(0, s.Smelting);
        }

        [Test]
        public void WaitsWithoutOre()
        {
            var s = Open();
            s.TryAddFuel(2);
            Assert.AreEqual(0, s.Tick(6f, 1f, 1));
            Assert.AreEqual(0, s.Tick(6f, 1f, 1));
            Assert.AreEqual(2, s.Fuel);
            Assert.AreEqual(0, s.Smelting);
        }

        [Test]
        public void TwoCruciblesSmeltInParallel()
        {
            var s = Open();
            s.TryAddOre(); s.TryAddOre(); s.TryAddFuel(2);
            Assert.AreEqual(0, s.Tick(0.01f, 1f, 2));
            Assert.AreEqual(2, s.Smelting);
            Assert.AreEqual(2, s.Tick(6f, 1f, 2));
        }

        [Test]
        public void SpeedScales()
        {
            var s = Open();
            s.TryAddOre(); s.TryAddFuel(1);
            Assert.AreEqual(0, s.Tick(0.01f, 1.35f, 1));
            Assert.AreEqual(1, s.Tick(6f / 1.35f, 1.35f, 1));
        }

        [Test]
        public void CapsRefuseExtra()
        {
            var s = Open();
            for (int i = 0; i < SmelterCore.MaxOre; i++) Assert.IsTrue(s.TryAddOre());
            Assert.IsFalse(s.TryAddOre());
            Assert.AreEqual(SmelterCore.MaxOre, s.Ore);
            Assert.AreEqual(0, s.OreRoom);

            Assert.IsTrue(s.TryAddFuel(7));
            Assert.IsFalse(s.TryAddFuel(2)); // refused whole, not partly taken
            Assert.AreEqual(7, s.Fuel);
            Assert.IsFalse(s.TryAddFuel(0));
            Assert.IsFalse(s.TryAddFuel(-1));
            Assert.IsTrue(s.TryAddFuel(1));
        }

        [Test]
        public void NotAcceptingTakesNothingButKeepsSmelting()
        {
            var s = Open();
            s.TryAddOre(); s.TryAddFuel(1);
            s.Tick(0.01f, 1f, 1);
            s.Accepting = false;
            Assert.IsFalse(s.TryAddOre());
            Assert.IsFalse(s.TryAddFuel(1));
            Assert.AreEqual(1, s.Tick(6f, 1f, 1));
        }

        /// <summary>
        /// Overtime (owner's playtest, 2026-11-27): the hearth still takes ore and fuel but starts no new smelt; one
        /// already under way finishes and its ingot comes out.
        /// </summary>
        [Test]
        public void AcceptingButNotStarting_TakesLoadsAndFinishesOnlyTheSmeltUnderWay()
        {
            var s = Open();
            s.TryAddOre(); s.TryAddFuel(1);
            s.Tick(1f, 1f, 1); // one smelt under way
            Assert.AreEqual(1, s.Smelting);
            s.StartsSmelts = false;
            Assert.IsTrue(s.Accepting);
            Assert.IsTrue(s.TryAddOre());
            Assert.IsTrue(s.TryAddFuel(2));
            Assert.AreEqual(1, s.Ore);
            Assert.AreEqual(2, s.Fuel);
            Assert.AreEqual(0, s.IngotsToCome - s.Smelting, "queued ore is not coming out tonight");
            Assert.AreEqual(1, s.Tick(5f, 1f, 1), "the smelt under way finishes");
            Assert.AreEqual(0, s.Tick(20f, 1f, 1), "and no new one starts");
            Assert.AreEqual(1, s.Ore);
            Assert.AreEqual(2, s.Fuel);
            Assert.AreEqual(0, s.Smelting);
            Assert.AreEqual(0, s.IngotsToCome);
            // Caps and refusals as while Running.
            for (int i = 0; i < 7; i++) Assert.IsTrue(s.TryAddOre());
            Assert.IsFalse(s.TryAddOre());
            Assert.IsFalse(s.TryAddFuel(7));
            Assert.IsTrue(s.CanAddOre == false && s.CanAddFuel(6) && !s.CanAddFuel(7));
            // Banked Coals keeps what went in; the next night smelts it.
            s.EndNight(true);
            s.StartsSmelts = true;
            Assert.AreEqual(1, s.Tick(6f, 1f, 1));
        }

        [Test]
        public void NewCoreStartsSmelts() => Assert.IsTrue(new SmelterCore().StartsSmelts);

        [Test]
        public void EndNightLosesEverythingWithoutKeep()
        {
            var s = Open();
            for (int i = 0; i < 3; i++) s.TryAddOre();
            s.TryAddFuel(2);
            s.Tick(1f, 1f, 1); // one mid-smelt
            Assert.AreEqual(1, s.Smelting);
            s.EndNight(false);
            Assert.AreEqual(0, s.Ore);
            Assert.AreEqual(0, s.Fuel);
            Assert.AreEqual(0, s.Smelting);
            Assert.AreEqual(0, s.Tick(10f, 1f, 1));
        }

        [Test]
        public void EndNightKeepsEverythingWithKeep()
        {
            var s = Open();
            for (int i = 0; i < 3; i++) s.TryAddOre();
            s.TryAddFuel(2);
            s.Tick(1f, 1f, 1);
            s.EndNight(true);
            Assert.AreEqual(2, s.Ore);
            Assert.AreEqual(1, s.Fuel);
            Assert.AreEqual(1, s.Smelting);
            Assert.AreEqual(1, s.Tick(5f, 1f, 1)); // the remaining 5 s finish the in-progress smelt
        }

        [Test]
        public void FuelShortAndOreRoom()
        {
            var s = Open();
            s.TryAddOre(); s.TryAddOre(); s.TryAddOre(); s.TryAddFuel(1);
            Assert.AreEqual(2, s.FuelShort);
            Assert.AreEqual(SmelterCore.MaxOre - 3, s.OreRoom);
        }

        static LootDef MakeLoot(string name, params (Resource r, double a)[] yields)
        {
            var d = ScriptableObject.CreateInstance<LootDef>();
            d.name = name;
            d.yields = new ResourceAmount[yields.Length];
            for (int i = 0; i < yields.Length; i++) d.yields[i] = new ResourceAmount(yields[i].r, yields[i].a);
            return d;
        }

        [Test]
        public void ClassifyOreFuelAndOther()
        {
            var ore = MakeLoot("Loot_IronOre", (Resource.Metal, 1));
            var wood2 = MakeLoot("Loot_DeadBranch", (Resource.Wood, 2));
            var wood1 = MakeLoot("Loot_Cross", (Resource.Wood, 1));
            var mixed = MakeLoot("Loot_Mixed", (Resource.Metal, 1), (Resource.Wood, 1));
            var power = MakeLoot("Loot_Bone", (Resource.Power, 3));
            Assert.AreEqual(SmeltRole.Ore, SmelterIntake.Classify(ore, out _));
            Assert.AreEqual(SmeltRole.Fuel, SmelterIntake.Classify(wood2, out int c2));
            Assert.AreEqual(2, c2);
            Assert.AreEqual(SmeltRole.Fuel, SmelterIntake.Classify(wood1, out int c1));
            Assert.AreEqual(1, c1);
            Assert.AreEqual(SmeltRole.None, SmelterIntake.Classify(mixed, out _));
            Assert.AreEqual(SmeltRole.None, SmelterIntake.Classify(power, out _));
            foreach (var d in new[] { ore, wood2, wood1, mixed, power }) Object.DestroyImmediate(d);
        }
    }
}
