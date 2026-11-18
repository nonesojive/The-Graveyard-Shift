using System.Linq;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Minions;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace GraveyardShift.EditorTools
{
    /// <summary>
    /// Builds the minions: the skeleton (interns, diggers, loggers, miners) from the AssetForge KayKit minion
    /// (PF_SkeletonMinion) holding a shovel, an axe and a pickaxe (MinionAnimator shows the one for its job),
    /// and the zombie hauler from Asset Forge's zombie-basic (PF_ZombieBasic, Humanoid, so the same clips
    /// play on it). Imports the KayKit "Tools" clips (Digging, Chopping, Pickaxing) as Humanoid, builds
    /// AC_Minion, and wraps the forge prefabs into Art/Prefabs/Game/PF_Minion and PF_Zombie with the agent,
    /// carry stack, brain and animator driver. AC_Character (AssetForge's shared controller) is left alone.
    /// </summary>
    public static class MinionSetup
    {
        const string AnimDir = "Assets/_Game/Art/Animations";
        const string MinionClips = AnimDir + "/KayKit/Skeleton_Minion.fbx";   // Idle, walks, Awaken, etc.
        const string ToolsClips = AnimDir + "/KayKit/Rig_Medium_Tools.fbx";   // Digging, Holding_A
        const string ControllerPath = AnimDir + "/AC_Minion.controller";
        const string ForgeMinion = "Assets/_Game/Art/Prefabs/PF_SkeletonMinion.prefab";
        const string PrefabPath = "Assets/_Game/Art/Prefabs/Game/PF_Minion.prefab";
        // The Skeleton Intern wears KayKit's hooded Rogue (owner, 2026-11-18) so it stands out from the rest.
        const string ForgeIntern = "Assets/_Game/Art/Prefabs/PF_SkeletonRogue.prefab";
        public const string InternPath = "Assets/_Game/Art/Prefabs/Game/PF_Intern.prefab";
        const string ForgeZombie = "Assets/_Game/Art/Prefabs/PF_ZombieBasic.prefab";
        public const string ZombiePath = "Assets/_Game/Art/Prefabs/Game/PF_Zombie.prefab";
        // The axe and pick, upright beside the hand in the rest pose, gripped near the end of the handle.
        const float AxeScale = 0.95f, PickScale = 0.8f;
        static readonly Vector3 AxeGripOffset = new(0f, -0.1f, 0f), PickGripOffset = new(0f, -0.12f, 0f);

        // Where the carried stack sits in the rest pose: just above the top of the skull (minion is 1.2 m).
        public static readonly Vector3 StackAnchor = new(0f, 1.22f, 0f);
        const float ShovelScale = 0.7f;
        static readonly Vector3 ShovelGripOffset = new(0f, -0.45f, 0f);
        const float ShovelYaw = 90f;

        [MenuItem("Graveyard Shift/Art/Build Minion", priority = 22)]
        public static MinionBrain Build()
        {
            ConfigureToolsImport();
            var controller = BuildController(out float awakenLength);
            BuildZombie(controller, awakenLength);
            if (AssetDatabase.LoadAssetAtPath<GameObject>(ForgeIntern) != null)
                BuildPrefab(controller, awakenLength, ForgeIntern, InternPath, "PF_Intern");
            else Debug.LogWarning($"[MinionSetup] {ForgeIntern} isn't imported: interns use the plain skeleton.");
            return BuildPrefab(controller, awakenLength, ForgeMinion, PrefabPath, "PF_Minion");
        }

        static void ConfigureToolsImport()
        {
            if (AssetImporter.GetAtPath(ToolsClips) is not ModelImporter mi)
                throw new System.InvalidOperationException($"[MinionSetup] {ToolsClips} is missing");
            bool dirty = mi.animationType != ModelImporterAnimationType.Human || mi.clipAnimations.Length == 0;
            if (!dirty) return;

            mi.animationType = ModelImporterAnimationType.Human;
            mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            mi.materialImportMode = ModelImporterMaterialImportMode.None;
            mi.importAnimation = true;
            mi.SaveAndReimport(); // takes are only known after a first import
            var clips = mi.defaultClipAnimations;
            foreach (var c in clips)
                c.loopTime = c.name.EndsWith("ing") || c.name.StartsWith("Holding") || c.name.StartsWith("Working");
            mi.clipAnimations = clips;
            mi.SaveAndReimport();

            var avatar = AssetDatabase.LoadAllAssetsAtPath(ToolsClips).OfType<Avatar>().FirstOrDefault();
            if (avatar == null || !avatar.isValid || !avatar.isHuman)
            {
                // Fall back to the minion's own avatar (same KayKit Rig_Medium skeleton).
                var minionAvatar = AssetDatabase.LoadAllAssetsAtPath(MinionClips).OfType<Avatar>().First();
                mi.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
                mi.sourceAvatar = minionAvatar;
                mi.SaveAndReimport();
                Debug.LogWarning("[MinionSetup] Tools rig did not auto-map to Humanoid; copied the minion's avatar.");
            }
        }

        static AnimationClip Clip(string path, string name)
        {
            var clip = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>()
                .FirstOrDefault(c => c.name == name);
            if (clip == null) throw new System.InvalidOperationException($"[MinionSetup] no clip '{name}' in {path}");
            return clip;
        }

        static AnimatorController BuildController(out float awakenLength)
        {
            var idle = Clip(MinionClips, "Idle");
            var walk = Clip(MinionClips, "Walking_D_Skeletons");
            var run = Clip(MinionClips, "Running_A");
            var awaken = Clip(MinionClips, "Skeletons_Awaken_Floor");
            var dig = Clip(ToolsClips, "Digging");
            var chop = Clip(ToolsClips, "Chopping");
            var mine = Clip(ToolsClips, "Pickaxing");
            var hold = Clip(ToolsClips, "Holding_A");
            awakenLength = awaken.length;

            AssetDatabase.DeleteAsset(ControllerPath);
            var ac = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            ac.AddParameter("Speed", AnimatorControllerParameterType.Float);
            ac.AddParameter("Digging", AnimatorControllerParameterType.Bool);
            ac.AddParameter("Chopping", AnimatorControllerParameterType.Bool);
            ac.AddParameter("Mining", AnimatorControllerParameterType.Bool);
            ac.AddParameter("Awaken", AnimatorControllerParameterType.Trigger);

            var sm = ac.layers[0].stateMachine;
            var loco = ac.CreateBlendTreeInController("Locomotion", out var tree, 0);
            tree.blendType = BlendTreeType.Simple1D;
            tree.blendParameter = "Speed";
            tree.useAutomaticThresholds = false;
            tree.AddChild(idle, 0f);
            tree.AddChild(walk, 1.2f);
            tree.AddChild(run, 3.5f);
            sm.defaultState = loco;

            // One work state per job, each in and out of locomotion on its own bool.
            foreach (var (state, clip, param) in new[] { ("Dig", dig, "Digging"), ("Chop", chop, "Chopping"), ("Mine", mine, "Mining") })
            {
                var work = sm.AddState(state);
                work.motion = clip;
                var to = loco.AddTransition(work);
                to.hasExitTime = false; to.duration = 0.15f;
                to.AddCondition(AnimatorConditionMode.If, 0f, param);
                var from = work.AddTransition(loco);
                from.hasExitTime = false; from.duration = 0.2f;
                from.AddCondition(AnimatorConditionMode.IfNot, 0f, param);
            }

            var awakenState = sm.AddState("Awaken");
            awakenState.motion = awaken;
            var toAwaken = sm.AddAnyStateTransition(awakenState);
            toAwaken.hasExitTime = false; toAwaken.duration = 0f; toAwaken.canTransitionToSelf = false;
            toAwaken.AddCondition(AnimatorConditionMode.If, 0f, "Awaken");
            var fromAwaken = awakenState.AddTransition(loco);
            fromAwaken.hasExitTime = true; fromAwaken.exitTime = 0.95f; fromAwaken.duration = 0.15f;

            // No "Carry" layer: the arms-forward Holding pose hid the stack behind the big skull, so the
            // stack rides on the head instead (see BuildPrefab). MinionAnimator skips the layer if absent.
            _ = hold;

            EditorUtility.SetDirty(ac);
            AssetDatabase.SaveAssets();
            return ac;
        }

        static Transform FindDeep(Transform t, string name)
        {
            if (t.name == name) return t;
            foreach (Transform c in t)
            {
                var r = FindDeep(c, name);
                if (r != null) return r;
            }
            return null;
        }

        public static AvatarMask UpperBodyMask()
        {
            var mask = new AvatarMask();
            for (int i = 0; i < (int)AvatarMaskBodyPart.LastBodyPart; i++)
            {
                var part = (AvatarMaskBodyPart)i;
                bool on = part is AvatarMaskBodyPart.LeftArm or AvatarMaskBodyPart.RightArm
                    or AvatarMaskBodyPart.LeftFingers or AvatarMaskBodyPart.RightFingers or AvatarMaskBodyPart.Head;
                mask.SetHumanoidBodyPartActive(part, on);
            }
            return mask;
        }

        static MinionBrain BuildPrefab(AnimatorController controller, float awakenLength, string forgePath, string outPath, string rootName)
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(forgePath);
            if (src == null) throw new System.InvalidOperationException($"[MinionSetup] missing {forgePath} (AssetForge)");

            var root = new GameObject(rootName);
            var model = (GameObject)PrefabUtility.InstantiatePrefab(src, root.transform);
            model.name = "Model";
            var animator = model.GetComponentInChildren<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

            // The stack rides on top of the skull, parented to the head bone so it bobs with the shamble.
            var head = animator.GetBoneTransform(HumanBodyBones.Head);
            var anchor = new GameObject("StackAnchor").transform;
            anchor.SetParent(root.transform, false);
            anchor.localPosition = StackAnchor;
            if (head != null) anchor.SetParent(head, true);

            // Diggers carry the KayKit shovel in the right hand (MinionAnimator hides it on haulers).
            GameObject shovel = null;
            var hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
            var shovelSrc = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Art/Prefabs/PF_Shovel.prefab");
            if (hand != null && shovelSrc != null)
            {
                shovel = (GameObject)PrefabUtility.InstantiatePrefab(shovelSrc, root.transform);
                shovel.name = "Shovel";
                shovel.transform.localScale = Vector3.one * ShovelScale;
                // Rest pose (T-pose): shovel upright beside the hand, gripped about two thirds up the handle.
                shovel.transform.position = hand.position + ShovelGripOffset;
                shovel.transform.rotation = Quaternion.Euler(0f, ShovelYaw, 0f);
                shovel.transform.SetParent(hand, true);
            }

            // Loggers hold the KayKit axe, miners the pickaxe (an intern swaps between all three).
            var axe = HeldTool(root, hand, "PF_Goods_Axe", "Axe", AxeScale, AxeGripOffset);
            var pick = HeldTool(root, hand, "PF_Tool_Pickaxe", "Pickaxe", PickScale, PickGripOffset);

            Wire(root, animator, anchor, awakenLength, shovel, axe, pick);
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, outPath);
            Object.DestroyImmediate(root);
            Debug.Log($"[MinionSetup] Built {outPath} (awaken {awakenLength:0.00}s).");
            return prefab.GetComponent<MinionBrain>();
        }

        static GameObject HeldTool(GameObject root, Transform hand, string prefab, string name, float scale, Vector3 gripOffset)
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/_Game/Art/Prefabs/{prefab}.prefab");
            if (hand == null || src == null)
            {
                Debug.LogWarning($"[MinionSetup] no {prefab}: minions doing that job hold nothing.");
                return null;
            }
            var tool = (GameObject)PrefabUtility.InstantiatePrefab(src, root.transform);
            tool.name = name;
            tool.transform.localScale = Vector3.one * scale;
            tool.transform.position = hand.position + gripOffset;
            tool.transform.rotation = Quaternion.Euler(0f, ShovelYaw, 0f);
            tool.transform.SetParent(hand, true);
            tool.SetActive(false);
            return tool;
        }

        /// <summary>The agent, carry stack, brain and animator driver every minion has.</summary>
        static void Wire(GameObject root, Animator animator, Transform anchor, float awakenLength,
            GameObject shovel, GameObject axe, GameObject pick)
        {
            var agent = root.AddComponent<NavMeshAgent>();
            agent.radius = 0.3f;
            agent.height = 1.2f;
            agent.angularSpeed = 540f;
            agent.acceleration = 20f;
            agent.stoppingDistance = 0.2f;

            var carry = root.AddComponent<CarryStack>();
            var cso = new SerializedObject(carry);
            cso.FindProperty("stackAnchor").objectReferenceValue = anchor;
            cso.FindProperty("carriedScale").floatValue = 0.8f;
            cso.ApplyModifiedPropertiesWithoutUndo();

            root.AddComponent<MinionBrain>();
            var drive = root.AddComponent<MinionAnimator>();
            var dso = new SerializedObject(drive);
            dso.FindProperty("animator").objectReferenceValue = animator;
            dso.FindProperty("digTool").objectReferenceValue = shovel;
            dso.FindProperty("axeTool").objectReferenceValue = axe;
            dso.FindProperty("pickTool").objectReferenceValue = pick;
            dso.FindProperty("awakenSeconds").floatValue = awakenLength * 0.95f;
            dso.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// The zombie hauler (owner, 2026-11-18: zombies are the haulers): Asset Forge's zombie-basic on the same
        /// controller (it is Humanoid, so the KayKit clips retarget), the stack riding on its head, no tools.
        /// </summary>
        static void BuildZombie(AnimatorController controller, float awakenLength)
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(ForgeZombie);
            if (src == null) { Debug.LogWarning($"[MinionSetup] missing {ForgeZombie}: zombies fall back to skeletons."); return; }
            var root = new GameObject("PF_Zombie");
            var model = (GameObject)PrefabUtility.InstantiatePrefab(src, root.transform);
            model.name = "Model";
            var animator = model.GetComponentInChildren<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

            float top = 1.25f;
            foreach (var r in model.GetComponentsInChildren<Renderer>()) top = Mathf.Max(top, r.bounds.max.y);
            var head = animator.GetBoneTransform(HumanBodyBones.Head);
            var anchor = new GameObject("StackAnchor").transform;
            anchor.SetParent(root.transform, false);
            anchor.localPosition = new Vector3(0f, top - 0.02f, 0f);
            if (head != null) anchor.SetParent(head, true);

            Wire(root, animator, anchor, awakenLength, null, null, null);
            PrefabUtility.SaveAsPrefabAsset(root, ZombiePath);
            Object.DestroyImmediate(root);
            Debug.Log($"[MinionSetup] Built {ZombiePath}.");
        }

        // ───────────────────────────── Review ─────────────────────────────

        /// <summary>
        /// Stands four minions in a row near <paramref name="at"/>, each posed by sampling the real
        /// controller clips in edit mode: rising, walking, digging, and walking with the carry layer
        /// (with two bones on the stack anchor). Returns the root so the caller can delete it.
        /// </summary>
        public static GameObject PoseLineup(Vector3 at, Quaternion facing)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            var lineup = new GameObject("MinionLineup");
            lineup.transform.SetPositionAndRotation(at, facing);
            var poses = new (string clip, string path, float t, bool carry)[]
            {
                ("Skeletons_Awaken_Floor", MinionClips, 0.45f, false),
                ("Walking_D_Skeletons", MinionClips, 0.3f, false),
                ("Digging", ToolsClips, 0.35f, false),
                ("Walking_D_Skeletons", MinionClips, 0.1f, true),
            };
            var bone = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Art/Prefabs/Game/PF_LootSet_Bones.prefab");
            // AnimationMode reverts earlier samples when a new sampling pass starts, so build every
            // graph first and sample them all in one pass.
            var graphs = new System.Collections.Generic.List<PlayableGraph>();
            for (int i = 0; i < poses.Length; i++)
            {
                var m = (GameObject)PrefabUtility.InstantiatePrefab(prefab, lineup.transform);
                m.transform.localPosition = new Vector3((i - 1.5f) * 1.3f, 0f, 0f);
                var animator = m.GetComponentInChildren<Animator>();
                animator.Rebind(); // an edit-mode Animator isn't initialised until rebound
                var graph = PlayableGraph.Create("pose");
                graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                var output = AnimationPlayableOutput.Create(graph, "out", animator);
                var mixer = AnimationLayerMixerPlayable.Create(graph, 2);
                var baseClip = AnimationClipPlayable.Create(graph, Clip(poses[i].path, poses[i].clip));
                baseClip.SetApplyFootIK(true);
                baseClip.SetTime(poses[i].t * baseClip.GetAnimationClip().length);
                graph.Connect(baseClip, 0, mixer, 0);
                mixer.SetInputWeight(0, 1f);
                var hold = AnimationClipPlayable.Create(graph, Clip(ToolsClips, "Holding_A"));
                hold.SetTime(0.2f);
                graph.Connect(hold, 0, mixer, 1);
                mixer.SetLayerMaskFromAvatarMask(1, UpperBodyMask());
                mixer.SetInputWeight(1, 0f); // the Holding layer was dropped; kept wired for comparison
                output.SetSourcePlayable(mixer);
                graphs.Add(graph);
                if (poses[i].carry && bone != null)
                {
                    var anchor = m.GetComponent<CarryStack>() != null
                        ? FindDeep(m.transform, "StackAnchor") : null;
                    if (anchor == null) continue;
                    for (int b = 0; b < 2; b++)
                    {
                        var item = (GameObject)PrefabUtility.InstantiatePrefab(bone, anchor);
                        item.transform.localPosition = new Vector3(0f, b * 0.14f, 0f);
                        item.transform.localScale = Vector3.one * 0.8f;
                    }
                }
            }
            AnimationMode.StartAnimationMode();
            AnimationMode.BeginSampling();
            foreach (var g in graphs) AnimationMode.SamplePlayableGraph(g, 0, 0f);
            AnimationMode.EndSampling();
            foreach (var g in graphs) g.Destroy();
            return lineup;
        }
    }
}
