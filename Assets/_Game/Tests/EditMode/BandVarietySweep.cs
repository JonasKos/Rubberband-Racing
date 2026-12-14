using NUnit.Framework;
using RubberbandRacing.Band;
using UnityEngine;

namespace RubberbandRacing.Tests
{
    /// <summary>
    /// How often a throw lands as a plain circle/oval. A shape is "boring" when it has no crossing and
    /// almost all of its outline is explained by an ellipse (Fourier harmonics ±1).
    /// </summary>
    public class BandVarietySweep
    {
        /// <summary>Fraction of the outline's Fourier energy beyond the best-fit ellipse (0 = perfect ellipse).</summary>
        public static float NonEllipseEnergy(Vector2[] shape)
        {
            const int n = 128;
            var pts3 = new Vector3[shape.Length];
            for (int i = 0; i < shape.Length; i++) pts3[i] = new Vector3(shape[i].x, shape[i].y, 0f);
            var p = BandSimulation.ResampleClosed(pts3, n);
            double ellipse = 0, rest = 0;
            for (int k = -12; k <= 12; k++)
            {
                if (k == 0) continue;
                double re = 0, im = 0;
                for (int j = 0; j < n; j++)
                {
                    double a = -2.0 * Mathf.PI * k * j / n;
                    double c = System.Math.Cos(a), s = System.Math.Sin(a);
                    re += p[j].x * c - p[j].y * s;
                    im += p[j].x * s + p[j].y * c;
                }
                double e = (re * re + im * im) / ((double)n * n);
                if (k == 1 || k == -1) ellipse += e; else rest += e;
            }
            return (float)(rest / (ellipse + rest));
        }

        public const float BoringThreshold = 0.018f;

        public struct Stats { public float boring, crossing, meanEnergy, meanAspect; }

        public static Stats Measure(int count, int firstSeed = 1000, System.Collections.Generic.List<Vector2[]> shapes = null, System.Action<BandSimSettings> tweak = null)
        {
            var rng = new System.Random(12345);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            int boring = 0, crossing = 0;
            float energySum = 0f, aspectSum = 0f;
            for (int t = 0; t < count; t++)
            {
                float speed = R(1.4f, 5.2f);
                var settings = new BandSimSettings();
                tweak?.Invoke(settings);
                var sim = new BandSimulation(settings);
                sim.Launch(new BandLaunchParams
                {
                    origin = new Vector3(0f, 0.32f, -1.75f),
                    velocity = Quaternion.Euler(-30f, R(-25f, 25f), 0f) * Vector3.forward * speed,
                    spin = R(-20f, 20f),
                    stretch = Mathf.Clamp01(speed / 5.2f),
                    seed = firstSeed + t,
                });
                int maxSteps = Mathf.CeilToInt(15f / sim.Settings.stepDt);
                for (int i = 0; i < maxSteps && !sim.Sleeping; i++) sim.Step();
                var shape = sim.GetFlatShape();
                shapes?.Add(shape);
                int c = BandShape.CountSelfIntersections(shape);
                float e = NonEllipseEnergy(shape);
                if (c > 0) crossing++;
                else if (e < BoringThreshold) boring++;
                energySum += e;
                aspectSum += Aspect(shape);
            }
            return new Stats
            {
                boring = (float)boring / count, crossing = (float)crossing / count,
                meanEnergy = energySum / count, meanAspect = aspectSum / count,
            };
        }

        /// <summary>Draws shapes in an 8-wide grid; logs each one's crossings and non-ellipse energy in grid order.</summary>
        static void SaveSheet(System.Collections.Generic.List<Vector2[]> shapes, string path)
        {
            const int cell = 160, cols = 8;
            int rows = (shapes.Count + cols - 1) / cols;
            var tex = new Texture2D(cell * cols, cell * rows);
            var px = new Color32[tex.width * tex.height];
            for (int i = 0; i < px.Length; i++) px[i] = new Color32(250, 250, 245, 255);
            var sb = new System.Text.StringBuilder("BAND SHEET (row-major):\n");
            for (int s = 0; s < shapes.Count; s++)
            {
                var pts = shapes[s];
                int cx = (s % cols) * cell, cy = (rows - 1 - s / cols) * cell;
                Vector2 min = pts[0], max = pts[0];
                foreach (var p in pts) { min = Vector2.Min(min, p); max = Vector2.Max(max, p); }
                Vector2 mid = (min + max) / 2f;
                float scale = (cell - 20) / 0.16f; // same scale for all: 16 cm across a cell
                bool boring = BandShape.CountSelfIntersections(pts) == 0 && NonEllipseEnergy(pts) < BoringThreshold;
                var col = boring ? new Color32(200, 60, 40, 255) : new Color32(30, 30, 30, 255);
                for (int i = 0; i < pts.Length; i++)
                {
                    Vector2 a = (pts[i] - mid) * scale, b = (pts[(i + 1) % pts.Length] - mid) * scale;
                    for (int k = 0; k <= 40; k++)
                    {
                        Vector2 q = Vector2.Lerp(a, b, k / 40f);
                        int x = cx + cell / 2 + Mathf.RoundToInt(q.x), y = cy + cell / 2 + Mathf.RoundToInt(q.y);
                        for (int dx = 0; dx < 2; dx++) for (int dy = 0; dy < 2; dy++)
                        {
                            int xx = x + dx, yy = y + dy;
                            if (xx >= cx && xx < cx + cell && yy >= cy && yy < cy + cell) px[yy * tex.width + xx] = col;
                        }
                    }
                }
                sb.Append($"{BandShape.CountSelfIntersections(pts)}x/{NonEllipseEnergy(pts):F4}  ");
                if (s % cols == cols - 1) sb.Append("\n");
            }
            tex.SetPixels32(px);
            System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            Debug.Log(sb.ToString());
        }

        static float Aspect(Vector2[] pts)
        {
            Vector2 m = Vector2.zero;
            foreach (var p in pts) m += p;
            m /= pts.Length;
            float xx = 0, xy = 0, yy = 0;
            foreach (var p in pts) { var d = p - m; xx += d.x * d.x; xy += d.x * d.y; yy += d.y * d.y; }
            float tr = xx + yy, det = xx * yy - xy * xy;
            float disc = Mathf.Sqrt(Mathf.Max(0f, tr * tr / 4f - det));
            float l1 = tr / 2f + disc, l2 = Mathf.Max(1e-12f, tr / 2f - disc);
            return Mathf.Sqrt(l1 / l2);
        }

        [Test, Explicit("Sweep: run on demand to tune throw variety")]
        public void LogVariety()
        {
            var shapes = new System.Collections.Generic.List<Vector2[]>();
            var s = Measure(200, 1000, shapes);
            SaveSheet(shapes.GetRange(0, 48), System.IO.Path.Combine(Application.dataPath, "../Logs/BandVariety.png"));
            var calm = Measure(200, 1000, null, st => { st.airChaos = 0f; st.airGust = 0f; });
            Debug.Log($"BAND VARIETY (no air chaos): boring {calm.boring:P0}, crossing {calm.crossing:P0}, mean non-ellipse {calm.meanEnergy:F4}, mean aspect {calm.meanAspect:F2}");
            Debug.Log($"BAND VARIETY: boring {s.boring:P0}, crossing {s.crossing:P0}, mean non-ellipse {s.meanEnergy:F4}, mean aspect {s.meanAspect:F2}");
        }

        [Test]
        public void FewThrowsAreBoringOvals()
        {
            var s = Measure(100, 5000);
            Debug.Log($"band variety (100): boring {s.boring:P0}, crossing {s.crossing:P0}, mean non-ellipse {s.meanEnergy:F4}");
            Assert.Less(s.boring, 0.35f, "too many throws land as a plain circle or oval");
        }
    }
}
