using GraveyardShift.Gameplay.Player;
using UnityEditor;
using UnityEngine;

namespace GraveyardShift.EditorTools
{
    /// <summary>
    /// Builds the first-person view model under the camera pivot, after Can 'Em All (owner, 2026-11-23): the lantern
    /// floating up in the top left (necro magic); a chunky gloved right hand and sleeve holding the current tool low in
    /// the bottom-right corner (garden spade, wooden shovel, iron shovel per ToolTier; the axe; the pickaxe); and two
    /// jab fists for bare hands, hidden until a blow. Hands and tools sit under <c>Hands</c>, which PlayerViewModel
    /// scales so they always look as at a 60° FOV; the lantern is outside it. The holding hand pivots at the shoulder
    /// for strokes and the view model lags a little behind turns. Tools are placed from their real model length,
    /// their shaft through the glove. (2026-11-16 to 11-23 it was tool only, no arms.)
    ///
    /// Camera-space metres, laid out for 60° vertical FOV (16:9): the frame at depth z spans about ±0.58z
    /// vertically and ±1.03z horizontally.
    /// </summary>
    public static class ViewModelSetup
    {
        const string ForgeDir = "Assets/_Game/Art/Prefabs";
        const string MatDir = "Assets/_Game/Art/Materials";

        // The shoulder sits off-screen below; the glove is in the bottom-right corner (Can 'Em All: ~0.8 across, ~0.9 down).
        static readonly Vector3 RightShoulder = new(0.5f, -0.72f, 0.22f);
        static readonly Vector3 RightWrist = new(0.37f, -0.27f, 0.6f);
        /// <summary>A right jab at full reach: just right of and below the crosshair (Can 'Em All: ~0.59 across, ~0.71 down).
        /// The left jab mirrors it.</summary>
        // Owner, 2026-11-23: the jabs were a little too close together in the middle (was x 0.115, ~0.59 across);
        // now ~0.66 across for the right fist, ~0.34 for the left.
        static readonly Vector3 JabReach = new(0.2f, -0.15f, 0.62f);
        /// <summary>Where a jabbing forearm runs back to (off-screen, bottom corner).</summary>
        static readonly Vector3 JabShoulder = new(0.4f, -0.6f, 0.05f);
        /// <summary>Degrees the axe turns on its handle so its edge, not its flat, leads the chop.</summary>
        const float AxeEdgeTurn = 90f;
        /// <summary>Glove, cuff and sleeve colours (work glove leather, a dusty company-green jacket).</summary>
        static readonly Color GloveColor = new(0.54f, 0.38f, 0.26f), CuffColor = new(0.42f, 0.29f, 0.2f),
            SleeveColor = new(0.34f, 0.4f, 0.23f), SleeveBandColor = new(0.25f, 0.29f, 0.17f);
        /// <summary>
        /// Where the lantern floats (owner, 2026-11-18: in the top left of the screen, held up by necro magic).
        /// The player's realtime light sits just behind it.
        /// </summary>
        // Critic pass 6: up in the corner, bigger; night-6 playtest (2026-11-21): 0.08 further left (was -0.74).
        public static readonly Vector3 LanternFloat = new(-0.82f, 0.33f, 1.0f);

        /// <summary>Where the stack of loot rides: centre, between the hands.</summary>
        public static readonly Vector3 StackAnchor = new(0.02f, -0.6f, 1.05f);

        /// <summary>The layer the hands, tools and lantern draw on (ProjectSettings/TagManager, index 8).</summary>
        public const int ViewModelLayer = 8;
        public const string ViewModelCameraName = "ViewModelCamera";

        /// <summary>
        /// Playtest 2026-11-23: the floating lantern pushed into the stair walls. The view model goes on its own layer,
        /// which the world camera no longer draws; an overlay camera stacked on it draws only that layer after clearing
        /// depth, so walls can never cover the hands, tools or lantern. PlayerViewModel keeps its FOV equal to the main
        /// camera's, so the fixed-hands-FOV scaling is unchanged. No shadows from or onto the view model.
        /// </summary>
        public static Camera OverlayCamera(Camera main)
        {
            var root = main.transform.Find("ViewModel");
            if (root != null)
                foreach (var t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = ViewModelLayer;
            main.cullingMask &= ~(1 << ViewModelLayer);
            var go = new GameObject(ViewModelCameraName);
            go.transform.SetParent(main.transform, false);
            var cam = go.AddComponent<Camera>();
            cam.cullingMask = 1 << ViewModelLayer;
            cam.nearClipPlane = 0.01f;
            cam.farClipPlane = 6f;
            cam.fieldOfView = main.fieldOfView;
            var data = UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(cam);
            data.renderType = UnityEngine.Rendering.Universal.CameraRenderType.Overlay;
            data.renderShadows = false;
            var mainData = UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(main);
            if (!mainData.cameraStack.Contains(cam)) mainData.cameraStack.Add(cam);
            foreach (var r in root != null ? root.GetComponentsInChildren<Renderer>(true) : new Renderer[0])
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
            return cam;
        }

        public static PlayerViewModel Build(Transform pivot)
        {
            var woodShovel = Tint("M_Toon_Tool_Wood", new Color(0.62f, 0.42f, 0.27f));

            var root = new GameObject("ViewModel").transform;
            root.SetParent(pivot, false);
            var hands = new GameObject("Hands").transform;
            hands.SetParent(root, false);
            var right = Hand(hands, "RightHand", RightShoulder);
            var left = Hand(root, "LanternFloat", LanternFloat);

            var glove = Tint("M_Toon_Glove", GloveColor);
            var cuff = Tint("M_Toon_GloveCuff", CuffColor);
            var sleeve = Tint("M_Toon_Sleeve", SleeveColor);
            var band = Tint("M_Toon_SleeveBand", SleeveBandColor);
            // The holding hand: a fist round the shaft at the wrist point, the sleeve running back to the shoulder.
            var grip = Arm(right, "Glove", RightWrist - RightShoulder, (RightShoulder - RightWrist).normalized, 1f, glove, cuff, sleeve, band);
            // The jabs, built at full reach; PlayerViewModel pulls them back out of view and hides them at rest.
            var rightFist = Arm(hands, "RightFist", JabReach, (JabShoulder - JabReach).normalized, 1f, glove, cuff, sleeve, band);
            var mirror = new Vector3(-1f, 1f, 1f);
            var leftFist = Arm(hands, "LeftFist", Vector3.Scale(JabReach, mirror), Vector3.Scale(JabShoulder - JabReach, mirror).normalized, -1f, glove, cuff, sleeve, band);
            rightFist.gameObject.SetActive(false);
            leftFist.gameObject.SetActive(false);

            // The lantern floats with its middle on the float point, wisps of green magic circling it.
            var lantern = Place("PF_Hand_Lantern", left, "Lantern");
            if (lantern != null)
            {
                const float s = 0.9f;
                float h = ModelHeight(lantern) * s;
                lantern.transform.localScale = Vector3.one * s;
                lantern.transform.localPosition = new Vector3(0f, -h * 0.5f, 0f);
                lantern.transform.localRotation = Quaternion.Euler(0f, 25f, 0f);
                // Lit glass (critic pass 9: the panes were flat cream and read unlit): cells 25 and 30 glow. Night-6
                // playtest (owner, 2026-11-21: "yellow looks weird get it shifted a bit more too green"): a warm necro
                // green, hue ~76-85 deg (was #FFC24A / #FFD36A over #E89A2E), matching NecroVfx.LanternGreen.
                var lit = Atmosphere.PaletteVariant("HandLantern",
                    (25, Atmosphere.H("#C4E860"), Atmosphere.H("#8CC83A")), (30, Atmosphere.H("#D6F282"), Atmosphere.H("#8CC83A")));
                foreach (var r in lantern.GetComponentsInChildren<Renderer>()) r.sharedMaterial = lit;
                NecroVfx.LanternWisps(left, Mathf.Max(0.09f, h * 0.5f));
            }

            // One tool per tier. Blade tips low in front, shafts up through the right glove.
            var tools = new GameObject[4];
            // The trowel models its blade at the top (handle at the base), so it is held by the base, blade out front.
            tools[1] = Tool("PF_Tool_Garden_Spade", right, bladeTip: new Vector3(0.22f, -0.36f, 1.12f), grip: 0.15f, null, "GardenSpade", bladeAtTop: true);
            tools[2] = Tool("PF_Shovel", right, bladeTip: new Vector3(0.16f, -0.42f, 1.6f), grip: 0.9f, woodShovel, "WoodenShovel");
            tools[3] = Tool("PF_Shovel", right, bladeTip: new Vector3(0.16f, -0.42f, 1.6f), grip: 0.9f, null, "IronShovel");
            // The axe and the pickaxe (2026-11-18), one model each for every tier: held near the end of the handle
            // and carried upright like Can 'Em All's bat, head high on the right and leaning in a little; the axe shows
            // its blade side on, the pick is turned so its points run front to back.
            var axe = Tool("PF_Goods_Axe", right, bladeTip: new Vector3(0.3f, 0.38f, 0.95f), grip: 0.1f, null, "Axe", bladeAtTop: true);
            var pick = Tool("PF_Tool_Pickaxe", right, bladeTip: new Vector3(0.32f, 0.36f, 0.95f), grip: 0.1f, null, "Pickaxe", bladeAtTop: true);
            if (pick != null) pick.transform.localRotation *= Quaternion.Euler(0f, 90f, 0f);
            // Owner, 2026-11-23: the axe looked like it hit with its flat side. Turned a quarter on its handle so the
            // edge faces away from you and leads the chop.
            if (axe != null) axe.transform.localRotation *= Quaternion.Euler(0f, AxeEdgeTurn, 0f);

            var vm = pivot.gameObject.AddComponent<PlayerViewModel>();
            var so = new SerializedObject(vm);
            so.FindProperty("hands").objectReferenceValue = hands;
            so.FindProperty("rightArm").objectReferenceValue = right;
            so.FindProperty("leftArm").objectReferenceValue = left;
            so.FindProperty("rightFist").objectReferenceValue = rightFist;
            so.FindProperty("leftFist").objectReferenceValue = leftFist;
            // Upright tools come down through a bigger arc to land low in front, whipping in a little to the left.
            SetMotion(so.FindProperty("chop"), new Vector3(-0.06f, -0.1f, 0.12f), new Vector3(35f, -8f, 6f));
            SetMotion(so.FindProperty("mine"), new Vector3(-0.05f, -0.12f, 0.14f), new Vector3(40f, -6f, 0f));
            var toolsProp = so.FindProperty("tools");
            toolsProp.arraySize = tools.Length;
            for (int i = 0; i < tools.Length; i++) toolsProp.GetArrayElementAtIndex(i).objectReferenceValue = tools[i];
            so.FindProperty("axe").objectReferenceValue = axe;
            so.FindProperty("pick").objectReferenceValue = pick;
            // Tools stab along their shaft (index 0, bare hands, is unused: they jab). Arms-feel pass (2026-11-23): mostly
            // a push down the shaft with a small tip, so the blade lands in view instead of dropping off the bottom
            // (it used to pitch the whole arm 20-26 degrees from the shoulder).
            var motions = new (float rate, Vector3 offset, Vector3 tilt)[]
            {
                (2.2f, new Vector3(-0.1f, -0.2f, 0.24f), new Vector3(40f, 0f, -10f)),
                (2.8f, new Vector3(-0.06f, -0.08f, 0.26f), new Vector3(8f, 0f, 0f)),
                (3.0f, new Vector3(-0.05f, -0.08f, 0.32f), new Vector3(6f, 0f, 0f)),
                (3.2f, new Vector3(-0.05f, -0.08f, 0.32f), new Vector3(6f, 0f, 0f)),
            };
            var motionProp = so.FindProperty("motions");
            motionProp.arraySize = motions.Length;
            for (int i = 0; i < motions.Length; i++)
            {
                var e = motionProp.GetArrayElementAtIndex(i);
                e.FindPropertyRelative("rate").floatValue = motions[i].rate;
                e.FindPropertyRelative("offset").vector3Value = motions[i].offset;
                e.FindPropertyRelative("tilt").vector3Value = motions[i].tilt;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            return vm;
        }

        static void SetMotion(SerializedProperty p, Vector3 offset, Vector3 tilt)
        {
            p.FindPropertyRelative("offset").vector3Value = offset;
            p.FindPropertyRelative("tilt").vector3Value = tilt;
        }

        /// <summary>
        /// A chunky mitten fist and sleeve (palette toon primitives): the fist centred on <paramref name="wrist"/>
        /// (parent space), the forearm running back along <paramref name="toElbow"/>. <paramref name="side"/> is +1 for
        /// the right hand, -1 for the left (the thumb goes on the inside). Its +Z points from the elbow to the fist.
        /// </summary>
        static Transform Arm(Transform parent, string name, Vector3 wrist, Vector3 toElbow, float side,
            Material glove, Material cuff, Material sleeve, Material band)
        {
            var arm = new GameObject(name).transform;
            arm.SetParent(parent, false);
            arm.localPosition = wrist;
            arm.localRotation = Quaternion.LookRotation(-toElbow, Vector3.up);
            var along = Quaternion.Euler(90f, 0f, 0f); // primitives' long axis (Y) onto the forearm (Z)
            // The fist: a rounded block, knuckles a touch wider than deep, with a thumb over the top on the inside.
            Part(PrimitiveType.Sphere, arm, "Fist", new Vector3(0f, 0f, 0.015f), Quaternion.identity, new Vector3(0.12f, 0.105f, 0.13f), glove);
            Part(PrimitiveType.Sphere, arm, "Knuckles", new Vector3(0f, 0.012f, 0.05f), Quaternion.identity, new Vector3(0.11f, 0.08f, 0.07f), glove);
            Part(PrimitiveType.Capsule, arm, "Thumb", new Vector3(-0.045f * side, 0.03f, 0.03f), along * Quaternion.Euler(0f, 0f, 20f * side),
                new Vector3(0.042f, 0.036f, 0.042f), glove);
            // The glove's cuff, then the sleeve back to (and past) the bottom of the frame, with a band at its end.
            Part(PrimitiveType.Cylinder, arm, "Cuff", new Vector3(0f, -0.004f, -0.065f), along, new Vector3(0.105f, 0.03f, 0.1f), cuff);
            const float length = 0.5f;
            Part(PrimitiveType.Cylinder, arm, "Sleeve", new Vector3(0f, -0.006f, -0.09f - length * 0.5f), along, new Vector3(0.115f, length * 0.5f, 0.11f), sleeve);
            Part(PrimitiveType.Cylinder, arm, "SleeveBand", new Vector3(0f, -0.006f, -0.105f), along, new Vector3(0.122f, 0.018f, 0.117f), band);
            return arm;
        }

        /// <summary>An invisible pivot (where a shoulder would be) that the held prop hangs off; it pivots
        /// for the dig stroke, which swings the prop the way an arm would.</summary>
        static Transform Hand(Transform parent, string name, Vector3 shoulder)
        {
            var hand = new GameObject(name).transform;
            hand.SetParent(parent, false);
            hand.localPosition = shoulder;
            return hand;
        }

        /// <summary>A tool with its base (blade tip) at <paramref name="bladeTip"/> and the shaft through the wrist at
        /// fraction <paramref name="grip"/> of its length, blade face toward the camera.</summary>
        static GameObject Tool(string prefab, Transform arm, Vector3 bladeTip, float grip, Material material, string name, bool bladeAtTop = false)
        {
            var go = Place(prefab, arm, name);
            if (go == null) return null;
            var shoulder = arm.localPosition; // the arm root, in camera space
            var wristWorld = RightWrist;      // camera space
            float length = ModelHeight(go);
            Vector3 up, basePoint;
            float scale;
            if (!bladeAtTop)
            {
                // Base = blade tip; the shaft runs up through the hand at `grip` of the length.
                up = (wristWorld - bladeTip).normalized;
                scale = (wristWorld - bladeTip).magnitude / (grip * length);
                basePoint = bladeTip;
            }
            else
            {
                // Base = handle end; held at `grip` from the base, the blade tip at the far end.
                up = (bladeTip - wristWorld).normalized;
                scale = (bladeTip - wristWorld).magnitude / ((1f - grip) * length);
                basePoint = wristWorld - up * (grip * length * scale);
            }
            var face = Vector3.ProjectOnPlane(Vector3.back, up).normalized;
            go.transform.localScale = Vector3.one * scale;
            go.transform.localRotation = Quaternion.LookRotation(face, up);
            go.transform.localPosition = basePoint - shoulder; // arm-local
            if (material != null)
                foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                {
                    var mats = r.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++) mats[i] = material;
                    r.sharedMaterials = mats;
                }
            go.SetActive(false);
            return go;
        }

        static GameObject Place(string prefab, Transform parent, string name)
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>($"{ForgeDir}/{prefab}.prefab");
            if (src == null)
            {
                Debug.LogWarning($"[ViewModelSetup] {prefab} not imported yet; {name} left out (bare hands shown instead)");
                return null;
            }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(src, parent);
            go.name = name;
            foreach (var r in go.GetComponentsInChildren<Renderer>())
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; // no giant held-prop shadows
            return go;
        }

        /// <summary>The model's height at scale 1 (AssetForge models stand on y = 0).</summary>
        static float ModelHeight(GameObject go)
        {
            var t = go.transform;
            var keepPos = t.localPosition;
            var keepRot = t.localRotation;
            var keepScale = t.localScale;
            var keepParent = t.parent;
            t.SetParent(null, false);
            t.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            t.localScale = Vector3.one;
            float top = 0f;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true)) top = Mathf.Max(top, r.bounds.max.y);
            t.SetParent(keepParent, false);
            t.localPosition = keepPos;
            t.localRotation = keepRot;
            t.localScale = keepScale;
            return Mathf.Max(0.01f, top);
        }

        static void Part(PrimitiveType type, Transform parent, string name, Vector3 pos, Quaternion rot, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// <summary>A flat-colour copy of the palette toon material (white base map, tinted).</summary>
        internal static Material Tint(string name, Color color)
        {
            string path = $"{MatDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/M_Toon_Palette.mat"));
                AssetDatabase.CreateAsset(m, path);
            }
            m.SetTexture("_BaseMap", Texture2D.whiteTexture);
            m.SetColor("_BaseColor", color);
            m.SetTexture("_EmissionMap", Texture2D.blackTexture);
            EditorUtility.SetDirty(m);
            return m;
        }
    }
}
