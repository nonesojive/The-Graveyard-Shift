using GraveyardShift.Gameplay;
using UnityEditor;
using UnityEngine;

namespace GraveyardShift.EditorTools
{
    /// <summary>
    /// Builds PF_Mailman: Asset Forge's half-rotted corpse (corpse-basic) dressed as Necromancer Industries'
    /// postman with greybox props on his bones: a navy cap with a brim, a leather satchel on a strap, and a
    /// sealed letter in his right hand. He idles with AssetForge's shared controller. Props are primitives in
    /// flat toon tints, placeholders until a proper mailman model is made.
    /// </summary>
    public static class MailmanSetup
    {
        const string GameDir = "Assets/_Game/Art/Prefabs/Game";
        public const string PrefabPath = GameDir + "/PF_Mailman.prefab";

        [MenuItem("Graveyard Shift/Art/Build Mailman", priority = 23)]
        public static GameObject Build()
        {
            var root = new GameObject("PF_Mailman");
            var model = YardDressing.Nest("PF_CorpseBasic", root.transform, Vector3.zero, 0f, Vector3.one, "Model");
            var animator = model.GetComponentInChildren<Animator>();
            animator.Rebind();

            var navy = ViewModelSetup.Tint("M_Toon_Mail_Navy", new Color(0.18f, 0.22f, 0.42f));
            var band = ViewModelSetup.Tint("M_Toon_Mail_Band", new Color(0.85f, 0.7f, 0.25f));
            var leather = ViewModelSetup.Tint("M_Toon_Mail_Leather", new Color(0.45f, 0.29f, 0.17f));
            var paper = ViewModelSetup.Tint("M_Toon_Mail_Paper", new Color(0.95f, 0.92f, 0.8f));
            var seal = ViewModelSetup.Tint("M_Toon_Mail_Seal", new Color(0.35f, 0.85f, 0.45f)); // Necromancer green

            // How tall he is: the top of his head, from the skinned mesh's bounds in the bind pose.
            float top = 0f;
            foreach (var r in model.GetComponentsInChildren<Renderer>()) top = Mathf.Max(top, r.bounds.max.y);
            var head = animator.GetBoneTransform(HumanBodyBones.Head);
            var hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
            var hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            var chest = animator.GetBoneTransform(HumanBodyBones.Chest) ?? animator.GetBoneTransform(HumanBodyBones.Spine);

            // Cap: a navy crown with a gold band, and a brim forward over the eyes.
            if (head != null)
            {
                var hp = head.position;
                Prop(PrimitiveType.Cylinder, head, "CapCrown", new Vector3(hp.x, top - 0.02f, hp.z), Quaternion.identity, new Vector3(0.36f, 0.06f, 0.36f), navy);
                Prop(PrimitiveType.Cylinder, head, "CapBand", new Vector3(hp.x, top - 0.065f, hp.z), Quaternion.identity, new Vector3(0.37f, 0.012f, 0.37f), band);
                Prop(PrimitiveType.Cube, head, "CapBrim", new Vector3(hp.x, top - 0.08f, hp.z + 0.2f), Quaternion.Euler(12f, 0f, 0f), new Vector3(0.26f, 0.015f, 0.14f), navy);
            }
            // Satchel on his left hip, on a strap across the chest.
            if (hips != null)
            {
                var p = hips.position;
                Prop(PrimitiveType.Cube, hips, "Satchel", p + new Vector3(0.22f, -0.04f, 0.02f), Quaternion.Euler(0f, 0f, -8f), new Vector3(0.1f, 0.2f, 0.24f), leather);
                Prop(PrimitiveType.Cube, hips, "SatchelFlap", p + new Vector3(0.275f, 0.03f, 0.02f), Quaternion.identity, new Vector3(0.02f, 0.09f, 0.25f), leather);
            }
            if (chest != null)
            {
                var p = chest.position;
                Prop(PrimitiveType.Cube, chest, "Strap", p + new Vector3(0f, 0f, 0.13f), Quaternion.Euler(0f, 0f, 38f), new Vector3(0.04f, 0.5f, 0.02f), leather);
            }
            // The newsletter in his right hand, sealed in green wax.
            if (hand != null)
            {
                var p = hand.position;
                Prop(PrimitiveType.Cube, hand, "Letter", p + new Vector3(0.04f, 0f, 0.06f), Quaternion.Euler(0f, 0f, 10f), new Vector3(0.2f, 0.14f, 0.012f), paper);
                Prop(PrimitiveType.Cylinder, hand, "Seal", p + new Vector3(0.04f, 0f, 0.07f), Quaternion.Euler(90f, 0f, 0f), new Vector3(0.04f, 0.004f, 0.04f), seal);
            }

            var mail = root.AddComponent<Mailman>();
            YardDressing.AddTrunk(root, 0.3f); // so you bump into him rather than through him

            // A faint necro-green pool on the floor round his feet (playtest, 2026-11-20): he reads as someone waiting
            // for you against the dim workshop floor. A GlowDecal quad, not a light; it comes and goes with him.
            var pool = GameObject.CreatePrimitive(PrimitiveType.Quad);
            pool.name = "WaitingGlow";
            Object.DestroyImmediate(pool.GetComponent<Collider>());
            pool.transform.SetParent(root.transform, false);
            pool.transform.localPosition = new Vector3(0f, 0.05f, 0f);
            pool.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            pool.transform.localScale = Vector3.one * 2.4f;
            var poolR = pool.GetComponent<MeshRenderer>();
            poolR.sharedMaterial = WaitingGlowMaterial();
            poolR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            poolR.receiveShadows = false;

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            Debug.Log($"[MailmanSetup] Built {PrefabPath} ({top:F2} m tall).");
            return prefab;
        }

        /// <summary><c>M_GlowPool_Mailman</c>: a subtle additive GlowDecal pool in the summon magic's green.</summary>
        static Material WaitingGlowMaterial()
        {
            const string dir = "Assets/_Game/Art/Atmosphere";
            System.IO.Directory.CreateDirectory(dir);
            string path = dir + "/M_GlowPool_Mailman.mat";
            var shader = Shader.Find("GraveyardShift/GlowDecal");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            else if (m.shader != shader) m.shader = shader;
            m.SetColor("_Color", new Color(0.45f, 1f, 0.55f, 0.22f));
            m.SetFloat("_Falloff", 2.2f);
            m.SetFloat("_Wobble", 0.05f);
            EditorUtility.SetDirty(m);
            return m;
        }

        static void Prop(PrimitiveType type, Transform bone, string name, Vector3 worldPos, Quaternion worldRot, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetPositionAndRotation(worldPos, worldRot);
            go.transform.localScale = size;
            go.transform.SetParent(bone, true); // keeps the world placement made in the bind pose
            go.GetComponent<Renderer>().sharedMaterial = mat;
        }
    }
}
