using UnityEngine;

namespace RubberbandRacing.Vehicle
{
    /// <summary>
    /// Paints a car's decal texture (plan M6j livery): the race number in a white roundel, the plain number with a dark
    /// outline, and the driver's name with an outline. Slanted racing numerals follow the engine cover,
    /// and the compact name strip uses <see cref="PixelFont"/>. The texture wrapper is separate.
    /// </summary>
    public static class CarDecals
    {
        public const int Size = 512;

        /// <summary>Race numbers by colour index: a fixed, arcade-looking number per livery.</summary>
        public static readonly int[] Numbers = { 7, 21, 3, 44, 12, 77, 9, 55 };

        public static int NumberFor(int colorIndex) => Numbers[((colorIndex % Numbers.Length) + Numbers.Length) % Numbers.Length];

        static readonly System.Collections.Generic.Dictionary<int, Color32[]> NumberLayers = new System.Collections.Generic.Dictionary<int, Color32[]>();
        static readonly Color32 Clear = new Color32(255, 255, 255, 0);
        static readonly Color Ink = new Color(0.06f, 0.06f, 0.08f);

        /// <summary>RGBA pixels (row 0 at the bottom), Size × Size.</summary>
        public static Color32[] Pixels(int number, string name)
        {
            // The number layer is the expensive half and the same for every car with that colour: cached.
            number = Mathf.Clamp(number, 0, 999);
            Color32[] numbers;
            lock (NumberLayers)
            {
                if (!NumberLayers.TryGetValue(number, out numbers))
                {
                    numbers = new Color32[Size * Size];
                    for (int i = 0; i < numbers.Length; i++) numbers[i] = Clear;
                    string num = number.ToString();
                    Roundel(numbers, Px(CarModelMeshes.RoundelUv), num);
                    Outlined(numbers, Px(CarModelMeshes.NumberUv), num, 0.78f, 10f);
                    NumberLayers[number] = numbers;
                }
            }
            var px = (Color32[])numbers.Clone();
            string n = PixelFont.Drawable(name);
            if (n.Length > 14) n = n.Substring(0, 14);
            if (n.Length > 0) Outlined(px, Px(CarModelMeshes.NameUv), n, 0.72f, 4f);
            return px;
        }

        // While the vote runs, rasterise the known driver names off the main thread.
        // Only the main thread touches this per-round cache or creates textures.
        static readonly System.Collections.Generic.Dictionary<(int, string), System.Threading.Tasks.Task<Color32[]>> Prepared = new();

        internal static void Prepare(int number, string name)
        {
            if (!Prepared.ContainsKey((number, name)))
                Prepared.Add((number, name), System.Threading.Tasks.Task.Run(() => Pixels(number, name)));
        }

        internal static void ClearPrepared() => Prepared.Clear();

        public static Texture2D Create(int number, string name, Texture2D reuse = null)
        {
            var tex = reuse ? reuse : new Texture2D(Size, Size, TextureFormat.RGBA32, true, false)
            {
                name = "CarDecals", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4,
            };
            var ready = Prepared.TryGetValue((number, name), out var task) && task.IsCompletedSuccessfully;
            tex.SetPixels32(ready ? task.Result : Pixels(number, name));
            Prepared.Remove((number, name));
            tex.Apply(true, false);
            return tex;
        }

        static RectInt Px(Rect uv) => new RectInt(Mathf.RoundToInt(uv.x * Size), Mathf.RoundToInt(uv.y * Size),
            Mathf.RoundToInt(uv.width * Size), Mathf.RoundToInt(uv.height * Size));

        /// <summary>A white disc with a dark rim and the number in dark ink.</summary>
        static void Roundel(Color32[] px, RectInt r, string text)
        {
            float cx = r.x + r.width * 0.5f, cy = r.y + r.height * 0.5f, rad = r.width * 0.5f - 6f;
            var ink = RaceDigits(text, r.width, r.height, 0.59f, 0.70f);
            for (int y = 0; y < r.height; y++)
                for (int x = 0; x < r.width; x++)
                {
                    float d = Mathf.Sqrt((r.x + x + 0.5f - cx) * (r.x + x + 0.5f - cx) + (r.y + y + 0.5f - cy) * (r.y + y + 0.5f - cy));
                    float disc = Mathf.Clamp01(rad - d + 0.5f);
                    if (disc <= 0f) continue;
                    float rim = Mathf.Clamp01(d - (rad - 9f) + 0.5f);
                    Color c = Color.Lerp(Color.white, Ink, Mathf.Max(rim, ink[y * r.width + x]));
                    c.a = disc;
                    px[(r.y + y) * Size + r.x + x] = c;
                }
        }

        /// <summary>White text with a dark outline on a transparent background, centred, filling `fill` of the height.</summary>
        static void Outlined(Color32[] px, RectInt r, string text, float fill, float outline)
        {
            var cov = r == Px(CarModelMeshes.NumberUv) ? RaceDigits(text, r.width, r.height, fill, 0.88f)
                : TextCoverage(text, r.width, r.height, fill, 0.92f);
            var edge = Dilate(cov, r.width, r.height, outline);
            for (int y = 0; y < r.height; y++)
                for (int x = 0; x < r.width; x++)
                {
                    int i = y * r.width + x;
                    float a = Mathf.Max(cov[i], edge[i]);
                    if (a <= 0f) continue;
                    Color c = Color.Lerp(Ink, Color.white, a > 0f ? cov[i] / a : 0f);
                    c.a = a;
                    px[(r.y + y) * Size + r.x + x] = c;
                }
        }

        // A compact varsity face with cut corners. Each digit occupies 0.66 × 1 units.
        static float[] RaceDigits(string text, int w, int h, float fill, float maxWidth)
        {
            float width = 0.76f * text.Length - 0.1f;
            float scale = Mathf.Min(h * fill, w * maxWidth / (width + 0.15f));
            var cov = new float[w * h];
            for (int y = 0; y < h; y++)
            {
                float v = (y + 0.5f - h * 0.5f) / scale + 0.5f;
                if (v < 0 || v > 1) continue;
                for (int x = 0; x < w; x++)
                {
                    float u = (x + 0.5f - w * 0.5f) / scale + width * 0.5f - (v - 0.5f) * 0.14f;
                    if (u < 0 || u >= width) continue;
                    int k = (int)(u / 0.76f);
                    u -= k * 0.76f;
                    if (u > 0.66f) continue;
                    bool left = u < 0.20f, right = u > 0.46f;
                    bool top = v > 0.813f, mid = Mathf.Abs(0.5f - v) < 0.09f, bottom = v < 0.187f;
                    bool edge = Mathf.Abs(u - 0.33f) + Mathf.Abs(v - 0.5f) < 0.736f;
                    bool ink = text[k] switch
                    {
                        '1' => u > 0.23f && u < 0.46f || u < 0.24f && v > 0.73f && v < 0.88f + 0.7f * u,
                        '2' => top || bottom || mid || (v > 0.5f ? right : left),
                        '3' => top || bottom || mid && u > 0.1f || right,
                        '4' => right || v > 0.27f && v < 0.46f || left && v > 0.28f,
                        '5' => top || bottom || mid || (v > 0.5f ? left : right),
                        '6' => top || bottom || mid || left || right && v < 0.5f,
                        '7' => top || Mathf.Abs(u - (0.129f + v * 0.5f)) < 0.119f,
                        '8' => top || bottom || mid || left || right,
                        '9' => top || bottom || mid || right || left && v > 0.5f,
                        _ => top || bottom || left || right,
                    };
                    if (ink && (edge || text[k] == '7' || text[k] == '4')) cov[y * w + x] = 1f;
                }
            }
            return cov;
        }

        /// <summary>Coverage (0..1) of the text in a w × h box: height `fill` of the box, width at most `maxWidth` of it.</summary>
        public static float[] TextCoverage(string text, int w, int h, float fill, float maxWidth)
        {
            var cov = new float[w * h];
            float tw = PixelFont.Width(text);
            if (tw <= 0f) return cov;
            float scale = Mathf.Min(h * fill / PixelFont.GlyphH, w * maxWidth / tw);
            float x0 = (w - tw * scale) * 0.5f, top = (h + PixelFont.GlyphH * scale) * 0.5f;
            float gx = 0f;
            foreach (char ch in text)
            {
                for (int row = 0; row < PixelFont.GlyphH; row++)
                    for (int col = 0; col < PixelFont.GlyphW; col++)
                    {
                        if (!PixelFont.TextAt(ch.ToString(), col + 0.5f, row + 0.5f)) continue;
                        float ax = x0 + (gx + col) * scale, bx = ax + scale;
                        float by = top - row * scale, ay = by - scale;
                        FillRect(cov, w, h, ax, ay, bx, by);
                    }
                gx += PixelFont.Advance(ch);
            }
            for (int i = 0; i < cov.Length; i++) cov[i] = Mathf.Min(cov[i], 1f);
            return cov;
        }

        /// <summary>Adds the exact area of [ax, bx] × [ay, by] covering each pixel.</summary>
        static void FillRect(float[] cov, int w, int h, float ax, float ay, float bx, float by)
        {
            int x0 = Mathf.Max(0, Mathf.FloorToInt(ax)), x1 = Mathf.Min(w - 1, Mathf.CeilToInt(bx) - 1);
            int y0 = Mathf.Max(0, Mathf.FloorToInt(ay)), y1 = Mathf.Min(h - 1, Mathf.CeilToInt(by) - 1);
            for (int y = y0; y <= y1; y++)
            {
                float oy = Mathf.Min(by, y + 1) - Mathf.Max(ay, y);
                if (oy <= 0f) continue;
                for (int x = x0; x <= x1; x++)
                {
                    float ox = Mathf.Min(bx, x + 1) - Mathf.Max(ax, x);
                    if (ox > 0f) cov[y * w + x] += ox * oy;
                }
            }
        }

        /// <summary>
        /// The outline: a soft-edged round dilation of the coverage by r pixels, from a two-pass chamfer distance
        /// transform (3-4 weights, ~linear time; a brute-force disc was ~30 ms per car).
        /// </summary>
        static float[] Dilate(float[] cov, int w, int h, float r)
        {
            const int Inf = 1 << 28;
            var d = new int[cov.Length];
            for (int i = 0; i < d.Length; i++) d[i] = cov[i] >= 0.5f ? 0 : Inf;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x, v = d[i];
                    if (x > 0) v = Mathf.Min(v, d[i - 1] + 3);
                    if (y > 0)
                    {
                        v = Mathf.Min(v, d[i - w] + 3);
                        if (x > 0) v = Mathf.Min(v, d[i - w - 1] + 4);
                        if (x < w - 1) v = Mathf.Min(v, d[i - w + 1] + 4);
                    }
                    d[i] = v;
                }
            for (int y = h - 1; y >= 0; y--)
                for (int x = w - 1; x >= 0; x--)
                {
                    int i = y * w + x, v = d[i];
                    if (x < w - 1) v = Mathf.Min(v, d[i + 1] + 3);
                    if (y < h - 1)
                    {
                        v = Mathf.Min(v, d[i + w] + 3);
                        if (x < w - 1) v = Mathf.Min(v, d[i + w + 1] + 4);
                        if (x > 0) v = Mathf.Min(v, d[i + w - 1] + 4);
                    }
                    d[i] = v;
                }
            var o = new float[cov.Length];
            for (int i = 0; i < o.Length; i++)
                o[i] = Mathf.Max(cov[i], Mathf.Clamp01(r + 0.5f - d[i] / 3f));
            return o;
        }
    }
}
