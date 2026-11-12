using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace GraveyardShift.EditorTools
{
    /// <summary>
    /// Turns rigged characters into static "remains" loot: poses each one with a KayKit clip (lying on its
    /// back), bakes the skinned mesh into a plain mesh asset, and wraps it as a loot prefab lying flat,
    /// centred, base on the ground. Loot never animates, so a baked mesh is cheaper than a posed rig.
    ///   Full skeleton  ← the KayKit skeleton minion
    ///   Half-rotted    ← Asset Forge's corpse-basic
    ///   Fresh corpse   ← Asset Forge's zombie-basic
    /// </summary>
    public static class RemainsSetup
    {
        const string ForgeDir = "Assets/_Game/Art/Prefabs";
        const string GameDir = "Assets/_Game/Art/Prefabs/Game";
        const string MeshDir = "Assets/_Game/Art/Models/Baked";
        const string ClipSource = "Assets/_Game/Art/Animations/KayKit/Skeleton_Minion.fbx";
        public const string LyingClip = "Lie_Pose";

        public static GameObject BakeLying(string forgePrefab, string clipName, string prefabName)
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>($"{ForgeDir}/{forgePrefab}.prefab");
            var clip = AssetDatabase.LoadAllAssetsAtPath(ClipSource).OfType<AnimationClip>().FirstOrDefault(c => c.name == clipName);
            if (src == null || clip == null)
            {
                Debug.LogWarning($"[RemainsSetup] missing {forgePrefab} or clip {clipName}; {prefabName} not built");
                return null;
            }
            EnsureFolder(MeshDir);

            var inst = (GameObject)PrefabUtility.InstantiatePrefab(src);
            inst.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var animator = inst.GetComponentInChildren<Animator>();
            animator.Rebind(); // an edit-mode Animator isn't initialised until rebound
            var graph = PlayableGraph.Create("bake-remains");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            var output = AnimationPlayableOutput.Create(graph, "out", animator);
            var playable = AnimationClipPlayable.Create(graph, clip);
            playable.SetTime(clip.length * 0.99f);
            output.SetSourcePlayable(playable);

            var root = new GameObject(prefabName);
            var visual = new GameObject("Visual").transform;
            visual.SetParent(root.transform, false);
            AnimationMode.StartAnimationMode();
            try
            {
                AnimationMode.BeginSampling();
                AnimationMode.SamplePlayableGraph(graph, 0, 0f);
                AnimationMode.EndSampling();

                int i = 0;
                foreach (var smr in inst.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    var mesh = new Mesh { name = $"{prefabName}_{i}" };
                    smr.BakeMesh(mesh, true); // in the renderer's space, its scale included
                    mesh.RecalculateBounds();
                    string meshPath = $"{MeshDir}/{prefabName}_{i}.asset";
                    var existing = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
                    if (existing != null) { EditorUtility.CopySerialized(mesh, existing); mesh = existing; }
                    else AssetDatabase.CreateAsset(mesh, meshPath);

                    var part = new GameObject(smr.name);
                    part.transform.SetParent(visual, false);
                    part.transform.SetPositionAndRotation(smr.transform.position, smr.transform.rotation);
                    part.AddComponent<MeshFilter>().sharedMesh = mesh;
                    part.AddComponent<MeshRenderer>().sharedMaterials = smr.sharedMaterials;
                    i++;
                }
            }
            finally
            {
                AnimationMode.StopAnimationMode();
                graph.Destroy();
                Object.DestroyImmediate(inst);
            }

            // Centre it on the root, lying on the ground.
            var b = new Bounds();
            bool first = true;
            foreach (var r in visual.GetComponentsInChildren<Renderer>())
            {
                if (first) { b = r.bounds; first = false; }
                else b.Encapsulate(r.bounds);
            }
            visual.localPosition = -new Vector3(b.center.x, b.min.y, b.center.z);

            AssetDatabase.SaveAssets();
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{GameDir}/{prefabName}.prefab");
            Object.DestroyImmediate(root);
            Debug.Log($"[RemainsSetup] {prefabName}: {b.size.x:F2} x {b.size.y:F2} x {b.size.z:F2} m");
            return prefab;
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
