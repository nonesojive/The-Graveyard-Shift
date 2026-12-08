using System.Collections.Generic;
using GraveyardShift.Core.Map;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Rendering;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace GraveyardShift.EditorTools
{
    /// <summary>
    /// The Potter's Field's dressing (map rework, piece 1; concept 06): the great dead tree on its rise, lanterns hung
    /// from its branches over warm glow pools, glowing mushrooms at its roots, puddles along the mud paths, and clay urns
    /// and candles at the back of the graves. No lights: emission, GlowDecal pools and an unlit glow material only. The
    /// mud paths themselves are painted into the ground map by <see cref="Atmosphere"/>.
    /// </summary>
    public static class FieldDressing
    {
        /// <summary>The rise's height above the field's floor.</summary>
        public const float RiseHeight = 1.5f;
        /// <summary>The rise's flat top, round the tree.</summary>
        const float RiseTop = 1.2f;
        /// <summary>The stand-in tree's scale (the forest backdrop's tree at about four times its size).</summary>
        const float StandInScale = 4f;
        /// <summary>How far above the field floor the hero tree's base (its root ends) stands.</summary>
        const float HeroFootAbove = 0.15f;
        const string HeroTree = "Assets/_Game/Art/Prefabs/PF_PottersTree.prefab";
        const string StandInTree = "PF_Dressing_ForestTree";

        /// <summary>The rise's height above the floor at <paramref name="r"/> metres from its centre: flat on top, a cosine down to the floor at its radius.</summary>
        public static float RiseAt(float r, float radius)
        {
            if (r <= RiseTop) return RiseHeight;
            if (r >= radius) return 0f;
            return RiseHeight * 0.5f * (1f + Mathf.Cos(Mathf.PI * (r - RiseTop) / (radius - RiseTop)));
        }

        public static void Dress(Transform dressing, MapLayout.DistrictEntry e)
        {
            var stone = Atmosphere.StoneMaterial("M_Toon_TerraceStone", "#3D3B55");
            var top = new Vector3(e.rise.x, e.floorY + RiseHeight, e.rise.y);
            if (e.riseRadius > 0f) Rise(dressing, e, stone);
            var tree = Tree(dressing, e, top);
            Lanterns(dressing, e, tree);
            Mushrooms(dressing, e);
            Puddles(dressing, e);
            GraveSide(dressing, e);
            Debug.Log($"[Graveyard Shift] static merge Field_{e.id}: {StaticMerge.Optimize(dressing, "Field_" + e.id)}"); // loc-ok
        }

        // ── The rise

        static void Rise(Transform parent, MapLayout.DistrictEntry e, Material stone)
        {
            const int rings = 10, segments = 28;
            float radius = e.riseRadius;
            var verts = new List<Vector3> { new(0f, RiseHeight, 0f) };
            var uvs = new List<Vector2> { e.rise };
            var tris = new List<int>();
            for (int k = 1; k <= rings; k++)
            {
                float r = radius * k / rings;
                float y = k == rings ? -0.03f : RiseAt(r, radius);
                for (int s = 0; s < segments; s++)
                {
                    float a = s * Mathf.PI * 2f / segments;
                    var p = new Vector3(Mathf.Sin(a) * r, y, Mathf.Cos(a) * r);
                    verts.Add(p);
                    uvs.Add(e.rise + new Vector2(p.x, p.z));
                }
            }
            for (int s = 0; s < segments; s++) tris.AddRange(new[] { 0, 1 + s, 1 + (s + 1) % segments });
            for (int k = 1; k < rings; k++)
            {
                int a0 = 1 + (k - 1) * segments, b0 = 1 + k * segments;
                for (int s = 0; s < segments; s++)
                {
                    int s1 = (s + 1) % segments;
                    tris.AddRange(new[] { a0 + s, b0 + s, b0 + s1, a0 + s, b0 + s1, a0 + s1 });
                }
            }
            // Face up (Unity's front face: cross(b - a, c - a) toward the viewer).
            for (int t = 0; t < tris.Count; t += 3)
            {
                var n = Vector3.Cross(verts[tris[t + 1]] - verts[tris[t]], verts[tris[t + 2]] - verts[tris[t]]);
                if (n.y < 0f) (tris[t + 1], tris[t + 2]) = (tris[t + 2], tris[t + 1]);
            }
            var mesh = new Mesh { name = "SM_Rise_" + e.id };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            mesh = SaveMesh(mesh);
            var go = new GameObject("Rise");
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(e.rise.x, e.floorY, e.rise.y);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = GroundCutout.FloorGround(AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Art/Materials/M_Toon_Ground.mat"), e.floorY);
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            GroundCutout.MarkGround(go);

            // Stones round its foot.
            var edging = new GameObject("RiseStones").transform;
            edging.SetParent(go.transform, false);
            int count = Mathf.RoundToInt(2f * Mathf.PI * radius / 0.9f);
            for (int i = 0; i < count; i++)
            {
                float a = (i + 0.3f * Hash(e.id, i, 1)) * Mathf.PI * 2f / count;
                float r = radius - 0.25f;
                var s = GameObject.CreatePrimitive(PrimitiveType.Cube);
                s.name = "Stone";
                Object.DestroyImmediate(s.GetComponent<Collider>());
                s.transform.SetParent(edging, false);
                s.transform.localPosition = new Vector3(Mathf.Sin(a) * r, 0.1f, Mathf.Cos(a) * r);
                s.transform.localRotation = Quaternion.Euler(0f, a * Mathf.Rad2Deg + 20f * (Hash(e.id, i, 2) - 0.5f), 0f);
                s.transform.localScale = new Vector3(0.55f + 0.3f * Hash(e.id, i, 3), 0.25f + 0.15f * Hash(e.id, i, 4), 0.4f);
                s.GetComponent<MeshRenderer>().sharedMaterial = stone;
            }
        }

        // ── The tree

        static GameObject Tree(Transform parent, MapLayout.DistrictEntry e, Vector3 top)
        {
            GameObject tree;
            float yaw = Hash(e.id, 0, 9) * 360f;
            var hero = AssetDatabase.LoadAssetAtPath<GameObject>(HeroTree);
            if (hero != null)
            {
                tree = (GameObject)PrefabUtility.InstantiatePrefab(hero, parent);
                tree.name = "Landmark";
                // Its roots spread far past the rise's flat top: stand it on the field floor so the root ends meet the
                // ground and the mound fills its root base, rather than on the top with the root ends in the air.
                var foot = new Vector3(top.x, e.floorY + HeroFootAbove, top.z);
                tree.transform.SetPositionAndRotation(foot, Quaternion.Euler(0f, yaw, 0f));
            }
            else
            {
                tree = YardDressing.Nest(StandInTree, parent, Vector3.zero, yaw, Vector3.one * StandInScale, "Landmark");
                tree.transform.position = top;
            }
            // The field's landmark: seen from the yard past the 68 m cull, so on the Silhouette layer, no shadows.
            foreach (var r in tree.GetComponentsInChildren<MeshRenderer>(true))
            {
                r.gameObject.layer = LayerCullDistances.SilhouetteLayer;
                r.shadowCastingMode = ShadowCastingMode.Off;
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++) mats[i] = SilhouetteCopy(mats[i]);
                r.sharedMaterials = mats;
            }
            YardDressing.AddTrunk(tree, 0.9f);
            return tree;
        }

        /// <summary>A <c>_SILHOUETTE</c> copy of a toon material (drawn to the far clip; its fog capped so the shape shows).</summary>
        static Material SilhouetteCopy(Material src)
        {
            if (src == null) return null;
            string path = $"Assets/_Game/Art/Map/{src.name}_FieldSilhouette.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(src);
                AssetDatabase.CreateAsset(m, path);
            }
            else m.CopyPropertiesFromMaterial(src);
            var sky = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Art/Atmosphere/M_NightSky.mat");
            m.SetFloat("_Silhouette", 1f);
            m.EnableKeyword("_SILHOUETTE");
            m.SetColor("_SkyHorizon", sky != null && sky.HasProperty("_Horizon") ? sky.GetColor("_Horizon") : Atmosphere.FogColor);
            m.SetFloat("_SilhouetteBase", 8f);
            m.SetFloat("_SilhouetteFade", 16f);
            EditorUtility.SetDirty(m);
            return m;
        }

        // ── Lanterns in its branches

        static void Lanterns(Transform parent, MapLayout.DistrictEntry e, GameObject tree)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Art/Prefabs/PF_Lantern_Hanging.prefab");
            if (prefab == null) { Debug.LogWarning("[FieldDressing] no PF_Lantern_Hanging: no lanterns in the tree."); return; } // loc-ok
            var pool = Atmosphere.LoadOrCreateMaterial("M_GlowPool_FieldLantern", "GraveyardShift/GlowDecal");
            pool.SetColor("_Color", new Color(1f, 0.69f, 0.38f, 0.36f));
            pool.SetFloat("_Falloff", 2.6f);
            pool.SetFloat("_Wobble", 0.08f);
            EditorUtility.SetDirty(pool);

            // Branch points: the tree's own vertices, part way up the crown and well out from the trunk.
            var pts = new List<Vector3>();
            var b = new Bounds(tree.transform.position, Vector3.zero);
            foreach (var r in tree.GetComponentsInChildren<MeshRenderer>(true)) b.Encapsulate(r.bounds);
            var trunk = tree.transform.position;
            float height = b.max.y - trunk.y, reach = Mathf.Max(b.extents.x, b.extents.z);
            foreach (var mf in tree.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                foreach (var v in mf.sharedMesh.vertices)
                {
                    var w = mf.transform.TransformPoint(v);
                    float up = (w.y - trunk.y) / height, out_ = new Vector2(w.x - trunk.x, w.z - trunk.z).magnitude / reach;
                    if (up > 0.4f && up < 0.72f && out_ > 0.35f && out_ < 0.8f) pts.Add(w);
                }
            }
            if (pts.Count == 0) // no mesh to read: hang them round the crown
                for (int i = 0; i < 4; i++)
                {
                    float a = i * Mathf.PI * 0.5f + 0.4f;
                    pts.Add(trunk + new Vector3(Mathf.Sin(a) * reach * 0.55f, height * 0.55f, Mathf.Cos(a) * reach * 0.55f));
                }

            // One in each quarter round the trunk: the point furthest out.
            for (int q = 0; q < 4; q++)
            {
                Vector3? best = null;
                float bestOut = -1f;
                foreach (var p in pts)
                {
                    float a = Mathf.Repeat(Mathf.Atan2(p.x - trunk.x, p.z - trunk.z) * Mathf.Rad2Deg + 20f, 360f);
                    if ((int)(a / 90f) != q) continue;
                    float o = new Vector2(p.x - trunk.x, p.z - trunk.z).magnitude;
                    if (o > bestOut) { bestOut = o; best = p; }
                }
                if (best == null) continue;
                var at = best.Value;
                var l = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
                l.name = "Lantern";
                l.transform.localScale = Vector3.one * 1.3f;
                l.transform.position = at - Vector3.up * 0.9f; // hung from the branch
                foreach (var c in l.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
                float r = new Vector2(at.x - e.rise.x, at.z - e.rise.y).magnitude;
                Pool(parent, new Vector3(at.x, e.floorY + RiseAt(r, e.riseRadius) + 0.04f, at.z), 4f, pool);
            }
        }

        static void Pool(Transform parent, Vector3 at, float size, Material mat)
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            q.name = "LanternPool";
            Object.DestroyImmediate(q.GetComponent<Collider>());
            q.transform.SetParent(parent, true);
            q.transform.SetPositionAndRotation(at, Quaternion.Euler(90f, 0f, 0f));
            q.transform.localScale = Vector3.one * size;
            var r = q.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        // ── Glowing mushrooms at its roots

        static void Mushrooms(Transform parent, MapLayout.DistrictEntry e)
        {
            var glow = Atmosphere.LoadOrCreateMaterial("M_Field_MushroomGlow", "Universal Render Pipeline/Unlit");
            glow.SetColor("_BaseColor", new Color(0.35f, 1.5f, 1.15f)); // HDR: the bloom catches it, no light
            EditorUtility.SetDirty(glow);
            var stem = Atmosphere.StoneMaterial("M_Toon_MushroomStem", "#B8B4A0");
            var root = new GameObject("Mushrooms").transform;
            root.SetParent(parent, false);
            for (int c = 0; c < 4; c++)
            {
                float a0 = (c + 0.35f * Hash(e.id, c, 20)) * Mathf.PI * 0.5f;
                float r0 = 3.2f + 1.6f * Hash(e.id, c, 21); // among the root ends, out on the rise's slope
                for (int k = 0; k < 4; k++)
                {
                    float a = a0 + (Hash(e.id, c * 7 + k, 22) - 0.5f) * 0.5f;
                    float r = r0 + (Hash(e.id, c * 7 + k, 23) - 0.5f) * 0.6f;
                    float s = 0.7f + 0.7f * Hash(e.id, c * 7 + k, 24);
                    var at = new Vector3(e.rise.x + Mathf.Sin(a) * r, e.floorY + RiseAt(r, e.riseRadius), e.rise.y + Mathf.Cos(a) * r);
                    var m = new GameObject("Mushroom").transform;
                    m.SetParent(root, false);
                    m.position = at;
                    Part(m, PrimitiveType.Cylinder, new Vector3(0, 0.07f * s, 0), new Vector3(0.05f, 0.07f, 0.05f) * s, stem);
                    Part(m, PrimitiveType.Sphere, new Vector3(0, 0.15f * s, 0), new Vector3(0.2f, 0.08f, 0.2f) * s, glow);
                }
            }
        }

        // ── Puddles along the paths

        static void Puddles(Transform parent, MapLayout.DistrictEntry e)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Art/Materials/Districts/M_District_Puddle.mat");
            var root = new GameObject("Puddles").transform;
            root.SetParent(parent, false);
            for (int i = 0; i < e.puddles.Count; i++)
            {
                var p = e.puddles[i];
                var go = Part(root, PrimitiveType.Cylinder, Vector3.zero, new Vector3(2f * p.w, 0.004f, 2f * p.w * (0.7f + 0.25f * Hash(e.id, i, 30))), mat);
                go.name = "Puddle";
                go.transform.position = new Vector3(p.x, p.y + 0.012f, p.z);
                go.transform.rotation = Quaternion.Euler(0f, Hash(e.id, i, 31) * 180f, 0f);
                go.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        // ── Urns and candles behind the graves

        static void GraveSide(Transform parent, MapLayout.DistrictEntry e)
        {
            string[] candles = { "PF_Candle", "PF_Candle_Melted", "PF_Candle_Triple" };
            var clay = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Art/Materials/Districts/M_District_Terracotta.mat")
                       ?? Atmosphere.StoneMaterial("M_Toon_FieldClay", "#7A4A3A");
            var root = new GameObject("GraveSide").transform;
            root.SetParent(parent, false);
            var size = Footprints.Of(e.footprint);
            for (int i = 0; i < e.plots.Count; i++)
            {
                if (Hash(e.id, i, 40) > 0.5f) continue;
                var plot = e.plots[i];
                float yaw = plot.yaw * Mathf.Deg2Rad;
                var along = new Vector2(Mathf.Sin(yaw), Mathf.Cos(yaw));
                var across = new Vector2(Mathf.Cos(yaw), -Mathf.Sin(yaw));
                float side = Hash(e.id, i, 41) < 0.5f ? -1f : 1f;
                var c = new Vector2(plot.position.x, plot.position.z);
                // The back corner, away from the path the grave faces, just off its footprint.
                var at = c - along * (size.y * 0.5f + 0.3f) + across * side * (size.x * 0.5f - 0.35f);
                if (!Clear(e, at, size)) continue;
                var pos = new Vector3(at.x, e.floorY, at.y);
                float ry = Hash(e.id, i, 42) * 360f;
                if (Hash(e.id, i, 43) < 0.6f)
                {
                    var cd = YardDressing.Nest(candles[Mathf.FloorToInt(Hash(e.id, i, 44) * candles.Length) % candles.Length], root, Vector3.zero, ry, Vector3.one * 0.6f, "Candle");
                    cd.transform.position = pos;
                    foreach (var col in cd.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(col);
                }
                else
                {
                    var u = new GameObject("Urn").transform;
                    u.SetParent(root, false);
                    u.position = pos;
                    u.rotation = Quaternion.Euler(0f, ry, 0f);
                    float s = 0.8f + 0.4f * Hash(e.id, i, 45);
                    Part(u, PrimitiveType.Cylinder, new Vector3(0, 0.15f * s, 0), new Vector3(0.24f, 0.15f, 0.24f) * s, clay);
                    Part(u, PrimitiveType.Sphere, new Vector3(0, 0.3f * s, 0), new Vector3(0.3f, 0.22f, 0.3f) * s, clay);
                    Part(u, PrimitiveType.Cylinder, new Vector3(0, 0.42f * s, 0), new Vector3(0.14f, 0.05f, 0.14f) * s, clay);
                }
            }
        }

        static bool Clear(MapLayout.DistrictEntry e, Vector2 at, Vector2 size)
        {
            foreach (var p in e.plots)
                if (FieldLayout.DistanceToBox(at, new Vector2(p.position.x, p.position.z), size, p.yaw) < 0.2f) return false;
            foreach (var path in e.paths)
                for (int i = 1; i < path.points.Count; i++)
                    if (FieldLayout.DistanceToSegment(at, path.points[i - 1], path.points[i]) < path.width * 0.5f + 0.2f) return false;
            return Outline.Contains(e.outline, at);
        }

        // ── helpers

        static GameObject Part(Transform parent, PrimitiveType type, Vector3 local, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }

        static Mesh SaveMesh(Mesh mesh)
        {
            GreyboxSetup.EnsureFolder("Assets/_Game/Art/Map");
            string path = $"Assets/_Game/Art/Map/{mesh.name}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null)
            {
                EditorUtility.CopySerialized(mesh, existing);
                Object.DestroyImmediate(mesh);
                EditorUtility.SetDirty(existing);
                return existing;
            }
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        static float Hash(string id, int a, int b)
        {
            uint s = 2166136261u;
            unchecked { foreach (char c in id) { s ^= c; s *= 16777619u; } }
            return FieldLayout.Hash01(s, a, b);
        }
    }
}
