// AssetForge 0.1.0. Do not edit; rerun: forge install-unity
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace AssetForge.Editor
{
    /// <summary>
    /// Builds the shared character AnimatorController from ArtPipeline/animation_spec.json:
    /// imports the source model as a Humanoid, checks its avatar, and wires Idle and Walk on a
    /// float parameter Speed. Every other listed state is added without transitions, for game
    /// code to play by name. Headless: -executeMethod AssetForge.Editor.AnimationSetup.BuildPending
    /// </summary>
    public static class AnimationSetup
    {
        [Serializable]
        class State
        {
            public string state;
            public string clip;
        }

        [Serializable]
        class Spec
        {
            public string controller;
            public string source_model;
            public State[] states;
        }

        [Serializable]
        class Result
        {
            public bool ok;
            public bool avatar_valid;
            public List<string> clips_found = new List<string>();
            public List<string> clips_missing = new List<string>();
            public List<string> available = new List<string>();
            public List<string> bone_map = new List<string>();
            public List<string> errors = new List<string>();
        }

        static readonly string[] Looping = { "Idle", "Walk" };

        [MenuItem("AssetForge/Build Animation Controller")]
        public static void BuildPending()
        {
            var projectRoot = Directory.GetParent(Application.dataPath).FullName;
            var specPath = Path.Combine(projectRoot, "ArtPipeline", "animation_spec.json");
            var resultPath = Path.Combine(projectRoot, "ArtPipeline", "animation_result.json");
            if (!File.Exists(specPath)) return;
            var result = new Result();
            try
            {
                AssetDatabase.Refresh();
                Build(JsonUtility.FromJson<Spec>(File.ReadAllText(specPath)), result);
            }
            catch (Exception e)
            {
                result.errors.Add(e.GetType().Name + ": " + e.Message);
            }
            result.ok = result.errors.Count == 0;
            File.WriteAllText(resultPath, JsonUtility.ToJson(result, true));
            foreach (var error in result.errors) Debug.LogError("[AssetForge] animation: " + error);
        }

        static void Build(Spec spec, Result result)
        {
            var importer = AssetImporter.GetAtPath(spec.source_model) as ModelImporter;
            if (importer == null)
            {
                result.errors.Add("animation source model not found: " + spec.source_model);
                return;
            }
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.importAnimation = true;
            importer.SaveAndReimport();
            RemapBones(importer, result);

            var wanted = (spec.states ?? new State[0]).ToDictionary(s => s.state, s => s.clip);
            // Idle and Walk repeat; everything else plays once.
            var clipSettings = importer.defaultClipAnimations;
            foreach (var c in clipSettings)
            {
                bool loops = Looping.Any(state => wanted.ContainsKey(state) && Matches(c.name, wanted[state]));
                c.loopTime = loops;
            }
            importer.clipAnimations = clipSettings;
            importer.SaveAndReimport();

            var assets = AssetDatabase.LoadAllAssetsAtPath(spec.source_model);
            var avatar = assets.OfType<Avatar>().FirstOrDefault();
            result.avatar_valid = avatar != null && avatar.isValid && avatar.isHuman;
            if (!result.avatar_valid)
            {
                result.errors.Add("the animation source is not a valid Humanoid in Unity: " + spec.source_model);
                return;
            }
            var clips = assets.OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview__")).ToList();
            result.available = clips.Select(c => c.name).OrderBy(n => n).ToList();

            // Find every clip before touching the controller: a misspelt name must not cost a working one.
            var chosen = new Dictionary<string, AnimationClip>();
            foreach (var pair in wanted)
            {
                var clip = clips.FirstOrDefault(c => Matches(c.name, pair.Value));
                if (clip == null) result.clips_missing.Add(pair.Value);
                else { result.clips_found.Add(pair.Value); chosen[pair.Key] = clip; }
            }
            if (result.clips_missing.Count > 0)
            {
                result.errors.Add("clips not in the source model: " + string.Join(", ", result.clips_missing)
                    + " (the existing controller was left as it was)");
                return;
            }

            // Rebuild in place. Deleting and recreating the asset would give it a new identity and
            // leave every character prefab pointing at a controller that no longer exists.
            var folder = Path.GetDirectoryName(spec.controller).Replace('\\', '/');
            EnsureFolder(folder);
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(spec.controller);
            if (controller == null) controller = AnimatorController.CreateAnimatorControllerAtPath(spec.controller);
            for (int i = controller.parameters.Length - 1; i >= 0; i--) controller.RemoveParameter(i);
            controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
            var machine = controller.layers[0].stateMachine;
            foreach (var existing in machine.states.ToArray()) machine.RemoveState(existing.state);
            var built = new Dictionary<string, AnimatorState>();
            foreach (var pair in chosen)
            {
                var state = machine.AddState(pair.Key);
                state.motion = pair.Value;
                built[pair.Key] = state;
            }

            if (built.TryGetValue("Idle", out var idle))
            {
                machine.defaultState = idle;
                if (built.TryGetValue("Walk", out var walk))
                {
                    Link(idle, walk, AnimatorConditionMode.Greater);
                    Link(walk, idle, AnimatorConditionMode.Less);
                }
            }
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
        }

        // The bone-name table is shared with the importer: see AssetForgeBones.cs.
        static void RemapBones(ModelImporter importer, Result result)
        {
            // Only take over when the known names cover a whole body; otherwise leave Unity's guess.
            var mapped = Bones.Remap(importer);
            if (mapped != null) result.bone_map = mapped.Select(b => b.humanName + "=" + b.boneName).ToList();
        }

        static bool Matches(string clipName, string wanted)
        {
            return clipName == wanted || clipName.EndsWith("|" + wanted);
        }

        static void Link(AnimatorState from, AnimatorState to, AnimatorConditionMode mode)
        {
            var t = from.AddTransition(to);
            t.hasExitTime = false;
            t.duration = 0.15f;
            t.AddCondition(mode, 0.1f, "Speed");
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
