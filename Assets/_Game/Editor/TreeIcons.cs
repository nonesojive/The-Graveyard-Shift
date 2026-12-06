using System.Collections.Generic;
using System.IO;
using GraveyardShift.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace GraveyardShift.EditorTools
{
    /// <summary>
    /// Renders the upgrade tree's node icons (tree revamp, 2026-11-23; owner: "our own models and badges"): each model
    /// in a preview scene, framed like the resource icons (<see cref="ResourceIcons"/>), then flattened to a white
    /// silhouette (every drawn pixel white, its coverage kept as alpha). Skeleton workers hold their tool beside them.
    /// Writes Art/Textures/UI/TreeIcons/T_TreeIcon_{key}.png and Data/UI/TreeIcons.asset. Menu Graveyard Shift/Art/Render
    /// Tree Icons; the scene build runs it too. Also writes Review/tree_web/icons_sheet.png, a contact sheet.
    /// </summary>
    public static class TreeIcons
    {
        public const string AssetPath = "Assets/_Game/Data/UI/TreeIcons.asset";
        const string TextureFolder = "Assets/_Game/Art/Textures/UI/TreeIcons";
        const int Size = 128, Supersample = 4;

        /// <summary>Icon key -> the model (prefab name), an optional tool held beside it, the model's turn, the view.</summary>
        static readonly (string key, string prefab, string tool, Vector3 euler, Vector2 view)[] Icons =
        {
            ("Intern", "PF_Intern", null, new Vector3(0, 0, 0), new Vector2(10, -25)),
            ("Digger", "PF_SkeletonMinion", "PF_Shovel", new Vector3(0, 0, 0), new Vector2(10, -25)),
            ("Logger", "PF_SkeletonMinion", "PF_Goods_Axe", new Vector3(0, 0, 0), new Vector2(10, -25)),
            ("Miner", "PF_SkeletonMinion", "PF_Tool_Pickaxe", new Vector3(0, 0, 0), new Vector2(10, -25)),
            ("Carpenter", "PF_SkeletonMinion", "PF_Goods_Hammer", new Vector3(0, 0, 0), new Vector2(10, -25)),
            ("CoffinBench", "PF_Dungeon_Table_Long", null, Vector3.zero, new Vector2(25, -30)),
            ("CoffinCrate", "PF_LootSet_CoffinCrate", null, Vector3.zero, new Vector2(30, -30)),
            ("Zombie", "PF_Zombie", null, new Vector3(0, 0, 0), new Vector2(10, -25)),
            ("Lantern", "PF_Lantern", null, Vector3.zero, new Vector2(15, -30)),
            ("Goods_Coin_Stack", "PF_Goods_Coin_Stack", null, Vector3.zero, new Vector2(30, -30)),
            ("Loot_Skull", "PF_Loot_Skull", null, new Vector3(0, 180, 0), new Vector2(5, 0)),
            ("PortalSwirl", "PF_PortalSwirl", null, Vector3.zero, new Vector2(0, 0)),
            ("PortalLogo", "PF_PortalLogo", null, Vector3.zero, new Vector2(0, 180)),
            ("Gravestone", "PF_Gravestone", null, Vector3.zero, new Vector2(10, -30)),
            ("Coffin", "PF_Coffin", null, Vector3.zero, new Vector2(35, -30)),
            ("GraveMarker_A", "PF_GraveMarker_A", null, Vector3.zero, new Vector2(10, -30)),
            ("PortalFrame", "PF_PortalFrame", null, Vector3.zero, new Vector2(0, 0)),
            ("Tree_Dead_Large", "PF_Dressing_ForestTree", null, Vector3.zero, new Vector2(5, 0)),
            ("Node_IronVein", "PF_Node_IronVein", null, Vector3.zero, new Vector2(25, -30)),
            ("Smelter", "PF_Smelter", null, Vector3.zero, new Vector2(15, -35)),
            ("IronIngot", "PF_IronIngot", null, Vector3.zero, new Vector2(35, -30)),
            ("Tool_Garden_Spade", "PF_Tool_Garden_Spade", null, new Vector3(0, 0, 35), new Vector2(0, 90)),
            ("Shovel", "PF_Shovel", null, new Vector3(0, 0, 35), new Vector2(0, 0)),
            ("Goods_Axe", "PF_Goods_Axe", null, new Vector3(0, 0, 0), new Vector2(0, 0)),
            ("Tool_Pickaxe", "PF_Tool_Pickaxe", null, new Vector3(0, 0, 0), new Vector2(0, 0)),
            // The sawyer holds a plank bundle, the smith the hammer (turned the other way from the carpenter's view).
            ("Sawyer", "PF_SkeletonMinion", "PF_LootSet_Planks", new Vector3(0, 0, 0), new Vector2(10, -25)),
            ("Smith", "PF_SkeletonMinion", "PF_Goods_Hammer", new Vector3(0, 0, 0), new Vector2(10, 25)),
        };

        /// <summary>
        /// The stations' greybox bodies (piece 3): no prefab exists for them (the scene builder makes them from toon
        /// primitives), so each icon builds the same look in the preview scene through the station setup's visual.
        /// </summary>
        static readonly (string key, System.Action<Transform> visual, Vector2 view)[] StationBodies =
        {
            ("Kiln", StationSetup.BuildKilnVisual, new Vector2(15, -35)),
            ("Sawmill", StationSetup.BuildSawmillVisual, new Vector2(25, -30)),
            ("NailPress", StationSetup.BuildNailPressVisual, new Vector2(20, -30)),
        };

        /// <summary>
        /// The spectral tools (the powers web, 2026-12-04): the tool's icon with a small ghost stamped over its top right
        /// corner (the "glyph:ghost" badge, drawn here in code), keyed Spectral_{Tool}.
        /// </summary>
        static readonly (string key, string toolKey)[] Spectral =
        {
            ("Spectral_Shovel", "Shovel"), ("Spectral_Axe", "Goods_Axe"), ("Spectral_Pick", "Tool_Pickaxe"),
        };

        /// <summary>Every key this tool renders (tests check the content's icon keys against it).</summary>
        public static IEnumerable<string> Keys
        {
            get
            {
                foreach (var i in Icons) yield return i.key;
                foreach (var g in Spectral) yield return g.key;
                foreach (var b in StationBodies) yield return b.key;
            }
        }

        /// <summary>Batch entry point (-executeMethod needs a void method).</summary>
        public static void BatchRender() => Render();

        [MenuItem("Graveyard Shift/Art/Render Tree Icons")]
        public static TreeIconSet Render()
        {
            ResourceIcons.EnsureFolder(TextureFolder);
            var set = AssetDatabase.LoadAssetAtPath<TreeIconSet>(AssetPath);
            if (set == null)
            {
                set = ScriptableObject.CreateInstance<TreeIconSet>();
                AssetDatabase.CreateAsset(set, AssetPath);
            }
            var entries = new List<TreeIconSet.Entry>();
            var sheet = new List<Texture2D>();
            foreach (var icon in Icons)
            {
                var prefab = Find(icon.prefab);
                if (prefab == null) { Debug.LogWarning($"[TreeIcons] {icon.prefab} is missing; {icon.key} not rendered"); continue; }
                var tool = icon.tool != null ? Find(icon.tool) : null;
                var tex = RenderOne(sc => (GameObject)PrefabUtility.InstantiatePrefab(prefab, sc), tool, icon.euler, icon.view);
                string path = $"{TextureFolder}/T_TreeIcon_{icon.key}.png";
                File.WriteAllBytes(path, tex.EncodeToPNG());
                sheet.Add(tex);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                ResourceIcons.SetImporter(path);
                entries.Add(new TreeIconSet.Entry { key = icon.key, texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path) });
            }
            foreach (var g in Spectral)
            {
                int at = System.Array.FindIndex(Icons, i => i.key == g.toolKey);
                var prefab = at >= 0 ? Find(Icons[at].prefab) : null;
                if (prefab == null) { Debug.LogWarning($"[TreeIcons] {g.toolKey} is missing; {g.key} not rendered"); continue; } // loc-ok
                var tex = RenderOne(sc => (GameObject)PrefabUtility.InstantiatePrefab(prefab, sc), null, Icons[at].euler, Icons[at].view);
                StampGhost(tex);
                string path = $"{TextureFolder}/T_TreeIcon_{g.key}.png";
                File.WriteAllBytes(path, tex.EncodeToPNG());
                sheet.Add(tex);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                ResourceIcons.SetImporter(path);
                entries.Add(new TreeIconSet.Entry { key = g.key, texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path) });
            }
            foreach (var b in StationBodies)
            {
                var visual = b.visual;
                var tex = RenderOne(sc =>
                {
                    var root = new GameObject("StationBody");
                    EditorSceneManager.MoveGameObjectToScene(root, sc);
                    visual(root.transform);
                    return root;
                }, null, Vector3.zero, b.view);
                string path = $"{TextureFolder}/T_TreeIcon_{b.key}.png";
                File.WriteAllBytes(path, tex.EncodeToPNG());
                sheet.Add(tex);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                ResourceIcons.SetImporter(path);
                entries.Add(new TreeIconSet.Entry { key = b.key, texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path) });
            }
            set.entries = entries.ToArray();
            EditorUtility.SetDirty(set);
            AssetDatabase.SaveAssets();
            WriteSheet(sheet);
            foreach (var t in sheet) Object.DestroyImmediate(t);
            return set;
        }

        static GameObject Find(string prefabName)
        {
            foreach (var guid in AssetDatabase.FindAssets($"{prefabName} t:Prefab", new[] { "Assets/_Game/Art/Prefabs" }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileNameWithoutExtension(path) == prefabName) return AssetDatabase.LoadAssetAtPath<GameObject>(path);
            }
            return null;
        }

        static Texture2D RenderOne(System.Func<UnityEngine.SceneManagement.Scene, GameObject> make, GameObject tool, Vector3 euler, Vector2 view)
        {
            int big = Size * Supersample;
            var scene = EditorSceneManager.NewPreviewScene();
            bool fog = RenderSettings.fog;
            bool async = ShaderUtil.allowAsyncCompilation;
            RenderTexture rt = null;
            try
            {
                ShaderUtil.allowAsyncCompilation = false;
                RenderSettings.fog = false;
                var go = make(scene);
                go.transform.rotation = Quaternion.Euler(euler);
                Pose(go);
                if (tool != null)
                {
                    // The worker's tool stands upright at its right side, as tall as its chest, blade up.
                    var b0 = ResourceIcons.BoundsOf(go);
                    var t = (GameObject)PrefabUtility.InstantiatePrefab(tool, scene);
                    var tb = ResourceIcons.BoundsOf(t);
                    float longSide = Mathf.Max(tb.size.x, tb.size.y, tb.size.z);
                    if (tb.size.y < longSide * 0.9f) // stand its long side up
                        t.transform.rotation = tb.size.x >= tb.size.z ? Quaternion.Euler(0, 0, 90) : Quaternion.Euler(90, 0, 0);
                    tb = ResourceIcons.BoundsOf(t);
                    float s = b0.size.y * 0.85f / Mathf.Max(0.01f, tb.size.y);
                    t.transform.localScale *= s;
                    tb = ResourceIcons.BoundsOf(t);
                    t.transform.position += new Vector3(b0.max.x + tb.extents.x * 0.6f - tb.center.x, b0.min.y - tb.min.y, b0.center.z - tb.center.z);
                }
                var b = ResourceIcons.BoundsOf(go);
                foreach (var r in scene.GetRootGameObjects()) foreach (var rr in r.GetComponentsInChildren<Renderer>()) b.Encapsulate(rr.bounds);

                var lightGo = new GameObject("IconKey");
                EditorSceneManager.MoveGameObjectToScene(lightGo, scene);
                var key = lightGo.AddComponent<Light>();
                key.type = LightType.Directional;
                lightGo.transform.rotation = Quaternion.Euler(45f, 30f, 0f);

                var camGo = new GameObject("IconCamera");
                EditorSceneManager.MoveGameObjectToScene(camGo, scene);
                var cam = camGo.AddComponent<Camera>();
                cam.scene = scene;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
                cam.allowHDR = false; cam.allowMSAA = false;
                cam.orthographic = true;
                cam.nearClipPlane = 0.01f; cam.farClipPlane = 200f;
                var dir = Quaternion.Euler(view.x, view.y, 0f) * Vector3.back;
                camGo.transform.position = b.center + dir * (b.extents.magnitude * 4f);
                camGo.transform.LookAt(b.center);
                cam.orthographicSize = ResourceIcons.FitSize(cam, b) * 1.08f;
                rt = new RenderTexture(big, big, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 1 };
                cam.targetTexture = rt;
                cam.Render();
                var full = ResourceIcons.Read(cam, rt);
                if (ResourceIcons.OpaqueBox(full, out var box))
                {
                    float unitsPerPixel = cam.orthographicSize * 2f / big;
                    var shift = (box.center - new Vector2(big * 0.5f, big * 0.5f)) * unitsPerPixel;
                    camGo.transform.position += camGo.transform.right * shift.x + camGo.transform.up * shift.y;
                    cam.orthographicSize = Mathf.Max(box.width, box.height) * 0.5f * unitsPerPixel * ResourceIcons.Fill;
                    Object.DestroyImmediate(full);
                    full = ResourceIcons.Read(cam, rt);
                }
                cam.targetTexture = null;
                Whiten(full);
                var small = ResourceIcons.Downsample(full, Supersample);
                Object.DestroyImmediate(full);
                return small;
            }
            finally
            {
                ShaderUtil.allowAsyncCompilation = async;
                RenderSettings.fog = fog;
                if (rt != null) { rt.Release(); Object.DestroyImmediate(rt); }
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        /// <summary>A rigged model stands in its idle (first frame of a clip named Idle, else its first clip), not the T-pose.</summary>
        static void Pose(GameObject go)
        {
            var anim = go.GetComponentInChildren<Animator>();
            var ctrl = anim != null ? anim.runtimeAnimatorController : null;
            if (ctrl == null || ctrl.animationClips.Length == 0) return;
            AnimationClip clip = ctrl.animationClips[0];
            foreach (var c in ctrl.animationClips)
                if (c != null && c.name.ToLowerInvariant().Contains("idle")) { clip = c; break; }
            clip.SampleAnimation(anim.gameObject, 0f);
        }

        /// <summary>
        /// Every drawn pixel white; alpha is the coverage, with the model's inner edges (where its shading jumps: an eye
        /// socket, a coin's rim, a blade's edge) cut out as thin transparent lines, so a skull reads as a skull and not a
        /// round blob (an engraved silhouette, like Can 'Em All's icons).
        /// </summary>
        static void Whiten(Texture2D tex)
        {
            var px = tex.GetPixels32();
            int w = tex.width, h = tex.height;
            var lum = new float[px.Length];
            for (int i = 0; i < px.Length; i++) lum[i] = px[i].a == 0 ? -1f : (0.3f * px[i].r + 0.59f * px[i].g + 0.11f * px[i].b) / 255f;
            var outPx = new Color32[px.Length];
            var cut = new bool[px.Length];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x;
                if (px[i].a == 0) continue;
                // Sobel over the luminance, inside the silhouette only (its outline stays solid).
                float L(int dx, int dy)
                {
                    int xx = Mathf.Clamp(x + dx, 0, w - 1), yy = Mathf.Clamp(y + dy, 0, h - 1);
                    float v = lum[yy * w + xx];
                    return v < 0f ? lum[i] : v;
                }
                float gx = -L(-1, -1) - 2 * L(-1, 0) - L(-1, 1) + L(1, -1) + 2 * L(1, 0) + L(1, 1);
                float gy = -L(-1, -1) - 2 * L(0, -1) - L(1, -1) + L(-1, 1) + 2 * L(0, 1) + L(1, 1);
                cut[i] = Mathf.Sqrt(gx * gx + gy * gy) > EdgeCut;
            }
            // Widen each cut to about a pixel of the final icon (it is rendered at Supersample x).
            int rad = Supersample / 2;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x;
                if (px[i].a == 0) { outPx[i] = new Color32(0, 0, 0, 0); continue; }
                bool hole = false;
                for (int dy = -rad; dy <= rad && !hole; dy++)
                for (int dx = -rad; dx <= rad && !hole; dx++)
                {
                    int xx = x + dx, yy = y + dy;
                    if (xx >= 0 && yy >= 0 && xx < w && yy < h && cut[yy * w + xx]) hole = true;
                }
                outPx[i] = new Color32(255, 255, 255, hole ? (byte)0 : (byte)255);
            }
            tex.SetPixels32(outPx);
            tex.Apply();
        }

        /// <summary>
        /// The spectral badge: a little ghost (round head, wavy hem, two eye holes) in the icon's top right corner, with a
        /// clear gap round it so it reads apart from the tool under it. White on transparent, like the rest of the icon.
        /// </summary>
        static void StampGhost(Texture2D tex)
        {
            int w = tex.width, h = tex.height;
            var px = tex.GetPixels32();
            float size = w * 0.5f, cx = w * 0.74f, cy = h * 0.72f; // y is up in texture space
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = (x + 0.5f - cx) / size + 0.5f, v = (y + 0.5f - cy) / size + 0.5f;
                bool body = Ghost(u, v), halo = Ghost(0.5f + (u - 0.5f) / 1.22f, 0.5f + (v - 0.5f) / 1.22f);
                if (!halo) continue;
                int i = y * w + x;
                bool eye = (u - 0.38f) * (u - 0.38f) + (v - 0.6f) * (v - 0.6f) < 0.0049f
                           || (u - 0.62f) * (u - 0.62f) + (v - 0.6f) * (v - 0.6f) < 0.0049f;
                px[i] = body && !eye ? new Color32(255, 255, 255, 255) : new Color32(0, 0, 0, 0);
            }
            tex.SetPixels32(px);
            tex.Apply();
        }

        /// <summary>The ghost's shape in a unit box (v up): a half-disc head over a body whose hem waves.</summary>
        static bool Ghost(float u, float v)
        {
            float du = u - 0.5f, dv = v - 0.58f;
            if (v >= 0.58f) return du * du + dv * dv < 0.34f * 0.34f;
            if (Mathf.Abs(du) >= 0.34f) return false;
            float hem = 0.12f + 0.07f * Mathf.Cos((u - 0.16f) / 0.68f * Mathf.PI * 6f);
            return v > hem;
        }

        /// <summary>How sharp a jump in shading (Sobel, 0-4) becomes a cut line in the silhouette.</summary>
        const float EdgeCut = 0.55f;

        static void WriteSheet(List<Texture2D> icons)
        {
            if (icons.Count == 0) return;
            int cols = 7, rows = (icons.Count + cols - 1) / cols, cell = Size + 16;
            var sheet = new Texture2D(cols * cell, rows * cell, TextureFormat.RGBA32, false);
            var bg = new Color(0.25f, 0.2f, 0.35f, 1f);
            var fill = new Color[sheet.width * sheet.height];
            for (int i = 0; i < fill.Length; i++) fill[i] = bg;
            sheet.SetPixels(fill);
            for (int i = 0; i < icons.Count; i++)
            {
                int cx = (i % cols) * cell + 8, cy = (rows - 1 - i / cols) * cell + 8;
                var src = icons[i].GetPixels();
                for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    var c = src[y * Size + x];
                    var under = sheet.GetPixel(cx + x, cy + y);
                    sheet.SetPixel(cx + x, cy + y, Color.Lerp(under, new Color(c.r, c.g, c.b, 1f), c.a));
                }
            }
            sheet.Apply();
            Directory.CreateDirectory("Review/tree_web");
            File.WriteAllBytes("Review/tree_web/icons_sheet.png", sheet.EncodeToPNG());
            Object.DestroyImmediate(sheet);
        }
    }
}
