using System.Collections.Generic;
using System.Threading.Tasks;
using RubberbandRacing.Track;
using UnityEngine;

namespace RubberbandRacing.Race
{
    /// <summary>
    /// The circuit of the current round: the generated track plus its start grid. Generation is deterministic, so
    /// the host and every client build identical copies from the winning band shape. The last result is cached, so
    /// the host's server code and its own client view share one copy. Generation runs on worker threads (M6l).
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

        // Generations started or done, newest last (M6l: the host starts every candidate's while the vote runs, so the
        // winner's is ready when it ends; clients generate the winner's off the main thread).
        static readonly List<(Vector2[] shape, Task<RaceTrack> task)> _cache = new List<(Vector2[], Task<RaceTrack>)>();
        const int CacheSize = 12;

        /// <summary>Starts generating the track for a band shape on a worker thread (or returns the one started already).</summary>
        public static Task<RaceTrack> Prepare(Vector2[] shape)
        {
            if (shape == null) return Task.FromResult<RaceTrack>(null);
            lock (_cache)
            {
                for (int i = _cache.Count - 1; i >= 0; i--)
                    if (Same(_cache[i].shape, shape)) return _cache[i].task;
                var copy = (Vector2[])shape.Clone();
                var task = Task.Run(() => new RaceTrack(copy));
                _cache.Add((copy, task));
                if (_cache.Count > CacheSize) _cache.RemoveAt(0);
                return task;
            }
        }

        /// <summary>The track for a band shape if it is ready; otherwise starts it (see <see cref="Prepare"/>) and returns false.</summary>
        public static bool TryGet(Vector2[] shape, out RaceTrack track)
        {
            var task = Prepare(shape);
            track = task.IsCompleted ? Result(task) : null;
            return task.IsCompleted;
        }

        /// <summary>Generates (or waits for the copy already started for) the track for a band shape.</summary>
        public static RaceTrack Generate(Vector2[] shape) => shape == null ? null : Result(Prepare(shape));

        static RaceTrack Result(Task<RaceTrack> task)
        {
            try { return task.Result; }
            catch (System.AggregateException e) { throw e.InnerException ?? e; }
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
