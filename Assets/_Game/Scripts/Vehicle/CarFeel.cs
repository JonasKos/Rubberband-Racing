using RubberbandRacing.Track;
using UnityEngine;

namespace RubberbandRacing.Vehicle
{
    /// <summary>
    /// What a car is doing, for sound and effects. Works the same on a simulated car and on a kinematic network
    /// proxy (its <see cref="CarController"/> is disabled): motion comes from the body's position over time, and
    /// the wheels do their own ground raycasts. Throttle is the real input on a simulated car and is estimated
    /// from acceleration on a proxy.
    /// </summary>
    [RequireComponent(typeof(CarController))]
    public class CarFeel : MonoBehaviour
    {
        public struct Wheel
        {
            public bool grounded, onGrass, onKerb;
            /// <summary>Tarmac, grass or gravel (onGrass = anything but tarmac).</summary>
            public Surface surface;
            public Vector3 point, normal, velocity;
            /// <summary>Length of the suspension ray from the wheel mount to the ground (wheel animation on proxies).</summary>
            public float hitDistance;
            /// <summary>0 = rolling; 1 = clearly sliding (past the grip peak, or spinning up at launch).</summary>
            public float slip;
        }

        [Tooltip("Slip angle (degrees) where tyres start to squeal and where they are fully sliding.")]
        public Vector2 slipAngleRange = new Vector2(5.5f, 12f);

        /// <summary>False while the car is hidden (e.g. before the dive swap): no sound or effects.</summary>
        public bool Visible { get; set; } = true;
        public Vector3 Velocity { get; private set; }
        /// <summary>Body angular velocity (rad/s, world).</summary>
        public Vector3 AngularVelocity { get; private set; }
        /// <summary>0..1 how hard the brakes are on: the pedal on a simulated car, estimated from deceleration on a proxy.</summary>
        public float Braking { get; private set; }
        public float ForwardSpeed { get; private set; }
        public float Speed => Velocity.magnitude;
        public int Gear { get; private set; } = 1;
        public float Rpm { get; private set; }
        /// <summary>0..1 engine load (throttle).</summary>
        public float Load { get; private set; }
        public int WheelsOnGrass { get; private set; }
        public int WheelsOnKerb { get; private set; }
        /// <summary>0..1 rear wheelspin at launch (part of the rear wheels' slip).</summary>
        public float Wheelspin { get; private set; }
        public readonly Wheel[] Wheels = new Wheel[4];
        public CarSpec Spec => _car.spec;

        CarController _car;
        Rigidbody _rb;
        Vector3 _lastPos, _angular;
        Quaternion _lastRot;
        float _lastForward, _accel;
        bool _hasLast;

        void Awake()
        {
            _car = GetComponent<CarController>();
            _rb = GetComponent<Rigidbody>();
        }

        void OnEnable() => _hasLast = false;

        Vector3 MountLocal(int i) => new Vector3(
            (i % 2 == 0 ? -0.5f : 0.5f) * Spec.trackWidth,
            Spec.mountHeight,
            (i < 2 ? 0.5f : -0.5f) * Spec.wheelbase);

        void FixedUpdate()
        {
            if (!Spec) return;
            float dt = Time.fixedDeltaTime;
            Vector3 pos = _rb.position;
            Quaternion rot = _rb.rotation;
            bool simulated = _car.enabled && !_rb.isKinematic;

            Vector3 v, w;
            if (simulated)
            {
                v = _rb.linearVelocity;
                w = _rb.angularVelocity;
            }
            else
            {
                // Proxy: finite differences, smoothed. A jump (reset/teleport) restarts from rest.
                Vector3 dv = _hasLast ? (pos - _lastPos) / dt : Vector3.zero;
                if (dv.sqrMagnitude > 150f * 150f) dv = Vector3.zero;
                v = Vector3.Lerp(Velocity, dv, _hasLast ? 0.35f : 1f);
                Vector3 dw = Vector3.zero;
                if (_hasLast)
                {
                    (rot * Quaternion.Inverse(_lastRot)).ToAngleAxis(out float ang, out Vector3 axis);
                    if (ang > 180f) ang -= 360f;
                    if (!float.IsNaN(axis.x) && Mathf.Abs(ang) < 90f) dw = axis * (ang * Mathf.Deg2Rad / dt);
                }
                w = _angular = Vector3.Lerp(_angular, dw, 0.35f);
            }
            _lastPos = pos;
            _lastRot = rot;

            Velocity = v;
            AngularVelocity = w;
            Vector3 fwd = rot * Vector3.forward, up = rot * Vector3.up;
            ForwardSpeed = Vector3.Dot(v, fwd);
            _accel = Mathf.Lerp(_accel, _hasLast ? (ForwardSpeed - _lastForward) / dt : 0f, 0.15f);
            _lastForward = ForwardSpeed;
            _hasLast = true;

            // ---- engine
            float kmh = Mathf.Abs(ForwardSpeed) * 3.6f;
            if (simulated)
            {
                Gear = _car.Gear;
                Rpm = _car.Rpm;
                Load = Mathf.Max(_car.input.throttle, _car.Reversing ? _car.input.brake : 0f);
                Braking = _car.Reversing || ForwardSpeed < 1f ? 0f : Mathf.Clamp01(_car.input.brake);
            }
            else
            {
                if (ForwardSpeed < -0.5f) { Gear = -1; Rpm = Mathf.Lerp(Spec.idleRpm, Spec.maxRpm, kmh / 50f); }
                else { Gear = Spec.GearFor(kmh, out float rpm); Rpm = rpm; }
                // Drive force needed for this acceleration against drag, over what the engine could give.
                float s = Mathf.Abs(ForwardSpeed);
                float need = _accel * Spec.mass + Spec.drag * s * s;
                float avail = Mathf.Min(Spec.maxDriveForce, Spec.maxPower / Mathf.Max(s, 1f));
                Load = Mathf.Lerp(Load, Mathf.Clamp01(need / avail * 1.2f), 0.2f);
                // Braking: decelerating harder than drag and engine braking alone would (~1 g of brakes = full).
                float coast = (Spec.drag * s * s + Spec.engineBraking) / Spec.mass;
                // (Snapshots make the finite-difference deceleration noisy: a margin and slow smoothing.)
                float brakeTarget = ForwardSpeed > 3f ? Mathf.Clamp01((-_accel - coast - 3f) / 28f) : 0f;
                Braking = Mathf.Lerp(Braking, brakeTarget, 0.1f);
            }

            // ---- wheels
            float rayLen = Spec.restLength + Spec.wheelRadius + 0.25f;
            int grass = 0, kerb = 0;
            float spinUp = 0f;
            var kerbs = KerbMap.Current;
            Vector3 com = _rb.worldCenterOfMass;
            float rearAlpha = 0f;
            for (int i = 3; i >= 0; i--) // rears first: a proxy's fronts borrow their slip angle (steer is unknown)
            {
                ref var wh = ref Wheels[i];
                Vector3 origin = pos + rot * MountLocal(i);
                wh.grounded = Physics.Raycast(origin, -up, out var hit, rayLen, _car.groundMask, QueryTriggerInteraction.Ignore);
                if (!wh.grounded) { wh.slip = 0f; wh.onGrass = wh.onKerb = false; continue; }
                wh.point = hit.point;
                wh.hitDistance = hit.distance;
                wh.normal = hit.normal;
                wh.surface = TrackSurfaces.Of(hit.collider, _car.roadSurface);
                wh.onGrass = wh.surface != Surface.Tarmac;
                if (wh.onGrass) grass++;
                wh.onKerb = kerbs != null && kerbs.IsOnKerb(hit.point);
                if (wh.onKerb) kerb++;
                wh.velocity = v + Vector3.Cross(w, hit.point - com);

                bool front = i < 2;
                Vector3 wf = front && simulated ? Quaternion.AngleAxis(_car.SteerAngle, up) * fwd : fwd;
                Vector3 wr = Vector3.Cross(up, wf);
                float vf = Vector3.Dot(wh.velocity, wf), vl = Vector3.Dot(wh.velocity, wr);
                float alpha = Mathf.Atan2(Mathf.Abs(vl), Mathf.Max(Mathf.Abs(vf), 4f)) * Mathf.Rad2Deg;
                if (!front) rearAlpha = Mathf.Max(rearAlpha, alpha);
                else if (!simulated) alpha = rearAlpha;
                float slip = Mathf.InverseLerp(slipAngleRange.x, slipAngleRange.y, alpha);
                // Launch wheelspin on the rear: lots of throttle at low speed.
                if (!front && ForwardSpeed > -1f && ForwardSpeed < 22f)
                {
                    float launch = Load * Mathf.InverseLerp(22f, 4f, ForwardSpeed) * 0.7f;
                    spinUp = Mathf.Max(spinUp, launch);
                    slip = Mathf.Max(slip, launch);
                }
                // Hardly any squeal while barely moving.
                wh.slip = slip * Mathf.InverseLerp(1.5f, 6f, wh.velocity.magnitude);
            }
            WheelsOnGrass = grass;
            WheelsOnKerb = kerb;
            Wheelspin = spinUp;
            // Wheelspin revs the engine past what the road speed says.
            float spin = Mathf.Max(Wheels[2].slip, Wheels[3].slip) * Load;
            if (Gear > 0) Rpm = Mathf.Max(Rpm, Mathf.Lerp(Spec.idleRpm, Spec.maxRpm, spin * 0.85f));
        }
    }
}
