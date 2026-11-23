using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace GraveyardShift.EditorTools
{
    /// <summary>
    /// The portal's wall as the front of a big crypt (owner's playtest, 2026-11-23: "Wall with portal should be the front
    /// wall of a big crypt/monument instead of just a wall"; kit-built, the owner's pick). A shallow mausoleum front on
    /// the north wall (the Waiting List district lies right behind it, so it can't be a deep building): a stone face
    /// with an opening fitted round the portal frame, a jamb-and-keystone surround, KayKit columns either side, a
    /// cornice, a low gable with a skull crest, and a tower at each end carrying a banner and a skull candle on top.
    /// Toon stone like the wall; no lights (the 60 fps floor): the candles are emissive.
    /// Built by <c>GreyboxSetup</c> after the portal, measuring the portal frame's renderers so it fits whatever portal
    /// model is in. Everything lives under the yard's <c>PortalCrypt</c>.
    /// </summary>
    public static class CryptFacade
    {
        /// <summary>Half the facade's width, towers not included (they sit inside the wall piers at x = ±10).</summary>
        public const float HalfWidth = 6.6f;
        public const float Depth = 1.0f, Height = 10.6f, TowerHeight = 12.4f, GableRise = 2.6f;

        public static Transform Build(Transform yard, Transform portal, float yardL)
        {
            var root = new GameObject("PortalCrypt").transform;
            root.SetParent(yard, false);
            var body = Atmosphere.StoneMaterial("M_Toon_CryptFacade", "#3B3953");
            var trim = Atmosphere.StoneMaterial("M_Toon_CryptTrim", "#4C4A68");
            var cap = Atmosphere.StoneMaterial("M_Toon_WallCap", "#5C5A76");
            var recess = Atmosphere.StoneMaterial("M_Toon_CryptRecess", "#26252F");

            float face = yardL * 0.5f;       // the wall's front face
            float front = face - Depth;      // the facade's front face

            // The opening: round the portal frame (not its swirl, which spins inside it, nor the dais on the floor).
            var frame = FrameBounds(portal, yard);
            float xOpen = Mathf.Clamp(frame.size.x > 0.1f ? frame.extents.x + 0.15f : 3.4f, 2.5f, HalfWidth - 2.2f);
            float yOpen = Mathf.Clamp(frame.size.y > 0.1f ? frame.max.y + 0.2f : 6.8f, 4f, Height - 2.4f);

            // The face: either side of the opening, and over it. A dark recess behind fills the opening's edges.
            Box("FacadeLeft", root, new Vector3(-(HalfWidth + xOpen) * 0.5f, Height * 0.5f, face - Depth * 0.5f), new Vector3(HalfWidth - xOpen, Height, Depth), body, true);
            Box("FacadeRight", root, new Vector3((HalfWidth + xOpen) * 0.5f, Height * 0.5f, face - Depth * 0.5f), new Vector3(HalfWidth - xOpen, Height, Depth), body, true);
            Box("FacadeTop", root, new Vector3(0f, (yOpen + Height) * 0.5f, face - Depth * 0.5f), new Vector3(xOpen * 2f, Height - yOpen, Depth), body, true);
            Box("OpeningShadow", root, new Vector3(0f, yOpen * 0.5f, face - 0.05f), new Vector3(xOpen * 2f, yOpen, 0.1f), recess, false);
            Box("PlinthLeft", root, new Vector3(-(HalfWidth + xOpen) * 0.5f, 0.45f, face - Depth * 0.5f - 0.15f), new Vector3(HalfWidth - xOpen, 0.9f, Depth + 0.3f), recess, true);
            Box("PlinthRight", root, new Vector3((HalfWidth + xOpen) * 0.5f, 0.45f, face - Depth * 0.5f - 0.15f), new Vector3(HalfWidth - xOpen, 0.9f, Depth + 0.3f), recess, true);

            // The surround: jambs, a lintel and a keystone, standing a little proud of the face.
            for (int s = -1; s <= 1; s += 2)
                Box("Jamb", root, new Vector3(s * (xOpen + 0.25f), yOpen * 0.5f, front - 0.1f), new Vector3(0.5f, yOpen, 0.2f), trim, false);
            Box("Lintel", root, new Vector3(0f, yOpen + 0.3f, front - 0.12f), new Vector3(xOpen * 2f + 1f, 0.6f, 0.25f), trim, false);
            Box("Keystone", root, new Vector3(0f, yOpen + 0.45f, front - 0.2f), new Vector3(0.9f, 1.1f, 0.4f), cap, false);

            // Columns either side of the opening, on square bases, up to the entablature.
            float entablature = Height - 1.1f;
            float innerX = xOpen + 0.95f, outerX = HalfWidth - 0.65f;
            bool two = outerX - innerX >= 1.5f;
            foreach (float x in two ? new[] { -outerX, -innerX, innerX, outerX } : new[] { -innerX, innerX })
            {
                Box("ColumnBase", root, new Vector3(x, 0.35f, front - 0.5f), new Vector3(1.1f, 0.7f, 1.1f), trim, true);
                Column(root, new Vector3(x, 0.7f, front - 0.5f), entablature - 0.7f);
                // A skull candle at each column's foot (emissive: no light).
                var candle = YardDressing.Nest("PF_Skull_Candle", root, new Vector3(x, 0.7f, front - 1.15f), 180f, Vector3.one * 0.8f, "ColumnCandle");
                NoColliders(candle);
            }

            // Entablature and cornice across the columns, then the gable with its raking cornices and the crest.
            float entDepth = Depth + 1.1f;
            Box("Entablature", root, new Vector3(0f, entablature + 0.55f, face - entDepth * 0.5f), new Vector3(HalfWidth * 2f + 0.6f, 1.1f, entDepth), trim, true);
            Box("Cornice", root, new Vector3(0f, Height + 0.15f, face - (entDepth + 0.3f) * 0.5f), new Vector3(HalfWidth * 2f + 1.2f, 0.3f, entDepth + 0.3f), cap, false);
            float gableBase = Height + 0.3f;
            // Recessed behind the cornices, inside the facade's depth: its buried lower half never shows.
            Gable(root, new Vector3(0f, gableBase, face - Depth * 0.5f), HalfWidth + 0.4f, GableRise, Depth * 0.9f, body);
            float slope = Mathf.Atan2(GableRise, HalfWidth + 0.4f) * Mathf.Rad2Deg;
            float rake = Mathf.Sqrt(GableRise * GableRise + (HalfWidth + 0.4f) * (HalfWidth + 0.4f)) + 0.5f;
            for (int s = -1; s <= 1; s += 2)
            {
                var r = Box("RakingCornice", root, new Vector3(s * (HalfWidth + 0.4f) * 0.5f, gableBase + GableRise * 0.5f + 0.18f, face - (entDepth + 0.3f) * 0.5f),
                    new Vector3(rake, 0.3f, entDepth + 0.3f), cap, false);
                r.transform.localRotation = Quaternion.Euler(0f, 0f, -s * slope);
            }
            var skull = YardDressing.Nest("PF_Loot_Skull", root, Vector3.zero, 180f, Vector3.one, "CrestSkull");
            NoColliders(skull);
            FitHeight(skull, 1.5f);
            Place(skull, new Vector3(0f, gableBase + 0.25f, face - entDepth - 0.05f), root);

            // A tower at each end, its cap, a banner down its front and a skull candle on top.
            for (int s = -1; s <= 1; s += 2)
            {
                float x = s * (HalfWidth + 0.8f);
                Box("Tower", root, new Vector3(x, TowerHeight * 0.5f, face - (Depth + 0.8f) * 0.5f), new Vector3(1.6f, TowerHeight, Depth + 0.8f), body, true);
                Box("TowerPlinth", root, new Vector3(x, 0.5f, face - (Depth + 1.1f) * 0.5f), new Vector3(1.9f, 1f, Depth + 1.1f), recess, true);
                Box("TowerCap", root, new Vector3(x, TowerHeight + 0.2f, face - (Depth + 1.2f) * 0.5f), new Vector3(2.1f, 0.4f, Depth + 1.2f), cap, false);
                var top = YardDressing.Nest("PF_Skull_Candle", root, new Vector3(x, TowerHeight + 0.4f, face - (Depth + 0.8f) * 0.5f), 180f, Vector3.one * 1.4f, "TowerCandle");
                NoColliders(top);
                var banner = YardDressing.Nest("PF_Dungeon_Banner_Green", root, Vector3.zero, 0f, Vector3.one * 1.3f, "TowerBanner");
                NoColliders(banner);
                // Hung by its top just under the tower cap, against the tower's front (KayKit banners face -Z).
                var rs = banner.GetComponentsInChildren<Renderer>();
                if (rs.Length > 0)
                {
                    var b = rs[0].bounds;
                    foreach (var rr in rs) b.Encapsulate(rr.bounds);
                    float towerFront = root.TransformPoint(new Vector3(0f, 0f, face - (Depth + 0.8f))).z;
                    var at = root.TransformPoint(new Vector3(x, 0f, 0f));
                    banner.transform.position += new Vector3(at.x - b.center.x, root.TransformPoint(new Vector3(0f, TowerHeight - 0.5f, 0f)).y - b.max.y, towerFront - 0.04f - b.max.z);
                    foreach (var rr in rs) rr.shadowCastingMode = ShadowCastingMode.Off;
                }
            }
            return root;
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
            if (any) Debug.Log($"[CryptFacade] portal frame (yard space) {b.min} .. {b.max}");
            return any ? b : default;
        }

        static GameObject Box(string name, Transform parent, Vector3 localPos, Vector3 size, Material mat, bool collide)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            if (!collide) Object.DestroyImmediate(go.GetComponent<Collider>());
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.ContributeGI | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
            return go;
        }

        static void Column(Transform parent, Vector3 basePos, float height)
        {
            var col = YardDressing.Nest("PF_Dungeon_Pillar", parent, basePos, 0f, Vector3.one, "Column");
            FitHeight(col, height);
            Place(col, basePos, parent);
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

        static void NoColliders(GameObject go)
        {
            if (go == null) return;
            foreach (var c in go.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
        }

        /// <summary>
        /// The triangular gable from a plain cube: a diamond (the cube turned 45 degrees, flattened to the gable's rise),
        /// set into the facade so its lower half is buried in the entablature and only the triangle above the cornice
        /// shows. (A hand-made prism mesh rendered wrong in the review shots; the cube lights like every other block.)
        /// </summary>
        static void Gable(Transform parent, Vector3 baseCentre, float halfWidth, float rise, float depth, Material mat)
        {
            var pivot = new GameObject("Gable").transform;
            pivot.SetParent(parent, false);
            pivot.localPosition = baseCentre;
            pivot.localScale = new Vector3(1f, rise / halfWidth, 1f);
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = "GableStone";
            Object.DestroyImmediate(cube.GetComponent<Collider>());
            cube.transform.SetParent(pivot, false);
            cube.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            float side = halfWidth * Mathf.Sqrt(2f);
            cube.transform.localScale = new Vector3(side, side, depth);
            cube.GetComponent<MeshRenderer>().sharedMaterial = mat;
            GameObjectUtility.SetStaticEditorFlags(cube, StaticEditorFlags.BatchingStatic);
        }
    }
}
