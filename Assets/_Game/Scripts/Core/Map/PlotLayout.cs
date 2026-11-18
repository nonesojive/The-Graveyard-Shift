using System;
using System.Collections.Generic;

namespace GraveyardShift.Core.Map
{
    /// <summary>
    /// Fixed grave plots (owner, 2026-11-17: we know exactly where graves can be, and every plot is laid out for
    /// the biggest grave so an area can be fully upgraded). A rectangle is cut into whole plot cells, centred, and
    /// the cells are ordered by distance from a point (the portal), so as more plots open they open outward, the
    /// same every night. No randomness.
    /// </summary>
    public static class PlotLayout
    {
        public readonly struct Plot
        {
            public readonly float X, Z;
            public Plot(float x, float z) { X = x; Z = z; }
        }

        /// <summary>
        /// Plot centres in <paramref name="area"/>, cells <paramref name="cellX"/> by <paramref name="cellZ"/>,
        /// nearest (<paramref name="fromX"/>, <paramref name="fromZ"/>) first; ties go to lower X, then lower Z.
        /// <paramref name="blocked"/> (x, z) drops a plot (the portal apron, the player's start, dressing).
        /// </summary>
        public static List<Plot> Grid(AreaXZ area, float cellX, float cellZ, float fromX, float fromZ,
            Func<float, float, bool> blocked = null)
        {
            var plots = new List<Plot>();
            if (cellX <= 0f || cellZ <= 0f) return plots;
            int nx = (int)Math.Floor(area.Width / cellX + 1e-4f), nz = (int)Math.Floor(area.Depth / cellZ + 1e-4f);
            float x0 = area.MinX + (area.Width - nx * cellX) * 0.5f + cellX * 0.5f;
            float z0 = area.MinZ + (area.Depth - nz * cellZ) * 0.5f + cellZ * 0.5f;
            for (int i = 0; i < nx; i++)
            for (int j = 0; j < nz; j++)
            {
                float x = x0 + i * cellX, z = z0 + j * cellZ;
                if (blocked != null && blocked(x, z)) continue;
                plots.Add(new Plot(x, z));
            }
            plots.Sort((a, b) =>
            {
                float da = Sq(a.X - fromX) + Sq(a.Z - fromZ), db = Sq(b.X - fromX) + Sq(b.Z - fromZ);
                if (Math.Abs(da - db) > 1e-4f) return da.CompareTo(db);
                return a.X != b.X ? a.X.CompareTo(b.X) : a.Z.CompareTo(b.Z);
            });
            return plots;
        }

        static float Sq(float v) => v * v;
    }
}
