using NUnit.Framework;
using RubberbandRacing.Band;
using UnityEngine;

namespace RubberbandRacing.Tests
{
    public class BandSimulationTests
    {
        static BandLaunchParams Throw(int seed) => new BandLaunchParams
        {
            origin = new Vector3(0f, 0.35f, -1.2f),
            velocity = Quaternion.Euler(-30f, 0f, 0f) * Vector3.forward * 3.5f,
            spin = 8f,
            stretch = 0.6f,
            seed = seed,
        };

        static void RunUntilRest(BandSimulation sim, float maxSeconds = 15f)
        {
            int maxSteps = Mathf.CeilToInt(maxSeconds / sim.Settings.stepDt);
            for (int i = 0; i < maxSteps && !sim.Sleeping; i++) sim.Step();
        }

        [Test]
        public void RelaxedLoop_StaysPut_AndSleeps()
        {
            var sim = new BandSimulation(new BandSimSettings());
            sim.PlaceRelaxedLoop(Vector3.zero);
            var before = (Vector3[])sim.Positions.Clone();
            RunUntilRest(sim, 3f);
            Assert.IsTrue(sim.Sleeping);
            for (int i = 0; i < sim.NodeCount; i++)
                Assert.Less(Vector3.Distance(before[i], sim.Positions[i]), 0.001f);
        }

        [Test]
        public void Throw_SettlesOnFloor_WithLengthRoughlyPreserved()
        {
            for (int seed = 1; seed <= 6; seed++)
            {
                var sim = new BandSimulation(new BandSimSettings());
                sim.Launch(Throw(seed));
                RunUntilRest(sim);
                Assert.IsTrue(sim.Sleeping, $"seed {seed} did not settle");
                float ratio = sim.CurrentLength / sim.Settings.restCircumference;
                Assert.That(ratio, Is.InRange(0.85f, 1.2f), $"seed {seed} length ratio {ratio}");
                foreach (var p in sim.Positions)
                    Assert.Less(p.y, 0.012f, $"seed {seed} node not on floor");
            }
        }

        [Test]
        public void Throw_IsDeterministic()
        {
            var a = new BandSimulation(new BandSimSettings());
            var b = new BandSimulation(new BandSimSettings());
            a.Launch(Throw(42));
            b.Launch(Throw(42));
            for (int i = 0; i < 600; i++) { a.Step(); b.Step(); }
            for (int i = 0; i < a.NodeCount; i++)
                Assert.AreEqual(a.Positions[i], b.Positions[i]);
        }

        [Test]
        public void Throws_GiveVariedShapes()
        {
            int withCrossing = 0, without = 0;
            for (int seed = 100; seed < 124; seed++)
            {
                var sim = new BandSimulation(new BandSimSettings());
                sim.Launch(Throw(seed));
                RunUntilRest(sim);
                int c = BandShape.CountSelfIntersections(sim.GetFlatShape());
                if (c > 0) withCrossing++; else without++;
            }
            Assert.Greater(withCrossing, 0, "no throw produced a crossing");
            Assert.Greater(without, 0, "every throw produced a crossing");
        }

        [Test]
        public void Tug_IsLocal_AndSpringsBack()
        {
            var sim = new BandSimulation(new BandSimSettings());
            sim.PlaceRelaxedLoop(Vector3.zero);
            sim.GripMode = true;
            var before = (Vector3[])sim.Positions.Clone();

            int node = 0;
            Vector3 start = before[node];
            Vector3 dir = new Vector3(start.x, 0f, start.z).normalized;
            sim.BeginPinch(node, start);
            bool slipped = false;
            sim.Slipped += () => slipped = true;
            int dragSteps = Mathf.RoundToInt(0.5f / sim.Settings.stepDt);
            for (int i = 0; i < dragSteps && sim.IsPinched; i++)
            {
                sim.UpdatePinchTarget(start + dir * (0.03f * (i + 1) / dragSteps));
                sim.Step();
            }
            Assert.IsFalse(slipped, "small tug should not slip");
            float pulled = Vector3.Distance(sim.Positions[node], before[node]);
            sim.EndPinch();
            RunUntilRest(sim, 5f);

            float moved = Vector3.Distance(sim.Positions[node], before[node]);
            float far = Vector3.Distance(sim.Positions[sim.NodeCount / 2], before[sim.NodeCount / 2]);
            Debug.Log($"tug: pulled {pulled * 1000f:F1} mm, rest {moved * 1000f:F1} mm, far side {far * 1000f:F1} mm");
            Assert.Greater(moved, 0.004f, "tug should leave a lasting change");
            Assert.Less(moved, pulled, "band should spring back somewhat");
            Assert.Less(far, 0.003f, "far side of the band should barely move");
        }

        [Test]
        public void Tug_SlipsOut_UnderHighTension()
        {
            var sim = new BandSimulation(new BandSimSettings());
            sim.PlaceRelaxedLoop(Vector3.zero);
            sim.GripMode = true;
            Vector3 start = sim.Positions[0];
            bool slipped = false;
            sim.Slipped += () => slipped = true;
            sim.BeginPinch(0, start);
            for (int i = 0; i < 600 && sim.IsPinched; i++)
            {
                sim.UpdatePinchTarget(start + Vector3.right * Mathf.Min(0.3f, i * 0.002f));
                sim.Step();
            }
            Assert.IsTrue(slipped);
            Assert.IsFalse(sim.IsPinched);
        }
    }

    public class BandShapeTests
    {
        [Test]
        public void Json_RoundTrips()
        {
            var shape = new BandShape { name = "t", seed = 7, restCircumference = 0.24f };
            shape.points.Add(new Vector2(1, 2));
            shape.points.Add(new Vector2(3, 4));
            var copy = BandShape.FromJson(shape.ToJson());
            Assert.AreEqual(shape.seed, copy.seed);
            Assert.AreEqual(shape.points, copy.points);
        }

        [Test]
        public void FigureEight_HasOneCrossing()
        {
            var pts = new Vector2[64];
            for (int i = 0; i < pts.Length; i++)
            {
                float t = (i + 0.5f) * 2f * Mathf.PI / pts.Length; // offset so no vertex sits on the crossing
                pts[i] = new Vector2(Mathf.Sin(t), Mathf.Sin(t) * Mathf.Cos(t)); // lemniscate
            }
            Assert.AreEqual(1, BandShape.CountSelfIntersections(pts));

            for (int i = 0; i < pts.Length; i++)
            {
                float t = i * 2f * Mathf.PI / pts.Length;
                pts[i] = new Vector2(Mathf.Cos(t), Mathf.Sin(t));
            }
            Assert.AreEqual(0, BandShape.CountSelfIntersections(pts));
        }
    }
}
