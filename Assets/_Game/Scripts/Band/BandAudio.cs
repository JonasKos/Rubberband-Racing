using RubberbandRacing.Audio;
using UnityEngine;

namespace RubberbandRacing.Band
{
    /// <summary>
    /// Synthesised elastic release, tension creak, slip-out snap and soft landing tap.
    /// </summary>
    [RequireComponent(typeof(BandController))]
    public class BandAudio : MonoBehaviour
    {
        [Range(0f, 1f)] public float volume = 0.8f;
        [Tooltip("Only the band the local player controls makes creak and throw sounds.")]
        public bool creakEnabled = true;

        BandController _band;
        AudioSource _creak;
        AudioSource _oneShots;
        static AudioClip s_creak, s_thwip, s_tap, s_throw;
        Vector3 _lastPinchTarget;
        float _creakLevel;

        void Awake()
        {
            _band = GetComponent<BandController>();
            if (s_creak == null) s_creak = MakeCreak();
            if (s_thwip == null) s_thwip = MakeThwip();
            if (s_tap == null) s_tap = MakeTap();
            if (s_throw == null) s_throw = MakeThrow();

            _creak = gameObject.AddComponent<AudioSource>();
            _creak.clip = s_creak;
            _creak.loop = true;
            _creak.playOnAwake = false;
            _creak.volume = 0f;
            _creak.spatialBlend = 0f;

            _oneShots = gameObject.AddComponent<AudioSource>();
            _oneShots.playOnAwake = false;
            _oneShots.spatialBlend = 0f;

            _band.StateChanged += b =>
            {
                if (creakEnabled && b.State == BandState.InAir)
                    _oneShots.PlayOneShot(s_throw, volume * Mix.Volume(Bus.Band));
            };
            _band.Slipped += _ => _oneShots.PlayOneShot(s_thwip, volume * Mix.Volume(Bus.Band));
            _band.Landed += (_, speed) => _oneShots.PlayOneShot(s_tap, volume * Mix.Volume(Bus.Band) * Mathf.Clamp01(speed / 3f) * 0.6f);
        }

        void Update()
        {
            float tension = _band.Tension;
            bool pinching = _band.State == BandState.Pinching && creakEnabled;
            // Creak responds to tension *and* movement of the hand: rubber squeaks as it is worked.
            float handSpeed = 0f;
            if (pinching)
            {
                Vector3 target = _band.Sim.PinchTarget;
                handSpeed = (target - _lastPinchTarget).magnitude / Mathf.Max(Time.deltaTime, 1e-4f);
                _lastPinchTarget = target;
            }
            float targetLevel = pinching ? Mathf.Clamp01(tension * 1.2f) * Mathf.Clamp01(0.25f + handSpeed * 8f) : 0f;
            _creakLevel = Mathf.MoveTowards(_creakLevel, targetLevel, Time.deltaTime * 6f);

            if (_creakLevel > 0.001f)
            {
                if (!_creak.isPlaying) _creak.Play();
                _creak.volume = _creakLevel * volume * Mix.Volume(Bus.Band);
                _creak.pitch = 0.6f + tension * 1.6f;
            }
            else if (_creak.isPlaying) _creak.Stop();
        }

        // ── Synthesis ──────────────────────────────────────────────────────────────────────
        const int Rate = 44100;

        /// <summary>Stick-slip: a train of short resonant clicks with jittered spacing.</summary>
        static AudioClip MakeCreak()
        {
            int len = Rate; // 1 s loop
            var data = new float[len];
            var rng = new System.Random(3);
            float t = 0f;
            while (t < len)
            {
                int start = (int)t;
                float freq = 900f + (float)rng.NextDouble() * 500f;
                float amp = 0.4f + (float)rng.NextDouble() * 0.5f;
                int clickLen = 500;
                for (int i = 0; i < clickLen && start + i < len; i++)
                {
                    float env = Mathf.Exp(-i / 90f);
                    data[start + i] += amp * env * Mathf.Sin(2f * Mathf.PI * freq * i / Rate)
                                       + amp * 0.3f * env * ((float)rng.NextDouble() * 2f - 1f);
                }
                t += Rate / (55f + (float)rng.NextDouble() * 30f); // ~70 clicks/s
            }
            Normalize(data, 0.7f);
            var clip = AudioClip.Create("BandCreak", len, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>Fast downward chirp with a snap transient.</summary>
        static AudioClip MakeThwip()
        {
            int len = (int)(Rate * 0.22f);
            var data = new float[len];
            var rng = new System.Random(5);
            float phase = 0f;
            for (int i = 0; i < len; i++)
            {
                float u = (float)i / len;
                float freq = Mathf.Lerp(1400f, 180f, Mathf.Pow(u, 0.5f));
                phase += 2f * Mathf.PI * freq / Rate;
                float env = Mathf.Exp(-u * 9f);
                float snap = i < 220 ? ((float)rng.NextDouble() * 2f - 1f) * (1f - i / 220f) : 0f;
                data[i] = Mathf.Sin(phase) * env * 0.8f + snap * 0.7f;
            }
            Normalize(data, 0.9f);
            var clip = AudioClip.Create("BandThwip", len, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        // Two stretched modes drop in pitch as the loop recoils. A soft rush trails the pluck.
        static AudioClip MakeThrow()
        {
            var data = new float[Synth.Rate / 4];
            var air = Synth.Biquad.BandPass(1280f, 0.8f);
            var rng = new System.Random(23);
            float phase = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = (float)i / Synth.Rate;
                phase += 2f * Mathf.PI * (148f + 294f * Mathf.Exp(-t * 45f)) / Synth.Rate;
                float pluck = Mathf.Sin(phase) + 0.32f * Mathf.Sin(phase * 2.09f);
                float rush = air.Process(Synth.Noise(rng)) * (48f * t) * Mathf.Exp(-t * 32f);
                data[i] = Mathf.Clamp01(t * 500f) * (pluck * Mathf.Exp(-t * 29f) + rush);
            }
            Synth.Normalize(data, 0.65f);
            return Synth.ToClip("BandThrow", data);
        }

        static AudioClip MakeTap()
        {
            int len = (int)(Rate * 0.08f);
            var data = new float[len];
            var rng = new System.Random(9);
            float lp = 0f;
            for (int i = 0; i < len; i++)
            {
                float n = (float)rng.NextDouble() * 2f - 1f;
                lp += (n - lp) * 0.12f;
                data[i] = lp * Mathf.Exp(-i / 300f); // soft and dull: a band landing on a rug
            }
            Normalize(data, 0.8f);
            var clip = AudioClip.Create("BandTap", len, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        static void Normalize(float[] d, float peak)
        {
            float m = 1e-6f;
            foreach (var v in d) m = Mathf.Max(m, Mathf.Abs(v));
            for (int i = 0; i < d.Length; i++) d[i] *= peak / m;
        }
    }
}
