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
