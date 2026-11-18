using System.Collections.Generic;
using GraveyardShift.Core.Map;
using UnityEngine;

namespace GraveyardShift.Gameplay.Districts
{
    /// <summary>
    /// A district's fixed grave plots (owner, 2026-11-17): whole cells in its grave areas, each big enough for the
    /// biggest grave, opened nearest the district's centre crossing first, the same every night. Graves lie along X
    /// with the headstone toward the centre path (x = 0), so a cell is 4.0 m along X by 3.3 m in Z
    /// (GameConfig.plotCell turned). Positions are district-local.
    /// </summary>
    public static class DistrictPlots
    {
        public const float CellX = 4f, CellZ = 3.3f;

        public readonly struct Plot
        {
            public readonly Vector3 Position; // district-local, on the ground
            public readonly float Yaw;        // district-local degrees: headstone toward x = 0
            public Plot(Vector3 position, float yaw) { Position = position; Yaw = yaw; }
        }

        /// <summary>Every plot in <paramref name="graveAreas"/>, in opening order.</summary>
        public static List<Plot> Of(IReadOnlyList<Rect> graveAreas)
        {
            var all = new List<PlotLayout.Plot>();
            if (graveAreas != null)
                foreach (var r in graveAreas)
                    all.AddRange(PlotLayout.Grid(new AreaXZ(r.xMin, r.yMin, r.xMax, r.yMax), CellX, CellZ, 0f, 0f));
            // Merge the areas' lists into one opening order: nearest the crossing first, ties by X then Z.
            all.Sort((a, b) =>
            {
                float da = a.X * a.X + a.Z * a.Z, db = b.X * b.X + b.Z * b.Z;
                if (Mathf.Abs(da - db) > 1e-4f) return da.CompareTo(db);
                return a.X != b.X ? a.X.CompareTo(b.X) : a.Z.CompareTo(b.Z);
            });
            var plots = new List<Plot>(all.Count);
            // The grave's headstone is its local -Z: yaw 90 puts it at -X (toward the path for a plot east of it).
            foreach (var p in all) plots.Add(new Plot(new Vector3(p.X, 0f, p.Z), p.X >= 0f ? 90f : -90f));
            return plots;
        }
    }
}
