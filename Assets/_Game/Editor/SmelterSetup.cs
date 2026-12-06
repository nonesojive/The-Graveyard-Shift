using System.Collections.Generic;
using System.IO;
using GraveyardShift.Core.Rng;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Smelting;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace GraveyardShift.EditorTools
{
    /// <summary>
    /// The smelter in the yard (2026-11-19), built by the scene builder under the yard's Decor root:
    ///   SmelterPad   the build site north-east of the portal, toward the mine districts, with the <see cref="Smelter"/>
    ///                and a box collider over the furnace and the hearth, so the plot grid skips its cells from night 1,
    ///                built or not (grave spots never move when it is bought). What you see is PadSlab: the owner's
    ///                portal base, smaller, its rune tiles recoloured orange-red (M_SmelterPad, T_SmelterPad made here).
    ///   Furnace      hidden until Build the Smelter: Visual holds the owner's PF_Smelter (2026-11-19, Task 3b) and the
    ///                mouth's hot plate. Its own collider lies inside the pad's.
    ///   anchors      on the pad beside the furnace (so the summon's scaling never moves them): Hearth, Mouth,
    ///                Output, ChimneyTop, fitted to the model.
    /// Local space: the pad faces south (its +z, the mouth side, is the yard's -z), so you walk up to the mouth from
    /// the yard. While it smelts a glowing plate shows inside the mouth and the chimney smokes. No lights.
    /// </summary>
    public static class SmelterSetup
    {
        const string MaterialDir = "Assets/_Game/Art/Materials/Smelter";
        const string IngotPath = "Assets/_Game/Data/Loot/Loot_IronIngot.asset";
        const string DefPath = "Assets/_Game/Data/Stations/Station_Smelter.asset";

        /// <summary>
        /// Yard-local spot of the pad's centre: east of the portal, outside its 5 m clear radius, by the north wall.
        /// Critic pass 16 (furnace 0.8 -> 1.1): the pad grew west (toward the portal, x 4.98..7.9) and south (z
        /// 12.6..16.9) so the bigger furnace and its hearth fit; its east and north edges stayed where they were. The
        /// grown box (+ decorClearance, 0.9 m) still misses every yard plot: 0.05 m from the grave at (9.9, 14) on
        /// the east and from the one at (6.6, 10) on the south, so the plot list is unchanged.
        /// </summary>
        public static readonly Vector3 PadPosition = new(6.44f, 0f, 14.75f);
        public static readonly Vector3 PadSize = new(2.92f, 0.16f, 4.3f);
        const float PadTop = 0.12f;
        // Where the hearth sits (its ring overlaps the porch by 0.35 m at this radius; unchanged since critic pass 16).
        const float HearthRadius = 1.1f;
        // What counts as on the hearth (Station.intakeRadius): wider than the ring it was laid out with, so loot set
        // down near it is taken in (owner's playtest, 2026-11-27: "keeping missing"; it was 1.1). Its lawn-side edge
        // stays 0.6 m clear of the grave south of the pad's pit, and the whole circle outside Portal Pull's widest reach.
        public const float CaptureRadius = 1.4f;
        // How far an ingot lands from the output point (it sits 0.49 m off the furnace, the grave east of it close by).
        const float IngotSpread = 0.18f;

        // The owner's furnace (AssetForge's PF_Smelter, replaced wholesale on every import: instantiated, never edited).
        // 2.62 x 2.62 m, 2.2 m to the chimney cap, origin at the base centre, mouth facing +z; the ingot chute on -x,
        // the bellows on +x. Scaled to ~2.4 m to the cap (critic pass 16: it has to outrank a grave beside the portal).
        const string FurnaceModel = "Assets/_Game/Art/Prefabs/PF_Smelter.prefab";
        public const float ModelScale = 1.1f;
        const float ModelFootprint = 2.62f; // its width and depth at scale 1
        static float Footprint => ModelFootprint * ModelScale;
        // Pad-local z of the furnace's centre: its back 5 mm inside the pad's back edge, the hearth in front.
        static float FurnaceBack => -PadSize.z * 0.5f + Footprint * 0.5f + 0.005f;
        // Furnace-local z of the hearth's centre: the ring overlaps the porch's front edge by 0.35 m (as at 0.8).
        static float HearthAhead => Footprint * 0.5f + HearthRadius - 0.35f;
        const float HearthRuneSize = 1.35f;  // the rune quad's side (was 1.87, HearthRadius x 1.7): ~72%
        const float HearthGlowSize = 2.2f;   // the hot glow pool's side
        const float OutputGap = 0.49f;       // the output point's distance out from the furnace's chute side
        // Points on the model, model-local at scale 1 (measured from its mesh): the arched opening's centre, the back
        // of the fire box behind the painted embers, and the chimney cap.
        static readonly Vector3 ModelMouth = new(0f, 0.52f, 0.72f);
        static readonly Vector3 ModelFireBack = new(0f, 0.5f, 0.44f);
        static readonly Vector3 ModelFireSize = new(0.58f, 0.48f, 0.04f);
        static readonly Vector3 ModelChimneyCap = new(-0.72f, 2.1f, -0.28f);

        // The pad's slab: the portal's base (AssetForge's PF_PortalBase), smaller, its rune tiles turned orange-red.
        const string PadModel = "Assets/_Game/Art/Prefabs/PF_PortalBase.prefab";
        const string PadTexturePath = "Assets/_Game/Art/Textures/Smelter/T_SmelterPad.png";
        const string PadMaterialPath = MaterialDir + "/M_SmelterPad.mat";
        const float SlabHeight = 0.2f;      // its top at PadTop, the rest sunk into the ground
        const float RuneHue = 15f / 360f;   // orange-red, like the hearth rune
        static readonly Color PadTint = new(0.5f, 0.52f, 0.68f); // darkened like M_PortalBase_Dark

        const int Glow = 6; // palette swatch (8 x 4, left to right, bottom row first): the lantern glow

        public static Smelter Build(Transform yard, Transform decor, Transform portal)
        {
            var pad = new GameObject("SmelterPad");
            pad.transform.SetParent(decor, false);
            pad.transform.localPosition = PadPosition;
            pad.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            var col = pad.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, PadTop - PadSize.y * 0.5f, 0f);
            col.size = PadSize;
            BuildPadSlab(pad.transform);

            var furnace = new GameObject("Furnace");
            furnace.transform.SetParent(pad.transform, false);
            furnace.transform.localPosition = new Vector3(0f, PadTop, FurnaceBack);
            // Inside the pad's footprint, so built or not the plots match. As wide and deep as the model (2.62 m x 1.1
            // = 2.88 m, its porch included, so the player stops at the porch; the pad is 2.92 wide), its back a few mm
            // short of the pad's back edge.
            var body = furnace.AddComponent<BoxCollider>();
            float bodyHeight = 1.75f * ModelScale; // the dome; the chimney above it is left open
            body.center = new Vector3(0f, bodyHeight * 0.5f, 0f);
            body.size = new Vector3(Footprint, bodyHeight, Footprint - 0.01f);

            var visual = new GameObject("Visual").transform;
            visual.SetParent(furnace.transform, false);
            var mouthGlow = BuildFurnaceVisual(visual);

            // The anchors hang off the pad, not the furnace: the summon scales the furnace up from nothing, and they
            // must stay put (and exist while it is hidden). Given in furnace-local terms.
            var f = new Vector3(0f, PadTop, FurnaceBack);
            var hearth = Anchor(pad.transform, "Hearth", f + new Vector3(0f, 0f, HearthAhead));
            var mouth = Anchor(pad.transform, "Mouth", f + ModelMouth * ModelScale);
            // On the ground past the chute (the far side from the portal), 0.49 m out from the furnace's side and level
            // with its centre (fix round 1: was 0.6 m out and 0.15 m south, and a 0.48 m bar at the edge of the 0.28 m
            // spread reached ~9.0, over the rim of the grave east of it at x 8.85). With Station.MaxOutputSpread 0.18 and
            // the bar's 0.26 m half-diagonal (it spins while resting) an ingot stays within x ~7.93..8.81: off the
            // furnace (7.88), the grave and the hearth (SmelterSceneTests.IngotsLandOffTheGraves).
            var output = Anchor(pad.transform, "Output", f + new Vector3(-(Footprint * 0.5f + OutputGap), -PadTop, 0f));
            var chimneyTop = Anchor(pad.transform, "ChimneyTop", f + ModelChimneyCap * ModelScale);

            // The hearth's warm rune, where you set ore and wood down (it comes with the furnace): rings round a
            // flame in a crucible (NecroVfx.HearthRune), about 75% of the ring it was, so it reads as the furnace's
            // hearth rather than a second deposit circle. HearthRadius (what counts as on the hearth) is unchanged.
            var rune = GameObject.CreatePrimitive(PrimitiveType.Quad);
            rune.name = "HearthRune";
            Object.DestroyImmediate(rune.GetComponent<Collider>());
            rune.transform.SetParent(furnace.transform, false);
            rune.transform.localPosition = new Vector3(0f, 0.035f, HearthAhead);
            // Flat on the pad, the flame's tip toward the furnace (upright to someone walking up to the mouth); it no
            // longer spins, so the flame stays upright.
            rune.transform.localRotation = Quaternion.Euler(90f, 180f, 0f);
            rune.transform.localScale = new Vector3(HearthRuneSize, HearthRuneSize, 1f);
            var rr = rune.GetComponent<MeshRenderer>();
            rr.sharedMaterial = NecroVfx.HearthRune();
            rr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            rr.receiveShadows = false;

            // The fire's light on its hearth: an additive orange pool on the pad in front of the mouth, shown only
            // while the mouth is hot (Smelter.hotGlow, the same switch). No realtime light.
            var pool = GameObject.CreatePrimitive(PrimitiveType.Quad);
            pool.name = "HearthGlow";
            Object.DestroyImmediate(pool.GetComponent<Collider>());
            pool.transform.SetParent(furnace.transform, false);
            // Its centre just past the porch, its front edge at the pad's front edge (it lies on the pad's top, so it
            // must not hang out over the lower lawn).
            float poolAhead = Footprint * 0.5f + 0.3f;
            pool.transform.localPosition = new Vector3(0f, 0.045f, poolAhead);
            pool.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            pool.transform.localScale = new Vector3(HearthGlowSize, HearthGlowSize, 1f);
            var pr = pool.GetComponent<MeshRenderer>();
            pr.sharedMaterial = HearthGlowMaterial();
            pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            pr.receiveShadows = false;
            pr.enabled = false; // until it smelts

            var vfx = NecroVfx.Smelter(furnace.transform, chimneyTop.position, mouth.position);

            var smelter = pad.AddComponent<Smelter>();
            var so = new SerializedObject(smelter);
            so.FindProperty("def").objectReferenceValue = AssetDatabase.LoadAssetAtPath<StationDef>(DefPath);
            so.FindProperty("body").objectReferenceValue = furnace;
            so.FindProperty("intake").objectReferenceValue = hearth;
            so.FindProperty("mouth").objectReferenceValue = mouth;
            so.FindProperty("output").objectReferenceValue = output;
            so.FindProperty("intakeRadius").floatValue = CaptureRadius;
            so.FindProperty("outputSpread").floatValue = IngotSpread;
            so.FindProperty("intakeSound").intValue = (int)Core.Audio.SoundId.OreIn;
            so.FindProperty("outputSound").intValue = (int)Core.Audio.SoundId.IngotHiss;
            var glow = so.FindProperty("mouthGlow");
            glow.arraySize = mouthGlow.Count;
            for (int i = 0; i < mouthGlow.Count; i++) glow.GetArrayElementAtIndex(i).objectReferenceValue = mouthGlow[i];
            so.FindProperty("coldMaterial").objectReferenceValue = null; // idle: hidden, the model's painted mouth shows
            so.FindProperty("hotMaterial").objectReferenceValue = HotMouth();
            var hotGlow = so.FindProperty("hotGlow");
            hotGlow.arraySize = 1;
            hotGlow.GetArrayElementAtIndex(0).objectReferenceValue = pr;
            so.FindProperty("smoke").objectReferenceValue = vfx.Smoke;
            so.FindProperty("burst").objectReferenceValue = vfx.Embers;
            so.FindProperty("summonMaterial").objectReferenceValue = GreyboxSetup.SummonMaterial();
            so.ApplyModifiedPropertiesWithoutUndo();
            if (so.FindProperty("def").objectReferenceValue == null)
                Debug.LogWarning("[SmelterSetup] Station_Smelter is missing: run Create Default Content.");

            furnace.SetActive(false); // until Build the Smelter (Smelter summons it)
            return smelter;
        }

        /// <summary>
        /// The pad you see: the portal's base slab turned so its long side runs along the pad's, scaled to the pad's
        /// footprint and <see cref="SlabHeight"/> tall with its top at <see cref="PadTop"/>, in <c>M_SmelterPad</c>.
        /// No collider of its own (the pad's box is the one the plots and the player meet).
        /// </summary>
        static void BuildPadSlab(Transform pad)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PadModel);
            if (prefab == null)
            {
                Debug.LogWarning("[SmelterSetup] PF_PortalBase isn't imported: the smelter pad has no slab.");
                return;
            }
            var slab = (GameObject)PrefabUtility.InstantiatePrefab(prefab, pad);
            slab.name = "PadSlab";
            foreach (var c in slab.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
            slab.transform.localPosition = Vector3.zero;
            slab.transform.localRotation = Quaternion.Euler(0f, 90f, 0f); // the slab's long side (its x) along the pad's z
            slab.transform.localScale = Vector3.one;

            // Measured in the pad's frame (its yaw is a multiple of 90 degrees, so world bounds line up with it).
            var b = Bounds(slab);
            slab.transform.localScale = new Vector3(PadSize.z / b.size.z, SlabHeight / b.size.y, PadSize.x / b.size.x);
            b = Bounds(slab);
            var centre = pad.InverseTransformPoint(b.center);
            float top = pad.InverseTransformPoint(b.max).y;
            slab.transform.localPosition -= new Vector3(centre.x, top - PadTop, centre.z);

            var mat = PadMaterial(slab.GetComponentInChildren<Renderer>().sharedMaterial);
            foreach (var r in slab.GetComponentsInChildren<Renderer>())
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++) mats[i] = mat;
                r.sharedMaterials = mats;
            }
        }

        static Bounds Bounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        /// <summary>
        /// <c>M_SmelterPad</c>: a copy of the portal base's forge material on <c>T_SmelterPad</c>, darkened like
        /// <c>M_PortalBase_Dark</c> and with no glow.
        /// </summary>
        static Material PadMaterial(Material forge)
        {
            Directory.CreateDirectory(MaterialDir);
            var m = AssetDatabase.LoadAssetAtPath<Material>(PadMaterialPath);
            if (m == null) { m = new Material(forge); AssetDatabase.CreateAsset(m, PadMaterialPath); }
            else m.CopyPropertiesFromMaterial(forge);
            var source = forge.GetTexture("_BaseMap") as Texture2D;
            var tex = source != null ? PadTexture(source) : null;
            if (tex != null) m.SetTexture("_BaseMap", tex);
            else Debug.LogWarning("[SmelterSetup] couldn't make T_SmelterPad: the pad keeps the green runes.");
            m.SetColor("_BaseColor", PadTint);
            m.SetColor("_EmissionColor", Color.black);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>
        /// <c>T_SmelterPad.png</c>, made from the portal base's forge texture: green-dominant pixels (the painted rune
        /// tiles) get the hue <see cref="RuneHue"/>, keeping their saturation and value; everything else is copied as
        /// is. Imported with the source texture's settings (the source itself is only read).
        /// </summary>
        static Texture2D PadTexture(Texture2D source)
        {
            var srcPath = AssetDatabase.GetAssetPath(source);
            if (string.IsNullOrEmpty(srcPath) || !File.Exists(srcPath)) return null;
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            tex.LoadImage(File.ReadAllBytes(srcPath)); // a readable copy, whatever the importer says
            var px = tex.GetPixels();
            for (int i = 0; i < px.Length; i++)
            {
                var c = px[i];
                // How green: the painted runes stand well clear of the grey-teal stone (about 0.35 vs under 0).
                float w = Mathf.InverseLerp(0.02f, 0.08f, c.g - Mathf.Max(c.r, c.b));
                if (w <= 0f) continue;
                Color.RGBToHSV(c, out _, out float s, out float v);
                var hot = Color.HSVToRGB(RuneHue, s, v);
                hot.a = c.a;
                px[i] = Color.Lerp(c, hot, w);
            }
            tex.SetPixels(px);
            Directory.CreateDirectory(Path.GetDirectoryName(PadTexturePath));
            File.WriteAllBytes(PadTexturePath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(PadTexturePath, ImportAssetOptions.ForceSynchronousImport);

            if (AssetImporter.GetAtPath(srcPath) is TextureImporter from && AssetImporter.GetAtPath(PadTexturePath) is TextureImporter to)
            {
                var settings = new TextureImporterSettings();
                from.ReadTextureSettings(settings);
                to.SetTextureSettings(settings);
                to.maxTextureSize = from.maxTextureSize;
                to.textureCompression = from.textureCompression;
                to.compressionQuality = from.compressionQuality;
                to.crunchedCompression = from.crunchedCompression;
                foreach (var platform in new[] { "Standalone", "WebGL" })
                {
                    var p = from.GetPlatformTextureSettings(platform);
                    p.name = platform;
                    to.SetPlatformTextureSettings(p);
                }
                to.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(PadTexturePath);
        }

        /// <summary>
        /// The furnace: an instance of the owner's PF_Smelter (mouth along furnace-local +z, towards the hearth) and a
        /// hot plate at the back of its fire box behind the painted embers, shown only while it smelts. Returns the
        /// mouth's glow renderers.
        /// </summary>
        static List<Renderer> BuildFurnaceVisual(Transform v)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(FurnaceModel);
            if (prefab == null) Debug.LogWarning("[SmelterSetup] PF_Smelter isn't imported (AssetForge > Import Pending): the furnace is only its glow.");
            else
            {
                var model = (GameObject)PrefabUtility.InstantiatePrefab(prefab, v);
                foreach (var c in model.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;
                model.transform.localScale = Vector3.one * ModelScale;
            }

            var plate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            plate.name = "MouthGlow";
            Object.DestroyImmediate(plate.GetComponent<Collider>());
            plate.transform.SetParent(v, false);
            plate.transform.localPosition = ModelFireBack * ModelScale;
            plate.transform.localScale = ModelFireSize * ModelScale;
            var r = plate.GetComponent<MeshRenderer>();
            r.sharedMaterial = HotMouth();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.enabled = false; // until it smelts
            return new List<Renderer> { r };
        }

        static Transform Anchor(Transform parent, string name, Vector3 local)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = local;
            return t;
        }

        /// <summary>
        /// The mouth while it smelts (critic pass 16: forge orange, not lantern yellow, matching the hearth rune): a
        /// palette copy on the lantern-glow swatch whose base and glow cells are recoloured forge orange
        /// (<c>T_Palette_SmelterHot</c>, <see cref="Atmosphere.PaletteVariantAt"/>), so <c>_EmissionColor</c> is a
        /// plain HDR strength and the hue is the swatch's #FF9A2E.
        /// </summary>
        internal static Material HotMouth()
        {
            ColorUtility.TryParseHtmlString(HotCore, out var core);
            var m = Atmosphere.PaletteVariantAt($"{MaterialDir}/M_Toon_Palette_Smelter_Hot.mat", "SmelterHot", (Glow, core, core));
            m.SetTextureScale("_BaseMap", Vector2.zero);
            m.SetTextureOffset("_BaseMap", new Vector2((Glow % 8 + 0.5f) / 8f, (Glow / 8 + 0.5f) / 4f));
            // Per channel over the orange swatch (linear ~1, 0.32, 0.03): red far past bloom's threshold, green kept
            // under 1 so the clamp doesn't turn it lemon yellow (3.2 on every channel still read #FFE34A).
            m.SetColor("_EmissionColor", new Color(2.4f, 0.85f, 1f, 1f));
            m.SetFloat("_OutlineWidth", 0f); // the opening is a hole, not a shape
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        public const string HotCore = "#FF9A2E";

        /// <summary><c>M_GlowPool_Forge</c>: the GlowDecal additive pool in the hearth rune's orange family (#FF7A2A).</summary>
        static Material HearthGlowMaterial()
        {
            Directory.CreateDirectory(MaterialDir);
            string path = $"{MaterialDir}/M_GlowPool_Forge.mat";
            var shader = Shader.Find("GraveyardShift/GlowDecal");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            else if (m.shader != shader) m.shader = shader;
            m.SetColor("_Color", new Color(1f, 0.48f, 0.16f, 0.75f));
            m.SetFloat("_Falloff", 1.8f);
            m.SetFloat("_Wobble", 0.14f); // a fire flickers more than a lantern
            EditorUtility.SetDirty(m);
            return m;
        }

        // ───────────────────────────── review ─────────────────────────────

        /// <summary>
        /// No editor open: Unity.exe -batchmode -projectPath &lt;game&gt; -executeMethod
        /// GraveyardShift.EditorTools.SmelterSetup.BatchCapture -reviewOut &lt;folder&gt; -quit renders the smelter in
        /// the yard, idle (pad only) and built and burning, on night 1 generated in edit mode. Nothing is saved.
        /// </summary>
        public static void BatchCapture()
        {
            string dir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Review", "smelter");
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == "-reviewOut") dir = args[i + 1];
            CaptureInto(dir);
        }

        /// <summary>The same shots into <paramref name="dir"/> (VisualReview calls it so every pass has the smelter views).</summary>
        public static void CaptureInto(string dir)
        {
            Directory.CreateDirectory(dir);

            EditorSceneManager.OpenScene("Assets/_Game/Scenes/Graveyard.unity", OpenSceneMode.Single);
            var config = AssetDatabase.LoadAssetAtPath<GameConfig>("Assets/_Game/Data/GameConfig.asset");
            var stats = new StatSheet();
            foreach (var b in config.baseStats) stats.SetBase(b.stat, b.value);
            var generator = Object.FindFirstObjectByType<GraveyardGenerator>();
            generator.Generate(config, stats, new RunRng(12345).ForNight(1));

            var smelter = Object.FindFirstObjectByType<Smelter>();
            var playerCam = Object.FindFirstObjectByType<Gameplay.Player.FirstPersonMotor>().GetComponentInChildren<Camera>();
            var cam = Object.Instantiate(playerCam.gameObject).GetComponent<Camera>();
            foreach (var c in cam.GetComponentsInChildren<Transform>(true))
                if (c != cam.transform) c.gameObject.SetActive(false);
            cam.transform.SetParent(null);
            cam.farClipPlane = 400f;

            var hearth = smelter.IntakeCentre;
            var near = hearth + new Vector3(-2.6f, 1.6f, -4.2f);
            var at = hearth + new Vector3(0.4f, 0.8f, 1.2f);
            var wide = hearth + new Vector3(-7.5f, 3.2f, -9f);
            var front = hearth + new Vector3(0.3f, 1.6f, -3.6f); // a few steps in front, eye height
            Shot(cam, Path.Combine(dir, "smelter_warmup.png"), near, at); // the first render comes out washed out
            File.Delete(Path.Combine(dir, "smelter_warmup.png"));
            Shot(cam, Path.Combine(dir, "smelter_idle.png"), near, at);
            Shot(cam, Path.Combine(dir, "smelter_idle_front.png"), front, hearth + Vector3.up * 0.7f);

            // Built but cold, what players see all Day: the furnace shown, the mouth dark, no glow pool, no smoke.
            var so = new SerializedObject(smelter);
            var furnace = (GameObject)so.FindProperty("body").objectReferenceValue;
            furnace.SetActive(true);
            Shot(cam, Path.Combine(dir, "smelter_built_cold.png"), near, at);
            Shot(cam, Path.Combine(dir, "smelter_built_cold_front.png"), front, hearth + Vector3.up * 0.7f);

            // Built and burning: the mouth hot, the glow pool on, the smoke run for a while, an ember burst.
            var hotGlow = so.FindProperty("hotGlow");
            for (int i = 0; i < hotGlow.arraySize; i++) ((Renderer)hotGlow.GetArrayElementAtIndex(i).objectReferenceValue).enabled = true;
            var hot = (Material)so.FindProperty("hotMaterial").objectReferenceValue;
            var glow = so.FindProperty("mouthGlow");
            for (int i = 0; i < glow.arraySize; i++)
            {
                var r = (Renderer)glow.GetArrayElementAtIndex(i).objectReferenceValue;
                r.sharedMaterial = hot;
                r.enabled = true;
            }
            var smoke = (ParticleSystem)so.FindProperty("smoke").objectReferenceValue;
            smoke.Simulate(4f, true, true);
            var embers = (ParticleSystem)so.FindProperty("burst").objectReferenceValue;
            embers.Emit(16);
            embers.Simulate(0.15f, true, false);
            var ingot = AssetDatabase.LoadAssetAtPath<LootDef>(IngotPath);
            var piece = ingot != null ? LootPickup.Spawn(new Gameplay.Progression.LootItem(ingot), smelter.OutputPoint, smelter.OutputPoint) : null;
            Shot(cam, Path.Combine(dir, "smelter_burning.png"), near, at);
            Shot(cam, Path.Combine(dir, "smelter_burning_front.png"), front, hearth + Vector3.up * 0.7f);
            Shot(cam, Path.Combine(dir, "smelter_burning_wide.png"), wide, hearth + Vector3.up * 1f);
            // The ingot where it lands (cold: its normal look), from a standing player's height a step and a half
            // away and from about 5 m; then fresh out of the fire (HotIngot at full heat).
            var output = smelter.OutputPoint;
            var toHearth = hearth - output; toHearth.y = 0f;
            var ingotEye = output + toHearth.normalized * 1.6f + Vector3.up * 1.5f;
            Shot(cam, Path.Combine(dir, "smelter_ingot.png"), ingotEye, output + Vector3.up * 0.05f);
            Shot(cam, Path.Combine(dir, "smelter_ingot_far.png"), output + new Vector3(-3.2f, 1.6f, -4f), output + Vector3.up * 0.05f);
            var heat = piece != null ? piece.GetComponentInChildren<HotIngot>(true) : null;
            if (heat != null)
            {
                heat.Heat();
                Shot(cam, Path.Combine(dir, "smelter_ingot_hot.png"), ingotEye, output + Vector3.up * 0.05f);
                heat.Cool();
            }
            // As play shows it (final fix wave): a cold ingot resting loose carries the loot cue's green rim, which
            // replaces its own cool rim. Laid down resting (not flying, which edit mode never lands) and cued.
            if (ingot != null)
            {
                if (piece != null) LootPickup.Release(piece);
                var cued = LootPickup.SpawnBuried(new Gameplay.Progression.LootItem(ingot), output, Quaternion.Euler(0f, 30f, 0f));
                cued.Unbury();
                cued.RefreshCue(null);
                Debug.Log($"[SmelterSetup] smelter_ingot_cue: cue {cued.Cue}");
                Shot(cam, Path.Combine(dir, "smelter_ingot_cue.png"), ingotEye, output + Vector3.up * 0.05f);
                LootPickup.Release(cued); // not left in LootPickup.Loose for the next capture's scene
            }

            Object.DestroyImmediate(cam.gameObject);
            EditorSceneManager.OpenScene("Assets/_Game/Scenes/Graveyard.unity", OpenSceneMode.Single); // drop the changes
            Debug.Log($"[SmelterSetup] shots in {Path.GetFullPath(dir)}");
        }

        static void Shot(Camera cam, string file, Vector3 pos, Vector3 at, int width = 1600, int height = 900)
        {
            cam.transform.position = pos;
            cam.transform.LookAt(at);
            var rt = new RenderTexture(width, height, 24);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            tex.Apply();
            File.WriteAllBytes(file, tex.EncodeToPNG());
            RenderTexture.active = null;
            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
        }
    }
}
