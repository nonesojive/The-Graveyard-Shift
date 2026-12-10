using System.Collections.Generic;
using System.IO;
using GraveyardShift.Data;
using GraveyardShift.Gameplay;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace GraveyardShift.EditorTools
{
    /// <summary>
    /// The visual pass (2026-11-18, owner: "it still looks like a fancy prototype"): sky, fog, post-processing,
    /// painted ground, grass, fake light pools and ground mist. Called at the end of the scene build, after the
    /// yard, decor, portal and camera exist. Everything stays inside the WebGL budget: no new realtime lights,
    /// one skybox pass, unlit additive pools, a few dozen mist billboards, grass combined into two meshes.
    /// Generated assets live in Art/Atmosphere/.
    /// </summary>
    public static class Atmosphere
    {
        const string Dir = "Assets/_Game/Art/Atmosphere";

        // The horizon colour of the sky and the fog are one colour, so the world fades into the sky.
        public static readonly Color FogColor = new(0.169f, 0.165f, 0.29f);   // #2B2A4A
        // Pass 18: the fog starts at 12 m (was 9), so the mid-ground keeps its own grey-green before it hazes into the
        // violet horizon (critic pass 17: the mid-ground was one flat purple band).
        public const float FogStart = 12f, FogEnd = 62f;
        /// <summary>The player camera's far clip (Task 13): only the Silhouette layer draws past FogEnd + 6.</summary>
        public const float FarClip = 350f;
        // Ahead and to the left of the stair-top view (north is +z), about 25 degrees up, off the portal's axis.
        static readonly Vector3 MoonDir = new Vector3(-0.42f, 0.42f, 0.8f).normalized;

        /// <summary>
        /// The yard core's passes (piece 4, Task 9): run while the core is still built at the identity, so every yard pass
        /// keeps its own numbers; <paramref name="coreToWorld"/> is the pose the core gets afterwards (portal west, crypt
        /// east), which the ground map (world space) is painted and sampled through. Returns the ground map for
        /// <see cref="ApplyWorld"/>.
        /// </summary>
        public static (Texture2D map, Vector4 rect) ApplyYard(Transform core, MapLayout layout, Matrix4x4 coreToWorld, Transform portal,
            Vector3 stairTop, float yardW, float yardL, float cryptHl)
        {
            Directory.CreateDirectory(Dir);
            s_coreToWorld = coreToWorld;
            s_cryptHl = cryptHl;
            try
            {
                var worldToCore = coreToWorld.inverse;
                var plots = new List<Vector3>();
                var yardEntry = layout != null ? layout.District("StartYard") : null;
                if (yardEntry != null)
                    foreach (var p in yardEntry.plots) plots.Add(worldToCore.MultiplyPoint3x4(p.position));
                var groundMap = PaintGroundMap(core, layout, plots, portal.position, stairTop, yardW, yardL, out var mapRect);
                GroundMaterials(groundMap, mapRect);
                Architecture(core, yardW, yardL);
                DaisKerb(portal);
                StairParapets(core);
                Dress(core, plots, portal.position, yardW, yardL);
                // Grass last: it keeps clear of everything placed before it.
                Grass(core, plots, groundMap, mapRect, portal.position, stairTop, yardW, yardL);
                Scatter(core, plots, groundMap, mapRect, portal.position, yardW, yardL);
                LightPools(core, portal);
                Mist(core, yardW, yardL);
                return (groundMap, mapRect);
            }
            finally { s_coreToWorld = Matrix4x4.identity; }
        }

        /// <summary>The world passes, after the core is posed and the map, its districts and fences are built: sky, post, district grass and dormant markers, fence material.</summary>
        public static void ApplyWorld(Transform mapRoot, Gameplay.Districts.DistrictMap map, MapLayout layout, Camera cam, Texture2D groundMap, Vector4 mapRect)
        {
            Sky(cam);
            Post(cam);
            var land = DistrictLand.Collect(map, layout);
            DistrictGrass(mapRoot, land, groundMap, mapRect);
            FenceMaterial(map);
        }

        /// <summary>Core frame to world while the yard passes run (identity otherwise): SampleMap reads the world-space ground map through it.</summary>
        static Matrix4x4 s_coreToWorld = Matrix4x4.identity;
        /// <summary>The breakroom crypt's half-length argument (CryptWorkshop.CryptFrontZ) the core was built with.</summary>
        static float s_cryptHl = 18f;

        /// <summary>A yard grave's half size in the core frame: the core is turned a quarter, so a grave lying along world Z lies along its X.</summary>
        static Vector2 YardPlotHalf()
        {
            var h = GraveyardGenerator.GraveHalf;
            return Mathf.Abs(s_coreToWorld.m00) < 0.5f ? new Vector2(h.y, h.x) : h;
        }

        // ───────────────────────────── architecture ─────────────────────────────

        /// <summary>
        /// The north wall in the toon look with outlines (it was flat greybox), dark enough that the portal pops,
        /// hanging lanterns on its piers, and warm light spilling up out of the crypt stairwell.
        /// </summary>
        static void Architecture(Transform yard, float yardW, float yardL)
        {
            var walls = yard.Find("Walls");
            if (walls != null)
            {
                var body = StoneMaterial("M_Toon_WallStone", "#36344C");
                var plinth = StoneMaterial("M_Toon_WallPlinth", "#2C3D36");
                var cap = StoneMaterial("M_Toon_WallCap", "#5C5A76"); // a lighter top edge against the sky
                var pier = StoneMaterial("M_Toon_WallPier", "#3D3B55");
                var back = StoneMaterial("M_Toon_WallBack", "#4A4768"); // critic re-check 2: it faces away from the moon
                foreach (var r in walls.GetComponentsInChildren<MeshRenderer>())
                    r.sharedMaterial = r.name switch
                    {
                        "WallBack" => back,
                        "WallPlinth" or "WallBackFooting" => plinth,
                        "WallCoping" or "WallPierCap" => cap,
                        "WallPier" => pier,
                        _ => body,
                    };

                // A lantern hung on the front of each pier, on a short iron arm, with its pool of light below.
                var iron = StoneMaterial("M_Toon_Iron", "#1E1D28");
                foreach (Transform t in walls)
                {
                    if (t.name != "WallPier") continue;
                    float face = t.position.z - t.lossyScale.z * 0.5f;
                    var arm = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    arm.name = "LanternArm";
                    Object.DestroyImmediate(arm.GetComponent<Collider>());
                    arm.transform.SetParent(t.parent, true);
                    arm.transform.position = new Vector3(t.position.x, 3.25f, face - 0.3f);
                    arm.transform.localScale = new Vector3(0.08f, 0.08f, 0.6f);
                    arm.GetComponent<MeshRenderer>().sharedMaterial = iron;
                    var lantern = YardDressing.Nest("PF_Lantern_Hanging", t.parent, Vector3.zero, 0f, Vector3.one, "WallLantern");
                    if (lantern != null) lantern.transform.position = new Vector3(t.position.x, 3.25f - 0.78f, face - 0.55f);
                    // Its warm light washing the stone above and around it.
                    var washMat = LoadOrCreateMaterial("M_GlowWash_Warm", "GraveyardShift/GlowDecal");
                    washMat.SetColor("_Color", new Color(1f, 0.68f, 0.3f, 0.32f));
                    washMat.SetFloat("_Falloff", 1.8f);
                    washMat.SetFloat("_Wobble", 0.08f);
                    var wash = GameObject.CreatePrimitive(PrimitiveType.Quad);
                    wash.name = "WallWash";
                    Object.DestroyImmediate(wash.GetComponent<Collider>());
                    wash.transform.SetParent(t.parent, true);
                    wash.transform.position = new Vector3(t.position.x, 2.6f, face - 0.03f);
                    wash.transform.localScale = new Vector3(3.6f, 3.6f, 1f);
                    var wr = wash.GetComponent<MeshRenderer>();
                    wr.sharedMaterial = washMat;
                    wr.shadowCastingMode = ShadowCastingMode.Off;
                }

                // The wall's foot reads as moss through the plinth's colour (moss boxes read as placeholder blocks).
            }

            CryptRoof(yard);
            CryptLights(yard, yardL);
            CryptGrime(yard);
            CryptDetail(yard);
            LanternPosts(yard);
            if (walls != null) { WallBanners(walls, yardW, yardL); WallStains(walls, yardW, yardL); WallCourses(walls, yardW, yardL); }

            // Warm light up the crypt stairwell (the workshop below is lit): an additive ellipse over the opening.
            // Playtest 2026-11-21 (night 6): the warm yellow haze over the steps and in the doorway read as weird. Now a
            // faint cool green (the necro palette): the steps and doorway still read, no yellow.
            var warm = LoadOrCreateMaterial("M_GlowPool_Stairwell", "GraveyardShift/GlowDecal");
            warm.SetColor("_Color", new Color(0.3f, 0.8f, 0.6f, 0.07f));
            EditorUtility.SetDirty(warm);
            float hl = s_cryptHl;
            float front = CryptWorkshop.CryptFrontZ(hl), top = CryptWorkshop.StairTopZ(hl);
            var pools = yard.Find("LightPools") ?? new GameObject("LightPools").transform;
            pools.SetParent(yard, false);
            Pool(pools, "StairwellGlow", new Vector3(0f, 0.03f, (front + top) * 0.5f), 1f, warm);
            var glow = pools.Find("StairwellGlow");
            glow.localScale = new Vector3(3.2f, top - front + 2.2f, 1f);
        }

        /// <summary>
        /// The crypt's roof shingles snapped to the bright orange-gold swatch (palette cell 1), which from any height
        /// read as a hole into a lit room (critic, 2026-11-18). The crypt gets its own palette with that cell slate.
        /// </summary>
        static void CryptRoof(Transform yard)
        {
            // Pass 18 (critic pass 17: the crypt read as greybox): cells 2 and 3, which the crypt mesh never used, are its
            // dark base course and light coping; CryptCourses moves the lower metre and the pediment and roof edges onto
            // them. Both are divided by the variant's _BaseColor below, so they render at the critic's #2E2C48 / #8A88B0.
            var slate = PaletteVariant("Crypt", (1, H("#4A485E"), null), (15, H("#3E3C50"), null), // 15: rust roof tiles
                (2, Divide(H("#2E2C48"), CryptTint), Color.black), (3, Divide(H("#8A88B0"), CryptTint), Color.black));
            // A cool rim so the crypt's edges separate from the night sky behind spawn (critic, 2026-11-18).
            slate.SetColor("_RimColor", H("#8FA6FF"));
            slate.SetFloat("_RimStrength", 0.38f);
            slate.SetFloat("_RimPower", 2.4f);
            // Pass 12 (critic: a flat lavender block lighter than everything round it): a shade darker overall.
            slate.SetColor("_BaseColor", CryptTint);
            EditorUtility.SetDirty(slate);
            var courses = CryptCourses();
            foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (mf.sharedMesh != null && mf.sharedMesh.name.Contains("Crypt") && mf.TryGetComponent(out MeshRenderer r))
                {
                    r.sharedMaterial = slate;
                    if (courses != null && mf.sharedMesh == s_cryptSource) mf.sharedMesh = courses;
                }
        }

        // Pass 18: a little lighter again (pass 12 darkened it to 0.8), so the stone stays at least ~15% lighter than the
        // now lighter ground behind it; the dark base course and light coping carry the structure.
        static readonly Color CryptTint = new(0.9f, 0.89f, 0.96f);
        static Mesh s_cryptSource;
        const string CryptCoursesPath = Dir + "/SM_Crypt_Courses.asset";

        static Color Divide(Color c, Color by) => new(Mathf.Clamp01(c.r / by.r), Mathf.Clamp01(c.g / by.g), Mathf.Clamp01(c.b / by.b), 1f);

        /// <summary>
        /// A copy of the KayKit crypt mesh (the forge's SM_Crypt is never edited) with two courses picked out on the Crypt
        /// palette's spare cells (critic pass 17: a smooth one-value temple): the lower metre of its stone (the plinth,
        /// steps and column bases) on cell 2, a dark base course, and the pediment's raking frame, the cornice tops and the
        /// roof's stone edges on cell 3, a light coping. Triangles are classified in the prefab's frame by height (a
        /// fraction of the crypt's) and facing, then every triangle gets its own vertices so a recoloured face never drags
        /// a neighbour's UV with it. Saved in place (same asset), so the district prefabs keep their reference.
        /// </summary>
        static Mesh CryptCourses()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Art/Prefabs/PF_Crypt.prefab");
            var mf = prefab != null ? prefab.GetComponentInChildren<MeshFilter>() : null;
            var src = mf != null ? mf.sharedMesh : null;
            s_cryptSource = src;
            if (src == null) { Debug.LogWarning("[Atmosphere] PF_Crypt has no mesh; crypt courses skipped"); return null; }
            var toRoot = prefab.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            var verts = src.vertices;
            var normals = src.normals;
            var uvs = src.uv;
            var pts = new Vector3[verts.Length];
            float minY = float.MaxValue, maxY = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
            for (int i = 0; i < verts.Length; i++)
            {
                pts[i] = toRoot.MultiplyPoint3x4(verts[i]);
                minY = Mathf.Min(minY, pts[i].y); maxY = Mathf.Max(maxY, pts[i].y);
                minZ = Mathf.Min(minZ, pts[i].z); maxZ = Mathf.Max(maxZ, pts[i].z);
            }
            float h = maxY - minY, cz = (minZ + maxZ) * 0.5f, halfZ = (maxZ - minZ) * 0.5f;
            Vector2 CellUv(int ci) => new(((ci % 8) + 0.5f) / 8f, ((ci / 8) + 0.5f) / 4f);

            var outV = new List<Vector3>(); var outN = new List<Vector3>(); var outUv = new List<Vector2>();
            var subTris = new List<int>[src.subMeshCount];
            int based = 0, coped = 0;
            for (int s = 0; s < src.subMeshCount; s++)
            {
                var tris = src.GetTriangles(s);
                subTris[s] = new List<int>(tris.Length);
                for (int t = 0; t < tris.Length; t += 3)
                {
                    int a = tris[t], b = tris[t + 1], c = tris[t + 2];
                    var uvc = (uvs[a] + uvs[b] + uvs[c]) / 3f;
                    int cell = Mathf.Clamp(Mathf.FloorToInt(uvc.y * 4f), 0, 3) * 8 + Mathf.Clamp(Mathf.FloorToInt(uvc.x * 8f), 0, 7);
                    float lo = (Mathf.Min(pts[a].y, Mathf.Min(pts[b].y, pts[c].y)) - minY) / h;
                    float hi = (Mathf.Max(pts[a].y, Mathf.Max(pts[b].y, pts[c].y)) - minY) / h;
                    // The face's own normal (the import smooths across the 45-degree bevels), turned to agree with
                    // the vertex normals.
                    var n = Vector3.Cross(pts[b] - pts[a], pts[c] - pts[a]).normalized;
                    if (Vector3.Dot(n, toRoot.MultiplyVector(normals[a] + normals[b] + normals[c])) < 0f) n = -n;
                    float zc = Mathf.Abs((pts[a].z + pts[b].z + pts[c].z) / 3f - cz);
                    int to = -1;
                    // The lower metre (0.97 m at 2.2x): plinth, steps and the column bases' lower blocks.
                    if ((cell == 9 || cell == 10) && hi <= 0.105f) to = 2;
                    // Above the eaves, below the chimney: faces turned up (rake tops, cornice bevels, eave corners) and the
                    // outermost front and back faces (the pediment's raking frame, proud of its recessed tympanum).
                    else if (cell == 9 && lo >= 0.62f && hi <= 0.89f && (n.y >= 0.45f || (Mathf.Abs(n.z) > 0.9f && zc >= halfZ - 0.012f * h)))
                        to = 3;
                    if (to == 2) based++; else if (to == 3) coped++;
                    foreach (int k in new[] { a, b, c })
                    {
                        subTris[s].Add(outV.Count);
                        outV.Add(verts[k]);
                        outN.Add(normals[k]);
                        outUv.Add(to < 0 ? uvs[k] : CellUv(to));
                    }
                }
            }
            var mesh = new Mesh { name = "SM_Crypt_Courses", indexFormat = outV.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(outV);
            mesh.SetNormals(outN);
            mesh.SetUVs(0, outUv);
            mesh.subMeshCount = src.subMeshCount;
            for (int s = 0; s < src.subMeshCount; s++) mesh.SetTriangles(subTris[s], s);
            mesh.RecalculateBounds();
            Debug.Log($"[Atmosphere] crypt courses: {based} base-course and {coped} coping triangles of {outV.Count / 3}");
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(CryptCoursesPath);
            if (existing != null) { EditorUtility.CopySerialized(mesh, existing); EditorUtility.SetDirty(existing); Object.DestroyImmediate(mesh); return existing; }
            AssetDatabase.CreateAsset(mesh, CryptCoursesPath);
            return mesh;
        }

        /// <summary>
        /// Moss at the feet of the crypt's front columns and a lit jack-o'-lantern and candle cluster on its front step
        /// (critic pass 17: the crypt end had only its doorway, so the yard felt lopsided against the portal and smelter).
        /// KayKit pieces already in the project (they take the Dressing / Candle palettes in Dress), moss as one combined
        /// mesh. No colliders, no lights.
        /// </summary>
        static void CryptDetail(Transform yard)
        {
            MeshFilter crypt = null;
            foreach (var mf in yard.GetComponentsInChildren<MeshFilter>())
                if (mf.sharedMesh != null && mf.sharedMesh.name.Contains("Crypt") && mf.GetComponent<MeshRenderer>() != null) { crypt = mf; break; }
            if (crypt == null) return;
            var b = crypt.GetComponent<MeshRenderer>().bounds;
            // The KayKit crypt's front columns stand at x +/-1.15 of its 1.66 half-width, z 1.65 of 2.21, on a plinth whose
            // top is 0.05 of its height; the front (door) faces the portal, +Z.
            float colX = b.extents.x * (1.15f / 1.6575f), colZ = b.center.z + b.extents.z * (1.65f / 2.21f);
            float ledgeZ = b.center.z + b.extents.z * (2.06f / 2.21f);
            float plinth = StepTop(crypt, b.center.x + colX, ledgeZ, b.min.y + b.size.y * 0.2f, b.min.y + b.size.y * 0.05f);
            var root = new GameObject("CryptDetail").transform;
            root.SetParent(yard, true);

            // Moss: low lumpy domes round each front column's foot and at the plinth's foot below it.
            var rng = new System.Random(181);
            float R(float a, float c) => a + (float)rng.NextDouble() * (c - a);
            var dome = MossDome();
            var parts = new List<CombineInstance>();
            foreach (int side in new[] { -1, 1 })
            {
                float x = b.center.x + side * colX;
                // Just outside the column's base moulding (about 0.8 m from its axis), front-outer and front-inner.
                foreach (var (ox, oz) in new[] { (0.58f, 0.56f), (-0.66f, 0.42f) })
                {
                    var at = new Vector3(x + side * ox * R(0.95f, 1.1f), plinth - 0.03f, colZ + oz * R(0.95f, 1.1f));
                    float s = R(0.42f, 0.56f);
                    parts.Add(new CombineInstance { mesh = dome, transform = Matrix4x4.TRS(at, Quaternion.Euler(0f, R(0f, 360f), 0f), new Vector3(s, s * R(0.45f, 0.6f), s * R(0.8f, 1.1f))) });
                }
                // Spilling over the step onto the lawn below the column.
                float g = R(0.42f, 0.55f);
                parts.Add(new CombineInstance { mesh = dome, transform = Matrix4x4.TRS(new Vector3(x + side * R(-0.3f, 0.3f), b.min.y - 0.02f, b.max.z + 0.12f),
                    Quaternion.Euler(0f, R(0f, 360f), 0f), new Vector3(g * 1.3f, g * 0.5f, g)) });
            }
            var moss = StoneMaterial("M_Toon_CryptMoss", "#4E7244");
            moss.SetFloat("_OutlineWidth", 0.003f);
            moss.SetColor("_ShadowTint", GroundShadowTint);
            moss.SetFloat("_ShadowFloor", 1f);
            Combined(root, "ColumnMoss", parts, moss); // not "Crypt...": the crypt is found by its mesh name

            // On the front step, in front of each column: a jack-o'-lantern, and a candle cluster at the outer corner.
            foreach (int side in new[] { -1, 1 })
            {
                var jack = YardDressing.Nest("PF_Pumpkin_Orange_Jackolantern", root, new Vector3(b.center.x + side * colX, plinth, ledgeZ),
                    15f * side, Vector3.one * 0.9f, "Pumpkin_Jackolantern_CryptStep"); // carved face toward the yard (+Z)
                var candles = YardDressing.Nest("PF_Candle_Triple", root, new Vector3(b.center.x + side * b.extents.x * (1.48f / 1.6575f), plinth, ledgeZ - 0.05f),
                    30f * side, Vector3.one, "Candle_Triple_CryptStep");
                foreach (var go in new[] { jack, candles })
                    if (go != null) foreach (var col in go.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(col);
            }
            // The KayKit yellows/glow cells, as in Dress: carved faces glow, flames glow.
            var dressingPalette = AssetDatabase.LoadAssetAtPath<Material>($"{Dir}/M_Toon_Palette_Dressing.mat");
            var candlePalette = AssetDatabase.LoadAssetAtPath<Material>($"{Dir}/M_Toon_Palette_Candle.mat");
            foreach (Transform t in root)
            {
                var m = t.name.StartsWith("Pumpkin") ? dressingPalette : t.name.Contains("Candle") ? candlePalette : null;
                if (m != null) foreach (var r in t.GetComponentsInChildren<Renderer>()) r.sharedMaterial = m;
            }
            Debug.Log($"[Atmosphere] crypt detail: plinth top {plinth - b.min.y:0.00} m, {parts.Count} moss clumps");
        }

        /// <summary>The highest upward-facing face of <paramref name="mf"/> over (x, z) below <paramref name="below"/>, else the fallback.</summary>
        static float StepTop(MeshFilter mf, float x, float z, float below, float fallback)
        {
            var m = mf.sharedMesh;
            var v = m.vertices;
            var tris = m.triangles;
            var w = mf.transform.localToWorldMatrix;
            float best = float.MinValue;
            var p = new Vector2(x, z);
            for (int t = 0; t < tris.Length; t += 3)
            {
                Vector3 a = w.MultiplyPoint3x4(v[tris[t]]), c = w.MultiplyPoint3x4(v[tris[t + 1]]), d = w.MultiplyPoint3x4(v[tris[t + 2]]);
                var n = Vector3.Cross(c - a, d - a);
                if (Mathf.Abs(n.normalized.y) < 0.8f) continue;
                // Barycentric in XZ.
                Vector2 a2 = new(a.x, a.z), c2 = new(c.x, c.z), d2 = new(d.x, d.z);
                float den = (c2.y - d2.y) * (a2.x - d2.x) + (d2.x - c2.x) * (a2.y - d2.y);
                if (Mathf.Abs(den) < 1e-6f) continue;
                float l1 = ((c2.y - d2.y) * (p.x - d2.x) + (d2.x - c2.x) * (p.y - d2.y)) / den;
                float l2 = ((d2.y - a2.y) * (p.x - d2.x) + (a2.x - d2.x) * (p.y - d2.y)) / den;
                float l3 = 1f - l1 - l2;
                if (l1 < -1e-4f || l2 < -1e-4f || l3 < -1e-4f) continue;
                float y = l1 * a.y + l2 * c.y + l3 * d.y;
                if (y < below && y > best) best = y;
            }
            return best > float.MinValue ? best : fallback;
        }

        /// <summary>A lumpy low dome (moss clump): a centre and two rings of eight, jittered, about 1 m across before scaling.</summary>
        static Mesh MossDome()
        {
            var path = $"{Dir}/SM_MossDome.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null) return existing;
            var rng = new System.Random(5);
            var verts = new List<Vector3> { new(0f, 1f, 0f) };
            const int seg = 8;
            foreach (var (r, y) in new[] { (0.62f, 0.72f), (1f, 0f) })
                for (int i = 0; i < seg; i++)
                {
                    float a = (i + (float)rng.NextDouble() * 0.4f) / seg * Mathf.PI * 2f;
                    float rr = r * (0.8f + (float)rng.NextDouble() * 0.35f) * 0.5f;
                    verts.Add(new Vector3(Mathf.Cos(a) * rr, y * (0.85f + (float)rng.NextDouble() * 0.3f) * 0.5f - (y == 0f ? 0.05f : 0f), Mathf.Sin(a) * rr));
                }
            verts[0] = new Vector3(0f, 0.5f, 0f);
            var tris = new List<int>();
            for (int i = 0; i < seg; i++)
            {
                int i1 = 1 + i, i2 = 1 + (i + 1) % seg, o1 = 1 + seg + i, o2 = 1 + seg + (i + 1) % seg;
                tris.AddRange(new[] { 0, i2, i1 });
                tris.AddRange(new[] { i1, i2, o2, i1, o2, o1 });
            }
            var mesh = new Mesh { name = "SM_MossDome" };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.uv = new Vector2[verts.Count];
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        /// <summary>
        /// The crypt behind spawn was navy on navy (critic, 2026-11-18): warm light in its doorway, a lantern on an
        /// iron arm either side of the door, and their wash on the facade. No realtime lights.
        /// </summary>
        static void CryptLights(Transform yard, float yardL)
        {
            float front = CryptWorkshop.CryptFrontZ(s_cryptHl);
            var root = new GameObject("CryptLights").transform;
            root.SetParent(yard, false);
            var warm = LoadOrCreateMaterial("M_GlowWash_CryptDoor", "GraveyardShift/GlowDecal");
            warm.SetColor("_Color", new Color(0.3f, 0.8f, 0.6f, 0.14f)); // cool green; was a warm 0.75 fill (playtest 2026-11-21)
            warm.SetFloat("_Falloff", 1.4f);
            warm.SetFloat("_Wobble", 0.12f);
            EditorUtility.SetDirty(warm);
            Wash(root, "DoorGlow", new Vector3(0f, 1.6f, front + 0.06f), new Vector2(3.2f, 3.6f), warm);

            var wash = LoadOrCreateMaterial("M_GlowWash_Warm", "GraveyardShift/GlowDecal");
            var iron = StoneMaterial("M_Toon_Iron", "#1E1D28");
            foreach (float x in new[] { -2.4f, 2.4f })
            {
                var arm = GameObject.CreatePrimitive(PrimitiveType.Cube);
                arm.name = "LanternArm";
                Object.DestroyImmediate(arm.GetComponent<Collider>());
                arm.transform.SetParent(root, true);
                arm.transform.position = new Vector3(x, 3.2f, front + 0.3f);
                arm.transform.localScale = new Vector3(0.08f, 0.08f, 0.6f);
                arm.GetComponent<MeshRenderer>().sharedMaterial = iron;
                var lantern = YardDressing.Nest("PF_Lantern_Hanging", root, Vector3.zero, 0f, Vector3.one, "CryptLantern");
                if (lantern != null) lantern.transform.position = new Vector3(x, 3.2f - 0.78f, front + 0.55f);
                Wash(root, "LanternWash", new Vector3(x, 2.6f, front + 0.05f), new Vector2(3.4f, 3.4f), wash);
            }
        }

        /// <summary>
        /// The dais was a plain slab (critic, 2026-11-18): a kerb of separate dressed stones along its front and
        /// sides, each a little different in size, height and turn. No colliders (it is dressing; the slab's own
        /// collider carries the player and the NavMesh).
        /// </summary>
        static void DaisKerb(Transform portal)
        {
            var dais = portal.Find("PortalArt/Dais");
            if (dais == null) return;
            var rs = dais.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return;
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            var root = new GameObject("DaisKerb").transform;
            root.SetParent(portal, true);
            var stone = StoneMaterial("M_Toon_DaisKerb", "#4E4C66");
            var rng = new System.Random(77);
            void Run(Vector3 from, Vector3 to)
            {
                float len = Vector3.Distance(from, to);
                int n = Mathf.Max(2, Mathf.RoundToInt(len / 0.62f));
                var dir = (to - from).normalized;
                for (int i = 0; i < n; i++)
                {
                    float t = (i + 0.5f) / n;
                    var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    c.name = "KerbStone";
                    Object.DestroyImmediate(c.GetComponent<Collider>());
                    c.transform.SetParent(root, true);
                    float h = 0.1f + (float)rng.NextDouble() * 0.06f;
                    c.transform.position = Vector3.Lerp(from, to, t) + Vector3.up * (h * 0.5f - 0.02f);
                    c.transform.rotation = Quaternion.LookRotation(dir) * Quaternion.Euler(0f, (float)(rng.NextDouble() - 0.5) * 6f, 0f);
                    c.transform.localScale = new Vector3(0.34f, h, len / n - 0.07f);
                    var mr = c.GetComponent<MeshRenderer>();
                    mr.sharedMaterial = stone;
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                }
            }
            float top = b.max.y, inset = 0.12f; // the stones overhang the slab's edge (pass 10: it showed as a skirt)
            var fl = new Vector3(b.min.x + inset, top, b.min.z + inset);
            var fr = new Vector3(b.max.x - inset, top, b.min.z + inset);
            Run(fl, fr);                                                     // the front, facing the yard
            Run(fl + Vector3.forward * 0.4f, new Vector3(fl.x, top, b.max.z - 0.4f)); // the sides, up to the frame
            Run(fr + Vector3.forward * 0.4f, new Vector3(fr.x, top, b.max.z - 0.4f));
        }

        /// <summary>
        /// The two parapets along the crypt stairwell were plain greybox boxes (critic pass 9, first view of every
        /// night). Their renderers go (colliders stay) and a course of dressed slate blocks with a lighter, overhanging
        /// cap takes their place, each block a little different, one corner knocked off. No colliders.
        /// </summary>
        static void StairParapets(Transform yard)
        {
            var body = StoneMaterial("M_Toon_Parapet", "#4A485E");
            var cap = StoneMaterial("M_Toon_WallCap", "#5C5A76");
            var rng = new System.Random(311);
            float J(float a) => (float)(rng.NextDouble() * 2 - 1) * a;
            foreach (var t in yard.GetComponentsInChildren<Transform>(true))
            {
                if (t.name != "PitParapet") continue;
                var mr = t.GetComponent<MeshRenderer>();
                if (mr == null || !mr.enabled) continue;
                var b = mr.bounds;
                mr.enabled = false;
                var root = new GameObject("ParapetStones").transform;
                root.SetParent(t.parent, true);
                void Block(string name, Vector3 c, Vector3 size, float yaw, Material m)
                {
                    var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    g.name = name;
                    Object.DestroyImmediate(g.GetComponent<Collider>());
                    g.transform.SetParent(root, true);
                    g.transform.SetPositionAndRotation(c, Quaternion.Euler(0f, yaw, 0f));
                    g.transform.localScale = size;
                    g.GetComponent<MeshRenderer>().sharedMaterial = m;
                }
                float capH = 0.09f, bodyH = b.size.y - capH + 0.04f; // the body starts a little below the ground
                // The course: blocks of 0.5-0.85 m with thin joints.
                for (float z = b.min.z; z < b.max.z - 0.05f; )
                {
                    float len = Mathf.Min(0.5f + (float)rng.NextDouble() * 0.35f, b.max.z - z);
                    float h = bodyH - (float)rng.NextDouble() * 0.04f;
                    Block("Block", new Vector3(b.center.x + J(0.02f), b.min.y - 0.04f + h * 0.5f, z + len * 0.5f),
                        new Vector3(b.size.x - 0.04f + J(0.02f), h, len - 0.03f), J(1.5f), body);
                    z += len;
                }
                // The cap: longer slabs, wider than the course, lighter, one end chipped short.
                bool chipped = false;
                for (float z = b.min.z - 0.04f; z < b.max.z + 0.02f; )
                {
                    float len = Mathf.Min(0.8f + (float)rng.NextDouble() * 0.4f, b.max.z + 0.04f - z);
                    if (len < 0.15f) break;
                    float cut = !chipped && z > b.min.z + 0.5f ? 0.12f : 0f; // a knocked-off corner
                    chipped |= cut > 0f;
                    Block("Cap", new Vector3(b.center.x + J(0.015f), b.max.y - capH * 0.5f + 0.02f, z + (len - cut) * 0.5f),
                        new Vector3(b.size.x + 0.1f, capH, len - cut - 0.025f), J(1.2f), cap);
                    if (cut > 0f)
                        Block("CapChip", new Vector3(b.center.x - b.size.x * 0.22f, b.max.y - capH * 0.75f + 0.02f, z + len - cut * 0.5f),
                            new Vector3(b.size.x * 0.5f, capH * 0.5f, cut - 0.02f), J(4f), cap);
                    z += len;
                }
            }
        }

        /// <summary>
        /// Small things on the lawn round the plots (critic pass 9: the ground at walking distance was a dark plane):
        /// pebbles, twigs, fallen leaves and bone shards, about one per 2 m² in a band round each plot, a few more
        /// across the lawn. Four combined meshes, no colliders or shadows, never on a plot, a path or under a collider.
        /// </summary>
        static void Scatter(Transform yard, List<Vector3> plots, Texture2D map, Vector4 rect, Vector3 portal, float yardW, float yardL)
        {
            var cube = Resources.GetBuiltinResource<UnityEngine.Mesh>("Cube.fbx");
            var blockers = new List<Bounds>();
            foreach (var c in yard.GetComponentsInChildren<Collider>())
            {
                if (c.transform.parent != null && c.transform.parent.name == "Ground") continue;
                if (c.bounds.size.x > yardW * 0.9f || c.bounds.size.z > yardL * 0.9f) continue;
                var bb = c.bounds;
                bb.Expand(new Vector3(0.2f, 0f, 0.2f));
                blockers.Add(bb);
            }
            var rng = new System.Random(5150);
            float R(float a, float b2) => a + (float)rng.NextDouble() * (b2 - a);
            var pebbles = new List<CombineInstance>();
            var twigs = new List<CombineInstance>();
            var leaves = new List<CombineInstance>();
            var bones = new List<CombineInstance>();
            var plotHalf = YardPlotHalf();
            float hx = yardW * 0.5f - 0.6f, hz = yardL * 0.5f - 0.6f;
            bool Free(float x, float z)
            {
                if (Mathf.Abs(x) > hx || Mathf.Abs(z) > hz) return false;
                foreach (var p in plots)
                    if (Mathf.Abs(x - p.x) < plotHalf.x + 0.15f && Mathf.Abs(z - p.z) < plotHalf.y + 0.15f) return false;
                foreach (var bb in blockers)
                    if (bb.Contains(new Vector3(x, bb.center.y, z))) return false;
                if (new Vector2(x - portal.x, z - portal.z).sqrMagnitude < 16f) return false;
                return SampleMap(map, rect, x, z).r <= 0.25f;
            }
            void Drop(float x, float z)
            {
                if (!Free(x, z)) return;
                double k = rng.NextDouble();
                float yaw = R(0f, 360f);
                if (k < 0.38)
                {
                    var s = new Vector3(R(0.06f, 0.14f), R(0.04f, 0.08f), R(0.06f, 0.13f));
                    pebbles.Add(new CombineInstance { mesh = cube, transform = Matrix4x4.TRS(new Vector3(x, s.y * 0.3f, z),
                        Quaternion.Euler(R(-12f, 12f), yaw, R(-12f, 12f)), s) });
                }
                else if (k < 0.62)
                {
                    var s = new Vector3(0.025f, 0.022f, R(0.22f, 0.42f));
                    twigs.Add(new CombineInstance { mesh = cube, transform = Matrix4x4.TRS(new Vector3(x, 0.012f, z),
                        Quaternion.Euler(R(-4f, 4f), yaw, 0f), s) });
                }
                else if (k < 0.9)
                {
                    // Leaves fall in little drifts of two or three.
                    int n = 2 + rng.Next(2);
                    for (int i = 0; i < n; i++)
                        leaves.Add(new CombineInstance { mesh = cube, transform = Matrix4x4.TRS(
                            new Vector3(x + R(-0.15f, 0.15f), 0.006f, z + R(-0.15f, 0.15f)),
                            Quaternion.Euler(R(-8f, 8f), R(0f, 360f), R(-8f, 8f)), new Vector3(R(0.07f, 0.11f), 0.01f, R(0.05f, 0.08f))) });
                }
                else
                {
                    var s = new Vector3(0.04f, 0.035f, R(0.1f, 0.18f));
                    bones.Add(new CombineInstance { mesh = cube, transform = Matrix4x4.TRS(new Vector3(x, 0.015f, z),
                        Quaternion.Euler(0f, yaw, R(-10f, 10f)), s) });
                }
            }
            // A band round each plot, out to 1.6 m past its edge.
            foreach (var p in plots)
                for (int i = 0; i < 12; i++)
                {
                    float sx = R(-1f, 1f) * (plotHalf.x + 1.6f), sz = R(-1f, 1f) * (plotHalf.y + 1.6f);
                    Drop(p.x + sx, p.z + sz);
                }
            // And a thin sprinkle across the rest of the lawn.
            for (int i = 0; i < 220; i++) Drop(R(-hx, hx), R(-hz, hz));
            var root = new GameObject("Scatter").transform;
            root.SetParent(yard, false);
            Combined(root, "ScatterPebbles", pebbles, ScatterMaterial("M_Scatter_Pebble", "#5E5C6E"));
            Combined(root, "ScatterTwigs", twigs, ScatterMaterial("M_Scatter_Twig", "#4B3A2C"));
            Combined(root, "ScatterLeaves", leaves, ScatterMaterial("M_Scatter_Leaf", "#7A4426"));
            Combined(root, "ScatterBones", bones, ScatterMaterial("M_Scatter_Bone", "#C9BFA6"));
        }

        static Material ScatterMaterial(string name, string hex)
        {
            var m = LoadOrCreateMaterial(name, "GraveyardShift/Toon");
            ColorUtility.TryParseHtmlString(hex, out var c);
            m.SetTexture("_BaseMap", Texture2D.whiteTexture);
            m.SetColor("_BaseColor", c);
            m.SetFloat("_OutlineWidth", 0f);
            m.SetFloat("_ShadowFloor", 1.0f);
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        static void Wash(Transform parent, string name, Vector3 at, Vector2 size, Material mat)
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            q.name = name;
            Object.DestroyImmediate(q.GetComponent<Collider>());
            q.transform.SetParent(parent, true);
            q.transform.SetPositionAndRotation(at, Quaternion.identity);
            q.transform.localScale = new Vector3(size.x, size.y, 1f);
            var r = q.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        /// <summary>
        /// The tall north wall either side of the portal was blank (critic, 2026-11-18): the Necromancer's green
        /// banners hang between the piers, from just under the coping.
        /// </summary>
        static void WallBanners(Transform walls, float yardW, float yardL)
        {
            float face = yardL * 0.5f;
            foreach (float x in new[] { -12.5f, -7.6f, 7.6f, 12.5f })
            {
                if (Mathf.Abs(x) > yardW * 0.5f) continue;
                // The crypt front (CryptFacade) covers the wall round the portal and hangs its own banners on its towers.
                if (walls.parent != null && walls.parent.Find("PortalCrypt") != null && Mathf.Abs(x) < CryptFacade.HalfWidth + 2.4f) continue;
                if (Mathf.Abs(x) > GreyboxSetup.WallOpeningInner - 0.5f && Mathf.Abs(x) < GreyboxSetup.WallOpeningOuter + 0.5f) continue; // the openings

                var b = YardDressing.Nest("PF_Dungeon_Banner_Green", walls, Vector3.zero, 0f, Vector3.one * 1.4f, "WallBanner");
                if (b == null) continue;
                b.transform.position = new Vector3(x, 0f, face - 0.1f);
                // Hang it by its top, just under the coping (KayKit banners face -Z: toward the yard).
                var rs = b.GetComponentsInChildren<Renderer>();
                if (rs.Length == 0) continue;
                var bounds = rs[0].bounds;
                foreach (var r in rs) bounds.Encapsulate(r.bounds);
                b.transform.position += Vector3.up * (8.6f - bounds.max.y);
                b.transform.position += Vector3.forward * (face - 0.06f - bounds.max.z);
                foreach (var r in rs)
                {
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    // Bright yellow-green banners outshone the portal (critic, 2026-11-18): a dark, unlit copy.
                    // Pass 11: a little less saturated again (critic: the green fights the portal).
                    // Pass 12: green pulled down against red and blue, so it reads as dull cloth rather than a logo.
                    r.sharedMaterial = DarkCopy(r.sharedMaterial, "M_Toon_Palette_BannerDark", new Color(0.7f, 0.56f, 0.66f));
                }
            }
        }

        /// <summary>
        /// Grime on the crypt (critic pass 12: no base, no grime, no edge wear): the wall's stain streaks hung under the
        /// eaves on both long sides and the back.
        /// </summary>
        static void CryptGrime(Transform yard)
        {
            Bounds? b = null;
            foreach (var mf in yard.GetComponentsInChildren<MeshFilter>())
                if (mf.sharedMesh != null && mf.sharedMesh.name.Contains("Crypt") && mf.TryGetComponent(out MeshRenderer r))
                {
                    if (b == null) b = r.bounds; else { var bb = b.Value; bb.Encapsulate(r.bounds); b = bb; }
                }
            if (b == null) return;
            var c = b.Value;
            var mat = AssetDatabase.LoadAssetAtPath<Material>($"{Dir}/M_WallStains.mat");
            if (mat == null) return;
            var root = new GameObject("CryptGrime").transform;
            root.SetParent(yard, true);
            float h = c.size.y * 0.5f, y = c.min.y + c.size.y * 0.62f;
            void Streak(Vector3 at, Vector3 facing, float width, bool mirror)
            {
                var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                q.name = "Grime";
                Object.DestroyImmediate(q.GetComponent<Collider>());
                q.transform.SetParent(root, true);
                // A quad's visible side faces -Z: turn it so that side looks out of the facade.
                q.transform.SetPositionAndRotation(at, Quaternion.LookRotation(-facing));
                q.transform.localScale = new Vector3(mirror ? -width : width, h, 1f);
                var mr = q.GetComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
            // Inset a little from the bounds: the cornice overhangs the wall face.
            float inX = c.size.x * 0.06f, inZ = c.size.z * 0.06f;
            for (int i = 0; i < 2; i++)
            {
                float z = c.center.z + (i == 0 ? -0.22f : 0.22f) * c.size.z;
                Streak(new Vector3(c.min.x + inX - 0.03f, y, z), Vector3.left, c.size.z * 0.42f, i == 1);
                Streak(new Vector3(c.max.x - inX + 0.03f, y, z), Vector3.right, c.size.z * 0.42f, i == 0);
            }
            Streak(new Vector3(c.center.x, y, c.min.z + inZ - 0.03f), Vector3.back, c.size.x * 0.7f, false);
        }

        /// <summary>
        /// The avenue's lantern posts read as black sticks against the lawn (critic passes 10-12): a palette copy with a
        /// higher shadow floor and a warm rim, so the wood shows its shape; the glass keeps its glow.
        /// </summary>
        static void LanternPosts(Transform yard)
        {
            string path = $"{Dir}/M_Toon_Palette_Post.mat";
            foreach (var t in yard.GetComponentsInChildren<Transform>())
            {
                if (t.name != "LanternPost") continue;
                foreach (var r in t.GetComponentsInChildren<MeshRenderer>())
                {
                    var src = r.sharedMaterial;
                    if (src == null || src.name == "M_Toon_Palette_Post") continue;
                    var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                    if (m == null) { m = new Material(src); AssetDatabase.CreateAsset(m, path); }
                    m.CopyPropertiesFromMaterial(src);
                    m.SetColor("_BaseColor", new Color(1.25f, 1.15f, 1.1f));
                    m.SetFloat("_ShadowFloor", 1.25f);
                    m.SetColor("_RimColor", H("#C89A70"));
                    m.SetFloat("_RimStrength", 0.45f);
                    m.SetFloat("_RimPower", 2.2f);
                    EditorUtility.SetDirty(m);
                    r.sharedMaterial = m;
                }
            }
        }

        /// <summary>
        /// The district fences' stone was the brightest thing in the map shots (critic pass 12): every fence piece and
        /// pillar is drawn with a darker, cooler copy of its palette material (DistrictMap.fenceMaterial).
        /// </summary>
        static void FenceMaterial(Gameplay.Districts.DistrictMap map)
        {
            if (map == null) return;
            var pillar = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Art/Prefabs/PF_Fence_Pillar.prefab");
            var src = pillar != null ? pillar.GetComponentInChildren<MeshRenderer>()?.sharedMaterial : null;
            if (src == null) return;
            string path = $"{Dir}/M_Toon_Palette_Fence.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(src); AssetDatabase.CreateAsset(m, path); }
            m.CopyPropertiesFromMaterial(src);
            m.SetColor("_BaseColor", new Color(0.72f, 0.71f, 0.8f));
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            var so = new SerializedObject(map);
            so.FindProperty("fenceMaterial").objectReferenceValue = m;
            so.ApplyModifiedPropertiesWithoutUndo();
            map.RebuildBoundary();
        }

        /// <summary>A darkened, non-glowing copy of a palette material (one per name).</summary>
        internal static Material DarkCopy(Material source, string name, Color tint)
        {
            string path = $"{Dir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(source);
                AssetDatabase.CreateAsset(m, path);
            }
            m.CopyPropertiesFromMaterial(source);
            m.SetColor("_BaseColor", tint);
            m.SetColor("_EmissionColor", Color.black);
            m.SetFloat("_ShadowFloor", 1.0f); // cloth in shadow still reads as cloth, not a hole
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>
        /// Moss and water stains running down the tall north wall from under the coping (critic, 2026-11-18: the
        /// panels either side of the portal were flat and empty). Alpha-blended quads just off the wall face,
        /// behind the banners.
        /// </summary>
        static void WallStains(Transform walls, float yardW, float yardL)
        {
            float face = yardL * 0.5f;
            var mat = LoadOrCreateMaterial("M_WallStains", "Universal Render Pipeline/Particles/Unlit");
            mat.SetTexture("_BaseMap", StainTexture());
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent - 10;
            EditorUtility.SetDirty(mat);
            int i = 0;
            // Piece 4: the panels between the wall's two openings (x 7..11) and its ends.
            foreach (float x in new[] { -13.4f, 13.4f })
            {
                if (Mathf.Abs(x) > yardW * 0.5f) continue;
                var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                q.name = "WallStains";
                Object.DestroyImmediate(q.GetComponent<Collider>());
                q.transform.SetParent(walls, true);
                q.transform.SetPositionAndRotation(new Vector3(x + (i % 2 == 0 ? 0.3f : -0.4f), 6.4f, face - 0.03f), Quaternion.identity);
                // Mirror every other one so the four panels don't repeat.
                q.transform.localScale = new Vector3(i % 2 == 0 ? 4.4f : -4.4f, 5.6f, 1f);
                var r = q.GetComponent<MeshRenderer>();
                r.sharedMaterial = mat;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                i++;
            }
        }

        /// <summary>
        /// Stone courses on the tall north wall (critic pass 11: the panels either side of the portal were dead flat):
        /// dark mortar lines every 0.6 m with staggered joints, a few blocks a shade darker, all one combined mesh
        /// just off the wall face. The piers stand in front and hide the lines behind them; the portal frame is skipped.
        /// </summary>
        static void WallCourses(Transform walls, float yardW, float yardL)
        {
            var cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            float face = yardL * 0.5f - 0.012f;
            const float frameHalf = 5.3f, bottom = 1.3f, top = 8.2f, course = 0.6f, joint = 0.035f;
            var lines = new List<CombineInstance>();
            var blocks = new List<CombineInstance>();
            var rng = new System.Random(911);
            for (int side = -1; side <= 1; side += 2)
            {
                float x0 = side < 0 ? -yardW * 0.5f : frameHalf, x1 = side < 0 ? -frameHalf : yardW * 0.5f;
                int row = 0;
                for (float y = bottom; y < top; y += course, row++)
                {
                    // Piece 4: the wall's openings (x 7..11 either side) are cut out of the courses.
                    if (x1 - x0 > 4f)
                    {
                        float o0 = side < 0 ? -GreyboxSetup.WallOpeningOuter : GreyboxSetup.WallOpeningInner;
                        float o1 = side < 0 ? -GreyboxSetup.WallOpeningInner : GreyboxSetup.WallOpeningOuter;
                        if (y < GreyboxSetup.WallOpeningHeight)
                        {
                            foreach (var (a0, a1) in new[] { (x0, o0), (o1, x1) })
                                if (a1 > a0) lines.Add(new CombineInstance { mesh = cube, transform = Matrix4x4.TRS(new Vector3((a0 + a1) * 0.5f, y, face),
                                    Quaternion.identity, new Vector3(a1 - a0, joint, 0.02f)) });
                            continue;
                        }
                    }
                    lines.Add(new CombineInstance { mesh = cube, transform = Matrix4x4.TRS(new Vector3((x0 + x1) * 0.5f, y, face),
                        Quaternion.identity, new Vector3(x1 - x0, joint, 0.02f)) });
                    float blockW = 1.1f, start = x0 + (row % 2 == 0 ? 0f : blockW * 0.5f);
                    for (float x = start; x < x1; x += blockW)
                    {
                        if (x > x0 + 0.05f)
                            lines.Add(new CombineInstance { mesh = cube, transform = Matrix4x4.TRS(new Vector3(x, y + course * 0.5f, face),
                                Quaternion.identity, new Vector3(joint, course, 0.02f)) });
                        // About one block in seven a shade darker.
                        if (rng.NextDouble() < 0.14 && x + blockW < x1)
                            blocks.Add(new CombineInstance { mesh = cube, transform = Matrix4x4.TRS(new Vector3(x + blockW * 0.5f, y + course * 0.5f, face + 0.002f),
                                Quaternion.identity, new Vector3(blockW - joint, course - joint, 0.016f)) });
                    }
                }
            }
            // The meshes are in world space: keep the root at the world origin under the walls.
            var root = new GameObject("WallCourses").transform;
            root.SetParent(walls, true);
            var mortar = StoneMaterial("M_Toon_WallMortar", "#24223A");
            mortar.SetFloat("_OutlineWidth", 0f);
            var dark = StoneMaterial("M_Toon_WallBlockDark", "#2E2C44");
            dark.SetFloat("_OutlineWidth", 0f);
            Combined(root, "WallMortar", lines, mortar);
            Combined(root, "WallBlocksDark", blocks, dark);
        }

        static Texture2D StainTexture()
        {
            string path = $"{Dir}/T_WallStains.png";
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (tex != null) return tex;
            const int w = 128, h = 192;
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var rng = new System.Random(4242);
            var moss = H("#2E4A34");
            var damp = H("#1E1C2A");
            var a = new float[w];
            var kind = new float[w];
            // Drips: runs of columns of varying length from the top, some moss, some dark water.
            for (int x = 0; x < w; )
            {
                int run = 1 + rng.Next(4);
                float len = (float)(0.15 + rng.NextDouble() * 0.8);
                float k = (float)rng.NextDouble();
                for (int j = 0; j < run && x < w; j++, x++) { a[x] = rng.NextDouble() < 0.35 ? 0f : len * (0.85f + (float)rng.NextDouble() * 0.3f); kind[x] = k; }
            }
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float fromTop = 1f - (y + 0.5f) / h;         // 0 at the top
                float alpha = 0f;
                if (a[x] > 0f && fromTop < a[x]) alpha = Mathf.Lerp(0.55f, 0.1f, fromTop / a[x]);
                // A band of moss right under the coping, ragged.
                float band = Mathf.Clamp01(1f - fromTop / (0.08f + 0.05f * Mathf.PerlinNoise(x * 0.15f, 3f)));
                alpha = Mathf.Max(alpha, band * 0.6f);
                // Soft sides so the quad's edges never show.
                float side = Mathf.Clamp01(Mathf.Min(x, w - 1 - x) / 14f);
                alpha *= side;
                var c = kind[x] < 0.6f ? moss : damp;
                t.SetPixel(x, y, new Color(c.r, c.g, c.b, alpha));
            }
            File.WriteAllBytes(path, t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(path);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.alphaIsTransparency = true;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.filterMode = FilterMode.Point; // crisp, painted drips like the rest of the low-poly look
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>
        /// A copy of the shared palette material (and its glow map) with some swatch cells recoloured, for one family
        /// of models. Cells count left to right, bottom row first (8 x 4; cell 6 is the lantern glow). `glow` null
        /// keeps the cell's glow as it was; Color.black turns it off; a colour makes it glow that colour.
        /// The shared palette is append-only and every other model still uses it unchanged.
        /// </summary>
        public static Material PaletteVariant(string name, params (int cell, Color colour, Color? glow)[] edits) =>
            PaletteVariantAt($"{Dir}/M_Toon_Palette_{name}.mat", name, edits);

        /// <summary>
        /// Linda's body (intro/onboarding Task 8): Asset Forge's corpse-basic, the mailman's body, with its torn vest and
        /// trousers (cells 16 and 17, the shared palette's browns) as a dusty mauve cardigan and a darker mauve skirt.
        /// The mailman keeps the shared palette (his brown vest, navy cap).
        /// </summary>
        public static Material LindaPalette() =>
            PaletteVariant("Linda", (16, H("#8E6F86"), null), (17, H("#6A4F66"), null));

        /// <summary><see cref="PaletteVariant"/> with the material saved at <paramref name="matPath"/> (textures still in Art/Atmosphere).</summary>
        public static Material PaletteVariantAt(string matPath, string name, params (int cell, Color colour, Color? glow)[] edits)
        {
            Directory.CreateDirectory(Dir);
            var shared = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Art/Materials/M_Toon_Palette.mat");
            var baseTex = Recolour(shared.GetTexture("_BaseMap") as Texture2D, $"{Dir}/T_Palette_{name}.png",
                e => e.colour, edits);
            var glowTex = Recolour(shared.GetTexture("_EmissionMap") as Texture2D, $"{Dir}/T_Palette_{name}_Glow.png",
                e => e.glow, edits);
            var m = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (m == null)
            {
                m = new Material(shared);
                AssetDatabase.CreateAsset(m, matPath);
            }
            else m.CopyPropertiesFromMaterial(shared);
            m.SetTexture("_BaseMap", baseTex);
            if (glowTex != null) m.SetTexture("_EmissionMap", glowTex);
            EditorUtility.SetDirty(m);
            return m;
        }

        static Texture2D Recolour(Texture2D source, string path, System.Func<(int cell, Color colour, Color? glow), Color?> pick,
            (int cell, Color colour, Color? glow)[] edits)
        {
            if (source == null) return null;
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            tex.LoadImage(File.ReadAllBytes(AssetDatabase.GetAssetPath(source)));
            int cw = tex.width / 8, ch = tex.height / 4;
            foreach (var e in edits)
            {
                var c = pick(e);
                if (c == null) continue;
                int col = e.cell % 8, row = e.cell / 8;
                for (int y = row * ch; y < (row + 1) * ch; y++)
                for (int x = col * cw; x < (col + 1) * cw; x++) tex.SetPixel(x, y, c.Value);
            }
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path);
            if (AssetImporter.GetAtPath(path) is TextureImporter ti)
            {
                ti.filterMode = FilterMode.Point;
                ti.mipmapEnabled = false;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.textureCompression = TextureImporterCompression.Uncompressed;
                ti.npotScale = TextureImporterNPOTScale.None;
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        public static Color H(string hex) => ColorUtility.TryParseHtmlString(hex, out var c) ? c : Color.magenta;

        public static Material StoneMaterial(string name, string hex)
        {
            var m = LoadOrCreateMaterial(name, "GraveyardShift/Toon");
            ColorUtility.TryParseHtmlString(hex, out var c);
            m.SetTexture("_BaseMap", Texture2D.whiteTexture);
            m.SetColor("_BaseColor", c);
            m.SetFloat("_OutlineWidth", 0.004f);
            EditorUtility.SetDirty(m);
            return m;
        }

        // ───────────────────────────── dressing ─────────────────────────────

        /// <summary>
        /// KayKit Halloween dressing (owner approved, 2026-11-18), hand-placed and fixed like the rest of the decor:
        /// pumpkins and jack-o'-lanterns at the crypt and the portal dais, skull posts flanking the dais, candles at
        /// a quarter of the plots, benches and a shrine along the walls, haybales by the crypt, a scarecrow in a
        /// corner. Nothing lands on a plot (that would remove it from the night) or on anything solid; small props
        /// have no collider, so the generator's decor check never sees them.
        /// </summary>
        static void Dress(Transform yard, List<Vector3> plots, Vector3 portal, float yardW, float yardL)
        {
            var root = new GameObject("Dressing").transform;
            root.SetParent(yard, false);
            var blockers = new List<Bounds>();
            foreach (var c in yard.GetComponentsInChildren<Collider>())
            {
                if (c.transform.parent != null && c.transform.parent.name == "Ground") continue;
                if (c.bounds.size.x > yardW * 0.9f || c.bounds.size.z > yardL * 0.9f) continue;
                blockers.Add(c.bounds);
            }
            var plotHalf = YardPlotHalf();
            int placed = 0, skipped = 0;
            void Put(string prefab, float x, float z, float yaw, float radius = 0.4f, float scale = 1f)
            {
                foreach (var p in plots)
                    if (Mathf.Abs(x - p.x) < plotHalf.x + radius && Mathf.Abs(z - p.z) < plotHalf.y + radius) { skipped++; return; }
                foreach (var b in blockers)
                {
                    var e = b; e.Expand(new Vector3(radius * 2f, 0f, radius * 2f));
                    if (e.Contains(new Vector3(x, e.center.y, z))) { skipped++; return; }
                }
                var go = YardDressing.Nest(prefab, root, new Vector3(x, 0f, z), yaw, Vector3.one * scale, prefab.Replace("PF_", ""));
                if (go == null) { skipped++; return; }
                foreach (var col in go.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(col);
                placed++;
            }

            float hl = yardL * 0.5f, hw = yardW * 0.5f;
            float cryptFront = CryptWorkshop.CryptFrontZ(s_cryptHl), stairTop = CryptWorkshop.StairTopZ(s_cryptHl);
            // The crypt: pumpkins piled at its front corners, jack-o'-lanterns lighting the top of the stairs.
            foreach (int s in new[] { -1, 1 })
            {
                Put("PF_Pumpkin_Orange", s * 2.3f, cryptFront + 0.6f, 30f * s, 0.3f);
                Put("PF_Pumpkin_Yellow_Small", s * 2.9f, cryptFront + 1.0f, -20f * s, 0.25f);
                Put("PF_Pumpkin_Orange_Small", s * 1.7f, cryptFront + 1.3f, 70f * s, 0.25f);
                Put("PF_Pumpkin_Orange_Jackolantern", s * 1.65f, stairTop + 0.5f, 180f + 25f * s, 0.3f);
                Put("PF_Candle_Triple", s * 1.4f, cryptFront + 0.35f, 0f, 0.2f);
            }
            Put("PF_Haybale", -5.2f, cryptFront - 2.5f, 80f, 0.6f);
            Put("PF_Haybale", -5.4f, cryptFront - 4.1f, 95f, 0.6f);
            Put("PF_Haybale", 5.1f, cryptFront - 3.2f, -85f, 0.6f);

            // The portal: skull posts flanking the dais, jack-o'-lanterns and pumpkins at its front corners.
            foreach (int s in new[] { -1, 1 })
            {
                Put("PF_Post_Skull", s * 4.0f, portal.z + 0.6f, s > 0 ? -90f : 90f, 0.3f);
                Put("PF_Pumpkin_Yellow_Jackolantern", s * 4.3f, portal.z - 2.6f, 180f - 20f * s, 0.3f);
                Put("PF_Pumpkin_Orange", s * 5.0f, portal.z - 1.9f, 40f * s, 0.3f);
                Put("PF_Pumpkin_Yellow_Small", s * 4.9f, portal.z - 3.2f, 10f * s, 0.25f);
            }

            // Along the walls: two benches, a shrine with a candle plaque, a scarecrow in the far corner.
            Put("PF_Bench_Decorated", -hw + 1.3f, 2.0f, 90f, 0.6f);
            Put("PF_Bench", hw - 1.3f, -3.0f, -90f, 0.6f);
            Put("PF_Shrine_Candles", -hw + 1.2f, 14.5f, 90f, 0.5f); // clear of the west passage (z 8-12)
            Put("PF_Plaque_Candles", -hw + 2.3f, 14.5f, 90f, 0.4f);
            Put("PF_Scarecrow", hw - 2.0f, hl - 6.0f, -140f, 0.5f);
            Put("PF_Skull_Candle", hw - 1.4f, 4.0f, -90f, 0.3f);
            Put("PF_Candle_Melted", -hw + 1.4f, -6.5f, 0f, 0.2f);

            // Candles at about a quarter of the plots, beside the grave, never on it.
            var rng = new System.Random(1031);
            string[] candles = { "PF_Candle", "PF_Candle_Melted", "PF_Candle_Triple", "PF_Skull_Candle" };
            // Only by the plots that have a grave from night one (nearest the portal first): a candle by an empty
            // plot reads as a stray marker (critic 2).
            for (int pi = 0; pi < plots.Count && pi < 12; pi++)
            {
                var p = plots[pi];
                if (rng.NextDouble() > 0.4) continue;
                // East side only: yard graves face 180 degrees, so the dug-out pile lands on the west (local +X).
                float x = p.x + plotHalf.x + 0.32f, z = p.z + (float)(rng.NextDouble() - 0.5) * plotHalf.y;
                // Placed right beside the plot on purpose: check against everything but the plots.
                bool hit = false;
                foreach (var b in blockers)
                    if (b.Contains(new Vector3(x, b.center.y, z))) { hit = true; break; }
                if (hit) { skipped++; continue; }
                var go = YardDressing.Nest(candles[rng.Next(candles.Length)], root, new Vector3(x, 0f, z),
                    (float)rng.NextDouble() * 360f, Vector3.one, "GraveCandle");
                if (go != null) { foreach (var col in go.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(col); placed++; }
            }
            // Old bones in the open middle of the yard, so it isn't a bare lawn between the graves.
            var boneRng = new System.Random(77);
            string[] bones = { "PF_Loot_Bone_A", "PF_Loot_Bone_B", "PF_Loot_Bone_C", "PF_Loot_Skull", "PF_Loot_Ribcage" };
            for (int k = 0; k < 40 && placed < 60; k++)
            {
                float x = (float)(boneRng.NextDouble() * 2 - 1) * (hw - 3f), z = (float)(boneRng.NextDouble() * 2 - 1) * (hl - 6f);
                if (Mathf.Abs(x) < 4f) continue; // the stairs-to-portal sightline
                Put(bones[boneRng.Next(bones.Length)], x, z, (float)boneRng.NextDouble() * 360f, 0.5f, 0.9f);
            }

            // Pumpkins, haybales and the scarecrow: KayKit's yellows snap to the lantern-glow swatch (cell 6), so they
            // glowed like lanterns, and the jack-o'-lanterns' carved faces (cell 27) didn't glow at all (critic 2).
            var dressingPalette = PaletteVariant("Dressing",
                (6, H("#B98D3C"), Color.black),     // straw / yellow pumpkin, no glow
                (27, H("#FFB347"), H("#FFB347")),   // carved faces glow warm
                (1, H("#D9792B"), null));           // pumpkin orange, a touch deeper
            foreach (Transform t in root)
                if (t.name.StartsWith("Pumpkin") || t.name.StartsWith("Haybale") || t.name.StartsWith("Scarecrow"))
                    foreach (var r in t.GetComponentsInChildren<Renderer>()) r.sharedMaterial = dressingPalette;
            // Candles' flames sit on the white cell (30), which doesn't glow: they read as unlit sticks (critic 3).
            var candlePalette = PaletteVariant("Candle", (30, H("#FFD27A"), H("#FFB347")));
            foreach (Transform t in root)
                if (t.name.Contains("Candle") || t.name.StartsWith("Shrine") || t.name.StartsWith("Plaque"))
                    foreach (var r in t.GetComponentsInChildren<Renderer>()) r.sharedMaterial = candlePalette;
            Debug.Log($"[Atmosphere] dressing: {placed} placed, {skipped} skipped (on a plot or something solid).");
        }

        // ───────────────────────────── sky, fog, ambient ─────────────────────────────

        static void Sky(Camera cam)
        {
            var sky = LoadOrCreateMaterial("M_NightSky", "GraveyardShift/NightSky");
            sky.SetColor("_Horizon", FogColor);
            sky.SetVector("_MoonDir", MoonDir);
            // Set every colour, so a material made by an earlier version picks up the current look.
            sky.SetColor("_Zenith", H("#0B0A1A"));
            sky.SetColor("_Mid", H("#1C1A3A"));
            sky.SetColor("_CloudColor", H("#33305C"));
            sky.SetColor("_CloudRim", H("#5C5888"));
            sky.SetFloat("_CloudCover", 0.5f);
            sky.SetColor("_HillColor", H("#2A2850"));
            sky.SetColor("_TreeMid", H("#1E1C38"));
            sky.SetColor("_TreeColor", H("#141326"));
            EditorUtility.SetDirty(sky);
            RenderSettings.skybox = sky;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = FogStart;
            RenderSettings.fogEndDistance = FogEnd;
            RenderSettings.fogColor = FogColor;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            // Critic pass 17 (the mid-ground was one flat purple band): the fill moves from violet toward a cool
            // slate blue, so ground and stone stop sharing one hue. Still a night: about the same strength as before.
            RenderSettings.ambientSkyColor = AmbientSky;
            RenderSettings.ambientEquatorColor = AmbientEquator;
            RenderSettings.ambientGroundColor = AmbientGround;
            cam.clearFlags = CameraClearFlags.Skybox;
            // Sight lines (piece 4, Task 13, "silhouettes far, fog near"): the far clip is 350 m so the skyline's
            // silhouettes (layer Silhouette, MapBuilder.Silhouettes) read past the fog; every other layer still stops
            // just past the fog's end (LayerCullDistances: FogEnd + 6, the old far clip; late-game test, 2026-11-19: a
            // 120 m clip drawing the whole map cost up to 7k draw calls).
            cam.farClipPlane = FarClip;
            // The moonlight carries the scene: cooler and paler than the old lavender key (critic pass 17: #B8C4FF at 1.1).
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.type == LightType.Directional)
                {
                    l.color = MoonColour;
                    l.intensity = MoonIntensity;
                }
        }

        public static readonly Color MoonColour = new(0.722f, 0.769f, 1f); // #B8C4FF
        public const float MoonIntensity = 1.1f;
        /// <summary>Ground and grass in shadow lean teal-grey (critic pass 17: #1E2638 shadows), stone keeps the lavender default.</summary>
        static readonly Color GroundShadowTint = new(0.37f, 0.49f, 0.54f);
        static readonly Color AmbientSky = new(0.17f, 0.2f, 0.31f), AmbientEquator = new(0.11f, 0.13f, 0.19f),
            AmbientGround = new(0.05f, 0.06f, 0.075f);

        // ───────────────────────────── post-processing ─────────────────────────────

        static void Post(Camera cam)
        {
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.FastApproximateAntialiasing;

            var path = $"{Dir}/VP_Night.asset";
            AssetDatabase.DeleteAsset(path);
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);
            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(0.8f);
            bloom.intensity.Override(1.2f);
            bloom.scatter.Override(0.7f);
            var vignette = profile.Add<Vignette>(true);
            vignette.intensity.Override(0.36f);
            vignette.smoothness.Override(0.45f);
            vignette.color.Override(new Color(0.04f, 0.03f, 0.08f));
            var grade = profile.Add<ColorAdjustments>(true);
            grade.saturation.Override(0f);
            grade.contrast.Override(12f);
            grade.postExposure.Override(0.15f);
            var split = profile.Add<SplitToning>(true);
            // Critic pass 17: shadows toward teal-grey instead of violet (the violet split pulled every dark value into
            // one purple band), highlights a slight warm #FFD9A8 (split toning is a soft-light blend round mid grey,
            // so the colour is mid grey moved a fifth of the way toward it; the old highlight was a stronger orange).
            split.shadows.Override(new Color(0.36f, 0.41f, 0.45f));
            split.highlights.Override(Color.Lerp(new Color(0.5f, 0.5f, 0.5f), H("#FFD9A8"), 0.2f));
            split.balance.Override(-10f);
            foreach (var c in profile.components) AssetDatabase.AddObjectToAsset(c, profile);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();

            var go = new GameObject("PostProcess");
            var volume = go.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = profile;
        }

        // ───────────────────────────── ground ─────────────────────────────

        /// <summary>
        /// A top-down map of the whole map area: R = path (packed dirt), G = worn ground. The yard's lantern
        /// avenue and the aprons at the stairs and the portal are paths; every fixed plot gets a skirt of turned
        /// earth, the lantern posts a ring of trodden ground, and the yard's aisles a patchy wear.
        /// </summary>
        /// <summary>
        /// The ground map, in world space over the whole piece 4 map plus a 40 m margin (2048 x 1280 px, ~0.2 m a pixel).
        /// R path, G worn or turned earth, B outside (darkened), A which district (placement index + 1, unblurred). The yard's
        /// features are in the core frame (<paramref name="plots"/>, the portal, the stair top, the lantern posts) and are
        /// painted through <see cref="s_coreToWorld"/>; the districts, the lane and the walkways come from the layout.
        /// </summary>
        static Texture2D PaintGroundMap(Transform yard, MapLayout layout, List<Vector3> plots, Vector3 portal, Vector3 stairTop,
            float yardW, float yardL, out Vector4 rect)
        {
            const int sizeX = 2048, sizeZ = 1280;
            const float margin = 40f;
            var bounds = MapBuilder.LayoutBounds(layout);
            rect = new Vector4(bounds.xMin - margin, bounds.yMin - margin, bounds.width + margin * 2f, bounds.height + margin * 2f);
            var px = new Color32[sizeX * sizeZ];
            float mPerPx = rect.z / sizeX, mPerPxZ = rect.w / sizeZ;
            var plotHalf = YardPlotHalf();
            var posts = new List<Vector3>();
            foreach (var t in yard.GetComponentsInChildren<Transform>())
                if (t.name == "LanternPost") posts.Add(t.position);
            var toCore = s_coreToWorld.inverse;
            // Only the pixels round the yard need the yard's own tests.
            var yardWorld = MapBuilder.WorldRect(s_coreToWorld, new Rect(-yardW * 0.5f - 6f, -yardL * 0.5f - 6f, yardW + 12f, yardL + 12f));

            for (int j = 0; j < sizeZ; j++)
            for (int i = 0; i < sizeX; i++)
            {
                float wx = rect.x + (i + 0.5f) * mPerPx, wz = rect.y + (j + 0.5f) * mPerPxZ;
                if (!yardWorld.Contains(new Vector2(wx, wz))) { px[j * sizeX + i] = new Color32(0, 0, 255, 0); continue; }
                var c = toCore.MultiplyPoint3x4(new Vector3(wx, 0f, wz));
                float x = c.x, z = c.z;
                float r = 0f, g = 0f;
                bool inYard = Mathf.Abs(x) < yardW * 0.5f && Mathf.Abs(z) < yardL * 0.5f;
                if (inYard) g = 0.36f; // aisles: patchy wear, the noise in the shader decides where

                bool nearPlot = false;
                foreach (var p in plots)
                {
                    float dx = Mathf.Abs(x - p.x) - plotHalf.x, dz = Mathf.Abs(z - p.z) - plotHalf.y;
                    if (dx < 0.35f && dz < 0.35f) { g = 1f; nearPlot = true; }
                }
                if (!nearPlot)
                {
                    // The lantern avenue from the stairs to the portal, a little wider at each end.
                    if (Mathf.Abs(x) < 1.25f && z > stairTop.z && z < portal.z) r = 1f;
                    if (Vector2.Distance(new Vector2(x, z), new Vector2(stairTop.x, stairTop.z)) < 3.2f) r = 1f;
                    if (Vector2.Distance(new Vector2(x, z), new Vector2(portal.x, portal.z)) < 4.6f) g = Mathf.Max(g, 1f);
                }
                foreach (var p in posts)
                    if (Vector2.Distance(new Vector2(x, z), new Vector2(p.x, p.z)) < 1.0f) g = Mathf.Max(g, 0.9f);
                px[j * sizeX + i] = new Color32((byte)(r * 255), (byte)(g * 255), (byte)(inYard ? 0 : 255), 0);
            }

            var mr = rect;
            void Fill(Rect w, System.Func<float, float, Color32, Color32> f)
            {
                int i0 = Mathf.Max(0, Mathf.FloorToInt((w.xMin - mr.x) / mPerPx)), i1 = Mathf.Min(sizeX - 1, Mathf.CeilToInt((w.xMax - mr.x) / mPerPx));
                int j0 = Mathf.Max(0, Mathf.FloorToInt((w.yMin - mr.y) / mPerPxZ)), j1 = Mathf.Min(sizeZ - 1, Mathf.CeilToInt((w.yMax - mr.y) / mPerPxZ));
                for (int j = j0; j <= j1; j++)
                for (int i = i0; i <= i1; i++)
                    px[j * sizeX + i] = f(mr.x + (i + 0.5f) * mPerPx, mr.y + (j + 0.5f) * mPerPxZ, px[j * sizeX + i]);
            }
            // The walkways (the forecourt, the east road and its spur) and the row's lane: packed path, not outside.
            foreach (var wk in MapBuilder.Walkways(layout))
                Fill(wk.rect, (x, z, c) => new Color32(wk.path ? (byte)200 : c.r, c.g, 0, c.a));
            if (layout != null)
            {
                // The districts get the yard's treatment: no outer darkening, the aisles' patchy wear, turned earth round
                // every plot. A: which district (placement index + 1, unblurred), so the shader can leave a locked one as
                // meadow (DistrictMap sets which are open).
                int placement = 0;
                foreach (var e in layout.districts)
                {
                    if (e.id == "StartYard") continue;
                    int idx = placement++;
                    byte a = (byte)(idx < Gameplay.Districts.DistrictMap.MaxTrackedDistricts ? idx + 1 : 0);
                    var outline = e.outline;
                    Fill(MapBuilder.BoundsOf(outline), (x, z, c) =>
                        Core.Map.Outline.Contains(outline, new Vector2(x, z)) ? new Color32(c.r, (byte)Mathf.Max(c.g, 92), 0, a) : c);
                    var size = Footprints.Of(e.footprint);
                    foreach (var p in e.plots)
                    {
                        var skirt = MapBuilder.BoxBounds(p.position, size + new Vector2(0.7f, 0.7f), p.yaw);
                        Fill(skirt, (x, z, c) => new Color32(0, 255, c.b, c.a));
                    }
                    // A grave field's mud paths and the mud round its puddles (map rework, piece 1): packed path, so no
                    // grass grows there (DistrictGrass skips path).
                    foreach (var mud in e.paths)
                        for (int k = 1; k < mud.points.Count; k++)
                        {
                            Vector2 pa = mud.points[k - 1], pb = mud.points[k];
                            float hw = mud.width * 0.5f;
                            var box = Rect.MinMaxRect(Mathf.Min(pa.x, pb.x) - hw - 1f, Mathf.Min(pa.y, pb.y) - hw - 1f,
                                Mathf.Max(pa.x, pb.x) + hw + 1f, Mathf.Max(pa.y, pb.y) + hw + 1f);
                            Fill(box, (x, z, c) => Core.Map.FieldLayout.DistanceToSegment(new Vector2(x, z), pa, pb) < hw
                                ? new Color32(230, c.g, 0, c.a) : c);
                        }
                    foreach (var pd in e.puddles)
                    {
                        var at = new Vector2(pd.x, pd.z);
                        float rr = pd.w + 0.5f;
                        Fill(new Rect(at.x - rr, at.y - rr, rr * 2f, rr * 2f), (x, z, c) => Vector2.Distance(new Vector2(x, z), at) < rr
                            ? new Color32((byte)Mathf.Max(c.r, 200), c.g, 0, c.a) : c);
                    }
                }
            }
            var tex = new Texture2D(sizeX, sizeZ, TextureFormat.RGBA32, false, true);
            tex.SetPixels32(px);
            tex.Apply();
            // Blur once so the shader's wobble has a gradient to cut, rather than pixel steps.
            var blurred = Blur(tex, 2);
            var path = $"{Dir}/T_GroundMap.png";
            File.WriteAllBytes(path, blurred.EncodeToPNG());
            Object.DestroyImmediate(tex);
            Object.DestroyImmediate(blurred);
            AssetDatabase.ImportAsset(path);
            if (AssetImporter.GetAtPath(path) is TextureImporter ti)
            {
                ti.sRGBTexture = false;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.filterMode = FilterMode.Bilinear;
                ti.textureCompression = TextureImporterCompression.Uncompressed;
                ti.isReadable = true;
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Texture2D Blur(Texture2D src, int radius)
        {
            int w = src.width, h = src.height;
            var a = src.GetPixels32();
            var b = new Color32[a.Length];
            var o = new Texture2D(w, h, TextureFormat.RGBA32, false, true);
            for (int pass = 0; pass < 2; pass++)
            {
                bool horizontal = pass == 0;
                for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int sr = 0, sg = 0, sb = 0, n = 0;
                    for (int k = -radius; k <= radius; k++)
                    {
                        int xx = horizontal ? Mathf.Clamp(x + k, 0, w - 1) : x;
                        int yy = horizontal ? y : Mathf.Clamp(y + k, 0, h - 1);
                        var c = a[yy * w + xx];
                        sr += c.r; sg += c.g; sb += c.b; n++;
                    }
                    // Alpha is an index (which district), never blurred.
                    b[y * w + x] = new Color32((byte)(sr / n), (byte)(sg / n), (byte)(sb / n), a[y * w + x].a);
                }
                (a, b) = (b, a);
            }
            o.SetPixels32(a);
            o.Apply();
            return o;
        }

        /// <summary>Every ground material in ground mode, each in its own hues, all reading the one ground map.</summary>
        static void GroundMaterials(Texture2D map, Vector4 rect)
        {
            void Set(string path, Color dark, Color mid, Color dry, Color dirt, Color dirtDark, Color pathCol, float dirtAmount, float outer = 0f)
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (m == null) return;
                m.SetFloat("_GroundMode", 1f);
                m.EnableKeyword("_GROUNDMODE");
                m.SetColor("_BaseColor", Color.white);
                m.SetColor("_GrassDark", dark);
                m.SetColor("_GrassMid", mid);
                m.SetColor("_GrassLight", dry);
                m.SetColor("_Dirt", dirt);
                m.SetColor("_DirtDark", dirtDark);
                m.SetColor("_PathColor", pathCol);
                m.SetFloat("_DirtAmount", dirtAmount);
                m.SetFloat("_PatchScale", 0.3f);
                m.SetFloat("_OuterDarken", outer);
                m.SetColor("_OuterColor", H("#1A2226"));
                m.SetTexture("_GroundMap", map);
                m.SetVector("_GroundMapRect", rect);
                m.SetFloat("_OutlineWidth", 0f);
                m.SetColor("_ShadowTint", GroundShadowTint);
                EditorUtility.SetDirty(m);
            }
            // The yard and the land around it: the critic's three grasses, dirt and a lighter packed path.
            // Critic pass 17 (ground and stone shared one slate-violet): grey-green grass and an olive-grey earth, a shade
            // lighter, in shadow toward teal-grey (GroundShadowTint), so the ground has its own hue under the moon.
            Set("Assets/_Game/Art/Materials/M_Toon_Ground.mat", H("#44695A"), H("#507866"), H("#668064"), H("#6A6452"), H("#575245"), H("#6E6A64"), 0.9f, 0.7f);
            const string d = "Assets/_Game/Art/Materials/Districts/";
            // District paths read as rust stripes under the night's purple light (critic, 2026-11-18): greyer.
            // Terracotta urns read garish red, outside the palette (critic pass 11): a dull clay.
            // Pass 18: the mud lanes' puddles read as holes in the ground (critic pass 17, "stains"): a lighter, sky-tinted
            // water with a cool sheen at grazing angles.
            var puddle = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Art/Materials/Districts/M_District_Puddle.mat");
            if (puddle != null)
            {
                // Final fix wave: at rim 0.45 / power 1.6 the sheen covered the whole disc at a standing view, so they
                // still read as pale discs (8b); a darker water with a thin rim only at grazing angles.
                puddle.SetColor("_BaseColor", H("#2A3450"));
                puddle.SetColor("_RimColor", H("#8A9CD0"));
                puddle.SetFloat("_RimStrength", 0.12f);
                puddle.SetFloat("_RimPower", 4f);
                puddle.SetFloat("_ShadowFloor", 1f);
                EditorUtility.SetDirty(puddle);
            }
            foreach (var (name, col) in new[] { ("M_District_Path_Dirt", new Color(0.35f, 0.31f, 0.28f)), ("M_District_Path_Mud", new Color(0.27f, 0.23f, 0.21f)),
                         ("M_District_Terracotta", H("#7A4A3A")) })
            {
                var pm = AssetDatabase.LoadAssetAtPath<Material>(d + name + ".mat");
                if (pm == null) continue;
                pm.SetColor("_BaseColor", col);
                EditorUtility.SetDirty(pm);
            }
            // Forest floor: darker, mossier, more leaf litter.
            // Pass 18: each a shade greyer and lighter, like the yard's.
            Set(d + "M_District_Ground_Forest.mat", H("#2C4638"), H("#365442"), H("#50563A"), H("#4E483A"), H("#3E392F"), H("#5E5648"), 0.68f);
            // Mines: stony grey-brown ground with only a little grass.
            Set(d + "M_District_Ground_Mine.mat", H("#3C4242"), H("#464C48"), H("#425244"), H("#585044"), H("#463F35"), H("#6A645C"), 0.6f);
            // Mud fields: wet browns with tufts of sour grass.
            Set(d + "M_District_Ground_Mud.mat", H("#3E5040"), H("#485A48"), H("#545438"), H("#4E463A"), H("#3E3830"), H("#5E564C"), 0.6f);
            // Every build, so ground materials built before the playtest fix lose their outline pass too.
            GroundCutout.MarkKnownGround();
        }

        // ───────────────────────────── grass ─────────────────────────────

        /// <summary>
        /// Low-poly grass tufts in the yard: clumped by noise, thicker along the walls, never on a plot, a path, the
        /// dais, the crypt or anything with a collider. Two combined meshes (two greens), no colliders or shadows.
        /// </summary>
        static void Grass(Transform yard, List<Vector3> plots, Texture2D map, Vector4 rect, Vector3 portal, Vector3 stairTop,
            float yardW, float yardL)
        {
            var tuft = TuftMesh();
            var blockers = new List<Bounds>();
            foreach (var c in yard.GetComponentsInChildren<Collider>())
            {
                if (c.transform.parent != null && c.transform.parent.name == "Ground") continue;
                if (c.bounds.size.x > yardW * 0.9f || c.bounds.size.z > yardL * 0.9f) continue; // walls along whole sides
                var b = c.bounds;
                b.Expand(new Vector3(0.4f, 0f, 0.4f));
                blockers.Add(b);
            }
            var rng = new System.Random(20261118);
            var combineA = new List<CombineInstance>();
            var combineB = new List<CombineInstance>();
            var combineC = new List<CombineInstance>();
            List<CombineInstance> Pick() { double r = rng.NextDouble(); return r < 0.45 ? combineA : r < 0.8 ? combineB : combineC; }
            float hx = yardW * 0.5f - 0.7f, hz = yardL * 0.5f - 0.7f;
            var plotHalf = YardPlotHalf();
            // Twice the tufts of pass 7 (critic, 2026-11-18: the ground at the player's feet felt dead).
            for (int k = 0; k < 26000 && combineA.Count + combineB.Count + combineC.Count < 2300; k++)
            {
                float x = (float)(rng.NextDouble() * 2 - 1) * hx, z = (float)(rng.NextDouble() * 2 - 1) * hz;
                // Clumps: keep a point only where low-frequency noise is high, more so near the walls.
                float edge = Mathf.Min(hx - Mathf.Abs(x), hz - Mathf.Abs(z));
                float keep = Mathf.PerlinNoise(x * 0.23f + 11f, z * 0.23f + 5f) + (edge < 2.5f ? 0.35f : 0f);
                var mm = SampleMap(map, rect, x, z);
                if (mm.r > 0.1f && mm.r <= 0.25f) keep += 0.35f;  // a fringe of grass along the paths
                if (keep < 0.47f) continue;
                bool blocked = false;
                foreach (var p in plots)
                    if (Mathf.Abs(x - p.x) < plotHalf.x + 0.6f && Mathf.Abs(z - p.z) < plotHalf.y + 0.6f) { blocked = true; break; }
                if (blocked) continue;
                var pt = new Vector3(x, 0f, z);
                foreach (var b in blockers)
                    if (b.Contains(new Vector3(x, b.center.y, z))) { blocked = true; break; }
                if (blocked) continue;
                if (Vector3.Distance(pt, new Vector3(portal.x, 0f, portal.z)) < 5f) continue;
                var m = SampleMap(map, rect, x, z);
                if (m.r > 0.25f) continue;
                float s = 0.7f + (float)rng.NextDouble() * 0.7f;
                var trs = Matrix4x4.TRS(pt, Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f), new Vector3(s, s * (0.8f + (float)rng.NextDouble() * 0.5f), s));
                Pick().Add(new CombineInstance { mesh = tuft, transform = trs });
            }
            // Tufts at each plot's corners and along its long sides, so the graves sit in the lawn (critic 2).
            foreach (var p in plots)
            {
                foreach (var (cx, cz) in new[] { (-1f, -1f), (1f, -1f), (-1f, 1f), (1f, 1f), (-1f, 0f), (1f, 0f) })
                {
                    float x = p.x + cx * (plotHalf.x + 0.4f) + (float)(rng.NextDouble() - 0.5) * 0.3f;
                    float z = p.z + cz * (plotHalf.y + 0.4f) + (float)(rng.NextDouble() - 0.5) * 0.5f;
                    bool blocked = false;
                    foreach (var b in blockers)
                        if (b.Contains(new Vector3(x, b.center.y, z))) { blocked = true; break; }
                    if (blocked || SampleMap(map, rect, x, z).r > 0.25f) continue;
                    float s = 0.6f + (float)rng.NextDouble() * 0.6f;
                    Pick().Add(new CombineInstance { mesh = tuft, transform = Matrix4x4.TRS(new Vector3(x, 0f, z),
                        Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f), Vector3.one * s) });
                }
                // Small tufts growing over the stone rim, so it sits in the lawn instead of on it (critic: trays).
                for (int t = 0; t < 11; t++)
                {
                    float u = (float)rng.NextDouble() * 2f - 1f;
                    bool longSide = rng.NextDouble() < 0.65;
                    float side = rng.NextDouble() < 0.5 ? -1f : 1f;
                    float x = p.x + (longSide ? side * (plotHalf.x - 0.05f) : u * plotHalf.x * 0.9f);
                    float z = p.z + (longSide ? u * plotHalf.y * 0.9f : side * (plotHalf.y - 0.05f));
                    float s = 0.5f + (float)rng.NextDouble() * 0.35f; // pass 10: the small ones vanished at eye height
                    Pick().Add(new CombineInstance { mesh = tuft, transform = Matrix4x4.TRS(new Vector3(x, 0.02f, z),
                        Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f), new Vector3(s, s * 0.8f, s)) });
                }
            }
            var root = new GameObject("Grass").transform;
            root.SetParent(yard, false);
            Combined(root, "GrassDark", combineA, GrassMaterial("M_Grass_Dark", "#4A7350"));
            Combined(root, "GrassMid", combineB, GrassMaterial("M_Grass_Mid", "#578058"));
            Combined(root, "GrassLight", combineC, GrassMaterial("M_Grass_Light", "#6E8A58"));
        }

        /// <summary>
        /// What the district grass needs to know, in world XZ, from the layout (piece 4): each district's outline, its
        /// bounds and floor height, its plots (the footprint turned by the plot's yaw, as a bounding box) and the colliders
        /// of its dressing (the landmark).
        /// </summary>
        sealed class DistrictLand
        {
            public readonly List<Rect> Footprints = new(), Plots = new();
            public readonly List<List<Vector2>> Outlines = new();
            public readonly List<MapLayout.DistrictEntry> Entries = new();
            public readonly List<Bounds> Blockers = new();
            public readonly List<float> Density = new(); // per footprint
            public readonly List<int> Index = new();      // per footprint: its DistrictMap placement index
            public readonly List<Gameplay.Districts.District> Instances = new(); // per footprint
            public readonly List<Rect> Cells = new();     // every plot's footprint plus a metre round it
            public Gameplay.Districts.DistrictMap Map;

            public static DistrictLand Collect(Gameplay.Districts.DistrictMap map, MapLayout layout)
            {
                var land = new DistrictLand { Map = map };
                if (map == null || layout == null) return land;
                for (int pi = 0; pi < map.Placements.Count; pi++)
                {
                    var p = map.Placements[pi];
                    if (p?.instance == null || p.layoutIndex < 0 || p.layoutIndex >= layout.districts.Count) continue;
                    var e = layout.districts[p.layoutIndex];
                    land.Footprints.Add(MapBuilder.BoundsOf(e.outline));
                    land.Outlines.Add(e.outline);
                    land.Entries.Add(e);
                    land.Density.Add(e.kind == DistrictKind.Mine ? 0.3f : e.kind == DistrictKind.Forest ? 1.15f : 1f);
                    land.Index.Add(pi);
                    land.Instances.Add(p.instance);
                    var size = GraveyardShift.Data.Footprints.Of(e.footprint);
                    foreach (var plot in e.plots)
                    {
                        land.Plots.Add(MapBuilder.BoxBounds(plot.position, size, plot.yaw));
                        land.Cells.Add(MapBuilder.BoxBounds(plot.position, size + new Vector2(2f, 2f), plot.yaw));
                    }
                    // Stations and node spots are kept clear like dressing.
                    foreach (var st in e.stations) land.Blockers.Add(new Bounds(st.position, new Vector3(6f, 40f, 6f)));
                    if (e.id == "OldMineEntrance") land.Blockers.Add(new Bounds(new Vector3(MineGreybox.CavernCentre.x, 0f, MineGreybox.CavernCentre.y), new Vector3(62f, 40f, 44f))); // no grass inside the mountain
                    foreach (var n in e.nodeSpots) land.Blockers.Add(new Bounds(n, new Vector3(2.4f, 40f, 2.4f)));
                    foreach (var c in p.instance.GetComponentsInChildren<Collider>(true))
                    {
                        var bb = c.bounds;
                        if (bb.size.x > 20f && bb.size.z > 20f) continue;
                        bb.Expand(new Vector3(0.5f, 0f, 0.5f));
                        land.Blockers.Add(bb);
                    }
                }
                return land;
            }

            /// <summary>How far (x, z) is inside footprint f's outline (negative: outside).</summary>
            public float Inside(int f, float x, float z)
            {
                var o = Outlines[f];
                var q = new Vector2(x, z);
                if (!Core.Map.Outline.Contains(o, q)) return -1f;
                float best = float.MaxValue;
                for (int i = 0; i < o.Count; i++)
                {
                    Vector2 a = o[i], b = o[(i + 1) % o.Count], ab = b - a;
                    float t = Mathf.Clamp01(Vector2.Dot(q - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
                    best = Mathf.Min(best, Vector2.Distance(q, a + ab * t));
                }
                return best;
            }
        }

        /// <summary>
        /// Grass tufts and a little litter over every district, like the yard's (critic pass 11): clumped by noise,
        /// off paths, plots, dressing and the fence line; sparse in the mines, thicker in the forests. Three grass and
        /// three litter meshes per district (culled with it), no colliders or shadows.
        /// </summary>
        static void DistrictGrass(Transform mapRoot, DistrictLand land, Texture2D map, Vector4 rect)
        {
            if (land == null || land.Footprints.Count == 0) return;
            var tuft = TuftMesh();
            var cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            var rng = new System.Random(20261119);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            var grassA = new List<CombineInstance>();
            var grassB = new List<CombineInstance>();
            var grassC = new List<CombineInstance>();
            var pebbles = new List<CombineInstance>();
            var twigs = new List<CombineInstance>();
            var leaves = new List<CombineInstance>();
            bool Free(float x, float z, float plotPad)
            {
                foreach (var p in land.Plots)
                    if (x > p.xMin - plotPad && x < p.xMax + plotPad && z > p.yMin - plotPad && z < p.yMax + plotPad) return false;
                foreach (var b in land.Blockers)
                    if (b.Contains(new Vector3(x, b.center.y, z))) return false;
                return true;
            }
            int bandTufts = 0;
            // One set of meshes per district (final fix wave: six map-wide meshes, ~80k tufts' triangles after the
            // fence bands, always drew, wherever the camera looked): each district's bounds now let frustum and far-clip
            // culling (68 m) drop the districts out of view. The same placements and the same random sequence as
            // before, only cut up by district, so the look is unchanged.
            var old0 = mapRoot.Find("DistrictGrass");
            if (old0 != null) Object.DestroyImmediate(old0.gameObject);
            var root = new GameObject("DistrictGrass").transform;
            root.SetParent(mapRoot, false);
            foreach (var old in new[] { "DistrictGrassDark", "DistrictGrassMid", "DistrictGrassLight", "DistrictPebbles", "DistrictTwigs", "DistrictLeaves" })
                AssetDatabase.DeleteAsset($"{Dir}/SM_{old}.asset"); // the map-wide meshes before the split
            var matA = GrassMaterial("M_Grass_Dark", "#4A7350");
            var matB = GrassMaterial("M_Grass_Mid", "#578058");
            var matC = GrassMaterial("M_Grass_Light", "#6E8A58");
            var matPebble = ScatterMaterial("M_Scatter_Pebble", "#5E5C6E");
            var matTwig = ScatterMaterial("M_Scatter_Twig", "#4B3A2C");
            var matLeaf = ScatterMaterial("M_Scatter_Leaf", "#7A4426");
            for (int f = 0; f < land.Footprints.Count; f++)
            {
                var fp = land.Footprints[f];
                float density = land.Density[f];
                int a0 = grassA.Count, b0 = grassB.Count, c0 = grassC.Count, p0 = pebbles.Count, t0 = twigs.Count, l0 = leaves.Count;
                // Keep 1 m off the fence line.
                float x0 = fp.xMin + 1f, x1 = fp.xMax - 1f, z0 = fp.yMin + 1f, z1 = fp.yMax - 1f;
                float area = MapBuilder.Area(land.Outlines[f]);
                int target = Mathf.RoundToInt(area * 0.85f * density);
                int placed = 0;
                for (int k = 0; k < target * 8 && placed < target; k++)
                {
                    float x = R(x0, x1), z = R(z0, z1);
                    if (land.Inside(f, x, z) < 1f) continue;
                    float keep = Mathf.PerlinNoise(x * 0.23f + 37f, z * 0.23f + 19f);
                    var mm = SampleMap(map, rect, x, z);
                    if (mm.r > 0.1f && mm.r <= 0.25f) keep += 0.35f; // a fringe along the paths
                    if (keep < 0.47f || mm.r > 0.25f || !Free(x, z, 0.5f)) continue;
                    float s = R(0.7f, 1.4f);
                    var trs = Matrix4x4.TRS(new Vector3(x, land.Entries[f].FloorAt(new Vector2(x, z)), z), Quaternion.Euler(0f, R(0f, 360f), 0f), new Vector3(s, s * R(0.8f, 1.3f), s));
                    double pick = rng.NextDouble();
                    (pick < 0.45 ? grassA : pick < 0.8 ? grassB : grassC).Add(new CombineInstance { mesh = tuft, transform = trs });
                    placed++;
                }
                // Twice the tufts in the first metres past the fence (critic pass 17: a bare corridor of fence and sky),
                // where the player looks over it: a second pass at the same density in the band 1-8 m inside the line.
                const float band = 8f;
                float bandArea = Mathf.Min(area, MapBuilder.Perimeter(land.Outlines[f]) * band);
                int bandTarget = Mathf.RoundToInt(bandArea * 0.85f * density);
                int bandPlaced = 0;
                for (int k = 0; k < bandTarget * 10 && bandPlaced < bandTarget; k++)
                {
                    float x = R(x0, x1), z = R(z0, z1);
                    float edge = land.Inside(f, x, z);
                    if (edge < 1f || edge > band) continue;
                    float keep = Mathf.PerlinNoise(x * 0.23f + 53f, z * 0.23f + 7f) + 0.1f;
                    var mm = SampleMap(map, rect, x, z);
                    if (keep < 0.47f || mm.r > 0.25f || !Free(x, z, 0.5f)) continue;
                    float s = R(0.7f, 1.4f);
                    var trs = Matrix4x4.TRS(new Vector3(x, land.Entries[f].FloorAt(new Vector2(x, z)), z), Quaternion.Euler(0f, R(0f, 360f), 0f), new Vector3(s, s * R(0.8f, 1.3f), s));
                    double pick = rng.NextDouble();
                    (pick < 0.45 ? grassA : pick < 0.8 ? grassB : grassC).Add(new CombineInstance { mesh = tuft, transform = trs });
                    bandPlaced++;
                }
                bandTufts += bandPlaced;
                // Litter: about one per 12 square metres.
                int litter = Mathf.RoundToInt(area / 12f);
                for (int k = 0; k < litter; k++)
                {
                    float x = R(x0, x1), z = R(z0, z1);
                    if (land.Inside(f, x, z) < 1f || SampleMap(map, rect, x, z).r > 0.25f || !Free(x, z, 0.1f)) continue;
                    double kind = rng.NextDouble();
                    float yaw = R(0f, 360f), floorY = land.Entries[f].FloorAt(new Vector2(x, z));
                    if (kind < 0.4)
                    {
                        var s = new Vector3(R(0.07f, 0.16f), R(0.04f, 0.09f), R(0.06f, 0.14f));
                        pebbles.Add(new CombineInstance { mesh = cube, transform = Matrix4x4.TRS(new Vector3(x, floorY + s.y * 0.3f, z),
                            Quaternion.Euler(R(-12f, 12f), yaw, R(-12f, 12f)), s) });
                    }
                    else if (kind < 0.65)
                        twigs.Add(new CombineInstance { mesh = cube, transform = Matrix4x4.TRS(new Vector3(x, floorY + 0.012f, z),
                            Quaternion.Euler(R(-4f, 4f), yaw, 0f), new Vector3(0.025f, 0.022f, R(0.22f, 0.45f))) });
                    else
                        for (int i = 0, n = 2 + rng.Next(3); i < n; i++)
                            leaves.Add(new CombineInstance { mesh = cube, transform = Matrix4x4.TRS(
                                new Vector3(x + R(-0.2f, 0.2f), floorY + 0.006f, z + R(-0.2f, 0.2f)),
                                Quaternion.Euler(R(-8f, 8f), R(0f, 360f), R(-8f, 8f)), new Vector3(R(0.07f, 0.11f), 0.01f, R(0.05f, 0.08f))) });
                }
                string tag = land.Index[f].ToString("00");
                Combined(root, "DistrictGrassDark_" + tag, grassA.GetRange(a0, grassA.Count - a0), matA);
                Combined(root, "DistrictGrassMid_" + tag, grassB.GetRange(b0, grassB.Count - b0), matB);
                Combined(root, "DistrictGrassLight_" + tag, grassC.GetRange(c0, grassC.Count - c0), matC);
                Combined(root, "DistrictPebbles_" + tag, pebbles.GetRange(p0, pebbles.Count - p0), matPebble);
                Combined(root, "DistrictTwigs_" + tag, twigs.GetRange(t0, twigs.Count - t0), matTwig);
                Combined(root, "DistrictLeaves_" + tag, leaves.GetRange(l0, leaves.Count - l0), matLeaf);
            }
            Debug.Log($"[Atmosphere] district grass {grassA.Count + grassB.Count + grassC.Count} tufts ({bandTufts} in the fence bands), litter {pebbles.Count + twigs.Count + leaves.Count}");
            DormantMarkers(land, map, rect);
        }

        /// <summary>
        /// A few dormant markers in every district (critic pass 17: locked districts read as empty fields with stains):
        /// sunken slabs, leaning headstone stubs and toppled crosses, one combined mesh per district under its instance's
        /// <see cref="Gameplay.Districts.DistrictMap.DormantName"/> child, which DistrictMap shows only while the district
        /// is locked. No colliders, no shadows, never within a plot's whole cell (any plot that can ever open), off its
        /// paths and dressing, biased to the band just inside the fence where the player looks over it.
        /// </summary>
        static void DormantMarkers(DistrictLand land, Texture2D map, Vector4 rect)
        {
            var cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            var mat = DormantMaterial();
            var rng = new System.Random(20261120);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            int total = 0;
            for (int f = 0; f < land.Footprints.Count; f++)
            {
                var inst = land.Instances[f];
                if (inst == null) continue;
                var old = inst.transform.Find(Gameplay.Districts.DistrictMap.DormantName);
                if (old != null) Object.DestroyImmediate(old.gameObject);
                var fp = land.Footprints[f];
                bool graves = inst.def == null || inst.def.kind == DistrictKind.Graves || inst.def.kind == DistrictKind.Row;
                int want = graves ? 6 : 3;
                var spots = new List<Vector2>();
                var parts = new List<CombineInstance>();
                var kinds = new List<bool>(); // per part: wood?
                for (int k = 0; k < 400 && spots.Count < want; k++)
                {
                    // Two in three in the 2-9 m band inside the fence, the rest anywhere 2 m in.
                    float x = R(fp.xMin + 2f, fp.xMax - 2f), z = R(fp.yMin + 2f, fp.yMax - 2f);
                    float edge = land.Inside(f, x, z);
                    if (edge < 2f) continue;
                    if (edge > 9f && rng.NextDouble() < 0.66) continue;
                    if (!DormantSpotFree(land, x, z, 0.9f) || SampleMap(map, rect, x, z).r > 0.2f) continue;
                    bool near = false;
                    foreach (var s in spots) if ((s - new Vector2(x, z)).sqrMagnitude < 16f) { near = true; break; }
                    if (near) continue;
                    spots.Add(new Vector2(x, z));
                    float yaw = R(0f, 360f), floorY = land.Entries[f].FloorAt(new Vector2(x, z));
                    double kind = rng.NextDouble();
                    if (kind < 0.35)
                    {
                        // A sunken slab: half under the turf, tipped so one edge lifts out of the grass.
                        var size = new Vector3(R(0.55f, 0.7f), 0.14f, R(0.95f, 1.15f));
                        parts.Add(new CombineInstance { mesh = cube, transform = Matrix4x4.TRS(new Vector3(x, floorY + 0.02f, z),
                            Quaternion.Euler(R(6f, 10f) * (rng.NextDouble() < 0.5 ? -1f : 1f), yaw, R(-4f, 4f)), size) });
                        kinds.Add(false);
                    }
                    else if (kind < 0.6)
                    {
                        // An old headstone stub leaning well over, half sunk.
                        var size = new Vector3(R(0.42f, 0.52f), R(0.55f, 0.7f), 0.12f);
                        parts.Add(new CombineInstance { mesh = cube, transform = Matrix4x4.TRS(new Vector3(x, floorY + size.y * 0.32f, z),
                            Quaternion.Euler(R(18f, 28f), yaw, R(-6f, 6f)), size) });
                        kinds.Add(false);
                    }
                    else
                    {
                        // A toppled wooden cross lying in the grass, one arm propped a little on the turf.
                        var rot = Quaternion.Euler(R(7f, 11f), yaw, R(2f, 5f));
                        var at = new Vector3(x, floorY + 0.07f, z);
                        parts.Add(new CombineInstance { mesh = cube, transform = Matrix4x4.TRS(at, rot, new Vector3(0.11f, 0.09f, 1.0f)) });
                        kinds.Add(true);
                        parts.Add(new CombineInstance { mesh = cube, transform = Matrix4x4.TRS(at + rot * new Vector3(0f, 0.008f, 0.25f), rot,
                            new Vector3(0.56f, 0.1f, 0.11f)) });
                        kinds.Add(true);
                    }
                }
                if (parts.Count == 0) continue;
                var mesh = new Mesh { name = $"SM_Dormant_{land.Index[f]:00}" };
                mesh.CombineMeshes(parts.ToArray(), true, true);
                // One material: a two-texel strip, stone on the left, weathered wood on the right.
                int per = cube.vertexCount;
                var uv = new Vector2[mesh.vertexCount];
                for (int p = 0; p < parts.Count; p++)
                    for (int v = 0; v < per; v++) uv[p * per + v] = new Vector2(kinds[p] ? 0.75f : 0.25f, 0.5f);
                mesh.uv = uv;
                mesh.RecalculateBounds();
                string path = $"{Dir}/SM_Dormant_{land.Index[f]:00}.asset";
                var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (existing != null) { EditorUtility.CopySerialized(mesh, existing); EditorUtility.SetDirty(existing); Object.DestroyImmediate(mesh); mesh = existing; }
                else AssetDatabase.CreateAsset(mesh, path);
                // World-space mesh: the child sits at the world origin under the district.
                var go = new GameObject(Gameplay.Districts.DistrictMap.DormantName);
                go.transform.SetParent(inst.transform, true);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = mat;
                r.shadowCastingMode = ShadowCastingMode.Off;
                GameObjectUtility.SetStaticEditorFlags(go, 0);
                go.SetActive(!(land.Map != null && land.Map.IsUnlocked(land.Index[f])));
                total += spots.Count;
            }
            Debug.Log($"[Atmosphere] dormant markers: {total} in {land.Footprints.Count} districts");
        }

        /// <summary>True if (x, z) is at least <paramref name="pad"/> m from every plot's whole cell and clear of dressing.</summary>
        static bool DormantSpotFree(DistrictLand land, float x, float z, float pad)
        {
            foreach (var c in land.Cells)
                if (x > c.xMin - pad && x < c.xMax + pad && z > c.yMin - pad && z < c.yMax + pad) return false;
            foreach (var b in land.Blockers)
                if (b.Contains(new Vector3(x, b.center.y, z))) return false;
            return true;
        }

        static Material DormantMaterial()
        {
            string texPath = $"{Dir}/T_Dormant.png";
            var t = new Texture2D(2, 1, TextureFormat.RGBA32, false);
            t.SetPixel(0, 0, H("#7A788A")); // old stone, the rim stones' family
            t.SetPixel(1, 0, H("#5A4636")); // weathered cross wood
            t.Apply();
            File.WriteAllBytes(texPath, t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(texPath);
            if (AssetImporter.GetAtPath(texPath) is TextureImporter ti)
            {
                ti.filterMode = FilterMode.Point;
                ti.mipmapEnabled = false;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.textureCompression = TextureImporterCompression.Uncompressed;
                ti.npotScale = TextureImporterNPOTScale.None;
                ti.SaveAndReimport();
            }
            var m = LoadOrCreateMaterial("M_Toon_Dormant", "GraveyardShift/Toon");
            m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texPath));
            m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_EmissionMap", null);
            m.SetColor("_EmissionColor", Color.black);
            m.SetFloat("_OutlineWidth", 0.004f);
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        static Color SampleMap(Texture2D map, Vector4 rect, float x, float z)
        {
            var w = s_coreToWorld.MultiplyPoint3x4(new Vector3(x, 0f, z));
            x = w.x;
            z = w.z;
            float u = (x - rect.x) / rect.z, v = (z - rect.y) / rect.w;
            if (u < 0 || u > 1 || v < 0 || v > 1) return Color.black;
            return map.GetPixelBilinear(u, v);
        }

        static void Combined(Transform parent, string name, List<CombineInstance> parts, Material mat)
        {
            if (parts.Count == 0) return;
            var mesh = new Mesh { name = "SM_" + name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.CombineMeshes(parts.ToArray(), true, true);
            mesh.RecalculateBounds();
            var path = $"{Dir}/SM_{name}.asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(mesh, path);
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            // Not batching-static: it is already one mesh, and Unity's static batching of these 32-bit-index meshes
            // turned some tufts black in Play mode (late-game test, 2026-11-19).
            GameObjectUtility.SetStaticEditorFlags(go, 0);
        }

        /// <summary>A tuft: five tapering blades leaning out from the centre, normals pointing up so it lights like the ground.</summary>
        static Mesh TuftMesh()
        {
            var path = $"{Dir}/SM_GrassTuft.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null) return existing;
            var verts = new List<Vector3>();
            var tris = new List<int>();
            var rng = new System.Random(7);
            for (int b = 0; b < 5; b++)
            {
                float a = b * 72f + (float)rng.NextDouble() * 30f;
                var dir = Quaternion.Euler(0f, a, 0f) * Vector3.forward;
                var side = Vector3.Cross(Vector3.up, dir);
                float h = 0.16f + (float)rng.NextDouble() * 0.14f, w = 0.035f;
                var basePos = dir * 0.04f;
                int i0 = verts.Count;
                verts.Add(basePos - side * w);
                verts.Add(basePos + side * w);
                verts.Add(basePos + dir * (0.07f + (float)rng.NextDouble() * 0.06f) + Vector3.up * h);
                tris.AddRange(new[] { i0, i0 + 2, i0 + 1, i0, i0 + 1, i0 + 2 }); // both sides
            }
            var mesh = new Mesh { name = "SM_GrassTuft" };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            var normals = new Vector3[verts.Count];
            for (int i = 0; i < normals.Length; i++) normals[i] = Vector3.up;
            mesh.normals = normals;
            mesh.uv = new Vector2[verts.Count];
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        static Material GrassMaterial(string name, string hex)
        {
            var m = LoadOrCreateMaterial(name, "GraveyardShift/Toon");
            ColorUtility.TryParseHtmlString(hex, out var c);
            m.SetTexture("_BaseMap", Texture2D.whiteTexture);
            m.SetColor("_BaseColor", c);
            m.SetFloat("_OutlineWidth", 0f);
            m.SetFloat("_RimStrength", 0.05f);
            // Blades turned away from the light went black near the camera (critic, 2026-11-18): grass is thin and
            // lets light through, so its floor is much higher than solid props'.
            m.SetFloat("_ShadowFloor", 1.35f);
            m.SetColor("_ShadowTint", GroundShadowTint);
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        // ───────────────────────────── fake light ─────────────────────────────

        /// <summary>A warm pool on the ground under every avenue lantern and a green one in front of the portal.</summary>
        static void LightPools(Transform yard, Transform portal)
        {
            var warm = LoadOrCreateMaterial("M_GlowPool_Warm", "GraveyardShift/GlowDecal");
            warm.SetColor("_Color", new Color(1f, 0.69f, 0.38f, 0.42f));
            warm.SetFloat("_Falloff", 3.2f);
            warm.SetFloat("_Wobble", 0.08f);
            var green = LoadOrCreateMaterial("M_GlowPool_Portal", "GraveyardShift/GlowDecal");
            green.SetColor("_Color", new Color(0.36f, 1f, 0.42f, 0.34f));
            green.SetFloat("_Falloff", 1.6f);
            green.SetFloat("_Wobble", 0.05f);
            EditorUtility.SetDirty(warm);
            EditorUtility.SetDirty(green);

            var root = new GameObject("LightPools").transform;
            root.SetParent(yard, false);
            foreach (var t in yard.GetComponentsInChildren<Transform>())
            {
                if (t.name != "LanternPost") continue;
                // The lantern hangs about 0.55 m in from the post, toward the avenue.
                var at = t.position + new Vector3(-Mathf.Sign(t.position.x) * 0.55f, 0.02f, 0f);
                Pool(root, "LanternPool", at, 8f, warm);
            }
            Pool(root, "PortalPool", portal.position + new Vector3(0f, PortalSetup.DaisHeight + 0.02f, 1.2f), 12f, green);
        }

        static void Pool(Transform parent, string name, Vector3 at, float size, Material mat)
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            q.name = name;
            Object.DestroyImmediate(q.GetComponent<Collider>());
            q.transform.SetParent(parent, true);
            q.transform.SetPositionAndRotation(at, Quaternion.Euler(90f, 0f, 0f));
            q.transform.localScale = Vector3.one * size;
            var r = q.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        // ───────────────────────────── mist ─────────────────────────────

        /// <summary>Slow sheets of ground mist: flat soft billboards a little above the ground, faded where they meet things.</summary>
        static void Mist(Transform yard, float yardW, float yardL)
        {
            var tex = MistTexture();
            var mat = LoadOrCreateMaterial("M_GroundMist", "Universal Render Pipeline/Particles/Unlit");
            mat.SetTexture("_BaseMap", tex);
            mat.SetColor("_BaseColor", new Color(0.55f, 0.58f, 0.72f, 1f));
            mat.SetFloat("_Surface", 1f);   // transparent
            mat.SetFloat("_Blend", 0f);     // alpha
            mat.SetFloat("_SoftParticlesEnabled", 1f);
            mat.SetVector("_SoftParticleFadeParams", new Vector4(0f, 1.2f, 0f, 0f));
            mat.EnableKeyword("_SOFTPARTICLES_ON");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(mat);

            var go = new GameObject("GroundMist");
            go.transform.SetParent(yard, false);
            go.transform.localPosition = new Vector3(0f, 0.35f, 0f);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.prewarm = true;
            main.duration = 30f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(22f, 32f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(5f, 9f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new Color(1f, 1f, 1f, 0.16f);
            main.maxParticles = 70;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = ps.emission;
            emission.rateOverTime = 2.4f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(yardW + 6f, 0.3f, yardL + 6f);
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(0.05f, 0.18f);
            vel.y = new ParticleSystem.MinMaxCurve(0f, 0f);
            vel.z = new ParticleSystem.MinMaxCurve(-0.06f, 0.06f);
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;
            var rot = ps.rotationOverLifetime;
            rot.enabled = true;
            rot.z = new ParticleSystem.MinMaxCurve(-0.03f, 0.03f);
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        static Texture2D MistTexture()
        {
            var path = $"{Dir}/T_MistPuff.png";
            if (!File.Exists(path))
            {
                const int n = 128;
                var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
                for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = x / (float)(n - 1) * 2f - 1f, v = y / (float)(n - 1) * 2f - 1f;
                    float r = Mathf.Sqrt(u * u + v * v);
                    float noise = Mathf.PerlinNoise(x * 0.06f, y * 0.06f) * 0.6f + Mathf.PerlinNoise(x * 0.15f + 9f, y * 0.15f) * 0.4f;
                    float a = Mathf.Clamp01(1f - r) * Mathf.Clamp01(0.35f + noise);
                    a = a * a;
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(path);
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // ───────────────────────────── helpers ─────────────────────────────

        internal static Material LoadOrCreateMaterial(string name, string shader)
        {
            var path = $"{Dir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            var sh = Shader.Find(shader);
            if (sh == null) throw new System.InvalidOperationException($"[Atmosphere] shader {shader} not found");
            if (m == null)
            {
                m = new Material(sh);
                AssetDatabase.CreateAsset(m, path);
            }
            else if (m.shader != sh) m.shader = sh;
            return m;
        }
    }
}
