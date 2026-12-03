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
            if (straightened) sb.Append(", straightened for grid");
            if (relaxNotConverged) sb.Append(", relax not converged");
            foreach (var i in issues) sb.Append("\n  - ").Append(i);
            return sb.ToString();
        }
    }

    /// <summary>Checks the sampled track that will actually be driven. Pure.</summary>
    public static class TrackValidator
    {
        public static void Validate(TrackSamples t, TrackGenSettings s, TrackReport r)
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
            if (StartGrid.FallbackStart(t, s, false) < 0f && StartGrid.FallbackStart(t, s, true) < 0f)
                r.Add(TrackIssueKind.NoStartStraight, $"No {s.gridLength:0} m straight for the grid (longest {r.longestStraight:0} m).", Vector3.zero);
        }
    }
}
