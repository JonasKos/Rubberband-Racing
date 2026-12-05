using System.Collections.Generic;
using UnityEngine;

namespace RubberbandRacing.Track
{
    /// <summary>A bridge for the height solver: work-point sites (fractional indices) of the two passes.</summary>
    public struct BridgeSpan
    {
        public float upperSite, lowerSite;
        /// <summary>Half-length of the part of the upper pass that is over the lower road, metres.</summary>
        public float topHalf;
    }

    public class ElevationResult
    {
        public float[] heights;
        public HeightField field;
        /// <summary>Relief the field was fitted to (m) and the final range of the road heights.</summary>
        public float targetRelief, relief;
        /// <summary>0 = full relief, 1–2 = reduced, 3 = flat field (bridges only), 4–8 = flat with ever steeper ramps and sharper crests.</summary>
        public int attempt;
        /// <summary>Why the stronger attempts were rejected (empty when the first one worked).</summary>
        public string rejected = "";
    }

    /// <summary>
    /// Road heights for M6c: start from the seeded <see cref="HeightField"/> along the centreline, smooth it,
    /// add bridge humps/dips where a crossing lacks clearance, then solve the profile with an iterative constrained
    /// relaxation (projection of each constraint in turn):
    /// grade ≤ <see cref="TrackGenSettings.maxGradeTarget"/>; crests gentle enough for the estimated speed there
    /// (v²·κ ≤ <see cref="TrackGenSettings.crestMaxG"/> g); dips ≥ <see cref="TrackGenSettings.minSagRadius"/>;
    /// bridge clearance; nearby unconnected sections no steeper apart than an embankment; an optional flat zone
    /// for the start grid. If the solve fails it retries with less relief. Pure and deterministic.
    /// </summary>
    public static class TrackElevation
    {
        const int Sweeps = 1200;
        /// <summary>Why the last <see cref="Shape"/> was rejected (debugging aid; not thread-safe).</summary>
        public static string LastFailure;
        static readonly float[] ReliefSteps = { 1f, 0.6f, 0.3f, 0f };
        /// <summary>Last resorts for knots of loops: grade, crest and dip limits scaled by these (no hills).</summary>
        static readonly float[] SteepSteps = { 1.35f, 1.7f, 2.1f, 3f, 4f };

        /// <summary>Returns null when hills are off or nothing could be solved (the caller then uses the flat profile).</summary>
        public static ElevationResult Compute(IReadOnlyList<Vector2> pts, IReadOnlyList<BridgeSpan> bridges, uint seed, bool raceReversed,
            TrackGenSettings s, int flatFrom = -1, int flatCount = 0)
        {
            if (!s.hills) return null;
            var field = HeightField.FromSeed(seed);
            float relief = Mathf.Lerp(s.reliefMin, s.reliefMax, field.hilliness);
            var speed = SpeedProfile.Estimate(pts, raceReversed, s);
            string rejected = "";
            for (int attempt = 0; attempt < ReliefSteps.Length + SteepSteps.Length; attempt++)
            {
                // After the relief steps: no hills, and ever steeper ramps, so a crazy knot of loops still gets its
                // bridges (loops are never untangled; plan M6i follow-up).
                bool steep = attempt >= ReliefSteps.Length;
                float r = steep ? 0f : relief * ReliefSteps[attempt];
                var ss = s;
                if (steep)
                {
                    float k = SteepSteps[attempt - ReliefSteps.Length];
                    ss = s.Clone();
                    ss.maxGradeTarget *= k;
                    ss.crestMaxG *= k;
                    ss.minSagRadius /= k;
                    ss.embankmentSlope *= k;
                }
                if (r > 0f) field.FitTo(pts, r);
                else { field.amplitude = 0f; field.baseHeight = 0f; }
                var h = Shape(pts, bridges, field, speed, ss, flatFrom, flatCount);
                if (h == null) { rejected += $"[{r:0} m: {LastFailure}] "; continue; }
                float min = float.MaxValue, max = float.MinValue;
                foreach (var v in h) { min = Mathf.Min(min, v); max = Mathf.Max(max, v); }
                return new ElevationResult { heights = h, field = field, targetRelief = r, relief = max - min, attempt = attempt, rejected = rejected };
            }
            return null;
        }

        /// <summary>Solves the heights for one field; null if the constraints can't all be met.</summary>
        public static float[] Shape(IReadOnlyList<Vector2> pts, IReadOnlyList<BridgeSpan> bridges, HeightField field, float[] speed,
            TrackGenSettings s, int flatFrom, int flatCount)
        {
            int n = pts.Count;
            float dx = Polyline.Length(pts) / n;
            const float g = 9.81f;

            // Smoothed field along the lap.
            var raw = new float[n];
            for (int i = 0; i < n; i++) raw[i] = field.Sample(pts[i]);
            var h = GaussianSmooth(raw, s.elevationSmoothing / dx);

            // Per-point vertical curvature limits (as second differences over dx).
            // In a corner taken near the grip limit the inside wheels are already light, so crests there are kept
            // much gentler (down to a third of the limit).
            var crestLim = new float[n];
            var lat = LateralUse(pts, speed, s);
            for (int i = 0; i < n; i++)
                crestLim[i] = s.crestMaxG * (1f - 0.65f * lat[i]) * g / Mathf.Max(speed[i] * speed[i], 1f) * dx * dx;
            float sagLim = dx * dx / s.minSagRadius;
            float gradeLim = s.maxGradeTarget * dx;
            // Per edge i → i+1; nearly level inside the start zone (the grid allows 1.5 m over 240 m).
            // Tight corners get a gentler grade: the level-across road twists on a sloped hairpin and the stiff
            // suspension lifts the inside wheel (half the grade at R ≤ 45 m, full from R 200 m).
            var gradeLimAt = new float[n];
            int rs = Mathf.Max(1, Mathf.RoundToInt(12f / dx));
            var radius = new float[n];
            for (int i = 0; i < n; i++) radius[i] = Polyline.Circumradius(pts[(i - rs + n) % n], pts[i], pts[(i + rs) % n]);
            for (int i = 0; i < n; i++)
            {
                float r = Mathf.Min(radius[i], radius[(i + 1) % n]);
                gradeLimAt[i] = gradeLim * Mathf.Lerp(0.5f, 1f, Mathf.InverseLerp(45f, 200f, r));
            }
            if (flatFrom >= 0 && flatCount > 1)
                for (int k = 0; k < flatCount - 1; k++) gradeLimAt[(flatFrom + k) % n] = 0.004f * dx; // ≤ 1 m over the 240 m grid (1.5 allowed)
            float need = s.bridgeClearance + 0.6f;

            bool flat = flatFrom >= 0 && flatCount > 1;
            if (flat) BlendFlatZone(h, flatFrom, flatCount, dx);

            // Bridges: add a hump on the upper pass and a dip on the lower one where the field doesn't already give
            // the clearance over the whole deck, shaped to respect grade and crest limits (the solver then blends them in).
            var deckPerBridge = new List<List<(int, int)>>();
            foreach (var b in bridges) deckPerBridge.Add(BridgeDeckPairs(pts, b, s, dx));
            var deck = new List<(int, int)>();
            foreach (var d in deckPerBridge) deck.AddRange(d);
            for (int round = 0; round < 3; round++)
            {
                bool added = false;
                for (int bi = 0; bi < bridges.Count; bi++)
                {
                    var b = bridges[bi];
                    float deficit = need + 0.4f - (Interp(h, b.upperSite) - Interp(h, b.lowerSite));
                    foreach (var (up, low) in deckPerBridge[bi]) deficit = Mathf.Max(deficit, need + 0.4f - (h[up] - h[low]));
                    if (deficit <= 0.05f) continue;
                    added = true;
                    float a = deficit * 0.5f;
                    float k = Mathf.Min(crestLim[Mathf.FloorToInt(b.upperSite) % n], crestLim[Mathf.FloorToInt(b.lowerSite) % n]) / (dx * dx);
                    float ramp = Mathf.Max(s.bridgeRampLength * 0.6f, Mathf.Sqrt(6f * a / Mathf.Max(k, 1e-6f)) * 1.15f, 1.5f * a / (s.maxGradeTarget * 0.6f));
                    float top = b.topHalf + DeckExtra;
                    for (int i = 0; i < n; i++)
                    {
                        h[i] += Bump(Polyline.CyclicGap(i, b.upperSite, n) * dx, top, ramp, a);
                        h[i] -= Bump(Polyline.CyclicGap(i, b.lowerSite, n) * dx, top, ramp, a);
                    }
                }
                if (!added) break;
            }

            var pairs = NearPairs(pts, bridges, s, dx);

            for (int sweep = 0; sweep < Sweeps; sweep++)
            {
                float worst = 0f;
                // Bridge clearance.
                foreach (var (up, low) in deck)
                {
                    float c = h[up] - h[low] - need;
                    if (c >= 0f) continue;
                    h[up] -= c * 0.5f;
                    h[low] += c * 0.5f;
                    worst = Mathf.Max(worst, -c);
                }
                // Embankments between nearby sections.
                foreach (var (i, j, maxDiff) in pairs)
                {
                    float c = h[i] - h[j];
                    float over = Mathf.Abs(c) - maxDiff;
                    if (over <= 0f) continue;
                    float e = over * 0.5f * Mathf.Sign(c);
                    h[i] -= e;
                    h[j] += e;
                    worst = Mathf.Max(worst, over);
                }
                // Along the lap; alternate sweep direction so corrections don't drift one way.
                bool fwd = (sweep & 1) == 0;
                for (int k = 0; k < n; k++)
                {
                    int i = fwd ? k : n - 1 - k;
                    int p = (i - 1 + n) % n, q = (i + 1) % n;
                    float d2 = h[p] - 2f * h[i] + h[q];
                    float c = d2 < -crestLim[i] ? d2 + crestLim[i] : d2 > sagLim ? d2 - sagLim : 0f;
                    if (c != 0f)
                    {
                        h[p] -= c / 6f;
                        h[i] += c / 3f;
                        h[q] -= c / 6f;
                        worst = Mathf.Max(worst, Mathf.Abs(c) / Mathf.Max(crestLim[i], 1e-4f) * 0.05f);
                    }
                    float gr = h[q] - h[i];
                    float over = Mathf.Abs(gr) - gradeLimAt[i];
                    if (over > 0f)
                    {
                        float e = over * 0.5f * Mathf.Sign(gr);
                        h[i] += e;
                        h[q] -= e;
                        worst = Mathf.Max(worst, over);
                    }
                }
                if (worst < 1e-4f && sweep > 4) break;
            }

            return Check(h, crestLim, sagLim, gradeLimAt, deck, pairs, need, s) ? h : null;
        }

        static bool Check(float[] h, float[] crestLim, float sagLim, float[] gradeLim, List<(int, int)> deck,
            List<(int, int, float)> pairs, float need, TrackGenSettings s)
        {
            int n = h.Length;
            for (int i = 0; i < n; i++)
            {
                int p = (i - 1 + n) % n, q = (i + 1) % n;
                float d2 = h[p] - 2f * h[i] + h[q];
                if (d2 < -crestLim[i] * 1.25f - 1e-4f) return Fail($"crest at {i}: {d2:0.0000} vs {-crestLim[i]:0.0000}");
                if (d2 > sagLim * 1.5f + 1e-4f) return Fail($"dip at {i}: {d2:0.0000} vs {sagLim:0.0000}");
                if (Mathf.Abs(h[q] - h[i]) > gradeLim[i] * 1.15f + 0.005f) return Fail($"grade at {i}: {h[q] - h[i]:0.00} vs {gradeLim[i]:0.00}");
            }
            foreach (var (up, low) in deck)
                if (h[up] - h[low] < s.bridgeClearance * 0.98f) return Fail($"bridge {up}/{low}: {h[up] - h[low]:0.0} m");
            foreach (var (i, j, maxDiff) in pairs)
                if (Mathf.Abs(h[i] - h[j]) > maxDiff + 1f) return Fail($"embankment {i}/{j}: {Mathf.Abs(h[i] - h[j]):0.0} vs {maxDiff:0.0}");
            LastFailure = null;
            return true;
        }

        /// <summary>The deck (part of the upper pass needing full clearance) reaches this far past the flat-top half-length.</summary>
        const float DeckExtra = 24f;
        const float FlatBlend = 320f;

        /// <summary>Pulls the profile to the zone's mean height inside it, blending back to the field over <see cref="FlatBlend"/> m.</summary>
        static void BlendFlatZone(float[] h, int from, int count, float dx)
        {
            int n = h.Length;
            float sum = 0f;
            for (int k = 0; k < count; k++) sum += h[(from + k) % n];
            float c = sum / count;
            int blend = Mathf.CeilToInt(FlatBlend / dx);
            for (int k = -blend; k < count + blend; k++)
            {
                int i = ((from + k) % n + n) % n;
                float d = k < 0 ? -k : k >= count ? k - count + 1 : 0;
                float w = d == 0 ? 1f : Mathf.SmoothStep(0f, 1f, 1f - d / blend);
                h[i] = Mathf.Lerp(h[i], c, w);
            }
        }

        static bool Fail(string why)
        {
            LastFailure = why;
            return false;
        }

        static float Bump(float d, float topHalf, float ramp, float amp)
        {
            if (d <= topHalf) return amp;
            float x = (d - topHalf) / ramp;
            if (x >= 1f) return 0f;
            float u = 1f - x;
            return amp * u * u * (3f - 2f * u);
        }

        static float Interp(float[] h, float site)
        {
            int n = h.Length;
            float f = Mathf.Repeat(site, n);
            int i = Mathf.FloorToInt(f) % n;
            return Mathf.Lerp(h[i], h[(i + 1) % n], f - Mathf.Floor(f));
        }

        /// <summary>Points of each bridge's upper pass that are over the lower road, paired with the nearest lower point.</summary>
        static List<(int, int)> BridgeDeckPairs(IReadOnlyList<Vector2> pts, BridgeSpan b, TrackGenSettings s, float dx)
        {
            int n = pts.Count;
            var list = new List<(int, int)>();
            // Everything of the upper pass within the near-miss distance of the lower one needs the clearance
            // (closer than that, sections at nearly the same height count as a near miss).
            float reach = s.MinSeparation + 3f;
            {
                int u0 = Mathf.FloorToInt(b.upperSite), l0 = Mathf.FloorToInt(b.lowerSite);
                int span = Mathf.CeilToInt((b.topHalf + DeckExtra) / dx), search = span + 8;
                for (int k = -span; k <= span; k++)
                {
                    int up = ((u0 + k) % n + n) % n;
                    int best = -1;
                    float bestSq = reach * reach;
                    for (int m = -search; m <= search; m++)
                    {
                        int low = ((l0 + m) % n + n) % n;
                        float sq = (pts[up] - pts[low]).sqrMagnitude;
                        if (sq < bestSq) { bestSq = sq; best = low; }
                    }
                    if (best >= 0) list.Add((up, best));
                }
            }
            return list;
        }

        /// <summary>
        /// Pairs of points on unconnected sections within 80 m of each other (not the two passes of a bridge),
        /// with the largest height difference an embankment between their road edges allows.
        /// </summary>
        static List<(int, int, float)> NearPairs(IReadOnlyList<Vector2> pts, IReadOnlyList<BridgeSpan> bridges, TrackGenSettings s, float dx)
        {
            int n = pts.Count;
            const float reach = 80f;
            int minGap = Mathf.CeilToInt(150f / dx);
            var list = new List<(int, int, float)>();
            // Bridge zones: wide enough to cover the humps.
            float zone = 0f;
            foreach (var b in bridges) zone = Mathf.Max(zone, b.topHalf);
            zone = (zone + s.bridgeRampLength * 1.5f) / dx;
            for (int i = 0; i < n; i++)
                for (int j = i + minGap; j < n; j++)
                {
                    if (Polyline.CyclicGap(i, j, n) < minGap) continue;
                    float d = Vector2.Distance(pts[i], pts[j]);
                    if (d >= reach) continue;
                    bool bridgePair = false;
                    foreach (var b in bridges)
                    {
                        bool iU = Polyline.CyclicGap(i, b.upperSite, n) < zone, iL = Polyline.CyclicGap(i, b.lowerSite, n) < zone;
                        bool jU = Polyline.CyclicGap(j, b.upperSite, n) < zone, jL = Polyline.CyclicGap(j, b.lowerSite, n) < zone;
                        if ((iU && jL) || (iL && jU)) { bridgePair = true; break; }
                    }
                    if (bridgePair) continue;
                    list.Add((i, j, s.embankmentSlope * Mathf.Max(0f, d - s.trackWidth) + 1f));
                }
            return list;
        }

        /// <summary>Share of the available grip (incl. downforce) used for cornering at the estimated speed, 0..1, smoothed.</summary>
        static float[] LateralUse(IReadOnlyList<Vector2> pts, float[] speed, TrackGenSettings s)
        {
            int n = pts.Count;
            float spacing = Polyline.Length(pts) / n;
            int stride = Mathf.Max(1, Mathf.RoundToInt(12f / spacing));
            var use = new float[n];
            for (int i = 0; i < n; i++)
            {
                float r = Polyline.Circumradius(pts[(i - stride + n) % n], pts[i], pts[(i + stride) % n]);
                float k = float.IsInfinity(r) ? 0f : 1f / r;
                float v2 = speed[i] * speed[i];
                float avail = s.speedGrip * (9.81f + s.speedDownforcePerMass * v2);
                use[i] = Mathf.Clamp01(v2 * k / avail);
            }
            // Spread a little, so corner entries and exits count too.
            var o = GaussianSmooth(use, 20f / spacing);
            for (int i = 0; i < n; i++) o[i] = Mathf.Max(o[i], use[i]);
            return o;
        }

        public static float[] GaussianSmooth(float[] v, float sigma)
        {
            int n = v.Length;
            if (sigma < 0.5f) return (float[])v.Clone();
            int r = Mathf.Min(n / 2 - 1, Mathf.CeilToInt(sigma * 3f));
            var w = new float[r + 1];
            float sum = 0f;
            for (int k = 0; k <= r; k++) { w[k] = Mathf.Exp(-0.5f * k * k / (sigma * sigma)); sum += k == 0 ? w[k] : 2f * w[k]; }
            var o = new float[n];
            for (int i = 0; i < n; i++)
            {
                float acc = v[i] * w[0];
                for (int k = 1; k <= r; k++) acc += (v[(i + k) % n] + v[(i - k + n) % n]) * w[k];
                o[i] = acc / sum;
            }
            return o;
        }
    }
}
