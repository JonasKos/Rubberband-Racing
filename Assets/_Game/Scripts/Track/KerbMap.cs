using System.Collections.Generic;
using UnityEngine;

namespace RubberbandRacing.Track
{
    /// <summary>
    /// Answers "is this point on a kerb?" for a track (kerb rumble in the car audio). Kerbs are render-only blocks
    /// beside the road (no collider, so they don't change grip), so this uses the same kerbed segments and sides as
    /// <see cref="TrackDetailBuilder.BuildKerbs"/> (from <see cref="TrackDressing"/>), bucketed in a grid. Pure.
    /// </summary>
    public class KerbMap
    {
        /// <summary>The kerbs of the track being driven right now (null when there is none).</summary>
        public static KerbMap Current { get; set; }

        const float Cell = 25f;
        readonly TrackSamples _t;
        readonly float _inner, _outer;
        // Per cell: segment index × 2 + side (0 left, 1 right).
        readonly Dictionary<long, List<int>> _cells = new Dictionary<long, List<int>>();

        public KerbMap(TrackSamples t, float width) : this(TrackDressing.Plan(t, width)) { }

        public KerbMap(TrackDressing d)
        {
            _t = d.Samples;
            var t = _t;
            // A little tolerance: tyres have width, and riding the kerb's edge still rumbles.
            _inner = d.Width * 0.5f - 0.3f;
            _outer = d.Width * 0.5f + TrackDressing.KerbWidth + 0.3f;
            int n = t.Count;
            for (int side = 0; side < 2; side++)
                for (int i = 0; i < n; i++)
                {
                    int j = (i + 1) % n;
                    if (!d.Kerb[side][i] || !d.Kerb[side][j]) continue;
                    Vector3 a = t.positions[i], b = t.positions[j];
                    int x0 = Key(Mathf.Min(a.x, b.x) - _outer), x1 = Key(Mathf.Max(a.x, b.x) + _outer);
                    int z0 = Key(Mathf.Min(a.z, b.z) - _outer), z1 = Key(Mathf.Max(a.z, b.z) + _outer);
                    for (int x = x0; x <= x1; x++)
                        for (int z = z0; z <= z1; z++)
                        {
                            long k = Pack(x, z);
                            if (!_cells.TryGetValue(k, out var list)) _cells[k] = list = new List<int>();
                            list.Add(i * 2 + side);
                        }
                }
        }

        public int SegmentCount { get { var s = new HashSet<int>(); foreach (var l in _cells.Values) s.UnionWith(l); return s.Count; } }

        static int Key(float v) => Mathf.FloorToInt(v / Cell);
        static long Pack(int x, int z) => ((long)x << 32) ^ (uint)z;

        public bool IsOnKerb(Vector3 p)
        {
            if (!_cells.TryGetValue(Pack(Key(p.x), Key(p.z)), out var list)) return false;
            int n = _t.Count;
            foreach (int code in list)
            {
                int i = code >> 1, side = code & 1, j = (i + 1) % n;
                Vector3 a = _t.positions[i], b = _t.positions[j];
                Vector2 pa = new Vector2(a.x, a.z), ab = new Vector2(b.x - a.x, b.z - a.z), w = new Vector2(p.x, p.z);
                float u = Vector2.Dot(w - pa, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f);
                if (u < 0f || u > 1f) continue;
                Vector3 c = Vector3.Lerp(a, b, u);
                if (Mathf.Abs(p.y - c.y) > 2f) continue; // other level of a bridge crossing
                Vector3 r = Vector3.Lerp(_t.rights[i], _t.rights[j], u);
                float lat = ((p.x - c.x) * r.x + (p.z - c.z) * r.z) / Mathf.Max(new Vector2(r.x, r.z).magnitude, 1e-6f);
                if (side == 0) lat = -lat;
                if (lat >= _inner && lat <= _outer) return true;
            }
            return false;
        }
    }
}
