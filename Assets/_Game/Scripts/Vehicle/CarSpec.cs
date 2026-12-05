using UnityEngine;

namespace RubberbandRacing.Vehicle
{
    /// <summary>All tuning for the arcade F1 car (plan 3.7). SI units: metres, kg, newtons, seconds.</summary>
    [CreateAssetMenu(menuName = "Rubberband Racing/Car Spec", fileName = "CarSpec")]
    public class CarSpec : ScriptableObject
    {
        [Header("Body")]
        public float mass = 800f;
        [Tooltip("Centre of mass relative to the car root (root sits at ground level, mid-wheelbase).")]
        public Vector3 centerOfMass = new Vector3(0f, 0.25f, -0.15f);
        public float wheelbase = 3.6f;
        public float trackWidth = 1.6f;
        public float wheelRadius = 0.33f;

        [Header("Suspension (per wheel)")]
        [Tooltip("Wheel mount height above the root; the ray starts here.")]
        public float mountHeight = 0.65f;
        public float restLength = 0.3f;
        public float springRate = 120000f;
        public float damperRate = 7000f;
        [Tooltip("Anti-roll bar stiffness (N per metre of compression difference across an axle).")]
        public float antiRoll = 40000f;

        [Header("Tyres")]
        [Tooltip("Peak friction coefficient of the slicks.")]
        public float grip = 1.7f;
        [Tooltip("Lateral force (× grip × load) against slip angle in degrees (simplified Pacejka).")]
        public AnimationCurve lateralCurve = new AnimationCurve(
            new Keyframe(0f, 0f, 0.3f, 0.3f), new Keyframe(5f, 0.95f), new Keyframe(8f, 1f),
            new Keyframe(15f, 0.88f), new Keyframe(35f, 0.75f), new Keyframe(90f, 0.7f));
        [Tooltip("Rear tyres get this much of the front's lateral grip (< 1 oversteers).")]
        public float rearGripBias = 1.05f;
        [Tooltip("Slip angles are computed with at least this forward speed, so parking speeds stay calm.")]
        public float minSlipSpeed = 4f;

        [Header("Engine & brakes")]
        public float maxPower = 750000f;
        public float maxDriveForce = 14000f;
        public float maxBrakeForce = 42000f;
        [Range(0f, 1f)] public float frontBrakeBias = 0.58f;
        public float engineBraking = 1500f;
        public float rollingResistance = 120f;
        public float reverseSpeed = 12f;

        [Header("Aero")]
        [Tooltip("Downforce = k·v² (N). 2.3 gives ~2.5× weight at 330 km/h.")]
        public float downforce = 2.3f;
        [Range(0f, 1f)] public float downforceFrontShare = 0.45f;
        [Tooltip("Drag = c·v² (N). With the power above this tops out near 330 km/h.")]
        public float drag = 1.0f;

        [Header("Steering & assists")]
        public float maxSteerAngle = 20f;
        [Tooltip("Steer angle is divided by (1 + speed / this). Lower = less sensitive at speed.")]
        public float steerSpeedFalloff = 30f;
        public float steerRate = 4f;
        public float steerReturnRate = 6f;
        [Tooltip("How much the front wheels turn toward the direction of travel when the rear slides.")]
        [Range(0f, 1f)] public float counterSteerAssist = 0.6f;
        [Tooltip("Body slip (degrees) allowed before the counter-steer assist starts.")]
        public float counterSteerDeadzone = 5f;
        [Tooltip("Yaw damping torque per rad/s, scaled by mass.")]
        public float yawDamping = 0.6f;
        public bool abs = true;
        public bool tractionControl = true;

        [Header("Off track")]
        public float grassGrip = 0.55f;
        [Tooltip("Extra drag on grass (N per m/s per wheel on grass). Not a tyre force.")]
        public float grassDrag = 25f;
        [Tooltip("Gravel run-off (M6f): less grip than grass and much more drag, so a trap catches a car that runs wide.")]
        public float gravelGrip = 0.45f;
        public float gravelDrag = 40f;

        [Header("Gearbox (sound/HUD only)")]
        [Tooltip("Top speed of each gear in km/h.")]
        public float[] gearTopSpeeds = { 95f, 130f, 165f, 200f, 235f, 270f, 305f, 345f };
        public float idleRpm = 4000f;
        public float maxRpm = 12500f;

        /// <summary>Automatic gearbox: gear (1-based) and engine rpm for a forward speed.</summary>
        public int GearFor(float kmh, out float rpm)
        {
            var tops = gearTopSpeeds;
            int g = 0;
            while (g < tops.Length - 1 && kmh > tops[g] * 0.98f) g++;
            rpm = Mathf.Clamp(maxRpm * kmh / tops[g], idleRpm, maxRpm);
            return g + 1;
        }

        public static CarSpec CreateDefault()
        {
            var s = CreateInstance<CarSpec>();
            s.name = "CarSpec (default)";
            return s;
        }
    }
}
