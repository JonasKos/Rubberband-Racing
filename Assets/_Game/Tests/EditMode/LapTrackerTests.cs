using System.Collections.Generic;
using NUnit.Framework;
using RubberbandRacing.Race;
using RubberbandRacing.Track;
using UnityEngine;

namespace RubberbandRacing.Tests
{
    public class LapTrackerTests
    {
        static readonly TrackGenSettings S = new TrackGenSettings();

        static List<Vector2> Parametric(System.Func<float, Vector2> f, int count = 64)
        {
            var pts = new List<Vector2>(count);
            for (int i = 0; i < count; i++) pts.Add(f(i * Mathf.PI * 2f / count));
            return pts;
        }

        static List<Vector2> Stadium(float straight = 0.08f, float r = 0.02f)
        {
            var path = new List<Vector2>();
            int arc = 16;
            for (int i = 0; i <= arc; i++) { float a = -Mathf.PI / 2f + Mathf.PI * i / arc; path.Add(new Vector2(straight / 2f + Mathf.Cos(a) * r, Mathf.Sin(a) * r)); }
            for (int i = 0; i <= arc; i++) { float a = Mathf.PI / 2f + Mathf.PI * i / arc; path.Add(new Vector2(-straight / 2f + Mathf.Cos(a) * r, Mathf.Sin(a) * r)); }
            return Polyline.Resample(path, 64);
        }

        static TrackSamples StadiumTrack() => TrackGenerator.Generate(Stadium(), S).samples;

        /// <summary>Drive along the centreline (offset sideways) from one native distance by <paramref name="metres"/> in the race direction.</summary>
        static void Drive(LapTracker lt, TrackSamples t, ref float d, float metres, float lateral, ref double time, float step = 1f)
        {
            float dir = lt.Reversed ? -1f : 1f;
            for (float m = 0f; m < metres; m += step)
            {
                d += step * dir;
                t.Evaluate(d, out var p, out var tan, out var r);
                time += step / 50.0;
                lt.Update(p + r * dir * lateral, tan * dir * 50f, time);
            }
        }

        static LapTracker OnGrid(TrackSamples t, bool reversed, out float d, out List<(int sector, double time)> events)
        {
            float start = new StartGrid(t, S).Fallback(reversed);
            Assert.GreaterOrEqual(start, 0f);
            var pole = new StartGrid(t, S).Slots(start, reversed, 1)[0];
            var lt = new LapTracker(t, start, reversed, pole.position);
            var list = new List<(int, double)>();
            lt.SectorCrossed += (s, time) => list.Add((s, time));
            events = list;
            d = lt.TrackDistance;
            return lt;
        }

        [Test]
        public void Grid_IsBehindTheLine()
        {
            var t = StadiumTrack();
            var lt = OnGrid(t, false, out _, out _);
            Assert.Less(lt.RaceDistance, 0f);
            Assert.Greater(lt.RaceDistance, -StartGrid.FirstRowOffset - 1f);
            Assert.AreEqual(0, lt.LineCrossings);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void DrivingLaps_CountsLinesAndSectors(bool reversed)
        {
            var t = StadiumTrack();
            var lt = OnGrid(t, reversed, out float d, out var events);
            float startRace = lt.RaceDistance;
            double time = 0;
            Drive(lt, t, ref d, t.length * 2.5f, 3f, ref time);

            Assert.IsFalse(lt.Lost);
            Assert.IsFalse(lt.WrongWay);
            Assert.AreEqual(3, lt.LineCrossings, "line crossed at 0, L and 2L");
            Assert.AreEqual(startRace + t.length * 2.5f, lt.RaceDistance, 3f);
            Assert.AreEqual(3, lt.Lateral, 0.5f, "lateral is measured to the right of the race direction");

            // Line, S1, S2, line, ... in order, at increasing times.
            Assert.GreaterOrEqual(events.Count, 7);
            for (int i = 0; i < events.Count; i++)
            {
                Assert.AreEqual(i % LapTracker.Sectors, events[i].sector);
                if (i > 0) Assert.Greater(events[i].time, events[i - 1].time);
            }
            // A lap at 50 m/s: line-to-line time = L / 50.
            Assert.AreEqual(t.length / 50.0, events[3].time - events[0].time, 0.05);
        }

        [Test]
        public void BackingOverTheLine_DoesNotCountAgain()
        {
            var t = StadiumTrack();
            var lt = OnGrid(t, false, out float d, out _);
            double time = 0;
            Drive(lt, t, ref d, 30f, 0f, ref time);
            Assert.AreEqual(1, lt.LineCrossings);
            // Reverse back behind the line, then forward again.
            for (int i = 0; i < 25; i++) { d -= 1f; t.Evaluate(d, out var p, out var tan, out _); time += 0.1; lt.Update(p, -tan * 10f, time); }
            Assert.IsTrue(lt.WrongWay);
            Drive(lt, t, ref d, 40f, 0f, ref time);
            Assert.AreEqual(1, lt.LineCrossings);
        }

        [Test]
        public void CuttingAcrossTheInfield_GainsNothing()
        {
            var t = StadiumTrack();
            var lt = OnGrid(t, false, out float d, out _);
            double time = 0;
            Drive(lt, t, ref d, 200f, 0f, ref time);
            float before = lt.RaceDistance;

            // Straight across to the opposite side of the lap (≈ L/2 further along the lap).
            t.Evaluate(d, out var from, out _, out _);
            t.Evaluate(d + t.length * 0.5f, out var to, out _, out _);
            float across = Vector3.Distance(from, to);
            Assert.Less(across, t.length * 0.3f, "the stadium's sides are close together");
            for (float m = 0f; m <= across; m += 1f)
            {
                time += 0.02;
                lt.Update(Vector3.Lerp(from, to, m / across), (to - from).normalized * 50f, time);
            }
            Assert.IsTrue(lt.Lost, "on the far side, the shortcut must not be accepted");
            Assert.AreEqual(before, lt.RaceDistance, 40f);

            // Driving back to where the car left the track picks the progress up again.
            for (float m = 0f; m <= across; m += 1f)
            {
                time += 0.02;
                lt.Update(Vector3.Lerp(to, from, m / across), (from - to).normalized * 50f, time);
            }
            Assert.IsFalse(lt.Lost);
            Assert.AreEqual(before, lt.RaceDistance, 40f);
        }

        [Test]
        public void Bridge_ProgressStaysOnTheRightLevel()
        {
            var band = Parametric(a => new Vector2(Mathf.Cos(a) * 0.06f, Mathf.Sin(2f * a) * 0.5f * 0.06f));
            var r = TrackGenerator.Generate(band, S);
            Assert.AreEqual(1, r.report.bridges, r.report.ToString());
            var t = r.samples;
            var lt = OnGrid(t, false, out float d, out _);
            double time = 0;
            float expectedRace = lt.RaceDistance;
            for (float m = 0f; m < t.length * 1.2f; m += 2f)
            {
                d += 2f;
                t.Evaluate(d, out var p, out var tan, out _);
                time += 0.04;
                lt.Update(p + Vector3.up * 0.3f, tan * 50f, time);
                expectedRace += 2f;
                Assert.IsFalse(lt.Lost, $"lost at {m:0} m");
                Assert.AreEqual(expectedRace, lt.RaceDistance, 2f, $"progress jumped at {m:0} m");
            }
        }

        [Test]
        public void Recover_AfterReset_ContinuesTheLap()
        {
            var t = StadiumTrack();
            var lt = OnGrid(t, false, out float d, out _);
            double time = 0;
            Drive(lt, t, ref d, 500f, 0f, ref time);
            float race = lt.RaceDistance;
            lt.ResetPose(out var pos, out var rot);
            Assert.Greater(Vector3.Dot(rot * Vector3.forward, (lt.Reversed ? -1f : 1f) * TangentAt(t, d)), 0.99f);
            lt.Recover(pos, time);
            Drive(lt, t, ref d, 100f, 0f, ref time);
            Assert.AreEqual(race + 100f, lt.RaceDistance, 2f);
            Assert.AreEqual(1, lt.LineCrossings);
        }

        static Vector3 TangentAt(TrackSamples t, float d)
        {
            t.Evaluate(d, out _, out var tan, out _);
            return tan;
        }
    }
}
