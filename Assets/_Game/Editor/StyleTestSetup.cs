using GraveyardShift.Data;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace GraveyardShift.EditorTools
{
    /// <summary>
    /// Art style test: wires the style-test models (made through AssetForge, see CLAUDE.md) into the game.
    /// Sets import settings for the shared palette, builds the toon material and grave/loot prefabs,
    /// and points the content assets at them. Safe to re-run.
    /// </summary>
    public static class StyleTestSetup
    {
        const string Art = "Assets/_Game/Art";
        const string PalettePath = Art + "/Textures/Palette/T_Palette.png";
        const string PaletteEmissionPath = Art + "/Textures/Palette/T_Palette_Emission.png";
        const string ModelDir = Art + "/Models/StyleTest";
        const string PrefabDir = Art + "/Prefabs";
        const string MatDir = Art + "/Materials";

        [MenuItem("Graveyard Shift/Art/Apply Style Test Assets", priority = 20)]
        public static void Apply()
        {
            GreyboxSetupFolders();
            ConfigurePalette(PalettePath);
            ConfigurePalette(PaletteEmissionPath);
            foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { ModelDir })) ConfigureModel(AssetDatabase.GUIDToAssetPath(guid));

            var toon = ToonMaterial("M_Toon_Palette", AssetDatabase.LoadAssetAtPath<Texture2D>(PalettePath), Color.white);
            var ground = ToonMaterial("M_Toon_Ground", Texture2D.whiteTexture, new Color(0.31f, 0.56f, 0.25f));

            // Superseded 2026-11-11: graves and loot now use the KayKit wrappers from YardDressing,
            // which "Build Greybox Scene" assigns. The style-test prefabs are still built for reference.
            BuildGravePrefab(toon);
            BuildLootPrefab("PF_Loot_Bone", "SM_Loot_Bone", toon);

            // Toon lighting reads best with a brighter, less blue key light; the blue lives in ambient + fog.
            var moon = GameObject.Find("Moonlight");
            if (moon != null && moon.TryGetComponent(out Light ml))
            {
                ml.color = new Color(0.85f, 0.88f, 1f);
                ml.intensity = 0.9f;
            }

            // Ground in the open game scene (the greybox builder doesn't know about this yet).
            var g = GameObject.Find("Graveyard/YardCore/Ground");
            if (g != null && g.TryGetComponent(out MeshRenderer mr))
            {
                mr.sharedMaterial = ground;
                EditorSceneManager.MarkSceneDirty(g.scene);
                EditorSceneManager.SaveScene(g.scene);
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[StyleTest] Applied: toon material, PF_Grave_Plain, PF_Loot_Bone.");
        }

        static void GreyboxSetupFolders()
        {
            foreach (var f in new[] { PrefabDir, MatDir })
                if (!AssetDatabase.IsValidFolder(f)) AssetDatabase.CreateFolder(Art, f.Substring(Art.Length + 1));
        }

        static void ConfigurePalette(string path)
        {
            if (AssetImporter.GetAtPath(path) is not TextureImporter ti) return;
            ti.filterMode = FilterMode.Point;
            ti.mipmapEnabled = false;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.SaveAndReimport();
        }

        static void ConfigureModel(string path)
        {
            if (AssetImporter.GetAtPath(path) is not ModelImporter mi) return;
            mi.materialImportMode = ModelImporterMaterialImportMode.None;
            mi.importAnimation = false;
            mi.animationType = ModelImporterAnimationType.None;
            mi.importCameras = false;
            mi.importLights = false;
            mi.SaveAndReimport();
        }

        static Material ToonMaterial(string name, Texture2D baseMap, Color tint)
        {
            var path = $"{MatDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(Shader.Find("GraveyardShift/Toon"));
                AssetDatabase.CreateAsset(m, path);
            }
            m.shader = Shader.Find("GraveyardShift/Toon");
            m.SetTexture("_BaseMap", baseMap);
            m.SetColor("_BaseColor", tint);
            m.SetTexture("_EmissionMap", baseMap == Texture2D.whiteTexture ? Texture2D.blackTexture
                : AssetDatabase.LoadAssetAtPath<Texture2D>(PaletteEmissionPath));
            m.SetFloat("_RimStrength", 0.12f);
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        static GameObject Model(string file, Transform parent, Material mat, Vector3 pos, Vector3 euler, float scale, string name)
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelDir}/{file}.fbx");
            var go = (GameObject)PrefabUtility.InstantiatePrefab(src);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localEulerAngles = euler;
            go.transform.localScale = Vector3.one * scale;
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>()) r.sharedMaterial = mat;
            return go;
        }

        static GameObject BuildGravePrefab(Material mat)
        {
            var root = new GameObject("PF_Grave_Plain");
            // Headstone at the head (-Z) with its face toward the visitor; mound behind it along +Z.
            var stone = Model("SM_Headstone_A", root.transform, mat, new Vector3(0f, 0f, -0.85f), new Vector3(0f, 180f, 0f), 1.15f, "Headstone");
            var sc = stone.AddComponent<BoxCollider>();
            sc.center = new Vector3(0f, 0.45f, 0f); sc.size = new Vector3(0.55f, 0.9f, 0.22f);
            var mound = Model("SM_Mound_A", root.transform, mat, new Vector3(0f, 0f, 0.15f), Vector3.zero, 1f, "Mound");
            var mc = mound.AddComponent<BoxCollider>();
            mc.center = new Vector3(0f, 0.2f, 0f); mc.size = new Vector3(0.95f, 0.4f, 1.75f);
            return Save(root);
        }

        static GameObject BuildLootPrefab(string name, string model, Material mat)
        {
            var root = new GameObject(name);
            Model(model, root.transform, mat, new Vector3(0f, -0.06f, 0f), new Vector3(0f, 30f, 0f), 1f, "Visual");
            return Save(root);
        }

        static GameObject Save(GameObject root)
        {
            var path = $"{PrefabDir}/{root.name}.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            return prefab;
        }
    }
}
