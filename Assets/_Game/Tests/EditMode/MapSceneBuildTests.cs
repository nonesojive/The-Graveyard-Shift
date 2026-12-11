using System.Collections.Generic;
using GraveyardShift.Core.Map;
using GraveyardShift.Data;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Districts;
using GraveyardShift.Gameplay.Stations;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The built scene on the piece 4 map (Task 9): the yard core turned so the portal is west and the breakroom crypt east,
    /// a placement and a gate for every district in the layout, every ground slab cut by grave openings, the station pads on
    /// their layout spots (none left in the yard) and one yard tree.
    /// </summary>
    public class MapSceneBuildTests
    {
        const string ScenePath = "Assets/_Game/Scenes/Graveyard.unity";
        const string LayoutPath = "Assets/_Game/Data/Map/MapLayout.asset";

        [SetUp]
        public void Open()
        {
            LootPickup.ReleaseAllLoose();
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        [TearDown]
        public void Close()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            // The scene change destroyed the pool's pickups: forget them so the next test doesn't reuse a dead one.
            typeof(LootPickup).GetMethod("ResetStatics", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).Invoke(null, null);
        }

        static MapLayout Layout()
        {
            var layout = AssetDatabase.LoadAssetAtPath<MapLayout>(LayoutPath);
            Assert.IsNotNull(layout, LayoutPath);
            return layout;
        }

        static string Path(Component c)
        {
            var t = c.transform;
            string p = t.name;
            for (t = t.parent; t != null; t = t.parent) p = t.name + "/" + p;
            return p;
        }

        [Test]
        public void PortalIsWest_CryptIsEast()
        {
            var portal = Object.FindFirstObjectByType<Portal>();
            Assert.IsNotNull(portal, "a portal in the scene");
            Assert.Less(portal.transform.position.x, -10f, "the portal stands on the yard's west side");
            var stairTop = GameObject.Find("StairTop");
            Assert.IsNotNull(stairTop, "the breakroom stair top");
            Assert.Greater(stairTop.transform.position.x, 10f, "the breakroom crypt is on the yard's east side");
            var site = Layout().Site("Portal");
            Assert.AreEqual(site.position.x, portal.transform.position.x, 0.6f, "the portal on its layout site");
            Assert.AreEqual(site.position.z, portal.transform.position.z, 0.6f, "the portal on its layout site");
        }

        [Test]
        public void EveryDistrictInTheLayout_HasAPlacementAndAGate()
        {
            var layout = Layout();
            var map = Object.FindFirstObjectByType<DistrictMap>();
            Assert.IsNotNull(map, "a DistrictMap in the scene");
            var missing = new List<string>();
            int expected = 0;
            for (int i = 0; i < layout.districts.Count; i++)
            {
                var e = layout.districts[i];
                if (e.id == "StartYard") continue;
                expected++;
                DistrictPlacement found = null;
                foreach (var p in map.Placements)
                    if (p != null && p.layoutIndex == i) found = p;
                if (found == null) { missing.Add($"{e.id}: no placement"); continue; }
                if (found.def == null || found.def.name != "District_" + e.id) missing.Add($"{e.id}: placement has def {(found.def != null ? found.def.name : "null")}");
                if (found.instance == null) { missing.Add($"{e.id}: no District instance"); continue; }
                if (found.gate == null) { missing.Add($"{e.id}: no gate"); continue; }
                var g = found.gate.transform.position;
                if (new Vector2(g.x - e.gate.x, g.z - e.gate.z).magnitude > 0.5f) missing.Add($"{e.id}: gate at {g}, layout {e.gate}");
                // The gate's +Z points out of the district.
                var outward = found.gate.transform.forward;
                var probe = new Vector2(e.gate.x + outward.x * 1.5f, e.gate.z + outward.z * 1.5f);
                if (Outline.Contains(e.outline, probe)) missing.Add($"{e.id}: gate faces into the district");
                if (found.instance.plots.Count != e.plots.Count) missing.Add($"{e.id}: {found.instance.plots.Count} plots, layout {e.plots.Count}");
                if (found.instance.nodeSpots.Count != e.nodeSpots.Count) missing.Add($"{e.id}: {found.instance.nodeSpots.Count} node spots, layout {e.nodeSpots.Count}");
            }
            Assert.AreEqual(expected, map.Count, "one placement per district (not the yard)");
            // Placements are in layout order.
            for (int i = 1; i < map.Count; i++)
                Assert.Greater(map.Placements[i].layoutIndex, map.Placements[i - 1].layoutIndex, "placements in layout order");
            Assert.IsEmpty(missing, string.Join("\n", missing));
        }

        [Test]
        public void GroundRenderers_AreMarkedGround()
        {
            int yard = 0, outer = 0, district = 0;
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var parent = r.transform.parent;
                if (parent == null) continue;
                bool isGround;
                if (parent.name == "OuterGround") { isGround = true; outer++; }
                else if (parent.name == "Ground" && parent.parent != null && parent.parent.name == "YardCore") { isGround = true; yard++; }
                else if (parent.name == "Ground" && parent.parent != null && parent.parent.name == "Map") { isGround = true; district++; }
                else isGround = false;
                if (!isGround) continue;
                Assert.AreEqual(UnityEngine.Rendering.ShadowCastingMode.Off, r.shadowCastingMode, $"{Path(r)} casts a shadow over the pits");
                foreach (var m in r.sharedMaterials)
                {
                    Assert.IsNotNull(m, $"{Path(r)} has a missing material");
                    Assert.IsFalse(m.GetShaderPassEnabled(EditorTools.GroundCutout.OutlinePass), $"{Path(r)} ({m.name}) draws its outline pass over the pits");
                    Assert.IsTrue(m.HasProperty("_StencilComp"), $"{Path(r)} ({m.name}) has no stencil to be cut by");
                    Assert.AreEqual((float)UnityEngine.Rendering.CompareFunction.NotEqual, m.GetFloat("_StencilComp"), $"{Path(r)} ({m.name}) isn't cut by grave openings");
                }
            }
            Assert.Greater(yard, 0, "the yard core's ground slabs");
            Assert.Greater(outer, 0, "the outer ground");
            Assert.GreaterOrEqual(district, Layout().districts.Count - 1, "a slab for every district");
        }

        [Test]
        public void StationPads_StandOnTheirLayoutSpots()
        {
            var layout = Layout();
            var spots = new Dictionary<string, MapLayout.StationSpot>();
            foreach (var e in layout.districts)
                foreach (var s in e.stations) spots[s.stationId] = s;
            Assert.GreaterOrEqual(spots.Count, 5, "kiln, sawmill, smelter, nail press and bench in the layout");
            var found = new HashSet<string>();
            foreach (var st in Object.FindObjectsByType<Station>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                Assert.IsNotNull(st.Def, $"{Path(st)} has a def");
                Assert.IsTrue(spots.TryGetValue(st.Def.id, out var spot), $"{st.Def.id} has a layout spot");
                var at = st.transform.position;
                Assert.AreEqual(spot.position.x, at.x, 0.05f, $"{st.Def.id} x");
                Assert.AreEqual(spot.position.z, at.z, 0.05f, $"{st.Def.id} z");
                found.Add(st.Def.id);
            }
            foreach (var id in spots.Keys) Assert.IsTrue(found.Contains(id), $"a {id} pad in the scene");
        }

        [Test]
        public void NoOldYardPads_Remain()
        {
            var yard = Layout().District("StartYard");
            foreach (var st in Object.FindObjectsByType<Station>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var p = st.transform.position;
                Assert.IsFalse(Outline.Contains(yard.outline, new Vector2(p.x, p.z)), $"{Path(st)} still stands in the yard at {p}");
            }
            foreach (var name in new[] { "KilnPad", "SawmillPad", "NailPressPad", "SmelterPad", "CoffinBenchPad" })
            {
                var go = GameObject.Find(name);
                if (go == null) continue;
                var p = go.transform.position;
                Assert.IsFalse(Outline.Contains(yard.outline, new Vector2(p.x, p.z)), $"{name} still stands in the yard");
            }
        }

        [Test]
        public void OneYardTree()
        {
            int trees = 0;
            foreach (var b in Object.FindObjectsByType<Breakable>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (b.name == "Tree") trees++;
            Assert.AreEqual(1, trees, "one breakable tree in the yard");
            var site = Layout().Site("YardTree");
            GameObject tree = null;
            foreach (var b in Object.FindObjectsByType<Breakable>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (b.name == "Tree") tree = b.gameObject;
            Assert.AreEqual(site.position.x, tree.transform.position.x, 0.3f);
            Assert.AreEqual(site.position.z, tree.transform.position.z, 0.3f);
        }

        /// <summary>
        /// Fix round 1 (review minor 11): no fence runs through a building. The yard's east side (x 18) crosses the
        /// breakroom crypt (x 17-26.7); its fence stops either side of the crypt. Every fence piece and pillar is checked
        /// against the crypt's colliders.
        /// </summary>
        [Test]
        public void NoFencePiece_RunsThroughTheCrypt()
        {
            var crypt = GameObject.Find("Graveyard/YardCore/Decor/Crypt");
            Assert.IsNotNull(crypt, "the breakroom crypt");
            var cols = crypt.GetComponentsInChildren<Collider>(true);
            Assert.IsNotEmpty(cols, "the crypt has colliders");
            var boundary = GameObject.Find("Graveyard/Boundary");
            Assert.IsNotNull(boundary, "the fences are built");
            int pieces = 0;
            var hits = new List<string>();
            foreach (var r in boundary.GetComponentsInChildren<Renderer>(true))
            {
                var t = r.transform;
                while (t != null && t.name != "Fence" && t.name != "FencePillar") t = t.parent;
                if (t == null) continue;
                pieces++;
                var b = r.bounds;
                b.Expand(-0.02f); // touching is fine, crossing is not
                foreach (var c in cols)
                    if (c.bounds.Intersects(b)) { hits.Add($"{Path(r)} at {r.bounds.center}"); break; }
            }
            Assert.Greater(pieces, 100, "fence pieces were found under Boundary");
            Assert.IsEmpty(hits, "fence pieces inside the crypt:\n" + string.Join("\n", hits));
        }

        /// <summary>
        /// Fix round 1 (review note 14): nothing opens onto a drop. Wherever two areas with different floors share an edge,
        /// every gap the fences can leave there (either area's gate on it, and the passage at its middle once both are open)
        /// sits on the raised area's ramp landing (MapBuilder builds the ramp at the raised district's gate).
        /// </summary>
        [Test]
        public void EveryGapBetweenFloors_SitsOnTheTerraceRamp()
        {
            var layout = Layout();
            var all = layout.districts;
            int checkedGaps = 0;
            var problems = new List<string>();
            for (int i = 0; i < all.Count; i++)
                for (int j = i + 1; j < all.Count; j++)
                {
                    var a = all[i];
                    var b = all[j];
                    if (a.outline == null || b.outline == null || a.outline.Count < 3 || b.outline.Count < 3) continue;
                    if (Mathf.Abs(a.floorY - b.floorY) < 0.05f) continue;
                    foreach (var shared in OutlineFences.SharedEdges(a.outline, b.outline))
                    {
                        // No passage opens between floors (DistrictMap), so the only gaps are gates: each has its own
                        // district's ramp (a raised one's runs down out of it, a sunken one's down into it).
                        foreach (var e in new[] { a, b })
                        {
                            var g = new Vector2(e.gate.x, e.gate.z);
                            if (!OnSegment(g, shared.a, shared.b, 0.5f)) continue;
                            checkedGaps++;
                            string where = $"{a.id} ({a.floorY}) | {b.id} ({b.floorY}): {e.id}'s gate at {g}";
                            var landing = GameObject.Find("Graveyard/Map/Terraces/RampLanding_" + e.id);
                            if (landing == null) { problems.Add($"{where}: {e.id} has no ramp"); continue; }
                            var l = landing.transform.position;
                            float d = Vector2.Distance(new Vector2(l.x, l.z), g);
                            if (d > 0.6f) problems.Add($"{where}: the ramp landing is {d:0.0} m away, at {l}");
                        }
                    }
                }
            Assert.IsEmpty(problems, "gaps opening onto a drop:\n" + string.Join("\n", problems));
            TestContext.WriteLine($"{checkedGaps} gaps between floors checked");
        }

        /// <summary>
        /// Task 10 (carried from Task 9's review): a ghost cart never runs through a fence, the yard's walls, the breakroom
        /// crypt or an open gate's leaf. Every layout track and early branch, flat, is checked against each fence run's
        /// blocker (all districts locked: the most fence there is), the walls' and crypt's colliders and every gate's
        /// planks swung open, each widened by the cart's half width.
        /// </summary>
        [Test]
        public void NoRail_CrossesAFenceAWallOrAnOpenGateLeaf()
        {
            const float CartHalfWidth = 0.65f;
            var boxes = new List<(string what, Vector2 c, Vector2 ax, Vector2 az, Vector2 half)>();
            void AddBox(string what, Transform t, Vector3 localCentre, Vector3 size)
            {
                var c = t.TransformPoint(localCentre);
                var right = t.right; right.y = 0f;
                var fwd = t.forward; fwd.y = 0f;
                var sc = t.lossyScale;
                boxes.Add((what, new Vector2(c.x, c.z), new Vector2(right.x, right.z).normalized, new Vector2(fwd.x, fwd.z).normalized,
                    new Vector2(Mathf.Abs(size.x * sc.x) * 0.5f + CartHalfWidth, Mathf.Abs(size.z * sc.z) * 0.5f + CartHalfWidth)));
            }

            var boundary = GameObject.Find("Graveyard/Boundary") ?? Object.FindFirstObjectByType<DistrictMap>()?.transform.Find("Boundary")?.gameObject;
            Assert.IsNotNull(boundary, "the fences are built");
            int fences = 0;
            foreach (var b in boundary.GetComponentsInChildren<BoxCollider>(true))
            {
                if (b.name != "Blocker" || b.GetComponentInParent<DistrictGate>() != null) continue;
                AddBox("fence " + Path(b), b.transform, b.center, b.size);
                fences++;
            }
            Assert.Greater(fences, 20, "fence runs were found");
            foreach (var root in new[] { "Graveyard/YardCore/PortalTomb", "Graveyard/YardCore/Decor/Crypt" })
            {
                var go = GameObject.Find(root);
                Assert.IsNotNull(go, root);
                foreach (var b in go.GetComponentsInChildren<BoxCollider>(true)) AddBox(Path(b), b.transform, b.center, b.size);
            }
            int leaves = 0;
            foreach (var gate in Object.FindObjectsByType<DistrictGate>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                gate.SetOpen(true, false);
                // Each open leaf is one combined "Bars" mesh in its hinge's space; each pillar has a "PillarCollider".
                foreach (var f in gate.GetComponentsInChildren<MeshFilter>(true))
                    if (f.name == "Bars" && f.sharedMesh != null)
                    {
                        var bounds = f.sharedMesh.bounds;
                        AddBox("open leaf " + Path(f.transform), f.transform, bounds.center, bounds.size);
                        leaves++;
                    }
                foreach (var b in gate.GetComponentsInChildren<BoxCollider>(true))
                    if (b.name == "PillarCollider") AddBox("gate pillar " + Path(b), b.transform, b.center, b.size);
            }
            Assert.Greater(leaves, 10, "gate leaves were found");

            var layout = Layout();
            var hits = new List<string>();
            foreach (var stop in layout.stops)
                foreach (var (track, which) in new[] { (stop.track, "track"), (stop.earlyTrack, "early track") })
                    for (int i = 0; i + 1 < track.Count; i++)
                    {
                        var a = new Vector2(track[i].x, track[i].z);
                        var b = new Vector2(track[i + 1].x, track[i + 1].z);
                        foreach (var box in boxes)
                            if (SegmentHitsBox(a, b, box.c, box.ax, box.az, box.half))
                                hits.Add($"{stop.id} {which} {a}->{b} crosses {box.what}");
                    }
            Assert.IsEmpty(hits, "rails through a fence, wall or gate leaf:\n" + string.Join("\n", hits));
        }

        /// <summary>A flat segment against a flat box (centre, unit axes, half extents): the slab test in the box's frame.</summary>
        static bool SegmentHitsBox(Vector2 a, Vector2 b, Vector2 c, Vector2 ax, Vector2 az, Vector2 half)
        {
            Vector2 la = new(Vector2.Dot(a - c, ax), Vector2.Dot(a - c, az));
            Vector2 lb = new(Vector2.Dot(b - c, ax), Vector2.Dot(b - c, az));
            var d = lb - la;
            float t0 = 0f, t1 = 1f;
            for (int k = 0; k < 2; k++)
            {
                float p = k == 0 ? la.x : la.y, v = k == 0 ? d.x : d.y, h = k == 0 ? half.x : half.y;
                if (Mathf.Abs(v) < 1e-6f) { if (Mathf.Abs(p) > h) return false; continue; }
                float u0 = (-h - p) / v, u1 = (h - p) / v;
                if (u0 > u1) (u0, u1) = (u1, u0);
                t0 = Mathf.Max(t0, u0);
                t1 = Mathf.Min(t1, u1);
                if (t0 > t1) return false;
            }
            return true;
        }

        /// <summary>Task 10: every layout stop has its <see cref="Gameplay.Carts.CartStop"/> and ghost cart (no collider, no light), every rail starts locked, and there is a depot.</summary>
        [Test]
        public void EveryStop_HasACartStopAndACart()
        {
            var layout = Layout();
            var stops = Object.FindObjectsByType<Gameplay.Carts.CartStop>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var e in layout.stops)
            {
                Gameplay.Carts.CartStop found = null;
                foreach (var st in stops) if (st.Id == e.id) found = st;
                Assert.IsNotNull(found, $"a CartStop for {e.id}");
                Assert.IsNotNull(found.Cart, $"{e.id} has its ghost cart");
                Assert.IsEmpty(found.Cart.GetComponentsInChildren<Collider>(true), $"{e.id}'s cart has no collider");
                Assert.IsEmpty(found.Cart.GetComponentsInChildren<Light>(true), $"{e.id}'s cart has no light");
                Assert.IsNotEmpty(found.Rails, $"{e.id} has rails");
                foreach (var r in found.Rails) Assert.AreSame(found.LockedRailMaterial, r.sharedMaterial, $"{e.id}'s rails start locked");
                Assert.AreEqual(e.destination, found.Destination, e.id);
            }
            Assert.IsNotNull(Object.FindFirstObjectByType<Gameplay.Carts.Depot>(), "a depot on the depot pad");
        }

        // ───────────── the sunken Potter's Field (map rework, piece 1) ─────────────

        static List<RaycastHit> HitsDown(Vector2 at)
        {
            var hits = new List<RaycastHit>(Physics.RaycastAll(new Vector3(at.x, 20f, at.y), Vector3.down, 40f, ~0, QueryTriggerInteraction.Ignore));
            hits.Sort((x, y) => y.point.y.CompareTo(x.point.y));
            return hits;
        }

        static float DistanceToOutline(List<Vector2> o, Vector2 p)
        {
            float best = float.MaxValue;
            for (int i = 0, j = o.Count - 1; i < o.Count; j = i++)
            {
                var ab = o[i] - o[j];
                float t = Mathf.Clamp01(Vector2.Dot(p - o[j], ab) / ab.sqrMagnitude);
                best = Mathf.Min(best, Vector2.Distance(p, o[j] + ab * t));
            }
            return best;
        }

        [Test]
        public void SunkenField_FloorBanksAndRamp()
        {
            Physics.SyncTransforms();
            var d = Layout().District("PottersField");
            var b = new Rect(d.outline[0], Vector2.zero);
            foreach (var v in d.outline) b = Rect.MinMaxRect(Mathf.Min(b.xMin, v.x), Mathf.Min(b.yMin, v.y), Mathf.Max(b.xMax, v.x), Mathf.Max(b.yMax, v.y));
            var gate = new Vector2(d.gate.x, d.gate.z);
            int probes = 0;
            for (float x = b.xMin + 2f; x < b.xMax; x += 5f)
                for (float z = b.yMin + 2f; z < b.yMax; z += 5f)
                {
                    var p = new Vector2(x, z);
                    if (!Outline.Contains(d.outline, p) || DistanceToOutline(d.outline, p) < 1.5f) continue;
                    if (Vector2.Distance(p, d.rise) < d.riseRadius + 1f || Vector2.Distance(p, gate) < 10f) continue;
                    probes++;
                    bool floor = false;
                    foreach (var h in HitsDown(p))
                        if (h.collider.name == "Slab_PottersField" && Mathf.Abs(h.point.y - d.floorY) < 0.05f) floor = true;
                    Assert.IsTrue(floor, $"the field's floor at {p} is at y {d.floorY}");
                }
            Assert.GreaterOrEqual(probes, 20, "probed enough of the field");

            Assert.IsNotNull(GameObject.Find("Graveyard/Map/Terraces/Bank_PottersField"), "stone banks round the field");
            var ramp = GameObject.Find("Graveyard/Map/Terraces/Ramp_PottersField");
            Assert.IsNotNull(ramp, "a ramp down from the gate");
            var rb = ramp.GetComponent<Collider>().bounds;
            Assert.AreEqual(0f, rb.max.y, 0.1f, "the ramp's top is level with the gate");
            Assert.AreEqual(d.floorY, rb.min.y, 0.1f, "its foot is on the floor");
            Assert.Less(Vector2.Distance(new Vector2(rb.center.x, rb.center.z), gate), 6f, "it starts at the gate");
            Assert.IsTrue(Outline.Contains(d.outline, new Vector2(rb.center.x, rb.center.z)), "it runs inward, inside the field");
            float run = Mathf.Max(rb.size.x, rb.size.z);
            Assert.LessOrEqual(Mathf.Atan2(rb.size.y, run) * Mathf.Rad2Deg, 20f, "walkable: 20 degrees at most");
        }

        /// <summary>The fill round two sunken fields that share a side covers exactly the box less both.</summary>
        [Test]
        public void OutsideOf_TwoOutlines_LeavesBothOpen()
        {
            var layout = Layout();
            var outlines = new List<IReadOnlyList<Vector2>> { layout.District("PottersField").outline, layout.District("DrownedAcre").outline };
            float Area(IReadOnlyList<Vector2> o)
            {
                float a = 0f;
                for (int i = 0, j = o.Count - 1; i < o.Count; j = i++) a += o[j].x * o[i].y - o[i].x * o[j].y;
                return Mathf.Abs(a) * 0.5f;
            }
            var box = new Rect(-90, 10, 110, 75);
            float filled = 0f;
            foreach (var q in GraveyardShift.EditorTools.MapBuilder.OutsideOf(box, outlines)) filled += Area(q);
            Assert.AreEqual(box.width * box.height - Area(outlines[0]) - Area(outlines[1]), filled, 1f);
        }

        /// <summary>The garden's wall over the acre is stone all the way down, and solid.</summary>
        [Test]
        public void OssuaryGarden_TerraceSide_ReachesTheDrownedAcre()
        {
            var side = GameObject.Find("Graveyard/Map/Terraces/Terrace_OssuaryGarden");
            Assert.IsNotNull(side);
            float lowest = float.MaxValue;
            foreach (var v in side.GetComponent<MeshFilter>().sharedMesh.vertices) lowest = Mathf.Min(lowest, side.transform.TransformPoint(v).y);
            Assert.LessOrEqual(lowest, -1f);
            Assert.IsNotNull(side.GetComponent<MeshCollider>());
        }

        [TestCase("PottersField", -20f, 45f)]
        [TestCase("DrownedAcre", -52f, 40f)]
        public void SunkenField_NoHoleAndNoRoof(string id, float atX, float atZ)
        {
            Physics.SyncTransforms();
            var layout = Layout();
            var d = layout.District(id);
            int outside = 0;
            for (int i = 0; i < d.outline.Count; i++)
            {
                var a = d.outline[i];
                var c = d.outline[(i + 1) % d.outline.Count];
                for (int k = 1; k <= 3; k++)
                {
                    var on = Vector2.Lerp(a, c, k / 4f);
                    var n = new Vector2(c.y - a.y, -(c.x - a.x)).normalized;
                    if (Outline.Contains(d.outline, on + n)) n = -n;
                    var p = on + n;
                    bool inOther = false;
                    foreach (var e in layout.districts)
                        if (e != d && e.id != "StartYard" && Outline.Contains(e.outline, p)) inOther = true;
                    if (inOther || Mathf.Abs(p.y) < 16f && Mathf.Abs(p.x) < 19f) continue; // another district, or the yard core
                    outside++;
                    bool ground = false;
                    foreach (var h in HitsDown(p)) if (Mathf.Abs(h.point.y) <= 0.15f) ground = true;
                    Assert.IsTrue(ground, $"ground at yard level just outside the field at {p}");
                }
            }
            Assert.GreaterOrEqual(outside, 12, "probed enough of the land round the field");

            var at = new Vector2(atX, atZ);
            Assert.IsTrue(Outline.Contains(d.outline, at));
            foreach (var h in HitsDown(at))
                Assert.IsFalse(h.collider.transform.parent != null && h.collider.transform.parent.name == "OuterGround" && h.point.y > -0.9f,
                    $"the outer ground ({h.collider.name}) roofs the sunken field at {at}");
        }

        /// <summary>Map rework, piece 13 (greybox): the acre's floor runs level on from the field's, nothing roofs it, and its greybox leaves the paths and plots clear.</summary>
        [Test]
        public void DrownedAcre_GreyboxIsBuilt()
        {
            Physics.SyncTransforms();
            var d = Layout().District("DrownedAcre");
            var greybox = GameObject.Find("Graveyard/Map/Districts/District_DrownedAcre/Dressing/Greybox");
            Assert.IsNotNull(greybox, "the acre's greybox");
            foreach (var name in new[] { "Water", "Planks", "SlumpedGraves", "RampBody", "DrownedAngel" }) Assert.IsNotNull(greybox.transform.Find(name), name);
            Assert.IsEmpty(greybox.GetComponentsInChildren<Light>(true), "no lights");
            Assert.IsEmpty(greybox.transform.Find("Water").GetComponentsInChildren<Collider>(true), "anyone can wade");
            Assert.Greater(GameObject.Find("Silhouette_DrownedAngel").GetComponent<Renderer>().bounds.max.y, 5.5f, "the angel stands over the field");
            Assert.IsNull(GameObject.Find("Graveyard/Map/Terraces/Ramp_DrownedAcre"), "its gate is level with the field");
            for (float x = -75.3f; x < -33f; x += 3f)
                for (float z = 16.4f; z < 74f; z += 3f)
                {
                    var p = new Vector2(x, z);
                    bool acre = Outline.Contains(d.outline, p);
                    if (!acre && !Outline.Contains(Layout().District("PottersField").outline, p)) continue;
                    bool floor = false;
                    foreach (var h in HitsDown(p)) if (h.point.y > -1.15f) floor = true;
                    Assert.IsTrue(floor, $"the sunken ground has a floor at {p}");
                    foreach (var h in HitsDown(p))
                        Assert.IsFalse(h.collider.transform.parent != null && h.collider.transform.parent.name == "OuterGround" && h.point.y > -0.9f, $"{h.collider.name} roofs the sunken ground at {p}");
                }
            foreach (var path in d.paths)
                for (int i = 1; i < path.points.Count; i++)
                    for (int k = 0; k <= 8; k++)
                    {
                        var p = Vector2.Lerp(path.points[i - 1], path.points[i], k / 8f);
                        if (Vector2.Distance(p, new Vector2(d.gate.x, d.gate.z)) < 1f) continue;
                        Assert.IsFalse(Physics.CheckCapsule(new Vector3(p.x, -0.4f, p.y), new Vector3(p.x, 0.6f, p.y), 0.4f, ~0, QueryTriggerInteraction.Ignore), $"the path is clear at {p}");
                    }
            foreach (var plot in d.plots)
                foreach (var c in Physics.OverlapBox(plot.position + Vector3.up, new Vector3(1.6f, 0.8f, 1.9f), Quaternion.Euler(0f, plot.yaw, 0f), ~0, QueryTriggerInteraction.Ignore))
                    Assert.Fail($"{c.name} stands on the plot at {plot.position}");
        }

        [Test]
        public void SunkenField_FenceStandsAtYardLevel()
        {
            var layout = Layout();
            var d = layout.District("PottersField");
            int count = 0;
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (t.name != "FencePillar") continue;
                var p = new Vector2(t.position.x, t.position.z);
                if (DistanceToOutline(d.outline, p) > 0.3f) continue;
                bool shared = false;
                foreach (var e in layout.districts)
                    if (e != d && e.id != "StartYard" && DistanceToOutline(e.outline, p) < 0.5f) shared = true;
                if (shared) continue;
                count++;
                Assert.AreEqual(0f, t.position.y, 0.1f, $"the pillar at {p} stands on the bank top");
            }
            Assert.GreaterOrEqual(count, 10, "the field is fenced");
        }

        const string FieldDressingPath = "Graveyard/Map/Districts/District_PottersField/Dressing";
        const string ThicketGreyboxPath = "Graveyard/Map/Districts/District_DeadwoodThicket/Dressing/Greybox";

        /// <summary>
        /// Map rework, piece 2 (2026-12-08): the thicket's stand-ins are plain named blocks: two shacks and two log stacks at
        /// their layout sites and the hollow tree at the landmark, all solid (the NavMesh walks round them), none on a tree
        /// spot, no lights.
        /// </summary>
        [Test]
        public void DeadwoodThicket_GreyboxIsBuilt()
        {
            Physics.SyncTransforms();
            var greybox = GameObject.Find(ThicketGreyboxPath);
            Assert.IsNotNull(greybox, ThicketGreyboxPath);
            var layout = Layout();
            var d = layout.District("DeadwoodThicket");
            foreach (var (block, site) in new[] { ("Shack_A", "ThicketShackA"), ("Shack_B", "ThicketShackB"), ("LogStack_A", "ThicketLogsA"), ("LogStack_B", "ThicketLogsB") })
            {
                var t = greybox.transform.Find(block);
                Assert.IsNotNull(t, block);
                Assert.IsNotNull(t.GetComponent<Collider>(), block + " is solid");
                Assert.IsNotNull(t.GetComponent<Renderer>(), block + " is drawn");
                var at = layout.Site(site).position;
                Assert.Less(Vector2.Distance(new Vector2(t.position.x, t.position.z), new Vector2(at.x, at.z)), 0.5f, block + " stands on its site");
            }
            var tree = greybox.transform.Find("HollowTree");
            Assert.IsNotNull(tree, "the hollow tree stand-in");
            Assert.IsNotNull(tree.GetComponent<Collider>(), "the hollow tree is solid");
            var b = tree.GetComponent<Renderer>().bounds;
            Assert.That(b.size.x, Is.InRange(4.5f, 5.5f), "about 5 m wide");
            Assert.GreaterOrEqual(b.size.y, 11f, "at least 11 m tall");
            Assert.Less(Vector2.Distance(new Vector2(b.center.x, b.center.z), new Vector2(d.landmark.x, d.landmark.z)), 1f, "at the landmark");
            var mine = new HashSet<Collider>(greybox.GetComponentsInChildren<Collider>(true));
            foreach (var spot in d.nodeSpots)
                foreach (var c in Physics.OverlapBox(spot + Vector3.up, new Vector3(1f, 0.9f, 1f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
                    Assert.IsFalse(mine.Contains(c), $"{c.name} stands on the tree spot at {spot}");
            Assert.IsEmpty(greybox.GetComponentsInChildren<Light>(true), "no lights");
        }

        /// <summary>Map rework, piece 3 (2026-12-09): the Grove's three giants stand on their sites, solid and huge, none on a tree spot, and the old hollow-tree silhouette is gone (the hollow tree is the thicket's).</summary>
        [Test]
        public void HollowGrove_GreyboxIsBuilt()
        {
            Physics.SyncTransforms();
            var greybox = GameObject.Find("Graveyard/Map/Districts/District_HollowGrove/Dressing/Greybox");
            Assert.IsNotNull(greybox, "the Grove's greybox");
            var layout = Layout();
            foreach (var (block, site) in new[] { ("GiantTree_A", "GroveGiantA"), ("GiantTree_B", "GroveGiantB"), ("GiantTree_C", "GroveGiantC") })
            {
                var t = greybox.transform.Find(block);
                Assert.IsNotNull(t, block);
                Assert.IsNotNull(t.GetComponent<Collider>(), block + " is solid");
                var b = t.GetComponent<Renderer>().bounds;
                Assert.GreaterOrEqual(b.size.y, 13f, block + " is a giant");
                var at = layout.Site(site).position;
                Assert.Less(Vector2.Distance(new Vector2(b.center.x, b.center.z), new Vector2(at.x, at.z)), 0.1f, block + " stands on its site");
            }
            var mine = new HashSet<Collider>(greybox.GetComponentsInChildren<Collider>(true));
            foreach (var spot in layout.District("HollowGrove").nodeSpots)
                foreach (var c in Physics.OverlapBox(spot + Vector3.up, new Vector3(1.5f, 0.9f, 1.5f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
                    Assert.IsFalse(mine.Contains(c), $"{c.name} stands on the tree spot at {spot}");
            Assert.IsEmpty(greybox.GetComponentsInChildren<Light>(true), "no lights");
            Assert.IsNull(GameObject.Find("Silhouette_HollowTree"), "one hollow tree on the map: the thicket's");
        }

        /// <summary>Map rework, piece 4 (2026-12-09): the quarry's cut walls stand round it on the north and east, solid and too tall to climb, with the headstone wall, the crane and its peaks; nothing stands on a vein.</summary>
        [Test]
        public void OpenQuarry_GreyboxIsBuilt()
        {
            Physics.SyncTransforms();
            var mountain = GameObject.Find("Graveyard/Map/QuarryMountain");
            Assert.IsNotNull(mountain, "the quarry's mountain");
            bool Hits(Vector3 from, Vector3 dir, out RaycastHit hit)
            {
                hit = default;
                float best = float.MaxValue;
                foreach (var h in Physics.RaycastAll(from, dir, 60f, ~0, QueryTriggerInteraction.Ignore))
                    if (h.collider.transform.IsChildOf(mountain.transform) && h.distance < best) { best = h.distance; hit = h; }
                return best < float.MaxValue;
            }
            foreach (float h in new[] { 1f, 4f, 9f, 14f })
            {
                Assert.IsTrue(Hits(new Vector3(93f, h, 28f), Vector3.forward, out var north), $"rock to the north, {h} m up");
                Assert.Greater(north.point.z, 49f);
                Assert.IsTrue(Hits(new Vector3(93f, h, 28f), Vector3.right, out var east), $"rock to the east, {h} m up");
                Assert.Greater(east.point.x, 112f);
                Assert.IsFalse(Hits(new Vector3(93f, h, 28f), Vector3.left, out _), "open to the west");
                Assert.IsFalse(Hits(new Vector3(93f, h, 28f), Vector3.back, out _), "and to the road");
            }
            var greybox = GameObject.Find("Graveyard/Map/Districts/District_OpenQuarry/Dressing/Greybox");
            Assert.IsNotNull(greybox, "the quarry's greybox");
            foreach (var name in new[] { "HeadstoneWall", "GallowsCrane", "CutBlocks_A", "CutBlocks_B" }) Assert.IsNotNull(greybox.transform.Find(name), name);
            Assert.GreaterOrEqual(greybox.transform.Find("HeadstoneWall").childCount, 12, "rows of headstones");
            Assert.IsNotNull(GameObject.Find("Silhouette_QuarryPeaks"), "the peaks behind it");
            var solid = new HashSet<Collider>(greybox.GetComponentsInChildren<Collider>(true));
            solid.UnionWith(mountain.GetComponentsInChildren<Collider>(true));
            foreach (var spot in Layout().District("OpenQuarry").nodeSpots)
                foreach (var c in Physics.OverlapBox(spot + Vector3.up, new Vector3(1f, 0.9f, 1f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
                    Assert.IsFalse(solid.Contains(c), $"{c.name} stands on the vein spot at {spot}");
            Assert.IsEmpty(greybox.GetComponentsInChildren<Light>(true), "no lights");
        }

        /// <summary>Map rework, piece 5: rock round the mine's yard, a way in through it, and a roofed cavern.</summary>
        [Test]
        public void OldMine_GreyboxIsBuilt()
        {
            Physics.SyncTransforms();
            var mountain = GameObject.Find("Graveyard/Map/MineMountain");
            Assert.IsNotNull(mountain, "the mine's mountain");
            bool Rock(Vector3 from, Vector3 dir, float reach)
            {
                foreach (var h in Physics.RaycastAll(from, dir, reach, ~0, QueryTriggerInteraction.Ignore))
                    if (h.collider.transform.IsChildOf(mountain.transform)) return true;
                return false;
            }
            foreach (float y in new[] { 1f, 6f, 10f })
            {
                Assert.IsTrue(Rock(new Vector3(140f, y, -15f), Vector3.right, 9f), $"rock east of the yard, {y} m up");
                Assert.IsTrue(Rock(new Vector3(140f, y, -15f), Vector3.back, 14f), "and south");
                Assert.IsTrue(Rock(new Vector3(140f, y, 0f), Vector3.forward, 9f), "and north");
                for (int k = 0; k < 24; k++)
                    if (k * 15 < 150 || k * 15 > 210)
                        Assert.IsTrue(Rock(new Vector3(179f, y, -3f), Quaternion.Euler(0f, -k * 15f, 0f) * Vector3.right, 24f), $"rock all round the cavern, {k * 15} degrees");
            }
            Assert.IsFalse(Rock(new Vector3(140f, 2f, 0f), Vector3.right, 50f), "the tunnel goes through");
            Assert.IsTrue(Rock(new Vector3(140f, 9f, 0f), Vector3.right, 10f), "under a lintel");
            Assert.IsTrue(Rock(new Vector3(154f, 2f, 0f), Vector3.up, 8f), "the tunnel is roofed");
            Assert.IsTrue(Rock(new Vector3(179f, 2f, 0f), Vector3.up, 12f), "and the cavern");
            Assert.IsFalse(Rock(new Vector3(140f, 2f, -10f), Vector3.up, 60f), "the yard is open to the sky");
            var greybox = GameObject.Find("Graveyard/Map/Districts/District_OldMineEntrance/Dressing/Greybox");
            Assert.IsNotNull(greybox, "the mine's greybox");
            foreach (var name in new[] { "BurialPillar_1", "BurialPillar_4", "BurialCoffins", "SmallReaper", "MineTimber_1" }) Assert.IsNotNull(greybox.transform.Find(name), name);
            Assert.IsEmpty(greybox.GetComponentsInChildren<Light>(true), "no lights");
            var solid = new HashSet<Collider>(greybox.GetComponentsInChildren<Collider>(true));
            foreach (var spot in Layout().District("OldMineEntrance").nodeSpots)
                foreach (var c in Physics.OverlapBox(spot + Vector3.up, new Vector3(1.2f, 0.9f, 1.2f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
                    Assert.IsFalse(solid.Contains(c), $"{c.name} stands on the vein spot at {spot}");
        }

        /// <summary>Map rework, piece 6: the smithy, the shed and the coffin yard stand, and keep off the square, the way in, the stations' fronts and the cart.</summary>
        [Test]
        public void WorkshopRow_GreyboxIsBuilt()
        {
            Physics.SyncTransforms();
            var greybox = GameObject.Find("Graveyard/Map/Districts/District_WorkshopRow/Dressing/Greybox");
            Assert.IsNotNull(greybox, "the row's greybox");
            foreach (var name in new[] { "Smithy", "CarpentersShed", "CoffinYard" }) Assert.IsNotNull(greybox.transform.Find(name), name);
            Assert.IsEmpty(greybox.GetComponentsInChildren<Light>(true), "no lights");
            var solid = greybox.GetComponentsInChildren<Collider>(true);
            var d = Layout().District("WorkshopRow");
            foreach (var c in solid)
            {
                Assert.IsTrue(GraveyardShift.Core.Map.Outline.Contains(d.outline, new Vector2(c.bounds.min.x, c.bounds.min.z)) &&
                    GraveyardShift.Core.Map.Outline.Contains(d.outline, new Vector2(c.bounds.max.x, c.bounds.max.z)), $"{c.name} at {c.bounds.center} is inside the row");
                Assert.IsFalse(c.bounds.Intersects(new Bounds(new Vector3(91f, 1f, -13f), new Vector3(12f, 1.8f, 18f))), $"{c.name} at {c.bounds.center} is off the square");
            }
            foreach (var st in d.stations)
            {
                var front = st.position + Quaternion.Euler(0f, st.yaw, 0f) * new Vector3(0f, 1f, 2.5f);
                foreach (var c in Physics.OverlapBox(front, new Vector3(0.9f, 0.8f, 0.9f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
                    CollectionAssert.DoesNotContain(solid, c, $"{st.stationId}'s front is open");
            }
        }

        /// <summary>Map rework, piece 7 (2026-12-09): the sunken Production Yard: a dock level with the road, two ramps with no pit behind them, the buildings' fronts open.</summary>
        /// <summary>Map rework, piece 9 (greybox): the chapel's door and the stairs are open, the crypt has head room and no land over it, the tower leans.</summary>
        [Test]
        public void ChapelRuin_GreyboxIsBuilt()
        {
            Physics.SyncTransforms();
            var d = Layout().District("ChapelRuin");
            var greybox = GameObject.Find("Graveyard/Map/Districts/District_ChapelRuin/Dressing/Greybox");
            Assert.IsNotNull(greybox, "the chapel's greybox");
            foreach (var name in new[] { "Chapel", "Altar", "Crypt", "CryptStairs" }) Assert.IsNotNull(greybox.transform.Find(name), name);
            Assert.IsEmpty(greybox.GetComponentsInChildren<Light>(true), "no lights");
            var tower = GameObject.Find("Silhouette_BellTower").GetComponent<Renderer>().bounds;
            Assert.That(tower.max.y - d.floorY, Is.InRange(14.5f, 17.5f), "the bell tower is about 16 m tall");
            // A body's height is clear from the door, down the stairs and into the crypt; the floor is under it all the way.
            var spine = new[] { new Vector3(-31f, 1.5f, -41f), new Vector3(-34f, 1.5f, -41f), new Vector3(-48f, 1.5f, -41f), new Vector3(-52.25f, -0.4f, -41f), new Vector3(-56f, -2.3f, -41f), new Vector3(-58f, -2.3f, -41f), new Vector3(-69f, -2.3f, -41f) };
            foreach (var at in spine)
            {
                Assert.IsTrue(Physics.Raycast(at + Vector3.up * 1.5f, Vector3.down, out var hit, 3f) && Mathf.Abs(hit.point.y - at.y) < 0.25f, $"the floor at {at}");
                Assert.IsFalse(Physics.CheckCapsule(at + Vector3.up * 0.95f, at + Vector3.up * 1.6f, 0.45f), $"head room at {at}");
            }
            foreach (var r in GameObject.Find("OuterGround").GetComponentsInChildren<Renderer>())
                Assert.IsFalse(r.bounds.min.x < -50f && r.bounds.max.x > -71f && r.bounds.min.z < -36f && r.bounds.max.z > -46f, $"{r.name} lies over the crypt");
            foreach (var plot in d.plots)
                foreach (var c in Physics.OverlapBox(plot.position + Vector3.up, new Vector3(0.7f, 0.8f, 1.4f), Quaternion.Euler(0f, plot.yaw, 0f), ~0, QueryTriggerInteraction.Ignore))
                    Assert.Fail($"{c.name} stands on the plot at {plot.position}");
        }

        /// <summary>Map rework, piece 12 (greybox): the garden's hedges, arches, wall and fountain; its paths are clear and nothing stands on a plot.</summary>
        [Test]
        public void OssuaryGarden_GreyboxIsBuilt()
        {
            Physics.SyncTransforms();
            var greybox = GameObject.Find("Graveyard/Map/Districts/District_OssuaryGarden/Dressing/Greybox");
            Assert.IsNotNull(greybox, "the garden's greybox");
            foreach (var name in new[] { "Hedges", "SkullWall", "BoneArches", "ManaFountain" }) Assert.IsNotNull(greybox.transform.Find(name), name);
            Assert.IsEmpty(greybox.GetComponentsInChildren<Light>(true), "no lights");
            Assert.Greater(GameObject.Find("Silhouette_GreatSkull").GetComponent<Renderer>().bounds.max.y, 12f, "the skull stands over the garden");
            void Clear(float x, float z) => Assert.IsFalse(Physics.CheckCapsule(new Vector3(x, 3.6f, z), new Vector3(x, 4.6f, z), 0.4f, ~0, QueryTriggerInteraction.Ignore), $"the path is clear at {x}, {z}");
            for (float x = -78.5f; x > -110.5f; x -= 1f) Clear(x, 52f);
            for (float z = 38f; z < 66.5f; z += 1f) Clear(-98.05f, z);
            foreach (float z in new[] { 43f, 61f })
                for (float x = -80f; x > -115f; x -= 1f) Clear(x, z);
            foreach (var plot in Layout().District("OssuaryGarden").plots)
                foreach (var c in Physics.OverlapBox(plot.position + Vector3.up, new Vector3(1.6f, 0.8f, 1.9f), Quaternion.Euler(0f, plot.yaw, 0f), ~0, QueryTriggerInteraction.Ignore))
                    Assert.Fail($"{c.name} stands on the plot at {plot.position}");
        }

        /// <summary>The portal's sealed tomb (2026-12-10, greybox): nothing blocks the way to the drop spot or past it on either side, the old wall is gone, the forecourt is fenced in, and the tomb shows over the crypt street's gate.</summary>
        [Test]
        public void PortalTomb_GreyboxIsBuilt()
        {
            Physics.SyncTransforms();
            var tomb = GameObject.Find("Graveyard/YardCore/PortalTomb");
            Assert.IsNotNull(tomb, "the portal's tomb");
            Assert.IsNull(GameObject.Find("Graveyard/YardCore/Walls"), "the tall wall is gone");
            Assert.IsEmpty(tomb.GetComponentsInChildren<Light>(true), "no lights");
            bool Blocked(float x, float z, float high) => Physics.CheckCapsule(new Vector3(x, 0.75f, z), new Vector3(x, high, z), 0.4f, ~0, QueryTriggerInteraction.Ignore);
            foreach (float z in new[] { -2.5f, 0f, 2.5f })
                for (float x = -8f; x > -14.5f; x -= 0.5f)
                    Assert.IsFalse(Blocked(x, z, 9f), $"the way in to the drop spot, with a tall stack, at ({x}, {z})");
            foreach (float z in new[] { -12f, -9f, 9f, 12f })
                for (float x = -16f; x > -38f; x -= 0.5f)
                    Assert.IsFalse(Blocked(x, z, 2f), $"the way past at ({x}, {z})");
            foreach (float s in new[] { -1f, 1f })
                Assert.IsTrue(Blocked(-11.8f, s * 5.5f, 2f), "a mourner is solid");
            Assert.IsTrue(Blocked(-26f, 0f, 2f) && Blocked(-32.5f, 6f, 2f), "the hall is solid");
            // Nobody walks out of the forecourt into the dark.
            foreach (var (a, b) in new[] { (new Vector2(-30, 12), new Vector2(-30, 18)), (new Vector2(-30, -12), new Vector2(-30, -18)), (new Vector2(-37, 10), new Vector2(-43, 10)), (new Vector2(-37, -10), new Vector2(-43, -10)),
                (new Vector2(-37, 11), new Vector2(-41, 17)), (new Vector2(-37, -11), new Vector2(-41, -17)) })
                Assert.IsTrue(Physics.Linecast(new Vector3(a.x, 1f, a.y), new Vector3(b.x, 1f, b.y), ~0, QueryTriggerInteraction.Ignore), $"fenced between {a} and {b}");
            var roof = GameObject.Find("Silhouette_PortalTomb").GetComponent<Renderer>().bounds;
            Assert.That(roof.max.y, Is.InRange(15f, 18f), "its top spire");
            Assert.Less(roof.center.x, -18f, "behind the portal, over its porch");
        }

        /// <summary>Map rework, piece 11 (greybox): the street's house walls, the fountain and the tomb, whose dome shows over the second gate from the first; the way down the middle is clear.</summary>
        [Test]
        public void WestLane_GreyboxIsBuilt()
        {
            Physics.SyncTransforms();
            var walls = GameObject.Find("Graveyard/Map/Districts/District_Crypts/Dressing/Greybox/HouseWalls");
            Assert.IsNotNull(walls, "the street's house walls");
            var plaza = GameObject.Find("Graveyard/Map/Districts/District_Mausoleums/Dressing/Greybox");
            Assert.IsNotNull(plaza, "the plaza's greybox");
            foreach (var name in new[] { "DryFountain", "DomedTomb" }) Assert.IsNotNull(plaza.transform.Find(name), name);
            Assert.IsEmpty(plaza.GetComponentsInChildren<Light>(true), "no lights");
            var dome = GameObject.Find("Silhouette_DomedTomb").GetComponent<Renderer>().bounds;
            var eye = new Vector3(-38f, 1.7f, 0f);
            float gateTop = 0f;
            foreach (var g in Object.FindObjectsByType<GraveyardShift.Gameplay.Districts.DistrictGate>(FindObjectsSortMode.None))
                if ((g.transform.position - new Vector3(-104f, 0f, 0f)).magnitude < 1f)
                    foreach (var r in g.GetComponentsInChildren<Renderer>()) gateTop = Mathf.Max(gateTop, r.bounds.max.y);
            Assert.Greater(gateTop, 3f, "the second gate stands");
            float over = eye.y + (gateTop - eye.y) * (eye.x - dome.center.x) / (eye.x + 104f);
            Assert.Greater(dome.max.y, over + 3f, $"the dome shows over the second gate (its arch hides everything under {over:0.0} m)");
            for (float x = -44f; x > -127f; x -= 1f)
                if (Mathf.Abs(x + 104f) > 1.5f)
                    Assert.IsFalse(Physics.CheckCapsule(new Vector3(x, 0.6f, 1f), new Vector3(x, 1.6f, 1f), 0.4f), $"the road is clear at x {x}");
            foreach (var id in new[] { "Crypts", "Mausoleums" })
                foreach (var plot in Layout().District(id).plots)
                {
                    var size = GraveyardShift.Data.Footprints.Of(Layout().District(id).footprint);
                    foreach (var c in Physics.OverlapBox(plot.position + Vector3.up * 1.2f, new Vector3(size.x * 0.5f - 0.05f, 1f, size.y * 0.5f - 0.05f), Quaternion.Euler(0f, plot.yaw, 0f), ~0, QueryTriggerInteraction.Ignore))
                        Assert.Fail($"{c.name} stands on the plot at {plot.position}");
                }
        }

        /// <summary>Map rework, piece 10 (greybox): both ramps climb to their ledges, each ledge's fence stands on it, and nothing stands on a plot.</summary>
        [Test]
        public void FamilyTerraces_GreyboxIsBuilt()
        {
            Physics.SyncTransforms();
            var d = Layout().District("FamilyTerraces");
            var greybox = GameObject.Find("Graveyard/Map/Districts/District_FamilyTerraces/Dressing/Greybox");
            Assert.IsNotNull(greybox, "the terraces' greybox");
            foreach (var name in new[] { "LedgeWalls", "LedgeRamp_Middle", "LedgeRamp_Top", "FamilyVault", "CliffRock" }) Assert.IsNotNull(greybox.transform.Find(name), name);
            Assert.IsEmpty(greybox.GetComponentsInChildren<Light>(true), "no lights");
            var face = GameObject.Find("Silhouette_StoneFace").GetComponent<Renderer>().bounds;
            Assert.Greater(face.max.y, 18f, "the face stands well over the top ledge");
            var way = new[] { new Vector3(-80f, 3f, -48.2f), new Vector3(-91.2f, 3f, -60.5f), new Vector3(-91.2f, 4.5f, -52.5f), new Vector3(-91.2f, 6f, -45f), new Vector3(-95f, 6f, -44f),
                new Vector3(-104.8f, 6f, -48.5f), new Vector3(-104.8f, 7.5f, -56.5f), new Vector3(-104.8f, 9f, -64.5f), new Vector3(-109f, 9f, -64f), new Vector3(-118f, 9f, -58f) };
            foreach (var at in way)
            {
                Assert.IsTrue(Physics.Raycast(at + Vector3.up * 1.5f, Vector3.down, out var hit, 3f) && Mathf.Abs(hit.point.y - at.y) < 0.25f, $"the floor at {at}");
                Assert.IsFalse(Physics.CheckCapsule(at + Vector3.up * 1f, at + Vector3.up * 1.6f, 0.4f), $"head room at {at}");
            }
            // Walking off a ledge's outer edge meets its fence's blocker.
            foreach (var (from, dir) in new[] { (new Vector3(-101f, 7f, -33f), new Vector3(0.2f, 0f, 1f)), (new Vector3(-103f, 7f, -82f), new Vector3(0f, 0f, -1f)), (new Vector3(-113f, 10f, -37f), new Vector3(-0.45f, 0f, 0.9f)), (new Vector3(-112f, 10f, -81f), new Vector3(-0.5f, 0f, -0.9f)) })
                Assert.IsTrue(Physics.Raycast(from, dir, 8f, ~0, QueryTriggerInteraction.Ignore), $"a fence past {from}");
            foreach (var plot in d.plots)
                foreach (var c in Physics.OverlapBox(plot.position + Vector3.up, new Vector3(0.7f, 0.8f, 1.4f), Quaternion.Euler(0f, plot.yaw, 0f), ~0, QueryTriggerInteraction.Ignore))
                    Assert.Fail($"{c.name} stands on the plot at {plot.position}");
        }

        /// <summary>Map rework, piece 8 (greybox): the scarecrow, the walk-in barn with the tree through it and the windmill.</summary>
        [Test]
        public void SouthField_GreyboxIsBuilt()
        {
            Physics.SyncTransforms();
            var d = Layout().District("SouthField");
            var greybox = GameObject.Find("Graveyard/Map/Districts/District_SouthField/Dressing/Greybox");
            Assert.IsNotNull(greybox, "the field's greybox");
            foreach (var name in new[] { "Scarecrow", "Barn", "DryWell", "OldPlough" }) Assert.IsNotNull(greybox.transform.Find(name), name);
            Assert.IsEmpty(greybox.GetComponentsInChildren<Light>(true), "no lights");
            var b = greybox.transform.Find("Scarecrow").GetComponentsInChildren<Renderer>(true);
            float top = 0f;
            foreach (var r in b) top = Mathf.Max(top, r.bounds.max.y);
            Assert.That(top, Is.InRange(7.5f, 8.5f), "the scarecrow is 8 m tall");
            var mill = GameObject.Find("Silhouette_Windmill").GetComponent<Renderer>().bounds;
            Assert.That(mill.max.y, Is.InRange(14f, 16.5f), "the windmill is about 15 m tall");
            Assert.Less(GameObject.Find("Silhouette_BarnTree").GetComponent<Renderer>().bounds.max.y, mill.max.y, "and taller than the barn's tree");
            // The barn's door is open: a body walks in.
            var door = GraveyardShift.EditorTools.MapLayoutDefaults.Barn + new Vector3(0f, 1.1f, 3.8f);
            Assert.IsEmpty(Physics.OverlapBox(door, new Vector3(1.5f, 0.9f, 1.5f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore), "the barn's door is open");
            foreach (var plot in d.plots)
                foreach (var c in Physics.OverlapBox(plot.position + Vector3.up, new Vector3(0.7f, 0.8f, 1.4f), Quaternion.Euler(0f, plot.yaw, 0f), ~0, QueryTriggerInteraction.Ignore))
                    Assert.Fail($"{c.name} stands on the plot at {plot.position}");
        }

        [Test]
        public void ProductionYard_GreyboxIsBuilt()
        {
            Physics.SyncTransforms();
            var d = Layout().District("ProductionYard");
            foreach (var name in new[] { "Dock_", "RampWest_", "RampEast_", "RampLanding_", "Bank_" }) Assert.IsNotNull(GameObject.Find("Graveyard/Map/Terraces/" + name + d.id), name);
            Assert.IsNull(GameObject.Find("Graveyard/Map/Terraces/Ramp_" + d.id), "no straight ramp under the dock");
            Assert.IsTrue(Physics.Raycast(new Vector3(55f, 5f, -6f), Vector3.down, out var dock, 10f));
            Assert.AreEqual(0f, dock.point.y, 0.1f, "the dock is level with the road");
            foreach (var line in new[] { GraveyardShift.EditorTools.MapLayoutDefaults.WestRamp(), GraveyardShift.EditorTools.MapLayoutDefaults.EastRamp() })
                for (int i = 1; i < line.Count - 1; i++)
                {
                    float steep = Mathf.Abs(line[i + 1].y - line[i].y) / Vector2.Distance(new Vector2(line[i].x, line[i].z), new Vector2(line[i + 1].x, line[i + 1].z));
                    Assert.Less(steep, 0.36f, "20 degrees at most");
                    Assert.IsTrue(Physics.Raycast(line[i] + Vector3.up * 2f, Vector3.down, out var hit, 5f), $"ground at {line[i]}");
                    Assert.AreEqual(line[i].y, hit.point.y, 0.06f, $"the ramp's surface at {line[i]} ({hit.collider.name})");
                }
            // Behind the ramps there is no hole a player could not climb out of.
            foreach (var p in new[] { new Vector2(35f, -5f), new Vector2(34.4f, -12f), new Vector2(75.6f, -24f) })
            {
                Assert.IsTrue(Physics.Raycast(new Vector3(p.x, 5f, p.y), Vector3.down, out var hit, 10f), $"ground at {p}");
                Assert.Greater(hit.point.y, -1.2f, $"no pit at {p}");
            }
            var greybox = GameObject.Find("Graveyard/Map/Districts/District_ProductionYard/Dressing/Greybox");
            Assert.IsNotNull(greybox, "the yard's greybox");
            foreach (var name in new[] { "BurialMound", "Crematorium", "SawShed", "Chutes" }) Assert.IsNotNull(greybox.transform.Find(name), name);
            Assert.IsEmpty(greybox.GetComponentsInChildren<Light>(true), "no lights");
            var solid = greybox.GetComponentsInChildren<Collider>(true);
            foreach (var c in solid)
                Assert.IsTrue(GraveyardShift.Core.Map.Outline.Contains(d.outline, new Vector2(c.bounds.min.x, c.bounds.min.z)) &&
                    GraveyardShift.Core.Map.Outline.Contains(d.outline, new Vector2(c.bounds.max.x, c.bounds.max.z)), $"{c.name} at {c.bounds.center} is inside the yard");
            foreach (var st in d.stations)
            {
                var front = st.position + Quaternion.Euler(0f, st.yaw, 0f) * new Vector3(0f, 1f, 2.5f);
                foreach (var c in Physics.OverlapBox(front, new Vector3(0.9f, 0.8f, 0.9f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
                    CollectionAssert.DoesNotContain(solid, c, $"{st.stationId}'s front is open");
            }
        }

        static int CountNamed(Transform root, string name)
        {
            int n = 0;
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) n++;
            return n;
        }

        [Test]
        public void PottersField_IsDressed()
        {
            Physics.SyncTransforms();
            var dressing = GameObject.Find(FieldDressingPath);
            Assert.IsNotNull(dressing, FieldDressingPath);
            var d = Layout().District("PottersField");
            var rise = dressing.transform.Find("Rise");
            Assert.IsNotNull(rise, "the tree's rise");
            Assert.IsNotNull(rise.GetComponent<Collider>(), "the rise is solid ground");
            var tree = dressing.transform.Find("Landmark");
            Assert.IsNotNull(tree, "the great tree");
            Assert.IsNotEmpty(tree.GetComponentsInChildren<Collider>(true), "its trunk is solid");
            Assert.IsEmpty(tree.GetComponentsInChildren<Breakable>(true), "the landmark is never felled");
            Assert.Less(Vector2.Distance(new Vector2(tree.position.x, tree.position.z), d.rise), 0.5f, "the tree stands on the rise");
            // Its roots spread far past the rise's flat top: the root ends meet the field floor, never hang over the slope.
            float lowest = float.MaxValue;
            foreach (var mf in tree.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                foreach (var v in mf.sharedMesh.vertices) lowest = Mathf.Min(lowest, mf.transform.TransformPoint(v).y);
            }
            Assert.LessOrEqual(lowest, d.floorY + 0.3f, "the tree's root ends reach the field floor");
            Assert.GreaterOrEqual(CountNamed(dressing.transform, "Lantern"), 3, "lanterns hung in its branches");
            Assert.That(CountNamed(dressing.transform, "Puddle"), Is.InRange(5, 8), "puddles");
            Assert.GreaterOrEqual(CountNamed(dressing.transform, "Candle") + CountNamed(dressing.transform, "Urn"), 10, "urns and candles by the graves");
            Assert.GreaterOrEqual(CountNamed(dressing.transform, "Mushroom"), 8, "glowing mushrooms at its roots");
            Assert.IsEmpty(dressing.GetComponentsInChildren<Light>(true), "no lights: emission and glow pools only");

            var size = Footprints.Of(d.footprint);
            var mine = new HashSet<Collider>(dressing.GetComponentsInChildren<Collider>(true));
            foreach (var plot in d.plots)
            {
                var rot = Quaternion.Euler(0f, plot.yaw, 0f);
                for (int i = -1; i <= 1; i++)
                    for (int j = -1; j <= 1; j++)
                    {
                        var at = plot.position + rot * new Vector3(i * size.x * 0.45f, 0.3f, j * size.y * 0.45f);
                        foreach (var c in Physics.OverlapSphere(at, 0.05f, ~0, QueryTriggerInteraction.Ignore))
                            Assert.IsFalse(mine.Contains(c), $"dressing ({c.name}) on the plot at {plot.position}");
                    }
            }
        }

        /// <summary>
        /// No grave lies under the great tree's roots (final review, 2026-12-08: the plots kept off the 5 m rise, but the
        /// roots spread about twice as far). Root = any vertex within 0.6 m of the field floor; no plot's footprint
        /// comes nearer the trunk than the furthest one.
        /// </summary>
        [Test]
        public void PottersField_NoPlotUnderTheTreesRoots()
        {
            var dressing = GameObject.Find(FieldDressingPath);
            Assert.IsNotNull(dressing, FieldDressingPath);
            var d = Layout().District("PottersField");
            var tree = dressing.transform.Find("Landmark");
            Assert.IsNotNull(tree, "the great tree");
            var centre = new Vector2(tree.position.x, tree.position.z);
            float reach = 0f;
            foreach (var mf in tree.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                foreach (var v in mf.sharedMesh.vertices)
                {
                    var w = mf.transform.TransformPoint(v);
                    if (w.y <= d.floorY + 0.6f) reach = Mathf.Max(reach, Vector2.Distance(new Vector2(w.x, w.z), centre));
                }
            }
            Assert.Greater(reach, 0f, "the tree has roots on the floor");
            var size = Footprints.Of(d.footprint);
            var problems = new List<string>();
            foreach (var plot in d.plots)
            {
                float near = FieldLayout.DistanceToBox(centre, new Vector2(plot.position.x, plot.position.z), size, plot.yaw);
                if (near < reach) problems.Add($"plot at {plot.position} reaches {near:0.0} m from the trunk, roots spread {reach:0.0} m");
            }
            Assert.IsEmpty(problems, string.Join("\n", problems));
        }

        [Test]
        public void PottersField_PathsArePainted()
        {
            var map = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Game/Art/Atmosphere/T_GroundMap.png");
            Assert.IsNotNull(map);
            var ground = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Art/Materials/M_Toon_Ground.mat");
            var rect = ground.GetVector("_GroundMapRect");
            Color At(Vector2 p) => map.GetPixelBilinear((p.x - rect.x) / rect.z, (p.y - rect.y) / rect.w);
            var d = Layout().District("PottersField");
            foreach (var path in d.paths)
                for (int i = 1; i < path.points.Count; i++)
                {
                    var mid = (path.points[i - 1] + path.points[i]) * 0.5f;
                    Assert.Greater(At(mid).r, 0.5f, $"the path at {mid} is painted mud");
                }
            foreach (var plot in d.plots)
            {
                var c = new Vector2(plot.position.x, plot.position.z);
                Assert.Less(At(c).r, 0.25f, $"the grave at {c} is not on a path");
            }
        }

        static bool OnSegment(Vector2 p, Vector2 a, Vector2 b, float tolerance)
        {
            var d = b - a;
            float len = d.magnitude;
            if (len < 1e-4f) return Vector2.Distance(p, a) <= tolerance;
            d /= len;
            float t = Vector2.Dot(p - a, d);
            if (t < -tolerance || t > len + tolerance) return false;
            return Mathf.Abs(d.x * (p.y - a.y) - d.y * (p.x - a.x)) <= tolerance;
        }

        /// <summary>
        /// Map rework, piece 1 (final review): a grave opening marks the stencil with no depth test, so every floor level
        /// has its own value. A pit in the sunken field must not cut holes in the yard ground in front of it: each
        /// district's floor (and the field's rise) skips only openings on its own floor, and the generator hands each
        /// floor's graves an opening that writes that floor's value.
        /// </summary>
        [Test]
        public void EachFloorLevel_HasItsOwnGroundStencil()
        {
            var problems = new List<string>();
            foreach (var e in Layout().districts)
            {
                if (e.id == "StartYard" || e.outline == null || e.outline.Count < 3) continue;
                var slab = GameObject.Find("Graveyard/Map/Ground/Slab_" + e.id);
                if (slab == null) { problems.Add($"{e.id}: no slab"); continue; }
                var mat = slab.GetComponent<Renderer>().sharedMaterial;
                int want = GroundStencil.ForFloor(e.floorY);
                if ((int)mat.GetFloat("_StencilRef") != want) problems.Add($"{e.id} (floor {e.floorY}): slab {mat.name} skips stencil {mat.GetFloat("_StencilRef")}, not {want}");
            }
            var rise = GameObject.Find(FieldDressingPath + "/Rise");
            Assert.IsNotNull(rise, "the field's rise");
            Assert.AreEqual(GroundStencil.Sunken, (int)rise.GetComponent<Renderer>().sharedMaterial.GetFloat("_StencilRef"), "the rise is the sunken floor's ground");
            var gen = Object.FindFirstObjectByType<GraveyardGenerator>();
            foreach (var y in new[] { -1f, 1.5f })
            {
                var op = gen.OpeningFor(y);
                if (op == null) { problems.Add($"no grave opening for floor {y}"); continue; }
                if ((int)op.GetFloat("_StencilRef") != GroundStencil.ForFloor(y)) problems.Add($"floor {y}: opening {op.name} writes {op.GetFloat("_StencilRef")}");
            }
            Assert.IsNull(gen.OpeningFor(0f), "yard-level graves keep their prefab's opening (stencil 1)");
            Assert.AreEqual(7, GroundStencil.Level + GroundStencil.Sunken + GroundStencil.Raised, "a bit each: 1, 2, 4");
            Assert.IsEmpty(problems, string.Join("\n", problems));
        }
    }
}
