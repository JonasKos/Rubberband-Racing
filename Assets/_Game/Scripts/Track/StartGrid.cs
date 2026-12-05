using System.Collections.Generic;
using UnityEngine;

namespace RubberbandRacing.Track
{
    public struct GridSlot
    {
        public Vector3 position;
        public Quaternion rotation;
    }

    /// <summary>
    /// Where the start line may go and where the grid slots are. Pure, built once per track.
    /// "Reversed" means the race runs against the samples' native order.
    /// A start distance is valid when the <see cref="TrackGenSettings.gridLength"/> behind it (and a little
    /// ahead of it) is straight and flat.
    /// </summary>
    public class StartGrid
    {
        public const int DefaultSlots = 8;
        public const float FirstRowOffset = 6f;
        public const float SlotSpacing = 8f;
        public const float LaneOffset = 3.5f;

        readonly TrackSamples t;
        readonly TrackGenSettings s;
        readonly float[] turnPrefix;   // prefix sum of |heading change| between consecutive samples (degrees)
        readonly bool[] validForward, validReversed;
        readonly int window, ahead;

        public TrackSamples Samples => t;

        public StartGrid(TrackSamples samples, TrackGenSettings settings)
        {
            t = samples;
            s = settings ?? new TrackGenSettings();
            int n = t.Count;
            turnPrefix = new float[2 * n + 1];
            for (int i = 0; i < 2 * n; i++)
                turnPrefix[i + 1] = turnPrefix[i] + HeadingDelta(i % n);
            window = Mathf.Max(1, Mathf.CeilToInt(s.gridLength / t.spacing));
            ahead = Mathf.Max(0, Mathf.CeilToInt(s.gridAheadLength / t.spacing));
            validForward = new bool[n];
            validReversed = new bool[n];
            for (int i = 0; i < n; i++)
            {
                validForward[i] = WindowOk(i - window, i + ahead);
                validReversed[i] = WindowOk(i - ahead, i + window);
            }
            // A knot of loops may leave no proper straight. Never refuse the track for that (crazy bands are the
            // point of the game): the best stretch there is becomes the place to start.
            RelaxedForward = MarkBestEffort(validForward, false);
            RelaxedReversed = MarkBestEffort(validReversed, true);
        }

        /// <summary>No proper grid straight in that direction: the start goes on the best stretch available.</summary>
        public bool RelaxedForward { get; private set; }
        public bool RelaxedReversed { get; private set; }
        public bool Relaxed(bool reversed) => reversed ? RelaxedReversed : RelaxedForward;

        bool MarkBestEffort(bool[] valid, bool reversed)
        {
            if (System.Array.IndexOf(valid, true) >= 0) return false;
            int n = t.Count, best = 0;
            float bestScore = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                int from = reversed ? i - ahead : i - window, len = window + ahead;
                int a = ((from % n) + n) % n;
                float minH = float.MaxValue, maxH = float.MinValue;
                for (int k = 0; k <= len; k++)
                {
                    float h = t.positions[(a + k) % n].y;
                    minH = Mathf.Min(minH, h);
                    maxH = Mathf.Max(maxH, h);
                }
                float score = TurnOver(a, len) / Mathf.Max(s.gridMaxHeadingChange, 1f) + (maxH - minH) / Mathf.Max(s.gridMaxHeightChange, 0.1f);
                if (score < bestScore) { bestScore = score; best = i; }
            }
            int pad = Mathf.Max(1, Mathf.RoundToInt(6f / t.spacing));
            for (int k = -pad; k <= pad; k++) valid[((best + k) % n + n) % n] = true;
            return true;
        }

        float HeadingDelta(int i)
        {
            Vector3 a = t.tangents[i], b = t.tangents[(i + 1) % t.Count];
            return Mathf.Abs(Vector2.SignedAngle(new Vector2(a.x, a.z), new Vector2(b.x, b.z)));
        }

        /// <summary>Sample range [from, to] (may be negative / past n; wraps).</summary>
        bool WindowOk(int from, int to)
        {
            int n = t.Count;
            int a = ((from % n) + n) % n;
            int len = to - from;
            if (TurnOver(a, len) > s.gridMaxHeadingChange) return false;
            float minH = float.MaxValue, maxH = float.MinValue;
            for (int k = 0; k <= len; k++)
            {
                float h = t.positions[(a + k) % n].y;
                minH = Mathf.Min(minH, h);
                maxH = Mathf.Max(maxH, h);
            }
            return maxH - minH <= s.gridMaxHeightChange;
        }

        float TurnOver(int start, int count) => turnPrefix[start + count] - turnPrefix[start];

        public bool IsValid(float distance, bool reversed)
        {
            int i = Mathf.RoundToInt(t.Wrap(distance) / t.spacing) % t.Count;
            return reversed ? validReversed[i] : validForward[i];
        }

        /// <summary>The valid start distance nearest to the wanted one, or -1 if the track has none.</summary>
        public float NearestValid(float distance, bool reversed)
        {
            if (IsValid(distance, reversed)) return t.Wrap(distance);
            var valid = reversed ? validReversed : validForward;
            int n = t.Count, i0 = Mathf.RoundToInt(t.Wrap(distance) / t.spacing) % n;
            for (int k = 1; k <= n / 2; k++)
            {
                if (valid[(i0 + k) % n]) return ((i0 + k) % n) * t.spacing;
                if (valid[(i0 - k + n) % n]) return ((i0 - k + n) % n) * t.spacing;
            }
            return -1f;
        }

        /// <summary>Start on the longest straight (used when the picker's timer runs out). -1 if none.</summary>
        /// <summary>
        /// Races always run clockwise seen from above. Returns true when that is against the lap's native direction.
        /// Uses the net signed area, so a figure-8 goes the way its bigger loop turns clockwise.
        /// </summary>
        public static bool ClockwiseIsReversed(TrackSamples t)
        {
            double area = 0;
            for (int i = 0, n = t.Count; i < n; i++)
            {
                Vector3 a = t.positions[i], b = t.positions[(i + 1) % n];
                area += (double)a.x * b.z - (double)b.x * a.z;
            }
            // x right, z up the screen: positive area = counter-clockwise.
            return area > 0;
        }

        public float Fallback(bool reversed)
        {
            var valid = reversed ? validReversed : validForward;
            int n = t.Count;
            int bestStart = -1, bestLen = 0;
            // Find runs of valid samples, treating the array as cyclic.
            int firstInvalid = System.Array.IndexOf(valid, false);
            if (firstInvalid < 0) return 0f; // e.g. a perfect circle with a lenient threshold
            for (int k = 1, run = 0, runStart = 0; k <= n; k++)
            {
                int i = (firstInvalid + k) % n;
                if (valid[i])
                {
                    if (run == 0) runStart = i;
                    run++;
                    if (run > bestLen) { bestLen = run; bestStart = runStart; }
                }
                else run = 0;
            }
            if (bestStart < 0) return -1f;
            // runStart is the lowest index of the run. In driving order the run begins there going forward,
            // or at its other end when reversed. Put the line 35 % into the run so there's straight ahead too.
            float into = 0.35f * bestLen;
            float d = reversed ? (bestStart + bestLen - 1 - into) : (bestStart + into);
            return t.Wrap(d * t.spacing);
        }

        /// <summary>Runs of valid start samples (cyclic), as (first sample index, length in samples).</summary>
        public List<(int start, int length)> Runs(bool reversed)
        {
            var valid = reversed ? validReversed : validForward;
            var runs = new List<(int start, int length)>();
            int n = t.Count;
            int firstInvalid = System.Array.IndexOf(valid, false);
            if (firstInvalid < 0) { runs.Add((0, n)); return runs; }
            for (int k = 1, run = 0, runStart = 0; k <= n; k++)
            {
                int i = (firstInvalid + k) % n;
                if (valid[i])
                {
                    if (run == 0) runStart = i;
                    run++;
                }
                else
                {
                    if (run > 0) runs.Add((runStart, run));
                    run = 0;
                }
            }
            return runs;
        }

        public static float FallbackStart(TrackSamples t, TrackGenSettings s, bool reversed) => new StartGrid(t, s).Fallback(reversed);

        /// <summary>Longest stretch (m) whose total heading change stays under the grid threshold.</summary>
        public static float LongestStraight(TrackSamples t, TrackGenSettings s) => new StartGrid(t, s).LongestStraight();

        public float LongestStraight()
        {
            int n = t.Count, best = 0;
            for (int a = 0, b = 0; a < n; a++)
            {
                if (b < a) b = a;
                while (b - a < n && TurnOver(a, b - a + 1) <= s.gridMaxHeadingChange) b++;
                best = Mathf.Max(best, b - a);
            }
            return best * t.spacing;
        }

        /// <summary>Start line pose: position on the centreline, facing the race direction.</summary>
        public GridSlot StartLine(float distance, bool reversed)
        {
            t.Evaluate(distance, out var pos, out var tan, out _);
            Vector3 fwd = reversed ? -tan : tan;
            return new GridSlot { position = pos, rotation = Quaternion.LookRotation(fwd, Vector3.up) };
        }

        /// <summary>Staggered two-wide grid behind the start line (slot 0 = pole).</summary>
        public List<GridSlot> Slots(float distance, bool reversed, int count = DefaultSlots)
        {
            var slots = new List<GridSlot>(count);
            float dir = reversed ? -1f : 1f;
            for (int k = 0; k < count; k++)
            {
                float back = FirstRowOffset + k * SlotSpacing;
                t.Evaluate(distance - back * dir, out var pos, out var tan, out var right);
                Vector3 fwd = tan * dir, r = right * dir;
                float lateral = (k % 2 == 0 ? -1f : 1f) * LaneOffset;
                slots.Add(new GridSlot { position = pos + r * lateral, rotation = Quaternion.LookRotation(fwd, Vector3.up) });
            }
            return slots;
        }
    }
}
