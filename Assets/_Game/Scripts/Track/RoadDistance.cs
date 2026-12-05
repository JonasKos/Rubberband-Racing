using UnityEngine;

namespace RubberbandRacing.Track
{
    /// <summary>
    /// Approximate distance (m) from any point to the road's centreline over a large square around the track
    /// (plan M6g): a coarse grid seeded with the nearest sample next to the road, then a two-pass propagation of nearest samples,
    /// sampled bilinearly. Good to a few percent, which is plenty for blending terrain zones (stadium lawn, outer
    /// grass, backdrop hills) and later for placing foliage and dressing. Pure and deterministic.
    /// </summary>
    public class RoadDistance
    {
        public readonly float cell;
        readonly Vector2 _origin;
        readonly int _n;
        readonly float[] _d;

        /// <param name="centre">Centre of the covered square.</param>
        /// <param name="halfSize">Half its side; outside it the distance keeps growing from the nearest edge cell.</param>
        public RoadDistance(TrackSamples t, Vector2 centre, float halfSize, float cell = 25f)
        {
            this.cell = cell;
            _n = Mathf.CeilToInt(2f * halfSize / cell) + 1;
            _origin = centre - new Vector2(halfSize, halfSize);
            _d = new float[_n * _n];
            for (int i = 0; i < _d.Length; i++) _d[i] = float.MaxValue;

            // Seed: each grid node within 2 cells of a sample remembers its nearest sample.
            var nx = new float[_d.Length];
            var nz = new float[_d.Length];
            for (int s = 0; s < t.Count; s++)
            {
                Vector3 p = t.positions[s];
                int ci = Mathf.RoundToInt((p.x - _origin.x) / cell), cj = Mathf.RoundToInt((p.z - _origin.y) / cell);
                for (int j = cj - 2; j <= cj + 2; j++)
                    for (int i = ci - 2; i <= ci + 2; i++)
                    {
                        if (i < 0 || j < 0 || i >= _n || j >= _n) continue;
                        float dx = _origin.x + i * cell - p.x, dz = _origin.y + j * cell - p.z;
                        float d = Mathf.Sqrt(dx * dx + dz * dz);
                        int k = j * _n + i;
                        if (d < _d[k]) { _d[k] = d; nx[k] = p.x; nz[k] = p.z; }
                    }
            }

            // Vector propagation ("dead reckoning"): a node takes a neighbour's nearest sample if that is closer to it,
            // forward then backward. Near-exact, unlike a plain chamfer (~8 % long-range error).
            void Try(int k, int from, float x, float z)
            {
                if (_d[from] == float.MaxValue) return;
                float dx = x - nx[from], dz = z - nz[from];
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                if (d < _d[k]) { _d[k] = d; nx[k] = nx[from]; nz[k] = nz[from]; }
            }
            for (int j = 0; j < _n; j++)
                for (int i = 0; i < _n; i++)
                {
                    int k = j * _n + i;
                    float x = _origin.x + i * cell, z = _origin.y + j * cell;
                    if (i > 0) Try(k, k - 1, x, z);
                    if (j > 0)
                    {
                        Try(k, k - _n, x, z);
                        if (i > 0) Try(k, k - _n - 1, x, z);
                        if (i < _n - 1) Try(k, k - _n + 1, x, z);
                    }
                }
            for (int j = _n - 1; j >= 0; j--)
                for (int i = _n - 1; i >= 0; i--)
                {
                    int k = j * _n + i;
                    float x = _origin.x + i * cell, z = _origin.y + j * cell;
                    if (i < _n - 1) Try(k, k + 1, x, z);
                    if (j < _n - 1)
                    {
                        Try(k, k + _n, x, z);
                        if (i < _n - 1) Try(k, k + _n + 1, x, z);
                        if (i > 0) Try(k, k + _n - 1, x, z);
                    }
                }
        }

        /// <summary>Distance (m) from (x, z) to the nearest centreline sample, approximately.</summary>
        public float At(float x, float z)
        {
            float fx = (x - _origin.x) / cell, fz = (z - _origin.y) / cell;
            float max = _n - 1;
            float cx = Mathf.Clamp(fx, 0f, max), cz = Mathf.Clamp(fz, 0f, max);
            // Outside the grid: the edge value plus the distance beyond it.
            float outside = Mathf.Sqrt((fx - cx) * (fx - cx) + (fz - cz) * (fz - cz)) * cell;
            int i0 = Mathf.Min((int)cx, _n - 2), j0 = Mathf.Min((int)cz, _n - 2);
            float tx = cx - i0, tz = cz - j0;
            int k = j0 * _n + i0;
            float v = Mathf.Lerp(Mathf.Lerp(_d[k], _d[k + 1], tx), Mathf.Lerp(_d[k + _n], _d[k + _n + 1], tx), tz);
            return v + outside;
        }
    }
}
