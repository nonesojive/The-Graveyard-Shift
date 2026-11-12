// AssetForge 0.1.0. Do not edit; rerun: forge install-unity
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace AssetForge.Editor
{
    /// <summary>
    /// Renders prefabs to PNG under the project's own shaders, so a result can be judged without
    /// opening the editor. For every ArtPipeline/assets/*/export/preview_request.json newer than
    /// its preview_result.json: the listed prefabs stand side by side in a private preview scene
    /// (the user's open scene is never touched) and each shot is rendered, optionally with an
    /// animation clip sampled at a point in its length.
    /// Headless: -executeMethod AssetForge.Editor.Preview.RenderPending
    /// </summary>
    public static class Preview
    {
        [Serializable]
        class Shot
        {
            public string name;
            public string clip;   // clip name, or empty for the rest pose
            public float at;      // 0..1 through the clip
        }

        [Serializable]
        class Request
        {
            public string[] prefabs;
            public Shot[] shots;
            public string out_dir;
            public int width = 1280;
            public int height = 720;
        }

        [Serializable]
        class Result
        {
            public bool ok;
            public List<string> images = new List<string>();
            public List<string> sampled = new List<string>();
            public List<string> errors = new List<string>();
        }

        [MenuItem("AssetForge/Render Previews")]
        public static void RenderPending()
        {
            var projectRoot = Directory.GetParent(Application.dataPath).FullName;
            var assetsDir = Path.Combine(projectRoot, "ArtPipeline", "assets");
            if (!Directory.Exists(assetsDir)) return;
            AssetDatabase.Refresh();
            foreach (var dir in Directory.GetDirectories(assetsDir))
            {
                var requestPath = Path.Combine(dir, "export", "preview_request.json");
                var resultPath = Path.Combine(dir, "export", "preview_result.json");
                if (!File.Exists(requestPath)) continue;
                if (File.Exists(resultPath) && File.GetLastWriteTimeUtc(resultPath) >= File.GetLastWriteTimeUtc(requestPath)) continue;

                var result = new Result();
                try
                {
                    Render(JsonUtility.FromJson<Request>(File.ReadAllText(requestPath)), result);
                }
                catch (Exception e)
                {
                    result.errors.Add(e.GetType().Name + ": " + e.Message);
                }
                result.ok = result.errors.Count == 0 && result.images.Count > 0;
                File.WriteAllText(resultPath, JsonUtility.ToJson(result, true));
                foreach (var error in result.errors) Debug.LogError("[AssetForge] preview " + Path.GetFileName(dir) + ": " + error);
            }
        }

        static void Render(Request request, Result result)
        {
            var scene = EditorSceneManager.NewPreviewScene();
            RenderTexture target = null;
            try
            {
                // Line the prefabs up along X, each standing on the ground.
                var instances = new List<GameObject>();
                float cursor = 0f;
                var all = new Bounds();
                bool any = false;
                foreach (var path in request.prefabs ?? new string[0])
                {
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    if (prefab == null)
                    {
                        result.errors.Add("prefab not found: " + path);
                        continue;
                    }
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                    var b = BoundsOf(go);
                    go.transform.position = new Vector3(cursor + b.extents.x - b.center.x, 0f, 0f);
                    cursor += b.size.x + Mathf.Max(0.15f, b.size.x * 0.25f);
                    b = BoundsOf(go);
                    if (any) all.Encapsulate(b); else { all = b; any = true; }
                    instances.Add(go);
                    // Several poses are rendered within one editor frame; without this the skin
                    // keeps the first pose and every later shot shows it again.
                    foreach (var skin in go.GetComponentsInChildren<SkinnedMeshRenderer>())
                        skin.forceMatrixRecalculationPerRender = true;
                }
                if (!any) return;

                AddLight(scene, new Vector3(50f, 150f, 0f), 1.1f);
                AddLight(scene, new Vector3(20f, -40f, 0f), 0.5f);

                var camGo = new GameObject("ForgePreviewCamera");
                EditorSceneManager.MoveGameObjectToScene(camGo, scene);
                var cam = camGo.AddComponent<Camera>();
                cam.scene = scene;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.2f, 0.22f, 0.27f);
                cam.fieldOfView = 30f;
                cam.nearClipPlane = 0.05f;
                cam.farClipPlane = 200f;
                // Characters face +Z, so the camera stands in front, a little to the side and above.
                var direction = new Vector3(0.45f, 0.3f, 1f).normalized;
                float radius = Mathf.Max(all.extents.magnitude, 0.25f);
                float aspect = (float)request.width / request.height;
                float fit = Mathf.Min(1f, aspect);
                float distance = radius / (Mathf.Sin(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * fit) * 1.05f;
                camGo.transform.position = all.center + direction * distance;
                camGo.transform.LookAt(all.center);

                target = new RenderTexture(request.width, request.height, 24, RenderTextureFormat.ARGB32);
                cam.targetTexture = target;
                Directory.CreateDirectory(request.out_dir);

                foreach (var shot in request.shots ?? new Shot[0])
                {
                    bool sampled = false;
                    if (!string.IsNullOrEmpty(shot.clip))
                    {
                        foreach (var go in instances)
                        {
                            var animator = go.GetComponentInChildren<Animator>();
                            var clip = FindClip(animator, shot.clip);
                            if (clip == null) continue;
                            // Humanoid clips are retargeted through the Animator's avatar.
                            clip.SampleAnimation(animator.gameObject, Mathf.Clamp01(shot.at) * clip.length);
                            var thigh = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
                            result.sampled.Add(shot.name + " <- " + clip.name + " @ "
                                + (Mathf.Clamp01(shot.at) * clip.length).ToString("0.00") + "s of " + clip.length.ToString("0.00")
                                + "s; left thigh " + (thigh != null ? thigh.localEulerAngles.ToString("0") : "?"));
                            sampled = true;
                        }
                        if (!sampled) result.errors.Add("no prefab in this preview has a clip named " + shot.clip);
                    }
                    cam.Render();
                    var previous = RenderTexture.active;
                    RenderTexture.active = target;
                    var image = new Texture2D(request.width, request.height, TextureFormat.RGB24, false);
                    image.ReadPixels(new Rect(0, 0, request.width, request.height), 0, 0);
                    image.Apply();
                    RenderTexture.active = previous;
                    var file = Path.Combine(request.out_dir, shot.name + ".png");
                    File.WriteAllBytes(file, image.EncodeToPNG());
                    UnityEngine.Object.DestroyImmediate(image);
                    result.images.Add(file);
                }
            }
            finally
            {
                if (target != null) target.Release();
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        static AnimationClip FindClip(Animator animator, string name)
        {
            if (animator == null || animator.runtimeAnimatorController == null) return null;
            return animator.runtimeAnimatorController.animationClips
                .FirstOrDefault(c => c.name == name || c.name.EndsWith("|" + name));
        }

        static Bounds BoundsOf(GameObject go)
        {
            var renderers = go.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return new Bounds(go.transform.position, Vector3.one * 0.5f);
            var b = renderers[0].bounds;
            foreach (var r in renderers) b.Encapsulate(r.bounds);
            return b;
        }

        static void AddLight(UnityEngine.SceneManagement.Scene scene, Vector3 euler, float intensity)
        {
            var go = new GameObject("ForgePreviewLight");
            EditorSceneManager.MoveGameObjectToScene(go, scene);
            var light = go.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = intensity;
            go.transform.rotation = Quaternion.Euler(euler);
        }
    }
}
