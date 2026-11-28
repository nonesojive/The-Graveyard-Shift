using System.Collections.Generic;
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
    /// Review shots of the mines' ore art (ore wave 1, 2026-11-27: KayKit rock piles and iron nuggets) in the built
    /// scene at night, every district open, night 1 generated in edit mode: an Iron Vein, a Rich Iron Vein, both in a
    /// mine, a skeleton miner posed mid-swing at a vein, and an ore drop lying beside an ingot (plain and with the loot
    /// cue). The player's lantern light comes along with the camera, as in play. Nothing is saved.
    /// Batch: -executeMethod GraveyardShift.EditorTools.OreReview.BatchCapture [-reviewOut &lt;folder&gt;] [-reviewPrefix after_] -quit
    /// (default <c>Review/ore_options/</c>, files <c>after_*.png</c>).
    /// </summary>
    public static class OreReview
    {
        const string Scene = "Assets/_Game/Scenes/Graveyard.unity";

        public static void BatchCapture()
        {
            string dir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Review", "ore_options");
            string prefix = "after_";
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-reviewOut") dir = args[i + 1];
                if (args[i] == "-reviewPrefix") prefix = args[i + 1];
            }
            CaptureInto(dir, prefix);
        }

        public static void CaptureInto(string dir, string prefix)
        {
            Directory.CreateDirectory(dir);
            EditorSceneManager.OpenScene(Scene, OpenSceneMode.Single);
            var config = AssetDatabase.LoadAssetAtPath<GameConfig>("Assets/_Game/Data/GameConfig.asset");
            var stats = new StatSheet();
            foreach (var b in config.baseStats) stats.SetBase(b.stat, b.value);
            var generator = Object.FindFirstObjectByType<GraveyardGenerator>();
            var map = generator.GetComponent<Gameplay.Districts.DistrictMap>();
            map.UnlockAll();
            map.ApplyActive();
            generator.Generate(config, stats, new RunRng(12345).ForNight(1));

            Transform vein = null, rich = null;
            var veins = new List<Transform>();
            foreach (var b in Object.FindObjectsByType<Breakable>(FindObjectsInactive.Exclude, FindObjectsSortMode.InstanceID))
            {
                string n = b.gameObject.name; // the spawner names nodes by display name
                if (n == "Rich Iron Vein") { if (rich == null || Closer(b.transform, rich)) rich = b.transform; }
                else if (n == "Iron Vein") { veins.Add(b.transform); if (vein == null || Closer(b.transform, vein)) vein = b.transform; }
            }
            if (vein == null || rich == null) { Debug.LogError("[OreReview] no iron vein / rich vein generated"); return; }

            var playerCam = Object.FindFirstObjectByType<Gameplay.Player.FirstPersonMotor>().GetComponentInChildren<Camera>();
            var cam = Object.Instantiate(playerCam.gameObject).GetComponent<Camera>();
            foreach (var c in cam.GetComponentsInChildren<Transform>(true))
                if (c != cam.transform) c.gameObject.SetActive(false);
            cam.transform.SetParent(null);
            cam.farClipPlane = 400f;
            // The hand lantern's light, at its place relative to the camera (it lights everything near the player).
            foreach (var l in playerCam.GetComponentsInChildren<Light>(true))
            {
                var go = new GameObject("LanternLight");
                go.transform.SetParent(cam.transform, false);
                go.transform.localPosition = playerCam.transform.InverseTransformPoint(l.transform.position);
                go.transform.localRotation = Quaternion.Inverse(playerCam.transform.rotation) * l.transform.rotation;
                EditorUtility.CopySerialized(l, go.AddComponent<Light>());
            }
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (l.transform.position.y < -1.5f) l.enabled = false; // night: the workshop light is off above ground

            Shot(cam, dir, prefix + "warmup", Eye(vein, 3f), vein.position + Vector3.up * 0.5f);
            File.Delete(Path.Combine(dir, prefix + "warmup.png"));
            Shot(cam, dir, prefix + "iron_vein", Eye(vein, 3f), vein.position + Vector3.up * 0.45f);
            Shot(cam, dir, prefix + "rich_vein", Eye(rich, 3.6f), rich.position + Vector3.up * 0.6f);
            var mid = (vein.position + rich.position) * 0.5f;
            Shot(cam, dir, prefix + "mine_both", Eye(vein, 8f, mid) + Vector3.up * 1.2f, mid + Vector3.up * 0.4f);

            // A skeleton miner mid-swing at the iron vein: the minion prefab, its pick shown, the Mine state sampled.
            var minionPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Art/Prefabs/Game/PF_Minion.prefab");
            if (minionPrefab != null)
            {
                var toCam = Flat(Eye(vein, 3f) - vein.position).normalized;
                var side = Vector3.Cross(Vector3.up, toCam);
                var at = vein.position + side * 1.45f + toCam * 0.3f;
                var miner = (GameObject)PrefabUtility.InstantiatePrefab(minionPrefab);
                miner.transform.SetPositionAndRotation(at, Quaternion.LookRotation(Flat(vein.position - at)));
                foreach (var mb in miner.GetComponentsInChildren<MonoBehaviour>(true))
                    mb.enabled = false; // brain, animator driver, carry: posed by hand below
                var agent = miner.GetComponent<UnityEngine.AI.NavMeshAgent>();
                if (agent != null) agent.enabled = false;
                var anim = miner.GetComponentInChildren<Gameplay.Minions.MinionAnimator>(true);
                if (anim != null)
                {
                    var so = new SerializedObject(anim);
                    foreach (var f in new[] { "digTool", "axeTool", "pickTool", "hammerTool" })
                    {
                        var go = so.FindProperty(f).objectReferenceValue as GameObject;
                        if (go != null) go.SetActive(f == "pickTool");
                    }
                }
                var animator = miner.GetComponentInChildren<Animator>();
                // The controller's Mine state plays KayKit's Pickaxing: sample it mid-swing (Animator.Play does not
                // evaluate in edit mode).
                AnimationClip clip = null;
                foreach (var c in animator.runtimeAnimatorController.animationClips)
                    if (c.name == "Pickaxing") clip = c;
                bool sampling = clip != null;
                if (sampling)
                {
                    AnimationMode.StartAnimationMode();
                    AnimationMode.BeginSampling();
                    AnimationMode.SampleAnimationClip(animator.gameObject, clip, clip.length * 0.42f);
                    AnimationMode.EndSampling();
                }
                else Debug.LogWarning("[OreReview] no Pickaxing clip on the minion's controller");
                Shot(cam, dir, prefix + "miner", Eye(vein, 3.4f) + side * 0.6f, (vein.position + at) * 0.5f + Vector3.up * 0.6f);
                if (sampling) AnimationMode.StopAnimationMode();
                Object.DestroyImmediate(miner);
            }

            // The ore drop lying beside an ingot on open ground in front of the vein, resting and free.
            var ore = AssetDatabase.LoadAssetAtPath<LootDef>("Assets/_Game/Data/Loot/Loot_IronOre.asset");
            var ingot = AssetDatabase.LoadAssetAtPath<LootDef>("Assets/_Game/Data/Loot/Loot_IronIngot.asset");
            var dirOut = Flat(Eye(vein, 3f) - vein.position).normalized;
            var spot = vein.position + dirOut * 1.6f;
            var across = Vector3.Cross(Vector3.up, dirOut);
            var a = LootPickup.SpawnBuried(new Gameplay.Progression.LootItem(ore), spot - across * 0.3f, Quaternion.Euler(0f, 20f, 0f));
            var b2 = LootPickup.SpawnBuried(new Gameplay.Progression.LootItem(ingot), spot + across * 0.3f, Quaternion.Euler(0f, 70f, 0f));
            a.Unbury(); b2.Unbury();
            var eye = spot + dirOut * 1.5f + Vector3.up * 1.5f;
            Shot(cam, dir, prefix + "ore_and_ingot", eye, spot + Vector3.up * 0.1f);
            a.RefreshCue(null); b2.RefreshCue(null);
            Debug.Log($"[OreReview] cue ore {a.Cue}, ingot {b2.Cue}");
            Shot(cam, dir, prefix + "ore_and_ingot_cue", eye, spot + Vector3.up * 0.1f);
            Shot(cam, dir, prefix + "ore_and_ingot_far", spot + dirOut * 4.5f + Vector3.up * 1.6f, spot + Vector3.up * 0.1f);
            LootPickup.Release(a); LootPickup.Release(b2);

            Object.DestroyImmediate(cam.gameObject);
            EditorSceneManager.OpenScene(Scene, OpenSceneMode.Single); // drop the edit-mode night
            Debug.Log($"[OreReview] shots in {Path.GetFullPath(dir)}");
        }

        /// <summary>Closer to the yard (the origin): the shots look from the yard side, into the mine.</summary>
        static bool Closer(Transform a, Transform b) => a.position.sqrMagnitude < b.position.sqrMagnitude;

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        /// <summary>Eye height, <paramref name="distance"/> from <paramref name="node"/> on the yard's side of it.</summary>
        static Vector3 Eye(Transform node, float distance, Vector3? from = null)
        {
            var p = from ?? node.position;
            var dir = Flat(-p).normalized;
            if (dir.sqrMagnitude < 0.01f) dir = Vector3.back;
            return p + dir * distance + Vector3.up * 1.6f;
        }

        static void Shot(Camera cam, string dir, string name, Vector3 pos, Vector3 at, int width = 1600, int height = 900)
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
    }
}
