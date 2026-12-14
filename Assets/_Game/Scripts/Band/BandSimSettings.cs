using System;
using UnityEngine;

namespace RubberbandRacing.Band
{
    /// <summary>
    /// Tuning for the Verlet rubber band. All lengths in metres (real tabletop scale).
    /// Friction values are decelerations (m/s²); "stiffness" values are per-iteration fractions (0..1).
    /// </summary>
    [Serializable]
    public class BandSimSettings
    {
        [Header("Shape")]
        [Range(16, 128)] public int nodeCount = 64;
        [Tooltip("Relaxed circumference (m). ~0.2–0.25 m maps to a 3–5 km lap.")]
        public float restCircumference = 0.24f;
        [Tooltip("Visual / floor-contact radius of the rubber strand (m).")]
        public float tubeRadius = 0.0012f;
        [Tooltip("Radius used for self-collision between nodes (m). Keep ≥ ~0.55 × segment length so strands can't slip between nodes.")]
        public float collisionRadius = 0.0022f;

        [Header("Launch shape")]
        [Tooltip("How much a full pull elongates the band at release (aspect ratio added).")]
        public float launchElongation = 0.5f;
        [Tooltip("Random extra aspect ratio at release.")]
        public float launchAspectJitter = 0.4f;
        [Tooltip("Amplitude of random low-frequency wobble at release.")]
        public float launchWobble = 0.15f;
        [Tooltip("Max random tilt of the band plane at release (deg).")]
        public float launchTilt = 30f;
        [Tooltip("Max random tumble spin about horizontal axes (rad/s).")]
        public float launchTumble = 4f;

        [Header("Air chaos")]
        [Tooltip("Strength of the seeded air turbulence that bends the band in flight (m/s², varies per throw). 0 = off.")]
        public float airChaos = 12f;
        [Tooltip("Strength of sudden local gusts that kick one stretch of the band in flight (m/s²).")]
        public float airGust = 25f;

        [Header("Solver")]
        [Tooltip("Fixed simulation step (s).")]
        public float stepDt = 1f / 300f;
        [Range(1, 20)] public int iterations = 6;
        [Tooltip("Max fixed steps per frame (avoids spiral of death).")]
        public int maxStepsPerFrame = 40;

        [Header("Elasticity")]
        [Range(0f, 1f)] public float stretchStiffness = 0.3f;
        [Range(0f, 1f)] public float compressStiffness = 0.25f;
        [Tooltip("Max turning angle between neighbouring segments (deg). Prevents micro-kinks.")]
        [Range(10f, 120f)] public float maxBendAngle = 32f;
        [Tooltip("Soft pull toward a smooth loop (rubber's own springiness). Friction holds shapes on the floor.")]
        [Range(0f, 0.2f)] public float straightenStiffness = 0.05f;

        [Header("Environment")]
        public float gravity = 9.81f;
        [Tooltip("Fraction of velocity lost per second in the air.")]
        public float airDrag = 0.35f;
        [Tooltip("Deceleration that static friction can resist (m/s²). Higher = tugs stay more local.")]
        public float staticFriction = 22f;
        [Tooltip("Sliding friction deceleration (m/s²).")]
        public float kineticFriction = 5f;
        [Tooltip("Extra fraction of sliding motion removed per step once the band has landed and is being tugged (rubber grips the floor).")]
        [Range(0f, 0.9f)] public float tugGrip = 0.5f;
        [Range(0f, 1f)] public float restitution = 0.05f;
        [Tooltip("Impact speed below which the floor does not bounce (m/s).")]
        public float bounceThreshold = 0.25f;

        [Header("Pinch / tug")]
        [Tooltip("Fraction of the remaining distance the pinched node moves toward the cursor per step.")]
        [Range(0.01f, 1f)] public float pinchFollow = 0.12f;
        [Tooltip("Max speed of the pinched point (m/s): fast mouse moves lag instead of yanking.")]
        public float pinchMaxSpeed = 0.3f;
        [Tooltip("How high the pinched point is lifted (m), so it can be pulled over the band.")]
        public float pinchLift = 0.005f;
        [Tooltip("Average strain of the segments around the pinch at which it slips out (0.6 = 60% stretched).")]
        public float slipStrain = 0.75f;
        [Tooltip("Tension must stay at the slip point this long (s) before slipping; brief spikes from quick moves are tolerated.")]
        public float slipDelay = 0.12f;
        [Tooltip("Tension (× slip point) that slips immediately.")]
        public float instantSlipTension = 1.6f;
        [Tooltip("How many segments either side of the pinch count toward tension.")]
        [Range(1, 6)] public int tensionSpan = 2;

        [Header("Settling")]
        [Tooltip("Max node speed (m/s) that counts as at rest.")]
        public float restSpeed = 0.012f;
        [Tooltip("Time at rest (s) before the band counts as settled and goes to sleep.")]
        public float settleTime = 0.5f;

        public float RestSegmentLength => restCircumference / nodeCount;
    }
}
