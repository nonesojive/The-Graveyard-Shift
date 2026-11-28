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

        /// <summary>
        /// The two passages beside the crypt into the Potter's Field and the breakable headstones (owner's playtest,
        /// 2026-11-27): -executeMethod GraveyardShift.EditorTools.VisualReview.BatchPassageShots -quit renders
        /// Review/passages/ from the built scene (no rebuild), with only the Potter's Field open and a tier-2 night.
        /// </summary>
        public static void BatchPassageShots() => CapturePassages("passages");

        public static string CapturePassages(string label, int width = 1600, int height = 900)
        {
            EditorSceneManager.OpenScene(Scene, OpenSceneMode.Single);
            string dir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Review", label);
            Directory.CreateDirectory(dir);
            var config = AssetDatabase.LoadAssetAtPath<GameConfig>("Assets/_Game/Data/GameConfig.asset");
            var stats = new StatSheet();
            foreach (var b in config.baseStats) stats.SetBase(b.stat, b.value);
            stats.SetBase(Core.Stats.StatId.GraveTier, 2f); // plain graves and family plots: headstones
            stats.SetBase(Core.Stats.StatId.PlotCount, 12f);
            var generator = Object.FindFirstObjectByType<GraveyardGenerator>();
            var map = generator.GetComponent<Gameplay.Districts.DistrictMap>();
            DistrictDef potters = null;
            foreach (var p in map.Placements) if (p?.def != null && p.def.name == "District_PottersField") potters = p.def;
            map.SetUnlocked(potters, true);
            map.ApplyActive();
            generator.Generate(config, stats, new RunRng(12345).ForNight(1));

            var playerCam = Object.FindFirstObjectByType<Gameplay.Player.FirstPersonMotor>().GetComponentInChildren<Camera>();
            var cam = Object.Instantiate(playerCam.gameObject).GetComponent<Camera>();
            foreach (var c in cam.GetComponentsInChildren<Transform>(true))
                if (c != cam.transform) c.gameObject.SetActive(false);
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
            var root = map.transform;
            Vector3 W(float x, float y, float z) => root.TransformPoint(new Vector3(x, y, z));
            float o = Gameplay.Districts.DistrictMap.DefaultBesideOffset;
            // From the yard, walking south toward each passage beside the crypt.
            Shot("10_passage_crypt_west", W(-o + 2.5f, 1.7f, -11f), W(-o, 1.0f, -26f));
            Shot("10_passage_crypt_east", W(o - 2.5f, 1.7f, -11f), W(o, 1.0f, -26f));
            // From the Potter's Field, back toward the crypt with both passages either side of it.
            Shot("10_passage_crypt_from_potters", W(0f, 3.2f, -36f), W(0f, 1.5f, -18f));
            // From above: the crypt, the stairwell, the two gaps and the paths into the Potter's Field.
            Shot("10_passage_crypt_high", W(0f, 26f, -44f), W(0f, 0f, -20f));

            // The headstones: a plain grave's whole, then broken (the cracked stump left, the stone gone).
            Grave plain = null;
            // A yard one, nearest the portal (the open middle of the yard, nothing in front of its stone).
            foreach (var g in Object.FindObjectsByType<Grave>(FindObjectsSortMode.None))
                if (g.Type != null && g.Type.name == "Grave_Plain" && g.Marker != null && g.Marker.BrokenVisual != null
                    && root.InverseTransformPoint(g.transform.position).z > -15f
                    && (plain == null || g.transform.position.z > plain.transform.position.z)) plain = g;
            if (plain != null)
            {
                var stone = plain.Marker.transform.position;
                var toward = (plain.transform.position - stone).normalized; // from the headstone over its grave
                var eyeAt = stone - toward * 3.2f + Vector3.up * 1.5f + Vector3.Cross(Vector3.up, toward) * 1.2f;
                Shot("14_headstone_whole", eyeAt, stone + Vector3.up * 0.5f);
                plain.Marker.ApplyWork(plain.Type.markerWork, 1f); // edit mode: the shrink doesn't run, so hide it by hand
                plain.Marker.gameObject.SetActive(false);
                Shot("14_headstone_broken", eyeAt, stone + Vector3.up * 0.3f);
            }
            else Debug.LogWarning("[VisualReview] no plain grave with a breakable headstone to shoot");
            Object.DestroyImmediate(cam.gameObject);
            EditorSceneManager.OpenScene(Scene, OpenSceneMode.Single); // drop the edit-mode night
            Debug.Log($"[VisualReview] passage shots in {Path.GetFullPath(dir)}");
            return Path.GetFullPath(dir);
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
            // 7c / 7d The crypt behind the portal (playtest 2026-11-23): its roof from a yard corner, and its back from the Waiting List.
            Shot("7c_crypt_roof", new Vector3(-13f, 9f, 4f), new Vector3(0f, 10f, 24f));
            Shot("7d_crypt_back", new Vector3(14f, 5f, 44f), new Vector3(0f, 6f, 24f));
            Shot("7e_crypt_full", new Vector3(-24f, 19f, 9f), new Vector3(0f, 6f, 24f));
            // 8b / 10b The same views as 8 and 10 with every district still locked, as a new run sees them over the fence
            // (pass 18: locked districts read as dormant meadow with a few fallen markers, not turned earth).
            var lockedMap = generator.GetComponent<Gameplay.Districts.DistrictMap>();
            if (lockedMap != null && lockedMap.Count > 0)
            {
                lockedMap.ApplyActive();
                Shot("8b_districts_locked", new Vector3(-14f, 2.2f, -18f), new Vector3(-40f, 1f, -30f));
                Shot("10b_passage_west_locked", new Vector3(-8f, 1.7f, -10f), new Vector3(-30f, 1.2f, -10f));
                // 12 A dormant marker up close, from 7 m off toward the yard (its district's first marker).
                foreach (var p in lockedMap.Placements)
                {
                    var dormant = p?.instance != null ? p.instance.transform.Find(Gameplay.Districts.DistrictMap.DormantName) : null;
                    var mf = dormant != null ? dormant.GetComponentInChildren<MeshFilter>() : null;
                    if (mf == null || mf.sharedMesh == null || mf.sharedMesh.vertexCount == 0) continue;
                    var at = mf.transform.TransformPoint(mf.sharedMesh.vertices[0]);
                    var toYard = (new Vector3(0f, at.y, 0f) - at).normalized;
                    Shot("12_dormant_marker", at + toYard * 7f + Vector3.up * 1.7f, at + Vector3.up * 0.1f);
                    break;
                }
                // 13 / 13b Every other district open (final fix wave): the fence between an open and a locked district,
                // and the map from high up, where the ground map's district index used to be averaged across fences and
                // through its mipmaps (worn bands over locked land, wrong districts' wear in the distance).
                var places = lockedMap.Placements;
                for (int i = 0; i < places.Count; i++)
                    if (places[i]?.def != null) lockedMap.SetUnlocked(places[i].def, i % 2 == 0);
                lockedMap.ApplyActive();
                bool fence = false;
                for (int i = 0; i < places.Count && !fence; i += 2)
                for (int j = 1; j < places.Count && !fence; j += 2)
                    foreach (var a in Gameplay.Districts.DistrictMap.CellsOf(places[i]))
                    {
                        foreach (var b in Gameplay.Districts.DistrictMap.CellsOf(places[j]))
                        {
                            if (System.Math.Abs(a.X - b.X) + System.Math.Abs(a.Z - b.Z) != 1) continue;
                            var (ax, az) = Core.Map.DistrictGrid.Centre(a);
                            var (bx, bz) = Core.Map.DistrictGrid.Centre(b);
                            var ca = lockedMap.transform.TransformPoint(new Vector3(ax, 0f, az));
                            var cb = lockedMap.transform.TransformPoint(new Vector3(bx, 0f, bz));
                            var edge = (ca + cb) * 0.5f;
                            var into = (cb - ca).normalized;
                            var side = Vector3.Cross(Vector3.up, into);
                            Shot("13_fence_open_locked", edge - into * 7f + side * 6f + Vector3.up * 3.2f, edge + into * 6f - side * 2f);
                            Debug.Log($"[VisualReview] 13_fence_open_locked: open {places[i].def.name} {a} looking into locked {places[j].def.name} {b}");
                            fence = true;
                            break;
                        }
                        if (fence) break;
                    }
                Shot("13b_map_mixed", new Vector3(0f, 40f, -55f), new Vector3(0f, 0f, -10f));
            }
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
            CoffinBenchSetup.CaptureInto(dir); // the coffin bench idle, built and working (Coffin Contract)
            PlaytestShots.CaptureInto(dir); // the dug pit and loose loot at night (playtest fixes, 2026-11-20)
            Debug.Log($"[VisualReview] shots in {Path.GetFullPath(dir)}");
            return Path.GetFullPath(dir);
        }
    }
}
