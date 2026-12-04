using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using NUnit.Framework;
using RubberbandRacing.Race;
using RubberbandRacing.UI;
using UnityEngine;

namespace RubberbandRacing.Tests
{
    public class HudTests
    {
        [Test]
        public void TimeFormatUsesADecimalPointInAnyCulture()
        {
            var old = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo("nb-NO");
                Assert.AreEqual("1:23.456", HudFormat.Time(83.456));
                Assert.AreEqual("0:05.000", HudFormat.Time(5.0));
                Assert.AreEqual("1:00.000", HudFormat.Time(59.9996), "rounding carries into the minute");
                Assert.AreEqual(HudFormat.NoTime, HudFormat.Time(-1));
                Assert.AreEqual("+0.123", HudFormat.Delta(0.1234));
                Assert.AreEqual("−1.050", HudFormat.Delta(-1.05));
                Assert.AreEqual("", HudFormat.Delta(double.NaN));
                Assert.AreEqual("+2.500", HudFormat.Gap(2.5));
            }
            finally { Thread.CurrentThread.CurrentCulture = old; }
        }

        [Test]
        public void GapsAndOrdinals()
        {
            Assert.AreEqual("+120 m", HudFormat.GapMetres(120.4f, 4000f));
            Assert.AreEqual("+1 LAP", HudFormat.GapMetres(4100f, 4000f));
            Assert.AreEqual("+2 LAPS", HudFormat.GapMetres(8100f, 4000f));
            Assert.AreEqual("ST", HudFormat.Ordinal(1));
            Assert.AreEqual("ND", HudFormat.Ordinal(2));
            Assert.AreEqual("RD", HudFormat.Ordinal(3));
            Assert.AreEqual("TH", HudFormat.Ordinal(4));
            Assert.AreEqual("TH", HudFormat.Ordinal(11));
            Assert.AreEqual("ST", HudFormat.Ordinal(21));
        }

        [Test]
        public void LapTimingSplitsBestLapAndDeltas()
        {
            var t = new LapTiming();
            var events = new List<LapTiming.Event>();
            t.Changed += events.Add;

            t.OnSector(0, 10.0);                       // line: lap 1 starts
            Assert.AreEqual(1, t.Lap);
            Assert.IsTrue(t.Running);
            t.OnSector(1, 40.0);
            Assert.IsTrue(double.IsNaN(events[0].delta), "no best lap yet");
            t.OnSector(2, 70.0);
            t.OnSector(0, 100.0);                      // lap 1 = 90 s
            Assert.AreEqual(90.0, t.LastLap, 1e-9);
            Assert.AreEqual(90.0, t.BestLap, 1e-9);
            Assert.AreEqual(30.0, t.BestSplits[1], 1e-9);
            Assert.AreEqual(2, t.Lap);

            t.OnSector(1, 128.0);                      // split 28 vs 30
            Assert.AreEqual(-2.0, events[events.Count - 1].delta, 1e-9);
            Assert.IsTrue(t.Invalidate());
            Assert.IsFalse(t.Invalidate(), "only once");
            t.OnSector(2, 158.0);
            t.OnSector(0, 185.0);                      // 85 s but invalid
            var done = events[events.Count - 1];
            Assert.AreEqual(LapTiming.EventKind.LapDone, done.kind);
            Assert.IsFalse(done.valid);
            Assert.IsFalse(done.newBest);
            Assert.AreEqual(90.0, t.BestLap, 1e-9, "invalid laps never set the best");
            Assert.IsFalse(t.LastValid);

            t.OnSector(1, 214.0);
            t.OnSector(2, 243.0);
            t.OnSector(0, 270.0);                      // 85 s valid
            Assert.IsTrue(events[events.Count - 1].newBest);
            Assert.AreEqual(-5.0, events[events.Count - 1].delta, 1e-9);
            Assert.AreEqual(85.0, t.BestLap, 1e-9);

            t.Restart();
            Assert.IsFalse(t.Running);
            Assert.AreEqual(85.0, t.BestLap, 1e-9, "best survives a restart");
        }

        [Test]
        public void SectorCellsCompareWithTheBestLap()
        {
            var t = new LapTiming();
            t.OnSector(0, 0);
            t.OnSector(1, 30);
            t.OnSector(2, 60);
            t.OnSector(0, 90);
            t.OnSector(1, 119);                        // S1 29 vs 30 → faster
            var cells = new RaceHudView.SectorCell[3];
            RaceHUD.FillSectors(t, cells);
            Assert.AreEqual(-1, cells[0].sign);
            Assert.AreEqual("−1.000", cells[0].time);
            Assert.IsTrue(cells[1].current);
            Assert.IsTrue(string.IsNullOrEmpty(cells[1].time));
            t.OnSector(2, 151);                        // S2 32 vs 30 → slower
            RaceHUD.FillSectors(t, cells);
            Assert.AreEqual(1, cells[1].sign);
            Assert.IsTrue(cells[2].current);
        }

        [Test]
        public void MinimapFitKeepsTheTrackInsideTheRect()
        {
            var pts = new[] { new Vector3(-500, 0, -100), new Vector3(1500, 30, 300), new Vector3(200, 0, 900) };
            var rect = new Rect(0, 0, 270, 270);
            var fit = MinimapFit.Of(pts, rect, 14f);
            foreach (var p in pts)
            {
                var m = fit.Map(p);
                Assert.That(m.x, Is.InRange(13.9f, 256.1f));
                Assert.That(m.y, Is.InRange(13.9f, 256.1f));
            }
            Assert.Less(fit.Map(new Vector3(0, 0, 900)).y, fit.Map(new Vector3(0, 0, -100)).y, "north is up");
        }
    }
}
