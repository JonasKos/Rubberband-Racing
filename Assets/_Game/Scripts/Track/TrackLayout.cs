using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Splines;

namespace RubberbandRacing.Track
{
    /// <summary>
    /// The processed circuit: closed list of control points (x, height, z) in metres plus width.
    /// This small description is what gets synced; every client builds the spline and meshes from it.
    /// </summary>
    [Serializable]
    public class TrackLayout
    {
        public List<Vector3> controlPoints = new List<Vector3>();
        public float width = 14f;
        /// <summary>Band → track scale factor actually used (track metres per band metre).</summary>
        public float scale;
        /// <summary>Band-space point (XZ) that maps to the track origin.</summary>
        public Vector2 bandCentroid;
        /// <summary>The seeded height field the road was shaped from; the ground follows it away from the road.</summary>
        public HeightField field = HeightField.Flat;

        public Spline BuildSpline()
        {
            var knots = new List<float3>(controlPoints.Count);
            foreach (var p in controlPoints) knots.Add(p);
            return new Spline(knots, TangentMode.AutoSmooth, closed: true);
        }

        public TrackSamples BuildSamples(float spacing = 2f) => TrackSamples.FromSpline(BuildSpline(), spacing);

        /// <summary>Band-space XZ point → track world position on the ground (before relaxation changed the shape).</summary>
        public Vector3 BandToTrack(Vector2 band)
        {
            Vector2 p = (band - bandCentroid) * scale;
            return new Vector3(p.x, 0f, p.y);
        }
    }

    /// <summary>
    /// The track centreline sampled at an even spacing, with frames and curvature. All track-space queries
    /// (start pick, grid, validation, meshes, later progress along the lap) run on this.
    /// </summary>
    public class TrackSamples
    {
        public Vector3[] positions;
        /// <summary>Unit tangent in the lap's native direction (includes slope).</summary>
        public Vector3[] tangents;
        /// <summary>Horizontal unit vector to the right of the native direction.</summary>
        public Vector3[] rights;
        /// <summary>Signed horizontal curvature (1/m), positive = turning right.</summary>
        public float[] curvature;
        public float spacing;
        public float length;

        public int Count => positions.Length;

        public float MinHeight
        {
            get
            {
                float m = float.MaxValue;
                foreach (var p in positions) m = Mathf.Min(m, p.y);
                return m;
            }
        }

        public static TrackSamples FromSpline(Spline spline, float spacing)
        {
            // Curve by curve (~0.5 m apart), then resampled by arc length. Not spline.GetLength/EvaluatePosition: their
            // length tables use a Temp native allocation, which fails off the main thread (generation runs on a worker, M6l).
            int curves = spline.Closed ? spline.Count : spline.Count - 1;
            var pts = new List<Vector3>();
            for (int c = 0; c < curves; c++)
            {
                var curve = spline.GetCurve(c);
                int steps = Mathf.Max(2, Mathf.CeilToInt(CurveUtility.ApproximateLength(curve) / 0.5f));
                for (int i = 0; i < steps; i++) pts.Add((Vector3)CurveUtility.EvaluatePosition(curve, (float)i / steps));
            }
            if (!spline.Closed && curves > 0) pts.Add((Vector3)CurveUtility.EvaluatePosition(spline.GetCurve(curves - 1), 1f));
            return FromPolyline(pts, spacing);
        }

        public static TrackSamples FromPolyline(IReadOnlyList<Vector3> closed, float spacing)
        {
            var flat = new List<Vector2>(closed.Count);
            foreach (var p in closed) flat.Add(new Vector2(p.x, p.z));
            float len = Polyline.Length(flat);
            int n = Mathf.Max(8, Mathf.RoundToInt(len / spacing));
            var pts = Polyline.Resample(closed, n);

            var s = new TrackSamples
            {
                positions = pts.ToArray(),
                tangents = new Vector3[n],
                rights = new Vector3[n],
                curvature = new float[n],
                spacing = len / n,
                length = len,
            };
            for (int i = 0; i < n; i++)
            {
                Vector3 prev = pts[(i - 1 + n) % n], next = pts[(i + 1) % n];
                Vector3 t = (next - prev).normalized;
                s.tangents[i] = t;
                Vector3 flatT = new Vector3(t.x, 0f, t.z).normalized;
                s.rights[i] = new Vector3(flatT.z, 0f, -flatT.x);
            }
            // Curvature from the circle through points ±stride apart (stride ≈ 6 m smooths sampling noise).
            int stride = Mathf.Max(1, Mathf.RoundToInt(6f / s.spacing));
            for (int i = 0; i < n; i++)
            {
                Vector3 a = pts[(i - stride + n) % n], b = pts[i], c = pts[(i + stride) % n];
                Vector2 a2 = new Vector2(a.x, a.z), b2 = new Vector2(b.x, b.z), c2 = new Vector2(c.x, c.z);
                float r = Polyline.Circumradius(a2, b2, c2);
                float cross = (b2.x - a2.x) * (c2.y - b2.y) - (b2.y - a2.y) * (c2.x - b2.x);
                // In XZ with x right / z forward, a clockwise (right) turn has negative cross.
                s.curvature[i] = float.IsInfinity(r) ? 0f : (cross < 0f ? 1f : -1f) / r;
            }
            return s;
        }

        public float Wrap(float d)
        {
            d %= length;
            return d < 0f ? d + length : d;
        }

        public int IndexAt(float distance) => Mathf.FloorToInt(Wrap(distance) / spacing) % Count;

        /// <summary>Interpolated centreline frame at a distance along the lap (native direction).</summary>
        public void Evaluate(float distance, out Vector3 position, out Vector3 tangent, out Vector3 right)
        {
            float d = Wrap(distance) / spacing;
            int i = Mathf.FloorToInt(d) % Count, j = (i + 1) % Count;
            float f = d - Mathf.Floor(d);
            position = Vector3.Lerp(positions[i], positions[j], f);
            tangent = Vector3.Slerp(tangents[i], tangents[j], f).normalized;
            right = Vector3.Slerp(rights[i], rights[j], f).normalized;
        }

        /// <summary>Distance along the lap of the centreline point nearest (in XZ) to a world point.</summary>
        public float NearestDistance(Vector3 world, out float lateral)
        {
            int n = Count, best = 0;
            float bestSq = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                float dx = positions[i].x - world.x, dz = positions[i].z - world.z;
                float sq = dx * dx + dz * dz;
                if (sq < bestSq) { bestSq = sq; best = i; }
            }
            // Refine on the two adjacent segments.
            float bestD = best * spacing;
            bestSq = float.MaxValue;
            lateral = 0f;
            for (int k = -1; k <= 0; k++)
            {
                int a = (best + k + n) % n, b = (a + 1) % n;
                Vector2 pa = new Vector2(positions[a].x, positions[a].z), pb = new Vector2(positions[b].x, positions[b].z);
                Vector2 w = new Vector2(world.x, world.z), ab = pb - pa;
                float t = Mathf.Clamp01(Vector2.Dot(w - pa, ab) / Mathf.Max(ab.sqrMagnitude, 1e-9f));
                Vector2 q = pa + ab * t;
                float sq = (w - q).sqrMagnitude;
                if (sq < bestSq)
                {
                    bestSq = sq;
                    bestD = (a + t) * spacing;
                    Vector3 r = rights[a];
                    lateral = Vector2.Dot(w - q, new Vector2(r.x, r.z));
                }
            }
            return Wrap(bestD);
        }
    }
}
