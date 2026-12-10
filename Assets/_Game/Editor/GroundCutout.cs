using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using GraveyardShift.Core.Map;

namespace GraveyardShift.EditorTools
{
    /// <summary>
    /// Real holes in the ground for open graves (2026-11-17). A grave's Opening quad (GraveOpening shader) marks
    /// the stencil; ground materials marked here don't draw there, so the pit built under the ground shows.
    /// Ground also casts no shadows: it is flat, and its shadow would only black out the inside of the pits.
    /// </summary>
    public static class GroundCutout
    {
        public const string OpeningMaterialPath = "Assets/_Game/Art/Materials/M_GraveOpening.mat";

        /// <summary>The Toon shader's outline pass, by its light mode (drawn by the renderers' ToonOutline feature).</summary>
        public const string OutlinePass = "ToonOutline";

        /// <summary>
        /// A ground material: skipped wherever a grave opening is (Toon shader stencil props), and drawn without its
        /// outline pass. That pass (inverted hull, Cull Front) runs before the opaques, so before any Opening has marked
        /// the stencil: it drew each ground slab's underside, 10 cm down, in the near-black outline colour right across
        /// every pit, and its depth hid the pit walls, floor and loot behind it (playtest, 2026-11-20: "pitch black").
        /// Ground has no outline anyway (width 0).
        /// </summary>
        public static void MarkGround(Material m) => MarkGround(m, GroundStencil.Level);

        /// <summary><see cref="MarkGround(Material)"/> for ground on a floor whose openings write <paramref name="stencilRef"/> (<see cref="GroundStencil"/>).</summary>
        public static void MarkGround(Material m, int stencilRef)
        {
            if (m == null || !m.HasProperty("_StencilComp")) return;
            m.SetFloat("_StencilRef", stencilRef);
            m.SetFloat("_StencilComp", (float)CompareFunction.NotEqual);
            m.SetShaderPassEnabled(OutlinePass, false);
            EditorUtility.SetDirty(m);
        }

        /// <summary>Every ground material a grave can stand on (the yard's and the districts' ground, paths and plazas).</summary>
        public static readonly string[] KnownGround =
        {
            "Assets/_Game/Art/Materials/M_Toon_Ground.mat",
            "Assets/_Game/Art/Materials/Districts/M_District_Ground_Forest.mat",
            "Assets/_Game/Art/Materials/Districts/M_District_Ground_Mine.mat",
            "Assets/_Game/Art/Materials/Districts/M_District_Ground_Mud.mat",
            "Assets/_Game/Art/Materials/Districts/M_District_Path_Dirt.mat",
            "Assets/_Game/Art/Materials/Districts/M_District_Path_Gravel.mat",
            "Assets/_Game/Art/Materials/Districts/M_District_Path_Mud.mat",
            "Assets/_Game/Art/Materials/Districts/M_District_Path_Stone.mat",
            "Assets/_Game/Art/Materials/Districts/M_District_Plaza.mat",
        };

        /// <summary>Re-marks <see cref="KnownGround"/> (run by every scene build).</summary>
        public static void MarkKnownGround()
        {
            foreach (var path in KnownGround) MarkGround(AssetDatabase.LoadAssetAtPath<Material>(path));
        }

        /// <summary>A ground renderer: casts no shadow (it would roof over every pit).</summary>
        public static void MarkGround(GameObject go)
        {
            foreach (var r in go.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.Off;
        }

        const string OpenTileMeshPath = "Assets/_Game/Art/Meshes/SM_Grave_Hole_Open.asset";

        /// <summary>
        /// KayKit's open-grave tile has a floor across its mouth, which would cover the pit. This copy drops the
        /// upward-facing triangles inside the mouth (below the rim), keeping the rim and its sloped inner walls.
        /// </summary>
        public static Mesh OpenTileMesh(Mesh src)
        {
            var b = src.bounds;
            // The mouth in tile units (2.2 m square tile, opening about 1.3 x 1.9 m at the bottom of the bevel).
            float mx = b.extents.x * 0.6f, mz = b.extents.z * 0.86f, below = b.min.y + b.size.y * 0.6f;
            var verts = src.vertices;
            var mesh = Object.Instantiate(src);
            mesh.name = "SM_Grave_Hole_Open";
            for (int s = 0; s < src.subMeshCount; s++)
            {
                var tris = src.GetTriangles(s);
                var keep = new System.Collections.Generic.List<int>(tris.Length);
                for (int i = 0; i < tris.Length; i += 3)
                {
                    Vector3 a = verts[tris[i]], c = verts[tris[i + 1]], d = verts[tris[i + 2]];
                    var centre = (a + c + d) / 3f;
                    var n = Vector3.Cross(c - a, d - a).normalized;
                    bool floor = n.y > 0.8f && centre.y < below && Mathf.Abs(centre.x - b.center.x) < mx && Mathf.Abs(centre.z - b.center.z) < mz;
                    if (floor) continue;
                    keep.Add(tris[i]); keep.Add(tris[i + 1]); keep.Add(tris[i + 2]);
                }
                mesh.SetTriangles(keep, s);
            }
            System.IO.Directory.CreateDirectory("Assets/_Game/Art/Meshes");
            var old = AssetDatabase.LoadAssetAtPath<Mesh>(OpenTileMeshPath);
            if (old != null) { EditorUtility.CopySerialized(mesh, old); EditorUtility.SetDirty(old); return old; }
            AssetDatabase.CreateAsset(mesh, OpenTileMeshPath);
            return mesh;
        }

        static string FloorName(int stencil) => stencil switch
        {
            GroundStencil.Sunken => "_Sunken", GroundStencil.Ledge => "_Ledge", GroundStencil.HighLedge => "_HighLedge", _ => "_Raised",
        };

        public static Material OpeningMaterial() => OpeningMaterial(GroundStencil.Level);

        /// <summary>The grave opening that writes <paramref name="stencilRef"/>: M_GraveOpening at yard level, M_GraveOpening_Sunken / _Raised for the other floors.</summary>
        public static Material OpeningMaterial(int stencilRef)
        {
            string path = stencilRef == GroundStencil.Level ? OpeningMaterialPath
                : OpeningMaterialPath.Replace(".mat", FloorName(stencilRef) + ".mat");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(Shader.Find("GraveyardShift/GraveOpening"));
                AssetDatabase.CreateAsset(m, path);
            }
            if (!Mathf.Approximately(m.GetFloat("_StencilRef"), stencilRef)) { m.SetFloat("_StencilRef", stencilRef); EditorUtility.SetDirty(m); }
            return m;
        }

        /// <summary>
        /// The ground material for a floor at <paramref name="floorY"/>: <paramref name="src"/> itself at yard level, else a
        /// copy beside it (<c>_Sunken</c> / <c>_Raised</c>) that skips only that floor's openings, so a pit on one floor
        /// never cuts the ground of another floor drawn in front of it (an opening marks the stencil with no depth test).
        /// </summary>
        public static Material FloorGround(Material src, float floorY)
        {
            int stencil = GroundStencil.ForFloor(floorY);
            if (src == null || stencil == GroundStencil.Level) { MarkGround(src); return src; }
            string srcPath = AssetDatabase.GetAssetPath(src);
            string dir = srcPath.Substring(0, srcPath.LastIndexOf('/'));
            string path = $"{dir}/{src.name}{FloorName(stencil)}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(src); AssetDatabase.CreateAsset(m, path); }
            else m.CopyPropertiesFromMaterial(src);
            MarkGround(m, stencil);
            return m;
        }
    }
}
