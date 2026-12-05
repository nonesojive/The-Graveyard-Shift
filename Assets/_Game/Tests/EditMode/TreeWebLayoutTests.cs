using System;
using System.Collections.Generic;
using System.Linq;
using GraveyardShift.Core.Progression;
using NUnit.Framework;

namespace GraveyardShift.Tests
{
    /// <summary>The upgrade tree's grid layout generator (tree revamp, 2026-11-23).</summary>
    public class TreeWebLayoutTests
    {
        const string Centre = "C";
        static readonly int[] Areas = { 1, 2, 3, 4, 5, 6 }; // clockwise from north; 5 is gated (starts at ring 3)
        static readonly Dictionary<int, int> MinRing = new() { [5] = 3 };

        /// <summary>A synthetic tree: per area a few families (a hub, then members needing it), area 5 gated on a node of area 6.</summary>
        public static List<WebNode> Synthetic(int perFamily = 4, int families = 3)
        {
            var list = new List<WebNode>();
            foreach (int a in Areas)
            {
                for (int f = 0; f < families; f++)
                {
                    string hub = $"A{a}F{f}_0";
                    for (int k = 0; k < perFamily; k++)
                    {
                        var n = new WebNode
                        {
                            Id = $"A{a}F{f}_{k}", Area = a, Family = $"A{a}F{f}", Order = f * 10 + k * 7 + a,
                            Hard = k == 0 ? Array.Empty<string>() : new[] { hub },
                        };
                        if (a == 5 && f == 0 && k == 0) { n.Hard = new[] { "A6F0_0" }; n.Gate = "A6F0_0"; }
                        list.Add(n);
                    }
                }
            }
            return list;
        }

        static WebResult Build(List<WebNode> nodes) => TreeWebLayout.Build(Centre, nodes, Areas, MinRing);

        static int Cheb((int x, int y) a, (int x, int y) b) => Math.Max(Math.Abs(a.x - b.x), Math.Abs(a.y - b.y));

        [Test]
        public void NoTwoNodesShareACell([Values(3, 6)] int per)
        {
            var r = Build(Synthetic(per));
            Assert.AreEqual(r.Cells.Count, r.Cells.Values.Distinct().Count());
            Assert.AreEqual((0, 0), r.Cells[Centre]);
        }

        [Test]
        public void EveryLinkIsBetweenNeighbours([Values(3, 6)] int per)
        {
            var r = Build(Synthetic(per));
            var occupied = new HashSet<(int, int)>(r.Cells.Values);
            foreach (var (a, b) in r.Links)
            {
                var ca = r.Cells[a]; var cb = r.Cells[b];
                if (a == Centre || b == Centre)
                {
                    Assert.LessOrEqual(Cheb(ca, cb), 2, $"{a}-{b}");
                    continue;
                }
                Assert.AreEqual(1, Cheb(ca, cb), $"{a}-{b} are not neighbours");
            }
        }

        [Test]
        public void NoCrossingDiagonals()
        {
            var r = Build(Synthetic(6));
            var at = r.Cells.ToDictionary(p => p.Value, p => p.Key);
            var links = new HashSet<(string, string)>(r.Links.Select(l => Key(l.a, l.b)));
            foreach (var (a, b) in r.Links)
            {
                var (x1, y1) = r.Cells[a]; var (x2, y2) = r.Cells[b];
                if (Math.Abs(x1 - x2) != 1 || Math.Abs(y1 - y2) != 1) continue;
                if (at.TryGetValue((x1, y2), out var o1) && at.TryGetValue((x2, y1), out var o2))
                    Assert.IsFalse(links.Contains(Key(o1, o2)), $"{a}-{b} crosses {o1}-{o2}");
            }
        }

        static (string, string) Key(string a, string b) => string.CompareOrdinal(a, b) < 0 ? (a, b) : (b, a);

        [Test]
        public void Ring1StaysEmpty()
        {
            var r = Build(Synthetic(6));
            foreach (var p in r.Cells)
                if (p.Key != Centre) Assert.GreaterOrEqual(Cheb(p.Value, (0, 0)), 2, p.Key);
        }

        [Test]
        public void EveryNodeReachable_UnderAnyLinkPlusHard([Values(3, 6)] int per)
        {
            var nodes = Synthetic(per);
            var r = Build(nodes);
            var hard = nodes.ToDictionary(n => n.Id, n => n.Hard ?? Array.Empty<string>());
            var nb = new Dictionary<string, List<string>>();
            foreach (var (a, b) in r.Links)
            {
                (nb.TryGetValue(a, out var la) ? la : nb[a] = new List<string>()).Add(b);
                (nb.TryGetValue(b, out var lb) ? lb : nb[b] = new List<string>()).Add(a);
            }
            var owned = new HashSet<string> { Centre };
            bool grew = true;
            while (grew)
            {
                grew = false;
                foreach (var n in nodes)
                {
                    if (owned.Contains(n.Id)) continue;
                    if (nb.TryGetValue(n.Id, out var l) && l.Any(owned.Contains) && hard[n.Id].All(owned.Contains))
                    {
                        owned.Add(n.Id); grew = true;
                    }
                }
            }
            CollectionAssert.IsEmpty(nodes.Select(n => n.Id).Where(id => !owned.Contains(id)).ToList());
        }

        [Test]
        public void SameInputSameOutput()
        {
            var a = Build(Synthetic(5)); var b = Build(Synthetic(5));
            CollectionAssert.AreEqual(a.Cells.OrderBy(p => p.Key).ToList(), b.Cells.OrderBy(p => p.Key).ToList());
            CollectionAssert.AreEqual(a.Links, b.Links);
        }

        /// <summary>Three areas, eight nodes each in ranks 0, 0, 0, 1, 1, 1, 2, 2 (a hub, the rest needing it).</summary>
        static List<WebNode> Ranked()
        {
            var list = new List<WebNode>();
            for (int a = 1; a <= 3; a++)
                for (int k = 0; k < 8; k++)
                    list.Add(new WebNode
                    {
                        Id = $"R{a}_{k}", Area = a, Family = $"R{a}", Order = k, Rank = k < 3 ? 0 : k < 6 ? 1 : 2,
                        Hard = k == 0 ? Array.Empty<string>() : new[] { $"R{a}_0" },
                    });
            return list;
        }

        [Test]
        public void Rings_NoNodeInsideARingBelowItsRank()
        {
            var ring = new[] { 2, 4, 6 };
            var nodes = Ranked();
            var r = TreeWebLayout.Build(Centre, nodes, new[] { 1, 2, 3 }, null, rankMinRing: ring);
            foreach (var n in nodes)
                Assert.GreaterOrEqual(Math.Max(Math.Abs(r.Cells[n.Id].x), Math.Abs(r.Cells[n.Id].y)), ring[n.Rank], $"{n.Id} rank {n.Rank}");
            Assert.AreEqual(r.Cells.Count, r.Cells.Values.Distinct().Count(), "no two nodes share a cell");
            // Every node is still tied into its own area's web (no link to the centre but the root's).
            var linked = new HashSet<string>();
            foreach (var (a, b) in r.Links) { linked.Add(a); linked.Add(b); }
            foreach (var n in nodes) Assert.IsTrue(linked.Contains(n.Id), n.Id + " has no link");
        }

        [Test]
        public void Rings_RankZeroLayoutIsUnchanged()
        {
            var nodes = Synthetic(4);
            var plain = Build(nodes);
            var ringed = TreeWebLayout.Build(Centre, nodes, Areas, MinRing, rankMinRing: new[] { 2, 5, 8 });
            CollectionAssert.AreEqual(plain.Cells.OrderBy(p => p.Key).ToList(), ringed.Cells.OrderBy(p => p.Key).ToList());
            CollectionAssert.AreEqual(plain.Links, ringed.Links);
        }

        [Test]
        public void Pinned_CellIsKept_AndNotReused()
        {
            var nodes = Synthetic(4);
            var free = Build(nodes);
            // Pin one node onto the cell another one would have taken, and one more somewhere far out.
            var pinned = new Dictionary<string, (int x, int y)>
            {
                ["A1F0_1"] = free.Cells["A1F0_2"],
                ["A3F1_3"] = (0, -9),
            };
            var r = TreeWebLayout.Build(Centre, nodes, Areas, MinRing, pinned: pinned);
            Assert.AreEqual(free.Cells["A1F0_2"], r.Cells["A1F0_1"]);
            Assert.AreEqual((0, -9), r.Cells["A3F1_3"]);
            Assert.AreEqual(r.Cells.Count, r.Cells.Values.Distinct().Count(), "nothing else may use a pinned cell");
            Assert.AreEqual(nodes.Count + 1, r.Cells.Count);
            var linked = new HashSet<string>();
            foreach (var (a, b) in r.Links) { linked.Add(a); linked.Add(b); }
            Assert.IsTrue(linked.Contains("A1F0_1") && linked.Contains("A3F1_3"));
            // The pinned node ties into its own area, and area 1's root keeps its link to the centre.
            Assert.IsTrue(r.Links.Any(l => (l.a == "A3F1_3" || l.b == "A3F1_3") && !(l.a == Centre || l.b == Centre)), "pinned node links to its area");
            Assert.IsFalse(r.Links.Any(l => (l.a == "A3F1_3" || l.b == "A3F1_3") && (l.a == Centre || l.b == Centre)), "pinned node must not link to the centre");
            Assert.IsTrue(r.Links.Any(l => Key(l.a, l.b) == Key("A1F0_0", Centre)), "area 1's root still links to the centre");
            CollectionAssert.IsEmpty(r.RejectedPins);
        }

        [Test]
        public void Pinned_FarNodeInAGatedArea_LeavesTheRootsGateLinkAlone()
        {
            var nodes = Synthetic(4);
            var pinned = new Dictionary<string, (int x, int y)> { ["A5F1_2"] = (10, 10) };
            var r = TreeWebLayout.Build(Centre, nodes, Areas, MinRing, pinned: pinned);
            Assert.AreEqual((10, 10), r.Cells["A5F1_2"]);
            var rootLinks = r.Links.Where(l => l.a == "A5F0_0" || l.b == "A5F0_0").Select(l => l.a == "A5F0_0" ? l.b : l.a).ToList();
            Assert.IsTrue(rootLinks.Any(m => m.StartsWith("A6")), "root still linked into the gate's area: " + string.Join(",", rootLinks));
            Assert.IsFalse(rootLinks.Contains(Centre));
            var pinnedLinks = r.Links.Where(l => l.a == "A5F1_2" || l.b == "A5F1_2").Select(l => l.a == "A5F1_2" ? l.b : l.a).ToList();
            Assert.IsNotEmpty(pinnedLinks);
            Assert.IsTrue(pinnedLinks.All(m => m.StartsWith("A5")), "the pinned node links inside its own area: " + string.Join(",", pinnedLinks));
        }

        [Test]
        public void Pinned_TwoPinsOnOneCell_SecondIsRejected_NoOverlap()
        {
            var nodes = Synthetic(4);
            var pinned = new Dictionary<string, (int x, int y)> { ["A1F0_1"] = (4, -7), ["A2F0_1"] = (4, -7) };
            var r = TreeWebLayout.Build(Centre, nodes, Areas, MinRing, pinned: pinned);
            Assert.AreEqual((4, -7), r.Cells["A1F0_1"]);
            CollectionAssert.AreEqual(new[] { "A2F0_1" }, r.RejectedPins);
            Assert.AreNotEqual((4, -7), r.Cells["A2F0_1"]);
            Assert.AreEqual(r.Cells.Count, r.Cells.Values.Distinct().Count());
        }

        [Test]
        public void Pinned_OnTheCentreCell_IsRejected_NoOverlap()
        {
            var nodes = Synthetic(4);
            var r = TreeWebLayout.Build(Centre, nodes, Areas, MinRing, pinned: new Dictionary<string, (int x, int y)> { ["A1F0_1"] = (0, 0) });
            CollectionAssert.AreEqual(new[] { "A1F0_1" }, r.RejectedPins);
            Assert.AreEqual((0, 0), r.Cells[Centre]);
            Assert.AreNotEqual((0, 0), r.Cells["A1F0_1"]);
            Assert.AreEqual(r.Cells.Count, r.Cells.Values.Distinct().Count());
        }

        [Test]
        public void GatedArea_StartsNextToItsGatesArea()
        {
            // The gated area's root starts beyond ring 3 and links to a neighbour in its gate's area (not the centre);
            // the gate itself stays a hard requirement.
            var r = Build(Synthetic(4));
            var root = r.Cells["A5F0_0"];
            Assert.GreaterOrEqual(Cheb(root, (0, 0)), 3);
            var rootLinks = r.Links.Where(l => l.a == "A5F0_0" || l.b == "A5F0_0").Select(l => l.a == "A5F0_0" ? l.b : l.a).ToList();
            Assert.IsTrue(rootLinks.Any(m => m.StartsWith("A6")), "linked into the gate's area: " + string.Join(",", rootLinks));
            Assert.IsFalse(rootLinks.Contains(Centre));
        }
    }
}
