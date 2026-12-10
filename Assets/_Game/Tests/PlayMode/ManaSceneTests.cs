using System.Collections;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Progression;
using GraveyardShift.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The mana pool in the real scene (piece 2, Task 1): full at nightfall and again when the Day starts, regenerating
    /// only while the night runs, filled by every item the portal takes, and drawn as a bar under the stamina bar.
    /// </summary>
    public class ManaSceneTests
    {
        [SetUp, TearDown]
        public void ForgetLoot()
        {
            var reset = typeof(LootPickup).GetMethod("ResetStatics", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Assert.IsNotNull(reset, "LootPickup.ResetStatics was renamed or removed");
            reset.Invoke(null, null);
        }

        static IEnumerator StartNight(GameSession s)
        {
            s.Stats.AddModifier(new StatModifier(StatId.NightLength, StatOp.Add, 1000, s));
            var night = Object.FindFirstObjectByType<NightController>();
            night.BeginNight();
            yield return night.UntilNightReady();
        }

        static void OnTheLawn()
        {
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var top = GameObject.Find("StairTop").transform.position;
            player.Teleport(top + new Vector3(4f, 0.1f, 4f), Quaternion.identity);
        }

        /// <summary>How much mana the pool gains over about half a second of frames.</summary>
        static IEnumerator Gained(GameSession s, System.Action<float, float> done)
        {
            float m0 = s.Mana.Current, t = 0f;
            for (int i = 0; i < 30; i++) { yield return null; t += Time.deltaTime; }
            done(s.Mana.Current - m0, t);
        }

        [UnityTest]
        public IEnumerator FullAtNightfall_RefillsByDay_RegenOnlyInTheNight()
        {
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            var night = Object.FindFirstObjectByType<NightController>();
            Assert.AreEqual(100f, s.Mana.Max, 1e-3f, "Max follows StatId.ManaMax (base 100)");
            s.Stats.AddModifier(new StatModifier(StatId.ManaRegen, StatOp.Add, 2f, s));
            float gained = 0f, elapsed = 0f;

            // The Day: no regen.
            Assert.AreEqual(NightPhase.Day, s.Clock.Phase);
            Assert.IsTrue(s.Mana.TrySpend(60f));
            yield return null;
            Assert.AreEqual(s.Mana.Max, s.Mana.Current, 1e-3f, "the Day holds the pool full (not a night)");

            // Nightfall refills; the night regenerates at the stat's rate.
            yield return StartNight(s);
            OnTheLawn();
            Assert.AreEqual(NightPhase.Running, s.Clock.Phase);
            Assert.AreEqual(100f, s.Mana.Current, 1e-3f, "full at nightfall");
            s.Mana.TrySpend(60f);
            yield return Gained(s, (g, t) => { gained = g; elapsed = t; });
            Assert.Greater(elapsed, 0.02f, "the frames really ran");
            Assert.Greater(gained, 0f, "it regenerates");
            Assert.AreEqual(2f * elapsed, gained, 0.05f, "2 a second while Running");

            // Overtime regenerates too.
            s.Clock.Tick(s.Clock.Remaining + 0.01f);
            Assert.AreEqual(NightPhase.Overtime, s.Clock.Phase);
            s.Mana.TrySpend(20f);
            yield return Gained(s, (g, t) => { gained = g; elapsed = t; });
            Assert.AreEqual(2f * elapsed, gained, 0.05f, "2 a second in Overtime");

            // The report: nothing regenerates, and the Day starts full.
            night.EndNight();
            Assert.AreEqual(NightPhase.Report, s.Clock.Phase);
            s.Mana.TrySpend(30f);
            yield return null;
            Assert.AreEqual(s.Mana.Max, s.Mana.Current, 1e-3f, "the Report holds the pool full too");
            s.Mana.TrySpend(30f);
            night.ContinueToDay();
            for (int i = 0; i < 10 && s.Clock.Phase != NightPhase.Day; i++) yield return null;
            Assert.AreEqual(NightPhase.Day, s.Clock.Phase);
            Assert.AreEqual(s.Mana.Max, s.Mana.Current, 1e-3f, "refilled when the Day starts");
        }

        /// <summary>Map rework, piece 12 (2026-12-10): standing by the Ossuary Garden's fountain fills an empty pool in about five seconds; down the path it does nothing, and the Day is none of its business.</summary>
        [UnityTest]
        public IEnumerator StandingAtTheManaFountain_RefillsMana()
        {
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            yield return StartNight(s);
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            float gained = 0f, elapsed = 0f;

            player.Teleport(new Vector3(-98f, 3.1f, 52f), Quaternion.identity);
            yield return null;
            Assert.IsTrue(s.Mana.TrySpend(s.Mana.Current));
            yield return Gained(s, (g, t) => { gained = g; elapsed = t; });
            Assert.AreEqual(0f, gained, 1e-3f, "nothing from across the garden");

            player.Teleport(new Vector3(-110.4f, 3.1f, 52f), Quaternion.identity);
            yield return null;
            s.Mana.TrySpend(s.Mana.Current);
            yield return Gained(s, (g, t) => { gained = g; elapsed = t; });
            Assert.Greater(gained, 0f, "it fills at the rim");
            Assert.AreEqual(s.Mana.Max * elapsed / 5f, gained, s.Mana.Max * 0.02f, "an empty pool in five seconds");
        }

        [UnityTest]
        public IEnumerator ManaMaxBoughtByDay_ShowsFullBeforeNightfall()
        {
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            Assert.AreEqual(NightPhase.Day, s.Clock.Phase);
            float max = s.Mana.Max;
            s.Stats.AddModifier(new StatModifier(StatId.ManaMax, StatOp.Add, 25f, s));
            Assert.AreEqual(max + 25f, s.Mana.Max, 1e-3f, "Max follows the stat at once");
            yield return null;
            Assert.AreEqual(max + 25f, s.Mana.Current, 1e-3f, "the new Max is full the next frame, before any nightfall");
        }

        [UnityTest]
        public IEnumerator DepositGivesManaPerItem()
        {
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            yield return StartNight(s);
            OnTheLawn();
            s.Stats.AddModifier(new StatModifier(StatId.ManaPerDeposit, StatOp.Add, 2f, s));
            Assert.IsTrue(s.Mana.TrySpend(50f));
            float before = s.Mana.Current;

            var bones = Bones();
            var at = Portal.Active.BaseCentre;
            for (int i = 0; i < 3; i++)
                LootPickup.Spawn(new LootItem(bones), at + Vector3.up * (0.5f + 0.4f * i), at);
            for (float t = 0f; t < 20f && s.Mana.Current < before + 6f - 1e-3f; t += Time.deltaTime) yield return null;
            Assert.AreEqual(before + 6f, s.Mana.Current, 1e-3f, "three items at 2 each");
            for (int i = 0; i < 60; i++) yield return null;
            Assert.AreEqual(before + 6f, s.Mana.Current, 1e-3f, "nothing more once they are taken");
        }

        static LootDef Bones()
        {
#if UNITY_EDITOR
            var def = UnityEditor.AssetDatabase.LoadAssetAtPath<LootDef>("Assets/_Game/Data/Loot/Loot_Bones.asset");
            Assert.IsNotNull(def);
            return def;
#else
            Assert.Ignore("needs the editor's AssetDatabase");
            return null;
#endif
        }

        [UnityTest]
        public IEnumerator ManaBar_ShowsAtNight_UnderTheStaminaBar()
        {
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            yield return StartNight(s);

            GreyboxHud.StaminaBarLayout(1280f, 720f, 1f, 1f, 0f, out var stamina, out _, out _, out _);
            GreyboxHud.ManaBarLayout(1280f, 720f, 0.5f, out var back, out var bar, out var backColor, out var fillColor);
            Assert.GreaterOrEqual(back.yMin, stamina.yMax, "below the stamina bar");
            Assert.AreEqual(stamina.center.x, back.center.x, 0.5f, "centred like it");
            Assert.AreEqual(GreyboxHud.ManaBarWidth, back.width, 1e-3f);
            Assert.AreEqual(240f, back.width, 1e-3f);
            Assert.AreEqual(8f, back.height, 1e-3f);
            Assert.Less(back.yMax, 720f, "on screen");
            Assert.Less(bar.width, back.width * 0.55f, "half full");
            Assert.Greater(fillColor.a, 0.5f, "visible");
            Assert.Greater(fillColor.g, fillColor.r, "a blue-green fill");
            Assert.Greater(backColor.a, 0f);
            GreyboxHud.ManaBarLayout(960f, 720f, 1f, out var narrow, out _, out _, out _);
            Assert.Greater(narrow.xMin, 0f, "fits a 4:3 screen");

            // The layout and the pool's reads allocate nothing.
            long before = System.GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 300; i++)
            {
                GreyboxHud.ManaBarLayout(1280f, 720f, s.Mana.Current / s.Mana.Max, out _, out _, out _, out _);
            }
            Assert.AreEqual(0, System.GC.GetAllocatedBytesForCurrentThread() - before, "the bar allocates nothing per frame");
        }
    }
}
