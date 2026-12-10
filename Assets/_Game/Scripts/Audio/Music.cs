using UnityEngine;

namespace RubberbandRacing.Audio
{
    /// <summary>
    /// Synthesised music and the dive's whoosh (plan M6k). Pure float generators like <see cref="Sfx"/>:
    /// <list type="bullet">
    /// <item><see cref="LobbyLoopData"/>: a playful, kid's-room loop (marimba tune, music-box sparkles, a soft plucked
    /// bass, a shaker): 8 bars at 104 bpm, seamless (note tails wrap round to the start).</item>
    /// <item><see cref="WhooshData"/>: air rushing past as the camera dives from the rug into the stadium, rising to the
    /// swap, with a few rising music-box notes as the room melts into grass.</item>
    /// </list>
    /// </summary>
    public static class Music
    {
        const int R = Synth.Rate;
        public const float Bpm = 104f;
        public const int Bars = 8;

        static float Hz(int midi) => 440f * Mathf.Pow(2f, (midi - 69) / 12f);

        // Eighth notes per bar (midi, −1 = rest), over C | Am | F | G | C | Am | Dm | G.
        static readonly int[][] Tune =
        {
            new[] { 76, 79, 84, 79, 76, 79, 81, 79 },
            new[] { 81, 84, 88, 84, 81, 79, 76, -1 },
            new[] { 77, 81, 84, 81, 77, 81, 84, 86 },
            new[] { 86, 83, 79, 83, 86, -1, -1, -1 },
            new[] { 76, 79, 84, 88, 86, 84, 79, 76 },
            new[] { 81, 84, 88, 93, 91, 88, 84, 81 },
            new[] { 77, 81, 86, 89, 88, 86, 81, 77 },
            new[] { 79, 83, 86, 91, 89, 86, 83, 79 },
        };
        static readonly int[] Roots = { 48, 45, 41, 43, 48, 45, 50, 43 };
        static readonly int[][] Chords =
        {
            new[] { 60, 64, 67 }, new[] { 57, 60, 64 }, new[] { 53, 57, 60 }, new[] { 55, 59, 62 },
            new[] { 60, 64, 67 }, new[] { 57, 60, 64 }, new[] { 50, 53, 57 }, new[] { 55, 59, 62 },
        };

        public static int SamplesPerBeat => Mathf.RoundToInt(R * 60f / Bpm);
        public static int LoopLength => SamplesPerBeat * 4 * Bars;

        public static float[] LobbyLoopData()
        {
            int spb = SamplesPerBeat, len = LoopLength, eighth = spb / 2;
            var d = new float[len];
            var rng = new System.Random(17);
            for (int bar = 0; bar < Bars; bar++)
            {
                int barStart = bar * spb * 4;
                for (int e = 0; e < 8; e++)
                {
                    int m = Tune[bar][e];
                    if (m < 0) continue;
                    float accent = e == 0 ? 1f : e % 2 == 0 ? 0.8f : 0.62f;
                    // A hint of swing on the off-beats.
                    int at = barStart + e * eighth + (e % 2 == 1 ? eighth / 7 : 0);
                    Add(d, at, Marimba(Hz(m), 0.9f), 0.34f * accent);
                }
                // Music box: the chord's top note two octaves up on beat one, and a little answer on beat four.
                var ch = Chords[bar];
                Add(d, barStart, MusicBox(Hz(ch[2] + 24)), 0.1f);
                Add(d, barStart + spb * 3 + eighth, MusicBox(Hz(ch[1] + 24)), 0.07f);
                // Soft arpeggio of the chord on the off-beats.
                for (int b = 0; b < 4; b++) Add(d, barStart + b * spb + eighth, Marimba(Hz(ch[b % 3]), 0.5f), 0.09f);
                // Bass: root on one, fifth on three, a pickup on the and of four.
                Add(d, barStart, Pluck(Hz(Roots[bar])), 0.42f);
                Add(d, barStart + spb * 2, Pluck(Hz(Roots[bar] + 7)), 0.34f);
                Add(d, barStart + spb * 3 + eighth, Pluck(Hz(Roots[bar] + 12)), 0.2f);
                // Shaker on every eighth, a woodblock tick on two and four.
                for (int e = 0; e < 8; e++) Add(d, barStart + e * eighth, Shaker(rng), e % 2 == 0 ? 0.05f : 0.035f);
                Add(d, barStart + spb, Block(), 0.1f);
                Add(d, barStart + spb * 3, Block(), 0.1f);
            }
            // Soft top end, then level.
            Synth.FilterLoop(d, Synth.Biquad.LowPass(6500f));
            Synth.RemoveDc(d);
            Synth.NormalizeRms(d, 0.13f, 0.9f);
            return d;
        }

        /// <summary>Adds <paramref name="src"/> at <paramref name="at"/>, wrapping past the end (a seamless loop).</summary>
        static void Add(float[] d, int at, float[] src, float gain)
        {
            int n = d.Length;
            for (int i = 0; i < src.Length; i++) d[(at + i) % n] += src[i] * gain;
        }

        // A marimba-like bar: the fundamental and the 4th partial (tuned bars ring at ×4), decaying fast.
        static float[] Marimba(float f, float seconds)
        {
            int len = Mathf.RoundToInt(seconds * R);
            var s = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)R;
                float att = Mathf.Min(1f, t / 0.003f);
                s[i] = att * (Mathf.Sin(2f * Mathf.PI * f * t) * Mathf.Exp(-t * 5f)
                            + 0.35f * Mathf.Sin(2f * Mathf.PI * f * 3.93f * t) * Mathf.Exp(-t * 22f)
                            + 0.08f * Mathf.Sin(2f * Mathf.PI * f * 9.2f * t) * Mathf.Exp(-t * 60f));
            }
            return s;
        }

        // A music-box tine: bright, inharmonic shimmer, long ring.
        static float[] MusicBox(float f)
        {
            int len = Mathf.RoundToInt(1.4f * R);
            var s = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)R;
                s[i] = Mathf.Min(1f, t / 0.002f) * (Mathf.Sin(2f * Mathf.PI * f * t) * Mathf.Exp(-t * 2.6f)
                                                   + 0.25f * Mathf.Sin(2f * Mathf.PI * f * 2.76f * t) * Mathf.Exp(-t * 9f));
            }
            return s;
        }

        // A soft plucked bass.
        static float[] Pluck(float f)
        {
            int len = Mathf.RoundToInt(0.7f * R);
            var s = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)R;
                float env = Mathf.Min(1f, t / 0.006f) * Mathf.Exp(-t * 4.5f);
                s[i] = env * (Mathf.Sin(2f * Mathf.PI * f * t) + 0.25f * Mathf.Sin(4f * Mathf.PI * f * t) * Mathf.Exp(-t * 8f));
            }
            return s;
        }

        static float[] Shaker(System.Random rng)
        {
            int len = Mathf.RoundToInt(0.06f * R);
            var s = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)R;
                s[i] = Synth.Noise(rng) * Mathf.Min(1f, t / 0.008f) * Mathf.Exp(-t * 70f);
            }
            Synth.Filter(s, Synth.Biquad.HighPass(5000f));
            return s;
        }

        static float[] Block()
        {
            int len = Mathf.RoundToInt(0.08f * R);
            var s = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)R;
                s[i] = Mathf.Sin(2f * Mathf.PI * 1250f * t) * Mathf.Exp(-t * 80f) + 0.4f * Mathf.Sin(2f * Mathf.PI * 2100f * t) * Mathf.Exp(-t * 120f);
            }
            return s;
        }

        /// <summary>
        /// The dive (≈3.4 s): filtered noise whose pitch and level rise towards <paramref name="peakAt"/> seconds (the
        /// swap) and fall away after it, plus rising music-box notes as the room melts away.
        /// </summary>
        public static float[] WhooshData(float peakAt = 2.6f)
        {
            float seconds = peakAt + 0.9f;
            int len = Mathf.RoundToInt(seconds * R);
            var d = new float[len];
            var rng = new System.Random(23);
            // State-variable band-pass with a moving centre (a biquad's state would click at each coefficient change).
            float low = 0f, band = 0f;
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)R;
                float u = Mathf.Clamp01(t / peakAt);
                float fc = t < peakAt ? Mathf.Lerp(250f, 2600f, u * u) : Mathf.Lerp(2600f, 500f, Mathf.Clamp01((t - peakAt) / 0.9f));
                float f = 2f * Mathf.Sin(Mathf.PI * fc / R);
                float x = Synth.Noise(rng);
                low += f * band;
                float high = x - low - 0.7f * band;
                band += f * high;
                float env = t < peakAt ? Mathf.Pow(u, 2.2f) : Mathf.Exp(-(t - peakAt) * 5f);
                d[i] = band * env;
            }
            Synth.Normalize(d, 0.5f);
            // Sparkles: a rising arpeggio over the first part of the dive.
            int[] notes = { 72, 76, 79, 84, 88, 91 };
            for (int n = 0; n < notes.Length; n++)
            {
                int at = Mathf.RoundToInt((0.25f + n * 0.26f) * R);
                var s = MusicBox(Hz(notes[n] + 12));
                for (int i = 0; i < s.Length && at + i < len; i++) d[at + i] += s[i] * 0.09f;
            }
            Synth.Fade(d, 64, 2048);
            Synth.Normalize(d, 0.7f);
            return d;
        }
    }
}
