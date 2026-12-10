using System.Collections.Generic;
using GraveyardShift.Core.Map;
using GraveyardShift.Data;
using GraveyardShift.EditorTools;
using NUnit.Framework;
using UnityEngine;

namespace GraveyardShift.Tests
{
    /// <summary>The generated default map layout (piece 4) against the spec numbers, and the layout checks themselves.</summary>
    public class MapLayoutTests
    {
        /// <summary>How close a portal track's last point must be to the deposit point (the base's pay radius is 2.5 m).</summary>
        const float PortalReach = 1.5f;

        MapLayout _layout;

        [SetUp]
        public void SetUp() => _layout = MapLayoutDefaults.Generate();

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_layout);

        static readonly string[] UnlockOrder =
        {
            "StartYard", "PottersField", "SouthField", "DeadwoodThicket", "OpenQuarry", "DrownedAcre", "ProductionYard",
            "HollowGrove", "OldMineEntrance", "ChapelRuin", "OssuaryGarden", "FamilyTerraces", "WorkshopRow", "Crypts", "Mausoleums",
        };

        [Test]
        public void EveryDistrictInTheSpec_IsLaidOut_InUnlockOrder()
        {
            var ids = new List<string>();
            foreach (var d in _layout.districts) ids.Add(d.id);
            CollectionAssert.AreEqual(UnlockOrder, ids);
        }

        [Test]
        public void PlotCounts_MatchTheSpec()
        {
            var expected = new Dictionary<string, int>
            {
                ["StartYard"] = 6, ["PottersField"] = 40, ["SouthField"] = 40, ["DrownedAcre"] = 28, ["ChapelRuin"] = 32,
                ["OssuaryGarden"] = 28, ["FamilyTerraces"] = 24, ["Crypts"] = 24, ["Mausoleums"] = 10,
            };
            foreach (var d in _layout.districts)
            {
                expected.TryGetValue(d.id, out int count);
                Assert.AreEqual(count, d.plots.Count, d.id);
            }
        }

        [Test]
        public void Plots_UseTheFootprintOfTheTierTheirDistrictReaches()
        {
            Assert.AreEqual(Footprint.Shallow, _layout.District("StartYard").footprint);
            Assert.AreEqual(Footprint.Plain, _layout.District("PottersField").footprint);
            Assert.AreEqual(Footprint.Plain, _layout.District("SouthField").footprint);
            foreach (var id in new[] { "DrownedAcre", "ChapelRuin", "OssuaryGarden", "FamilyTerraces" })
                Assert.AreEqual(Footprint.Family, _layout.District(id).footprint, id);
            Assert.AreEqual(Footprint.Crypt, _layout.District("Crypts").footprint);
            Assert.AreEqual(Footprint.Mausoleum, _layout.District("Mausoleums").footprint);
        }

        [Test]
        public void EveryPlot_FitsItsFootprintInsideItsOutline()
        {
            CollectionAssert.IsEmpty(LayoutChecks.PlotsOutsideOutline(_layout));
        }

        [Test]
        public void NoTwoPlotsOverlap()
        {
            CollectionAssert.IsEmpty(LayoutChecks.OverlappingPlots(_layout));
        }

        [Test]
        public void NoTwoDistrictOutlinesOverlap()
        {
            CollectionAssert.IsEmpty(LayoutChecks.OverlappingOutlines(_layout));
        }

        [Test]
        public void EachDistrictsPlots_AreOrderedNearestItsGateFirst()
        {
            foreach (var d in _layout.districts)
            {
                if (d.id == "StartYard") continue; // the yard has no gate: its six spots are all open from Night 1
                for (int i = 1; i < d.plots.Count && Mathf.Abs(d.plots[i].position.y - d.floorY) < 1f; i++) // another floor (the Chapel Ruin's crypt, the terraces' ledges) comes later whatever its distance
                    Assert.LessOrEqual(Flat(d.plots[i - 1].position - d.gate), Flat(d.plots[i].position - d.gate) + 1e-3f, $"{d.id} plot {i}");
            }
        }

        [Test]
        public void EveryNodeAndStationSpot_IsInsideItsDistrict()
        {
            CollectionAssert.IsEmpty(LayoutChecks.SpotsOutsideOutline(_layout));
            Assert.AreEqual(40, _layout.District("DeadwoodThicket").nodeSpots.Count, "the thicket's 40 tree spots (2026-12-08)");
            Assert.AreEqual(24, _layout.District("HollowGrove").nodeSpots.Count, "the Grove's 24 tree spots (2026-12-09)");
            Assert.AreEqual(40, _layout.District("OpenQuarry").nodeSpots.Count, "the quarry's 40 vein spots (2026-12-09)");
            Assert.AreEqual(32, _layout.District("OldMineEntrance").nodeSpots.Count, "the mine's 14 + 18 vein spots (2026-12-09)");
            CollectionAssert.AreEquivalent(new[] { "kiln", "sawmill", "smelter" }, StationIds("ProductionYard"));
            CollectionAssert.AreEquivalent(new[] { "nailpress", "bench" }, StationIds("WorkshopRow"));
        }

        [Test]
        public void EveryTrack_IsContinuous_FromItsStopToItsEnd()
        {
            Assert.AreEqual(12, _layout.stops.Count, "with the acre's, the garden's, the terraces', the thicket's, the quarry's Workshop Row's and the Production Yard's own");
            CollectionAssert.IsEmpty(LayoutChecks.BrokenTracks(_layout));
        }

        /// <summary>
        /// Final review I2 (2026-12-08): MapBuilder.Rails draws one rail set per distinct segment (keyed by rounded ends), so two
        /// tracks running along the same line must share whole segments: a partial overlap draws two rail sets on top of each other.
        /// </summary>
        [Test]
        public void Tracks_OverlapOnlyOnSharedSegments()
        {
            var segs = new List<(string who, Vector2 a, Vector2 b)>();
            foreach (var stop in _layout.stops)
                foreach (var track in new[] { stop.track, stop.earlyTrack })
                    for (int i = 0; i + 1 < track.Count; i++)
                        if ((track[i + 1] - track[i]).sqrMagnitude >= 0.01f) segs.Add((stop.id + "#" + i, XZ(track[i]), XZ(track[i + 1])));
            static Vector2Int R(Vector2 v) => new(Mathf.RoundToInt(v.x), Mathf.RoundToInt(v.y));
            var problems = new List<string>();
            for (int i = 0; i < segs.Count; i++)
                for (int j = i + 1; j < segs.Count; j++)
                {
                    var (wa, a0, a1) = segs[i];
                    var (wb, b0, b1) = segs[j];
                    bool same = (R(a0) == R(b0) && R(a1) == R(b1)) || (R(a0) == R(b1) && R(a1) == R(b0));
                    if (same) continue;
                    var d = (a1 - a0).normalized;
                    float Off(Vector2 p) => Mathf.Abs(d.x * (p.y - a0.y) - d.y * (p.x - a0.x));
                    if (Off(b0) > 0.05f || Off(b1) > 0.05f) continue; // not on one line
                    float len = (a1 - a0).magnitude, t0 = Vector2.Dot(b0 - a0, d), t1 = Vector2.Dot(b1 - a0, d);
                    float overlap = Mathf.Min(len, Mathf.Max(t0, t1)) - Mathf.Max(0f, Mathf.Min(t0, t1));
                    if (overlap > 0.1f) problems.Add($"{wa} {a0}-{a1} and {wb} {b0}-{b1} overlap {overlap:0.0} m");
                }
            Assert.IsEmpty(problems, string.Join("\n", problems));
        }

        [Test]
        public void PortalStops_EndAtThePortalBase_DepotStops_AtTheDepotAndTheEastDrop()
        {
            var portal = _layout.Site("Portal").position;
            var depot = _layout.Site("Depot");
            var drop = _layout.Site("EastDrop");
            var serves = new Dictionary<string, string[]>
            {
                ["NorthGraves"] = new[] { "PottersField" },
                ["Acre"] = new[] { "DrownedAcre" },
                ["Garden"] = new[] { "OssuaryGarden" },
                ["SouthGraves"] = new[] { "SouthField", "ChapelRuin" },
                ["Terraces"] = new[] { "FamilyTerraces" },
                ["Row"] = new[] { "Crypts", "Mausoleums" },
                ["Forest"] = new[] { "DeadwoodThicket" },
                ["Grove"] = new[] { "HollowGrove" },
                ["Quarry"] = new[] { "OpenQuarry" },
                ["Mine"] = new[] { "OldMineEntrance" },
                ["Workshop"] = new[] { "WorkshopRow" },
                ["Production"] = new[] { "ProductionYard" },
            };
            foreach (var kv in serves)
            {
                var stop = _layout.Stop(kv.Key);
                Assert.IsNotNull(stop, kv.Key);
                CollectionAssert.AreEquivalent(kv.Value, stop.serves, kv.Key);
                foreach (var d in kv.Value) Assert.AreEqual(kv.Key, _layout.District(d).cartStop, d);
                bool toDepot = kv.Key == "Forest" || kv.Key == "Grove" || kv.Key == "Quarry" || kv.Key == "Mine";
                Assert.AreEqual(toDepot ? CartDestination.Depot : CartDestination.Portal, stop.destination, kv.Key);
                var end = stop.track[stop.track.Count - 1];
                if (toDepot)
                {
                    Assert.AreEqual(depot.position.x, end.x, 0.5f, $"{kv.Key} ends over the depot's pad");
                    Assert.That(end.z - (depot.position.z + depot.size.y * 0.5f), Is.InRange(0f, 5f), $"{kv.Key} tips from the dock just north of the pad");
                    Assert.GreaterOrEqual(stop.earlyTrack.Count, 2, $"{kv.Key} has an early branch");
                    Assert.IsTrue(LayoutChecks.SiteContains(drop, stop.earlyTrack[stop.earlyTrack.Count - 1]), $"{kv.Key}'s branch ends on the east drop's pad");
                }
                else
                {
                    Assert.LessOrEqual(Flat(end - portal), PortalReach, $"{kv.Key} ends on the portal's base");
                    Assert.AreEqual(0, stop.earlyTrack.Count, $"{kv.Key} needs no early branch");
                }
            }
        }

        [Test]
        public void TheYard_Is36By30_PortalWest_CryptEast()
        {
            var b = Bounds(_layout.District("StartYard").outline);
            Assert.AreEqual(36f, b.size.x, 0.01f);
            Assert.AreEqual(30f, b.size.y, 0.01f);
            Assert.AreEqual(Vector2.zero, b.center);
            var portal = _layout.Site("Portal");
            var crypt = _layout.Site("Crypt");
            Assert.AreEqual(new Vector3(-15, 0, 0), portal.position);
            Assert.AreEqual(90f, portal.yaw, "the portal faces east");
            // Task 9: the door moved from x 15 to 17 so the yard core's crypt and stairwell, built as before, put the stair
            // top east of x 10 (the scene's PortalIsWest_CryptIsEast).
            Assert.AreEqual(new Vector3(17, 0, 0), crypt.position);
            Assert.AreEqual(270f, crypt.yaw, "the crypt faces west");
            foreach (var p in _layout.District("StartYard").plots)
            {
                Assert.GreaterOrEqual(Flat(p.position - portal.position), 5f, "a yard plot is clear of the portal");
                Assert.GreaterOrEqual(Flat(p.position - crypt.position), 5f, "a yard plot is clear of the crypt");
            }
            Assert.IsNotNull(_layout.Site("YardTree"));
            Assert.IsNotNull(_layout.Site("RowLane"));
        }

        [Test]
        public void TheRow_IsEnteredBesideThePortalFrame_NotThroughIt()
        {
            var frame = _layout.Site("PortalFrame");
            Assert.IsNotNull(frame);
            Assert.AreEqual(new Vector2(10, 2), frame.size, "the frame is 10 m across, 2 m deep");
            Assert.Less(frame.position.x, _layout.Site("Portal").position.x, "the frame stands behind (west of) the deposit point");
            CollectionAssert.IsEmpty(LayoutChecks.GatesInside(_layout.districts, frame));

            foreach (var id in new[] { "WestGateNorth", "WestGateSouth" })
            {
                var gate = _layout.Site(id);
                Assert.IsNotNull(gate, id);
                Assert.AreEqual(-18f, gate.position.x, 0.01f, $"{id} is in the yard's west edge");
                Assert.AreEqual(9f, Mathf.Abs(gate.position.z), 0.01f, id);
                Assert.AreEqual(4f, gate.size.x, 0.01f, $"{id} is 4 m wide");
                Assert.IsFalse(LayoutChecks.SiteContains(frame, gate.position), $"{id} is beside the frame");
            }

            var lane = _layout.Site("RowLane");
            float r = lane.yaw * Mathf.Deg2Rad;
            var along = new Vector3(Mathf.Sin(r), 0, Mathf.Cos(r));
            var laneEastEnd = lane.position + along * (lane.size.y * 0.5f);
            Assert.AreEqual(-40f, laneEastEnd.x, 0.01f, "the lane starts at the forecourt");
            Assert.IsFalse(LayoutChecks.SiteContains(frame, laneEastEnd));
            Assert.Less(Vector3.Distance(laneEastEnd, _layout.District("Crypts").gate), 0.01f, "the Crypts gate is at the lane's start");

            var forecourt = _layout.Site("Forecourt");
            Assert.IsNotNull(forecourt);
            Assert.IsTrue(LayoutChecks.SiteContains(forecourt, laneEastEnd + new Vector3(0.5f, 0, 0)), "the forecourt meets the lane");
            Assert.IsFalse(Outline.BoxesOverlap(new Vector2(forecourt.position.x, forecourt.position.z), forecourt.size, forecourt.yaw,
                new Vector2(frame.position.x, frame.position.z), frame.size, frame.yaw), "the forecourt is behind the frame, not in it");
            var court = new MapLayout.DistrictEntry { id = "Forecourt", outline = Corners(forecourt) };
            var withCourt = new List<MapLayout.DistrictEntry>(_layout.districts) { court };
            foreach (var line in LayoutChecks.OverlappingOutlines(withCourt))
                StringAssert.DoesNotContain("Forecourt", line, "no district covers the forecourt");
        }

        [Test]
        public void EveryGate_IsOnItsOutline()
        {
            CollectionAssert.IsEmpty(LayoutChecks.GatesOffOutline(_layout));
        }

        /// <summary>A <c>DistrictGate</c>'s +Z points out of its district (Task 7's convention): gateYaw is the outward normal of the gate's edge.</summary>
        [Test]
        public void EveryGateYaw_PointsOutOfItsDistrict()
        {
            foreach (var d in _layout.districts)
            {
                var outward = Quaternion.Euler(0f, d.gateYaw, 0f) * Vector3.forward;
                var g = new Vector2(d.gate.x, d.gate.z);
                Assert.IsFalse(Outline.Contains(d.outline, g + new Vector2(outward.x, outward.z) * 1.5f), $"{d.id}: 1.5 m along gateYaw {d.gateYaw} is still inside");
                Assert.IsTrue(Outline.Contains(d.outline, g - new Vector2(outward.x, outward.z) * 1.5f), $"{d.id}: 1.5 m against gateYaw {d.gateYaw} is not inside");
            }
        }

        [Test]
        public void NoPlot_SitsOnATrack()
        {
            CollectionAssert.IsEmpty(LayoutChecks.PlotsOnTracks(_layout));
        }

        [Test]
        public void Districts_HaveFreeOutlines_AndGraveDistrictsLookDifferent()
        {
            foreach (var d in _layout.districts)
            {
                Assert.That(d.outline.Count, Is.InRange(5, d.id == "OldMineEntrance" ? 30 : 12), $"{d.id} has a free outline, not a box");
                bool angled = false;
                for (int i = 0, j = d.outline.Count - 1; i < d.outline.Count; j = i++)
                {
                    var e = d.outline[i] - d.outline[j];
                    if (Mathf.Abs(e.x) > 0.01f && Mathf.Abs(e.y) > 0.01f) angled = true;
                }
                Assert.IsTrue(angled, $"{d.id} has an angled edge");
            }
            var graves = new[] { "PottersField", "SouthField", "DrownedAcre", "ChapelRuin", "OssuaryGarden", "FamilyTerraces" };
            var shapes = new HashSet<string>();
            var patterns = new HashSet<string>();
            foreach (var id in graves)
            {
                var d = _layout.District(id);
                Assert.IsTrue(shapes.Add(EdgeSignature(d.outline)), $"{id}'s outline is not a copy (or mirror) of another district's");
                Assert.IsTrue(patterns.Add(YawSignature(d)), $"{id}'s plots are not laid like another district's");
            }
        }

        [Test]
        public void GraveTerraces_StepWestAndUpAlongTheRow_EarlyOnesNextToTheYard()
        {
            var yard = _layout.District("StartYard");
            foreach (var side in new[] { new[] { "PottersField", "DrownedAcre", "OssuaryGarden" }, new[] { "SouthField", "ChapelRuin", "FamilyTerraces" } })
            {
                Assert.IsTrue(Touches(_layout.District(side[0]), yard), $"{side[0]} opens off the yard");
                for (int i = 1; i < side.Length; i++)
                {
                    var inner = _layout.District(side[i - 1]);
                    var outer = _layout.District(side[i]);
                    Assert.Less(Bounds(outer.outline).center.x, Bounds(inner.outline).center.x, $"{outer.id} lies west of {inner.id}");
                    if (outer.id == "DrownedAcre") Assert.AreEqual(inner.floorY, outer.floorY, "the acre lies level with the field it drains");
                    else Assert.Greater(outer.floorY, inner.floorY, $"{outer.id} is higher than {inner.id}");
                    Assert.IsTrue(Touches(outer, inner), $"{outer.id} is reached through {inner.id}");
                }
                Assert.Less(Bounds(_layout.District(side[2]).outline).xMin, -94f, $"{side[2]} reaches beside the Mausoleums half");
            }
        }

        static readonly string[] ThicketSites = { "ThicketShackA", "ThicketShackB", "ThicketLogsA", "ThicketLogsB" };

        /// <summary>Map rework, piece 2 (2026-12-08): the thicket in slot 3, right of the Potter's Field, its gate on the spur.</summary>
        [Test]
        public void DeadwoodThicket_HasItsShape()
        {
            var d = _layout.District("DeadwoodThicket");
            Assert.AreEqual(0f, d.floorY, 1e-4f, "flat, at yard level");
            foreach (var v in d.outline)
            {
                Assert.That(v.x, Is.InRange(4f, 37f), "inside slot 3 (x)");
                Assert.That(v.y, Is.InRange(19f, 73f), "inside slot 3 (z)");
            }
            Assert.Less(Vector3.Distance(d.gate, new Vector3(24, 0, 20)), 0.5f, "the gate opens onto the spur");
            Assert.Less(Vector2.Distance(XZ(d.landmark), new Vector2(22, 65)), 3f, "the hollow tree at the back");
            Assert.AreEqual(1, d.paths.Count, "one path");
            var path = d.paths[0].points;
            Assert.Less(Vector2.Distance(path[0], XZ(d.gate)), 3f, "the path starts at the gate");
            Assert.Less(Vector2.Distance(path[path.Count - 1], XZ(d.landmark)), 6f, "and ends at the hollow tree");
            foreach (var id in ThicketSites) Assert.IsNotNull(_layout.Site(id), id);
        }

        [Test]
        public void DeadwoodThicket_TreeSpots_AreClear()
        {
            var d = _layout.District("DeadwoodThicket");
            var size = new Vector2(2f, 2f);
            var track = _layout.Stop("Forest").track;
            var path = d.paths[0];
            Assert.AreEqual(40, d.nodeSpots.Count);
            for (int i = 0; i < d.nodeSpots.Count; i++)
            {
                var at = XZ(d.nodeSpots[i]);
                Assert.AreEqual(0f, d.nodeSpots[i].y, 1e-4f);
                Assert.IsTrue(Outline.BoxInside(d.outline, at, size, 0f), $"the tree at {at} is inside, clear of the edge");
                for (int k = 1; k < path.points.Count; k++)
                    Assert.GreaterOrEqual(FieldLayout.DistanceToSegment(at, path.points[k - 1], path.points[k]), path.width * 0.5f + 1f - 1e-3f, $"the tree at {at} keeps off the path");
                for (int k = 1; k < track.Count; k++)
                    Assert.GreaterOrEqual(FieldLayout.DistanceToSegment(at, XZ(track[k - 1]), XZ(track[k])), 3f - 1e-3f, $"the tree at {at} keeps off the cart track");
                Assert.GreaterOrEqual(Vector2.Distance(at, XZ(d.gate)), 4f, $"the tree at {at} keeps off the gate");
                Assert.GreaterOrEqual(Vector2.Distance(at, XZ(d.landmark)), 3.5f, $"the tree at {at} keeps off the hollow tree");
                foreach (var id in ThicketSites)
                {
                    var site = _layout.Site(id);
                    Assert.GreaterOrEqual(FieldLayout.DistanceToBox(at, XZ(site.position), site.size, site.yaw), 1f - 1e-3f, $"the tree at {at} keeps off {id}");
                }
                for (int j = 0; j < i; j++)
                    Assert.GreaterOrEqual(Vector2.Distance(at, XZ(d.nodeSpots[j])), 3.5f - 1e-3f, $"trees at {at} and {XZ(d.nodeSpots[j])} are apart");
            }
        }

        /// <summary>Map rework, piece 3 (2026-12-09): the Production Yard swapped sides with the Hollow Grove; everything in it faces the road.</summary>
        [Test]
        public void ProductionYard_IsSouthOfTheRoad()
        {
            var d = _layout.District("ProductionYard");
            foreach (var v in d.outline) Assert.LessOrEqual(v.y, -4f, "south of the road");
            Assert.AreEqual(-4f, d.gate.z, 0.01f, "its gate is on the road");
            Assert.Less(Mathf.Abs(Mathf.DeltaAngle(d.gateYaw, 0f)), 1f, "opening north");
            var depot = _layout.Site("Depot");
            Assert.IsTrue(Outline.BoxInside(d.outline, XZ(depot.position), depot.size, depot.yaw), "the depot stands in the yard");
            Assert.AreEqual(d.floorY, depot.position.y, 0.01f, "on its floor");
            Assert.AreEqual(-2f, d.floorY, 0.01f, "2 m below the road");
            foreach (var st in d.stations)
            {
                Assert.IsTrue(Outline.Contains(d.outline, XZ(st.position)), st.stationId);
                Assert.AreEqual(d.floorY, st.position.y, 0.01f, st.stationId + " stands on the sunken floor");
                var front = Quaternion.Euler(0f, st.yaw, 0f) * Vector3.forward;
                Assert.Greater(Vector3.Dot(front, (depot.position - st.position).normalized), 0.8f, st.stationId + " faces the cart drop");
                Assert.Greater(FieldLayout.DistanceToBox(XZ(st.position), XZ(depot.position), depot.size, depot.yaw), 4f, st.stationId + " is clear of the depot's pad");
            }
        }

        static readonly string[] GroveGiants = { "GroveGiantA", "GroveGiantB", "GroveGiantC" };

        /// <summary>Map rework, piece 3 (2026-12-09): the Grove in slot 7, right of the thicket, its gate on the road.</summary>
        [Test]
        public void HollowGrove_HasItsShape()
        {
            var d = _layout.District("HollowGrove");
            Assert.AreEqual(0f, d.floorY, 1e-4f, "flat, at yard level");
            var b = Bounds(d.outline);
            Assert.AreEqual(new Vector2(34.5f, 4), b.min, "from the road, right of the thicket");
            Assert.AreEqual(new Vector2(72, 53), b.max, "about 38 x 49 m");
            Assert.IsFalse(Outline.Contains(d.outline, new Vector2(36f, 5f)), "the road corner is cut off at an angle (owner's survey note, 2026-12-09)");
            Assert.Less(Vector3.Distance(d.gate, new Vector3(34.5f, 0, 15)), 0.1f, "the gate is on the west side, by the thicket's (owner's survey note, 2026-12-09)");
            Assert.Less(Mathf.Abs(Mathf.DeltaAngle(d.gateYaw, 270f)), 1f, "opening west");
            float shared = 0f;
            foreach (var (p, q) in OutlineFences.SharedEdges(d.outline, _layout.District("DeadwoodThicket").outline)) shared += Vector2.Distance(p, q);
            Assert.GreaterOrEqual(shared, 10f, "it meets the thicket along an edge, for the passage");
            Assert.Greater(d.landmark.z, 35f, "the giants' ring is at the back");
            Assert.AreEqual(1, d.paths.Count, "one path");
            var path = d.paths[0].points;
            Assert.Less(Vector2.Distance(path[0], XZ(d.gate)), 3f, "the path starts at the gate");
            Assert.Less(Vector2.Distance(path[path.Count - 1], XZ(d.landmark)), 2f, "and ends inside the ring");
            foreach (var id in GroveGiants)
            {
                var site = _layout.Site(id);
                Assert.IsNotNull(site, id);
                Assert.AreEqual(5.5f, Vector2.Distance(XZ(site.position), XZ(d.landmark)), 0.1f, id + " stands on the ring");
                Assert.IsTrue(Outline.BoxInside(d.outline, XZ(site.position), site.size, 0f), id + " is inside");
                for (int k = 1; k < path.Count; k++)
                    Assert.GreaterOrEqual(FieldLayout.DistanceToSegment(XZ(site.position), path[k - 1], path[k]), site.size.x * 0.5f + 1.25f, id + " keeps off the path");
            }
        }

        [Test]
        public void HollowGrove_TreeSpots_AreClear()
        {
            var d = _layout.District("HollowGrove");
            var size = new Vector2(3f, 3f);
            var track = _layout.Stop("Grove").track;
            var path = d.paths[0];
            Vector2 passage = default;
            foreach (var edge in OutlineFences.SharedEdges(d.outline, _layout.District("DeadwoodThicket").outline)) passage = OutlineFences.PassageOn(edge);
            Assert.AreEqual(24, d.nodeSpots.Count);
            for (int i = 0; i < d.nodeSpots.Count; i++)
            {
                var at = XZ(d.nodeSpots[i]);
                Assert.AreEqual(0f, d.nodeSpots[i].y, 1e-4f);
                Assert.IsTrue(Outline.BoxInside(d.outline, at, size, 0f), $"the tree at {at} is inside, clear of the edge");
                for (int k = 1; k < path.points.Count; k++)
                    Assert.GreaterOrEqual(FieldLayout.DistanceToSegment(at, path.points[k - 1], path.points[k]), path.width * 0.5f + 1.5f - 1e-3f, $"the tree at {at} keeps off the path");
                for (int k = 1; k < track.Count; k++)
                    Assert.GreaterOrEqual(FieldLayout.DistanceToSegment(at, XZ(track[k - 1]), XZ(track[k])), 3f - 1e-3f, $"the tree at {at} keeps off the cart track");
                Assert.GreaterOrEqual(Vector2.Distance(at, XZ(d.gate)), 4f, $"the tree at {at} keeps off the gate");
                Assert.GreaterOrEqual(Vector2.Distance(at, passage), 4f, $"the tree at {at} keeps off the thicket passage");
                foreach (var id in GroveGiants)
                    Assert.GreaterOrEqual(Vector2.Distance(at, XZ(_layout.Site(id).position)), _layout.Site(id).size.x * 0.5f + 2f, $"the tree at {at} keeps off {id}");
                for (int j = 0; j < i; j++)
                    Assert.GreaterOrEqual(Vector2.Distance(at, XZ(d.nodeSpots[j])), 5f - 1e-3f, $"trees at {at} and {XZ(d.nodeSpots[j])} are apart");
            }
            foreach (var spot in _layout.District("DeadwoodThicket").nodeSpots)
                Assert.GreaterOrEqual(Vector2.Distance(XZ(spot), passage), 2.5f, "and no thicket tree blocks the passage");
        }

        /// <summary>Map rework, piece 4 (2026-12-09): the quarry in slot 4, right of the Grove, its gate on the road, the crane where the cut walls meet.</summary>
        [Test]
        public void OpenQuarry_HasItsShape()
        {
            var d = _layout.District("OpenQuarry");
            Assert.AreEqual(0f, d.floorY, 1e-4f, "flat, at yard level");
            var b = Bounds(d.outline);
            Assert.AreEqual(new Vector2(72, 4), b.min, "from the road, right of the Grove");
            Assert.AreEqual(new Vector2(115, 52), b.max, "43 x 48 m");
            Assert.Less(Vector3.Distance(d.gate, new Vector3(84, 0, 4)), 0.1f, "the gate is on the road");
            Assert.Less(Mathf.Abs(Mathf.DeltaAngle(d.gateYaw, 180f)), 1f, "opening south");
            var shared = OutlineFences.SharedEdges(d.outline, _layout.District("HollowGrove").outline);
            Assert.AreEqual(1, shared.Count, "it meets the Grove along one edge, for the passage");
            Assert.GreaterOrEqual(Vector2.Distance(shared[0].a, shared[0].b), 10f);
            Assert.Less(Vector2.Distance(OutlineFences.PassageOn(shared[0]), new Vector2(72, 28)), 0.1f, "the passage the veins keep off");
            var crane = _layout.Site("QuarryCrane").position;
            Assert.IsTrue(crane.x > 95f && crane.z > 35f, "the crane is in the far corner, where the walls meet");
        }

        [Test]
        public void OldMine_HasItsYardAndCavern_VeinsSpreadOverBoth()
        {
            var d = _layout.District("OldMineEntrance");
            Assert.AreEqual(0f, d.floorY, 1e-4f, "flat, at yard level");
            Assert.Less(Vector3.Distance(d.gate, new Vector3(120, 0, 0)), 0.1f, "the gate is at the road's end");
            Assert.Less(Mathf.Abs(Mathf.DeltaAngle(d.gateYaw, 270f)), 1f, "opening west");
            for (float x = 121f; x < 198f; x += 1f) Assert.IsTrue(Outline.Contains(d.outline, new Vector2(x, 0f)), $"straight in from the gate to the back of the cavern, x {x}");
            Assert.IsFalse(Outline.Contains(d.outline, new Vector2(154f, 8f)), "rock either side of the tunnel");
            Assert.IsFalse(Outline.Contains(d.outline, new Vector2(154f, -8f)));
            int outside = 0, inside = 0;
            var track = _layout.Stop("Mine").track;
            for (int i = 0; i < d.nodeSpots.Count; i++)
            {
                var at = XZ(d.nodeSpots[i]);
                Assert.IsTrue(Outline.BoxInside(d.outline, at, new Vector2(4f, 4f), 0f), $"the vein at {at} is clear of the rock");
                if (at.x < 148f) outside++; else if (at.x > 160f) inside++;
                for (int k = 1; k < track.Count; k++)
                    Assert.GreaterOrEqual(FieldLayout.DistanceToSegment(at, XZ(track[k - 1]), XZ(track[k])), 2.5f, $"the vein at {at} keeps off the cart track");
                for (int j = 0; j < i; j++)
                    Assert.GreaterOrEqual(Vector2.Distance(at, XZ(d.nodeSpots[j])), 3.5f, $"veins at {at} and {XZ(d.nodeSpots[j])} are apart");
            }
            Assert.AreEqual(14, outside, "iron in the yard");
            int north = 0;
            foreach (var n in d.nodeSpots) if (n.x < 148f && n.z > 0f) north++;
            Assert.GreaterOrEqual(north, 2, "some of it north of the track");
            Assert.AreEqual(18, inside, "rich iron in the cavern");
            Assert.Greater(_layout.Stop("Mine").position.x, 160f, "the cart waits in the cavern");
        }

        [Test]
        public void OpenQuarry_VeinSpots_AreClear_AndSpreadOverTheFloor()
        {
            var d = _layout.District("OpenQuarry");
            var size = new Vector2(2f, 2f);
            var track = _layout.Stop("Quarry").track;
            var path = d.paths[0];
            var passage = new Vector2(72, 28);
            Assert.AreEqual(40, d.nodeSpots.Count);
            var quarters = new int[4];
            for (int i = 0; i < d.nodeSpots.Count; i++)
            {
                var at = XZ(d.nodeSpots[i]);
                Assert.IsTrue(Outline.BoxInside(d.outline, at, size + Vector2.one * 2f, 0f), $"the vein at {at} is inside, clear of the cut walls");
                for (int k = 1; k < path.points.Count; k++)
                    Assert.GreaterOrEqual(FieldLayout.DistanceToSegment(at, path.points[k - 1], path.points[k]), path.width * 0.5f + 1f - 1e-3f, $"the vein at {at} keeps off the path");
                for (int k = 1; k < track.Count; k++)
                    Assert.GreaterOrEqual(FieldLayout.DistanceToSegment(at, XZ(track[k - 1]), XZ(track[k])), 2.5f - 1e-3f, $"the vein at {at} keeps off the cart track");
                Assert.GreaterOrEqual(Vector2.Distance(at, passage), 4f, $"the vein at {at} keeps off the Grove passage");
                Assert.GreaterOrEqual(Vector2.Distance(at, XZ(_layout.Site("QuarryCrane").position)), 5f, $"the vein at {at} keeps off the crane");
                for (int j = 0; j < i; j++)
                    Assert.GreaterOrEqual(Vector2.Distance(at, XZ(d.nodeSpots[j])), 3.5f, $"veins at {at} and {XZ(d.nodeSpots[j])} are apart");
                quarters[(at.x > 93.5f ? 1 : 0) + (at.y > 28f ? 2 : 0)]++;
            }
            foreach (int n in quarters) Assert.GreaterOrEqual(n, 6, "every quarter of the floor has work: " + string.Join(", ", quarters));
            foreach (var spot in _layout.District("HollowGrove").nodeSpots)
                Assert.GreaterOrEqual(Vector2.Distance(XZ(spot), passage), 3f, "and no Grove tree blocks the passage");
        }

        /// <summary>Map rework, piece 6: a small square across from the quarry, its two stations facing each other over it.</summary>
        [Test]
        public void WorkshopRow_IsASquare_ItsStationsFacingEachOther()
        {
            var d = _layout.District("WorkshopRow");
            var b = Bounds(d.outline);
            Assert.AreEqual(new Vector2(30, 26), b.size);
            Assert.AreEqual(-4f, d.gate.z, 1e-3f, "its gate is on the road");
            Assert.AreEqual(0f, d.gateYaw, 1e-2f, "facing north");
            MapLayout.StationSpot press = default, bench = default;
            foreach (var st in d.stations) if (st.stationId == "bench") bench = st; else press = st;
            Assert.Less(press.position.x, d.gate.x - 8f, "the press on the west side");
            Assert.Greater(bench.position.x, d.gate.x + 8f, "the bench on the east");
            Vector3 Out(MapLayout.StationSpot s) => Quaternion.Euler(0f, s.yaw, 0f) * Vector3.forward;
            Assert.Greater(Vector3.Dot(Out(press), (bench.position - press.position).normalized), 0.99f, "the press faces the bench");
            Assert.Greater(Vector3.Dot(Out(bench), (press.position - bench.position).normalized), 0.99f, "and the bench the press");
            Assert.IsTrue(Outline.Contains(d.outline, XZ(_layout.Stop("Workshop").position)), "the coffin cart waits inside");
        }

        /// <summary>Map rework, piece 8 (2026-12-10): the forgotten farm, south of the yard, 40 graves along its trails.</summary>
        [Test]
        public void SouthField_HasItsShape()
        {
            var d = _layout.District("SouthField");
            Assert.AreEqual(0f, d.floorY, 1e-4f, "flat, at yard level");
            Assert.AreEqual(new Vector3(-10, 0, -15), d.gate, "the gate stays on the yard's south fence");
            var b = Bounds(d.outline);
            Assert.That(b.size.x, Is.InRange(48f, 56f), "about 50 m wide");
            Assert.That(b.size.y, Is.InRange(52f, 60f), "about 56 m deep");
            var chapel = _layout.District("ChapelRuin");
            Assert.IsTrue(HasEdge(d.outline, new Vector2(-23, -32), new Vector2(-20, -50)) && HasEdge(chapel.outline, new Vector2(-23, -32), new Vector2(-20, -50)), "it shares its west edge with the Chapel Ruin");
            var stop = _layout.Stop("SouthGraves");
            Assert.IsTrue(Outline.Contains(d.outline, XZ(stop.position)), "the cart waits inside the field");
            Assert.Less(Vector3.Distance(stop.position, d.gate), 10f, "just inside the gate");
            var farm = new[] { GraveyardShift.EditorTools.MapLayoutDefaults.Scarecrow, GraveyardShift.EditorTools.MapLayoutDefaults.Barn,
                GraveyardShift.EditorTools.MapLayoutDefaults.Windmill, GraveyardShift.EditorTools.MapLayoutDefaults.Well, GraveyardShift.EditorTools.MapLayoutDefaults.Plough };
            foreach (var at in farm) Assert.IsTrue(Outline.Contains(d.outline, XZ(at)), $"{at} is inside the field");
            var size = Footprints.Of(Footprint.Plain);
            foreach (var plot in d.plots)
            {
                var at = XZ(plot.position);
                Assert.Greater(at.y, -60.5f, "the farmyard in front of the barn is clear");
                foreach (var f in farm) Assert.Greater(FieldLayout.DistanceToBox(XZ(f), at, size, plot.yaw), 1.8f, $"the plot at {at} keeps off {f}");
                foreach (var path in d.paths)
                    for (int i = 1; i < path.points.Count; i++)
                        Assert.GreaterOrEqual(FieldLayout.DistanceToBox(path.points[i], at, size, plot.yaw), path.width * 0.5f + 0.5f - 1e-3f, $"the plot at {at} keeps off the trail");
            }
        }

        /// <summary>Map rework, piece 9 (2026-12-10): the chapel in the raised churchyard, 32 graves, the six in the crypt last.</summary>
        [Test]
        public void ChapelRuin_HasItsShape()
        {
            var d = _layout.District("ChapelRuin");
            Assert.AreEqual(1.5f, d.floorY, 1e-4f);
            Assert.AreEqual(new Vector3(-21.5f, 1.5f, -41), d.gate, "the gate opens onto the South Field");
            var crypt = GraveyardShift.EditorTools.ChapelGreybox.Crypt;
            float floor = GraveyardShift.EditorTools.ChapelGreybox.CryptFloor;
            Assert.Greater(floor, GraveyardShift.Gameplay.NightController.BreakroomBelowY, "the crypt is not taken for the breakroom");
            var dug = new Rect(crypt.x - 0.6f, crypt.y - 0.6f, crypt.width + 0.6f, crypt.height + 1.2f);
            for (int i = 0; i < d.plots.Count; i++)
            {
                var p = d.plots[i].position;
                bool last = i >= 26;
                Assert.AreEqual(last ? floor : d.floorY, p.y, 1e-4f, $"plot {i}: the crypt's six are the last");
                foreach (var q in new[] { new Vector2(-1.65f, -2f), new Vector2(1.65f, -2f), new Vector2(1.65f, 2f), new Vector2(-1.65f, 2f) })
                {
                    var r = Quaternion.Euler(0f, d.plots[i].yaw, 0f) * new Vector3(q.x, 0f, q.y);
                    Assert.AreEqual(last, dug.Contains(new Vector2(p.x + r.x, p.z + r.z)), $"plot {i} at {p} is {(last ? "in" : "off")} the crypt");
                }
                foreach (var path in d.paths)
                    for (int k = 1; k < path.points.Count; k++)
                        Assert.Greater(FieldLayout.DistanceToBox(path.points[k], XZ(p), Footprints.Of(Footprint.Family), d.plots[i].yaw), path.width * 0.5f, $"plot {i} keeps off the trails");
            }
        }

        /// <summary>Map rework, piece 10 (2026-12-10): the family hill, eight graves to a ledge, the bottom one's first.</summary>
        [Test]
        public void FamilyTerraces_HasItsShape()
        {
            var d = _layout.District("FamilyTerraces");
            var b = Bounds(d.outline);
            Assert.That(b.size.x, Is.InRange(48f, 54f), "about 50 m wide");
            Assert.That(b.size.y, Is.InRange(52f, 60f), "about 56 m deep");
            for (int i = 0; i < d.plots.Count; i++)
            {
                var p = d.plots[i].position;
                float want = i < 8 ? 3f : i < 16 ? 6f : 9f;
                Assert.AreEqual(want, p.y, 1e-4f, $"plot {i}'s ledge");
                foreach (var q in new[] { new Vector3(-1.65f, 0f, -2f), new Vector3(1.65f, 0f, -2f), new Vector3(1.65f, 0f, 2f), new Vector3(-1.65f, 0f, 2f) })
                    Assert.AreEqual(want, d.FloorAt(XZ(p + Quaternion.Euler(0f, d.plots[i].yaw, 0f) * q)), $"plot {i} at {p} lies whole on its ledge");
                foreach (var path in d.paths)
                    for (int k = 1; k < path.points.Count; k++)
                        Assert.Greater(FieldLayout.DistanceToBox(path.points[k], XZ(p), Footprints.Of(Footprint.Family), d.plots[i].yaw), path.width * 0.5f, $"plot {i} keeps off the trails");
            }
            Assert.IsTrue(Outline.Contains(d.outline, XZ(_layout.Stop("Terraces").position)), "its cart waits inside");
        }

        /// <summary>Map rework, piece 13 (2026-12-10): the Drowned Acre, level with the Potter's Field, its graves on firm ground.</summary>
        [Test]
        public void DrownedAcre_HasItsShape()
        {
            var d = _layout.District("DrownedAcre");
            Assert.AreEqual(-1f, d.floorY, 1e-4f, "level with the Potter's Field");
            Assert.AreEqual(new Vector3(-38, -1, 35), d.gate);
            float water = 0f;
            foreach (var pool in GraveyardShift.EditorTools.AcreGreybox.Pools) water += Mathf.PI * pool.w * pool.w;
            Assert.Less(water, 320f, "not too flooded (owner): most of its 1,600 m2 is firm");
            var size = Footprints.Of(Footprint.Family);
            foreach (var p in d.plots)
            {
                Assert.AreEqual(-1f, p.position.y, 1e-4f, "on its floor");
                foreach (var pool in d.puddles) // the pools and the channels between them
                    Assert.Greater(FieldLayout.DistanceToBox(new Vector2(pool.x, pool.z), XZ(p.position), size, p.yaw), pool.w, "on firm ground");
                foreach (var path in d.paths)
                    for (int i = 1; i < path.points.Count; i++)
                        for (int k = 0; k <= 10; k++)
                            Assert.Greater(FieldLayout.DistanceToBox(Vector2.Lerp(path.points[i - 1], path.points[i], k / 10f), XZ(p.position), size, p.yaw), path.width * 0.5f, "off the paths");
            }
            Assert.IsTrue(Outline.Contains(d.outline, XZ(_layout.Stop("Acre").position)), "its cart waits inside");
        }

        /// <summary>Map rework, piece 12 (2026-12-10): beds of graves either side of the path from the gate to the fountain, each grave's open side clear.</summary>
        [Test]
        public void OssuaryGarden_HasItsShape()
        {
            var d = _layout.District("OssuaryGarden");
            Assert.AreEqual(new Vector3(-77, 3, 52), d.gate);
            Assert.AreEqual(90f, d.gateYaw, 0.1f, "out onto the Drowned Acre");
            var list = _layout.District("DrownedAcre").outline;
            Assert.IsTrue(HasEdge(list, new Vector2(-77, 56), new Vector2(-77, 34)) || HasEdge(list, new Vector2(-77, 34), new Vector2(-77, 56)), "the Drowned Acre's west edge is the garden's east one");
            var pool = XZ(GraveyardShift.EditorTools.OssuaryGreybox.Pool);
            foreach (var p in d.plots)
            {
                Assert.Greater(Mathf.Abs(p.position.z - 52f), 4.4f, "the main path is clear");
                Assert.Greater(Vector2.Distance(XZ(p.position), pool), 8f, "the fountain's round is clear");
            }
            for (int i = 0; i < 8; i++) Assert.Less(Flat(d.plots[i].position - d.gate), Flat(d.plots[27].position - d.gate), "the first beds are by the gate");
        }

        /// <summary>Map rework, piece 11 (2026-12-10): a straight street of crypts and a round plaza of mausoleums, with room left for the portal's tomb.</summary>
        [Test]
        public void WestLane_HasItsShape()
        {
            var street = _layout.District("Crypts");
            var plaza = _layout.District("Mausoleums");
            Assert.AreEqual(new Vector3(-104, 0, 0), plaza.gate, "the second gate at the street's far end");
            Assert.IsTrue(HasEdge(street.outline, new Vector2(-104, 8), new Vector2(-104, -8)) && HasEdge(plaza.outline, new Vector2(-104, -8), new Vector2(-104, 8)), "they share the second gate's wall");
            int north = 0;
            foreach (var p in street.plots)
            {
                Assert.AreEqual(5f, Mathf.Abs(p.position.z), 1e-3f, "along the road");
                Assert.AreEqual(p.position.z > 0f ? 180f : 0f, p.yaw, 1e-3f, "its door faces the road");
                if (p.position.z > 0f) north++;
            }
            Assert.AreEqual(12, north, "twelve a side");
            var middle = XZ(GraveyardShift.EditorTools.LaneGreybox.Fountain);
            foreach (var p in plaza.plots)
            {
                Assert.AreEqual(22f, Vector2.Distance(XZ(p.position), middle), 0.01f, "on the ring");
                var front = Quaternion.Euler(0f, p.yaw, 0f) * Vector3.forward;
                Assert.Greater(Vector2.Dot(XZ(front), (middle - XZ(p.position)).normalized), 0.99f, "its door faces the fountain");
            }
            // The room kept for the portal's tomb (owner, 2026-12-10).
            var room = _layout.Site("PortalTomb");
            Assert.IsNotNull(room);
            var box = Bounds(Corners(room));
            Assert.That(box.width, Is.InRange(12f, 20f), "deep enough for a building");
            foreach (var d in _layout.districts)
                if (d.id != "StartYard")
                    Assert.IsFalse(Outline.BoxesOverlap(box.center, box.size, 0f, Bounds(d.outline).center, Bounds(d.outline).size, 0f) && System.Array.Exists(d.outline.ToArray(), v => box.Contains(v)), $"{d.id} keeps out of it");
            foreach (var s in _layout.stops)
                for (int i = 1; i < s.track.Count; i++)
                    for (int k = 0; k <= 20; k++)
                        Assert.IsFalse(LayoutChecks.SiteContains(room, Vector3.Lerp(s.track[i - 1], s.track[i], k / 20f)), $"{s.id}'s cart goes round it");
        }

        [Test]
        public void PottersField_HasItsShape()
        {
            var d = _layout.District("PottersField");
            Assert.AreEqual(-1f, d.floorY, 1e-4f, "sunken a metre below the yard");
            Assert.AreEqual(new Vector3(-9, 0, 15), d.gate, "the gate stays on the yard's north fence");
            Assert.AreEqual(40, d.plots.Count);
            foreach (var p in d.plots) Assert.AreEqual(-1f, p.position.y, 1e-4f, "plots sit on the sunken floor");
            Assert.Less(Vector2.Distance(d.rise, new Vector2(-17, 66)), 2f, "the tree's rise at the back");
            Assert.Greater(d.riseRadius, 0f);
            Assert.That(d.paths.Count, Is.InRange(2, 4), "two to four mud paths");
            foreach (var path in d.paths) Assert.That(path.width, Is.InRange(2f, 2.5f), "a path is 2-2.5 m wide");
            Assert.That(d.puddles.Count, Is.InRange(5, 8), "five to eight puddles");
            float maxZ = float.MinValue;
            foreach (var v in d.outline) maxZ = Mathf.Max(maxZ, v.y);
            Assert.That(maxZ, Is.InRange(68f, 76f), "it runs north to about z 72");
            Assert.IsTrue(HasEdge(d.outline, new Vector2(-40, 28), new Vector2(-36, 42)), "it keeps the shared edge with the Drowned Acre");

            // Clear of every path (its half-width + 0.5 m), every puddle and the rise.
            var size = Footprints.Of(Footprint.Plain);
            foreach (var plot in d.plots)
            {
                var at = new Vector2(plot.position.x, plot.position.z);
                foreach (var path in d.paths)
                    for (int i = 1; i < path.points.Count; i++)
                        for (int k = 0; k <= 10; k++)
                            Assert.GreaterOrEqual(FieldLayout.DistanceToBox(Vector2.Lerp(path.points[i - 1], path.points[i], k / 10f), at, size, plot.yaw),
                                path.width * 0.5f + 0.5f - 1e-3f, $"the plot at {at} keeps off the path");
                foreach (var pd in d.puddles)
                    Assert.GreaterOrEqual(FieldLayout.DistanceToBox(new Vector2(pd.x, pd.z), at, size, plot.yaw), pd.w - 1e-3f, $"the plot at {at} keeps out of the puddle");
                Assert.GreaterOrEqual(FieldLayout.DistanceToBox(d.rise, at, size, plot.yaw), d.riseRadius - 1e-3f, $"the plot at {at} keeps off the rise");
            }
        }

        static bool HasEdge(List<Vector2> outline, Vector2 a, Vector2 b)
        {
            for (int i = 0, j = outline.Count - 1; i < outline.Count; j = i++)
                if ((outline[j] == a && outline[i] == b) || (outline[j] == b && outline[i] == a)) return true;
            return false;
        }

        [Test]
        public void TheMap_IsAbout330By180()
        {
            var all = new List<Vector2>();
            foreach (var d in _layout.districts) all.AddRange(d.outline);
            var b = Bounds(all);
            Assert.That(b.size.x, Is.InRange(300f, 380f), "east-west (370 with the mine's cavern and the plaza, 2026-12-10)");
            Assert.That(b.size.y, Is.InRange(160f, 200f), "north-south");
        }

        [Test]
        public void APinnedEntry_SurvivesAWrite()
        {
            var saved = ScriptableObject.CreateInstance<MapLayout>();
            try
            {
                var first = MapLayoutDefaults.Generate();
                saved.Merge(first, out _);
                Object.DestroyImmediate(first);
                var moved = new List<Vector2> { new(200, 200), new(240, 200), new(240, 230), new(200, 230) };
                saved.District("PottersField").outline = moved;
                saved.District("PottersField").pinned = true;

                var regenerated = MapLayoutDefaults.Generate();
                saved.Merge(regenerated, out var orphans);
                Object.DestroyImmediate(regenerated);

                CollectionAssert.IsEmpty(orphans);
                CollectionAssert.AreEqual(moved, saved.District("PottersField").outline, "the pinned outline is kept");
                Assert.AreEqual(_layout.District("SouthField").outline.Count, saved.District("SouthField").outline.Count);
            }
            finally { Object.DestroyImmediate(saved); }
        }

        [Test]
        public void Generate_IsDeterministic()
        {
            var again = MapLayoutDefaults.Generate();
            try
            {
                Assert.AreEqual(JsonUtility.ToJson(_layout), JsonUtility.ToJson(again));
            }
            finally { Object.DestroyImmediate(again); }
        }

        // ───────────── The checks catch what they are for ─────────────

        static MapLayout.DistrictEntry Square(string id, float x0, float z0, float side, Footprint fp = Footprint.Plain) => new()
        {
            id = id,
            footprint = fp,
            outline = new List<Vector2> { new(x0, z0), new(x0 + side, z0), new(x0 + side, z0 + side), new(x0, z0 + side) },
        };

        static MapLayout.PlotSpot Plot(float x, float z, float yaw = 0f) => new() { position = new Vector3(x, 0, z), yaw = yaw };

        [Test]
        public void Checks_FindAPlotOverTheEdge_AndOverlappingPlots()
        {
            var a = Square("A", 0, 0, 10);
            a.plots.Add(Plot(5, 5));
            a.plots.Add(Plot(5, 9)); // reaches past z = 10
            var b = Square("B", 10, 0, 10);
            b.plots.Add(Plot(5.5f, 5)); // overlaps A's first plot, though it lies in A's outline, not B's
            var list = new List<MapLayout.DistrictEntry> { a, b };

            Assert.AreEqual(2, LayoutChecks.PlotsOutsideOutline(list).Count);
            Assert.AreEqual(1, LayoutChecks.OverlappingPlots(list).Count);
            CollectionAssert.IsEmpty(LayoutChecks.OverlappingOutlines(list), "touching outlines do not overlap");
            b.outline[0] = new Vector2(9, 0);
            Assert.AreEqual(1, LayoutChecks.OverlappingOutlines(list).Count);
        }

        [Test]
        public void Checks_FindSpotsOutsideTheirDistrict()
        {
            var a = Square("A", 0, 0, 10);
            a.nodeSpots.Add(new Vector3(5, 0, 5));
            a.nodeSpots.Add(new Vector3(15, 0, 5));
            a.stations.Add(new MapLayout.StationSpot { stationId = "kiln", position = new Vector3(-1, 0, 5) });
            Assert.AreEqual(2, LayoutChecks.SpotsOutsideOutline(new List<MapLayout.DistrictEntry> { a }).Count);
        }

        [Test]
        public void Checks_FindBrokenTracks()
        {
            var stops = new List<MapLayout.StopEntry>
            {
                new() { id = "Ok", position = Vector3.zero, track = { Vector3.zero, new Vector3(50, 0, 0), new Vector3(100, 0, 0) } },
                new() { id = "Short", position = Vector3.zero, track = { Vector3.zero } },
                new() { id = "Away", position = Vector3.zero, track = { new Vector3(1, 0, 0), new Vector3(5, 0, 0) } },
                new() { id = "Gap", position = Vector3.zero, track = { Vector3.zero, new Vector3(61, 0, 0) } },
                new() { id = "BadBranch", position = Vector3.zero, track = { Vector3.zero, Vector3.one }, earlyTrack = { new Vector3(3, 0, 0), Vector3.zero } },
            };
            var problems = LayoutChecks.BrokenTracks(stops);
            Assert.AreEqual(4, problems.Count, string.Join("\n", problems));
        }

        [Test]
        public void Checks_FindGatesOffTheOutline_PlotsOnTracks_AndPointsInASite()
        {
            var a = Square("A", 0, 0, 10);
            a.gate = new Vector3(5, 0, 0);
            var b = Square("B", 20, 0, 10);
            b.gate = new Vector3(25, 0, 5); // the middle, not the edge
            Assert.AreEqual(1, LayoutChecks.GatesOffOutline(new List<MapLayout.DistrictEntry> { a, b }).Count);

            a.plots.Add(Plot(5, 5));
            var stops = new List<MapLayout.StopEntry>
            {
                new() { id = "Clear", track = { new Vector3(0, 0, 9.5f), new Vector3(10, 0, 9.5f) } },
                new() { id = "Over", earlyTrack = { new Vector3(7.2f, 0, 0), new Vector3(7.2f, 0, 10) } }, // 0.8 m off the plot's side
            };
            Assert.AreEqual(1, LayoutChecks.PlotsOnTracks(new List<MapLayout.DistrictEntry> { a }, stops).Count);

            var site = new MapLayout.SiteEntry { id = "S", position = Vector3.zero, yaw = 90, size = new Vector2(10, 2) };
            Assert.IsTrue(LayoutChecks.SiteContains(site, new Vector3(0.5f, 0, 4.5f)));
            Assert.IsFalse(LayoutChecks.SiteContains(site, new Vector3(1.5f, 0, 0)), "turned 90: 2 m deep along x");
            Assert.AreEqual(1, LayoutChecks.GatesInside(new List<MapLayout.DistrictEntry> { new() { id = "G", gate = new Vector3(0, 0, 3) } }, site).Count);
        }

        // ───────────── helpers ─────────────

        /// <summary>The outline's edge lengths, sorted: equal for copies and mirrors.</summary>
        static string EdgeSignature(List<Vector2> poly)
        {
            var lengths = new List<float>();
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++) lengths.Add(Mathf.Round(Vector2.Distance(poly[i], poly[j]) * 10f) / 10f);
            lengths.Sort();
            return string.Join(",", lengths);
        }

        /// <summary>The plots' yaws as a sorted set: one for straight rows, many for rings.</summary>
        static string YawSignature(MapLayout.DistrictEntry d)
        {
            var yaws = new SortedSet<float>();
            foreach (var p in d.plots) yaws.Add(Mathf.Round(Mathf.Repeat(p.yaw, 360f)));
            return string.Join(",", yaws);
        }

        /// <summary>True when the outlines share at least 3 m of edge.</summary>
        static bool Touches(MapLayout.DistrictEntry a, MapLayout.DistrictEntry b)
        {
            float shared = 0f;
            for (int i = 0, j = a.outline.Count - 1; i < a.outline.Count; j = i++)
            {
                var p = a.outline[j];
                var q = a.outline[i];
                int steps = Mathf.CeilToInt(Vector2.Distance(p, q) / 0.25f);
                for (int k = 0; k < steps; k++)
                {
                    var x = Vector2.Lerp(p, q, (k + 0.5f) / steps);
                    if (OnOutline(b.outline, x)) shared += Vector2.Distance(p, q) / steps;
                }
            }
            return shared >= 3f;
        }

        static bool OnOutline(List<Vector2> poly, Vector2 x)
        {
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                var ab = poly[i] - poly[j];
                float t = Mathf.Clamp01(Vector2.Dot(x - poly[j], ab) / ab.sqrMagnitude);
                if (Vector2.Distance(x, poly[j] + ab * t) < 0.05f) return true;
            }
            return false;
        }

        static List<Vector2> Corners(MapLayout.SiteEntry s)
        {
            float r = s.yaw * Mathf.Deg2Rad;
            var along = new Vector2(Mathf.Sin(r), Mathf.Cos(r)) * (s.size.y * 0.5f);
            var across = new Vector2(Mathf.Cos(r), -Mathf.Sin(r)) * (s.size.x * 0.5f);
            var c = new Vector2(s.position.x, s.position.z);
            return new List<Vector2> { c - across - along, c + across - along, c + across + along, c - across + along };
        }

        List<string> StationIds(string district)
        {
            var ids = new List<string>();
            foreach (var s in _layout.District(district).stations) ids.Add(s.stationId);
            return ids;
        }

        static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;
        static Vector2 XZ(Vector3 v) => new Vector2(v.x, v.z);

        static Rect Bounds(IReadOnlyList<Vector2> pts)
        {
            var min = pts[0];
            var max = pts[0];
            foreach (var p in pts) { min = Vector2.Min(min, p); max = Vector2.Max(max, p); }
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }
    }
}
