using System;
using System.Collections.Generic;
using UnityEngine;

namespace RubberbandRacing.Track
{
    /// <summary>
    /// The smooth, seeded height field under the track (plan M6c): a few octaves of Perlin noise with long
    /// wavelengths. The road's heights start from it and the ground follows it away from the road. Every client
    /// builds the same field from the same band shape, so nothing extra is synced. Pure.
    /// </summary>
    [Serializable]
    public class HeightField
    {
        public const float Wavelength1 = 1300f, Wavelength2 = 750f, Wavelength3 = 480f;
        const float Weight2 = 0.45f, Weight3 = 0.2f;

        public Vector2 offset1, offset2, offset3;
        /// <summary>Metres per unit of raw noise. 0 = flat.</summary>
        public float amplitude;
        /// <summary>Subtracted after scaling, so the lap's mean height is 0.</summary>
        public float baseHeight;
        /// <summary>0..1 from the seed: how hilly this track was meant to be.</summary>
        public float hilliness;

        public static HeightField Flat => new HeightField();

        public static HeightField FromSeed(uint seed)
        {
            var f = new HeightField();
            uint s = seed;
            f.offset1 = new Vector2(Next(ref s) * 500f, Next(ref s) * 500f);
            f.offset2 = new Vector2(Next(ref s) * 500f, Next(ref s) * 500f);
            f.offset3 = new Vector2(Next(ref s) * 500f, Next(ref s) * 500f);
            f.hilliness = Next(ref s);
            return f;
        }

        /// <summary>Unscaled noise, about -0.8..0.8.</summary>
        public float Raw(float x, float z) =>
            Octave(x, z, Wavelength1, offset1) + Weight2 * Octave(x, z, Wavelength2, offset2) + Weight3 * Octave(x, z, Wavelength3, offset3);

        public float Sample(float x, float z) => amplitude == 0f ? -baseHeight : Raw(x, z) * amplitude - baseHeight;

        public float Sample(Vector2 p) => Sample(p.x, p.y);

        static float Octave(float x, float z, float wavelength, Vector2 offset) =>
            Mathf.PerlinNoise(x / wavelength + offset.x, z / wavelength + offset.y) - 0.5f;

        /// <summary>Scales the field so its range along the centreline is <paramref name="relief"/> and its mean there is 0.</summary>
        public void FitTo(IReadOnlyList<Vector2> centreline, float relief)
        {
            float min = float.MaxValue, max = float.MinValue;
            double sum = 0;
            foreach (var p in centreline)
            {
                float r = Raw(p.x, p.y);
                min = Mathf.Min(min, r);
                max = Mathf.Max(max, r);
                sum += r;
            }
            float range = Mathf.Max(max - min, 1e-4f);
            amplitude = relief / range;
            baseHeight = (float)(sum / Mathf.Max(1, centreline.Count)) * amplitude;
        }

        /// <summary>xorshift32 → 0..1.</summary>
        static float Next(ref uint s)
        {
            s ^= s << 13;
            s ^= s >> 17;
            s ^= s << 5;
            return (s & 0xFFFFFF) / (float)0x1000000;
        }

        /// <summary>Deterministic seed from a band shape (positions quantised to 0.01 mm).</summary>
        public static uint Hash(IReadOnlyList<Vector2> points)
        {
            uint h = 2166136261u;
            foreach (var p in points)
            {
                h = (h ^ (uint)Mathf.RoundToInt(p.x * 1e5f)) * 16777619u;
                h = (h ^ (uint)Mathf.RoundToInt(p.y * 1e5f)) * 16777619u;
            }
            return h == 0 ? 1u : h;
        }
    }
}
