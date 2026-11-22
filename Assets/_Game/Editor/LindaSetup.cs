using System.Collections.Generic;
using System.Linq;
using GraveyardShift.Gameplay;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace GraveyardShift.EditorTools
{
    /// <summary>
    /// Builds PF_Linda (intro/onboarding Task 8): Linda Cryptkeeper-Hale, Onboarding Coordinator, on the mailman's body
    /// (Asset Forge's corpse-basic, nested like <see cref="MailmanSetup"/>) in her own palette variant
    /// (<see cref="Atmosphere.LindaPalette"/>: a dusty mauve cardigan), 1.05x his size, with props made of simple shapes
    /// on her bones: red cat-eye glasses (a code-made frame), a grey bun with a pencil through it, a green lanyard with
    /// an ID badge, and a clipboard held in front in her left hand. Her controller <c>AC_Linda</c> plays KayKit clips
    /// retargeted through the Humanoid avatar: Idle (Holding_B: both hands in front, the clipboard up), Talk (Working_B,
    /// the same hold with small gestures), and on a right-arm layer Flip (Interact: the right hand reaches over the board)
    /// (the wave goodbye is procedural, in <see cref="Linda"/>: KayKit's raises retarget to arms no higher than the
    /// shoulder on this chibi body, hidden behind the head). No collider, no light, out of the NavMesh build.
    /// Props are placed with the rig sampled in the Idle pose, so they sit where they belong while she stands. Review
    /// shots: the PlayMode <c>LindaShotTests</c> (Review/onboarding/linda_*.png), on the real Animator.
    /// </summary>
    public static class LindaSetup
    {
        const string GameDir = "Assets/_Game/Art/Prefabs/Game";
        public const string PrefabPath = GameDir + "/PF_Linda.prefab";
        const string AnimDir = "Assets/_Game/Art/Animations";
        public const string ControllerPath = AnimDir + "/AC_Linda.controller";
        const string MaskPath = AnimDir + "/AM_Linda_RightArm.mask";
        const string MinionClips = AnimDir + "/KayKit/Skeleton_Minion.fbx";
        const string ToolsClips = AnimDir + "/KayKit/Rig_Medium_Tools.fbx";
        const string MeshDir = "Assets/_Game/Art/Models/Generated";
        const string FrameMeshPath = MeshDir + "/SM_Linda_CatEyeFrame.asset";
        /// <summary>A touch taller than the mailman.</summary>
        public const float Scale = 1.05f;

        // The clips (KayKit's Rig_Medium character set, as on the minions).
        const string IdleClip = "Holding_B", TalkClip = "Working_B", FlipClip = "Interact";

        [MenuItem("Graveyard Shift/Art/Build Linda", priority = 24)]
        public static GameObject Build()
        {
            var controller = BuildController();
            var root = new GameObject("PF_Linda");
            var model = YardDressing.Nest("PF_CorpseBasic", root.transform, Vector3.zero, 0f, Vector3.one * Scale, "Model");
            var animator = model.GetComponentInChildren<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            animator.Rebind();

            var body = model.GetComponentInChildren<SkinnedMeshRenderer>();
            var palette = Atmosphere.LindaPalette();
            var mats = body.sharedMaterials;
            for (int i = 0; i < mats.Length; i++) mats[i] = palette;
            body.sharedMaterials = mats;

            var red = ViewModelSetup.Tint("M_Toon_Linda_Frames", Atmosphere.H("#E8484A"));      // palette cell 7
            var hair = ViewModelSetup.Tint("M_Toon_Linda_Hair", Atmosphere.H("#8A869E"));       // palette cell 9, steel lavender
            var pencil = ViewModelSetup.Tint("M_Toon_Linda_Pencil", Atmosphere.H("#FFC93C"));   // palette cell 0
            var lead = ViewModelSetup.Tint("M_Toon_Linda_Lead", Atmosphere.H("#2B1E2F"));       // palette cell 27
            var green = ViewModelSetup.Tint("M_Toon_Linda_Lanyard", Atmosphere.H("#1F9E5A"));   // palette cell 5, Necromancer green
            var card = ViewModelSetup.Tint("M_Toon_Linda_Paper", Atmosphere.H("#F2E8CF"));      // palette cell 24
            var board = ViewModelSetup.Tint("M_Toon_Linda_Board", Atmosphere.H("#665140"));     // palette cell 12, KayKit wood
            var steel = ViewModelSetup.Tint("M_Toon_Linda_Clip", Atmosphere.H("#6E7FA8"));      // palette cell 13

            float top;
            Transform pageHinge = null;
            var clips = Clips();
            var graph = PlayableGraph.Create("linda-build");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            AnimationMode.StartAnimationMode();
            try
            {
                // Pose her in Idle and place every prop on the posed bones (they keep that placement afterwards).
                var output = AnimationPlayableOutput.Create(graph, "out", animator);
                output.SetSourcePlayable(AnimationClipPlayable.Create(graph, clips[IdleClip]));
                AnimationMode.BeginSampling();
                AnimationMode.SamplePlayableGraph(graph, 0, 0f);
                AnimationMode.EndSampling();

                var head = animator.GetBoneTransform(HumanBodyBones.Head);
                var spine = animator.GetBoneTransform(HumanBodyBones.Spine) ?? animator.GetBoneTransform(HumanBodyBones.Hips);
                var leftHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
                var shape = Measure(body);
                top = shape.Top;

                // Cat-eye glasses over her eye sockets, the frame's flick up and out on each side.
                var glasses = Group("Glasses", head, shape.EyeMid + new Vector3(0f, 0f, 0.025f));
                var frame = FrameMesh();
                float lens = Mathf.Clamp(shape.EyeRadius * 0.95f, 0.05f, 0.075f);
                foreach (var side in new[] { -1f, 1f })
                {
                    var eye = side < 0f ? shape.EyeLeft : shape.EyeRight;
                    var go = new GameObject(side < 0f ? "LensL" : "LensR", typeof(MeshFilter), typeof(MeshRenderer));
                    go.GetComponent<MeshFilter>().sharedMesh = frame;
                    go.GetComponent<MeshRenderer>().sharedMaterial = red;
                    go.transform.SetPositionAndRotation(new Vector3(eye.x, eye.y, shape.EyeMid.z + 0.025f), Quaternion.identity);
                    go.transform.localScale = new Vector3(lens * side, lens, lens); // the left lens is the right one mirrored
                    go.transform.SetParent(glasses, true);
                }
                float gap = Mathf.Max(0.01f, (shape.EyeRight.x - shape.EyeLeft.x) - 2.2f * lens);
                Prop(PrimitiveType.Cube, glasses, "Bridge", new Vector3(shape.EyeMid.x, shape.EyeMid.y + lens * 0.25f, shape.EyeMid.z + 0.03f),
                    Quaternion.identity, new Vector3(gap + 0.02f, 0.012f, 0.012f), red);

                // A bun on the top-back of her head with a pencil pushed through it.
                var bunAt = new Vector3(shape.HeadCentre.x, shape.Top - 0.012f, shape.HeadCentre.z - shape.HeadRadius * 0.3f);
                var bun = Prop(PrimitiveType.Sphere, head, "Bun", bunAt, Quaternion.identity, new Vector3(0.22f, 0.16f, 0.22f) * Scale, hair);
                var pencilRot = Quaternion.Euler(0f, 0f, 62f);
                var p = Prop(PrimitiveType.Cylinder, bun, "Pencil", bunAt + new Vector3(0.01f, 0.03f, 0f), pencilRot, new Vector3(0.022f, 0.12f, 0.022f), pencil);
                Prop(PrimitiveType.Cylinder, bun, "PencilTip", bunAt + new Vector3(0.01f, 0.03f, 0f) + pencilRot * Vector3.up * 0.125f, pencilRot,
                    new Vector3(0.014f, 0.012f, 0.014f), lead);
                _ = p;
                top = Mathf.Max(top, bunAt.y + 0.08f * Scale);

                // Lanyard: a green V from either side of the neck to an ID badge on her chest, right of the clipboard.
                var badgeAt = new Vector3(0.1f * Scale, Mathf.Lerp(shape.ChestLow, shape.ChestHigh, 0.35f), shape.ChestFront + 0.012f);
                var lanyard = Group("Lanyard", spine, badgeAt);
                foreach (var side in new[] { -1f, 1f })
                {
                    var from = new Vector3(side * 0.075f * Scale, shape.ChestHigh, shape.ChestFront - 0.005f);
                    var to = badgeAt + new Vector3(side * 0.012f, 0.05f, -0.004f);
                    var mid = (from + to) * 0.5f;
                    var dir = to - from;
                    Prop(PrimitiveType.Cube, lanyard, side < 0f ? "StrapL" : "StrapR", mid, Quaternion.FromToRotation(Vector3.up, dir.normalized),
                        new Vector3(0.016f, dir.magnitude, 0.006f), green);
                }
                var badge = Prop(PrimitiveType.Cube, lanyard, "Badge", badgeAt, Quaternion.Euler(4f, 0f, -6f), new Vector3(0.075f, 0.095f, 0.008f), card);
                Prop(PrimitiveType.Cube, badge, "BadgeStripe", badgeAt + new Vector3(0f, 0.03f, 0.005f), Quaternion.Euler(4f, 0f, -6f), new Vector3(0.076f, 0.022f, 0.004f), green);

                // The clipboard, held in front in her left hand, its sheet facing out, tipped back a little.
                var lh = leftHand.position;
                var boardAt = new Vector3(lh.x + 0.13f * Scale, lh.y + 0.04f, Mathf.Max(lh.z, shape.ChestFront) + 0.035f);
                var boardRot = Quaternion.Euler(-12f, 0f, -6f);
                var clipboard = Prop(PrimitiveType.Cube, leftHand, "Clipboard", boardAt, boardRot, new Vector3(0.21f, 0.27f, 0.014f), board);
                Prop(PrimitiveType.Cube, clipboard, "Sheet", boardAt + boardRot * new Vector3(0f, -0.012f, 0.009f), boardRot, new Vector3(0.18f, 0.22f, 0.004f), card);
                Prop(PrimitiveType.Cube, clipboard, "Clip", boardAt + boardRot * new Vector3(0f, 0.125f, 0.012f), boardRot, new Vector3(0.075f, 0.03f, 0.016f), steel);
                // The top page, on a hinge under the clip: Linda flips it up and over on the Terms beat.
                var hinge = Group("PageHinge", clipboard, boardAt + boardRot * new Vector3(0f, 0.1f, 0.013f));
                hinge.rotation = boardRot;
                Prop(PrimitiveType.Cube, hinge, "Page", boardAt + boardRot * new Vector3(0f, -0.006f, 0.013f), boardRot, new Vector3(0.17f, 0.2f, 0.003f), card);
                pageHinge = hinge;
            }
            finally
            {
                AnimationMode.StopAnimationMode();
                graph.Destroy();
            }

            var linda = root.AddComponent<Linda>();
            var so = new SerializedObject(linda);
            so.FindProperty("animator").objectReferenceValue = animator;
            so.FindProperty("upperArm").objectReferenceValue = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            so.FindProperty("lowerArm").objectReferenceValue = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
            so.FindProperty("pageHinge").objectReferenceValue = pageHinge;
            so.FindProperty("headHeight").floatValue = top + 0.22f; // the bubble's tail just above the bun
            so.ApplyModifiedPropertiesWithoutUndo();

            // No collider at all; and out of the NavMesh bake whatever the surface collects (render meshes too).
            var nav = root.AddComponent<Unity.AI.Navigation.NavMeshModifier>();
            nav.ignoreFromBuild = true;

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            Debug.Log($"[LindaSetup] Built {PrefabPath} ({top:F2} m to the top of her bun).");
            return prefab;
        }

        // ───────────────────────────── the controller ─────────────────────────────

        static Dictionary<string, AnimationClip> Clips()
        {
            var all = AssetDatabase.LoadAllAssetsAtPath(MinionClips).OfType<AnimationClip>()
                .Concat(AssetDatabase.LoadAllAssetsAtPath(ToolsClips).OfType<AnimationClip>())
                .Where(c => !c.name.StartsWith("__preview__"));
            var map = new Dictionary<string, AnimationClip>();
            foreach (var c in all) map.TryAdd(c.name, c);
            foreach (var n in new[] { IdleClip, TalkClip, FlipClip })
                if (!map.ContainsKey(n)) throw new System.InvalidOperationException($"[LindaSetup] no KayKit clip '{n}'");
            return map;
        }

        /// <summary>AC_Linda: Idle and Talk on the base layer, Flip on a right-arm layer over an Empty state. The
        /// <see cref="Linda"/> component cross-fades between them by name hash; there are no parameters.</summary>
        static AnimatorController BuildController()
        {
            var clips = Clips();
            AssetDatabase.DeleteAsset(ControllerPath);
            var ac = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            var sm = ac.layers[0].stateMachine;
            var idle = sm.AddState("Idle");
            idle.motion = clips[IdleClip];
            var talk = sm.AddState("Talk");
            talk.motion = clips[TalkClip];
            talk.speed = 0.9f;
            sm.defaultState = idle;

            var layer = new AnimatorControllerLayer
            {
                name = "Gesture",
                defaultWeight = 1f,
                blendingMode = AnimatorLayerBlendingMode.Override,
                avatarMask = RightArmMask(),
                stateMachine = new AnimatorStateMachine { name = "Gesture", hideFlags = HideFlags.HideInHierarchy },
            };
            AssetDatabase.AddObjectToAsset(layer.stateMachine, ac);
            var empty = layer.stateMachine.AddState("Empty");
            layer.stateMachine.defaultState = empty;
            foreach (var (name, clip, speed) in new[] { ("Flip", clips[FlipClip], 0.8f) })
            {
                var s = layer.stateMachine.AddState(name);
                s.motion = clip;
                s.speed = speed;
                var back = s.AddTransition(empty);
                back.hasExitTime = true;
                back.exitTime = 0.9f;
                back.duration = 0.2f;
            }
            ac.AddLayer(layer);
            EditorUtility.SetDirty(ac);
            AssetDatabase.SaveAssets();
            return ac;
        }

        static AvatarMask RightArmMask()
        {
            var mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(MaskPath);
            bool isNew = mask == null;
            if (isNew) mask = new AvatarMask { name = "AM_Linda_RightArm" };
            for (int i = 0; i < (int)AvatarMaskBodyPart.LastBodyPart; i++)
            {
                var part = (AvatarMaskBodyPart)i;
                mask.SetHumanoidBodyPartActive(part, part is AvatarMaskBodyPart.RightArm or AvatarMaskBodyPart.RightFingers);
            }
            if (isNew) AssetDatabase.CreateAsset(mask, MaskPath);
            else EditorUtility.SetDirty(mask);
            return mask;
        }

        // ───────────────────────────── measuring the body ─────────────────────────────

        struct Shape
        {
            public float Top, HeadRadius, EyeRadius, ChestLow, ChestHigh, ChestFront;
            public Vector3 HeadCentre, EyeLeft, EyeRight, EyeMid;
        }

        /// <summary>Where her head, eyes and chest are in the posed body, read from the skinned mesh baked in that pose
        /// (palette cells: 24 the pupils, 18 the eye sockets).</summary>
        static Shape Measure(SkinnedMeshRenderer smr)
        {
            var mesh = new Mesh();
            smr.BakeMesh(mesh, false); // in the renderer's unscaled local space: its full transform puts it in the world
            var verts = mesh.vertices;
            var uv = mesh.uv;
            var t = smr.transform;
            var world = new Vector3[verts.Length];
            for (int i = 0; i < verts.Length; i++) world[i] = t.TransformPoint(verts[i]);
            Object.DestroyImmediate(mesh);

            int Cell(Vector2 u) => Mathf.Clamp((int)(u.y * 4), 0, 3) * 8 + Mathf.Clamp((int)(u.x * 8), 0, 7);
            var s = new Shape { Top = world.Max(v => v.y) };
            var animator = smr.GetComponentInParent<Animator>();
            float neck = animator.GetBoneTransform(HumanBodyBones.Head).position.y;
            var headVerts = world.Where(v => v.y > neck + 0.05f).ToArray();
            var hb = new Bounds(headVerts[0], Vector3.zero);
            foreach (var v in headVerts) hb.Encapsulate(v);
            s.HeadCentre = hb.center;
            s.HeadRadius = Mathf.Max(hb.extents.x, hb.extents.z);

            List<Vector3> Side(int cell, bool left) =>
                Enumerable.Range(0, world.Length).Where(i => Cell(uv[i]) == cell && (world[i].x < 0f) == left && world[i].y > neck).Select(i => world[i]).ToList();
            Vector3 Mean(List<Vector3> l) => l.Aggregate(Vector3.zero, (a, b) => a + b) / Mathf.Max(1, l.Count);
            var socketL = Side(18, true);
            var socketR = Side(18, false);
            var pupilL = Side(24, true);
            var pupilR = Side(24, false);
            // The pupils sit in the middle of each socket (the socket cell also paints the nose and mouth).
            s.EyeLeft = pupilL.Count > 0 ? Mean(pupilL) : s.HeadCentre + new Vector3(-0.1f, 0f, hb.extents.z);
            s.EyeRight = pupilR.Count > 0 ? Mean(pupilR) : s.HeadCentre + new Vector3(0.1f, 0f, hb.extents.z);
            s.EyeMid = (s.EyeLeft + s.EyeRight) * 0.5f;
            s.EyeMid.z = Mathf.Max(socketL.Concat(socketR).Concat(pupilL).Concat(pupilR).Select(v => v.z).DefaultIfEmpty(s.EyeMid.z).Max(), s.EyeMid.z);
            // Socket size: the socket-cell vertices close round the left pupil (not the nose or mouth).
            float r = 0f;
            foreach (var v in socketL)
            {
                float d = new Vector2(v.x - s.EyeLeft.x, v.y - s.EyeLeft.y).magnitude;
                if (d < 0.11f) r = Mathf.Max(r, d);
            }
            s.EyeRadius = r > 0f ? r : 0.06f;

            float hips = animator.GetBoneTransform(HumanBodyBones.Hips).position.y;
            s.ChestLow = hips + 0.05f;
            s.ChestHigh = neck - 0.02f;
            var front = world.Where(v => Mathf.Abs(v.x) < 0.09f && v.y > s.ChestLow && v.y < s.ChestHigh).Select(v => v.z).DefaultIfEmpty(0.15f);
            s.ChestFront = front.Max();
            Debug.Log($"[LindaSetup] top {s.Top:F2}, head {s.HeadCentre} r {s.HeadRadius:F2}, eyes {s.EyeLeft} {s.EyeRight} r {s.EyeRadius:F3}, chest {s.ChestLow:F2}-{s.ChestHigh:F2} front {s.ChestFront:F2}");
            return s;
        }

        // ───────────────────────────── props ─────────────────────────────

        static Transform Group(string name, Transform bone, Vector3 worldPos)
        {
            var g = new GameObject(name).transform;
            g.position = worldPos;
            g.SetParent(bone, true);
            return g;
        }

        static Transform Prop(PrimitiveType type, Transform parent, string name, Vector3 worldPos, Quaternion worldRot, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetPositionAndRotation(worldPos, worldRot);
            go.transform.localScale = size;
            go.transform.SetParent(parent, true); // keeps the world placement made in the posed rig
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go.transform;
        }

        /// <summary>
        /// One cat-eye lens frame (her right eye; the left is it mirrored): a flat ring about 2 units across, wider than
        /// tall, its outer top corner swept up into the cat-eye flick. Both faces drawn (the left lens has a negative
        /// scale). Saved as an asset so the prefab keeps it.
        /// </summary>
        static Mesh FrameMesh()
        {
            const int N = 28;
            var outer = new Vector3[N];
            var inner = new Vector3[N];
            for (int i = 0; i < N; i++)
            {
                float a = i * Mathf.PI * 2f / N;
                var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                // The flick: up and out (+x is her right, the outer side of the right eye), strongest at about 40 degrees.
                float flick = Mathf.Pow(Mathf.Max(0f, Mathf.Cos(a - 40f * Mathf.Deg2Rad)), 6f);
                float flatBottom = dir.y < 0f ? 0.88f : 1f;
                var o = new Vector2(dir.x * 1.18f, dir.y * 0.9f * flatBottom) * (1f + 0.5f * flick);
                outer[i] = new Vector3(o.x, o.y, 0f);
                inner[i] = new Vector3(dir.x * 0.86f, dir.y * 0.62f * flatBottom, 0f);
            }
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var tris = new List<int>();
            foreach (var face in new[] { 1f, -1f })
            {
                int start = v.Count;
                for (int i = 0; i < N; i++) { v.Add(outer[i] + new Vector3(0f, 0f, -face * 0.06f)); n.Add(new Vector3(0f, 0f, face)); }
                for (int i = 0; i < N; i++) { v.Add(inner[i] + new Vector3(0f, 0f, -face * 0.06f)); n.Add(new Vector3(0f, 0f, face)); }
                for (int i = 0; i < N; i++)
                {
                    int j = (i + 1) % N;
                    int o0 = start + i, o1 = start + j, i0 = start + N + i, i1 = start + N + j;
                    if (face > 0f) tris.AddRange(new[] { o0, i0, o1, o1, i0, i1 });
                    else tris.AddRange(new[] { o0, o1, i0, o1, i1, i0 });
                }
            }
            // Thin rims joining the two faces (outside and inside), so the frame has a little depth.
            foreach (var ring in new[] { outer, inner })
            {
                int start = v.Count;
                for (int i = 0; i < N; i++)
                {
                    var radial = new Vector3(ring[i].x, ring[i].y, 0f).normalized;
                    if (ring == inner) radial = -radial;
                    v.Add(ring[i] + new Vector3(0f, 0f, -0.06f)); n.Add(radial);
                    v.Add(ring[i] + new Vector3(0f, 0f, 0.06f)); n.Add(radial);
                }
                for (int i = 0; i < N; i++)
                {
                    int j = (i + 1) % N;
                    int a0 = start + i * 2, a1 = a0 + 1, b0 = start + j * 2, b1 = b0 + 1;
                    if (ring == outer) tris.AddRange(new[] { a0, b0, a1, a1, b0, b1 });
                    else tris.AddRange(new[] { a0, a1, b0, a1, b1, b0 });
                }
            }
            var mesh = new Mesh { name = "SM_Linda_CatEyeFrame" };
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            mesh.SetTriangles(tris, 0);
            var uvs = new Vector2[v.Count];
            for (int i = 0; i < uvs.Length; i++) uvs[i] = new Vector2(0.5f, 0.5f);
            mesh.uv = uvs;
            mesh.RecalculateBounds();

            if (!AssetDatabase.IsValidFolder(MeshDir)) AssetDatabase.CreateFolder("Assets/_Game/Art/Models", "Generated");
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(FrameMeshPath);
            if (existing != null)
            {
                EditorUtility.CopySerialized(mesh, existing);
                Object.DestroyImmediate(mesh);
                return existing;
            }
            AssetDatabase.CreateAsset(mesh, FrameMeshPath);
            return mesh;
        }
    }
}
