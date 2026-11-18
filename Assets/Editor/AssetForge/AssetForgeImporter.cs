// AssetForge 0.1.0. Do not edit; rerun: forge install-unity
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace AssetForge.Editor
{
    /// <summary>
    /// Turns AssetForge exports into prefabs. For every
    /// ArtPipeline/assets/*/export/import.json without an up-to-date import_result.json beside it:
    /// sets import settings, assigns the game's material, builds a prefab, and writes the result.
    /// Safe to re-run. Called from the menu, or headless with
    /// -executeMethod AssetForge.Editor.Importer.ImportPending
    /// </summary>
    public static class Importer
    {
        [Serializable]
        class Manifest
        {
            public string id;
            public string name;
            public string cls;
            public string rig;
            public string bone_map;
            public string model;
            public string material;
            public string prefab;
            public string[] palette_textures;
            public string texture;
            public string controller;
            public string textures_dir;
            public bool expects_texture;
            public float expected_height_m;
            public int expected_tris;
        }

        [Serializable]
        class Result
        {
            public bool ok;
            public string prefab;
            public int tris;
            public float height_m;
            public int textured;
            public bool avatar_valid;
            public int bones;
            public List<string> errors = new List<string>();
        }

        [MenuItem("AssetForge/Import Pending")]
        public static void ImportPending()
        {
            var projectRoot = Directory.GetParent(Application.dataPath).FullName;
            var assetsDir = Path.Combine(projectRoot, "ArtPipeline", "assets");
            if (!Directory.Exists(assetsDir))
            {
                Debug.Log("[AssetForge] No ArtPipeline/assets folder; nothing to import.");
                return;
            }

            AssetDatabase.Refresh();
            int done = 0, failed = 0;
            foreach (var dir in Directory.GetDirectories(assetsDir))
            {
                var manifestPath = Path.Combine(dir, "export", "import.json");
                var resultPath = Path.Combine(dir, "export", "import_result.json");
                if (!File.Exists(manifestPath)) continue;
                if (IsDone(manifestPath, resultPath)) continue;

                var result = new Result();
                try
                {
                    var manifest = JsonUtility.FromJson<Manifest>(File.ReadAllText(manifestPath));
                    ImportOne(manifest, result);
                }
                catch (Exception e)
                {
                    result.errors.Add(e.GetType().Name + ": " + e.Message);
                }
                result.ok = result.errors.Count == 0;
                File.WriteAllText(resultPath, JsonUtility.ToJson(result, true));
                if (result.ok) done++; else failed++;
                foreach (var error in result.errors) Debug.LogError("[AssetForge] " + Path.GetFileName(dir) + ": " + error);
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[AssetForge] Import Pending: {done} imported, {failed} failed.");
        }

        /// Only a successful result newer than the manifest counts. A failed one is retried,
        /// so fixing the cause (say, creating the missing material) and running again works.
        static bool IsDone(string manifestPath, string resultPath)
        {
            if (!File.Exists(resultPath)) return false;
            if (File.GetLastWriteTimeUtc(resultPath) < File.GetLastWriteTimeUtc(manifestPath)) return false;
            try { return JsonUtility.FromJson<Result>(File.ReadAllText(resultPath)).ok; }
            catch (Exception) { return false; }
        }

        static void ImportOne(Manifest m, Result result)
        {
            result.prefab = m.prefab;
            bool humanoid = m.rig == "humanoid";
            if (m.rig != "none" && !humanoid)
            {
                result.errors.Add("unsupported rig: " + m.rig);
                return;
            }

            foreach (var path in m.palette_textures ?? new string[0]) ConfigurePalette(path);

            AssetDatabase.ImportAsset(m.model, ImportAssetOptions.ForceUpdate);
            var importer = AssetImporter.GetAtPath(m.model) as ModelImporter;
            if (importer == null)
            {
                result.errors.Add("model not found: " + m.model);
                return;
            }
            bool sharedMaterial = !string.IsNullOrEmpty(m.material);
            if (sharedMaterial) importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.importAnimation = false;
            importer.animationType = humanoid ? ModelImporterAnimationType.Human : ModelImporterAnimationType.None;
            if (humanoid) importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.importCameras = false;
            importer.importLights = false;
            importer.SaveAndReimport();

            // With no shared material the model brings its own textures inside the FBX.
            // Unity only puts them on the materials once they are extracted into the project.
            if (!sharedMaterial && m.expects_texture && !string.IsNullOrEmpty(m.textures_dir))
            {
                var textureFolder = m.textures_dir + "/" + m.name;
                EnsureFolder(textureFolder);
                if (importer.ExtractTextures(textureFolder))
                {
                    AssetDatabase.Refresh();
                    importer.SaveAndReimport();
                }
            }

            Material material = null;
            if (sharedMaterial)
            {
                material = AssetDatabase.LoadAssetAtPath<Material>(m.material);
                if (material == null)
                {
                    result.errors.Add("material not found: " + m.material);
                    return;
                }
                if (!string.IsNullOrEmpty(m.texture)) material = TexturedVariant(material, m);
            }

            // A skeleton AssetForge did not build is mapped to the Humanoid by its bone names.
            bool knownNames = humanoid && m.bone_map == "known-names";
            if (knownNames)
            {
                var mapped = Bones.Remap(importer);
                if (mapped == null)
                {
                    result.errors.Add("this model's bone names are not ones AssetForge can map to a Humanoid (found "
                        + Bones.Map(importer).Count + " of the " + Bones.MinimumMapped + " a body needs)");
                    return;
                }
                result.bones = mapped.Count;
            }

            var source = AssetDatabase.LoadAssetAtPath<GameObject>(m.model);

            Avatar avatar = null;
            RuntimeAnimatorController controller = null;
            if (humanoid)
            {
                var present = new HashSet<string>(source.GetComponentsInChildren<Transform>(true).Select(t => t.name));
                if (!knownNames) result.bones = HumanBones.Count(present.Contains);
                avatar = AssetDatabase.LoadAllAssetsAtPath(m.model).OfType<Avatar>().FirstOrDefault();
                if (avatar == null || !avatar.isValid || !avatar.isHuman)
                {
                    var missing = knownNames ? new string[0] : RequiredBones.Where(b => !present.Contains(b)).ToArray();
                    result.errors.Add("avatar is not a valid human" + (missing.Length > 0
                        ? ": missing " + string.Join(", ", missing)
                        : " (all required bones are present; check the rest pose is a T-pose)"));
                    return;
                }
                result.avatar_valid = true;
                if (!string.IsNullOrEmpty(m.controller))
                {
                    controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(m.controller);
                    if (controller == null)
                    {
                        result.errors.Add("animator controller not found: " + m.controller);
                        return;
                    }
                }
            }

            var root = new GameObject(Path.GetFileNameWithoutExtension(m.prefab));
            try
            {
                var visual = (GameObject)PrefabUtility.InstantiatePrefab(source);
                visual.name = "Visual";
                visual.transform.SetParent(root.transform, false);
                var renderers = visual.GetComponentsInChildren<Renderer>();
                if (material != null)
                    foreach (var r in renderers) r.sharedMaterial = material;
                foreach (var r in renderers)
                    foreach (var mat in r.sharedMaterials)
                        if (mat != null && mat.mainTexture != null) result.textured++;

                if (renderers.Length > 0)
                {
                    // A skinned renderer's own bounds are padded for animation, so measure its mesh.
                    var bounds = MeshBounds(renderers[0]);
                    foreach (var r in renderers) bounds.Encapsulate(MeshBounds(r));
                    result.height_m = bounds.size.y;
                }
                foreach (var f in visual.GetComponentsInChildren<MeshFilter>())
                    if (f.sharedMesh != null) result.tris += f.sharedMesh.triangles.Length / 3;
                foreach (var s in visual.GetComponentsInChildren<SkinnedMeshRenderer>())
                    if (s.sharedMesh != null) result.tris += s.sharedMesh.triangles.Length / 3;

                if (humanoid)
                {
                    var animator = visual.GetComponent<Animator>();
                    if (animator == null) animator = visual.AddComponent<Animator>();
                    animator.avatar = avatar;
                    animator.runtimeAnimatorController = controller;
                    animator.applyRootMotion = false;
                }

                EnsureFolder(Path.GetDirectoryName(m.prefab).Replace('\\', '/'));
                PrefabUtility.SaveAsPrefabAsset(root, m.prefab);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        static Bounds MeshBounds(Renderer renderer)
        {
            var skinned = renderer as SkinnedMeshRenderer;
            if (skinned == null || skinned.sharedMesh == null) return renderer.bounds;
            var local = skinned.sharedMesh.bounds;
            var matrix = skinned.transform.localToWorldMatrix;
            var world = new Bounds(matrix.MultiplyPoint3x4(local.center), Vector3.zero);
            for (int i = 0; i < 8; i++)
            {
                var corner = local.center + Vector3.Scale(local.extents,
                    new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                world.Encapsulate(matrix.MultiplyPoint3x4(corner));
            }
            return world;
        }

        static readonly string[] RequiredBones =
        {
            "Hips", "Spine", "Head",
            "LeftUpperArm", "LeftLowerArm", "LeftHand", "RightUpperArm", "RightLowerArm", "RightHand",
            "LeftUpperLeg", "LeftLowerLeg", "LeftFoot", "RightUpperLeg", "RightLowerLeg", "RightFoot",
        };

        static readonly string[] HumanBones = RequiredBones.Concat(new[] { "Chest", "LeftToes", "RightToes" }).ToArray();

        /// A graded asset has its own texture, so it gets its own copy of the shared material.
        static Material TexturedVariant(Material shared, Manifest m)
        {
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(m.texture);
            if (texture == null) return shared;
            var dir = Path.GetDirectoryName(m.prefab).Replace('\\', '/');
            EnsureFolder(dir);
            var path = dir + "/M_" + m.name + ".mat";
            var variant = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (variant == null)
            {
                variant = new Material(shared);
                AssetDatabase.CreateAsset(variant, path);
            }
            else
            {
                variant.CopyPropertiesFromMaterial(shared);
            }
            if (variant.HasProperty("_BaseMap")) variant.SetTexture("_BaseMap", texture);
            else variant.mainTexture = texture;
            // The shared material's emission map is laid out for the palette, not for this texture: kept, it
            // lights up random patches of the model. A graded asset glows only if the game adds its own map.
            if (variant.HasProperty("_EmissionMap")) variant.SetTexture("_EmissionMap", null);
            EditorUtility.SetDirty(variant);
            return variant;
        }

        static void ConfigurePalette(string path)
        {
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) return;
            if (ti.filterMode == FilterMode.Point && !ti.mipmapEnabled && ti.wrapMode == TextureWrapMode.Clamp
                && ti.textureCompression == TextureImporterCompression.Uncompressed
                && ti.npotScale == TextureImporterNPOTScale.None) return;
            ti.filterMode = FilterMode.Point;
            ti.mipmapEnabled = false;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.SaveAndReimport();
        }

        static void EnsureFolder(string folder)
        {
            if (string.IsNullOrEmpty(folder) || AssetDatabase.IsValidFolder(folder)) return;
            var parent = Path.GetDirectoryName(folder).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
        }
    }
}
