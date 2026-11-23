using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Stamina;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Progression;
using NUnit.Framework;
using UnityEditor;

namespace GraveyardShift.Tests
{
    public class StaminaTests
    {
        const float Dt = 1f / 60f;
        static StaminaCore Make(float max = 100f, float cost = 1f, float regen = 25f)
        {
            var s = new StaminaCore();
            s.SetLimits(max, cost, regen);
            s.Refill();
            return s;
        }

        [Test]
        public void SprintFromFull_LastsFiveSeconds()
        {
            var s = Make();
            float t = 0f;
            while (s.CanSprint && t < 20f) { s.SpendSprint(Dt); s.Tick(Dt); t += Dt; }
            Assert.AreEqual(5f, t, 2f * Dt);
        }

        [Test]
        public void BlowCostsFour_TimesCost()
        {
            var s = Make();
            s.SpendBlow();
            Assert.AreEqual(96f, s.Current, 1e-4f);
            s.SetLimits(100f, 0.5f, 25f);
            s.SpendBlow();
            Assert.AreEqual(94f, s.Current, 1e-4f);
        }

        [Test]
        public void NoRegenUntilRestDelay()
        {
            var s = Make();
            s.SpendBlow();
            s.Tick(StaminaCore.RestDelay * 0.99f);
            Assert.AreEqual(96f, s.Current, 1e-4f);
        }

        [Test]
        public void RegenAt25PerSecondAfterRest()
        {
            var s = Make();
            for (int i = 0; i < 10; i++) s.SpendBlow(); // 60 left
            s.Tick(StaminaCore.RestDelay);
            Assert.AreEqual(60f, s.Current, 1e-3f);
            s.Tick(1f);
            Assert.AreEqual(85f, s.Current, 1e-3f);
            s.Tick(5f);
            Assert.AreEqual(100f, s.Current, 1e-3f);
        }

        [Test]
        public void AtZero_IsExhausted_NoSprint_StrokeFactor06()
        {
            var s = Make();
            Assert.AreEqual(1f, s.StrokeFactor);
            for (int i = 0; i < 25; i++) s.SpendBlow();
            Assert.AreEqual(0f, s.Current);
            Assert.IsTrue(s.Exhausted);
            Assert.IsFalse(s.CanSprint);
            Assert.AreEqual(0.6f, s.StrokeFactor, 1e-6f);
        }

        [Test]
        public void Exhausted_ClearsAtThirtyPercent()
        {
            var s = Make();
            for (int i = 0; i < 25; i++) s.SpendBlow();
            s.Tick(1f); // exhausted: regen with no rest delay (controller ruling, Task 2 fix), +25 -> 25 < 30
            Assert.AreEqual(25f, s.Current, 1e-3f);
            Assert.IsTrue(s.Exhausted);
            Assert.IsFalse(s.CanSprint);
            s.Tick(0.25f); // 31.25
            Assert.IsFalse(s.Exhausted);
            Assert.IsTrue(s.CanSprint);
            Assert.AreEqual(1f, s.StrokeFactor);
        }

        /// <summary>
        /// Controller ruling (Task 2 fix): while exhausted, blows and sprinting cost nothing and the refill runs with no
        /// rest delay, so nonstop swinging (at 60%) still climbs back to 30% at the regen rate.
        /// </summary>
        [Test]
        public void Exhausted_BlowsAreFree_AndRegenRunsWhileSwinging()
        {
            var s = Make();
            for (int i = 0; i < 25; i++) s.SpendBlow();
            Assert.IsTrue(s.Exhausted);
            // A blow every 0.5 s (shorter than the rest delay) and a sprint every tick: still refills at 25/s.
            float t = 0f, sinceBlow = 0f;
            while (s.Exhausted && t < 10f)
            {
                sinceBlow += Dt;
                if (sinceBlow >= 0.5f) { s.SpendBlow(); sinceBlow = 0f; }
                s.SpendSprint(Dt);
                s.Tick(Dt);
                t += Dt;
            }
            Assert.IsFalse(s.Exhausted, "recovered while swinging");
            Assert.AreEqual(StaminaCore.ExhaustedRecover * s.Max / 25f, t, 2f * Dt, "30 at 25/s: 1.2 s, nothing spent, no rest delay");
            float before = s.Current;
            s.SpendBlow();
            Assert.AreEqual(before - 4f, s.Current, 1e-4f, "once recovered, a blow costs again");
        }

        /// <summary>Once back past 30%, the normal rules resume: a spend restarts the rest delay before any refill.</summary>
        [Test]
        public void AfterRecovery_NormalRestDelayApplies()
        {
            var s = Make();
            for (int i = 0; i < 25; i++) s.SpendBlow();
            while (s.Exhausted) s.Tick(Dt);
            float recovered = s.Current;
            s.SpendBlow();
            Assert.AreEqual(recovered - 4f, s.Current, 1e-4f, "a blow costs 4 again");
            s.Tick(StaminaCore.RestDelay * 0.99f);
            Assert.AreEqual(recovered - 4f, s.Current, 1e-4f, "no refill inside the rest delay");
            s.Tick(0.02f + StaminaCore.RestDelay * 0.01f);
            Assert.Greater(s.Current, recovered - 4f, "and the refill resumes after it");
            Assert.IsFalse(s.Exhausted);
        }

        [Test]
        public void SetLimits_RaisesMaxKeepsCurrent()
        {
            var s = Make();
            for (int i = 0; i < 5; i++) s.SpendBlow(); // 80
            s.SetLimits(150f, 1f, 25f);
            Assert.AreEqual(150f, s.Max);
            Assert.AreEqual(80f, s.Current, 1e-4f);
            s.SetLimits(50f, 1f, 25f);
            Assert.AreEqual(50f, s.Current);
        }

        [Test]
        public void Refill_ClearsExhaustion()
        {
            var s = Make();
            for (int i = 0; i < 25; i++) s.SpendBlow();
            Assert.IsTrue(s.Exhausted);
            s.Refill();
            Assert.IsFalse(s.Exhausted);
            Assert.AreEqual(s.Max, s.Current);
            Assert.IsTrue(s.CanSprint);
        }

        // ───────────── The progression sim (Task 3) ─────────────

        static GameConfig Config()
        {
            var c = AssetDatabase.LoadAssetAtPath<GameConfig>("Assets/_Game/Data/GameConfig.asset");
            Assert.IsNotNull(c, "GameConfig missing: run Graveyard Shift/Create Default Content");
            return c;
        }

        static UpgradeDef Node(GameConfig config, string name)
        {
            foreach (var u in config.upgrades) if (u != null && u.name == name) return u;
            Assert.Fail($"{name} is not in the config's upgrade list");
            return null;
        }

        /// <summary>One night where every grave is next to the last and the portal (no walk, no haul trip: no rest).</summary>
        static ProgressionSim.NightResult AdjacentNight(GameConfig config, float nightSeconds, params string[] owned)
        {
            var s = ProgressionSim.Settings.Default;
            s.seed = 1; s.nights = 1;
            s.walkBetweenGraves = 0f; s.firstGraveDistance = 0f; s.distancePerPlot = 0f;
            var sim = new ProgressionSim(config, s);
            foreach (var n in owned) sim.Upgrades.SetLevel(Node(config, n), 1);
            if (nightSeconds > 0f) sim.Stats.SetBase(StatId.NightLength, nightSeconds);
            sim.Run();
            return sim.Results[0];
        }

        [Test]
        public void Sim_PlayerTiresOnLongDigs()
        {
            var config = Config();
            var r = AdjacentNight(config, 0f);
            Assert.GreaterOrEqual(r.GravesDug, 5, "five graves back to back");
            Assert.Greater(r.ExhaustedSeconds, 0f, "nonstop bare-handed digging runs the player out of stamina");
        }

        /// <summary>Second Wind I-III (+75 max) never digs less on the same seed, and digs more on some night length.</summary>
        [Test]
        public void Sim_SecondWindDigsMore()
        {
            var config = Config();
            int more = 0;
            for (float night = 40f; night <= 100f; night += 1f)
            {
                var plain = AdjacentNight(config, night);
                var wind = AdjacentNight(config, night, "Upgrade_SecondWind", "Upgrade_SecondWind_2", "Upgrade_SecondWind_3");
                Assert.GreaterOrEqual(wind.GravesDug, plain.GravesDug, $"{night} s night: Second Wind dug fewer");
                Assert.LessOrEqual(wind.ExhaustedSeconds, plain.ExhaustedSeconds + 1e-3f, $"{night} s night: Second Wind tired more");
                if (wind.GravesDug > plain.GravesDug) more++;
            }
            Assert.Greater(more, 0, "+75 max stamina digs more graves on some night");
        }

        /// <summary>Review focus 5: the browser demo (depth 2) sells Second Wind I (off Slow Dawn I) and no Steady Breath.</summary>
        [Ignore("demo slice re-decided after the tree revamp (owner, 2026-11-23: forget the demo for now)")]
        [Test]
        public void Demo_SellsSecondWindI_NotSteadyBreath()
        {
            var config = Config();
            var svc = new UpgradeService(new StatSheet(), new Wallet(), EditionCap.For(EditionKind.Demo, config));
            Assert.IsTrue(svc.InEdition(Node(config, "Upgrade_SecondWind")), "Second Wind I is in the demo");
            Assert.IsFalse(svc.InEdition(Node(config, "Upgrade_SecondWind_2")), "Second Wind II is full game");
            Assert.IsFalse(svc.InEdition(Node(config, "Upgrade_SteadyBreath")), "Steady Breath I is full game");
            var sw = Node(config, "Upgrade_SecondWind");
            Assert.AreEqual(Node(config, "Upgrade_LongerNight"), sw.prerequisites[0].upgrade, "Second Wind I hangs off Slow Dawn I");
            Assert.AreEqual(sw, Node(config, "Upgrade_SteadyBreath").prerequisites[0].upgrade, "Steady Breath I hangs off Second Wind I");
        }

        [Test]
        public void SetLimits_ClampsNonPositiveCost()
        {
            var s = Make();
            s.SetLimits(100f, 0f, 25f);
            s.SpendBlow();
            Assert.Less(s.Current, 100f);
            Assert.Greater(s.Current, 99f);
        }
    }
}
