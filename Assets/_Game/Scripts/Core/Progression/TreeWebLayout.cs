using System;
using System.Collections.Generic;

namespace GraveyardShift.Core.Progression
{
    /// <summary>One node to place on the web.</summary>
    public sealed class WebNode
    {
        public string Id;
        /// <summary>The area (an int so this stays plain C#; the content uses <c>TreeArea</c>).</summary>
        public int Area;
        /// <summary>Nodes of one family cluster round each other.</summary>
        public string Family;
        /// <summary>Placement order within the area: cheaper/earlier first, so it sits nearer the centre.</summary>
        public double Order;
        /// <summary>Hard requirements (ids); in-area ones are placed first and anchor the node.</summary>
        public string[] Hard = Array.Empty<string>();
        /// <summary>For an area that starts away from the centre: the node (in another area) it starts next to and links to.</summary>
        public string Gate;
        /// <summary>Promotion rank (core-loop rebuild): the node must sit at or beyond <c>rankMinRing[Rank]</c> rings from the centre. 0 = no extra rule.</summary>
        public int Rank;
    }

    public sealed class WebResult
    {
        public Dictionary<string, (int x, int y)> Cells = new();
        /// <summary>Undirected links, each once, ids in ordinal order.</summary>
        public List<(string a, string b)> Links = new();
        /// <summary>Pinned ids Build could not honour (their cell was the centre or another pin's): placed like unpinned nodes.</summary>
        public List<string> RejectedPins = new();
    }

    /// <summary>
    /// The upgrade tree's layout (tree revamp, 2026-11-23; owner: "make it a web like Can 'Em All"). A square grid round
    /// the centre: areas are pie sectors sized by node count, clockwise from north with the first centred on north. Each
    /// area grows outward from the centre in <see cref="WebNode.Order"/>, each family clustered round its anchor (its
    /// hard requirement, then its last placed member); ring 1 stays empty round the centre's seal. Links: a spanning tree
    /// (each node to an earlier neighbour of its own area, area roots to the centre or their gate), then a share of the
    /// remaining neighbour pairs picked by a stable hash, never two crossing diagonals. Deterministic.
    /// Port of the owner-approved mockup generator (tree_web.py, mockup v2).
    /// </summary>
    public static class TreeWebLayout
    {
        static readonly (int dx, int dy)[] Nb = { (-1, -1), (0, -1), (1, -1), (-1, 0), (1, 0), (-1, 1), (0, 1), (1, 1) };
        const int MaxRadius = 40;

        public static WebResult Build(string centreId, IReadOnlyList<WebNode> nodes, int[] areaOrderClockwiseFromNorth,
            IReadOnlyDictionary<int, int> minRing, IReadOnlyDictionary<int, double> familyWeight = null,
            double linkShare = 0.34, double diagShare = 0.22, int seed = 1,
            int[] rankMinRing = null, IReadOnlyDictionary<string, (int x, int y)> pinned = null)
        {
            var areas = areaOrderClockwiseFromNorth;
            var count = new Dictionary<int, int>();
            foreach (int a in areas) count[a] = 0;
            foreach (var n in nodes) count[n.Area] = count.TryGetValue(n.Area, out var c) ? c + 1 : 1;
            int total = 0;
            foreach (int a in areas) total += count[a];
            var start = new Dictionary<int, double>();
            var span = new Dictionary<int, double>();
            double a0 = -count[areas[0]] / (double)total * 180.0;
            foreach (int a in areas)
            {
                span[a] = count[a] / (double)total * 360.0;
                start[a] = a0;
                a0 += span[a];
            }

            int AreaOf(int x, int y)
            {
                double ang = Math.Atan2(x, -y) * 180.0 / Math.PI; // north 0, east 90
                foreach (int a in areas)
                {
                    double lo = start[a], hi = start[a] + span[a];
                    foreach (double t in new[] { ang, ang + 360, ang - 360 })
                        if (lo <= t && t < hi) return a;
                }
                return int.MinValue;
            }
            int Ring(int a) => minRing != null && minRing.TryGetValue(a, out var r) ? r : 2;
            double FamW(int a) => familyWeight != null && familyWeight.TryGetValue(a, out var w) ? w : 1.6;

            var result = new WebResult();
            var pos = result.Cells;
            var owner = new Dictionary<(int, int), string>();
            pos[centreId] = (0, 0);
            owner[(0, 0)] = centreId;
            var placedOrder = new List<string> { centreId };
            var byId = new Dictionary<string, WebNode>();
            foreach (var n in nodes) byId[n.Id] = n;
            var gates = new HashSet<string>();
            foreach (var n in nodes) foreach (var h in n.Hard ?? Array.Empty<string>()) gates.Add(h);

            // The ring a node's rank asks for, on top of its area's own ring (the larger wins).
            int RankRing(WebNode n) => rankMinRing == null || rankMinRing.Length == 0 || n.Rank <= 0 ? 0
                : rankMinRing[Math.Min(n.Rank, rankMinRing.Length - 1)];

            // Pinned cells are reserved up front so no other node is ever put there; each pinned node itself is placed
            // right after its area's first generated node below (so that root keeps its own centre or gate link). A pinned
            // id that is not a node is ignored; one whose cell is already reserved (the centre, or an earlier pin) is
            // listed in RejectedPins and placed like any unpinned node.
            var pinnedCells = new Dictionary<string, (int x, int y)>();
            if (pinned != null)
                foreach (var n in nodes)
                    if (pinned.TryGetValue(n.Id, out var pc))
                    {
                        if (owner.ContainsKey(pc)) { result.RejectedPins.Add(n.Id); continue; }
                        pinnedCells[n.Id] = pc;
                        owner[pc] = n.Id;
                    }

            // Areas whose start waits on a gate in another area go after that area.
            var processing = new List<int>();
            foreach (int a in areas) if (Ring(a) <= 2) processing.Add(a);
            foreach (int a in areas) if (Ring(a) > 2) processing.Add(a);

            foreach (int a in processing)
            {
                var mine = new List<WebNode>();
                foreach (var n in nodes) if (n.Area == a) mine.Add(n);
                mine.Sort((p, q) => p.Rank != q.Rank ? p.Rank.CompareTo(q.Rank)
                    : p.Order != q.Order ? p.Order.CompareTo(q.Order) : string.CompareOrdinal(p.Id, q.Id));
                var inArea = new HashSet<string>();
                foreach (var n in mine) inArea.Add(n.Id);
                var queue = new List<WebNode>();
                var queued = new HashSet<string>();
                var occupied = new List<(int x, int y)> { (0, 0) };
                var famLast = new Dictionary<string, (int, int)>();
                // Pinned nodes keep their own cells; they are set down right after the area's first generated node
                // (so that root is placed, and later linked, as if nothing were pinned) and the rest grow round them.
                var pinnedHere = new List<WebNode>();
                for (int i = 0; i < mine.Count; )
                {
                    if (!pinnedCells.ContainsKey(mine[i].Id)) { i++; continue; }
                    pinnedHere.Add(mine[i]); queued.Add(mine[i].Id);
                    mine.RemoveAt(i);
                }
                void PlacePinned()
                {
                    foreach (var pn in pinnedHere)
                    {
                        var pc = pinnedCells[pn.Id];
                        pos[pn.Id] = pc; occupied.Add(pc); placedOrder.Add(pn.Id);
                        if (!string.IsNullOrEmpty(pn.Family)) famLast[pn.Family] = pc;
                    }
                    pinnedHere.Clear();
                }
                if (mine.Count == 0) PlacePinned();
                while (mine.Count > 0)
                {
                    int pick = -1;
                    // A gate that follows an in-area node goes as soon as that node is placed (2026-11-28), so it gets a
                    // cell beside it before cheaper neighbours (a district's plot nodes) fill them.
                    for (int i = 0; i < mine.Count && pick < 0; i++)
                    {
                        if (!gates.Contains(mine[i].Id)) continue;
                        bool follows = false, ready = true;
                        foreach (var h in mine[i].Hard ?? Array.Empty<string>())
                        {
                            if (!inArea.Contains(h)) continue;
                            follows = true;
                            if (!queued.Contains(h)) { ready = false; break; }
                        }
                        if (follows && ready) pick = i;
                    }
                    for (int i = 0; i < mine.Count && pick < 0; i++)
                    {
                        bool ready = true;
                        foreach (var h in mine[i].Hard ?? Array.Empty<string>())
                            if (inArea.Contains(h) && !queued.Contains(h)) { ready = false; break; }
                        if (ready) pick = i;
                    }
                    if (pick < 0) throw new InvalidOperationException($"Area {a}: a cycle in the hard requirements");
                    queue.Add(mine[pick]); queued.Add(mine[pick].Id); mine.RemoveAt(pick);
                }

                double mid = (start[a] + span[a] / 2) * Math.PI / 180.0;
                double ax = Math.Sin(mid), ay = -Math.Cos(mid);
                int areaRing = Ring(a);
                foreach (var n in queue)
                {
                    int rr = Math.Max(areaRing, RankRing(n));
                    (int x, int y)? anchor = null;
                    foreach (var h in n.Hard ?? Array.Empty<string>())
                        if (pos.TryGetValue(h, out var hp)) anchor = hp;
                    if (!string.IsNullOrEmpty(n.Family) && famLast.TryGetValue(n.Family, out var fl)) anchor = fl;
                    (int x, int y)? best = null;
                    double bs = double.MaxValue;
                    // A node sits next to an in-area node it needs when a cell there is free (owner's playtest,
                    // 2026-11-28: a gate must show once what it needs is owned, so it links to it below); else as before.
                    // Only gates (nodes something else needs) claim those cells, so families still cluster as before.
                    var beside = new List<(int x, int y)>();
                    if (gates.Contains(n.Id))
                        foreach (var h in n.Hard ?? Array.Empty<string>())
                            if (inArea.Contains(h) && pos.TryGetValue(h, out var hp2)) beside.Add(hp2);
                    for (int pass = beside.Count > 0 ? 0 : 1; pass < 2 && best == null; pass++)
                    foreach (var o in pass == 0 ? beside : occupied)
                    {
                        foreach (var (dx, dy) in Nb)
                        {
                            var c = (x: o.x + dx, y: o.y + dy);
                            if (owner.ContainsKey(c) || Dist(c, (0, 0)) > MaxRadius) continue;
                            if (Math.Max(Math.Abs(c.x), Math.Abs(c.y)) < rr) continue;
                            if (AreaOf(c.x, c.y) != a) continue;
                            double s = Dist(c, (0, 0)) + (anchor.HasValue ? Dist(c, anchor.Value) * FamW(a) : 0);
                            s -= 0.25 * (c.x * ax + c.y * ay) / Math.Max(1, Dist(c, (0, 0)));
                            if (s < bs) { bs = s; best = c; }
                        }
                    }
                    if (best == null)
                    {
                        // The area's first node: next to its gate, or the ring cell furthest along the sector's axis.
                        var cand = new List<(int x, int y)>();
                        bool gated = areaRing > 2 && !string.IsNullOrEmpty(n.Gate) && pos.ContainsKey(n.Gate);
                        if (gated)
                        {
                            // Start on the sector's edge next to the gate's area, as near the gate as that allows (the gate
                            // itself usually sits mid-sector in its own area); the root links to that neighbour.
                            int gateArea = byId[n.Gate].Area;
                            var g = pos[n.Gate];
                            double gd = double.MaxValue;
                            foreach (var p in pos)
                            {
                                if (p.Key == centreId || byId[p.Key].Area != gateArea) continue;
                                foreach (var (dx, dy) in Nb)
                                {
                                    var c = (x: p.Value.x + dx, y: p.Value.y + dy);
                                    if (owner.ContainsKey(c) || Math.Max(Math.Abs(c.x), Math.Abs(c.y)) < rr || AreaOf(c.x, c.y) != a) continue;
                                    double d = Dist(c, g);
                                    if (d < gd - 1e-9) { gd = d; cand.Clear(); cand.Add(c); }
                                    else if (Math.Abs(d - gd) < 1e-9 && !cand.Contains(c)) cand.Add(c);
                                }
                            }
                        }
                        // No cell next to the area's own nodes is legal (a rank ring beyond everything placed so far):
                        // take the first ring at or past the node's ring that has a free cell in the sector.
                        for (int ring = rr; cand.Count == 0 && ring <= MaxRadius; ring++)
                            for (int x = -ring; x <= ring; x++)
                                for (int y = -ring; y <= ring; y++)
                                    if (Math.Max(Math.Abs(x), Math.Abs(y)) == ring && Dist((x, y), (0, 0)) <= MaxRadius
                                        && AreaOf(x, y) == a && !owner.ContainsKey((x, y)))
                                        cand.Add((x, y));
                        if (cand.Count == 0) throw new InvalidOperationException($"Area {a}: no cell to start {n.Id} in");
                        double bd = double.MinValue;
                        foreach (var c in cand)
                        {
                            double d = c.x * ax + c.y * ay;
                            if (d > bd) { bd = d; best = c; }
                        }
                    }
                    var b = best.Value;
                    pos[n.Id] = b; owner[b] = n.Id; occupied.Add(b); placedOrder.Add(n.Id);
                    if (!string.IsNullOrEmpty(n.Family)) famLast[n.Family] = b;
                    PlacePinned();
                }
            }

            // Links.
            var rank = new Dictionary<string, int>();
            for (int i = 0; i < placedOrder.Count; i++) rank[placedOrder[i]] = i;
            var links = new HashSet<(string, string)>();
            int AreaOfId(string id) => id == centreId ? int.MinValue : byId[id].Area;
            bool Crosses(string p, string q)
            {
                var (x1, y1) = pos[p]; var (x2, y2) = pos[q];
                if (Math.Abs(x1 - x2) != 1 || Math.Abs(y1 - y2) != 1) return false;
                return owner.TryGetValue((x1, y2), out var o1) && owner.TryGetValue((x2, y1), out var o2) && links.Contains(Key(o1, o2));
            }
            for (int i = 1; i < placedOrder.Count; i++)
            {
                string n = placedOrder[i];
                var node = byId[n];
                var (x, y) = pos[n];
                var same = new List<string>();
                foreach (var (dx, dy) in Nb)
                    if (owner.TryGetValue((x + dx, y + dy), out var m) && m != centreId && AreaOfId(m) == node.Area && rank[m] < rank[n])
                        same.Add(m);
                if (same.Count == 0)
                {
                    // Not the area's first node, yet nothing earlier next door (a rank ring or a pinned cell sent it
                    // away from the rest): tie it to the nearest earlier node of its area so it never hangs off the centre.
                    string nearest = null;
                    double nd = double.MaxValue;
                    for (int j = 1; j < i; j++)
                    {
                        string m = placedOrder[j];
                        if (byId[m].Area != node.Area) continue;
                        double d = Dist(pos[m], pos[n]);
                        if (d < nd) { nd = d; nearest = m; }
                    }
                    if (nearest != null) { links.Add(Key(n, nearest)); continue; }
                    bool gated = Ring(node.Area) > 2 && !string.IsNullOrEmpty(node.Gate) && pos.ContainsKey(node.Gate);
                    string to = centreId;
                    if (gated)
                    {
                        // The neighbour of the gate's area nearest the gate (the gate itself when it is next door).
                        int gateArea = byId[node.Gate].Area;
                        double best = double.MaxValue;
                        foreach (var (dx, dy) in Nb)
                            if (owner.TryGetValue((x + dx, y + dy), out var m) && m != centreId && byId[m].Area == gateArea)
                            {
                                double d = m == node.Gate ? -1 : Dist(pos[m], pos[node.Gate]);
                                if (d < best) { best = d; to = m; }
                            }
                    }
                    links.Add(Key(n, to));
                    continue;
                }
                var hard = new HashSet<string>(node.Hard ?? Array.Empty<string>());
                same.Sort((p, q) =>
                {
                    int c = (hard.Contains(p) ? 0 : 1).CompareTo(hard.Contains(q) ? 0 : 1);
                    if (c != 0) return c;
                    c = (byId[p].Family == node.Family ? 0 : 1).CompareTo(byId[q].Family == node.Family ? 0 : 1);
                    if (c != 0) return c;
                    c = Manhattan(pos[p], pos[n]).CompareTo(Manhattan(pos[q], pos[n]));
                    return c != 0 ? c : rank[p].CompareTo(rank[q]);
                });
                foreach (var m in same)
                    if (!Crosses(n, m)) { links.Add(Key(n, m)); break; }
            }
            var dirs = new[] { (1, 0), (0, 1), (1, 1), (-1, 1) };
            for (int i = 1; i < placedOrder.Count; i++)
            {
                string n = placedOrder[i];
                var (x, y) = pos[n];
                foreach (var (dx, dy) in dirs)
                {
                    if (!owner.TryGetValue((x + dx, y + dy), out var m) || m == centreId) continue;
                    if (AreaOfId(m) != byId[n].Area || links.Contains(Key(n, m))) continue;
                    double share = dx == 0 || dy == 0 ? linkShare : diagShare;
                    if (Hash(n, m, seed) % 100 < share * 100 && !Crosses(n, m)) links.Add(Key(n, m));
                }
            }
            var list = new List<(string, string)>(links);
            list.Sort((p, q) => { int c = string.CompareOrdinal(p.Item1, q.Item1); return c != 0 ? c : string.CompareOrdinal(p.Item2, q.Item2); });
            foreach (var l in list) result.Links.Add(l);
            return result;
        }

        static double Dist((int x, int y) a, (int x, int y) b) => Math.Sqrt((a.x - b.x) * (a.x - b.x) + (a.y - b.y) * (a.y - b.y));
        static int Manhattan((int x, int y) a, (int x, int y) b) => Math.Abs(a.x - b.x) + Math.Abs(a.y - b.y);
        static (string, string) Key(string a, string b) => string.CompareOrdinal(a, b) < 0 ? (a, b) : (b, a);

        /// <summary>FNV-1a over both ids (order-free) and the seed: a stable 0..2^31 number.</summary>
        static int Hash(string a, string b, int seed)
        {
            var (p, q) = Key(a, b);
            unchecked
            {
                uint h = 2166136261u ^ (uint)seed;
                foreach (char ch in p) { h ^= ch; h *= 16777619u; }
                h ^= '|'; h *= 16777619u;
                foreach (char ch in q) { h ^= ch; h *= 16777619u; }
                return (int)(h & 0x7FFFFFFF);
            }
        }
    }
}
