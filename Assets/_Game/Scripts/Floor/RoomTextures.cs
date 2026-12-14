using System.Collections.Generic;
using UnityEngine;

namespace RubberbandRacing.Floor
{
    /// <summary>
    /// The bedroom's generated textures (plan M6k; no art assets to license): the road-map play rug, wooden floor
    /// planks, wallpaper, a props atlas (letter blocks, drawings for the walls) and a fine weave detail. Every texture
    /// keeps a white texel in its bottom-left corner for untextured vertex-coloured parts (<see cref="MeshKit.WhiteUv"/>).
    /// Colours are written as sRGB (the textures are sRGB). The rug is pale and soft on purpose: the saturated bands
    /// must stay the brightest thing on it.
    /// </summary>
    public static class RoomTextures
    {
        // ── Rug ──────────────────────────────────────────────────────────────────────────────
        public const int RugPixelsPerMetre = 400;
        /// <summary>Width of the rug's printed border (m): the edge of the throw area.</summary>
        public const float RugBorder = 0.07f;

        static readonly Color RugBase = new Color(0.86f, 0.81f, 0.70f);
        static readonly Color RugPark = new Color(0.68f, 0.77f, 0.58f);
        static readonly Color RugTree = new Color(0.55f, 0.67f, 0.50f);
        static readonly Color RugRoad = new Color(0.56f, 0.55f, 0.55f);
        static readonly Color RugRoadEdge = new Color(0.50f, 0.49f, 0.49f);
        static readonly Color RugDash = new Color(0.96f, 0.95f, 0.90f);
        static readonly Color RugWater = new Color(0.47f, 0.76f, 0.86f);
        static readonly Color RugBorderCol = new Color(0.42f, 0.62f, 0.66f);
        static readonly Color[] RugHouses =
        {
            new Color(0.90f, 0.64f, 0.56f), new Color(0.93f, 0.82f, 0.55f), new Color(0.70f, 0.75f, 0.88f),
            new Color(0.85f, 0.70f, 0.82f), new Color(0.95f, 0.92f, 0.86f),
        };

        /// <summary>A road on the rug: a polyline in rug metres (x across, z along, origin at the rug's corner).</summary>
        public struct RugRoadLine
        {
            public Vector2[] points;
            public bool closed;
            public float width;
        }

        /// <summary>The rug's road network (rug metres): a ring road, cross streets and a winding lane.</summary>
        public static List<RugRoadLine> RugRoads(Vector2 size)
        {
            var roads = new List<RugRoadLine>();
            float m = 0.32f;
            // Ring road with rounded corners.
            var ring = new List<Vector2>();
            float r = 0.28f;
            Vector2[] corners = { new Vector2(size.x - m - r, m + r), new Vector2(size.x - m - r, size.y - m - r), new Vector2(m + r, size.y - m - r), new Vector2(m + r, m + r) };
            float[] startAngle = { -90f, 0f, 90f, 180f };
            for (int c = 0; c < 4; c++)
                for (int i = 0; i <= 8; i++)
                {
                    float a = (startAngle[c] + i * 90f / 8f) * Mathf.Deg2Rad;
                    ring.Add(corners[c] + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r);
                }
            roads.Add(new RugRoadLine { points = ring.ToArray(), closed = true, width = 0.075f });
            // Cross streets.
            roads.Add(new RugRoadLine { points = new[] { new Vector2(m, size.y * 0.55f), new Vector2(size.x - m, size.y * 0.55f) }, width = 0.065f });
            roads.Add(new RugRoadLine { points = new[] { new Vector2(size.x * 0.42f, m), new Vector2(size.x * 0.42f, size.y * 0.55f) }, width = 0.065f });
            // A winding lane through the top half.
            var lane = new List<Vector2>();
            for (int i = 0; i <= 24; i++)
            {
                float t = i / 24f;
                lane.Add(new Vector2(Mathf.Lerp(size.x * 0.42f, size.x - m, t), size.y * 0.55f + Mathf.Sin(t * Mathf.PI) * (size.y - 2f * m) * 0.33f + Mathf.Sin(t * 9f) * 0.04f));
            }
            roads.Add(new RugRoadLine { points = lane.ToArray(), width = 0.055f });
            return roads;
        }

        public static Texture2D Rug(Vector2 size)
        {
            int ppm = RugPixelsPerMetre;
            int w = Mathf.RoundToInt(size.x * ppm), h = Mathf.RoundToInt(size.y * ppm);
            var px = new Color[w * h];
            var rng = new System.Random(7);

            // Base with a soft woolly mottle.
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float n = Mathf.PerlinNoise(x * 0.035f, y * 0.035f) * 0.6f + Mathf.PerlinNoise(x * 0.2f + 31f, y * 0.2f) * 0.4f;
                px[y * w + x] = RugBase * (0.95f + 0.07f * n);
            }

            // Parks (soft blobs) with round trees.
            Vector2[] parks = { new Vector2(size.x * 0.2f, size.y * 0.75f), new Vector2(size.x * 0.75f, size.y * 0.25f), new Vector2(size.x * 0.22f, size.y * 0.3f) };
            float[] parkR = { 0.34f, 0.3f, 0.22f };
            for (int p = 0; p < parks.Length; p++)
            {
                Blob(px, w, h, ppm, parks[p], parkR[p], RugPark, 0.06f, p * 13);
                for (int t = 0; t < 7; t++)
                {
                    float a = (float)rng.NextDouble() * Mathf.PI * 2f, d = (float)rng.NextDouble() * parkR[p] * 0.75f;
                    var c = parks[p] + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * d;
                    float radius = 0.035f + 0.02f * (float)rng.NextDouble();
                    var light = new Vector2(-0.24f, 0.27f) * radius;
                    Disc(px, w, h, ppm, c - light, radius, RugTree * 0.84f, 0.012f);
                    Disc(px, w, h, ppm, c, radius, RugTree, 0.006f);
                    Disc(px, w, h, ppm, c + light, radius * 0.63f, Color.Lerp(RugTree, RugPark, 0.62f), 0.006f);
                }
            }

            // A river across the bottom-right corner.
            var river = new List<Vector2>();
            for (int i = 0; i <= 30; i++)
            {
                float t = i / 30f;
                river.Add(new Vector2(Mathf.Lerp(size.x * 0.55f, size.x, t), Mathf.Lerp(0f, size.y * 0.42f, t) + Mathf.Sin(t * 7f) * 0.06f));
            }
            var water = river.ToArray();
            Stroke(px, w, h, ppm, water, false, 0.14f, RugDash, 0.012f, null);
            Stroke(px, w, h, ppm, water, false, 0.11f, RugWater, 0.008f, null);
            for (int i = 1; i < water.Length; i++)
            {
                var c = water[i] + Vector2.up * (i % 2 == 0 ? 0.023f : -0.024f);
                var half = Vector2.right * (i % 3 == 0 ? 0.021f : 0.012f);
                Stroke(px, w, h, ppm, new[] { c - half, c + half }, false, 0.006f, Color.Lerp(RugWater, RugDash, 0.62f), 0.003f, null);
            }

            // Roads: an edge, the asphalt, then a dashed centre line.
            var roads = RugRoads(size);
            foreach (var road in roads) Stroke(px, w, h, ppm, road.points, road.closed, road.width + 0.012f, RugRoadEdge, 0.003f, null);
            foreach (var road in roads) Stroke(px, w, h, ppm, road.points, road.closed, road.width, RugRoad, 0.003f, null);
            foreach (var road in roads) Stroke(px, w, h, ppm, road.points, road.closed, 0.006f, RugDash, 0.0015f, s => Mathf.Repeat(s, 0.06f) < 0.032f);

            // Houses: little roofs seen from above along the cross street and the ring.
            for (int i = 0; i < 26; i++)
            {
                var road = roads[i % 3 == 0 ? 1 : 0];
                int seg = rng.Next(road.points.Length - 1);
                Vector2 a = road.points[seg], b = road.points[seg + 1];
                Vector2 dir = (b - a).normalized, side = new Vector2(-dir.y, dir.x) * (rng.Next(2) == 0 ? 1f : -1f);
                Vector2 c = Vector2.Lerp(a, b, (float)rng.NextDouble()) + side * (road.width * 0.5f + 0.06f);
                if (c.x < 0.15f || c.y < 0.15f || c.x > size.x - 0.15f || c.y > size.y - 0.15f) continue;
                House(px, w, h, ppm, c, dir, RugHouses[rng.Next(RugHouses.Length)]);
            }

            // Border: the edge of the throw area, with a cream inner line.
            int bpx = Mathf.RoundToInt(RugBorder * ppm), line = Mathf.RoundToInt(0.012f * ppm), gap = Mathf.RoundToInt(0.018f * ppm);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int e = Mathf.Min(Mathf.Min(x, y), Mathf.Min(w - 1 - x, h - 1 - y));
                if (e < bpx)
                {
                    float n = 0.94f + 0.06f * Mathf.PerlinNoise(x * 0.3f, y * 0.3f);
                    bool stripe = e >= bpx - gap - line && e < bpx - gap;
                    bool check = e < gap * 2 && ((x / gap + y / gap) % 2 == 0);
                    Color edge = check ? Color.Lerp(RugBorderCol, RugDash, 0.43f) : RugBorderCol;
                    px[y * w + x] = (stripe ? RugDash : edge) * n;
                }
            }
            px[0] = Color.white;
            return Make("Rug", w, h, px, TextureWrapMode.Clamp);
        }

        static void Blob(Color[] px, int w, int h, int ppm, Vector2 c, float r, Color col, float soft, int seed)
        {
            int x0 = Mathf.Max(0, (int)((c.x - r * 1.3f) * ppm)), x1 = Mathf.Min(w - 1, (int)((c.x + r * 1.3f) * ppm));
            int y0 = Mathf.Max(0, (int)((c.y - r * 1.3f) * ppm)), y1 = Mathf.Min(h - 1, (int)((c.y + r * 1.3f) * ppm));
            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                Vector2 p = new Vector2(x, y) / ppm - c;
                float a = Mathf.Atan2(p.y, p.x);
                float rr = r * (1f + 0.15f * Mathf.Sin(a * 3f + seed) + 0.08f * Mathf.Sin(a * 5f + seed * 2f));
                float k = Mathf.Clamp01((rr - p.magnitude) / soft);
                if (k > 0f) px[y * w + x] = Color.Lerp(px[y * w + x], col * (0.96f + 0.05f * Mathf.PerlinNoise(x * 0.1f, y * 0.1f)), k);
            }
        }

        static void Disc(Color[] px, int w, int h, int ppm, Vector2 c, float r, Color col, float soft)
        {
            int x0 = Mathf.Max(0, (int)((c.x - r - soft) * ppm)), x1 = Mathf.Min(w - 1, (int)((c.x + r + soft) * ppm));
            int y0 = Mathf.Max(0, (int)((c.y - r - soft) * ppm)), y1 = Mathf.Min(h - 1, (int)((c.y + r + soft) * ppm));
            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                float d = (new Vector2(x, y) / ppm - c).magnitude;
                float k = Mathf.Clamp01((r - d) / soft + 0.5f);
                if (k > 0f) px[y * w + x] = Color.Lerp(px[y * w + x], col, k);
            }
        }

        /// <summary>Paints a polyline of <paramref name="width"/>; <paramref name="pattern"/> (arc length → on?) makes dashes.</summary>
        static void Stroke(Color[] px, int w, int h, int ppm, Vector2[] pts, bool closed, float width, Color col, float soft, System.Func<float, bool> pattern)
        {
            int n = pts.Length, segs = closed ? n : n - 1;
            float hw = width * 0.5f, arc = 0f;
            for (int s = 0; s < segs; s++)
            {
                Vector2 a = pts[s], b = pts[(s + 1) % n], ab = b - a;
                float len = ab.magnitude;
                if (len < 1e-6f) continue;
                float pad = hw + soft;
                int x0 = Mathf.Max(0, (int)((Mathf.Min(a.x, b.x) - pad) * ppm)), x1 = Mathf.Min(w - 1, (int)((Mathf.Max(a.x, b.x) + pad) * ppm) + 1);
                int y0 = Mathf.Max(0, (int)((Mathf.Min(a.y, b.y) - pad) * ppm)), y1 = Mathf.Min(h - 1, (int)((Mathf.Max(a.y, b.y) + pad) * ppm) + 1);
                for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    Vector2 p = new Vector2(x + 0.5f, y + 0.5f) / ppm;
                    float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / (len * len));
                    float d = (p - (a + ab * t)).magnitude;
                    float k = Mathf.Clamp01((hw - d) / soft + 0.5f);
                    if (k <= 0f) continue;
                    if (pattern != null && !pattern(arc + t * len)) continue;
                    int i = y * w + x;
                    px[i] = Color.Lerp(px[i], col, k);
                }
                arc += len;
            }
        }

        static void House(Color[] px, int w, int h, int ppm, Vector2 c, Vector2 dir, Color roof)
        {
            Vector2 side = new Vector2(-dir.y, dir.x);
            float hl = 0.045f, hs = 0.035f;
            int x0 = Mathf.Max(0, (int)((c.x - 0.08f) * ppm)), x1 = Mathf.Min(w - 1, (int)((c.x + 0.08f) * ppm));
            int y0 = Mathf.Max(0, (int)((c.y - 0.08f) * ppm)), y1 = Mathf.Min(h - 1, (int)((c.y + 0.08f) * ppm));
            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                Vector2 p = new Vector2(x + 0.5f, y + 0.5f) / ppm - c;
                float u = Vector2.Dot(p, dir), v = Vector2.Dot(p, side);
                if (Mathf.Abs(u) > hl || Mathf.Abs(v) > hs) continue;
                bool edge = Mathf.Abs(u) > hl - 0.004f || Mathf.Abs(v) > hs - 0.004f;
                // Two roof slopes: one side a touch darker, the ridge along the street.
                Color c2 = roof * (v > 0f ? 1f : 0.86f);
                if (Mathf.Abs(v) < 0.002f) c2 = roof * 1.05f;
                px[y * w + x] = edge ? roof * 0.7f : c2;
            }
        }

        // ── Wood floor ────────────────────────────────────────────────────────────────────────
        /// <summary>Metres of floor one repeat of <see cref="Planks"/> covers.</summary>
        public const float PlankTile = 1.2f;

        // Soft occlusion under the fixed toys. Stamp only each toy's footprint into
        // a single-channel map, so close views retain contact even with SSAO off.
        public static Texture2D FloorShade(BedroomPlan plan)
        {
            const int n = 384;
            var r = plan.room;
            var pixels = new byte[n * n];
            System.Array.Fill(pixels, (byte)255);
            foreach (var prop in plan.props)
            {
                if (prop.kind == BedroomPlan.Kind.TrainSet) continue;
                var center = prop.position;
                var half = prop.Footprint.size * .5f;
                if (prop.kind == BedroomPlan.Kind.Marshal) half = new Vector2(.18f, .145f);
                if (prop.kind == BedroomPlan.Kind.ToyCar) half.y *= .67f;
                int X(float x) => Mathf.Clamp((int)((x - r.xMin) / r.width * n), 0, n - 1);
                int Y(float y) => Mathf.Clamp((int)((y - r.yMin) / r.height * n), 0, n - 1);
                int x0 = X(center.x - half.x * 2), x1 = X(center.x + half.x * 2);
                int y0 = Y(center.y - half.y * 2), y1 = Y(center.y + half.y * 2);
                for (int j = y0; j <= y1; j++)
                for (int i = x0; i <= x1; i++)
                {
                    float x = (r.xMin + (i + .5f) * r.width / n - center.x) / half.x;
                    float y = (r.yMin + (j + .5f) * r.height / n - center.y) / half.y;
                    float d = x * x + y * y;
                    float shade = .45f * Mathf.Exp(-d * 1.15f) + .45f * Mathf.Exp(-d * 4);
                    pixels[j * n + i] = (byte)(pixels[j * n + i] * (1 - shade));
                }
            }
            var tex = new Texture2D(n, n, TextureFormat.R8, true, true)
                { name = "Toy occlusion", wrapMode = TextureWrapMode.Clamp };
            tex.SetPixelData(pixels, 0);
            tex.Apply(true, true);
            return tex;
        }

        public static Texture2D Planks()
        {
            const int n = 512;
            var px = new Color[n * n];
            const int rows = 10; // 12 cm boards
            var oak = new Color(0.78f, 0.6f, 0.42f);
            var rng = new System.Random(3);
            var offsets = new float[rows];
            var lengths = new float[rows];
            var tints = new float[rows * 4];
            for (int r = 0; r < rows; r++)
            {
                offsets[r] = (float)rng.NextDouble();
                lengths[r] = rng.Next(2) == 0 ? 0.5f : 1f; // boards of 0.6 or 1.2 m (whole fractions of the tile)
                for (int k = 0; k < 4; k++) tints[r * 4 + k] = 0.86f + 0.2f * (float)rng.NextDouble();
            }
            for (int y = 0; y < n; y++)
            {
                float fy = y / (float)n * rows;
                int row = Mathf.Min(rows - 1, (int)fy);
                float inRow = fy - row;
                for (int x = 0; x < n; x++)
                {
                    float u = Mathf.Repeat(x / (float)n + offsets[row], 1f);
                    int board = (int)(u / lengths[row]);
                    float inBoard = Mathf.Repeat(u, lengths[row]) / lengths[row];
                    float tint = tints[row * 4 + Mathf.Min(board, 3)];
                    // Grain: long stretched noise lines, with a few knots' worth of waviness.
                    float gx = x / (float)n * 6f, gy = (y / (float)n * rows + row * 3.1f) * 9f;
                    float grain = Mathf.PerlinNoise(gx * 0.7f + row * 5f, gy + Mathf.PerlinNoise(gx * 2f, row) * 1.5f);
                    float rings = Mathf.Abs(Mathf.Sin(grain * 18f)) * 0.05f;
                    var c = oak * tint * (0.88f + 0.12f * grain - rings);
                    bool seam = inRow < 0.012f || inRow > 0.988f || inBoard < 0.003f || inBoard > 0.997f;
                    if (seam) c *= 0.55f;
                    px[y * n + x] = c;
                }
            }
            px[0] = Color.white;
            return Make("Planks", n, n, px, TextureWrapMode.Repeat);
        }

        // ── Wallpaper ─────────────────────────────────────────────────────────────────────────
        /// <summary>Metres of wall one repeat of <see cref="Wallpaper"/> covers.</summary>
        public const float WallpaperTile = 0.5f;

        public static Texture2D Wallpaper()
        {
            const int n = 256;
            var px = new Color[n * n];
            var baseCol = new Color(0.76f, 0.84f, 0.90f);
            var stripe = new Color(0.82f, 0.89f, 0.93f);
            var star = new Color(0.98f, 0.86f, 0.45f);
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = x / (float)n, v = y / (float)n;
                var c = Mathf.Repeat(u * 4f, 1f) < 0.5f ? baseCol : stripe;
                // Two little stars per tile, offset like a half-drop pattern.
                for (int s = 0; s < 2; s++)
                {
                    Vector2 sc = s == 0 ? new Vector2(0.25f, 0.25f) : new Vector2(0.75f, 0.75f);
                    Vector2 d = new Vector2(u, v) - sc;
                    float a = Mathf.Atan2(d.y, d.x), r = d.magnitude;
                    float edge = 0.045f * (0.62f + 0.38f * Mathf.Cos(a * 5f + Mathf.PI * 0.5f));
                    if (r < edge) c = star;
                }
                px[y * n + x] = c * (0.97f + 0.03f * Mathf.PerlinNoise(x * 0.4f, y * 0.4f));
            }
            px[0] = Color.white;
            return Make("Wallpaper", n, n, px, TextureWrapMode.Repeat);
        }

        // ── Props atlas ───────────────────────────────────────────────────────────────────────
        public const int AtlasTiles = 4;
        public const string BlockLetters = "ABCRUN12";

        /// <summary>Uv rect of atlas tile <paramref name="index"/> (row-major from the bottom-left; tile 0 is white).</summary>
        public static Rect AtlasRect(int index, float inset = 0.004f)
        {
            float s = 1f / AtlasTiles;
            int cx = index % AtlasTiles, cy = index / AtlasTiles;
            return new Rect(cx * s + inset, cy * s + inset, s - 2f * inset, s - 2f * inset);
        }

        /// <summary>Tile of a block letter (an index into <see cref="BlockLetters"/>).</summary>
        public static int LetterTile(int letter) => 1 + letter % BlockLetters.Length;
        public const int PosterRainbow = 9, PosterRocket = 10, PosterCar = 11, QuiltPrint = 12, Roundel = 13, Checks = 14;

        public static Texture2D PropsAtlas()
        {
            const int tile = 256, n = tile * AtlasTiles;
            var px = new Color[n * n];
            for (int i = 0; i < px.Length; i++) px[i] = Color.white;
            for (int l = 0; l < BlockLetters.Length; l++) DrawTile(px, n, tile, LetterTile(l), (u, v) => LetterFace(BlockLetters[l], u, v));
            DrawTile(px, n, tile, PosterRainbow, Rainbow);
            DrawTile(px, n, tile, PosterRocket, Rocket);
            DrawTile(px, n, tile, PosterCar, CarDrawing);
            DrawTile(px, n, tile, QuiltPrint, Patchwork);
            DrawTile(px, n, tile, Roundel, (x, y) =>
            {
                float r = new Vector2(x - .5f, y - .5f).magnitude;
                if (r > .42f && r < .46f) return new Color(.94f, .28f, .16f);
                return PixelFont.TextAt("7", (x - .31f) * 13, (.76f - y) * 13) ? Ink : Paper;
            });
            DrawTile(px, n, tile, Checks, (x, y) => ((int)(x * 14) + (int)(y * 2)) % 2 == 0 ? Paper : Ink);
            return Make("PropsAtlas", n, n, px, TextureWrapMode.Clamp);
        }

        static readonly Color Ink = new Color(.1f, .19f, .34f);

        // One continuous print from hem to hem. The seam positions match the folds in Quilt.
        static Color Patchwork(float u, float v)
        {
            float hem = Mathf.Min(Mathf.Min(u, 1 - u), Mathf.Min(v, 1 - v));
            if (hem < .026f) return hem < .017f ? Ink : new Color(1, .75f, .19f);
            float x = u * 9, y = v * 7;
            int i = (int)x, j = (int)y;
            x -= i + .5f;
            y -= j + .5f;
            Color c = ((i + j) % 2, (i + 2 * j) % 3) switch
            {
                (0, 0) => new Color(.12f, .38f, .62f),
                (0, 1) => new Color(.13f, .47f, .62f),
                (0, _) => new Color(.17f, .29f, .51f),
                (1, 0) => new Color(.37f, .69f, .78f),
                _ => new Color(.27f, .55f, .78f)
            };
            if ((i + j) % 2 == 0)
            {
                float a = Mathf.Atan2(x, y);
                if (x * x + y * y < Mathf.Pow(.225f + .09f * Mathf.Cos(5 * a), 2))
                    c = (i + j) % 4 == 0 ? new Color(1, .76f, .23f) : Paper;
            }
            if (j == 1 && Mathf.Abs(y) < .33f)
                c = ((int)((x + .5f) * 3) + (y > 0 ? 1 : 0) + i) % 2 == 0 ? Ink : Paper;
            float edge = Mathf.Max(Mathf.Abs(x), Mathf.Abs(y));
            return c * (.81f + .19f * Mathf.Clamp01((.5f - edge) * 12));
        }

        static void DrawTile(Color[] px, int n, int tile, int index, System.Func<float, float, Color> f)
        {
            int ox = index % AtlasTiles * tile, oy = index / AtlasTiles * tile;
            for (int y = 0; y < tile; y++)
            for (int x = 0; x < tile; x++)
                px[(oy + y) * n + ox + x] = f((x + 0.5f) / tile, (y + 0.5f) / tile);
        }

        // A block face: an inset frame and a big letter, printed darker than the block's paint (the texture multiplies it).
        static Color LetterFace(char ch, float u, float v)
        {
            float e = Mathf.Min(Mathf.Min(u, v), Mathf.Min(1f - u, 1f - v));
            if (e > 0.08f && e < 0.12f) return new Color(0.6f, 0.6f, 0.6f);
            float gx = (u - 0.24f) / 0.52f * PixelFont.GlyphW, gy = (0.82f - v) / 0.64f * PixelFont.GlyphH;
            return PixelFont.TextAt(ch.ToString(), gx, gy) ? new Color(0.42f, 0.42f, 0.42f) : Color.white;
        }

        // Crayon drawings: a wobbly hand-drawn line, flat fills, paper background.
        static readonly Color Paper = new Color(0.97f, 0.95f, 0.89f);

        static float Wobble(float u, float v, float k = 1f) => (Mathf.PerlinNoise(u * 14f, v * 14f) - 0.5f) * 0.02f * k;

        static Color Crayon(Color c, float u, float v)
        {
            // Crayon texture: streaky, with paper showing through.
            float streak = Mathf.PerlinNoise(u * 90f + v * 30f, v * 6f);
            return Color.Lerp(Paper, c, 0.75f + 0.25f * streak);
        }

        static Color Rainbow(float u, float v)
        {
            var c = Paper;
            // Arcs centred below the middle.
            float r = new Vector2(u - 0.5f, v - 0.25f).magnitude + Wobble(u, v);
            Color[] bands = { new Color(0.9f, 0.25f, 0.25f), new Color(0.96f, 0.6f, 0.2f), new Color(0.98f, 0.85f, 0.25f), new Color(0.35f, 0.75f, 0.35f), new Color(0.3f, 0.55f, 0.9f), new Color(0.6f, 0.4f, 0.85f) };
            if (v > 0.25f && r > 0.18f && r < 0.42f) c = Crayon(bands[Mathf.Clamp((int)((0.42f - r) / 0.04f), 0, 5)], u, v);
            // Sun in the corner with rays.
            Vector2 s = new Vector2(u - 0.82f, v - 0.82f);
            float sr = s.magnitude + Wobble(u, v);
            float ray = Mathf.Abs(Mathf.Sin(Mathf.Atan2(s.y, s.x) * 6f));
            if (sr < 0.09f || (sr < 0.15f && ray > 0.85f)) c = Crayon(new Color(0.98f, 0.78f, 0.2f), u, v);
            // Clouds at the arc's feet.
            if (new Vector2((u - 0.13f) * 0.8f, v - 0.25f).magnitude < 0.09f + Wobble(u, v) || new Vector2((u - 0.87f) * 0.8f, v - 0.25f).magnitude < 0.09f + Wobble(u, v))
                c = Color.Lerp(Paper, Color.white, 0.6f) * 1.02f;
            // Grass along the bottom.
            if (v < 0.12f + Wobble(u, 0.1f, 2f)) c = Crayon(new Color(0.4f, 0.72f, 0.3f), u, v);
            return Frame(c, u, v);
        }

        static Color Rocket(float u, float v)
        {
            var c = new Color(0.16f, 0.2f, 0.38f);
            float twinkle = Mathf.PerlinNoise(u * 40f, v * 40f);
            if (twinkle > 0.82f) c = new Color(1f, 0.95f, 0.7f);
            // Body: an upright ellipse with a nose cone, fins, a window and a flame.
            float bx = (u - 0.5f) / 0.13f, by = (v - 0.52f) / 0.28f;
            bool body = bx * bx + by * by < 1f;
            bool fins = v > 0.24f && v < 0.42f && Mathf.Abs(u - 0.5f) < 0.2f - (v - 0.24f) * 0.6f && Mathf.Abs(u - 0.5f) > 0.08f;
            bool flame = v < 0.26f && v > 0.08f && Mathf.Abs(u - 0.5f) < (v - 0.08f) * 0.5f + Wobble(u, v, 2f);
            if (flame) c = Crayon(v < 0.17f ? new Color(0.98f, 0.8f, 0.2f) : new Color(0.95f, 0.45f, 0.15f), u, v);
            if (fins) c = Crayon(new Color(0.85f, 0.2f, 0.2f), u, v);
            if (body) c = Crayon(v > 0.7f ? new Color(0.85f, 0.2f, 0.2f) : new Color(0.92f, 0.92f, 0.95f), u, v);
            if (new Vector2(u - 0.5f, v - 0.56f).magnitude < 0.055f) c = Crayon(new Color(0.35f, 0.7f, 0.95f), u, v);
            // A moon.
            if (new Vector2(u - 0.2f, v - 0.8f).magnitude < 0.08f && new Vector2(u - 0.24f, v - 0.83f).magnitude > 0.07f) c = new Color(0.98f, 0.92f, 0.6f);
            return Frame(c, u, v);
        }

        static Color CarDrawing(float u, float v)
        {
            var c = Paper;
            // Road and a sun.
            if (v < 0.28f + Wobble(u, 0.3f)) c = Crayon(new Color(0.45f, 0.45f, 0.48f), u, v);
            if (v < 0.17f && v > 0.15f && Mathf.Repeat(u * 6f, 1f) < 0.5f) c = Color.white;
            if (new Vector2(u - 0.15f, v - 0.82f).magnitude < 0.08f + Wobble(u, v)) c = Crayon(new Color(0.98f, 0.8f, 0.2f), u, v);
            // A racing car: low body, a cockpit bump, wings, big wheels.
            float x = u + Wobble(u, v), y = v + Wobble(v, u);
            if (y > 0.3f && y < 0.42f && x > 0.18f && x < 0.84f) c = Crayon(new Color(0.88f, 0.22f, 0.2f), u, v);
            if (new Vector2((x - 0.5f) * 1.6f, y - 0.42f).magnitude < 0.08f && y > 0.42f) c = Crayon(new Color(0.88f, 0.22f, 0.2f), u, v);
            if (new Vector2(x - 0.5f, y - 0.47f).magnitude < 0.035f) c = Crayon(new Color(0.95f, 0.85f, 0.3f), u, v); // helmet
            if (x > 0.78f && x < 0.86f && y > 0.42f && y < 0.52f) c = Crayon(new Color(0.2f, 0.2f, 0.25f), u, v);   // rear wing
            if (new Vector2(x - 0.3f, y - 0.31f).magnitude < 0.075f || new Vector2(x - 0.72f, y - 0.31f).magnitude < 0.075f)
                c = Crayon(new Color(0.12f, 0.12f, 0.14f), u, v);
            // Speed lines and a name in crayon letters.
            if (x < 0.15f && x > 0.04f && (Mathf.Abs(y - 0.36f) < 0.006f || Mathf.Abs(y - 0.41f) < 0.006f)) c = new Color(0.3f, 0.3f, 0.35f);
            if (PixelFont.TextAt("VROOM", (u - 0.3f) / 0.4f * PixelFont.Width("VROOM"), (0.78f - v) / 0.11f * PixelFont.GlyphH)) c = Crayon(new Color(0.3f, 0.45f, 0.85f), u, v);
            return Frame(c, u, v);
        }

        // Paper edge: a thin darker margin so the drawing reads as a sheet on the wall.
        static Color Frame(Color c, float u, float v)
        {
            float e = Mathf.Min(Mathf.Min(u, v), Mathf.Min(1f - u, 1f - v));
            return e < 0.02f ? Paper * 0.92f : c;
        }

        // ── Detail ────────────────────────────────────────────────────────────────────────────
        /// <summary>A soft over-under weave, averaging 0.5 (the shader turns it into a multiplier around 1).</summary>
        public static Texture2D Weave()
        {
            const int n = 64;
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = x / (float)n * Mathf.PI * 2f * 4f, v = y / (float)n * Mathf.PI * 2f * 4f;
                bool over = ((x / 8) + (y / 8)) % 2 == 0;
                float thread = over ? Mathf.Abs(Mathf.Sin(v * 0.5f)) : Mathf.Abs(Mathf.Sin(u * 0.5f));
                float g = 0.5f + 0.5f * (thread - 0.64f);
                px[y * n + x] = new Color(g, g, g, 1f);
            }
            return Make("Weave", n, n, px, TextureWrapMode.Repeat, linear: true);
        }

        static Texture2D Make(string name, int w, int h, Color[] px, TextureWrapMode wrap, bool linear = false)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true, linear) { name = name, wrapMode = wrap, anisoLevel = 8, filterMode = FilterMode.Trilinear };
            var c32 = new Color32[px.Length];
            for (int i = 0; i < px.Length; i++)
            {
                var c = px[i];
                c32[i] = new Color32((byte)(Mathf.Clamp01(c.r) * 255f), (byte)(Mathf.Clamp01(c.g) * 255f), (byte)(Mathf.Clamp01(c.b) * 255f), 255);
            }
            tex.SetPixels32(c32);
            tex.Apply(true);
            return tex;
        }
    }
}
