using System.Collections.Generic;

namespace RubberbandRacing.Race
{
    /// <summary>Pure race classification: finishers first by finish time, then everyone else by distance covered.</summary>
    public static class RaceStandings
    {
        public struct Entry
        {
            public ulong id;
            public bool finished;
            public double finishTime;
            /// <summary>Race distance (m) from the start line.</summary>
            public float progress;
        }

        /// <summary>Indices into <paramref name="entries"/> in race order (P1 first).</summary>
        public static int[] Rank(IReadOnlyList<Entry> entries)
        {
            var order = new int[entries.Count];
            for (int i = 0; i < order.Length; i++) order[i] = i;
            System.Array.Sort(order, (a, b) => Compare(entries[a], entries[b]));
            return order;
        }

        static int Compare(Entry a, Entry b)
        {
            if (a.finished != b.finished) return a.finished ? -1 : 1;
            int c = a.finished ? a.finishTime.CompareTo(b.finishTime) : b.progress.CompareTo(a.progress);
            return c != 0 ? c : a.id.CompareTo(b.id);
        }
    }
}
