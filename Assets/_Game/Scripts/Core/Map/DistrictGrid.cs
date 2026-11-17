using System;
using System.Collections.Generic;

namespace GraveyardShift.Core.Map
{
    /// <summary>A cell on the district grid. X runs east (+world X), Z runs north (+world Z, toward the portal).</summary>
    public readonly struct Cell : IEquatable<Cell>
    {
        public readonly int X, Z;
        public Cell(int x, int z) { X = x; Z = z; }
        public bool Equals(Cell o) => X == o.X && Z == o.Z;
        public override bool Equals(object obj) => obj is Cell c && Equals(c);
        public override int GetHashCode() => (X * 397) ^ Z;
        public override string ToString() => $"({X},{Z})";
    }

    /// <summary>
    /// The map's grid (owner, 2026-11-17): the starting yard is 30 x 40 m and counts as 2 zones, so a zone
    /// is a 30 x 20 m cell. The yard sits on cells (0,-1) and (0,0); districts are added in rings around it.
    /// Ring 1 is 10 cells, ring 2 is 18, ring 3 is 26: 56 cells in all on a 7 x 8 grid (210 x 160 m).
    /// Coordinates are in the yard's local frame (the generator's transform, yard centred on it): cell (x,z)
    /// spans X in [x*30-15, x*30+15] and Z in [z*20, z*20+20]. Plain C#, no Unity types, so it is testable.
    /// </summary>
    public static class DistrictGrid
    {
        public const float CellWidth = 30f;  // world X
        public const float CellDepth = 20f;  // world Z
        public const int MaxRing = 3;

        /// <summary>0 for the yard's two cells, then 1, 2, 3 outward.</summary>
        public static int RingOf(Cell c) => Math.Max(Math.Abs(c.X), c.Z >= 0 ? c.Z : -c.Z - 1);

        public static bool IsOnMap(Cell c) => RingOf(c) <= MaxRing;

        /// <summary>Centre of a cell in yard-local metres (x, z).</summary>
        public static (float x, float z) Centre(Cell c) => (c.X * CellWidth, c.Z * CellDepth + CellDepth * 0.5f);

        /// <summary>Min/max corners of a cell in yard-local metres.</summary>
        public static (float minX, float minZ, float maxX, float maxZ) Bounds(Cell c) =>
            (c.X * CellWidth - CellWidth * 0.5f, c.Z * CellDepth, c.X * CellWidth + CellWidth * 0.5f, c.Z * CellDepth + CellDepth);

        /// <summary>The cell holding a yard-local point.</summary>
        public static Cell CellAt(float x, float z) =>
            new((int)Math.Floor((x + CellWidth * 0.5f) / CellWidth), (int)Math.Floor(z / CellDepth));

        /// <summary>Every cell of one ring, clockwise from the north-west corner.</summary>
        public static List<Cell> Ring(int ring)
        {
            var cells = new List<Cell>();
            if (ring < 0) return cells;
            if (ring == 0) { cells.Add(new Cell(0, 0)); cells.Add(new Cell(0, -1)); return cells; }
            int minX = -ring, maxX = ring, minZ = -1 - ring, maxZ = ring;
            for (int x = minX; x <= maxX; x++) cells.Add(new Cell(x, maxZ));          // north edge, west to east
            for (int z = maxZ - 1; z >= minZ; z--) cells.Add(new Cell(maxX, z));      // east edge, north to south
            for (int x = maxX - 1; x >= minX; x--) cells.Add(new Cell(x, minZ));      // south edge, east to west
            for (int z = minZ + 1; z <= maxZ - 1; z++) cells.Add(new Cell(minX, z)); // west edge, south to north
            return cells;
        }

        /// <summary>The four neighbours (N, E, S, W).</summary>
        public static Cell[] Neighbours(Cell c) => new[]
        {
            new Cell(c.X, c.Z + 1), new Cell(c.X + 1, c.Z), new Cell(c.X, c.Z - 1), new Cell(c.X - 1, c.Z),
        };
    }
}
