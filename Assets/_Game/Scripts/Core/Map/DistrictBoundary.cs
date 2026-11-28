using System;
using System.Collections.Generic;

namespace GraveyardShift.Core.Map
{
    /// <summary>One side of an open cell that faces a closed (locked or off-map) cell: a fence goes here.</summary>
    public readonly struct BoundaryEdge
    {
        public readonly Cell Open, Outside;
        public BoundaryEdge(Cell open, Cell outside) { Open = open; Outside = outside; }
        public override string ToString() => $"{Open}|{Outside}";
    }

    /// <summary>
    /// Where the playable map ends (owner, 2026-11-17): every side of an open cell (the yard or an unlocked
    /// district) that faces a closed or off-map cell gets a fence. Sides between two open cells are open
    /// ground. Permanent edges (the yard's north side, which holds the 9 m portal wall) are never fenced
    /// and never opened. Plain C#, so the rules are testable without a scene.
    /// </summary>
    public static class DistrictBoundary
    {
        /// <summary>
        /// The fenced edges, in a stable order (open cells sorted by X then Z, neighbours N, E, S, W).
        /// <paramref name="permanent"/> pairs match in either order; null means none.
        /// </summary>
        public static List<BoundaryEdge> Edges(ISet<Cell> open, ISet<(Cell, Cell)> permanent)
        {
            var edges = new List<BoundaryEdge>();
            if (open == null) return edges;
            var cells = new List<Cell>(open);
            cells.Sort((a, b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Z.CompareTo(b.Z)); // HashSet order isn't stable
            foreach (var c in cells)
            foreach (var n in DistrictGrid.Neighbours(c))
            {
                if (open.Contains(n) && DistrictGrid.IsOnMap(n)) continue;
                if (permanent != null && (permanent.Contains((c, n)) || permanent.Contains((n, c)))) continue;
                edges.Add(new BoundaryEdge(c, n));
            }
            return edges;
        }

        /// <summary>
        /// The shared side of two neighbouring cells as a segment in yard-local metres, running west to east
        /// (north/south sides) or south to north (east/west sides).
        /// </summary>
        public static (float x0, float z0, float x1, float z1) Segment(Cell a, Cell b)
        {
            var (minX, minZ, maxX, maxZ) = DistrictGrid.Bounds(a);
            if (b.Z > a.Z) return (minX, maxZ, maxX, maxZ); // north
            if (b.Z < a.Z) return (minX, minZ, maxX, minZ); // south
            if (b.X > a.X) return (maxX, minZ, maxX, maxZ); // east
            return (minX, minZ, minX, maxZ);                // west
        }

        public static (float x0, float z0, float x1, float z1) Segment(BoundaryEdge e) => Segment(e.Open, e.Outside);

        /// <summary>
        /// Where a side's passages go, as distances from the start of its <see cref="Segment"/> (cleared first): one in
        /// the middle, or, for a side in <paramref name="beside"/> (pairs in either order), two, <paramref name="offset"/>
        /// either side of the middle. The yard's south side has the crypt and its stairwell in the middle, so the way into
        /// the Potter's Field is a passage each side of it (owner's playtest, 2026-11-27).
        /// </summary>
        public static void PassageCentres(Cell a, Cell b, ISet<(Cell, Cell)> beside, float offset, List<float> into)
        {
            into.Clear();
            var (x0, z0, x1, z1) = Segment(a, b);
            float mid = (float)Math.Sqrt((x1 - x0) * (x1 - x0) + (z1 - z0) * (z1 - z0)) * 0.5f;
            if (beside != null && (beside.Contains((a, b)) || beside.Contains((b, a))))
            {
                into.Add(mid - offset);
                into.Add(mid + offset);
            }
            else into.Add(mid);
        }

        /// <summary>
        /// The fence runs along a side of <paramref name="length"/> with a passage of <paramref name="width"/> centred
        /// at each of <paramref name="centres"/> (ascending, distances from the start): the stretches left between them,
        /// as (from, to) distances. Zero-length stretches are dropped.
        /// </summary>
        public static List<(float from, float to)> FenceRuns(float length, IReadOnlyList<float> centres, float width)
        {
            var runs = new List<(float, float)>();
            float at = 0f, half = width * 0.5f;
            if (centres != null)
                foreach (float c in centres)
                {
                    float gapFrom = Math.Max(0f, c - half), gapTo = Math.Min(length, c + half);
                    if (gapFrom > at + 1e-4f) runs.Add((at, gapFrom));
                    at = Math.Max(at, gapTo);
                }
            if (length > at + 1e-4f) runs.Add((at, length));
            return runs;
        }

        /// <summary>
        /// Every district is on the map, open or not (owner, 2026-11-18): a fence goes round each area (the yard,
        /// each district) wherever it meets a different area, an empty cell or the map's edge. Where two open
        /// areas meet, the fence has a gap in its middle (<see cref="WallEdge.Gap"/>): unlocking a district opens a
        /// passage on every side it shares with open land. Sides inside one area get nothing; permanent edges
        /// get nothing. <paramref name="areaOf"/> maps each cell to its area id; <paramref name="openAreas"/> are
        /// the open ids. Each side is listed once, in a stable order.
        /// </summary>
        public static List<WallEdge> Walls(IReadOnlyDictionary<Cell, int> areaOf, ISet<int> openAreas, ISet<(Cell, Cell)> permanent)
        {
            var walls = new List<WallEdge>();
            if (areaOf == null) return walls;
            var cells = new List<Cell>(areaOf.Keys);
            cells.Sort((a, b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Z.CompareTo(b.Z));
            foreach (var c in cells)
            foreach (var n in DistrictGrid.Neighbours(c))
            {
                int area = areaOf[c];
                int other = -1;
                bool neighbourIsArea = DistrictGrid.IsOnMap(n) && areaOf.TryGetValue(n, out other);
                if (neighbourIsArea)
                {
                    if (other == area) continue;
                    // Both sides are areas: list the side once, from the cell that sorts first.
                    if (n.X < c.X || (n.X == c.X && n.Z < c.Z)) continue;
                }
                if (permanent != null && (permanent.Contains((c, n)) || permanent.Contains((n, c)))) continue;
                bool gap = neighbourIsArea && openAreas != null && openAreas.Contains(area) && openAreas.Contains(other);
                walls.Add(new WallEdge(c, n, gap));
            }
            return walls;
        }
    }

    /// <summary>A fenced side between cell A (an area) and B (another area, an empty cell or off the map).</summary>
    public readonly struct WallEdge
    {
        public readonly Cell A, B;
        /// <summary>Both sides are open: the fence has a passage in its middle.</summary>
        public readonly bool Gap;
        public WallEdge(Cell a, Cell b, bool gap) { A = a; B = b; Gap = gap; }
        public override string ToString() => $"{A}|{B}{(Gap ? " gap" : "")}";
    }
}
