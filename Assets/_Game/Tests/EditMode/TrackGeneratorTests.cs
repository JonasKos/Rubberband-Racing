using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using RubberbandRacing.Band;
using RubberbandRacing.Track;
using UnityEngine;

namespace RubberbandRacing.Tests
{
    public class TrackGeneratorTests
    {
        // ------------------------------------------------------------ synthetic band shapes (metres, band scale)

        static List<Vector2> Parametric(System.Func<float, Vector2> f, int count = 64)
        {
            var pts = new List<Vector2>(count);
            for (int i = 0; i < count; i++) pts.Add(f(i * Mathf.PI * 2f / count));
            return pts;
        }

        static List<Vector2> Circle(float r = 0.04f) => Parametric(t => new Vector2(Mathf.Cos(t), Mathf.Sin(t)) * r);

        /// <summary>Two straights joined by semicircles.</summary>
        static List<Vector2> Stadium(float straight = 0.08f, float r = 0.02f, int count = 64)
        {
            var path = new List<Vector2>();
            int arc = 16;
            for (int i = 0; i <= arc; i++) { float a = -Mathf.PI / 2f + Mathf.PI * i / arc; path.Add(new Vector2(straight / 2f + Mathf.Cos(a) * r, Mathf.Sin(a) * r)); }
            for (int i = 0; i <= arc; i++) { float a = Mathf.PI / 2f + Mathf.PI * i / arc; path.Add(new Vector2(-straight / 2f + Mathf.Cos(a) * r, Mathf.Sin(a) * r)); }
            return Polyline.Resample(path, count);
        }

        /// <summary>Figure-8 (lemniscate of Gerono); <paramref name="squash"/> sets the crossing angle.</summary>
        static List<Vector2> FigureEight(float squash) => Parametric(t => new Vector2(Mathf.Cos(t) * 0.06f, Mathf.Sin(2f * t) * 0.5f * squash * 0.06f));

        static List<Vector2> Square(float half = 0.03f)
        {
            var c = new List<Vector2> { new Vector2(-half, -half), new Vector2(half, -half), new Vector2(half, half), new Vector2(-half, half) };
            return Polyline.Resample(c, 64);
        }

        static List<Vector2> FlatSamples(TrackSamples t)
        {
            var l = new List<Vector2>(t.Count);
            foreach (var p in t.positions) l.Add(new Vector2(p.x, p.z));
            return l;
        }

        static readonly TrackGenSettings S = new TrackGenSettings();

        static void AssertNoIssuesExcept(TrackReport r, params TrackIssueKind[] allowed)
        {
            foreach (var i in r.issues)
                Assert.Contains(i.kind, allowed, r.ToString());
        }

        // ------------------------------------------------------------ polyline helpers

        [Test]
        public void Resample_IsEvenlySpaced()
        {
            var pts = Polyline.Resample(Square(), 100);
            float len = Polyline.Length(pts);
            for (int i = 0; i < pts.Count; i++)
            {
                float seg = Vector2.Distance(pts[i], pts[(i + 1) % pts.Count]);
                // Chords that cut a square's corner are a bit shorter; everything else is exact.
                Assert.That(seg, Is.InRange(len / 100f * 0.7f, len / 100f * 1.01f));
            }
        }

        [Test]
        public void TwoOpt_RemovesFigureEightCrossing()
        {
            var pts = FigureEight(1f);
            var crossings = Polyline.FindCrossings(pts);
            Assert.AreEqual(1, crossings.Count);
            Polyline.UncrossTwoOpt(pts, crossings[0].segA, crossings[0].segB);
            Assert.AreEqual(0, Polyline.FindCrossings(pts).Count);
        }

        // ------------------------------------------------------------ generator

        [Test]
        public void Stadium_IsValid_WithTargetLength()
        {
            var r = TrackGenerator.Generate(Stadium(), S);
            Assert.IsTrue(r.report.IsValid, r.report.ToString());
            Assert.That(r.report.length, Is.InRange(S.targetLength * 0.97f, S.targetLength * 1.03f));
            Assert.AreEqual(0, r.report.bridges);
            Assert.GreaterOrEqual(r.report.minRadius, S.minCornerRadius * 0.8f);
            Assert.That(r.layout.controlPoints.Count, Is.InRange(200, 600), "synced control point count");
        }

        [Test]
        public void Circle_GetsAStraightForTheGrid()
        {
            var r = TrackGenerator.Generate(Circle(), S);
            Assert.IsTrue(r.report.straightened, r.report.ToString());
            Assert.IsTrue(r.report.IsValid, r.report.ToString());
            Assert.GreaterOrEqual(r.report.longestStraight, S.gridLength + S.gridAheadLength);
        }

        [Test]
        public void SteepFigureEight_GetsOneBridge_WithClearance()
        {
            var r = TrackGenerator.Generate(FigureEight(1f), S);
            Assert.AreEqual(1, r.report.bridges, r.report.ToString());
            AssertNoIssuesExcept(r.report, TrackIssueKind.NoStartStraight);

            // Every remaining 2D crossing of the driven line must have the full clearance.
            var flat = FlatSamples(r.samples);
            var crossings = Polyline.FindCrossings(flat);
            Assert.AreEqual(1, crossings.Count);
            var c = crossings[0];
            float dh = Mathf.Abs(r.samples.positions[c.segA].y - r.samples.positions[c.segB].y);
            Assert.GreaterOrEqual(dh, S.bridgeClearance * 0.9f);
            Assert.LessOrEqual(r.report.maxGrade, 0.1f);
        }

        [Test]
        public void ShallowCrossing_StillBecomesABridge()
        {
            // squash 0.25 → crossing angle ≈ 28°. It used to be untangled; loops are never cut open now.
            var band = FigureEight(0.25f);
            var bc = Polyline.FindCrossings(band);
            Assert.AreEqual(1, bc.Count);
            Assert.Less(bc[0].angleDeg, 35f);

            var r = TrackGenerator.Generate(band, S);
            Assert.AreEqual(0, r.report.untangled);
            Assert.AreEqual(1, r.report.bridges);
            var flat = FlatSamples(r.samples);
            var crossings = Polyline.FindCrossings(flat);
            Assert.AreEqual(1, crossings.Count, r.report.ToString());
            float dh = Mathf.Abs(r.samples.positions[crossings[0].segA].y - r.samples.positions[crossings[0].segB].y);
            Assert.GreaterOrEqual(dh, S.bridgeClearance * 0.9f);
        }

        [Test]
        public void ThinLoop_SectionsArePushedApart()
        {
            // Long sides ~1 mm apart on the band = ~17 m at track scale, closer than the minimum separation.
            var band = Parametric(t => new Vector2(Mathf.Cos(t) * 0.06f, Mathf.Sin(t) * 0.0005f));
            var r = TrackGenerator.Generate(band, S);
            AssertNoIssuesExcept(r.report);
            Assert.GreaterOrEqual(r.report.minSeparation, S.MinSeparation * 0.9f);
        }

        [Test]
        public void SharpCorners_AreRounded()
        {
            var r = TrackGenerator.Generate(Square(), S);
            Assert.GreaterOrEqual(r.report.minRadius, S.minCornerRadius * 0.8f, r.report.ToString());
            Assert.IsTrue(r.report.IsValid, r.report.ToString());
        }

        [Test]
        public void Generate_IsDeterministic()
        {
            var band = FigureEight(1f);
            var a = TrackGenerator.Generate(band, S).layout.controlPoints;
            var b = TrackGenerator.Generate(band, S).layout.controlPoints;
            Assert.AreEqual(a.Count, b.Count);
            for (int i = 0; i < a.Count; i++) Assert.AreEqual(a[i], b[i]);
        }

        [Test]
        public void SavedThrows_AllBecomeValidTracks()
        {
            string folder = BandShape.DefaultFolder;
            var files = Directory.Exists(folder) ? Directory.GetFiles(folder, "*.json") : new string[0];
            if (files.Length == 0) Assert.Ignore("No saved band shapes yet (play Floor, press F5).");
            var failures = new List<string>();
            foreach (var f in files)
            {
                var r = TrackGenerator.Generate(BandShape.Load(f).points, S);
                if (!r.report.IsValid) failures.Add($"{Path.GetFileName(f)}: {r.report}");
            }
            Assert.IsEmpty(failures, string.Join("\n", failures));
        }

        // ------------------------------------------------------------ start grid

        [Test]
        public void StartGrid_Fallback_IsValid_AndSlotsSitBehindTheLineOnTheRoad()
        {
            var r = TrackGenerator.Generate(Stadium(), S);
            var grid = new StartGrid(r.samples, S);
            foreach (bool reversed in new[] { false, true })
            {
                float d = grid.Fallback(reversed);
                Assert.GreaterOrEqual(d, 0f);
                Assert.IsTrue(grid.IsValid(d, reversed));

                var line = grid.StartLine(d, reversed);
                Vector3 fwd = line.rotation * Vector3.forward;
                var slots = grid.Slots(d, reversed);
                Assert.AreEqual(StartGrid.DefaultSlots, slots.Count);
                float prevBehind = 0f;
                foreach (var slot in slots)
                {
                    float behind = -Vector3.Dot(slot.position - line.position, fwd);
                    Assert.Greater(behind, prevBehind - StartGrid.SlotSpacing * 0.5f, "slots must run backwards");
                    Assert.Greater(behind, 0f, "slot ahead of the line");
                    prevBehind = behind;
                    r.samples.NearestDistance(slot.position, out float lateral);
                    Assert.Less(Mathf.Abs(lateral), S.trackWidth * 0.5f - 1f, "slot off the road");
                    Assert.Greater(Vector3.Dot(slot.rotation * Vector3.forward, fwd), 0.95f, "slot facing the wrong way");
                }
            }
        }

        [Test]
        public void StartGrid_ClickInCorner_SlidesToStraight()
        {
            var r = TrackGenerator.Generate(Stadium(), S);
            var grid = new StartGrid(r.samples, S);
            // Ask for a start at the apex of one of the end bends (the point furthest along x).
            int tight = 0;
            for (int i = 0; i < r.samples.Count; i++)
                if (r.samples.positions[i].x > r.samples.positions[tight].x) tight = i;
            float wanted = tight * r.samples.spacing;
            Assert.IsFalse(grid.IsValid(wanted, false));
            float snapped = grid.NearestValid(wanted, false);
            Assert.GreaterOrEqual(snapped, 0f);
            Assert.IsTrue(grid.IsValid(snapped, false));
        }

        [Test]
        public void StartGrid_PureCircle_StillGetsABestEffortStart()
        {
            // No proper straight anywhere: the track is never refused for that, the best stretch is used (flagged).
            var circle = new List<Vector3>();
            for (int i = 0; i < 400; i++) { float a = i * Mathf.PI * 2f / 400; circle.Add(new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 640f); }
            var grid = new StartGrid(TrackSamples.FromPolyline(circle, 2f), S);
            Assert.IsTrue(grid.Relaxed(false) && grid.Relaxed(true));
            Assert.GreaterOrEqual(grid.Fallback(false), 0f);
            Assert.GreaterOrEqual(grid.NearestValid(0f, true), 0f);
        }

        [Test]
        public void Clockwise_IsDetectedFromWinding()
        {
            var ccw = new List<Vector3>();
            for (int i = 0; i < 100; i++) { float a = i * Mathf.PI * 2f / 100; ccw.Add(new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 600f); }
            Assert.IsTrue(StartGrid.ClockwiseIsReversed(TrackSamples.FromPolyline(ccw, 4f)), "counter-clockwise lap must be reversed");
            ccw.Reverse();
            Assert.IsFalse(StartGrid.ClockwiseIsReversed(TrackSamples.FromPolyline(ccw, 4f)), "clockwise lap runs native");
        }
    
        /// <summary>A circle with smaller circles riding on it (epitrochoid): a band thrown with several loops.</summary>
        static List<Vector2> Loopy(int loops = 7, float loopSize = 0.3f) =>
            Parametric(t => (new Vector2(Mathf.Cos(t), Mathf.Sin(t)) + loopSize * new Vector2(Mathf.Cos(loops * t), Mathf.Sin(loops * t))) * 0.03f);

        [Test]
        public void BandParams_FollowPointsThroughALoopyBand()
        {
            var band = Loopy();
            var r = TrackGenerator.Generate(band, S);
            Assert.AreEqual(0, r.report.untangled);
            Assert.AreEqual(Polyline.FindCrossings(band).Count, r.report.bridges, "every loop is a bridge");
            var t = r.samples;
            Assert.AreEqual(t.Count, r.bandParams.Length);

            int m = band.Count;
            var cum = new float[m + 1];
            for (int j = 0; j < m; j++) cum[j + 1] = cum[j] + (band[(j + 1) % m] - band[j]).magnitude;
            var bins = new bool[64];
            int jumps = 0;
            float worst = 0f;
            for (int i = 0; i < t.Count; i++)
            {
                float u = r.bandParams[i];
                Assert.That(u, Is.InRange(0f, 1f));
                bins[Mathf.Min(63, (int)(u * 64))] = true;
                float du = Mathf.Abs(Mathf.DeltaAngle(u * 360f, r.bandParams[(i + 1) % t.Count] * 360f) / 360f);
                if (du > 0.01f) jumps++;

                // The band point a sample claims to come from is close to the sample (mapped back to band scale).
                float arc = u * cum[m];
                int k = 0;
                while (k < m - 1 && cum[k + 1] < arc) k++;
                Vector2 onBand = Vector2.Lerp(band[k], band[(k + 1) % m], (arc - cum[k]) / Mathf.Max(cum[k + 1] - cum[k], 1e-9f));
                Vector2 sample = new Vector2(t.positions[i].x, t.positions[i].z) / r.layout.scale + r.layout.bandCentroid;
                worst = Mathf.Max(worst, (onBand - sample).magnitude / cum[m]);
            }
            foreach (var b in bins) Assert.IsTrue(b, "every part of the band maps to some piece of track");
            Assert.AreEqual(0, jumps, "nothing is untangled, so the band maps onto the track without junctions");
            // Small loops are grown (InflateLoops), so their pieces sit further from the band point they came from.
            Assert.Less(worst, 0.05f, "samples stay within 5 % of the band's length of where they came from");
        }
}
}
