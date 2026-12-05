using System;
using UnityEngine;

namespace RubberbandRacing.Track
{
    /// <summary>Tuning for the band → circuit pipeline. All distances are in metres at track scale.</summary>
    [Serializable]
    public class TrackGenSettings
    {
        [Header("Size")]
        [Tooltip("Lap length the track is scaled to (the band's own size only picks the shape).")]
        public float targetLength = 4000f;
        public float minLength = 2500f;
        public float maxLength = 6000f;

        [Header("Road")]
        public float trackWidth = 14f;
        [Tooltip("Extra gap between the edges of two road sections that are not adjacent along the lap.")]
        public float separationMargin = 10f;
        public float minCornerRadius = 18f;

        [Header("Pipeline")]
        [Tooltip("Point spacing used while smoothing/relaxing.")]
        public float workSpacing = 8f;
        [Tooltip("Spacing of the spline knots (= the synced control points).")]
        public float knotSpacing = 10f;
        public int initialSmoothPasses = 12;
        public int relaxIterations = 80;

        [Header("Crossings")]
        [Tooltip("Crossings at least this steep (degrees) become bridges; shallower ones are untangled.")]
        public float bridgeMinAngle = 35f;
        [Tooltip("Every steep crossing (a loop in the band) becomes a bridge, up to this many; beyond it the shallowest are untangled.")]
        public int maxBridges = 6;
        [Tooltip("Height of the upper road above the lower one.")]
        public float bridgeClearance = 8f;
        [Tooltip("Length of each ramp up to / down from the flat top.")]
        public float bridgeRampLength = 160f;

        [Header("Start grid")]
        [Tooltip("Straight track needed behind the start line for the grid.")]
        public float gridLength = 200f;
        [Tooltip("Straight track needed ahead of the start line (so it isn't at a corner entry).")]
        public float gridAheadLength = 40f;
        [Tooltip("Max total heading change (degrees) over the grid length for it to count as straight.")]
        public float gridMaxHeadingChange = 12f;
        public float gridMaxHeightChange = 1.5f;

        [Header("Elevation (hills)")]
        [Tooltip("Off = flat track with ramped bridges only (the pre-M6c behaviour).")]
        public bool hills = true;
        [Tooltip("Total height range of the field along the lap before shaping (m); the seed picks a value in this range.")]
        public float reliefMin = 16f;
        public float reliefMax = 50f;
        [Tooltip("Height features shorter than about 3× this (m) are smoothed out.")]
        public float elevationSmoothing = 40f;
        [Tooltip("Steepest grade the shaping aims for (the validator allows 12 %).")]
        public float maxGradeTarget = 0.09f;
        [Tooltip("Max vertical acceleration over a crest at the estimated speed there, in g (cars must stay planted).")]
        public float crestMaxG = 0.65f;
        [Tooltip("Smallest radius of a dip (compression), m.")]
        public float minSagRadius = 250f;
        [Tooltip("Steepest ground slope allowed between two nearby, unconnected road sections.")]
        public float embankmentSlope = 0.5f;

        [Header("Speed estimate (mirrors the default CarSpec; used to size crests)")]
        public float speedGrip = 1.36f;
        public float speedDownforcePerMass = 0.0029f;
        public float speedMax = 92f;
        public float speedBrake = 22f;
        public float speedMaxAccel = 17.5f;
        public float speedPowerPerMass = 937f;
        public float speedDragPerMass = 0.00125f;

        public float MinSeparation => trackWidth + separationMargin;

        public TrackGenSettings Clone() => (TrackGenSettings)MemberwiseClone();

        /// <summary>Two points closer than this along the lap are "the same section" for near-miss checks.</summary>
        public float NeighbourhoodArc => Mathf.Max(Mathf.PI * minCornerRadius * 1.2f, MinSeparation * 2.5f);
    }
}
