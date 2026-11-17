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
    }
}
