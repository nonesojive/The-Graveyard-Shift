using System.Collections;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Player;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GraveyardShift.Tests
{
    /// <summary>The owner's playtest notes of 2026-11-23 (trees hard to target, workshop minions gliding).</summary>
    public class PlaytestFixTests
    {
        /// <summary>A tree is a thin capsule: just off the trunk still chops it, well off it does not.</summary>
        [UnityTest]
        public IEnumerator Trees_TakeAForgivingAim()
        {
            yield return ClockOffTests.LoadScene();
            Breakable tree = null;
            foreach (var b in WorkRegistry.Breakables)
                if (b != null && b.IsWorkable && b.Kind == WorkKind.Wood && b.GetComponent<CapsuleCollider>() != null) { tree = b; break; }
            Assert.IsNotNull(tree, "a tree in the yard");
            var cap = tree.GetComponent<CapsuleCollider>();
            float trunk = cap.radius * tree.transform.lossyScale.x;
            var verbs = Object.FindFirstObjectByType<PlayerVerbs>();
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var cam = Camera.main.transform;

            void AimFrom(float sideways)
            {
                // Stand 1.6 m in front of the trunk, looking straight past it at `sideways` metres off its axis.
                var p = tree.transform.position;
                player.Teleport(p + new Vector3(sideways, 0.05f, -1.6f), Quaternion.identity);
            }

            AimFrom(trunk + 0.15f);
            yield return null;
            yield return null;
            Assert.AreEqual(0f, cam.forward.y, 0.2f, "looking level");
            Assert.AreSame(tree, verbs.Target as Breakable, "a hand's width off the trunk still takes the tree");

            AimFrom(trunk + PlayerVerbs.AimRadius + 0.4f);
            yield return null;
            yield return null;
            Assert.AreNotSame(tree, verbs.Target as Breakable, "well off it does not");
        }

        /// <summary>The workshop skeleton's feet step while it walks (owner: "they just slide/glide around").</summary>
        [UnityTest]
        public IEnumerator WorkshopSkeleton_StepsWhileItWalks()
        {
            yield return ClockOffTests.LoadScene();
            WorkshopIdle walker = null;
            foreach (var w in Object.FindObjectsByType<WorkshopIdle>(FindObjectsSortMode.InstanceID))
            {
                w.WalkNow();
                if (w.IsWalking) { walker = w; break; }
            }
            Assert.IsNotNull(walker, "one workshop character walks");
            var anim = walker.GetComponentInChildren<Animator>();
            var foot = anim.GetBoneTransform(HumanBodyBones.LeftFoot);
            var hips = anim.GetBoneTransform(HumanBodyBones.Hips);
            Assert.IsNotNull(foot);
            TestContext.WriteLine($"stride speed {walker.StrideSpeed:F2} m/s; at {walker.transform.position} heading for stop {walker.CurrentStop} of {walker.StopCount}");
            for (int i = 0; i < walker.StopCount; i++) TestContext.WriteLine($"  stop {i}: {walker.StopPoint(i)}");

            var start = walker.transform.position;
            float t0 = Time.time, swing = 0f;
            Vector3 Rel() => Quaternion.Inverse(walker.transform.rotation) * (foot.position - hips.position); // metres, in the walker's facing
            Vector3 first = Rel();
            // On game time (batch frames are ~1 ms): it turns toward the stop (stepping), then walks there.
            for (int i = 0; Time.time - t0 < 6f && walker.IsWalking; i++)
            {
                yield return null;
                if (i % 500 == 0 || !walker.IsWalking)
                    TestContext.WriteLine($"  f{i} t {Time.time - t0:F2} pos {walker.transform.position} yaw {walker.transform.eulerAngles.y:F0} walking {walker.IsWalking} enabled {walker.isActiveAndEnabled} stop {walker.CurrentStop}");
                swing = Mathf.Max(swing, Vector3.Distance(first, Rel()));
            }
            float moved = Vector3.Distance(start, walker.transform.position);
            TestContext.WriteLine($"foot swing {swing:F3} m, moved {moved:F2} m in {Time.time - t0:F2} s");
            Assert.Greater(moved, 0.05f, "it went somewhere");
            Assert.Greater(swing, 0.02f, "its feet swing as it goes: the walk clip is playing on the legs");
        }
    }
}
