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
        public const float FogStart = 9f, FogEnd = 62f;
        // Ahead and to the left of the stair-top view (north is +z), about 25 degrees up, off the portal's axis.
        static readonly Vector3 MoonDir = new Vector3(-0.42f, 0.42f, 0.8f).normalized;

        public static void Apply(Transform yard, GraveyardGenerator generator, GameConfig config, Camera cam,
            Transform portal, Vector3 stairTop, float yardW, float yardL)
        {
            Directory.CreateDirectory(Dir);
            Sky(cam);
            Post(cam);
            var plots = generator.YardPlotPositions(config);
            var land = DistrictLand.Collect(generator.GetComponent<Gameplay.Districts.DistrictMap>());
            var groundMap = PaintGroundMap(yard, plots, portal.position, stairTop, yardW, yardL, land, out var mapRect);
            GroundMaterials(groundMap, mapRect);
            Architecture(yard, yardW, yardL);
            DaisKerb(portal);
            StairParapets(yard);
            Dress(yard, plots, portal.position, yardW, yardL);
            // Grass last: it keeps clear of everything placed before it.
            Grass(yard, plots, groundMap, mapRect, portal.position, stairTop, yardW, yardL);
            Scatter(yard, plots, groundMap, mapRect, portal.position, yardW, yardL);
            DistrictGrass(yard, land, groundMap, mapRect);
            FenceMaterial(generator.GetComponent<Gameplay.Districts.DistrictMap>());
            LightPools(yard, portal);
            Mist(yard, yardW, yardL);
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
                foreach (var r in walls.GetComponentsInChildren<MeshRenderer>())
                    r.sharedMaterial = r.name switch
                    {
                        "WallPlinth" => plinth,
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
            LanternPosts(yard);
            if (walls != null) { WallBanners(walls, yardW, yardL); WallStains(walls, yardW, yardL); WallCourses(walls, yardW, yardL); }

            // Warm light up the crypt stairwell (the workshop below is lit): an additive ellipse over the opening.
            var warm = LoadOrCreateMaterial("M_GlowPool_Warm", "GraveyardShift/GlowDecal");
            float hl = yardL * 0.5f;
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
            var slate = PaletteVariant("Crypt", (1, H("#4A485E"), null), (15, H("#3E3C50"), null)); // 15: rust roof tiles
            // A cool rim so the crypt's edges separate from the night sky behind spawn (critic, 2026-11-18).
            slate.SetColor("_RimColor", H("#8FA6FF"));
            slate.SetFloat("_RimStrength", 0.38f);
            slate.SetFloat("_RimPower", 2.4f);
            // Pass 12 (critic: a flat lavender block lighter than everything round it): a shade darker overall.
            slate.SetColor("_BaseColor", new Color(0.8f, 0.79f, 0.86f));
            EditorUtility.SetDirty(slate);
            foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (mf.sharedMesh != null && mf.sharedMesh.name.Contains("Crypt") && mf.TryGetComponent(out MeshRenderer r))
                    r.sharedMaterial = slate;
            // The districts' mausoleums are the same crypt inside the district prefabs, which DistrictMap
            // instantiates at runtime: give the prefab assets the slate roof too (critic: orange roofs on the map).
            foreach (var guid in AssetDatabase.FindAssets("PF_District_ t:Prefab", new[] { "Assets/_Game/Art/Prefabs/Districts" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var root = PrefabUtility.LoadPrefabContents(path);
                bool changed = false;
                foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
                    if (mf.sharedMesh != null && mf.sharedMesh.name.Contains("Crypt") && mf.TryGetComponent(out MeshRenderer pr) && pr.sharedMaterial != slate)
                    {
                        pr.sharedMaterial = slate;
                        changed = true;
                    }
                if (changed) PrefabUtility.SaveAsPrefabAsset(root, path);
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>
        /// The crypt behind spawn was navy on navy (critic, 2026-11-18): warm light in its doorway, a lantern on an
        /// iron arm either side of the door, and their wash on the facade. No realtime lights.
        /// </summary>
        static void CryptLights(Transform yard, float yardL)
        {
            float front = CryptWorkshop.CryptFrontZ(yardL * 0.5f);
            var root = new GameObject("CryptLights").transform;
            root.SetParent(yard, false);
            var warm = LoadOrCreateMaterial("M_GlowWash_CryptDoor", "GraveyardShift/GlowDecal");
            warm.SetColor("_Color", new Color(1f, 0.62f, 0.28f, 0.75f));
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
            var plotHalf = GraveyardGenerator.GraveHalf;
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
        static Material DarkCopy(Material source, string name, Color tint)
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
            foreach (float x in new[] { -12.5f, -7.6f, 7.6f, 12.5f })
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
            var plotHalf = GraveyardGenerator.GraveHalf;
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
            float cryptFront = CryptWorkshop.CryptFrontZ(hl), stairTop = CryptWorkshop.StairTopZ(hl);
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
            RenderSettings.ambientSkyColor = new Color(0.2f, 0.19f, 0.36f);
            RenderSettings.ambientEquatorColor = new Color(0.13f, 0.125f, 0.22f);
            RenderSettings.ambientGroundColor = new Color(0.06f, 0.055f, 0.1f);
            cam.clearFlags = CameraClearFlags.Skybox;
            // Nothing past the fog's end shows but fog colour over the sky's own painted hills (late-game test,
            // 2026-11-19: the 120 m clip drew the whole map, up to 7k draw calls): stop just past it.
            cam.farClipPlane = FogEnd + 6f;
            // The moonlight carries the scene: a touch stronger than the greybox had it, still cool.
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.type == LightType.Directional)
                {
                    l.color = new Color(0.82f, 0.86f, 1f);
                    l.intensity = 1.0f;
                }
        }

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
            split.shadows.Override(new Color(0.34f, 0.32f, 0.44f));
            split.highlights.Override(new Color(0.6f, 0.53f, 0.44f));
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
        static Texture2D PaintGroundMap(Transform yard, List<Vector3> plots, Vector3 portal, Vector3 stairTop,
            float yardW, float yardL, DistrictLand land, out Vector4 rect)
        {
            const int size = 1024;
            // The whole map plus the outer ground's margin (GreyboxSetup.BuildGround), yard at the origin.
            const float margin = 40f;
            float halfX = Core.Map.DistrictGrid.CellWidth * (Core.Map.DistrictGrid.MaxRing + 0.5f) + margin;
            float z1 = Core.Map.DistrictGrid.CellDepth * (Core.Map.DistrictGrid.MaxRing + 1) + margin, z0 = -z1;
            rect = new Vector4(-halfX, z0, halfX * 2f, z1 - z0);
            var px = new Color32[size * size];
            float mPerPx = rect.z / size, mPerPxZ = rect.w / size;
            var plotHalf = GraveyardGenerator.GraveHalf;
            var posts = new List<Vector3>();
            foreach (var t in yard.GetComponentsInChildren<Transform>())
                if (t.name == "LanternPost") posts.Add(t.position);

            for (int j = 0; j < size; j++)
            for (int i = 0; i < size; i++)
            {
                float x = rect.x + (i + 0.5f) * mPerPx, z = rect.y + (j + 0.5f) * mPerPxZ;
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
                px[j * size + i] = new Color32((byte)(r * 255), (byte)(g * 255), (byte)(inYard ? 0 : 255), 255);
            }

            // The districts get the yard's treatment (critic pass 11: bare slabs and flat path ribbons over the fence):
            // no outer darkening, the aisles' patchy wear, turned earth round every plot, and their dirt paths painted
            // in (the strips themselves are hidden), so the shader's wobbly edges and the grass fringe follow them.
            var mr = rect;
            void Fill(Rect w, System.Func<Color32, Color32> f)
            {
                var rect = mr;
                int i0 = Mathf.Max(0, Mathf.FloorToInt((w.xMin - rect.x) / mPerPx)), i1 = Mathf.Min(size - 1, Mathf.CeilToInt((w.xMax - rect.x) / mPerPx));
                int j0 = Mathf.Max(0, Mathf.FloorToInt((w.yMin - rect.y) / mPerPxZ)), j1 = Mathf.Min(size - 1, Mathf.CeilToInt((w.yMax - rect.y) / mPerPxZ));
                for (int j = j0; j <= j1; j++)
                for (int i = i0; i <= i1; i++)
                    px[j * size + i] = f(px[j * size + i]);
            }
            if (land != null)
            {
                foreach (var f in land.Footprints) Fill(f, c => new Color32(c.r, (byte)Mathf.Max(c.g, 92), 0, 255));
                foreach (var p in land.Paths) Fill(p, c => new Color32(255, c.g, c.b, 255));
                foreach (var p in land.Plots)
                {
                    var skirt = new Rect(p.x - 0.35f, p.y - 0.35f, p.width + 0.7f, p.height + 0.7f);
                    Fill(skirt, c => new Color32(0, 255, c.b, 255));
                }
            }
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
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
                    b[y * w + x] = new Color32((byte)(sr / n), (byte)(sg / n), (byte)(sb / n), 255);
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
                EditorUtility.SetDirty(m);
            }
            // The yard and the land around it: the critic's three grasses, dirt and a lighter packed path.
            Set("Assets/_Game/Art/Materials/M_Toon_Ground.mat", H("#2F5A3E"), H("#386846"), H("#46704A"), H("#5A4D40"), H("#4A4036"), H("#57524C"), 0.9f, 0.7f); // pass 12: dirt lifted (read as oil stains)
            const string d = "Assets/_Game/Art/Materials/Districts/";
            // District paths read as rust stripes under the night's purple light (critic, 2026-11-18): greyer.
            // Terracotta urns read garish red, outside the palette (critic pass 11): a dull clay.
            foreach (var (name, col) in new[] { ("M_District_Path_Dirt", new Color(0.35f, 0.31f, 0.28f)), ("M_District_Path_Mud", new Color(0.27f, 0.23f, 0.21f)),
                         ("M_District_Terracotta", H("#7A4A3A")) })
            {
                var pm = AssetDatabase.LoadAssetAtPath<Material>(d + name + ".mat");
                if (pm == null) continue;
                pm.SetColor("_BaseColor", col);
                EditorUtility.SetDirty(pm);
            }
            // Forest floor: darker, mossier, more leaf litter.
            Set(d + "M_District_Ground_Forest.mat", H("#243F2C"), H("#2F4E30"), H("#4A4A2C"), H("#4A3E32"), H("#382F27"), H("#5A4E40"), 0.68f);
            // Mines: stony grey-brown ground with only a little grass.
            Set(d + "M_District_Ground_Mine.mat", H("#353A3A"), H("#3E4340"), H("#3A4A3A"), H("#52463A"), H("#40372D"), H("#665E54"), 0.6f);
            // Mud fields: wet browns with tufts of sour grass.
            Set(d + "M_District_Ground_Mud.mat", H("#3A4A2E"), H("#45533A"), H("#4F4A30"), H("#4A3E33"), H("#3A3029"), H("#5A5046"), 0.6f);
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
            var plotHalf = GraveyardGenerator.GraveHalf;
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
        /// What the ground pass needs to know about the districts, in world XZ: each footprint, its dirt and mud path
        /// strips (hidden here; the ground map paints them instead), its plots (graves lie along X) and the
        /// colliders of its dressing.
        /// </summary>
        sealed class DistrictLand
        {
            public readonly List<Rect> Footprints = new(), Paths = new(), Plots = new();
            public readonly List<Bounds> Blockers = new();
            public readonly List<float> Density = new(); // per footprint

            public static DistrictLand Collect(Gameplay.Districts.DistrictMap map)
            {
                var land = new DistrictLand();
                if (map == null) return land;
                var grave = GraveyardGenerator.GraveHalf;
                foreach (var p in map.Placements)
                {
                    if (p?.instance == null) continue;
                    var t = p.instance.transform;
                    Rect? fp = null;
                    foreach (var c in Gameplay.Districts.DistrictMap.CellsOf(p))
                    {
                        var (x0, z0, x1, z1) = Core.Map.DistrictGrid.Bounds(c);
                        var r = Rect.MinMaxRect(x0, z0, x1, z1);
                        fp = fp == null ? r : Rect.MinMaxRect(Mathf.Min(fp.Value.xMin, r.xMin), Mathf.Min(fp.Value.yMin, r.yMin),
                            Mathf.Max(fp.Value.xMax, r.xMax), Mathf.Max(fp.Value.yMax, r.yMax));
                    }
                    if (fp == null) continue;
                    // The map's frame is the yard's; put the footprint in world space.
                    var a = map.transform.TransformPoint(new Vector3(fp.Value.xMin, 0f, fp.Value.yMin));
                    var b = map.transform.TransformPoint(new Vector3(fp.Value.xMax, 0f, fp.Value.yMax));
                    land.Footprints.Add(Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.z, b.z), Mathf.Max(a.x, b.x), Mathf.Max(a.z, b.z)));
                    var kind = p.def != null ? p.def.kind : DistrictKind.Graves;
                    land.Density.Add(kind == DistrictKind.Mine ? 0.3f : kind == DistrictKind.Forest ? 1.15f : 1f);

                    foreach (var r in p.instance.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        var m = r.sharedMaterial;
                        if (r.name == "Path" && m != null && (m.name.Contains("Path_Dirt") || m.name.Contains("Path_Mud")))
                        {
                            var bb = r.bounds;
                            land.Paths.Add(Rect.MinMaxRect(bb.min.x, bb.min.z, bb.max.x, bb.max.z));
                            r.enabled = false;
                        }
                    }
                    foreach (var plot in Gameplay.Districts.DistrictPlots.Of(p.instance.graveAreas))
                    {
                        var w = t.TransformPoint(plot.Position);
                        // Turned 90 degrees: the grave's length runs along X.
                        land.Plots.Add(new Rect(w.x - grave.y, w.z - grave.x, grave.y * 2f, grave.x * 2f));
                    }
                    foreach (var c in p.instance.GetComponentsInChildren<Collider>(true))
                    {
                        if (c.name is "Slab" or "Path" or "Plaza" or "Puddle") continue;
                        var bb = c.bounds;
                        if (bb.size.x > 20f && bb.size.z > 20f) continue;
                        bb.Expand(new Vector3(0.5f, 0f, 0.5f));
                        land.Blockers.Add(bb);
                    }
                }
                return land;
            }
        }

        /// <summary>
        /// Grass tufts and a little litter over every district, like the yard's (critic pass 11): clumped by noise,
        /// off paths, plots, dressing and the fence line; sparse in the mines, thicker in the forests. Three grass and
        /// three litter meshes for the whole map, no colliders or shadows.
        /// </summary>
        static void DistrictGrass(Transform yard, DistrictLand land, Texture2D map, Vector4 rect)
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
            for (int f = 0; f < land.Footprints.Count; f++)
            {
                var fp = land.Footprints[f];
                float density = land.Density[f];
                // Keep 1 m off the fence line.
                float x0 = fp.xMin + 1f, x1 = fp.xMax - 1f, z0 = fp.yMin + 1f, z1 = fp.yMax - 1f;
                int target = Mathf.RoundToInt(fp.width * fp.height * 0.85f * density);
                int placed = 0;
                for (int k = 0; k < target * 8 && placed < target; k++)
                {
                    float x = R(x0, x1), z = R(z0, z1);
                    float keep = Mathf.PerlinNoise(x * 0.23f + 37f, z * 0.23f + 19f);
                    var mm = SampleMap(map, rect, x, z);
                    if (mm.r > 0.1f && mm.r <= 0.25f) keep += 0.35f; // a fringe along the paths
                    if (keep < 0.47f || mm.r > 0.25f || !Free(x, z, 0.5f)) continue;
                    float s = R(0.7f, 1.4f);
                    var trs = Matrix4x4.TRS(new Vector3(x, 0f, z), Quaternion.Euler(0f, R(0f, 360f), 0f), new Vector3(s, s * R(0.8f, 1.3f), s));
                    double pick = rng.NextDouble();
                    (pick < 0.45 ? grassA : pick < 0.8 ? grassB : grassC).Add(new CombineInstance { mesh = tuft, transform = trs });
                    placed++;
                }
                // Litter: about one per 12 square metres.
                int litter = Mathf.RoundToInt(fp.width * fp.height / 12f);
                for (int k = 0; k < litter; k++)
                {
                    float x = R(x0, x1), z = R(z0, z1);
                    if (SampleMap(map, rect, x, z).r > 0.25f || !Free(x, z, 0.1f)) continue;
                    double kind = rng.NextDouble();
                    float yaw = R(0f, 360f);
                    if (kind < 0.4)
                    {
                        var s = new Vector3(R(0.07f, 0.16f), R(0.04f, 0.09f), R(0.06f, 0.14f));
                        pebbles.Add(new CombineInstance { mesh = cube, transform = Matrix4x4.TRS(new Vector3(x, s.y * 0.3f, z),
                            Quaternion.Euler(R(-12f, 12f), yaw, R(-12f, 12f)), s) });
                    }
                    else if (kind < 0.65)
                        twigs.Add(new CombineInstance { mesh = cube, transform = Matrix4x4.TRS(new Vector3(x, 0.012f, z),
                            Quaternion.Euler(R(-4f, 4f), yaw, 0f), new Vector3(0.025f, 0.022f, R(0.22f, 0.45f))) });
                    else
                        for (int i = 0, n = 2 + rng.Next(3); i < n; i++)
                            leaves.Add(new CombineInstance { mesh = cube, transform = Matrix4x4.TRS(
                                new Vector3(x + R(-0.2f, 0.2f), 0.006f, z + R(-0.2f, 0.2f)),
                                Quaternion.Euler(R(-8f, 8f), R(0f, 360f), R(-8f, 8f)), new Vector3(R(0.07f, 0.11f), 0.01f, R(0.05f, 0.08f))) });
                }
            }
            var root = new GameObject("DistrictGrass").transform;
            root.SetParent(yard, false);
            Combined(root, "DistrictGrassDark", grassA, GrassMaterial("M_Grass_Dark", "#4A7350"));
            Combined(root, "DistrictGrassMid", grassB, GrassMaterial("M_Grass_Mid", "#578058"));
            Combined(root, "DistrictGrassLight", grassC, GrassMaterial("M_Grass_Light", "#6E8A58"));
            Combined(root, "DistrictPebbles", pebbles, ScatterMaterial("M_Scatter_Pebble", "#5E5C6E"));
            Combined(root, "DistrictTwigs", twigs, ScatterMaterial("M_Scatter_Twig", "#4B3A2C"));
            Combined(root, "DistrictLeaves", leaves, ScatterMaterial("M_Scatter_Leaf", "#7A4426"));
            Debug.Log($"[Atmosphere] district grass {grassA.Count + grassB.Count + grassC.Count} tufts, litter {pebbles.Count + twigs.Count + leaves.Count}");
        }

        static Color SampleMap(Texture2D map, Vector4 rect, float x, float z)
        {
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

        static Material LoadOrCreateMaterial(string name, string shader)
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
