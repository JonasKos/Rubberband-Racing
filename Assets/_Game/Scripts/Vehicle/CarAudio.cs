using UnityEngine;

namespace RubberbandRacing.Vehicle
{
    /// <summary>
    /// Car sound from <see cref="CarFeel"/>, all synthesised at startup (no audio assets yet): a V10-style engine as two
    /// pitched loops (on-load and off-load with crackle, crossfaded by throttle), tyre squeal by slip, a grass rumble,
    /// and wind with speed. Every layer is a 3D source, so other cars pass by with distance falloff and Doppler.
    /// </summary>
    [RequireComponent(typeof(CarFeel))]
    public class CarAudio : MonoBehaviour
    {
        [Range(0f, 1f)] public float volume = 0.8f;
        [Range(0f, 1f)] public float engineVolume = 0.55f;
        [Range(0f, 1f)] public float tyreVolume = 0.5f;
        [Range(0f, 1f)] public float grassVolume = 0.6f;
        [Range(0f, 1f)] public float windVolume = 0.35f;
        [Tooltip("Engine sources reach full volume within this distance.")]
        public float minDistance = 12f;
        public float maxDistance = 600f;
        [Range(0f, 2f)] public float doppler = 0.6f;

        CarFeel _feel;
        AudioSource _on, _off, _tyre, _grass, _wind;
        float _rpm, _load, _tyreLevel, _grassLevel;

        const int Rate = 44100;
        const float LoopRpm = 9000f;
        static AudioClip s_on, s_off, s_tyre, s_grass, s_wind;

        void Awake()
        {
            _feel = GetComponent<CarFeel>();
            if (!s_on)
            {
                s_on = MakeEngine("EngineOn", true);
                s_off = MakeEngine("EngineOff", false);
                s_tyre = MakeSqueal();
                s_grass = MakeRumble();
                s_wind = MakeWind();
            }
            _on = Source(s_on, minDistance);
            _off = Source(s_off, minDistance);
            _tyre = Source(s_tyre, minDistance * 0.7f);
            _grass = Source(s_grass, minDistance * 0.5f);
            _wind = Source(s_wind, 4f);
            _rpm = 4000f;
        }

        AudioSource Source(AudioClip clip, float min)
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.clip = clip;
            s.loop = true;
            s.playOnAwake = false;
            s.volume = 0f;
            s.spatialBlend = 1f;
            s.rolloffMode = AudioRolloffMode.Logarithmic;
            s.minDistance = min;
            s.maxDistance = maxDistance;
            s.dopplerLevel = doppler;
            // Random start so a grid of cars doesn't phase.
            s.timeSamples = Random.Range(0, clip.samples);
            return s;
        }

        void OnDisable()
        {
            foreach (var s in new[] { _on, _off, _tyre, _grass, _wind }) if (s) s.Stop();
        }

        void Update()
        {
            bool live = _feel.Visible && _feel.Spec;
            float dt = Time.deltaTime;
            float targetRpm = live ? _feel.Rpm : 0f;
            // Revs fall a bit slower than they rise, and drop quickly on an upshift.
            _rpm = Mathf.MoveTowards(_rpm, targetRpm, (targetRpm > _rpm ? 30000f : 20000f) * dt);
            _load = Mathf.MoveTowards(_load, live ? _feel.Load : 0f, 6f * dt);

            float slip = 0f, grass = 0f, speed = live ? _feel.Speed : 0f;
            if (live)
            {
                foreach (var w in _feel.Wheels)
                {
                    if (!w.grounded) continue;
                    if (w.onGrass) grass += 0.25f;
                    else slip = Mathf.Max(slip, w.slip);
                }
            }
            _tyreLevel = Mathf.MoveTowards(_tyreLevel, slip, 5f * dt);
            _grassLevel = Mathf.MoveTowards(_grassLevel, grass * Mathf.Clamp01(speed / 25f), 4f * dt);

            float rpmN = live ? Mathf.InverseLerp(_feel.Spec.idleRpm, _feel.Spec.maxRpm, _rpm) : 0f;
            float pitch = Mathf.Max(0.3f, _rpm / LoopRpm);
            float engine = live ? volume * engineVolume * (0.45f + 0.55f * rpmN) : 0f;
            Set(_on, engine * Mathf.Lerp(0.15f, 1f, _load), pitch);
            Set(_off, engine * Mathf.Lerp(0.75f, 0f, _load), pitch * 0.98f);
            Set(_tyre, volume * tyreVolume * _tyreLevel, 0.85f + 0.3f * _tyreLevel + speed * 0.002f);
            Set(_grass, volume * grassVolume * _grassLevel, 0.7f + Mathf.Clamp01(speed / 60f) * 0.6f);
            float wind = Mathf.Clamp01(speed / 90f);
            Set(_wind, volume * windVolume * wind * wind, 0.6f + wind * 0.8f);
        }

        static void Set(AudioSource s, float vol, float pitch)
        {
            if (vol > 0.002f)
            {
                s.volume = vol;
                s.pitch = pitch;
                if (!s.isPlaying) s.Play();
            }
            else if (s.isPlaying) s.Stop();
        }

        // ── Synthesis ──────────────────────────────────────────────────────────────────────
        // Loops are exactly 1 s and built from components with whole-hertz periods, so they loop without a click.

        /// <summary>
        /// A V10 at <see cref="LoopRpm"/>: a train of firing pulses (5 per crank revolution) with a fixed
        /// per-cylinder variation for growl, each pulse ringing at two exhaust resonances, plus pulse-gated noise.
        /// Off-load pulses are weaker and duller, with random pops (overrun crackle).
        /// </summary>
        static AudioClip MakeEngine(string name, bool onLoad)
        {
            const int cylinders = 10;
            float firing = LoopRpm / 60f * cylinders / 2f;           // 750 Hz
            int cycle = Mathf.RoundToInt(Rate / (firing / cylinders)); // samples per 2 revolutions (588)
            int len = Rate;
            int warm = cycle * 4;
            var data = new float[len + warm];
            var rng = new System.Random(onLoad ? 11 : 12);
            float[] cylAmp = new float[cylinders];
            for (int c = 0; c < cylinders; c++) cylAmp[c] = 0.75f + 0.25f * (float)rng.NextDouble();

            float res1 = onLoad ? 2300f : 1500f, res2 = onLoad ? 5200f : 3100f;
            float decay = onLoad ? 26f : 34f;
            int pulseLen = 300;
            for (int start = 0, k = 0; start < data.Length; start = Mathf.RoundToInt(++k * (float)cycle / cylinders))
            {
                float amp = cylAmp[k % cylinders] * (onLoad ? 1f : 0.45f);
                for (int i = 0; i < pulseLen && start + i < data.Length; i++)
                {
                    float t = i / (float)Rate;
                    float env = Mathf.Exp(-i / decay);
                    float s = Mathf.Sin(2f * Mathf.PI * res1 * t) + 0.45f * Mathf.Sin(2f * Mathf.PI * res2 * t + 1f);
                    // Body: a smoother lobe at the firing rate.
                    float body = Mathf.Exp(-i / (decay * 3f)) * 0.9f;
                    data[start + i] += amp * (s * env + body);
                }
            }
            // Pulse-gated breath noise, and overrun pops off-load.
            float lp = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float n = (float)rng.NextDouble() * 2f - 1f;
                lp += (n - lp) * (onLoad ? 0.5f : 0.25f);
                float gate = 0.5f + 0.5f * Mathf.Cos(2f * Mathf.PI * firing * i / Rate);
                data[i] += lp * gate * (onLoad ? 0.5f : 0.35f);
            }
            if (!onLoad)
            {
                for (int p = 0; p < 9; p++)
                {
                    int at = warm + rng.Next(len - 3000);
                    float a = 1.5f + 2f * (float)rng.NextDouble();
                    for (int i = 0; i < 2500; i++)
                        data[at + i] += a * ((float)rng.NextDouble() * 2f - 1f) * Mathf.Exp(-i / 260f);
                }
            }
            // DC removal (the pulses are one-sided).
            var outData = new float[len];
            float mean = 0f;
            for (int i = 0; i < len; i++) mean += data[warm + i];
            mean /= len;
            for (int i = 0; i < len; i++) outData[i] = data[warm + i] - mean;
            Normalize(outData, 0.8f);
            return Clip(name, outData);
        }

        /// <summary>Tyre squeal: a wobbling tone around 800 Hz with a harmonic and some hiss.</summary>
        static AudioClip MakeSqueal()
        {
            var d = new float[Rate];
            var rng = new System.Random(21);
            float phase = 0f, bp = 0f, bp2 = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                float f = 820f + 70f * Mathf.Sin(2f * Mathf.PI * 7f * t) + 35f * Mathf.Sin(2f * Mathf.PI * 13f * t + 2f);
                phase += 2f * Mathf.PI * f / Rate;
                float am = 0.75f + 0.25f * Mathf.Sin(2f * Mathf.PI * 23f * t);
                float n = (float)rng.NextDouble() * 2f - 1f;
                bp += (n - bp) * 0.3f;
                bp2 += (bp - bp2) * 0.3f;
                d[i] = am * (Mathf.Sin(phase) + 0.35f * Mathf.Sin(2f * phase + 0.5f)) + (bp - bp2) * 1.2f;
            }
            Normalize(d, 0.7f);
            return Clip("TyreSqueal", d);
        }

        /// <summary>Grass and gravel: low brown noise with random thumps.</summary>
        static AudioClip MakeRumble()
        {
            var d = new float[Rate];
            var rng = new System.Random(31);
            float lp = 0f, lp2 = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float n = (float)rng.NextDouble() * 2f - 1f;
                lp += (n - lp) * 0.06f;
                lp2 += (lp - lp2) * 0.15f;
                d[i] = lp2 * 3f + ((float)rng.NextDouble() * 2f - 1f) * 0.08f;
            }
            for (int k = 0; k < 40; k++)
            {
                int at = rng.Next(d.Length - 1500);
                float a = 0.2f + 0.4f * (float)rng.NextDouble();
                for (int i = 0; i < 1500; i++) d[at + i] += a * Mathf.Sin(i * 0.02f) * Mathf.Exp(-i / 300f);
            }
            Normalize(d, 0.7f);
            return Clip("GrassRumble", d);
        }

        /// <summary>Wind: band-passed noise with a slow swell.</summary>
        static AudioClip MakeWind()
        {
            var d = new float[Rate];
            var rng = new System.Random(41);
            float a = 0f, b = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float n = (float)rng.NextDouble() * 2f - 1f;
                a += (n - a) * 0.12f;
                b += (a - b) * 0.04f;
                float swell = 0.8f + 0.2f * Mathf.Sin(2f * Mathf.PI * 2f * i / Rate);
                d[i] = (a - b) * swell;
            }
            Normalize(d, 0.6f);
            return Clip("Wind", d);
        }

        static AudioClip Clip(string name, float[] data)
        {
            var c = AudioClip.Create(name, data.Length, 1, Rate, false);
            c.SetData(data, 0);
            return c;
        }

        static void Normalize(float[] d, float peak)
        {
            float m = 1e-6f;
            foreach (var v in d) m = Mathf.Max(m, Mathf.Abs(v));
            for (int i = 0; i < d.Length; i++) d[i] *= peak / m;
        }
    }
}
