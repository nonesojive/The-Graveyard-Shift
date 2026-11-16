using GraveyardShift.Gameplay.Player;
using UnityEditor;
using UnityEngine;

namespace GraveyardShift.EditorTools
{
    /// <summary>
    /// Builds the first-person arms under the camera pivot: coat sleeves and work gloves, the lantern hanging
    /// from the left hand, and one digging tool per ToolTier gripped in the right hand (bare hands, garden
    /// spade, wooden shovel, iron shovel). Tools are placed from their real model length: the blade tip sits
    /// at a point low in front of you and the shaft runs up through the glove, so a shovel is held mid-shaft
    /// at full size rather than shrunk and floating.
    ///
    /// Camera-space metres. At 60° vertical FOV (16:9) the frame at depth z spans about ±0.58z vertically
    /// and ±1.03z horizontally.
    /// </summary>
    public static class ViewModelSetup
    {
        const string ForgeDir = "Assets/_Game/Art/Prefabs";
        const string MatDir = "Assets/_Game/Art/Materials";

        // Shoulders sit just off-screen below; wrists are where the gloves show.
        static readonly Vector3 RightShoulder = new(0.5f, -0.72f, 0.22f);
        static readonly Vector3 RightWrist = new(0.36f, -0.3f, 0.72f);
        static readonly Vector3 LeftShoulder = new(-0.5f, -0.72f, 0.22f);
        static readonly Vector3 LeftWrist = new(-0.38f, -0.2f, 0.72f);

        /// <summary>Where the stack of loot rides: centre, between the hands.</summary>
        public static readonly Vector3 StackAnchor = new(0.02f, -0.6f, 1.05f);

        public static PlayerViewModel Build(Transform pivot)
        {
            var sleeve = Tint("M_Toon_View_Sleeve", new Color(0.24f, 0.26f, 0.34f));
            var cuff = Tint("M_Toon_View_Cuff", new Color(0.36f, 0.3f, 0.26f));
            var glove = Tint("M_Toon_View_Glove", new Color(0.58f, 0.4f, 0.25f));
            var woodShovel = Tint("M_Toon_Tool_Wood", new Color(0.62f, 0.42f, 0.27f));

            var root = new GameObject("ViewModel").transform;
            root.SetParent(pivot, false);
            var right = Arm(root, "RightArm", RightShoulder, RightWrist, sleeve, cuff, glove);
            var left = Arm(root, "LeftArm", LeftShoulder, LeftWrist, sleeve, cuff, glove);

            // Lantern hangs below the left glove by its ring.
            var lantern = Place("PF_Hand_Lantern", left, "Lantern");
            if (lantern != null)
            {
                const float s = 0.42f;
                float h = ModelHeight(lantern) * s;
                lantern.transform.localScale = Vector3.one * s;
                lantern.transform.localPosition = (LeftWrist - LeftShoulder) + new Vector3(0.01f, -h - 0.015f, 0.02f);
                lantern.transform.localRotation = Quaternion.Euler(0f, 25f, 0f);
            }

            // One tool per tier. Blade tips low in front, shafts up through the right glove.
            var tools = new GameObject[4];
            // The trowel models its blade at the top (handle at the base), so it is held by the base, blade out front.
            tools[1] = Tool("PF_Tool_Garden_Spade", right, bladeTip: new Vector3(0.22f, -0.36f, 1.12f), grip: 0.15f, null, "GardenSpade", bladeAtTop: true);
            tools[2] = Tool("PF_Shovel", right, bladeTip: new Vector3(0.16f, -0.4f, 1.65f), grip: 0.9f, woodShovel, "WoodenShovel");
            tools[3] = Tool("PF_Shovel", right, bladeTip: new Vector3(0.16f, -0.4f, 1.65f), grip: 0.9f, null, "IronShovel");

            var vm = pivot.gameObject.AddComponent<PlayerViewModel>();
            var so = new SerializedObject(vm);
            so.FindProperty("rightArm").objectReferenceValue = right;
            so.FindProperty("leftArm").objectReferenceValue = left;
            var toolsProp = so.FindProperty("tools");
            toolsProp.arraySize = tools.Length;
            for (int i = 0; i < tools.Length; i++) toolsProp.GetArrayElementAtIndex(i).objectReferenceValue = tools[i];
            // Bare hands scoop (forward, down and curl); tools stab along their shaft.
            var motions = new (float rate, Vector3 offset, Vector3 tilt)[]
            {
                (2.2f, new Vector3(-0.1f, -0.2f, 0.24f), new Vector3(40f, 0f, -10f)),
                (2.8f, new Vector3(-0.05f, -0.16f, 0.22f), new Vector3(22f, 0f, 0f)),
                (3.0f, new Vector3(-0.04f, -0.2f, 0.28f), new Vector3(14f, 0f, 0f)),
                (3.2f, new Vector3(-0.04f, -0.2f, 0.28f), new Vector3(14f, 0f, 0f)),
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

        /// <summary>An arm rooted at the shoulder: sleeve to the wrist, a cuff, and a mitten-like glove.</summary>
        static Transform Arm(Transform parent, string name, Vector3 shoulder, Vector3 wrist, Material sleeve, Material cuff, Material glove)
        {
            var arm = new GameObject(name).transform;
            arm.SetParent(parent, false);
            arm.localPosition = shoulder;
            var dir = wrist - shoulder;
            var along = Quaternion.FromToRotation(Vector3.up, dir.normalized);
            Part(PrimitiveType.Cylinder, arm, "Sleeve", dir * 0.45f, along, new Vector3(0.11f, dir.magnitude * 0.45f, 0.11f), sleeve);
            Part(PrimitiveType.Cylinder, arm, "Cuff", dir * 0.9f, along, new Vector3(0.12f, 0.03f, 0.12f), cuff);
            Part(PrimitiveType.Sphere, arm, "Glove", dir, along, new Vector3(0.085f, 0.1f, 0.075f), glove);
            Part(PrimitiveType.Sphere, arm, "Thumb", dir + along * new Vector3(dir.x > 0 ? -0.04f : 0.04f, 0.015f, 0.025f), along,
                new Vector3(0.035f, 0.05f, 0.035f), glove);
            return arm;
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
