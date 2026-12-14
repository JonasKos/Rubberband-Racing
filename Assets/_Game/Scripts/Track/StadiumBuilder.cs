using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace RubberbandRacing.Track
{
    /// <summary>
    /// Meshes for the trackside dressing (plan M6i) from a <see cref="StadiumPlan"/>: barriers (and their collider),
    /// banners, corner signs, grandstands with a crowd, flags and light towers, and the start/finish and sector arches.
    /// Everything uses the vertex-coloured <c>RubberbandRacing/Dressing</c> shader (colours, atlas UVs and animation
    /// in the vertex data). No MonoBehaviour.
    /// </summary>
    public static class StadiumBuilder
    {
        // ── palette (gamma) ─────────────────────────────────────────────────────────────────
        static readonly Color Concrete = new Color(0.80f, 0.80f, 0.78f, 0.22f);
        static readonly Color ConcreteDark = new Color(0.55f, 0.56f, 0.57f, 0.2f);
        static readonly Color Steel = new Color(0.30f, 0.32f, 0.35f, 0.45f);
        static readonly Color SteelLight = new Color(0.78f, 0.80f, 0.82f, 0.55f);
        static readonly Color White = new Color(0.94f, 0.94f, 0.92f, 0.45f);
        // LED boards: a near-black glossy cabinet; the face is dark, its picture is emission (uv1.w × atlas texel).
        static readonly Color LedBlack = new Color(0.04f, 0.04f, 0.045f, 0.5f), LedFace = new Color(0.12f, 0.12f, 0.12f, 0.75f);
        const float LedGlow = 1.3f;
        static readonly Color SteelUnder = new Color(0.22f, 0.23f, 0.26f, 0.3f), Lamp = new Color(1.0f, 0.98f, 0.92f, 0.6f);
        static readonly Color RoofSheet = new Color(0.62f, 0.64f, 0.66f, 0.5f), RoofRib = new Color(0.74f, 0.76f, 0.78f, 0.6f);
        static readonly Color RoofRibSide = new Color(0.48f, 0.50f, 0.53f, 0.5f), RoofGlass = new Color(0.20f, 0.27f, 0.34f, 0.9f);
        static readonly Color SignBack = new Color(0.18f, 0.19f, 0.21f, 0.3f);
        static readonly Color[] SignColors = { new Color(1f, 0.80f, 0.08f, 0.5f), new Color(1f, 0.48f, 0.05f, 0.5f), new Color(0.92f, 0.12f, 0.10f, 0.5f) };
        // M6m: an everyday crowd (whites, greys, denim, navy, black, a few brights); the team colour comes on top.
        static readonly Color[] Shirts =
        {
            new Color(0.92f, 0.92f, 0.90f), new Color(0.90f, 0.90f, 0.88f), new Color(0.62f, 0.63f, 0.65f), new Color(0.20f, 0.26f, 0.42f),
            new Color(0.32f, 0.44f, 0.62f), new Color(0.10f, 0.10f, 0.12f), new Color(0.14f, 0.15f, 0.18f), new Color(0.78f, 0.20f, 0.18f),
            new Color(0.25f, 0.40f, 0.28f), new Color(0.80f, 0.72f, 0.58f), new Color(0.95f, 0.80f, 0.25f), new Color(0.45f, 0.30f, 0.24f),
        };
        static readonly Color[] Skins =
        {
            new Color(0.96f, 0.80f, 0.66f), new Color(0.86f, 0.64f, 0.48f), new Color(0.66f, 0.45f, 0.30f), new Color(0.42f, 0.28f, 0.18f),
        };

        // ── a mesh accumulator with normals, colours and two UV sets ────────────────────────
        public class Buf
        {
            readonly List<Vector3> _v = new List<Vector3>(), _n = new List<Vector3>();
            readonly List<Color> _c = new List<Color>();
            readonly List<Vector2> _uv = new List<Vector2>();
            readonly List<Vector4> _anim = new List<Vector4>();
            readonly List<int> _tri = new List<int>();
            public int VertexCount => _v.Count;

            /// <summary>Colour in gamma (converted to linear for the shader); alpha = smoothness.</summary>
            public int Add(Vector3 p, Vector3 n, Color c, Vector2 uv, Vector4 anim = default)
            {
                _v.Add(p); _n.Add(n);
                var l = c.linear;
                l.a = c.a;
                _c.Add(l); _uv.Add(uv); _anim.Add(anim);
                return _v.Count - 1;
            }

            /// <summary>A triangle wound to face along <paramref name="facing"/>.</summary>
            public void Tri(int a, int b, int c, Vector3 facing)
            {
                if (Vector3.Dot(Vector3.Cross(_v[b] - _v[a], _v[c] - _v[a]), facing) < 0f) { int s = b; b = c; c = s; }
                _tri.Add(a); _tri.Add(b); _tri.Add(c);
            }

            /// <summary>
            /// A flat quad (p00 → p10 is "u", p00 → p01 is "v"), facing along n, mapped to a UV rect.
            /// </summary>
            public void Quad(Vector3 p00, Vector3 p10, Vector3 p01, Vector3 p11, Vector3 n, Color c, Rect uv, Vector4 anim = default)
            {
                int a = Add(p00, n, c, new Vector2(uv.xMin, uv.yMin), anim);
                int b = Add(p10, n, c, new Vector2(uv.xMax, uv.yMin), anim);
                int d = Add(p01, n, c, new Vector2(uv.xMin, uv.yMax), anim);
                int e = Add(p11, n, c, new Vector2(uv.xMax, uv.yMax), anim);
                Tri(a, b, d, n);
                Tri(d, b, e, n);
            }

            public void Quad(Vector3 p00, Vector3 p10, Vector3 p01, Vector3 p11, Vector3 n, Color c, Vector4 anim = default)
            {
                var w = StadiumAtlas.WhiteUv;
                Quad(p00, p10, p01, p11, n, c, new Rect(w, Vector2.zero), anim);
            }

            /// <summary>
            /// An upright box: bottom centre c, horizontal half-axes ex/ez, from y0 to y1. Sides and top (no bottom).
            /// </summary>
            public void Box(Vector3 c, Vector3 ex, Vector3 ez, float y0, float y1, Color col, Vector4 anim = default, bool top = true)
            {
                Vector3 Y(Vector3 v, float y) => new Vector3(v.x, y, v.z);
                Vector3 nx = ex.normalized, nz = ez.normalized;
                Vector3[] k = { c - ex - ez, c + ex - ez, c + ex + ez, c - ex + ez };
                Vector3[] nrm = { -nz, nx, nz, -nx };
                for (int s = 0; s < 4; s++)
                {
                    Vector3 a = k[s], b = k[(s + 1) % 4];
                    Quad(Y(a, y0), Y(b, y0), Y(a, y1), Y(b, y1), nrm[s], col, anim);
                }
                if (top) Quad(Y(k[0], y1), Y(k[1], y1), Y(k[3], y1), Y(k[2], y1), Vector3.up, col, anim);
            }

            /// <summary>A box with arbitrary orientation (centre, three half-axes), all six faces.</summary>
            public void Block(Vector3 c, Vector3 ax, Vector3 ay, Vector3 az, Color col, Vector4 anim = default)
            {
                Vector3[] axes = { ax, ay, az };
                for (int d = 0; d < 3; d++)
                {
                    Vector3 n = axes[d], u = axes[(d + 1) % 3], v = axes[(d + 2) % 3];
                    for (int s = -1; s <= 1; s += 2)
                    {
                        Vector3 f = c + n * s;
                        Quad(f - u - v, f + u - v, f - u + v, f + u + v, n.normalized * s, col, anim);
                    }
                }
            }

            public Mesh ToMesh(string name)
            {
                var m = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
                m.SetVertices(_v);
                m.SetNormals(_n);
                m.SetColors(_c);
                m.SetUVs(0, _uv);
                m.SetUVs(1, _anim);
                m.SetTriangles(_tri, 0, false);
                m.RecalculateBounds();
                return m;
            }
        }

        // ── barriers ────────────────────────────────────────────────────────────────────────
        /// <summary>Cross-sections (lateral from the road-side face, height above the ground) and per-edge colour slot.</summary>
        // A recessed dark crash rail with an accent toe and an LED seam under the silver cap.
        static readonly Vector2[] WallProfile =
        {
            new Vector2(0f, -0.3f), new Vector2(0f, 0.115f), new Vector2(0f, 0.69f),
            new Vector2(0.065f, 0.745f), new Vector2(0.065f, 0.79f), new Vector2(0f, 0.81f),
            new Vector2(0f, 0.89f), new Vector2(0.065f, 0.98f), new Vector2(0.16f, StadiumPlan.WallHeight),
            new Vector2(0.42f, StadiumPlan.WallHeight), new Vector2(StadiumPlan.WallThickness, 0.91f),
            new Vector2(StadiumPlan.WallThickness, -0.3f),
        };
        static readonly int[] WallPaint = { 1, 3, 2, 3, 4, 4, 0, 0, 0, 0, 3 };
        static readonly Color WallWhite = new Color(0.93f, 0.93f, 0.92f, 0.5f);
        static readonly Vector2[] FoamProfile =
        {
            new Vector2(0f, -0.2f), new Vector2(0f, 0.95f), new Vector2(0.14f, StadiumPlan.FoamHeight),
            new Vector2(StadiumPlan.FoamThickness - 0.14f, StadiumPlan.FoamHeight), new Vector2(StadiumPlan.FoamThickness, 0.95f),
            new Vector2(StadiumPlan.FoamThickness, -0.2f),
        };
        const float FoamBlock = 2f;

        public struct BarrierMeshes { public Mesh visual, collider; }

        public static BarrierMeshes BuildBarriers(StadiumPlan p, Color accent)
        {
            var (visual, collider) = BarrierBufs(p, accent);
            return new BarrierMeshes { visual = visual.ToMesh("TrackBarriers"), collider = collider.ToMesh("TrackBarrierCollider") };
        }

        /// <summary>The barriers' visual and collider buffers (thread-safe: no Unity objects; M6l).</summary>
        public static (Buf visual, Buf collider) BarrierBufs(StadiumPlan p, Color accent)
        {
            var t = p.Samples;
            int n = t.Count;
            var b = new Buf();
            var col = new Buf();
            var capColor = new Color(accent.r, accent.g, accent.b, 0.5f);
            var foamA = new Color(accent.r, accent.g, accent.b, 0.35f);
            var foamB = new Color(0.95f, 0.95f, 0.93f, 0.35f);
            for (int side = 0; side < 2; side++)
            {
                float s = side == 0 ? -1f : 1f;
                Vector3 Out(int i) { var r = t.rights[i] * s; r.y = 0f; return r.normalized; }
                Vector3 At(int i, Vector2 q) => new Vector3(t.positions[i].x, p.BarrierGround[side][i] + q.y, t.positions[i].z) + Out(i) * (p.BarrierOffset[side][i] + q.x);
                float along = 0f;
                for (int i = 0; i < n; i++)
                {
                    int j = (i + 1) % n;
                    float segLen = Vector3.Distance(t.positions[i], t.positions[j]);
                    var kind = p.SegmentKind(side, i);
                    if (kind == StadiumPlan.BarrierKind.None) { along += segLen; continue; }
                    bool foam = kind == StadiumPlan.BarrierKind.Foam;
                    var prof = foam ? FoamProfile : WallProfile;
                    Vector2 centroid = Vector2.zero;
                    foreach (var q in prof) centroid += q;
                    centroid /= prof.Length;
                    Color FoamCol() => Mathf.FloorToInt((along + segLen * 0.5f) / FoamBlock) % 2 == 0 ? foamA : foamB;
                    for (int e = 0; e < prof.Length - 1; e++)
                    {
                        Vector2 qa = prof[e], qb = prof[e + 1];
                        Vector2 d = qb - qa;
                        Vector2 n2 = new Vector2(d.y, -d.x).normalized;
                        if (Vector2.Dot(n2, (qa + qb) * 0.5f - centroid) < 0f) n2 = -n2;
                        int finish = foam ? -1 : WallPaint[e];
                        Color c = foam ? FoamCol() : finish == 1 ? capColor : finish == 3 ? LedBlack : finish == 2 ? Steel : WallWhite;
                        Vector4 glow = finish == 4 ? new Vector4(0, 0, 0, 1.8f) : default;
                        Vector3 ni = Out(i) * n2.x + Vector3.up * n2.y, nj = Out(j) * n2.x + Vector3.up * n2.y;
                        var w = StadiumAtlas.WhiteUv;
                        int a0 = b.Add(At(i, qa), ni, c, w, glow), a1 = b.Add(At(j, qa), nj, c, w, glow);
                        int b0 = b.Add(At(i, qb), ni, c, w, glow), b1 = b.Add(At(j, qb), nj, c, w, glow);
                        Vector3 face = (ni + nj) * 0.5f;
                        b.Tri(a0, a1, b0, face);
                        b.Tri(b0, a1, b1, face);
                    }
                    // End caps where a run starts or stops.
                    var tan = new Vector3(t.tangents[i].x, 0f, t.tangents[i].z).normalized;
                    if (p.SegmentKind(side, (i + n - 1) % n) != kind) Cap(b, prof, k => At(i, k), -tan, foam ? FoamCol() : Concrete);
                    if (p.SegmentKind(side, j) != kind) Cap(b, prof, k => At(j, k), tan, foam ? FoamCol() : Concrete);

                    // Collider: road-side face (taller than the wall, so cars can't climb it), top and back.
                    float h = foam ? StadiumPlan.FoamHeight : StadiumPlan.WallHeight, th = foam ? StadiumPlan.FoamThickness : StadiumPlan.WallThickness;
                    Vector2 f0 = new Vector2(0f, -0.6f), f1 = new Vector2(0f, h + 0.3f), k1 = new Vector2(th, h + 0.3f), k0 = new Vector2(th, -0.6f);
                    col.Quad(At(i, f0), At(j, f0), At(i, f1), At(j, f1), -Out(i), Concrete);
                    col.Quad(At(i, f1), At(j, f1), At(i, k1), At(j, k1), Vector3.up, Concrete);
                    col.Quad(At(i, k1), At(j, k1), At(i, k0), At(j, k0), Out(i), Concrete);
                    along += segLen;
                }
            }
            BuildBanners(p, b);
            BuildFences(p, b);
            return (b, col);
        }

        static void Cap(Buf b, Vector2[] prof, System.Func<Vector2, Vector3> at, Vector3 facing, Color c)
        {
            var w = StadiumAtlas.WhiteUv;
            int first = b.VertexCount;
            foreach (var q in prof) b.Add(at(q), facing, c, w);
            for (int k = 1; k < prof.Length - 1; k++) b.Tri(first, first + k, first + k + 1, facing);
        }

        /// <summary>Catch fences on the barriers in front of the stands: posts every ~4 m, a top rail and thin wires.</summary>
        static void BuildFences(StadiumPlan p, Buf b)
        {
            var t = p.Samples;
            int n = t.Count;
            const float Height = 3.2f, Wire = 0.025f;
            for (int side = 0; side < 2; side++)
            {
                var fence = p.Fence[side];
                if (fence == null) continue;
                float s = side == 0 ? -1f : 1f;
                Vector3 Out(int i) { var r = t.rights[i] * s; r.y = 0f; return r.normalized; }
                float H(int i) => p.Barrier[side][i] == StadiumPlan.BarrierKind.Foam ? StadiumPlan.FoamHeight : StadiumPlan.WallHeight;
                // On the top of the barrier, 0.15 m in from its road-side face.
                Vector3 At(int i, float y) => new Vector3(t.positions[i].x, p.BarrierGround[side][i] + H(i) + y, t.positions[i].z) + Out(i) * (p.BarrierOffset[side][i] + 0.15f);
                float sincePost = 99f;
                for (int i = 0; i < n; i++)
                {
                    int j = (i + 1) % n;
                    if (!fence[i] || !fence[j] || p.SegmentKind(side, i) == StadiumPlan.BarrierKind.None) { sincePost = 99f; continue; }
                    Vector3 face = -Out(i);
                    if (sincePost >= 4f)
                    {
                        b.Box(At(i, 0f), Out(i) * 0.05f, Vector3.Cross(Vector3.up, Out(i)) * 0.05f, At(i, -0.05f).y, At(i, Height).y, Steel);
                        sincePost = 0f;
                    }
                    sincePost += t.spacing;
                    // Wires (thin ribbons facing the road) and a top rail.
                    for (int w = 1; w <= 6; w++)
                    {
                        float y = Height * w / 6f;
                        float hw = w == 6 ? 0.06f : Wire;
                        b.Quad(At(i, y - hw), At(j, y - hw), At(i, y + hw), At(j, y + hw), face, w == 6 ? Steel : SteelLight);
                        b.Quad(At(j, y - hw), At(i, y - hw), At(j, y + hw), At(i, y + hw), -face, w == 6 ? Steel : SteelLight);
                    }
                }
            }
        }

        /// <summary>Brand panels on the road-side face of concrete walls along straights.</summary>
        /// <summary>Flexible sails clipped to the outside of the start straight barriers.
        /// Each panel uses the same wave phase on both faces so the seams stay closed.</summary>
        public static Mesh StartFlags(StadiumPlan p, float start, bool reversed, Color accent)
        {
            var b = new Buf();
            var t = p.Samples;
            var gold = new Color(1f, .68f, .04f, .34f);
            accent.a = .36f;
            for (int k = -6; k <= 12; k++)
            {
                if (k == 0) continue;
                int i = t.IndexAt(start + (reversed ? -1 : 1) * k * 14);
                if (Mathf.Abs(t.curvature[i]) > .008f) continue;
                var along = Vector3.ProjectOnPlane(t.tangents[i], Vector3.up).normalized;
                for (int side = 0; side < 2; side++)
                {
                    if (p.Barrier[side][i] != StadiumPlan.BarrierKind.Concrete || p.Fence[side][i]) continue;
                    var outwards = Vector3.Cross(Vector3.up, along) * (side == 0 ? -1 : 1);
                    var pole = p.Lateral(i, side, p.BarrierOffset[side][i] + .44f);
                    pole.y = p.BarrierGround[side][i] + .68f;
                    var right = (outwards + along * .42f).normalized;
                    var normal = Vector3.Cross(right, Vector3.up);
                    b.Box(pole, along * .06f, outwards * .06f, pole.y, pole.y + 6.5f, Steel);
                    float phase = Mathf.Repeat(k * .371f + side * .47f, 1);
                    Color dye = k % 3 == 0 ? gold : accent;
                    for (int face = -1; face <= 1; face += 2)
                    {
                        var n = normal * face;
                        for (int j = 0; j < 12; j++)
                        for (int u = 0; u < 4; u++)
                        {
                            Color c = j is 1 or 2 or 3 ? ((j + u) % 2 == 0 ? White : LedBlack)
                                      : j == 9 ? White : j == 10 ? LedBlack : dye;
                            int Point(int a, int row)
                            {
                                float v = row / 12f, w = a / 4f;
                                float height = 1.46f + 5.04f * v + .68f * w - 1.05f * w * Mathf.Pow(v, 6);
                                Vector3 at = pole + Vector3.up * height + right * (w * 1.68f);
                                // Opposite normals need a half-cycle offset to keep both sides together.
                                return b.Add(at, n, c, StadiumAtlas.WhiteUv, new Vector4(phase + (face < 0 ? .5f : 0), 0, w, 0));
                            }
                            int a0 = Point(u, j), a1 = Point(u + 1, j), a2 = Point(u, j + 1), a3 = Point(u + 1, j + 1);
                            b.Tri(a0, a1, a2, n);
                            b.Tri(a1, a3, a2, n);
                        }
                    }
                }
            }
            return b.ToMesh("TrackStartFlags");
        }

        static void BuildBanners(StadiumPlan p, Buf b)
        {
            var t = p.Samples;
            int n = t.Count;
            int per = Mathf.Max(1, Mathf.RoundToInt(StadiumPlan.BannerLength / t.spacing));
            var white = new Color(1f, 1f, 1f, 0.45f);
            foreach (var bn in p.Banners)
            {
                float s = bn.side == 0 ? -1f : 1f;
                Vector3 At(int i, float y)
                {
                    i %= n;
                    var r = t.rights[i] * s; r.y = 0f; r.Normalize();
                    return new Vector3(t.positions[i].x, p.BarrierGround[bn.side][i] + y, t.positions[i].z) + r * (p.BarrierOffset[bn.side][i] - 0.03f);
                }
                var uv = StadiumAtlas.Brand(bn.brand);
                for (int k = 0; k < bn.panels; k++)
                {
                    int a = bn.first + k * per, e = a + per;
                    float y0 = 0.14f, y1 = y0 + StadiumPlan.BannerHeight;
                    Vector3 A0 = At(a, y0), E0 = At(e, y0), A1 = At(a, y1), E1 = At(e, y1);
                    var r = t.rights[a % n] * s; r.y = 0f;
                    Vector3 face = -r.normalized;
                    // Read left to right from the road: the viewer looks along -face.
                    Vector3 viewRight = Vector3.Cross(Vector3.up, -face);
                    if (Vector3.Dot(E0 - A0, viewRight) >= 0f) b.Quad(A0, E0, A1, E1, face, white, uv);
                    else b.Quad(E0, A0, E1, A1, face, white, uv);
                }
            }
        }

        // ── corner signs ────────────────────────────────────────────────────────────────────
        public static Mesh BuildSigns(StadiumPlan p)
        {
            var b = new Buf();
            foreach (var s in p.Signs)
            {
                Vector3 f = s.facing, right = Vector3.Cross(Vector3.up, -f).normalized; // the viewer's right
                float w = s.width, h = w * 0.42f, bottom = 1.3f;
                float y0 = s.position.y + bottom, y1 = y0 + h;
                Vector3 c = s.position;
                // Posts.
                foreach (float x in new[] { -w * 0.32f, w * 0.32f })
                    b.Box(c + right * x - f * 0.12f, right * 0.07f, f * 0.07f, c.y - 0.5f, y1 - 0.1f, Steel);
                // Board: a thin slab, the chevron face towards the cars.
                Vector3 mid = new Vector3(c.x, (y0 + y1) * 0.5f, c.z);
                b.Block(mid - f * 0.04f, right * (w * 0.5f), Vector3.up * (h * 0.5f), f * 0.04f, SignBack);
                var uv = StadiumAtlas.Chevron;
                if (s.turn < 0) uv = new Rect(uv.xMax, uv.yMin, -uv.width, uv.height);
                Vector3 o = f * 0.005f;
                b.Quad(new Vector3(c.x, y0, c.z) - right * (w * 0.5f) + o, new Vector3(c.x, y0, c.z) + right * (w * 0.5f) + o,
                    new Vector3(c.x, y1, c.z) - right * (w * 0.5f) + o, new Vector3(c.x, y1, c.z) + right * (w * 0.5f) + o, f, SignColors[s.severity], uv);
            }
            return b.ToMesh("TrackSigns");
        }

        // ── grandstands ─────────────────────────────────────────────────────────────────────
        /// <summary>One grandstand with its crowd, roof, flags and front banners.</summary>
        public static Mesh BuildStand(StadiumPlan.Stand s, Color accent, int seed) => StandBuf(s, accent, seed).ToMesh("TrackStand");

        /// <summary>A grandstand's buffer (thread-safe; M6l).</summary>
        public static Buf StandBuf(StadiumPlan.Stand s, Color accent, int seed)
        {
            var b = new Buf();
            uint rng = (uint)(seed * 9781 + 7);
            float Rand() { unchecked { rng = rng * 1664525u + 1013904223u; return (rng >> 8) / 16777216f; } }

            float L = s.length, foot = s.foot - s.origin.y;
            int R = StadiumPlan.StandRows;
            float P = StadiumPlan.Podium, rd = StadiumPlan.RowDepth, rise = StadiumPlan.RowRise;
            float vB = 0.6f + R * rd, back = vB + 0.3f, top = P + R * rise, rail = top + 1.1f;
            Vector3 A = s.along, O = s.outward;
            Vector3 Pt(float u, float v, float y) => s.Point(u, v, y);
            var seat = Color.Lerp(new Color(0.02f, 0.36f, 0.56f, 0.55f), accent, 0.12f);
            var accentDark = new Color(accent.r * 0.7f, accent.g * 0.7f, accent.b * 0.7f, 0.5f);

            // Front wall (towards the track), its top and the walkway behind it.
            b.Quad(Pt(0, 0, foot), Pt(L, 0, foot), Pt(0, 0, P + 0.9f), Pt(L, 0, P + 0.9f), -O, ConcreteDark);
            b.Quad(Pt(0, 0, P + 0.9f), Pt(L, 0, P + 0.9f), Pt(0, 0.25f, P + 0.9f), Pt(L, 0.25f, P + 0.9f), Vector3.up, Concrete);
            b.Quad(Pt(0, 0.25f, P), Pt(L, 0.25f, P), Pt(0, 0.25f, P + 0.9f), Pt(L, 0.25f, P + 0.9f), O, Concrete);
            b.Quad(Pt(0, 0.25f, P), Pt(L, 0.25f, P), Pt(0, 0.6f, P), Pt(L, 0.6f, P), Vector3.up, Concrete);
            // Brand banners along the front wall.
            {
                float bh = 1.3f, bl = bh * 8f, gap = 1.2f;
                int count = Mathf.FloorToInt((L - gap) / (bl + gap));
                float start = (L - count * (bl + gap) + gap) * 0.5f;
                for (int k = 0; k < count; k++)
                {
                    float u0 = start + k * (bl + gap);
                    var uv = StadiumAtlas.Brand(s.brand + k);
                    // The viewer faces +O (looking at the stand from the track); their right is Cross(up, O) = -A... pick by sign.
                    Vector3 viewRight = Vector3.Cross(Vector3.up, O);
                    bool forward = Vector3.Dot(A, viewRight) > 0f;
                    float ua = forward ? u0 : u0 + bl, ub = forward ? u0 + bl : u0;
                    b.Quad(Pt(ua, -0.03f, 0.55f), Pt(ub, -0.03f, 0.55f), Pt(ua, -0.03f, 0.55f + bh), Pt(ub, -0.03f, 0.55f + bh), -O, new Color(1, 1, 1, 0.4f), uv);
                }
            }
            // M6m: an LED ribbon along the top of the front wall: brand boards glowing on a black band (the references'
            // stadiums run a logo ribbon between the seats and the track).
            {
                Vector3 viewRight = Vector3.Cross(Vector3.up, O);
                bool forward = Vector3.Dot(A, viewRight) > 0f;
                float y0 = 2.0f, y1 = P + 0.82f, bh = y1 - y0 - 0.16f, bl = bh * 8f;
                b.Quad(Pt(0, -0.02f, y0), Pt(L, -0.02f, y0), Pt(0, -0.02f, y1), Pt(L, -0.02f, y1), -O, LedBlack);
                int count = Mathf.FloorToInt((L - 0.6f) / (bl + 0.3f));
                float start = (L - count * (bl + 0.3f) + 0.3f) * 0.5f;
                for (int k = 0; k < count; k++)
                {
                    float u0 = start + k * (bl + 0.3f), ua = forward ? u0 : u0 + bl, ub = forward ? u0 + bl : u0;
                    float yb = y0 + 0.08f;
                    b.Quad(Pt(ua, -0.04f, yb), Pt(ub, -0.04f, yb), Pt(ua, -0.04f, yb + bh), Pt(ub, -0.04f, yb + bh), -O, LedFace,
                        StadiumAtlas.Brand(s.brand + 2 + k), new Vector4(0f, 0f, 0f, LedGlow));
                }
            }
            // Rows: risers in the seat colour (they face the track), treads in concrete.
            for (int r = 0; r < R; r++)
            {
                float v0 = 0.6f + r * rd, y0 = P + r * rise, y1 = y0 + rise;
                b.Quad(Pt(0, v0, y0), Pt(L, v0, y0), Pt(0, v0, y1), Pt(L, v0, y1), -O, seat);
                b.Quad(Pt(0, v0, y1), Pt(L, v0, y1), Pt(0, v0 + rd, y1), Pt(L, v0 + rd, y1), Vector3.up, Concrete);
            }
            // Back wall with a rail, and its outside face down to the ground.
            b.Quad(Pt(0, vB, top), Pt(L, vB, top), Pt(0, vB, rail), Pt(L, vB, rail), -O, Concrete);
            b.Quad(Pt(0, vB, rail), Pt(L, vB, rail), Pt(0, back, rail), Pt(L, back, rail), Vector3.up, accentDark);
            b.Quad(Pt(0, back, foot), Pt(L, back, foot), Pt(0, back, rail), Pt(L, back, rail), O, ConcreteDark);
            // Side walls: one slice per step of the profile.
            foreach (float u in new[] { 0f, L })
            {
                Vector3 nrm = u == 0f ? -A : A;
                void Slice(float v0, float v1, float y) => b.Quad(Pt(u, v0, foot), Pt(u, v1, foot), Pt(u, v0, y), Pt(u, v1, y), nrm, ConcreteDark);
                Slice(0f, 0.25f, P + 0.9f);
                Slice(0.25f, 0.6f, P);
                for (int r = 0; r < R; r++) Slice(0.6f + r * rd, 0.6f + (r + 1) * rd, P + (r + 1) * rise);
                Slice(vB, back, rail);
                // Ribbed cladding follows the rake of the seating. A recessed board and painted
                // cap finish each end, which is the first part of the stand seen on approach.
                Vector3 Face(float v, float h, float d) => Pt(u, v, h) + nrm * d;
                float Rake(float v) => Mathf.Lerp(P + .14f, top + .04f, v / back);
                for (int panel = 0; panel < 15; panel++)
                {
                    float v0 = back * panel / 15f, v1 = back * (panel + 1) / 15f;
                    b.Quad(Face(v0, foot, .024f), Face(v1, foot, .024f),
                        Face(v0, Rake(v0), .024f), Face(v1, Rake(v1), .024f), nrm, panel % 2 == 0 ? SteelUnder : Steel);
                    b.Quad(Face(v0, foot, .036f), Face(v0 + .046f, foot, .036f),
                        Face(v0, Rake(v0), .036f), Face(v0 + .046f, Rake(v0), .036f), nrm, LedBlack);
                }
                void Trim(float h, float height, Color colour, float d) =>
                    b.Quad(Face(0, Rake(0) + h, d), Face(back, Rake(back) + h, d),
                        Face(0, Rake(0) + h + height, d), Face(back, Rake(back) + h + height, d), nrm, colour);
                Trim(-.47f, .76f, accentDark, .057f);
                Trim(-.19f, .38f, accent, .067f);
                Trim(.19f, .063f, SteelLight, .072f);
                Trim(.84f, .087f, SteelLight, .072f);
                for (int p = 0; p <= 7; p++)
                {
                    float v = back * p / 7f;
                    b.Box(Face(v, 0, 0), A * .038f, O * .038f,
                        s.origin.y + Rake(v) - .03f, s.origin.y + Rake(v) + .92f, SteelLight);
                }
                bool forward = Vector3.Dot(O, Vector3.Cross(Vector3.up, -nrm)) > 0;
                float left = forward ? 1.1f : back - 1.1f, right = back - left;
                b.Quad(Face(left, .59f, .064f), Face(right, .59f, .064f),
                    Face(left, 1.91f, .064f), Face(right, 1.91f, .064f), nrm,
                    new Color(.96f, .96f, .96f, .42f), StadiumAtlas.Brand(s.brand));
            }

            // Roof: columns at the back, a slab rising towards the track, an accent fascia.
            // M6m: a cantilevered roof that reaches out over the front wall, with a dark underside and girders.
            float roofBack = rail + 4.2f, roofFront = roofBack + 3.0f, thick = 0.35f, vF = -4.6f, vR = back + 0.6f;
            int cols = Mathf.Max(2, Mathf.RoundToInt(L / 15f) + 1);
            for (int k = 0; k < cols; k++)
            {
                float u = Mathf.Lerp(0.4f, L - 0.4f, (float)k / (cols - 1));
                Vector3 c = Pt(u, back + 0.25f, 0f);
                b.Box(c, A * 0.25f, O * 0.25f, s.origin.y + foot, s.origin.y + roofBack, Steel, default, false);
            }
            Vector3 RoofP(float u, float v, float dy)
            {
                float y = Mathf.Lerp(roofFront, roofBack, Mathf.InverseLerp(vF, vR, v));
                return Pt(u, v, y + dy);
            }
            Vector3 up = Vector3.Cross(RoofP(0, vR, 0) - RoofP(0, vF, 0), A).normalized;
            if (up.y < 0f) up = -up;
            // M6m round 11: the top is sheet metal, not a blank slab (it fills the shot from the arch and the
            // air): bays between the columns in slightly different greys, a glazed strip across each bay, a dark
            // gutter along the back and standing-seam ribs every 2 m running down the slope.
            float vS0 = Mathf.Lerp(vF, vR, 0.34f), vS1 = Mathf.Lerp(vF, vR, 0.46f), vG = vR - 0.45f;
            for (int k = 0; k < cols - 1; k++)
            {
                float u0 = k == 0 ? 0f : Mathf.Lerp(0.4f, L - 0.4f, (float)k / (cols - 1));
                float u1 = k == cols - 2 ? L : Mathf.Lerp(0.4f, L - 0.4f, (float)(k + 1) / (cols - 1));
                float g = (k % 3) * 0.025f - 0.025f;
                var sheet = new Color(RoofSheet.r + g, RoofSheet.g + g, RoofSheet.b + g, RoofSheet.a);
                b.Quad(RoofP(u0, vF, 0), RoofP(u1, vF, 0), RoofP(u0, vS0, 0), RoofP(u1, vS0, 0), up, sheet);
                b.Quad(RoofP(u0 + 0.5f, vS0, 0), RoofP(u1 - 0.5f, vS0, 0), RoofP(u0 + 0.5f, vS1, 0), RoofP(u1 - 0.5f, vS1, 0), up, RoofGlass);
                b.Quad(RoofP(u0, vS0, 0), RoofP(u0 + 0.5f, vS0, 0), RoofP(u0, vS1, 0), RoofP(u0 + 0.5f, vS1, 0), up, Steel);
                b.Quad(RoofP(u1 - 0.5f, vS0, 0), RoofP(u1, vS0, 0), RoofP(u1 - 0.5f, vS1, 0), RoofP(u1, vS1, 0), up, Steel);
                b.Quad(RoofP(u0, vS1, 0), RoofP(u1, vS1, 0), RoofP(u0, vG, 0), RoofP(u1, vG, 0), up, sheet);
            }
            b.Quad(RoofP(0, vG, 0), RoofP(L, vG, 0), RoofP(0, vR, 0), RoofP(L, vR, 0), up, SteelUnder);
            for (float u = 1f; u < L - 0.3f; u += 2f)
            {
                const float hw = 0.07f, hr = 0.09f;
                foreach (var (va, vb) in new[] { (vF, vS0), (vS1, vG) })
                {
                    b.Quad(RoofP(u - hw, va, hr), RoofP(u + hw, va, hr), RoofP(u - hw, vb, hr), RoofP(u + hw, vb, hr), up, RoofRib);
                    b.Quad(RoofP(u - hw, va, 0), RoofP(u - hw, vb, 0), RoofP(u - hw, va, hr), RoofP(u - hw, vb, hr), -A, RoofRibSide);
                    b.Quad(RoofP(u + hw, vb, 0), RoofP(u + hw, va, 0), RoofP(u + hw, vb, hr), RoofP(u + hw, va, hr), A, RoofRibSide);
                }
            }
            // The underside carries recessed pale panels between the purlins. Leave the
            // upper skin opaque so the seating remains in shade on the sunny side.
            for (int j = 0; j < 7; j++)
            {
                float va = Mathf.Lerp(vF, vR, j / 7f), vb = Mathf.Lerp(vF, vR, (j + 1) / 7f);
                Color panel = j == 0 || j == 6 ? SteelUnder : j == 2 ? RoofGlass : RoofRibSide;
                b.Quad(RoofP(0, va, -thick), RoofP(L, va, -thick), RoofP(0, vb, -thick), RoofP(L, vb, -thick),
                    -up, panel, new Vector4(0, 0, 0, j == 2 ? .21f : .012f));
            }
            for (float u = 1.1f; u < L; u += 2.2f)
            {
                b.Quad(RoofP(u, vF, -thick - .014f), RoofP(u + .09f, vF, -thick - .014f),
                    RoofP(u, vR, -thick - .014f), RoofP(u + .09f, vR, -thick - .014f), -up, SteelUnder);
            }
            b.Quad(RoofP(0, vF, -thick - 0.7f), RoofP(L, vF, -thick - 0.7f), RoofP(0, vF, 0.1f), RoofP(L, vF, 0.1f), -O, LedBlack);
            b.Quad(RoofP(0, vF - 0.02f, -0.26f), RoofP(L, vF - 0.02f, -0.26f),
                RoofP(0, vF - 0.02f, -0.07f), RoofP(L, vF - 0.02f, -0.07f), -O, Lamp, new Vector4(0, 0, 0, 3f));
            // Skylight frames and the recessed light rows are visible from the starting grid.
            for (int k = 1; k < 7; k++)
            {
                float v = Mathf.Lerp(vF, vR, k / 7f);
                b.Block(RoofP(L * 0.5f, v, -thick - 0.06f), A * (L * 0.5f), Vector3.up * 0.085f, O * 0.07f, RoofRibSide);
            }
            b.Quad(RoofP(0, vR, -thick), RoofP(L, vR, -thick), RoofP(0, vR, 0), RoofP(L, vR, 0), O, Steel);
            foreach (float u in new[] { 0f, L })
            {
                Vector3 nrm = u == 0f ? -A : A;
                b.Quad(RoofP(u, vF, -thick - 0.7f), RoofP(u, vR, -thick), RoofP(u, vF, 0.1f), RoofP(u, vR, 0f), nrm, seat);
            }
            // Cantilever girders under the roof at every column: a tapering web from the back down-stand to the tip.
            for (int k = 0; k < cols; k++)
            {
                float u = Mathf.Lerp(0.4f, L - 0.4f, (float)k / (cols - 1));
                for (int side = -1; side <= 1; side += 2)
                {
                    float uu = u + side * 0.12f;
                    Vector3 nrm = A * side;
                    var p0 = RoofP(uu, vR, -thick); var p1 = RoofP(uu, vF, -thick);
                    var p2 = RoofP(uu, vR, -thick - 2.2f); var p3 = RoofP(uu, vF, -thick - 0.25f);
                    if (side < 0) b.Quad(p2, p3, p0, p1, nrm, Steel); else b.Quad(p3, p2, p1, p0, nrm, Steel);
                }
                // Its bottom chord.
                var q0 = RoofP(u - 0.12f, vR, -thick - 2.2f); var q1 = RoofP(u + 0.12f, vR, -thick - 2.2f);
                var q2 = RoofP(u - 0.12f, vF, -thick - 0.25f); var q3 = RoofP(u + 0.12f, vF, -thick - 0.25f);
                b.Quad(q1, q0, q3, q2, Vector3.down, Steel);
            }
            // A row of floodlight strips under the roof's front edge (bright panels).
            for (float u = 2f; u < L - 2f; u += 4f)
            {
                var l0 = RoofP(u, vF + 0.6f, -thick - 0.02f); var l1 = RoofP(u + 2.2f, vF + 0.6f, -thick - 0.02f);
                var l2 = RoofP(u, vF + 1.1f, -thick - 0.02f); var l3 = RoofP(u + 2.2f, vF + 1.1f, -thick - 0.02f);
                b.Quad(l0, l1, l2, l3, -up, Lamp, StadiumAtlas.Lamps, new Vector4(0, 0, 0, 4f));
            }
            // M6m: a big LED board standing on the roof's front edge, facing the track, on two legs.
            {
                Vector3 viewRight = Vector3.Cross(Vector3.up, O);
                bool forward = Vector3.Dot(A, viewRight) > 0f;
                float bw = Mathf.Min(28f, L * 0.5f), bh = bw / 8f, uc = L * 0.5f, v = vF + 1.4f;
                Vector3 baseP = RoofP(uc, v, 0f);
                float yLeg = baseP.y + 1.8f, yTop = yLeg + bh + 0.5f;
                foreach (float du in new[] { -bw * 0.3f, bw * 0.3f })
                    b.Box(Pt(uc + du, v + 0.35f, 0f), A * 0.15f, O * 0.15f, RoofP(uc + du, v + 0.35f, 0f).y - 0.1f, yLeg + 0.2f, Steel, default, false);
                Vector3 c0 = Pt(uc, v + 0.3f, 0f);
                // The cabinet (dark, a frame around the face) and the face.
                b.Block(new Vector3(c0.x, (yLeg + yTop) * 0.5f, c0.z), A * (bw * 0.5f + 0.25f), Vector3.up * ((yTop - yLeg) * 0.5f), O * 0.25f, LedBlack);
                float ua = forward ? uc - bw * 0.5f : uc + bw * 0.5f, ub = forward ? uc + bw * 0.5f : uc - bw * 0.5f;
                float fy0 = yLeg + 0.25f - s.origin.y, fy1 = fy0 + bh;
                b.Quad(Pt(ua, v + 0.03f, fy0), Pt(ub, v + 0.03f, fy0), Pt(ua, v + 0.03f, fy1), Pt(ub, v + 0.03f, fy1), -O, LedFace,
                    StadiumAtlas.Brand(s.brand + 1), new Vector4(0f, 0f, 0f, LedGlow));
            }
            // Flags along the back of the roof.
            int flags = Mathf.Max(2, Mathf.RoundToInt(L / 12f));
            for (int k = 0; k <= flags; k++)
            {
                float u = Mathf.Lerp(1f, L - 1f, (float)k / flags);
                Vector3 foot0 = RoofP(u, vR - 0.3f, 0f);
                float poleTop = foot0.y + 4.5f;
                b.Box(foot0, A * 0.05f, O * 0.05f, foot0.y - 0.2f, poleTop, Steel);
                Color fc = k % 3 == 0 ? new Color(accent.r, accent.g, accent.b, 0.3f) : k % 3 == 1 ? new Color(0.96f, 0.96f, 0.94f, 0.3f) : StadiumAtlas.BrandBack[(s.brand + k) % StadiumAtlas.BrandCount];
                fc.a = 0.3f;
                float fl = 2.0f, fh = 1.2f, ph = Rand();
                // The flag streams out along "along" from the pole; two faces, wave weight grows to the tip.
                for (int f = -1; f <= 1; f += 2)
                {
                    Vector3 nrm = O * f;
                    float wave = ph + (f < 0 ? .5f : 0);
                    Vector3 a0 = new Vector3(foot0.x, poleTop - fh, foot0.z), a1 = new Vector3(foot0.x, poleTop, foot0.z);
                    int seg = 4;
                    for (int m = 0; m < seg; m++)
                    {
                        float x0 = fl * m / seg, x1 = fl * (m + 1) / seg;
                        var w = StadiumAtlas.WhiteUv;
                        int i0 = b.Add(a0 + A * x0, nrm, fc, w, new Vector4(wave, 0f, x0 / fl, 0f));
                        int i1 = b.Add(a0 + A * x1, nrm, fc, w, new Vector4(wave, 0f, x1 / fl, 0f));
                        int i2 = b.Add(a1 + A * x0, nrm, fc, w, new Vector4(wave, 0f, x0 / fl, 0f));
                        int i3 = b.Add(a1 + A * x1, nrm, fc, w, new Vector4(wave, 0f, x1 / fl, 0f));
                        b.Tri(i0, i1, i2, nrm);
                        b.Tri(i2, i1, i3, nrm);
                    }
                }
            }

            // A continuous rail runs up the centre of each aisle.
            for (float u = 20.65f; u < L - .7f; u += 20f)
            {
                Vector3 lo = Pt(u, .6f, P + 1.13f), hi = Pt(u, vB, top + 1.13f);
                b.Quad(lo - A * .046f, lo + A * .046f, hi - A * .046f, hi + A * .046f, Vector3.up, SteelLight);
                for (int j = -1; j <= 1; j += 2)
                {
                    var d = A * (j * .046f);
                    b.Quad(lo + d, hi + d, lo + d - Vector3.up * .082f, hi + d - Vector3.up * .082f, A * j, Steel);
                }
                for (int r = 0; r <= R; r += 2)
                {
                    float y = P + rise * r + s.origin.y;
                    b.Box(Pt(u, .6f + rd * r, 0), A * .037f, O * .037f, y, y + 1.13f, Steel);
                }
            }

            // Fans arrive in groups. Keep sight gaps in the stands and a straight run up each aisle.
            System.Func<float> random = Rand;
            for (int r = 0; r < R; r++)
            {
                float v = 0.6f + r * rd + rd * 0.55f, y = P + (r + 1) * rise;
                for (float u = 0.8f; u < L - 0.6f; u += 0.62f)
                {
                    // Aisles every 20 m, and empty seats.
                    if (Mathf.Repeat(u, 20f) < 1.3f) continue;
                    float section = .5f + .5f * Mathf.Sin(Mathf.Floor(u / 6f) * 3.71f + seed + r * .12f);
                    if (Rand() > .70f + .22f * section) continue;
                    Color shirt = Shirts[Mathf.FloorToInt(Rand() * Shirts.Length) % Shirts.Length];
                    // Fan blocks take their colours from the stand and the circuit.
                    float group = Rand();
                    if (group < .3f + section * .22f) shirt = (Mathf.FloorToInt(u / 20f) + r / 4) % 3 == 0 ? accent : seat;
                    shirt.a = 0.15f;
                    Color skin = Skins[Mathf.FloorToInt(Rand() * Skins.Length) % Skins.Length];
                    skin.a = 0.2f;
                    float jitter = (Rand() - .5f) * .085f;
                    var place = Pt(u + jitter, v + Rand() * .09f, y);
                    StandSpectators.Add(b, place, -O, shirt, skin, accent, section, random);
                }
            }
            return b;
        }

        // ── light towers ────────────────────────────────────────────────────────────────────
        public static Mesh BuildTowers(StadiumPlan p)
        {
            var b = new Buf();
            foreach (var tw in p.Towers)
            {
                Vector3 f = tw.facing, r = Vector3.Cross(Vector3.up, f).normalized;
                float h = 30f, y = tw.position.y;
                b.Box(tw.position, r * 0.4f, f * 0.4f, y - 1f, y + h, Steel);
                // Head: a frame, the lamp panel facing the track.
                Vector3 head = tw.position + Vector3.up * (y + h + 1.6f - tw.position.y);
                b.Block(head - f * 0.2f, r * 2.8f, Vector3.up * 1.8f, f * 0.3f, Steel);
                Vector3 o = head + f * 0.12f;
                b.Quad(o - r * 2.6f - Vector3.up * 1.6f, o + r * 2.6f - Vector3.up * 1.6f, o - r * 2.6f + Vector3.up * 1.6f, o + r * 2.6f + Vector3.up * 1.6f,
                    f, new Color(1f, 0.97f, 0.9f, 0.6f), StadiumAtlas.Lamps, new Vector4(0f, 0f, 0f, 1.6f));
            }
            return b.ToMesh("TrackTowers");
        }

        // ── arches ──────────────────────────────────────────────────────────────────────────
        public struct ArchMeshes
        {
            public Mesh structure;
            /// <summary>Start lights (start arch only), left to right as the grid sees them.</summary>
            public Mesh[] lamps;
            /// <summary>The glowing strips on the beam (lit when a car passes).</summary>
            public Mesh strip;
            /// <summary>Leg boxes for colliders: centre, half size, rotation.</summary>
            public (Vector3 centre, Vector3 half, Quaternion rot)[] legs;
        }

        /// <summary>
        /// The start/finish arch (with start lights) or a sector arch (labelled 1 or 2). M6m round 12: a swept arch,
        /// not a box gantry: a rounded tube along a half-ellipse from leg to leg (white crown, graphite faces, an
        /// accent underside), brand lettering following the curve on both faces of the start arch, and a sign box
        /// at the apex carrying the brand or sector label. The feet run straight down into the ground.
        /// </summary>
        public static ArchMeshes BuildArch(StadiumPlan.ArchPose a, Color accent, int sector, int lights, int brand)
        {
            var b = new Buf();
            var strip = new Buf();
            bool start = sector == 0;
            Vector3 f = a.forward, r = a.right;
            float roadY = a.centre.y;
            var acc = new Color(accent.r, accent.g, accent.b, 0.55f);
            var graphite = new Color(0.15f, 0.16f, 0.18f, 0.55f);
            Vector3 lp = a.centre - r * a.left, rp = a.centre + r * a.rightLeg;
            lp.y = rp.y = 0f;
            Vector3 c0 = (lp + rp) * 0.5f;
            float half = (a.left + a.rightLeg) * 0.5f;
            float hw = start ? 0.9f : 0.55f, hd = start ? 1.05f : 0.65f, rc = start ? 0.42f : 0.26f;
            float H = start ? Mathf.Clamp(half * 0.31f + 3.8f, 7.8f, 8.5f) : Mathf.Clamp(half * 0.45f + 4f, 8f, 10f);

            // The centreline: x across the road (along r from c0), y up from the road.
            Vector3 Centre(float th) => new Vector3(c0.x, roadY, c0.z) + r * (half * Mathf.Cos(th)) + Vector3.up * (H * Mathf.Sin(th));
            Vector3 Outward(float th) => (r * (Mathf.Cos(th) / half) + Vector3.up * (Mathf.Sin(th) / H)).normalized;

            // Profile: a rounded rectangle (u along the outward normal, v along f), as runs of points per face so
            // the colours change crisply at the middle of each rounded corner.
            const int CornerSteps = 3;
            var ring = new List<(Vector2 p, Vector2 n, Color c)>();
            void Corner(float cu, float cv, float a0, float a1, Color ca, Color cb)
            {
                for (int k = 0; k <= CornerSteps * 2; k++)
                {
                    float t = k / (float)(CornerSteps * 2), ang = Mathf.Lerp(a0, a1, t);
                    var n = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                    var pt = new Vector2(cu, cv) + n * rc;
                    if (k == CornerSteps) { ring.Add((pt, n, ca)); ring.Add((pt, n, cb)); }
                    else ring.Add((pt, n, k < CornerSteps ? ca : cb));
                }
            }
            float iu = hw - rc, iv = hd - rc;
            var crown = White;
            Corner(iu, iv, 0f, Mathf.PI * 0.5f, crown, graphite);                       // crown → front face (+f)
            Corner(-iu, iv, Mathf.PI * 0.5f, Mathf.PI, graphite, acc);                  // front face → underside
            Corner(-iu, -iv, Mathf.PI, Mathf.PI * 1.5f, acc, graphite);                 // underside → back face
            Corner(iu, -iv, Mathf.PI * 1.5f, Mathf.PI * 2f, graphite, crown);           // back face → crown
            ring.Add(ring[0]);

            // Sweep from the left foot (θ = π) to the right one (θ = 0); the feet continue straight down.
            const int Segs = 44;
            var path = new List<(Vector3 c, Vector3 n)>();
            path.Add((new Vector3(lp.x, Mathf.Min(a.groundLeft, roadY) - 1f, lp.z), -r));
            for (int k = 0; k <= Segs; k++)
            {
                float th = Mathf.PI * (1f - k / (float)Segs);
                path.Add((Centre(th), Outward(th)));
            }
            path.Add((new Vector3(rp.x, Mathf.Min(a.groundRight, roadY) - 1f, rp.z), r));
            int prev = -1;
            foreach (var (pc, pn) in path)
            {
                int first = b.VertexCount;
                foreach (var (pp, nn, cc) in ring)
                    b.Add(pc + pn * pp.x + f * pp.y, (pn * nn.x + f * nn.y).normalized, cc, StadiumAtlas.WhiteUv);
                if (prev >= 0)
                    for (int j = 0; j < ring.Count - 1; j++)
                    {
                        var rn = pn * ring[j].n.x + f * ring[j].n.y;
                        b.Tri(prev + j, prev + j + 1, first + j, rn);
                        b.Tri(first + j, prev + j + 1, first + j + 1, rn);
                    }
                prev = first;
            }

            // A band in the plane of one face (side = ±1 along f), between profile u0..u1, over θ0..θ1 (θ0 > θ1),
            // mapped to an atlas rect; `forward` maps the rect's u along decreasing θ.
            void Band(Buf buf, int side, float u0, float u1, float th0, float th1, int segs, Color c, Rect uv, bool forward, Vector4 anim = default)
            {
                Vector3 n = f * side;
                int pv = -1;
                for (int k = 0; k <= segs; k++)
                {
                    float t = k / (float)segs, th = Mathf.Lerp(th0, th1, t);
                    Vector3 pc = Centre(th) + n * (hd + 0.012f), on = Outward(th);
                    float tu = forward ? t : 1f - t;
                    int i0 = buf.Add(pc + on * u0, n, c, new Vector2(Mathf.Lerp(uv.xMin, uv.xMax, tu), uv.yMin), anim);
                    int i1 = buf.Add(pc + on * u1, n, c, new Vector2(Mathf.Lerp(uv.xMin, uv.xMax, tu), uv.yMax), anim);
                    if (pv >= 0) { buf.Tri(pv, pv + 1, i0, n); buf.Tri(i0, pv + 1, i1, n); }
                    pv = i0;
                }
            }
            // A second bow with an open reveal above the main span. The two arcs share
            // supports at the bases, behind the sign and at the quarter points.
            if (start)
            {
                float inner = hw + 0.34f, outer = inner + 1.02f;
                var solid = new Rect(StadiumAtlas.WhiteUv, Vector2.zero);
                for (int side = -1; side <= 1; side += 2)
                {
                    Band(b, side, inner, inner + 0.18f, Mathf.PI, 0, Segs, Lamp, solid, true, new Vector4(0, 0, 0, 3f));
                    Band(b, side, inner + 0.18f, outer, Mathf.PI, 0, Segs, LedBlack, solid, true);
                }
                for (int j = 0; j < Segs; j++)
                {
                    float t0 = Mathf.PI * j / Segs, t1 = Mathf.PI * (j + 1) / Segs;
                    var n0 = Outward(t0); var n1 = Outward(t1);
                    var c = Centre(t0); var d = Centre(t1);
                    var z = f * (hd + 0.012f);
                    void Edge(float h, Vector3 normal, Color col)
                    {
                        var p0 = c + n0 * h; var p1 = d + n1 * h;
                        b.Quad(p0 - z, p1 - z, p0 + z, p1 + z, normal, col);
                    }
                    Edge(outer, n0, SteelLight);
                    Edge(inner, -n0, SteelUnder);
                    if (j % 4 == 0)
                        b.Block(c + n0 * hw, Vector3.Cross(n0, f) * 0.12f, n0 * 0.46f, z * 0.84f, Steel);
                    if (j == 0 || j == Segs - 1)
                    {
                        var basePoint = j == 0 ? c : d;
                        var axis = j == 0 ? n0 : n1;
                        if (j != 0) b.Block(basePoint + axis * hw, Vector3.up * 0.12f, axis * 0.46f, z * 0.84f, Steel);
                        b.Quad(basePoint + axis * inner - z, basePoint + axis * outer - z,
                            basePoint + axis * inner + z, basePoint + axis * outer + z, Vector3.down, SteelUnder);
                    }
                }
            }
            // Arc length per radian near θ, to size the lettering.
            float ArcRate(float th) => new Vector2(half * Mathf.Sin(th), H * Mathf.Cos(th)).magnitude;

            for (int side = -1; side <= 1; side += 2)
            {
                // Face -f is seen by the grid (looking along +f): its right is +r, i.e. along decreasing θ.
                bool fwd = side < 0;
                if (start)
                {
                    float bh = (hw - 0.1f) * 2f * 0.59f, len = bh * 8f;
                    foreach (float thc in new[] { Mathf.PI * 0.76f, Mathf.PI * 0.24f })
                    {
                        float dth = len * 0.5f / ArcRate(thc);
                        Band(b, side, -bh * 0.5f, bh * 0.5f, thc + dth, thc - dth, 16, new Color(1, 1, 1, 0.45f), StadiumAtlas.Brand(1 + 2 * (brand % 2)), fwd, new Vector4(0, 0, 0, 0.32f));
                    }
                }
                // Glow strip along the inner edge of the face.
                Band(strip, side, -hw + 0.06f, -hw + 0.2f, Mathf.PI * 0.97f, Mathf.PI * 0.03f, Segs, new Color(0.9f, 0.9f, 0.9f, 0.6f),
                    new Rect(StadiumAtlas.WhiteUv, Vector2.zero), fwd, new Vector4(0f, 0f, 0f, 1f));
            }

            // The sign box at the apex.
            float signH = start ? 2.2f : 1.4f, signW = start ? Mathf.Min(12f, half * 1.22f) : Mathf.Min(6.5f, half * 0.8f), signD = hd + 0.18f;
            Vector3 bc = new Vector3(c0.x, roadY + H + (start ? 0.65f : 0f), c0.z);
            b.Block(bc, r * (signW * 0.5f), Vector3.up * (signH * 0.5f), f * signD, LedBlack);
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 n = f * side;
                Vector3 viewRight = Vector3.Cross(Vector3.up, -n).normalized;
                Vector3 o = bc + n * (signD + 0.01f);
                float ph = signH * 0.73f, pw = Mathf.Min(ph * 8f, signW - (start ? signH * 1.8f : 0.4f));
                var uv = start ? StadiumAtlas.Brand(2) : StadiumAtlas.Sector(sector);
                b.Quad(o - viewRight * (pw * 0.5f) - Vector3.up * (ph * 0.5f), o + viewRight * (pw * 0.5f) - Vector3.up * (ph * 0.5f),
                    o - viewRight * (pw * 0.5f) + Vector3.up * (ph * 0.5f), o + viewRight * (pw * 0.5f) + Vector3.up * (ph * 0.5f), n, new Color(1, 1, 1, 0.34f), uv, new Vector4(0, 0, 0, 0.72f));
                if (start)
                    foreach (float e in new[] { -1f, 1f })
                    {
                        Vector3 cc = o + viewRight * (e * (signW * 0.5f - signH * 0.5f));
                        float hs = signH * 0.38f;
                        b.Quad(cc - viewRight * hs - Vector3.up * hs, cc + viewRight * hs - Vector3.up * hs, cc - viewRight * hs + Vector3.up * hs,
                            cc + viewRight * hs + Vector3.up * hs, n, new Color(1, 1, 1, 0.4f), StadiumAtlas.Checker);
                    }
            }

            // Colliders: the feet, up to where the arch has curved out of reach.
            var legs = new List<(Vector3, Vector3, Quaternion)>();
            foreach (var (pos, gy) in new[] { (lp, a.groundLeft), (rp, a.groundRight) })
            {
                float y0 = Mathf.Min(gy, roadY) - 1f, y1 = roadY + 4f;
                legs.Add((new Vector3(pos.x, (y0 + y1) * 0.5f, pos.z), new Vector3(hw, (y1 - y0) * 0.5f, hd), Quaternion.LookRotation(f, Vector3.up)));
            }
            float beamY0 = roadY + H - signH * 0.5f;
            Mesh[] lampMeshes = null;
            if (start && lights > 0)
            {
                // A dark board under the beam with a row of lamp pods facing the grid (towards -f).
                float podW = 0.95f, gap = 0.35f, boardW = lights * (podW + gap) + gap, boardH = 1.5f;
                float by = beamY0 - boardH * 0.5f - 0.15f;
                Vector3 bcen = new Vector3(c0.x, by, c0.z);
                b.Block(bcen, r * (boardW * 0.5f), Vector3.up * (boardH * 0.5f), f * 0.3f, SignBack);
                // Hangers.
                foreach (float e in new[] { -0.35f, 0.35f })
                    b.Box(bcen + r * (e * boardW), r * 0.06f, f * 0.06f, by + boardH * 0.5f, beamY0 + 0.05f, Steel, default, false);
                lampMeshes = new Mesh[lights];
                Vector3 viewRight = Vector3.Cross(Vector3.up, f).normalized; // a driver on the grid looks along +f
                for (int k = 0; k < lights; k++)
                {
                    var lb = new Buf();
                    float x = -boardW * 0.5f + gap + podW * 0.5f + k * (podW + gap);
                    foreach (int face in new[] { -1, 1 })
                    {
                        Vector3 n = f * face;
                        Vector3 o = bcen + viewRight * x + n * 0.31f;
                        // Two lamps per pod, one above the other, like a real gantry.
                        foreach (float dy in new[] { -0.36f, 0.36f })
                        {
                            Vector3 cc = o + Vector3.up * dy;
                            float rr = 0.3f;
                            lb.Quad(cc - viewRight * rr - Vector3.up * rr, cc + viewRight * rr - Vector3.up * rr, cc - viewRight * rr + Vector3.up * rr,
                                cc + viewRight * rr + Vector3.up * rr, n, new Color(0.25f, 0.06f, 0.05f, 0.9f), StadiumAtlas.Lens, new Vector4(0f, 0f, 0f, 1f));
                        }
                    }
                    lampMeshes[k] = lb.ToMesh("TrackStartLamp");
                }
            }
            return new ArchMeshes { structure = b.ToMesh("TrackArch"), lamps = lampMeshes, strip = strip.ToMesh("TrackArchStrip"), legs = legs.ToArray() };
        }
    }
}
