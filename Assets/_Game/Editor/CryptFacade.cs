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
        /// <summary>The towers' depth from the wall (critic pass 19: 1.8 m read as cut-out cards from the side).</summary>
        const float TowerDepth = 2.6f;
        /// <summary>The roof's rise over the hall (critic pass 19: 2.8 m hid it behind the front gable).</summary>
        const float RoofRise = 4.0f;
        /// <summary>
        /// How far the crypt's body runs back behind the wall (playtest 2026-11-23, second look: "it's still just a wall,
        /// you didn't build anything behind it"). It stands in the Waiting List district's east cell, which reserves it
        /// (<c>DistrictKit.WaitingList</c>) so no plot lands inside.
        /// </summary>
        public const float BodyDepth = 7f;
        /// <summary>The wall's thickness (GreyboxSetup.BuildWalls): the body starts behind it.</summary>
        const float WallThickness = 0.6f;

        public static Transform Build(Transform yard, Transform portal, float yardL)
        {
            var root = new GameObject("PortalCrypt").transform;
            root.SetParent(yard, false);
            // Critic pass 19 (2026-11-23): one value lighter than the north wall (#36344C), so the crypt steps forward.
            var body = Atmosphere.StoneMaterial("M_Toon_CryptFacade", "#46435F");
            var trim = Atmosphere.StoneMaterial("M_Toon_CryptTrim", "#5A5780");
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
            // The opening is a dark void round the ring (critic pass 19): near-black back and reveals lining its sides and top.
            var voidMat = Atmosphere.StoneMaterial("M_Toon_CryptVoid", "#15141C");
            Box("OpeningShadow", root, new Vector3(0f, yOpen * 0.5f, face - 0.05f), new Vector3(xOpen * 2f, yOpen, 0.1f), voidMat, false);
            for (int s = -1; s <= 1; s += 2)
                Box("OpeningReveal", root, new Vector3(s * (xOpen - 0.03f), yOpen * 0.5f, face - Depth * 0.5f), new Vector3(0.06f, yOpen, Depth - 0.02f), voidMat, false);
            Box("OpeningRevealTop", root, new Vector3(0f, yOpen - 0.03f, face - Depth * 0.5f), new Vector3(xOpen * 2f, 0.06f, Depth - 0.02f), voidMat, false);
            Box("PlinthLeft", root, new Vector3(-(HalfWidth + xOpen) * 0.5f, 0.45f, face - Depth * 0.5f - 0.15f), new Vector3(HalfWidth - xOpen, 0.9f, Depth + 0.3f), recess, true);
            Box("PlinthRight", root, new Vector3((HalfWidth + xOpen) * 0.5f, 0.45f, face - Depth * 0.5f - 0.15f), new Vector3(HalfWidth - xOpen, 0.9f, Depth + 0.3f), recess, true);

            // The surround: jambs, a lintel and a keystone, standing a little proud of the face.
            for (int s = -1; s <= 1; s += 2)
                Box("Jamb", root, new Vector3(s * (xOpen + 0.25f), yOpen * 0.5f, front - 0.1f), new Vector3(0.5f, yOpen, 0.2f), trim, false);
            Box("Lintel", root, new Vector3(0f, yOpen + 0.3f, front - 0.12f), new Vector3(xOpen * 2f + 1f, 0.6f, 0.25f), trim, false);
            Box("Keystone", root, new Vector3(0f, yOpen + 0.45f, front - 0.2f), new Vector3(0.9f, 1.1f, 0.4f), cap, false);

            // The portal lights its frame (critic pass 19): additive green washes on the jambs, under the lintel and a
            // soft disc on the void behind the ring. Decals, not lights.
            var spill = GlowWash("M_GlowWash_PortalGreen", new Color(0.36f, 1f, 0.48f, 0.36f));
            for (int s = -1; s <= 1; s += 2)
                Wash(root, "PortalSpillJamb", new Vector3(s * (xOpen + 0.25f), yOpen * 0.5f, front - 0.215f), new Vector2(1.4f, yOpen + 0.6f), spill);
            Wash(root, "PortalSpillLintel", new Vector3(0f, yOpen + 0.3f, front - 0.255f), new Vector2(xOpen * 2f + 1.4f, 1.2f), spill);
            var halo = GlowWash("M_GlowWash_PortalHalo", new Color(0.36f, 1f, 0.48f, 0.2f));
            Wash(root, "PortalSpillHalo", new Vector3(0f, yOpen * 0.45f, face - 0.11f), new Vector2(9f, 9f), halo);

            // Columns either side of the opening, on square bases, up to the entablature.
            float entablature = Height - 1.1f;
            float innerX = xOpen + 0.95f, outerX = HalfWidth - 0.65f;
            bool two = outerX - innerX >= 1.5f;
            foreach (float x in two ? new[] { -outerX, -innerX, innerX, outerX } : new[] { -innerX, innerX })
            {
                Box("ColumnBase", root, new Vector3(x, 0.35f, front - 0.5f), new Vector3(1.1f, 0.7f, 1.1f), trim, true);
                Column(root, new Vector3(x, 0.7f, front - 0.5f), entablature - 0.7f, trim);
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
            StoneTint(skull);
            FitHeight(skull, 1.5f);
            Place(skull, new Vector3(0f, gableBase + 0.25f, face - entDepth - 0.05f), root);

            // Mortar courses on the facade and the towers' fronts (critic pass 19: the faces were dead flat next to the
            // coursed north wall). Thin dark strips just off each face; many small static boxes, batched.
            var mortar = Atmosphere.StoneMaterial("M_Toon_CryptMortar", "#2E2C44");
            mortar.SetFloat("_OutlineWidth", 0f);
            for (int s = -1; s <= 1; s += 2)
            {
                Courses(root, s * (HalfWidth + xOpen) * 0.5f, HalfWidth - xOpen, 1.2f, entablature - 0.1f, front - 0.012f, mortar);
                Courses(root, s * (HalfWidth + 0.8f), 1.6f, 1.2f, TowerHeight - 0.3f, face - TowerDepth - 0.012f, mortar);
            }
            Courses(root, 0f, xOpen * 2f, yOpen + 0.7f, entablature - 0.1f, front - 0.012f, mortar);

            // Grime (critic re-check: the newest building looked clean next to the stained north wall): dark streaks run
            // down from under the entablature and the tower caps, and a moss band along the plinths' tops.
            // Re-check 2: soft tapered stains (alpha 0.3 on the front), on the faces the stair-top view really sees: the
            // entablature's front under the pediment cornice, and the towers' fronts either side of their banners.
            // Re-check 3: faint stains don't read at night from the front. A crisp opaque shadow line under the pediment
            // cornice and under each tower cap's overhang does.
            var rng = new System.Random(1931);
            var shadowBand = Atmosphere.StoneMaterial("M_Toon_CryptShadowBand", "#2E2C40");
            shadowBand.SetFloat("_OutlineWidth", 0f);
            Box("CorniceShadow", root, new Vector3(0f, Height - 0.175f, face - entDepth - 0.012f), new Vector3(HalfWidth * 2f + 0.6f, 0.35f, 0.02f), shadowBand, false);
            for (int s = -1; s <= 1; s += 2)
            {
                Box("TowerCapShadow", root, new Vector3(s * (HalfWidth + 0.8f), TowerHeight - 0.175f, face - TowerDepth - 0.012f), new Vector3(1.6f, 0.35f, 0.02f), shadowBand, false);
                Moss(root, rng, s * (HalfWidth + xOpen) * 0.5f, HalfWidth - xOpen, 0.9f, face - Depth - 0.31f, Vector3.back);
                Moss(root, rng, s * (HalfWidth + 0.8f), 1.9f, 1.0f, face - TowerDepth - 0.31f, Vector3.back);
            }

            Body(root, face, gableBase, body, cap, trim, recess);

            // A tower at each end, its cap, a banner down its front and a skull candle on top.
            for (int s = -1; s <= 1; s += 2)
            {
                float x = s * (HalfWidth + 0.8f);
                Box("Tower", root, new Vector3(x, TowerHeight * 0.5f, face - TowerDepth * 0.5f), new Vector3(1.6f, TowerHeight, TowerDepth), body, true);
                Box("TowerPlinth", root, new Vector3(x, 0.5f, face - (TowerDepth + 0.3f) * 0.5f), new Vector3(1.9f, 1f, TowerDepth + 0.3f), recess, true);
                Box("TowerCap", root, new Vector3(x, TowerHeight + 0.2f, face - (TowerDepth + 0.4f) * 0.5f), new Vector3(2.1f, 0.4f, TowerDepth + 0.4f), cap, false);
                // Re-check 2: the first view's frame ends just above the gable, so the skyline mark goes on the tower caps
                // (they show at the frame's top): a stone brazier with a green flame, and a soft green wash down the front.
                // Re-check 3: at the cap's front edge (more of it shows from the stair top), and its glow wash on the cap's
                // front face just under the bowl.
                var brazierAt = new Vector3(x, TowerHeight + 0.4f, face - TowerDepth + 0.5f);
                Brazier(root, brazierAt, cap);
                Wash(root, "BrazierWash", new Vector3(x, TowerHeight + 0.1f, face - TowerDepth - 0.42f), new Vector2(1.6f, 1.2f),
                    GlowWash("M_GlowWash_Brazier", new Color(0.36f, 1f, 0.48f, 0.3f)));
                var banner = YardDressing.Nest("PF_Dungeon_Banner_Green", root, Vector3.zero, 0f, Vector3.one * 1.3f, "TowerBanner");
                NoColliders(banner);
                // Hung by its top just under the tower cap, against the tower's front (KayKit banners face -Z).
                var rs = banner.GetComponentsInChildren<Renderer>();
                if (rs.Length > 0)
                {
                    var b = rs[0].bounds;
                    foreach (var rr in rs) b.Encapsulate(rr.bounds);
                    float towerFront = root.TransformPoint(new Vector3(0f, 0f, face - TowerDepth)).z;
                    var at = root.TransformPoint(new Vector3(x, 0f, 0f));
                    banner.transform.position += new Vector3(at.x - b.center.x, root.TransformPoint(new Vector3(0f, TowerHeight - 0.5f, 0f)).y - b.max.y, towerFront - 0.04f - b.max.z);
                    foreach (var rr in rs) rr.shadowCastingMode = ShadowCastingMode.Off;
                }
            }
            return root;
        }

        /// <summary>
        /// The crypt itself, behind the wall: a stone hall as wide as the front (towers included), <see cref="BodyDepth"/>
        /// deep, under a pitched roof that runs back from the front gable to a gable end at the back, with a plinth,
        /// corner piers and a sealed back door for whoever looks from the Waiting List. Seen from the yard, the roof
        /// rises behind the front gable, so the front reads as a building's face, not a wall.
        /// </summary>
        static void Body(Transform root, float face, float gableBase, Material body, Material cap, Material trim, Material recess)
        {
            var roof = Atmosphere.StoneMaterial("M_Toon_CryptRoof", "#35334C");
            var tiles = Atmosphere.StoneMaterial("M_Toon_CryptRoofTiles", "#2A2840");
            tiles.SetFloat("_OutlineWidth", 0f);
            var iron = Atmosphere.StoneMaterial("M_Toon_Iron", "#1E1D28");
            var glow = GlowStone("M_Toon_CryptGlow", new Color(0.42f, 1f, 0.54f));
            float half = HalfWidth + 1.6f;             // to the towers' outer faces
            float z0 = face + WallThickness;           // the wall's back face
            float z1 = z0 + BodyDepth;                 // the hall's back wall
            float mid = (z0 + z1) * 0.5f;
            var hall = Atmosphere.StoneMaterial("M_Toon_CryptHall", "#55517A"); // re-check: one value up, the sides and back face away from the moon
            Box("CryptPlinth", root, new Vector3(0f, 0.5f, mid + 0.15f), new Vector3(half * 2f + 0.4f, 1f, BodyDepth + 0.3f), recess, true);
            Box("CryptEaves", root, new Vector3(0f, Height + 0.15f, mid), new Vector3(half * 2f + 0.5f, 0.3f, BodyDepth + 0.5f), cap, false);
            // Corner piers at the back, like the towers at the front.
            for (int s = -1; s <= 1; s += 2)
            {
                Box("CryptPier", root, new Vector3(s * (half - 0.2f), (Height + 0.6f) * 0.5f, z1 - 0.2f), new Vector3(1.1f, Height + 0.6f, 1.1f), hall, true);
                Box("CryptPierCap", root, new Vector3(s * (half - 0.2f), Height + 0.75f, z1 - 0.2f), new Vector3(1.4f, 0.3f, 1.4f), cap, false);
            }

            // The roof (critic pass 19): steeper (it now shows over the front gable from the yard), lighter slate, an eave
            // overhang, tile courses down each slope and iron cresting along the ridge.
            float run = half + 0.65f, rise = RoofRise;
            float slope = Mathf.Atan2(rise, run) * Mathf.Rad2Deg;
            float slab = Mathf.Sqrt(run * run + rise * rise);
            float roofLen = BodyDepth + 0.8f;
            float ridgeY = gableBase + rise;
            for (int s = -1; s <= 1; s += 2)
            {
                var r = Box("CryptRoof", root, new Vector3(s * run * 0.5f, gableBase + rise * 0.5f, mid), new Vector3(slab, 0.35f, roofLen), roof, false);
                r.transform.localRotation = Quaternion.Euler(0f, 0f, -s * slope);
                // Tile courses: strips along the roof's length every 0.55 m down the slope, on the slab's top face.
                var down = new Vector2(s * run, -rise) / slab;      // along the slope, ridge to eave
                var up = new Vector2(s * rise, run) / slab;         // the slab's outward normal (x, y)
                for (float d = 0.5f; d < slab - 0.2f; d += 0.55f)
                {
                    var at = new Vector2(0f, ridgeY) + down * d + up * 0.2f;
                    var strip = Box("RoofTiles", root, new Vector3(at.x, at.y, mid), new Vector3(0.09f, 0.06f, roofLen - 0.1f), tiles, false);
                    strip.transform.localRotation = Quaternion.Euler(0f, 0f, -s * slope);
                }
            }
            Box("CryptRidge", root, new Vector3(0f, ridgeY + 0.05f, mid), new Vector3(0.5f, 0.35f, roofLen + 0.1f), cap, false);
            for (float z = mid - roofLen * 0.5f + 0.4f; z < mid + roofLen * 0.5f - 0.3f; z += 0.8f)
                Box("RidgeCresting", root, new Vector3(0f, ridgeY + 0.47f, z), new Vector3(0.06f, 0.5f, 0.06f), iron, false);
            Box("RidgeCrestingRail", root, new Vector3(0f, ridgeY + 0.3f, mid), new Vector3(0.05f, 0.05f, roofLen - 0.6f), iron, false);
            // The roof's inside (the gable ends close it): a filled diamond the length of the hall, under the slopes.
            Gable(root, new Vector3(0f, gableBase, mid), run - 0.15f, rise - 0.15f, roofLen - 0.2f, body);
            // Finials on the ridge's two ends.
            foreach (float z in new[] { mid - roofLen * 0.5f, mid + roofLen * 0.5f })
            {
                Box("FinialBase", root, new Vector3(0f, ridgeY + 0.35f, z), new Vector3(0.45f, 0.4f, 0.45f), cap, false);
                var f = Box("Finial", root, new Vector3(0f, ridgeY + 0.95f, z), new Vector3(0.3f, 0.8f, 0.3f), trim, false);
                f.transform.localRotation = Quaternion.Euler(0f, 45f, 0f);
            }

            // A bell-cote on the ridge, 2.5 m behind the front (critic pass 19: the crypt had no skyline), with a glowing
            // green slit in each face, a cap course and a cross-gabled cap, and a stone skull on top.
            float cz = z0 + 2.5f;
            Box("Cupola", root, new Vector3(0f, ridgeY + 1.35f, cz), new Vector3(2.4f, 3.9f, 2.4f), body, false); // re-check: a taller drum so it clears the gable from the stair top
            Box("CupolaCap", root, new Vector3(0f, ridgeY + 3.45f, cz), new Vector3(3.0f, 0.3f, 3.0f), cap, false);
            Box("CupolaSlitN", root, new Vector3(0f, ridgeY + 1.8f, cz - 1.22f), new Vector3(0.5f, 2.0f, 0.06f), glow, false);
            Box("CupolaSlitS", root, new Vector3(0f, ridgeY + 1.8f, cz + 1.22f), new Vector3(0.5f, 2.0f, 0.06f), glow, false);
            Box("CupolaSlitW", root, new Vector3(-1.22f, ridgeY + 1.8f, cz), new Vector3(0.06f, 2.0f, 0.5f), glow, false);
            Box("CupolaSlitE", root, new Vector3(1.22f, ridgeY + 1.8f, cz), new Vector3(0.06f, 2.0f, 0.5f), glow, false);
            Gable(root, new Vector3(0f, ridgeY + 3.6f, cz), 1.5f, 2.2f, 3.0f, roof);
            Gable(root, new Vector3(0f, ridgeY + 3.6f, cz), 1.5f, 2.2f, 3.0f, roof, 90f);
            var top = YardDressing.Nest("PF_Loot_Skull", root, Vector3.zero, 180f, Vector3.one, "CupolaSkull");
            NoColliders(top);
            StoneTint(top);
            FitHeight(top, 0.7f);
            Place(top, new Vector3(0f, ridgeY + 5.75f, cz), root);

            // The sides (critic pass 19: a black box from the side): three stepped buttresses each, and a tall lancet
            // window between each pair with a glowing green pane.
            float[] bz = { z0 + 1.0f, mid, z1 - 1.0f };
            for (int s = -1; s <= 1; s += 2)
            {
                foreach (float z in bz)
                {
                    Box("Buttress", root, new Vector3(s * (half + 0.45f), 4f, z), new Vector3(0.9f, 8f, 1.2f), hall, true);
                    Box("ButtressFoot", root, new Vector3(s * (half + 0.65f), 1f, z), new Vector3(1.3f, 2f, 1.6f), recess, true);
                    Box("ButtressCap", root, new Vector3(s * (half + 0.45f), 8.1f, z), new Vector3(1.1f, 0.25f, 1.4f), cap, false);
                }
                for (int i = 0; i < 2; i++)
                {
                    float z = (bz[i] + bz[i + 1]) * 0.5f;
                    Box("LancetRecess", root, new Vector3(s * (half + 0.02f), 5.3f, z), new Vector3(0.08f, 2.6f, 0.8f), recess, false);
                    Box("LancetPane", root, new Vector3(s * (half + 0.065f), 5.3f, z), new Vector3(0.02f, 2.2f, 0.45f), glow, false);
                    Box("LancetSill", root, new Vector3(s * (half + 0.12f), 3.95f, z), new Vector3(0.24f, 0.12f, 1.0f), cap, false);
                }
            }

            // Grime and moss on the sides and back too (critic re-check: the hall still read clean from the Waiting List).
            var rng = new System.Random(4471);
            for (int s = -1; s <= 1; s += 2)
            {
                Grime(root, rng, mid, BodyDepth - 1.2f, Height - 0.05f, s * (half + 0.016f), s < 0 ? Vector3.left : Vector3.right, 4);
                Moss(root, rng, mid, BodyDepth + 0.2f, 1.0f, s * (half + 0.21f), s < 0 ? Vector3.left : Vector3.right);
            }
            Grime(root, rng, 0f, half * 2f - 1.6f, Height - 0.05f, z1 + 0.016f, Vector3.forward, 5);
            Moss(root, rng, 0f, half * 2f + 0.3f, 1.0f, z1 + 0.31f, Vector3.forward);

            // The back: a gable end, a sealed door with a lintel and a step, candles either side, for the Waiting List.
            Box("BackDoorRecess", root, new Vector3(0f, 1.6f, z1 + 0.02f), new Vector3(2.2f, 3.2f, 0.08f), recess, false);
            Box("BackDoorLintel", root, new Vector3(0f, 3.4f, z1 + 0.12f), new Vector3(3f, 0.45f, 0.3f), trim, false);
            for (int s = -1; s <= 1; s += 2)
            {
                Box("BackDoorJamb", root, new Vector3(s * 1.3f, 1.6f, z1 + 0.1f), new Vector3(0.4f, 3.2f, 0.25f), trim, false);
                var c = YardDressing.Nest("PF_Skull_Candle", root, new Vector3(s * 1.8f, 0f, z1 + 0.7f), 0f, Vector3.one * 1.4f, "BackDoorCandle");
                NoColliders(c);
            }
            Box("BackStep", root, new Vector3(0f, 0.15f, z1 + 0.5f), new Vector3(3.2f, 0.3f, 0.9f), recess, true);
            var crest = YardDressing.Nest("PF_Loot_Skull", root, Vector3.zero, 0f, Vector3.one, "BackCrestSkull");
            NoColliders(crest);
            StoneTint(crest);
            FitHeight(crest, 1.1f);
            Place(crest, new Vector3(0f, gableBase + 0.3f, z1 + 0.3f), root);
        }

        /// <summary>
        /// Rain streaks down a face: <paramref name="count"/> dark strips of hashed width and length hanging from
        /// <paramref name="yTop"/>, spread across a face <paramref name="width"/> wide centred on <paramref name="along"/>.
        /// <paramref name="normal"/> is the face's outward direction (back = the yard side, left/right = the hall's sides,
        /// forward = its back), and <paramref name="depth"/> its plane (z for back/forward, x for left/right).
        /// </summary>
        static void Grime(Transform root, System.Random rng, float along, float width, float yTop, float depth, Vector3 normal, int count,
            float maxLen = 99f, float alpha = -1f)
        {
            // Re-check 2: the opaque boxes read as slots. Now quads with a tapered stain texture (full at the top, fading
            // to nothing below), #23222F at alpha 0.35-0.5 (or the given alpha), alpha-blended, no outline.
            bool sideways = Mathf.Abs(normal.x) > 0.5f;
            var facing = Quaternion.LookRotation(-normal, Vector3.up); // a quad faces -Z: look along -normal
            for (int i = 0; i < count; i++)
            {
                float t = (i + 0.5f) / count - 0.5f + (float)(rng.NextDouble() - 0.5) * 0.6f / count;
                float w = 0.25f + (float)rng.NextDouble() * 0.35f, len = Mathf.Min(1.5f + (float)rng.NextDouble() * 2.5f, maxLen);
                float a = along + t * width;
                var pos = sideways ? new Vector3(depth, yTop - len * 0.5f, a) : new Vector3(a, yTop - len * 0.5f, depth);
                float al = alpha > 0f ? alpha : (rng.NextDouble() < 0.5 ? 0.35f : 0.5f);
                var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                q.name = "GrimeStreak";
                Object.DestroyImmediate(q.GetComponent<Collider>());
                q.transform.SetParent(root, false);
                q.transform.localPosition = pos;
                q.transform.localRotation = facing;
                q.transform.localScale = new Vector3(rng.NextDouble() < 0.5 ? w : -w, len, 1f);
                var r = q.GetComponent<MeshRenderer>();
                r.sharedMaterial = GrimeMaterial(al);
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
        }

        /// <summary>The crypt's stain material at one alpha (a few shared copies, so they batch).</summary>
        static Material GrimeMaterial(float alpha)
        {
            string path = $"Assets/_Game/Art/Atmosphere/M_CryptGrime_{Mathf.RoundToInt(alpha * 100)}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
                AssetDatabase.CreateAsset(m, path);
            }
            m.SetTexture("_BaseMap", GrimeTexture());
            var c = new Color(0x23 / 255f, 0x22 / 255f, 0x2F / 255f, alpha);
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent - 10;
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>A white stain with a tapered alpha: full under the top edge, narrowing and fading out at the bottom, soft sides.</summary>
        static Texture2D GrimeTexture()
        {
            const string path = "Assets/_Game/Art/Atmosphere/T_CryptGrime.png";
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (tex != null) return tex;
            const int w = 32, h = 128;
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float v = (y + 0.5f) / h;                                   // 1 at the top
                float half = 0.5f * Mathf.Lerp(0.3f, 1f, v);                // narrows toward the bottom
                float u = Mathf.Abs((x + 0.5f) / w - 0.5f);
                float side = Mathf.Clamp01((half - u) / 0.14f);
                float a = Mathf.Pow(v, 1.3f) * side * (0.85f + 0.15f * Mathf.PerlinNoise(x * 0.4f, y * 0.08f));
                t.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
            System.IO.File.WriteAllBytes(path, t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(path);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.alphaIsTransparency = true;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.mipmapEnabled = false;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>
        /// A stone brazier on a tower cap (re-check 2): a 0.5 m stem, a 0.9 x 0.5 x 0.9 m bowl in the cap stone and a
        /// 0.45 m green flame of three tilted glowing cubes. No light: the flame's emission blooms.
        /// </summary>
        static void Brazier(Transform root, Vector3 at, Material stone)
        {
            Box("BrazierFoot", root, at + new Vector3(0f, 0.08f, 0f), new Vector3(0.7f, 0.16f, 0.7f), stone, false);
            Box("BrazierStem", root, at + new Vector3(0f, 0.41f, 0f), new Vector3(0.3f, 0.5f, 0.3f), stone, false);
            Box("BrazierBowl", root, at + new Vector3(0f, 0.91f, 0f), new Vector3(0.9f, 0.5f, 0.9f), stone, false);
            // Re-check 3: a 0.8 m flame of five cubes at emission x5 (it has to clear the 0.8 bloom threshold from the
            // stair top), a pale core in a green outer, and an additive glow quad behind it facing the yard.
            var flame = GlowStone("M_Toon_BrazierFlame", Atmosphere.H("#6CFF8A"));
            flame.SetColor("_EmissionColor", Atmosphere.H("#6CFF8A") * 5f);
            EditorUtility.SetDirty(flame);
            var core = GlowStone("M_Toon_BrazierCore", Atmosphere.H("#A8FFB4"));
            core.SetColor("_EmissionColor", Atmosphere.H("#A8FFB4") * 5f);
            EditorUtility.SetDirty(core);
            var parts = new[]
            {
                (new Vector3(0f, 1.32f, 0f), 0.35f, new Vector3(15f, 30f, 10f), flame),
                (new Vector3(0.12f, 1.45f, -0.06f), 0.3f, new Vector3(-20f, 60f, 25f), flame),
                (new Vector3(-0.1f, 1.5f, 0.05f), 0.28f, new Vector3(30f, 10f, -15f), flame),
                (new Vector3(0.02f, 1.62f, 0f), 0.26f, new Vector3(-10f, 40f, 35f), core),
                (new Vector3(-0.04f, 1.86f, 0.03f), 0.22f, new Vector3(35f, 15f, -30f), flame),
            };
            foreach (var (p, s, e, m) in parts)
            {
                var c = Box("BrazierFlame", root, at + p, Vector3.one * s, m, false);
                c.transform.localRotation = Quaternion.Euler(e);
            }
            Wash(root, "BrazierHalo", at + new Vector3(0f, 1.6f, 0.25f), new Vector2(1.0f, 1.4f),
                GlowWash("M_GlowWash_BrazierHalo", new Color(0.36f, 1f, 0.48f, 0.35f)));
        }

        /// <summary>A ragged moss band along a plinth's top edge: a run of low boxes of hashed width and height.</summary>
        static void Moss(Transform root, System.Random rng, float along, float width, float y, float depth, Vector3 normal)
        {
            var m = Atmosphere.StoneMaterial("M_Toon_CryptMoss", "#3C4A38");
            m.SetFloat("_OutlineWidth", 0f);
            bool sideways = Mathf.Abs(normal.x) > 0.5f;
            float x = along - width * 0.5f + 0.1f, end = along + width * 0.5f - 0.1f;
            while (x < end)
            {
                float w = Mathf.Min(0.4f + (float)rng.NextDouble() * 0.9f, end - x);
                if (rng.NextDouble() < 0.75)
                {
                    float h = 0.08f + (float)rng.NextDouble() * 0.22f;
                    var pos = sideways ? new Vector3(depth, y + h * 0.5f - 0.04f, x + w * 0.5f) : new Vector3(x + w * 0.5f, y + h * 0.5f - 0.04f, depth);
                    var size = sideways ? new Vector3(0.1f, h, w) : new Vector3(w, h, 0.1f);
                    Box("Moss", root, pos, size, m, false);
                }
                x += w;
            }
        }

        /// <summary>Mortar courses: a dark strip every 0.6 m across a face <paramref name="width"/> wide centred on x, from y0 to y1, at depth z.</summary>
        static void Courses(Transform root, float x, float width, float y0, float y1, float z, Material mortar)
        {
            for (float y = y0; y < y1; y += 0.6f)
                Box("Mortar", root, new Vector3(x, y, z), new Vector3(width - 0.1f, 0.035f, 0.02f), mortar, false);
        }

        /// <summary>A Toon material that glows (emission is its own colour): the crypt's green windows and slits.</summary>
        static Material GlowStone(string name, Color c)
        {
            var m = Atmosphere.StoneMaterial(name, "#" + ColorUtility.ToHtmlStringRGB(c));
            m.SetTexture("_EmissionMap", Texture2D.whiteTexture);
            m.SetColor("_EmissionColor", c * 4f); // re-check: the slits and panes must read as lit from the yard
            m.SetFloat("_OutlineWidth", 0f);
            EditorUtility.SetDirty(m);
            return m;
        }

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
        /// <summary>The ground the crypt's body covers behind the wall, in world-space x/z (for the district that holds it).</summary>
        public static Rect Footprint(float yardL) =>
            Rect.MinMaxRect(-(HalfWidth + 3.6f), yardL * 0.5f, HalfWidth + 3.6f, yardL * 0.5f + WallThickness + BodyDepth + 1.6f);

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

        static void Column(Transform parent, Vector3 basePos, float height, Material stone)
        {
            var col = YardDressing.Nest("PF_Dungeon_Pillar", parent, basePos, 0f, Vector3.one, "Column");
            FitHeight(col, height);
            // Critic pass 19: stretched to height they came out ~2 m thick and the palest stone on screen, pulling the
            // eye off the portal: slimmer, and in the crypt's trim stone.
            var sc = col.transform.localScale;
            col.transform.localScale = new Vector3(sc.x * 0.65f, sc.y, sc.z * 0.65f);
            foreach (var r in col.GetComponentsInChildren<Renderer>())
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++) mats[i] = stone;
                r.sharedMaterials = mats;
            }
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
        static void Gable(Transform parent, Vector3 baseCentre, float halfWidth, float rise, float depth, Material mat, float yaw = 0f)
        {
            var pivot = new GameObject("Gable").transform;
            pivot.SetParent(parent, false);
            pivot.localPosition = baseCentre;
            pivot.localRotation = Quaternion.Euler(0f, yaw, 0f);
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
