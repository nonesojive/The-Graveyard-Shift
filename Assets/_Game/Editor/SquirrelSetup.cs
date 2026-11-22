using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace GraveyardShift.EditorTools
{
    /// <summary>
    /// The intro's squirrel (intro/onboarding Task 9, owner's route A, 2026-11-22): Zenthrall Games' Grey Squirrel
    /// from the PSX Woodland Wildlife free sample, imported straight from its FBX, not through AssetForge (which
    /// drops a kept rig's clips and imports it as a Humanoid). Its licence forbids redistributing the model files,
    /// so everything lives in the git-ignored <c>Assets/_ThirdPartyPaid/Zenthrall/</c>: the raw FBX and skin (copied
    /// in by hand from the pack, with its LICENSE.txt) and what this builds there: Generic rig with the clips kept,
    /// <c>AC_Squirrel</c> (Idle by default; triggers Alert, Hop, Idle), <c>M_Toon_Squirrel</c> (the Toon shader on
    /// the squirrel's own skin, point-filtered) and the wrapper <c>PF_Squirrel</c>. A fresh clone has no raw files:
    /// the build then logs a warning and does nothing, and the intro must cope without the squirrel.
    /// Credit: "Wildlife by Zenthrall Games". Menu Graveyard Shift/Art/Build Squirrel; batch
    /// <c>-executeMethod GraveyardShift.EditorTools.SquirrelSetup.BatchBuild -quit</c>.
    /// </summary>
    public static class SquirrelSetup
    {
        public const string Folder = "Assets/_ThirdPartyPaid/Zenthrall";
        public const string ModelPath = Folder + "/squirrel.fbx";
        public const string SkinPath = Folder + "/squirrel_skin.png";
        public const string ControllerPath = Folder + "/AC_Squirrel.controller";
        public const string MaterialPath = Folder + "/M_Toon_Squirrel.mat";
        public const string PrefabPath = Folder + "/PF_Squirrel.prefab";

        /// <summary>The clips the intro plays (the pack names them Squirrel_&lt;Action&gt;).</summary>
        public const string Idle = "Squirrel_Idle", Alert = "Squirrel_Alert", Hop = "Squirrel_Hop";
        /// <summary>One-shots in the pack (they hold their last pose); every other clip loops.</summary>
        static readonly string[] OneShots = { "Alert", "Death", "Jump" };

        [MenuItem("Graveyard Shift/Art/Build Squirrel")]
        public static void Build()
        {
            if (!File.Exists(ModelPath) || !File.Exists(SkinPath))
            {
                Debug.LogWarning($"[SquirrelSetup] {ModelPath} or {SkinPath} is missing: copy Grey_Squirrel/squirrel.fbx and " +
                                 "squirrel_skin.png (and LICENSE.txt) from Zenthrall's PSX Woodland Wildlife free sample into " +
                                 Folder + " (git-ignored, never committed). Squirrel not built.");
                return;
            }
            SetUpSkin();
            SetUpModel();
            var controller = BuildController();
            var material = BuildMaterial();
            BuildPrefab(controller, material);
            AssetDatabase.SaveAssets();
            Debug.Log("[SquirrelSetup] built " + PrefabPath);
        }

        public static void BatchBuild() => Build();

        static void SetUpSkin()
        {
            var ti = (TextureImporter)AssetImporter.GetAtPath(SkinPath);
            bool dirty = ti.filterMode != FilterMode.Point || ti.mipmapEnabled ||
                         ti.textureCompression != TextureImporterCompression.Uncompressed;
            if (!dirty) return;
            ti.filterMode = FilterMode.Point;
            ti.mipmapEnabled = false;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.SaveAndReimport();
        }

        static void SetUpModel()
        {
            var mi = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
            mi.animationType = ModelImporterAnimationType.Generic;
            mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            mi.importAnimation = true;
            mi.materialImportMode = ModelImporterMaterialImportMode.None;
            mi.importCameras = false;
            mi.importLights = false;
            var clips = mi.defaultClipAnimations;
            foreach (var c in clips)
            {
                c.name = ClipName(c.takeName);
                bool oneShot = false;
                foreach (var s in OneShots) if (c.name.EndsWith("_" + s)) oneShot = true;
                c.loopTime = !oneShot;
            }
            mi.clipAnimations = clips;
            mi.SaveAndReimport();
        }

        /// <summary>FBX takes can carry an armature prefix ("SquirrelRig|Squirrel_Idle"); keep the action name.</summary>
        static string ClipName(string take)
        {
            int bar = take.LastIndexOf('|');
            return bar >= 0 ? take.Substring(bar + 1) : take;
        }

        public static AnimationClip Clip(string name)
        {
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(ModelPath))
                if (o is AnimationClip c && c.name == name) return c;
            return null;
        }

        static AnimatorController BuildController()
        {
            AssetDatabase.DeleteAsset(ControllerPath);
            var ac = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            ac.AddParameter("Alert", AnimatorControllerParameterType.Trigger);
            ac.AddParameter("Hop", AnimatorControllerParameterType.Trigger);
            ac.AddParameter("Idle", AnimatorControllerParameterType.Trigger);
            var sm = ac.layers[0].stateMachine;

            var idle = sm.AddState("Idle");
            idle.motion = Require(Idle);
            sm.defaultState = idle;
            var alert = sm.AddState("Alert");
            alert.motion = Require(Alert);
            var hop = sm.AddState("Hop");
            hop.motion = Require(Hop);

            // Any state can be sent to Alert, Hop or back to Idle; Alert holds its last pose until told otherwise,
            // one Hop goes back to Idle by itself.
            foreach (var (state, trigger) in new[] { (alert, "Alert"), (hop, "Hop"), (idle, "Idle") })
            {
                var t = sm.AddAnyStateTransition(state);
                t.AddCondition(AnimatorConditionMode.If, 0, trigger);
                t.hasExitTime = false;
                t.duration = 0.08f;
                t.canTransitionToSelf = false;
            }
            var back = hop.AddTransition(idle);
            back.hasExitTime = true;
            back.exitTime = 1f;
            back.duration = 0.1f;
            return ac;
        }

        static AnimationClip Require(string name)
        {
            var c = Clip(name);
            if (c == null) throw new System.InvalidOperationException($"[SquirrelSetup] {ModelPath} has no clip {name}");
            return c;
        }

        static Material BuildMaterial()
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (m == null)
            {
                m = new Material(Shader.Find("GraveyardShift/Toon"));
                AssetDatabase.CreateAsset(m, MaterialPath);
            }
            m.shader = Shader.Find("GraveyardShift/Toon");
            m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(SkinPath));
            m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_EmissionMap", null);
            m.SetColor("_EmissionColor", Color.black);
            // A 0.27 m animal: the default outline (sized for props) would swallow it.
            m.SetFloat("_OutlineWidth", 0.0015f);
            EditorUtility.SetDirty(m);
            return m;
        }

        static void BuildPrefab(AnimatorController controller, Material material)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            var root = new GameObject("PF_Squirrel");
            try
            {
                var body = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
                body.name = "Model";
                foreach (var r in body.GetComponentsInChildren<Renderer>())
                {
                    var mats = r.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++) mats[i] = material;
                    r.sharedMaterials = mats;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                }
                var animator = body.GetComponent<Animator>();
                if (animator == null) animator = body.AddComponent<Animator>();
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
