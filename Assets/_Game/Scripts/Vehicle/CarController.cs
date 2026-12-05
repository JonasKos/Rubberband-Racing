using RubberbandRacing.Track;
using UnityEngine;

namespace RubberbandRacing.Vehicle
{
    /// <summary>Driver commands for one physics step. Filled by the local player, a bot, or (M5) the network.</summary>
    public struct CarInput
    {
        /// <summary>0..1</summary>
        public float throttle;
        /// <summary>0..1. Held at a standstill it reverses.</summary>
        public float brake;
        /// <summary>-1 (left) .. 1 (right)</summary>
        public float steer;
    }

    /// <summary>
    /// Arcade F1 car (plan 3.7): a Rigidbody on four raycast wheels with stiff spring-damper suspension,
    /// slip-angle lateral tyre forces from an AnimationCurve, throttle/brake longitudinal forces, both
    /// scaled by wheel load and clamped to a friction circle. Downforce and drag grow with v².
    /// Assists: speed-sensitive steering, counter-steer, yaw damping, ABS and traction control.
    /// The root sits at ground level halfway along the wheelbase. Wheel order: FL, FR, RL, RR.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class CarController : MonoBehaviour
    {
        public CarSpec spec;
        [Tooltip("Wheel meshes (FL, FR, RL, RR), children of the car; positioned, steered and spun from the sim.")]
        public Transform[] wheelVisuals = new Transform[4];
        [Tooltip("Layers the wheels stand on. The car itself should be on a layer left out of this.")]
        public LayerMask groundMask = ~(1 << 2);
        [Tooltip("Wheel hits on this collider count as tarmac; registered colliders (gravel) have their own surface, anything else is grass. Null = everything is tarmac.")]
        public Collider roadSurface;

        public CarInput input;

        /// <summary>Speed along the car's nose (m/s, negative when reversing).</summary>
        public float ForwardSpeed { get; private set; }
        public float SpeedKmh => Mathf.Abs(ForwardSpeed) * 3.6f;
        /// <summary>1-based; -1 = reverse.</summary>
        public int Gear { get; private set; } = 1;
        public float Rpm { get; private set; }
        public float SteerAngle { get; private set; }
        public int WheelsOnGround { get; private set; }
        /// <summary>Wheels off the tarmac (grass or gravel).</summary>
        public int WheelsOnGrass { get; private set; }
        public int WheelsOnGravel { get; private set; }
        public bool Reversing { get; private set; }
        public Rigidbody Body => _rb;

        struct WheelState
        {
            public bool grounded, onGrass;
            public Surface surface;
            public float compression, lastCompression, spin;
            public RaycastHit hit;
        }

        Rigidbody _rb;
        readonly WheelState[] _w = new WheelState[4];
        readonly float[] _load = new float[4];
        float _steerInput;

        void Awake()
        {
            if (!spec) spec = CarSpec.CreateDefault();
            _rb = GetComponent<Rigidbody>();
            ApplySpec();
        }

        public void ApplySpec()
        {
            _rb.mass = spec.mass;
            _rb.centerOfMass = spec.centerOfMass;
            _rb.interpolation = RigidbodyInterpolation.Interpolate;
            _rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            _rb.linearDamping = 0f;
            _rb.angularDamping = 0.05f;
            _rb.maxAngularVelocity = 20f;
        }

        Vector3 MountLocal(int i) => new Vector3(
            (i % 2 == 0 ? -0.5f : 0.5f) * spec.trackWidth,
            spec.mountHeight,
            (i < 2 ? 0.5f : -0.5f) * spec.wheelbase);

        /// <summary>Place the car (e.g. on the grid or after a reset) with no motion.</summary>
        public void Teleport(Vector3 position, Quaternion rotation)
        {
            _rb.linearVelocity = Vector3.zero;
            _rb.angularVelocity = Vector3.zero;
            _rb.position = position;
            _rb.rotation = rotation;
            transform.SetPositionAndRotation(position, rotation);
            _steerInput = 0f;
            for (int i = 0; i < 4; i++) { _w[i].compression = _w[i].lastCompression = 0f; }
            Physics.SyncTransforms();
        }

        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            var s = spec;
            Transform tr = transform;
            Vector3 up = tr.up, fwd = tr.forward, right = tr.right;
            Vector3 v = _rb.linearVelocity;
            ForwardSpeed = Vector3.Dot(v, fwd);
            float lateralSpeed = Vector3.Dot(v, right);

            // ---- steering: rate-limited input, less lock at speed, plus counter-steer toward the slide
            float target = Mathf.Clamp(input.steer, -1f, 1f);
            bool returning = Mathf.Abs(target) < Mathf.Abs(_steerInput) || target * _steerInput < 0f;
            _steerInput = Mathf.MoveTowards(_steerInput, target, (returning ? s.steerReturnRate : s.steerRate) * dt);
            float steer = _steerInput * s.maxSteerAngle / (1f + Mathf.Abs(ForwardSpeed) / s.steerSpeedFalloff);
            if (ForwardSpeed > 5f)
            {
                // Only past the deadzone: normal cornering has a few degrees of body slip that must not
                // eat into the steering; a real slide gets caught.
                float bodySlip = Mathf.Atan2(lateralSpeed, ForwardSpeed) * Mathf.Rad2Deg;
                float excess = Mathf.Max(0f, Mathf.Abs(bodySlip) - s.counterSteerDeadzone);
                steer += s.counterSteerAssist * excess * Mathf.Sign(bodySlip);
            }
            SteerAngle = Mathf.Clamp(steer, -s.maxSteerAngle, s.maxSteerAngle);

            // ---- driver intent
            Reversing = input.brake > 0.1f && input.throttle < 0.1f && ForwardSpeed < 0.5f;
            float driveTotal = 0f, brake = Reversing ? 0f : Mathf.Clamp01(input.brake);
            if (Reversing)
            {
                if (ForwardSpeed > -s.reverseSpeed) driveTotal = -input.brake * s.maxDriveForce * 0.35f;
            }
            else
            {
                driveTotal = Mathf.Clamp01(input.throttle) * Mathf.Min(s.maxDriveForce, s.maxPower / Mathf.Max(Mathf.Abs(ForwardSpeed), 1f));
            }

            // ---- suspension raycasts
            float rayLen = s.restLength + s.wheelRadius;
            int grounded = 0, grass = 0, gravel = 0;
            for (int i = 0; i < 4; i++)
            {
                ref var w = ref _w[i];
                Vector3 origin = tr.TransformPoint(MountLocal(i));
                w.lastCompression = w.compression;
                w.grounded = Physics.Raycast(origin, -up, out w.hit, rayLen, groundMask, QueryTriggerInteraction.Ignore);
                w.compression = w.grounded ? Mathf.Min(rayLen - w.hit.distance, s.restLength) : 0f;
                w.surface = w.grounded ? TrackSurfaces.Of(w.hit.collider, roadSurface) : Surface.Tarmac;
                w.onGrass = w.surface != Surface.Tarmac;
                if (w.grounded) grounded++;
                if (w.onGrass) grass++;
                if (w.surface == Surface.Gravel) gravel++;
            }
            WheelsOnGround = grounded;
            WheelsOnGrass = grass;
            WheelsOnGravel = gravel;

            for (int i = 0; i < 4; i++)
            {
                ref var w = ref _w[i];
                if (!w.grounded) { _load[i] = 0f; continue; }
                float compVel = (w.compression - w.lastCompression) / dt;
                _load[i] = s.springRate * w.compression + s.damperRate * compVel;
            }
            for (int axle = 0; axle < 2; axle++)
            {
                int l = axle * 2, r = l + 1;
                float ar = (_w[l].compression - _w[r].compression) * s.antiRoll;
                if (_w[l].grounded) _load[l] += ar;
                if (_w[r].grounded) _load[r] -= ar;
            }

            // ---- tyres
            float quarterMass = s.mass * 0.25f;
            for (int i = 0; i < 4; i++)
            {
                ref var w = ref _w[i];
                float load = Mathf.Max(0f, _load[i]);
                _load[i] = load;
                if (!w.grounded) continue;

                Vector3 n = w.hit.normal, p = w.hit.point;
                _rb.AddForceAtPosition(up * load, p);

                bool front = i < 2;
                Vector3 wheelFwd = front ? Quaternion.AngleAxis(SteerAngle, up) * fwd : fwd;
                wheelFwd = Vector3.ProjectOnPlane(wheelFwd, n).normalized;
                Vector3 wheelRight = Vector3.Cross(n, wheelFwd);
                Vector3 pv = _rb.GetPointVelocity(p);
                float vf = Vector3.Dot(pv, wheelFwd), vl = Vector3.Dot(pv, wheelRight);

                float mu = s.grip * (front ? 1f : s.rearGripBias) * (w.surface == Surface.Gravel ? s.gravelGrip : w.onGrass ? s.grassGrip : 1f);
                float maxF = mu * load;

                // Lateral: slip angle → curve. Also never more than what stops the sideways motion this step.
                float alpha = Mathf.Atan2(vl, Mathf.Max(Mathf.Abs(vf), s.minSlipSpeed)) * Mathf.Rad2Deg;
                float fy = -Mathf.Sign(alpha) * s.lateralCurve.Evaluate(Mathf.Abs(alpha)) * maxF;
                float stopLat = Mathf.Abs(vl) * quarterMass / dt;
                fy = Mathf.Clamp(fy, -stopLat, stopLat);

                // Longitudinal: drive (rear), brakes, engine braking, rolling resistance, grass drag.
                float fx = front ? 0f : driveTotal * 0.5f;
                bool braking = brake > 0f;
                float resist = brake * s.maxBrakeForce * 0.5f * (front ? s.frontBrakeBias : 1f - s.frontBrakeBias);
                resist += s.rollingResistance;
                if (!front && input.throttle < 0.05f && vf > 1f) resist += s.engineBraking * 0.5f;
                float stopLong = Mathf.Abs(vf) * quarterMass / dt;
                fx -= Mathf.Sign(vf) * Mathf.Min(resist, stopLong);

                // Friction circle. With TC/ABS the longitudinal force gives way and cornering grip is kept;
                // without, the whole tyre slides (sliding friction ~85 %).
                float total = Mathf.Sqrt(fx * fx + fy * fy);
                if (total > maxF && total > 1e-3f)
                {
                    bool assisted = (braking && s.abs) || (!braking && fx * vf >= 0f && s.tractionControl);
                    if (assisted)
                    {
                        float room = Mathf.Sqrt(Mathf.Max(0f, maxF * maxF - fy * fy));
                        fx = Mathf.Sign(fx) * Mathf.Min(Mathf.Abs(fx), room * 0.97f);
                    }
                    else
                    {
                        float k = maxF / total * 0.85f;
                        fx *= k;
                        fy *= k;
                    }
                }

                _rb.AddForceAtPosition(wheelFwd * fx + wheelRight * fy, p);
                // Ploughing through grass: drag on the car, not a tyre force (so it doesn't eat cornering grip).
                if (w.onGrass)
                {
                    float drag = w.surface == Surface.Gravel ? s.gravelDrag : s.grassDrag;
                    _rb.AddForceAtPosition(-wheelFwd * (Mathf.Sign(vf) * Mathf.Min(drag * Mathf.Abs(vf), stopLong)), p);
                }
                w.spin += vf / s.wheelRadius * dt * Mathf.Rad2Deg;
            }

            // ---- aero
            float v2 = ForwardSpeed * ForwardSpeed;
            if (grounded > 0)
            {
                float df = s.downforce * v2;
                Vector3 frontAxle = tr.TransformPoint(new Vector3(0f, 0.2f, s.wheelbase * 0.5f));
                Vector3 rearAxle = tr.TransformPoint(new Vector3(0f, 0.2f, -s.wheelbase * 0.5f));
                _rb.AddForceAtPosition(-up * df * s.downforceFrontShare, frontAxle);
                _rb.AddForceAtPosition(-up * df * (1f - s.downforceFrontShare), rearAxle);
            }
            float speed = v.magnitude;
            if (speed > 0.01f) _rb.AddForce(-v * (s.drag * speed));

            // ---- yaw damping (stability assist)
            if (grounded > 0)
            {
                float yawRate = Vector3.Dot(_rb.angularVelocity, up);
                _rb.AddTorque(-up * yawRate * s.yawDamping * s.mass);
            }

            UpdateGearbox();
            UpdateWheelVisuals(rayLen);
        }

        void UpdateGearbox()
        {
            float kmh = SpeedKmh;
            if (Reversing || ForwardSpeed < -0.5f) { Gear = -1; Rpm = Mathf.Lerp(spec.idleRpm, spec.maxRpm, kmh / 50f); return; }
            Gear = spec.GearFor(kmh, out float rpm);
            Rpm = rpm;
        }

        void UpdateWheelVisuals(float rayLen)
        {
            for (int i = 0; i < 4; i++)
            {
                var vis = wheelVisuals != null && i < wheelVisuals.Length ? wheelVisuals[i] : null;
                if (!vis) continue;
                var w = _w[i];
                float drop = w.grounded ? w.hit.distance - spec.wheelRadius : spec.restLength;
                Vector3 mount = MountLocal(i);
                vis.localPosition = mount - Vector3.up * drop;
                float steer = i < 2 ? SteerAngle : 0f;
                vis.localRotation = Quaternion.Euler(0f, steer, 0f) * Quaternion.Euler(w.spin, 0f, 0f);
            }
        }

        void OnDrawGizmosSelected()
        {
            if (!spec) return;
            for (int i = 0; i < 4; i++)
            {
                Vector3 o = transform.TransformPoint(MountLocal(i));
                Gizmos.color = Application.isPlaying && _w[i].onGrass ? Color.green : Color.yellow;
                Gizmos.DrawLine(o, o - transform.up * (spec.restLength + spec.wheelRadius));
            }
        }
    }
}
