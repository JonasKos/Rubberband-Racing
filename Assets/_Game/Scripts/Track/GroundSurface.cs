using UnityEngine;

namespace RubberbandRacing.Track
{
    /// <summary>
    /// Height of the ground around a track (M6c, shaped into a stadium park in M6g). Away from the road it is the
    /// park height (<see cref="FieldAt"/>): the track's <see cref="HeightField"/>, plus soft backdrop hills that rise
    /// from ~400 m out so the horizon is never empty, flattening far away into the level plain at
    /// <see cref="PlainHeight"/>. Near the road it blends to the road's height (flat shoulders, then a slope back to the field), weighted by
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
        /// <summary>Beyond this distance (square, from the track centre) the park flattens out into the horizon plain.</summary>
        public const float FarFadeStart = 4500f, FarFadeEnd = 6800f;
        /// <summary>Backdrop hills rise between these distances from the road.</summary>
        public const float BackdropStart = 400f, BackdropEnd = 2000f;
        /// <summary>Backdrop hill height range (m), picked per track from the field's seed.</summary>
        public const float BackdropMin = 130f, BackdropMax = 260f;
        /// <summary>Terrain zones by distance from the centreline: the mown stadium lawn, then the rougher outer grass.</summary>
        public const float LawnFull = 70f, LawnEnd = 240f, OuterStart = 350f, OuterFull = 1400f;
        /// <summary>Half the side of the square the road distance covers (the coarse ground ring).</summary>
        public const float DistanceHalf = 7200f;

        const float Cell = 32f;
        readonly HeightField _field;
        readonly float _half;
        readonly Vector2[] _p;
        readonly float[] _h, _w;
        readonly Vector2 _origin, _centre;
        readonly int _nx, _nz;
        readonly int[] _cellStart, _items;

        readonly RoadDistance _dist;
        readonly Vector2 _backOff1, _backOff2;

        public HeightField Field => _field;
        /// <summary>The park's lakes (M6m), already cut into <see cref="FieldAt"/> and <see cref="HeightAt"/>.</summary>
        public GroundLakes Lakes { get; }
        /// <summary>Height of the level plain the park flattens into far away (below all the ground near the track).</summary>
        public float PlainHeight { get; }
        /// <summary>Height of this track's backdrop hills (m).</summary>
        public float BackdropHeight { get; }
        public RoadDistance Distance => _dist;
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

            _dist = new RoadDistance(t, _centre, DistanceHalf);
            // Backdrop hills: their own noise offsets and height, derived from the field's seed (deterministic).
            uint seed = (uint)(_field.offset1.x * 7919f) ^ ((uint)(_field.offset2.y * 104729f) << 7) ^ 0x9E3779B9u;
            _backOff1 = new Vector2(Rand(ref seed) * 300f, Rand(ref seed) * 300f);
            _backOff2 = new Vector2(Rand(ref seed) * 300f, Rand(ref seed) * 300f);
            BackdropHeight = Mathf.Lerp(BackdropMin, BackdropMax, Rand(ref seed));

            // The plain lies below everything near the track: the road and the field out to the far fade.
            float low = float.MaxValue;
            foreach (var h in _h) low = Mathf.Min(low, h);
            for (float z = -FarFadeEnd; z <= FarFadeEnd; z += 100f)
                for (float x = -FarFadeEnd; x <= FarFadeEnd; x += 100f)
                    low = Mathf.Min(low, _field.Sample(_centre.x + x, _centre.y + z));
            PlainHeight = Mathf.Min(low, 0f) - 4f;

            // Lakes (M6m) inside the fine ground grid, on the park's own seed.
            var area = new Rect(minX - GroundBuilder.Margin + 10f, minZ - GroundBuilder.Margin + 10f,
                maxX - minX + 2f * (GroundBuilder.Margin - 10f), maxZ - minZ + 2f * (GroundBuilder.Margin - 10f));
            Lakes = GroundLakes.Plan(seed, (x, z) => HeightRaw(x, z, out _), ExactRoadDistance, area, PlainHeight);
        }

        /// <summary>Distance to the nearest centreline sample (≈4 m apart; brute force, for planning only).</summary>
        float ExactRoadDistance(float x, float z)
        {
            float best = float.MaxValue;
            for (int k = 0; k < _p.Length; k++)
            {
                float dx = _p[k].x - x, dz = _p[k].y - z;
                best = Mathf.Min(best, dx * dx + dz * dz);
            }
            return Mathf.Sqrt(best);
        }

        static float Rand(ref uint s)
        {
            s ^= s << 13; s ^= s >> 17; s ^= s << 5;
            return (s & 0xFFFFFF) / (float)0x1000000;
        }

        /// <summary>Zone weights for a distance from the centreline: x = mown stadium lawn (1 near the road), y = outer grass.</summary>
        public static Vector2 Zones(float roadDistance) => new Vector2(
            1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(LawnFull, LawnEnd, roadDistance)),
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(OuterStart, OuterFull, roadDistance)));

        /// <summary>Backdrop hill height at a point: 0 near the road, rising with distance, in soft uneven hills.</summary>
        public float BackdropAt(float x, float z, float roadDistance)
        {
            float rise = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(BackdropStart, BackdropEnd, roadDistance));
            if (rise <= 0f) return 0f;
            float big = Mathf.PerlinNoise(x / 1900f + _backOff1.x, z / 1900f + _backOff1.y);
            float small = Mathf.PerlinNoise(x / 820f + _backOff2.x, z / 820f + _backOff2.y);
            // Gaps between the big hills, so it reads as hills rather than a bowl.
            float shape = 0.75f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.28f, 0.72f, big)) + 0.25f * small;
            return rise * shape * BackdropHeight;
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

        /// <summary>
        /// The park height away from the road: the field plus the backdrop hills, flattened far from the track into
        /// the plain (so the world ends level with no step).
        /// </summary>
        public float FieldAt(float x, float z) => FieldAt(x, z, _dist.At(x, z));

        float FieldAt(float x, float z, float roadDistance)
        {
            float f = FieldRaw(x, z, roadDistance);
            return Lakes == null ? f : Lakes.Apply(x, z, f);
        }

        /// <summary>The park height without the lakes.</summary>
        float FieldRaw(float x, float z, float roadDistance)
        {
            float f = _field.Sample(x, z) + BackdropAt(x, z, roadDistance);
            float r = Mathf.Max(Mathf.Abs(x - _centre.x), Mathf.Abs(z - _centre.y));
            if (r <= FarFadeStart) return f;
            return Mathf.Lerp(f, PlainHeight, Mathf.SmoothStep(0f, 1f, (r - FarFadeStart) / (FarFadeEnd - FarFadeStart)));
        }

        public float HeightAt(float x, float z) => HeightAt(x, z, out _);

        /// <summary>Ground height, and the distance to the road's centreline (exact near the road, approximate far away).</summary>
        public float HeightAt(float x, float z, out float roadDistance)
        {
            float g = HeightRaw(x, z, out roadDistance);
            return Lakes == null ? g : Lakes.Apply(x, z, g);
        }

        /// <summary>The ground without the lakes (they are cut in last, after the road's blend; they keep clear of it).</summary>
        float HeightRaw(float x, float z, out float roadDistance)
        {
            float g;
            float reach = _half + Fade, reachSq = reach * reach;
            int cx0 = Mathf.FloorToInt((x - reach - _origin.x) / Cell), cx1 = Mathf.FloorToInt((x + reach - _origin.x) / Cell);
            int cz0 = Mathf.FloorToInt((z - reach - _origin.y) / Cell), cz1 = Mathf.FloorToInt((z + reach - _origin.y) / Cell);
            if (cx1 < 0 || cz1 < 0 || cx0 >= _nx || cz0 >= _nz)
            {
                roadDistance = _dist.At(x, z);
                return FieldRaw(x, z, roadDistance);
            }
            cx0 = Mathf.Max(cx0, 0); cz0 = Mathf.Max(cz0, 0);
            cx1 = Mathf.Min(cx1, _nx - 1); cz1 = Mathf.Min(cz1, _nz - 1);

            float sumW = 0f, sumWH = 0f, maxW = 0f, clamp = float.MaxValue, nearest = float.MaxValue;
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
                        nearest = Mathf.Min(nearest, d);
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
            roadDistance = nearest < float.MaxValue ? nearest : _dist.At(x, z);
            g = FieldRaw(x, z, roadDistance);
            if (sumW > 0f) g = Mathf.Lerp(g, sumWH / sumW, maxW);
            return Mathf.Min(g, clamp);
        }
    }
}
