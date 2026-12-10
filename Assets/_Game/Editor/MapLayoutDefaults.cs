using System.Collections.Generic;
using GraveyardShift.Core.Map;
using GraveyardShift.Data;
using UnityEditor;
using UnityEngine;

namespace GraveyardShift.EditorTools
{
    /// <summary>
    /// The code-generated default map layout (piece 4, spec "The layout"; the owner's sketch and concept 02, west is left).
    /// Axes: +X east, +Z north, the yard's centre at the origin. All numbers are first cuts: the owner moves entries in
    /// the asset and pins them.
    /// <code>
    ///   yard:  x -18..18, z -15..15 (corners cut), the portal frame in the middle of its west edge, the crypt on its east
    ///          edge. Two 4 m openings in the west edge (z +-9) lead to a forecourt behind the frame (x -40..-19.5), with room kept for the portal's tomb.
    ///   row:   the lane runs west from the forecourt, dead straight along z 0: the Crypts' street (x -40..-104), the Mausoleums' round plaza (-104..-171).
    ///   north: terraces step west and up along the row: Potter's Field (next to the yard, sunken to y -1), the Drowned Acre (level with it),
    ///          Ossuary Garden (beside the Mausoleums half, y 3).
    ///   south: South Field (the yard's width, y 0), Chapel Ruin (y 1.5), Family Terraces (y 3), each its own shape.
    ///   east:  a road z -4..4 from the yard's east gate to x 128 (no district; every east gate is on it). North of it
    ///          Deadwood Thicket, Hollow Grove (x 34..72) and the Open Quarry (x 72..115, cut into the mountain); south the Production Yard (x 34..76) and Workshop Row (x 76..106); at its end
    ///          the Old Mine Entrance (a placeholder until its map round).
    /// </code>
    /// Each grave district has its own outline and plot pattern (angled rows, staggered rows, echelon steps, rings round a
    /// landmark). Plots are cut from the pattern where they fit 0.5 m inside the outline, clear of the landmark, the gate
    /// and the cart tracks, then the N nearest the gate are kept, nearest first.
    /// </summary>
    public static class MapLayoutDefaults
    {
        // ───────────── fixed sites ─────────────
        static readonly Vector3 PortalAt = new(-15, 0, 0);   // the deposit point (the middle of the base), facing east
        static readonly Vector3 FrameAt = new(-18.5f, 0, 0); // the portal's 10 m stone frame in the west wall, 3.5 m behind
        // The breakroom crypt's door, facing west (Task 9: 17, not 15, so the stair top stands east of x 10 with the yard
        // core's crypt and stairwell built as before; the crypt body reaches x 26.7, so the production yard starts beyond it).
        static readonly Vector3 CryptAt = new(17, 0, 0);
        // ───────────── the Production Yard (map rework, piece 7: greybox) ─────────────
        /// <summary>The yard's sunken floor; the dock inside its gate stays level with the road.</summary>
        public const float YardFloor = -2f;
        /// <summary>The middle of the gap in the fence it shares with Workshop Row.</summary>
        public const float BackWayZ = -20.5f;
        static readonly Vector3 RoadGate = new(55, 0, 0), DockMiddle = new(55, 0, -7.2f), DockTip = new(55, 0, -9);
        static readonly Vector3 TreeAt = new(-6, 0, 9);
        static readonly Vector3 DepotAt = new(55, YardFloor, -16); // the cart drop, on the Production Yard's floor below the dock
        static readonly Vector3 YardEastGate = new(18, 0, 9);  // beside the crypt, toward the road
        static readonly Vector3 EastDropAt = new(21.5f, 0, 10); // just outside the yard's east gate
        const float LaneEastX = -40f, LaneWestX = -152f, PlazaX = -104f;

        // ───────────── the Potter's Field (map rework, piece 1) ─────────────
        /// <summary>The Potter's Field's sunken floor.</summary>
        const float FieldFloor = -1f;
        const float FieldGateZ = 15f;
        /// <summary>A sunken district's ramp runs this far in from its gate, down to its floor (MapBuilder builds it).</summary>
        public const float SunkenRampRun = 7f;
        /// <summary>The graves' scatter keeps this much between neighbouring footprints (room for a minion beside each).</summary>
        public const float FieldGap = 0.8f;
        /// <summary>How far the great tree's roots reach from its trunk on the field floor (PF_PottersTree as FieldDressing places it, measured 8.5 m; MapSceneBuildTests.PottersField_NoPlotUnderTheTreesRoots).</summary>
        public const float HeroRootSpread = 8.5f;
        const float FieldPathWidth = 2.2f;
        const uint FieldSeed = 7;

        // ───────────── Deadwood Thicket (map rework, piece 2: greybox) ─────────────
        /// <summary>The thicket's tree spots: 12 open with the district, four More Trees nodes of +7 (placeholders until playtesting).</summary>
        public const int ThicketTrees = 40;
        /// <summary>A tree's keep-clear box and the gap between neighbours' boxes (so trees stand about 3.5 m apart).</summary>
        static readonly Vector2 ThicketTreeFootprint = new(2f, 2f);
        const float ThicketGap = 1.5f, ThicketPathWidth = 2.5f;
        const uint ThicketSeed = 11;
        static readonly Vector3 ThicketGate = new(24, 0, 20);
        static readonly Vector3 ThicketHollowTree = new(22, 0, 65);
        /// <summary>The hollow tree stand-in's radius (MapBuilder's greybox cylinder is this wide).</summary>
        public const float HollowTreeRadius = 2.5f;
        // From the stop just inside the gate, out through it (x 24), down the spur, round the crypt's east end to the road and
        // along it to the Production Yard's gate (RoadToDepot); the early branch leaves the spur for the east drop. Shared
        // stretches use the same points (RoadToDrop's (28, 4.5) and (28, 0)), so MapBuilder.Rails draws them once (final review I2).
        static readonly Vector3[] ThicketToDepot = { new(17, 0, 25), new(24, 0, 23), new(24, 0, 14), new(28, 0, 4.5f), new(28, 0, 0), RoadGate, DockMiddle, DockTip };
        static readonly Vector3[] ThicketToDrop = { new(17, 0, 25), new(24, 0, 23), new(24, 0, 14), new(21.5f, 0, 9.5f) };

        // ───────────── Hollow Grove (map rework, piece 3: greybox) ─────────────
        /// <summary>The Grove's tree spots: 8 open with the district, four More Trees nodes of +4 (placeholders until playtesting).</summary>
        public const int GroveTrees = 24;
        /// <summary>A great tree's keep-clear box and the gap between neighbours' boxes (so trees stand at least 5 m apart).</summary>
        static readonly Vector2 GroveTreeFootprint = new(3f, 3f);
        const float GroveGap = 2f, GrovePathWidth = 2.5f;
        const uint GroveSeed = 23;
        static readonly Vector3 GroveGate = new(34.5f, 0, 15);
        /// <summary>The middle of the giants' ring at the back, the ring's radius and a giant's width.</summary>
        static readonly Vector3 GroveRing = new(54, 0, 42);
        const float GroveRingRadius = 5.5f, GiantWidth = 3.6f;
        // From the stop just inside the gate, out through it (z 15) and across the spur's lawn to the thicket track's corner (28, 4.5).
        static readonly Vector3[] GroveToSpur = { new(42, 0, 19), new(38, 0, 15), new(31, 0, 15), new(28, 0, 4.5f) };

        // ───────────── Open Quarry (map rework, piece 4: greybox) ─────────────
        /// <summary>The quarry's vein spots: 12 open with the district, four Richer Veins nodes of +7 (placeholders until playtesting).</summary>
        public const int QuarryVeins = 40;
        /// <summary>A vein's keep-clear box and the gap between neighbours' boxes (spread over the whole floor).</summary>
        static readonly Vector2 QuarryVeinFootprint = new(2f, 2f);
        const float QuarryGap = 1.9f, QuarryPathWidth = 3f;
        const uint QuarrySeed = 31;
        static readonly Vector3 QuarryGate = new(84, 0, 4);
        static readonly Vector3 QuarryCrane = new(104.5f, 0, 41);
        // From the stop inside the gate, out through it and down to the road, then along it with the mine's carts.
        static readonly Vector3[] QuarryToRoad = { new(90, 0, 13), new(84, 0, 8), new(84, 0, 0) };

        // ───────────── Old Mine (map rework, piece 5: greybox) ─────────────
        /// <summary>The mine's veins: iron in its yard, rich iron in its cavern; 8 open with the district, four Richer Veins nodes of +6 (placeholders until playtesting).</summary>
        public const int MineYardVeins = 14, MineCavernVeins = 18;
        const uint MineSeed = 43;

        // ───────────── Workshop Row (map rework, piece 6: greybox) ─────────────
        static readonly Vector3 RowGate = new(91, 0, -4), RowRoad = new(91, 0, 0);

        // ───────────── the South Field (map rework, piece 8: greybox) ─────────────
        /// <summary>The forgotten farm's landmarks: the scarecrow, the barn (its door faces north), the windmill beside it, the dry well and the old plough.</summary>
        public static readonly Vector3 Scarecrow = new(6, 0, -38), Barn = new(10, 0, -65.5f), Windmill = new(-3, 0, -65), Well = new(21, 0, -36), Plough = new(-6, 0, -41);
        static readonly Vector3 ChapelGate = new(-21.5f, 1.5f, -41);
        static readonly Vector3 TerraceGate = new(-79f, TerraceGreybox.Bottom, -48);
        const uint SouthSeed = 22; // a seed whose scatter fits all 40

        /// <summary>Plots in a grave district: the gap across (between graves in a row) and the walking lane between rows, on top of the footprint.</summary>
        const float PlotGap = 1.2f, RowLane = 2f;

        // ───────────── cart tracks (track[0] is the stop) ─────────────
        // Task 10: a cart never runs through a fence, a wall or an open gate's leaf (MapSceneBuildTests). A track leaves a
        // district through the middle of its gate, square to the fence for 2-3 m either side, so the cart clears the
        // leaves (they swing 100 degrees inward, into the district, since 2026-12-07) and the pillars either side of the gap.
        // From the stop on the sunken Potter's Field's floor, east of the ramp foot, up the ramp (the track follows its
        // surface: GhostCart.Pose reads the y values) and out through the gate (x -9), then across the yard's north-west
        // corner and down beside the portal.
        static readonly Vector3[] NorthTrack =
        {
            new(-3.5f, FieldFloor, 24.5f), new(-9, FieldFloor, FieldGateZ + SunkenRampRun + 0.5f), new(-9, 0, FieldGateZ + 0.5f), new(-9, 0, FieldGateZ),
            new(-9, 0, 11), new(-14, 0, 8), new(-14.2f, 0, 1f),
        };
        // Through South Field's gate (x -10), the same way on the south side.
        // The Family Terraces' cart: out of their gate and down its ramp, along the Chapel Ruin's north trail, out of its
        // gate and down, along the South Field's west trail and on with the South Field's cart to the portal.
        static readonly Vector3[] TerraceTrack =
        {
            new(-84, 3, -54), new(-82, 3, -48.3f), new(-78.55f, 3, -47.96f), new(-74.45f, 1.5f, -47.54f), new(-74.6f, 1.5f, -45), new(-74.6f, 1.5f, -34.2f), new(-62, 1.5f, -28), new(-46, 1.5f, -28),
            new(-31, 1.5f, -31.5f), new(-28, 1.5f, -40), new(-24.46f, 1.5f, -41.49f), new(-21.06f, 1.5f, -40.93f), new(-17, 0, -40.25f), new(-14.8f, 0, -38), new(-14.4f, 0, -33.5f), new(-12.7f, 0, -31.1f),
            new(-10, 0, -28), new(-11.9f, 0, -22.8f), new(-10, 0, -18.5f), new(-10, 0, -11), new(-14, 0, -8), new(-14.2f, 0, -1f),
        };

        // The Ossuary Garden's cart: out of its gate and down its long ramp, over the Drowned Acre's south path, through the
        // acre's gate (level) into the Potter's Field between the graves, and on up the field's ramp. The acre's own waits by
        // its gate and runs on along the same rails.
        static readonly Vector3 AcreJoin = new(-44, FieldFloor, 36.6f);
        static readonly Vector3[] AcreToPortal =
        {
            new(-40.9f, FieldFloor, 35.8f), new(-35.1f, FieldFloor, 34.17f), new(-30.96f, FieldFloor, 32.99f), new(-26, FieldFloor, 33), new(-22.5f, FieldFloor, 30.5f), new(-16, FieldFloor, 31),
            new(-9, FieldFloor, FieldGateZ + SunkenRampRun + 0.5f), new(-9, 0, FieldGateZ + 0.5f), new(-9, 0, FieldGateZ), new(-9, 0, 11), new(-14, 0, 8), new(-14.2f, 0, 1f),
        };
        static readonly Vector3[] GardenTrack = Concat(new[]
        {
            new Vector3(-85, 3, 53), new(AcreGreybox.RampTop, 3, 53), new(AcreGreybox.RampFoot, FieldFloor, 53), new(-64.6f, FieldFloor, 51), new(-64.8f, FieldFloor, 45), new(-58.8f, FieldFloor, 39.2f),
            new(-51, FieldFloor, 37), AcreJoin,
        }, AcreToPortal);
        static readonly Vector3[] AcreTrack = Concat(new[] { new Vector3(-47.5f, FieldFloor, 39.4f), AcreJoin }, AcreToPortal);

        static readonly Vector3[] SouthTrack = { new(-16.5f, 0, -21), new(-10, 0, -18.5f), new(-10, 0, -11), new(-14, 0, -8), new(-14.2f, 0, -1f) };
        // From half way down the street (a short carry from both its ends), out through the Crypts' gate (x -40, z -1: 1.2 m clear of its
        // pillars, whose inner faces stand at z +-2.2; the leaves swing in, 2026-12-07), round the south of the room kept
        // for the portal's tomb (x -35..-19.5, z +-8), then through the wall's south opening onto the base.
        static readonly Vector3[] RowTrack = { new(-72, 0, -1f), new(-37, 0, -1f), new(-37, 0, -9), new(-16, 0, -9), new(-15.6f, 0, -1.2f) };
        // Down the middle of the road, then square through the Production Yard's road gate (55, -4) to the dock's edge, where it tips down the chutes onto the depot's pad.
        static readonly Vector3[] RoadToDepot = { RoadGate, DockMiddle, DockTip };
        // The early branch goes on along the road and round the crypt's east end (its body ends at x 26.7, z 3.65) to the east drop.
        static readonly Vector3[] RoadToDrop = { RoadGate, new(28, 0, 0), new(28, 0, 4.5f), new(25.5f, 0, 5.2f), new(21.5f, 0, 9.5f) };
        static readonly Vector3 MineStop = new(166, 0, 0), MineGate = new(MineGreybox.YardWest, 0, 0), RoadMiddle = new(75, 0, 0); // a track point at least every 60 m or so (LayoutChecks.BrokenTracks)
        // The coffin cart: from the square out to the road, along it with the mine's carts to the yard's east gate, then
        // between the avenue's lantern posts (x 10, 2 and -6, z +-2.6) and down it onto the portal's base.
        static readonly Vector3[] WorkshopToPortal =
        {
            new(95, 0, -11), new(91, 0, -8), RowRoad, QuarryToRoad[2], RoadMiddle, RoadToDrop[0], RoadToDrop[1], RoadToDrop[2], RoadToDrop[3], RoadToDrop[4],
            new(14, 0, 9.5f), new(11, 0, 6), new(6.5f, 0, 1), new(-13.9f, 0, 0),
        };

        // The Production Yard's portal cart: from the foot of the curved ramp, up it and along the dock, out through the gate
        // and on with the coffin cart.
        static Vector3[] ProductionToPortal()
        {
            var t = new List<Vector3> { new(46, YardFloor, -28.5f) };
            var ramp = WestRamp();
            for (int i = ramp.Count - 1; i >= 0; i -= 4) t.Add(ramp[i]); // every fourth point, both ends included
            t.Add(DockMiddle);
            t.Add(RoadGate);
            t.AddRange(new[] { RoadToDrop[1], RoadToDrop[2], RoadToDrop[3], RoadToDrop[4] });
            t.AddRange(new[] { new Vector3(14, 0, 9.5f), new Vector3(11, 0, 6), new Vector3(6.5f, 0, 1), new Vector3(-13.9f, 0, 0) });
            return t.ToArray();
        }

        /// <summary>The curved ramp's middle from the dock's west end down round the kiln to the yard's floor (heights by the way walked).</summary>
        public static List<Vector3> WestRamp() => Slope(0f, YardFloor, new(45, -7.2f), new(36.1f, -7.2f), new(36.1f, -16), new(36.1f, -28.5f), new(43, -28.5f));

        /// <summary>The back way's middle from the yard's floor beside the sawmill up to the landing at the gap into Workshop Row.</summary>
        public static List<Vector3> EastRamp() => Slope(YardFloor, 0f, new(61.5f, -30.5f), new(73.7f, -30.5f), new(73.7f, -22.6f));

        /// <summary>A line through quadratic curves (end, control, end, control, end...), 24 steps each, its height running evenly from <paramref name="y0"/> to <paramref name="y1"/>.</summary>
        static List<Vector3> Slope(float y0, float y1, params Vector2[] c)
        {
            var flat = new List<Vector2> { c[0] };
            for (int k = 0; k + 2 < c.Length; k += 2)
                for (int i = 1; i <= 24; i++)
                {
                    float t = i / 24f;
                    flat.Add((1 - t) * (1 - t) * c[k] + 2 * t * (1 - t) * c[k + 1] + t * t * c[k + 2]);
                }
            float total = 0f, at = 0f;
            for (int i = 1; i < flat.Count; i++) total += Vector2.Distance(flat[i - 1], flat[i]);
            var line = new List<Vector3>(flat.Count);
            for (int i = 0; i < flat.Count; i++)
            {
                if (i > 0) at += Vector2.Distance(flat[i - 1], flat[i]);
                line.Add(new Vector3(flat[i].x, Mathf.Lerp(y0, y1, at / total), flat[i].y));
            }
            return line;
        }

        /// <summary>Builds a fresh, unsaved layout (pure data; the caller destroys it).</summary>
        public static MapLayout Generate()
        {
            var m = ScriptableObject.CreateInstance<MapLayout>();
            Sites(m);

            // Unlock order (Global Constraints).
            m.districts.Add(Yard());
            m.districts.Add(PottersField());
            m.districts.Add(SouthField());
            m.districts.Add(DeadwoodThicket(m));
            m.districts.Add(OpenQuarry(m));
            m.districts.Add(DrownedAcre());
            m.districts.Add(ProductionYard());
            m.districts.Add(HollowGrove(m));
            m.districts.Add(OldMine());
            m.districts.Add(ChapelRuin());
            m.districts.Add(OssuaryGarden());
            m.districts.Add(FamilyTerraces());
            m.districts.Add(WorkshopRow());
            m.districts.Add(Crypts());
            m.districts.Add(Mausoleums());

            Stops(m);
            return m;
        }

        /// <summary>Loads or creates the asset at <see cref="GreyboxSetup.MapLayoutPath"/>, merges <see cref="Generate"/> into it (pinned entries kept) and saves it.</summary>
        public static MapLayout Write() => Write(GreyboxSetup.MapLayoutPath);

        /// <summary>As <see cref="Write()"/>, for the asset at <paramref name="path"/> (tests use a temp path).</summary>
        public static MapLayout Write(string path)
        {
            GreyboxSetup.EnsureFolder(System.IO.Path.GetDirectoryName(path)?.Replace('\\', '/'));
            var layout = GreyboxSetup.LoadOrCreate<MapLayout>(path, out _);
            var generated = Generate();
            layout.Merge(generated, out var orphans);
            Object.DestroyImmediate(generated);
            foreach (var id in orphans)
                Debug.LogWarning($"[Graveyard Shift] Map layout: pinned entry '{id}' is no longer generated, so it was dropped."); // loc-ok
            EditorUtility.SetDirty(layout);
            AssetDatabase.SaveAssets();
            return layout;
        }

        // ───────────── sites ─────────────

        static void Sites(MapLayout m)
        {
            // A site's size is (across, along); at yaw 90 "along" is +X, so across runs north-south.
            m.sites.Add(Site("Portal", PortalAt, 90, new Vector2(6, 4)));         // faces east; the dais 6 across, 4 deep
            m.sites.Add(Site("PortalFrame", FrameAt, 90, new Vector2(10, 2)));    // the stone frame: nothing walkable inside
            m.sites.Add(Site("WestGateNorth", new Vector3(-18, 0, 9), 90, new Vector2(4, 1)));  // openings in the yard's west
            m.sites.Add(Site("WestGateSouth", new Vector3(-18, 0, -9), 90, new Vector2(4, 1))); // edge, either side of the frame
            m.sites.Add(Site("Forecourt", new Vector3(-29.75f, 0, 0), 90, new Vector2(26, 20.5f))); // x -40..-19.5, z -13..13
            m.sites.Add(Site("PortalTomb", new Vector3(-27.25f, 0, 0), 90, new Vector2(16, 15.5f))); // kept clear for the portal's tomb building (owner, 2026-12-10)
            m.sites.Add(Site("Crypt", CryptAt, 270, new Vector2(7, 10)));          // faces west
            m.sites.Add(Site("Depot", DepotAt, 0, new Vector2(8, 6)));           // faces the road
            m.sites.Add(Site("EastDrop", EastDropAt, 90, new Vector2(4, 4)));
            m.sites.Add(Site("RowLane", new Vector3((LaneEastX + LaneWestX) / 2, 0, 0), 90, new Vector2(8, LaneEastX - LaneWestX)));
            m.sites.Add(Site("YardTree", TreeAt, 0, Vector2.one));
        }

        static MapLayout.SiteEntry Site(string id, Vector3 at, float yaw, Vector2 size) => new() { id = id, position = at, yaw = yaw, size = size };

        // ───────────── the yard and the grave terraces ─────────────

        /// <summary>The start yard: 36 x 30 with its corners cut, six Shallow plots scattered clear of the portal, the crypt stair, the tree, the west openings and the tracks. Its gate is the east gate beside the crypt; all six plots are open from Night 1.</summary>
        static MapLayout.DistrictEntry Yard()
        {
            var d = District("StartYard", DistrictKind.Start, Footprint.Shallow, 0f, YardEastGate,
                P(-18, -12, -15, -15, 15, -15, 18, -12, 18, 12, 15, 15, -15, 15, -18, 12));
            d.landmark = TreeAt;
            (float x, float z, float yaw)[] spots = { (-8, 5, -6), (-6, -10.5f, 8), (0, -10.5f, -10), (1, 9, 5), (8, 10.5f, -4), (9, -9, 12) };
            foreach (var (x, z, yaw) in spots) d.plots.Add(new MapLayout.PlotSpot { position = new Vector3(x, 0, z), yaw = yaw });
            return d;
        }

        /// <summary>
        /// North of the yard: the Potter's Field, sunken a metre, entered down a ramp from the gate. Mud paths wind from the
        /// ramp foot to the tree's rise at the back and to the far corners; 40 graves are scattered in the grass between them
        /// (spaced for plain graves, the field's one-tier lift), with puddles along the paths.
        /// </summary>
        static MapLayout.DistrictEntry PottersField()
        {
            var gate = new Vector3(-9, 0, FieldGateZ);
            var d = District("PottersField", DistrictKind.Graves, Footprint.Plain, FieldFloor, gate,
                P(-38, 15, -4, 15, 5, 22, 9, 42, 6, 60, -6, 73, -26, 75, -42, 71, -42, 58, -36, 42, -40, 28));
            d.rise = new Vector2(-17, 66);
            d.riseRadius = 5f;
            d.landmark = new Vector3(d.rise.x, FieldFloor + 1.5f, d.rise.y); // the tree on top of the rise

            var foot = new Vector2(gate.x, gate.z + SunkenRampRun + 0.5f);
            var ends = new List<Vector2> { d.rise, new(4, 56), new(-34, 52) };
            foreach (var line in FieldLayout.Paths(d.outline, foot, ends, FieldSeed))
                d.paths.Add(new MapLayout.PathEntry { points = line, width = FieldPathWidth });

            // Puddles beside the paths, part way along (hashed: which path, where, which side, how big).
            for (int k = 0; k < 7; k++)
            {
                var line = d.paths[k % d.paths.Count].points;
                int i = 2 + Mathf.FloorToInt(FieldLayout.Hash01(FieldSeed, k, 11) * (line.Count - 4));
                var a = line[i - 1];
                var b = line[i];
                var n = new Vector2(-(b - a).y, (b - a).x).normalized * (FieldLayout.Hash01(FieldSeed, k, 12) < 0.5f ? 1f : -1f);
                float r = 0.8f + 0.7f * FieldLayout.Hash01(FieldSeed, k, 13);
                var c = b + n * (FieldPathWidth * 0.5f);
                d.puddles.Add(new Vector4(c.x, FieldFloor, c.y, r));
            }

            // What the graves keep off: the paths, the ramp down from the gate, the lane through to the Drowned Acre's gate
            // (a 2.5 m drop at 20 degrees from its gate), the cart track and its stop.
            var keepOff = new List<(Vector2 a, Vector2 b, float halfWidth)>();
            foreach (var path in d.paths)
                for (int i = 1; i < path.points.Count; i++) keepOff.Add((path.points[i - 1], path.points[i], path.width * 0.5f));
            keepOff.Add((Flat(gate), foot, 2.6f));
            var wlGate = new Vector2(-38, 35);
            var wlOut = new Vector2(14, -4).normalized; // out of the Drowned Acre through its east edge
            keepOff.Add((wlGate, wlGate + wlOut * 8f, 2.6f));
            for (int i = 1; i < 4; i++) keepOff.Add((Flat(NorthTrack[i - 1]), Flat(NorthTrack[i]), 1.5f));
            var discs = new List<(Vector2 c, float r)> { (d.rise, Mathf.Max(d.riseRadius, HeroRootSpread + 0.5f)), (Flat(NorthTrack[0]), 2.5f) };
            foreach (var pd in d.puddles) discs.Add((new Vector2(pd.x, pd.z), pd.w));

            var spots = FieldLayout.Scatter(d.outline, Footprints.Of(d.footprint), FieldGap, 40, keepOff, discs, FieldSeed);
            var cells = new List<MapLayout.PlotSpot>(spots.Count);
            foreach (var (at, yaw) in spots) cells.Add(new MapLayout.PlotSpot { position = new Vector3(at.x, FieldFloor, at.y), yaw = yaw });
            d.plots.AddRange(NearestFirst(cells, gate, cells.Count));
            return d;
        }

        /// <summary>
        /// Right of the Potter's Field (slot 3 of the owner's ring, 2026-12-08), flat at yard level, its gate on the spur off the
        /// east road. One path winds from the gate to the hollow tree at the back; two woodcutters' shacks with a log stack each
        /// stand beside it (layout sites the greybox builds); 40 tree spots are scattered off the path, the cart track, the
        /// gate, the shacks and the hollow tree. Its west edge is the Potter's Field's east edge.
        /// </summary>
        static MapLayout.DistrictEntry DeadwoodThicket(MapLayout m)
        {
            var gate = ThicketGate;
            var d = District("DeadwoodThicket", DistrictKind.Forest, Footprint.Shallow, 0f, gate,
                P(5, 22, 10, 20, 29, 20, 36, 30, 36, 62, 28, 72, 10, 72, 6, 60, 9, 42));
            d.landmark = ThicketHollowTree;
            var from = new Vector2(gate.x, gate.z + 2f);
            var line = FieldLayout.Paths(d.outline, from, new List<Vector2> { Flat(ThicketHollowTree) + new Vector2(0, -HollowTreeRadius - 1f) }, ThicketSeed)[0];
            d.paths.Add(new MapLayout.PathEntry { points = line, width = ThicketPathWidth });

            // Two shacks beside the path, a third and three fifths of the way up, on opposite sides, each facing it, and a log
            // stack along the path from each.
            var sites = new List<MapLayout.SiteEntry>();
            (string shack, string logs, float t, float side)[] spots = { ("ThicketShackA", "ThicketLogsA", 0.33f, 1f), ("ThicketShackB", "ThicketLogsB", 0.6f, -1f) };
            foreach (var (shack, logs, t, side) in spots)
            {
                int i = Mathf.Clamp(Mathf.RoundToInt(t * (line.Count - 1)), 1, line.Count - 1);
                var along = (line[i] - line[i - 1]).normalized;
                var normal = new Vector2(along.y, -along.x) * side; // side 1: to the right going in
                var at = line[i] + normal * 5f;
                float face = Mathf.Atan2(-normal.x, -normal.y) * Mathf.Rad2Deg; // its front (+Z) toward the path
                sites.Add(Site(shack, new Vector3(at.x, 0, at.y), face, new Vector2(5f, 3.5f)));
                var pile = at + along * 4.5f;
                sites.Add(Site(logs, new Vector3(pile.x, 0, pile.y), face, new Vector2(3f, 1.5f)));
            }
            m.sites.AddRange(sites);

            var keepOff = new List<(Vector2 a, Vector2 b, float halfWidth)>();
            for (int i = 1; i < line.Count; i++) keepOff.Add((line[i - 1], line[i], ThicketPathWidth * 0.5f));
            for (int i = 1; i < 3; i++) keepOff.Add((Flat(ThicketToDepot[i - 1]), Flat(ThicketToDepot[i]), 1.5f));
            var discs = new List<(Vector2 c, float r)> { (Flat(gate), 2.75f), (Flat(ThicketHollowTree), HollowTreeRadius + 1f) };
            foreach (var site in sites) discs.Add((Flat(site.position), 0.5f * site.size.magnitude));
            foreach (var (at, _) in FieldLayout.Scatter(d.outline, ThicketTreeFootprint, ThicketGap, ThicketTrees, keepOff, discs, ThicketSeed))
                d.nodeSpots.Add(new Vector3(at.x, 0, at.y));
            return d;
        }

        /// <summary>
        /// Hollow Grove (map rework, piece 3, greybox): slot 7, right of the thicket and sharing its east edge (the passage),
        /// its road corner cut off
        /// and its gate on the west side, by the thicket's (owner's survey notes, 2026-12-09); fewer, bigger trees, and three
        /// giants in a ring at the back where the path ends.
        /// </summary>
        static MapLayout.DistrictEntry HollowGrove(MapLayout m)
        {
            var d = District("HollowGrove", DistrictKind.Forest, Footprint.Shallow, 0f, GroveGate,
                P(39, 4, 66, 4, 72, 14, 72, 42, 62, 53, 46, 53, 36, 48, 36, 30, 34.5f, 20, 34.5f, 10));
            d.landmark = GroveRing;
            var toGate = (Flat(GroveGate) - Flat(GroveRing)).normalized;
            var line = FieldLayout.Paths(d.outline, Flat(GroveGate) + new Vector2(2f, 0), new List<Vector2> { Flat(GroveRing) + toGate }, GroveSeed)[0];
            d.paths.Add(new MapLayout.PathEntry { points = line, width = GrovePathWidth });

            var keepOff = new List<(Vector2 a, Vector2 b, float halfWidth)>();
            for (int i = 1; i < line.Count; i++) keepOff.Add((line[i - 1], line[i], GrovePathWidth * 0.5f));
            for (int i = 1; i < GroveToSpur.Length; i++) keepOff.Add((Flat(GroveToSpur[i - 1]), Flat(GroveToSpur[i]), 1.5f));
            var discs = new List<(Vector2 c, float r)> { (Flat(GroveGate), 3f), (Flat(GroveRing), GroveRingRadius) }; // the ring stays open
            // The thicket's passage opens in the middle of the shared edge.
            foreach (var edge in OutlineFences.SharedEdges(d.outline, m.District("DeadwoodThicket").outline)) discs.Add((OutlineFences.PassageOn(edge), 3f));
            // The ring's open side faces the gate: one giant behind, two in front either side of the path.
            float back = Mathf.Atan2(-toGate.x, -toGate.y) * Mathf.Rad2Deg;
            (string id, float bearing)[] giants = { ("GroveGiantA", back), ("GroveGiantB", back + 120f), ("GroveGiantC", back + 240f) };
            foreach (var (id, bearing) in giants)
            {
                var at = GroveRing + Quaternion.Euler(0f, bearing, 0f) * Vector3.forward * GroveRingRadius;
                m.sites.Add(Site(id, at, 0f, new Vector2(GiantWidth, GiantWidth)));
                discs.Add((Flat(at), GiantWidth * 0.5f + 1f));
            }
            foreach (var (at, _) in FieldLayout.Scatter(d.outline, GroveTreeFootprint, GroveGap, GroveTrees, keepOff, discs, GroveSeed))
                d.nodeSpots.Add(new Vector3(at.x, 0, at.y));
            return d;
        }

        /// <summary>
        /// Open Quarry (map rework, piece 4, greybox): slot 4, right of the Hollow Grove and sharing its east edge (the
        /// passage), its gate on the road. One flat floor under the mountain's cut walls (north and east, QuarryGreybox):
        /// a headstone wall on the north face, the gallows crane where the walls meet, 40 small iron veins between.
        /// </summary>
        static MapLayout.DistrictEntry OpenQuarry(MapLayout m)
        {
            var d = District("OpenQuarry", DistrictKind.Mine, Footprint.Shallow, 0f, QuarryGate,
                P(76, 4, 110, 4, 115, 10, 115, 46, 109, 52, 78, 52, 72, 46, 72, 14));
            d.landmark = QuarryCrane;
            var toGate = (Flat(QuarryGate) - Flat(QuarryCrane)).normalized;
            var line = FieldLayout.Paths(d.outline, Flat(QuarryGate) + new Vector2(0, 2f), new List<Vector2> { Flat(QuarryCrane) + toGate * 5f }, QuarrySeed)[0];
            d.paths.Add(new MapLayout.PathEntry { points = line, width = QuarryPathWidth });

            var blocksA = new Vector3(80, 0, 46.5f);
            var blocksB = new Vector3(110, 0, 32);
            m.sites.Add(Site("QuarryCrane", QuarryCrane, Mathf.Atan2(toGate.x, toGate.y) * Mathf.Rad2Deg, new Vector2(6f, 5f))); // the jib swings out over the floor, toward the gate
            m.sites.Add(Site("QuarryHeadstones", new Vector3(91, 0, 51), 180f, new Vector2(24f, 1f))); // along the north face, facing south
            m.sites.Add(Site("QuarryBlocksA", blocksA, 12f, new Vector2(3.5f, 2f)));
            m.sites.Add(Site("QuarryBlocksB", blocksB, 80f, new Vector2(3.5f, 2f)));

            var keepOff = new List<(Vector2 a, Vector2 b, float halfWidth)>();
            for (int i = 1; i < line.Count; i++) keepOff.Add((line[i - 1], line[i], QuarryPathWidth * 0.5f));
            for (int i = 1; i < QuarryToRoad.Length; i++) keepOff.Add((Flat(QuarryToRoad[i - 1]), Flat(QuarryToRoad[i]), 1.5f));
            var discs = new List<(Vector2 c, float r)>
            {
                (Flat(QuarryGate), 3f), (Flat(QuarryCrane), 5f), (Flat(QuarryToRoad[0]), 2.5f), (Flat(blocksA), 2.5f), (Flat(blocksB), 2.5f),
                (new Vector2(72, 28), 3.5f), // the Grove's passage, the middle of their shared edge
            };
            // Off the cut walls' feet (a metre inside the outline): room to swing a pick between a vein and the face.
            var floor = P(76, 5.5f, 109.5f, 5.5f, 112.5f, 10, 112.5f, 45, 108, 49.5f, 79, 49.5f, 74, 44.5f, 74, 14);
            foreach (var (at, _) in FieldLayout.Scatter(floor, QuarryVeinFootprint, QuarryGap, QuarryVeins, keepOff, discs, QuarrySeed))
                d.nodeSpots.Add(new Vector3(at.x, 0, at.y));
            return d;
        }

        /// <summary>
        /// Old Mine Entrance (map rework, piece 5, greybox): slot 8, the road's east end. A yard under the mountain (its gate
        /// on the road), a tunnel straight ahead under the reaper's scythe and one big cavern (<see cref="MineGreybox"/>):
        /// iron veins outside, rich ones inside. The stop stands in the cavern.
        /// </summary>
        static MapLayout.DistrictEntry OldMine()
        {
            var d = District("OldMineEntrance", DistrictKind.Mine, Footprint.Shallow, 0f, MineGate, MineGreybox.DistrictOutline());
            d.landmark = new Vector3(130, 0, -20); // the headframe, in the yard's south-west
            d.paths.Add(new MapLayout.PathEntry { points = new List<Vector2> { new(122, 0), new(130, 0), new(140, 0), new(150, 0), new(160, 0), new(168, 0) }, width = 4f });
            var keepOff = new List<(Vector2 a, Vector2 b, float halfWidth)> { (Flat(MineGate), new Vector2(168, 0), 2f) };
            var yard = P(121.5f, -18.5f, 121.5f, 7.2f, 145, 7.2f, 145, -25, 127, -25);
            Veins(d, yard, new Vector2(2, 2), MineYardVeins, keepOff, new List<(Vector2 c, float r)> { (Flat(d.landmark), 6.5f), (Flat(MineGate), 4f) });
            var cavern = new List<Vector2>();
            for (int k = 0; k < 20; k++)
            {
                float a = k * 18f * Mathf.Deg2Rad;
                cavern.Add(MineGreybox.CavernCentre + new Vector2(Mathf.Cos(a) * (MineGreybox.CavernRadius.x - 2f), Mathf.Sin(a) * (MineGreybox.CavernRadius.y - 2f)));
            }
            var discs = new List<(Vector2 c, float r)> { (MineGreybox.Statue, 2.5f), (Flat(MineStop), 3f) };
            foreach (var pillar in MineGreybox.Pillars) discs.Add((pillar, 2f));
            Veins(d, cavern, new Vector2(2.4f, 2.4f), MineCavernVeins, keepOff, discs);
            return d;
        }

        /// <summary>Adds <paramref name="count"/> node spots over <paramref name="floor"/>, as far apart as that many fit.</summary>
        static void Veins(MapLayout.DistrictEntry d, List<Vector2> floor, Vector2 box, int count, List<(Vector2 a, Vector2 b, float halfWidth)> keepOff, List<(Vector2 c, float r)> discs)
        {
            for (float gap = 6f; gap >= 1.2f; gap -= 0.2f)
            {
                var spots = FieldLayout.Scatter(floor, box, gap, count, keepOff, discs, MineSeed);
                if (spots.Count < count && gap > 1.3f) continue;
                foreach (var (at, _) in spots) d.nodeSpots.Add(new Vector3(at.x, 0, at.y));
                return;
            }
        }

        /// <summary>
        /// South of the yard (map rework, piece 8, greybox): an old farm's field, long forgotten, 53 x 56 m and flat. Dirt
        /// trails wind from the gate past the scarecrow to the barn and out to the corners; 40 graves are scattered along them.
        /// </summary>
        static MapLayout.DistrictEntry SouthField()
        {
            var d = District("SouthField", DistrictKind.Graves, Footprint.Plain, 0f, new(-10, 0, -15),
                P(-20, -15, 22, -15, 30, -21, 30, -63, 24, -71, -9, -71, -20, -50, -23, -32));
            d.landmark = Scarecrow;

            var foot = new Vector2(-10, -18.5f);
            var fork = new Vector2(3, -36); // beside the scarecrow
            var chapelFoot = Flat(ChapelGate) + new Vector2(6.5f, 1f);
            foreach (var line in FieldLayout.Paths(d.outline, foot, new List<Vector2> { fork, new(25, -25), chapelFoot }, SouthSeed))
                d.paths.Add(new MapLayout.PathEntry { points = line, width = FieldPathWidth });
            foreach (var line in FieldLayout.Paths(d.outline, fork, new List<Vector2> { new(Barn.x, Barn.z + 6f), new(25, -51) }, SouthSeed + 1))
                d.paths.Add(new MapLayout.PathEntry { points = line, width = FieldPathWidth });

            // What the graves keep off: the trails, the gate, the way in from the Chapel Ruin, the cart, the farm's leftovers
            // and the farmyard in front of the barn.
            var keepOff = new List<(Vector2 a, Vector2 b, float halfWidth)>();
            foreach (var path in d.paths)
                for (int i = 1; i < path.points.Count; i++) keepOff.Add((path.points[i - 1], path.points[i], path.width * 0.5f));
            keepOff.Add((Flat(d.gate), foot, 2.6f));
            keepOff.Add((Flat(ChapelGate), chapelFoot, 2.6f));
            for (int i = 1; i < SouthTrack.Length; i++) keepOff.Add((Flat(SouthTrack[i - 1]), Flat(SouthTrack[i]), 1.5f));
            keepOff.Add((new Vector2(Windmill.x - 4f, Barn.z), new Vector2(Barn.x + 8f, Barn.z), 5.5f));
            var discs = new List<(Vector2 c, float r)> { (Flat(Scarecrow), 2.5f), (Flat(SouthTrack[0]), 2.5f), (Flat(Well), 2.2f), (Flat(Plough), 2.5f) };
            var cells = new List<MapLayout.PlotSpot>();
            foreach (var (at, yaw) in FieldLayout.Scatter(d.outline, Footprints.Of(d.footprint), FieldGap, 40, keepOff, discs, SouthSeed))
                cells.Add(new MapLayout.PlotSpot { position = new Vector3(at.x, 0f, at.y), yaw = yaw });
            d.plots.AddRange(NearestFirst(cells, d.gate, cells.Count));
            return d;
        }

        /// <summary>
        /// West of the Potter's Field and level with it (map rework, piece 13: greybox): the Drowned Acre, 28 family graves on
        /// the firm mud round four shallow pools, two paths meeting at the foot of the Ossuary Garden's ramp.
        /// </summary>
        static MapLayout.DistrictEntry DrownedAcre()
        {
            var d = District("DrownedAcre", DistrictKind.Graves, Footprint.Family, AcreGreybox.Floor, new(-38, AcreGreybox.Floor, 35), AcreGreybox.Outline());
            d.landmark = AcreGreybox.Angel;
            d.paths.Add(new MapLayout.PathEntry { points = P(-38, 35, -44, 36, -51, 36.5f, -59, 38.9f, -65.2f, 44.5f, -65, 51), width = FieldPathWidth });
            d.paths.Add(new MapLayout.PathEntry { points = P(-44, 36, -45, 44, -47, 53, -52, 61, -61, 62, -65, 54), width = FieldPathWidth });
            foreach (var line in AcreGreybox.Channels)
                for (int i = 1; i < line.Length; i++)
                    for (float f = 0.25f; f < 1f; f += 0.5f)
                    {
                        var c = Vector2.Lerp(line[i - 1], line[i], f);
                        d.puddles.Add(new Vector4(c.x, AcreGreybox.Floor, c.y, AcreGreybox.ChannelWidth * 0.5f + 0.2f)); // no grass in the channels
                    }
            d.puddles.AddRange(AcreGreybox.Pools); // the ground map's bare mud round each pool (the greybox draws the water)

            // Packed by hand (a search off the water, paths, rails, banks, the ramp and the ways through to the Potter's
            // Field, 0.8 m between): the scatter wastes too much of the firm ground.
            (float x, float z, float yaw)[] spots =
            {
                (-42.3f, 28.0f, 5), (-40.9f, 43.6f, 260), (-46.7f, 30.0f, 19), (-51.2f, 31.4f, 15), (-46.8f, 23.8f, 11), (-43.7f, 18.6f, 356), (-55.9f, 33.7f, 19),
                (-55.0f, 26.8f, 25), (-48.7f, 18.8f, 4), (-59.9f, 35.1f, 18), (-59.2f, 29.1f, 9), (-53.9f, 19.3f, 18), (-61.9f, 24.3f, 9), (-59.0f, 19.2f, 1),
                (-64.2f, 38.4f, 51), (-64.1f, 30.7f, 17), (-63.7f, 19.5f, 1), (-68.4f, 32.8f, 1), (-68.6f, 23.5f, 334), (-69.3f, 45.7f, 100), (-72.6f, 34.7f, 3),
                (-55.0f, 65.8f, 204), (-74.0f, 29.2f, 6), (-51.3f, 69.3f, 130), (-68.7f, 58.8f, 187), (-62.4f, 66.3f, 159), (-58.2f, 70.2f, 203), (-74.0f, 58.9f, 182),
            };
            var cells = new List<MapLayout.PlotSpot>();
            foreach (var (x, z, yaw) in spots) cells.Add(new MapLayout.PlotSpot { position = new Vector3(x, d.floorY, z), yaw = yaw });
            d.plots.AddRange(NearestFirst(cells, d.gate, cells.Count));
            return d;
        }

        /// <summary>West of South Field, a step up (map rework, piece 9: greybox): the roofless chapel with the crypt under it, graves round it along two trails.</summary>
        static MapLayout.DistrictEntry ChapelRuin()
        {
            var d = District("ChapelRuin", DistrictKind.Graves, Footprint.Family, ChapelGreybox.Floor, ChapelGate,
                P(-23, -32, -20, -50, -40, -62, -58, -66, -78, -58, -80, -38, -66, -19, -36, -18));
            d.landmark = ChapelGreybox.Tower;
            foreach (var line in new[]
            {
                P(-21.5f, -41, -34, -41),
                P(-28, -41, -31, -31.5f, -46, -28, -62, -28, -75, -36.5f, -75.5f, -43),
                P(-28, -41, -30, -51.5f, -46, -54.8f, -62, -54.8f, -73, -51),
            })
                d.paths.Add(new MapLayout.PathEntry { points = line, width = FieldPathWidth });

            MapLayout.PlotSpot Spot(float x, float z, float yaw, float y = ChapelGreybox.Floor) => new() { position = new Vector3(x, y, z), yaw = yaw };
            var spots = new List<MapLayout.PlotSpot>();
            foreach (var (x, z, yaw) in s_churchyard) spots.Add(Spot(x, z, yaw));
            foreach (float x in new[] { -36.9f, -41.1f, -45.3f }) { spots.Add(Spot(x, -36.95f, 180f)); spots.Add(Spot(x, -45.05f, 0f)); }
            d.plots.AddRange(NearestFirst(spots, d.gate, spots.Count));
            // The crypt's come up last, nearest its door first: the reward for the last Plots node.
            foreach (float x in new[] { -60.9f, -65.3f, -69.7f }) { d.plots.Add(Spot(x, -37.2f, 180f, ChapelGreybox.CryptFloor)); d.plots.Add(Spot(x, -44.8f, 0f, ChapelGreybox.CryptFloor)); }
            return d;
        }

        /// <summary>The churchyard's graves (x, z, yaw), facing the trail they stand on, clear of it and each other.</summary>
        static readonly (float x, float z, float yaw)[] s_churchyard =
        {
            (-51.5f, -50.5f, 189), (-67.5f, -26.5f, 154), (-51f, -22.5f, 173), (-26f, -34f, -116), (-45.5f, -24f, -168), (-62f, -24f, 178), (-42.5f, -59f, -19),
            (-74.5f, -54.5f, 18), (-50f, -59f, 6), (-69.5f, -56.5f, 27), (-55f, -61f, -4), (-58.5f, -32f, 0), (-63f, -50.5f, -165), (-60.5f, -60f, 2),
            (-56.5f, -23f, 183), (-58f, -50.5f, 188), (-23.5f, -47f, -87), (-46f, -50.5f, 168), (-38f, -57f, -17), (-66f, -60f, 21),
        };

        /// <summary>Furthest west and highest on the north side, beside the Mausoleums half: echelon rows stepping up the slope.</summary>
        static MapLayout.DistrictEntry OssuaryGarden()
        {
            var d = District("OssuaryGarden", DistrictKind.Graves, Footprint.Family, OssuaryGreybox.Floor, new(OssuaryGreybox.East, OssuaryGreybox.Floor, OssuaryGreybox.Axis), OssuaryGreybox.Outline());
            d.landmark = OssuaryGreybox.Skull;
            var cells = OssuaryGreybox.Plots();
            d.plots.AddRange(NearestFirst(cells, d.gate, cells.Count));
            const float z = OssuaryGreybox.Axis, side = 9f;
            d.paths.Add(new MapLayout.PathEntry { points = P(OssuaryGreybox.East, z, -111, z), width = 4.6f });
            d.paths.Add(new MapLayout.PathEntry { points = P(-98, z - 16, -98, z + 16), width = 2.8f });
            foreach (float s in new[] { -side, side }) d.paths.Add(new MapLayout.PathEntry { points = P(-80, z + s, -113, z + s), width = 2.6f });
            d.paths.Add(new MapLayout.PathEntry { points = P(-117.4f, z, -117.6f, z), width = 19f }); // the paved round at the fountain
            return d;
        }

        /// <summary>Furthest west and highest on the south side (map rework, piece 10: greybox): the family hill, three ledges of eight graves each, the stone face over the vault at the top.</summary>
        static MapLayout.DistrictEntry FamilyTerraces()
        {
            var d = District("FamilyTerraces", DistrictKind.Graves, Footprint.Family, TerraceGreybox.Bottom, TerraceGate, TerraceGreybox.Outline());
            d.landmark = TerraceGreybox.Vault;
            d.ledges.Add(new MapLayout.LedgeEntry { floorY = TerraceGreybox.Middle, outline = TerraceGreybox.MiddleFloor() });
            d.ledges.Add(new MapLayout.LedgeEntry { floorY = TerraceGreybox.Top, outline = TerraceGreybox.TopLedge() });
            foreach (var line in new[] { P(-79, -48, -85, -50, -91.2f, -59), P(-91.2f, -45, -98, -44, -104.8f, -50), P(-104.8f, -64.5f, -110, -63, -121, -58) })
                d.paths.Add(new MapLayout.PathEntry { points = line, width = FieldPathWidth });
            // Ledge by ledge, so each pair of Plots nodes opens the next one up.
            foreach (float y in new[] { TerraceGreybox.Bottom, TerraceGreybox.Middle, TerraceGreybox.Top })
            {
                var spots = new List<MapLayout.PlotSpot>();
                foreach (var (x, z, yaw) in s_terraces)
                    if (Mathf.Approximately(d.FloorAt(new Vector2(x, z)), y)) spots.Add(new MapLayout.PlotSpot { position = new Vector3(x, y, z), yaw = yaw });
                d.plots.AddRange(NearestFirst(spots, d.gate, spots.Count));
            }
            return d;
        }

        /// <summary>The terraces' graves (x, z, yaw), eight to a ledge, facing their ledge's trail.</summary>
        static readonly (float x, float z, float yaw)[] s_terraces =
        {
            (-88.5f, -70f, -16), (-83f, -62f, -55), (-86f, -45f, 162), (-89f, -36f, 163), (-91.5f, -75.5f, 2), (-84f, -66.5f, -58), (-84f, -39.5f, 166), (-86.5f, -77f, -9),
            (-100.5f, -71f, -11), (-99.5f, -52.5f, -26), (-97f, -34f, 187), (-102.5f, -36.5f, 143), (-100f, -81.5f, -12), (-97.5f, -60.5f, -30), (-97f, -48.5f, -34), (-104.5f, -40.5f, 143),
            (-114f, -72f, 24), (-114f, -43.5f, -163), (-113f, -54.5f, -145), (-110f, -50.5f, -153), (-117.5f, -51.5f, -165), (-112f, -80.5f, 16), (-116.5f, -64.5f, 29), (-115.5f, -77.5f, 17),
        };

        // ───────────── the row ─────────────

        /// <summary>Where the street's crypts stand, the same on both sides.</summary>
        public static readonly float[] CryptXs = { -46f, -50.9f, -55.8f, -60.7f, -65.6f, -70.5f, -75.4f, -80.3f, -85.2f, -90.1f, -95f, -99.9f };

        /// <summary>The row's first half (map rework, piece 11: greybox): a straight street of row-house crypts, twelve a side, between the gate behind the portal and the plaza's.</summary>
        static MapLayout.DistrictEntry Crypts()
        {
            var d = District("Crypts", DistrictKind.Row, Footprint.Crypt, 0f, new Vector3(LaneEastX, 0, 0),
                P(LaneEastX, -7, LaneEastX, 7, -42, 8, PlazaX, 8, PlazaX, -8, -42, -8));
            const float z = 5f; // the doorsteps 3 m from the middle of the road
            var cells = new List<MapLayout.PlotSpot>();
            foreach (float x in CryptXs)
            {
                cells.Add(new MapLayout.PlotSpot { position = new Vector3(x, 0, z), yaw = 180 }); // faces south
                cells.Add(new MapLayout.PlotSpot { position = new Vector3(x, 0, -z), yaw = 0 });
            }
            d.plots.AddRange(NearestFirst(cells, d.gate, cells.Count));
            d.paths.Add(new MapLayout.PathEntry { points = P(LaneEastX, 0, PlazaX, 0), width = 6f });
            return d;
        }

        /// <summary>The row's far half (map rework, piece 11: greybox): a round plaza, ten mausoleums in a ring about the dry fountain, the domed tomb across from the gate.</summary>
        static MapLayout.DistrictEntry Mausoleums()
        {
            var d = District("Mausoleums", DistrictKind.Row, Footprint.Mausoleum, 0f, new Vector3(PlazaX, 0, 0),
                P(PlazaX, -8, PlazaX, 8, -109, 19, -122, 28.5f, -142, 28, -156, 17, -171, 10, -171, -10, -156, -17, -142, -28, -122, -28.5f, -109, -19));
            d.landmark = LaneGreybox.Tomb;
            var middle = LaneGreybox.Fountain;
            const float ring = 22f;
            var cells = new List<MapLayout.PlotSpot>();
            foreach (float side in new[] { 1f, -1f })
                for (int k = 0; k < 5; k++)
                {
                    float a = side * (32f + 26.5f * k) * Mathf.Deg2Rad;
                    var off = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    cells.Add(new MapLayout.PlotSpot { position = middle + off * ring, yaw = Mathf.Atan2(-off.x, -off.z) * Mathf.Rad2Deg }); // faces the fountain
                }
            d.plots.AddRange(NearestFirst(cells, d.gate, cells.Count));
            d.paths.Add(new MapLayout.PathEntry { points = P(PlazaX, 0, LaneWestX, 0), width = 6f });
            d.paths.Add(new MapLayout.PathEntry { points = P(middle.x + 0.1f, 0, middle.x - 0.1f, 0), width = 35f }); // the paved round
            return d;
        }

        // ───────────── the production quarter, forests and mines ─────────────

        /// <summary>South of the road (map rework, piece 7, greybox): sunk 2 m below a road-level dock, where the carts tip; the depot's pad in the middle, the kiln west, the smelter east and the sawmill south, facing it.</summary>
        static MapLayout.DistrictEntry ProductionYard()
        {
            var d = District("ProductionYard", DistrictKind.Stations, Footprint.Shallow, YardFloor, new(RoadGate.x, 0, -4),
                P(34, -4, 76, -4, 76, -32, 74, -34, 36, -34, 34, -32));
            d.stations.Add(Station("kiln", 46.2f, -17.8f, 90, YardFloor));
            d.stations.Add(Station("sawmill", 55, -29.5f, 0, YardFloor));
            d.stations.Add(Station("smelter", 70.5f, -13, 270, YardFloor));
            d.landmark = DepotAt;
            d.backWays.Add(new Vector2(76, BackWayZ));
            d.paths.Add(new MapLayout.PathEntry { points = new List<Vector2> { new(50, -21.5f), new(62, -21.5f) }, width = 20f });
            d.paths.Add(new MapLayout.PathEntry { points = new List<Vector2> { new(37, -27), new(41, -30.5f), new(50, -30.5f) }, width = 7f }); // the ramps' feet
            d.paths.Add(new MapLayout.PathEntry { points = new List<Vector2> { new(60, -31), new(72, -30) }, width = 7f });
            return d;
        }

        /// <summary>
        /// Workshop Row (map rework, piece 6, greybox): where coffins are made. South of the road across from the quarry,
        /// 30 x 26 m: one square inside the gate, the nail press in its smithy on the west side and the coffin bench in its
        /// shed on the east, facing each other; the coffin yard along the back; the coffin cart waits by the shed.
        /// </summary>
        static MapLayout.DistrictEntry WorkshopRow()
        {
            var d = District("WorkshopRow", DistrictKind.Stations, Footprint.Shallow, 0f, RowGate,
                P(78, -4, 104, -4, 106, -7, 106, -27, 103, -30, 79, -30, 76, -27, 76, -7));
            d.stations.Add(Station("nailpress", 80, -14, 90));
            d.stations.Add(Station("bench", 102, -14, 270));
            // Packed earth: the way in, the square, and an apron to each building.
            d.paths.Add(new MapLayout.PathEntry { points = new List<Vector2> { new(91, -4.5f), new(91, -9) }, width = 4f });
            d.paths.Add(new MapLayout.PathEntry { points = new List<Vector2> { new(91, -13), new(91, -16) }, width = 12f });
            d.paths.Add(new MapLayout.PathEntry { points = new List<Vector2> { new(82, -14), new(100, -14) }, width = 6f });
            d.paths.Add(new MapLayout.PathEntry { points = new List<Vector2> { new(76.5f, BackWayZ), new(84, BackWayZ), new(88, -17) }, width = 4f }); // from the back way
            return d;
        }

        static MapLayout.StationSpot Station(string id, float x, float z, float yaw, float y = 0f) => new() { stationId = id, position = new Vector3(x, y, z), yaw = yaw };

        static MapLayout.DistrictEntry District(string id, DistrictKind kind, Footprint fp, float floorY, Vector3 gate, List<Vector2> outline)
        {
            var c = BoundsOf(outline).center;
            return new MapLayout.DistrictEntry
            {
                id = id, kind = kind, footprint = fp, outline = outline, floorY = floorY, gate = gate,
                gateYaw = OutwardYaw(outline, gate),
                landmark = new Vector3(c.x, floorY, c.y),
            };
        }

        /// <summary>
        /// The yaw (degrees about +Y, +Z at 0) of the outward normal of the outline edge nearest <paramref name="gate"/>: the
        /// way a <c>DistrictGate</c>'s +Z must point (out of the district, onto the land the player comes from).
        /// </summary>
        public static float OutwardYaw(IReadOnlyList<Vector2> outline, Vector3 gate)
        {
            var g = Flat(gate);
            int best = 0;
            float bestD = float.MaxValue;
            for (int i = 0; i < outline.Count; i++)
            {
                float d = DistanceToSegment(g, outline[i], outline[(i + 1) % outline.Count]);
                if (d < bestD) { bestD = d; best = i; }
            }
            var e = outline[(best + 1) % outline.Count] - outline[best];
            var n = new Vector2(e.y, -e.x).normalized;
            if (Outline.Contains(outline, g + n)) n = -n;
            return Mathf.Repeat(Mathf.Atan2(n.x, n.y) * Mathf.Rad2Deg, 360f);
        }

        // ───────────── plot patterns ─────────────

        /// <summary>
        /// Rows of plots on a lattice turned <paramref name="yaw"/> about <paramref name="origin"/>: graves side by side
        /// across, rows <see cref="RowLane"/> apart along. <paramref name="stagger"/> shifts every other row half a grave;
        /// <paramref name="echelon"/> shifts each row further across than the last (stepped terraces).
        /// </summary>
        static List<MapLayout.PlotSpot> Lattice(Vector2 origin, float yaw, Footprint fp, bool stagger = false, float echelon = 0f)
        {
            var size = Footprints.Of(fp);
            float r = yaw * Mathf.Deg2Rad;
            var along = new Vector2(Mathf.Sin(r), Mathf.Cos(r));
            var across = new Vector2(Mathf.Cos(r), -Mathf.Sin(r));
            var cells = new List<MapLayout.PlotSpot>();
            for (int j = -10; j <= 10; j++)
                for (int i = -12; i <= 12; i++)
                {
                    float a = i * (size.x + PlotGap) + j * echelon + (stagger && (j & 1) != 0 ? 0.5f * (size.x + PlotGap) : 0f);
                    var p = origin + across * a + along * (j * (size.y + RowLane));
                    cells.Add(new MapLayout.PlotSpot { position = new Vector3(p.x, 0, p.y), yaw = yaw });
                }
            return cells;
        }

        /// <summary>Rings of plots round <paramref name="centre"/>, each grave's length pointing at it, the first ring at <paramref name="innerRadius"/>.</summary>
        static List<MapLayout.PlotSpot> Rings(Vector2 centre, float innerRadius, Footprint fp)
        {
            var size = Footprints.Of(fp);
            var cells = new List<MapLayout.PlotSpot>();
            for (int k = 0; k < 5; k++)
            {
                float radius = innerRadius + size.y * 0.5f + k * (size.y + RowLane);
                float step = (size.x + PlotGap) / (radius - size.y * 0.5f); // the grave's width plus the gap at its inner end
                int count = Mathf.FloorToInt(2f * Mathf.PI / step);
                for (int n = 0; n < count; n++)
                {
                    float t = n * 2f * Mathf.PI / count;
                    var dir = new Vector2(Mathf.Sin(t), Mathf.Cos(t));
                    var p = centre + dir * radius;
                    cells.Add(new MapLayout.PlotSpot { position = new Vector3(p.x, 0, p.y), yaw = Mathf.Repeat(t * Mathf.Rad2Deg + 180f, 360f) });
                }
            }
            return cells;
        }

        /// <summary>Keeps the pattern's plots that fit 0.5 m inside the outline, clear of the landmark (by <paramref name="clearing"/>), the gate and every track; adds the <paramref name="count"/> nearest the gate, nearest first.</summary>
        static void Fill(MapLayout.DistrictEntry d, int count, List<MapLayout.PlotSpot> pattern, float clearing)
        {
            var size = Footprints.Of(d.footprint);
            var margin = size + Vector2.one;
            float reach = 0.5f * size.magnitude;
            var fits = new List<MapLayout.PlotSpot>();
            foreach (var c in pattern)
            {
                var p = Flat(c.position);
                if (!Outline.BoxInside(d.outline, p, margin, c.yaw)) continue;
                if (Vector2.Distance(p, Flat(d.landmark)) < clearing + reach) continue;
                if (Vector2.Distance(p, Flat(d.gate)) < 3f + reach) continue; // the path in from the gate
                if (NearATrack(p, reach + 1.5f)) continue;
                fits.Add(new MapLayout.PlotSpot { position = new Vector3(p.x, d.floorY, p.y), yaw = c.yaw });
            }
            d.plots.AddRange(NearestFirst(fits, d.gate, count));
        }

        static bool NearATrack(Vector2 p, float clearance)
        {
            foreach (var track in new[] { NorthTrack, SouthTrack, RowTrack, GardenTrack })
                for (int i = 1; i < track.Length; i++)
                    if (DistanceToSegment(p, Flat(track[i - 1]), Flat(track[i])) < clearance) return true;
            return false;
        }

        static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
            return Vector2.Distance(p, a + ab * t);
        }

        // ───────────── cart stops ─────────────

        /// <summary>
        /// The stops. Portal tracks end on the portal's base, within 1.5 m of the deposit point: the graves' from the
        /// north and south through their districts' gates, the row's along the lane, out of its gate, down the forecourt
        /// and through the south opening. Depot tracks run along the road (z 0) and through the Production Yard's road
        /// gate onto the depot's pad; their early branch leaves the road for the east drop's pad.
        /// </summary>
        static void Stops(MapLayout m)
        {
            m.stops.Add(Stop(m, "NorthGraves", CartDestination.Portal, new[] { "PottersField" }, NorthTrack));
            m.stops.Add(Stop(m, "Acre", CartDestination.Portal, new[] { "DrownedAcre" }, AcreTrack));
            m.stops.Add(Stop(m, "Garden", CartDestination.Portal, new[] { "OssuaryGarden" }, GardenTrack));
            m.stops.Add(Stop(m, "SouthGraves", CartDestination.Portal, new[] { "SouthField", "ChapelRuin" }, SouthTrack));
            m.stops.Add(Stop(m, "Terraces", CartDestination.Portal, new[] { "FamilyTerraces" }, TerraceTrack));
            m.stops.Add(Stop(m, "Row", CartDestination.Portal, new[] { "Crypts", "Mausoleums" }, RowTrack));

            var forest = Stop(m, "Forest", CartDestination.Depot, new[] { "DeadwoodThicket" }, ThicketToDepot);
            forest.earlyTrack.AddRange(ThicketToDrop);
            m.stops.Add(forest);
            var grove = Stop(m, "Grove", CartDestination.Depot, new[] { "HollowGrove" }, Concat(GroveToSpur, Concat(new[] { RoadToDrop[1] }, RoadToDepot)));
            grove.earlyTrack.AddRange(Concat(GroveToSpur, new[] { RoadToDrop[3], RoadToDrop[4] }));
            m.stops.Add(grove);
            var fromQuarry = Concat(QuarryToRoad, new[] { RoadMiddle });
            var quarry = Stop(m, "Quarry", CartDestination.Depot, new[] { "OpenQuarry" }, Concat(fromQuarry, RoadToDepot));
            quarry.earlyTrack.AddRange(Concat(fromQuarry, RoadToDrop));
            m.stops.Add(quarry);
            var fromMine = new[] { MineStop, MineGate, RowRoad, QuarryToRoad[2], RoadMiddle };
            var mine = Stop(m, "Mine", CartDestination.Depot, new[] { "OldMineEntrance" }, Concat(fromMine, RoadToDepot));
            mine.earlyTrack.AddRange(Concat(fromMine, RoadToDrop));
            m.stops.Add(mine);
            // Straight to the portal: crates are finished goods (no early branch).
            m.stops.Add(Stop(m, "Workshop", CartDestination.Portal, new[] { "WorkshopRow" }, WorkshopToPortal));
            m.stops.Add(Stop(m, "Production", CartDestination.Portal, new[] { "ProductionYard" }, ProductionToPortal()));
        }

        static MapLayout.StopEntry Stop(MapLayout m, string id, CartDestination to, string[] serves, Vector3[] track)
        {
            var s = new MapLayout.StopEntry { id = id, position = track[0], destination = to };
            var dir = track[1] - track[0];
            s.yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg; // the cart faces down its track
            s.track.AddRange(track);
            s.serves.AddRange(serves);
            foreach (var d in serves) m.District(d).cartStop = id;
            return s;
        }

        // ───────────── helpers ─────────────

        /// <summary>The first <paramref name="count"/> plots, nearest <paramref name="gate"/> first (ties keep their order).</summary>
        static List<MapLayout.PlotSpot> NearestFirst(List<MapLayout.PlotSpot> plots, Vector3 gate, int count)
        {
            var order = new List<int>();
            for (int i = 0; i < plots.Count; i++) order.Add(i);
            var g = Flat(gate);
            order.Sort((a, b) =>
            {
                int c = Vector2.Distance(Flat(plots[a].position), g).CompareTo(Vector2.Distance(Flat(plots[b].position), g));
                return c != 0 ? c : a.CompareTo(b);
            });
            var result = new List<MapLayout.PlotSpot>();
            for (int i = 0; i < count && i < order.Count; i++) result.Add(plots[order[i]]);
            return result;
        }

        /// <summary>An outline from x, z pairs.</summary>
        static List<Vector2> P(params float[] xz)
        {
            var list = new List<Vector2>(xz.Length / 2);
            for (int i = 0; i + 1 < xz.Length; i += 2) list.Add(new Vector2(xz[i], xz[i + 1]));
            return list;
        }

        static Vector2 Flat(Vector3 v) => new(v.x, v.z);

        static Rect BoundsOf(List<Vector2> outline)
        {
            var min = outline[0];
            var max = outline[0];
            foreach (var p in outline) { min = Vector2.Min(min, p); max = Vector2.Max(max, p); }
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        static Vector3[] Concat(Vector3[] a, Vector3[] b)
        {
            var r = new Vector3[a.Length + b.Length];
            a.CopyTo(r, 0);
            b.CopyTo(r, a.Length);
            return r;
        }
    }
}
