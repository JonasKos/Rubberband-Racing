using UnityEngine;

namespace RubberbandRacing.Audio
{
    /// <summary>
    /// Engine loops for a turbo-hybrid V6 (plan M6b), built like a recorded sample set: one loop per rpm point,
    /// on-load and off-load, crossfaded by rpm and load at runtime with only a small pitch shift each.
    ///
    /// Model: a train of firing impulses (3 per crank revolution) whose strength varies by bank, by cylinder and
    /// randomly per stroke. That variation puts energy at half- and crank-order frequencies, well below the firing
    /// note, which gives the low growl. The pulses (plus a little combustion noise) go through fixed exhaust
    /// resonances and a low-pass that takes off the thin top. Off-load is weaker and duller, with overrun pops.
    /// The loop length is a whole number of engine cycles, so it repeats without a seam.
    /// </summary>
    public static class EngineSynth
    {
        public const int Cylinders = 6;

        public struct Voice
        {
            public float[] exhaustFreqs, exhaustGains, exhaustQs;
            public float lowPass;
            public float noise;
        }

        public static readonly Voice Default = new Voice
        {
            exhaustFreqs = new[] { 120f, 380f, 950f },
            exhaustGains = new[] { 1.3f, 1f, 0.25f },
            exhaustQs = new[] { 1.1f, 1.8f, 2.5f },
            lowPass = 1500f,
            noise = 0.27f,
        };

        /// <summary>Firing frequency (Hz) at an rpm.</summary>
        public static float FiringHz(float rpm) => rpm / 60f * Cylinders / 2f;

        /// <summary>Samples in one 4-stroke cycle (two crank revolutions).</summary>
        public static float CycleSamples(float rpm) => Synth.Rate * 120f / rpm;

        public static float[] Make(float rpm, bool onLoad, int seed, float seconds = 1f) => Make(rpm, onLoad, seed, Default, seconds);

        public static float[] Make(float rpm, bool onLoad, int seed, Voice v, float seconds = 1f)
        {
            float cycle = CycleSamples(rpm);
            int cycles = Mathf.Max(4, Mathf.RoundToInt(seconds * Synth.Rate / cycle));
            int len = Mathf.RoundToInt(cycles * cycle);
            // The real cycle is len / cycles, so pulses wrap exactly at the loop end.
            float step = (float)len / (cycles * Cylinders);
            var rng = new System.Random(seed);

            var cylAmp = new float[Cylinders];
            for (int c = 0; c < Cylinders; c++)
                cylAmp[c] = (c % 2 == 0 ? 1.26f : 0.74f) * (0.84f + 0.32f * (float)rng.NextDouble());

            var exc = new float[len];
            int pulses = cycles * Cylinders;
            int burst = Mathf.Max(8, Mathf.RoundToInt(step * 0.35f));
            for (int k = 0; k < pulses; k++)
            {
                float amp = cylAmp[k % Cylinders] * (0.76f + 0.48f * (float)rng.NextDouble());
                if (!onLoad) amp *= 0.4f;
                float at = k * step + (float)(rng.NextDouble() - 0.5) * step * 0.04f;
                int i0 = Mathf.FloorToInt(at);
                float f = at - i0;
                Add(exc, i0, amp * (1f - f));
                Add(exc, i0 + 1, amp * f);
                // Combustion noise: a short decaying burst after each firing.
                for (int i = 0; i < burst; i++)
                    Add(exc, i0 + i, amp * v.noise * Synth.Noise(rng) * Mathf.Exp(-i / (burst * 0.3f)));
            }
            if (!onLoad)
            {
                // Overrun: unburnt fuel popping in the exhaust.
                int pops = Mathf.RoundToInt(seconds * 7f);
                for (int p = 0; p < pops; p++)
                {
                    int at = rng.Next(len);
                    float a = 0.8f + 1.2f * (float)rng.NextDouble();
                    for (int i = 0; i < 900; i++) Add(exc, at + i, a * Synth.Noise(rng) * Mathf.Exp(-i / 140f));
                }
            }

            var outp = new float[len];
            for (int r = 0; r < v.exhaustFreqs.Length; r++)
            {
                float gain = v.exhaustGains[r] * (!onLoad && r >= 2 ? 0.5f : 1f);
                Synth.Mix(outp, Synth.Resonate(exc, v.exhaustFreqs[r], v.exhaustQs[r], true), gain);
            }
            // A little of the raw pulse body for punch.
            var body = (float[])exc.Clone();
            Synth.FilterLoop(body, Synth.Biquad.LowPass(500f));
            Synth.Mix(outp, body, 0.6f);

            // 24 dB/oct: takes the thin, buzzy top off.
            float lpf = onLoad ? v.lowPass : v.lowPass * 0.65f;
            Synth.FilterLoop(outp, Synth.Biquad.LowPass(lpf));
            Synth.FilterLoop(outp, Synth.Biquad.LowPass(lpf));
            Synth.FilterLoop(outp, Synth.Biquad.HighPass(30f));
            Synth.RemoveDc(outp);
            Synth.NormalizeRms(outp, onLoad ? 0.28f : 0.17f);
            return outp;
        }

        static void Add(float[] d, int i, float v) => d[((i % d.Length) + d.Length) % d.Length] += v;

        /// <summary>
        /// Turbo spool: airy band-passed noise around 1.4 kHz with only a faint tone in it, loopable (1 s).
        /// (M6b feedback: the first version was pure 3.2/4.8 kHz sines, heard as a hidden high squeal.)
        /// </summary>
        public static float[] Turbo(int seed)
        {
            var d = Synth.WhiteNoise(Synth.Rate, seed);
            Synth.FilterLoop(d, Synth.Biquad.BandPass(1400f, 4f));
            Synth.FilterLoop(d, Synth.Biquad.LowPass(2000f));
            Synth.NormalizeRms(d, 0.2f);
            for (int i = 0; i < d.Length; i++) d[i] += 0.04f * Mathf.Sin(2f * Mathf.PI * 1400f * i / Synth.Rate);
            Synth.Normalize(d, 0.6f);
            return d;
        }
    }
}
