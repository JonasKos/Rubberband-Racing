using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using RubberbandRacing.Band;
using RubberbandRacing.Track;
using UnityEngine;

namespace RubberbandRacing.Tests
{
    /// <summary>M6f: kerbs, run-off, arrows, racing line and the meshes built from them.</summary>
    public class TrackDressingTests
    {
        const float Width = 14f;

        /// <summary>Rounded rectangle: 300 m straights, 60 m-radius corners, points clockwise (the race direction).</summary>
        static TrackSamples RoundedRect(float straight = 300f, float radius = 60f)
        {
            var pts = new List<Vector3>();
            float h = straight * 0.5f;
            void Arc(Vector2 c, float a0)
            {
                for (int i = 0; i < 30; i++)
                {
                    float a = a0 - i / 30f * Mathf.PI * 0.5f;
                    pts.Add(new Vector3(c.x + Mathf.Cos(a) * radius, 0f, c.y + Mathf.Sin(a) * radius));
                }
            }
            Arc(new Vector2(h, h), Mathf.PI * 0.5f);
            Arc(new Vector2(h, -h), 0f);
            Arc(new Vector2(-h, -h), -Mathf.PI * 0.5f);
            Arc(new Vector2(-h, h), Mathf.PI);
            return TrackSamples.FromPolyline(pts, 2f);
        }

        static int Nearest(TrackSamples t, Vector3 p)
        {
            int best = 0;
            float bd = float.MaxValue;
            for (int i = 0; i < t.Count; i++) { float d = (t.positions[i] - p).sqrMagnitude; if (d < bd) { bd = d; best = i; } }
            return best;
        }

        [Test]
        public void Corners_KerbInsideAndOnTheExit()
        {
            var t = RoundedRect();
            var d = TrackDressing.Plan(t, Width);
            Assert.IsFalse(d.Reversed, "the points already run clockwise");
            Assert.AreEqual(4, d.Corners.Count);
            // Top-right corner (centre 150,150; clockwise: enters from the top straight, exits down the right one).
            Vector2 c = new Vector2(150f, 150f);
            Vector3 At(float deg) => new Vector3(c.x + Mathf.Cos(deg * Mathf.Deg2Rad) * 60f, 0f, c.y + Mathf.Sin(deg * Mathf.Deg2Rad) * 60f);
            int apex = Nearest(t, At(45f)), entry = Nearest(t, At(85f)), exit = Nearest(t, At(5f));
            // Clockwise turns are right turns: inside = right (1), outside = left (0).
            Assert.Greater(t.curvature[apex], 0f);
            Assert.IsTrue(d.Kerb[1][apex], "inside kerb at the apex");
            Assert.IsTrue(d.Kerb[0][apex] && d.Kerb[0][exit], "outside kerb from the apex through the exit");
            Assert.IsFalse(d.Kerb[0][entry], "no outside kerb on the entry");
            int straight = Nearest(t, new Vector3(0f, 0f, 210f));
            Assert.IsFalse(d.Kerb[0][straight] || d.Kerb[1][straight], "no kerbs on the straight");
        }

        [Test]
        public void RacingLine_HugsTheApexAndStaysOnTheRoad()
        {
            var t = RoundedRect();
            var line = TrackDressing.ComputeRacingLine(t, Width);
            float lim = Width * 0.5f - 2.2f + 1e-3f;
            foreach (float o in line) Assert.LessOrEqual(Mathf.Abs(o), lim);
            int apex = Nearest(t, new Vector3(150f + 60f * 0.7071f, 0f, 150f + 60f * 0.7071f));
            Assert.Greater(line[apex], lim * 0.6f, "toward the inside (right) at the apex");
            // Before the corner the line is out wide (left).
            int entry = Nearest(t, new Vector3(110f, 0f, 210f));
            Assert.Less(line[entry], 0f, "wide on the entry");
        }

        [Test]
        public void Runoff_OutsideFastCornersOnly_ArrowsBeforeHardBraking()
        {
            var t = RoundedRect();
            var d = TrackDressing.Plan(t, Width);
            int apex = Nearest(t, new Vector3(150f + 60f * 0.7071f, 0f, 150f + 60f * 0.7071f));
            Assert.Greater(d.Runoff[0][apex], 8f, "gravel on the outside of a corner taken from a long straight");
            Assert.AreEqual(0f, d.Runoff[1][apex], "none on the inside");
            Assert.AreEqual(0f, d.Runoff[0][Nearest(t, new Vector3(-60f, 0f, 210f))], "none on the middle of a straight");
            Assert.GreaterOrEqual(d.Arrows.Count, 4, "hard braking into each 60 m corner");
            foreach (var a in d.Arrows)
            {
                int i = t.IndexAt(a.distance);
                Assert.Less(Mathf.Abs(t.curvature[i]), 1f / 400f, "arrows go on the straight");
                Assert.AreEqual(1, a.turn, "every corner turns right");
            }
        }

        [Test]
        public void Runoff_KeepsClearOfOtherRoad()
        {
            // Two straights 40 m apart joined by hairpins: gravel on one must not reach the other.
            var t = RoundedRect(400f, 20f);
            var d = TrackDressing.Plan(t, Width);
            float h = Width * 0.5f;
            for (int side = 0; side < 2; side++)
                for (int i = 0; i < t.Count; i++)
                {
                    float w = d.Runoff[side][i];
                    if (w <= 0f) continue;
                    Vector3 outer = t.positions[i] + t.rights[i] * ((side == 0 ? -1f : 1f) * (h + TrackDressing.RunoffGap + w));
                    for (int j = 0; j < t.Count; j++)
                    {
                        int gap = Mathf.Abs(i - j);
                        if (Mathf.Min(gap, t.Count - gap) * t.spacing < 100f) continue;
                        Vector3 q = t.positions[j];
                        float dist = new Vector2(outer.x - q.x, outer.z - q.z).magnitude;
                        Assert.Greater(dist, h + 2f, $"gravel at {i} reaches the road at {j}");
                    }
                }
        }

        [Test]
        public void Surfaces_RoadIsTarmacGroundIsGrass()
        {
            var a = new GameObject("a").AddComponent<BoxCollider>();
            var road = new GameObject("road").AddComponent<BoxCollider>();
            var g = new GameObject("gravel").AddComponent<BoxCollider>();
            try
            {
                TrackSurfaces.Register(g, Surface.Gravel);
                Assert.AreEqual(Surface.Tarmac, TrackSurfaces.Of(road, road));
                Assert.AreEqual(Surface.Grass, TrackSurfaces.Of(a, road));
                Assert.AreEqual(Surface.Gravel, TrackSurfaces.Of(g, road));
                Assert.AreEqual(Surface.Tarmac, TrackSurfaces.Of(a, null), "no road given: everything is tarmac");
            }
            finally
            {
                TrackSurfaces.Unregister(g);
                Object.DestroyImmediate(a.gameObject);
                Object.DestroyImmediate(road.gameObject);
                Object.DestroyImmediate(g.gameObject);
            }
        }

        [Test]
        public void SavedThrows_DressingIsDeterministicAndMeshesBuild()
        {
            string folder = BandShape.DefaultFolder;
            var files = Directory.Exists(folder) ? Directory.GetFiles(folder, "*.json") : new string[0];
            if (files.Length == 0) Assert.Ignore("No saved band shapes yet (play Floor, press F5).");
            var s = new TrackGenSettings();
            int decks = 0;
            foreach (var f in files)
            {
                var r = TrackGenerator.Generate(BandShape.Load(f).points, s);
                if (r.samples == null) continue;
                var t = r.samples;
                var d = TrackDressing.Plan(t, s.trackWidth);
                var d2 = TrackDressing.Plan(t, s.trackWidth);
                CollectionAssert.AreEqual(d.RacingLine, d2.RacingLine, Path.GetFileName(f));
                CollectionAssert.AreEqual(d.Runoff[0], d2.Runoff[0]);
                Assert.AreEqual(d.AccentIndex, d2.AccentIndex);
                Assert.Greater(d.Corners.Count, 2, Path.GetFileName(f));

                var ground = new GroundSurface(t, s.trackWidth, r.layout.field);
                var deck = TrackDetailBuilder.DeckSamples(t, ground);
                foreach (bool b in deck) if (b) { decks++; break; }
                var grid = new StartGrid(t, s);
                var meshes = new[]
                {
                    TrackDetailBuilder.BuildPaint(t, s.trackWidth), TrackDetailBuilder.BuildKerbs(d, deck),
                    TrackDetailBuilder.BuildRacingLine(d), TrackDetailBuilder.BuildArrows(d),
                    TrackDetailBuilder.BuildRunoff(d, ground, deck), TrackDetailBuilder.BuildBridges(t, s.trackWidth, ground, deck).visual,
                    TrackDetailBuilder.BuildStartMarkings(grid, t, s.trackWidth, Mathf.Max(0f, grid.Fallback(d.Reversed)), d.Reversed),
                };
                foreach (var m in meshes)
                {
                    foreach (var v in m.vertices) Assert.IsFalse(float.IsNaN(v.x) || float.IsNaN(v.y) || float.IsNaN(v.z), m.name);
                    Object.DestroyImmediate(m);
                }
            }
            Assert.Greater(decks, 0, "some saved throws cross themselves, so some tracks have bridge decks");
        }
    }
}
