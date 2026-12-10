using UnityEngine;

namespace RubberbandRacing.Floor
{
    /// <summary>
    /// The floor's hand cursor art (plan M6k): a chunky cartoon hand seen from the side, coming down from above (cuff
    /// at the top right) to pinch between thumb and index finger; white with a dark outline and a soft drop shadow,
    /// drawn from signed distance fields so it stays crisp. <c>open</c> 1 = thumb and index apart (a "C", ready to
    /// grab), 0 = fingertips together on the band. Pure C#; <see cref="Anchor"/> is where the fingertips meet, the
    /// same at every openness, so opening and closing doesn't jump.
    /// </summary>
    public static class HandCursorArt
    {
        public const int Size = 128;
        /// <summary>Where the band is held, in texture uv (0..1, y up): between the fingertips.</summary>
        public static readonly Vector2 Anchor = new Vector2(0.47f, 0.2f);

        const float OutlineWidth = 0.026f, CreaseWidth = 0.015f;
        static readonly Vector2 ShadowOffset = new Vector2(0.03f, -0.035f);
        static readonly Color Fill = new Color(1f, 1f, 1f), FillShade = new Color(0.85f, 0.87f, 0.93f);
        static readonly Color Ink = new Color(0.14f, 0.12f, 0.18f);

        /// <summary>RGBA pixels, row 0 at the bottom (Texture2D order), straight alpha.</summary>
        public static Color32[] Pixels(float open, int size = Size)
        {
            open = Mathf.Clamp01(open);
            var px = new Color32[size * size];
            float aa = 1.4f / size;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var p = new Vector2((x + 0.5f) / size, (y + 0.5f) / size);
                float body = Shape(open, p, out float crease);
                float shadowBody = Shape(open, p - ShadowOffset, out _);

                // Back to front: shadow, ink silhouette (body grown by the outline), white fill, creases.
                float shadowA = 0.28f * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.01f, OutlineWidth + 0.035f, shadowBody)));
                Color c = new Color(0.05f, 0.03f, 0.08f, shadowA);
                c = Over(c, Ink, Cover(body - OutlineWidth, aa));
                // Gentle shading towards the bottom right, like light from the top left.
                float shade = Mathf.Clamp01(0.7f - p.y * 1.0f + (p.x - 0.5f) * 0.7f);
                c = Over(c, Color.Lerp(Fill, FillShade, shade), Cover(body, aa));
                c = Over(c, Ink, Cover(Mathf.Abs(crease) - CreaseWidth * 0.5f, aa) * Cover(body + OutlineWidth * 0.3f, aa));
                px[y * size + x] = c;
            }
            return px;
        }

        static Vector2 L(float ax, float ay, float bx, float by, float t) => new Vector2(Mathf.Lerp(ax, bx, t), Mathf.Lerp(ay, by, t));

        // The hand's signed distance (negative inside); `crease` is a distance whose zero line is drawn as an inner line.
        static float Shape(float open, Vector2 p, out float crease)
        {
            // Cuff (top right, running off towards the arm) and the back of the hand below it.
            float cuff = Capsule(p, new Vector2(0.69f, 0.8f), new Vector2(0.86f, 1.05f), 0.115f);
            float palm = RoundBox(p, new Vector2(0.6f, 0.58f), new Vector2(0.135f, 0.12f), 0.09f);
            // The three other fingers, curled under the palm (seen as knuckle bumps behind the index finger).
            float curled = Mathf.Min(Circle(p, new Vector2(0.545f, 0.485f), 0.055f), Circle(p, new Vector2(0.615f, 0.46f), 0.05f));
            // Index finger: from the front of the palm, bending down to the pinch (out to the left when open).
            Vector2 i0 = new Vector2(0.5f, 0.6f);
            Vector2 i1 = L(0.375f, 0.43f, 0.33f, 0.47f, open);
            Vector2 i2 = L(0.45f, 0.25f, 0.3f, 0.27f, open);
            float index = Mathf.Min(Capsule(p, i0, i1, 0.056f), Capsule(p, i1, i2, 0.047f));
            // Thumb: from the heel of the hand, down to meet the index tip (out to the right when open).
            Vector2 t0 = new Vector2(0.68f, 0.5f);
            Vector2 t1 = L(0.68f, 0.35f, 0.71f, 0.33f, open);
            Vector2 t2 = L(0.5f, 0.24f, 0.65f, 0.19f, open);
            float thumb = Mathf.Min(Capsule(p, t0, t1, 0.058f), Capsule(p, t1, t2, 0.048f));

            float hand = Mathf.Min(Mathf.Min(palm, curled), Mathf.Min(index, thumb));
            float d = Mathf.Min(hand, cuff);
            // Inner lines: the cuff's edge over the hand, the index finger and thumb over the palm and curled fingers,
            // the curled fingers' bumps, and a little nail on the index tip.
            crease = 1f;
            if (hand < 0f) crease = Mathf.Abs(cuff);
            if (cuff > 0f)
            {
                float under = Mathf.Min(palm, curled);
                if (under < 0f) crease = Mathf.Min(crease, Mathf.Min(Mathf.Abs(index), Mathf.Abs(thumb)));
                if (palm < 0f && index > 0f && thumb > 0f) crease = Mathf.Min(crease, Mathf.Abs(curled));
                Vector2 tipDir = (i2 - i1).normalized, side = new Vector2(-tipDir.y, tipDir.x);
                Vector2 nailC = i2 - tipDir * 0.03f + side * 0.022f;
                if (index < 0f) crease = Mathf.Min(crease, Mathf.Abs(Capsule(p, nailC - tipDir * 0.012f, nailC + tipDir * 0.01f, 0.018f)));
            }
            // Cuff ribs.
            if (cuff < 0f)
            {
                Vector2 along = new Vector2(0.17f, 0.25f).normalized;
                float u = Vector2.Dot(p - new Vector2(0.69f, 0.8f), along);
                // Two ribs near the wrist.
                crease = Mathf.Min(crease, Mathf.Min(Mathf.Abs(u - 0.05f), Mathf.Abs(u - 0.085f)));
            }
            return d;
        }

        static float Circle(Vector2 p, Vector2 c, float r) => (p - c).magnitude - r;

        static float Capsule(Vector2 p, Vector2 a, Vector2 b, float r)
        {
            Vector2 pa = p - a, ba = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(pa, ba) / Vector2.Dot(ba, ba));
            return (pa - ba * t).magnitude - r;
        }

        static float RoundBox(Vector2 p, Vector2 c, Vector2 half, float r)
        {
            Vector2 q = new Vector2(Mathf.Abs(p.x - c.x), Mathf.Abs(p.y - c.y)) - half + new Vector2(r, r);
            return Vector2.Max(q, Vector2.zero).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - r;
        }

        static float Cover(float d, float aa) => Mathf.Clamp01(0.5f - d / aa);

        // Straight-alpha "over".
        static Color Over(Color under, Color top, float a)
        {
            float outA = a + under.a * (1f - a);
            if (outA <= 1e-5f) return new Color(0f, 0f, 0f, 0f);
            Color c = (top * a + under * under.a * (1f - a)) / outA;
            c.a = outA;
            return c;
        }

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
    }
}
