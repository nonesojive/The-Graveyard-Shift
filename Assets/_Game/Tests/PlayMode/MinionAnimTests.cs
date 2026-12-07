using System.Collections;
using System.Collections.Generic;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Minions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.TestTools;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The minions' look in the real scene (playtest 3, 2026-11-21: "they get into the first pose of a walk and then
    /// just slide", "not holding tools correctly"). Every role walks 10 m on the NavMesh with its brain switched off,
    /// so only the agent moves it and only <see cref="MinionAnimator"/> drives the animator.
    /// </summary>
    public class MinionAnimTests
    {
        const string GamePrefabs = "Assets/_Game/Art/Prefabs/Game/";
        static readonly (MinionRole role, string prefab)[] Roles =
        {
            (MinionRole.Intern, "PF_Intern"), (MinionRole.Digger, "PF_Minion"), (MinionRole.Logger, "PF_Minion"),
            (MinionRole.Miner, "PF_Minion"), (MinionRole.Hauler, "PF_Zombie"),
        };

        static MinionBrain Spawn(MinionRole role, string prefab, Vector3 at)
        {
#if UNITY_EDITOR
            var src = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(GamePrefabs + prefab + ".prefab");
            Assert.IsNotNull(src, prefab);
            Assert.IsTrue(NavMesh.SamplePosition(at, out var hit, 3f, NavMesh.AllAreas), "NavMesh near " + at);
            var brain = Object.Instantiate(src, hit.position, Quaternion.identity).GetComponent<MinionBrain>();
            brain.Init(role, Portal.Active != null ? Portal.Active.transform : null, GameSession.Current.Stats);
            brain.enabled = false; // the test walks it, not the brain
            // The prefabs cull bone updates while no camera sees them (CullUpdateTransforms, kept for the game's
            // frame budget). A batch Test Runner renders no camera, so every minion counts as unseen and its bones
            // would stand still whatever the clips do; measure the animation itself.
            brain.GetComponentInChildren<Animator>().cullingMode = AnimatorCullingMode.AlwaysAnimate;
            return brain;
#else
            Assert.Ignore("needs the editor's AssetDatabase");
            return null;
#endif
        }

        static IEnumerator NightWithNoMinions()
        {
            yield return ClockOffTests.LoadScene();
            var night = Object.FindFirstObjectByType<NightController>();
            night.BeginNight();
            yield return night.UntilNightReady();
            foreach (var b in Object.FindObjectsByType<MinionBrain>(FindObjectsSortMode.None)) Object.Destroy(b.gameObject);
            yield return null;
        }

        static Transform Bone(Animator a, HumanBodyBones b) => a.GetBoneTransform(b);

        static Transform HandSlot(Animator a)
        {
            var hand = Bone(a, HumanBodyBones.RightHand);
            foreach (var t in hand.GetComponentsInChildren<Transform>(true))
                if (t.name == "handslot.r") return t;
            Assert.Fail("no handslot.r under the right hand");
            return null;
        }

        /// <summary>
        /// The tool's haft is a line along the tool's own up axis through its handle; KayKit's handslot (the grip point
        /// in the closed fist the Tools clips were made for) must lie on it, inside the handle's length.
        /// </summary>
        /// <summary>
        /// Where each model's handle runs (model space x/z of the haft's centre line; pivot at the bottom, haft up +Y),
        /// measured from the meshes' vertices once (the game meshes aren't readable at runtime): the shovel and
        /// pick are centred, the axe's handle sits at x -0.10..-0.02 under its head.
        /// </summary>
        static Vector2 HandleLine(string tool) => tool == "Axe" ? new Vector2(-0.06f, 0f) : Vector2.zero;

        static void AssertGripped(GameObject tool, Transform slot, string label)
        {
            var mf = tool.GetComponentInChildren<MeshFilter>();
            var b = mf.sharedMesh.bounds; // bounds are readable on any mesh
            var tf = mf.transform;
            var line = HandleLine(tool.name);
            var axisPoint = tf.TransformPoint(new Vector3(line.x, 0f, line.y));
            var axis = tf.TransformDirection(Vector3.up).normalized;
            var rel = slot.position - axisPoint;
            float along = Vector3.Dot(rel, axis);
            float off = (rel - axis * along).magnitude;
            float length = tf.TransformVector(new Vector3(0f, b.size.y, 0f)).magnitude;
            Assert.Less(off, 0.035f, $"{label}: the haft passes {off * 100f:0.0} cm from the fist's grip point");
            Assert.That(along, Is.InRange(0f, length), $"{label}: the grip is on the tool ({along:0.00} of {length:0.00} m)");
        }

        [UnityTest]
        public IEnumerator WalkingMinion_PlaysItsWalkCycle()
        {
            yield return NightWithNoMinions();
            var start = Portal.Active.BaseCentre + new Vector3(-6f, 0f, -6f);
            var minions = new List<MinionBrain>();
            for (int i = 0; i < Roles.Length; i++)
                minions.Add(Spawn(Roles[i].role, Roles[i].prefab, start + new Vector3(i * 1.5f, 0f, 0f)));

            // Let each climb out of the ground (Awaken), then send it 14 m east across the yard (the yard is turned in piece 4: 10 m south met its wall). Locomotion is the default state,
            // so first let the Awaken trigger take effect.
            yield return Wait(0.2f);
            foreach (var m in minions)
                Assert.IsTrue(m.GetComponentInChildren<Animator>().GetCurrentAnimatorStateInfo(0).IsName("Awaken"), $"{m.Role}: rises first");
            float t = 0f;
            bool AllInLocomotion()
            {
                foreach (var m in minions)
                    if (!m.GetComponentInChildren<Animator>().GetCurrentAnimatorStateInfo(0).IsName("Locomotion")) return false;
                return true;
            }
            while (!AllInLocomotion() && t < 5f) { t += Time.deltaTime; yield return null; }
            Assert.IsTrue(AllInLocomotion(), "every minion rose and is in Locomotion (Awaken never leaves the animator stuck)");
            foreach (var m in minions)
            {
                var agent = m.GetComponent<NavMeshAgent>();
                agent.isStopped = false;
                Assert.IsTrue(NavMesh.SamplePosition(m.transform.position + new Vector3(14f, 0f, 0f), out var to, 3f, NavMesh.AllAreas));
                Assert.IsTrue(agent.SetDestination(to.position));
            }

            yield return Wait(1f);
            var n0 = new float[minions.Count];
            for (int i = 0; i < minions.Count; i++)
            {
                var m = minions[i];
                var a = m.GetComponentInChildren<Animator>();
                var agent = m.GetComponent<NavMeshAgent>();
                var st = a.GetCurrentAnimatorStateInfo(0);
                Assert.IsTrue(st.IsName("Locomotion"), $"{m.Role}: walking in Locomotion");
                Assert.GreaterOrEqual(a.GetFloat("Speed"), 0.5f * agent.speed, $"{m.Role}: Speed follows the agent ({agent.speed} m/s)");
                n0[i] = st.normalizedTime;
            }
            yield return Wait(1f);
            for (int i = 0; i < minions.Count; i++)
            {
                float n1 = minions[i].GetComponentInChildren<Animator>().GetCurrentAnimatorStateInfo(0).normalizedTime;
                Assert.GreaterOrEqual(n1 - n0[i], 0.5f, $"{minions[i].Role}: the walk cycle advanced");
            }

            // Past the clips' own length (walk 1.6 s, run 0.8 s) the feet must still move: a clip that doesn't
            // loop holds its last frame and the minion slides (the playtest bug).
            var lo = new Vector3[minions.Count];
            var hi = new Vector3[minions.Count];
            for (int i = 0; i < minions.Count; i++) { lo[i] = Vector3.positiveInfinity; hi[i] = Vector3.negativeInfinity; }
            t = 0f;
            while (t < 1f)
            {
                t += Time.deltaTime;
                yield return null;
                for (int i = 0; i < minions.Count; i++)
                {
                    var a = minions[i].GetComponentInChildren<Animator>();
                    var foot = minions[i].transform.InverseTransformPoint(Bone(a, HumanBodyBones.RightFoot).position);
                    lo[i] = Vector3.Min(lo[i], foot);
                    hi[i] = Vector3.Max(hi[i], foot);
                }
            }
            for (int i = 0; i < minions.Count; i++)
            {
                Assert.IsTrue(minions[i].GetComponent<NavMeshAgent>().velocity.magnitude > 0.5f, $"{minions[i].Role}: still walking");
                var an = minions[i].GetComponentInChildren<Animator>();
                bool seen = false;
                foreach (var r in minions[i].GetComponentsInChildren<SkinnedMeshRenderer>()) seen |= r.isVisible;
                Assert.Greater((hi[i] - lo[i]).magnitude, 0.08f,
                    $"{minions[i].Role}: the right foot keeps stepping 2-3 s into the walk (culling {an.cullingMode}, visible {seen})");
            }

            foreach (var m in minions) Object.Destroy(m.gameObject);
        }

        [UnityTest]
        public IEnumerator HeldTool_SitsInTheFist_WalkingAndWorking()
        {
            yield return NightWithNoMinions();
            var start = Portal.Active.BaseCentre + new Vector3(-6f, 0f, -6f);
            var cases = new (MinionRole role, string prefab, string tool, string work)[]
            {
                (MinionRole.Intern, "PF_Intern", "Shovel", "Digging"), (MinionRole.Digger, "PF_Minion", "Shovel", "Digging"),
                (MinionRole.Logger, "PF_Minion", "Axe", "Chopping"), (MinionRole.Miner, "PF_Minion", "Pickaxe", "Mining"),
                (MinionRole.Carpenter, "PF_Minion", "Hammer", "Chopping"), // the bench is hammered in the Chop state
            };
            var minions = new List<MinionBrain>();
            for (int i = 0; i < cases.Length; i++) minions.Add(Spawn(cases[i].role, cases[i].prefab, start + new Vector3(i * 1.5f, 0f, 0f)));
            var zombie = Spawn(MinionRole.Hauler, "PF_Zombie", start + new Vector3(0f, 0f, 2f));
            yield return Wait(3f); // risen
            foreach (var m in minions)
            {
                var agent = m.GetComponent<NavMeshAgent>();
                agent.isStopped = false;
                NavMesh.SamplePosition(m.transform.position + new Vector3(0f, 0f, -10f), out var to, 3f, NavMesh.AllAreas);
                agent.SetDestination(to.position);
            }
            yield return Wait(1.5f);

            for (int i = 0; i < cases.Length; i++)
            {
                var a = minions[i].GetComponentInChildren<Animator>();
                var tool = FindChild(minions[i].transform, cases[i].tool);
                Assert.IsNotNull(tool, $"{cases[i].role}: has a {cases[i].tool}");
                Assert.IsTrue(tool.activeInHierarchy, $"{cases[i].role}: shows its {cases[i].tool}");
                AssertGripped(tool, HandSlot(a), $"{cases[i].role} walking");
                int hold = a.GetLayerIndex("Hold");
                Assert.GreaterOrEqual(hold, 0, "the controller has a Hold layer for the tool arm");
                Assert.Greater(a.GetLayerWeight(hold), 0.9f, $"{cases[i].role}: the arm holds the tool while walking");
            }
            var za = zombie.GetComponentInChildren<Animator>();
            int zh = za.GetLayerIndex("Hold");
            Assert.That(zh < 0 || za.GetLayerWeight(zh) < 0.01f, "the zombie holds nothing");

            // The work pose: stop, drive the work bool directly (the brain is off), and check the grip mid-swing.
            for (int i = 0; i < cases.Length; i++)
            {
                minions[i].GetComponent<NavMeshAgent>().isStopped = true;
                minions[i].GetComponent<MinionAnimator>().enabled = false;
                var a = minions[i].GetComponentInChildren<Animator>();
                a.SetFloat("Speed", 0f);
                a.SetLayerWeight(a.GetLayerIndex("Hold"), 0f);
                a.SetBool(cases[i].work, true);
            }
            for (int k = 0; k < 4; k++)
            {
                yield return Wait(0.33f);
                for (int i = 0; i < cases.Length; i++)
                {
                    var a = minions[i].GetComponentInChildren<Animator>();
                    AssertGripped(FindChild(minions[i].transform, cases[i].tool), HandSlot(a), $"{cases[i].role} {cases[i].work} {k}");
                }
            }
            foreach (var m in minions) Object.Destroy(m.gameObject);
            Object.Destroy(zombie.gameObject);
        }

        static GameObject FindChild(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t.gameObject;
            return null;
        }

        static IEnumerator Wait(float seconds)
        {
            float t = 0f;
            while (t < seconds) { t += Time.deltaTime; yield return null; }
        }
    }
}
