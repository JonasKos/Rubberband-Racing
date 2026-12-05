using System.Collections.Generic;
using NUnit.Framework;
using RubberbandRacing.Band;
using RubberbandRacing.Track;
using UnityEngine;

namespace RubberbandRacing.Tests
{
    /// <summary>
    /// The core promise (playtest, 2026-12-05): every loop the band was thrown with ends up in the track as a bridge.
    /// Loops are never untangled, closed by smoothing or relaxing, or lost to the grid; and a crazy band always gets a
    /// place to start.
    /// </summary>
    public class LoopTests
    {
        static readonly TrackGenSettings S = new TrackGenSettings();

        static List<Vector2> Flat(TrackSamples t)
        {
            var f = new List<Vector2>(t.Count);
            foreach (var p in t.positions) f.Add(new Vector2(p.x, p.z));
            return f;
        }

        static void AssertEveryLoopIsABridge(string name, List<Vector2> band)
        {
            var r = TrackGenerator.Generate(band, S);
            int loops = Polyline.FindCrossings(band).Count;
            Assert.AreEqual(loops, r.report.bandCrossings, name);
            Assert.AreEqual(0, r.report.untangled, $"{name}: nothing is untangled");
            Assert.AreEqual(loops, r.report.bridges, $"{name}: every loop becomes a bridge\n{r.report}");
            var t = r.samples;
            var driven = Polyline.FindCrossings(Flat(t));
            Assert.AreEqual(loops, driven.Count, $"{name}: the driven line crosses itself exactly where the band did");
            foreach (var c in driven)
            {
                float dh = Mathf.Abs(t.positions[c.segA].y - t.positions[c.segB].y);
                Assert.GreaterOrEqual(dh, S.bridgeClearance * 0.9f, $"{name}: a bridge has only {dh:0.0} m clearance");
            }
            foreach (var issue in r.report.issues)
                Assert.IsFalse(issue.kind == TrackIssueKind.Overlap || issue.kind == TrackIssueKind.LowBridge || issue.kind == TrackIssueKind.UnresolvedCrossing,
                    $"{name}: {issue}");
            // The host never refuses the band: there is always somewhere to start, in the race direction.
            var grid = new StartGrid(t, S);
            Assert.GreaterOrEqual(grid.Fallback(StartGrid.ClockwiseIsReversed(t)), 0f, $"{name}: no start");
        }

        [Test]
        public void CrazyBands_KeepEveryLoop()
        {
            int bands = 0, loops = 0;
            foreach (var (name, band) in LoopyBands.All())
            {
                AssertEveryLoopIsABridge(name, band);
                bands++;
                loops += Polyline.FindCrossings(band).Count;
            }
            Assert.Greater(loops, 150, "the corpus is properly loopy");
            Assert.Greater(bands, 60);
        }

        [Test]
        public void SavedThrows_KeepEveryLoop()
        {
            string folder = BandShape.DefaultFolder;
            var files = System.IO.Directory.Exists(folder) ? System.IO.Directory.GetFiles(folder, "*.json") : new string[0];
            if (files.Length == 0) Assert.Ignore("No saved band shapes yet.");
            foreach (var f in files) AssertEveryLoopIsABridge(System.IO.Path.GetFileName(f), BandShape.Load(f).points);
        }
    }
}
