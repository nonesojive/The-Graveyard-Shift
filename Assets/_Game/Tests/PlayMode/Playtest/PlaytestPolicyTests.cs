using System.Collections.Generic;
using System.Linq;
using GraveyardShift.Gameplay;
using NUnit.Framework;
using UnityEngine;

namespace GraveyardShift.Tests.Playtest
{
    /// <summary>
    /// Every bot knob changes behaviour (Task 3): the target, carry and overtime policies against a fake bot, and the
    /// skill, waste, explore and game-minutes numbers. Shopping (PersonaShop) is tested in EditMode (PersonaShopTests).
    /// Plain [Test]s: they need no scene.
    /// </summary>
    public class PlaytestPolicyTests
    {
        sealed class FakeBot : IBotView
        {
            public Vector3 Position { get; set; }
            public System.Random Rng { get; set; } = new(7);
            public int CarryCount { get; set; }
            public int CarryUsed { get; set; }
            public int CarryCapacity { get; set; } = 3;
            public bool CarryFull => CarryUsed >= CarryCapacity && CarryCount > 0;
            public bool CarryHasBig { get; set; }
            public bool Fits(int slots) => CarryCount == 0 || CarryUsed + slots <= CarryCapacity;
            public float OvertimeSeconds { get; set; }
            public float PortalDetour { get; set; } = 5f;
            public double CarriedValue { get; set; } = 3;
            public int Landed;
            public int LandedInLast(float seconds) => Landed;
            public float RunningPace { get; set; }
            public Equip ToolFor(WorkKind kind) => Equip.Hands;
            public bool IsBlacklisted(object o) => false;
        }

        static BotTarget Loot(float x, double value, int slots = 1) =>
            new() { Kind = TargetKind.Loot, Point = new Vector3(x, 0f, 0f), Value = value, MinSlots = slots };

        // ── target ──

        [Test]
        public void Target_NearestTakesTheClosest_ValuableTakesTheBestPerSecond()
        {
            var bot = new FakeBot();
            var list = new List<BotTarget> { Loot(2f, 1), Loot(9f, 20) };
            Assert.AreEqual(2f, TargetPolicies.For("nearest").Choose(bot, list).Point.x, "nearest: the bone at 2 m");
            Assert.AreEqual(9f, TargetPolicies.For("valuable").Choose(bot, list).Point.x, "valuable: the 20-value piece at 9 m");
        }

        [Test]
        public void Target_MixedVariesWhereNearestNeverDoes()
        {
            var bot = new FakeBot { Rng = new System.Random(3) };
            var list = new List<BotTarget> { Loot(3f, 2), Loot(4f, 2.5), Loot(5f, 3) };
            var mixed = new HashSet<float>();
            var nearest = new HashSet<float>();
            for (int i = 0; i < 40; i++)
            {
                mixed.Add(TargetPolicies.For("mixed").Choose(bot, list).Point.x);
                nearest.Add(TargetPolicies.For("nearest").Choose(bot, list).Point.x);
            }
            Assert.AreEqual(1, nearest.Count);
            Assert.Greater(mixed.Count, 1, "mixed leans at random");
        }

        // ── carry ──

        [Test]
        public void Carry_PoliciesDifferOnAHalfStackAndOnNothingFitting()
        {
            var half = new FakeBot { CarryCount = 2, CarryUsed = 2, CarryCapacity = 4 };
            Assert.IsFalse(CarryPolicies.For("depositWhenFull").ShouldDeposit(half, true, out _));
            Assert.IsTrue(CarryPolicies.For("tripEarly").ShouldDeposit(half, true, out var why), "tripEarly hauls a half stack");
            StringAssert.Contains("half", why);
            Assert.IsFalse(CarryPolicies.For("greedy").ShouldDeposit(half, true, out _));

            // Nothing left whose smallest piece fits: depositWhenFull hauls, greedy keeps working (and leaves loot lying).
            var stuck = new FakeBot { CarryCount = 2, CarryUsed = 2, CarryCapacity = 3 };
            Assert.IsTrue(CarryPolicies.For("depositWhenFull").ShouldDeposit(stuck, false, out _));
            Assert.IsFalse(CarryPolicies.For("greedy").ShouldDeposit(stuck, false, out _));
            Assert.IsTrue(CarryPolicies.For("depositWhenFull").OnlyFittingTargets);
            Assert.IsFalse(CarryPolicies.For("greedy").OnlyFittingTargets);

            var full = new FakeBot { CarryCount = 3, CarryUsed = 3, CarryCapacity = 3 };
            foreach (var p in new[] { "depositWhenFull", "tripEarly", "greedy" })
                Assert.IsTrue(CarryPolicies.For(p).ShouldDeposit(full, false, out _), p + " hauls a full stack");
        }

        [Test]
        public void Carry_TripEarlyHaulsABigBody()
        {
            var body = new FakeBot { CarryCount = 1, CarryUsed = 1, CarryCapacity = 6, CarryHasBig = true };
            Assert.IsTrue(CarryPolicies.For("tripEarly").ShouldDeposit(body, true, out _));
            Assert.IsFalse(CarryPolicies.For("depositWhenFull").ShouldDeposit(body, true, out _));
        }

        // ── overtime ──

        [Test]
        public void Overtime_LeaveAtTimerSetsTheStackDownFirst_UnlessItIsWorthNothing()
        {
            var p = OvertimePolicies.For("leaveAtTimer");
            Assert.IsFalse(p.KeepsHauling(new FakeBot()));
            Assert.IsTrue(p.ShouldLeave(new FakeBot(), true, out _), "hands empty: go, even with loot lying");
            Assert.IsFalse(p.ShouldLeave(new FakeBot { CarryCount = 2, CarryUsed = 2, PortalDetour = 30f, CarriedValue = 4 }, true, out _),
                "a stack worth something goes on the base first, however far (overtime has no clock)");
            Assert.IsTrue(p.ShouldLeave(new FakeBot { CarryCount = 1, CarryUsed = 1, CarriedValue = 0.5 }, true, out var why), "a worthless stack: just go");
            StringAssert.Contains("not worth", why);
        }

        [Test]
        public void Overtime_HaulThenLeaveUsesTheSimsTrickleRule()
        {
            var p = OvertimePolicies.For("haulThenLeave");
            Assert.IsTrue(p.KeepsHauling(new FakeBot()));
            Assert.IsFalse(p.KeepsHauling(new FakeBot { OvertimeSeconds = 80f }), "stops fetching at the cap");
            Assert.IsFalse(p.ShouldLeave(new FakeBot { OvertimeSeconds = 80f, CarryCount = 2, CarryUsed = 2, CarriedValue = 5 }, true, out _), "at the cap: set the stack down first");
            Assert.IsTrue(p.ShouldLeave(new FakeBot { OvertimeSeconds = 125f, CarryCount = 2, CarryUsed = 2, CarriedValue = 5 }, true, out _), "wrap-up time over: go");
            Assert.IsFalse(p.ShouldLeave(new FakeBot { CarryCount = 1, CarryUsed = 1 }, false, out _), "own stack first");
            Assert.IsFalse(p.ShouldLeave(new FakeBot { OvertimeSeconds = 5f, Landed = 3, RunningPace = 0.2f }, true, out _), "loot lying, hauls landing");
            // 0.2 pieces a second while the timer ran: half that over 15 s is 1.5; 1 landed -> trickling -> go.
            Assert.IsTrue(p.ShouldLeave(new FakeBot { OvertimeSeconds = 20f, Landed = 1, RunningPace = 0.2f }, true, out var why));
            StringAssert.Contains("trickling", why);
            Assert.IsFalse(p.ShouldLeave(new FakeBot { OvertimeSeconds = 20f, Landed = 4, RunningPace = 0.2f }, true, out _), "still landing at pace");
            Assert.IsTrue(p.ShouldLeave(new FakeBot { OvertimeSeconds = 5f, Landed = 0 }, false, out _), "nothing for me, nothing landing");
            Assert.IsTrue(p.ShouldLeave(new FakeBot { OvertimeSeconds = 80f }, true, out _), "the cap, hands empty");
        }

        [Test]
        public void Overtime_StayToCapStaysUntilTheCap()
        {
            var p = OvertimePolicies.For("stayToCap");
            Assert.IsFalse(p.ShouldLeave(new FakeBot { OvertimeSeconds = 60f }, false, out _));
            Assert.IsTrue(p.ShouldLeave(new FakeBot { OvertimeSeconds = 76f, CarryCount = 3, CarryUsed = 3 }, true, out _), "goes down with a full stack at the cap");
        }

        // ── skill, waste, explore, game minutes ──

        [Test]
        public void Skill_ShapesAimTurnsSlipsMissesAndDelays()
        {
            Assert.Greater(BotSkill.JitterDegrees(0.2f), BotSkill.JitterDegrees(0.9f));
            Assert.Less(BotSkill.TurnSpeed(0.2f), BotSkill.TurnSpeed(0.9f));
            Assert.Greater(BotSkill.SlipRate(0.2f), BotSkill.SlipRate(0.9f));
            Assert.Greater(BotSkill.MissChance(0.2f), BotSkill.MissChance(0.9f));
            Assert.Greater(BotSkill.FumbleChance(0.2f), BotSkill.FumbleChance(0.9f));
            Assert.AreEqual(0f, BotSkill.SlipRate(1f));
            float Delay(float skill, float waste)
            {
                var rng = new System.Random(5);
                float sum = 0f;
                for (int i = 0; i < 200; i++) sum += BotSkill.DecisionDelay(skill, waste, rng);
                return sum;
            }
            Assert.Greater(Delay(0.25f, 0f), Delay(0.9f, 0f), "low skill hesitates longer");
            Assert.Greater(Delay(0.9f, 20f), Delay(0.9f, 0f), "waste dithers too");
        }

        [Test]
        public void Waste_PausesWorkAndExploreRateWanders()
        {
            Assert.AreEqual(0f, BotSkill.PauseRate(0f));
            Assert.Greater(BotSkill.PauseRate(22f), BotSkill.PauseRate(3f));
            Assert.AreEqual(0.0, BotSkill.ExploreChance(0f));
            Assert.Greater(BotSkill.ExploreChance(0.9f), BotSkill.ExploreChance(0.15f));
        }

        [Test]
        public void GameMinutesTarget_UpperBoundStopsTheRun()
        {
            Assert.AreEqual(25f, PlaytestProfile.ParseMinutesCap("15-25"));
            Assert.AreEqual(20f, PlaytestProfile.ParseMinutesCap("20"));
            Assert.AreEqual(0f, PlaytestProfile.ParseMinutesCap(null));
            var p = PlaytestProfile.Load("newcomer");
            Assert.AreEqual(25f, p.GameMinutesCap, "newcomer.json says 15-25");
        }

        [Test]
        public void EveryProfileNamesKnownPolicies()
        {
            var known = new Dictionary<string, string[]>
            {
                ["target"] = new[] { "nearest", "valuable", "mixed" },
                ["carry"] = new[] { "depositWhenFull", "tripEarly", "greedy" },
                ["overtime"] = new[] { "leaveAtTimer", "haulThenLeave", "stayToCap" },
                ["shop"] = new[] { "cheapest", "branchPriority", "helpersFirst", "handsFirst", "saveForBig", "random" },
            };
            foreach (var path in System.IO.Directory.GetFiles(PlaytestProfile.ProfileDir, "*.json"))
            {
                var p = PlaytestProfile.Load(System.IO.Path.GetFileNameWithoutExtension(path));
                CollectionAssert.Contains(known["target"], p.bot.targetPolicy, p.id);
                CollectionAssert.Contains(known["carry"], p.bot.carryPolicy, p.id);
                CollectionAssert.Contains(known["overtime"], p.bot.overtimePolicy, p.id);
                CollectionAssert.Contains(known["shop"], p.bot.shopPolicy, p.id);
                Assert.IsTrue(p.nights > 0 || p.untilWin, $"{p.id}: nights or untilWin");
                Assert.Greater(p.wallClockCapMinutes, 0f, p.id);
            }
        }
    }
}
