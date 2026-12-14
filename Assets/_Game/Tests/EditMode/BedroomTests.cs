using NUnit.Framework;
using RubberbandRacing.Audio;
using RubberbandRacing.Floor;
using UnityEngine;

namespace RubberbandRacing.Tests
{
    /// <summary>The child's bedroom (M6k): layout, generated meshes and textures, the hand, the music.</summary>
    public class BedroomTests
    {
        static readonly Vector2 RugSize = new Vector2(2.4f, 3f);
        static readonly Vector2 Launch = new Vector2(0f, -1.75f); // PlayArea.launchPoint (x, z)

        static void AssertSane(Mesh m)
        {
            var v = m.vertices;
            var n = m.normals;
            Assert.Greater(v.Length, 0, m.name);
            Assert.AreEqual(v.Length, n.Length, m.name);
            Assert.AreEqual(v.Length, m.colors.Length, m.name);
            Assert.AreEqual(v.Length, m.uv.Length, m.name);
            for (int i = 0; i < v.Length; i++)
            {
                Assert.IsFalse(float.IsNaN(v[i].x + v[i].y + v[i].z), $"{m.name}: NaN vertex {i}");
                Assert.AreEqual(1f, n[i].magnitude, 1e-3f, $"{m.name}: normal {i} not unit");
            }
            Assert.Greater(m.triangles.Length, 0, m.name);
        }

        /// <summary>Every triangle faces the way its vertex normals do, so nothing is inside out (the props shader culls back faces).</summary>
        static void AssertWinding(Mesh m)
        {
            var v = m.vertices;
            var n = m.normals;
            var t = m.triangles;
            int bad = 0;
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 g = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                if (g.sqrMagnitude < 1e-16f) continue; // degenerate slivers at a sphere's poles
                if (Vector3.Dot(g, n[t[i]] + n[t[i + 1]] + n[t[i + 2]]) < 0f) bad++;
            }
            Assert.AreEqual(0, bad, m.name);
        }

        [Test]
        public void Props_KeepOffTheRugAndClearOfEachOther()
        {
            var p = BedroomPlan.Make(RugSize);
            var rug = p.Rug;
            for (int i = 0; i < p.props.Count; i++)
            {
                var a = p.props[i];
                string name = $"{a.kind}#{i}";
                // Off the throw area (with a margin) …
                float dx = Mathf.Max(rug.xMin - a.position.x, 0f, a.position.x - rug.xMax);
                float dz = Mathf.Max(rug.yMin - a.position.y, 0f, a.position.y - rug.yMax);
                Assert.Greater(Mathf.Sqrt(dx * dx + dz * dz), a.radius + 0.03f, $"{name} is on the rug");
                // … inside the room …
                var f = a.Footprint;
                Assert.IsTrue(f.xMin >= p.room.xMin && f.xMax <= p.room.xMax, $"{name} pokes through a side wall");
                Assert.IsTrue(f.yMin >= p.room.yMin && f.yMax <= p.room.yMax, $"{name} pokes through an end wall");
                // … clear of the player's hand …
                Assert.Greater((a.position - Launch).magnitude, a.radius + 0.5f, $"{name} is under the hand");
                // … and of each other.
                for (int j = i + 1; j < p.props.Count; j++)
                    Assert.Greater((a.position - p.props[j].position).magnitude, a.radius + p.props[j].radius, $"{name} overlaps {p.props[j].kind}#{j}");
            }
        }

        [Test]
        public void Window_FitsInItsWall()
        {
            var p = BedroomPlan.Make(RugSize);
            Assert.Greater(p.windowZ.x, p.room.yMin + 0.3f);
            Assert.Less(p.windowZ.y, p.room.yMax - 0.3f);
            Assert.Greater(p.windowY.x, 0.1f);
            Assert.Less(p.windowY.y, p.wallHeight - 0.1f);
        }

        [Test]
        public void Meshes_BuildSaneAndFaceOut()
        {
            var p = BedroomPlan.Make(RugSize);
            foreach (var m in new[] { BedroomMeshes.Floor(p), BedroomMeshes.Rug(p), BedroomMeshes.Walls(p), BedroomMeshes.Props(p) })
            {
                AssertSane(m);
                AssertWinding(m);
            }
            AssertSane(BedroomMeshes.Ceiling(p)); // shadow-only (two-sided)

            // The rug's top is the floor the band lies on (y = 0), the planks just under it.
            var rug = BedroomMeshes.Rug(p).bounds;
            Assert.AreEqual(0f, rug.max.y, 1e-5f);
            Assert.Less(BedroomMeshes.Floor(p).bounds.max.y, 0f);
            // Nothing in the props stands on the rug.
            var props = BedroomMeshes.Props(p);
            Assert.AreEqual(1, props.subMeshCount, "furniture and toys share one atlas");
            Assert.AreEqual(UnityEngine.Rendering.IndexFormat.UInt16, props.indexFormat, "keep the props mesh within 16-bit indices");
            var r = p.Rug;
            int onRug = 0;
            foreach (var v in props.vertices)
                if (v.y > 0.002f && v.x > r.xMin + 0.01f && v.x < r.xMax - 0.01f && v.z > r.yMin + 0.01f && v.z < r.yMax - 0.01f) onRug++;
            Assert.AreEqual(0, onRug, "prop geometry over the throw area");
        }

        [Test]
        public void MeshKit_PrimitivesFaceOut()
        {
            var k = new MeshKit();
            k.RoundedBox(Vector3.zero, new Vector3(1f, 0.5f, 0.3f), 0.1f, Color.white);
            k.Sphere(new Vector3(2f, 0f, 0f), new Vector3(0.4f, 0.2f, 0.3f), Color.white);
            k.Cylinder(new Vector3(4f, 0f, 0f), new Vector3(4f, 1f, 0.5f), 0.2f, 6, Color.white);
            k.Cylinder(new Vector3(6f, 0f, 0f), new Vector3(6f, 0f, 1f), 0.2f, 16, Color.white, true, 0f);
            k.BandedSphere(new Vector3(8f, 0f, 0f), 0.5f, d => Color.white);
            k.Panel(new Vector3(10f, 0f, 0f), Vector3.back, Vector3.right, Vector2.one, new Rect(0, 0, 1, 1), Color.white);
            var m = k.ToMesh("Primitives");
            AssertSane(m);
            AssertWinding(m);
            // The panel faces the way it was asked to.
            var n = m.normals;
            Assert.AreEqual(-1f, n[n.Length - 1].z, 1e-4f);
        }

        [Test]
        public void HandCursor_PinchesAtItsAnchor()
        {
            int n = HandCursorArt.Size;
            var anchor = HandCursorArt.Anchor;
            int lastGap = -1;
            foreach (float open in new[] { 0f, 0.25f, 0.5f, 0.75f, 1f })
            {
                var px = HandCursorArt.Pixels(open);
                byte A(float u, float v) => px[Mathf.Clamp((int)(v * n), 0, n - 1) * n + Mathf.Clamp((int)(u * n), 0, n - 1)].a;
                // Keep the whole hand and cuff inside the texture during the pinch.
                Assert.AreEqual(0, A(0.01f, 0.01f), $"open {open}: corner");
                for (int i = 0; i < n; i++)
                {
                    Assert.Less(px[i].a, 140, $"open {open}: bottom row cut");
                    Assert.Less(px[(n-1)*n+i].a, 140, $"open {open}: top row cut");
                    Assert.Less(px[i*n].a, 140, $"open {open}: left column cut");
                    Assert.Less(px[i*n+n-1].a, 140, $"open {open}: right column cut");
                }

                // Measure the gap at the band itself. Both pads must stay on this row,
                // with a progressively wider opening either side of the same grip point.
                int row = Mathf.RoundToInt(anchor.y * n) * n;
                int left = Mathf.RoundToInt(anchor.x * n), right = left;
                while (left >= 0 && px[row+left].a < 140) left--;
                while (right < n && px[row+right].a < 140) right++;
                Assert.GreaterOrEqual(left, 0, $"open {open}: index finger");
                Assert.Less(right, n, $"open {open}: thumb");
                int gap = right - left;
                if (open == 0f) Assert.AreEqual(0, gap, "closed grip must cover the band");
                Assert.Greater(gap, lastGap, $"open {open}: separation");
                lastGap = gap;

                // Light skin and dark ink remain legible over the rug.
                int light = 0, ink = 0;
                foreach (var c in px)
                {
                    if (c.a < 250) continue;
                    if (c.r > 200) light++; else if (c.r < 60) ink++;
                }
                Assert.Greater(light, ink, $"open {open}");
                Assert.Greater(ink, n * n / 60, $"open {open}: outline");
            }
            // Shut, the fingertips meet just above the anchor; open, there is a gap there.
            var shut = HandCursorArt.Pixels(0f);
            var wide = HandCursorArt.Pixels(1f);
            int at = Mathf.RoundToInt((anchor.y + 0.03f) * n) * n + Mathf.RoundToInt(anchor.x * n);
            Assert.Greater(shut[at].a, 250, "shut: fingertips at the anchor");
            Assert.Less(wide[at].a, 120, "open: gap at the anchor");
        }

        [Test]
        public void Textures_KeepAWhiteCornerForUntexturedParts()
        {
            var textures = new[] { RoomTextures.Planks(), RoomTextures.Wallpaper(), RoomTextures.PropsAtlas(), RoomTextures.Rug(RugSize) };
            foreach (var t in textures)
            {
                var c = t.GetPixel(0, 0);
                Assert.Greater(c.r + c.g + c.b, 2.9f, t.name);
                Object.DestroyImmediate(t);
            }
        }

        [Test]
        public void Rug_IsPaleSoTheBandsStandOut()
        {
            var t = RoomTextures.Rug(RugSize);
            var px = t.GetPixels32(2);
            double l = 0d;
            foreach (var c in px) l += (0.2126 * c.r + 0.7152 * c.g + 0.0722 * c.b) / 255d;
            l /= px.Length;
            Object.DestroyImmediate(t);
            Assert.Greater(l, 0.55, "the rug should be light on average");
            // Its border marks the throw area's edge: distinctly darker than the middle.
            var full = RoomTextures.Rug(RugSize);
            var edge = full.GetPixel(5, full.height / 2);
            var mid = full.GetPixel(full.width / 2, full.height / 2 + 37);
            Object.DestroyImmediate(full);
            Assert.Less(edge.grayscale, mid.grayscale - 0.1f);
        }

        [Test]
        public void LobbyMusic_LoopsSeamlessly()
        {
            var d = Music.LobbyLoopData();
            Assert.AreEqual(Music.LoopLength, d.Length);
            Assert.AreEqual(Music.Bars * 4 * 60f / Music.Bpm, d.Length / (float)Synth.Rate, 0.01f, "8 bars long");
            float peak = 0f, maxStep = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                Assert.IsFalse(float.IsNaN(d[i]));
                peak = Mathf.Max(peak, Mathf.Abs(d[i]));
                if (i > 0) maxStep = Mathf.Max(maxStep, Mathf.Abs(d[i] - d[i - 1]));
            }
            Assert.Less(peak, 1f);
            Assert.Greater(Synth.Rms(d), 0.05f, "audible");
            // The seam (last → first sample) is no bigger a step than happens inside the loop.
            Assert.LessOrEqual(Mathf.Abs(d[0] - d[d.Length - 1]), maxStep + 1e-4f);
        }

        [Test]
        public void Whoosh_PeaksAroundTheSwap()
        {
            const float peakAt = 2.6f;
            var d = Music.WhooshData(peakAt);
            int win = Synth.Rate / 10;
            float early = Synth.Rms(d, 0, win), atPeak = Synth.Rms(d, Mathf.RoundToInt((peakAt - 0.1f) * Synth.Rate), win);
            Assert.Greater(atPeak, early * 3f, "rises towards the swap");
            Assert.Less(Mathf.Abs(d[d.Length - 1]), 0.01f, "fades out");
        }
    }
}
