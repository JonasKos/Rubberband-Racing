using RubberbandRacing.Track;
using UnityEngine;

namespace RubberbandRacing.Race
{
    /// <summary>
    /// The circuit of the current round: the generated track plus its start grid. Generation is deterministic, so
    /// the host and every client build identical copies from the winning band shape. The last result is cached, so
    /// the host's server code and its own client view share one copy.
    /// </summary>
    public class RaceTrack
    {
        public readonly Vector2[] bandShape;
        public readonly TrackGenSettings settings;
        public readonly TrackGenResult result;
        public readonly StartGrid grid;
        /// <summary>Races run clockwise; true when that is against the samples' native order.</summary>
        public readonly bool clockwiseReversed;

        public TrackSamples Samples => result.samples;
        public TrackLayout Layout => result.layout;
        public float Width => settings.trackWidth;
        public bool Valid => result.samples != null && grid != null;

        /// <summary>The track of the round in progress (set once the vote has a winner; null in the lobby).</summary>
        public static RaceTrack Current { get; set; }

        static RaceTrack _cache;

        RaceTrack(Vector2[] shape)
        {
            bandShape = (Vector2[])shape.Clone();
            settings = new TrackGenSettings();
            result = TrackGenerator.Generate(shape, settings);
            if (result.samples != null)
            {
                grid = new StartGrid(result.samples, settings);
                clockwiseReversed = StartGrid.ClockwiseIsReversed(result.samples);
            }
        }

        /// <summary>Generates (or returns the cached copy of) the track for a band shape.</summary>
        public static RaceTrack Generate(Vector2[] shape)
        {
            if (shape == null) return null;
            if (_cache != null && Same(_cache.bandShape, shape)) return _cache;
            _cache = new RaceTrack(shape);
            return _cache;
        }

        static bool Same(Vector2[] a, Vector2[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        /// <summary>Band-space (floor) point → track world point. Heights scale too.</summary>
        public Vector3 BandToTrack(Vector3 band)
        {
            var l = Layout;
            return new Vector3((band.x - l.bandCentroid.x) * l.scale, band.y * l.scale, (band.z - l.bandCentroid.y) * l.scale);
        }

        /// <summary>Track world point → band-space (floor) point.</summary>
        public Vector3 TrackToBand(Vector3 track)
        {
            var l = Layout;
            float s = Mathf.Max(l.scale, 1e-3f);
            return new Vector3(track.x / s + l.bandCentroid.x, track.y / s, track.z / s + l.bandCentroid.y);
        }
    }
}
