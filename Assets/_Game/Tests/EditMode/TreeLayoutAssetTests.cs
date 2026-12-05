using System.Collections.Generic;
using GraveyardShift.Core.Progression;
using GraveyardShift.Data;
using NUnit.Framework;
using UnityEngine;

namespace GraveyardShift.Tests
{
    /// <summary>The upgrade web's layout asset: a rebuild replaces what was generated and keeps what the owner pinned.</summary>
    public class TreeLayoutAssetTests
    {
        TreeLayout _layout;

        [SetUp]
        public void SetUp() => _layout = ScriptableObject.CreateInstance<TreeLayout>();

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_layout);

        static WebResult Generated(params (string id, int x, int y)[] cells)
        {
            var r = new WebResult();
            foreach (var (id, x, y) in cells) r.Cells[id] = (x, y);
            for (int i = 1; i < cells.Length; i++) r.Links.Add((cells[i - 1].id, cells[i].id));
            return r;
        }

        [Test]
        public void Layout_PinnedEntriesSurviveAMerge_GeneratedOnesAreReplaced()
        {
            _layout.entries.Add(new TreeLayout.Entry { id = "A", cell = new Vector2Int(9, 9), pinned = true });
            _layout.entries.Add(new TreeLayout.Entry { id = "B", cell = new Vector2Int(1, 1), pinned = false });
            _layout.links.Add(new TreeLayout.LinkEntry { a = "A", b = "C", pinned = true });
            _layout.links.Add(new TreeLayout.LinkEntry { a = "B", b = "C", pinned = false });

            _layout.Merge(Generated(("A", 2, 2), ("B", 3, 3), ("C", 4, 4)), new[] { "A", "B", "C" }, out var orphans);

            CollectionAssert.IsEmpty(orphans);
            var byId = new Dictionary<string, TreeLayout.Entry>();
            foreach (var e in _layout.entries) byId.Add(e.id, e); // throws on a duplicate id
            Assert.AreEqual(3, byId.Count);
            Assert.AreEqual(new Vector2Int(9, 9), byId["A"].cell, "the pinned cell wins over the generated one");
            Assert.IsTrue(byId["A"].pinned);
            Assert.AreEqual(new Vector2Int(3, 3), byId["B"].cell, "an unpinned entry takes the generated cell");
            Assert.IsFalse(byId["B"].pinned);
            Assert.IsTrue(_layout.links.Exists(l => l.a == "A" && l.b == "C" && l.pinned), "the pinned link stays");
            Assert.AreEqual(3, _layout.links.Count, "A-C pinned, A-B and B-C generated, no duplicates");
            Assert.IsTrue(_layout.links.Exists(l => l.a == "A" && l.b == "B" && !l.pinned), "generated links come in");
            Assert.IsTrue(_layout.links.Exists(l => l.a == "B" && l.b == "C" && !l.pinned));
        }

        [Test]
        public void Layout_OrphanPinnedEntry_IsReportedAndNotApplied()
        {
            _layout.entries.Add(new TreeLayout.Entry { id = "Gone", cell = new Vector2Int(5, 5), pinned = true });
            _layout.entries.Add(new TreeLayout.Entry { id = "AlsoGone", cell = new Vector2Int(6, 6), pinned = false });
            _layout.links.Add(new TreeLayout.LinkEntry { a = "A", b = "Gone", pinned = true });

            _layout.Merge(Generated(("A", 2, 2), ("B", 3, 3)), new[] { "A", "B" }, out var orphans);

            CollectionAssert.Contains(orphans, "Gone");
            CollectionAssert.Contains(orphans, "A|Gone", "the pinned link to a missing node is reported too");
            CollectionAssert.DoesNotContain(orphans, "AlsoGone", "only pinned entries are reported");
            Assert.IsFalse(_layout.entries.Exists(e => e.id == "Gone" || e.id == "AlsoGone"));
            Assert.IsFalse(_layout.links.Exists(l => l.a == "Gone" || l.b == "Gone"));
            Assert.AreEqual(2, _layout.entries.Count);
        }

        [Test]
        public void Layout_RejectedPin_TakesTheGeneratedCell_AndIsUnpinned()
        {
            _layout.entries.Add(new TreeLayout.Entry { id = "A", cell = new Vector2Int(0, 0), pinned = true });
            var gen = Generated(("A", 2, 2), ("B", 3, 3));
            gen.RejectedPins.Add("A");

            _layout.Merge(gen, new[] { "A", "B" }, out _);

            var a = _layout.entries.Find(e => e.id == "A");
            Assert.AreEqual(new Vector2Int(2, 2), a.cell);
            Assert.IsFalse(a.pinned);
            Assert.AreEqual(2, _layout.entries.Count);
        }

        [Test]
        public void PinnedCells_ListsOnlyLivePinnedEntries()
        {
            _layout.entries.Add(new TreeLayout.Entry { id = "A", cell = new Vector2Int(9, 9), pinned = true });
            _layout.entries.Add(new TreeLayout.Entry { id = "B", cell = new Vector2Int(1, 1), pinned = false });
            _layout.entries.Add(new TreeLayout.Entry { id = "Gone", cell = new Vector2Int(2, 2), pinned = true });
            var cells = _layout.PinnedCells(new[] { "A", "B" });
            Assert.AreEqual(1, cells.Count);
            Assert.AreEqual((9, 9), cells["A"]);
        }
    }
}
