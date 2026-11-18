using System.IO;
using UnityEditor;
using UnityEngine;

namespace GraveyardShift.EditorTools
{
    /// <summary>
    /// The Necromancer's portal (owner's own models, 2026-11-18): four AssetForge parts, graded so their
    /// painting survives, put together into Art/Prefabs/Game/PF_PortalArt:
    ///   Frame  the stone wall section with the arch (10 m tall), standing against the north wall;
    ///   Visual the swirl ring, hung in the arch, under a pivot the Portal component spins;
    ///   Logo   the eye keystone on top of the frame;
    ///   Base   the rune slab, flattened into a 6 x 4 m dais under the deposit point (walkable, 0.3 m).
    /// The green parts glow: each glowing part gets a copy of its material whose emission map is a mask of
    /// the bright greens in its own texture. Local space matches the Portal object: +z is toward the wall,
    /// which is <see cref="WallZ"/> metres behind the deposit point. Returns null if a part isn't imported.
    /// </summary>
    public static class PortalSetup
    {
        public const string PrefabPath = "Assets/_Game/Art/Prefabs/Game/PF_PortalArt.prefab";
        const string ForgeDir = "Assets/_Game/Art/Prefabs";
        const string GlowDir = "Assets/_Game/Art/Textures/Portal";
        const string MaterialDir = "Assets/_Game/Art/Materials/Portal";

        /// <summary>The north wall's face, behind the deposit point (GreyboxSetup's apronDepth).</summary>
        public const float WallZ = 3.5f;
        const float PlinthDepth = 0.4f;           // the wall's plinth sticks out this far
        const float OpeningCentre = 0.43f;        // the arch opening's centre, as a share of the frame's height
        const float SwirlDepthScale = 0.5f;
        const float LogoDrop = 1.25f;           // the keystone sits on the lintel, this far below the pillar caps       // the swirl model is 3.9 m deep; half of that sits in the arch
        static readonly Vector3 DaisScale = new(1.8f, 0.6f, 1.8f); // the 0.5 m slab as a 6 x 0.3 x 4 m dais

        [MenuItem("Graveyard Shift/Art/Build Portal", priority = 24)]
        public static GameObject Build()
        {
            var frame = Load("PF_PortalFrame");
            var swirl = Load("PF_PortalSwirl");
            var logo = Load("PF_PortalLogo");
            var dais = Load("PF_PortalBase");
            if (frame == null || swirl == null || logo == null || dais == null)
            {
                Debug.LogWarning("[PortalSetup] the portal parts aren't all imported (AssetForge > Import Pending); " +
                                 "the scene keeps the greybox portal.");
                return null;
            }
            Directory.CreateDirectory(GlowDir);
            Directory.CreateDirectory(MaterialDir);

            var root = new GameObject("PF_PortalArt");
            // The forge parts face +z; the portal faces the yard (-z).
            var facing = Quaternion.Euler(0f, 180f, 0f);

            var f = Place(frame, root.transform, "Frame", facing);
            var fb = Bounds(f);
            f.transform.localPosition = new Vector3(0f, 0f, WallZ - PlinthDepth - fb.extents.z);
            fb = Bounds(f);
            var col = f.AddComponent<BoxCollider>(); // the swirl fills the arch: nothing walks through
            col.center = f.transform.InverseTransformPoint(fb.center);
            col.size = new Vector3(fb.size.x, fb.size.y, fb.size.z);

            // The spin pivot sits at the swirl's centre, so the ring turns in place.
            var pivot = new GameObject("Visual").transform;
            pivot.SetParent(root.transform, false);
            var s = Place(swirl, pivot, "Swirl", facing);
            s.transform.localScale = new Vector3(1f, 1f, SwirlDepthScale);
            var sb = Bounds(s);
            float centreY = fb.size.y * OpeningCentre;
            pivot.localPosition = new Vector3(0f, centreY, fb.center.z + fb.extents.z - sb.extents.z - 0.2f);
            s.transform.localPosition = new Vector3(0f, -sb.extents.y, 0f);
            Glow(s, "PortalSwirl", 2.4f);

            var l = Place(logo, root.transform, "Logo", facing);
            var lb = Bounds(l);
            // The pillar caps are the frame's top; the lintel between them is about a metre lower.
            l.transform.localPosition = new Vector3(0f, fb.max.y - LogoDrop, fb.min.z + lb.extents.z + 0.1f);
            Glow(l, "PortalLogo", 2f);

            var d = Place(dais, root.transform, "Dais", facing);
            d.transform.localScale = DaisScale;
            var db = Bounds(d);
            d.transform.localPosition = new Vector3(0f, 0f, fb.min.z - db.extents.z + 0.6f); // tucked under the frame's foot
            db = Bounds(d);
            var dc = d.AddComponent<BoxCollider>();
            dc.center = d.transform.InverseTransformPoint(db.center);
            dc.size = new Vector3(db.size.x / DaisScale.x, db.size.y / DaisScale.y, db.size.z / DaisScale.z);
            // No glow on the slab: its painted greens read as three flat tiles (critic, 2026-11-18); the
            // round rune NecroVfx lays on top is the dais's glow now. The slab is darkened so the rune has contrast.
            foreach (var r in d.GetComponentsInChildren<Renderer>())
            {
                if (r.sharedMaterial == null) continue;
                const string darkPath = "Assets/_Game/Art/Materials/Portal/M_PortalBase_Dark.mat";
                var dark = AssetDatabase.LoadAssetAtPath<Material>(darkPath);
                if (dark == null)
                {
                    dark = new Material(r.sharedMaterial);
                    AssetDatabase.CreateAsset(dark, darkPath);
                }
                else if (dark != r.sharedMaterial) dark.CopyPropertiesFromMaterial(r.sharedMaterial);
                dark.SetColor("_BaseColor", new Color(0.5f, 0.52f, 0.68f));
                dark.SetColor("_EmissionColor", Color.black);
                EditorUtility.SetDirty(dark);
                r.sharedMaterial = dark;
            }

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            Debug.Log($"[PortalSetup] Built {PrefabPath}: frame {fb.size}, swirl centre {centreY:0.0} m up.");
            return prefab;
        }

        /// <summary>Top of the dais, where things standing on the deposit point stand.</summary>
        public const float DaisHeight = 0.3f;

        static GameObject Load(string name) => AssetDatabase.LoadAssetAtPath<GameObject>($"{ForgeDir}/{name}.prefab");

        static GameObject Place(GameObject prefab, Transform parent, string name, Quaternion rotation)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.name = name;
            go.transform.localRotation = rotation;
            foreach (var c in go.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
            return go;
        }

        /// <summary>World-space bounds of every renderer under <paramref name="go"/> (the root is at the origin).</summary>
        static Bounds Bounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        /// <summary>
        /// Gives every renderer under <paramref name="part"/> a glowing copy of its material: the emission map is
        /// the part's own texture where it is bright green (the vortex, runes and eye), black elsewhere.
        /// </summary>
        static void Glow(GameObject part, string name, float strength)
        {
            foreach (var r in part.GetComponentsInChildren<Renderer>())
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    var src = mats[i];
                    if (src == null || !src.HasProperty("_BaseMap") || src.GetTexture("_BaseMap") is not Texture2D baseMap) continue;
                    var mask = GreenMask(baseMap, $"{GlowDir}/T_{name}_Glow.png");
                    if (mask == null) continue;
                    var path = $"{MaterialDir}/M_{name}_Glow.mat";
                    var glow = AssetDatabase.LoadAssetAtPath<Material>(path);
                    if (glow == null)
                    {
                        glow = new Material(src);
                        AssetDatabase.CreateAsset(glow, path);
                    }
                    else glow.CopyPropertiesFromMaterial(src);
                    glow.SetTexture("_EmissionMap", mask);
                    glow.SetColor("_EmissionColor", Color.white * strength);
                    EditorUtility.SetDirty(glow);
                    mats[i] = glow;
                }
                r.sharedMaterials = mats;
            }
        }

        /// <summary>The texture's bright greens kept, everything else black; saved at <paramref name="path"/>.</summary>
        static Texture2D GreenMask(Texture2D source, string path)
        {
            var srcPath = AssetDatabase.GetAssetPath(source);
            if (string.IsNullOrEmpty(srcPath) || !File.Exists(srcPath)) return null;
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            tex.LoadImage(File.ReadAllBytes(srcPath)); // a readable copy, whatever the importer says
            var px = tex.GetPixels32();
            for (int i = 0; i < px.Length; i++)
            {
                var c = px[i];
                bool green = c.g > 115 && c.g > c.r * 1.35f && c.g > c.b * 1.2f;
                px[i] = green ? new Color32(c.r, c.g, c.b, 255) : new Color32(0, 0, 0, 255);
            }
            tex.SetPixels32(px);
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
