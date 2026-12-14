using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using RubberbandRacing.Band;
using RubberbandRacing.Track;
using UnityEngine;

namespace RubberbandRacing.Tests
{
    /// <summary>M6i: trackside dressing (barriers, banners, corner signs, grandstands, towers, arches).</summary>
    public class StadiumTests
    {
        static readonly TrackGenSettings S = new TrackGenSettings();

        struct Built
        {
            public string name;
            public TrackSamples t;
            public GroundSurface g;
            public bool[] deck;
            public StadiumPlan plan;
        }

        static IEnumerable<Built> Tracks()
        {
            string folder = BandShape.DefaultFolder;
            var files = Directory.Exists(folder) ? Directory.GetFiles(folder, "*.json") : new string[0];
            var shapes = new List<(string, List<Vector2>)>();
            foreach (var f in files) shapes.Add((Path.GetFileName(f), BandShape.Load(f).points));
            shapes.Add(("blob", Blob(0.4f)));
            foreach (var (name, pts) in shapes)
            {
                var r = TrackGenerator.Generate(pts, S);
                if (r.samples == null) continue;
                var t = r.samples;
                var g = new GroundSurface(t, S.trackWidth, r.layout.field);
                var deck = TrackDetailBuilder.DeckSamples(t, g);
                var d = TrackDressing.Plan(t, S.trackWidth);
                yield return new Built { name = name, t = t, g = g, deck = deck, plan = StadiumPlan.Plan(d, g, deck) };
            }
        }

        static List<Vector2> Blob(float phase)
        {
            var pts = new List<Vector2>(64);
            for (int i = 0; i < 64; i++)
            {
                float a = i * Mathf.PI * 2f / 64;
                pts.Add(new Vector2(Mathf.Cos(a) * (1f + 0.25f * Mathf.Sin(3f * a + phase)), Mathf.Sin(a) * 0.7f) * 0.05f);
            }
            return pts;
        }

        static float Nearest(TrackSamples t, Vector3 p)
        {
            float best = float.MaxValue;
            foreach (var q in t.positions) best = Mathf.Min(best, (q.x - p.x) * (q.x - p.x) + (q.z - p.z) * (q.z - p.z));
            return Mathf.Sqrt(best);
        }

        [Test]
        public void MountainReliefs_ReachTheSnowLineAndStaySeparateOnTheSky()
        {
            const int size = 128;
            var axes = new List<Vector3>();
            foreach (ParkToys.Toy toy in System.Enum.GetValues(typeof(ParkToys.Toy)))
            {
                var dir = ParkToys.Direction(toy);
                Assert.AreEqual(1f, dir.magnitude, .001f);
                foreach (var axis in axes) Assert.Greater(Vector3.Distance(axis, dir), ParkToys.Span);
                axes.Add(dir);
                var relief = ParkToys.Bake(toy, size);
                float high = 0;
                int visible = 0;
                for (int j = 0; j < relief.Length; j++)
                {
                    if (relief[j].a == 0) continue;
                    float up = ParkToys.Centre + ((j / size + .5f) / size - .5f) * ParkToys.Span;
                    high = Mathf.Max(high, up);
                    if (up > .09f) visible++;
                }
                Assert.That(high, Is.InRange(.129f, .18f), toy.ToString());
                Assert.Greater(visible, 200, toy.ToString());
            }
            Assert.AreEqual(ParkToys.Count, axes.Count);
        }

        [Test]
        public void Balloons_AreRepeatableAboveTheTerrainAndOneSmallMesh()
        {
            foreach (var b in Tracks())
            {
                var mesh = StadiumBalloons.Build(b.g, Color.red, 41).ToMesh("Balloons");
                var second = StadiumBalloons.Build(b.g, Color.red, 41).ToMesh("Repeat");
                try
                {
                    Assert.AreEqual(1, mesh.subMeshCount);
                    Assert.That(mesh.triangles.Length / 3, Is.InRange(100, 10000));
                    var positions = mesh.vertices;
                    CollectionAssert.AreEqual(positions, second.vertices);
                    for (int i = 0; i < positions.Length; i += 17)
                    {
                        Vector3 p = positions[i];
                        Assert.Greater(p.y - b.g.HeightAt(p.x, p.z), 35f);
                    }
                }
                finally
                {
                    Object.DestroyImmediate(mesh);
                    Object.DestroyImmediate(second);
                }
            }
        }

        [Test]
        public void FestivalWheel_UsesDryGroundAwayFromEveryRoadAndOneMesh()
        {
            int sites = 0;
            foreach (var b in Tracks())
            {
                if (b.plan.Wheel is not StadiumPlan.WheelSite site) continue;
                sites++;
                var hub = site.hub;
                Assert.GreaterOrEqual(Nearest(b.t, hub), 84.99f, b.name);
                Assert.IsTrue(b.plan.Blocked(hub.x, hub.z));
                if (b.g.Lakes != null) Assert.GreaterOrEqual(b.g.Lakes.ShoreGap(hub.x, hub.z), 40);
                Assert.AreEqual(1f, site.axis.magnitude, .001f);
                Assert.AreEqual(0f, site.axis.y, .001f);
                var repeat = StadiumPlan.Plan(b.plan.Dressing, b.g, b.deck);
                Assert.AreEqual(site, repeat.Wheel.Value);
            }
            Assert.Greater(sites, 0);
            var wheel = FestivalWheel.Build().ToMesh("TestWheel");
            try
            {
                Assert.AreEqual(1, wheel.subMeshCount);
                Assert.Less(wheel.vertexCount, 32000);
                var motion = new List<Vector4>();
                wheel.GetUVs(1, motion);
                var hinges = new HashSet<Vector2>();
                foreach (var v in motion)
                    if (v.x == -4) hinges.Add(new Vector2(v.y, v.z));
                Assert.AreEqual(24, hinges.Count);
            }
            finally { Object.DestroyImmediate(wheel); }
        }

        [Test]
        public void Barriers_StayOffTheRoad_AndLineMostOfTheLap()
        {
            float half = S.trackWidth * 0.5f;
            foreach (var b in Tracks())
            {
                var p = b.plan;
                int on = 0, total = 0;
                for (int side = 0; side < 2; side++)
                    for (int i = 0; i < b.t.Count; i++)
                    {
                        total++;
                        var kind = p.Barrier[side][i];
                        if (kind == StadiumPlan.BarrierKind.None) continue;
                        on++;
                        Assert.IsFalse(b.deck[i], $"{b.name}: no barrier on a bridge deck (it has parapets)");
                        if (i % 3 != 0) continue;
                        float th = kind == StadiumPlan.BarrierKind.Foam ? StadiumPlan.FoamThickness : StadiumPlan.WallThickness;
                        foreach (float o in new[] { 0f, th })
                        {
                            float d = Nearest(b.t, p.Lateral(i, side, p.BarrierOffset[side][i] + o));
                            Assert.GreaterOrEqual(d, half + 2.4f, $"{b.name}: barrier at sample {i} side {side} is {d - half:0.0} m from a road edge");
                        }
                        // Past the gravel.
                        Assert.GreaterOrEqual(p.BarrierOffset[side][i], half + b.plan.Dressing.Runoff[side][i] - 0.01f, $"{b.name}: barrier inside the gravel");
                    }
                Assert.Greater(on, total / 2, $"{b.name}: barriers line most of the lap ({on}/{total})");
            }
        }

        [Test]
        public void Signs_StandOutsideTheRoad_FacingTheCarsComingIn()
        {
            float half = S.trackWidth * 0.5f;
            int signs = 0;
            foreach (var b in Tracks())
            {
                var t = b.t;
                foreach (var s in b.plan.Signs)
                {
                    signs++;
                    Assert.GreaterOrEqual(Nearest(t, s.position), half + 4f, $"{b.name}: a sign on the road");
                    Assert.AreEqual(0f, s.facing.y, 1e-4f);
                    Assert.AreEqual(1f, s.facing.magnitude, 1e-3f);
                    Assert.IsTrue(s.severity >= 0 && s.severity <= 2 && (s.turn == 1 || s.turn == -1));
                }
            }
            Assert.Greater(signs, 5, "corners get signs");
        }

        [Test]
        public void Stands_AreClearOfTheRoad_AndOfEachOther()
        {
            float half = S.trackWidth * 0.5f;
            int stands = 0, tracks = 0, withStands = 0;
            foreach (var b in Tracks())
            {
                tracks++;
                var list = b.plan.Stands;
                if (list.Count > 0) withStands++;
                for (int k = 0; k < list.Count; k++)
                {
                    stands++;
                    var s = list[k];
                    Assert.AreEqual(1f, s.along.magnitude, 1e-3f);
                    Assert.AreEqual(0f, Vector3.Dot(s.along, s.outward), 1e-3f);
                    Assert.Greater(Vector3.Dot(Vector3.Cross(Vector3.up, s.along), s.outward), 0.99f, "outward is right of along");
                    for (float u = 0f; u <= s.length; u += 5f)
                        for (float v = 0f; v <= StadiumPlan.StandDepth; v += 3f)
                        {
                            var q = s.Point(u, v, 0f);
                            Assert.GreaterOrEqual(Nearest(b.t, q), half + 7f, $"{b.name}: stand {k} reaches the road");
                            if (u > 5f && v > 2f && u < s.length - 5f) Assert.IsTrue(b.plan.Blocked(q.x, q.z), "the foliage keeps off the stand");
                        }
                    for (int m = k + 1; m < list.Count; m++)
                    {
                        var o = list[m];
                        var oc = o.Point(o.length * 0.5f, StadiumPlan.StandDepth * 0.5f, 0f);
                        var sc = s.Point(s.length * 0.5f, StadiumPlan.StandDepth * 0.5f, 0f);
                        Assert.Greater(Vector2.Distance(new Vector2(oc.x, oc.z), new Vector2(sc.x, sc.z)), 20f, $"{b.name}: stands {k} and {m} overlap");
                    }
                    Assert.LessOrEqual(s.foot, s.origin.y, "walls reach down to the lowest ground");
                }
                Assert.AreEqual(2 * list.Count, b.plan.Towers.Count, "two light towers per stand");
                int fence = 0;
                for (int side = 0; side < 2; side++)
                    for (int i = 0; i < b.t.Count; i++)
                        if (b.plan.Fence[side][i])
                        {
                            fence++;
                            Assert.AreNotEqual(StadiumPlan.BarrierKind.None, b.plan.Barrier[side][i], "a fence stands on a barrier");
                        }
                if (list.Count > 0) Assert.Greater(fence, 0, $"{b.name}: catch fences in front of the stands");
            }
            Assert.Greater(withStands, tracks / 2, $"most tracks get grandstands ({withStands}/{tracks})");
        }

        [Test]
        public void CatchFence_LeavesTheStartAndBothSectorsClearInEitherDirection()
        {
            foreach (var b in Tracks())
            {
                int idx = -1;
                for (int side=0; side<2 && idx<0; side++)
                    for (int i=3; i<b.t.Count-3; i++)
                    {
                        var f = b.plan.Fence[side];
                        if (!f[i-3] || !f[i] || !f[i+3]) continue;
                        idx = i;
                        break;
                    }
                if (idx<0) continue;
                foreach (bool reversed in new[] { false, true })
                {
                    var gates = new StadiumPlan.ArchPose[3];
                    for (int k=0; k<3; k++)
                        gates[k] = b.plan.Arch((idx+.3f)*b.t.spacing+(reversed ? -1 : 1)*b.t.length*k/3f, reversed);
                    var fence = CatchFence.Build(b.plan, gates, Color.blue);
                    foreach (var part in new[] { fence.frame, fence.net })
                    {
                        var mesh = part.ToMesh("Fence");
                        try
                        {
                            Assert.Greater(mesh.vertexCount,0);
                            var vertices = mesh.vertices;
                            var indices = mesh.triangles;
                            foreach (var gate in gates)
                            {
                                // Test complete triangle extents, including cables
                                // which can straddle a gate with both ends outside.
                                for (int i=0; i<indices.Length; i+=3)
                                {
                                    Vector3 a = vertices[indices[i]] - gate.centre;
                                    if (a.sqrMagnitude>Mathf.Pow(Mathf.Max(gate.left,gate.rightLeg)+12,2)) continue;
                                    Vector3 c = vertices[indices[i+1]] - gate.centre;
                                    Vector3 d = vertices[indices[i+2]] - gate.centre;
                                    float u = Vector3.Dot(a,gate.forward), v = Vector3.Dot(c,gate.forward), w = Vector3.Dot(d,gate.forward);
                                    if (Mathf.Min(u,Mathf.Min(v,w))>1.4f || Mathf.Max(u,Mathf.Max(v,w))< -1.4f) continue;
                                    float x = Vector3.Dot(a,gate.right);
                                    if (x>=-gate.left-1 && x<=gate.rightLeg+1 && a.y>=-3 && a.y<=9)
                                        Assert.Fail($"Fence overlaps arch on {b.name}, reversed={reversed} at {a}");
                                }
                            }
                        }
                        finally { Object.DestroyImmediate(mesh); }
                    }
                }
                return;
            }
            Assert.Fail("No fenced straight to test");
        }

        [Test]
        public void Verges_FollowGroundTrianglesAndAvoidBridgeDecks()
        {
            foreach (var b in Tracks())
            {
                var runoff = TrackDetailBuilder.RunoffBuf(b.plan.Dressing,b.g,b.deck);
                if (runoff.v.Count == 0) continue;
                var terrain = GroundBuilder.MakePlan(b.g);
                foreach (var chunk in terrain.chunks)
                {
                    if (!chunk.mesh.name.StartsWith("TrackGroundFine")) continue;
                    var v = chunk.mesh.vertices;
                    var t = chunk.mesh.triangles;
                    for (int i=0; i<t.Length; i+=213)
                    {
                        Vector3 p = (v[t[i]]+v[t[i+1]]+v[t[i+2]])/3;
                        Assert.AreEqual(p.y,terrain.MeshHeight(p),.002f);
                    }
                }
                var patches = VergeRenderer.Plan(b.plan,terrain,b.deck,runoff);
                Assert.Greater(patches.grass.Count,0);
                Assert.Greater(patches.gravel.Count,0);
                Assert.IsTrue(runoff.col.Exists(c => c.r>1 || c.g>1), "Preserve distances in metres");
                var bridge = new bool[b.t.Count];
                System.Array.Fill(bridge,true);
                var empty = VergeRenderer.Plan(b.plan,terrain,bridge,TrackDetailBuilder.RunoffBuf(b.plan.Dressing,b.g,bridge));
                Assert.AreEqual(0,empty.grass.Count+empty.gravel.Count);
                return;
            }
            Assert.Fail("No gravel trap to test");
        }

        [Test]
        public void VergeGeometry_HasBuriedRootsAndVisibleTips()
        {
            var contacts = new StadiumBuilder.Buf();
            foreach (var mesh in new[] { VergeMeshes.Turf(contacts), VergeMeshes.Stones(contacts) })
            {
                try
                {
                    Assert.Less(mesh.bounds.min.y,0);
                    Assert.That(mesh.bounds.max.y,Is.InRange(.02f,.26f));
                    Assert.Less(mesh.triangles.Length/3,5000);
                    Assert.AreEqual(mesh.vertexCount,mesh.uv.Length);
                    Assert.AreEqual(mesh.vertexCount,mesh.colors.Length);
                }
                finally { Object.DestroyImmediate(mesh); }
            }
            Assert.Greater(contacts.VertexCount,0);
        }

        [Test]
        public void Plan_IsDeterministic_AndMeshesBuild()
        {
            foreach (var b in Tracks())
            {
                var again = StadiumPlan.Plan(TrackDressing.Plan(b.t, S.trackWidth), b.g, b.deck);
                CollectionAssert.AreEqual(b.plan.BarrierOffset[0], again.BarrierOffset[0], b.name);
                CollectionAssert.AreEqual(b.plan.Barrier[1], again.Barrier[1], b.name);
                Assert.AreEqual(b.plan.Signs.Count, again.Signs.Count);
                Assert.AreEqual(b.plan.Stands.Count, again.Stands.Count);
                Assert.AreEqual(b.plan.Banners.Count, again.Banners.Count);

                var meshes = new List<Mesh>();
                var bar = StadiumBuilder.BuildBarriers(b.plan, Color.blue);
                meshes.Add(bar.visual);
                meshes.Add(bar.collider);
                meshes.Add(StadiumBuilder.BuildSigns(b.plan));
                meshes.Add(StadiumBuilder.BuildTowers(b.plan));
                for (int k = 0; k < b.plan.Stands.Count; k++) meshes.Add(StadiumBuilder.BuildStand(b.plan.Stands[k], Color.red, k));
                var grid = new StartGrid(b.t, S);
                float start = Mathf.Max(0f, grid.Fallback(b.plan.Dressing.Reversed));
                for (int k = 0; k < 3; k++)
                {
                    var pose = b.plan.Arch(start + (b.plan.Dressing.Reversed ? -1f : 1f) * b.t.length * k / 3f, b.plan.Dressing.Reversed);
                    float half = S.trackWidth * 0.5f;
                    Assert.Greater(pose.left, half + 1f, "arch legs stand off the road");
                    Assert.Greater(pose.rightLeg, half + 1f);
                    var a = StadiumBuilder.BuildArch(pose, Color.green, k, k == 0 ? TrackArches.Lights : 0, 0);
                    meshes.Add(a.structure);
                    meshes.Add(a.strip);
                    Assert.AreEqual(k == 0 ? TrackArches.Lights : 0, a.lamps == null ? 0 : a.lamps.Length);
                    if (a.lamps != null) meshes.AddRange(a.lamps);
                    Assert.AreEqual(2, a.legs.Length);
                }
                foreach (var m in meshes)
                {
                    Assert.Greater(m.vertexCount, 0, $"{b.name}: {m.name} is empty");
                    foreach (var v in m.vertices) Assert.IsFalse(float.IsNaN(v.x) || float.IsNaN(v.y) || float.IsNaN(v.z), $"{b.name}: {m.name}");
                    Object.DestroyImmediate(m);
                }
            }
        }

        [Test]
        public void Atlas_RectsAreInsideTheTexture_AndDontOverlap()
        {
            var rects = new List<Rect> { StadiumAtlas.White, StadiumAtlas.Chevron, StadiumAtlas.Checker, StadiumAtlas.Lamps, StadiumAtlas.Lens,
                StadiumAtlas.Sector(1), StadiumAtlas.Sector(2) };
            for (int b = 0; b < StadiumAtlas.BrandCount; b++) rects.Add(StadiumAtlas.Brand(b));
            Assert.AreEqual(StadiumAtlas.BrandCount, StadiumAtlas.Brands.Length);
            for (int i = 0; i < rects.Count; i++)
            {
                Assert.IsTrue(rects[i].xMin >= 0f && rects[i].yMin >= 0f && rects[i].xMax <= 1f && rects[i].yMax <= 1f, $"rect {i}");
                for (int j = i + 1; j < rects.Count; j++) Assert.IsFalse(rects[i].Overlaps(rects[j]), $"rects {i} and {j} overlap");
            }
        }
    }
}
