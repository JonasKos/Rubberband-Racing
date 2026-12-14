using System.Collections.Generic;
using UnityEngine;

namespace RubberbandRacing.Floor
{
    /// <summary>
    /// A small mesh builder for the bedroom's generated props (plan M6k): rounded boxes (which also make spheres,
    /// capsules and pillows), cylinders and prisms, cones and textured quads, all in one vertex-coloured mesh.
    /// Vertex colour rgb = albedo, a = smoothness; uv0 = a texture rect (untextured parts sample <see cref="WhiteUv"/>).
    /// Pure (no scene objects), so it is EditMode-tested.
    /// </summary>
    public class MeshKit
    {
        public readonly List<Vector3> verts = new List<Vector3>();
        public readonly List<Vector3> normals = new List<Vector3>();
        public readonly List<Color> colors = new List<Color>();
        public readonly List<Vector2> uvs = new List<Vector2>();
        public readonly List<int> tris = new List<int>();

        /// <summary>Applied to everything added (set it to place a part; <see cref="Push"/>/<see cref="Pop"/> nest it).</summary>
        public Matrix4x4 matrix = Matrix4x4.identity;
        readonly Stack<Matrix4x4> _stack = new Stack<Matrix4x4>();

        /// <summary>The uv the untextured parts use: a white texel every room texture keeps in its corner.</summary>
        public static readonly Vector2 WhiteUv = new Vector2(0.002f, 0.002f);

        public void Push(Vector3 pos, Quaternion rot, Vector3? scale = null)
        {
            _stack.Push(matrix);
            matrix = matrix * Matrix4x4.TRS(pos, rot, scale ?? Vector3.one);
        }

        public void Push(Vector3 pos) => Push(pos, Quaternion.identity);
        public void Pop() => matrix = _stack.Pop();

        public int VertexCount => verts.Count;

        int Vert(Vector3 p, Vector3 n, Color c, Vector2 uv)
        {
            verts.Add(matrix.MultiplyPoint3x4(p));
            Vector3 nw = matrix.inverse.transpose.MultiplyVector(n);
            normals.Add(nw.sqrMagnitude > 1e-12f ? nw.normalized : Vector3.up);
            colors.Add(c);
            uvs.Add(uv);
            return verts.Count - 1;
        }

        /// <summary>
        /// A box of <paramref name="size"/> centred on <paramref name="center"/> with edges rounded by
        /// <paramref name="radius"/> (clamped to half the smallest side: radius = half the size gives a sphere or
        /// ellipsoid-ish capsule). <paramref name="seg"/> = subdivisions per face edge.
        /// </summary>
        public void RoundedBox(Vector3 center, Vector3 size, float radius, Color color, int seg = 4, System.Func<int, Rect?> faceUv = null)
        {
            Vector3 half = size * 0.5f;
            radius = Mathf.Clamp(radius, 0f, Mathf.Min(half.x, Mathf.Min(half.y, half.z)));
            Vector3 inner = half - Vector3.one * radius;
            seg = Mathf.Max(1, seg);
            // Six faces of a subdivided cube; every vertex is pushed onto the rounded surface: clamp to the inner box,
            // then out by the radius along the offset. The normal is that offset direction (smooth over the rounding).
            for (int face = 0; face < 6; face++)
            {
                int axis = face / 2;
                float sign = face % 2 == 0 ? 1f : -1f;
                Vector3 n = Vector3.zero; n[axis] = sign;
                Vector3 u = Vector3.zero, v = Vector3.zero;
                u[(axis + 1) % 3] = 1f; v[(axis + 2) % 3] = 1f;
                if (sign < 0f) (u, v) = (v, u);
                int start = verts.Count;
                Rect? fuv = faceUv?.Invoke(face);
                for (int j = 0; j <= seg; j++)
                for (int i = 0; i <= seg; i++)
                {
                    // Cluster the grid near the edges, where the rounding is.
                    float a = Edge(i / (float)seg) * 2f - 1f, b = Edge(j / (float)seg) * 2f - 1f;
                    Vector3 q = n + u * a + v * b;              // on the unit cube
                    Vector3 p = Vector3.Scale(q, half);          // on the box
                    Vector3 c = new Vector3(Mathf.Clamp(p.x, -inner.x, inner.x), Mathf.Clamp(p.y, -inner.y, inner.y), Mathf.Clamp(p.z, -inner.z, inner.z));
                    Vector3 d = p - c;
                    Vector3 nn = d.sqrMagnitude > 1e-14f ? d.normalized : n;
                    Vector3 surf = radius > 0f ? c + nn * radius : p;
                    if (radius <= 0f) nn = n;
                    // Keep the print upright when the surface normal changes axis or sign.
                    Vector2 uv = WhiteUv;
                    if (fuv is Rect fr)
                    {
                        Vector3 up = axis == 1 ? Vector3.forward : Vector3.up;
                        var across = Vector3.Cross(up, -n);
                        uv = fr.center + new Vector2(Vector3.Dot(q, across) * fr.width, Vector3.Dot(q, up) * fr.height) * .5f;
                    }
                    Vert(center + surf, nn, color, uv);
                }
                for (int j = 0; j < seg; j++)
                for (int i = 0; i < seg; i++)
                {
                    int a0 = start + j * (seg + 1) + i;
                    int a1 = a0 + 1, b0 = a0 + seg + 1, b1 = b0 + 1;
                    tris.Add(a0); tris.Add(a1); tris.Add(b0);
                    tris.Add(a1); tris.Add(b1); tris.Add(b0);
                }
            }
        }

        static float Edge(float t) => Mathf.Lerp(t, 0.5f - 0.5f * Mathf.Cos(t * Mathf.PI), 0.6f);

        /// <summary>An ellipsoid (a fully rounded box).</summary>
        public void Sphere(Vector3 center, Vector3 size, Color color, int seg = 6)
        {
            // A rounded box with radius = half the smallest side; scaled so it is an ellipsoid of the given size.
            float m = Mathf.Min(size.x, Mathf.Min(size.y, size.z));
            Push(center, Quaternion.identity, new Vector3(size.x / m, size.y / m, size.z / m));
            RoundedBox(Vector3.zero, Vector3.one * m, m * 0.5f, color, seg);
            Pop();
        }

        /// <summary>A latitude/longitude sphere whose faces are coloured by <paramref name="colorAt"/> (unit direction → colour), flat per face.</summary>
        public void BandedSphere(Vector3 center, float radius, System.Func<Vector3, Color> colorAt, int lon = 32, int lat = 16)
        {
            for (int j = 0; j < lat; j++)
            for (int i = 0; i < lon; i++)
            {
                Vector3 d00 = Dir(i, j), d10 = Dir(i + 1, j), d11 = Dir(i + 1, j + 1), d01 = Dir(i, j + 1);
                Color c = colorAt((d00 + d10 + d11 + d01).normalized);
                int a = Vert(center + d00 * radius, d00, c, WhiteUv), b = Vert(center + d10 * radius, d10, c, WhiteUv);
                int e = Vert(center + d11 * radius, d11, c, WhiteUv), f = Vert(center + d01 * radius, d01, c, WhiteUv);
                tris.Add(a); tris.Add(f); tris.Add(e);
                tris.Add(a); tris.Add(e); tris.Add(b);
            }

            Vector3 Dir(int i, int j)
            {
                float th = Mathf.PI * j / lat, ph = 2f * Mathf.PI * i / lon;
                return new Vector3(Mathf.Sin(th) * Mathf.Cos(ph), -Mathf.Cos(th), Mathf.Sin(th) * Mathf.Sin(ph));
            }
        }

        /// <summary>A cylinder (or prism, with few sides) from <paramref name="a"/> to <paramref name="b"/>; flat-shaded sides when
        /// <paramref name="sides"/> ≤ 8. <paramref name="radiusB"/> &lt; 0 = same as <paramref name="radius"/> (0 makes a cone).</summary>
        public void Cylinder(Vector3 a, Vector3 b, float radius, int sides, Color color, bool caps = true, float radiusB = -1f, float twist = 0f)
        {
            if (radiusB < 0f) radiusB = radius;
            Vector3 axis = b - a;
            float len = axis.magnitude;
            if (len < 1e-7f) return;
            Vector3 dir = axis / len;
            Vector3 x = Vector3.Cross(dir, Mathf.Abs(dir.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            Vector3 y = Vector3.Cross(dir, x);
            bool flat = sides <= 8;
            float slope = (radius - radiusB) / len;
            for (int s = 0; s < sides; s++)
            {
                float a0 = (s / (float)sides) * Mathf.PI * 2f + twist, a1 = ((s + 1) / (float)sides) * Mathf.PI * 2f + twist;
                Vector3 r0 = x * Mathf.Cos(a0) + y * Mathf.Sin(a0), r1 = x * Mathf.Cos(a1) + y * Mathf.Sin(a1);
                Vector3 nf = (r0 + r1).normalized;
                Vector3 n0 = flat ? nf : r0, n1 = flat ? nf : r1;
                n0 = (n0 + dir * slope).normalized; n1 = (n1 + dir * slope).normalized;
                int i0 = Vert(a + r0 * radius, n0, color, WhiteUv);
                int i1 = Vert(a + r1 * radius, n1, color, WhiteUv);
                int i2 = Vert(b + r0 * radiusB, n0, color, WhiteUv);
                int i3 = Vert(b + r1 * radiusB, n1, color, WhiteUv);
                tris.Add(i0); tris.Add(i1); tris.Add(i2);
                tris.Add(i1); tris.Add(i3); tris.Add(i2);
            }
            if (!caps) return;
            Disc(a, -dir, x, y, radius, sides, color, twist);
            if (radiusB > 1e-6f) Disc(b, dir, x, y, radiusB, sides, color, twist);
        }

        void Disc(Vector3 c, Vector3 n, Vector3 x, Vector3 y, float r, int sides, Color color, float twist)
        {
            int ci = Vert(c, n, color, WhiteUv);
            int first = verts.Count;
            for (int s = 0; s < sides; s++)
            {
                float a = (s / (float)sides) * Mathf.PI * 2f + twist;
                Vert(c + (x * Mathf.Cos(a) + y * Mathf.Sin(a)) * r, n, color, WhiteUv);
            }
            bool flip = Vector3.Dot(Vector3.Cross(x, y), n) > 0f;
            for (int s = 0; s < sides; s++)
            {
                int p = first + s, q = first + (s + 1) % sides;
                if (flip) { tris.Add(ci); tris.Add(p); tris.Add(q); }
                else { tris.Add(ci); tris.Add(q); tris.Add(p); }
            }
        }

        /// <summary>A quad with corners p00, p10, p11, p01 (counter-clockwise seen from the front) mapped to <paramref name="uv"/>.</summary>
        public void Quad(Vector3 p00, Vector3 p10, Vector3 p11, Vector3 p01, Rect uv, Color color)
        {
            Vector3 n = Vector3.Cross(p01 - p00, p10 - p00).normalized;
            int a = Vert(p00, n, color, new Vector2(uv.xMin, uv.yMin));
            int b = Vert(p10, n, color, new Vector2(uv.xMax, uv.yMin));
            int c = Vert(p11, n, color, new Vector2(uv.xMax, uv.yMax));
            int d = Vert(p01, n, color, new Vector2(uv.xMin, uv.yMax));
            tris.Add(a); tris.Add(d); tris.Add(c);
            tris.Add(a); tris.Add(c); tris.Add(b);
        }

        /// <summary>A flat rectangle facing <paramref name="normal"/>, <paramref name="size"/> along <paramref name="right"/> × up.</summary>
        public void Panel(Vector3 center, Vector3 normal, Vector3 right, Vector2 size, Rect uv, Color color)
        {
            Vector3 up = Vector3.Cross(right, normal).normalized * size.y * 0.5f;
            Vector3 r = right.normalized * size.x * 0.5f;
            Quad(center - r - up, center + r - up, center + r + up, center - r + up, uv, color);
        }

        /// <summary>A smooth fabric surface. Samples just outside the seams give matching edge normals.</summary>
        public void Fabric(int cols, int rows, System.Func<float, float, Vector3> point, Rect print, Color tint)
        {
            for (int j = 0; j <= rows; j++)
            for (int i = 0; i <= cols; i++)
            {
                float u = i / (float)cols, v = j / (float)rows;
                float t = Mathf.Clamp(v, .001f, .999f);
                var du = point(u + .008f,t) - point(u - .008f,t);
                var dv = point(u,t + .008f) - point(u,t - .008f);
                int a = Vert(point(u,v), Vector3.Cross(dv,du).normalized, tint,
                    print.min + Vector2.Scale(print.size, new Vector2(u,v)));
                if (i == 0 || j == 0) continue;
                int b = a - cols - 1;
                tris.Add(b - 1); tris.Add(a - 1); tris.Add(a);
                tris.Add(b - 1); tris.Add(a); tris.Add(b);
            }
        }

        /// <summary>Sets the uv of the vertices added since <paramref name="fromVertex"/> by planar projection (for a textured face).</summary>
        public void ProjectUv(int fromVertex, System.Func<Vector3, Vector2> project)
        {
            for (int i = fromVertex; i < verts.Count; i++) uvs[i] = project(verts[i]);
        }

        public Mesh ToMesh(string name)
        {
            var m = new Mesh { name = name };
            if (verts.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.SetVertices(verts);
            m.SetNormals(normals);
            m.SetColors(colors);
            m.SetUVs(0, uvs);
            m.SetTriangles(tris, 0);
            m.RecalculateBounds();
            return m;
        }

        public void Clear()
        {
            verts.Clear(); normals.Clear(); colors.Clear(); uvs.Clear(); tris.Clear();
            matrix = Matrix4x4.identity;
            _stack.Clear();
        }

        /// <summary>A colour with its smoothness in alpha.</summary>
        public static Color C(float r, float g, float b, float smooth = 0.3f) => new Color(r, g, b, smooth);
        public static Color C(Color c, float smooth) => new Color(c.r, c.g, c.b, smooth);
    }
}
