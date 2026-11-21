
using System.IO;
using GraveyardShift.Core.Rng;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Progression;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace GraveyardShift.EditorTools
{
    /// <summary>
    /// Review shots for the owner's first playtest (2026-11-20): a dug grave seen from a standing player about 2 m
    /// away (the pit read pitch black), and loose loot on the lawn at 3, 8 and 14 m at night (hard to see). Rendered
    /// like <see cref="VisualReview"/> (a copy of the player camera, edit-mode night 1), but with the player's lantern
    /// light kept on, since that is how a player sees the pit. Run at the end of every <see cref="VisualReview.Capture"/>.
    /// </summary>
    public static class PlaytestShots
    {
        const string Scene = "Assets/_Game/Scenes/Graveyard.unity";

        /// <summary>
        /// Just these shots, on the scene as built: Unity.exe -batchmode -projectPath &lt;game&gt; -executeMethod
        /// GraveyardShift.EditorTools.PlaytestShots.BatchCapture -reviewLabel &lt;label&gt; -quit (writes Review/&lt;label&gt;).
        /// </summary>
        public static void BatchCapture()
        {
            string label = "playtest";
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == "-reviewLabel") label = args[i + 1];
            CaptureInto(Path.Combine(Path.GetDirectoryName(Application.dataPath), "Review", label));
        }

        public static void CaptureInto(string dir)
        {
            Directory.CreateDirectory(dir);
            EditorSceneManager.OpenScene(Scene, OpenSceneMode.Single);
            LootPickup.ReleaseAllLoose();
            var config = AssetDatabase.LoadAssetAtPath<GameConfig>("Assets/_Game/Data/GameConfig.asset");
            var stats = new StatSheet();
            foreach (var b in config.baseStats) stats.SetBase(b.stat, b.value);
            var generator = Object.FindFirstObjectByType<GraveyardGenerator>();
            generator.Generate(config, stats, new RunRng(12345).ForNight(1));

            var cam = PlayerCamera();
            var stairTop = GameObject.Find("StairTop").transform.position;

            // ── The pit: the grave nearest the stair top, dug out, its loot lying on the floor. ──
            Grave grave = null;
            float best = float.MaxValue;
            foreach (var g in Object.FindObjectsByType<Grave>(FindObjectsSortMode.None))
            {
                float d = (g.transform.position - stairTop).sqrMagnitude;
                if (d < best) { best = d; grave = g; }
            }
            Shot(cam, Path.Combine(dir, "warmup.png"), stairTop + Vector3.up * 1.6f, stairTop + new Vector3(0f, 1f, 10f));
            File.Delete(Path.Combine(dir, "warmup.png")); // the first render comes out washed out
            if (grave != null)
            {
                grave.ApplyDig(1000f, 1f);
                grave.ApplyDig(1000f, 1f);
                var pit = grave.transform.TransformPoint(new Vector3(0f, -grave.PitDepth, 0.3f));
                // Standing at the grave's foot end, about 2 m from the pit's middle, looking down into it.
                var foot = grave.transform.TransformDirection(Vector3.forward);
                foot.y = 0f;
                foot.Normalize();
                var eye = new Vector3(pit.x, grave.transform.position.y + 1.6f, pit.z) + foot * 2f;
                Prepare(null, eye);
                Shot(cam, Path.Combine(dir, "pit_dug.png"), eye, pit + Vector3.up * 0.2f);
                // From the side, a step further back.
                var side = grave.transform.TransformDirection(Vector3.right);
                side.y = 0f;
                Shot(cam, Path.Combine(dir, "pit_dug_side.png"), new Vector3(pit.x, grave.transform.position.y + 1.6f, pit.z) + side.normalized * 2.6f, pit + Vector3.up * 0.2f);
                var inPit = InPit(grave);
                if (inPit != null)
                {
                    Prepare(inPit, eye);
                    Shot(cam, Path.Combine(dir, "pit_dug_focus.png"), eye, pit + Vector3.up * 0.2f);
                }
            }

            // ── The field: a bone and a coin side by side at 3, 8 and 14 m, on open lawn south of the graves. ──
            var bones = AssetDatabase.LoadAssetAtPath<LootDef>("Assets/_Game/Data/Loot/Loot_Bones.asset");
            var coin = AssetDatabase.LoadAssetAtPath<LootDef>("Assets/_Game/Data/Loot/Loot_Coin.asset");
            var origin = stairTop + new Vector3(-5f, 0f, 0f);
            LootPickup near = null;
            foreach (float d in new[] { 3f, 8f, 14f })
            {
                var a = Lying(bones, origin + new Vector3(-0.3f, 0.05f, d));
                Lying(coin, origin + new Vector3(0.35f, 0.05f, d));
                if (d == 3f) near = a;
            }
            var fieldEye = origin + Vector3.up * 1.6f;
            var fieldAt = origin + new Vector3(0f, 0.2f, 9f);
            Prepare(null, fieldEye);
            Shot(cam, Path.Combine(dir, "loot_field.png"), fieldEye, fieldAt);
            Prepare(near, fieldEye);
            Shot(cam, Path.Combine(dir, "loot_field_focus.png"), fieldEye, fieldAt);

            LootPickup.ReleaseAllLoose();
            Object.DestroyImmediate(cam.gameObject);
            EditorSceneManager.OpenScene(Scene, OpenSceneMode.Single); // drop the edit-mode night
            Debug.Log($"[PlaytestShots] shots in {Path.GetFullPath(dir)}");
        }

        /// <summary>Loose loot lying still where it is (as dug-out loot does), collectable.</summary>
        static LootPickup Lying(LootDef def, Vector3 at)
        {
            if (def == null) return null;
            var p = LootPickup.SpawnBuried(new LootItem(def), at, Quaternion.Euler(0f, at.x * 37f, 0f));
            p.Unbury();
            return p;
        }

        static LootPickup InPit(Grave grave)
        {
            foreach (var p in LootPickup.Loose)
                if (p.transform.position.y < grave.transform.position.y - 0.2f) return p;
            return null;
        }

        /// <summary>Hook for the loot cue: what the crosshair is on, and the cue state of every loose item.</summary>
        static void Prepare(LootPickup focused, Vector3 eye)
        {
            foreach (var p in LootPickup.Loose) p.RefreshCue(focused);
            // Particles don't run in edit mode: emit and simulate 3 s of glints by hand.
            var glints = Object.FindFirstObjectByType<LootGlints>();
            if (glints == null || glints.System == null) return;
            var ps = glints.System;
            ps.Simulate(0f, true, true, false);
            const float dt = 0.05f;
            for (int i = 0; i < 60; i++)
            {
                glints.Step(dt, focused, eye);
                ps.Simulate(dt, true, false, false);
            }
        }

        /// <summary>A copy of the player camera with its props hidden but its lantern light on.</summary>
        static Camera PlayerCamera()
        {
            var playerCam = Object.FindFirstObjectByType<Gameplay.Player.FirstPersonMotor>().GetComponentInChildren<Camera>();
            var cam = Object.Instantiate(playerCam.gameObject).GetComponent<Camera>();
            foreach (var c in cam.GetComponentsInChildren<Transform>(true))
                if (c != cam.transform) c.gameObject.SetActive(false);
            foreach (var l in cam.GetComponentsInChildren<Light>(true))
            {
                for (var t = l.transform; t != null && t != cam.transform; t = t.parent) t.gameObject.SetActive(true);
                foreach (var r in l.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            }
            cam.transform.SetParent(null);
            cam.farClipPlane = 400f;
            return cam;
        }

        static void Shot(Camera cam, string file, Vector3 pos, Vector3 at, int width = 1600, int height = 900)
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
            File.WriteAllBytes(file, tex.EncodeToPNG());
            RenderTexture.active = null;
            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
        }
    }
}
