using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using RubberbandRacing.Band;
using RubberbandRacing.Track;
using UnityEngine;

namespace RubberbandRacing.Tests
{
    /// <summary>M6h: trees and bushes of the stadium park (placement rules, meshes, the dive's grow wave).</summary>
    public class FoliageTests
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

        static List<FoliageInstance> Plant(float phase, out TrackSamples t, out GroundSurface g)
        {
            var r = TrackGenerator.Generate(Blob(phase), S);
            t = r.samples;
            g = new GroundSurface(t, S.trackWidth, r.layout.field);
            return FoliagePlacer.Plan(g, t);
        }

        static float BruteDistance(TrackSamples t, float x, float z)
        {
            float best = float.MaxValue;
            foreach (var p in t.positions) best = Mathf.Min(best, (p.x - x) * (p.x - x) + (p.z - z) * (p.z - z));
            return Mathf.Sqrt(best);
        }

        [Test]
        public void Placement_IsDeterministic_AndDifferentPerTrack()
        {
            var a = Plant(0.4f, out _, out _);
            var b = Plant(0.4f, out _, out _);
            Assert.AreEqual(a.Count, b.Count);
            for (int i = 0; i < a.Count; i += 37)
            {
                Assert.AreEqual(a[i].position, b[i].position);
                Assert.AreEqual(a[i].kind, b[i].kind);
            }
            var c = Plant(2.1f, out _, out _);
            Assert.AreNotEqual(a.Count, c.Count, "another track plants another park");
        }

        [Test]
        public void Placement_KeepsTheStadiumZoneClear_AndHasAllKinds()
        {
            var list = Plant(0.4f, out var t, out var g);
            Assert.Greater(list.Count, 3000, "a park, not a desert");
            Assert.Less(list.Count, 80000, "within the instancing budget");
            var kinds = new int[4];
            for (int i = 0; i < list.Count; i++)
            {
                var f = list[i];
                kinds[(int)f.kind]++;
                Assert.IsFalse(float.IsNaN(f.position.y) || float.IsInfinity(f.position.y));
                if (i % 5 != 0) continue;
                float d = BruteDistance(t, f.position.x, f.position.z);
                Assert.GreaterOrEqual(d, FoliagePlacer.MinRoadDistance - 1f, $"{f.kind} at ({f.position.x:0}, {f.position.z:0}) is {d:0} m from the road");
                Assert.AreEqual(g.HeightAt(f.position.x, f.position.z), f.position.y, 1e-3f, "stands on the ground");
            }
            for (int k = 0; k < 4; k++) Assert.Greater(kinds[k], 50, $"some {(FoliageKind)k}");
        }

        [Test]
        public void Placement_KeepsSightLinesAcrossCornersClear()
        {
            var list = Plant(0.4f, out var t, out var g);
            var lines = FoliagePlacer.SightLines(t);
            int near = 0;
            foreach (var f in list)
            {
                var p = new Vector2(f.position.x, f.position.z);
                // Every point of a chord lies within half its length of the centreline.
                if (g.Distance.At(p.x, p.y) > 250f) continue;
                float clear = FoliagePlacer.SightMargin + FoliagePlacer.Radii[(int)f.kind] * f.scale - 0.5f;
                foreach (var (a, b) in lines)
                    Assert.GreaterOrEqual(FoliagePlacer.SegmentDistance(p, a, b), clear, $"{f.kind} blocks the view across a corner");
                if (BruteDistance(t, p.x, p.y) < 200f) near++;
            }
            Assert.Greater(near, 20, "some trees still stand near the track (tree lines, clumps)");
        }

        [Test]
        public void Meshes_AreValid_WithinBudget_AndCarryColours()
        {
            int[] maxTris = { 1400, 1000, 700, 300 };
            for (int k = 0; k < 4; k++)
            {
                var near = FoliageMeshes.Build((FoliageKind)k, 0);
                var far = FoliageMeshes.Build((FoliageKind)k, 1);
                foreach (var m in new[] { near, far })
                {
                    Assert.Greater(m.vertexCount, 0);
                    Assert.IsTrue(m.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Color), m.name);
                    Assert.IsTrue(m.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Normal), m.name);
                    var b = m.bounds;
                    Assert.IsFalse(float.IsNaN(b.size.x), m.name);
                    Assert.AreEqual(FoliagePlacer.Heights[k], b.max.y, FoliagePlacer.Heights[k] * 0.3f, $"{m.name} is about its nominal height");
                }
                int tn = near.triangles.Length / 3, tf = far.triangles.Length / 3;
                Assert.LessOrEqual(tn, maxTris[k], near.name);
                Assert.Less(tf, tn * 0.5f, $"{far.name} is much cheaper than the near mesh");
                Object.DestroyImmediate(near);
                Object.DestroyImmediate(far);
            }
        }

        [Test]
        public void GrowWave_SpreadsOutwardFromTheStart()
        {
            Assert.AreEqual(0f, FoliageRenderer.GrowAt(0f, 10f));
            Assert.AreEqual(1f, FoliageRenderer.GrowAt(1f, 9000f));
            for (float a = 0.05f; a < 1f; a += 0.05f)
            {
                float prev = 1f;
                for (float d = 0f; d < 12000f; d += 50f)
                {
                    float g = FoliageRenderer.GrowAt(a, d);
                    Assert.LessOrEqual(g, prev + 1e-6f, "nearer trees are never smaller than farther ones");
                    Assert.GreaterOrEqual(g, FoliageRenderer.GrowAt(a - 0.05f, d) - 1e-6f, "trees only grow");
                    prev = g;
                }
            }
            Assert.Greater(FoliageRenderer.GrowAt(0.5f, 200f), 0.99f);
            Assert.Less(FoliageRenderer.GrowAt(0.5f, 3000f), 0.01f);
        }

        [Test]
        public void SavedThrows_ParksPlant()
        {
            string folder = BandShape.DefaultFolder;
            var files = Directory.Exists(folder) ? Directory.GetFiles(folder, "*.json") : new string[0];
            if (files.Length == 0) Assert.Ignore("No saved band shapes yet (play Floor, press F5).");
            foreach (var f in files)
            {
                var r = TrackGenerator.Generate(BandShape.Load(f).points, S);
                if (r.samples == null) continue;
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var g = new GroundSurface(r.samples, S.trackWidth, r.layout.field);
                var list = FoliagePlacer.Plan(g, r.samples);
                sw.Stop();
                Debug.Log($"{Path.GetFileName(f)}: {list.Count} trees/bushes, {sw.ElapsedMilliseconds} ms (with ground)");
                Assert.Greater(list.Count, 3000, Path.GetFileName(f));
                Assert.Less(list.Count, 80000, Path.GetFileName(f));
            }
        }
    }
}
