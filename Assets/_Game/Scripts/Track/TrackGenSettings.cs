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
        public int maxBridges = 2;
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

        public float MinSeparation => trackWidth + separationMargin;

        /// <summary>Two points closer than this along the lap are "the same section" for near-miss checks.</summary>
        public float NeighbourhoodArc => Mathf.Max(Mathf.PI * minCornerRadius * 1.2f, MinSeparation * 2.5f);
    }
}
