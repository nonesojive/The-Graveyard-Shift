using System.IO;
using GraveyardShift.Core.Economy;
using GraveyardShift.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace GraveyardShift.EditorTools
{
    /// <summary>
    /// Renders the three resource icons (owner's night-6 playtest, 2026-11-21: icons instead of "Power / Metal / Wood")
    /// from the forge models: PF_Res_Gem (Power), PF_Res_IronBar (Metal), PF_Res_WoodLog (Wood), each in its own
    /// Toon material with the outline, three-quarter view, on a transparent background, no fog. An offscreen camera in a
    /// preview scene (the prefabs are never edited, the instances are thrown away), rendered at 4x and box-filtered down
    /// to 128 px. Writes Art/Textures/UI/T_Icon_*.png and Data/UI/ResourceIcons.asset (a <see cref="ResourceIconSet"/>).
    /// Menu Graveyard Shift/Art/Render Resource Icons; the scene build runs it too, so a rebuild regenerates them.
    /// </summary>
    public static class ResourceIcons
    {
        public const string AssetPath = "Assets/_Game/Data/UI/ResourceIcons.asset";
        const string TextureFolder = "Assets/_Game/Art/Textures/UI";
        const string PrefabFolder = "Assets/_Game/Art/Prefabs";
        public const int Size = 128;
        const int Supersample = 4;

        static readonly (Resource res, string prefab, string file, Vector3 euler)[] Icons =
        {
            // Model rotations before the fixed camera: the gem stands up, the bar and the log lie across the view.
            (Resource.Power, "PF_Res_Gem", "T_Icon_Power", new Vector3(0f, 20f, 0f)),
            (Resource.Metal, "PF_Res_IronBar", "T_Icon_Metal", new Vector3(0f, 0f, 0f)),
            (Resource.Wood, "PF_Res_WoodLog", "T_Icon_Wood", new Vector3(0f, 0f, 0f)),
        };

        [MenuItem("Graveyard Shift/Art/Render Resource Icons")]
        public static ResourceIconSet Render()
        {
            EnsureFolder(TextureFolder);
            EnsureFolder("Assets/_Game/Data/UI");
            var set = AssetDatabase.LoadAssetAtPath<ResourceIconSet>(AssetPath);
            if (set == null)
            {
                set = ScriptableObject.CreateInstance<ResourceIconSet>();
                AssetDatabase.CreateAsset(set, AssetPath);
            }
            foreach (var icon in Icons)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabFolder}/{icon.prefab}.prefab");
                if (prefab == null)
                {
                    Debug.LogWarning($"[ResourceIcons] {icon.prefab} is missing; {icon.file} not rendered");
                    continue;
                }
                string path = $"{TextureFolder}/{icon.file}.png";
                File.WriteAllBytes(path, RenderOne(prefab, icon.euler).EncodeToPNG());
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                SetImporter(path);
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                switch (icon.res)
                {
                    case Resource.Power: set.power = tex; break;
                    case Resource.Metal: set.metal = tex; break;
                    default: set.wood = tex; break;
                }
            }
            EditorUtility.SetDirty(set);
            AssetDatabase.SaveAssets();
            return set;
        }

        static Texture2D RenderOne(GameObject prefab, Vector3 euler)
        {
            int big = Size * Supersample;
            var scene = EditorSceneManager.NewPreviewScene();
            // Fog and ambient are global shader state, read from the active scene's RenderSettings: no fog, and a
            // brighter version of the yard's trilight so the colours read at 24 px. Put back afterwards.
            bool fog = RenderSettings.fog;
            var mode = RenderSettings.ambientMode;
            Color sky = RenderSettings.ambientSkyColor, eq = RenderSettings.ambientEquatorColor, ground = RenderSettings.ambientGroundColor;
            RenderTexture rt = null;
            // Async shader compilation would draw the first render of a new variant (no fog) with nothing in it.
            bool async = ShaderUtil.allowAsyncCompilation;
            try
            {
                ShaderUtil.allowAsyncCompilation = false;
                RenderSettings.fog = false;
                RenderSettings.ambientMode = AmbientMode.Trilight;
                RenderSettings.ambientSkyColor = new Color(0.6f, 0.6f, 0.64f);
                RenderSettings.ambientEquatorColor = new Color(0.46f, 0.45f, 0.47f);
                RenderSettings.ambientGroundColor = new Color(0.28f, 0.27f, 0.28f);

                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                go.transform.rotation = Quaternion.Euler(euler);
                var b = BoundsOf(go);

                // The yard's light: a cool-white moon from above-left-front; the Toon shader reads the main light.
                var lightGo = new GameObject("IconKey");
                EditorSceneManager.MoveGameObjectToScene(lightGo, scene);
                var key = lightGo.AddComponent<Light>();
                key.type = LightType.Directional;
                key.color = new Color(1f, 0.97f, 0.92f);
                key.intensity = 1.25f;
                key.shadows = LightShadows.None;
                lightGo.transform.rotation = Quaternion.Euler(45f, 30f, 0f);

                var camGo = new GameObject("IconCamera");
                EditorSceneManager.MoveGameObjectToScene(camGo, scene);
                var cam = camGo.AddComponent<Camera>();
                cam.scene = scene;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
                cam.allowHDR = false;
                cam.allowMSAA = false;
                cam.orthographic = true;
                cam.nearClipPlane = 0.01f;
                cam.farClipPlane = 100f;
                // Three-quarter view: from the front-right, 30 degrees up.
                var dir = Quaternion.Euler(30f, -35f, 0f) * Vector3.back;
                float radius = b.extents.magnitude;
                camGo.transform.position = b.center + dir * (radius * 4f);
                camGo.transform.LookAt(b.center);
                cam.orthographicSize = FitSize(cam, b) * 1.08f;

                rt = new RenderTexture(big, big, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 1 };
                cam.targetTexture = rt;
                cam.Render(); // the first frame of a fresh preview scene can come out empty
                var full = Read(cam, rt);
                // Refit to what was drawn (the bounds box is loose, a gem filled half its frame): every icon fills
                // the same share of its square, so the three read the same size on the HUD.
                if (OpaqueBox(full, out var box))
                {
                    float unitsPerPixel = cam.orthographicSize * 2f / big;
                    var shift = (box.center - new Vector2(big * 0.5f, big * 0.5f)) * unitsPerPixel;
                    camGo.transform.position += camGo.transform.right * shift.x + camGo.transform.up * shift.y;
                    cam.orthographicSize = Mathf.Max(box.width, box.height) * 0.5f * unitsPerPixel * Fill;
                    Object.DestroyImmediate(full);
                    full = Read(cam, rt);
                }
                cam.targetTexture = null;
                var small = Downsample(full, Supersample);
                Object.DestroyImmediate(full);
                return small;
            }
            finally
            {
                ShaderUtil.allowAsyncCompilation = async;
                RenderSettings.fog = fog;
                RenderSettings.ambientMode = mode;
                RenderSettings.ambientSkyColor = sky; RenderSettings.ambientEquatorColor = eq; RenderSettings.ambientGroundColor = ground;
                if (rt != null) { rt.Release(); Object.DestroyImmediate(rt); }
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        /// <summary>Padding round the drawn model: its longer side spans 1 / Fill of the icon.</summary>
        internal const float Fill = 1.06f;

        internal static Texture2D Read(Camera cam, RenderTexture rt)
        {
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            return tex;
        }

        /// <summary>The pixel rectangle holding everything with any alpha.</summary>
        internal static bool OpaqueBox(Texture2D tex, out Rect box)
        {
            var px = tex.GetPixels32();
            int w = tex.width, h = tex.height, x0 = w, y0 = h, x1 = -1, y1 = -1;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                if (px[y * w + x].a == 0) continue;
                if (x < x0) x0 = x; if (x > x1) x1 = x;
                if (y < y0) y0 = y; if (y > y1) y1 = y;
            }
            box = x1 < 0 ? default : Rect.MinMaxRect(x0, y0, x1 + 1, y1 + 1);
            return x1 >= 0;
        }

        /// <summary>Half the larger of the bounds' width and height as the camera sees them (orthographic size).</summary>
        internal static float FitSize(Camera cam, Bounds b)
        {
            var t = cam.transform;
            float maxX = 0f, maxY = 0f;
            for (int i = 0; i < 8; i++)
            {
                var corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                var local = t.InverseTransformPoint(corner) - t.InverseTransformPoint(b.center);
                maxX = Mathf.Max(maxX, Mathf.Abs(local.x));
                maxY = Mathf.Max(maxY, Mathf.Abs(local.y));
            }
            return Mathf.Max(maxX, maxY);
        }

        /// <summary>Box filter, alpha-weighted so the transparent background never darkens the edges.</summary>
        internal static Texture2D Downsample(Texture2D src, int k)
        {
            int w = src.width / k, h = src.height / k;
            var px = src.GetPixels();
            var dst = new Color[w * h];
            float n = k * k;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float r = 0, g = 0, bl = 0, a = 0;
                for (int j = 0; j < k; j++)
                for (int i = 0; i < k; i++)
                {
                    var c = px[(y * k + j) * src.width + x * k + i];
                    r += c.r * c.a; g += c.g * c.a; bl += c.b * c.a; a += c.a;
                }
                dst[y * w + x] = a > 0f ? new Color(r / a, g / a, bl / a, a / n) : new Color(0f, 0f, 0f, 0f);
            }
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.SetPixels(dst);
            tex.Apply();
            return tex;
        }

        internal static void SetImporter(string path)
        {
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Default;
            imp.alphaIsTransparency = true;
            imp.alphaSource = TextureImporterAlphaSource.FromInput;
            imp.isReadable = true;
            imp.mipmapEnabled = false;
            imp.sRGBTexture = true;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.filterMode = FilterMode.Bilinear;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.npotScale = TextureImporterNPOTScale.None;
            imp.SaveAndReimport();
        }

        internal static Bounds BoundsOf(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.one * 0.3f);
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        internal static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            int slash = path.LastIndexOf('/');
            EnsureFolder(path.Substring(0, slash));
            AssetDatabase.CreateFolder(path.Substring(0, slash), path.Substring(slash + 1));
        }
    }
}
