using System.Collections;
using System.IO;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Save;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// Linda's animation on the real Animator (intro/onboarding Task 8): KayKit's clips retargeted to the corpse body
    /// through the Humanoid avatar. Idle holds the clipboard up in front; Talk moves her head; Flip (the right-arm layer)
    /// moves her right hand and leaves the clipboard hand where it is; the wave goodbye lifts the right hand up beside
    /// her head. A PF_Linda is spawned on its own (no director), driven directly.
    /// </summary>
    public class LindaAnimTests
    {
        internal const string LindaPrefab = "Assets/_Game/Art/Prefabs/Game/PF_Linda.prefab";
        internal const string MailmanPrefab = "Assets/_Game/Art/Prefabs/Game/PF_Mailman.prefab";

        internal static GameObject Spawn(string path, Vector3 at, Quaternion rot)
        {
#if UNITY_EDITOR
            var src = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.IsNotNull(src, path);
            var go = Object.Instantiate(src, at, rot);
            // Batch mode renders no camera, so a culled Animator would never move her bones.
            foreach (var a in go.GetComponentsInChildren<Animator>()) a.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            return go;
#else
            Assert.Ignore("needs the editor's AssetDatabase");
            return null;
#endif
        }

        static IEnumerator Frames(float seconds)
        {
            Time.captureDeltaTime = 1f / 30f;
            int n = Mathf.CeilToInt(seconds * 30f);
            for (int i = 0; i < n; i++) yield return null;
        }

        [TearDown]
        public void TearDown()
        {
            Time.captureDeltaTime = 0f;
            RunRequest.Clear();
        }

        [UnityTest]
        public IEnumerator Linda_Idle_Talk_Flip_Wave_OnTheRealAnimator()
        {
            RunRequest.Clear();
            yield return ClockOffTests.LoadScene();
            var spot = GameObject.Find("Systems/Onboarding").transform.Find("LindaSpot_StairTop");
            var go = Spawn(LindaPrefab, spot.position, spot.rotation);
            var linda = go.GetComponent<Linda>();
            var anim = linda.Animator;
            Assert.IsNotNull(anim, "her Animator is wired");
            var root = go.transform;
            Vector3 Local(HumanBodyBones b) => root.InverseTransformPoint(anim.GetBoneTransform(b).position);
            var clipboard = go.transform.Find("Model").GetComponentsInChildren<Transform>(true);
            Transform board = null;
            foreach (var t in clipboard) if (t.name == "Clipboard") board = t;
            Assert.IsNotNull(board);

            yield return Frames(0.6f);
            var rHand = Local(HumanBodyBones.RightHand);
            var lHand = Local(HumanBodyBones.LeftHand);
            var headIdle = Local(HumanBodyBones.Head);
            var boardIdle = root.InverseTransformPoint(board.position);
            Assert.Greater(boardIdle.z, 0.15f, "Idle: the clipboard is held up in front of her");
            Assert.Greater(lHand.z, 0.08f, "Idle: her left hand is in front (Holding_B), not hanging at her side");

            anim.CrossFadeInFixedTime(Linda.TalkState, 0.1f, Linda.BaseLayer);
            float headMove = 0f;
            for (int i = 0; i < 45; i++)
            {
                yield return Frames(1f / 30f);
                headMove = Mathf.Max(headMove, Vector3.Distance(Local(HumanBodyBones.Head), headIdle));
            }
            Assert.Greater(headMove, 0.01f, "Talk (Working_B) moves her head");
            anim.CrossFadeInFixedTime(Linda.IdleState, 0.1f, Linda.BaseLayer);
            yield return Frames(0.5f);

            linda.Flip();
            float rMove = 0f, lMove = 0f, page = 0f;
            for (int i = 0; i < 30; i++)
            {
                yield return Frames(1f / 30f);
                rMove = Mathf.Max(rMove, Vector3.Distance(Local(HumanBodyBones.RightHand), rHand));
                lMove = Mathf.Max(lMove, Vector3.Distance(Local(HumanBodyBones.LeftHand), lHand));
                page = Mathf.Max(page, linda.PageAngle);
            }
            Assert.Greater(page, 120f, "the top page flips up and over");
            Debug.Log($"[LindaAnimTests] talk head {headMove:F3} m, flip right hand {rMove:F3} m, left hand {lMove:F3} m");
            Assert.Greater(rMove, 0.04f, "Flip (Interact, right-arm layer) moves her right hand");
            Assert.Less(lMove, 0.02f, "Flip leaves the clipboard hand alone (the layer's mask is the right arm)");
            yield return Frames(1.5f);
            Assert.Less(Vector3.Distance(Local(HumanBodyBones.RightHand), rHand), 0.02f, "after the flip the gesture layer is back to Empty");
            Assert.Less(linda.PageAngle, 1f, "and the page lies flat again");

            float shoulder = Local(HumanBodyBones.RightUpperArm).y;
            linda.WaveGoodbye();
            yield return Frames(0.5f);
            var waving = Local(HumanBodyBones.RightHand);
            Debug.Log($"[LindaAnimTests] wave: right hand at {waving}, shoulder y {shoulder:F2}");
            Assert.Greater(waving.y, shoulder + 0.1f, "the wave lifts her right hand above her shoulder, beside her face");
            Assert.IsTrue(linda.Leaving, "a waving Linda is on her way out");
            Object.Destroy(go);
        }
    }

    /// <summary>
    /// Review shots (Explicit; writes Review/onboarding/linda_*.png): PF_Linda beside the mailman at the stair top,
    /// front and three-quarter, and close-ups of her idle, talking, flipping the clipboard and waving, on the real
    /// Animator. Run with -testFilter LindaShotTests (needs a graphics device: never -nographics).
    /// </summary>
    [Explicit]
    public class LindaShotTests
    {
        [TearDown]
        public void TearDown()
        {
            Time.captureDeltaTime = 0f;
            RunRequest.Clear();
        }

        [UnityTest]
        public IEnumerator ReviewShots()
        {
            RunRequest.Clear();
            yield return ClockOffTests.LoadScene();
            var spot = GameObject.Find("Systems/Onboarding").transform.Find("LindaSpot_StairTop");
            var fwd = spot.forward;
            var right = spot.right;
            var linda = LindaAnimTests.Spawn(LindaAnimTests.LindaPrefab, spot.position, spot.rotation).GetComponent<Linda>();
            var mail = LindaAnimTests.Spawn(LindaAnimTests.MailmanPrefab, spot.position + right * 0.95f, spot.rotation);
            var glow = mail.transform.Find("WaitingGlow");
            if (glow != null) glow.gameObject.SetActive(false);
            // The player up in the yard (the scene's lights follow where the player is), out of the frame.
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            player.GetComponent<PlayerInputAdapter>().enabled = false;
            player.Teleport(spot.position + fwd * 6f - right * 4f + Vector3.up * 0.05f, Quaternion.LookRotation(-fwd));
            var cam = Object.Instantiate(player.Camera.gameObject).GetComponent<Camera>();
            foreach (var r in cam.GetComponentsInChildren<Renderer>(true)) r.enabled = false; // no held tools; its lantern light stays
            cam.transform.SetParent(null);
            cam.nearClipPlane = 0.05f;
            cam.fieldOfView = 40f;
            string folder = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Review", "onboarding");
            Directory.CreateDirectory(folder);

            void Shot(string name, Vector3 from, Vector3 at, int w, int h)
            {
                cam.transform.position = from;
                cam.transform.LookAt(at);
                var tex = ClockOffTests.RenderCamera(cam, w, h);
                File.WriteAllBytes(Path.Combine(folder, name + ".png"), tex.EncodeToPNG());
                Object.Destroy(tex);
            }

            Time.captureDeltaTime = 1f / 30f;
            for (int i = 0; i < 20; i++) yield return null;
            var mid = spot.position + right * 0.47f;
            var look = mid + Vector3.up * 0.62f;
            Shot("linda_front", mid + fwd * 2.5f + Vector3.up * 0.9f, look, 1280, 960);
            Shot("linda_threequarter", mid + Quaternion.Euler(0f, -40f, 0f) * fwd * 2.5f + Vector3.up * 1.0f, look, 1280, 960);
            Shot("linda_back", spot.position - fwd * 1.9f + right * 0.6f + Vector3.up * 1.1f, spot.position + Vector3.up * 0.75f, 960, 960);
            var near = spot.position + Quaternion.Euler(0f, -30f, 0f) * fwd * 1.7f + Vector3.up * 1.0f;
            var her = spot.position + Vector3.up * 0.7f;
            Shot("linda_idle", near, her, 960, 960);
            Shot("linda_player_view", spot.position + fwd * 3.5f + Vector3.up * 1.6f, spot.position + Vector3.up * 0.8f, 1280, 720);

            var anim = linda.Animator;
            anim.CrossFadeInFixedTime(Linda.TalkState, 0.1f, Linda.BaseLayer);
            for (int i = 0; i < 18; i++) yield return null;
            Shot("linda_talk", near, her, 960, 960);
            anim.CrossFadeInFixedTime(Linda.IdleState, 0.1f, Linda.BaseLayer);
            for (int i = 0; i < 15; i++) yield return null;
            linda.Flip();
            for (int i = 0; i < 15; i++) yield return null;
            Shot("linda_flip", near, her, 960, 960);
            for (int i = 0; i < 60; i++) yield return null;
            linda.WaveGoodbye();
            for (int i = 0; i < 12; i++) yield return null;
            Shot("linda_wave", near, her, 960, 960);
            for (int i = 0; i < 3; i++) yield return null;
            Shot("linda_wave_b", near, her, 960, 960);
            Time.captureDeltaTime = 0f;
            Object.Destroy(cam.gameObject);
            Debug.Log($"[LindaShotTests] shots in {folder}");
        }
    }
}
