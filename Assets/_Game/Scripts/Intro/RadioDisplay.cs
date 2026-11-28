using UnityEngine;

namespace GraveyardShift.Intro
{
    /// <summary>
    /// The car radio's display (intro/onboarding Task 10): an amber LCD on the dashboard that flips through the stations
    /// as text. The faces are drawn once at <see cref="Awake"/> from a small 5x7 pixel font (ASCII, no font asset, so
    /// nothing to bake), one texture per station plus a second "STATIC" face with other noise, swapped on the quad
    /// through a property block (<see cref="Show"/> changes it only when the face changes; nothing allocates per frame).
    /// </summary>
    public sealed class RadioDisplay : MonoBehaviour
    {
        public static readonly string[] Stations = { "SMOOTH JAZZ 88.1", "STATIC", "SQUIRREL FACTS FM", "COFFEE HOUSE 94.3", "FUNK 101.5", "EASY 99.9", "8-BIT FM" };

        public const int Columns = 18, GlyphW = 5, GlyphH = 7, Pad = 3;
        public const int TexWidth = Columns * (GlyphW + 1) + Pad * 2 - 1, TexHeight = GlyphH + Pad * 2;
        const string StaticText = "STATIC";

        [Tooltip("The LCD quad (Universal Render Pipeline/Unlit; its _BaseMap is swapped).")]
        [SerializeField] Renderer screen;
        [SerializeField] Color ink = new(1f, 0.75f, 0.36f, 1f);
        [SerializeField] Color glass = new(0.09f, 0.05f, 0.03f, 1f);

        Texture2D[] _faces;   // one per station
        Texture2D _staticB;   // the other noise frame
        MaterialPropertyBlock _block;
        Texture _shown;
        int _station = -1;
        static readonly int BaseMap = Shader.PropertyToID("_BaseMap");

        public int Station => _station;
        public string Text => _station >= 0 ? Stations[_station] : "";

        void Awake()
        {
            _block = new MaterialPropertyBlock();
            _faces = new Texture2D[Stations.Length];
            for (int i = 0; i < Stations.Length; i++)
                _faces[i] = Stations[i] == StaticText ? Face(StaticText, 1) : Face(Stations[i], 0);
            _staticB = Face(StaticText, 2);
        }

        void OnDestroy()
        {
            if (_faces != null) foreach (var f in _faces) if (f != null) Destroy(f);
            if (_staticB != null) Destroy(_staticB);
        }

        /// <summary>Shows a station at intro time <paramref name="t"/> (static flickers between two noise frames).</summary>
        public void Show(int station, float t)
        {
            if (_faces == null || screen == null) return;
            _station = Mathf.Clamp(station, 0, Stations.Length - 1);
            Texture face = _faces[_station];
            if (Stations[_station] == StaticText && ((int)(t * 12f) & 1) == 1) face = _staticB;
            if (face == _shown) return;
            _shown = face;
            screen.GetPropertyBlock(_block);
            _block.SetTexture(BaseMap, face);
            screen.SetPropertyBlock(_block);
        }

        // ───────────────────────── the pixel font ─────────────────────────

        public static bool HasGlyph(char c) => c == ' ' || Glyph(c) != null;

        Texture2D Face(string text, int noiseSeed)
        {
            var t = new Texture2D(TexWidth, TexHeight, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "Radio_" + text
            };
            var px = new Color32[TexWidth * TexHeight];
            Color32 bg = glass, on = ink, dim = Color.Lerp(glass, ink, 0.12f), speck = Color.Lerp(glass, ink, 0.45f);
            for (int i = 0; i < px.Length; i++) px[i] = bg;
            int x0 = Pad + (Columns - text.Length) * (GlyphW + 1) / 2;
            // Unlit segments behind every cell, like a real LCD.
            for (int col = 0; col < Columns; col++)
            for (int gy = 0; gy < GlyphH; gy++)
            for (int gx = 0; gx < GlyphW; gx++)
                px[(Pad + gy) * TexWidth + Pad + col * (GlyphW + 1) + gx] = dim;
            if (noiseSeed > 0)
                for (int y = 0; y < TexHeight; y++)
                for (int x = 0; x < TexWidth; x++)
                    if (Hash(x, y, noiseSeed) < 0.22f) px[y * TexWidth + x] = speck;
            for (int i = 0; i < text.Length; i++)
            {
                var g = Glyph(text[i]);
                if (g == null) continue;
                for (int row = 0; row < GlyphH; row++)
                for (int gx = 0; gx < GlyphW; gx++)
                    if (g[row][gx] == '#')
                        px[(Pad + GlyphH - 1 - row) * TexWidth + x0 + i * (GlyphW + 1) + gx] = on;
            }
            t.SetPixels32(px);
            t.Apply(false, true);
            return t;
        }

        static float Hash(int x, int y, int seed)
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 2147483647);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
        }

        static string[] Glyph(char c) => c switch
        {
            'A' => new[] { ".###.", "#...#", "#...#", "#####", "#...#", "#...#", "#...#" },
            'B' => new[] { "####.", "#...#", "#...#", "####.", "#...#", "#...#", "####." },
            'C' => new[] { ".###.", "#...#", "#....", "#....", "#....", "#...#", ".###." },
            'D' => new[] { "####.", "#...#", "#...#", "#...#", "#...#", "#...#", "####." },
            'E' => new[] { "#####", "#....", "#....", "####.", "#....", "#....", "#####" },
            'F' => new[] { "#####", "#....", "#....", "####.", "#....", "#....", "#...." },
            'G' => new[] { ".###.", "#...#", "#....", "#.###", "#...#", "#...#", ".####" },
            'H' => new[] { "#...#", "#...#", "#...#", "#####", "#...#", "#...#", "#...#" },
            'I' => new[] { ".###.", "..#..", "..#..", "..#..", "..#..", "..#..", ".###." },
            'J' => new[] { "..###", "...#.", "...#.", "...#.", "...#.", "#..#.", ".##.." },
            'K' => new[] { "#...#", "#..#.", "#.#..", "##...", "#.#..", "#..#.", "#...#" },
            'L' => new[] { "#....", "#....", "#....", "#....", "#....", "#....", "#####" },
            'M' => new[] { "#...#", "##.##", "#.#.#", "#.#.#", "#...#", "#...#", "#...#" },
            'N' => new[] { "#...#", "#...#", "##..#", "#.#.#", "#..##", "#...#", "#...#" },
            'O' => new[] { ".###.", "#...#", "#...#", "#...#", "#...#", "#...#", ".###." },
            'P' => new[] { "####.", "#...#", "#...#", "####.", "#....", "#....", "#...." },
            'Q' => new[] { ".###.", "#...#", "#...#", "#...#", "#.#.#", "#..#.", ".##.#" },
            'R' => new[] { "####.", "#...#", "#...#", "####.", "#.#..", "#..#.", "#...#" },
            'S' => new[] { ".####", "#....", "#....", ".###.", "....#", "....#", "####." },
            'T' => new[] { "#####", "..#..", "..#..", "..#..", "..#..", "..#..", "..#.." },
            'U' => new[] { "#...#", "#...#", "#...#", "#...#", "#...#", "#...#", ".###." },
            'V' => new[] { "#...#", "#...#", "#...#", "#...#", "#...#", ".#.#.", "..#.." },
            'W' => new[] { "#...#", "#...#", "#...#", "#.#.#", "#.#.#", "#.#.#", ".#.#." },
            'X' => new[] { "#...#", "#...#", ".#.#.", "..#..", ".#.#.", "#...#", "#...#" },
            'Y' => new[] { "#...#", "#...#", ".#.#.", "..#..", "..#..", "..#..", "..#.." },
            'Z' => new[] { "#####", "....#", "...#.", "..#..", ".#...", "#....", "#####" },
            '0' => new[] { ".###.", "#...#", "#..##", "#.#.#", "##..#", "#...#", ".###." },
            '1' => new[] { "..#..", ".##..", "..#..", "..#..", "..#..", "..#..", ".###." },
            '2' => new[] { ".###.", "#...#", "....#", "...#.", "..#..", ".#...", "#####" },
            '3' => new[] { "####.", "....#", "....#", ".###.", "....#", "....#", "####." },
            '4' => new[] { "...#.", "..##.", ".#.#.", "#..#.", "#####", "...#.", "...#." },
            '5' => new[] { "#####", "#....", "####.", "....#", "....#", "#...#", ".###." },
            '6' => new[] { ".###.", "#....", "#....", "####.", "#...#", "#...#", ".###." },
            '7' => new[] { "#####", "....#", "...#.", "..#..", ".#...", ".#...", ".#..." },
            '8' => new[] { ".###.", "#...#", "#...#", ".###.", "#...#", "#...#", ".###." },
            '9' => new[] { ".###.", "#...#", "#...#", ".####", "....#", "....#", ".###." },
            '-' => new[] { ".....", ".....", ".....", ".###.", ".....", ".....", "....." },
            '.' => new[] { ".....", ".....", ".....", ".....", ".....", ".##..", ".##.." },
            _ => null,
        };
    }
}
