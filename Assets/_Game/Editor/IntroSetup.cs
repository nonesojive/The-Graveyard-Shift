using System;
using System.Collections.Generic;
using System.IO;
using GraveyardShift.Intro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Playables;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.Timeline;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace GraveyardShift.EditorTools
{
    /// <summary>
    /// Builds <c>Scenes/Intro.unity</c> (intro/onboarding Task 10; build index 1, between the Title and the Graveyard):
    /// a night street from the KayKit city wave (<c>PF_City_*</c>), the player's car (a cabin of simple palette meshes
    /// built here: dashboard, wheel, hood, windscreen frame, mirror, seat, the radio's LCD), the squirrel (Zenthrall's
    /// <c>PF_Squirrel</c> where the git-ignored pack exists, else a palette stand-in and a warning), the crash tree, two
    /// realtime lights (the moon and the car's headlight), street lamps that glow through a palette variant and
    /// <c>GlowDecal</c> pools, fog that hides the street's end, and the Timeline <c>Data/Intro/TL_Intro.playable</c>
    /// (the car's route, the driver's head and lens, the squirrel's run and its "!"). Wired to <see cref="IntroSequence"/>,
    /// <see cref="IntroSkip"/>, <see cref="IntroFade"/>, <see cref="RadioDisplay"/> and <see cref="IntroCues"/>.
    /// Menu <i>Graveyard Shift/Build Intro Scene</i>; batch
    /// <c>-executeMethod GraveyardShift.EditorTools.IntroSetup.BuildIntroScene -quit</c>.
    /// </summary>
    public static class IntroSetup
    {
        public const string ScenePath = "Assets/_Game/Scenes/Intro.unity";
        public const string TimelinePath = "Assets/_Game/Data/Intro/TL_Intro.playable";
        public const string SquirrelPrefabPath = "Assets/_ThirdPartyPaid/Zenthrall/PF_Squirrel.prefab";
        public const string PanelPath = "Assets/_Game/Data/UI/PS_Intro.asset";
        const string ArtDir = "Assets/_Game/Art/Intro";
        const string DataDir = "Assets/_Game/Data/Intro";
        const string MeshPath = ArtDir + "/SM_Intro.asset";
        const string Prefabs = "Assets/_Game/Art/Prefabs/";
        const string PalettePath = "Assets/_Game/Art/Materials/M_Toon_Palette.mat";
        const string SkyPath = "Assets/_Game/Art/Atmosphere/M_NightSky.mat";
        const string ActionsPath = "Assets/InputSystem_Actions.inputactions";
        const string ThemePath = "Assets/_Game/Data/UI/GraveyardTheme.tss";

        // ── the street (KayKit tiles are 9.6 m; the road runs along +Z) ──
        const float Tile = 9.6f;
        const float RoadY = 0.36f, KerbY = 0.48f;
        const float PavementX = 7.2f, BuildingX = 14.4f;
        const int FirstRow = -1, LastRow = 17, CrossingRow = 6;
        const float LaneX = 1.2f;
        const float FogStart = 14f, FogEnd = 52f;

        // ── the drive (see Route) ──
        // Owner playtest 2026-11-27 (the squirrel beats took too long): the driver brakes hard (6.7 m/s^2) as the squirrel
        // freezes, 10.3-11.0 s, and the cruise is set so the swerve still starts 94 m down the street, 6.6 m short of the
        // squirrel (the crash tree, the lamps and the squirrel's spot are unchanged).
        const float Cruise = 8.6948f, BrakeTo = 4f, BrakeStart = 10.3f, BrakeEnd = 11.0f;
        const float SwerveYaw = 40f, SwerveLen = 6f;
        /// <summary>The swerve's length in time: from <see cref="IntroBeats.SwerveStart"/> to the impact, which is the cut.</summary>
        const float SwerveSeconds = IntroBeats.CutTime - IntroBeats.SwerveStart;
        /// <summary>The hood's front edge, car-local (SM_Intro_Cabin's hood ends at z 1.78, 0.64 up).</summary>
        static readonly Vector3 NoseLocal = new(0f, 0.64f, 1.78f);
        /// <summary>
        /// PF_City_Tree's trunk: its axis in model units (off the pivot) and its radius at hood height once scaled by
        /// <see cref="CrashTreeScale"/> (sliced from SM_City_Tree: 0.24-0.41 model units at 0.3 m up).
        /// </summary>
        static readonly Vector3 TrunkAxisModel = new(-0.18f, 0.3f, 0.26f);
        const float TrunkRadius = 0.58f;
        /// <summary>Where the swerve ends, relative to where it starts (x absolute, z ahead).</summary>
        static readonly Vector2 SwerveEnd = new(4.0f, 5.0f);
        static readonly Vector3 HeadLocal = new(-0.38f, 1.12f, 0.1f);
        const float HeadSwerveYaw = 9f, CrashDistance = 1.5f;
        const float SquirrelZ = 100.6f, SquirrelStartX = 5.5f, SquirrelStopX = 1.0f, SquirrelScale = 2f;
        /// <summary>Added to the squirrel's yaw if its model does not face +Z.</summary>
        const float SquirrelYawOffset = 0f;
        const float CrashTreeScale = 1.8f;
        const float SampleHz = 30f;

        [MenuItem("Graveyard Shift/Build Intro Scene", priority = 3)]
        public static void BuildIntroScene() => Build(true);

        public static void Build(bool reopen)
        {
            string previous = SceneManager.GetActiveScene().path;
            EnsureFolder("Assets/_Game/Art", "Intro");
            EnsureFolder("Assets/_Game/Data", "Intro");

            var palette = AssetDatabase.LoadAssetAtPath<Material>(PalettePath);
            if (palette == null) throw new InvalidOperationException("[Intro] no " + PalettePath);
            var mats = new Mats(palette);
            var meshes = BuildMeshes();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var world = new GameObject("World");
            var moon = Moon(world.transform);
            Street(world.transform, mats);
            var squirrel = Squirrel(world.transform, mats, meshes);
            CrashTree(world.transform);

            var car = Car(mats, meshes, out var cabin, out var cam, out var effect, out var radio);
            var timeline = BuildTimeline();

            Sky(cam, moon);
            Post();

            // The sequence, its clock and its cues.
            var introGo = new GameObject("Intro");
            var director = introGo.AddComponent<PlayableDirector>();
            director.playableAsset = timeline;
            director.playOnAwake = false;
            director.timeUpdateMode = DirectorUpdateMode.Manual;
            director.extrapolationMode = DirectorWrapMode.Hold;
            foreach (var output in timeline.outputs)
            {
                if (output.sourceObject is not TrackAsset track) continue;
                if (track.name == "Car") director.SetGenericBinding(track, car.GetComponent<Animator>());
                else if (track.name == "Squirrel") director.SetGenericBinding(track, squirrel.rig.GetComponent<Animator>());
            }
            var cues = introGo.AddComponent<IntroCues>();
            var seq = introGo.AddComponent<IntroSequence>();

            // The skip prompt and the hand-off white, on their own panel over everything.
            var uiGo = new GameObject("IntroUI");
            var doc = uiGo.AddComponent<UIDocument>();
            doc.panelSettings = IntroPanel();
            var fade = uiGo.AddComponent<IntroFade>();
            var skip = uiGo.AddComponent<IntroSkip>();
            var actions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(ActionsPath);
            if (actions == null) Debug.LogError("[Intro] no " + ActionsPath);
            SetRefs(skip, ("actions", actions), ("sequence", seq));

            SetRefs(seq, ("director", director), ("cam", cam), ("effect", effect), ("squirrelAnimator", squirrel.animator),
                ("squirrelModel", squirrel.model), ("squirrelStandIn", squirrel.standIn), ("squirrelBang", squirrel.bang), ("radio", radio), ("cues", cues),
                ("skip", skip), ("fade", fade));
            var so = new SerializedObject(seq);
            var hide = so.FindProperty("hideAtCut");
            hide.arraySize = 2;
            hide.GetArrayElementAtIndex(0).objectReferenceValue = world;
            hide.GetArrayElementAtIndex(1).objectReferenceValue = cabin;
            so.FindProperty("standInBangHeight").floatValue = squirrel.standInBang;
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            TitleSetup.EnsureBuildScenes();
            Debug.Log("[Intro] intro scene built at " + ScenePath + (squirrel.animator == null ? " (stand-in squirrel)" : ""));
            if (reopen && !string.IsNullOrEmpty(previous) && previous != ScenePath && File.Exists(previous))
                EditorSceneManager.OpenScene(previous, OpenSceneMode.Single);
        }

        // ───────────────────────────── materials ─────────────────────────────

        sealed class Mats
        {
            public readonly Material Palette, Road, Lamp, Ground, LampPool, LampHalo, HeadPool, Radio, Gauges, Bang, Wormhole;

            public Mats(Material palette)
            {
                Palette = palette;
                // KayKit's yellow road lines snapped to the lantern-glow cell 6: a dull yellow, no glow.
                Road = Atmosphere.PaletteVariant("CityRoad", (6, Atmosphere.H("#B89A4E"), Color.black));
                // The street lamp's bulb (cell 6): a whiter sodium glow, stronger than the shared palette's.
                Lamp = Atmosphere.PaletteVariant("StreetLamp", (6, Atmosphere.H("#FFE3AE"), Atmosphere.H("#FFD58A")));
                Lamp.SetColor("_EmissionColor", new Color(3.2f, 3.2f, 3.2f, 1f));
                EditorUtility.SetDirty(Lamp);

                Ground = Toon("M_Intro_Ground", Atmosphere.H("#17161F"), 0f);
                LampPool = Decal("M_Intro_LampPool", new Color(1f, 0.74f, 0.42f, 0.5f), 2.6f, 0.03f);
                LampHalo = Decal("M_Intro_LampHalo", new Color(1f, 0.82f, 0.55f, 0.55f), 3.2f, 0.04f);
                HeadPool = Decal("M_Intro_HeadlightPool", new Color(1f, 0.93f, 0.78f, 0.5f), 1.1f, 0f);

                Radio = Unlit("M_Intro_Radio", new Color(1.6f, 1.6f, 1.6f, 1f));
                Gauges = Unlit("M_Intro_Gauges", new Color(0.05f, 0.2f, 0.15f, 1f));

                Bang = Toon("M_Intro_Bang", Atmosphere.H("#FFD23A"), 0.008f);
                Bang.SetTexture("_EmissionMap", WhiteTexture());
                Bang.SetColor("_EmissionColor", new Color(1.5f, 1.2f, 0.35f, 1f));
                Bang.SetFloat("_ShadowFloor", 1.3f);
                EditorUtility.SetDirty(Bang);

                Wormhole = Mat("M_Intro_Wormhole", "GraveyardShift/WormholeTunnel");
                Wormhole.SetFloat("_Fringe", 0.09f);
                Wormhole.SetFloat("_Speed", 3.2f);
            }
        }

        static Material Mat(string name, string shader)
        {
            string path = $"{ArtDir}/{name}.mat";
            var sh = Shader.Find(shader);
            if (sh == null) throw new InvalidOperationException("[Intro] shader " + shader + " not found");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(sh);
                AssetDatabase.CreateAsset(m, path);
            }
            else if (m.shader != sh) m.shader = sh;
            EditorUtility.SetDirty(m);
            return m;
        }

        static Material Toon(string name, Color colour, float outline)
        {
            var m = Mat(name, "GraveyardShift/Toon");
            m.SetTexture("_BaseMap", WhiteTexture());
            m.SetColor("_BaseColor", colour);
            m.SetFloat("_OutlineWidth", outline);
            m.SetColor("_EmissionColor", Color.black);
            return m;
        }

        static Material Decal(string name, Color colour, float falloff, float wobble)
        {
            var m = Mat(name, "GraveyardShift/GlowDecal");
            m.SetColor("_Color", colour);
            m.SetFloat("_Falloff", falloff);
            m.SetFloat("_Wobble", wobble);
            return m;
        }

        static Material Unlit(string name, Color colour)
        {
            var m = Mat(name, "Universal Render Pipeline/Unlit");
            m.SetColor("_BaseColor", colour);
            m.SetTexture("_BaseMap", WhiteTexture());
            return m;
        }

        /// <summary>A white texture saved as an asset (Texture2D.whiteTexture does not serialise into a material).</summary>
        static Texture2D WhiteTexture()
        {
            string path = ArtDir + "/T_Intro_White.png";
            if (!File.Exists(path))
            {
                var t = new Texture2D(4, 4, TextureFormat.RGBA32, false);
                var px = new Color32[16];
                for (int i = 0; i < 16; i++) px[i] = new Color32(255, 255, 255, 255);
                t.SetPixels32(px);
                File.WriteAllBytes(path, t.EncodeToPNG());
                Object.DestroyImmediate(t);
                AssetDatabase.ImportAsset(path);
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // ───────────────────────────── the street ─────────────────────────────

        static GameObject Place(string prefab, Transform parent, Vector3 pos, float yaw, Vector3 scale, Material material = null)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(Prefabs + prefab + ".prefab");
            if (asset == null) { Debug.LogWarning("[Intro] missing " + prefab); return null; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            go.transform.localScale = scale;
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>())
            {
                if (material != null) r.sharedMaterial = material;
                r.receiveShadows = true;
            }
            foreach (var c in go.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
            return go;
        }

        static void Street(Transform world, Mats mats)
        {
            var street = new GameObject("Street").transform;
            street.SetParent(world, false);
            var roads = Child(street, "Road");
            var walks = Child(street, "Pavement");
            var blocks = Child(street, "Buildings");
            var props = Child(street, "Props");
            var lamps = Child(street, "Lamps");

            string[] buildings = { "PF_City_Building_A", "PF_City_Building_C", "PF_City_Building_E", "PF_City_Building_G" };
            for (int k = FirstRow; k <= LastRow; k++)
            {
                float z = k * Tile;
                if (k == CrossingRow)
                {
                    Place("PF_City_Road_Crossing", roads, new Vector3(0f, 0f, z), 0f, Vector3.one, mats.Road);
                    for (int s = 1; s <= 3; s++)
                    {
                        Place("PF_City_Road_Straight", roads, new Vector3(-s * Tile, 0f, z), 90f, Vector3.one, mats.Road);
                        Place("PF_City_Road_Straight", roads, new Vector3(s * Tile, 0f, z), 90f, Vector3.one, mats.Road);
                    }
                    continue;
                }
                Place("PF_City_Road_Straight", roads, new Vector3(0f, 0f, z), 0f, Vector3.one, mats.Road);
                foreach (int side in new[] { -1, 1 })
                {
                    Place("PF_City_Pavement", walks, new Vector3(side * PavementX, 0f, z), 0f, new Vector3(0.5f, 1f, 1f));
                    int pick = ((k + 3) * 7 + (side > 0 ? 3 : 0)) % buildings.Length;
                    Place(buildings[pick], blocks, new Vector3(side * BuildingX, KerbY, z), side < 0 ? 90f : -90f, Vector3.one);
                }
            }

            // Parked cars in the kerb lane; nothing on the right between 85 and 115 m (the swerve).
            (string p, float x, float z)[] cars =
            {
                ("PF_City_Car_Sedan", -3.95f, 14f), ("PF_City_Car_Stationwagon", -3.95f, 43f), ("PF_City_Car_Hatchback", -3.95f, 84f),
                ("PF_City_Car_Sedan", -3.95f, 121f), ("PF_City_Car_Hatchback", 3.95f, 26f), ("PF_City_Car_Sedan", 3.95f, 70f),
                ("PF_City_Car_Stationwagon", 3.95f, 134f),
            };
            foreach (var c in cars) Place(c.p, props, new Vector3(c.x, RoadY, c.z), c.x < 0f ? 180f : 0f, Vector3.one);
            Place("PF_City_FireHydrant", props, new Vector3(5.3f, KerbY, 20.5f), 0f, Vector3.one);
            Place("PF_City_FireHydrant", props, new Vector3(-5.3f, KerbY, 66f), 0f, Vector3.one);
            Place("PF_City_FireHydrant", props, new Vector3(5.3f, KerbY, 128f), 0f, Vector3.one);
            Place("PF_City_Tree", props, new Vector3(-5.7f, KerbY, 31f), 40f, Vector3.one * 1.2f);
            Place("PF_City_Tree", props, new Vector3(-5.7f, KerbY, 77f), 130f, Vector3.one * 1.3f);

            // Street lamps, left and right staggered; glow by their bulb (palette variant) and GlowDecal, no lights.
            var lampZ = new List<(float x, float z)>();
            for (float z = 4f; z < 160f; z += 16f) lampZ.Add((-5.4f, z));
            for (float z = 12f; z < 160f; z += 16f)
                if (Mathf.Abs(z - SquirrelZ) > 7f && Mathf.Abs(z - CrossingRow * Tile) > 5f) lampZ.Add((5.4f, z));
            var poolRoot = Child(lamps, "Glow");
            foreach (var (x, z) in lampZ)
            {
                if (Mathf.Abs(z - CrossingRow * Tile) < 5f) continue;
                float yaw = x < 0f ? 0f : 180f; // the arm (+X in the model) over the road
                Place("PF_City_Streetlight", lamps, new Vector3(x, KerbY, z), yaw, Vector3.one, mats.Lamp);
                var bulb = new Vector3(x, KerbY, z) + Quaternion.Euler(0f, yaw, 0f) * new Vector3(0.46f, 4.26f, 0f);
                Quad(poolRoot, "Pool", new Vector3(bulb.x, RoadY + 0.03f, bulb.z), Quaternion.Euler(90f, 0f, 0f), 7.5f, mats.LampPool);
                Quad(poolRoot, "Halo", bulb + new Vector3(0f, -0.08f, -0.05f), Quaternion.identity, 1.4f, mats.LampHalo);
            }

            var ground = GameObject.CreatePrimitive(PrimitiveType.Quad);
            ground.name = "Ground";
            Object.DestroyImmediate(ground.GetComponent<Collider>());
            ground.transform.SetParent(world, false);
            ground.transform.SetPositionAndRotation(new Vector3(0f, 0.01f, 70f), Quaternion.Euler(90f, 0f, 0f));
            ground.transform.localScale = new Vector3(240f, 260f, 1f);
            var gr = ground.GetComponent<MeshRenderer>();
            gr.sharedMaterial = mats.Ground;
            gr.shadowCastingMode = ShadowCastingMode.Off;
        }

        static void Quad(Transform parent, string name, Vector3 at, Quaternion rot, float size, Material mat)
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            q.name = name;
            Object.DestroyImmediate(q.GetComponent<Collider>());
            q.transform.SetParent(parent, false);
            q.transform.SetPositionAndRotation(at, rot);
            q.transform.localScale = Vector3.one * size;
            var r = q.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        static Transform Child(Transform parent, string name)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            return t;
        }

        /// <summary>
        /// Where the crash tree stands: its trunk's surface meets the hood's front edge on the cut (owner playtest
        /// 2026-11-22: cut to black on the impact frame, no beat after it), so the frame before the cut is the impact.
        /// </summary>
        static Vector3 CrashTreePosition()
        {
            Route(IntroBeats.CutTime, out var pos, out float yaw, out _, out _);
            var rot = Quaternion.Euler(0f, yaw, 0f);
            var nose = pos + rot * new Vector3(NoseLocal.x, 0f, NoseLocal.z);
            var trunk = nose + rot * Vector3.forward * TrunkRadius;
            var axis = Quaternion.Euler(0f, CrashTreeYaw, 0f) * new Vector3(TrunkAxisModel.x, 0f, TrunkAxisModel.z) * CrashTreeScale;
            var at = trunk - axis;
            return new Vector3(at.x, KerbY, at.z);
        }

        const float CrashTreeYaw = 15f;

        static void CrashTree(Transform world)
        {
            var t = Place("PF_City_Tree", world, CrashTreePosition(), CrashTreeYaw, Vector3.one * CrashTreeScale);
            if (t != null) t.name = "CrashTree";
        }

        static Light Moon(Transform world)
        {
            var go = new GameObject("Moon");
            go.transform.SetParent(world, false);
            go.transform.rotation = Quaternion.LookRotation(new Vector3(0.45f, -0.62f, -0.64f));
            var l = go.AddComponent<Light>();
            l.type = LightType.Directional;
            l.color = Atmosphere.MoonColour;
            l.intensity = 0.55f;
            l.shadows = LightShadows.Soft;
            l.shadowStrength = 0.75f;
            l.lightmapBakeType = LightmapBakeType.Realtime;
            return l;
        }

        static void Sky(Camera cam, Light moon)
        {
            var sky = AssetDatabase.LoadAssetAtPath<Material>(SkyPath);
            if (sky != null) RenderSettings.skybox = sky;
            else Debug.LogWarning("[Intro] no " + SkyPath + ": build the Graveyard scene first for the night sky");
            RenderSettings.sun = moon;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = FogStart;
            RenderSettings.fogEndDistance = FogEnd;
            RenderSettings.fogColor = Atmosphere.FogColor;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.17f, 0.2f, 0.31f);
            RenderSettings.ambientEquatorColor = new Color(0.12f, 0.13f, 0.2f);
            RenderSettings.ambientGroundColor = new Color(0.06f, 0.06f, 0.08f);
            cam.clearFlags = sky != null ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor;
            cam.backgroundColor = Atmosphere.FogColor;
            cam.farClipPlane = FogEnd + 6f;
        }

        static void Post()
        {
            string path = ArtDir + "/VP_Intro.asset";
            AssetDatabase.DeleteAsset(path);
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);
            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(0.8f);
            bloom.intensity.Override(1.3f);
            bloom.scatter.Override(0.7f);
            var vignette = profile.Add<Vignette>(true);
            vignette.intensity.Override(0.38f);
            vignette.smoothness.Override(0.45f);
            vignette.color.Override(new Color(0.04f, 0.03f, 0.08f));
            var grade = profile.Add<ColorAdjustments>(true);
            grade.contrast.Override(12f);
            grade.postExposure.Override(0.2f);
            foreach (var c in profile.components) AssetDatabase.AddObjectToAsset(c, profile);
            EditorUtility.SetDirty(profile);
            var go = new GameObject("PostProcess");
            var volume = go.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = profile;
        }

        // ───────────────────────────── the squirrel ─────────────────────────────

        struct SquirrelParts { public GameObject rig; public Animator animator; public Transform model, standIn, bang; public float standInBang; }

        /// <summary>
        /// The squirrel: the Zenthrall model where the git-ignored pack exists, and always a palette stand-in beside it
        /// (inactive when the real one is there). <see cref="IntroSequence"/> falls back to the stand-in at runtime when the
        /// real one is missing, so a clone without the pack still has a squirrel even without rebuilding this scene.
        /// </summary>
        static SquirrelParts Squirrel(Transform world, Mats mats, Meshes meshes)
        {
            var rig = new GameObject("SquirrelRig");
            rig.transform.SetParent(world, false);
            var rigAnim = rig.AddComponent<Animator>();
            rigAnim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            rigAnim.applyRootMotion = false;
            var body = Child(rig.transform, "Body");

            var parts = new SquirrelParts { rig = rig };
            var standIn = new GameObject("StandIn");
            standIn.transform.SetParent(body, false);
            standIn.transform.localRotation = Quaternion.Euler(0f, SquirrelYawOffset, 0f);
            standIn.transform.localScale = Vector3.one * SquirrelScale;
            standIn.AddComponent<MeshFilter>().sharedMesh = meshes.StandIn;
            standIn.AddComponent<MeshRenderer>().sharedMaterial = mats.Palette;
            parts.standIn = standIn.transform;
            parts.standInBang = meshes.StandIn.bounds.max.y * SquirrelScale + BangGap;
            float top = parts.standInBang - BangGap;

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SquirrelPrefabPath);
            if (prefab != null)
            {
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, body);
                go.name = "Model";
                go.transform.localPosition = Vector3.zero;
                go.transform.localRotation = Quaternion.Euler(0f, SquirrelYawOffset, 0f);
                go.transform.localScale = Vector3.one * SquirrelScale;
                parts.model = go.transform;
                parts.animator = go.GetComponentInChildren<Animator>();
                if (parts.animator != null) parts.animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                var rs = go.GetComponentsInChildren<Renderer>();
                if (rs.Length > 0)
                {
                    var b = rs[0].bounds;
                    foreach (var r in rs) b.Encapsulate(r.bounds);
                    top = b.max.y - body.position.y;
                }
                standIn.SetActive(false);
            }
            else Debug.LogWarning("[Intro] " + SquirrelPrefabPath + " is missing (the Zenthrall pack is git-ignored): the intro uses the stand-in squirrel");

            // The "!" just over the head; the Alert pose stands up a little taller than the rest pose measured here.
            var bang = new GameObject("Bang");
            bang.transform.SetParent(body, false);
            bang.transform.localPosition = new Vector3(0f, top * AlertStretch + BangGap, 0f);
            bang.transform.localRotation = Quaternion.Euler(0f, 0f, -8f);
            bang.transform.localScale = Vector3.zero;
            bang.AddComponent<MeshFilter>().sharedMesh = meshes.Bang;
            var br = bang.AddComponent<MeshRenderer>();
            br.sharedMaterial = mats.Bang;
            br.shadowCastingMode = ShadowCastingMode.Off;
            parts.bang = bang.transform;
            return parts;
        }

        const float BangGap = 0.05f, AlertStretch = 1.12f;

        // ───────────────────────────── the car ─────────────────────────────

        static GameObject Car(Mats mats, Meshes meshes, out GameObject cabin, out Camera cam, out Renderer effect, out RadioDisplay radio)
        {
            var rig = new GameObject("CarRig");
            var anim = rig.AddComponent<Animator>();
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            anim.applyRootMotion = false;
            var car = Child(rig.transform, "Car");
            Route(0f, out var p0, out float y0, out _, out _);
            car.SetPositionAndRotation(p0, Quaternion.Euler(0f, y0, 0f));

            cabin = new GameObject("Cabin");
            cabin.transform.SetParent(car, false);
            var shell = new GameObject("Shell");
            shell.transform.SetParent(cabin.transform, false);
            shell.AddComponent<MeshFilter>().sharedMesh = meshes.Cabin;
            var sr = shell.AddComponent<MeshRenderer>();
            sr.sharedMaterial = mats.Palette;
            sr.shadowCastingMode = ShadowCastingMode.Off;

            var gauges = GameObject.CreatePrimitive(PrimitiveType.Quad);
            gauges.name = "Gauges";
            Object.DestroyImmediate(gauges.GetComponent<Collider>());
            gauges.transform.SetParent(cabin.transform, false);
            gauges.transform.localPosition = new Vector3(-0.38f, 0.8f, 0.703f);
            gauges.transform.localRotation = Quaternion.Euler(-12f, 0f, 0f);
            gauges.transform.localScale = new Vector3(0.2f, 0.04f, 1f);
            gauges.GetComponent<MeshRenderer>().sharedMaterial = mats.Gauges;
            gauges.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;

            var lcd = GameObject.CreatePrimitive(PrimitiveType.Quad);
            lcd.name = "RadioDisplay";
            Object.DestroyImmediate(lcd.GetComponent<Collider>());
            lcd.transform.SetParent(cabin.transform, false);
            lcd.transform.localPosition = BezelAt + BezelRot * new Vector3(0f, 0.012f, -0.019f);
            lcd.transform.localRotation = BezelRot;
            lcd.transform.localScale = new Vector3(RadioWidth, RadioWidth * RadioDisplay.TexHeight / RadioDisplay.TexWidth, 1f);
            var lr = lcd.GetComponent<MeshRenderer>();
            lr.sharedMaterial = mats.Radio;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            radio = lcd.AddComponent<RadioDisplay>();
            SetRefs(radio, ("screen", lr));

            var headlightGo = new GameObject("Headlight");
            headlightGo.transform.SetParent(cabin.transform, false);
            headlightGo.transform.localPosition = new Vector3(0f, 0.75f, 2.1f);
            headlightGo.transform.localRotation = Quaternion.Euler(HeadlightPitch, 0f, 0f);
            var hl = headlightGo.AddComponent<Light>();
            hl.type = LightType.Spot;
            hl.color = Atmosphere.H("#FFEBC8");
            hl.intensity = HeadlightOn;
            hl.range = 32f;
            hl.spotAngle = 70f;
            hl.innerSpotAngle = 44f;
            hl.shadows = LightShadows.None;
            hl.lightmapBakeType = LightmapBakeType.Realtime;
            // The beam on the road (fake light, like the lamps' pools): the squirrel freezes inside it.
            var pool = GameObject.CreatePrimitive(PrimitiveType.Quad);
            pool.name = "HeadlightPool";
            Object.DestroyImmediate(pool.GetComponent<Collider>());
            // Not under the car: the braking dive would tip its far end under the asphalt. The Timeline moves it with the
            // car's position and heading only, flat on the road (just over the asphalt, whose top is ~0.43 m).
            pool.transform.SetParent(rig.transform, false);
            pool.transform.localPosition = new Vector3(LaneX, RoadY + HeadPoolLift, HeadPoolAhead);
            pool.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            pool.transform.localScale = HeadPoolSize;
            var pr = pool.GetComponent<MeshRenderer>();
            pr.sharedMaterial = mats.HeadPool;
            pr.shadowCastingMode = ShadowCastingMode.Off;
            pr.receiveShadows = false;

            var head = Child(car, "Head");
            head.localPosition = HeadLocal;
            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            camGo.transform.SetParent(head, false);
            cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.05f;
            cam.fieldOfView = 62f;
            var data = camGo.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
            camGo.AddComponent<AudioListener>();

            var fx = GameObject.CreatePrimitive(PrimitiveType.Quad);
            fx.name = "Wormhole";
            Object.DestroyImmediate(fx.GetComponent<Collider>());
            fx.transform.SetParent(camGo.transform, false);
            fx.transform.localPosition = new Vector3(0f, 0f, 1f);
            var fr = fx.GetComponent<MeshRenderer>();
            fr.sharedMaterial = mats.Wormhole;
            fr.shadowCastingMode = ShadowCastingMode.Off;
            fr.receiveShadows = false;
            effect = fr;
            return rig;
        }

        static readonly Vector3 BezelAt = new(0.03f, 0.735f, 0.705f);
        static readonly Quaternion BezelRot = Quaternion.Euler(-18f, 0f, 0f);
        const float RadioWidth = 0.26f;

        // ───────────────────────────── meshes ─────────────────────────────

        sealed class Meshes { public Mesh Cabin, Bang, StandIn; }

        static Meshes BuildMeshes()
        {
            AssetDatabase.DeleteAsset(MeshPath);
            var m = new Meshes { Cabin = CabinMesh(), Bang = BangMesh(), StandIn = StandInMesh() };
            AssetDatabase.CreateAsset(m.Cabin, MeshPath);
            AssetDatabase.AddObjectToAsset(m.Bang, MeshPath);
            AssetDatabase.AddObjectToAsset(m.StandIn, MeshPath);
            AssetDatabase.ImportAsset(MeshPath);
            return m;
        }

        /// <summary>Flat-shaded boxes and rings in palette swatches (cells left to right, bottom row first).</summary>
        sealed class MeshKit
        {
            readonly List<Vector3> _v = new();
            readonly List<Vector3> _n = new();
            readonly List<Vector2> _uv = new();
            readonly List<int> _tri = new();

            static Vector2 Cell(int c) => new((c % 8 + 0.5f) / 8f, (c / 8 + 0.5f) / 4f);

            void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d, int cell)
            {
                var n = Vector3.Cross(b - a, c - a).normalized;
                int i = _v.Count;
                _v.Add(a); _v.Add(b); _v.Add(c); _v.Add(d);
                for (int k = 0; k < 4; k++) { _n.Add(n); _uv.Add(Cell(cell)); }
                _tri.Add(i); _tri.Add(i + 1); _tri.Add(i + 2);
                _tri.Add(i); _tri.Add(i + 2); _tri.Add(i + 3);
            }

            public void Box(Vector3 centre, Vector3 size, Quaternion rot, int cell)
            {
                var h = size * 0.5f;
                Vector3 P(float x, float y, float z) => centre + rot * new Vector3(x * h.x, y * h.y, z * h.z);
                Face(P(-1, -1, -1), P(-1, 1, -1), P(1, 1, -1), P(1, -1, -1), cell); // -Z
                Face(P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1), P(-1, -1, 1), cell);     // +Z
                Face(P(-1, -1, 1), P(-1, 1, 1), P(-1, 1, -1), P(-1, -1, -1), cell); // -X
                Face(P(1, -1, -1), P(1, 1, -1), P(1, 1, 1), P(1, -1, 1), cell);     // +X
                Face(P(-1, 1, -1), P(-1, 1, 1), P(1, 1, 1), P(1, 1, -1), cell);     // +Y
                Face(P(-1, -1, 1), P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), cell); // -Y
            }

            /// <summary>A box from a to b (its long axis), w x t across.</summary>
            public void Beam(Vector3 a, Vector3 b, float w, float t, int cell)
            {
                var d = b - a;
                Box((a + b) * 0.5f, new Vector3(w, t, d.magnitude), Quaternion.LookRotation(d), cell);
            }

            public void Ring(Vector3 centre, Quaternion rot, float radius, float tube, int segments, int sides, int cell)
            {
                for (int s = 0; s < segments; s++)
                for (int k = 0; k < sides; k++)
                {
                    Vector3 P(int si, int ki)
                    {
                        float a = si * Mathf.PI * 2f / segments, b = ki * Mathf.PI * 2f / sides;
                        var dir = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                        return centre + rot * (dir * (radius + tube * Mathf.Cos(b)) + new Vector3(0f, 0f, tube * Mathf.Sin(b)));
                    }
                    Face(P(s, k), P(s + 1, k), P(s + 1, k + 1), P(s, k + 1), cell);
                }
            }

            public Mesh Build(string name)
            {
                var m = new Mesh { name = name };
                m.SetVertices(_v);
                m.SetNormals(_n);
                m.SetUVs(0, _uv);
                m.SetTriangles(_tri, 0);
                m.RecalculateBounds();
                return m;
            }
        }

        const int CellDash = 14, CellDark = 27, CellBlack = 31, CellSeat = 11, CellRed = 7, CellGrey = 9;

        static Mesh CabinMesh()
        {
            var k = new MeshKit();
            var id = Quaternion.identity;
            // Dashboard (low, so the road and the squirrel stay in view), its top and the brow over the gauges.
            k.Box(new Vector3(0f, 0.73f, 0.96f), new Vector3(1.76f, 0.22f, 0.5f), id, CellDash);
            k.Box(new Vector3(0f, 0.85f, 1.06f), new Vector3(1.72f, 0.03f, 0.42f), Quaternion.Euler(6f, 0f, 0f), CellDark);
            k.Box(new Vector3(-0.38f, 0.865f, 0.78f), new Vector3(0.34f, 0.04f, 0.14f), id, CellDark);
            // Under the dash: the firewall, the floor, both doors (so nothing opens onto the road at the sides).
            k.Box(new Vector3(0f, 0.4f, 1.0f), new Vector3(1.76f, 0.44f, 0.05f), id, CellBlack);
            k.Box(new Vector3(0f, 0.2f, 0.4f), new Vector3(1.86f, 0.05f, 1.9f), id, CellBlack);
            k.Box(new Vector3(-0.92f, 0.55f, 0.35f), new Vector3(0.06f, 0.72f, 1.7f), id, CellSeat);
            k.Box(new Vector3(0.92f, 0.55f, 0.35f), new Vector3(0.06f, 0.72f, 1.7f), id, CellSeat);
            k.Box(new Vector3(-0.87f, 0.9f, 0.3f), new Vector3(0.08f, 0.06f, 1.3f), id, CellDark);
            k.Box(new Vector3(0.87f, 0.9f, 0.3f), new Vector3(0.08f, 0.06f, 1.3f), id, CellDark);
            // The radio's bezel and two knobs, centre console under it (the LCD sits just in front of the bezel).
            k.Box(BezelAt, new Vector3(0.34f, 0.1f, 0.03f), BezelRot, CellBlack);
            k.Box(BezelAt + BezelRot * new Vector3(-0.145f, -0.032f, -0.02f), new Vector3(0.03f, 0.03f, 0.03f), BezelRot, CellGrey);
            k.Box(BezelAt + BezelRot * new Vector3(0.145f, -0.032f, -0.02f), new Vector3(0.03f, 0.03f, 0.03f), BezelRot, CellGrey);
            k.Box(new Vector3(0.03f, 0.45f, 0.55f), new Vector3(0.3f, 0.36f, 0.5f), id, CellDark);
            // The hood out front, red, falling away from the windscreen.
            var hoodA = new Vector3(0f, 0.84f, 1.18f);
            var hoodB = new Vector3(0f, 0.64f, 1.78f);
            k.Box((hoodA + hoodB) * 0.5f, new Vector3(1.66f, 0.06f, Vector3.Distance(hoodA, hoodB)), Quaternion.LookRotation(hoodB - hoodA), CellRed);
            // Steering column, wheel and spokes (low and leaning toward the dash: only its top shows ahead).
            var wheelAt = new Vector3(-0.38f, 0.77f, 0.55f);
            var wheelRot = Quaternion.Euler(30f, 0f, 0f);
            k.Beam(new Vector3(-0.38f, 0.68f, 0.76f), wheelAt, 0.05f, 0.05f, CellBlack);
            k.Ring(wheelAt, wheelRot, 0.17f, 0.019f, 20, 6, CellBlack);
            k.Box(wheelAt, new Vector3(0.08f, 0.06f, 0.04f), wheelRot, CellDash);
            k.Beam(wheelAt, wheelAt + wheelRot * new Vector3(-0.16f, -0.02f, 0f), 0.03f, 0.018f, CellBlack);
            k.Beam(wheelAt, wheelAt + wheelRot * new Vector3(0.16f, -0.02f, 0f), 0.03f, 0.018f, CellBlack);
            k.Beam(wheelAt, wheelAt + wheelRot * new Vector3(0f, -0.16f, 0f), 0.03f, 0.018f, CellBlack);
            // Windscreen frame: A-pillars, the header, the mirror.
            k.Beam(new Vector3(-0.85f, 0.85f, 1.14f), new Vector3(-0.76f, 1.38f, 0.5f), 0.07f, 0.07f, CellDash);
            k.Beam(new Vector3(0.85f, 0.85f, 1.14f), new Vector3(0.76f, 1.38f, 0.5f), 0.07f, 0.07f, CellDash);
            k.Box(new Vector3(0f, 1.38f, 0.52f), new Vector3(1.56f, 0.07f, 0.16f), Quaternion.Euler(12f, 0f, 0f), CellDash);
            k.Beam(new Vector3(0.02f, 1.36f, 0.56f), new Vector3(0.02f, 1.31f, 0.56f), 0.02f, 0.02f, CellBlack);
            k.Box(new Vector3(0.02f, 1.285f, 0.555f), new Vector3(0.2f, 0.05f, 0.02f), Quaternion.Euler(0f, -8f, 0f), CellBlack);
            // The passenger seat.
            k.Box(new Vector3(0.45f, 0.85f, -0.12f), new Vector3(0.5f, 0.7f, 0.12f), Quaternion.Euler(-8f, 0f, 0f), CellSeat);
            k.Box(new Vector3(0.45f, 1.28f, -0.16f), new Vector3(0.26f, 0.16f, 0.1f), id, CellSeat);
            k.Box(new Vector3(0.45f, 0.45f, 0.15f), new Vector3(0.52f, 0.14f, 0.5f), id, CellSeat);
            return k.Build("SM_Intro_Cabin");
        }

        static Mesh BangMesh()
        {
            var k = new MeshKit();
            k.Box(new Vector3(0f, 0.37f, 0f), new Vector3(0.17f, 0.4f, 0.08f), Quaternion.identity, 0);
            k.Box(new Vector3(0f, 0.07f, 0f), new Vector3(0.16f, 0.13f, 0.08f), Quaternion.identity, 0);
            return k.Build("SM_Intro_Bang");
        }

        /// <summary>The squirrel without the Zenthrall pack: a palette-swatch body, head, ears and a big tail (faces +Z).</summary>
        static Mesh StandInMesh()
        {
            var k = new MeshKit();
            var id = Quaternion.identity;
            k.Box(new Vector3(0f, 0.09f, 0f), new Vector3(0.11f, 0.1f, 0.19f), Quaternion.Euler(-12f, 0f, 0f), 16);
            k.Box(new Vector3(0f, 0.085f, 0.03f), new Vector3(0.08f, 0.07f, 0.12f), id, 25);
            k.Box(new Vector3(0f, 0.17f, 0.1f), new Vector3(0.09f, 0.085f, 0.09f), id, 16);
            k.Box(new Vector3(0f, 0.155f, 0.15f), new Vector3(0.05f, 0.04f, 0.04f), id, 25);
            k.Box(new Vector3(-0.03f, 0.225f, 0.09f), new Vector3(0.02f, 0.04f, 0.015f), id, 17);
            k.Box(new Vector3(0.03f, 0.225f, 0.09f), new Vector3(0.02f, 0.04f, 0.015f), id, 17);
            k.Box(new Vector3(-0.03f, 0.18f, 0.145f), new Vector3(0.015f, 0.015f, 0.01f), id, CellBlack);
            k.Box(new Vector3(0.03f, 0.18f, 0.145f), new Vector3(0.015f, 0.015f, 0.01f), id, CellBlack);
            k.Box(new Vector3(0f, 0.17f, -0.13f), new Vector3(0.09f, 0.22f, 0.07f), Quaternion.Euler(-20f, 0f, 0f), 17);
            k.Box(new Vector3(0f, 0.3f, -0.1f), new Vector3(0.1f, 0.09f, 0.1f), Quaternion.Euler(25f, 0f, 0f), 17);
            k.Box(new Vector3(-0.03f, 0.02f, 0.06f), new Vector3(0.025f, 0.04f, 0.03f), id, 17);
            k.Box(new Vector3(0.03f, 0.02f, 0.06f), new Vector3(0.025f, 0.04f, 0.03f), id, 17);
            return k.Build("SM_Intro_SquirrelStandIn");
        }

        // ───────────────────────────── the route ─────────────────────────────

        static float SmoothStep(float a, float b, float t) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, t));

        /// <summary>
        /// The car at time t: cruise at 8.7 m/s, brake to 4 m/s over 10.3-11.0 s as the squirrel freezes, then a Hermite
        /// swerve right (11 s to the cut, 1 s) that leaves the lane at 4 m/s and hits the kerb tree nose-first at 6 m/s
        /// on the cut (owner playtest 2026-11-22: it used to creep the last half second). Pitch dives under braking,
        /// roll leans out.
        /// </summary>
        static void Route(float t, out Vector3 pos, out float yaw, out float pitch, out float roll)
        {
            float z11 = DriveZ(11f); // 94 m
            pitch = 1.8f * Mathf.Sin(Mathf.PI * Mathf.Clamp01((t - BrakeStart) / 1.2f));
            roll = 0f;
            if (t <= 11f)
            {
                pos = new Vector3(LaneX, RoadY, DriveZ(t));
                yaw = 0f;
                return;
            }
            float s = Mathf.Clamp01((t - 11f) / SwerveSeconds);
            var p0 = new Vector2(LaneX, z11);
            var m0 = new Vector2(0f, BrakeTo * SwerveSeconds);
            var p1 = new Vector2(SwerveEnd.x, z11 + SwerveEnd.y);
            float yr = SwerveYaw * Mathf.Deg2Rad;
            var m1 = new Vector2(Mathf.Sin(yr), Mathf.Cos(yr)) * (SwerveLen * SwerveSeconds);
            float s2 = s * s, s3 = s2 * s;
            var p = (2 * s3 - 3 * s2 + 1) * p0 + (s3 - 2 * s2 + s) * m0 + (-2 * s3 + 3 * s2) * p1 + (s3 - s2) * m1;
            var d = (6 * s2 - 6 * s) * p0 + (3 * s2 - 4 * s + 1) * m0 + (-6 * s2 + 6 * s) * p1 + (3 * s2 - 2 * s) * m1;
            pos = new Vector3(p.x, RoadY, p.y);
            yaw = Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg;
            roll = 3f * Mathf.Sin(Mathf.PI * s);
        }

        /// <summary>The car's distance down the street before the swerve: cruise, then a 4.2 m/s� stop to 4 m/s.</summary>
        static float DriveZ(float t)
        {
            float a = (Cruise - BrakeTo) / (BrakeEnd - BrakeStart);
            if (t <= BrakeStart) return Cruise * t;
            float u = Mathf.Min(t, BrakeEnd) - BrakeStart;
            float z = Cruise * BrakeStart + Cruise * u - 0.5f * a * u * u;
            return t <= BrakeEnd ? z : z + BrakeTo * (t - BrakeEnd);
        }

        /// <summary>The driver's head (local to the car): road rumble, the glance at the radio, the swerve's swing and shake.</summary>
        static Vector3 HeadEuler(float t)
        {
            float glance = SmoothStep(2.6f, 3.2f, t) * (1f - SmoothStep(6.6f, 7.4f, t));
            float swerve = SmoothStep(11f, 11.6f, t);
            float pitch = 3f + 16f * glance + 2f * SmoothStep(IntroBeats.SquirrelStart, IntroBeats.SquirrelStart + 0.4f, t) * (1f - swerve) - 4f * SmoothStep(IntroBeats.CutTime - 0.4f, IntroBeats.CutTime, t);
            float yaw = 21f * glance + HeadSwerveYaw * swerve;
            float roll = -5f * swerve;
            pitch += 0.25f * Mathf.Sin(2f * Mathf.PI * 3.1f * t) + 0.15f * Mathf.Sin(2f * Mathf.PI * 5.3f * t + 1f);
            yaw += 0.15f * Mathf.Sin(2f * Mathf.PI * 2.3f * t);
            float shake = (1.2f * SmoothStep(11f, 11.3f, t) + 1.8f * SmoothStep(IntroBeats.CutTime - 0.3f, IntroBeats.CutTime, t)) * (t < IntroBeats.CutTime ? 1f : 0f);
            pitch += shake * Mathf.Sin(2f * Mathf.PI * 11f * t);
            yaw += shake * 0.7f * Mathf.Sin(2f * Mathf.PI * 9f * t + 2f);
            return new Vector3(pitch, yaw, roll);
        }

        const float HeadlightOn = 70f, HeadlightPitch = 5f, HeadPoolAhead = 9.5f, HeadPoolLift = 0.1f;
        static readonly Vector3 HeadPoolSize = new(5.5f, 14f, 1f);

        /// <summary>The headlight flickers out in the last frames as the car meets the tree, never a beat before it.</summary>
        static float HeadlightIntensity(float t)
        {
            float die = SmoothStep(IntroBeats.CutTime - 0.1f, IntroBeats.CutTime - 0.02f, t);
            float flicker = 0.75f + 0.25f * Mathf.Sin(2f * Mathf.PI * 17f * t);
            return Mathf.Lerp(HeadlightOn, 0f, die) * (die > 0f && die < 1f ? flicker : 1f);
        }

        static float Fov(float t) =>
            Mathf.Lerp(Mathf.Lerp(62f, 38f, SmoothStep(IntroBeats.SquirrelStart + 0.05f, IntroBeats.SquirrelStart + 0.45f, t)), 68f, SmoothStep(10.9f, 11.3f, t));

        static void Squirrel(float t, out Vector3 pos, out float yaw, out float bang)
        {
            // A quick dart off the kerb into the lane (0.42 s), a turn to face the car, then the "!" (owner playtest 2026-11-27).
            float run = SmoothStep(IntroBeats.SquirrelStart, IntroBeats.SquirrelStart + 0.42f, t);
            float x = Mathf.Lerp(SquirrelStartX, SquirrelStopX, 1f - (1f - run) * (1f - run));
            float y = Mathf.Lerp(RoadY, KerbY, Mathf.InverseLerp(4.65f, 4.95f, x));
            pos = new Vector3(x, y, SquirrelZ);
            yaw = Mathf.Lerp(-90f, -180f, SmoothStep(IntroBeats.SquirrelStart + 0.3f, IntroBeats.SquirrelStart + 0.45f, t)) + 0f;
            // "!" pops at the alert (SurpriseStart): overshoot, settle, hold.
            float u = t - IntroBeats.SurpriseStart;
            bang = u < 0f ? 0f : u < 0.1f ? Mathf.Lerp(0f, 1.35f, u / 0.1f) : u < 0.22f ? Mathf.Lerp(1.35f, 0.9f, (u - 0.1f) / 0.12f)
                : u < 0.3f ? Mathf.Lerp(0.9f, 1f, (u - 0.22f) / 0.08f) : 1f;
        }

        // ───────────────────────────── the timeline ─────────────────────────────

        static TimelineAsset BuildTimeline()
        {
            AssetDatabase.DeleteAsset(TimelinePath);
            var tl = ScriptableObject.CreateInstance<TimelineAsset>();
            AssetDatabase.CreateAsset(tl, TimelinePath);
            tl.editorSettings.frameRate = 30;

            var car = new AnimationClip { name = "AN_Intro_Car" };
            Curve(car, "Car", typeof(Transform), "m_LocalPosition.x", t => { Route(t, out var p, out _, out _, out _); return p.x; });
            Curve(car, "Car", typeof(Transform), "m_LocalPosition.y", t => { Route(t, out var p, out _, out _, out _); return p.y; });
            Curve(car, "Car", typeof(Transform), "m_LocalPosition.z", t => { Route(t, out var p, out _, out _, out _); return p.z; });
            Curve(car, "Car", typeof(Transform), "localEulerAnglesRaw.x", t => { Route(t, out _, out _, out float pi, out _); return pi; });
            Curve(car, "Car", typeof(Transform), "localEulerAnglesRaw.y", t => { Route(t, out _, out float y, out _, out _); return y; });
            Curve(car, "Car", typeof(Transform), "localEulerAnglesRaw.z", t => { Route(t, out _, out _, out _, out float r); return r; });
            Curve(car, "Car/Head", typeof(Transform), "localEulerAnglesRaw.x", t => HeadEuler(t).x);
            Curve(car, "Car/Head", typeof(Transform), "localEulerAnglesRaw.y", t => HeadEuler(t).y);
            Curve(car, "Car/Head", typeof(Transform), "localEulerAnglesRaw.z", t => HeadEuler(t).z);
            Curve(car, "Car/Head/Main Camera", typeof(Camera), "field of view", Fov);
            Curve(car, "Car/Cabin/Headlight", typeof(Light), "m_Intensity", HeadlightIntensity);
            Curve(car, "HeadlightPool", typeof(Transform), "m_LocalPosition.x", t => { Route(t, out var p, out float y, out _, out _); return p.x + Mathf.Sin(y * Mathf.Deg2Rad) * HeadPoolAhead; });
            Curve(car, "HeadlightPool", typeof(Transform), "m_LocalPosition.y", t => RoadY + HeadPoolLift);
            Curve(car, "HeadlightPool", typeof(Transform), "m_LocalPosition.z", t => { Route(t, out var p, out float y, out _, out _); return p.z + Mathf.Cos(y * Mathf.Deg2Rad) * HeadPoolAhead; });
            Curve(car, "HeadlightPool", typeof(Transform), "localEulerAnglesRaw.x", t => 90f);
            Curve(car, "HeadlightPool", typeof(Transform), "localEulerAnglesRaw.y", t => { Route(t, out _, out float y, out _, out _); return y; });
            Curve(car, "HeadlightPool", typeof(Transform), "m_LocalScale.x", t => HeadPoolSize.x * HeadlightIntensity(t) / HeadlightOn);
            Curve(car, "HeadlightPool", typeof(Transform), "m_LocalScale.y", t => HeadPoolSize.y * HeadlightIntensity(t) / HeadlightOn);
            Curve(car, "HeadlightPool", typeof(Transform), "m_LocalScale.z", t => 1f);
            AddTrack(tl, "Car", car);

            var sq = new AnimationClip { name = "AN_Intro_Squirrel" };
            Curve(sq, "Body", typeof(Transform), "m_LocalPosition.x", t => { Squirrel(t, out var p, out _, out _); return p.x; });
            Curve(sq, "Body", typeof(Transform), "m_LocalPosition.y", t => { Squirrel(t, out var p, out _, out _); return p.y; });
            Curve(sq, "Body", typeof(Transform), "m_LocalPosition.z", t => { Squirrel(t, out var p, out _, out _); return p.z; });
            Curve(sq, "Body", typeof(Transform), "localEulerAnglesRaw.y", t => { Squirrel(t, out _, out float y, out _); return y; });
            foreach (var axis in new[] { "x", "y", "z" })
                Curve(sq, "Body/Bang", typeof(Transform), "m_LocalScale." + axis, t => { Squirrel(t, out _, out _, out float b); return b; }, 60f);
            AddTrack(tl, "Squirrel", sq);

            EditorUtility.SetDirty(tl);
            AssetDatabase.SaveAssets();
            return tl;
        }

        static void AddTrack(TimelineAsset tl, string name, AnimationClip clip)
        {
            AssetDatabase.AddObjectToAsset(clip, tl);
            var track = tl.CreateTrack<AnimationTrack>(null, name);
            track.trackOffset = TrackOffset.ApplyTransformOffsets;
            var tc = track.CreateClip(clip);
            tc.start = 0;
            tc.duration = ClipLength;
            tc.displayName = name;
            if (tc.asset is AnimationPlayableAsset a) a.removeStartOffset = false;
        }

        /// <summary>The animated part of the intro: nothing of the street shows after the cut.</summary>
        const float ClipLength = IntroBeats.CutTime + 0.1f;

        /// <summary>
        /// Samples f over the visible ride at <paramref name="hz"/> with finite-difference tangents, then drops every key
        /// the curve through its kept neighbours already matches (to 0.001), so flat and straight stretches cost nothing.
        /// </summary>
        static void Curve(AnimationClip clip, string path, Type type, string prop, Func<float, float> f, float hz = SampleHz)
        {
            int n = Mathf.CeilToInt(ClipLength * hz);
            var keys = new List<Keyframe>(n + 1);
            float dt = 1f / hz;
            for (int i = 0; i <= n; i++)
            {
                float t = Mathf.Min(i * dt, ClipLength);
                float d = (f(Mathf.Min(t + dt * 0.5f, ClipLength)) - f(Mathf.Max(t - dt * 0.5f, 0f))) / dt;
                keys.Add(new Keyframe(t, f(t), d, d));
            }
            var kept = new List<Keyframe> { keys[0] };
            for (int i = 1; i < keys.Count - 1; i++)
            {
                var a = kept[kept.Count - 1];
                var probe = new AnimationCurve(a, keys[i + 1]);
                bool redundant = true;
                for (int j = IndexOf(keys, a.time) + 1; j <= i; j++)
                    if (Mathf.Abs(probe.Evaluate(keys[j].time) - keys[j].value) > 0.001f) { redundant = false; break; }
                if (!redundant) kept.Add(keys[i]);
            }
            kept.Add(keys[keys.Count - 1]);
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(path, type, prop), new AnimationCurve(kept.ToArray()));
        }

        static int IndexOf(List<Keyframe> keys, float time)
        {
            for (int i = 0; i < keys.Count; i++) if (Mathf.Approximately(keys[i].time, time)) return i;
            return 0;
        }

        // ───────────────────────────── UI and helpers ─────────────────────────────

        static PanelSettings IntroPanel()
        {
            var ps = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelPath);
            if (ps == null)
            {
                ps = ScriptableObject.CreateInstance<PanelSettings>();
                AssetDatabase.CreateAsset(ps, PanelPath);
            }
            ps.themeStyleSheet = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(ThemePath);
            ps.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            ps.referenceResolution = new Vector2Int(1280, 720);
            ps.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            ps.match = 1f;
            ps.sortingOrder = 50; // over the Graveyard's UI while the white fades into the yard
            EditorUtility.SetDirty(ps);
            return ps;
        }

        static void SetRefs(Object target, params (string field, Object value)[] refs)
        {
            var so = new SerializedObject(target);
            foreach (var (field, value) in refs)
            {
                var p = so.FindProperty(field);
                if (p == null) throw new InvalidOperationException($"[Intro] {target.GetType().Name} has no field {field}");
                p.objectReferenceValue = value;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void EnsureFolder(string parent, string name)
        {
            if (!AssetDatabase.IsValidFolder(parent + "/" + name)) AssetDatabase.CreateFolder(parent, name);
        }
    }
}
