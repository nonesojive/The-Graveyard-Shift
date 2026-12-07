using System.Collections.Generic;
using System.IO;
using GraveyardShift.Data;
using UnityEngine;

namespace GraveyardShift.EditorTools
{
    /// <summary>
    /// A top-down PNG of the generated map layout for review (west left, north up, 4 px a metre): district outlines,
    /// plot footprints, node and station spots, gates (white), site boxes (mint; the portal frame red) and cart tracks. Batch:
    /// <c>-executeMethod GraveyardShift.EditorTools.MapLayoutPreview.BatchWrite -quit</c> writes <c>Review/map/layout_topdown.png</c>.
    /// </summary>
    public static class MapLayoutPreview
    {
        const int Scale = 4;
        const float MinX = -170, MaxX = 180, MinZ = -100, MaxZ = 100;

        public static void BatchWrite()
        {
            var layout = MapLayoutDefaults.Generate();
            try { Write(layout, "Review/map/layout_topdown.png"); }
            finally { Object.DestroyImmediate(layout); }
        }

        public static void Write(MapLayout layout, string path)
        {
            int w = (int)((MaxX - MinX) * Scale), h = (int)((MaxZ - MinZ) * Scale);
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var px = new Color32[w * h];
            for (int i = 0; i < px.Length; i++) px[i] = new Color32(26, 30, 36, 255);

            foreach (var d in layout.districts)
            {
                Poly(px, w, h, d.outline, KindColour(d.kind));
                var size = Footprints.Of(d.footprint);
                foreach (var p in d.plots) Poly(px, w, h, BoxCorners(new Vector2(p.position.x, p.position.z), size, p.yaw), new Color32(220, 200, 150, 255));
                foreach (var n in d.nodeSpots) Dot(px, w, h, n, 3, new Color32(120, 220, 120, 255));
                foreach (var s in d.stations) Dot(px, w, h, s.position, 5, new Color32(255, 150, 60, 255));
                Dot(px, w, h, d.gate, 4, new Color32(255, 255, 255, 255));
            }
            foreach (var s in layout.sites)
            {
                var col = s.id == "PortalFrame" ? new Color32(255, 60, 60, 255) : new Color32(80, 255, 160, 255);
                Poly(px, w, h, BoxCorners(new Vector2(s.position.x, s.position.z), s.size, s.yaw), col);
            }
            foreach (var s in layout.stops)
            {
                Track(px, w, h, s.earlyTrack, new Color32(120, 120, 255, 255));
                Track(px, w, h, s.track, new Color32(60, 255, 90, 255));
                Dot(px, w, h, s.position, 5, new Color32(60, 255, 90, 255));
            }

            tex.SetPixels32(px);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            Debug.Log($"[Graveyard Shift] Map layout preview: {path}"); // loc-ok
        }

        static Color32 KindColour(DistrictKind k) => k switch
        {
            DistrictKind.Start => new Color32(255, 255, 255, 255),
            DistrictKind.Graves => new Color32(190, 140, 90, 255),
            DistrictKind.Forest => new Color32(90, 170, 90, 255),
            DistrictKind.Mine => new Color32(150, 160, 190, 255),
            DistrictKind.Stations => new Color32(230, 120, 60, 255),
            _ => new Color32(170, 120, 220, 255), // the row
        };

        static List<Vector2> BoxCorners(Vector2 c, Vector2 size, float yaw)
        {
            float r = yaw * Mathf.Deg2Rad;
            var along = new Vector2(Mathf.Sin(r), Mathf.Cos(r)) * (size.y * 0.5f);
            var across = new Vector2(Mathf.Cos(r), -Mathf.Sin(r)) * (size.x * 0.5f);
            return new List<Vector2> { c - across - along, c + across - along, c + across + along, c - across + along };
        }

        static void Track(Color32[] px, int w, int h, List<Vector3> t, Color32 col)
        {
            for (int i = 1; i < t.Count; i++) Line(px, w, h, new Vector2(t[i - 1].x, t[i - 1].z), new Vector2(t[i].x, t[i].z), col);
        }

        static void Poly(Color32[] px, int w, int h, List<Vector2> poly, Color32 col)
        {
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++) Line(px, w, h, poly[j], poly[i], col);
        }

        static void Dot(Color32[] px, int w, int h, Vector3 at, int radius, Color32 col)
        {
            var (cx, cy) = ToPixel(new Vector2(at.x, at.z));
            for (int y = -radius; y <= radius; y++)
                for (int x = -radius; x <= radius; x++)
                    if (x * x + y * y <= radius * radius) Set(px, w, h, cx + x, cy + y, col);
        }

        static void Line(Color32[] px, int w, int h, Vector2 a, Vector2 b, Color32 col)
        {
            var (x0, y0) = ToPixel(a);
            var (x1, y1) = ToPixel(b);
            int steps = Mathf.Max(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0), 1);
            for (int s = 0; s <= steps; s++)
            {
                int x = Mathf.RoundToInt(Mathf.Lerp(x0, x1, s / (float)steps));
                int y = Mathf.RoundToInt(Mathf.Lerp(y0, y1, s / (float)steps));
                Set(px, w, h, x, y, col);
                Set(px, w, h, x + 1, y, col);
                Set(px, w, h, x, y + 1, col);
            }
        }

        static (int, int) ToPixel(Vector2 p) => (Mathf.RoundToInt((p.x - MinX) * Scale), Mathf.RoundToInt((p.y - MinZ) * Scale));

        static void Set(Color32[] px, int w, int h, int x, int y, Color32 col)
        {
            if (x >= 0 && x < w && y >= 0 && y < h) px[y * w + x] = col;
        }
    }
}
