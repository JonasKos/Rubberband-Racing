using UnityEngine;

namespace RubberbandRacing.Audio
{
    /// <summary>
    /// Small DSP toolbox for the procedurally synthesised sounds (no audio assets yet). Pure: works on float arrays,
    /// so the generators can be EditMode-tested. Loops are filtered circularly (two passes, keep the second), so
    /// filter state carries over the seam and the loop has no click.
    /// </summary>
    public static class Synth
    {
        public const int Rate = 44100;

        /// <summary>RBJ biquad (direct form I).</summary>
        public struct Biquad
        {
            float b0, b1, b2, a1, a2, x1, x2, y1, y2;

            static Biquad Make(float b0, float b1, float b2, float a0, float a1, float a2) => new Biquad
            {
                b0 = b0 / a0, b1 = b1 / a0, b2 = b2 / a0, a1 = a1 / a0, a2 = a2 / a0,
            };

            public static Biquad LowPass(float freq, float q = 0.707f)
            {
                float w = 2f * Mathf.PI * Mathf.Min(freq, Rate * 0.45f) / Rate, c = Mathf.Cos(w), al = Mathf.Sin(w) / (2f * q);
                return Make((1f - c) / 2f, 1f - c, (1f - c) / 2f, 1f + al, -2f * c, 1f - al);
            }

            public static Biquad HighPass(float freq, float q = 0.707f)
            {
                float w = 2f * Mathf.PI * freq / Rate, c = Mathf.Cos(w), al = Mathf.Sin(w) / (2f * q);
                return Make((1f + c) / 2f, -(1f + c), (1f + c) / 2f, 1f + al, -2f * c, 1f - al);
            }

            /// <summary>Band-pass with 0 dB peak gain.</summary>
            public static Biquad BandPass(float freq, float q)
            {
                float w = 2f * Mathf.PI * freq / Rate, c = Mathf.Cos(w), al = Mathf.Sin(w) / (2f * q);
                return Make(al, 0f, -al, 1f + al, -2f * c, 1f - al);
            }

            public float Process(float x)
            {
                float y = b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
                x2 = x1; x1 = x; y2 = y1; y1 = y;
                return y;
            }
        }

        /// <summary>Filters a loop in place, circularly (state from the end carries into the start).</summary>
        public static void FilterLoop(float[] d, Biquad f)
        {
            for (int i = 0; i < d.Length; i++) f.Process(d[i]);
            for (int i = 0; i < d.Length; i++) d[i] = f.Process(d[i]);
        }

        /// <summary>Filters a one-shot in place (starts from silence).</summary>
        public static void Filter(float[] d, Biquad f)
        {
            for (int i = 0; i < d.Length; i++) d[i] = f.Process(d[i]);
        }

        public static float[] Resonate(float[] src, float freq, float q, bool loop)
        {
            var d = (float[])src.Clone();
            if (loop) FilterLoop(d, Biquad.BandPass(freq, q));
            else Filter(d, Biquad.BandPass(freq, q));
            return d;
        }

        public static void Mix(float[] dst, float[] src, float gain)
        {
            for (int i = 0; i < dst.Length; i++) dst[i] += src[i] * gain;
        }

        public static float Noise(System.Random rng) => (float)rng.NextDouble() * 2f - 1f;

        public static float[] WhiteNoise(int len, int seed)
        {
            var rng = new System.Random(seed);
            var d = new float[len];
            for (int i = 0; i < len; i++) d[i] = Noise(rng);
            return d;
        }

        public static void RemoveDc(float[] d)
        {
            double m = 0d;
            foreach (var v in d) m += v;
            float mean = (float)(m / d.Length);
            for (int i = 0; i < d.Length; i++) d[i] -= mean;
        }

        public static void Normalize(float[] d, float peak)
        {
            float m = 1e-6f;
            foreach (var v in d) m = Mathf.Max(m, Mathf.Abs(v));
            for (int i = 0; i < d.Length; i++) d[i] *= peak / m;
        }

        /// <summary>Scales to a target RMS level, then soft-clips (tanh) so peaks (pops) can't dominate the level.</summary>
        public static void NormalizeRms(float[] d, float rms, float ceiling = 0.95f)
        {
            float k = rms / Mathf.Max(Rms(d), 1e-6f);
            for (int i = 0; i < d.Length; i++) d[i] = ceiling * (float)System.Math.Tanh(d[i] * k / ceiling);
        }

        public static float Rms(float[] d, int from = 0, int count = -1)
        {
            if (count < 0) count = d.Length - from;
            double s = 0d;
            for (int i = from; i < from + count; i++) s += d[i] * d[i];
            return Mathf.Sqrt((float)(s / Mathf.Max(1, count)));
        }

        /// <summary>Short linear fade in/out so one-shots never click.</summary>
        public static void Fade(float[] d, int fadeIn = 64, int fadeOut = 256)
        {
            for (int i = 0; i < fadeIn && i < d.Length; i++) d[i] *= i / (float)fadeIn;
            for (int i = 0; i < fadeOut && i < d.Length; i++) d[d.Length - 1 - i] *= i / (float)fadeOut;
        }

        public static AudioClip ToClip(string name, float[] data)
        {
            var c = AudioClip.Create(name, data.Length, 1, Rate, false);
            c.SetData(data, 0);
            return c;
        }

        /// <summary>A decaying tone (sine + a few harmonics), for UI and race beeps.</summary>
        public static float[] Tone(float seconds, float freq, float decay, float h2 = 0.3f, float h3 = 0.1f, float attack = 0.004f)
        {
            int len = Mathf.RoundToInt(seconds * Rate);
            var d = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)Rate;
                float env = Mathf.Min(1f, t / attack) * Mathf.Exp(-t * decay);
                float p = 2f * Mathf.PI * freq * t;
                d[i] = env * (Mathf.Sin(p) + h2 * Mathf.Sin(2f * p) + h3 * Mathf.Sin(3f * p));
            }
            Fade(d);
            Normalize(d, 0.8f);
            return d;
        }

        /// <summary>Concatenates sounds with a start offset each (seconds), summing overlaps.</summary>
        public static float[] Sequence(params (float at, float[] sound)[] parts)
        {
            int len = 0;
            foreach (var (at, s) in parts) len = Mathf.Max(len, Mathf.RoundToInt(at * Rate) + s.Length);
            var d = new float[len];
            foreach (var (at, s) in parts)
            {
                int o = Mathf.RoundToInt(at * Rate);
                for (int i = 0; i < s.Length; i++) d[o + i] += s[i];
            }
            return d;
        }

        /// <summary>16-bit mono WAV bytes (for auditioning generated sounds outside Unity).</summary>
        public static byte[] ToWav(float[] d)
        {
            using var ms = new System.IO.MemoryStream();
            using var w = new System.IO.BinaryWriter(ms);
            w.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
            w.Write(36 + d.Length * 2);
            w.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));
            w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16);
            w.Write(System.Text.Encoding.ASCII.GetBytes("data"));
            w.Write(d.Length * 2);
            foreach (var v in d) w.Write((short)Mathf.Clamp(Mathf.RoundToInt(v * 32767f), -32768, 32767));
            return ms.ToArray();
        }
    }
}
