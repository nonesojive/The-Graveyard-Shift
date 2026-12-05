// SPIKE (necro powers, 2026-12-02): throwaway editor code. Not for merging.
using GraveyardShift.Spike;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GraveyardShift.EditorTools.Spike
{
    /// <summary>
    /// Makes Scenes/Spike/NecroSandbox.unity (one object, <see cref="NecroSandbox"/>, which loads the game scene into an
    /// endless night) the first time the editor loads this code, and adds a menu to open it and play.
    /// </summary>
    [InitializeOnLoad]
    static class NecroSandboxScene
    {
        public const string Path = "Assets/_Game/Scenes/Spike/NecroSandbox.unity";

        static NecroSandboxScene()
        {
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode || BuildPipeline.isBuildingPlayer) return;
                if (AssetDatabase.LoadAssetAtPath<SceneAsset>(Path) == null) Create();
            };
        }

        [MenuItem("Graveyard Shift/Spike/Rebuild Necro Sandbox Scene")]
        public static void Create()
        {
            System.IO.Directory.CreateDirectory("Assets/_Game/Scenes/Spike");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            var go = new GameObject("NecroSandbox");
            go.AddComponent<NecroSandbox>();
            SceneManager.MoveGameObjectToScene(go, scene);
            EditorSceneManager.SaveScene(scene, Path);
            EditorSceneManager.CloseScene(scene, true);
            AssetDatabase.Refresh();
            Debug.Log("[NecroSandbox] made " + Path + " (open it and press Play, or Graveyard Shift/Spike/Play Necro Sandbox)");
        }

        [MenuItem("Graveyard Shift/Spike/Play Necro Sandbox")]
        public static void Play()
        {
            if (EditorApplication.isPlaying) return;
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(Path) == null) Create();
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(Path, OpenSceneMode.Single);
            EditorApplication.isPlaying = true;
        }
    }
}
