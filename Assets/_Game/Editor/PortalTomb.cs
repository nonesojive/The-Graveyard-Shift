using System.Collections.Generic;
using GraveyardShift.Data;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace GraveyardShift.EditorTools
{
    /// <summary>
    /// The sealed tomb the portal burns in (map rework, 2026-12-10, greybox; it was CryptFacade, only a front on the yard's
    /// tall wall, which is gone). A solid block behind the portal, a porch over the drop spot carried by two hooded
    /// mourners, and chained doors at the back, straight ahead out of the crypt street's gate. Nobody gets in.
    /// <see cref="Build"/> makes the near parts and every collider in the yard core's frame (+Z is west in the world, +X
    /// north; the portal is at x 0); <see cref="Skyline"/> draws the hall, the roof and the mourners past the fog.
    /// </summary>
    public static class PortalTomb
    {
        /// <summary>Half the tomb's width, how far its hall runs back from its front face, and how far that face stands behind the portal's deposit point.</summary>
        public const float HalfWidth = 7f, Depth = 14.5f, FaceBehind = 3.5f;
        /// <summary>The porch's ceiling (over the portal's 10 m frame), the top of the eaves, the roof's ridge and the tallest spire.</summary>
        public const float Ceiling = 10.2f, Eaves = 11.45f, Ridge = 14.2f, SpireTop = 16.3f;
        /// <summary>A mourner's middle: out either side of the middle line, and in front of the deposit point; its plinth's half width.</summary>
        public const float MournerOut = 5.5f, MournerAhead = 3.2f, MournerHalf = 1.3f;
        const float PorchAhead = 4.8f;          // the porch roof's front edge, in front of the deposit point
        const float FrontDepth = 1f;            // the front's thickness round the portal's frame
        const float DoorHalf = 2.9f, DoorHeight = 6.4f;

        public static Transform Build(Transform yard, Transform portal, float yardL)
        {
            var root = QuarryGreybox.Child(yard, "PortalTomb", Vector3.zero, 0f);
            var mod = root.gameObject.AddComponent<Unity.AI.Navigation.NavMeshModifier>(); // no NavMesh on top of any of it
            mod.overrideArea = true;
            mod.area = UnityEngine.AI.NavMesh.GetAreaFromName("Not Walkable");

            var body = Atmosphere.StoneMaterial("M_Toon_CryptFacade", "#46435F");
            var trim = Atmosphere.StoneMaterial("M_Toon_CryptTrim", "#5A5780");
            var cap = Atmosphere.StoneMaterial("M_Toon_WallCap", "#5C5A76");
            var recess = Atmosphere.StoneMaterial("M_Toon_CryptRecess", "#26252F");
            var voidMat = Atmosphere.StoneMaterial("M_Toon_CryptVoid", "#15141C");
            var glow = OssuaryGreybox.Mana();

            float face = yardL * 0.5f, front = face - FrontDepth, back = face + Depth, mid = face + Depth * 0.5f;

            // The front round the portal's frame, with a dark void in the opening behind its ring.
            var frame = FrameBounds(portal, yard);
            float xOpen = Mathf.Clamp(frame.size.x > 0.1f ? frame.extents.x + 0.15f : 3.4f, 2.5f, 4.4f);
            float yOpen = Mathf.Clamp(frame.size.y > 0.1f ? frame.max.y + 0.2f : 6.8f, 4f, 8.2f);
            float side = (HalfWidth + xOpen) * 0.5f, sideW = HalfWidth - xOpen;
            for (int s = -1; s <= 1; s += 2)
            {
                Box("FacadeSide", root, new Vector3(s * side, Ceiling * 0.5f, face - FrontDepth * 0.5f), new Vector3(sideW, Ceiling, FrontDepth), body, true);
                Box("Plinth", root, new Vector3(s * side, 0.45f, face - FrontDepth * 0.5f - 0.15f), new Vector3(sideW, 0.9f, FrontDepth + 0.3f), recess, true);
                Box("OpeningReveal", root, new Vector3(s * (xOpen - 0.03f), yOpen * 0.5f, face - FrontDepth * 0.5f), new Vector3(0.06f, yOpen, FrontDepth - 0.02f), voidMat, false);
                Box("Jamb", root, new Vector3(s * (xOpen + 0.25f), yOpen * 0.5f, front - 0.1f), new Vector3(0.5f, yOpen, 0.2f), trim, false);
            }
            Box("FacadeTop", root, new Vector3(0f, (yOpen + Ceiling) * 0.5f, face - FrontDepth * 0.5f), new Vector3(xOpen * 2f, Ceiling - yOpen, FrontDepth), body, true);
            Box("OpeningShadow", root, new Vector3(0f, yOpen * 0.5f, face - 0.05f), new Vector3(xOpen * 2f, yOpen, 0.1f), voidMat, false);
            Box("OpeningRevealTop", root, new Vector3(0f, yOpen - 0.03f, face - FrontDepth * 0.5f), new Vector3(xOpen * 2f, 0.06f, FrontDepth - 0.02f), voidMat, false);
            Box("Lintel", root, new Vector3(0f, yOpen + 0.3f, front - 0.12f), new Vector3(xOpen * 2f + 1f, 0.6f, 0.25f), trim, false);
            Wash(root, "PortalSpillHalo", new Vector3(0f, yOpen * 0.45f, face - 0.11f), new Vector2(9f, 9f), GlowWash("M_GlowWash_PortalHalo", new Color(0.36f, 1f, 0.48f, 0.2f)));

            // The hall: one solid block (drawn by the skyline), a plinth, corner piers, slit windows with green behind them.
            Collider(root, "Hall", new Vector3(0f, Ceiling * 0.5f, mid), new Vector3(HalfWidth * 2f, Ceiling, Depth));
            Box("HallPlinth", root, new Vector3(0f, 0.5f, mid + 0.1f), new Vector3(HalfWidth * 2f + 0.3f, 1f, Depth + 0.2f), recess, true);
            for (int s = -1; s <= 1; s += 2)
            {
                foreach (float z in new[] { face + 0.4f, back - 0.4f })
                    Box("CornerPier", root, new Vector3(s * (HalfWidth - 0.4f), 5.85f, z), new Vector3(1.6f, 11.7f, 1.6f), trim, true);
                for (int k = 0; k < 3; k++)
                {
                    float z = face + 3.6f + 3.65f * k;
                    Box("SlitRecess", root, new Vector3(s * (HalfWidth + 0.02f), 5f, z), new Vector3(0.08f, 3.4f, 0.9f), recess, false);
                    Box("SlitPane", root, new Vector3(s * (HalfWidth + 0.06f), 5f, z), new Vector3(0.03f, 2.8f, 0.4f), glow, false);
                    if (k < 2) Box("Crack", root, new Vector3(s * (HalfWidth + 0.02f), 7.6f - 5.2f * k, z + 1.9f), new Vector3(0.05f, 1.6f, 0.07f), glow, false, Quaternion.Euler(28f * s, 0f, 0f));
                }
            }

            Mourners(root, portal.localPosition.z - MournerAhead, trim, recess, voidMat);
            Doors(root, back, trim, cap, recess, glow);

            // A stone skull in each gable.
            foreach (bool yardSide in new[] { true, false })
            {
                var skull = YardDressing.Nest("PF_Loot_Skull", root, Vector3.zero, yardSide ? 180f : 0f, Vector3.one, "GableSkull");
                if (skull == null) continue;
                foreach (var c in skull.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
                StoneTint(skull);
                FitHeight(skull, 1.6f);
                Place(skull, new Vector3(0f, Eaves + 0.1f, yardSide ? portal.localPosition.z - PorchAhead - 0.15f : back + 0.35f), root);
            }
            return root;
        }

        /// <summary>The mourners' plinths, the dark under their hoods and their colliders (the figures are on the skyline).</summary>
        static void Mourners(Transform root, float z, Material trim, Material recess, Material dark)
        {
            for (int s = -1; s <= 1; s += 2)
            {
                var m = new GameObject("Mourner").transform;
                m.SetParent(root, false);
                m.localPosition = new Vector3(s * MournerOut, 0f, z);
                Box("MournerPlinth", m, new Vector3(0f, 0.45f, 0f), new Vector3(MournerHalf * 2f, 0.9f, MournerHalf * 2f), recess, false);
                Box("MournerCapital", m, new Vector3(0f, Ceiling - 0.3f, 0f), new Vector3(2.2f, 0.6f, 2.2f), trim, false);
                Collider(m, "MournerBlock", new Vector3(0f, Ceiling * 0.5f, 0f), new Vector3(MournerHalf * 2f, Ceiling, MournerHalf * 2f));
                var turn = Quaternion.Euler(0f, Facing(s), 0f);
                Box("HoodShadow", m, turn * new Vector3(0f, 7.3f, 1.72f), new Vector3(1f, 1.35f, 0.35f), dark, false, turn * Quaternion.Euler(28f, 0f, 0f));
            }
        }

        /// <summary>A mourner's yaw in the core's frame (local -Z is out over the yard): half turned in toward the middle.</summary>
        static float Facing(int s) => 180f + s * 40f;

        /// <summary>The sealed doors at the back: two bulging leaves under a stone arch, chained and locked, green light in the seam.</summary>
        static void Doors(Transform root, float back, Material trim, Material cap, Material recess, Material glow)
        {
            var iron = Atmosphere.StoneMaterial("M_Toon_TombIron", "#453F55");
            var lockMat = Atmosphere.StoneMaterial("M_Toon_TombLock", "#7B7690");
            Collider(root, "DoorBlock", new Vector3(0f, 4f, back + 0.5f), new Vector3(7.8f, 8f, 1f));
            Box("DoorRecess", root, new Vector3(0f, DoorHeight * 0.5f, back + 0.03f), new Vector3(DoorHalf * 2f, DoorHeight, 0.1f), recess, false);
            for (int s = -1; s <= 1; s += 2)
            {
                var leaf = Quaternion.Euler(0f, s * 5f, 0f); // bulging outward at the seam
                Box("DoorLeaf", root, new Vector3(s * (DoorHalf * 0.5f + 0.07f), DoorHeight * 0.5f, back + 0.3f), new Vector3(DoorHalf - 0.05f, DoorHeight, 0.3f), iron, false, leaf);
                for (int k = 0; k < 3; k++)
                    Box("DoorBand", root, new Vector3(s * (DoorHalf * 0.5f + 0.07f), 1.1f + 2.1f * k, back + 0.45f), new Vector3(DoorHalf - 0.1f, 0.35f, 0.14f), recess, false, leaf);
                Box("DoorJamb", root, new Vector3(s * (DoorHalf + 0.45f), 3.5f, back + 0.45f), new Vector3(0.9f, 7f, 0.9f), trim, false);
                Box("ArchStone", root, new Vector3(s * 1.95f, 7.45f, back + 0.45f), new Vector3(4f, 0.95f, 0.9f), trim, false, Quaternion.Euler(0f, 0f, -s * 13f));
                Box("Lantern", root, new Vector3(s * 4.6f, 3.2f, back + 0.35f), new Vector3(0.35f, 0.5f, 0.35f), DistrictKit.Materials().lanternGlow, false);
                MineGreybox.Pool(root, new Vector3(s * 4.6f, 0.04f, back + 2f), 4f);
                Box("DoorCrack", root, new Vector3(s * 1.7f, 4.6f + s * 0.8f, back + 0.5f), new Vector3(0.07f, 1.3f, 0.06f), glow, false, Quaternion.Euler(0f, 0f, 35f * s));
                // Two chains a side, anchored in the jambs and drawn in to the lock.
                Chain(root, new Vector3(s * (DoorHalf + 0.4f), 5.6f, back + 0.75f), new Vector3(s * 0.5f, 3.5f, back + 0.85f), lockMat);
                Chain(root, new Vector3(s * (DoorHalf + 0.4f), 1.2f, back + 0.75f), new Vector3(s * 0.5f, 2.9f, back + 0.85f), lockMat);
            }
            Box("ArchKeystone", root, new Vector3(0f, 8f, back + 0.5f), new Vector3(1f, 1.3f, 1.1f), cap, false);
            Box("DoorSeam", root, new Vector3(0f, DoorHeight * 0.5f, back + 0.42f), new Vector3(0.16f, DoorHeight - 0.1f, 0.1f), glow, false);
            Box("Lock", root, new Vector3(0f, 3.1f, back + 0.9f), new Vector3(1.3f, 1.4f, 0.4f), lockMat, false);
            Box("Keyhole", root, new Vector3(0f, 3f, back + 1.11f), new Vector3(0.22f, 0.5f, 0.04f), recess, false);
            for (int s = -1; s <= 1; s += 2) Box("LockShackle", root, new Vector3(s * 0.42f, 4.1f, back + 0.9f), new Vector3(0.2f, 0.8f, 0.22f), lockMat, false);
            Box("LockShackleTop", root, new Vector3(0f, 4.5f, back + 0.9f), new Vector3(1.04f, 0.2f, 0.22f), lockMat, false);

            var spill = GameObject.CreatePrimitive(PrimitiveType.Quad);
            spill.name = "DoorGlow";
            Object.DestroyImmediate(spill.GetComponent<UnityEngine.Collider>());
            spill.transform.SetParent(root, false);
            spill.transform.localPosition = new Vector3(0f, 0.05f, back + 2.6f);
            spill.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            spill.transform.localScale = new Vector3(5f, 6f, 1f);
            var r = spill.GetComponent<MeshRenderer>();
            r.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Art/Atmosphere/M_GlowPool_Portal.mat");
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        static void Chain(Transform root, Vector3 a, Vector3 b, Material iron)
        {
            int n = Mathf.Max(2, Mathf.RoundToInt(Vector3.Distance(a, b) / 0.5f));
            var along = Quaternion.LookRotation(b - a, Vector3.forward);
            for (int k = 0; k < n; k++)
                Box("ChainLink", root, Vector3.Lerp(a, b, (k + 0.5f) / n), new Vector3(0.44f, 0.18f, 0.6f), iron, false, along * Quaternion.Euler(0f, 0f, k % 2 * 90f));
        }

        // ───────────── the skyline (world frame: +X toward the yard) ─────────────

        /// <summary>The tomb's hall, its roof and spires, and the mourners, drawn past the fog.</summary>
        internal static void Skyline(Transform root, MapLayout layout, Material hall, Material roof, Material pale)
        {
            var site = layout.Site("Portal");
            if (site == null) return;
            var at = site.position + new Vector3(-FaceBehind, 0f, 0f); // the front face's middle
            const float porch = FaceBehind + PorchAhead;

            var p = new MapBuilder.Parts();
            p.Box(new Vector3(-Depth * 0.5f, Ceiling * 0.5f, 0f), new Vector3(Depth, Ceiling, HalfWidth * 2f), Quaternion.identity);
            // The porch roof and the course under the eaves.
            p.Box(new Vector3((porch - Depth) * 0.5f, Ceiling + 0.5f, 0f), new Vector3(porch + Depth, 1f, HalfWidth * 2f + 0.2f), Quaternion.identity);
            // The gables.
            p.Prism(new Vector3(-Depth - 0.1f, Eaves - 0.3f, -HalfWidth), new Vector3(-Depth - 0.1f, Ridge - 0.3f, 0f), new Vector3(-Depth - 0.1f, Eaves - 0.3f, HalfWidth), new Vector3(porch + Depth, 0f, 0f));
            p.Build(root, "Silhouette_PortalTombHall", at, Quaternion.identity, hall);

            p = new MapBuilder.Parts();
            p.Box(new Vector3((porch - Depth) * 0.5f, Eaves - 0.12f, 0f), new Vector3(porch + Depth + 0.8f, 0.25f, HalfWidth * 2f + 1f), Quaternion.identity);
            const float run = HalfWidth + 0.5f, rise = Ridge - Eaves;
            for (int s = -1; s <= 1; s += 2)
                p.Box(new Vector3((porch - Depth) * 0.5f, Eaves + rise * 0.5f, s * run * 0.5f), new Vector3(porch + Depth + 0.8f, 0.35f, Mathf.Sqrt(run * run + rise * rise)),
                    Quaternion.Euler(s * Mathf.Atan2(rise, run) * Mathf.Rad2Deg, 0f, 0f));
            void Spire(float x, float z, float y, float top, float w)
            {
                p.Box(new Vector3(x, y + 0.35f, z), new Vector3(w, 0.9f, w), Quaternion.identity);
                p.Box(new Vector3(x, y + 0.9f, z), new Vector3(w * 1.3f, 0.2f, w * 1.3f), Quaternion.identity);
                p.Lathe(new[] { (w * 0.62f, y + 1f), (0f, top) }, 4, Matrix4x4.TRS(new Vector3(x, 0f, z), Quaternion.Euler(0f, 45f, 0f), Vector3.one));
            }
            Spire(porch - 0.6f, 0f, Ridge - 0.3f, SpireTop, 0.8f);
            Spire(-Depth + 0.6f, 0f, Ridge - 0.3f, SpireTop, 0.8f);
            for (int s = -1; s <= 1; s += 2)
            {
                Spire(porch - 0.9f, s * (HalfWidth - 0.4f), Eaves, 14f, 1.1f);
                Spire(-0.4f, s * (HalfWidth - 0.4f), Eaves + 0.2f, 14.6f, 1.4f);
                Spire(-Depth + 0.4f, s * (HalfWidth - 0.4f), Eaves + 0.2f, 14.6f, 1.4f);
            }
            p.Build(root, "Silhouette_PortalTomb", at, Quaternion.identity, roof);

            p = new MapBuilder.Parts();
            for (int s = -1; s <= 1; s += 2) Mourner(p, new Vector3(FaceBehind + MournerAhead, 0f, s * MournerOut), Quaternion.Euler(0f, MapBuilder.CoreRotation.eulerAngles.y + Facing(s), 0f));
            p.Build(root, "Silhouette_Mourners", at, Quaternion.identity, pale);
        }

        /// <summary>One hooded mourner on its plinth (local +Z its front): robe, bowed hood, hands folded on a sword, and the pillar at its back that carries the porch.</summary>
        static void Mourner(MapBuilder.Parts p, Vector3 at, Quaternion turn)
        {
            void Box(Vector3 c, Vector3 size, Quaternion rot) => p.Box(at + turn * c, size, turn * rot);
            void Limb(Vector3 a, Vector3 b, float w) => Box((a + b) * 0.5f, new Vector3(w, Vector3.Distance(a, b) + w * 0.5f, w), Quaternion.FromToRotation(Vector3.up, b - a));
            p.Lathe(new[] { (1.3f, 0.9f), (1.1f, 2.2f), (0.95f, 4.2f), (1.1f, 5.8f), (1.2f, 6.6f), (0.7f, 7.4f), (0f, 7.5f) }, 9, Matrix4x4.TRS(at, turn, new Vector3(1.05f, 1f, 0.9f)));
            Limb(new Vector3(-1.15f, 6.4f, 0f), new Vector3(1.15f, 6.4f, 0f), 1f); // the shoulders
            p.Lathe(new[] { (0.75f, 0f), (1f, 0.5f), (0.95f, 1.3f), (0.55f, 2f), (0f, 2.3f) }, 8, Matrix4x4.TRS(at + turn * new Vector3(0f, 6.7f, 0.4f), turn * Quaternion.Euler(28f, 0f, 0f), Vector3.one)); // the hood
            for (int s = -1; s <= 1; s += 2)
            {
                Limb(new Vector3(s * 1.25f, 6.2f, 0.1f), new Vector3(s * 1.05f, 4.9f, 0.75f), 0.75f);
                Limb(new Vector3(s * 1.05f, 4.9f, 0.75f), new Vector3(s * 0.15f, 4.5f, 1.25f), 0.6f);
            }
            Box(new Vector3(0f, 2.6f, 1.22f), new Vector3(0.45f, 3.5f, 0.14f), Quaternion.identity); // the sword, point down
            Box(new Vector3(0f, 4.15f, 1.22f), new Vector3(1.3f, 0.2f, 0.22f), Quaternion.identity);
            Box(new Vector3(0f, 5.4f, -0.75f), new Vector3(1.4f, 9.2f, 0.7f), Quaternion.identity); // the pillar
        }

        // ───────────── parts ─────────────

        static void Collider(Transform parent, string name, Vector3 at, Vector3 size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            go.AddComponent<BoxCollider>().size = size;
        }

        static void Box(string name, Transform parent, Vector3 at, Vector3 size, Material mat, bool collide, Quaternion? turn = null) =>
            QuarryGreybox.Box(parent, name, at, size, mat, collide, turn);

        /// <summary>An additive glow-decal material (the stairwell's GlowDecal shader) in one colour; alpha is its strength.</summary>
        static Material GlowWash(string name, Color c)
        {
            const string dir = "Assets/_Game/Art/Atmosphere";
            string path = $"{dir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(Shader.Find("GraveyardShift/GlowDecal"));
                AssetDatabase.CreateAsset(m, path);
            }
            m.SetColor("_Color", c);
            m.SetFloat("_Falloff", 1.6f);
            m.SetFloat("_Wobble", 0.04f);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>A glow-decal quad facing the yard (-z) at <paramref name="at"/> (root space).</summary>
        static void Wash(Transform root, string name, Vector3 at, Vector2 size, Material mat)
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            q.name = name;
            Object.DestroyImmediate(q.GetComponent<Collider>());
            q.transform.SetParent(root, false);
            q.transform.localPosition = at;
            q.transform.localScale = new Vector3(size.x, size.y, 1f);
            var r = q.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        /// <summary>
        /// The skull as carved stone, not loot (critic pass 19: the bone-white crest read as a giant pickup): its
        /// materials swapped for a copy tinted lavender-grey, so bone white means loot again.
        /// </summary>
        internal static void StoneTint(GameObject go)
        {
            if (go == null) return;
            const string path = "Assets/_Game/Art/Atmosphere/M_Toon_StoneSkull.mat";
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                var src = r.sharedMaterial;
                if (src == null) continue;
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (m == null)
                {
                    m = new Material(src);
                    AssetDatabase.CreateAsset(m, path);
                }
                m.CopyPropertiesFromMaterial(src);
                m.SetColor("_BaseColor", Atmosphere.H("#8C88B4"));
                if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", Color.black);
                EditorUtility.SetDirty(m);
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++) mats[i] = m;
                r.sharedMaterials = mats;
            }
        }

        /// <summary>The portal frame's bounds in the yard's space (its renderers, not the spinning swirl or the floor dais).</summary>
        static Bounds FrameBounds(Transform portal, Transform yard)
        {
            // PortalSetup names its parts Frame, Visual (the swirl), Logo and Dais; the opening fits the Frame.
            var art = portal.Find("PortalArt");
            var frame = art != null ? art.Find("Frame") : null;
            if (frame == null) return default;
            bool any = false;
            var b = new Bounds();
            foreach (var r in frame.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
                var wb = r.bounds;
                var lo = yard.InverseTransformPoint(wb.min);
                var hi = yard.InverseTransformPoint(wb.max);
                var lb = new Bounds((lo + hi) * 0.5f, new Vector3(Mathf.Abs(hi.x - lo.x), Mathf.Abs(hi.y - lo.y), Mathf.Abs(hi.z - lo.z)));
                if (!any) { b = lb; any = true; } else b.Encapsulate(lb);
            }
            if (any) Debug.Log($"[PortalTomb] portal frame (yard space) {b.min} .. {b.max}");
            return any ? b : default;
        }

        /// <summary>Scales a prefab so its renderers are <paramref name="height"/> tall (uniformly).</summary>
        static void FitHeight(GameObject go, float height)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return;
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            if (b.size.y < 0.01f) return;
            go.transform.localScale *= height / b.size.y;
        }

        /// <summary>Moves a prefab so the bottom-centre of its renderers sits at <paramref name="localBottom"/>.</summary>
        static void Place(GameObject go, Vector3 localBottom, Transform parent)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return;
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            var want = parent.TransformPoint(localBottom);
            go.transform.position += new Vector3(want.x - b.center.x, want.y - b.min.y, want.z - b.center.z);
        }
    }
}
