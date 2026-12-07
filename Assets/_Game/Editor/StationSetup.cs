using System.Collections.Generic;
using System.IO;
using GraveyardShift.Core.Audio;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Stations;
using UnityEditor;
using UnityEngine;

namespace GraveyardShift.EditorTools
{
    /// <summary>
    /// The crafting stations' sites in the yard (piece 3), built by the scene builder under the yard's Decor root the
    /// smelter's way. Every station is:
    ///   &lt;Name&gt;Pad  the build site, with the <see cref="Station"/> and a box collider over the whole site, so the plot
    ///              grid skips its cells from night 1, built or not (grave spots never move when it is bought). What you
    ///              see is PadSlab: the workshop's KayKit floor tile, flattened.
    ///   Body       hidden until built: its look (Visual) and its collider, which lies inside the pad's.
    ///   anchors    on the pad, so the summon's scaling never moves them: Intake (where input is set down, in front of
    ///              the body), Mouth (where input flies in and outputs come out), Output (the drop, off the intake),
    ///              ChimneyTop for a timed station's smoke, WorkSpot0.. for a worked one's workers.
    /// The kiln (Task 3), the sawmill and the nail press (Task 6) are built here; the smelter and the bench have their own setups.
    /// </summary>
    public static class StationSetup
    {
        const string MaterialDir = "Assets/_Game/Art/Materials/Stations";
        const string PaletteMaterial = "Assets/_Game/Art/Materials/M_Toon_Palette.mat";
        const string FloorModel = "PF_Dungeon_Floor_Tile_Large";
        const float PadTop = 0.12f;

        /// <summary>A station's site: where its pad goes and where its body and anchors sit on it (pad-local).</summary>
        public struct Layout
        {
            public string name;
            public Vector3 padSize;
            public Vector3 bodyAt;        // pad-local, on the pad's top
            public Vector3 bodySize;      // the body's collider (centred over bodyAt, standing on the pad)
            public Vector3 intakeAt;      // pad-local, on the pad's top
            public float intakeRadius;
            public Vector3 mouthAt;
            public Vector3 outputAt;      // pad-local, y 0 is the lawn
            public Vector3[] workSpots;   // pad-local, on the pad's top: where a worked station's workers stand (null for a timed one)
        }

        // ───────────────────────────── the kiln ─────────────────────────────

        /// <summary>
        /// The kiln's pad (my call for the first station; Task 6 places the others): north-east beside the smelter's pad,
        /// west of it, between the lantern avenue's east posts (x 2.6; the nearest at z 11.97) and the smelter pad (x
        /// 4.98..7.9, z 12.6..16.9). Pad x 3.0..4.6, z 9.4..13.0. Grown by the generator's decor clearance (0.9 m) it
        /// reaches x 5.5, short of the grave at (6.6, 10) (footprint x 5.55..7.65), and x 2.1, clear of the plots at
        /// x 0; so no yard plot moves (YardPlotsArePinned unchanged). The body (a 1.3 m squat dome) stands at the pad's
        /// north end, z 11.55..12.85, its mouth facing south; the intake (radius 0.9) is in front of it at (3.8, 10.6),
        /// 7.0 m from the deposit point, outside Portal Pull's widest reach. Charcoal drops at (5.0, 11.5) on the lawn
        /// east of the pad (it was (4.95, 12.2), 0.21 m clear of the smelter's intake: Task 4 moved it): off both intakes, the smelter's pad and the grave south-east of it.
        /// </summary>
        public static readonly Layout Kiln = new()
        {
            name = "Kiln",
            padSize = new Vector3(1.6f, 0.16f, 3.6f),
            bodyAt = new Vector3(0f, PadTop, 1.0f),
            bodySize = new Vector3(KilnDome, 1.0f, KilnDome),
            intakeAt = new Vector3(0f, PadTop, -0.6f),
            intakeRadius = 0.9f,
            mouthAt = new Vector3(0f, PadTop + KilnMouthY, 1.0f - KilnDome * 0.5f - 0.05f),
            outputAt = new Vector3(1.2f, 0f, 0.3f), // (5.0, 11.5): about 2.3 m from the smelter's intake, 1.5 m from the kiln's own
        };

        const float KilnDome = 1.3f;     // the dome's footprint (and the body collider's width and depth)
        const float KilnMouthY = 0.3f;   // the mouth's centre above the pad
        static readonly Vector3 KilnChimney = new(0.25f, 0f, 0.2f); // body-local x, z of the chimney
        const float KilnChimneyTop = 1.3f;

        public static Station BuildKiln(Vector3 position, float yaw, Transform parent)
        {
            var def = AssetDatabase.LoadAssetAtPath<StationDef>("Assets/_Game/Data/Stations/Station_Kiln.asset");
            if (def == null) Debug.LogWarning("[StationSetup] Station_Kiln is missing: run Create Default Content."); // loc-ok
            var l = Kiln;
            var station = Build(l, position, yaw, parent, def, BuildKilnVisual, out var body, out var anchors);
            var chimneyTop = Anchor(station.transform, "ChimneyTop", l.bodyAt + new Vector3(KilnChimney.x, KilnChimneyTop + 0.02f, KilnChimney.z));
            var vfx = NecroVfx.Smelter(body.transform, chimneyTop.position, anchors.mouth.position); // the smelter's smoke and embers

            var so = new SerializedObject(station);
            var glow = body.transform.Find("Visual/MouthGlow").GetComponent<Renderer>();
            SetArray(so.FindProperty("mouthGlow"), new Object[] { glow });
            so.FindProperty("coldMaterial").objectReferenceValue = null; // cold: hidden, the dark mouth shows
            so.FindProperty("hotMaterial").objectReferenceValue = SmelterSetup.HotMouth();
            so.FindProperty("smoke").objectReferenceValue = vfx.Smoke;
            so.FindProperty("burst").objectReferenceValue = vfx.Embers;
            so.FindProperty("intakeSound").intValue = (int)SoundId.Bellows;
            so.FindProperty("outputSound").intValue = (int)SoundId.LootPopsOut;
            so.ApplyModifiedPropertiesWithoutUndo();
            return station;
        }

        /// <summary>
        /// The kiln's greybox: a squat stone dome on a low drum from palette toon primitives, a dark mouth on its south
        /// face with an orange plate shown only while it burns (the smelter's hot palette copy), and a short chimney.
        /// No colliders (the body's box is the one), no light.
        /// </summary>
        public static void BuildKilnVisual(Transform v)
        {
            var stone = FlatMaterial("M_Toon_Kiln_Stone", new Color(0.43f, 0.41f, 0.47f));
            var dark = FlatMaterial("M_Toon_Kiln_Mouth", new Color(0.09f, 0.08f, 0.1f));
            float r = KilnDome * 0.5f;
            Prim(v, "Drum", PrimitiveType.Cylinder, new Vector3(0f, 0.15f, 0f), new Vector3(KilnDome, 0.15f, KilnDome), stone);
            Prim(v, "Dome", PrimitiveType.Sphere, new Vector3(0f, 0.3f, 0f), new Vector3(KilnDome * 0.95f, 1.1f, KilnDome * 0.95f), stone);
            // The mouth: a dark block standing out of the dome's south face, the glow plate just in front of it.
            float front = -r - 0.02f; // just proud of the dome's face
            Prim(v, "Mouth", PrimitiveType.Cube, new Vector3(0f, KilnMouthY, front + 0.1f), new Vector3(0.44f, 0.36f, 0.2f), dark);
            var plate = Prim(v, "MouthGlow", PrimitiveType.Cube, new Vector3(0f, KilnMouthY - 0.02f, front - 0.005f), new Vector3(0.32f, 0.24f, 0.01f), SmelterSetup.HotMouth());
            var pr = plate.GetComponent<MeshRenderer>();
            pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            pr.enabled = false; // until it burns
            float h = KilnChimneyTop - 0.6f;
            Prim(v, "Chimney", PrimitiveType.Cylinder, new Vector3(KilnChimney.x, 0.6f + h * 0.5f, KilnChimney.z), new Vector3(0.24f, h * 0.5f, 0.24f), stone);
        }

        // ───────────────────────────── the sawmill and the nail press ─────────────────────────────

        const float WorkedPadDepth = 3.0f;

        /// <summary>
        /// The sawmill's pad (Task 6), on the lawn east of the lantern avenue in the yard's south, the kiln's mirror:
        /// x 3.0..4.6 (the avenue's posts stand at x 2.6; grown by the 0.9 m decor clearance the pad stops at x 5.5, short
        /// of the (6.6, -2) and (6.6, -6) plots, whose footprints start at 5.55), z -4.5..-1.5. The saw table stands at the
        /// pad's north end with its blade facing south; the intake is in front of it and the two work spots flank the
        /// table's front; the plank bundles drop on the lawn east of the pad at (5.0, -2.7).
        /// </summary>
        public static readonly Layout Sawmill = new()
        {
            name = "Sawmill",
            padSize = new Vector3(1.6f, 0.16f, WorkedPadDepth),
            bodyAt = new Vector3(0f, PadTop, 0.8f),
            bodySize = new Vector3(1.4f, 0.9f, 0.8f),
            intakeAt = new Vector3(0f, PadTop, -0.55f),
            intakeRadius = 0.9f,
            mouthAt = new Vector3(0f, PadTop + 0.8f, 0.8f),
            outputAt = new Vector3(1.2f, 0f, 0.3f),
            workSpots = new[] { new Vector3(-0.35f, PadTop, 0.05f), new Vector3(0.35f, PadTop, 0.05f) },
        };

        /// <summary>The nail press's pad (Task 6): south of the sawmill's with a 1.2 m gap, z -8.7..-5.7, the same x. Nail kegs drop at (5.0, -6.9).</summary>
        public static readonly Layout NailPress = new()
        {
            name = "NailPress",
            padSize = new Vector3(1.6f, 0.16f, WorkedPadDepth),
            bodyAt = new Vector3(0f, PadTop, 0.8f),
            bodySize = new Vector3(1.0f, 1.0f, 0.7f),
            intakeAt = new Vector3(0f, PadTop, -0.55f),
            intakeRadius = 0.9f,
            mouthAt = new Vector3(0f, PadTop + 0.8f, 0.8f),
            outputAt = new Vector3(1.2f, 0f, 0.3f),
            workSpots = new[] { new Vector3(-0.35f, PadTop, 0.05f), new Vector3(0.35f, PadTop, 0.05f) },
        };

        public static Station BuildSawmill(Vector3 position, float yaw, Transform parent)
        {
            var def = AssetDatabase.LoadAssetAtPath<StationDef>("Assets/_Game/Data/Stations/Station_Sawmill.asset");
            if (def == null) Debug.LogWarning("[StationSetup] Station_Sawmill is missing: run Create Default Content."); // loc-ok
            var station = Build(Sawmill, position, yaw, parent, def, BuildSawmillVisual, out var body, out var anchors);
            var vfx = NecroVfx.Bench(body.transform, anchors.mouth.position, new Vector2(1.0f, 0.4f)); // sawdust while worked, a puff per bundle
            var so = new SerializedObject(station);
            so.FindProperty("smoke").objectReferenceValue = vfx.Dust;
            so.FindProperty("burst").objectReferenceValue = vfx.Puff;
            so.FindProperty("intakeSound").intValue = (int)SoundId.LandWood;
            so.FindProperty("outputSound").intValue = (int)SoundId.LootPopsOut;
            so.ApplyModifiedPropertiesWithoutUndo();
            return station;
        }

        public static Station BuildNailPress(Vector3 position, float yaw, Transform parent)
        {
            var def = AssetDatabase.LoadAssetAtPath<StationDef>("Assets/_Game/Data/Stations/Station_NailPress.asset");
            if (def == null) Debug.LogWarning("[StationSetup] Station_NailPress is missing: run Create Default Content."); // loc-ok
            var station = Build(NailPress, position, yaw, parent, def, BuildNailPressVisual, out var body, out var anchors);
            var sparks = NecroVfx.Sparks(body.transform, anchors.mouth.position); // a burst of sparks per keg of nails
            var so = new SerializedObject(station);
            so.FindProperty("burst").objectReferenceValue = sparks;
            so.FindProperty("intakeSound").intValue = (int)SoundId.LandMetal;
            so.FindProperty("outputSound").intValue = (int)SoundId.LootPopsOut;
            so.ApplyModifiedPropertiesWithoutUndo();
            return station;
        }

        /// <summary>The sawmill's greybox: a plank table on four legs with a steel blade disc standing in a slot, and a log waiting beside it. No colliders.</summary>
        public static void BuildSawmillVisual(Transform v)
        {
            var wood = FlatMaterial("M_Toon_Sawmill_Wood", new Color(0.5f, 0.34f, 0.2f));
            var dark = FlatMaterial("M_Toon_Sawmill_Dark", new Color(0.27f, 0.19f, 0.13f));
            var steel = FlatMaterial("M_Toon_Station_Steel", new Color(0.62f, 0.64f, 0.7f));
            Prim(v, "Top", PrimitiveType.Cube, new Vector3(0f, 0.4f, 0f), new Vector3(1.3f, 0.1f, 0.7f), wood);
            foreach (var sx in new[] { -1f, 1f })
                foreach (var sz in new[] { -1f, 1f })
                    Prim(v, "Leg", PrimitiveType.Cube, new Vector3(sx * 0.55f, 0.18f, sz * 0.27f), new Vector3(0.1f, 0.36f, 0.1f), dark);
            Prim(v, "Arbor", PrimitiveType.Cube, new Vector3(0f, 0.3f, 0f), new Vector3(0.14f, 0.2f, 0.5f), dark);
            // The blade: a thin disc facing along z, half of it above the table.
            var blade = Prim(v, "Blade", PrimitiveType.Cylinder, new Vector3(0f, 0.55f, 0f), new Vector3(0.7f, 0.015f, 0.7f), steel);
            blade.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            // A log on the table's left, waiting to be cut (it lies along x).
            var log = Prim(v, "Log", PrimitiveType.Cylinder, new Vector3(-0.42f, 0.55f, 0f), new Vector3(0.16f, 0.25f, 0.16f), wood);
            log.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
        }

        /// <summary>The nail press's greybox: an anvil block on a stone base with a frame, a press head over it and a lever with a ball grip. No colliders.</summary>
        public static void BuildNailPressVisual(Transform v)
        {
            var iron = FlatMaterial("M_Toon_Press_Iron", new Color(0.24f, 0.24f, 0.29f));
            var steel = FlatMaterial("M_Toon_Station_Steel", new Color(0.62f, 0.64f, 0.7f));
            var wood = FlatMaterial("M_Toon_Sawmill_Wood", new Color(0.5f, 0.34f, 0.2f));
            Prim(v, "Base", PrimitiveType.Cube, new Vector3(0f, 0.2f, 0f), new Vector3(0.8f, 0.4f, 0.55f), iron);
            Prim(v, "Waist", PrimitiveType.Cube, new Vector3(0f, 0.5f, 0f), new Vector3(0.36f, 0.2f, 0.3f), iron);
            Prim(v, "Anvil", PrimitiveType.Cube, new Vector3(0f, 0.66f, 0f), new Vector3(0.7f, 0.13f, 0.3f), steel);
            foreach (var sx in new[] { -1f, 1f })
                Prim(v, "Post", PrimitiveType.Cube, new Vector3(sx * 0.36f, 0.6f, 0.2f), new Vector3(0.09f, 0.95f, 0.09f), iron);
            Prim(v, "Beam", PrimitiveType.Cube, new Vector3(0f, 0.97f, 0.2f), new Vector3(0.82f, 0.1f, 0.12f), iron);
            Prim(v, "Rod", PrimitiveType.Cube, new Vector3(0f, 0.85f, 0.2f), new Vector3(0.07f, 0.2f, 0.07f), steel);
            Prim(v, "Head", PrimitiveType.Cube, new Vector3(0f, 0.78f, 0.05f), new Vector3(0.26f, 0.1f, 0.2f), steel);
            var lever = Prim(v, "Lever", PrimitiveType.Cylinder, new Vector3(0.5f, 1.05f, 0.2f), new Vector3(0.05f, 0.3f, 0.05f), wood);
            lever.transform.localRotation = Quaternion.Euler(0f, 0f, -35f);
            Prim(v, "LeverGrip", PrimitiveType.Sphere, new Vector3(0.67f, 1.3f, 0.2f), Vector3.one * 0.12f, wood);
        }

        // ───────────────────────────── any station ─────────────────────────────

        public struct Anchors
        {
            public Transform intake, mouth, output;
        }

        /// <summary>
        /// The pad (collider, slab, the <see cref="Station"/>), the hidden body with its collider and the look
        /// <paramref name="visual"/> builds under body/Visual (body-local, its base on the pad), and the anchors; wires
        /// the def, the anchors, the intake radius and the summon material.
        /// </summary>
        /// <remarks>
        /// Piece 4 map (Task 9): the pad stands on its layout spot (<paramref name="position"/>, world) under
        /// <paramref name="parent"/>, its front (the intake, pad-local -Z) facing the spot's <paramref name="yaw"/>.
        /// </remarks>
        public static Station Build(Layout l, Vector3 position, float yaw, Transform parent, StationDef def, System.Action<Transform> visual,
            out GameObject body, out Anchors anchors)
        {
            var pad = new GameObject(l.name + "Pad");
            pad.transform.SetParent(parent, false);
            pad.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw + 180f, 0f));
            var col = pad.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, PadTop - l.padSize.y * 0.5f, 0f);
            col.size = l.padSize;
            BuildPadSlab(pad.transform, l.padSize);

            body = new GameObject("Body");
            body.transform.SetParent(pad.transform, false);
            body.transform.localPosition = l.bodyAt;
            var box = body.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, l.bodySize.y * 0.5f, 0f);
            box.size = l.bodySize;
            var v = new GameObject("Visual").transform;
            v.SetParent(body.transform, false);
            visual?.Invoke(v);

            anchors = new Anchors
            {
                intake = Anchor(pad.transform, "Intake", l.intakeAt),
                mouth = Anchor(pad.transform, "Mouth", l.mouthAt),
                output = Anchor(pad.transform, "Output", l.outputAt),
            };

            Transform[] spots = null;
            if (l.workSpots != null)
            {
                spots = new Transform[l.workSpots.Length];
                for (int i = 0; i < spots.Length; i++) spots[i] = Anchor(pad.transform, "WorkSpot" + i, l.workSpots[i]);
            }

            var station = pad.AddComponent<Station>();
            var so = new SerializedObject(station);
            if (spots != null) SetArray(so.FindProperty("workSpots"), spots);
            so.FindProperty("def").objectReferenceValue = def;
            so.FindProperty("body").objectReferenceValue = body;
            so.FindProperty("intake").objectReferenceValue = anchors.intake;
            so.FindProperty("mouth").objectReferenceValue = anchors.mouth;
            so.FindProperty("output").objectReferenceValue = anchors.output;
            so.FindProperty("intakeRadius").floatValue = l.intakeRadius;
            so.FindProperty("summonMaterial").objectReferenceValue = GreyboxSetup.SummonMaterial();
            so.ApplyModifiedPropertiesWithoutUndo();

            body.SetActive(false); // until built (the Station summons it)
            return station;
        }

        static void SetArray(SerializedProperty p, IReadOnlyList<Object> items)
        {
            p.arraySize = items.Count;
            for (int i = 0; i < items.Count; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = items[i];
        }

        /// <summary>The pad you see: the workshop's KayKit floor tile, scaled to the pad's footprint and flattened, its top at PadTop. No collider.</summary>
        static void BuildPadSlab(Transform pad, Vector3 size)
        {
            var slab = YardDressing.Nest(FloorModel, pad, Vector3.zero, 0f, Vector3.one, "PadSlab");
            foreach (var c in slab.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
            var b = YardDressing.LocalBounds(pad.gameObject, slab);
            slab.transform.localScale = new Vector3(size.x / b.size.x, Mathf.Min(1f, 0.2f / Mathf.Max(0.01f, b.size.y)), size.z / b.size.z);
            b = YardDressing.LocalBounds(pad.gameObject, slab);
            slab.transform.localPosition -= new Vector3(b.center.x, b.max.y - PadTop, b.center.z);
        }

        static Transform Anchor(Transform parent, string name, Vector3 local)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = local;
            return t;
        }

        static GameObject Prim(Transform parent, string name, PrimitiveType type, Vector3 pos, Vector3 scale, Material m)
        {
            var g = GameObject.CreatePrimitive(type);
            g.name = name;
            Object.DestroyImmediate(g.GetComponent<Collider>());
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localScale = scale;
            g.GetComponent<Renderer>().sharedMaterial = m;
            return g;
        }

        /// <summary>A copy of the shared toon palette tinted flat (no emission): the stations' greybox stone.</summary>
        static Material FlatMaterial(string name, Color tint)
        {
            Directory.CreateDirectory(MaterialDir);
            string path = $"{MaterialDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(AssetDatabase.LoadAssetAtPath<Material>(PaletteMaterial));
                AssetDatabase.CreateAsset(m, path);
            }
            m.SetTexture("_BaseMap", Texture2D.whiteTexture); // the whole model is the tint, not a palette cell
            m.SetColor("_BaseColor", tint);
            m.SetColor("_EmissionColor", Color.black);
            EditorUtility.SetDirty(m);
            return m;
        }
    }
}
