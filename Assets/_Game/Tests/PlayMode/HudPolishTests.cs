using System.Collections;
using GraveyardShift.Core.Night;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The owner's HUD and workshop notes from the playtest of 2026-11-22: the stairs line's wording, the Interact
    /// key read from the real binding, the carry count bottom right, the work bar floating over its target, and the
    /// workshop characters moving.
    /// </summary>
    public class HudPolishTests
    {
        [UnityTest]
        public IEnumerator StairsLine_SaysNextShift_EvenAtTheCounter()
        {
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            var hud = Object.FindFirstObjectByType<GreyboxHud>();
            Assert.AreEqual(NightPhase.Day, s.Clock.Phase);
            Assert.AreEqual("Climb the stairs to start your next Shift", GreyboxHud.DayPromptText);
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var counter = GameObject.Find("ShopZone").transform.position;
            var middle = GameObject.Find("MailmanSpot").transform.position + Vector3.up * 0.05f;
            player.Teleport(new Vector3(counter.x, middle.y, counter.z), Quaternion.identity);
            for (int i = 0; i < 3; i++) yield return null;
            Assert.IsTrue(Object.FindFirstObjectByType<NightController>().CanShop, "at the counter");
            Assert.AreEqual(GreyboxHud.DayPromptText, hud.PromptLine(s, NightPhase.Day), "talking to Gary no longer hides it");
        }

        /// <summary>Night 0's dawn countdown has its own big centre count: the small night title/timer hides while it runs.</summary>
        [UnityTest]
        public IEnumerator NightTitle_HidesWhileTheDawnCountdownRuns()
        {
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            var hud = Object.FindFirstObjectByType<GreyboxHud>();
            var director = Object.FindFirstObjectByType<OnboardingDirector>(FindObjectsInactive.Include);
            Assert.IsNotNull(director, "the scene has the onboarding director");
            var counting = typeof(OnboardingDirector).GetProperty("CountingDown").GetSetMethod(true);
            Assert.IsTrue(hud.ShowsNightTitle(s), "shown normally");
            // Set and read in the same frame (the director rewrites it on its own tick).
            counting.Invoke(director, new object[] { true });
            Assert.IsFalse(hud.ShowsNightTitle(s), "hidden while the countdown runs");
            counting.Invoke(director, new object[] { false });
            Assert.IsTrue(hud.ShowsNightTitle(s), "back once it ends");
        }

        [UnityTest]
        public IEnumerator InteractKey_FollowsARebind()
        {
            yield return ClockOffTests.LoadScene();
            var hud = Object.FindFirstObjectByType<GreyboxHud>();
            Assert.AreEqual("[E]", hud.InteractKeyLabel, "the default binding");
            var interact = hud.Actions.FindActionMap("Player").FindAction("Interact");
            int index = -1;
            for (int i = 0; i < interact.bindings.Count; i++)
                if (interact.bindings[i].effectivePath.StartsWith("<Keyboard>")) { index = i; break; }
            Assert.GreaterOrEqual(index, 0, "Interact has a keyboard binding");
            try
            {
                interact.ApplyBindingOverride(index, "<Keyboard>/g");
                Assert.AreEqual("[G]", hud.InteractKeyLabel, "the hint names the rebound key");
                Assert.AreEqual("G", hud.InteractKeyName);
            }
            finally { interact.RemoveBindingOverride(index); }
            Assert.AreEqual("[E]", hud.InteractKeyLabel, "and back");
        }

        [UnityTest]
        public IEnumerator CarryCount_ShowsOnlyWhileCarrying()
        {
            yield return ClockOffTests.LoadScene();
            var hud = Object.FindFirstObjectByType<GreyboxHud>();
            var carry = Object.FindFirstObjectByType<FirstPersonMotor>().GetComponentInChildren<CarryStack>();
            Assert.IsNotNull(carry, "the player has a stack");
            Assert.AreEqual(0, carry.UsedSlots);
            Assert.IsNull(hud.CarryLine(), "nothing carried: no count");
        }

        [UnityTest]
        public IEnumerator WorkBar_FloatsOverItsTarget()
        {
            yield return ClockOffTests.LoadScene();
            var night = Object.FindFirstObjectByType<NightController>();
            var hud = Object.FindFirstObjectByType<GreyboxHud>();
            night.BeginNight();
            yield return night.UntilNightReady();
            Grave grave = null;
            float until = Time.realtimeSinceStartup + 15f; // the summons finish (disabled while they play)
            while (grave == null && Time.realtimeSinceStartup < until)
            {
                yield return null;
                foreach (var g in Grave.All) if (g != null && g.IsDiggable) { grave = g; break; }
            }
            Assert.IsNotNull(grave, "a grave to dig");
            var anchor = hud.WorkBarAnchor(grave);
            var p = grave.transform.position;
            Assert.Less(new Vector2(anchor.x - p.x, anchor.z - p.z).magnitude, 1.5f, "over the grave, not at the cursor");
            Assert.Greater(anchor.y, p.y + 0.2f, "above it");
            Assert.Less(anchor.y, p.y + 2.5f, "but close to it");

            // Face it from 4 m: the bar is centred on the anchor's screen point.
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var from = p + new Vector3(0f, 0.1f, -4f);
            player.Teleport(from, Quaternion.LookRotation(p - from));
            yield return null;
            yield return null;
            float scale = Screen.height / 720f, w = Screen.width / scale;
            Assert.IsTrue(hud.WorkBarRect(grave, scale, w, 720f, out var bar), "in front of the camera");
            var sp = Camera.main.WorldToScreenPoint(anchor);
            Assert.AreEqual(sp.x / scale, bar.center.x, 1f);
            Assert.AreEqual((Screen.height - sp.y) / scale, bar.center.y, 1f);
        }

        [UnityTest]
        public IEnumerator WorkshopCharacters_Move()
        {
            yield return ClockOffTests.LoadScene();
            var lives = Object.FindObjectsByType<WorkshopIdle>(FindObjectsSortMode.InstanceID);
            Assert.AreEqual(2, lives.Length, "Gary and the skeleton");
            foreach (var life in lives) Assert.IsTrue(life.HasGraph, life.name + " plays its clips");
            var gary = GameObject.Find("Necromancer").GetComponentInChildren<Animator>();
            var head = gary.GetBoneTransform(HumanBodyBones.Head);
            Assert.IsNotNull(head, "Gary is Humanoid");
            var hand = gary.GetBoneTransform(HumanBodyBones.RightHand);
            var headAt = head.position;
            var handAt = hand.position;
            float moved = 0f;
            for (int i = 0; i < 90; i++)
            {
                yield return null;
                moved = Mathf.Max(moved, Vector3.Distance(headAt, head.position), Vector3.Distance(handAt, hand.position));
            }
            Assert.Greater(moved, 1e-3f, "his idle moves him");
        }
    }
}
