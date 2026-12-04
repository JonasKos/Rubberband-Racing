using UnityEngine;

namespace RubberbandRacing.Track
{
    /// <summary>
    /// Height of the ground around a track (M6c). Far from the road it is the track's <see cref="HeightField"/>.
    /// Near the road it blends to the road's height (flat shoulders, then a slope back to the field), weighted by
    /// inverse distance so the nearest section wins where sections at different heights run close. Right under the
    /// road it stays a little below the surface, so it never pokes through. The upper pass of a bridge is left out
    /// near the crossing: the ground follows the lower road there and the deck stands on skirts. Pure.
    /// </summary>
    public class GroundSurface
    {
        /// <summary>Ground stays this far below the road surface under the road.</summary>
        public const float UnderRoad = 0.15f;
        /// <summary>Full road height out to this far past the road edge.</summary>
        public const float Shoulder = 6f;
        /// <summary>Back to the plain field this far past the road edge.</summary>
        public const float Fade = 140f;
        /// <summary>Beyond this distance from the track centre the field flattens out toward 0 (the horizon plain).</summary>
        public const float FarFadeStart = 4000f, FarFadeEnd = 6500f;

        const float Cell = 32f;
        readonly HeightField _field;
        readonly float _half;
        readonly Vector2[] _p;
        readonly float[] _h, _w;
        readonly Vector2 _origin, _centre;
        readonly int _nx, _nz;
        readonly int[] _cellStart, _items;

        public HeightField Field => _field;
        /// <summary>XZ bounds of the road centreline.</summary>
        public Rect TrackRect { get; }
        public Vector2 Centre => _centre;

        public GroundSurface(TrackSamples t, float width, HeightField field)
        {
            _field = field ?? HeightField.Flat;
            _half = width * 0.5f;
            int n = t.Count;
            var deck = DeckWeights(t, width);

            // Every other sample (≈4 m) is plenty for the blend.
            int m = (n + 1) / 2;
            _p = new Vector2[m];
            _h = new float[m];
            _w = new float[m];
            float minX = float.MaxValue, minZ = float.MaxValue, maxX = float.MinValue, maxZ = float.MinValue;
            for (int k = 0; k < m; k++)
            {
                var q = t.positions[k * 2];
                _p[k] = new Vector2(q.x, q.z);
                _h[k] = q.y;
                _w[k] = deck[k * 2];
                minX = Mathf.Min(minX, q.x); maxX = Mathf.Max(maxX, q.x);
                minZ = Mathf.Min(minZ, q.z); maxZ = Mathf.Max(maxZ, q.z);
            }
            TrackRect = Rect.MinMaxRect(minX, minZ, maxX, maxZ);
            _centre = TrackRect.center;

            // Uniform grid (CSR) over the track plus the blend reach.
            float reach = _half + Fade;
            _origin = new Vector2(minX - reach, minZ - reach);
            _nx = Mathf.CeilToInt((maxX - minX + 2f * reach) / Cell) + 1;
            _nz = Mathf.CeilToInt((maxZ - minZ + 2f * reach) / Cell) + 1;
            var counts = new int[_nx * _nz + 1];
            var cellOf = new int[m];
            for (int k = 0; k < m; k++)
            {
                int cx = Mathf.Clamp((int)((_p[k].x - _origin.x) / Cell), 0, _nx - 1);
                int cz = Mathf.Clamp((int)((_p[k].y - _origin.y) / Cell), 0, _nz - 1);
                cellOf[k] = cz * _nx + cx;
                counts[cellOf[k] + 1]++;
            }
            for (int c = 0; c < _nx * _nz; c++) counts[c + 1] += counts[c];
            _cellStart = counts;
            _items = new int[m];
            var fill = new int[_nx * _nz];
            for (int k = 0; k < m; k++) _items[_cellStart[cellOf[k]] + fill[cellOf[k]]++] = k;
        }

        /// <summary>
        /// Per sample: 0 where it is the upper pass of a bridge (over a lower road), rising to 1 within 60 m along
        /// the lap, so the ground leaves bridge decks to their skirts.
        /// </summary>
        static float[] DeckWeights(TrackSamples t, float width)
        {
            int n = t.Count;
            var over = new bool[n];
            float reachSq = (width + 4f) * (width + 4f);
            for (int i = 0; i < n; i++)
            {
                Vector3 a = t.positions[i];
                for (int j = 0; j < n; j++)
                {
                    Vector3 b = t.positions[j];
                    if (b.y > a.y - 3f) continue;
                    float dx = a.x - b.x, dz = a.z - b.z;
                    if (dx * dx + dz * dz < reachSq) { over[i] = true; break; }
                }
            }
            // Arc distance to the nearest deck sample (two passes around the ring).
            var dist = new float[n];
            for (int i = 0; i < n; i++) dist[i] = over[i] ? 0f : float.MaxValue;
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < 2 * n; i++) { int a = i % n, b = (i + 1) % n; dist[b] = Mathf.Min(dist[b], dist[a] + t.spacing); }
                for (int i = 2 * n; i > 0; i--) { int a = i % n, b = (i - 1) % n; dist[b] = Mathf.Min(dist[b], dist[a] + t.spacing); }
            }
            var w = new float[n];
            for (int i = 0; i < n; i++) w[i] = Mathf.SmoothStep(0f, 1f, dist[i] / 60f);
            return w;
        }

        /// <summary>The field, flattened toward 0 far from the track (so the world ends in a level plain).</summary>
        public float FieldAt(float x, float z)
        {
            float f = _field.Sample(x, z);
            float r = Mathf.Max(Mathf.Abs(x - _centre.x), Mathf.Abs(z - _centre.y));
            if (r <= FarFadeStart) return f;
            return Mathf.Lerp(f, 0f, Mathf.SmoothStep(0f, 1f, (r - FarFadeStart) / (FarFadeEnd - FarFadeStart)));
        }

        public float HeightAt(float x, float z)
        {
            float g = FieldAt(x, z);
            float reach = _half + Fade, reachSq = reach * reach;
            int cx0 = Mathf.FloorToInt((x - reach - _origin.x) / Cell), cx1 = Mathf.FloorToInt((x + reach - _origin.x) / Cell);
            int cz0 = Mathf.FloorToInt((z - reach - _origin.y) / Cell), cz1 = Mathf.FloorToInt((z + reach - _origin.y) / Cell);
            if (cx1 < 0 || cz1 < 0 || cx0 >= _nx || cz0 >= _nz) return g;
            cx0 = Mathf.Max(cx0, 0); cz0 = Mathf.Max(cz0, 0);
            cx1 = Mathf.Min(cx1, _nx - 1); cz1 = Mathf.Min(cz1, _nz - 1);

            float sumW = 0f, sumWH = 0f, maxW = 0f, clamp = float.MaxValue;
            float under = _half + 0.5f;
            for (int cz = cz0; cz <= cz1; cz++)
                for (int cx = cx0; cx <= cx1; cx++)
                {
                    int c = cz * _nx + cx;
                    for (int it = _cellStart[c], end = _cellStart[c + 1]; it < end; it++)
                    {
                        int k = _items[it];
                        float dx = _p[k].x - x, dz = _p[k].y - z;
                        float d2 = dx * dx + dz * dz;
                        if (d2 >= reachSq) continue;
                        float d = Mathf.Sqrt(d2);
                        if (d < under) clamp = Mathf.Min(clamp, _h[k] - UnderRoad);
                        float e = d - _half;
                        float f = e <= Shoulder ? 1f : 1f - Mathf.SmoothStep(0f, 1f, (e - Shoulder) / (Fade - Shoulder));
                        float wd = f * _w[k];
                        if (wd <= 0f) continue;
                        float ee = Mathf.Max(e, 1f);
                        float w = wd / (ee * ee);
                        sumW += w;
                        sumWH += w * _h[k];
                        maxW = Mathf.Max(maxW, wd);
                    }
                }
            if (sumW > 0f) g = Mathf.Lerp(g, sumWH / sumW, maxW);
            return Mathf.Min(g, clamp);
        }
    }
}
