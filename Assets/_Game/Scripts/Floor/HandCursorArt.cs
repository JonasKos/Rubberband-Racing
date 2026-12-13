using System.Collections.Generic;
using UnityEngine;

namespace RubberbandRacing.Floor
{
    /// <summary>Artwork for the floor cursor. Poses share the same point of contact on the band.</summary>
    public static class HandCursorArt
    {
        public const int Size = 160;
        // The drawing uses pixels from the top left. Texture coordinates run up from the bottom left.
        public static readonly Vector2 Anchor = new Vector2(68f / Size, 1f - 132f / Size);

        public static Texture2D Make(float open)
        {
            var t = new Texture2D(Size, Size, TextureFormat.RGBA32, true)
            {
                name = "HandCursor" + Mathf.RoundToInt(open * 100f),
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear,
            };
            t.SetPixels32(Pixels(open));
            t.Apply(true, true);
            return t;
        }

        const int Ink = 0x271c33, Fold = 0x843e40, Shadow = 0xd46b4d, Blush = 0xf38a60;
        const int Skin = 0xffb47f, Light = 0xffd09b, Shine = 0xffebc3, Nail = 0xffd3b9;

        public static Color32[] Pixels(float open, int size = Size)
        {
            var pen = new Drawing(size);
            float t = Mathf.Clamp01(open);
            // The middle, ring and little fingers curl up under the palm.
            Finger(pen, 77, 89 - 4*t, 18);
            Finger(pen, 59, 96 - 5*t, 19);
            Finger(pen, 39, 100 - 4*t, 21);
            PalmAndIndex(pen, t);
            Thumb(pen, t);
            Cuff(pen);
            return pen.Finish();
        }

        static void Finger(Drawing p, float x, float y, float w)
        {
            p.Start(x, y-36).Line(x+w, y-39).Line(x+w, y-13)
                .Cubic(x+w, y+1, x+6, y+5, x+2, y-5)
                .Cubic(x-2, y-11, x, y-20, x, y-36).Paint(Shadow, Ink, 3.4f);
            p.Start(x+2, y-15).Cubic(x+6, y-18, x+w-7, y-16, x+w-4, y-11)
                .Cubic(x+w-3, y+1, x+2, y, x+2, y-15).Paint(Skin);
            p.Start(x+4, y-15).Cubic(x+8, y-17, x+w-6, y-15, x+w-5, y-13).Stroke(Fold, 1.8f);
            p.Start(x+5, y-9).Cubic(x+6, y-6, x+7, y-6, x+9, y-6).Stroke(Light, 3);
        }

        static void PalmAndIndex(Drawing p, float t)
        {
            // The knuckle rotates a little, the middle joint bends and the pad rolls in to the grip.
            float k = 18-5*t, x = 71-33*t;
            p.Start(86, 22).Cubic(75, 34, 63, 31, 49, 44)
                .Cubic(40-9*t, 52, k+1, 69, k, 79)
                .Cubic(k-2, 90, k+1, 95+10*t, k+5-6*t, 111+8*t)
                .Cubic(k+9-6*t, 122+10*t, x-23, 141, x-12, 139)
                .Cubic(x-2, 138, x+3, 130, x-2, 121)
                .Cubic(x-6+5*t, 115, k+23, 112, k+23, 93)
                .Line(k+23, 86).Cubic(k+23, 80, 54, 71-5*t, 64, 63-3*t)
                .Cubic(75, 70, 92, 66, 108, 75).Line(125, 49).Paint(Blush, Ink, 4.4f);
            p.Start(83, 28).Cubic(65, 38, 60, 37, 50, 47)
                .Cubic(37-9*t, 60, k+1, 74, k+2, 85).Line(k+7-6*t, 110+10*t)
                .Cubic(k+12-6*t, 122+10*t, x-20, 133, x-12, 132)
                .Cubic(x+1, 129, k+18, 115, k+17, 87)
                .Cubic(k+17, 77, 54, 65-5*t, 65, 56-4*t)
                .Cubic(75, 62, 92, 59, 106, 68).Line(120, 41).Paint(Skin);
            p.Start(85, 32).Cubic(69, 38, 61, 38, 52, 48)
                .Cubic(40-9*t, 61, k+4, 74, k+3, 85).Line(k+7-5*t, 108+8*t)
                .Cubic(k+15-6*t, 105, k+7, 87, k+16, 75)
                .Cubic(54, 55, 69, 51, 86, 46).Paint(Light);
            p.Start(51, 52).Cubic(44-6*t, 60, k+11, 66, k+7, 78).Stroke(Shine, 4);
            p.Start(k+7, 88).Line(k+9-3*t, 97).Stroke(Shine, 3.3f);
            p.Start(k+13, 81).Cubic(k+16, 83, k+19, 84, k+22, 84).Stroke(Fold, 2);
            p.Start(k+15, 110+2*t).Cubic(k+17, 107, k+20, 105, k+23, 105).Stroke(Fold, 2);
            // Only the side of the index nail shows as the finger curls.
            float nail = x-29+9*t;
            p.Start(nail, 116).Cubic(nail+5, 112, x-13, 121, x-12, 127)
                .Cubic(x-11, 132, x-15, 134, x-19, 131)
                .Cubic(nail-2, 126, nail-3, 119, nail, 116).Paint(Nail, Fold, 1.6f);
            p.Start(nail+3, 119).Line(x-16, 126).Stroke(Shine, 2.3f);
        }

        static void Thumb(Drawing p, float t)
        {
            float b = 123+6*t, x = 68+24*t;
            p.Start(121, 43).Cubic(130, 59, 131+3*t, 73, b+4, 88)
                .Cubic(b+1, 101, b+3, 106, b-5, 116)
                .Cubic(b-15+6*t, 129, x+18, 143, x+7, 139)
                .Cubic(x-2, 136, x-6, 127, x+1, 118)
                .Cubic(x+8, 110, b-27, 104, b-26, 96)
                .Cubic(b-26, 82, 79, 79, 84, 56).Paint(Blush, Ink, 4.4f);
            p.Start(118, 49).Cubic(124, 60, b+2, 71, b-4, 85)
                .Cubic(b-6, 96, b-5, 102, b-14, 110)
                .Line(x+10, 132).Cubic(x+4, 134, x-3, 126, x+4, 119)
                .Cubic(x+9, 113, b-23, 106, b-23, 97)
                .Cubic(b-22, 85, 83, 78, 86, 58).Paint(Skin);
            p.Start(93, 49).Cubic(77, 60, 85, 71, b-17, 90)
                .Cubic(b-10, 81, 114, 63, 105, 52).Paint(Light);
            p.Start(90, 57).Cubic(87, 62, 87, 67, 90, 72).Stroke(Shine, 4);
            p.Start(b-24, 98).Cubic(b-21, 97, b-17, 97, b-14, 100).Stroke(Fold, 2.2f);
            // Thumbnail follows the twist of the last joint.
            float end = x+23-6*t;
            p.Start(x+6, 122).Cubic(x+6, 118, end-5, 112, end, 112)
                .Cubic(end+6, 112, end+9, 119, end+6, 123)
                .Cubic(end+4, 126, x+16, 132, x+13, 132)
                .Cubic(x+9, 132, x+5, 127, x+6, 122).Paint(Nail, Fold, 1.8f);
            p.Start(x+10, 123).Line(end, 116).Stroke(0xfff2d8, 3.2f);
        }

        static void Cuff(Drawing p)
        {
            p.Start(74, 27).Line(83, 11).Cubic(86, 6, 90, 6, 97, 8)
                .Line(139, 27).Cubic(144, 29, 145, 33, 142, 39)
                .Line(132, 56).Cubic(129, 61, 124, 60, 120, 57)
                .Cubic(105, 47, 95, 42, 78, 37).Cubic(73, 36, 71, 32, 74, 27)
                .Paint(0x253968, Ink, 4.6f);
            p.Start(76, 27).Line(86, 12).Cubic(88, 9, 92, 9, 97, 11)
                .Line(127, 24).Line(111, 49).Cubic(100, 42, 90, 38, 78, 35)
                .Cubic(75, 34, 74, 31, 76, 27).Paint(0x356adb);
            p.Start(82, 31).Line(93, 13).Line(106, 18).Line(94, 36).Paint(0x549fff);
            p.Start(79, 24).Cubic(99, 30, 119, 40, 133, 49).Stroke(0xffb03c, 6);
            p.Start(80, 23).Cubic(89, 26, 97, 29, 103, 32).Stroke(Shine, 4);
        }

        // Rasterize the five poses once on load. Work at double resolution for smooth edges.
        sealed class Drawing
        {
            readonly List<Vector2> path = new List<Vector2>(80);
            readonly List<float> crossings = new List<float>(8);
            readonly int width;
            readonly float scale;
            readonly Color32[] pixels;

            public Drawing(int size)
            {
                width = 2 * size;
                scale = width / (float)Size;
                pixels = new Color32[width * width];
            }

            public Drawing Start(float x, float y)
            {
                path.Clear();
                return Line(x, y);
            }

            public Drawing Line(float x, float y)
            {
                path.Add(new Vector2(x * scale, y * scale));
                return this;
            }

            public Drawing Cubic(float ax, float ay, float bx, float by, float x, float y)
            {
                Vector2 start = path[path.Count - 1] / scale;
                for (int i = 1; i <= 10; i++)
                {
                    float t = i * 0.1f, u = 1 - t;
                    float a = u*u*u, b = 3*u*u*t, c = 3*u*t*t, d = t*t*t;
                    Line(a*start.x + b*ax + c*bx + d*x, a*start.y + b*ay + c*by + d*y);
                }
                return this;
            }

            static Color32 Colour(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);

            // Fill between pairs of intersections. A stroke only follows the explicit segments,
            // so the base of a finger can blend into the palm without a seam.
            public void Paint(int fill, int line = 0, float thickness = 0)
            {
                Color32 colour = Colour(fill);
                float low = width, high = 0;
                foreach (var v in path) { low = Mathf.Min(low, v.y); high = Mathf.Max(high, v.y); }
                for (int y = Mathf.CeilToInt(low); y < high; y++)
                {
                    crossings.Clear();
                    var a = path[path.Count - 1];
                    foreach (var b in path)
                    {
                        if ((a.y > y) != (b.y > y)) crossings.Add(a.x + (b.x-a.x) * (y-a.y) / (b.y-a.y));
                        a = b;
                    }
                    crossings.Sort();
                    for (int i = 0; i < crossings.Count; i += 2)
                    {
                        int end = Mathf.CeilToInt(crossings[i+1]);
                        for (int x = Mathf.CeilToInt(crossings[i]); x < end; x++)
                            pixels[y*width+x] = colour;
                    }
                }
                if (thickness > 0) Stroke(line, thickness);
            }

            public void Stroke(int line, float thickness)
            {
                Color32 colour = Colour(line);
                float radius = scale * thickness * 0.5f;
                for (int i = 1; i < path.Count; i++)
                {
                    Vector2 a = path[i-1], d = path[i] - a;
                    int steps = Mathf.Max(1, Mathf.CeilToInt(d.magnitude));
                    for (int j = 0; j <= steps; j++)
                    {
                        Vector2 c = a + d * (j / (float)steps);
                        for (int y = Mathf.CeilToInt(c.y-radius); y <= c.y+radius; y++)
                        {
                            float dx = Mathf.Sqrt(Mathf.Max(0, radius*radius - (y-c.y)*(y-c.y)));
                            for (int x = Mathf.CeilToInt(c.x-dx); x <= c.x+dx; x++)
                                pixels[y*width+x] = colour;
                        }
                    }
                }
            }

            // Soft contact shadow below and to the right. Sample the original silhouette
            // so the shadow never feeds back into itself or muddies the colours inside.
            byte ShadowAt(int x, int y)
            {
                int step = Mathf.Max(1, Mathf.RoundToInt(1.6f * scale));
                int alpha = 0;
                for (int j = 1; j <= 5; j++)
                for (int i = -1; i <= 3; i++)
                {
                    int sx = x - i * step, sy = y - j * step;
                    if ((uint)sx < width && (uint)sy < width)
                        alpha += pixels[sy*width+sx].a;
                }
                return (byte)(alpha / 90);
            }

            public Color32[] Finish()
            {
                int n = width / 2;
                var result = new Color32[n*n];
                for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    int i = (2*y)*width + 2*x;
                    Color32 a = pixels[i], b = pixels[i+1], c = pixels[i+width], d = pixels[i+width+1];
                    int cover = (a.a + b.a + c.a + d.a) / 255;
                    int index = (n-1-y)*n + x;
                    if (cover == 0)
                    {
                        result[index] = new Color32(28, 15, 38, ShadowAt(2*x, 2*y));
                        continue;
                    }
                    result[index] = new Color32((byte)((a.r+b.r+c.r+d.r) / cover),
                        (byte)((a.g+b.g+c.g+d.g) / cover), (byte)((a.b+b.b+c.b+d.b) / cover),
                        (byte)((255*cover + 2) / 4));
                }
                return result;
            }
        }
    }
}
