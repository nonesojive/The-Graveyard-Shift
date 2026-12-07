using GraveyardShift.Data;
using NUnit.Framework;
using UnityEngine;

namespace GraveyardShift.Tests
{
    /// <summary>The map layout asset: a rebuild replaces what was generated and keeps what the owner pinned.</summary>
    public class MapLayoutAssetTests
    {
        MapLayout _layout;

        [SetUp]
        public void SetUp() => _layout = ScriptableObject.CreateInstance<MapLayout>();

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_layout);

        static MapLayout Generated(params (string id, float x)[] districts)
        {
            var g = ScriptableObject.CreateInstance<MapLayout>();
            foreach (var (id, x) in districts)
                g.districts.Add(new MapLayout.DistrictEntry { id = id, landmark = new Vector3(x, 0, 0) });
            return g;
        }

        [Test]
        public void Merge_KeepsPinned_ReplacesUnpinned()
        {
            _layout.districts.Add(new MapLayout.DistrictEntry { id = "A", landmark = new Vector3(9, 0, 0), pinned = true });
            _layout.districts.Add(new MapLayout.DistrictEntry { id = "B", landmark = new Vector3(1, 0, 0), pinned = false });
            _layout.stops.Add(new MapLayout.StopEntry { id = "S", position = new Vector3(7, 0, 0), pinned = true });
            _layout.sites.Add(new MapLayout.SiteEntry { id = "Portal", position = new Vector3(5, 0, 0), pinned = false });
            var gen = Generated(("A", 2), ("B", 3));
            gen.stops.Add(new MapLayout.StopEntry { id = "S", position = new Vector3(1, 0, 0) });
            gen.sites.Add(new MapLayout.SiteEntry { id = "Portal", position = new Vector3(2, 0, 0) });

            _layout.Merge(gen, out var orphans);
            Object.DestroyImmediate(gen);

            CollectionAssert.IsEmpty(orphans);
            Assert.AreEqual(9f, _layout.District("A").landmark.x, "the pinned entry wins");
            Assert.IsTrue(_layout.District("A").pinned);
            Assert.AreEqual(3f, _layout.District("B").landmark.x, "an unpinned entry takes the generated one");
            Assert.AreEqual(7f, _layout.Stop("S").position.x, "stops merge by id too");
            Assert.AreEqual(2f, _layout.Site("Portal").position.x, "sites merge by id too");
            Assert.IsNull(_layout.District("Nope"));
            Assert.IsNull(_layout.Stop("Nope"));
            Assert.IsNull(_layout.Site("Nope"));
        }

        [Test]
        public void Merge_PinnedButNotGenerated_IsAnOrphan()
        {
            _layout.districts.Add(new MapLayout.DistrictEntry { id = "Gone", pinned = true });
            _layout.districts.Add(new MapLayout.DistrictEntry { id = "AlsoGone", pinned = false });
            _layout.stops.Add(new MapLayout.StopEntry { id = "OldStop", pinned = true });
            var gen = Generated(("A", 1));

            _layout.Merge(gen, out var orphans);
            Object.DestroyImmediate(gen);

            CollectionAssert.Contains(orphans, "Gone");
            CollectionAssert.Contains(orphans, "OldStop");
            CollectionAssert.DoesNotContain(orphans, "AlsoGone", "only pinned entries are reported");
            Assert.IsNull(_layout.District("Gone"));
            Assert.IsNull(_layout.District("AlsoGone"));
            Assert.IsNull(_layout.Stop("OldStop"));
            Assert.AreEqual(1, _layout.districts.Count);
        }

        [Test]
        public void Merge_FollowsTheGeneratedOrder()
        {
            _layout.districts.Add(new MapLayout.DistrictEntry { id = "C", landmark = new Vector3(9, 0, 0), pinned = true });
            _layout.districts.Add(new MapLayout.DistrictEntry { id = "A", pinned = false });
            var gen = Generated(("A", 1), ("B", 2), ("C", 3));

            _layout.Merge(gen, out _);
            Object.DestroyImmediate(gen);

            Assert.AreEqual(3, _layout.districts.Count);
            Assert.AreEqual("A", _layout.districts[0].id);
            Assert.AreEqual("B", _layout.districts[1].id);
            Assert.AreEqual("C", _layout.districts[2].id);
            Assert.AreEqual(9f, _layout.districts[2].landmark.x, "the pinned one keeps its values in the generated slot");
        }

        [Test]
        public void Footprints_MatchTheSpec()
        {
            Assert.AreEqual(new Vector2(2.6f, 3.0f), Footprints.Of(Footprint.Shallow));
            Assert.AreEqual(new Vector2(2.8f, 4.0f), Footprints.Of(Footprint.Plain));
            Assert.AreEqual(new Vector2(3.3f, 4.0f), Footprints.Of(Footprint.Family));
            Assert.AreEqual(new Vector2(3f, 4f), Footprints.Of(Footprint.Crypt));
            Assert.AreEqual(new Vector2(6f, 7f), Footprints.Of(Footprint.Mausoleum));
        }
    }
}
