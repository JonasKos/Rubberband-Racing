using System.Collections.Generic;
using UnityEngine;

namespace RubberbandRacing.Track
{
    /// <summary>A place where a closed polyline crosses itself (segment indices, segA &lt; segB).</summary>
    public struct Crossing
    {
        public int segA, segB;
        public float tA, tB;
        public Vector2 point;
        /// <summary>Acute angle between the two passes, 0–90°.</summary>
        public float angleDeg;
    }

    /// <summary>Geometry helpers for closed 2D polylines (XZ plane). Pure, allocation-light.</summary>
    public static class Polyline
    {
        public static float Length(IReadOnlyList<Vector2> p)
        {
            float l = 0f;
            for (int i = 0; i < p.Count; i++) l += Vector2.Distance(p[i], p[(i + 1) % p.Count]);
            return l;
        }

        public static Vector2 Centroid(IReadOnlyList<Vector2> p)
        {
            // Arc-length weighted, so uneven point spacing doesn't bias it.
            Vector2 c = Vector2.zero;
            float total = 0f;
            for (int i = 0; i < p.Count; i++)
            {
                Vector2 a = p[i], b = p[(i + 1) % p.Count];
                float l = Vector2.Distance(a, b);
                c += (a + b) * 0.5f * l;
                total += l;
            }
            return total > 0f ? c / total : (p.Count > 0 ? p[0] : Vector2.zero);
        }

        /// <summary>Evenly spaced points along a closed polyline (first point kept).</summary>
        public static List<Vector2> Resample(IReadOnlyList<Vector2> p, int count)
        {
            var result = new List<Vector2>(count);
            int n = p.Count;
            float total = Length(p);
            if (n < 2 || total <= 0f) { for (int i = 0; i < count; i++) result.Add(n > 0 ? p[0] : Vector2.zero); return result; }
            float step = total / count;
            int seg = 0;
            float segStart = 0f, segLen = Vector2.Distance(p[0], p[1 % n]);
            for (int k = 0; k < count; k++)
            {
                float s = k * step;
                while (segStart + segLen < s && seg < n - 1)
                {
                    segStart += segLen;
                    seg++;
                    segLen = Vector2.Distance(p[seg], p[(seg + 1) % n]);
                }
                float t = segLen > 1e-9f ? Mathf.Clamp01((s - segStart) / segLen) : 0f;
                result.Add(Vector2.Lerp(p[seg], p[(seg + 1) % n], t));
            }
            return result;
        }

        /// <summary>Same as <see cref="Resample"/> but for XZ points with a height in y (arc length measured in XZ).</summary>
        public static List<Vector3> Resample(IReadOnlyList<Vector3> p, int count)
        {
            var flat = new List<Vector2>(p.Count);
            foreach (var v in p) flat.Add(new Vector2(v.x, v.z));
            var result = new List<Vector3>(count);
            int n = p.Count;
            float total = Length(flat);
            float step = total / count;
            int seg = 0;
            float segStart = 0f, segLen = Vector2.Distance(flat[0], flat[1 % n]);
            for (int k = 0; k < count; k++)
            {
                float s = k * step;
                while (segStart + segLen < s && seg < n - 1)
                {
                    segStart += segLen;
                    seg++;
                    segLen = Vector2.Distance(flat[seg], flat[(seg + 1) % n]);
                }
                float t = segLen > 1e-9f ? Mathf.Clamp01((s - segStart) / segLen) : 0f;
                result.Add(Vector3.Lerp(p[seg], p[(seg + 1) % n], t));
            }
            return result;
        }

        /// <summary>Radius of the circle through three points (∞ when collinear).</summary>
        public static float Circumradius(Vector2 a, Vector2 b, Vector2 c)
        {
            float ab = Vector2.Distance(a, b), bc = Vector2.Distance(b, c), ca = Vector2.Distance(c, a);
            float cross = Mathf.Abs((b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x));
            if (cross < 1e-9f) return float.PositiveInfinity;
            return ab * bc * ca / (2f * cross);
        }

        /// <summary>Proper intersection of segments p1p2 and q1q2 (touching endpoints don't count).</summary>
        public static bool SegmentIntersection(Vector2 p1, Vector2 p2, Vector2 q1, Vector2 q2, out float t, out float u)
        {
            t = u = 0f;
            Vector2 r = p2 - p1, s = q2 - q1;
            float denom = r.x * s.y - r.y * s.x;
            if (Mathf.Abs(denom) < 1e-12f) return false;
            Vector2 qp = q1 - p1;
            t = (qp.x * s.y - qp.y * s.x) / denom;
            u = (qp.x * r.y - qp.y * r.x) / denom;
            return t > 0f && t < 1f && u > 0f && u < 1f;
        }

        /// <summary>Distance between two indices around a ring of n.</summary>
        public static int CyclicGap(int i, int j, int n)
        {
            int d = Mathf.Abs(i - j) % n;
            return Mathf.Min(d, n - d);
        }

        public static float CyclicGap(float a, float b, float period)
        {
            float d = Mathf.Abs(a - b) % period;
            return Mathf.Min(d, period - d);
        }

        public static List<Crossing> FindCrossings(IReadOnlyList<Vector2> p)
        {
            var list = new List<Crossing>();
            int n = p.Count;
            for (int i = 0; i < n; i++)
            {
                Vector2 a = p[i], b = p[(i + 1) % n];
                float minX = Mathf.Min(a.x, b.x), maxX = Mathf.Max(a.x, b.x);
                float minY = Mathf.Min(a.y, b.y), maxY = Mathf.Max(a.y, b.y);
                for (int j = i + 2; j < n; j++)
                {
                    if (i == 0 && j == n - 1) continue;
                    Vector2 c = p[j], d = p[(j + 1) % n];
                    if (Mathf.Max(c.x, d.x) < minX || Mathf.Min(c.x, d.x) > maxX ||
                        Mathf.Max(c.y, d.y) < minY || Mathf.Min(c.y, d.y) > maxY) continue;
                    if (!SegmentIntersection(a, b, c, d, out float t, out float u)) continue;
                    Vector2 da = (b - a).normalized, dc = (d - c).normalized;
                    float angle = Mathf.Acos(Mathf.Clamp(Mathf.Abs(Vector2.Dot(da, dc)), 0f, 1f)) * Mathf.Rad2Deg;
                    list.Add(new Crossing { segA = i, segB = j, tA = t, tB = u, point = a + (b - a) * t, angleDeg = angle });
                }
            }
            return list;
        }

        /// <summary>
        /// 2-opt move that removes the crossing between segments a and b (a &lt; b): reverses the points
        /// a+1..b, so the edges become (a, b) and (a+1, b+1). The loop stays one closed loop.
        /// </summary>
        public static void UncrossTwoOpt<T>(IList<T> p, int a, int b)
        {
            int i = a + 1, j = b;
            while (i < j)
            {
                (p[i], p[j]) = (p[j], p[i]);
                i++; j--;
            }
        }
    }
}
