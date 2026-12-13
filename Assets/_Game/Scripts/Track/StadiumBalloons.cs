using UnityEngine;

namespace RubberbandRacing.Track
{
    /// <summary>Groups of race-day balloons on the park's outer slopes. One mesh, no physics.</summary>
    public static class StadiumBalloons
    {
        // Radius and height from the throat, in units of the inflated radius.
        static readonly Vector2[] Profile =
        {
            new(0.16f, 0f), new(0.18f, 0.11f), new(0.36f, 0.34f), new(0.60f, 0.65f),
            new(0.84f, 1.00f), new(0.94f, 1.21f), new(0.99f, 1.43f), new(1f, 1.63f),
            new(0.96f, 1.89f), new(0.85f, 2.12f), new(0.68f, 2.30f), new(0.46f, 2.43f),
            new(0.22f, 2.51f), new(0f, 2.53f)
        };

        static readonly Color Cream = new(1f, 0.96f, 0.82f, 0.2f);
        static readonly Color Ink = new(0.12f, 0.14f, 0.22f, 0.2f);
        static readonly Color Coral = new(0.99f, 0.21f, 0.12f, 0.2f);
        static readonly Color Ocean = new(0.035f, 0.58f, 0.88f, 0.2f);

        public static StadiumBuilder.Buf Build(GroundSurface ground, Color accent, int seed)
        {
            var mesh = new StadiumBuilder.Buf();
            var rng = new System.Random(seed);
            var rect = ground.TrackRect;
            accent.a = 0.2f;
            float Rand() => (float)rng.NextDouble();
            float start = Rand() * Mathf.PI;
            for (int group = 0; group < 6; group++)
            {
                float heading = start + (group + Rand() * 0.38f) * Mathf.PI / 3f;
                int count = group % 3 + 1;
                for (int j = 0; j < count; j++)
                {
                    float a = heading + j * 0.115f;
                    float offset = 330f + j * 95f + 140f * Rand();
                    float x = rect.center.x + Mathf.Cos(a) * (rect.width * 0.5f + offset);
                    float z = rect.center.y + Mathf.Sin(a) * (rect.height * 0.5f + offset);
                    float y = Mathf.Max(ground.HeightAt(x, z) + 85f, 95f + Rand() * 105f);
                    float radius = (18f + 5f * Rand()) * (1f - j * 0.15f);
                    Color color = ((group + j) % 3) switch { 0 => accent, 1 => Coral, _ => Ocean };
                    Balloon(mesh, new Vector3(x, y, z), radius, color, Rand(), (group + j) % 2 == 0);
                }
            }
            return mesh;
        }

        static void Balloon(StadiumBuilder.Buf b, Vector3 origin, float radius, Color color, float phase, bool checks)
        {
            // Negative phase selects rigid drift in Dressing, shared by canopy, ropes and basket.
            var motion = new Vector4(-1f - phase, 0f, 0f, 0f);
            const int panels = 24;
            Vector3 Ray(int i)
            {
                float angle = (i / (float)panels + phase) * Mathf.PI * 2f;
                return new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
            }

            for (int i = 0; i < panels; i++)
            {
                Vector3 left = Ray(i), right = Ray(i + 1);
                int Vertex(int row, Vector3 radial, Color c)
                {
                    Vector2 p = Profile[row];
                    Vector2 tangent = Profile[Mathf.Min(row + 1, Profile.Length - 1)] - Profile[Mathf.Max(0, row - 1)];
                    // Turn normals slightly towards each seam to suggest stitched, inflated panels.
                    Vector3 n = radial * tangent.y - Vector3.up * tangent.x;
                    n += (radial - (left + right) * 0.5f) * tangent.y * 1.2f;
                    return b.Add(origin + (p.x * radial + p.y * Vector3.up) * radius, n.normalized, c, StadiumAtlas.WhiteUv, motion);
                }
                for (int k = 0; k < Profile.Length - 1; k++)
                {
                    Color c = i % 4 < 2 ? color : Cream;
                    if (k == 0 || k == 12) c = Ink;
                    else if (checks && k >= 4 && k <= 6) c = (i + k) % 2 == 0 ? Cream : Ink;
                    else if (checks && (k == 3 || k == 7)) c = color;
                    int a = Vertex(k, left, c), d = Vertex(k + 1, left, c), e = Vertex(k, right, c);
                    b.Tri(a, d, e, left);
                    if (k < Profile.Length - 2) b.Tri(e, d, Vertex(k + 1, right, c), right);
                }
            }
            Vector3 basket = origin - Vector3.up * (radius * 0.32f);
            b.Block(basket, Vector3.right * (radius * 0.093f), Vector3.up * (radius * 0.078f),
                Vector3.forward * (radius * 0.093f), Ink, motion);
            for (int i = 0; i < 4; i++)
            {
                Vector3 dir = Ray(i * 6);
                Vector3 cord = Vector3.up * (radius * 0.17f) + dir * (radius * 0.037f);
                b.Block(basket + dir * (radius * 0.085f) + cord, Vector3.right * (radius * 0.007f),
                    cord, Vector3.forward * (radius * 0.007f), Ink, motion);
            }
        }
    }
}
