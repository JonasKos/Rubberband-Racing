using RubberbandRacing.Track;
using UnityEngine;

namespace RubberbandRacing.Vehicle
{
    /// <summary>
    /// Car effects from <see cref="CarFeel"/>: skidmarks and smoke where a tyre slides on tarmac, dust thrown up
    /// on grass and gravel (M6a), and (M6j) sparks from the floor plank on kerbs and at very high speed and from hits and
    /// scrapes, exhaust flames with the engine's crackles, and speed trails off the rear wing tips. World-space particle
    /// systems, emitted by hand.
    /// </summary>
    [RequireComponent(typeof(CarFeel))]
    public class CarEffects : MonoBehaviour
    {
        public Material skidMaterial;
        public Material smokeMaterial;
        [Tooltip("Additive Fx material for sparks and exhaust flames; speed trails use the alpha-blended one.")]
        public Material sparkMaterial, flameMaterial, trailMaterial;
        [Tooltip("Smoke texture is a flipbook of this many tiles per side (1 = a single puff).")]
        public int smokeTiles = 4;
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

        [Header("M6j")]
        [Tooltip("Sparks per second from the plank on a kerb at speed, and in compressions at very high speed.")]
        public float kerbSparkRate = 60f, fastSparkRate = 10f;
        [Tooltip("Speed (m/s) where the plank starts to touch down on its own.")]
        public float fastSparkSpeed = 72f;
        [Tooltip("Speed trails show from this speed (m/s), fully at the second.")]
        public Vector2 trailSpeed = new Vector2(62f, 85f);
        [ColorUsage(true, true)] public Color sparkColor = new Color(6f, 3.2f, 1.1f, 1f);
        [ColorUsage(true, true)] public Color flameColor = new Color(5f, 1.9f, 0.5f, 1f);

        CarFeel _feel;
        CarController _car;
        ParticleSystem _ps, _sparks, _flames;
        TrailRenderer[] _trails;
        Vector3 _lastPos;
        float _sparkDebt;
        readonly int[] _lastMark = { -1, -1, -1, -1 };
        readonly float[] _emitDebt = new float[4];

        void Awake()
        {
            _feel = GetComponent<CarFeel>();
            _car = GetComponent<CarController>();
            _ps = BuildParticles();
            if (sparkMaterial) _sparks = BuildSparks();
            if (flameMaterial) _flames = BuildFlames();
            if (trailMaterial) _trails = BuildTrails();
            if (TryGetComponent<CarAudio>(out var audio)) audio.Crackled += Backfire;
            _lastPos = transform.position;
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

            if (smokeTiles > 1)
            {
                // A random puff of the flipbook per particle (frame fixed for its life).
                var sheet = ps.textureSheetAnimation;
                sheet.enabled = true;
                sheet.numTilesX = sheet.numTilesY = smokeTiles;
                sheet.frameOverTime = new ParticleSystem.MinMaxCurve(0f, 0.999f);
                sheet.cycleCount = 1;
            }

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
            PlankSparks(dt);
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

        ParticleSystem NewSystem(string name, Material mat, int max, out ParticleSystemRenderer r)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = max;
            main.startSpeed = 0f;
            var emission = ps.emission;
            emission.rateOverTime = 0f;
            var shape = ps.shape;
            shape.enabled = false;
            r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return ps;
        }

        ParticleSystem BuildSparks()
        {
            var ps = NewSystem("Sparks", sparkMaterial, 400, out var r);
            var main = ps.main;
            main.startLifetime = 0.45f;
            main.startSize = 0.06f;
            main.gravityModifier = 1.4f;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(1f, 0.55f, 0.25f), 0.5f), new GradientColorKey(new Color(1f, 0.3f, 0.1f), 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.6f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.4f));
            // Bounce off the road instead of falling through it.
            var collision = ps.collision;
            collision.enabled = true;
            collision.type = ParticleSystemCollisionType.World;
            collision.mode = ParticleSystemCollisionMode.Collision3D;
            collision.quality = ParticleSystemCollisionQuality.Low;
            collision.collidesWith = _car ? (LayerMask)_car.groundMask : (LayerMask)~(1 << 2);
            collision.dampen = 0.45f;
            collision.bounce = 0.35f;
            collision.lifetimeLoss = 0.25f;
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.velocityScale = 0.035f;
            r.lengthScale = 1f;
            r.maxParticleSize = 0.5f;
            ps.Play();
            return ps;
        }

        ParticleSystem BuildFlames()
        {
            var ps = NewSystem("ExhaustFlame", flameMaterial, 60, out var r);
            var main = ps.main;
            main.startLifetime = 0.12f;
            main.startSize = 0.3f;
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(new Color(0.75f, 0.85f, 1f), 0f), new GradientColorKey(Color.white, 0.25f), new GradientColorKey(new Color(1f, 0.45f, 0.15f), 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.9f, 0.4f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.5f, 1f, 1.5f));
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.sortMode = ParticleSystemSortMode.Distance;
            r.maxParticleSize = 1f;
            ps.Play();
            return ps;
        }

        TrailRenderer[] BuildTrails()
        {
            // Wingtip vortices off the rear wing (the front wing's ran along the road and read as painted lines).
            var tips = new[] { CarModelMeshes.RearWingTip, Vector3.Scale(CarModelMeshes.RearWingTip, new Vector3(-1f, 1f, 1f)) };
            var trails = new TrailRenderer[tips.Length];
            for (int i = 0; i < tips.Length; i++)
            {
                var go = new GameObject("SpeedTrail");
                go.transform.SetParent(transform, false);
                go.transform.localPosition = tips[i];
                var t = go.AddComponent<TrailRenderer>();
                t.sharedMaterial = trailMaterial;
                // Short (~4 m at speed): the chase cam is 7.5 m back, and longer trails ran past it like road lines.
                t.time = 0.05f;
                t.minVertexDistance = 0.4f;
                t.widthMultiplier = 0.03f;
                t.widthCurve = AnimationCurve.Linear(0f, 1f, 1f, 0.2f);
                t.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                t.receiveShadows = false;
                t.alignment = LineAlignment.View;
                t.emitting = false;
                trails[i] = t;
            }
            return trails;
        }

        void LateUpdate()
        {
            if (_trails == null) return;
            // A jump (grid placement, reset) must not draw a streak across the world.
            Vector3 p = transform.position;
            bool jumped = (p - _lastPos).sqrMagnitude > 30f * 30f;
            _lastPos = p;
            float k = _feel.Visible ? Mathf.InverseLerp(trailSpeed.x, trailSpeed.y, _feel.ForwardSpeed) : 0f;
            var c = new Color(1f, 1f, 1f, 0.3f * k);
            foreach (var t in _trails)
            {
                if (jumped) t.Clear();
                t.emitting = k > 0.01f;
                t.startColor = c;
                t.endColor = new Color(1f, 1f, 1f, 0f);
            }
        }

        /// <summary>A flame out of the exhaust with a crackle (bigger on upshifts, at the ignition cut).</summary>
        void Backfire(bool upshift)
        {
            if (!_flames || !_feel.Visible) return;
            Vector3 exit = transform.TransformPoint(CarModelMeshes.ExhaustExit), back = -transform.forward;
            int n = upshift ? 6 : 4;
            for (int i = 0; i < n; i++)
            {
                var p = new ParticleSystem.EmitParams
                {
                    position = exit + back * (i * 0.06f),
                    velocity = _feel.Velocity * 0.9f + back * Random.Range(3f, 7f) + Random.insideUnitSphere * 0.6f,
                    startColor = flameColor,
                    startSize = Random.Range(0.18f, upshift ? 0.42f : 0.32f) * (1f - i * 0.08f),
                    startLifetime = Random.Range(0.06f, 0.14f),
                };
                _flames.Emit(p, 1);
            }
        }

        /// <summary>Sparks thrown back from a point: mostly the car's own speed, fanned out and up.</summary>
        void Sparks(Vector3 at, Vector3 carVel, int count, float spread)
        {
            if (!_sparks) return;
            for (int i = 0; i < count; i++)
            {
                Vector3 jitter = Random.insideUnitSphere * spread;
                jitter.y = Mathf.Abs(jitter.y) * 0.8f + Random.Range(0.3f, 1.8f);
                var p = new ParticleSystem.EmitParams
                {
                    position = at + Random.insideUnitSphere * 0.08f,
                    velocity = carVel * Random.Range(0.55f, 0.85f) + jitter,
                    startColor = sparkColor,
                    startSize = Random.Range(0.035f, 0.075f),
                    startLifetime = Random.Range(0.2f, 0.55f),
                };
                _sparks.Emit(p, 1);
            }
        }

        void PlankSparks(float dt)
        {
            if (!_sparks) return;
            float speed = _feel.ForwardSpeed;
            float rate = 0f;
            if (_feel.WheelsOnKerb > 0 && speed > 30f) rate += kerbSparkRate * Mathf.InverseLerp(30f, 60f, speed) * _feel.WheelsOnKerb * 0.5f;
            if (speed > fastSparkSpeed) rate += fastSparkRate * Mathf.InverseLerp(fastSparkSpeed, fastSparkSpeed + 15f, speed) * (Random.value < 0.5f ? 0f : 2f);
            _sparkDebt += rate * dt;
            if (_sparkDebt < 1f) return;
            int n = Mathf.FloorToInt(_sparkDebt);
            _sparkDebt -= n;
            // From under the floor, around the rear half of the plank.
            Vector3 at = transform.TransformPoint(new Vector3(Random.Range(-0.3f, 0.3f), CarModelMeshes.PlankY, Random.Range(-1.4f, 0.2f)));
            Sparks(at, _feel.Velocity, n, 2.5f);
        }

        void OnCollisionEnter(Collision c)
        {
            if (!_feel.Visible || !_sparks || c.contactCount == 0 || CarAudio.IsGround(c, _car)) return;
            float dv = c.impulse.magnitude / Mathf.Max(_car.spec ? _car.spec.mass : 800f, 1f);
            if (dv < 1.5f) return;
            var contact = c.GetContact(0);
            Sparks(contact.point, _feel.Velocity * 0.6f, Mathf.Clamp(Mathf.RoundToInt(dv * 6f), 6, 50), 4f);
        }

        void OnCollisionStay(Collision c)
        {
            if (!_feel.Visible || !_sparks || c.contactCount == 0 || CarAudio.IsGround(c, _car)) return;
            var contact = c.GetContact(0);
            float slide = Vector3.ProjectOnPlane(c.relativeVelocity, contact.normal).magnitude;
            if (slide < 6f) return;
            // Scraping along a wall or another car: a steady shower, more the faster it slides.
            if (Random.value < Mathf.InverseLerp(6f, 30f, slide) * 0.8f) Sparks(contact.point, _feel.Velocity * 0.7f, Random.Range(1, 4), 2f);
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
