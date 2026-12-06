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
        // Held tools (playtest 3, 2026-11-21: they stood upright beside the hand). Each is seated on KayKit's
        // `handslot.r`, the grip point in the closed right fist that the Tools clips (Digging, Chopping, Pickaxing,
        // Holding_*) were animated for: the haft runs along the slot's +Y (the left hand lies along it in Digging)
        // and the swing moves along the slot's X (measured from the clips, see the task-6 report).
        // Grip = the point on the tool model (unscaled, model space; pivot at the bottom, haft up +Y) that sits in the
        // fist, measured from each mesh; Yaw = turn about the haft so the head works in the swing plane.
        public readonly struct ToolSeat
        {
            public readonly string Prefab, Name;
            public readonly float Scale, Yaw;
            public readonly Vector3 Grip;
            public ToolSeat(string prefab, string name, float scale, Vector3 grip, float yaw)
            { Prefab = prefab; Name = name; Scale = scale; Grip = grip; Yaw = yaw; }
        }
        // Shovel (1.0 m model, blade 0-0.4, haft 0.4-0.8, T-grip 0.8-1.0): the right hand just above the blade, so in
        // Digging the haft runs up through the left hand to the T-grip; blade face square to the swing (yaw 90).
        public static readonly ToolSeat ShovelSeat = new("PF_Shovel", "Shovel", 0.7f, new Vector3(0f, 0.45f, 0f), 90f);
        // Axe (0.58 m, handle 0-0.23 at x -0.06, head 0.23-0.58, edge on +x): gripped at the end of the handle; the
        // chop moves along the slot's -X, so the edge (+x) is turned to lead it (yaw 180).
        public static readonly ToolSeat AxeSeat = new("PF_Goods_Axe", "Axe", 0.95f, new Vector3(-0.06f, 0.06f, 0f), 180f);
        // Pickaxe (0.77 m, handle 0-0.5, head across x at 0.54-0.62): both hands near the end (the left 0.1 m below
        // the right in Pickaxing), the head's points in the swing plane (yaw 0).
        public static readonly ToolSeat PickSeat = new("PF_Tool_Pickaxe", "Pickaxe", 0.8f, new Vector3(0f, 0.15f, 0f), 0f);
        // Hammer (KayKit goods hammer, 0.45 m: handle 0-0.2 centred on the haft, a two-faced head 0.2-0.44 across x):
        // carpenters (Coffin Contract) grip it near the end of the handle like the axe and hammer at the bench with the
        // Chopping clip; the head's faces lie along the swing (yaw 0, symmetric). Scale 1.1 (~0.5 m in the fist).
        public static readonly ToolSeat HammerSeat = new("PF_Goods_Hammer", "Hammer", 1.1f, new Vector3(0f, 0.06f, 0f), 0f);
        /// <summary>KayKit's grip bone under the right hand (Rig_Medium: the skeleton minion and the rogue).</summary>
        public const string HandSlot = "handslot.r";

        // Where the carried stack sits in the rest pose: just above the top of the skull (minion is 1.2 m).
        public static readonly Vector3 StackAnchor = new(0f, 1.22f, 0f);
        const string HoldMaskPath = AnimDir + "/AM_Minion_RightArm.mask";

        [MenuItem("Graveyard Shift/Art/Build Minion", priority = 22)]
        public static MinionBrain Build()
        {
            ConfigureMinionClipsImport();
            ConfigureToolsImport();
            var controller = BuildController(out float awakenLength);
            BuildZombie(controller, awakenLength);
            if (AssetDatabase.LoadAssetAtPath<GameObject>(ForgeIntern) != null)
                BuildPrefab(controller, awakenLength, ForgeIntern, InternPath, "PF_Intern");
            else Debug.LogWarning($"[MinionSetup] {ForgeIntern} isn't imported: interns use the plain skeleton.");
            return BuildPrefab(controller, awakenLength, ForgeMinion, PrefabPath, "PF_Minion");
        }

        /// <summary>
        /// The locomotion clips must loop (playtest 3: Walking_D_Skeletons and Running_A were imported with loop time
        /// off, so a minion played one stride, held its last frame and slid along the NavMesh).
        /// </summary>
        public static readonly string[] LoopingMinionClips = { "Idle", "Walking_D_Skeletons", "Running_A" };

        static void ConfigureMinionClipsImport()
        {
            if (AssetImporter.GetAtPath(MinionClips) is not ModelImporter mi)
                throw new System.InvalidOperationException($"[MinionSetup] {MinionClips} is missing");
            var clips = mi.clipAnimations.Length > 0 ? mi.clipAnimations : mi.defaultClipAnimations;
            bool dirty = false;
            foreach (var c in clips)
            {
                if (System.Array.IndexOf(LoopingMinionClips, c.name) < 0 || c.loopTime) continue;
                c.loopTime = true;
                dirty = true;
            }
            if (!dirty) return;
            mi.clipAnimations = clips;
            mi.SaveAndReimport();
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
            var holdAtSide = Clip(ToolsClips, "Holding_B");    // arm down, tool upright in the fist at the side
            var holdOnShoulder = Clip(ToolsClips, "Holding_C"); // forearm up, the head over the shoulder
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

            // "Hold": the right arm only, over walking and standing, holding the tool the way KayKit's Tools clips
            // do (the walk's own fist turns the haft flat forward). Tool 0 shovel at the side, 1 axe and 2 pick on
            // the shoulder (readable from the owner's behind-above view). MinionAnimator weights it 1 while a tool
            // shows and the minion isn't working (the work clips own the whole body) or rising.
            ac.AddParameter("Tool", AnimatorControllerParameterType.Float);
            var holdTree = new BlendTree { name = "HoldTool", blendType = BlendTreeType.Simple1D, blendParameter = "Tool", useAutomaticThresholds = false, hideFlags = HideFlags.HideInHierarchy };
            AssetDatabase.AddObjectToAsset(holdTree, ac);
            holdTree.AddChild(holdAtSide, 0f);
            holdTree.AddChild(holdOnShoulder, 1f);
            holdTree.AddChild(holdOnShoulder, 2f);
            var holdLayer = new AnimatorControllerLayer
            {
                name = "Hold",
                defaultWeight = 0f,
                blendingMode = AnimatorLayerBlendingMode.Override,
                avatarMask = RightArmMask(),
                stateMachine = new AnimatorStateMachine { name = "Hold", hideFlags = HideFlags.HideInHierarchy },
            };
            AssetDatabase.AddObjectToAsset(holdLayer.stateMachine, ac);
            var holdState = holdLayer.stateMachine.AddState("Hold");
            holdState.motion = holdTree;
            holdLayer.stateMachine.defaultState = holdState;
            ac.AddLayer(holdLayer);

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

        /// <summary>The Hold layer's mask (saved: a layer needs its mask as an asset): the right arm and fingers.</summary>
        static AvatarMask RightArmMask()
        {
            var mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(HoldMaskPath);
            bool isNew = mask == null;
            if (isNew) mask = new AvatarMask { name = "AM_Minion_RightArm" };
            for (int i = 0; i < (int)AvatarMaskBodyPart.LastBodyPart; i++)
            {
                var part = (AvatarMaskBodyPart)i;
                mask.SetHumanoidBodyPartActive(part, part is AvatarMaskBodyPart.RightArm or AvatarMaskBodyPart.RightFingers);
            }
            if (isNew) AssetDatabase.CreateAsset(mask, HoldMaskPath);
            else EditorUtility.SetDirty(mask);
            return mask;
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

            // Diggers hold the KayKit shovel, loggers the axe, miners the pickaxe, all in the right fist (an intern
            // swaps between the three; MinionAnimator shows the one for the job).
            var slot = GripSlot(animator);
            var shovel = HeldTool(root, slot, ShovelSeat);
            var axe = HeldTool(root, slot, AxeSeat);
            var pick = HeldTool(root, slot, PickSeat);
            // Carpenters, smiths and interns (who craft last) hold the hammer; sawyers use the axe (no saw in the kit).
            // Every minion prefab gets the same tools, PF_Minion (the plain skeleton) serves carpenter, sawyer and smith.
            var hammer = HeldTool(root, slot, HammerSeat);

            Wire(root, animator, anchor, awakenLength, shovel, axe, pick, hammer);
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, outPath);
            Object.DestroyImmediate(root);
            Debug.Log($"[MinionSetup] Built {outPath} (awaken {awakenLength:0.00}s).");
            return prefab.GetComponent<MinionBrain>();
        }

        /// <summary>The grip point in the right fist: KayKit's handslot.r, else the right hand bone itself.</summary>
        static Transform GripSlot(Animator animator)
        {
            var hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
            if (hand == null) return null;
            var slot = FindDeep(hand, HandSlot);
            if (slot == null) Debug.LogWarning($"[MinionSetup] {animator.name} has no {HandSlot}: tools sit on the hand bone.");
            return slot != null ? slot : hand;
        }

        /// <summary>
        /// The tool under the grip slot, its <see cref="ToolSeat.Grip"/> point on the slot's origin and its haft (+Y)
        /// along the slot's +Y, turned <see cref="ToolSeat.Yaw"/> about it. Local, so it holds in every pose.
        /// </summary>
        static GameObject HeldTool(GameObject root, Transform slot, ToolSeat seat)
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/_Game/Art/Prefabs/{seat.Prefab}.prefab");
            if (slot == null || src == null)
            {
                Debug.LogWarning($"[MinionSetup] no {seat.Prefab}: minions doing that job hold nothing.");
                return null;
            }
            var tool = (GameObject)PrefabUtility.InstantiatePrefab(src, root.transform);
            tool.name = seat.Name;
            tool.transform.SetParent(slot, false);
            float parentScale = slot.lossyScale.x; // 1 on the KayKit rigs; kept honest if a rig is ever scaled
            float s = seat.Scale / parentScale;
            var rot = Quaternion.Euler(0f, seat.Yaw, 0f);
            tool.transform.localRotation = rot;
            tool.transform.localScale = Vector3.one * s;
            tool.transform.localPosition = -(rot * (seat.Grip * s));
            tool.SetActive(false);
            return tool;
        }

        /// <summary>The agent, carry stack, brain and animator driver every minion has.</summary>
        static void Wire(GameObject root, Animator animator, Transform anchor, float awakenLength,
            GameObject shovel, GameObject axe, GameObject pick, GameObject hammer)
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
            dso.FindProperty("hammerTool").objectReferenceValue = hammer;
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

            Wire(root, animator, anchor, awakenLength, null, null, null, null);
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
