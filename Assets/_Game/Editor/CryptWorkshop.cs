using GraveyardShift.Gameplay;
using UnityEngine;

namespace GraveyardShift.EditorTools
{
    /// <summary>
    /// The big crypt at the south end of the yard, facing the portal, with a stairwell in front of its
    /// door that runs down under it into the Necromancer's workshop. Days are spent in the workshop
    /// (the shop is the Necromancer's counter); the stairs are how a night starts and ends.
    ///
    /// The workshop is built from the KayKit Dungeon Pack (AssetForge batch kaykit-dungeon-wave1) on its
    /// 4.4 m grid: dungeon walls, floor and ceiling tiles, three long stair pieces. Those prefabs have no
    /// colliders, so a greybox shell sits just behind every visible surface for collision and to keep
    /// the moonlight out.
    ///
    /// Yard-local coordinates, +Z north. Built by "Build Greybox Scene"; tweak the numbers here.
    /// The stairwell pieces go under the yard's decor root (so graves keep clear of them and the
    /// NavMesh treats them as obstacles); the workshop room is outside the yard root entirely, so it is
    /// neither baked nor counted as decor (it lies under the south of the yard).
    /// </summary>
    public static class CryptWorkshop
    {
        // KayKit crypt (AssetForge): 3.315 m wide, 4.42 m deep and tall, origin at the base centre,
        // door centred in its front (+Z) face.
        const float CryptScale = 2.2f;
        const float CryptDepth = 4.42f * CryptScale;
        const float BackClearance = 0.4f; // from the south fence

        // Stairwell: a 6 m drop over a 9 m run (34°, under the controller's 45° slope limit), as three
        // KayKit long-stair pieces of 2 m x 3 m each (24 steps of 0.25 m).
        public const float PitHalfWidth = 1.0f;
        public const float FloorY = -6f;
        const float StairRun = 9f;
        const int StairPieces = 3;
        const float OpenLength = 5.25f; // open to the sky in front of the crypt, then under it

        // Workshop: 3 x 3 cells of the dungeon grid. Wall centrelines at x = ±RoomHalfWidth and from the
        // stair foot (north) back RoomDepth (south). Walls are 1.1 m thick, 4.4 m tall.
        const float Grid = 4.4f;
        const float RoomHalfWidth = Grid * 1.5f, RoomDepth = Grid * 3f, RoomHeight = Grid;
        const float WallHalf = 0.55f;   // half the thickness at the cap and base
        const float WallFace = 0.28f;   // the brick face, measured: the body is thinner than the cap and base
        const float ShellInset = 0.22f; // collision shell face, just behind the brick face (no z-fighting)
        const float Slab = 0.5f;

        // KayKit long stairs (2 x 4 x 8 units at x1.1 = 2.2 x 4.4 x 8.8 m) climb toward -Z: turn 180°.
        static readonly Vector3 StairSize = new(2.2f, 4.4f, 8.8f);

        static readonly Color PitWallStone = new(0.3f, 0.29f, 0.36f);
        static readonly Color ShellStone = new(0.24f, 0.22f, 0.27f);

        /// <summary>Where the stairwell meets the surface (yard-local Z of the top step) for a yard of half-length hl.</summary>
        public static float StairTopZ(float hl) => CryptFrontZ(hl) + OpenLength;
        public static float CryptFrontZ(float hl) => -hl + BackClearance + CryptDepth;

        public struct Result
        {
            public Transform PlayerSpawn;   // in the workshop, facing the counter
            public Transform StairTop;      // kept clear of graves
            public Zone SurfaceZone, WorkshopZone, ShopZone;
            public Light WorkshopLight;
            public Transform MailmanSpot;   // where the postman waits after a shift
        }

        public static Result Build(Transform yard, Transform decor, float hl)
        {
            var r = new Result();
            float front = CryptFrontZ(hl), top = StairTopZ(hl);
            float footZ = top - StairRun; // the stair foot = the workshop's north wall centreline

            // ── The crypt, facing the portal.
            var crypt = YardDressing.Nest("PF_Crypt", decor, new Vector3(0f, 0f, front - CryptDepth * 0.5f), 0f,
                Vector3.one * CryptScale, "Crypt");
            YardDressing.AddBox(crypt);

            // ── Stairwell: side walls the full run (they double as the tunnel walls under the crypt),
            // a low parapet along the open part, the KayKit steps, and one smooth ramp collider under them.
            var well = new GameObject("Stairwell").transform;
            well.SetParent(decor, false);
            float wallX = PitHalfWidth + 0.25f, wallLen = StairRun + 0.6f, wallMidZ = top - wallLen * 0.5f + 0.3f;
            for (int side = -1; side <= 1; side += 2)
            {
                GreyboxSetup.Block("PitWall", well, new Vector3(side * wallX, (FloorY - 0.3f) * 0.5f, wallMidZ),
                    new Vector3(0.5f, -FloorY + 0.3f, wallLen), PitWallStone);
                GreyboxSetup.Block("PitParapet", well, new Vector3(side * wallX, 0.25f, top - OpenLength * 0.5f),
                    new Vector3(0.6f, 0.5f, OpenLength), PitWallStone);
            }
            float pieceDrop = -FloorY / StairPieces, pieceRun = StairRun / StairPieces;
            var stairScale = new Vector3(PitHalfWidth * 2f / StairSize.x, pieceDrop / StairSize.y, pieceRun / StairSize.z);
            for (int i = 0; i < StairPieces; i++)
            {
                // Piece i runs from (top - i·run, -i·drop) down to (top - (i+1)·run, -(i+1)·drop); its pivot is its base centre.
                YardDressing.Nest("PF_Dungeon_Stairs_Long", well,
                    new Vector3(0f, -(i + 1) * pieceDrop, top - (i + 0.5f) * pieceRun), 180f, stairScale, "Stairs");
            }
            // The ramp runs along the step tops from the ground to the workshop floor; feet ride at most a step above a tread.
            var a = new Vector3(0f, 0f, top);
            var b = new Vector3(0f, FloorY, footZ);
            var ramp = new GameObject("StairRamp");
            ramp.transform.SetParent(well, false);
            var along = (a - b).normalized; // up the stairs
            ramp.transform.localRotation = Quaternion.FromToRotation(Vector3.forward, along); // a tilt about X only
            const float rampThick = 0.2f;
            ramp.transform.localPosition = (a + b) * 0.5f - ramp.transform.localRotation * Vector3.up * (rampThick * 0.5f);
            ramp.AddComponent<BoxCollider>().size = new Vector3(PitHalfWidth * 2f, rampThick, (a - b).magnitude + 0.6f);

            r.StairTop = new GameObject("StairTop").transform;
            r.StairTop.SetParent(yard, false);
            r.StairTop.localPosition = new Vector3(0f, 0f, top + 1f);
            // Reaching the top step during the day starts the night.
            r.SurfaceZone = MakeZone("StairTopZone", yard, new Vector3(0f, 0.9f, top + 0.2f), new Vector3(PitHalfWidth * 2.4f, 2f, 1.4f));

            // ── Underground (not under the yard root): tunnel roof, then the workshop room.
            var shop = new GameObject("Workshop").transform;
            shop.SetParent(yard.parent, false);
            shop.localPosition = yard.localPosition;
            GreyboxSetup.Block("TunnelRoof", shop, new Vector3(0f, -0.25f, (front + footZ) * 0.5f),
                new Vector3(wallX * 2f + 0.5f, 0.3f, front - footZ + 0.2f), PitWallStone);

            BuildRoom(shop, footZ);
            DressWorkshop(shop, footZ, ref r);
            return r;
        }

        /// <summary>KayKit walls, floor and ceiling on the 4.4 m grid, with a collision shell behind them.</summary>
        static void BuildRoom(Transform shop, float footZ)
        {
            float back = footZ - RoomDepth, ceilY = FloorY + RoomHeight;
            var room = new GameObject("Room").transform;
            room.SetParent(shop, false);

            // Visible: floor and ceiling tiles, walls (doorway in the middle of the north wall, a pillar wall
            // in the middle of each side wall), and a column over every corner joint.
            for (int ix = -1; ix <= 1; ix++)
            for (int iz = 0; iz < 3; iz++)
            {
                var c = new Vector3(ix * Grid, 0f, footZ - Grid * (iz + 0.5f));
                YardDressing.Nest("PF_Dungeon_Floor_Tile_Large", room, c + Vector3.up * (FloorY - 0.165f), 0f, Vector3.one, "FloorTile");
                YardDressing.Nest("PF_Dungeon_Ceiling_Tile", room, c + Vector3.up * ceilY, 0f, Vector3.one, "CeilingTile");
            }
            for (int i = -1; i <= 1; i++)
            {
                YardDressing.Nest(i == 0 ? "PF_Dungeon_Wall_Doorway" : "PF_Dungeon_Wall", room, new Vector3(i * Grid, FloorY, footZ), 180f, Vector3.one, "WallNorth");
                YardDressing.Nest("PF_Dungeon_Wall", room, new Vector3(i * Grid, FloorY, back), 0f, Vector3.one, "WallSouth");
                float z = footZ - Grid * (i + 1.5f);
                string side = i == 0 ? "PF_Dungeon_Wall_Pillar" : "PF_Dungeon_Wall";
                YardDressing.Nest(side, room, new Vector3(-RoomHalfWidth, FloorY, z), 90f, Vector3.one, "WallWest");
                YardDressing.Nest(side, room, new Vector3(RoomHalfWidth, FloorY, z), -90f, Vector3.one, "WallEast");
            }
            foreach (var corner in new[] { new Vector3(-RoomHalfWidth, 0f, footZ), new Vector3(RoomHalfWidth, 0f, footZ),
                                           new Vector3(-RoomHalfWidth, 0f, back), new Vector3(RoomHalfWidth, 0f, back) })
                YardDressing.Nest("PF_Dungeon_Pillar", room, corner + Vector3.up * FloorY, 0f, Vector3.one, "CornerPillar");

            // Collision and light-tightness: slabs just behind every visible face (hidden by the KayKit pieces).
            var shell = new GameObject("Shell").transform;
            shell.SetParent(shop, false);
            float inX = RoomHalfWidth - ShellInset, inN = footZ - ShellInset, inS = back + ShellInset;
            float outerW = RoomHalfWidth * 2f + 2f, midZ = (footZ + back) * 0.5f, outerD = RoomDepth + 2f;
            float wallMidY = FloorY + RoomHeight * 0.5f;
            // The floor is 2 cm under the tile tops, so feet stand on the tiles.
            GreyboxSetup.Block("ShellFloor", shell, new Vector3(0f, FloorY - 0.02f - Slab * 0.5f, midZ), new Vector3(outerW, Slab, outerD), ShellStone);
            GreyboxSetup.Block("ShellCeiling", shell, new Vector3(0f, ceilY + 0.4f + Slab * 0.5f, midZ), new Vector3(outerW, Slab, outerD), ShellStone);
            for (int s = -1; s <= 1; s += 2)
            {
                GreyboxSetup.Block("ShellWall", shell, new Vector3(s * (inX + Slab * 0.5f), wallMidY, midZ),
                    new Vector3(Slab, RoomHeight + 1f, outerD), ShellStone);
                // North wall either side of the 2.2 m doorway opening.
                float segW = inX - 1.1f;
                GreyboxSetup.Block("ShellWall", shell, new Vector3(s * (1.1f + segW * 0.5f), wallMidY, inN + Slab * 0.5f),
                    new Vector3(segW, RoomHeight + 1f, Slab), ShellStone);
            }
            GreyboxSetup.Block("ShellWall", shell, new Vector3(0f, wallMidY, inS - Slab * 0.5f), new Vector3(outerW, RoomHeight + 1f, Slab), ShellStone);
            // Over the doorway, from the wall top up to the tunnel roof.
            GreyboxSetup.Block("ShellLintel", shell, new Vector3(0f, (ceilY - 0.4f) * 0.5f, footZ),
                new Vector3(2.4f, -0.4f - ceilY, WallHalf * 2f), PitWallStone);
        }

        const string MinionClips = "Assets/_Game/Art/Animations/KayKit/Skeleton_Minion.fbx";
        const string ToolsClips = "Assets/_Game/Art/Animations/KayKit/Rig_Medium_Tools.fbx";

        static AnimationClip Clip(string name)
        {
            foreach (var path in new[] { MinionClips, ToolsClips })
                foreach (var a in UnityEditor.AssetDatabase.LoadAllAssetsAtPath(path))
                    if (a is AnimationClip c && c.name == name) return c;
            Debug.LogWarning($"CryptWorkshop: no clip '{name}' in the KayKit animation files; the workshop character skips it.");
            return null;
        }

        /// <summary>Adds <see cref="WorkshopIdle"/> to a workshop character (playtest 2026-11-22: they felt lifeless).</summary>
        static void Liven(GameObject who, string idle, string[] gestures, string walk, Vector3[] stops, Vector3[] faceAt,
            float lookDegrees, float gestureSeconds)
        {
            var anim = who.GetComponentInChildren<Animator>();
            var idleClip = Clip(idle);
            if (anim == null || idleClip == null)
            {
                Debug.LogWarning($"CryptWorkshop: {who.name} has no Animator or idle clip; it stays still.");
                return;
            }
            var list = new System.Collections.Generic.List<AnimationClip>();
            foreach (var g in gestures) { var c = Clip(g); if (c != null) list.Add(c); }
            var life = who.AddComponent<WorkshopIdle>();
            life.Configure(anim, idleClip, list.ToArray(), walk != null ? Clip(walk) : null, stops, faceAt, lookDegrees, gestureSeconds);
        }

        static void DressWorkshop(Transform shop, float footZ, ref Result r)
        {
            float y = FloorY, back = footZ - RoomDepth; // south wall centreline; its brick face is WallFace north of it
            Vector3 P(float x, float zFromBack, float up = 0f) => new(x, y + up, back + zFromBack);
            GameObject Put(string prefab, Vector3 pos, float yaw, string name, float scale = 1f) =>
                YardDressing.Nest(prefab, shop, pos, yaw, Vector3.one * scale, name);
            const float tableTop = 0.75f;

            // The Necromancer behind his counter at the far end, facing the stairs.
            var gary = Put("PF_Necromancer", P(0f, 1.7f), 0f, "Necromancer", 1.35f);
            YardDressing.AddTrunk(gary, 0.35f); // a head taller than his minions
            // Playtest 2026-11-22: he breathes, shifts his weight, casts now and then and turns to watch you.
            // Playtest 2026-11-23: he paces behind his counter too, between the floor candles (x ±1.7), facing the room.
            Liven(gary, "Idle", new[] { "Idle_B", "Spellcasting", "Interact", "Use_Item" }, "Walking_A",
                new[] { P(0f, 1.7f), P(-1.15f, 1.85f), P(1.15f, 1.85f) },
                new[] { P(0f, 6f), P(-0.6f, 6f), P(0.6f, 6f) }, 35f, 6.5f);
            YardDressing.AddBox(Put("PF_Dungeon_Table_Long", P(0f, 3.0f), 90f, "Counter"));
            Put("PF_Loot_Skull", P(-0.9f, 3.0f, tableTop), 160f, "CounterSkull");
            Put("PF_Dungeon_Candle_Triple", P(1.0f, 3.1f, tableTop), 0f, "CounterCandles");
            Put("PF_Dungeon_Bottle_Green", P(0.35f, 2.8f, tableTop), 0f, "CounterBottle");
            Put("PF_Lantern", P(-0.2f, 3.2f, tableTop), 0f, "CounterLantern");
            Put("PF_Dungeon_Candle_Lit", P(-1.7f, 1.3f), 0f, "FloorCandle");
            Put("PF_Dungeon_Candle_Lit", P(1.7f, 1.3f), 0f, "FloorCandle");
            r.ShopZone = MakeZone("ShopZone", shop, P(0f, 4.9f, 1.2f), new Vector3(4.4f, 2.4f, 2.0f));

            // His colours behind him, torches either side.
            // KayKit banners face -Z: turn them to face the room.
            Put("PF_Dungeon_Banner_Green", P(-2.6f, WallFace + 0.14f, 1.3f), 180f, "Banner");
            Put("PF_Dungeon_Banner_Green", P(2.6f, WallFace + 0.14f, 1.3f), 180f, "Banner");
            foreach (float x in new[] { -4.4f, 4.4f })
                YardDressing.Nest("PF_Dungeon_Torch_Lit", shop, P(x, WallFace + 0.22f, 1.5f), 0f, Vector3.one, "WallTorch")
                    .transform.localRotation = Quaternion.Euler(20f, 0f, 0f); // leaning out of the wall
            foreach (float x in new[] { -1.9f, 1.9f })
                YardDressing.Nest("PF_Dungeon_Torch_Lit", shop, P(x, RoomDepth - WallFace - 0.22f, 1.5f), 0f, Vector3.one, "WallTorch")
                    .transform.localRotation = Quaternion.Euler(-20f, 0f, 0f);

            // West side: workbench and chair, shelves of candles and bottles, coffins waiting for work.
            YardDressing.AddBox(Put("PF_Dungeon_Table_Medium_Decorated", P(-4.4f, 2.4f), 0f, "Workbench"));
            Put("PF_Dungeon_Chair", P(-4.4f, 3.6f), 180f, "WorkbenchChair");
            float westFace = -RoomHalfWidth + WallFace;
            Put("PF_Dungeon_Shelves", P(westFace + 0.19f, 8.6f, 1.2f), 90f, "Shelves");
            Put("PF_Dungeon_Shelf_Candles", P(westFace + 0.14f, 4.4f, 1.6f), 90f, "CandleShelf");
            Put("PF_Dungeon_Bottle_Green", P(westFace + 0.2f, 8.2f, 1.2f + 0.05f), 0f, "ShelfBottle");
            YardDressing.AddBox(Put("PF_Coffin", P(-5.0f, 6.6f), 90f, "Coffin"));
            YardDressing.AddBox(Put("PF_Coffin", P(-5.0f, 10.4f), 90f, "Coffin"));

            // East side: the golem on display, stock (crates, chest, spare headstones), barrels by the door.
            YardDressing.AddTrunk(Put("PF_SkeletonGolem", P(4.9f, 1.9f), -30f, "Golem"), 0.5f);
            YardDressing.AddBox(Put("PF_Dungeon_Chest", P(2.7f, 1.6f), 0f, "Chest"));
            YardDressing.AddBox(Put("PF_Dungeon_Crates_Stacked", P(5.0f, 4.4f), 15f, "Crates"));
            for (int i = 0; i < 3; i++)
                Put(i == 1 ? "PF_Gravestone" : "PF_Grave_A", P(5.6f, 5.9f + i * 0.9f), -90f, "StockHeadstone");
            YardDressing.AddBox(Put("PF_Dungeon_Barrel_Large", P(5.1f, 11.2f), 0f, "Barrel"));
            YardDressing.AddBox(Put("PF_Dungeon_Barrel_Stack", P(3.5f, 12.0f), 0f, "BarrelStack"));
            var skeleton = Put("PF_SkeletonMinion", P(4.0f, 8.9f), -110f, "Skeleton");
            YardDressing.AddTrunk(skeleton, 0.3f);
            // Playtest 2026-11-22: it potters between stirring the cauldron and sorting the spare headstones, along the
            // clear lane at x 4.0-4.7 (the cauldron's rim ends at x 3.3, the headstones start at 5.1).
            Liven(skeleton, "Idle", new[] { "Working_A", "Interact", "PickUp", "Idle_B" }, "Walking_D_Skeletons",
                new[] { P(4.0f, 8.9f), P(4.6f, 6.7f) },
                new[] { P(2.6f, 8.0f), P(5.6f, 6.8f) }, 0f, 4.5f);

            // A bubbling cauldron (greybox; no cauldron in the free pack): iron pot, glowing green surface (emission only).
            var pot = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pot.name = "Cauldron";
            pot.transform.SetParent(shop, false);
            pot.transform.localPosition = P(2.6f, 8.0f, 0.45f);
            pot.transform.localScale = new Vector3(1.4f, 0.45f, 1.4f);
            GreyboxSetup.SetColor(pot, new Color(0.16f, 0.15f, 0.19f));
            var brew = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            brew.name = "CauldronBrew";
            Object.DestroyImmediate(brew.GetComponent<Collider>());
            brew.transform.SetParent(shop, false);
            brew.transform.localPosition = P(2.6f, 8.0f, 0.92f);
            brew.transform.localScale = new Vector3(1.2f, 0.02f, 1.2f);
            GreyboxSetup.SetColor(brew, new Color(0.45f, 1f, 0.55f), new Color(0.4f, 1.6f, 0.6f));

            // Bone pile by the stairs, waiting to be sorted.
            Put("PF_Loot_Skull", P(-2.8f, RoomDepth - 1.6f), 200f, "PileSkull");
            Put("PF_Loot_Bone_C", P(-2.3f, RoomDepth - 1.3f), 15f, "PileBone");
            Put("PF_Loot_Bone_A", P(-3.2f, RoomDepth - 1.1f), 110f, "PileBone");
            Put("PF_Loot_Ribcage", P(-3.6f, RoomDepth - 1.8f), 40f, "PileRibcage");

            // One warm light for the whole room: with the player's lantern that is two realtime lights
            // underground. NightController switches it off above ground (and the portal light below).
            // The torches and candles glow through palette emission only.
            var light = new GameObject("WorkshopLight").AddComponent<Light>();
            light.transform.SetParent(shop, false);
            light.transform.localPosition = P(0f, RoomDepth * 0.5f, RoomHeight - 0.8f);
            light.type = LightType.Point;
            light.color = new Color(1f, 0.72f, 0.45f);
            light.range = 16f;
            light.intensity = 3.4f;
            light.shadows = LightShadows.None;
            r.WorkshopLight = light;

            // Arrive facing the counter. The bottom-of-stairs zone ends the night.
            r.PlayerSpawn = new GameObject("PlayerSpawn").transform;
            r.PlayerSpawn.SetParent(shop, false);
            r.PlayerSpawn.localPosition = P(0f, RoomDepth - 2.6f, 0.05f);
            r.PlayerSpawn.localRotation = Quaternion.Euler(0f, 180f, 0f);
            // The postman waits in the middle of the room, on the walk from the doorway to the counter and
            // facing the doorway, so you meet him on the way in (playtest, 2026-11-20: beside the doorway he
            // was easy to run past). 2.4 m in front of the spawn, 2.3 m short of the shop zone and 3.7 m from
            // the stair foot; half a metre east of the centre line, so the cauldron (x 2.6) still leaves a
            // metre on his east side and the whole west half of the room is open.
            r.MailmanSpot = new GameObject("MailmanSpot").transform;
            r.MailmanSpot.SetParent(shop, false);
            r.MailmanSpot.localPosition = P(0.5f, 8.2f);
            r.MailmanSpot.localRotation = Quaternion.identity;
            r.WorkshopZone = MakeZone("StairFootZone", shop, new Vector3(0f, FloorY + 1.2f, footZ - 0.6f), new Vector3(PitHalfWidth * 2.4f, 2.4f, 1.4f));
        }

        public static Zone MakeZone(string name, Transform parent, Vector3 localPos, Vector3 size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var z = go.AddComponent<Zone>();
            z.Size = size;
            return z;
        }
    }
}
