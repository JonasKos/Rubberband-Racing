using System;
using RubberbandRacing.Track;
using UnityEngine;

namespace RubberbandRacing.Race
{
    /// <summary>
    /// Progress of one car along the lap (pure, no MonoBehaviour; the host will run one per car in M5).
    /// <list type="bullet">
    /// <item>Searches only near the previous progress, in 3D, so at a bridge it stays on the right level.</item>
    /// <item>Further than <see cref="lostDistance"/> from the centreline it is "lost": progress freezes. It
    /// re-acquires the track only where the change in progress (either way) is no more than the distance actually driven
    /// since (+ a margin), so cutting across the infield gains nothing. This replaces discrete checkpoints.</item>
    /// <item><see cref="RaceDistance"/> is measured in the race direction from the start line (negative on
    /// the grid). Line and sector crossings fire once each, with the crossing time interpolated.</item>
    /// </list>
    /// </summary>
    public class LapTracker
    {
        public const int Sectors = 3;

        readonly TrackSamples _t;
        readonly float _start;
        readonly float _dir;

        public float searchWindow = 60f;
        public float lostDistance = 35f;
        public float reacquireMargin = 40f;

        /// <summary>Distance along the samples' native order of the current progress point.</summary>
        public float TrackDistance { get; private set; }
        /// <summary>Signed distance from the centreline (m), positive = right of the race direction.</summary>
        public float Lateral { get; private set; }
        /// <summary>Distance driven in the race direction since the start line (negative on the grid).</summary>
        public float RaceDistance { get; private set; }
        public bool Lost { get; private set; }
        public bool WrongWay { get; private set; }
        /// <summary>Times the start/finish line has been crossed (the first crossing starts lap 1).</summary>
        public int LineCrossings { get; private set; }
        public float LapLength => _t.length;
        public bool Reversed => _dir < 0f;

        /// <summary>Line crossed (sector 0) or sector boundary 1, 2 crossed; arg = interpolated time.</summary>
        public event Action<int, double> SectorCrossed;

        float _nextBoundary;     // next race distance at which a sector boundary fires
        int _nextSector;
        float _drivenWhileLost;
        Vector3 _lastPos;
        double _lastTime;

        public LapTracker(TrackSamples samples, float startDistance, bool reversed, Vector3 spawnPosition, double time = 0)
        {
            _t = samples;
            _start = samples.Wrap(startDistance);
            _dir = reversed ? -1f : 1f;
            Place(spawnPosition, time);
        }

        /// <summary>Snap progress to the nearest point of the whole lap (spawn / teleport).</summary>
        public void Place(Vector3 position, double time)
        {
            int best = NearestIndex(position, 0, _t.Count);
            Refine(position, best, out float d, out float lateral);
            TrackDistance = d;
            Lateral = lateral * _dir;
            RaceDistance = SignedWrap((d - _start) * _dir);
            // Boundaries: line at 0, L/3, 2L/3, L, ...
            float sectorLen = _t.length / Sectors;
            int k = Mathf.FloorToInt(RaceDistance / sectorLen) + 1;
            _nextBoundary = k * sectorLen;
            _nextSector = ((k % Sectors) + Sectors) % Sectors;
            Lost = false;
            WrongWay = false;
            _lastPos = position;
            _lastTime = time;
        }

        /// <summary>The car was put back on the track at its current progress (reset): carry on from there.</summary>
        public void Recover(Vector3 position, double time)
        {
            Lost = false;
            _lastPos = position;
            _lastTime = time;
        }

        public void Update(Vector3 position, Vector3 velocity, double time)
        {
            float prevRace = RaceDistance;
            double prevTime = _lastTime;
            float moved = Vector3.Distance(position, _lastPos);
            _lastPos = position;
            _lastTime = time;

            // Local search around the current progress.
            int window = Mathf.CeilToInt(searchWindow / _t.spacing);
            int i0 = _t.IndexAt(TrackDistance);
            int best = NearestIndex(position, i0 - window, 2 * window + 1);
            Refine(position, best, out float d, out float lateral);
            float dist = Mathf.Sqrt(SqrDistance(position, d));

            if (!Lost && dist > lostDistance)
            {
                Lost = true;
                _drivenWhileLost = 0f;
            }

            if (Lost)
            {
                _drivenWhileLost += moved;
                // Anywhere on the lap within reach, as long as the progress gain is honest.
                int gb = NearestIndex(position, 0, _t.Count);
                Refine(position, gb, out float gd, out float glat);
                float gain = SignedWrap((gd - TrackDistance) * _dir);
                if (Mathf.Sqrt(SqrDistance(position, gd)) <= lostDistance && Mathf.Abs(gain) <= _drivenWhileLost + reacquireMargin)
                {
                    Lost = false;
                    d = gd;
                    lateral = glat;
                }
                else
                {
                    UpdateWrongWay(velocity);
                    return;
                }
            }

            float delta = SignedWrap((d - TrackDistance) * _dir);
            TrackDistance = d;
            Lateral = lateral * _dir;
            RaceDistance += delta;
            UpdateWrongWay(velocity);

            // Boundaries crossed this step (only moving forward past a new one counts).
            while (RaceDistance >= _nextBoundary)
            {
                float f = Mathf.Approximately(RaceDistance, prevRace) ? 1f : Mathf.Clamp01((_nextBoundary - prevRace) / (RaceDistance - prevRace));
                double at = prevTime + (time - prevTime) * f;
                if (_nextSector == 0) LineCrossings++;
                SectorCrossed?.Invoke(_nextSector, at);
                _nextSector = (_nextSector + 1) % Sectors;
                _nextBoundary += _t.length / Sectors;
            }
        }

        void UpdateWrongWay(Vector3 velocity)
        {
            _t.Evaluate(TrackDistance, out _, out var tan, out _);
            WrongWay = Vector3.Dot(velocity, tan * _dir) < -3f;
        }

        /// <summary>Centreline pose at the current progress, facing the race direction (for resets).</summary>
        public void ResetPose(out Vector3 position, out Quaternion rotation)
        {
            _t.Evaluate(TrackDistance, out position, out var tan, out _);
            rotation = Quaternion.LookRotation(tan * _dir, Vector3.up);
        }

        // ------------------------------------------------------------ helpers

        float SignedWrap(float d)
        {
            float L = _t.length;
            d %= L;
            if (d > L * 0.5f) d -= L;
            if (d < -L * 0.5f) d += L;
            return d;
        }

        /// <summary>Squared 3D distance from p to the centreline point at native distance d.</summary>
        float SqrDistance(Vector3 p, float d)
        {
            _t.Evaluate(d, out var c, out _, out _);
            return (p - c).sqrMagnitude;
        }

        /// <summary>Nearest sample in 3D among <paramref name="count"/> samples starting at <paramref name="from"/> (wraps).</summary>
        int NearestIndex(Vector3 p, int from, int count)
        {
            int n = _t.Count, best = 0;
            float bestSq = float.MaxValue;
            count = Mathf.Min(count, n);
            for (int k = 0; k < count; k++)
            {
                int i = ((from + k) % n + n) % n;
                float sq = (_t.positions[i] - p).sqrMagnitude;
                if (sq < bestSq) { bestSq = sq; best = i; }
            }
            return best;
        }

        /// <summary>Project onto the two segments around sample <paramref name="i"/> (XZ); native distance + lateral.</summary>
        void Refine(Vector3 p, int i, out float distance, out float lateral)
        {
            int n = _t.Count;
            float bestSq = float.MaxValue;
            distance = i * _t.spacing;
            lateral = 0f;
            Vector2 w = new Vector2(p.x, p.z);
            for (int k = -1; k <= 0; k++)
            {
                int a = (i + k + n) % n, b = (a + 1) % n;
                Vector2 pa = new Vector2(_t.positions[a].x, _t.positions[a].z), pb = new Vector2(_t.positions[b].x, _t.positions[b].z);
                Vector2 ab = pb - pa;
                float f = Mathf.Clamp01(Vector2.Dot(w - pa, ab) / Mathf.Max(ab.sqrMagnitude, 1e-9f));
                Vector2 q = pa + ab * f;
                float sq = (w - q).sqrMagnitude;
                if (sq < bestSq)
                {
                    bestSq = sq;
                    distance = (a + f) * _t.spacing;
                    Vector3 r = _t.rights[a];
                    lateral = Vector2.Dot(w - q, new Vector2(r.x, r.z));
                }
            }
            distance = _t.Wrap(distance);
        }
    }
}
