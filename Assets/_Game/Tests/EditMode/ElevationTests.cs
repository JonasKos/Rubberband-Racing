using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using RubberbandRacing.Band;
using RubberbandRacing.Track;
using UnityEngine;

namespace RubberbandRacing.Tests
{
    /// <summary>M6c: hills, crests and dips.</summary>
    public class ElevationTests
    {
        static readonly TrackGenSettings S = new TrackGenSettings();

        static List<Vector2> Parametric(System.Func<float, Vector2> f, int count = 64)
        {
            var pts = new List<Vector2>(count);
            for (int i = 0; i < count; i++) pts.Add(f(i * Mathf.PI * 2f / count));
            return pts;
        }

        /// <summary>A wobbly loop with long straights-ish sections; the phase changes the shape (and so the seed).</summary>
        static List<Vector2> Blob(float phase) =>
            Parametric(t => new Vector2(Mathf.Cos(t) * (1f + 0.25f * Mathf.Sin(3f * t + phase)), Mathf.Sin(t) * 0.7f) * 0.05f);

        static List<Vector2> FigureEight() => Parametric(t => new Vector2(Mathf.Cos(t) * 0.06f, Mathf.Sin(2f * t) * 0.5f * 0.06f));

        static string[] SavedFiles()
        {
            string folder = BandShape.DefaultFolder;
            var files = Directory.Exists(folder) ? Directory.GetFiles(folder, "*.json") : new string[0];
            if (files.Length == 0) Assert.Ignore("No saved band shapes yet (play Floor, press F5).");
            return files;
        }

        [Test]
        public void Heights_AreDeterministic()
        {
            var band = Blob(0.4f);
            var a = TrackGenerator.Generate(band, S);
            var b = TrackGenerator.Generate(band, S);
            Assert.Greater(a.report.relief, 1f, "the track should have hills");
            for (int i = 0; i < a.samples.Count; i++) Assert.AreEqual(a.samples.positions[i].y, b.samples.positions[i].y);
            Assert.AreEqual(a.layout.field.amplitude, b.layout.field.amplitude);
        }

        [Test]
        public void SavedThrows_HaveReliefWithinGradeAndCrestLimits()
        {
            var failures = new List<string>();
            int hilly = 0, files = 0;
            foreach (var f in SavedFiles())
            {
                files++;
                var r = TrackGenerator.Generate(BandShape.Load(f).points, S);
                var rep = r.report;
                string name = Path.GetFileName(f);
                if (!rep.IsValid) failures.Add($"{name}: {rep}");
                if (rep.relief < 10f) failures.Add($"{name}: relief only {rep.relief:0.0} m");
                if (rep.maxGrade > 0.12f) failures.Add($"{name}: grade {rep.maxGrade * 100f:0.0}%");
                if (rep.worstCrestG > TrackValidator.CrestLimitG) failures.Add($"{name}: crest {rep.worstCrestG:0.00} g");
                if (rep.startStretches < 1) failures.Add($"{name}: no start stretch");
                if (rep.relief >= 15f) hilly++;
            }
            Assert.IsEmpty(failures, string.Join("\n", failures));
            Assert.GreaterOrEqual(hilly * 2, files, "most tracks should have at least 15 m of relief");
        }

        [Test]
        public void Bridges_KeepClearance_OnHills()
        {
            var r = TrackGenerator.Generate(FigureEight(), S);
            Assert.AreEqual(1, r.report.bridges, r.report.ToString());
            Assert.IsNotNull(r.elevation, "hills were solved (not the flat fallback)");
            var t = r.samples;
            var flat = new List<Vector2>(t.Count);
            foreach (var p in t.positions) flat.Add(new Vector2(p.x, p.z));
            var crossings = Polyline.FindCrossings(flat);
            Assert.AreEqual(1, crossings.Count);
            var c = crossings[0];
            Assert.GreaterOrEqual(Mathf.Abs(t.positions[c.segA].y - t.positions[c.segB].y), S.bridgeClearance * 0.95f);
            Assert.IsFalse(r.report.issues.Exists(i => i.kind == TrackIssueKind.LowBridge || i.kind == TrackIssueKind.Overlap), r.report.ToString());
        }

        [Test]
        public void DifferentShapes_GiveDifferentRelief()
        {
            var reliefs = new List<float>();
            for (int k = 0; k < 6; k++) reliefs.Add(TrackGenerator.Generate(Blob(k * 0.7f), S).report.relief);
            reliefs.Sort();
            Assert.Greater(reliefs[reliefs.Count - 1] - reliefs[0], 5f, "seeds should range from gently rolling to properly hilly: " + string.Join(", ", reliefs));
        }

        [Test]
        public void HillsOff_GivesTheFlatProfile()
        {
            var s = S.Clone();
            s.hills = false;
            var r = TrackGenerator.Generate(Blob(0.4f), s);
            Assert.IsNull(r.elevation);
            foreach (var p in r.samples.positions) Assert.AreEqual(0f, p.y, 1e-3f);
        }

        [Test]
        public void Ground_StaysUnderTheRoad_AndIsTheFieldFarAway()
        {
            var r = TrackGenerator.Generate(FigureEight(), S);
            var t = r.samples;
            var g = new GroundSurface(t, S.trackWidth, r.layout.field);
            float half = S.trackWidth * 0.5f;
            for (int i = 0; i < t.Count; i += 3)
                for (float u = -1f; u <= 1f; u += 0.5f)
                {
                    Vector3 p = t.positions[i] + t.rights[i] * half * u * 0.95f;
                    float road = t.positions[i].y;
                    Assert.LessOrEqual(g.HeightAt(p.x, p.z), road - 0.05f, $"ground pokes through the road at sample {i}");
                }
            // Beside the road (shoulder) it is close to the road's height, unless this is a bridge deck.
            int near = 0, total = 0;
            for (int i = 0; i < t.Count; i += 5)
            {
                Vector3 p = t.positions[i] + t.rights[i] * (half + 3f);
                total++;
                if (Mathf.Abs(g.HeightAt(p.x, p.z) - t.positions[i].y) < 0.6f) near++;
            }
            Assert.Greater(near, total * 0.85f, "shoulders sit at road height");
            // Far from the track: the park height (field + backdrop hills, M6g).
            Rect b = g.TrackRect;
            float x = b.xMax + 600f, z = b.center.y;
            Assert.AreEqual(g.FieldAt(x, z), g.HeightAt(x, z), 1e-3f);
        }

        [Test]
        public void SpeedProfile_SlowsForCornersAndIsFastOnStraights()
        {
            var r = TrackGenerator.Generate(Blob(0.4f), S);
            var flat = new List<Vector2>();
            foreach (var p in r.samples.positions) flat.Add(new Vector2(p.x, p.z));
            var v = SpeedProfile.Estimate(flat, false, S);
            float min = float.MaxValue, max = 0f;
            foreach (var x in v) { min = Mathf.Min(min, x); max = Mathf.Max(max, x); }
            Assert.Greater(max, 60f);
            Assert.Less(min, max * 0.8f);
        }
    }
}
