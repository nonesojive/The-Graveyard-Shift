using System;
using System.Collections.Generic;
using GraveyardShift.Core.Rng;

namespace GraveyardShift.Core.Map
{
    /// <summary>An axis-aligned spawn rectangle on the ground (metres, any frame). Plain C# mirror of a Unity Rect.</summary>
    public readonly struct AreaXZ
    {
        public readonly float MinX, MinZ, MaxX, MaxZ;
        public AreaXZ(float minX, float minZ, float maxX, float maxZ)
        {
            MinX = Math.Min(minX, maxX); MaxX = Math.Max(minX, maxX);
            MinZ = Math.Min(minZ, maxZ); MaxZ = Math.Max(minZ, maxZ);
        }
        public float Width => MaxX - MinX;
        public float Depth => MaxZ - MinZ;
        public float Area => Width * Depth;
        public bool Contains(float x, float z) => x >= MinX && x <= MaxX && z >= MinZ && z <= MaxZ;
    }

    /// <summary>A placed spawn point; <see cref="Kind"/> is the index of the picked entry (resource nodes), else 0.</summary>
    public readonly struct SpawnPoint
    {
        public readonly float X, Z;
        public readonly int Kind;
        public SpawnPoint(float x, float z, int kind) { X = x; Z = z; Kind = kind; }
    }

    /// <summary>
    /// Picks spawn points inside a district's spawn rectangles (owner, 2026-11-17: districts spawn graves, trees
    /// and ore every night). Plain C#, all randomness from the caller's stream, so a seed always lays a district
    /// out the same way. The caller says what is blocked (dressing colliders, graves) in its own frame.
    /// </summary>
    public static class SpawnLayout
    {
        /// <summary>
        /// Graves: a jittered grid in every area, shuffled, then the first <paramref name="count"/> that are free.
        /// Grid cells are at least <paramref name="spacing"/> apart and points move at most
        /// <paramref name="jitterFraction"/> x spacing, so any two points are at least spacing x (1 - 2 jitter)
        /// apart, even across touching areas. Points never leave their area.
        /// </summary>
        public static List<SpawnPoint> Grid(IReadOnlyList<AreaXZ> areas, int count, float spacing, float jitterFraction,
            RngStream rng, Func<float, float, bool> blocked = null)
        {
            var result = new List<SpawnPoint>();
            if (areas == null || count <= 0 || spacing <= 0f || rng == null) return result;
            jitterFraction = Math.Max(0f, Math.Min(0.3f, jitterFraction));
            float jitter = spacing * jitterFraction;
            float minDist = spacing * (1f - 2f * jitterFraction);

            var candidates = new List<SpawnPoint>();
            foreach (var a in areas)
            {
                int nx = (int)Math.Floor(a.Width / spacing), nz = (int)Math.Floor(a.Depth / spacing);
                if (nx < 1 || nz < 1) continue; // too small for a plot
                // Cells stretch to fill the area, so they are never closer than spacing.
                float cx = a.Width / nx, cz = a.Depth / nz;
                for (int i = 0; i < nx; i++)
                for (int j = 0; j < nz; j++)
                {
                    float x = a.MinX + (i + 0.5f) * cx + rng.Range(-jitter, jitter);
                    float z = a.MinZ + (j + 0.5f) * cz + rng.Range(-jitter, jitter);
                    candidates.Add(new SpawnPoint(x, z, 0));
                }
            }
            Shuffle(candidates, rng);

            foreach (var p in candidates)
            {
                if (result.Count >= count) break;
                if (blocked != null && blocked(p.X, p.Z)) continue;
                if (TooClose(result, p.X, p.Z, _ => minDist * 0.5f, minDist * 0.5f)) continue;
                result.Add(p);
            }
            return result;
        }

        /// <summary>
        /// Resource nodes: <paramref name="count"/> darts, each a kind picked by <paramref name="weights"/> and an
        /// area picked by size, thrown up to <paramref name="attempts"/> times until it lands at least
        /// radius + other radius from every placed node, inside its area by its own radius where the area allows,
        /// and not <paramref name="blocked"/> (x, z, radius). Nodes that never land are skipped.
        /// </summary>
        /// <param name="spareDarts">
        /// Extra darts thrown after misses (post-playtest fix, 2026-11-21): a node whose kind finds no room no longer
        /// costs a slot while darts remain, so a crowded area fills close to what it holds on every seed instead of
        /// anywhere from half to all of it. 0 = the old behaviour (one dart per node).
        /// </param>
        public static List<SpawnPoint> Scatter(IReadOnlyList<AreaXZ> areas, int count, IReadOnlyList<float> weights,
            IReadOnlyList<float> radii, RngStream rng, Func<float, float, float, bool> blocked = null, int attempts = 30,
            int spareDarts = 0)
        {
            var result = new List<SpawnPoint>();
            if (areas == null || areas.Count == 0 || count <= 0 || weights == null || radii == null || rng == null) return result;

            var kinds = new List<int>(weights.Count);
            for (int i = 0; i < weights.Count && i < radii.Count; i++) kinds.Add(i);
            if (kinds.Count == 0) return result;
            float RadiusOf(int kind) => Math.Max(0f, radii[kind]);

            int darts = count + Math.Max(0, spareDarts);
            for (int n = 0; n < darts && result.Count < count; n++)
            {
                int pick = WeightedPicker.PickIndex(kinds, k => weights[k], rng);
                if (pick < 0) break; // nothing has weight
                int kind = kinds[pick];
                float r = RadiusOf(kind);
                for (int t = 0; t < attempts; t++)
                {
                    int ai = WeightedPicker.PickIndex(areas, a => a.Area, rng);
                    if (ai < 0) return result; // every area is empty
                    var a = areas[ai];
                    float x = InsetRange(a.MinX, a.MaxX, r, rng);
                    float z = InsetRange(a.MinZ, a.MaxZ, r, rng);
                    if (blocked != null && blocked(x, z, r)) continue;
                    if (TooClose(result, x, z, p => RadiusOf(p.Kind), r)) continue;
                    result.Add(new SpawnPoint(x, z, kind));
                    break;
                }
            }
            return result;
        }

        /// <summary>A random coordinate in [min + inset, max - inset], or the middle if the span is narrower.</summary>
        static float InsetRange(float min, float max, float inset, RngStream rng)
        {
            float lo = min + inset, hi = max - inset;
            float v = rng.Range(lo, hi); // always draw, so the stream advances the same way either way
            return lo <= hi ? v : (min + max) * 0.5f;
        }

        static bool TooClose(List<SpawnPoint> placed, float x, float z, Func<SpawnPoint, float> radiusOf, float r)
        {
            foreach (var p in placed)
            {
                float min = radiusOf(p) + r;
                float dx = p.X - x, dz = p.Z - z;
                if (dx * dx + dz * dz < min * min) return true;
            }
            return false;
        }

        static void Shuffle<T>(List<T> list, RngStream rng)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rng.Range(0, i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }
    }
}
