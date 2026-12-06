using GraveyardShift.Core.Orders;
using GraveyardShift.Core.Stations;
using NUnit.Framework;

namespace GraveyardShift.Tests
{
    /// <summary>The stations' rules (plain C#): the kiln, smelter, sawmill, nail press and bench on one core.</summary>
    public class StationCoreTests
    {
        static StationCore Open(StationRecipe r) => new StationCore(r) { Accepting = true };
        static int Ore(StationCore c) => c.InputFor(MaterialKind.Ore);
        static int Fuel(StationCore c) => c.InputFor(MaterialKind.Charcoal);

        // ---- Smelter (ported from SmelterTests; 1 charcoal = 2 fuel units) ----

        [Test]
        public void Smelter_OneFuelUnitSmeltsOneOre()
        {
            var s = Open(StationRecipes.Smelter);
            s.TryAdd(MaterialKind.Ore, 2);
            s.TryAdd(MaterialKind.Charcoal, 0.5); // half a charcoal: 1 fuel unit
            int total = s.Tick(6f, 1f) + s.Tick(6f, 1f);
            Assert.AreEqual(1, total);
            Assert.AreEqual(1, s.Units(Ore(s)));
            Assert.AreEqual(0, s.Units(Fuel(s)));
            Assert.AreEqual(0, s.Tick(6f, 1f));
            Assert.AreEqual(0, s.Busy);
        }

        [Test]
        public void Smelter_OneCharcoalIsTwoSmelts()
        {
            var c = new StationCore(StationRecipes.Smelter) { Accepting = true };
            Assert.IsTrue(c.TryAdd(MaterialKind.Ore, 2)); Assert.IsTrue(c.TryAdd(MaterialKind.Charcoal, 1));
            Assert.AreEqual(2, c.Units(c.InputFor(MaterialKind.Charcoal)));
            int made = 0; for (int i = 0; i < 20; i++) made += c.Tick(1f, 1f);
            Assert.AreEqual(2, made);
        }

        [Test]
        public void Smelter_TakesNoWood() => Assert.AreEqual(-1, new StationCore(StationRecipes.Smelter).InputFor(MaterialKind.Wood));

        [Test]
        public void Smelter_WaitsWithoutFuel_AndWithoutOre()
        {
            var s = Open(StationRecipes.Smelter);
            s.TryAdd(MaterialKind.Ore, 1);
            Assert.AreEqual(0, s.Tick(6f, 1f));
            Assert.AreEqual(0, s.Tick(6f, 1f));
            Assert.AreEqual(1, s.Units(Ore(s)));
            Assert.AreEqual(0, s.Busy);

            var f = Open(StationRecipes.Smelter);
            f.TryAdd(MaterialKind.Charcoal, 1);
            Assert.AreEqual(0, f.Tick(6f, 1f));
            Assert.AreEqual(2, f.Units(Fuel(f)));
            Assert.AreEqual(0, f.Busy);
        }

        [Test]
        public void Smelter_TwoSlotsSmeltInParallel()
        {
            var s = Open(StationRecipes.Smelter);
            s.Slots = 2;
            s.TryAdd(MaterialKind.Ore, 2);
            s.TryAdd(MaterialKind.Charcoal, 1);
            Assert.AreEqual(0, s.Tick(0.01f, 1f));
            Assert.AreEqual(2, s.Busy);
            Assert.AreEqual(2, s.Tick(6f, 1f));
        }

        [Test]
        public void Timed_SpeedScales()
        {
            var s = Open(StationRecipes.Smelter);
            s.TryAdd(MaterialKind.Ore, 1);
            s.TryAdd(MaterialKind.Charcoal, 1);
            Assert.AreEqual(0, s.Tick(0.01f, 1.35f));
            Assert.AreEqual(1, s.Tick(6f / 1.35f, 1.35f));
        }

        [Test]
        public void Smelter_CapsRefuseExtra_WholeOrNothing()
        {
            var s = Open(StationRecipes.Smelter);
            for (int i = 0; i < 8; i++) Assert.IsTrue(s.TryAdd(MaterialKind.Ore, 1));
            Assert.IsFalse(s.TryAdd(MaterialKind.Ore, 1));
            Assert.AreEqual(8, s.Units(Ore(s)));
            Assert.AreEqual(0, s.Room(Ore(s)));

            Assert.IsTrue(s.TryAdd(MaterialKind.Charcoal, 3)); // 6 fuel units
            Assert.IsFalse(s.TryAdd(MaterialKind.Charcoal, 2)); // 4 units into 2 room: refused whole
            Assert.AreEqual(6, s.Units(Fuel(s)));
            Assert.IsFalse(s.TryAdd(MaterialKind.Charcoal, 0));
            Assert.IsFalse(s.TryAdd(MaterialKind.Charcoal, -1));
            Assert.IsTrue(s.TryAdd(MaterialKind.Charcoal, 1));
            Assert.AreEqual(8, s.Units(Fuel(s)));
        }

        [Test]
        public void NotAccepting_TakesNothingButTimedJobsGoOn()
        {
            var s = Open(StationRecipes.Smelter);
            s.TryAdd(MaterialKind.Ore, 1);
            s.TryAdd(MaterialKind.Charcoal, 1);
            s.Tick(0.01f, 1f);
            s.Accepting = false;
            Assert.IsFalse(s.TryAdd(MaterialKind.Ore, 1));
            Assert.IsFalse(s.TryAdd(MaterialKind.Charcoal, 1));
            Assert.AreEqual(0, s.Room(Ore(s)));
            Assert.AreEqual(1, s.Tick(6f, 1f));
        }

        [Test]
        public void Timed_StartsNothingWhenStartsJobsIsFalse_ButFinishesTheJobUnderWay()
        {
            var s = Open(StationRecipes.Smelter);
            s.TryAdd(MaterialKind.Ore, 1);
            s.TryAdd(MaterialKind.Charcoal, 1);
            s.Tick(1f, 1f); // one smelt under way
            Assert.AreEqual(1, s.Busy);
            s.StartsJobs = false;
            Assert.IsTrue(s.Accepting);
            Assert.IsTrue(s.TryAdd(MaterialKind.Ore, 1));
            Assert.IsTrue(s.TryAdd(MaterialKind.Charcoal, 1));
            Assert.AreEqual(1, s.Units(Ore(s)));
            Assert.AreEqual(3, s.Units(Fuel(s)));
            Assert.AreEqual(1, s.JobsToCome, "queued stock is not coming out tonight");
            Assert.AreEqual(1, s.Tick(5f, 1f), "the smelt under way finishes");
            Assert.AreEqual(0, s.Tick(20f, 1f), "and no new one starts");
            Assert.AreEqual(1, s.Units(Ore(s)));
            Assert.AreEqual(3, s.Units(Fuel(s)));
            Assert.AreEqual(0, s.Busy);
            Assert.AreEqual(0, s.JobsToCome);
            // Keep node: the stock waits for the next night.
            s.EndNight(true);
            s.StartsJobs = true;
            Assert.AreEqual(1, s.JobsToCome);
            Assert.AreEqual(1, s.Tick(6f, 1f));
        }

        [Test]
        public void NewCore_StartsJobs() => Assert.IsTrue(new StationCore(StationRecipes.Kiln).StartsJobs);

        [Test]
        public void Smelter_JobsToCome_CountsJobsUnderWayAndStock()
        {
            var s = Open(StationRecipes.Smelter);
            s.TryAdd(MaterialKind.Ore, 3);
            s.TryAdd(MaterialKind.Charcoal, 1); // 2 fuel units: 2 jobs worth of fuel, 3 of ore
            Assert.AreEqual(2, s.JobsToCome);
            s.Tick(1f, 1f);
            Assert.AreEqual(2, s.JobsToCome, "one under way, one more in stock");
        }

        // ---- Kiln ----

        [Test]
        public void Kiln_OneWoodUnitMakesOneCharcoalIn5Seconds()
        {
            var k = Open(StationRecipes.Kiln);
            Assert.IsTrue(k.TryAdd(MaterialKind.Wood, 2)); // a Dead Branch
            Assert.AreEqual(0, k.Tick(4.9f, 1f));
            Assert.AreEqual(1, k.Tick(0.2f, 1f));
            Assert.AreEqual(1, k.Units(0));
            Assert.AreEqual(1, k.Tick(5f, 1f));
            Assert.AreEqual(0, k.Units(0));
        }

        // ---- Bench and the worked stations (ported from CoffinCoreTests) ----

        static void Stock(StationCore b, int planks, int nails)
        {
            if (planks > 0) Assert.IsTrue(b.TryAdd(MaterialKind.Planks, planks));
            if (nails > 0) Assert.IsTrue(b.TryAdd(MaterialKind.Nails, nails));
        }

        [Test]
        public void Bench_Takes4Planks4Nails_AndFinishesAfterJobSeconds()
        {
            var c = Open(StationRecipes.Bench);
            Stock(c, 4, 4);
            Assert.IsTrue(c.CanWork(0));
            Assert.AreEqual(0, c.Work(0, 5f, 1f));
            Assert.AreEqual(0.5f, c.SlotProgress(0), 1e-4f);
            Assert.AreEqual(0, c.Units(c.InputFor(MaterialKind.Planks)));
            Assert.AreEqual(0, c.Units(c.InputFor(MaterialKind.Nails)));
            Assert.AreEqual(1, c.Work(0, 5f, 1f));
            Assert.AreEqual(0f, c.SlotProgress(0));
        }

        [Test]
        public void Bench_KeepsLeftoverUnits()
        {
            var c = new StationCore(StationRecipes.Bench) { Accepting = true };
            c.TryAdd(MaterialKind.Planks, 3); c.TryAdd(MaterialKind.Planks, 3); c.TryAdd(MaterialKind.Nails, 4);
            Assert.AreEqual(1, c.Work(0, 10f, 1f));
            Assert.AreEqual(2, c.Units(c.InputFor(MaterialKind.Planks)));
        }

        [Test]
        public void Bench_NoInputs_NoProgress()
        {
            var c = Open(StationRecipes.Bench);
            Stock(c, 3, 4); // one plank short
            Assert.IsFalse(c.CanWork(0));
            Assert.AreEqual(0, c.Work(0, 20f, 1f));
            Assert.AreEqual(0f, c.SlotProgress(0));
            Assert.AreEqual(3, c.Units(c.InputFor(MaterialKind.Planks)));
            Assert.AreEqual(4, c.Units(c.InputFor(MaterialKind.Nails)));
        }

        [Test]
        public void Bench_TakesNoWoodOrIngot()
        {
            var c = Open(StationRecipes.Bench);
            Assert.AreEqual(-1, c.InputFor(MaterialKind.Wood));
            Assert.AreEqual(-1, c.InputFor(MaterialKind.Ingot));
            Assert.IsFalse(c.TryAdd(MaterialKind.Wood, 2));
        }

        [Test]
        public void Bench_CapsRefuseExtras_AllOrNothing()
        {
            var c = Open(StationRecipes.Bench);
            int planks = c.InputFor(MaterialKind.Planks);
            Assert.IsTrue(c.TryAdd(MaterialKind.Planks, 10));
            Assert.IsFalse(c.TryAdd(MaterialKind.Planks, 3));
            Assert.AreEqual(10, c.Units(planks));
            Assert.AreEqual(2, c.Room(planks));
            Assert.IsTrue(c.TryAdd(MaterialKind.Planks, 2));
            Assert.IsFalse(c.TryAdd(MaterialKind.Planks, 1));
            Assert.AreEqual(0, c.Room(planks));
        }

        [Test]
        public void TryAdd_RefusesWholeItemThatDoesNotFit()
        {
            var c = Open(StationRecipes.Sawmill);
            Assert.IsTrue(c.TryAdd(MaterialKind.Wood, 7));
            Assert.IsFalse(c.TryAdd(MaterialKind.Wood, 2)); // a 2-unit branch into 1 room
            Assert.AreEqual(7, c.Units(0));
            Assert.IsTrue(c.TryAdd(MaterialKind.Wood, 1));
            Assert.AreEqual(8, c.Units(0));
        }

        [Test]
        public void TryAdd_RoundsUnitsDown_AndRefusesWhatRoundsToNothing()
        {
            var c = Open(StationRecipes.Kiln);
            Assert.IsFalse(c.TryAdd(MaterialKind.Wood, 0.5));
            Assert.IsTrue(c.TryAdd(MaterialKind.Wood, 1.9));
            Assert.AreEqual(1, c.Units(0));
        }

        [Test]
        public void Room_IsZeroWhileNotAccepting()
        {
            var c = new StationCore(StationRecipes.Sawmill);
            Assert.AreEqual(0, c.Room(0));
            c.Accepting = true;
            Assert.AreEqual(8, c.Room(0));
        }

        [Test]
        public void Worked_JobInProgress_KeepsGoing_WhenNotAccepting()
        {
            var c = Open(StationRecipes.Bench);
            Stock(c, 4, 4);
            c.Work(0, 1f, 1f);
            c.Accepting = false;
            Assert.IsFalse(c.TryAdd(MaterialKind.Nails, 1));
            Assert.AreEqual(0, c.Room(0));
            Assert.IsTrue(c.CanWork(0));
            Assert.AreEqual(1, c.Work(0, 9f, 1f));
        }

        [Test]
        public void Worked_Work_IgnoresStartsJobs()
        {
            var c = Open(StationRecipes.Sawmill);
            c.StartsJobs = false;
            c.TryAdd(MaterialKind.Wood, 2);
            Assert.AreEqual(1, c.JobsToCome, "worked stock is worked in overtime too");
            Assert.AreEqual(1, c.Work(0, 6f, 1f));
        }

        [Test]
        public void Worked_AdvancesOnlyWhenWorked()
        {
            var c = Open(StationRecipes.Sawmill);
            c.TryAdd(MaterialKind.Wood, 4);
            Assert.AreEqual(0, c.Tick(100f, 1f));
            Assert.AreEqual(0, c.Busy);
            Assert.AreEqual(4, c.Units(0));
            Assert.AreEqual(0, c.Work(0, 3f, 1f));
            Assert.AreEqual(0.5f, c.SlotProgress(0), 1e-4f);
            Assert.AreEqual(0, c.Tick(100f, 1f));
            Assert.AreEqual(0.5f, c.SlotProgress(0), 1e-4f);
            Assert.AreEqual(1, c.Work(0, 3f, 1f));
        }

        [Test]
        public void Timed_CanWorkIsFalse()
        {
            var c = Open(StationRecipes.Kiln);
            c.TryAdd(MaterialKind.Wood, 1);
            Assert.IsFalse(c.CanWork(0));
            Assert.AreEqual(0, c.Work(0, 10f, 1f));
        }

        [Test]
        public void NailPress_OneIngotOneJob_Sawmill_TwoWoodOneJob()
        {
            var n = Open(StationRecipes.NailPress);
            n.TryAdd(MaterialKind.Ingot, 1);
            Assert.AreEqual(1, n.Work(0, 6f, 1f));
            Assert.AreEqual(0, n.Units(0));

            var s = Open(StationRecipes.Sawmill);
            s.TryAdd(MaterialKind.Wood, 1);
            Assert.IsFalse(s.CanWork(0));
            s.TryAdd(MaterialKind.Wood, 1);
            Assert.IsTrue(s.CanWork(0));
            Assert.AreEqual(1, s.Work(0, 6f, 1f));
        }

        [Test]
        public void Bench_TwoSlots_CraftAtOnce()
        {
            var c = Open(StationRecipes.Bench);
            c.Slots = 2;
            Stock(c, 8, 8);
            Assert.AreEqual(1, c.Work(0, 10f, 1f));
            Assert.AreEqual(1, c.Work(1, 10f, 1f));
            Assert.AreEqual(0, c.Units(0));
            Assert.AreEqual(0, c.Units(1));
        }

        [Test]
        public void Slots_ClampTo1ToMax_AndSlotPastSlotsDoesNothing()
        {
            var c = Open(StationRecipes.Bench);
            c.Slots = 9;
            Assert.AreEqual(StationRecipes.Bench.maxSlots, c.Slots);
            c.Slots = 0;
            Assert.AreEqual(1, c.Slots);
            Stock(c, 4, 4);
            Assert.IsFalse(c.CanWork(1));
            Assert.AreEqual(0, c.Work(1, 20f, 1f));
            Assert.AreEqual(4, c.Units(0));
            Assert.AreEqual(0f, c.SlotProgress(7));
        }

        [Test]
        public void Worked_SpeedScalesWork()
        {
            var c = Open(StationRecipes.Bench);
            Stock(c, 4, 4);
            Assert.AreEqual(1, c.Work(0, 5f, 2f));
        }

        // ---- Night end, save ----

        [Test]
        public void EndNight_WithoutKeep_LosesStockAndJobs_WithKeep_KeepsBoth()
        {
            var c = Open(StationRecipes.Bench);
            Stock(c, 8, 8);
            c.Work(0, 5f, 1f); // 4+4 in the job, half done; 4+4 on the table
            c.EndNight(false);
            Assert.AreEqual(0, c.Units(0));
            Assert.AreEqual(0, c.Units(1));
            Assert.AreEqual(0f, c.SlotProgress(0));
            Assert.AreEqual(0, c.Busy);

            Stock(c, 8, 8);
            c.Work(0, 5f, 1f);
            c.EndNight(true);
            Assert.AreEqual(4, c.Units(0));
            Assert.AreEqual(4, c.Units(1));
            Assert.AreEqual(0.5f, c.SlotProgress(0), 1e-4f);
            Assert.AreEqual(1, c.Busy);
        }

        [Test]
        public void CaptureRestore_RoundTripsUnitsAndProgress()
        {
            var c = Open(StationRecipes.Bench);
            c.Slots = 2;
            Stock(c, 8, 8);
            c.Work(0, 4f, 1f); // slot 0 at 40%
            var (units, progress) = c.Capture();
            Assert.AreEqual(2, units.Length, "one entry per input");
            Assert.AreEqual(StationRecipes.Bench.maxSlots, progress.Length, "one entry per possible slot");
            Assert.AreEqual(0.4f, progress[0], 1e-4f);
            Assert.Less(progress[1], 0f, "an idle slot saves as idle");

            var back = Open(StationRecipes.Bench);
            back.Slots = 2;
            back.Restore(units, progress);
            Assert.AreEqual(4, back.Units(0));
            Assert.AreEqual(4, back.Units(1));
            Assert.AreEqual(0.4f, back.SlotProgress(0), 1e-4f, "the half-made job is back");
            Assert.AreEqual(0f, back.SlotProgress(1));
            Assert.AreEqual(1, back.Work(0, 6f, 1f), "it finishes from where it was");
            Assert.AreEqual(4, back.Units(0), "and took nothing more");
        }

        [Test]
        public void Restore_ClampsAndHandlesOddInput()
        {
            var c = Open(StationRecipes.Bench);
            c.Restore(new[] { 99, -4 }, new[] { 5f, -3f, float.NaN });
            Assert.AreEqual(12, c.Units(0));
            Assert.AreEqual(0, c.Units(1));
            Assert.Greater(c.SlotProgress(0), 0.99f);
            Assert.Less(c.SlotProgress(0), 1f);
            Assert.IsTrue(c.CanWork(0), "a restored job is workable without inputs");
            Assert.AreEqual(1, c.Busy);
            c.Restore(null, null);
            Assert.AreEqual(0, c.Units(0));
            Assert.AreEqual(0, c.Busy);
        }

        // ---- Recipes ----

        [Test]
        public void Recipes_AreAsSpecified()
        {
            Assert.AreEqual(5, StationRecipes.All.Length);
            foreach (var r in StationRecipes.All) Assert.AreEqual(4, r.maxSlots, r.id);
            Assert.AreEqual(StationMode.Timed, StationRecipes.Kiln.mode);
            Assert.AreEqual(StationMode.Timed, StationRecipes.Smelter.mode);
            Assert.AreEqual(StationMode.Worked, StationRecipes.Sawmill.mode);
            Assert.AreEqual(StationMode.Worked, StationRecipes.NailPress.mode);
            Assert.AreEqual(StationMode.Worked, StationRecipes.Bench.mode);
            Assert.AreEqual(5f, StationRecipes.Kiln.jobSeconds);
            Assert.AreEqual(6f, StationRecipes.Smelter.jobSeconds);
            Assert.AreEqual(6f, StationRecipes.Sawmill.jobSeconds);
            Assert.AreEqual(6f, StationRecipes.NailPress.jobSeconds);
            Assert.AreEqual(10f, StationRecipes.Bench.jobSeconds);
            Assert.AreEqual(MaterialKind.Charcoal, StationRecipes.Kiln.output);
            Assert.AreEqual(MaterialKind.Ingot, StationRecipes.Smelter.output);
            Assert.AreEqual(MaterialKind.Planks, StationRecipes.Sawmill.output);
            Assert.AreEqual(MaterialKind.Nails, StationRecipes.NailPress.output);
            Assert.AreEqual(MaterialKind.Coffin, StationRecipes.Bench.output);
        }
    }
}
