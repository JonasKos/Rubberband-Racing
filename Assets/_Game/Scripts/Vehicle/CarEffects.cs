using RubberbandRacing.Track;
using UnityEngine;

namespace RubberbandRacing.Vehicle
{
    /// <summary>
    /// Tyre effects from <see cref="CarFeel"/>: skidmarks and smoke where a tyre slides on tarmac, dust thrown up
    /// on grass. One world-space particle system per car; particles are emitted by hand at each wheel.
    /// </summary>
    [RequireComponent(typeof(CarFeel))]
    public class CarEffects : MonoBehaviour
    {
        public Material skidMaterial;
        public Material smokeMaterial;
        [Tooltip("Smoke puffs per second per fully sliding wheel.")]
        public float smokeRate = 45f;
        [Tooltip("Dust puffs per second per wheel on grass at 50 m/s.")]
        public float dustRate = 32f;
        public Color smokeColor = new Color(0.88f, 0.88f, 0.9f, 0.7f);
        public Color dustColor = new Color(0.47f, 0.41f, 0.27f, 0.75f);
        [Tooltip("Pale dust thrown up from gravel run-off (more of it than from grass).")]
        public Color gravelDustColor = new Color(0.86f, 0.78f, 0.62f, 0.8f);
        public float skidWidth = 0.38f;
        [Tooltip("Slip needed before a tyre leaves a mark / smokes.")]
        public float markThreshold = 0.35f;

        CarFeel _feel;
        ParticleSystem _ps;
        readonly int[] _lastMark = { -1, -1, -1, -1 };
        readonly float[] _emitDebt = new float[4];

        void Awake()
        {
            _feel = GetComponent<CarFeel>();
            _ps = BuildParticles();
        }

        ParticleSystem BuildParticles()
        {
            var go = new GameObject("TyreFx");
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 700;
            main.startSpeed = 0f;
            main.startLifetime = 2f;
            main.startSize = 1.6f;
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = -0.02f;
            var emission = ps.emission;
            emission.rateOverTime = 0f;
            var shape = ps.shape;
            shape.enabled = false;

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.1f), new GradientAlphaKey(0.5f, 0.5f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.5f, 1f, 2.6f));
            var rot = ps.rotationOverLifetime;
            rot.enabled = true;
            rot.z = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);
            var limit = ps.limitVelocityOverLifetime;
            limit.enabled = true;
            limit.limit = 2f;
            limit.dampen = 0.15f;
            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.4f;
            noise.frequency = 0.3f;

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = smokeMaterial;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.sortMode = ParticleSystemSortMode.Distance;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.maxParticleSize = 2f;
            ps.Play();
            return ps;
        }

        void FixedUpdate()
        {
            if (!_feel.Visible || !_feel.Spec)
            {
                for (int i = 0; i < 4; i++) _lastMark[i] = -1;
                return;
            }
            float dt = Time.fixedDeltaTime;
            Skidmarks marks = null;
            Vector3 fwd = transform.forward;
            for (int i = 0; i < 4; i++)
            {
                var w = _feel.Wheels[i];
                if (!w.grounded) { _lastMark[i] = -1; continue; }
                float speed = w.velocity.magnitude;

                if (w.onGrass)
                {
                    _lastMark[i] = -1;
                    bool gravel = w.surface == Track.Surface.Gravel;
                    Emit(i, dustRate * (gravel ? 1.8f : 1f) * Mathf.Clamp01(speed / 50f) * dt * (speed > 3f ? 1f : 0f), w,
                        gravel ? gravelDustColor : dustColor, gravel ? 1.6f : 1.1f, gravel ? 2.2f : 1.6f);
                    continue;
                }

                float k = Mathf.InverseLerp(markThreshold, 1f, w.slip);
                if (k <= 0f) { _lastMark[i] = -1; continue; }
                if (skidMaterial)
                {
                    if (!marks) marks = Skidmarks.Get(skidMaterial, TrackWorld.Current ? TrackWorld.Current.transform : null);
                    Vector3 dir = speed > 0.5f ? w.velocity / speed : fwd;
                    _lastMark[i] = marks.Add(w.point, w.normal, dir, skidWidth, 0.25f + 0.6f * k, _lastMark[i]);
                }
                Emit(i, smokeRate * k * dt, w, smokeColor, 1.5f, 2.4f);
            }
        }

        void Emit(int wheel, float count, CarFeel.Wheel w, Color color, float size, float life)
        {
            _emitDebt[wheel] += count;
            while (_emitDebt[wheel] >= 1f)
            {
                _emitDebt[wheel] -= 1f;
                var p = new ParticleSystem.EmitParams
                {
                    position = w.point + Vector3.up * 0.3f + Random.insideUnitSphere * 0.2f,
                    velocity = w.velocity * 0.25f + Vector3.up * Random.Range(0.3f, 1.2f) + Random.insideUnitSphere * 0.8f,
                    startColor = color,
                    startSize = size * Random.Range(0.8f, 1.3f),
                    startLifetime = life * Random.Range(0.75f, 1.25f),
                };
                _ps.Emit(p, 1);
            }
        }
    }
}
