using System.Collections.Generic;
using UnityEngine;

namespace RubberbandRacing.Track
{
    /// <summary>
    /// Rough racing speed along a closed centreline, like the autopilot's plan: the corner speed from grip plus
    /// downforce, limited by braking into each corner and by acceleration out of it. Used to size crests (a crest
    /// taken fast must be gentle). Pure.
    /// </summary>
    public static class SpeedProfile
    {
        /// <param name="pts">Closed XZ centreline, roughly evenly spaced.</param>
        /// <param name="reversed">Race runs against the points' order.</param>
        public static float[] Estimate(IReadOnlyList<Vector2> pts, bool reversed, TrackGenSettings s)
        {
            int n = pts.Count;
            var v = new float[n];
            float spacing = Polyline.Length(pts) / n;
            int stride = Mathf.Max(1, Mathf.RoundToInt(12f / spacing));
            float mu = s.speedGrip, g = 9.81f;
            for (int i = 0; i < n; i++)
            {
                float r = Polyline.Circumradius(pts[(i - stride + n) % n], pts[i], pts[(i + stride) % n]);
                float k = float.IsInfinity(r) ? 0f : 1f / r;
                float denom = k - mu * s.speedDownforcePerMass;
                v[i] = denom <= 1e-6f ? s.speedMax : Mathf.Min(s.speedMax, Mathf.Sqrt(mu * g / denom));
            }

            int dir = reversed ? -1 : 1;
            // Two laps of each pass so the limits carry across the seam.
            for (int lap = 0; lap < 2; lap++)
            {
                // Braking: going backwards from each corner.
                for (int k = 0; k < n; k++)
                {
                    int i = Mod((n - 1 - k) * dir, n), next = Mod(i + dir, n);
                    v[i] = Mathf.Min(v[i], Mathf.Sqrt(v[next] * v[next] + 2f * s.speedBrake * spacing));
                }
                // Acceleration out of corners.
                for (int k = 0; k < n; k++)
                {
                    int i = Mod(k * dir, n), next = Mod(i + dir, n);
                    float a = Mathf.Max(0.3f, Mathf.Min(s.speedMaxAccel, s.speedPowerPerMass / Mathf.Max(v[i], 1f)) - s.speedDragPerMass * v[i] * v[i]);
                    v[next] = Mathf.Min(v[next], Mathf.Sqrt(v[i] * v[i] + 2f * a * spacing));
                }
            }
            return v;
        }

        static int Mod(int a, int n) => ((a % n) + n) % n;

        /// <summary>Races run clockwise seen from above: true when that is against the points' order.</summary>
        public static bool ClockwiseIsReversed(IReadOnlyList<Vector2> pts)
        {
            double area = 0;
            for (int i = 0, n = pts.Count; i < n; i++)
            {
                Vector2 a = pts[i], b = pts[(i + 1) % n];
                area += (double)a.x * b.y - (double)b.x * a.y;
            }
            return area > 0;
        }
    }
}
