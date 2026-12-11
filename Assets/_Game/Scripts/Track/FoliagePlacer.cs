using System;
using System.Collections.Generic;
using UnityEngine;

namespace RubberbandRacing.Track
{
    /// <summary>The kinds of foliage the park is planted with (plan M6h).</summary>
    public enum FoliageKind : byte { Broadleaf, Pine, Poplar, Bush }

    /// <summary>One planted tree or bush: base position (world, on the ground), yaw (degrees) and size multiplier.</summary>
    public struct FoliageInstance
    {
        public Vector3 position;
        public float yaw, scale;
        /// <summary>Height relative to width (M6m round 7: taller and squatter crowns of the same mesh).</summary>
        public float stretch;
        public FoliageKind kind;
    }

    /// <summary>
    /// Where the trees and bushes of the stadium park go (plan M6h). Pure and deterministic from the track (every
    /// client plants the same park):
    /// <list type="bullet">
    /// <item><b>Woods and clumps</b> from two scales of noise on a jittered grid, thinning out towards the track and
    /// gone within <see cref="MinRoadDistance"/> of the centreline; pines take over on the far hills, bushes fringe
    /// the woods.</item>
    /// <item><b>Tree lines</b> that follow the circuit at 66–115 m along some stretches (poplars or broadleaf, a looser broadleaf row behind).</item>
    /// <item><b>Sight lines</b> stay clear: nothing within <see cref="SightMargin"/> of a chord across a corner
    /// (where a driver looks through the bend).</item>
    /// </list>
    /// </summary>
    public static class FoliagePlacer
    {
        /// <summary>Nothing grows closer than this to the centreline (the clean stadium zone).</summary>
        public const float MinRoadDistance = 40f; // M6m round 7: was 55 (the references' woods reach the barriers); gravel ends ≤ 32 m out
        /// <summary>Woods fill in fully this far from the road.</summary>
        public const float FullDensityDistance = 120f;
        /// <summary>Jittered grid spacing of the woods (m).</summary>
        public const float Spacing = 30f;
        /// <summary>Clearance (m) kept around every sight-line chord.</summary>
        public const float SightMargin = 14f;
        /// <summary>Sight-line chord lengths (m along the lap) and step between chords.</summary>
        public static readonly float[] SightChords = { 90f, 180f };
        public const float SightStep = 15f;
        /// <summary>Typical full heights (m) of each kind at scale 1 (the meshes are built to these).</summary>
        public static readonly float[] Heights = { 12f, 18f, 20f, 2.6f };
        /// <summary>Approximate canopy radius (m) at scale 1, for keeping clear of the road and sight lines.</summary>
        public static readonly float[] Radii = { 5f, 4.2f, 2.4f, 2f };

        /// <param name="blocked">Optional: areas reserved for something else (stands, buildings; M6i).</param>
        public static List<FoliageInstance> Plan(GroundSurface g, TrackSamples t, Func<float, float, bool> blocked = null)
        {
            var list = new List<FoliageInstance>(32000);
            uint seed = Seed(g);
            var off = new Vector2[4];
            uint s = seed;
            for (int i = 0; i < off.Length; i++) off[i] = new Vector2(Rand(ref s) * 500f, Rand(ref s) * 500f);
            var chords = Chords(t);

            bool Clear(float x, float z, float d, float radius)
            {
                if (d < MinRoadDistance + radius) return false;
                if (blocked != null && blocked(x, z)) return false;
                // Trunks stay on dry land; canopies may lean out over a lake's edge.
                if (g.Lakes != null && g.Lakes.ShoreGap(x, z) < Mathf.Max(2.5f, radius * 0.4f)) return false;
                return SightClear(chords, x, z, d, radius);
            }

            // Woods, clumps and bushes on a jittered grid over the park (stops short of where it flattens out).
            Vector2 c = g.Centre;
            float half = GroundSurface.FarFadeEnd - 300f;
            int n = Mathf.CeilToInt(2f * half / Spacing);
            for (int j = 0; j < n; j++)
                for (int ci = 0; ci < n; ci++)
                for (int sub = 0; sub < 4; sub++)
                {
                    // Up to four trees per cell inside the woods, so their canopy closes (M6m round 7: was three).
                    float cx = c.x - half + (ci + 0.5f) * Spacing, cz = c.y - half + (j + 0.5f) * Spacing;
                    // Far from the circuit one bigger tree stands for several (seen only from the air or the hills).
                    float far = Mathf.InverseLerp(FarWoodsStart, FarWoodsEnd, sub == 0 ? 0f : g.Distance.At(cx, cz));
                    if (sub > 0)
                    {
                        if (sub >= Mathf.Lerp(4f, 1f, far)) break;
                        if (Woods(cx, cz, off[0], g.Distance.At(cx, cz)) < SubCellWoods[sub]) break;
                    }
                    int i = ci * 4 + sub;
                    float h0 = Hash(i, j, seed), h1 = Hash(i, j, seed + 1), h2 = Hash(i, j, seed + 2), h3 = Hash(i, j, seed + 3);
                    float x = c.x - half + (ci + 0.05f + 0.9f * h0) * Spacing;
                    float z = c.y - half + (j + 0.05f + 0.9f * h1) * Spacing;
                    float d = g.Distance.At(x, z);
                    if (d < MinRoadDistance) continue;

                    float woods = Woods(x, z, off[0], d);
                    float clumps = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.58f, 0.72f, Mathf.PerlinNoise(x / 210f + off[1].x, z / 210f + off[1].y)));
                    float density = Mathf.Max(woods, clumps * 0.8f);
                    // Thin near the stadium, and fade out where the park flattens into the plain.
                    density *= Mathf.Lerp(0.5f, 1f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(MinRoadDistance, FullDensityDistance, d)));
                    float r = Mathf.Max(Mathf.Abs(x - c.x), Mathf.Abs(z - c.y));
                    density *= 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(GroundSurface.FarFadeStart, half, r));
                    if (h2 >= density) continue;

                    // Edges of the woods get bushes; pines take over on the far hills.
                    FoliageKind kind;
                    if (density < 0.45f && h3 < 0.45f) kind = FoliageKind.Bush;
                    else
                    {
                        float pine = Mathf.Lerp(0.06f, 0.5f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(500f, 2500f, d)));
                        float h4 = Hash(i, j, seed + 4);
                        kind = h4 < pine ? FoliageKind.Pine : h4 < pine + 0.06f ? FoliageKind.Poplar : FoliageKind.Broadleaf;
                    }
                    // Deep in the woods the trees are forest-sized, so the canopy closes.
                    float scale = Mathf.Lerp(0.72f, 1.3f, Hash(i, j, seed + 5)) * Mathf.Lerp(1f, 1.4f, Mathf.InverseLerp(0.3f, 0.9f, woods))
                        * Mathf.Lerp(1f, 1.45f, Mathf.InverseLerp(FarWoodsStart, FarWoodsEnd, d) * woods);
                    if (!Clear(x, z, d, Radii[(int)kind] * scale)) continue;
                    list.Add(Make(g, x, z, kind, scale, Hash(i, j, seed + 6)));

                    // Undergrowth at the foot of trees on the woods' edge, big enough to hide the row of trunks
                    // (M6m round 7: the references' woods read as a wall of leaves, not an orchard).
                    if (kind != FoliageKind.Bush && density < 0.85f && d < FarWoodsStart && Hash(i, j, seed + 7) < 0.6f)
                    {
                        float a = Hash(i, j, seed + 8) * Mathf.PI * 2f;
                        float bx = x + Mathf.Cos(a) * 6f, bz = z + Mathf.Sin(a) * 6f;
                        float bd = g.Distance.At(bx, bz);
                        float bs = Mathf.Lerp(1.1f, 2.1f, Hash(i, j, seed + 9));
                        if (Clear(bx, bz, bd, Radii[(int)FoliageKind.Bush] * bs))
                            list.Add(Make(g, bx, bz, FoliageKind.Bush, bs, Hash(i, j, seed + 10)));
                    }
                    // Inside the woods near the circuit: young trees and bushes between the trunks, so the woods
                    // read as a mass of leaves from the road rather than rows of bare trunks.
                    else if (kind != FoliageKind.Bush && woods > 0.4f && d < FarWoodsStart && Hash(i, j, seed + 19) < 0.55f)
                    {
                        float a = Hash(i, j, seed + 20) * Mathf.PI * 2f;
                        float ux = x + Mathf.Cos(a) * 8f, uz = z + Mathf.Sin(a) * 8f;
                        float ud = g.Distance.At(ux, uz);
                        bool young = Hash(i, j, seed + 21) < 0.5f;
                        var uk = young ? FoliageKind.Broadleaf : FoliageKind.Bush;
                        float us = young ? Mathf.Lerp(0.42f, 0.62f, Hash(i, j, seed + 22)) : Mathf.Lerp(1.3f, 2.2f, Hash(i, j, seed + 22));
                        if (Clear(ux, uz, ud, Radii[(int)uk] * us))
                            list.Add(Make(g, ux, uz, uk, us, Hash(i, j, seed + 23)));
                    }
                }

            AddTreeLines(list, g, t, seed, Clear);
            return list;
        }

        /// <summary>The woods' noise offset for this park (the first offset <see cref="Plan"/> draws).</summary>
        public static Vector2 WoodsOffset(GroundSurface g)
        {
            uint s = Seed(g);
            return new Vector2(Rand(ref s) * 500f, Rand(ref s) * 500f);
        }

        /// <summary>0…1 woods cover at (x, z) as <see cref="Plan"/> sees it (the ground darkens its floor; M6m).</summary>
        public static float WoodsAt(float x, float z, Vector2 offset, float roadDistance) =>
            roadDistance < MinRoadDistance ? 0f : Woods(x, z, offset, roadDistance);

        /// <summary>Road distances (m) over which the woods go from four trees per cell to one bigger one.</summary>
        const float FarWoodsStart = 850f, FarWoodsEnd = 1900f;
        /// <summary>Woods cover above which a grid cell gets its 2nd, 3rd and 4th tree.</summary>
        static readonly float[] SubCellWoods = { 0f, 0.35f, 0.65f, 0.9f };

        /// <summary>
        /// 0…1: how much (x, z) lies inside one of the park's woods. M6m round 7: big woods (1100 m noise) cover
        /// about half the park, with smaller copses (380 m noise) between them (was a fifth: the references' circuits
        /// run through forest, ours through a lawn), and along about half the lap a belt of woods 40–220 m from the
        /// road, so the forest comes up to the circuit wherever the big woods don't.
        /// </summary>
        static float Woods(float x, float z, Vector2 off, float roadDistance)
        {
            // On the backdrop hills (2.6–4 km out) the big woods shrink back to round 6's cover (the instance budget).
            float lo = Mathf.Lerp(0.50f, 0.58f, Mathf.InverseLerp(2600f, 4000f, roadDistance));
            float big = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(lo, lo + 0.1f, Mathf.PerlinNoise(x / 1100f + off.x, z / 1100f + off.y)));
            float copse = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.62f, 0.70f, Mathf.PerlinNoise(x / 380f + off.y, z / 380f + off.x)));
            float beltBand = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(160f, 230f, roadDistance));
            float belt = beltBand * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.44f, 0.54f, Mathf.PerlinNoise(x / 300f + off.x * 1.7f, z / 300f + off.y * 1.3f)));
            return Mathf.Max(Mathf.Max(big, copse * 0.85f), belt * 0.8f);
        }

        /// <summary>Tree lines along stretches of the circuit, on either side, 66–115 m out, with a looser second row.</summary>
        static void AddTreeLines(List<FoliageInstance> list, GroundSurface g, TrackSamples t, uint seed, Func<float, float, float, float, bool> clear)
        {
            int count = t.Count;
            int step = Mathf.Max(1, Mathf.RoundToInt(13f / t.spacing));
            for (int side = -1; side <= 1; side += 2)
            {
                float sideOff = side * 37.1f + seed % 97;
                for (int k = 0; k < count; k += step)
                {
                    float arc = k * t.spacing;
                    if (Mathf.PerlinNoise(arc / 700f + sideOff, 0.5f) < 0.47f) continue;
                    // Straight-ish stretches only: around tight bends the offset curve folds over itself.
                    if (Mathf.Abs(t.curvature[k]) > 1f / 260f) continue;
                    float offset = Mathf.Lerp(66f, 115f, Mathf.PerlinNoise(arc / 1500f + sideOff, 3.7f)); // M6m: closer (was 100–140)
                    bool poplar = Mathf.PerlinNoise(arc / 900f + sideOff, 7.3f) > 0.5f;
                    float h = Hash(k, side, seed + 11);
                    Vector3 p = t.positions[k] + t.rights[k] * (side * offset);
                    // Along the line, a little jitter.
                    p += t.tangents[k] * ((h - 0.5f) * 3f);
                    float d = g.Distance.At(p.x, p.z);
                    // Not where another part of the track comes closer (the offset curve would cut across it).
                    if (Mathf.Abs(d - offset) > 6f) continue;
                    var kind = poplar ? FoliageKind.Poplar : FoliageKind.Broadleaf;
                    float scale = Mathf.Lerp(0.9f, 1.1f, Hash(k, side, seed + 12));
                    if (!clear(p.x, p.z, d, Radii[(int)kind] * scale)) continue;
                    list.Add(Make(g, p.x, p.z, kind, scale, Hash(k, side, seed + 13)));
                    // M6m: a second, looser row of broadleaf behind most of the line, so it reads as a woodland edge.
                    if (Hash(k, side, seed + 14) < 0.7f)
                    {
                        Vector3 q = p + t.rights[k] * (side * Mathf.Lerp(10f, 16f, Hash(k, side, seed + 15))) + t.tangents[k] * ((Hash(k, side, seed + 16) - 0.5f) * 9f);
                        float dq = g.Distance.At(q.x, q.z);
                        float sq = Mathf.Lerp(0.95f, 1.3f, Hash(k, side, seed + 17));
                        if (dq > offset && clear(q.x, q.z, dq, Radii[(int)FoliageKind.Broadleaf] * sq))
                            list.Add(Make(g, q.x, q.z, FoliageKind.Broadleaf, sq, Hash(k, side, seed + 18)));
                    }
                }
            }
        }

        static FoliageInstance Make(GroundSurface g, float x, float z, FoliageKind kind, float scale, float yawHash) => new FoliageInstance
        {
            position = new Vector3(x, g.HeightAt(x, z), z),
            yaw = yawHash * 360f,
            scale = scale,
            // Crowns from squat to tall (bushes stay round-ish); a hash of the yaw keeps it deterministic.
            stretch = kind == FoliageKind.Bush ? Mathf.Lerp(0.8f, 1.1f, Frac(yawHash * 7.31f)) : Mathf.Lerp(0.82f, 1.3f, Frac(yawHash * 13.7f)),
            kind = kind,
        };

        // ── sight lines ──────────────────────────────────────────────────────────────────────
        struct Chord { public Vector2 a, b; public Rect box; }

        static List<Chord> Chords(TrackSamples t)
        {
            var list = new List<Chord>();
            int n = t.Count;
            int step = Mathf.Max(1, Mathf.RoundToInt(SightStep / t.spacing));
            foreach (float len in SightChords)
            {
                int ahead = Mathf.Max(1, Mathf.RoundToInt(len / t.spacing));
                for (int i = 0; i < n; i += step)
                {
                    Vector3 p = t.positions[i], q = t.positions[(i + ahead) % n];
                    var a = new Vector2(p.x, p.z);
                    var b = new Vector2(q.x, q.z);
                    list.Add(new Chord { a = a, b = b, box = Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y)) });
                }
            }
            return list;
        }

        /// <summary>True when (x, z) with a canopy of <paramref name="radius"/> keeps clear of every sight-line chord.</summary>
        static bool SightClear(List<Chord> chords, float x, float z, float roadDistance, float radius)
        {
            float reach = SightMargin + radius;
            // Every point of a chord is within half its length of the centreline.
            if (roadDistance > SightChords[SightChords.Length - 1] * 0.5f + reach) return true;
            var p = new Vector2(x, z);
            foreach (var ch in chords)
            {
                if (x < ch.box.xMin - reach || x > ch.box.xMax + reach || z < ch.box.yMin - reach || z > ch.box.yMax + reach) continue;
                if (SegmentDistance(p, ch.a, ch.b) < reach) return false;
            }
            return true;
        }

        public static float SegmentDistance(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float l2 = ab.sqrMagnitude;
            float u = l2 > 1e-6f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / l2) : 0f;
            return Vector2.Distance(p, a + ab * u);
        }

        /// <summary>The sight-line chords as segments (for tests and debug drawing).</summary>
        public static List<(Vector2 a, Vector2 b)> SightLines(TrackSamples t)
        {
            var r = new List<(Vector2, Vector2)>();
            foreach (var ch in Chords(t)) r.Add((ch.a, ch.b));
            return r;
        }

        // ── randomness (deterministic) ───────────────────────────────────────────────────────
        static uint Seed(GroundSurface g)
        {
            var f = g.Field;
            return (uint)(f.offset1.y * 6151f) ^ ((uint)(f.offset2.x * 92821f) << 5) ^ 0x85EBCA6Bu;
        }

        static float Frac(float v) => v - Mathf.Floor(v);

        static float Rand(ref uint s)
        {
            s ^= s << 13; s ^= s >> 17; s ^= s << 5;
            return (s & 0xFFFFFF) / (float)0x1000000;
        }

        static float Hash(int x, int y, uint seed)
        {
            uint h = (uint)x * 0x8DA6B343u ^ (uint)y * 0xD8163841u ^ seed * 0xCB1AB31Fu;
            h ^= h >> 15; h *= 0x2C1B3C6Du; h ^= h >> 12; h *= 0x297A2D39u; h ^= h >> 15;
            return (h & 0xFFFFFF) / (float)0x1000000;
        }
    }
}
