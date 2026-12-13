using System.Collections.Generic;
using RubberbandRacing.Audio;
using UnityEngine;

namespace RubberbandRacing.Vehicle
{
    /// <summary>
    /// Car sound from <see cref="CarFeel"/> (plan M6b), all synthesised (see <see cref="EngineSynth"/>, <see cref="Sfx"/>).
    /// <list type="bullet">
    /// <item>Engine: a turbo V6 as on-load/off-load loops at four rpm points, crossfaded by rpm (equal power) and load,
    /// each pitched only a little. Ignition cut + crackle on upshifts, a blip on downshifts, turbo whistle with boost
    /// and a blow-off on lift.</item>
    /// <item>Perspectives: the car the chase cam follows ("own") is low-passed, louder, half 2D, with more turbo and wind.
    /// Other cars are fully 3D, low-passed by distance. Only the nearest <see cref="fullQualityVoices"/> other cars get
    /// all layers; the rest play a single engine loop.</item>
    /// <item>Tyres: scrub and squeal layers by slip, launch wheelspin, grass rumble, kerb rumble.</item>
    /// <item>Impacts: thud/crunch by impulse, scrape while sliding along something.</item>
    /// </list>
    /// Levels go through the <see cref="Mix"/> buses (Engines, Tyres, Impacts).
    /// </summary>
    [RequireComponent(typeof(CarFeel))]
    public class CarAudio : MonoBehaviour
    {
        [Range(0f, 1f)] public float volume = 0.8f;
        [Range(0f, 1f)] public float engineVolume = 0.6f;
        [Range(0f, 1f)] public float turboVolume = 0.05f;
        [Range(0f, 1f)] public float tyreVolume = 0.45f;
        [Range(0f, 1f)] public float grassVolume = 0.6f;
        [Range(0f, 1f)] public float gravelVolume = 0.7f;
        [Range(0f, 1f)] public float kerbVolume = 0.55f;
        [Range(0f, 1f)] public float windVolume = 0.15f;
        [Range(0f, 1f)] public float impactVolume = 0.8f;
        [Tooltip("Scales every engine pitch (below 1 = deeper).")]
        [Range(0.6f, 1.2f)] public float enginePitch = 0.92f;
        [Tooltip("Low-pass on the car the camera follows (the 'inside' sound).")]
        public float ownCutoff = 4000f;
        [Tooltip("Other cars at this distance or nearer are unfiltered; at maxDistance the cutoff is farCutoff.")]
        public float clearDistance = 25f;
        public float farCutoff = 1500f;
        public float minDistance = 12f;
        public float maxDistance = 700f;
        [Range(0f, 2f)] public float doppler = 0.6f;
        [Tooltip("Other cars nearer than this many get every layer; the rest only one engine loop.")]
        public int fullQualityVoices = 4;

        public static readonly float[] BandRpm = { 5000f, 7500f, 10000f, 12500f };
        public static readonly List<CarAudio> All = new List<CarAudio>();

        CarFeel _feel;
        /// <summary>A crackle on a gear change (true = upshift): CarEffects shows an exhaust flame with it.</summary>
        public event System.Action<bool> Crackled;

        CarController _car;
        AudioSource[] _on, _off;
        AudioSource[] _sources;
        AudioSource _turbo, _scrub, _squeal, _spin, _grass, _gravel, _kerb, _wind, _scrape, _shots;
        AudioLowPassFilter _lpf;
        float _rpm, _load, _boost, _scrubLevel, _squealLevel, _spinLevel, _grassLevel, _gravelLevel, _kerbLevel, _scrapeLevel, _scrapeTarget;
        float _cutTimer, _blipTimer, _lastHit;
        int _lastGear = 1, _crackle;
        bool _own, _full = true;
        bool _boostCharged;
        float _listenerDist;

        static AudioClip[] s_on, s_off;
        static int s_rankFrame = -1;
        static AudioListener s_listener;

        /// <summary>The engine loops' names and synthesisers (on, off per rpm point), so <see cref="Sfx"/> can prewarm them.</summary>
        public static (string name, System.Func<float[]> make)[] EngineLoops()
        {
            var list = new (string, System.Func<float[]>)[BandRpm.Length * 2];
            for (int i = 0; i < BandRpm.Length; i++)
            {
                float rpm = BandRpm[i];
                int k = i;
                list[i * 2] = ($"EngineOn{rpm:0}", () => EngineSynth.Make(rpm, true, 100 + k));
                list[i * 2 + 1] = ($"EngineOff{rpm:0}", () => EngineSynth.Make(rpm, false, 200 + k));
            }
            return list;
        }

        void Awake()
        {
            _feel = GetComponent<CarFeel>();
            _car = GetComponent<CarController>();
            if (s_on == null)
            {
                s_on = new AudioClip[BandRpm.Length];
                s_off = new AudioClip[BandRpm.Length];
                for (int i = 0; i < BandRpm.Length; i++)
                {
                    var loops = EngineLoops();
                    s_on[i] = Synth.ToClip(loops[i * 2].name, Sfx.Data(loops[i * 2].name, loops[i * 2].make));
                    s_off[i] = Synth.ToClip(loops[i * 2 + 1].name, Sfx.Data(loops[i * 2 + 1].name, loops[i * 2 + 1].make));
                }
            }
            _on = new AudioSource[BandRpm.Length];
            _off = new AudioSource[BandRpm.Length];
            for (int i = 0; i < BandRpm.Length; i++)
            {
                _on[i] = Loop(s_on[i], minDistance);
                _off[i] = Loop(s_off[i], minDistance);
            }
            _turbo = Loop(Sfx.Turbo, minDistance * 0.5f);
            _scrub = Loop(Sfx.Scrub, minDistance * 0.7f);
            _squeal = Loop(Sfx.Squeal, minDistance * 0.7f);
            _spin = Loop(Sfx.Scrub, minDistance * 0.7f);
            _grass = Loop(Sfx.Grass, minDistance * 0.5f);
            _gravel = Loop(Sfx.Gravel, minDistance * 0.5f);
            _kerb = Loop(Sfx.Kerb, minDistance * 0.5f);
            _wind = Loop(Sfx.Wind, 4f);
            _scrape = Loop(Sfx.Scrape, minDistance * 0.6f);
            _shots = Loop(null, minDistance);
            _shots.loop = false;
            // PlayOneShot scales the source volume. Loops start at zero until Set runs, shots never use Set.
            _shots.volume = 1f;
            _sources = GetComponents<AudioSource>();
            _lpf = gameObject.AddComponent<AudioLowPassFilter>();
            _lpf.cutoffFrequency = 22000f;
            _rpm = 4000f;
        }

        AudioSource Loop(AudioClip clip, float min)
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
            if (clip) s.timeSamples = Random.Range(0, clip.samples);
            return s;
        }

        void OnEnable() => All.Add(this);

        void OnDisable()
        {
            All.Remove(this);
            if (_sources != null) foreach (var s in _sources) s.Stop();
        }

        /// <summary>Once per frame: who is "own" (the chase cam's target) and which other cars get full quality.</summary>
        static void Rank()
        {
            if (s_rankFrame == Time.frameCount) return;
            s_rankFrame = Time.frameCount;
            if (!s_listener || !s_listener.isActiveAndEnabled) s_listener = FindAnyObjectByType<AudioListener>();
            Vector3 lp = s_listener ? s_listener.transform.position : Vector3.zero;
            CarCamera cam = s_listener ? s_listener.GetComponent<CarCamera>() : null;
            CarController followed = cam && cam.isActiveAndEnabled ? cam.target : null;
            foreach (var a in All)
            {
                a._own = a._car == followed;
                a._listenerDist = Vector3.Distance(lp, a.transform.position);
            }
            All.Sort((x, y) => x._listenerDist.CompareTo(y._listenerDist));
            int others = 0;
            foreach (var a in All) a._full = a._own || others++ < a.fullQualityVoices;
        }

        void Update()
        {
            Rank();
            bool live = _feel.Visible && _feel.Spec;
            float dt = Time.deltaTime;

            // ── perspective
            foreach (var s in _sources)
            {
                s.spatialBlend = _own ? 0.5f : 1f;
                s.dopplerLevel = _own ? 0f : doppler;
                s.priority = _own ? 16 : _full ? 64 : 160;
            }
            float cutoff = _own ? ownCutoff
                : Mathf.Lerp(22000f, farCutoff, Mathf.InverseLerp(Mathf.Log(clearDistance), Mathf.Log(maxDistance), Mathf.Log(Mathf.Max(1f, _listenerDist))));
            _lpf.cutoffFrequency = Mathf.Lerp(_lpf.cutoffFrequency, cutoff, 1f - Mathf.Exp(-dt * 8f));

            // ── gearbox events
            int gear = live ? _feel.Gear : 1;
            if (gear != _lastGear && live)
            {
                if (gear > _lastGear && _lastGear >= 1) { _cutTimer = 0.09f; Shot(Sfx.Crackle(_crackle++), 0.35f, Bus.Engines); Crackled?.Invoke(true); }
                else if (gear < _lastGear && gear >= 1)
                {
                    _blipTimer = 0.14f;
                    if (Random.value < 0.6f) { Shot(Sfx.Crackle(_crackle++), 0.25f, Bus.Engines); Crackled?.Invoke(false); }
                }
            }
            _lastGear = gear;
            _cutTimer -= dt;
            _blipTimer -= dt;

            // ── engine
            float targetRpm = live ? _feel.Rpm + (_blipTimer > 0f ? 1800f : 0f) : 0f;
            // Revs fall a bit slower than they rise, and drop quickly on an upshift.
            _rpm = Mathf.MoveTowards(_rpm, targetRpm, (targetRpm > _rpm ? 30000f : 20000f) * dt);
            float load = live ? (_cutTimer > 0f ? 0f : _feel.Load) : 0f;
            _load = Mathf.MoveTowards(_load, load, 8f * dt);

            float rpmN = live ? Mathf.InverseLerp(_feel.Spec.idleRpm, _feel.Spec.maxRpm, _rpm) : 0f;
            float engine = live ? volume * engineVolume * (0.5f + 0.5f * rpmN) * (_own ? 0.93f : 0.62f) * Mix.Volume(Bus.Engines) : 0f;
            if (_cutTimer > 0f) engine *= 0.3f;
            float onGain = Mathf.Lerp(0.2f, 1f, _load), offGain = Mathf.Lerp(0.8f, 0f, _load);

            int lo = 0;
            while (lo < BandRpm.Length - 1 && _rpm > BandRpm[lo + 1]) lo++;
            int hi = Mathf.Min(lo + 1, BandRpm.Length - 1);
            float x = hi == lo ? 0f : Mathf.Clamp01((_rpm - BandRpm[lo]) / (BandRpm[hi] - BandRpm[lo]));
            for (int i = 0; i < BandRpm.Length; i++)
            {
                float w = 0f;
                if (_full)
                {
                    if (i == lo) w = Mathf.Cos(x * Mathf.PI * 0.5f);
                    else if (i == hi) w = Mathf.Sin(x * Mathf.PI * 0.5f);
                }
                else if (i == (x < 0.5f ? lo : hi)) w = 1f; // cheap: one loop, no off-load layer
                float pitch = enginePitch * Mathf.Max(0.3f, _rpm / BandRpm[i]);
                Set(_on[i], engine * w * (_full ? onGain : 0.8f), pitch);
                Set(_off[i], _full ? engine * w * offGain : 0f, pitch);
            }

            // ── turbo: boost builds with load at high rpm; lifting from boost blows off.
            float boostTarget = live ? _load * Mathf.InverseLerp(0.25f, 0.9f, rpmN) : 0f;
            // Arm on boost and vent only once per lift, independent of the frame rate.
            if (!live) _boostCharged = false;
            else if (_boost > 0.6f && boostTarget > 0.6f) _boostCharged = true;
            else if (_boostCharged && boostTarget < 0.2f)
            {
                _boostCharged = false;
                Shot(Sfx.BlowOff, 0.22f * _boost, Bus.Engines);
            }
            _boost = Mathf.MoveTowards(_boost, boostTarget, (boostTarget > _boost ? 1.2f : 6f) * dt);
            Set(_turbo, _full ? volume * turboVolume * _boost * _boost * (_own ? 1f : 0.5f) * Mix.Volume(Bus.Engines) : 0f,
                0.85f + 0.25f * _boost);

            // ── tyres
            float slip = 0f, grass = 0f, gravel = 0f, kerb = 0f, speed = live ? _feel.Speed : 0f;
            if (live)
            {
                foreach (var wh in _feel.Wheels)
                {
                    if (!wh.grounded) continue;
                    if (wh.surface == Track.Surface.Gravel) gravel += 0.25f;
                    else if (wh.onGrass) grass += 0.25f;
                    else slip = Mathf.Max(slip, wh.slip);
                    if (wh.onKerb) kerb += 0.25f;
                }
            }
            float tyreMix = _full ? volume * Mix.Volume(Bus.Tyres) : 0f, tyreBus = tyreMix * tyreVolume;
            float spin = live ? _feel.Wheelspin : 0f;
            _scrubLevel = Mathf.MoveTowards(_scrubLevel, Mathf.Clamp01(slip * 2.2f) * (1f - spin), 6f * dt);
            _squealLevel = Mathf.MoveTowards(_squealLevel, Mathf.InverseLerp(0.4f, 1f, slip), 5f * dt);
            _spinLevel = Mathf.MoveTowards(_spinLevel, spin, 6f * dt);
            _grassLevel = Mathf.MoveTowards(_grassLevel, grass * Mathf.Clamp01(speed / 25f), 4f * dt);
            _gravelLevel = Mathf.MoveTowards(_gravelLevel, gravel * Mathf.Clamp01(speed / 20f), 5f * dt);
            _kerbLevel = Mathf.MoveTowards(_kerbLevel, Mathf.Clamp01(kerb * 2f) * Mathf.Clamp01(speed / 15f), 12f * dt);
            Set(_scrub, tyreBus * _scrubLevel * 0.55f, 0.8f + 0.4f * _scrubLevel + speed * 0.002f);
            Set(_squeal, tyreBus * _squealLevel, 0.85f + 0.25f * _squealLevel + speed * 0.0015f);
            Set(_spin, tyreBus * _spinLevel * 1.2f, 0.6f + 0.6f * _spinLevel);
            Set(_grass, tyreMix * grassVolume * _grassLevel, 0.7f + Mathf.Clamp01(speed / 60f) * 0.6f);
            Set(_gravel, tyreMix * gravelVolume * _gravelLevel, 0.75f + Mathf.Clamp01(speed / 60f) * 0.5f);
            Set(_kerb, tyreMix * kerbVolume * _kerbLevel, Mathf.Clamp(speed / 50f, 0.4f, 2.5f));

            // ── wind: only for the car you're in
            float wind = Mathf.Clamp01(speed / 90f);
            Set(_wind, _own ? volume * windVolume * wind * wind * Mix.Volume(Bus.Tyres) : 0f, 0.8f + wind * 0.4f);

            // ── scrape (set by collision stay, decays when contact ends)
            _scrapeLevel = Mathf.MoveTowards(_scrapeLevel, _scrapeTarget, 10f * dt);
            _scrapeTarget = Mathf.MoveTowards(_scrapeTarget, 0f, 8f * dt);
            Set(_scrape, live ? volume * impactVolume * _scrapeLevel * 0.6f * Mix.Volume(Bus.Impacts) : 0f, 0.8f + 0.4f * _scrapeLevel);
        }

        void Shot(AudioClip clip, float vol, Bus bus)
        {
            float v = vol * volume * Mix.Volume(bus) * (_own ? 0.8f : 0.45f);
            if (v > 0.002f) _shots.PlayOneShot(clip, v);
        }

        // ── impacts ──────────────────────────────────────────────────────────────────────────
        internal static bool IsGround(Collision c, CarController car)
        {
            if (c.collider == car.roadSurface) return true;
            for (int i = 0; i < c.contactCount; i++) if (c.GetContact(i).normal.y < 0.7f) return false;
            return c.rigidbody == null;
        }

        void OnCollisionEnter(Collision c)
        {
            if (!_feel.Visible || Time.time - _lastHit < 0.12f) return;
            float dv = c.impulse.magnitude / Mathf.Max(_car.spec ? _car.spec.mass : 800f, 1f);
            if (IsGround(c, _car)) dv -= 3f; // bottoming out / landings only when hard
            if (dv < 0.8f) return;
            _lastHit = Time.time;
            if (dv < 4f) Shot(Sfx.Thud, impactVolume * Mathf.InverseLerp(0.8f, 4f, dv) * 0.8f + 0.15f, Bus.Impacts);
            else Shot(Sfx.Crunch, impactVolume * Mathf.Clamp01(0.5f + dv / 16f), Bus.Impacts);
        }

        void OnCollisionStay(Collision c)
        {
            if (IsGround(c, _car)) return;
            Vector3 rel = c.relativeVelocity;
            if (c.contactCount > 0) rel = Vector3.ProjectOnPlane(rel, c.GetContact(0).normal);
            _scrapeTarget = Mathf.Max(_scrapeTarget, Mathf.InverseLerp(2f, 20f, rel.magnitude));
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
    }
}
