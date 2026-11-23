using System.IO;
using GraveyardShift.Core.Rng;
using GraveyardShift.Data;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Core.Stats;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace GraveyardShift.EditorTools
{
    /// <summary>
    /// Review frames of the first-person hands and tools through whole strokes (arms-feel pass, 2026-11-23), so the
    /// view model can be judged as a clip without playing. Batch:
    /// <c>Unity.exe -batchmode -projectPath &lt;game&gt; -executeMethod GraveyardShift.EditorTools.ViewModelReview.BatchCapture
    /// -reviewOut &lt;folder&gt; [-rebuildViewModel] -quit</c>. Writes <c>&lt;folder&gt;/&lt;case&gt;/f000.png...</c> at 30 fps
    /// through two strokes of each tool, at the default 75 degree FOV. <c>-rebuildViewModel</c> rebuilds the player's view model in
    /// the scene first (and saves the scene). Poses with <see cref="PlayerViewModel.PreviewPose"/>.
    /// </summary>
    public static class ViewModelReview
    {
        const string ScenePath = "Assets/_Game/Scenes/Graveyard.unity";

        [MenuItem("Graveyard Shift/Art/Rebuild View Model")]
        public static void RebuildViewModel()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var motor = Object.FindFirstObjectByType<FirstPersonMotor>();
            var pivot = motor.GetComponentInChildren<Camera>().transform;
            var old = pivot.GetComponent<PlayerViewModel>();
            var verbs = motor.GetComponent<PlayerVerbs>();
            if (old != null) Object.DestroyImmediate(old);
            var root = pivot.Find("ViewModel");
            if (root != null) Object.DestroyImmediate(root.gameObject);
            var vm = ViewModelSetup.Build(pivot);
            var so = new SerializedObject(vm);
            so.FindProperty("verbs").objectReferenceValue = verbs;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        public static void BatchCapture()
        {
            string outDir = "Temp/viewmodel";
            bool rebuild = false;
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "-reviewOut" && i + 1 < args.Length) outDir = args[i + 1];
                if (args[i] == "-rebuildViewModel") rebuild = true;
            }
            if (rebuild) RebuildViewModel();
            Capture(outDir);
        }

        struct Case
        {
            public string name;
            public Equip equip;
            public int tier;
            public WorkKind kind;
            public Case(string n, Equip e, int t, WorkKind k) { name = n; equip = e; tier = t; kind = k; }
        }

        static void Capture(string outDir)
        {
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var config = AssetDatabase.LoadAssetAtPath<GameConfig>("Assets/_Game/Data/GameConfig.asset");
            var stats = new StatSheet();
            foreach (var b in config.baseStats) stats.SetBase(b.stat, b.value);
            stats.SetBase(StatId.PlotCount, 32);
            stats.SetBase(StatId.GraveTier, 2);
            var generator = Object.FindFirstObjectByType<GraveyardGenerator>();
            generator.Generate(config, stats, new RunRng(12345).ForNight(1));

            var motor = Object.FindFirstObjectByType<FirstPersonMotor>();
            var cam = motor.GetComponentInChildren<Camera>();
            cam.fieldOfView = 75f; // GameSettings' default
            var stairTop = GameObject.Find("StairTop").transform;
            motor.transform.SetPositionAndRotation(stairTop.position + new Vector3(1.5f, 0f, 3f), Quaternion.Euler(0f, 20f, 0f));
            cam.transform.localRotation = Quaternion.Euler(10f, 0f, 0f);
            var vm = cam.GetComponentInParent<PlayerViewModel>();

            var cases = new[]
            {
                new Case("hands_wood", Equip.Hands, 0, WorkKind.Wood),
                new Case("hands_grave", Equip.Hands, 0, WorkKind.Grave),
                new Case("spade", Equip.Digger, 1, WorkKind.Grave),
                new Case("shovel", Equip.Digger, 3, WorkKind.Grave),
                new Case("axe", Equip.Axe, 0, WorkKind.Wood),
                new Case("pick", Equip.Pick, 0, WorkKind.Metal),
            };
            var rt = new RenderTexture(960, 540, 24);
            var tex = new Texture2D(960, 540, TextureFormat.RGB24, false);
            foreach (var c in cases)
            {
                string dir = Path.Combine(outDir, c.name);
                Directory.CreateDirectory(dir);
                float rate = PlayerVerbs.BaseStrokeRate(c.equip);
                const int rest = 6;
                int frames = rest + Mathf.CeilToInt(2f / rate * 30f) + 4;
                for (int f = 0; f < frames; f++)
                {
                    float t = (f - rest) / 30f * rate; // strokes since the button went down
                    float phase = f < rest || t >= 2f ? -1f : t % 1f;
                    int stroke = Mathf.Max(0, Mathf.FloorToInt(t));
                    Pose(vm, c, phase, stroke);
                    cam.targetTexture = rt;
                    cam.Render();
                    RenderTexture.active = rt;
                    tex.ReadPixels(new Rect(0, 0, 960, 540), 0, 0);
                    tex.Apply();
                    File.WriteAllBytes(Path.Combine(dir, $"f{f:000}.png"), tex.EncodeToPNG());
                    cam.targetTexture = null;
                    RenderTexture.active = null;
                }
            }
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
            Debug.Log($"[ViewModelReview] wrote {cases.Length} cases to {outDir}");
        }

        /// <summary>The view model at one moment of a stroke: the new PreviewPose if the component has it, else the
        /// pre-2026-11-23 rig's own formula (so the same script captures "before").</summary>
        static void Pose(PlayerViewModel vm, Case c, float phase, int stroke)
        {
            var preview = typeof(PlayerViewModel).GetMethod("PreviewPose");
            if (preview != null)
            {
                preview.Invoke(vm, new object[] { c.equip, c.tier, c.kind, phase, stroke });
                return;
            }
            var so = new SerializedObject(vm);
            var tools = so.FindProperty("tools");
            for (int i = 0; i < tools.arraySize; i++)
                if (tools.GetArrayElementAtIndex(i).objectReferenceValue is GameObject g) g.SetActive(c.equip == Equip.Digger && i == c.tier);
            if (so.FindProperty("axe").objectReferenceValue is GameObject axe) axe.SetActive(c.equip == Equip.Axe);
            if (so.FindProperty("pick").objectReferenceValue is GameObject pick) pick.SetActive(c.equip == Equip.Pick);
            SerializedProperty m = c.equip switch
            {
                Equip.Axe => so.FindProperty("chop"),
                Equip.Pick => so.FindProperty("mine"),
                Equip.Hands when c.kind != WorkKind.Grave => so.FindProperty("punch"),
                _ => so.FindProperty("motions").GetArrayElementAtIndex(c.equip == Equip.Hands ? 0 : c.tier),
            };
            var arm = (Transform)so.FindProperty("rightArm").objectReferenceValue;
            var restKey = arm.GetInstanceID();
            if (!s_rest.TryGetValue(restKey, out var restPose)) s_rest[restKey] = restPose = (arm.localPosition, arm.localRotation);
            float pose = PlayerViewModel.StrokePose(phase, so.FindProperty("windup").floatValue);
            arm.localPosition = restPose.Item1 + m.FindPropertyRelative("offset").vector3Value * pose;
            arm.localRotation = restPose.Item2 * Quaternion.Euler(m.FindPropertyRelative("tilt").vector3Value * pose);
        }

        static readonly System.Collections.Generic.Dictionary<int, (Vector3, Quaternion)> s_rest = new();
    }
}
