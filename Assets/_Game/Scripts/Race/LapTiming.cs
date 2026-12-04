using System;

namespace RubberbandRacing.Race
{
    /// <summary>
    /// Lap and sector timing for one car (pure). Fed with <see cref="LapTracker.SectorCrossed"/>; keeps the current
    /// lap's splits, the last and best lap, and the best lap's splits for sector deltas. Shared by the time trial and
    /// the race HUD.
    /// </summary>
    public class LapTiming
    {
        public const int Sectors = LapTracker.Sectors;

        public enum EventKind { LapDone, Sector }

        public struct Event
        {
            public EventKind kind;
            /// <summary>Sector boundary crossed (1..Sectors-1) for <see cref="EventKind.Sector"/>.</summary>
            public int sector;
            /// <summary>Lap time, or the split from the lap start.</summary>
            public double time;
            /// <summary>Against the best lap (its time or its split); NaN when there is nothing to compare with.</summary>
            public double delta;
            public bool valid, newBest;
            /// <summary>The lap number that finished (LapDone) or is running (Sector).</summary>
            public int lap;
        }

        /// <summary>Laps started (0 until the line is first crossed).</summary>
        public int Lap { get; private set; }
        public double LapStart { get; private set; } = -1;
        public bool LapValid { get; private set; } = true;
        public double LastLap { get; private set; } = -1;
        public bool LastValid { get; private set; } = true;
        public double BestLap { get; private set; } = -1;
        /// <summary>Current lap's splits from the lap start (index 1..Sectors-1; -1 = not yet).</summary>
        public readonly double[] Splits = new double[Sectors];
        /// <summary>The best lap's splits (index 1..Sectors-1, and [0] = its lap time), or null.</summary>
        public double[] BestSplits { get; private set; }
        /// <summary>Sector times of the last completed lap and of the current lap so far (index 0..Sectors-1; -1 = none).</summary>
        public readonly double[] LastSectors = new double[Sectors];

        public event Action<Event> Changed;

        public LapTiming() => ClearSplits();

        public bool Running => LapStart >= 0;

        public double Current(double now) => LapStart >= 0 ? now - LapStart : -1;

        /// <summary>Back to the grid: the running lap is dropped, best and last are kept.</summary>
        public void Restart()
        {
            Lap = 0;
            LapStart = -1;
            LapValid = true;
            ClearSplits();
        }

        /// <summary>Marks the running lap invalid; true if it was valid before.</summary>
        public bool Invalidate()
        {
            if (LapStart < 0 || !LapValid) return false;
            LapValid = false;
            return true;
        }

        public void OnSector(int sector, double time)
        {
            if (sector == 0)
            {
                if (LapStart >= 0)
                {
                    double lapTime = time - LapStart;
                    LastSectors[Sectors - 1] = Splits[Sectors - 1] > 0 ? lapTime - Splits[Sectors - 1] : -1;
                    bool newBest = LapValid && (BestLap < 0 || lapTime < BestLap);
                    var e = new Event
                    {
                        kind = EventKind.LapDone, time = lapTime, valid = LapValid, newBest = newBest, lap = Lap,
                        delta = BestLap >= 0 ? lapTime - BestLap : double.NaN,
                    };
                    LastLap = lapTime;
                    LastValid = LapValid;
                    if (newBest)
                    {
                        BestLap = lapTime;
                        Splits[0] = lapTime;
                        BestSplits = (double[])Splits.Clone();
                    }
                    Changed?.Invoke(e);
                }
                LapStart = time;
                Lap++;
                LapValid = true;
                ClearSplits();
            }
            else if (LapStart >= 0)
            {
                double split = time - LapStart;
                Splits[sector] = split;
                double prev = sector == 1 ? 0 : Splits[sector - 1];
                LastSectors[sector - 1] = prev >= 0 ? split - prev : -1;
                double best = BestSplits != null ? BestSplits[sector] : -1;
                Changed?.Invoke(new Event
                {
                    kind = EventKind.Sector, sector = sector, time = split, valid = LapValid, lap = Lap,
                    delta = best > 0 ? split - best : double.NaN,
                });
            }
        }

        void ClearSplits()
        {
            for (int i = 0; i < Sectors; i++) Splits[i] = -1;
        }
    }
}
