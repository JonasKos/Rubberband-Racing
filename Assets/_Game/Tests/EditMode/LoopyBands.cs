using System.Collections.Generic;
using UnityEngine;

namespace RubberbandRacing.Tests
{
    /// <summary>
    /// A deterministic corpus of crazy band shapes for the "loops are never broken" guarantee: loose bands with curls
    /// (small full turns, like a twisted rubber band lands), epicycles (rings of loops) and random harmonics, all
    /// sampled at the real band's 64 nodes and band scale (~0.24 m round).
    /// </summary>
    public static class LoopyBands
    {
        public const int Nodes = 64;

        public static IEnumerable<(string name, List<Vector2> points)> All()
        {
            for (int seed = 0; seed < 40; seed++) yield return ($"curls{seed}", Curls(seed));
            for (int k = 2; k <= 6; k++)
                foreach (float f in new[] { 1.5f, 2.2f })
                    yield return ($"epi{k}_{f:0.0}", Epicycle(k, f / (k + 1)));
            for (int seed = 0; seed < 20; seed++) yield return ($"fourier{seed}", Fourier(seed));
        }

        static float Rand(ref uint s) { unchecked { s = s * 1664525u + 1013904223u; return (s >> 8) / 16777216f; } }

        /// <summary>
        /// A loose closed curve (one turn plus a gentle wobble) with 1–7 curls: each curl adds a full extra turn of the
        /// heading over a short stretch, which draws a small loop. The drift is spread out to close the curve.
        /// </summary>
        public static List<Vector2> Curls(int seed)
        {
            uint s = (uint)(seed * 7919 + 13);
            int curls = 1 + (int)(Rand(ref s) * 7f);
            var centres = new float[curls];
            var widths = new float[curls];
            var signs = new float[curls];
            for (int c = 0; c < curls; c++)
            {
                centres[c] = (c + 0.2f + 0.6f * Rand(ref s)) / curls;
                widths[c] = 0.025f + 0.05f * Rand(ref s);
                // Mostly turning with the band (inner loops), sometimes against it (outer loops).
                signs[c] = Rand(ref s) < 0.75f ? 1f : -1f;
            }
            float wob = 0.6f * Rand(ref s), wobPhase = 6.28f * Rand(ref s);
            int fine = 2048;
            var heading = new float[fine];
            float sum = 0f;
            for (int i = 0; i < fine; i++)
            {
                float u = (float)i / fine;
                float turn = 2f * Mathf.PI * (1f + wob * Mathf.Cos(4f * Mathf.PI * u + wobPhase) * 0.5f);
                for (int c = 0; c < curls; c++)
                {
                    float d = Mathf.DeltaAngle(u * 360f, centres[c] * 360f) / 360f;
                    // A bump whose integral over u is 1 (one full turn).
                    turn += signs[c] * 2f * Mathf.PI * Mathf.Exp(-0.5f * d * d / (widths[c] * widths[c] * 0.1f)) / (widths[c] * Mathf.Sqrt(0.2f * Mathf.PI));
                }
                heading[i] = sum;
                sum += turn / fine;
            }
            // Correct the total turning to a whole number of turns (one plus the curls') so the curve can close.
            float want = 2f * Mathf.PI * (1f + SumSigns(signs));
            for (int i = 0; i < fine; i++) heading[i] += (want - sum) * i / fine;
            var p = new Vector2[fine];
            Vector2 pos = Vector2.zero;
            for (int i = 0; i < fine; i++) { p[i] = pos; pos += new Vector2(Mathf.Cos(heading[i]), Mathf.Sin(heading[i])) / fine; }
            // Close: spread the end gap along the curve.
            Vector2 gap = pos;
            for (int i = 0; i < fine; i++) p[i] -= gap * ((float)i / fine);
            return Resample(p, 0.24f);
        }

        static float SumSigns(float[] s) { float t = 0f; foreach (var v in s) t += v; return t; }

        /// <summary>A circle with a ring of k loops riding on it.</summary>
        public static List<Vector2> Epicycle(int k, float a)
        {
            var p = new Vector2[512];
            for (int i = 0; i < p.Length; i++)
            {
                float t = 2f * Mathf.PI * i / p.Length;
                p[i] = new Vector2(Mathf.Cos(t), Mathf.Sin(t)) + a * new Vector2(Mathf.Cos((k + 1) * t), Mathf.Sin((k + 1) * t));
            }
            return Resample(p, 0.24f);
        }

        /// <summary>Random harmonics up to the 7th, amplitude falling as 1/f.</summary>
        public static List<Vector2> Fourier(int seed)
        {
            uint s = (uint)(seed * 104729 + 7);
            int H = 7;
            var ax = new float[H]; var ay = new float[H]; var px = new float[H]; var py = new float[H];
            for (int h = 1; h < H; h++)
            {
                float amp = 0.9f / h * Rand(ref s);
                ax[h] = amp; ay[h] = amp * (0.5f + Rand(ref s));
                px[h] = 6.28f * Rand(ref s); py[h] = 6.28f * Rand(ref s);
            }
            var p = new Vector2[512];
            for (int i = 0; i < p.Length; i++)
            {
                float t = 2f * Mathf.PI * i / p.Length;
                var v = new Vector2(Mathf.Cos(t), Mathf.Sin(t));
                for (int h = 1; h < H; h++) v += new Vector2(ax[h] * Mathf.Cos(h * t + px[h]), ay[h] * Mathf.Sin(h * t + py[h]));
                p[i] = v;
            }
            return Resample(p, 0.24f);
        }

        /// <summary>64 evenly spaced nodes, scaled to the band's length.</summary>
        static List<Vector2> Resample(Vector2[] p, float length)
        {
            int n = p.Length;
            var cum = new float[n + 1];
            for (int i = 0; i < n; i++) cum[i + 1] = cum[i] + Vector2.Distance(p[i], p[(i + 1) % n]);
            float total = cum[n], k = length / total;
            var o = new List<Vector2>(Nodes);
            int j = 0;
            for (int m = 0; m < Nodes; m++)
            {
                float d = total * m / Nodes;
                while (j < n - 1 && cum[j + 1] < d) j++;
                float f = (d - cum[j]) / Mathf.Max(cum[j + 1] - cum[j], 1e-9f);
                o.Add(Vector2.Lerp(p[j], p[(j + 1) % n], f) * k);
            }
            return o;
        }
    }
}
