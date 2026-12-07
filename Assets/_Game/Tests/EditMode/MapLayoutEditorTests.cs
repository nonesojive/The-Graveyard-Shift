using System.Collections.Generic;
using GraveyardShift.Core.Map;
using GraveyardShift.Data;
using GraveyardShift.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace GraveyardShift.Tests
{
    /// <summary>The map layout's scene-view editing (piece 4): a moved marker moves, pins its entry and changes nothing else.</summary>
    public class MapLayoutEditorTests
    {
        const string TempFolder = "Assets/_Game/Tests/Temp";
        const string TempPath = TempFolder + "/MapLayoutEditorTests_Layout.asset";

        MapLayout _layout;

        [SetUp]
        public void SetUp() => _layout = MapLayoutDefaults.Generate();

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_layout);
            if (AssetDatabase.LoadAssetAtPath<MapLayout>(TempPath) != null) AssetDatabase.DeleteAsset(TempPath);
            if (AssetDatabase.IsValidFolder(TempFolder) && AssetDatabase.FindAssets("", new[] { TempFolder }).Length == 0) AssetDatabase.DeleteAsset(TempFolder);
        }

        [Test]
        public void MovingAPlot_PinsItsDistrict()
        {
            var d = _layout.District("OverflowRows");
            Assert.IsFalse(d.pinned);
            var yaw = d.plots[1].yaw;
            var other = d.plots[0].position;
            var to = new Vector3(12.5f, 1f, -7.25f);

            MapLayoutEditor.MoveMarker(_layout, new MarkerRef(MarkerKind.Plot, "OverflowRows", 1), to);

            Assert.IsTrue(d.pinned);
            Assert.AreEqual(to, d.plots[1].position);
            Assert.AreEqual(yaw, d.plots[1].yaw, "only the position moves");
            Assert.AreEqual(other, d.plots[0].position);
            Assert.IsFalse(_layout.District("PottersField").pinned);
        }

        [Test]
        public void MovingAStopsTrackPoint_PinsTheStop()
        {
            var s = _layout.stops[0];
            Assert.IsFalse(s.pinned);
            var pos = s.position;
            var first = s.track[0];
            var to = new Vector3(3f, 0f, 4f);

            MapLayoutEditor.MoveMarker(_layout, new MarkerRef(MarkerKind.TrackPoint, s.id, 1), to);

            Assert.IsTrue(s.pinned);
            Assert.AreEqual(to, s.track[1]);
            Assert.AreEqual(first, s.track[0]);
            Assert.AreEqual(pos, s.position);
            Assert.IsFalse(_layout.stops[1].pinned);
        }

        [Test]
        public void MovingAnOutlineVertex_MovesXZOnly_KeepsFloorY()
        {
            var d = _layout.District("OverflowRows");
            var floor = d.floorY;
            MapLayoutEditor.MoveMarker(_layout, new MarkerRef(MarkerKind.OutlineVertex, d.id, 0), new Vector3(5f, 9f, 6f));
            Assert.AreEqual(new Vector2(5f, 6f), d.outline[0]);
            Assert.AreEqual(floor, d.floorY);
            Assert.IsTrue(d.pinned);
        }

        [Test]
        public void DraggingASharedVertex_KeepsTheTwoOutlinesSharedEdge()
        {
            var layout = ScriptableObject.CreateInstance<MapLayout>();
            try
            {
                var a = new MapLayout.DistrictEntry { id = "A", outline = new List<Vector2> { new(0, 0), new(10, 0), new(10, 10), new(0, 10) } };
                // B's corner sits 0.3 m off A's (inside the fences' 0.5 m tolerance); C's corner is 1.1 m off (outside it).
                var b = new MapLayout.DistrictEntry { id = "B", outline = new List<Vector2> { new(10, 0), new(20, 0), new(20, 10), new(10.3f, 10) } };
                var c = new MapLayout.DistrictEntry { id = "C", outline = new List<Vector2> { new(0, 10.8f), new(10.8f, 10.8f), new(10.8f, 20), new(0, 20) } };
                layout.districts.Add(a);
                layout.districts.Add(b);
                layout.districts.Add(c);
                Assert.AreEqual(1, OutlineFences.SharedEdges(a.outline, b.outline).Count, "A and B share a side before the drag");

                MapLayoutEditor.MoveMarker(layout, new MarkerRef(MarkerKind.OutlineVertex, "A", 2), new Vector3(12f, 5f, 13f));

                Assert.AreEqual(new Vector2(12f, 13f), a.outline[2]);
                Assert.That(Vector2.Distance(new Vector2(12.3f, 13f), b.outline[3]), Is.LessThan(1e-4f), "B's coinciding corner moved by the same amount");
                var shared = OutlineFences.SharedEdges(a.outline, b.outline);
                Assert.AreEqual(1, shared.Count, "A and B still share a side");
                Assert.Greater(Vector2.Distance(shared[0].a, shared[0].b), 13f, "the whole side, not a stub");
                Assert.IsTrue(a.pinned);
                Assert.IsTrue(b.pinned, "the neighbour that moved is pinned");
                Assert.AreEqual(new Vector2(10.8f, 10.8f), c.outline[1], "a corner outside the tolerance stays");
                Assert.IsFalse(c.pinned);
            }
            finally { Object.DestroyImmediate(layout); }
        }

        [Test]
        public void TheDefaultLayout_HasNoEditorProblems()
        {
            CollectionAssert.IsEmpty(MapLayoutEditor.Problems(_layout));
        }

        [Test]
        public void MovingASite_PinsTheSite()
        {
            var site = _layout.sites[0];
            MapLayoutEditor.MoveMarker(_layout, new MarkerRef(MarkerKind.Site, site.id, -1), new Vector3(1, 2, 3));
            Assert.AreEqual(new Vector3(1, 2, 3), site.position);
            Assert.IsTrue(site.pinned);
        }

        [Test]
        public void MovedAndPinned_SurvivesMapLayoutDefaultsWrite()
        {
            var to = new Vector3(40.5f, 0f, 41.5f);
            var asset = MapLayoutDefaults.Write(TempPath);
            MapLayoutEditor.MoveMarker(asset, new MarkerRef(MarkerKind.Plot, "OverflowRows", 0), to);
            MapLayoutEditor.MoveMarker(asset, new MarkerRef(MarkerKind.StopPosition, asset.stops[0].id, -1), to);
            var stopId = asset.stops[0].id;
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();

            var again = MapLayoutDefaults.Write(TempPath);

            Assert.AreEqual(to, again.District("OverflowRows").plots[0].position);
            Assert.AreEqual(to, again.Stop(stopId).position);
            Assert.IsTrue(again.District("OverflowRows").pinned);
        }
    }
}
