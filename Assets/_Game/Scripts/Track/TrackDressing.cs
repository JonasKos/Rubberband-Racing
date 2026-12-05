using System.Collections.Generic;
using UnityEngine;

namespace RubberbandRacing.Track
{
    /// <summary>
    /// Where the track furniture painted on and around the road goes (plan M6f), decided from the samples alone, so
    /// every client places the same things: kerbs on the inside of each corner and on the outside of its exit, gravel
    /// run-off on the outside of corners taken fast, painted arrows before the hard braking zones, the racing line and
    /// the track's accent colour. Races always run clockwise, so the race direction is known from the shape. Pure.
    /// </summary>
    public class TrackDressing
    {
        public const float KerbRadius = 150f, KerbWidth = 1.2f;
        /// <summary>Gravel starts this far outside the road edge (kerbs stand on top of it).</summary>
        public const float RunoffGap = 0f;

        public struct Corner
        {
            /// <summary>First and last sample of the corner, in race order (the run may wrap around the seam).</summary>
            public int first, last, apex;
            /// <summary>+1 = turns right in the samples' native order (inside is +right), -1 = left.</summary>
            public int sign;
            public float apexRadius, entrySpeed, apexSpeed;
        }

        public struct Arrow
        {
            /// <summary>Distance along the lap (native order) of the arrow's tail.</summary>
            public float distance;
            /// <summary>Which way the corner ahead turns, seen by the driver: +1 right, -1 left.</summary>
            public int turn;
        }

        public TrackSamples Samples { get; private set; }
        public float Width { get; private set; }
        /// <summary>The race runs against the samples' order.</summary>
        public bool Reversed { get; private set; }
        public float[] Speed { get; private set; }
        public List<Corner> Corners { get; } = new List<Corner>();
        /// <summary>Kerbs per sample and side (0 = left, 1 = right of the native direction). A segment i→i+1 has one when both ends do.</summary>
        public bool[][] Kerb { get; } = new bool[2][];
        /// <summary>Gravel run-off width (m) beyond <see cref="RunoffGap"/> per sample and side, 0 = none.</summary>
        public float[][] Runoff { get; } = new float[2][];
        public List<Arrow> Arrows { get; } = new List<Arrow>();
        /// <summary>Racing line as a lateral offset from the centreline (+ = right of the native direction).</summary>
        public float[] RacingLine { get; private set; }
        public int AccentIndex { get; private set; }

        static readonly TrackGenSettings Defaults = new TrackGenSettings();

        public static TrackDressing Plan(TrackSamples t, float width)
        {
            var d = new TrackDressing { Samples = t, Width = width, Reversed = StartGrid.ClockwiseIsReversed(t) };
            int n = t.Count;
            var flat = new List<Vector2>(n);
            foreach (var p in t.positions) flat.Add(new Vector2(p.x, p.z));
            d.Speed = SpeedProfile.Estimate(flat, d.Reversed, Defaults);
            d.FindCorners();
            d.PlaceKerbs();
            d.PlaceRunoffs(flat);
            d.PlaceArrows();
            d.RacingLine = ComputeRacingLine(t, width);
            d.AccentIndex = Accent(t);
            return d;
        }

        int Dir => Reversed ? -1 : 1;
        int Wrap(int i) { int n = Samples.Count; return ((i % n) + n) % n; }
        /// <summary>Signed sample steps from a to b in race order, in (-n/2, n/2].</summary>
        int RaceSteps(int a, int b)
        {
            int n = Samples.Count, s = Wrap((b - a) * Dir);
            return s > n / 2 ? s - n : s;
        }

        void FindCorners()
        {
            var t = Samples;
            int n = t.Count;
            float kMin = 1f / 600f;
            // Walk in race order from a straight sample, collecting runs of same-sign curvature above kMin.
            int start = 0;
            for (int i = 0; i < n; i++) if (Mathf.Abs(t.curvature[i]) < kMin) { start = i; break; }
            int k = 0;
            while (k < n)
            {
                int i = Wrap(start + k * Dir);
                float c = t.curvature[i];
                if (Mathf.Abs(c) < kMin) { k++; continue; }
                int sign = c > 0f ? 1 : -1, len = 0;
                float maxK = 0f;
                while (k + len < n)
                {
                    float cj = t.curvature[Wrap(start + (k + len) * Dir)];
                    if (Mathf.Abs(cj) < kMin || (cj > 0f ? 1 : -1) != sign) break;
                    maxK = Mathf.Max(maxK, Mathf.Abs(cj));
                    len++;
                }
                int first = Wrap(start + k * Dir), last = Wrap(start + (k + len - 1) * Dir);
                // Apex: halfway through the corner's turning (robust to curvature spikes at its ends).
                float total = 0f;
                for (int m = 0; m < len; m++) total += Mathf.Abs(t.curvature[Wrap(start + (k + m) * Dir)]);
                int mid = 0;
                for (float acc = 0f; mid < len - 1; mid++)
                {
                    acc += Mathf.Abs(t.curvature[Wrap(start + (k + mid) * Dir)]);
                    if (acc >= total * 0.5f) break;
                }
                int apex = Wrap(start + (k + mid) * Dir);
                // The radius it is driven at: the tightest 20 m around the middle, not a spike.
                int span = Mathf.Max(1, Mathf.RoundToInt(10f / t.spacing));
                float apexK = 0f;
                for (int m = -span; m <= span; m++) apexK += Mathf.Abs(t.curvature[Wrap(apex + m)]);
                maxK = Mathf.Max(apexK / (2 * span + 1), kMin);
                float entry = 0f;
                int look = Mathf.RoundToInt(200f / t.spacing);
                for (int m = 0; m < look; m++) entry = Mathf.Max(entry, Speed[Wrap(first - m * Dir)]);
                Corners.Add(new Corner
                {
                    first = first, last = last, apex = apex, sign = sign, apexRadius = 1f / maxK,
                    entrySpeed = entry, apexSpeed = Speed[apex],
                });
                k += len;
            }
        }

        void PlaceKerbs()
        {
            var t = Samples;
            int n = t.Count;
            Kerb[0] = new bool[n];
            Kerb[1] = new bool[n];
            int pad = Mathf.CeilToInt(10f / t.spacing), exitPad = Mathf.CeilToInt(30f / t.spacing);
            foreach (var c in Corners)
            {
                if (c.apexRadius > KerbRadius) continue;
                int inside = c.sign > 0 ? 1 : 0, outside = 1 - inside;
                // Inside: the part of the corner tighter than the kerb radius, padded.
                int len = RaceSteps(c.first, c.last);
                for (int m = 0; m <= len; m++)
                {
                    int i = Wrap(c.first + m * Dir);
                    if (Mathf.Abs(t.curvature[i]) <= 1f / KerbRadius) continue;
                    for (int p = -pad; p <= pad; p++) Kerb[inside][Wrap(i + p)] = true;
                }
                // Outside: from just before the apex through the exit, where the car runs wide.
                int toEnd = RaceSteps(c.apex, c.last) + exitPad;
                for (int m = -pad; m <= toEnd; m++) Kerb[outside][Wrap(c.apex + m * Dir)] = true;
            }
        }

        void PlaceRunoffs(List<Vector2> flat)
        {
            var t = Samples;
            int n = t.Count;
            Runoff[0] = new float[n];
            Runoff[1] = new float[n];
            float half = Width * 0.5f;
            foreach (var c in Corners)
            {
                // Corners taken fast enough that running wide is likely and costly.
                if (c.apexRadius > 500f || c.entrySpeed < 32f) continue;
                int outside = c.sign > 0 ? 0 : 1;
                float w = Mathf.Clamp(4f + 0.28f * c.entrySpeed, 10f, 26f);
                // From a little before the apex to well past the exit; ends taper over 40 m.
                int from = -Mathf.RoundToInt(Mathf.Max(30f, 0.4f * RaceSteps(c.first, c.apex) * t.spacing) / t.spacing);
                int to = RaceSteps(c.apex, c.last) + Mathf.RoundToInt(70f / t.spacing);
                float taper = 40f / t.spacing;
                for (int m = from; m <= to; m++)
                {
                    int i = Wrap(c.apex + m * Dir);
                    float ramp = Mathf.Clamp01(Mathf.Min(m - from, to - m) / taper);
                    float want = w * Mathf.SmoothStep(0f, 1f, ramp);
                    Runoff[outside][i] = Mathf.Max(Runoff[outside][i], want);
                }
            }

            // Keep gravel off other parts of the road: limit each sample's width by the nearest other section.
            float cell = 40f;
            var grid = new Dictionary<long, List<int>>();
            for (int i = 0; i < n; i++)
            {
                long key = Key(flat[i], cell);
                if (!grid.TryGetValue(key, out var list)) grid[key] = list = new List<int>();
                list.Add(i);
            }
            int near = Mathf.RoundToInt(80f / t.spacing);
            for (int side = 0; side < 2; side++)
            {
                float s = side == 0 ? -1f : 1f;
                for (int i = 0; i < n; i++)
                {
                    float w = Runoff[side][i];
                    if (w <= 0f) continue;
                    Vector2 r = new Vector2(t.rights[i].x, t.rights[i].z) * s;
                    // Walk out along the side; stop before another section's road edge (+3 m).
                    float allowed = w;
                    for (float x = 0f; x <= w; x += 2f)
                    {
                        Vector2 q = flat[i] + r * (half + RunoffGap + x);
                        if (NearOtherRoad(q, i, near, flat, grid, cell, half + 3f)) { allowed = Mathf.Max(0f, x - 2f); break; }
                    }
                    Runoff[side][i] = allowed;
                }
                // Smooth out the steps a clipped width leaves (only ever shrinking).
                var src = (float[])Runoff[side].Clone();
                int rad = Mathf.RoundToInt(16f / t.spacing);
                for (int i = 0; i < n; i++)
                {
                    if (src[i] <= 0f) continue;
                    float m = src[i];
                    for (int k = -rad; k <= rad; k++)
                    {
                        float v = src[Wrap(i + k)] + Mathf.Abs(k) * t.spacing * 0.5f;
                        m = Mathf.Min(m, v);
                    }
                    Runoff[side][i] = m < 3f ? 0f : m;
                }
            }
        }

        static long Key(Vector2 p, float cell) => ((long)Mathf.FloorToInt(p.x / cell) << 32) ^ (uint)Mathf.FloorToInt(p.y / cell);

        bool NearOtherRoad(Vector2 q, int self, int near, List<Vector2> flat, Dictionary<long, List<int>> grid, float cell, float reach)
        {
            int n = flat.Count;
            int cx = Mathf.FloorToInt(q.x / cell), cz = Mathf.FloorToInt(q.y / cell);
            float rr = reach * reach;
            for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                {
                    if (!grid.TryGetValue(((long)(cx + dx) << 32) ^ (uint)(cz + dz), out var list)) continue;
                    foreach (int j in list)
                    {
                        int gap = Mathf.Abs(j - self);
                        if (Mathf.Min(gap, n - gap) <= near) continue;
                        if ((flat[j] - q).sqrMagnitude < rr) return true;
                    }
                }
            return false;
        }

        void PlaceArrows()
        {
            var t = Samples;
            foreach (var c in Corners)
            {
                // Hard braking (a big speed drop) or a hairpin.
                float drop = c.entrySpeed - c.apexSpeed;
                if (drop < 22f && c.apexRadius > 60f) continue;
                // Where braking starts: walk back from the corner while the speed keeps rising.
                int b = c.first, guard = Mathf.RoundToInt(400f / t.spacing);
                for (int m = 0; m < guard; m++)
                {
                    int prev = Wrap(b - Dir);
                    if (Speed[prev] + 0.05f < Speed[b]) break;
                    b = prev;
                }
                // The driver turns right when the corner turns right in race order.
                int turn = c.sign * Dir;
                foreach (float before in new[] { 30f, 85f })
                {
                    int i = Wrap(b - Mathf.RoundToInt(before / t.spacing) * Dir);
                    // Never paint into the previous corner.
                    if (Mathf.Abs(t.curvature[i]) > 1f / 400f) continue;
                    Arrows.Add(new Arrow { distance = i * t.spacing, turn = turn });
                }
            }
        }

        /// <summary>
        /// A minimum-curvature line: lateral offsets relaxed toward the midpoint of their neighbours (coarse to fine),
        /// kept inside the road with a margin. It ends up wide on entry, on the apex and wide on exit.
        /// </summary>
        public static float[] ComputeRacingLine(TrackSamples t, float width, float margin = 2.2f)
        {
            int n = t.Count;
            var o = new float[n];
            float lim = Mathf.Max(0f, width * 0.5f - margin);
            if (lim <= 0f || n < 16) return o;
            var p = new Vector2[n];
            var c = new Vector2[n];
            var r = new Vector2[n];
            for (int i = 0; i < n; i++)
            {
                c[i] = new Vector2(t.positions[i].x, t.positions[i].z);
                r[i] = new Vector2(t.rights[i].x, t.rights[i].z).normalized;
            }
            // Gradient descent on the summed squared second differences (curvature) of the line, coarse to fine.
            // Its gradient is the fourth difference; unlike plain midpoint smoothing this doesn't shrink a loop
            // toward its inside, so the line comes out wide on entry, tight at the apex and wide on exit.
            var dd = new Vector2[n];
            foreach (float strideM in new[] { 60f, 30f, 15f, 8f })
            {
                int k = Mathf.Max(1, Mathf.RoundToInt(strideM / t.spacing));
                for (int iter = 0; iter < 400; iter++)
                {
                    for (int i = 0; i < n; i++) p[i] = c[i] + r[i] * o[i];
                    for (int i = 0; i < n; i++) dd[i] = p[(i - k + n) % n] - 2f * p[i] + p[(i + k) % n];
                    for (int i = 0; i < n; i++)
                    {
                        Vector2 g = dd[(i - k + n) % n] - 2f * dd[i] + dd[(i + k) % n];
                        o[i] = Mathf.Clamp(o[i] - 0.05f * Vector2.Dot(g, r[i]), -lim, lim);
                    }
                }
            }
            // Gentle smoothing so the painted line has no wiggles.
            var s = new float[n];
            int rad = Mathf.Max(1, Mathf.RoundToInt(6f / t.spacing));
            for (int i = 0; i < n; i++)
            {
                float sum = 0f;
                for (int k = -rad; k <= rad; k++) sum += o[(i + k + n) % n];
                s[i] = Mathf.Clamp(sum / (2 * rad + 1), -lim, lim);
            }
            return s;
        }

        /// <summary>A stable pick from the track's palette of accent colours (same on every client).</summary>
        static int Accent(TrackSamples t)
        {
            unchecked
            {
                uint h = 2166136261;
                for (int i = 0; i < t.Count; i += 17)
                {
                    h = (h ^ (uint)Mathf.RoundToInt(t.positions[i].x * 10f)) * 16777619;
                    h = (h ^ (uint)Mathf.RoundToInt(t.positions[i].z * 10f)) * 16777619;
                }
                return (int)(h % 1000u);
            }
        }
    }
}
