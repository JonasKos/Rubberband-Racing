using NUnit.Framework;
using RubberbandRacing.Vehicle;
using UnityEngine;

namespace RubberbandRacing.Tests
{
    /// <summary>M6j: the generated car (meshes, LODs, decals) and the pixel font.</summary>
    public class CarModelTests
    {
        static void AssertSane(Mesh m)
        {
            Assert.Greater(m.vertexCount, 0, m.name);
            var v = m.vertices;
            var n = m.normals;
            Assert.AreEqual(v.Length, n.Length, m.name);
            Assert.AreEqual(v.Length, m.colors.Length, m.name);
            for (int i = 0; i < v.Length; i++)
            {
                Assert.IsFalse(float.IsNaN(v[i].x + v[i].y + v[i].z), $"{m.name}: NaN vertex {i}");
                Assert.AreEqual(1f, n[i].magnitude, 1e-3f, $"{m.name}: normal {i} not unit");
            }
            var t = m.triangles;
            Assert.AreEqual(0, t.Length % 3);
            Assert.Greater(t.Length, 0, m.name);
        }

        /// <summary>Every triangle faces the way its vertex normals do (the builder's winding rule), so nothing is inside out.</summary>
        static void AssertWinding(Mesh m)
        {
            var v = m.vertices;
            var n = m.normals;
            var t = m.triangles;
            int bad = 0;
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 g = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                if (Vector3.Dot(g, n[t[i]] + n[t[i + 1]] + n[t[i + 2]]) < 0f) bad++;
            }
            Assert.AreEqual(0, bad, m.name);
        }

        [Test]
        public void Body_BothLods_BuildSane_AndFarIsCheaper()
        {
            var near = CarModelMeshes.Body(0);
            var far = CarModelMeshes.Body(1);
            AssertSane(near);
            AssertSane(far);
            AssertWinding(near);
            AssertWinding(far);
            Assert.Less(far.triangles.Length, near.triangles.Length * 0.6f, "LOD1 should be much lighter");
            Assert.Less(near.triangles.Length / 3, 20000, "body triangle budget");
        }

        [Test]
        public void TailDisplay_FacesTheChaseCameraAndFitsAllThreeDigits()
        {
            for (int lod = 0; lod < 2; lod++)
            {
                var mesh = CarModelMeshes.Body(lod);
                var paint = new System.Collections.Generic.List<Vector4>();
                mesh.GetUVs(1, paint);
                var positions = mesh.vertices;
                var normals = mesh.normals;
                int corners = 0;
                for (int i = 0; i < paint.Count; i++)
                {
                    if (Mathf.Abs(paint[i].w - 6f) > 0.01f || normals[i].z > -0.8f) continue;
                    Vector3 p = positions[i];
                    // These are the shader's three digit cells in local car coordinates.
                    Assert.GreaterOrEqual(Mathf.Abs(p.x), 1.5f * 0.151f);
                    Assert.GreaterOrEqual(Mathf.Abs(p.y - 0.728f), 0.083f);
                    Assert.Less(p.z, -2.69f, "display behind its bezel");
                    corners++;
                }
                Assert.AreEqual(4, corners, $"rear display at LOD {lod}");
            }
        }

        [Test]
        public void Body_FitsTheCarAndClearsTheWheels()
        {
            var spec = CarSpec.CreateDefault();
            var b = CarModelMeshes.Body(0).bounds;
            Assert.Less(b.max.x, 1.0f);
            Assert.Greater(b.min.x, -1.0f);
            Assert.Greater(b.min.y, 0.03f, "floor clear of the ground at rest");
            Assert.Less(b.size.z, 6.0f);
            Assert.Less(b.max.y, 1.1f);
            // Nothing of the body inside a wheel (tyre cylinder at rest) except the suspension, which is separate.
            var v = CarModelMeshes.Body(0).vertices;
            for (int w = 0; w < 4; w++)
            {
                float cx = (w % 2 == 0 ? -0.5f : 0.5f) * spec.trackWidth, cz = (w < 2 ? 0.5f : -0.5f) * spec.wheelbase;
                float hw = (w < 2 ? CarModelMeshes.FrontTyreWidth : CarModelMeshes.RearTyreWidth) * 0.5f;
                foreach (var p in v)
                {
                    bool inside = Mathf.Abs(p.x - cx) < hw && new Vector2(p.y - CarModelMeshes.WheelRadius, p.z - cz).magnitude < CarModelMeshes.WheelRadius;
                    Assert.IsFalse(inside, $"body vertex {p} inside wheel {w}");
                }
            }
            Object.DestroyImmediate(spec);
        }

        [Test]
        public void Wheels_MatchTheSimRadius_AndFaceOut()
        {
            var spec = CarSpec.CreateDefault();
            Assert.AreEqual(spec.wheelRadius, CarModelMeshes.WheelRadius, 1e-4f, "visual and physics wheel radius differ");
            foreach (bool front in new[] { true, false })
                for (int lod = 0; lod < 2; lod++)
                {
                    var m = CarModelMeshes.Wheel(front, lod);
                    AssertSane(m);
                    AssertWinding(m);
                    float r = 0f;
                    foreach (var p in m.vertices) r = Mathf.Max(r, new Vector2(p.y, p.z).magnitude);
                    Assert.AreEqual(CarModelMeshes.WheelRadius, r, 0.002f, m.name);
                    float w = front ? CarModelMeshes.FrontTyreWidth : CarModelMeshes.RearTyreWidth;
                    Assert.AreEqual(w, m.bounds.size.x, 0.02f, m.name);
                }
            Assert.Less(CarModelMeshes.Wheel(true, 1).triangles.Length, CarModelMeshes.Wheel(true, 0).triangles.Length / 2);
            Object.DestroyImmediate(spec);
        }

        [Test]
        public void Body_HasDecalsThatSampleTheirRects_AndPlainPartsSampleTheClearCorner()
        {
            var m = CarModelMeshes.Body(0);
            var uv = new System.Collections.Generic.List<Vector2>();
            var paint = new System.Collections.Generic.List<Vector4>();
            m.GetUVs(0, uv);
            m.GetUVs(1, paint);
            int decals = 0;
            for (int i = 0; i < uv.Count; i++)
            {
                if (Mathf.Abs(paint[i].w - 3f) < 0.01f)
                {
                    decals++;
                    bool inRect = Contains(CarModelMeshes.RoundelUv, uv[i]) || Contains(CarModelMeshes.NumberUv, uv[i]) || Contains(CarModelMeshes.NameUv, uv[i]);
                    Assert.IsTrue(inRect, $"decal uv {uv[i]}");
                }
                else Assert.AreEqual(CarModelMeshes.NoDecalUv, uv[i]);
            }
            Assert.AreEqual(6 * 4 + 7 * 5, decals, "nose roundel, 2 sidepod and 2 endplate numbers, rear wing name, engine cover number (7×5 grid)");
        }

        static bool Contains(Rect r, Vector2 p) => p.x >= r.xMin - 1e-4f && p.x <= r.xMax + 1e-4f && p.y >= r.yMin - 1e-4f && p.y <= r.yMax + 1e-4f;

        [Test]
        public void Decals_DrawNumberAndName_AndLeaveTheCornerClear()
        {
            var px = CarDecals.Pixels(44, "Ada");
            int size = CarDecals.Size;
            Assert.AreEqual(size * size, px.Length);
            Assert.AreEqual(0, px[0].a, "plain parts sample the bottom-left corner: it must stay transparent");
            Assert.AreEqual(0, px[3 * size + 3].a);
            Assert.Greater(Coverage(px, CarModelMeshes.RoundelUv), 0.5f, "roundel disc");
            Assert.Greater(Coverage(px, CarModelMeshes.NumberUv), 0.08f, "plain number");
            Assert.Greater(Coverage(px, CarModelMeshes.NameUv), 0.05f, "name");
            // No name: the name strip stays clear (an empty name must not throw either).
            Assert.AreEqual(0f, Coverage(CarDecals.Pixels(7, ""), CarModelMeshes.NameUv));
            Assert.AreEqual(0f, Coverage(CarDecals.Pixels(7, "~~~"), CarModelMeshes.NameUv));
        }

        static float Coverage(Color32[] px, Rect uv)
        {
            int s = CarDecals.Size, n = 0, on = 0;
            for (int y = Mathf.RoundToInt(uv.yMin * s); y < Mathf.RoundToInt(uv.yMax * s); y++)
                for (int x = Mathf.RoundToInt(uv.xMin * s); x < Mathf.RoundToInt(uv.xMax * s); x++)
                {
                    n++;
                    if (px[y * s + x].a > 127) on++;
                }
            return on / (float)n;
        }

        [Test]
        public void Numbers_AreDistinctPerColour()
        {
            var seen = new System.Collections.Generic.HashSet<int>();
            for (int i = 0; i < Band.BandToyManager.Palette.Length; i++) Assert.IsTrue(seen.Add(CarDecals.NumberFor(i)));
        }

        [Test]
        public void PixelFont_DrawsLettersAndDigits_AndDropsTheRest()
        {
            Assert.AreEqual("ADA 7", PixelFont.Drawable(" ada 7 "));
            Assert.AreEqual("", PixelFont.Drawable("~~"));
            Assert.AreEqual("JS", PixelFont.Drawable("jö§s"));
            foreach (char c in "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789")
            {
                bool any = false;
                for (int y = 0; y < PixelFont.GlyphH; y++)
                    for (int x = 0; x < PixelFont.GlyphW; x++) any |= PixelFont.TextAt(c.ToString(), x + 0.5f, y + 0.5f);
                Assert.IsTrue(any, $"glyph {c}");
            }
            Assert.AreEqual(17f, PixelFont.Width("ABC"));
        }
    }
}
