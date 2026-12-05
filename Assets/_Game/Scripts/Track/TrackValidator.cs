using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace RubberbandRacing.Track
{
    public enum TrackIssueKind
    {
        TooFewPoints,
        UnresolvedCrossing,
        LengthOutOfRange,
        CornerTooTight,
        NearMiss,
        Overlap,
        LowBridge,
        TooSteep,
        NoStartStraight,
        CrestTooSharp,
    }

    public struct TrackIssue
    {
        public TrackIssueKind kind;
        public string message;
        public Vector3 position;
        public override string ToString() => $"{kind}: {message}";
    }

    public class TrackReport
    {
        public readonly List<TrackIssue> issues = new List<TrackIssue>();
        public int bandCrossings;
        public int untangled;
        /// <summary>Diagnostics: crossings after the initial smoothing and loop growing (always equal to the band's).</summary>
        public int crossingsAfterSmoothing;
        /// <summary>Why the height solve's last attempt failed (when the flat fallback profile was used).</summary>
        public string elevationFailure;
        public int bridges;
        public bool relaxNotConverged;
        /// <summary>A stretch was straightened to make room for the start grid.</summary>
        public bool straightened;
        public float scale;
        public float length;
        public float minRadius = float.PositiveInfinity;
        public float minSeparation = float.PositiveInfinity;
        public float minBridgeClearance = float.PositiveInfinity;
        public float maxGrade;
        public float longestStraight;
        /// <summary>Height range of the road (m) and the relief the field was fitted to.</summary>
        public float relief, reliefTarget;
        /// <summary>Hardest crest as vertical acceleration at the estimated speed (g); 0 if none.</summary>
        public float worstCrestG;
        /// <summary>Tightest dip radius (m).</summary>
        public float minSagRadius = float.PositiveInfinity;
        /// <summary>0 = full relief, 1–2 reduced, 3 bridges only, -1 = flat fallback, -2 = hills off.</summary>
        public int elevationAttempt;
        /// <summary>A straight was held flat so the grid has somewhere to go.</summary>
        public bool flattenedForGrid;
        /// <summary>Valid start stretches in the race direction.</summary>
        public int startStretches;

        public bool IsValid => issues.Count == 0;

        public void Add(TrackIssueKind kind, string message, Vector3 position, float dedupeRadius = 0f)
        {
            if (dedupeRadius > 0f)
                foreach (var i in issues)
                    if (i.kind == kind && (i.position - position).sqrMagnitude < dedupeRadius * dedupeRadius) return;
            issues.Add(new TrackIssue { kind = kind, message = message, position = position });
        }

        public override string ToString()
        {
            var sb = new StringBuilder();
            sb.Append(IsValid ? "VALID" : $"INVALID ({issues.Count} issues)");
            sb.Append($" | {length:0} m, scale {scale:0}x, min R {minRadius:0.0} m, min sep {(float.IsInfinity(minSeparation) ? "-" : minSeparation.ToString("0.0"))} m");
            sb.Append($", bridges {bridges}, untangled {untangled} (band had {bandCrossings} crossings)");
            sb.Append($", longest straight {longestStraight:0} m, max grade {maxGrade * 100f:0.0}%");
            sb.Append($"\n  relief {relief:0.0} m (field {reliefTarget:0} m, attempt {elevationAttempt}), crest {worstCrestG:0.00} g, min dip R {(float.IsInfinity(minSagRadius) ? "-" : minSagRadius.ToString("0"))} m, {startStretches} start stretches");
            if (flattenedForGrid) sb.Append(", flattened for grid");
            if (straightened) sb.Append(", straightened for grid");
            if (relaxNotConverged) sb.Append(", relax not converged");
            foreach (var i in issues) sb.Append("\n  - ").Append(i);
            return sb.ToString();
        }
    }

    /// <summary>Checks the sampled track that will actually be driven. Pure.</summary>
    public static class TrackValidator
    {
        /// <summary>Crests above this (vertical g at the estimated speed) are reported; the shaping aims for ~0.65 g.</summary>
        public const float CrestLimitG = 0.85f;

        public static void Validate(TrackSamples t, TrackGenSettings s, TrackReport r, bool raceReversed = false)
        {
            int n = t.Count;
            r.length = t.length;
            if (t.length < s.minLength || t.length > s.maxLength)
                r.Add(TrackIssueKind.LengthOutOfRange, $"Lap is {t.length:0} m (allowed {s.minLength:0}–{s.maxLength:0}).", Vector3.zero);

            // Corners.
            for (int i = 0; i < n; i++)
            {
                float k = Mathf.Abs(t.curvature[i]);
                float radius = k > 1e-6f ? 1f / k : float.PositiveInfinity;
                if (radius < r.minRadius) r.minRadius = radius;
                if (radius < s.minCornerRadius * 0.8f)
                    r.Add(TrackIssueKind.CornerTooTight, $"Corner radius {radius:0.0} m.", t.positions[i], 60f);
            }

            // Slopes.
            for (int i = 0; i < n; i++)
            {
                Vector3 a = t.positions[i], b = t.positions[(i + 1) % n];
                float run = new Vector2(b.x - a.x, b.z - a.z).magnitude;
                if (run > 1e-3f) r.maxGrade = Mathf.Max(r.maxGrade, Mathf.Abs(b.y - a.y) / run);
            }
            if (r.maxGrade > 0.12f)
                r.Add(TrackIssueKind.TooSteep, $"Max grade {r.maxGrade * 100f:0}%.", Vector3.zero);

            // Crests and dips: vertical curvature over ±10 m against the estimated speed there.
            float minH = float.MaxValue, maxH = float.MinValue;
            foreach (var p in t.positions) { minH = Mathf.Min(minH, p.y); maxH = Mathf.Max(maxH, p.y); }
            r.relief = maxH - minH;
            var flat = new List<Vector2>(n);
            foreach (var p in t.positions) flat.Add(new Vector2(p.x, p.z));
            var speed = SpeedProfile.Estimate(flat, raceReversed, s);
            int vk = Mathf.Max(1, Mathf.RoundToInt(10f / t.spacing));
            float step = vk * t.spacing;
            for (int i = 0; i < n; i++)
            {
                float d2 = (t.positions[(i - vk + n) % n].y - 2f * t.positions[i].y + t.positions[(i + vk) % n].y) / (step * step);
                if (d2 < 0f)
                {
                    float gs = -d2 * speed[i] * speed[i] / 9.81f;
                    r.worstCrestG = Mathf.Max(r.worstCrestG, gs);
                    if (gs > CrestLimitG) r.Add(TrackIssueKind.CrestTooSharp, $"Crest pulls {gs:0.00} g at {speed[i] * 3.6f:0} km/h.", t.positions[i], 80f);
                }
                else if (d2 > 1e-6f) r.minSagRadius = Mathf.Min(r.minSagRadius, 1f / d2);
            }

            // Near misses, overlaps and bridge clearance between non-adjacent sections.
            int neighbourGap = Mathf.CeilToInt(s.NeighbourhoodArc / t.spacing);
            float checkDist = s.MinSeparation;
            float checkSq = checkDist * checkDist;
            for (int i = 0; i < n; i++)
            {
                Vector3 a = t.positions[i];
                for (int j = i + neighbourGap + 1; j < n; j++)
                {
                    if (Polyline.CyclicGap(i, j, n) <= neighbourGap) continue;
                    Vector3 b = t.positions[j];
                    float dx = a.x - b.x, dz = a.z - b.z;
                    float sq = dx * dx + dz * dz;
                    if (sq >= checkSq) continue;
                    float dist = Mathf.Sqrt(sq);
                    float dh = Mathf.Abs(a.y - b.y);
                    if (dh >= s.bridgeClearance * 0.9f)
                    {
                        if (dist < s.trackWidth) r.minBridgeClearance = Mathf.Min(r.minBridgeClearance, dh);
                        continue;
                    }
                    if (dist < r.minSeparation) r.minSeparation = dist;
                    Vector3 mid = (a + b) * 0.5f;
                    if (dist < s.trackWidth)
                    {
                        if (dh > 1f) r.Add(TrackIssueKind.LowBridge, $"Only {dh:0.0} m between crossing roads.", mid, 80f);
                        else r.Add(TrackIssueKind.Overlap, $"Road sections overlap ({dist:0.0} m apart).", mid, 80f);
                    }
                    else if (dist < s.MinSeparation * 0.9f)
                        r.Add(TrackIssueKind.NearMiss, $"Sections only {dist:0.0} m apart.", mid, 80f);
                }
            }

            // A start grid has to fit somewhere.
            r.longestStraight = StartGrid.LongestStraight(t, s);
            var grid = new StartGrid(t, s);
            r.startStretches = grid.Relaxed(raceReversed) ? 0 : grid.Runs(raceReversed).Count;
            // The grid still has a (best-effort) place to start; this reports that it isn't a proper straight.
            if (grid.Relaxed(raceReversed))
                r.Add(TrackIssueKind.NoStartStraight, $"No {s.gridLength:0} m straight for the grid (longest {r.longestStraight:0} m); starting on the best stretch.", Vector3.zero);
        }
    }
}
