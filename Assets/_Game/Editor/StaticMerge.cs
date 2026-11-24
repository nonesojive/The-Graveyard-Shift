using System.Collections.Generic;
using System.IO;
using GraveyardShift.Gameplay.Rendering;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace GraveyardShift.EditorTools
{
    /// <summary>
    /// Draw-call pass (optimization branch, 2026-11-24): the late game drew ~5,300 draw calls a frame, most of them small
    /// static scenery pieces (the crypt's ~300 boxes, each district's hundreds of blocks and props), each drawn up to three
    /// times (surface, toon outline, shadow). <see cref="Optimize"/> works on one root (a district prefab while it's being
    /// built, the crypt, the yard's decor, the walls, the workshop):
    ///  1. Small or flat pieces cast no shadow (largest side under <see cref="NoShadowSize"/> m, or under
    ///     <see cref="FlatHeight"/> m tall).
    ///  2. Small pieces (largest side under <see cref="SmallSize"/> m) go on the SmallProps layer, which the player camera
    ///     doesn't draw past <see cref="LayerCullDistances.SmallPropsDistance"/> m (fog hides them by then).
    ///  3. Every eligible renderer is merged into one mesh per (material, shadow mode, layer, area chunk), saved as an
    ///     asset under Art/Merged; chunks keep frustum culling working.
    /// Eligible: active, enabled, a MeshFilter with a mesh, opaque materials (transparent ones would lose their sort
    /// order), a positive-determinant transform (a mirrored one would flip its faces), not a crypt mesh (Atmosphere
    /// patches those by name), and nothing on the way up to the root but Transforms, MeshFilters, MeshRenderers and
    /// Colliders (so nothing scripted, animated, summoned, breakable or toggled is ever touched). The originals keep their
    /// GameObjects, colliders and MeshFilters; only their MeshRenderer is disabled, so sibling order (saved yard-tree ids),
    /// collider-based checks (plot clearance, decor bounds, the NavMesh) and prefab overrides are unchanged.
    /// </summary>
    public static class StaticMerge
    {
        public const float SmallSize = 1.2f, NoShadowSize = 0.8f, FlatHeight = 0.12f;
        const float SmallChunk = 10f, BigChunk = 20f;
        const string Dir = "Assets/_Game/Art/Merged";

        public struct Stats
        {
            public int Eligible, Skipped, MeshesOut, ShadowsOff, Small;
            public override string ToString() => $"{Eligible} renderers merged into {MeshesOut} meshes ({Skipped} left as they were), {ShadowsOff} shadows off, {Small} small props";
        }

        readonly struct Key : System.IEquatable<Key>
        {
            public readonly Material Mat; public readonly ShadowCastingMode Shadow; public readonly bool Receive; public readonly int Layer, Cx, Cz;
            public Key(Material m, ShadowCastingMode s, bool r, int l, int cx, int cz) { Mat = m; Shadow = s; Receive = r; Layer = l; Cx = cx; Cz = cz; }
            public bool Equals(Key o) => Mat == o.Mat && Shadow == o.Shadow && Receive == o.Receive && Layer == o.Layer && Cx == o.Cx && Cz == o.Cz;
            public override bool Equals(object o) => o is Key k && Equals(k);
            public override int GetHashCode() => System.HashCode.Combine(Mat != null ? Mat.GetInstanceID() : 0, (int)Shadow, Receive, Layer, Cx, Cz);
        }

        /// <summary>Names layer 9 "SmallProps" in the TagManager if it isn't yet (committed with the project).</summary>
        public static void EnsureLayer()
        {
            var tm = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            var layers = tm.FindProperty("layers");
            var slot = layers.GetArrayElementAtIndex(LayerCullDistances.SmallPropsLayer);
            if (slot.stringValue == LayerCullDistances.SmallPropsLayerName) return;
            if (!string.IsNullOrEmpty(slot.stringValue))
            {
                Debug.LogError($"[StaticMerge] layer {LayerCullDistances.SmallPropsLayer} is \"{slot.stringValue}\", not free for SmallProps");
                return;
            }
            slot.stringValue = LayerCullDistances.SmallPropsLayerName;
            tm.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Optimizes everything eligible under <paramref name="root"/>; merged meshes are saved as Art/Merged/<paramref name="assetPrefix"/>_N.asset.</summary>
        public static Stats Optimize(Transform root, string assetPrefix)
        {
            var stats = new Stats();
            if (root == null) return stats;
            EnsureLayer();
            if (!AssetDatabase.IsValidFolder(Dir)) AssetDatabase.CreateFolder("Assets/_Game/Art", "Merged");

            var groups = new Dictionary<Key, List<CombineInstance>>();
            var done = new List<MeshRenderer>();
            var toLocal = root.worldToLocalMatrix;
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(false))
            {
                if (!Eligible(r, root)) { if (r.enabled) stats.Skipped++; continue; }
                var mesh = r.GetComponent<MeshFilter>().sharedMesh;
                var b = r.bounds;
                float big = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
                bool small = big < SmallSize;
                bool noShadow = big < NoShadowSize || b.size.y < FlatHeight;
                var shadow = noShadow ? ShadowCastingMode.Off : r.shadowCastingMode;
                if (noShadow && r.shadowCastingMode != ShadowCastingMode.Off) stats.ShadowsOff++;
                if (small) stats.Small++;
                int layer = small ? LayerCullDistances.SmallPropsLayer : r.gameObject.layer;
                var c = root.InverseTransformPoint(b.center);
                float chunk = small ? SmallChunk : BigChunk;
                int cx = Mathf.FloorToInt(c.x / chunk), cz = Mathf.FloorToInt(c.z / chunk);
                var mats = r.sharedMaterials;
                var m = toLocal * r.localToWorldMatrix;
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    var key = new Key(mats[s], shadow, r.receiveShadows, layer, cx, cz);
                    if (!groups.TryGetValue(key, out var list)) groups[key] = list = new List<CombineInstance>();
                    list.Add(new CombineInstance { mesh = mesh, subMeshIndex = s, transform = m });
                }
                done.Add(r);
                stats.Eligible++;
            }
            if (done.Count == 0) return stats;

            // Old meshes from an earlier build of this root.
            foreach (var guid in AssetDatabase.FindAssets(assetPrefix + "_ t:Mesh", new[] { Dir }))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileNameWithoutExtension(p).StartsWith(assetPrefix + "_")) AssetDatabase.DeleteAsset(p);
            }
            var holder = new GameObject("Merged").transform;
            holder.SetParent(root, false); // appended last: earlier siblings keep their indices
            int n = 0;
            foreach (var pair in groups)
            {
                int verts = 0;
                foreach (var ci in pair.Value) verts += ci.mesh.vertexCount;
                var merged = new Mesh { name = $"{assetPrefix}_{n}", indexFormat = verts > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                merged.CombineMeshes(pair.Value.ToArray(), true, true);
                merged.RecalculateBounds();
                AssetDatabase.CreateAsset(merged, $"{Dir}/{assetPrefix}_{n}.asset");
                var go = new GameObject($"Merged_{pair.Key.Mat.name}_{n}");
                go.layer = pair.Key.Layer;
                go.transform.SetParent(holder, false);
                go.AddComponent<MeshFilter>().sharedMesh = merged;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = pair.Key.Mat;
                mr.shadowCastingMode = pair.Key.Shadow;
                mr.receiveShadows = pair.Key.Receive;
                n++;
            }
            foreach (var r in done) r.enabled = false;
            stats.MeshesOut = n;
            return stats;
        }

        static readonly HashSet<System.Type> s_allowed = new()
        {
            typeof(Transform), typeof(MeshFilter), typeof(MeshRenderer),
            typeof(BoxCollider), typeof(SphereCollider), typeof(CapsuleCollider), typeof(MeshCollider),
        };

        static bool Eligible(MeshRenderer r, Transform root)
        {
            if (!r.enabled || !r.gameObject.activeInHierarchy) return false;
            if (!r.TryGetComponent(out MeshFilter mf) || mf.sharedMesh == null) return false;
            var mesh = mf.sharedMesh;
            if (mesh.name.Contains("Crypt")) return false;
            var mats = r.sharedMaterials;
            if (mats.Length != mesh.subMeshCount) return false;
            foreach (var m in mats) if (m == null || m.renderQueue >= 2500) return false;
            if (r.localToWorldMatrix.determinant <= 0f) return false;
            for (var t = r.transform; t != null && t != root; t = t.parent)
                foreach (var c in t.GetComponents<Component>())
                    if (c == null || !s_allowed.Contains(c.GetType())) return false;
            return true;
        }
    }
}
