using System.Collections.Generic;
using NUnit.Framework;
using RubberbandRacing.Track;
using UnityEngine;

namespace RubberbandRacing.Tests
{
    /// <summary>M6g: the stadium park around the track (road distance, zones, backdrop hills, the plain).</summary>
    public class TerrainTests
    {
        static readonly TrackGenSettings S = new TrackGenSettings();

        static List<Vector2> Blob(float phase)
        {
            var pts = new List<Vector2>(64);
            for (int i = 0; i < 64; i++)
            {
                float t = i * Mathf.PI * 2f / 64;
                pts.Add(new Vector2(Mathf.Cos(t) * (1f + 0.25f * Mathf.Sin(3f * t + phase)), Mathf.Sin(t) * 0.7f) * 0.05f);
            }
            return pts;
        }

        static GroundSurface Ground(float phase, out TrackSamples t)
        {
            var r = TrackGenerator.Generate(Blob(phase), S);
            t = r.samples;
            return new GroundSurface(t, S.trackWidth, r.layout.field);
        }

        static float BruteDistance(TrackSamples t, float x, float z)
        {
            float best = float.MaxValue;
            foreach (var p in t.positions) best = Mathf.Min(best, (p.x - x) * (p.x - x) + (p.z - z) * (p.z - z));
            return Mathf.Sqrt(best);
        }

        [Test]
        public void RoadDistance_IsCloseToTheTrueDistance()
        {
            var g = Ground(0.4f, out var t);
            var rng = new System.Random(5);
            Rect b = g.TrackRect;
            for (int k = 0; k < 300; k++)
            {
                float x = b.center.x + (float)(rng.NextDouble() * 2 - 1) * 5000f;
                float z = b.center.y + (float)(rng.NextDouble() * 2 - 1) * 5000f;
                float truth = BruteDistance(t, x, z), approx = g.Distance.At(x, z);
                Assert.AreEqual(truth, approx, 12f + truth * 0.06f, $"at ({x:0}, {z:0})");
            }
        }

        [Test]
        public void Zones_LawnNearTheRoad_OuterGrassFarAway()
        {
            Assert.AreEqual(new Vector2(1f, 0f), GroundSurface.Zones(0f));
            Assert.AreEqual(new Vector2(0f, 1f), GroundSurface.Zones(3000f));
            Vector2 prev = GroundSurface.Zones(0f);
            for (float d = 10f; d < 2000f; d += 10f)
            {
                Vector2 z = GroundSurface.Zones(d);
                Assert.LessOrEqual(z.x, prev.x + 1e-6f);
                Assert.GreaterOrEqual(z.y, prev.y - 1e-6f);
                prev = z;
            }
        }

        [Test]
        public void Backdrop_IsFlatNearTheTrack_AndRisesFarAway()
        {
            var g = Ground(0.4f, out var t);
            for (int i = 0; i < t.Count; i += 7)
            {
                Vector3 p = t.positions[i] + t.rights[i] * 300f;
                Assert.AreEqual(0f, g.BackdropAt(p.x, p.z, g.Distance.At(p.x, p.z)), 1e-4f, "no backdrop hills next to the stadium");
            }
            // On a ring ~2.5 km out the ground stands well above the plain field.
            Vector2 c = g.Centre;
            double rise = 0;
            int n = 0;
            for (int a = 0; a < 72; a++)
            {
                float ang = a * Mathf.PI * 2f / 72f;
                float x = c.x + Mathf.Cos(ang) * 3200f, z = c.y + Mathf.Sin(ang) * 3200f;
                rise += g.FieldAt(x, z) - g.Field.Sample(x, z);
                n++;
            }
            Assert.Greater(rise / n, g.BackdropHeight * 0.25f, "backdrop hills should fill the horizon");
            Assert.That(g.BackdropHeight, Is.InRange(GroundSurface.BackdropMin, GroundSurface.BackdropMax));
        }

        [Test]
        public void Park_EndsLevelAtThePlain_BelowEverythingNearTheTrack()
        {
            var g = Ground(1.3f, out var t);
            Vector2 c = g.Centre;
            for (float s = -6900f; s <= 6900f; s += 690f)
            {
                Assert.AreEqual(g.PlainHeight, g.FieldAt(c.x + 6900f, c.y + s), 1e-3f);
                Assert.AreEqual(g.PlainHeight, g.FieldAt(c.x + s, c.y - 6900f), 1e-3f);
            }
            foreach (var p in t.positions) Assert.Less(g.PlainHeight, p.y);
            Rect b = g.TrackRect;
            for (float z = b.yMin - 400f; z <= b.yMax + 400f; z += 50f)
                for (float x = b.xMin - 400f; x <= b.xMax + 400f; x += 50f)
                    Assert.Less(g.PlainHeight, g.HeightAt(x, z));
        }

        [Test]
        public void Park_IsSoftRolling()
        {
            var g = Ground(2.1f, out _);
            Vector2 c = g.Centre;
            const float step = 40f;
            float worst = 0f;
            for (float z = -6000f; z <= 6000f; z += step)
                for (float x = -6000f; x <= 6000f; x += step)
                {
                    float h = g.FieldAt(c.x + x, c.y + z);
                    worst = Mathf.Max(worst, Mathf.Abs(g.FieldAt(c.x + x + step, c.y + z) - h) / step);
                    worst = Mathf.Max(worst, Mathf.Abs(g.FieldAt(c.x + x, c.y + z + step) - h) / step);
                }
            Assert.Less(worst, 0.4f, "no cliffs in the park");
        }

        [Test]
        public void Park_IsDeterministic_AndVariesBetweenTracks()
        {
            var a = Ground(0.4f, out _);
            var b = Ground(0.4f, out _);
            var other = Ground(2.6f, out _);
            Assert.AreEqual(a.BackdropHeight, b.BackdropHeight);
            Assert.AreEqual(a.PlainHeight, b.PlainHeight);
            Vector2 c = a.Centre;
            bool differs = !Mathf.Approximately(a.BackdropHeight, other.BackdropHeight);
            for (int k = 0; k < 20; k++)
            {
                float x = c.x + 1500f + k * 170f, z = c.y - 2000f + k * 90f;
                Assert.AreEqual(a.FieldAt(x, z), b.FieldAt(x, z));
                if (Mathf.Abs(a.FieldAt(x, z) - other.FieldAt(x, z)) > 1f) differs = true;
            }
            Assert.IsTrue(differs, "different tracks should get different backdrops");
        }

        [Test]
        public void Lakes_HoldLevelWater_ClearOfTheRoad()
        {
            int lakes = 0;
            foreach (float phase in new[] { 0.4f, 1.3f, 2.1f, 2.6f, 3.3f, 4.4f, 5.2f })
            {
                var g = Ground(phase, out var t);
                foreach (var l in g.Lakes.lakes)
                {
                    lakes++;
                    for (int a = 0; a < 48; a++)
                    {
                        float th = a * Mathf.PI * 2f / 48;
                        // Under water inside the shore; above it at the water mesh's edge, so the edge tucks under the bank.
                        var p = l.Point(th, 0.6f);
                        Assert.Less(g.HeightAt(p.x, p.y), l.level, "lake bed");
                        p = l.Point(th, 1.06f);
                        Assert.Greater(g.HeightAt(p.x, p.y), l.level, "bank above the water's edge");
                        // The whole bank stays clear of the road and the stadium.
                        p = l.Point(th, GroundLakes.Bank);
                        Assert.GreaterOrEqual(BruteDistance(t, p.x, p.y), GroundLakes.MinRoadGap - 3f, "bank near the road");
                    }
                    Assert.Greater(l.level - l.depth, g.PlainHeight, "lake bed above the plain");
                }
                foreach (var a in g.Lakes.lakes)
                    foreach (var b in g.Lakes.lakes)
                        if (a != b) Assert.Greater(Vector2.Distance(a.centre, b.centre), a.Reach + b.Reach, "lakes overlap");
            }
            Assert.Greater(lakes, 3, "parks should get lakes");
        }

        [Test]
        public void Lakes_AreDeterministic_AndTreesStayOnDryLand()
        {
            var a = Ground(1.3f, out var t);
            var b = Ground(1.3f, out _);
            Assert.AreEqual(a.Lakes.lakes.Count, b.Lakes.lakes.Count);
            for (int k = 0; k < a.Lakes.lakes.Count; k++)
            {
                Assert.AreEqual(a.Lakes.lakes[k].centre, b.Lakes.lakes[k].centre);
                Assert.AreEqual(a.Lakes.lakes[k].level, b.Lakes.lakes[k].level);
            }
            foreach (var f in FoliagePlacer.Plan(a, t))
                Assert.GreaterOrEqual(a.Lakes.ShoreGap(f.position.x, f.position.z), 2.4f, $"tree in a lake at {f.position}");
        }
    }
}
