using System.Collections;
using System.Collections.Generic;
using GraveyardShift.Gameplay.Districts;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The district gate in Play mode, without the scene (final review, 2026-12-07): a gate made in play keeps its parts
    /// after the frame ends, and a raised gate lays its ground rune on the ramp below it instead of in the air.
    /// </summary>
    public sealed class DistrictGatePlayTests
    {
        readonly List<GameObject> _made = new();

        // Far from the map: a suite run leaves the Graveyard scene loaded, and its ground at the origin would catch the rays.
        static readonly Vector3 O = new(4000f, 300f, 4000f);

        [TearDown]
        public void TearDown()
        {
            foreach (var go in _made) if (go != null) Object.Destroy(go);
            _made.Clear();
        }

        GameObject Make(string name)
        {
            var go = new GameObject(name);
            _made.Add(go);
            return go;
        }

        [UnityTest]
        public IEnumerator GateMadeInPlay_WithALook_KeepsItsPartsAndBlocker()
        {
            var gate = Make("Gate").AddComponent<DistrictGate>();
            gate.SetLook(new DistrictGate.Look()); // what DistrictMap.PlaceGate does for a gate made in play
            gate.SetOpen(false, false);
            yield return null;                     // Destroy runs at the end of the frame
            yield return null;
            Assert.IsNotNull(gate.transform.Find(DistrictGate.FrameName), "the frame survives the frame");
            var blocker = gate.transform.Find(DistrictGate.BlockerName);
            Assert.IsNotNull(blocker, "the blocker survives the frame");
            Assert.IsTrue(blocker.GetComponent<BoxCollider>().enabled, "a locked gate blocks");
            Assert.AreEqual(1, CountNamed(gate.transform, DistrictGate.FrameName), "one frame, not two");
            gate.SetOpen(true, false); // must not throw on a destroyed blocker
            Assert.IsFalse(blocker.GetComponent<BoxCollider>().enabled);
        }

        [UnityTest]
        public IEnumerator RaisedGate_SlidesItsRuneInwardOntoLevelGround()
        {
            const float Pitch = 20f, RampStart = 0.45f;
            // The district's terrace level with the gate (inside, -Z), then a 20 degree ramp falling away outward (+Z), as
            // MapBuilder.Ramp builds it.
            var landing = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _made.Add(landing);
            landing.transform.position = O + new Vector3(0f, -0.15f, (RampStart - 5f) * 0.5f);
            landing.transform.localScale = new Vector3(8f, 0.3f, 5f + RampStart);
            var ramp = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _made.Add(ramp);
            var rot = Quaternion.Euler(Pitch, 0f, 0f);
            float run = 6f;
            var top = O + new Vector3(0f, 0f, RampStart);
            var bottom = top + rot * Vector3.forward * run;
            ramp.transform.SetPositionAndRotation((top + bottom) * 0.5f - rot * Vector3.up * 0.15f, rot);
            ramp.transform.localScale = new Vector3(5.4f, 0.3f, run + 0.6f);
            Physics.SyncTransforms();

            var gateGo = Make("Gate");
            gateGo.transform.position = O;
            var gate = gateGo.AddComponent<DistrictGate>();
            gate.SetOpen(false, false);
            yield return null; // Start fits the rune to the ground
            yield return null;

            var circle = gate.transform.Find(DistrictGate.RuneName + "/Circle");
            Assert.IsNotNull(circle);
            Assert.Less(Vector3.Angle(circle.forward, Vector3.down), 0.5f, "flat");
            Assert.AreEqual(O.y + 0.04f, circle.position.y, 0.01f, "on the terrace's level");
            float outerRim = circle.position.z - O.z + circle.lossyScale.x * 0.5f;
            // The rim may reach the ramp's first few cm, where it has dropped under 0.07 m (FitRuneToGround's 0.06 m level check).
            Assert.LessOrEqual(outerRim, RampStart + 0.2f, "its outer rim does not hang over the ramp");
            Assert.Greater(circle.position.z - O.z, -1.45f, "still close under the gate");
        }

        [UnityTest]
        public IEnumerator FlatGate_KeepsItsRuneFlatOnTheGround()
        {
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _made.Add(ground);
            ground.transform.position = O + new Vector3(0f, -0.15f, 0f);
            ground.transform.localScale = new Vector3(20f, 0.3f, 20f);
            Physics.SyncTransforms();
            var gateGo = Make("Gate");
            gateGo.transform.position = O;
            var gate = gateGo.AddComponent<DistrictGate>();
            gate.SetOpen(false, false);
            yield return null;
            yield return null;
            var circle = gate.transform.Find(DistrictGate.RuneName + "/Circle");
            Assert.AreEqual(O.y + 0.04f, circle.position.y, 0.01f);
            Assert.AreEqual(O.z, circle.position.z, 0.01f, "centred under the gate (owner's survey, 2026-12-07)");
            Assert.AreEqual(O.x, circle.position.x, 0.01f);
            Assert.Less(Vector3.Angle(circle.forward, Vector3.down), 0.5f, "flat");
        }

        [UnityTest]
        public IEnumerator TheKeystoneEye_BlinksShutAndOpensAgain_OnOpenGatesToo()
        {
            var gate = Make("Gate").AddComponent<DistrictGate>();
            gate.SetOpen(true, false);
            yield return null;
            var eye = gate.transform.Find(DistrictGate.FrameName + "/Eye");
            Assert.IsNotNull(eye);
            float size = eye.localScale.x;
            Assert.IsTrue(gate.enabled, "an open gate still runs (its eye blinks)");
            gate.BlinkNow();
            float shut = size;
            for (float t0 = Time.time; Time.time - t0 < 0.5f;) { yield return null; shut = Mathf.Min(shut, eye.localScale.y); }
            Assert.Less(shut, size * 0.5f, "the eye closed");
            Assert.IsFalse(gate.Blinking);
            Assert.AreEqual(size, eye.localScale.y, 1e-4f, "and opened again");
        }

        static int CountNamed(Transform t, string name)
        {
            int n = 0;
            for (int i = 0; i < t.childCount; i++) if (t.GetChild(i).name == name) n++;
            return n;
        }
    }
}
