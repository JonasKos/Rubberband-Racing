using System.Collections.Generic;
using UnityEngine;

namespace RubberbandRacing.Track
{
    public class TrackGenResult
    {
        public TrackLayout layout;
        public TrackSamples samples;
        public TrackReport report;
        /// <summary>The band scaled to track size before any processing (debug overlay).</summary>
        public List<Vector2> scaledBand;
        /// <summary>
        /// Per sample: where that piece of track came from on the band, as a fraction (0..1) of the band's arc length
        /// from its first point. It follows each point through untangling (which reverses stretches) and relaxing, so it
        /// is the true band ↔ track correspondence (the band → track dive morph uses it).
        /// </summary>
        public float[] bandParams;
        /// <summary>The height solve's outcome (null = flat profile with ramped bridges).</summary>
        public ElevationResult elevation;
    }

    /// <summary>
    /// Band polyline → raceable circuit. Pure and deterministic (no MonoBehaviour, no randomness):
    /// scale → resample → smooth → resolve crossings (bridge or untangle) → relax (near-miss separation +
    /// min corner radius) → elevation (seeded hills + bridge clearance, <see cref="TrackElevation"/>) → spline knots →
    /// flat ground for the start grid → validate.
    /// </summary>
    public static class TrackGenerator
    {
        const int MaxOuterRounds = 4;
        const int MaxUntangles = 32;

        /// <summary>A crossing chosen to become a bridge. Sites are in work-point index units (fractional).</summary>
        struct Bridge
        {
            public float siteA, siteB;   // along the lap
            public float angleDeg;
            public bool upperIsA;
            public float topHalf;        // half-length of the flat top, metres
        }

        public static TrackGenResult Generate(IReadOnlyList<Vector2> bandPoints, TrackGenSettings settings = null)
        {
            settings ??= new TrackGenSettings();
            var report = new TrackReport();
            var result = new TrackGenResult { report = report };

            // 1. Clean + scale + centre.
            var band = RemoveDuplicates(bandPoints);
            if (band.Count < 8)
            {
                report.Add(TrackIssueKind.TooFewPoints, $"Band has only {band.Count} points.", Vector3.zero);
                return result;
            }
            var ctx = new BuildContext { seed = HeightField.Hash(band) };
            float bandLength = Polyline.Length(band);
            float scale = settings.targetLength / Mathf.Max(bandLength, 1e-6f);
            Vector2 centroid = Polyline.Centroid(band);
            ctx.scale = scale;
            ctx.centroid = centroid;
            var pts = new List<Vector2>(band.Count);
            foreach (var p in band) pts.Add((p - centroid) * scale);
            result.scaledBand = new List<Vector2>(pts);
            report.bandCrossings = Polyline.FindCrossings(pts).Count;

            // 2. Resample to the working spacing and smooth out the band's node polygon.
            int n = Mathf.Max(32, Mathf.RoundToInt(settings.targetLength / settings.workSpacing));
            pts = Polyline.Resample(pts, n);
            // Each work point remembers where on the band it started; the list is permuted along with the points.
            var param = new List<float>(n);
            for (int i = 0; i < n; i++) param.Add((float)i / n);
            for (int i = 0; i < settings.initialSmoothPasses; i++) Laplacian(pts, 0.5f);
            NormaliseLength(pts, settings.targetLength);

            // 3–5. Crossings and relaxation; repeat if relaxing moved or created crossings.
            var bridges = ResolveAndRelax(pts, param, settings, report);

            // 6–7. Heights, knots, spline, samples.
            Build(result, pts, param, bridges, settings, ctx);

            // Thrown bands are curvy: if no grid straight exists, straighten the least-curvy stretch and redo.
            // (Only the turning counts here; hills are flattened for the grid below.)
            var level = settings.Clone();
            level.gridMaxHeightChange = float.MaxValue;
            var turnGrid = new StartGrid(result.samples, level);
            if (turnGrid.Fallback(false) < 0f && turnGrid.Fallback(true) < 0f && Straighten(pts, bridges, settings))
            {
                report.straightened = true;
                bridges = ResolveAndRelax(pts, param, settings, report);
                Build(result, pts, param, bridges, settings, ctx);
            }

            // The grid needs flat ground: with fewer than two places to start, flatten a straight that isn't one yet.
            if (result.elevation != null && FlattenForGrid(result, pts, bridges, settings, ctx))
            {
                report.flattenedForGrid = true;
                Build(result, pts, param, bridges, settings, ctx);
            }

            // 8. Validate what will actually be driven.
            report.bridges = bridges.Count;
            report.scale = scale;
            if (result.elevation != null)
            {
                report.reliefTarget = result.elevation.targetRelief;
                report.elevationAttempt = result.elevation.attempt;
            }
            else report.elevationAttempt = settings.hills ? -1 : -2;
            TrackValidator.Validate(result.samples, settings, report, StartGrid.ClockwiseIsReversed(result.samples));
            return result;
        }

        /// <summary>What every <see cref="Build"/> of one track shares.</summary>
        class BuildContext
        {
            public uint seed;
            public float scale;
            public Vector2 centroid;
            /// <summary>Work-point range held flat for the start grid (-1 = none).</summary>
            public int flatFrom = -1, flatCount;
        }

        /// <summary>
        /// Counts the start stretches (in the race direction) that are valid with the hills. With fewer than two,
        /// picks the longest straight that isn't already one (and stays clear of bridges) and holds it flat.
        /// Returns true when a zone was set and the track must be rebuilt.
        /// </summary>
        static bool FlattenForGrid(TrackGenResult result, List<Vector2> pts, List<Bridge> bridges, TrackGenSettings s, BuildContext ctx)
        {
            var t = result.samples;
            bool reversed = StartGrid.ClockwiseIsReversed(t);
            var grid = new StartGrid(t, s);
            var valid = grid.Runs(reversed);
            if (valid.Count >= 2) return false;

            var level = s.Clone();
            level.gridMaxHeightChange = float.MaxValue;
            var straights = new StartGrid(t, level).Runs(reversed);
            int n = pts.Count, m = t.Count;
            float spacing = Polyline.Length(pts) / n;
            float back = s.gridLength + 50f, ahead = s.gridAheadLength + 50f;
            int count = Mathf.CeilToInt((back + ahead) / spacing);
            int bestStart = -1;
            float bestRange = float.MaxValue;
            // Prefer straights clear of bridges; as a last resort the grid may sit on a (level) bridge deck.
            for (int pass = 0; pass < 2 && bestStart < 0; pass++)
            foreach (var run in straights)
            {
                bool overlaps = false;
                foreach (var v in valid)
                    if (Polyline.CyclicGap(run.start + run.length * 0.5f, v.start + v.length * 0.5f, m) < (run.length + v.length) * 0.5f + 2f) overlaps = true;
                if (overlaps) continue;

                // Start line 35 % into the run (like Fallback); hold the grid behind it plus a margin flat.
                float into = 0.35f * run.length;
                float line = (reversed ? run.start + run.length - 1 - into : run.start + into) * t.spacing;
                float from = reversed ? line - ahead : line - back;
                int start = Mathf.FloorToInt(Mathf.Repeat(from / t.length, 1f) * n);

                // Not over or right next to a bridge deck.
                bool nearBridge = false;
                foreach (var b in bridges)
                {
                    float reach = (b.topHalf + 60f) / spacing;
                    for (int k = 0; k <= count && !nearBridge; k++)
                        nearBridge = Polyline.CyclicGap(start + k, b.siteA, n) < reach || Polyline.CyclicGap(start + k, b.siteB, n) < reach;
                }
                if (nearBridge && pass == 0) continue;

                // Prefer the straight that is already most level.
                float lo = float.MaxValue, hi = float.MinValue;
                for (int k = 0; k <= count; k++)
                {
                    float y = result.elevation.heights[(start + k) % n];
                    lo = Mathf.Min(lo, y);
                    hi = Mathf.Max(hi, y);
                }
                if (hi - lo < bestRange) { bestRange = hi - lo; bestStart = start; }
            }
            if (bestStart < 0) return false;
            ctx.flatFrom = bestStart;
            ctx.flatCount = count;
            return true;
        }

        static List<Bridge> ResolveAndRelax(List<Vector2> pts, List<float> param, TrackGenSettings s, TrackReport report)
        {
            for (int round = 0; round < MaxOuterRounds; round++)
            {
                var bridges = ResolveCrossings(pts, param, s, report);
                bool relaxed = Relax(pts, bridges, s);
                if (MatchCrossingsToBridges(pts, bridges, s))
                {
                    report.relaxNotConverged = !relaxed;
                    return bridges;
                }
            }
            report.Add(TrackIssueKind.UnresolvedCrossing, "Could not resolve the band's crossings.", Vector3.zero);
            return new List<Bridge>();
        }

        static void Build(TrackGenResult result, List<Vector2> pts, List<float> param, List<Bridge> bridges, TrackGenSettings s, BuildContext ctx)
        {
            int n = pts.Count;
            var spans = new List<BridgeSpan>(bridges.Count);
            foreach (var b in bridges)
                spans.Add(new BridgeSpan { upperSite = b.upperIsA ? b.siteA : b.siteB, lowerSite = b.upperIsA ? b.siteB : b.siteA, topHalf = b.topHalf });
            result.elevation = TrackElevation.Compute(pts, spans, ctx.seed, SpeedProfile.ClockwiseIsReversed(pts), s, ctx.flatFrom, ctx.flatCount);
            var heights = result.elevation != null ? result.elevation.heights : ComputeHeights(n, s.targetLength / n, bridges, s);
            var work3 = new List<Vector3>(n);
            for (int i = 0; i < n; i++) work3.Add(new Vector3(pts[i].x, heights[i], pts[i].y));

            int knotCount = Mathf.Max(16, Mathf.RoundToInt(Polyline.Length(pts) / s.knotSpacing));
            result.layout = new TrackLayout
            {
                controlPoints = Polyline.Resample(work3, knotCount),
                width = s.trackWidth,
                scale = ctx.scale,
                bandCentroid = ctx.centroid,
                field = result.elevation != null ? result.elevation.field : HeightField.Flat,
            };
            result.samples = result.layout.BuildSamples();
            result.bandParams = SampleBandParams(result.samples, pts, param);
        }

        /// <summary>
        /// Carries the work points' band parameters over to the samples. Knots and samples start at work point 0 and run
        /// the same way, so a sample's arc fraction says roughly which work point it is near; the nearest work point
        /// within a few of that one gives its parameter. Parameters are interpolated only between neighbours that are
        /// also neighbours on the band (not across an untangle junction).
        /// </summary>
        static float[] SampleBandParams(TrackSamples samples, List<Vector2> pts, List<float> param)
        {
            int n = pts.Count, m = samples.Count;
            var cum = new float[n + 1];
            float total = CumulativeArc(pts, cum);
            var result = new float[m];
            int w = 0;
            const int window = 4;
            float jump = 3f / n;
            for (int i = 0; i < m; i++)
            {
                Vector3 sp = samples.positions[i];
                var q = new Vector2(sp.x, sp.z);
                float arc = (float)i / m * total;
                while (w < n - 1 && cum[w + 1] < arc) w++;
                // Nearest work segment around the expected one.
                float best = float.MaxValue, bestParam = param[w];
                for (int k = -window; k <= window; k++)
                {
                    int a = ((w + k) % n + n) % n, b = (a + 1) % n;
                    Vector2 ab = pts[b] - pts[a];
                    float f = Mathf.Clamp01(Vector2.Dot(q - pts[a], ab) / Mathf.Max(ab.sqrMagnitude, 1e-9f));
                    float d = (q - (pts[a] + ab * f)).sqrMagnitude;
                    if (d >= best) continue;
                    best = d;
                    float pa = param[a], pb = param[b];
                    float delta = Mathf.DeltaAngle(pa * 360f, pb * 360f) / 360f; // wrap-aware
                    bestParam = Mathf.Abs(delta) <= jump ? Mathf.Repeat(pa + delta * f, 1f) : (f < 0.5f ? pa : pb);
                }
                result[i] = bestParam;
            }
            return result;
        }

        /// <summary>
        /// Pulls the stretch with the least turning (long enough for the grid, away from bridges) onto its chord,
        /// blending in and out at the ends. Returns false if no flat stretch exists.
        /// </summary>
        static bool Straighten(List<Vector2> pts, List<Bridge> bridges, TrackGenSettings s)
        {
            int n = pts.Count;
            float spacing = Polyline.Length(pts) / n;
            int w = Mathf.Min(n / 3, Mathf.CeilToInt((s.gridLength + s.gridAheadLength + 80f) / spacing));
            var heights = ComputeHeights(n, s.targetLength / n, bridges, s);
            var turn = new float[n];
            for (int i = 0; i < n; i++)
            {
                Vector2 a = pts[i] - pts[(i - 1 + n) % n], b = pts[(i + 1) % n] - pts[i];
                turn[i] = Mathf.Abs(Vector2.SignedAngle(a, b));
            }
            int best = -1;
            float bestTurn = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                float sum = 0f;
                bool flat = true;
                for (int k = 0; k <= w && flat; k++)
                {
                    int m = (i + k) % n;
                    sum += turn[m];
                    flat = heights[m] < 0.05f;
                }
                if (flat && sum < bestTurn) { bestTurn = sum; best = i; }
            }
            if (best < 0) return false;

            Vector2 from = pts[best], to = pts[(best + w) % n];
            const float blend = 0.15f;
            for (int k = 1; k < w; k++)
            {
                float f = (float)k / w;
                float weight = f < blend ? Smooth(f / blend) : f > 1f - blend ? Smooth((1f - f) / blend) : 1f;
                int m = (best + k) % n;
                pts[m] = Vector2.Lerp(pts[m], Vector2.Lerp(from, to, f), weight);
            }
            return true;
        }

        static float Smooth(float x) => x * x * (3f - 2f * x);

        // ---------------------------------------------------------------- crossings

        static List<Bridge> ResolveCrossings(List<Vector2> pts, List<float> param, TrackGenSettings s, TrackReport report)
        {
            int n = pts.Count;
            float spacing = Polyline.Length(pts) / n;
            for (int attempt = 0; attempt <= MaxUntangles; attempt++)
            {
                var crossings = Polyline.FindCrossings(pts);
                if (crossings.Count == 0) return new List<Bridge>();

                var steep = crossings.FindAll(c => c.angleDeg >= s.bridgeMinAngle);
                if (steep.Count == crossings.Count && steep.Count <= s.maxBridges)
                {
                    var bridges = new List<Bridge>();
                    foreach (var c in steep)
                    {
                        float sinA = Mathf.Max(Mathf.Sin(c.angleDeg * Mathf.Deg2Rad), 0.2f);
                        bridges.Add(new Bridge
                        {
                            siteA = c.segA + c.tA,
                            siteB = c.segB + c.tB,
                            angleDeg = c.angleDeg,
                            topHalf = s.MinSeparation / sinA + 10f,
                        });
                    }
                    if (AssignBridgeLevels(bridges, n, spacing, s)) return bridges;
                }
                if (attempt == MaxUntangles) break;

                // Untangle the worst crossing: prefer shallow ones; otherwise the shallowest of the steep ones.
                Crossing worst = crossings[0];
                foreach (var c in crossings) if (c.angleDeg < worst.angleDeg) worst = c;
                Polyline.UncrossTwoOpt(pts, worst.segA, worst.segB);
                Polyline.UncrossTwoOpt(param, worst.segA, worst.segB);
                report.untangled++;
            }
            return new List<Bridge>();
        }

        /// <summary>Picks which pass of each bridge goes up so every crossing has the full clearance.</summary>
        static bool AssignBridgeLevels(List<Bridge> bridges, int n, float spacing, TrackGenSettings s)
        {
            int combos = 1 << bridges.Count;
            float bestMargin = float.MinValue;
            int bestCombo = -1;
            for (int combo = 0; combo < combos; combo++)
            {
                for (int b = 0; b < bridges.Count; b++)
                {
                    var br = bridges[b];
                    br.upperIsA = (combo & (1 << b)) == 0;
                    bridges[b] = br;
                }
                float margin = float.MaxValue;
                foreach (var br in bridges)
                {
                    float hA = HeightAt(br.siteA, n, spacing, bridges, s);
                    float hB = HeightAt(br.siteB, n, spacing, bridges, s);
                    float diff = br.upperIsA ? hA - hB : hB - hA;
                    margin = Mathf.Min(margin, diff - s.bridgeClearance);
                }
                if (margin > bestMargin) { bestMargin = margin; bestCombo = combo; }
            }
            for (int b = 0; b < bridges.Count; b++)
            {
                var br = bridges[b];
                br.upperIsA = (bestCombo & (1 << b)) == 0;
                bridges[b] = br;
            }
            return bestMargin >= -0.05f * s.bridgeClearance;
        }

        static float HeightAt(float index, int n, float spacing, List<Bridge> bridges, TrackGenSettings s)
        {
            float h = 0f;
            foreach (var br in bridges)
            {
                float site = br.upperIsA ? br.siteA : br.siteB;
                float d = Polyline.CyclicGap(index, site, n) * spacing;
                h = Mathf.Max(h, BridgeProfile(d, br.topHalf, s));
            }
            return h;
        }

        static float BridgeProfile(float distance, float topHalf, TrackGenSettings s)
        {
            if (distance <= topHalf) return s.bridgeClearance;
            float x = (distance - topHalf) / s.bridgeRampLength;
            if (x >= 1f) return 0f;
            float u = 1f - x;
            return s.bridgeClearance * u * u * (3f - 2f * u);
        }

        static float[] ComputeHeights(int n, float spacing, List<Bridge> bridges, TrackGenSettings s)
        {
            var h = new float[n];
            for (int i = 0; i < n; i++) h[i] = HeightAt(i, n, spacing, bridges, s);
            return h;
        }

        /// <summary>
        /// After relaxing, crossings may have slid a little. Re-detect them and move each bridge site onto
        /// its crossing. Returns false when a crossing appeared that isn't one of the bridges.
        /// </summary>
        static bool MatchCrossingsToBridges(List<Vector2> pts, List<Bridge> bridges, TrackGenSettings s)
        {
            int n = pts.Count;
            float spacing = Polyline.Length(pts) / n;
            var crossings = Polyline.FindCrossings(pts);
            if (crossings.Count != bridges.Count) return false;
            var used = new bool[bridges.Count];
            foreach (var c in crossings)
            {
                int match = -1;
                for (int b = 0; b < bridges.Count && match < 0; b++)
                {
                    if (used[b]) continue;
                    float zone = bridges[b].topHalf / spacing + 2f;
                    bool direct = Polyline.CyclicGap(c.segA, bridges[b].siteA, n) < zone && Polyline.CyclicGap(c.segB, bridges[b].siteB, n) < zone;
                    bool swapped = Polyline.CyclicGap(c.segA, bridges[b].siteB, n) < zone && Polyline.CyclicGap(c.segB, bridges[b].siteA, n) < zone;
                    if (direct || swapped)
                    {
                        match = b;
                        var br = bridges[b];
                        float a = c.segA + c.tA, bb = c.segB + c.tB;
                        if (direct) { br.siteA = a; br.siteB = bb; } else { br.siteA = bb; br.siteB = a; }
                        br.angleDeg = c.angleDeg;
                        bridges[b] = br;
                    }
                }
                if (match < 0) return false;
                used[match] = true;
            }
            return AssignBridgeLevels(bridges, n, spacing, s);
        }

        // ---------------------------------------------------------------- relaxation

        /// <summary>
        /// Pushes apart non-adjacent sections closer than the minimum separation (except the two passes
        /// of a bridge near its crossing) and rounds corners tighter than the minimum radius.
        /// Returns true when no violations remain.
        /// </summary>
        static bool Relax(List<Vector2> pts, List<Bridge> bridges, TrackGenSettings s)
        {
            int n = pts.Count;
            var push = new Vector2[n];
            var exempt = BuildBridgeExemptions(n, s.targetLength / n, bridges);
            var cum = new float[n];

            for (int iter = 0; iter < s.relaxIterations; iter++)
            {
                float spacing = Polyline.Length(pts) / n;
                int neighbourGap = Mathf.CeilToInt(s.NeighbourhoodArc / spacing);
                bool any = false;

                // Pairwise distance constraints (spatial hash keeps this ~O(n)):
                //  - far apart along the lap: at least the minimum separation (near-miss separation);
                //  - close along the lap: at least the chord of a min-radius arc (corner radius, also
                //    widens hairpins whose sides are too close to be rounded).
                System.Array.Clear(push, 0, n);
                float total = CumulativeArc(pts, cum);
                var grid = new SpatialHash(MaxRequiredDistance(s) * 1.04f);
                for (int i = 0; i < n; i++) grid.Add(pts[i], i);
                for (int i = 0; i < n; i++)
                {
                    foreach (int j in grid.Query(pts[i]))
                    {
                        if (j <= i) continue;
                        int gap = Polyline.CyclicGap(i, j, n);
                        if (gap < 2) continue;
                        if (exempt != null && IsBridgePair(exempt[i], exempt[j])) continue;
                        float req = RequiredDistance(ArcBetween(cum, i, j, total), s);
                        float target = gap > neighbourGap ? req * 1.04f : req;
                        Vector2 d = pts[i] - pts[j];
                        float dist = d.magnitude;
                        if (dist >= target) continue;
                        any |= dist < req * 0.98f;
                        Vector2 dir = dist > 1e-4f ? d / dist : Perp(pts[(i + 1) % n] - pts[i]).normalized;
                        float amount = (target - dist) * 0.25f;
                        push[i] += dir * amount;
                        push[j] -= dir * amount;
                    }
                }
                for (int i = 0; i < n; i++) pts[i] += push[i];

                // Light smoothing so pushes don't leave kinks, then local corner rounding.
                Laplacian(pts, 0.15f);
                EnforceMinRadius(pts, s.minCornerRadius * RadiusMargin, 4);
                NormaliseLength(pts, s.targetLength);

                if (!any && iter > 2) return true;
            }
            return !HasViolations(pts, exempt, s);
        }

        /// <summary>
        /// Minimum straight-line distance between two points that are <paramref name="arc"/> metres apart along
        /// the lap. Far apart: the minimum separation. Close: the chord of an arc at the minimum corner radius.
        /// </summary>
        static float RequiredDistance(float arc, TrackGenSettings s)
        {
            float r = s.minCornerRadius * RadiusMargin, hairpin = Mathf.PI * r;
            if (arc <= hairpin) return 2f * r * Mathf.Sin(arc / (2f * r));
            // After a hairpin the legs may close in again only gradually (no sharp "keyhole" neck).
            float x = Mathf.Clamp01((arc - hairpin) / HairpinTaper);
            return Mathf.Lerp(Mathf.Max(2f * r, s.MinSeparation), s.MinSeparation, x * x * (3f - 2f * x));
        }

        const float HairpinTaper = 150f;

        /// <summary>Fills cum[i] with the arc length from point 0 to point i; returns the loop length.</summary>
        static float CumulativeArc(List<Vector2> pts, float[] cum)
        {
            int n = pts.Count;
            cum[0] = 0f;
            for (int i = 1; i < n; i++) cum[i] = cum[i - 1] + Vector2.Distance(pts[i - 1], pts[i]);
            return cum[n - 1] + Vector2.Distance(pts[n - 1], pts[0]);
        }

        static float ArcBetween(float[] cum, int i, int j, float total)
        {
            float d = Mathf.Abs(cum[j] - cum[i]);
            return Mathf.Min(d, total - d);
        }
        /// <summary>Corners are relaxed to this much above the minimum radius; the spline through the knots rounds a little tighter.</summary>
        const float RadiusMargin = 1.15f;

        static float MaxRequiredDistance(TrackGenSettings s) => Mathf.Max(s.MinSeparation, 2f * s.minCornerRadius * RadiusMargin);

        static bool HasViolations(List<Vector2> pts, int[] exempt, TrackGenSettings s)
        {
            int n = pts.Count;
            var cum = new float[n];
            float total = CumulativeArc(pts, cum);
            float worst = float.MaxValue;
            for (int i = 0; i < n; i++)
                for (int j = i + 2; j < n; j++)
                {
                    int gap = Polyline.CyclicGap(i, j, n);
                    if (gap < 2) continue;
                    if (exempt != null && IsBridgePair(exempt[i], exempt[j])) continue;
                    float arc = ArcBetween(cum, i, j, total);
                    float ratio = Vector2.Distance(pts[i], pts[j]) / RequiredDistance(arc, s);
                    worst = Mathf.Min(worst, ratio);
                }
            return worst < 0.98f;
        }

        /// <summary>
        /// Per point: bit b (low 16) = on pass A of bridge b, bit b+16 = on pass B of bridge b.
        /// A pair is exempt from separation when one is on pass A and the other on pass B of the same bridge.
        /// </summary>
        static int[] BuildBridgeExemptions(int n, float spacing, List<Bridge> bridges)
        {
            if (bridges.Count == 0) return null;
            var flags = new int[n];
            for (int b = 0; b < bridges.Count && b < 16; b++)
            {
                float zone = bridges[b].topHalf / spacing + 1f;
                for (int i = 0; i < n; i++)
                {
                    if (Polyline.CyclicGap(i, bridges[b].siteA, n) <= zone) flags[i] |= 1 << b;
                    if (Polyline.CyclicGap(i, bridges[b].siteB, n) <= zone) flags[i] |= 1 << (b + 16);
                }
            }
            return flags;
        }

        static bool IsBridgePair(int fi, int fj)
        {
            int aI = fi & 0xFFFF, bI = (fi >> 16) & 0xFFFF;
            int aJ = fj & 0xFFFF, bJ = (fj >> 16) & 0xFFFF;
            return (aI & bJ) != 0 || (bI & aJ) != 0;
        }

        static int RadiusStride(float spacing, float minRadius) => Mathf.Max(1, Mathf.RoundToInt(minRadius * 0.8f / spacing));

        /// <summary>Rounds points whose local radius is below the minimum. Returns true if any were found.</summary>
        static bool EnforceMinRadius(List<Vector2> pts, float minRadius, int passes)
        {
            int n = pts.Count;
            float spacing = Polyline.Length(pts) / n;
            int stride = RadiusStride(spacing, minRadius);
            bool found = false;
            for (int pass = 0; pass < passes; pass++)
            {
                bool any = false;
                for (int i = 0; i < n; i++)
                {
                    float r = Mathf.Min(
                        Polyline.Circumradius(pts[(i - 1 + n) % n], pts[i], pts[(i + 1) % n]),
                        Polyline.Circumradius(pts[(i - stride + n) % n], pts[i], pts[(i + stride) % n]));
                    if (r >= minRadius * 1.02f) continue;
                    any = true;
                    // Pull the point and its immediate neighbours toward their local average.
                    for (int k = -1; k <= 1; k++)
                    {
                        int m = (i + k + n) % n;
                        Vector2 avg = (pts[(m - 1 + n) % n] + pts[(m + 1) % n]) * 0.5f;
                        pts[m] = Vector2.Lerp(pts[m], avg, k == 0 ? 0.5f : 0.25f);
                    }
                }
                found |= any;
                if (!any) break;
            }
            return found;
        }

        // ---------------------------------------------------------------- helpers

        static void Laplacian(List<Vector2> pts, float lambda)
        {
            int n = pts.Count;
            var copy = pts.ToArray();
            for (int i = 0; i < n; i++)
            {
                Vector2 avg = (copy[(i - 1 + n) % n] + copy[(i + 1) % n]) * 0.5f;
                pts[i] = Vector2.Lerp(copy[i], avg, lambda);
            }
        }

        static void NormaliseLength(List<Vector2> pts, float target)
        {
            float len = Polyline.Length(pts);
            if (len <= 0f) return;
            Vector2 c = Polyline.Centroid(pts);
            float k = target / len;
            for (int i = 0; i < pts.Count; i++) pts[i] = (pts[i] - c) * k;
        }

        static List<Vector2> RemoveDuplicates(IReadOnlyList<Vector2> p)
        {
            var list = new List<Vector2>(p.Count);
            foreach (var v in p)
                if (list.Count == 0 || (v - list[list.Count - 1]).sqrMagnitude > 1e-12f) list.Add(v);
            while (list.Count > 1 && (list[0] - list[list.Count - 1]).sqrMagnitude <= 1e-12f) list.RemoveAt(list.Count - 1);
            return list;
        }

        static Vector2 Perp(Vector2 v) => new Vector2(-v.y, v.x);

        /// <summary>Uniform grid for neighbour queries within one cell size.</summary>
        class SpatialHash
        {
            readonly float cell;
            readonly Dictionary<long, List<int>> cells = new Dictionary<long, List<int>>();
            readonly List<int> results = new List<int>();

            public SpatialHash(float cellSize) { cell = cellSize; }

            static long Key(int x, int y) => ((long)x << 32) ^ (uint)y;

            public void Add(Vector2 p, int index)
            {
                long key = Key(Mathf.FloorToInt(p.x / cell), Mathf.FloorToInt(p.y / cell));
                if (!cells.TryGetValue(key, out var list)) cells[key] = list = new List<int>(4);
                list.Add(index);
            }

            public List<int> Query(Vector2 p)
            {
                results.Clear();
                int cx = Mathf.FloorToInt(p.x / cell), cy = Mathf.FloorToInt(p.y / cell);
                for (int dx = -1; dx <= 1; dx++)
                    for (int dy = -1; dy <= 1; dy++)
                        if (cells.TryGetValue(Key(cx + dx, cy + dy), out var list)) results.AddRange(list);
                return results;
            }
        }
    }
}
