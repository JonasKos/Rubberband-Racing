using RubberbandRacing.Track;
using RubberbandRacing.Vehicle;
using UnityEngine;

namespace RubberbandRacing.Race
{
    /// <summary>
    /// Simple centreline driver: pure-pursuit steering toward a point ahead, and a speed target from the
    /// curvature ahead (grip incl. downforce), braking early enough to make each corner. A dev tool for
    /// testing tracks and car tuning (P in the time trial); the start of the M7 bots.
    /// </summary>
    public class CarAutopilot
    {
        readonly TrackSamples _t;
        readonly float _dir;
        public float lookAheadBase = 8f;
        public float lookAheadPerSpeed = 0.35f;
        public float gripUse = 0.8f;
        public float brakeDecel = 22f;
        public float brakeHorizon = 400f;

        public CarAutopilot(TrackSamples samples, bool reversed)
        {
            _t = samples;
            _dir = reversed ? -1f : 1f;
        }

        public CarInput Drive(CarController car, float trackDistance)
        {
            var spec = car.spec;
            Transform tr = car.transform;
            float v = Mathf.Max(0f, car.ForwardSpeed);

            // Steering: aim at a point ahead on the centreline.
            float ahead = lookAheadBase + lookAheadPerSpeed * v;
            _t.Evaluate(trackDistance + ahead * _dir, out var target, out _, out _);
            Vector3 local = tr.InverseTransformPoint(target);
            float wantAngle = Mathf.Atan2(local.x, Mathf.Max(local.z, 0.1f)) * Mathf.Rad2Deg;
            float maxAngle = spec.maxSteerAngle / (1f + v / spec.steerSpeedFalloff);
            float steer = Mathf.Clamp(wantAngle * 1.6f / Mathf.Max(maxAngle, 0.5f), -1f, 1f);

            // Speed: the slowest corner within braking reach.
            float mu = spec.grip * gripUse, g = 9.81f, aero = spec.downforce / spec.mass;
            float targetSpeed = float.MaxValue;
            for (float s = 0f; s < brakeHorizon; s += _t.spacing * 2f)
            {
                float k = Mathf.Abs(_t.curvature[_t.IndexAt(trackDistance + s * _dir)]);
                float denom = k - mu * aero;
                if (denom <= 1e-5f) continue;
                float vCorner = Mathf.Sqrt(mu * g / denom);
                targetSpeed = Mathf.Min(targetSpeed, Mathf.Sqrt(vCorner * vCorner + 2f * brakeDecel * s));
            }

            float throttle = 0f, brake = 0f;
            if (v < targetSpeed - 1f) throttle = 1f;
            else if (v > targetSpeed + 1.5f) brake = Mathf.Clamp01((v - targetSpeed) / 6f);
            return new CarInput { throttle = throttle, brake = brake, steer = steer };
        }
    }
}
