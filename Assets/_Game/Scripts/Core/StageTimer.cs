using System.Diagnostics;
using System.Text;

namespace RubberbandRacing
{
    /// <summary>
    /// Times the stages of a long build (M6l): <c>Lap("road")</c> after each one, <see cref="ToString"/> for the
    /// breakdown. A build spread over frames pauses it while it waits, so the stages and <see cref="TotalMs"/> count
    /// only main-thread work; <see cref="Frames"/> counts the waits and <see cref="WallMs"/> the time from start to end.
    /// </summary>
    public class StageTimer
    {
        readonly Stopwatch _wall = Stopwatch.StartNew(), _lap = Stopwatch.StartNew(), _slice = Stopwatch.StartNew();
        readonly StringBuilder _sb = new StringBuilder();
        long _stage, _total, _longestSlice;

        /// <summary>Main-thread work so far (ms), waits excluded.</summary>
        public long TotalMs => _total + _stage + _lap.ElapsedMilliseconds;
        public long WallMs => _wall.ElapsedMilliseconds;
        public int Frames { get; private set; }
        /// <summary>The longest stretch of work between two waits (ms): the worst frame the build adds.</summary>
        public long LongestSliceMs => System.Math.Max(_longestSlice, _slice.ElapsedMilliseconds);
        /// <summary>Work since the last wait (ms).</summary>
        public double SliceMs => _slice.Elapsed.TotalMilliseconds;

        /// <summary>Ends the current stage.</summary>
        public long Lap(string stage)
        {
            long ms = _stage + _lap.ElapsedMilliseconds;
            _total += ms;
            _stage = 0;
            if (_sb.Length > 0) _sb.Append(", ");
            _sb.Append(stage).Append(' ').Append(ms);
            _lap.Restart();
            return ms;
        }

        /// <summary>Stops counting while the build waits for a frame or a worker thread.</summary>
        public void Pause()
        {
            _stage += _lap.ElapsedMilliseconds;
            _lap.Reset();
            _longestSlice = System.Math.Max(_longestSlice, _slice.ElapsedMilliseconds);
            _slice.Reset();
            Frames++;
        }

        public void Resume()
        {
            _lap.Start();
            _slice.Start();
        }

        public override string ToString() => _sb.ToString();
    }
}
