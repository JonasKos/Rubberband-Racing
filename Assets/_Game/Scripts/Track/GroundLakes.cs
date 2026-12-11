using System.Collections.Generic;
using UnityEngine;

namespace RubberbandRacing.Track
{
    /// <summary>
    /// Lakes in the park (M6m: the references set the course among water). A few irregular basins on low, level ground
    /// near the road, each with a flat water level: the ground dips below it inside the shore and rises back to the
    /// ground around over a bank outside it. Placed deterministically from the park's seed, inside the fine ground grid
    /// and past the stadium (stands and towers reach ~70 m out), so the road and its surroundings never change. Pure.
    /// </summary>
    public class GroundLakes
    {
        /// <summary>The ground rises back to the park between the shore (s = 1) and this far out (s = Bank).</summary>
        public const float Bank = 1.25f;
        /// <summary>The bank stays at least this far from the road's centreline (past the stands, towers and gravel).</summary>
        public const float MinRoadGap = 85f;
        /// <summary>Lake radius range (m) and the most lakes per park.</summary>
        public const float MinRadius = 55f, MaxRadius = 150f;
        public const int MaxLakes = 3;

        public class Lake
        {
            public Vector2 centre;
            public float radius, level, depth;
            /// <summary>Shore wobble: three harmonics of the radius by angle.</summary>
            public float a2, a3, a5, p2, p3, p5;

            /// <summary>Furthest the bank reaches from the centre.</summary>
            public float Reach => radius * (1f + Mathf.Abs(a2) + Mathf.Abs(a3) + Mathf.Abs(a5)) * Bank;

            /// <summary>Shore radius in the direction of angle <paramref name="theta"/>.</summary>
            public float ShoreRadius(float theta) =>
                radius * (1f + a2 * Mathf.Sin(2f * theta + p2) + a3 * Mathf.Sin(3f * theta + p3) + a5 * Mathf.Sin(5f * theta + p5));

            /// <summary>Normalised distance: 0 at the centre, 1 on the shore.</summary>
            public float S(float x, float z)
            {
                float dx = x - centre.x, dz = z - centre.y;
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                return d < 1e-3f ? 0f : d / ShoreRadius(Mathf.Atan2(dz, dx));
            }

            public Vector2 Point(float theta, float s)
            {
                float r = ShoreRadius(theta) * s;
                return centre + new Vector2(Mathf.Cos(theta) * r, Mathf.Sin(theta) * r);
            }
        }

        public readonly List<Lake> lakes = new List<Lake>();

        /// <summary>The ground at (x, z) with the lakes cut in, given the park height there.</summary>
        public float Apply(float x, float z, float g)
        {
            for (int k = 0; k < lakes.Count; k++)
            {
                var l = lakes[k];
                float reach = l.Reach;
                if (Mathf.Abs(x - l.centre.x) > reach || Mathf.Abs(z - l.centre.y) > reach) continue;
                float s = l.S(x, z);
                if (s >= Bank) continue;
                if (s < 1f) return l.level - l.depth * Mathf.SmoothStep(0f, 1f, (1f - s) / 0.3f);
                // Up the bank: a gentle rise off the water line (so the water's edge tucks under it), then the park.
                float rise = Mathf.SmoothStep(0f, 1f, (s - 1f) / (Bank - 1f));
                return l.level + (s - 1f) * 0.6f + Mathf.Max(g - l.level, 0f) * rise;
            }
            return g;
        }

        /// <summary>How far (m) (x, z) lies outside the nearest shore (negative in the water; large far from any lake).</summary>
        public float ShoreGap(float x, float z)
        {
            float best = float.MaxValue;
            foreach (var l in lakes)
            {
                float dx = x - l.centre.x, dz = z - l.centre.y;
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                if (d - l.Reach * 2f > best) continue;
                best = Mathf.Min(best, d - l.ShoreRadius(Mathf.Atan2(dz, dx)));
            }
            return best;
        }

        /// <param name="field">The park height without lakes.</param>
        /// <param name="roadDistance">Exact distance to the road's centreline.</param>
        /// <param name="area">Where the whole lake (bank included) must lie (the fine ground grid).</param>
        /// <param name="floor">Lake beds stay above this.</param>
        public static GroundLakes Plan(uint seed, System.Func<float, float, float> field, System.Func<float, float, float> roadDistance,
            Rect area, float floor)
        {
            var result = new GroundLakes();
            uint s = seed ^ 0x51ED270Bu;
            int want = 1 + (int)(Rand(ref s) * MaxLakes);
            for (int attempt = 0; attempt < 140 && result.lakes.Count < want; attempt++)
            {
                var l = new Lake
                {
                    // The roadside lake is a small one, so it can come close.
                    radius = Mathf.Lerp(MinRadius, result.lakes.Count == 0 && attempt < 60 ? 85f : MaxRadius, Rand(ref s)),
                    a2 = Mathf.Lerp(0.08f, 0.22f, Rand(ref s)), a3 = Mathf.Lerp(0.04f, 0.12f, Rand(ref s)), a5 = Mathf.Lerp(0.02f, 0.06f, Rand(ref s)),
                    p2 = Rand(ref s) * 6.2832f, p3 = Rand(ref s) * 6.2832f, p5 = Rand(ref s) * 6.2832f,
                };
                float reach = l.Reach;
                l.centre = new Vector2(Mathf.Lerp(area.xMin + reach, area.xMax - reach, Rand(ref s)),
                    Mathf.Lerp(area.yMin + reach, area.yMax - reach, Rand(ref s)));
                if (area.width < 2f * reach || area.height < 2f * reach) continue;
                float dc = roadDistance(l.centre.x, l.centre.y);
                if (dc < MinRoadGap + reach) continue;
                // The first lake lies beside the circuit if it can (seen from the road, as in the references).
                if (result.lakes.Count == 0 && attempt < 60 && dc > MinRoadGap + reach + 40f) continue;
                bool clear = true;
                foreach (var o in result.lakes)
                    if (Vector2.Distance(o.centre, l.centre) < o.Reach + reach + 40f) { clear = false; break; }
                if (!clear) continue;

                // Level water needs fairly level ground: the bank's rise over its width stays gentle.
                float lo = float.MaxValue, hi = float.MinValue;
                for (int ring = 0; ring <= 5 && clear; ring++)
                {
                    float rs = ring * Bank / 5f;
                    int n = ring == 0 ? 1 : 24;
                    for (int a = 0; a < n; a++)
                    {
                        var p = l.Point(a * 6.2832f / n, rs);
                        if (ring == 5 && roadDistance(p.x, p.y) < MinRoadGap) { clear = false; break; }
                        float h = field(p.x, p.y);
                        lo = Mathf.Min(lo, h);
                        hi = Mathf.Max(hi, h);
                    }
                }
                if (!clear || hi - lo > l.radius * 0.08f) continue;
                l.level = lo - 0.15f;
                l.depth = Mathf.Clamp(Mathf.Min(l.radius * 0.035f, l.level - floor - 1f), 0.5f, 5f);
                result.lakes.Add(l);
            }
            return result;
        }

        static float Rand(ref uint s)
        {
            s ^= s << 13; s ^= s >> 17; s ^= s << 5;
            return (s & 0xFFFFFF) / (float)0x1000000;
        }
    }
}
