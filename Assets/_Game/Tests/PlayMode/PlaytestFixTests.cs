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

        /// <summary>
        /// Proof for the owner's eyes (Explicit: run by name): films each walking workshop character side-on, a frame
        /// every 0.12 s of game time, to Review/workshop-walk/&lt;name&gt;_NN.png.
        /// </summary>
        [UnityTest, Explicit]
        public IEnumerator WorkshopWalk_Frames()
        {
            yield return ClockOffTests.LoadScene();
            string dir = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Application.dataPath), "Review", "workshop-walk");
            System.IO.Directory.CreateDirectory(dir);
            var camGo = new GameObject("WalkCam");
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 40f;
            var rt = new RenderTexture(640, 640, 24);
            cam.targetTexture = rt;
            var tex = new Texture2D(640, 640, TextureFormat.RGB24, false);
            foreach (var w in Object.FindObjectsByType<WorkshopIdle>(FindObjectsSortMode.InstanceID))
            {
                w.WalkNow();
                if (!w.IsWalking) continue;
                float t0 = Time.time, next = 0f;
                int n = 0;
                while (Time.time - t0 < 8f && w.IsWalking && n < 24)
                {
                    yield return null;
                    if (Time.time - t0 < next) continue;
                    next += 0.12f;
                    var p = w.transform.position + Vector3.up * 0.6f;
                    camGo.transform.position = p + w.transform.right * 2.6f + Vector3.up * 0.2f;
                    camGo.transform.LookAt(p);
                    cam.Render();
                    RenderTexture.active = rt;
                    tex.ReadPixels(new Rect(0, 0, 640, 640), 0, 0);
                    tex.Apply();
                    RenderTexture.active = null;
                    System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, $"{w.name}_{n++:00}.png"), tex.EncodeToPNG());
                }
            }
            Object.Destroy(tex);
            rt.Release();
            Object.Destroy(camGo);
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
            Assert.IsNull(anim.runtimeAnimatorController, "no controller fighting the walk (it froze the legs on the prefab's idle)");
            Assert.Greater(moved, 0.05f, "it went somewhere");
            // Playtest 2026-11-23 (second look): it still glided at the tuned 0.85 m/s; the pace now comes from the clip.
            Assert.Greater(Mathf.Abs(walker.StrideSpeed - 0.85f), 1e-3f, "the pace was measured from the walk clip, not the fixed default");
            Assert.Less(walker.StrideSpeed, 0.7f, "a shuffling skeleton walks slowly");
            Assert.Greater(swing, 0.02f, "its feet swing as it goes: the walk clip is playing on the legs");
        }
    }
}
