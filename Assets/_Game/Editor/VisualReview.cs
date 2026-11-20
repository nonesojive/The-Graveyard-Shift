using System.IO;
using GraveyardShift.Core.Rng;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;
using GraveyardShift.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace GraveyardShift.EditorTools
{
    /// <summary>
    /// The visual pass's fixed review shots (2026-11-18): the same cameras every time, so a before and an after
    /// compare directly and a critic can judge them. Opens the game scene, generates night 1 (and, for the map
    /// shots, every district) in edit mode, renders through a copy of the player camera (so post-processing and
    /// fog match the game), and writes PNGs to Temp/review/&lt;label&gt;/. Nothing is saved to the scene.
    /// </summary>
    public static class VisualReview
    {
        const string Scene = "Assets/_Game/Scenes/Graveyard.unity";

        /// <summary>
        /// No editor open: Unity.exe -batchmode -projectPath &lt;game&gt; -executeMethod
        /// GraveyardShift.EditorTools.VisualReview.BatchBuildAndCapture -reviewLabel passN -quit
        /// rebuilds the scene and renders the review shots to Review/passN.
        /// </summary>
        public static void BatchBuildAndCapture()
        {
            string label = "batch";
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == "-reviewLabel") label = args[i + 1];
            GreyboxSetup.BuildGreyboxScene();
            Capture(label);
        }

        [MenuItem("Graveyard Shift/Dev/Visual Review Shots", priority = 101)]
        static void Menu() => Capture("latest");

        public static string Capture(string label, int width = 1600, int height = 900)
        {
            EditorSceneManager.OpenScene(Scene, OpenSceneMode.Single);
            // Outside Temp: Unity empties Temp when it closes, and the "before" set was lost that way.
            string dir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Review", label);
            Directory.CreateDirectory(dir);

            var config = AssetDatabase.LoadAssetAtPath<GameConfig>("Assets/_Game/Data/GameConfig.asset");
            var stats = new StatSheet();
            foreach (var b in config.baseStats) stats.SetBase(b.stat, b.value);
            var generator = Object.FindFirstObjectByType<GraveyardGenerator>();
            generator.Generate(config, stats, new RunRng(12345).ForNight(1));

            var playerCam = Object.FindFirstObjectByType<Gameplay.Player.FirstPersonMotor>().GetComponentInChildren<Camera>();
            var cam = Object.Instantiate(playerCam.gameObject).GetComponent<Camera>();
            foreach (var c in cam.GetComponentsInChildren<Transform>(true))
                if (c != cam.transform) c.gameObject.SetActive(false); // no held tools in review shots
            cam.transform.SetParent(null);
            cam.farClipPlane = 400f;

            void Shot(string name, Vector3 pos, Vector3 at)
            {
                cam.transform.position = pos;
                cam.transform.LookAt(at);
                var rt = new RenderTexture(width, height, 24);
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                tex.Apply();
                File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
                RenderTexture.active = null;
                cam.targetTexture = null;
                Object.DestroyImmediate(rt);
                Object.DestroyImmediate(tex);
            }

            var eye = Vector3.up * 1.6f;
            var stairTop = GameObject.Find("StairTop").transform.position;
            var portal = Object.FindFirstObjectByType<Portal>().transform.position;
            // 1 Coming up the stairs: the first view of every night.
            Shot("1_stairtop", stairTop + eye, stairTop + eye + new Vector3(0f, 1f, 20f));
            // 2 Standing among the graves, looking across the yard at an angle (ground, dressing, sky).
            Shot("2_yard_eye", stairTop + new Vector3(-9f, 1.6f, 8f), stairTop + new Vector3(10f, 1.2f, 22f));
            // 3 Looking down at the ground at your feet (the grass and dirt up close).
            Shot("3_ground_close", stairTop + new Vector3(5.5f, 1.6f, 4f), stairTop + new Vector3(6.5f, 0f, 8.5f));
            // 4 The portal from the yard.
            Shot("4_portal", portal + new Vector3(3f, 2.4f, -11f), portal + new Vector3(0f, 4.2f, 2f));
            // 5 Looking up: the sky over the wall.
            Shot("5_sky", stairTop + eye, stairTop + eye + new Vector3(-6f, 9f, 20f));
            // 6 Back toward the crypt from near the portal.
            Shot("6_crypt", portal + new Vector3(-4f, 1.7f, -4f), stairTop + new Vector3(0f, 2.5f, 0f));
            // 7 The whole yard from above.
            Shot("7_overview", new Vector3(-24f, 26f, -34f), new Vector3(0f, 0f, -1f));
            // 8 With every district open: the map from the yard's edge.
            Object.DestroyImmediate(cam.gameObject);

            // Fresh scene for the map shots, every district open before the night is generated (generating twice
            // in edit mode leaves the first night's graves behind).
            EditorSceneManager.OpenScene(Scene, OpenSceneMode.Single);
            generator = Object.FindFirstObjectByType<GraveyardGenerator>();
            var map = generator.GetComponent<Gameplay.Districts.DistrictMap>();
            if (map != null && map.Count > 0)
            {
                map.UnlockAll();
                map.ApplyActive();
                generator.Generate(config, stats, new RunRng(12345).ForNight(1));
                playerCam = Object.FindFirstObjectByType<Gameplay.Player.FirstPersonMotor>().GetComponentInChildren<Camera>();
                cam = Object.Instantiate(playerCam.gameObject).GetComponent<Camera>();
                foreach (var c in cam.GetComponentsInChildren<Transform>(true))
                    if (c != cam.transform) c.gameObject.SetActive(false);
                cam.transform.SetParent(null);
                cam.farClipPlane = 400f;
                Shot("8_districts", new Vector3(-14f, 2.2f, -18f), new Vector3(-40f, 1f, -30f));
                Shot("9_map_high", new Vector3(0f, 40f, -55f), new Vector3(0f, 0f, -10f));
                // The passages that open in the fence when a neighbouring district is bought (2026-11-18).
                Shot("10_passage_west", new Vector3(-8f, 1.7f, -10f), new Vector3(-30f, 1.2f, -10f));
                Shot("11_passage_east", new Vector3(8f, 1.7f, 10f), new Vector3(30f, 1.2f, 10f));
                Object.DestroyImmediate(cam.gameObject);
            }

            EditorSceneManager.OpenScene(Scene, OpenSceneMode.Single); // drop the edit-mode night
            SmelterSetup.CaptureInto(dir); // smelter idle and burning, same pass
            Debug.Log($"[VisualReview] shots in {Path.GetFullPath(dir)}");
            return Path.GetFullPath(dir);
        }
    }
}
