using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace RubberbandRacing.Audio
{
    /// <summary>
    /// The synthesised sound library (plan M6b), built once on first use. The float generators are public and pure
    /// so they can be tested and exported; the clips are cached. Recorded assets can later replace any of these
    /// without touching the players of the sounds.
    /// </summary>
    public static class Sfx
    {
        const int R = Synth.Rate;

        // ── Car ──────────────────────────────────────────────────────────────────────────────

        /// <summary>Tyre scrub: rough band-passed noise (the tyre working at the limit, before a full squeal).</summary>
        public static float[] ScrubData()
        {
            var d = Synth.WhiteNoise(R, 51);
            var rng = new System.Random(52);
            Synth.FilterLoop(d, Synth.Biquad.BandPass(1100f, 0.9f));
            // Grainy amplitude: the rubber grabbing and letting go.
            float g = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                g += (Synth.Noise(rng) - g) * 0.004f;
                d[i] *= 0.6f + 2.5f * Mathf.Abs(g);
            }
            Synth.Normalize(d, 0.7f);
            return d;
        }

        /// <summary>Full slide squeal: a wobbling ~700 Hz tone with harmonics, plus hiss. Whole-hertz loop.</summary>
        public static float[] SquealData()
        {
            var d = new float[R];
            var rng = new System.Random(21);
            double phase = 0d;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)R;
                float f = 700f + 50f * Mathf.Sin(2f * Mathf.PI * 6f * t) + 25f * Mathf.Sin(2f * Mathf.PI * 11f * t + 2f);
                phase += 2d * Mathf.PI * f / R;
                float am = 0.75f + 0.25f * Mathf.Sin(2f * Mathf.PI * 19f * t);
                d[i] = am * (Mathf.Sin((float)phase) + 0.3f * Mathf.Sin(2f * (float)phase + 0.5f) + 0.12f * Mathf.Sin(3f * (float)phase))
                       + 0.15f * Synth.Noise(rng);
            }
            Synth.FilterLoop(d, Synth.Biquad.LowPass(3500f));
            Synth.Normalize(d, 0.65f);
            return d;
        }

        /// <summary>Grass: low brown noise with random thumps.</summary>
        public static float[] GrassData()
        {
            var d = Synth.WhiteNoise(R, 31);
            Synth.FilterLoop(d, Synth.Biquad.LowPass(220f));
            var rng = new System.Random(32);
            for (int k = 0; k < 40; k++)
            {
                int at = rng.Next(d.Length - 1500);
                float a = 0.3f * (float)rng.NextDouble();
                for (int i = 0; i < 1500; i++) d[at + i] += a * Mathf.Sin(i * 0.02f) * Mathf.Exp(-i / 300f);
            }
            Synth.Normalize(d, 0.7f);
            return d;
        }

        /// <summary>
        /// Gravel (M6f): a dense crunch of small stone clicks over a low rumble, 2 s long so the clicks don't
        /// repeat audibly. Darker than a hiss: clicks are band-limited to ~2.4 kHz.
        /// </summary>
        public static float[] GravelData()
        {
            int len = 2 * R;
            var d = Synth.WhiteNoise(len, 71);
            Synth.FilterLoop(d, Synth.Biquad.LowPass(300f));
            for (int i = 0; i < len; i++) d[i] *= 0.6f;
            var rng = new System.Random(72);
            var clicks = new float[len];
            for (int k = 0; k < 900; k++)
            {
                int at = rng.Next(len);
                float a = 0.2f + 0.8f * (float)rng.NextDouble();
                int dur = 60 + rng.Next(160);
                for (int i = 0; i < dur; i++) clicks[(at + i) % len] += a * Synth.Noise(rng) * Mathf.Exp(-i / (dur * 0.25f));
            }
            Synth.FilterLoop(clicks, Synth.Biquad.LowPass(2400f));
            Synth.FilterLoop(clicks, Synth.Biquad.HighPass(350f));
            for (int i = 0; i < len; i++) d[i] += 0.5f * clicks[i];
            Synth.Normalize(d, 0.7f);
            return d;
        }

        /// <summary>Kerb rumble: a hard buzz of thumps at 25 Hz (pitched by speed at runtime).</summary>
        public static float[] KerbData()
        {
            var d = new float[R];
            var rng = new System.Random(61);
            int period = R / 25;
            for (int start = 0; start < d.Length; start += period)
                for (int i = 0; i < period && start + i < d.Length; i++)
                {
                    float env = Mathf.Exp(-i / 260f);
                    d[start + i] += env * (Mathf.Sin(2f * Mathf.PI * 90f * i / R) + 0.4f * Synth.Noise(rng));
                }
            Synth.FilterLoop(d, Synth.Biquad.LowPass(900f));
            Synth.Normalize(d, 0.8f);
            return d;
        }

        /// <summary>
        /// A long, smooth noise bed (for air rush and ambience): dark filtered noise with slow, irregular gusts.
        /// Long loops and non-rhythmic modulation on purpose. M6b feedback: a 1 s loop with a 2 Hz swell read as
        /// "something rubbing on a carpet". Gust sines have a whole number of cycles per loop, so the seam is clean.
        /// </summary>
        public static float[] NoiseBed(float seconds, float lowPass, float highPass, float gustDepth, int seed)
        {
            int len = Mathf.RoundToInt(seconds * R);
            var d = Synth.WhiteNoise(len, seed);
            Synth.FilterLoop(d, Synth.Biquad.LowPass(lowPass));
            Synth.FilterLoop(d, Synth.Biquad.LowPass(lowPass));
            Synth.FilterLoop(d, Synth.Biquad.HighPass(highPass));
            var rng = new System.Random(seed + 1);
            var ph = new float[3];
            for (int k = 0; k < 3; k++) ph[k] = (float)rng.NextDouble() * 2f * Mathf.PI;
            for (int i = 0; i < len; i++)
            {
                float u = 2f * Mathf.PI * i / len;
                float g = (Mathf.Sin(u + ph[0]) + 0.6f * Mathf.Sin(2f * u + ph[1]) + 0.35f * Mathf.Sin(3f * u + ph[2])) / 1.95f;
                d[i] *= 1f + gustDepth * g;
            }
            Synth.NormalizeRms(d, 0.18f, 0.6f);
            return d;
        }

        /// <summary>Air rush around the car: smooth, dark, 6 s loop.</summary>
        public static float[] WindData() => NoiseBed(6f, 900f, 90f, 0.2f, 41);

        /// <summary>Outdoor breeze at the circuit: darker and with slower gusts, 8 s loop.</summary>
        public static float[] BreezeData() => NoiseBed(8f, 450f, 60f, 0.35f, 43);

        /// <summary>Metal/carbon scrape along a wall: gritty high noise with resonances.</summary>
        public static float[] ScrapeData()
        {
            var n = Synth.WhiteNoise(R, 71);
            var d = new float[R];
            Synth.Mix(d, Synth.Resonate(n, 1800f, 6f, true), 1f);
            Synth.Mix(d, Synth.Resonate(n, 3100f, 8f, true), 0.7f);
            Synth.Mix(d, Synth.Resonate(n, 600f, 2f, true), 0.6f);
            var rng = new System.Random(72);
            float g = 0f;
            for (int i = 0; i < d.Length; i++) { g += (Synth.Noise(rng) - g) * 0.01f; d[i] *= 0.4f + 3f * Mathf.Abs(g); }
            Synth.Normalize(d, 0.7f);
            return d;
        }

        /// <summary>Upshift ignition cut / downshift: a few sharp exhaust pops.</summary>
        public static float[] CrackleData(int seed)
        {
            var d = new float[(int)(R * 0.25f)];
            var rng = new System.Random(seed);
            int pops = 2 + rng.Next(3);
            for (int p = 0; p < pops; p++)
            {
                // A strong first pulse under the flame, followed by quieter, uneven afterfires.
                int at = 230 + p * R / 21 + rng.Next(370);
                float a = Mathf.Pow(0.62f, p);
                float f = 115f + 40f * (float)rng.NextDouble();
                for (int i = 0; i < 3000; i++)
                {
                    float t = i / (float)R;
                    float body = Mathf.Sin(2f * Mathf.PI * (f * t + 0.45f * (1f - Mathf.Exp(-t * 120f))));
                    d[at + i] += a * (0.5f * body * Mathf.Exp(-t * 95f) + Synth.Noise(rng) * Mathf.Exp(-t * 165f));
                }
            }
            Synth.Filter(d, Synth.Biquad.LowPass(2500f));
            Synth.Fade(d);
            Synth.Normalize(d, 0.9f);
            return d;
        }

        /// <summary>Turbo blow-off when lifting from boost: a falling hiss.</summary>
        public static float[] BlowOffData()
        {
            int len = (int)(R * 0.45f);
            var d = Synth.WhiteNoise(len, 81);
            var f = Synth.Biquad.BandPass(1750f, 0.85f);
            for (int i = 0; i < len; i++) d[i] = f.Process(d[i]) * Mathf.Exp(-i / (R * 0.12f)) * Mathf.Min(1f, i / 200f);
            Synth.Fade(d);
            Synth.Normalize(d, 0.6f);
            return d;
        }

        /// <summary>Light hit: a dull thud.</summary>
        public static float[] ThudData()
        {
            int len = (int)(R * 0.3f);
            var d = new float[len];
            var rng = new System.Random(91);
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)R;
                d[i] = Mathf.Sin(2f * Mathf.PI * (70f + 60f * Mathf.Exp(-t * 30f)) * t) * Mathf.Exp(-t * 18f)
                       + 0.5f * Synth.Noise(rng) * Mathf.Exp(-t * 60f);
            }
            Synth.Filter(d, Synth.Biquad.LowPass(1200f));
            Synth.Fade(d, 8);
            Synth.Normalize(d, 0.9f);
            return d;
        }

        /// <summary>Heavy hit: thud + crunchy noise bursts + carbon/metal rings.</summary>
        public static float[] CrunchData()
        {
            int len = (int)(R * 0.7f);
            var d = ThudData();
            System.Array.Resize(ref d, len);
            var rng = new System.Random(92);
            var crunch = new float[len];
            for (int b = 0; b < 6; b++)
            {
                int at = (int)(rng.NextDouble() * R * 0.12);
                float a = 0.4f + 0.6f * (float)rng.NextDouble();
                for (int i = 0; i < 4000 && at + i < len; i++) crunch[at + i] += a * Synth.Noise(rng) * Mathf.Exp(-i / 700f);
            }
            Synth.Mix(d, Synth.Resonate(crunch, 2400f, 4f, false), 1.2f);
            Synth.Mix(d, Synth.Resonate(crunch, 900f, 3f, false), 1f);
            Synth.Mix(d, Synth.Resonate(crunch, 5200f, 10f, false), 0.6f);
            Synth.Fade(d, 8, 2000);
            Synth.Normalize(d, 0.95f);
            return d;
        }

        // ── Race signals and UI ──────────────────────────────────────────────────────────────

        public static float[] LightBeepData() => Synth.Tone(0.35f, 660f, 7f, 0.25f, 0.15f);

        public static float[] LightsOutData()
        {
            var tone = Synth.Tone(0.9f, 330f, 3.5f, 0.5f, 0.2f);
            var low = Synth.Tone(0.9f, 110f, 3f, 0.3f, 0f);
            var d = Synth.Sequence((0f, tone), (0f, low));
            Synth.Normalize(d, 0.9f);
            return d;
        }

        public static float[] TickData(bool final) => final ? Synth.Tone(0.25f, 1320f, 14f, 0.2f, 0f) : Synth.Tone(0.12f, 1000f, 40f, 0.1f, 0f);

        public static float[] HoverData() => Scale(Synth.Tone(0.05f, 2200f, 90f, 0f, 0f), 0.4f);

        public static float[] ClickData()
        {
            var d = Synth.Sequence((0f, Synth.Tone(0.08f, 520f, 45f, 0.4f, 0f)), (0.005f, Synth.Tone(0.06f, 1040f, 60f, 0f, 0f)));
            Synth.Normalize(d, 0.7f);
            return d;
        }

        /// <summary>Vote cast: a round "bloop" sweeping up.</summary>
        public static float[] VoteData()
        {
            int len = (int)(R * 0.18f);
            var d = new float[len];
            double ph = 0d;
            for (int i = 0; i < len; i++)
            {
                float u = i / (float)len;
                ph += 2d * Mathf.PI * Mathf.Lerp(300f, 900f, u * u) / R;
                d[i] = Mathf.Sin((float)ph) * Mathf.Sin(Mathf.PI * u);
            }
            Synth.Normalize(d, 0.7f);
            return d;
        }

        public static float[] Chime(params float[] notes)
        {
            var parts = new (float, float[])[notes.Length];
            for (int i = 0; i < notes.Length; i++) parts[i] = (i * 0.09f, Synth.Tone(0.5f, notes[i], 6f, 0.2f, 0.05f));
            var d = Synth.Sequence(parts);
            Synth.Normalize(d, 0.6f);
            return d;
        }

        // ── Ambience ─────────────────────────────────────────────────────────────────────────

        /// <summary>Room tone: very soft, dark noise (6 s loop).</summary>
        public static float[] RoomToneData() => NoiseBed(6f, 250f, 40f, 0.1f, 101);

        /// <summary>
        /// A stadium crowd (M6i): many voice-band noise groups, each with its own syllable-like chatter envelope at
        /// 3–7 Hz, so it murmurs rather than hisses. 8 s loop (the envelopes wrap with whole steps per loop).
        /// </summary>
        public static float[] CrowdData()
        {
            int len = Mathf.RoundToInt(8f * R);
            var d = new float[len];
            var rng = new System.Random(77);
            for (int v = 0; v < 18; v++)
            {
                var n = Synth.WhiteNoise(len, 300 + v);
                float centre = 320f + 1300f * (float)rng.NextDouble();
                Synth.FilterLoop(n, Synth.Biquad.BandPass(centre, 1.4f));
                Synth.FilterLoop(n, Synth.Biquad.LowPass(3200f));
                int steps = Mathf.RoundToInt(8f * (3f + 4f * (float)rng.NextDouble()));
                var lv = new float[steps];
                for (int k = 0; k < steps; k++) lv[k] = (float)rng.NextDouble();
                for (int i = 0; i < len; i++)
                {
                    float p = (float)i / len * steps;
                    int k0 = (int)p % steps, k1 = (k0 + 1) % steps;
                    float f = p - Mathf.Floor(p);
                    f = f * f * (3f - 2f * f);
                    float env = Mathf.Lerp(lv[k0], lv[k1], f);
                    d[i] += n[i] * (0.25f + env * env);
                }
            }
            Synth.FilterLoop(d, Synth.Biquad.HighPass(160f));
            Synth.NormalizeRms(d, 0.18f, 0.6f);
            return d;
        }

        /// <summary>A bird phrase: a few fast FM chirps (each seed is a different call).</summary>
        public static float[] BirdData(int seed)
        {
            var rng = new System.Random(seed);
            int notes = 2 + rng.Next(5);
            float baseF = 2600f + 1800f * (float)rng.NextDouble();
            float gap = 0.06f + 0.08f * (float)rng.NextDouble();
            float noteLen = 0.05f + 0.07f * (float)rng.NextDouble();
            bool down = rng.Next(2) == 0;
            var parts = new (float, float[])[notes];
            for (int n = 0; n < notes; n++)
            {
                int len = (int)(noteLen * R);
                var c = new float[len];
                double ph = 0d;
                float f0 = baseF * (1f + 0.1f * (float)rng.NextDouble());
                for (int i = 0; i < len; i++)
                {
                    float u = i / (float)len;
                    float f = f0 * (down ? 1.3f - 0.5f * u : 0.8f + 0.5f * u) + 300f * Mathf.Sin(2f * Mathf.PI * 40f * i / R);
                    ph += 2d * Mathf.PI * f / R;
                    c[i] = Mathf.Sin((float)ph) * Mathf.Sin(Mathf.PI * u);
                }
                parts[n] = (n * (noteLen + gap), c);
            }
            var d = Synth.Sequence(parts);
            Synth.Normalize(d, 0.5f);
            return d;
        }

        static float[] Scale(float[] d, float k) { for (int i = 0; i < d.Length; i++) d[i] *= k; return d; }

        // ── Cached clips ─────────────────────────────────────────────────────────────────────
        static AudioClip s_gravel, s_scrub, s_squeal, s_grass, s_kerb, s_wind, s_breeze, s_scrape, s_blowOff, s_thud, s_crunch, s_turbo,
            s_beep, s_out, s_tick, s_tickFinal, s_hover, s_click, s_vote, s_up, s_down, s_finish, s_room, s_crowd, s_music, s_whoosh;
        static AudioClip[] s_crackles, s_birds;

        static AudioClip Get(ref AudioClip c, string name, System.Func<float[]> make) => c ? c : c = Synth.ToClip(name, Data(name, make));

        // ── Prewarming (M6l) ─────────────────────────────────────────────────────────────────
        // The slow sounds are synthesised on worker threads at startup, so their first use doesn't hitch (the crowd took
        // ~0.6 s at the first stand, the lobby music ~0.5 s, the engine loops ~60 ms when the first car spawned).
        static readonly Dictionary<string, Task<float[]>> s_prewarm = new Dictionary<string, Task<float[]>>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Prewarm()
        {
            s_prewarm.Clear();
            Start("LobbyMusic", Music.LobbyLoopData);
            Start("RoomTone", RoomToneData);
            Start("Crowd", CrowdData);
            Start("Wind", WindData);
            Start("Breeze", BreezeData);
            Start("LightsOut", LightsOutData);
            Start("Gravel", GravelData);
            Start("TyreSqueal", SquealData);
            Start("DiveWhoosh", () => Music.WhooshData());
            Start("Turbo", () => EngineSynth.Turbo(5));
            Start("TyreScrub", ScrubData);
            Start("GrassRumble", GrassData);
            Start("KerbRumble", KerbData);
            foreach (var (name, make) in Vehicle.CarAudio.EngineLoops()) Start(name, make);
        }

        static void Start(string name, System.Func<float[]> make) => s_prewarm[name] = Task.Run(make);

        /// <summary>A sound's samples: the prewarmed copy (waiting for it if it is still being made), else made now. Main thread.</summary>
        public static float[] Data(string name, System.Func<float[]> make)
        {
            if (!s_prewarm.TryGetValue(name, out var task)) return make();
            s_prewarm.Remove(name);
            try { return task.Result; }
            catch (System.Exception e) { Debug.LogException(e); return make(); }
        }

        public static AudioClip Scrub => Get(ref s_scrub, "TyreScrub", ScrubData);
        public static AudioClip Squeal => Get(ref s_squeal, "TyreSqueal", SquealData);
        public static AudioClip Grass => Get(ref s_grass, "GrassRumble", GrassData);
        public static AudioClip Kerb => Get(ref s_kerb, "KerbRumble", KerbData);
        public static AudioClip Gravel => Get(ref s_gravel, "Gravel", GravelData);
        public static AudioClip Wind => Get(ref s_wind, "Wind", WindData);
        public static AudioClip Breeze => Get(ref s_breeze, "Breeze", BreezeData);
        public static AudioClip Scrape => Get(ref s_scrape, "Scrape", ScrapeData);
        public static AudioClip BlowOff => Get(ref s_blowOff, "BlowOff", BlowOffData);
        public static AudioClip Thud => Get(ref s_thud, "Thud", ThudData);
        public static AudioClip Crunch => Get(ref s_crunch, "Crunch", CrunchData);
        public static AudioClip Turbo => Get(ref s_turbo, "Turbo", () => EngineSynth.Turbo(5));
        public static AudioClip LightBeep => Get(ref s_beep, "LightBeep", LightBeepData);
        public static AudioClip LightsOut => Get(ref s_out, "LightsOut", LightsOutData);
        public static AudioClip Tick => Get(ref s_tick, "Tick", () => TickData(false));
        public static AudioClip TickFinal => Get(ref s_tickFinal, "TickFinal", () => TickData(true));
        public static AudioClip Hover => Get(ref s_hover, "Hover", HoverData);
        public static AudioClip Click => Get(ref s_click, "Click", ClickData);
        public static AudioClip Vote => Get(ref s_vote, "Vote", VoteData);
        public static AudioClip PositionUp => Get(ref s_up, "PositionUp", () => Chime(784f, 1047f));
        public static AudioClip PositionDown => Get(ref s_down, "PositionDown", () => Chime(523f, 392f));
        public static AudioClip Finish => Get(ref s_finish, "Finish", () => Chime(523f, 659f, 784f, 1047f));
        public static AudioClip RoomTone => Get(ref s_room, "RoomTone", RoomToneData);
        public static AudioClip Crowd => Get(ref s_crowd, "Crowd", CrowdData);
        public static AudioClip LobbyMusic => Get(ref s_music, "LobbyMusic", Music.LobbyLoopData);
        public static AudioClip DiveWhoosh => Get(ref s_whoosh, "DiveWhoosh", () => Music.WhooshData());

        public static AudioClip Crackle(int i)
        {
            s_crackles ??= new AudioClip[4];
            i = ((i % 4) + 4) % 4;
            return s_crackles[i] ? s_crackles[i] : s_crackles[i] = Synth.ToClip("Crackle" + i, CrackleData(200 + i));
        }

        public static AudioClip Bird(int i)
        {
            s_birds ??= new AudioClip[6];
            i = ((i % 6) + 6) % 6;
            return s_birds[i] ? s_birds[i] : s_birds[i] = Synth.ToClip("Bird" + i, BirdData(300 + i * 7));
        }
    }
}
