using GraveyardShift.Core.Coffins;
using GraveyardShift.Core.Economy;
using GraveyardShift.Data;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Coffins;
using GraveyardShift.Gameplay.Smelting;
using NUnit.Framework;
using UnityEngine;

namespace GraveyardShift.Tests
{
    public class CoffinCoreTests
    {
        static CoffinCore Open() => new CoffinCore { Accepting = true };

        [Test]
        public void Craft_Takes2Wood1Ingot_AndFinishesAfterCraftWork()
        {
            var c = Open();
            Assert.IsTrue(c.TryAddWood(2));
            Assert.IsTrue(c.TryAddIngot());
            Assert.IsTrue(c.CanWork(0));
            Assert.AreEqual(0, c.Work(0, 5f, 1f, 1));
            Assert.AreEqual(0.5f, c.SpotProgress(0), 1e-4f);
            Assert.AreEqual(0, c.Wood);
            Assert.AreEqual(0, c.Ingots);
            Assert.AreEqual(1, c.Work(0, 5f, 1f, 1));
            Assert.AreEqual(0, c.Wood);
            Assert.AreEqual(0, c.Ingots);
            Assert.AreEqual(0f, c.SpotProgress(0));
        }

        [Test]
        public void NoInputs_NoProgress()
        {
            var c = Open();
            c.TryAddWood(1);
            c.TryAddIngot();
            Assert.IsFalse(c.CanWork(0));
            Assert.AreEqual(0, c.Work(0, 20f, 1f, 1));
            Assert.AreEqual(0f, c.SpotProgress(0));
            Assert.AreEqual(1, c.Wood);
            Assert.AreEqual(1, c.Ingots);
        }

        [Test]
        public void Caps_RefuseExtras_AllOrNothing()
        {
            var c = Open();
            Assert.IsTrue(c.TryAddWood(7));
            Assert.IsFalse(c.TryAddWood(2));
            Assert.AreEqual(7, c.Wood);
            Assert.AreEqual(1, c.WoodRoom);
            for (int i = 0; i < CoffinCore.MaxIngots; i++) Assert.IsTrue(c.TryAddIngot());
            Assert.IsFalse(c.TryAddIngot());
            Assert.AreEqual(CoffinCore.MaxIngots, c.Ingots);
            Assert.AreEqual(0, c.IngotRoom);
        }

        [Test]
        public void InProgressCraft_KeepsGoing_WhenNotAccepting()
        {
            var c = Open();
            c.TryAddWood(2);
            c.TryAddIngot();
            c.Work(0, 1f, 1f, 1);
            c.Accepting = false;
            Assert.IsFalse(c.TryAddIngot());
            Assert.IsFalse(c.TryAddWood(1));
            Assert.AreEqual(0, c.WoodRoom);
            Assert.AreEqual(0, c.IngotRoom);
            Assert.IsTrue(c.CanWork(0));
            Assert.AreEqual(1, c.Work(0, 9f, 1f, 1));
        }

        [Test]
        public void TwoSpots_CraftAtOnce()
        {
            var c = Open();
            c.Spots = 2;
            c.TryAddWood(4);
            c.TryAddIngot();
            c.TryAddIngot();
            Assert.AreEqual(1, c.Work(0, 10f, 1f, 1));
            Assert.AreEqual(1, c.Work(1, 10f, 1f, 1));
            Assert.AreEqual(0, c.Wood);
            Assert.AreEqual(0, c.Ingots);
        }

        [Test]
        public void Spots_ClampTo1To4_AndSpotPastSpotsDoesNothing()
        {
            var c = Open();
            c.Spots = 9;
            Assert.AreEqual(CoffinCore.MaxSpots, c.Spots);
            c.Spots = 0;
            Assert.AreEqual(1, c.Spots);
            c.TryAddWood(2);
            c.TryAddIngot();
            Assert.IsFalse(c.CanWork(1));
            Assert.AreEqual(0, c.Work(1, 20f, 1f, 1));
            Assert.AreEqual(2, c.Wood);
            Assert.AreEqual(1, c.Ingots);
        }

        [Test]
        public void EndNight_LosesTable_UnlessKept()
        {
            var c = Open();
            c.TryAddWood(4);
            c.TryAddIngot();
            c.TryAddIngot();
            c.Work(0, 5f, 1f, 1); // 2 wood + 1 ingot in the craft, half done
            c.EndNight(false);
            Assert.AreEqual(0, c.Wood);
            Assert.AreEqual(0, c.Ingots);
            Assert.AreEqual(0f, c.SpotProgress(0));

            c.TryAddWood(4);
            c.TryAddIngot();
            c.TryAddIngot();
            c.Work(0, 5f, 1f, 1);
            c.EndNight(true);
            Assert.AreEqual(2, c.Wood);
            Assert.AreEqual(1, c.Ingots);
            Assert.AreEqual(0.5f, c.SpotProgress(0), 1e-4f);
        }

        [Test]
        public void PerCraft_ReturnsN()
        {
            var c = Open();
            c.TryAddWood(2);
            c.TryAddIngot();
            Assert.AreEqual(8, c.Work(0, 10f, 1f, 8));
        }

        [Test]
        public void SpeedScalesWork()
        {
            var c = Open();
            c.TryAddWood(2);
            c.TryAddIngot();
            Assert.AreEqual(1, c.Work(0, 5f, 2f, 1));
        }

        [Test]
        public void CaptureAndRestore_RoundTrip_AndClamp()
        {
            var c = Open();
            c.Restore(5, 3);
            Assert.AreEqual((5, 3), c.Capture());
            c.Restore(99, -4);
            Assert.AreEqual((CoffinCore.MaxWood, 0), c.Capture());
        }

        /// <summary>
        /// Task 3 (Lumber Stockpile keeps half-made crafts over the Day, so the save must too): each spot's progress
        /// round-trips, idle spots stay idle, values are clamped short of finished, and Restore clears it again.
        /// </summary>
        [Test]
        public void CaptureProgress_RoundTrip_IdleStaysIdle_AndClamps()
        {
            var c = Open();
            c.Spots = 2;
            c.TryAddWood(4);
            c.TryAddIngot();
            c.TryAddIngot();
            c.Work(0, 4f, 1f, 1); // spot 0 at 40%
            var saved = c.CaptureProgress();
            Assert.AreEqual(CoffinCore.MaxSpots, saved.Length, "one entry per possible spot");
            Assert.AreEqual(0.4f, saved[0], 1e-4f);
            Assert.Less(saved[1], 0f, "an idle spot saves as idle");

            var back = Open();
            back.Spots = 2;
            back.Restore(2, 1);
            back.RestoreProgress(saved);
            Assert.AreEqual(0.4f, back.SpotProgress(0), 1e-4f, "the half-made craft is back");
            Assert.AreEqual(0f, back.SpotProgress(1));
            Assert.AreEqual(2, back.Wood, "restoring progress takes no inputs");
            Assert.AreEqual(1, back.Ingots);
            Assert.AreEqual(1, back.Work(0, 6f, 1f, 1), "it finishes from where it was");
            Assert.AreEqual(2, back.Wood, "and the finished craft took nothing more");

            var odd = Open();
            odd.RestoreProgress(new[] { 5f, -3f });
            Assert.Less(odd.SpotProgress(0), 1f, "clamped short of finished");
            Assert.Greater(odd.SpotProgress(0), 0.99f);
            Assert.IsTrue(odd.CanWork(0), "a restored craft is workable without inputs");
            Assert.AreEqual(0f, odd.SpotProgress(1));
            odd.RestoreProgress(null); // an old save: nothing to restore
            Assert.Greater(odd.SpotProgress(0), 0.99f, "null leaves the spots as they are");
            odd.Restore(0, 0);
            Assert.AreEqual(0f, odd.SpotProgress(0), "Restore still clears every spot");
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
        public void Intake_CrateIsNone_IngotIsIngot_BranchIsWood2()
        {
            var cfg = ScriptableObject.CreateInstance<GameConfig>();
            cfg.smelterIngot = MakeLoot("Loot_IronIngot", (Resource.Metal, 3));
            cfg.coffinCrate = MakeLoot("Loot_CoffinCrate");
            var branch = MakeLoot("Loot_DeadBranch", (Resource.Wood, 2));
            var mixed = MakeLoot("Loot_Mixed", (Resource.Metal, 1), (Resource.Wood, 1));
            var bone = MakeLoot("Loot_Bone", (Resource.Power, 3));

            Assert.AreEqual(BenchRole.None, CoffinIntake.Classify(cfg.coffinCrate, cfg, out int n0));
            Assert.AreEqual(0, n0);
            Assert.AreEqual(BenchRole.Ingot, CoffinIntake.Classify(cfg.smelterIngot, cfg, out _));
            Assert.AreEqual(BenchRole.Wood, CoffinIntake.Classify(branch, cfg, out int n2));
            Assert.AreEqual(2, n2);
            Assert.AreEqual(BenchRole.None, CoffinIntake.Classify(mixed, cfg, out _));
            Assert.AreEqual(BenchRole.None, CoffinIntake.Classify(bone, cfg, out _));
            Assert.AreEqual(BenchRole.None, CoffinIntake.Classify(null, cfg, out _));
        }

        [Test]
        public void SmelterIntake_CrateIsNotFuel()
        {
            var crate = MakeLoot("Loot_CoffinCrate");
            Assert.AreEqual(SmeltRole.None, SmelterIntake.Classify(crate, out int charges));
            Assert.AreEqual(0, charges);
        }

        [Test]
        public void Craft_WorksWithAnyTool_AtHandSpeed()
        {
            foreach (Equip e in new[] { Equip.Hands, Equip.Digger, Equip.Axe, Equip.Pick })
                Assert.IsTrue(ToolRules.CanWork(e, WorkKind.Craft), e.ToString());
            Assert.AreEqual(Equip.Hands, ToolRules.ToolFor(WorkKind.Craft));
        }
    }
}
