using System.Collections.Generic;
using UnityEngine;

namespace RubberbandRacing.Track
{
    /// <summary>
    /// Procedural stylised-clean tree and bush meshes (plan M6h), two LODs each, built once and shared. Simple
    /// rounded forms: broadleaf = a trunk with a clump of soft canopy blobs, pine = stacked drooping cones, poplar =
    /// a tall slim crown, bush = a few low blobs. Canopy normals are bent outwards from the crown's centre so the
    /// clump shades as one soft shape. Vertex colours carry the albedo (with baked ambient occlusion) in rgb and the
    /// wind-sway weight in alpha, for the <c>RubberbandRacing/Foliage</c> shader. The pivot is at the base; the
    /// trunk reaches <see cref="Sink"/> below it so it never floats on a slope.
    /// </summary>
    public static class FoliageMeshes
    {
        public const float Sink = 2f;
        static Mesh[,] _cache;

        // M6m round 7: grey-brown bark (the warmer one read orange in the sun, an orchard of lit trunks).
        static readonly Color Bark = new Color(0.2f, 0.17f, 0.14f), BarkPine = new Color(0.2f, 0.15f, 0.12f);
        static readonly Color Leaf = new Color(0.15f, 0.32f, 0.12f), Needle = new Color(0.11f, 0.26f, 0.12f);
        static readonly Color PoplarLeaf = new Color(0.17f, 0.34f, 0.13f), BushLeaf = new Color(0.18f, 0.35f, 0.13f);

        /// <summary>
        /// M6m round 8: the solid core inside a near crown's leaf cards is darker (the shaded inside of a crown), so
        /// the cards read as the lit outer leaves instead of dark patches on a bright blob.
        /// </summary>
        static Color Core(Color c) => new Color(c.r * 0.68f, c.g * 0.68f, c.b * 0.68f, c.a);
        /// <summary>The far meshes' leaves, as dark as a near crown's cards and core average out (no step at the LOD switch).</summary>
        static Color Far(Color c) => new Color(c.r * 0.86f, c.g * 0.86f, c.b * 0.86f, c.a);

        /// <summary>The mesh for a kind at a LOD (0 = near, 1 = far).</summary>
        public static Mesh Get(FoliageKind kind, int lod)
        {
            if (_cache == null) _cache = new Mesh[4, 2];
            ref Mesh m = ref _cache[(int)kind, lod];
            if (!m) m = Build(kind, lod);
            return m;
        }

        public static Mesh Build(FoliageKind kind, int lod)
        {
            var b = new Builder();
            bool near = lod == 0;
            var rng = new System.Random(17 + (int)kind * 31);
            switch (kind)
            {
                case FoliageKind.Broadleaf:
                {
                    // M6m: an irregular crown of many lumpy leaf clumps on a trunk with a few limbs, closer to a real
                    // park tree than one round blob (the shader adds leaf-cluster detail on top).
                    b.Trunk(Vector3.zero, 6.6f, 0.46f, 0.22f, near ? 8 : 5, Bark);
                    var crown = new Vector3(0f, 9.4f, 0f);
                    var radii = new Vector3(3.9f, 3.2f, 3.9f);
                    b.Blob(crown + new Vector3(0.2f, -0.2f, -0.1f), radii * 0.78f, 1, crown, near ? Core(Leaf) : Far(Leaf), rng, 0.16f);
                    int clumps = near ? 10 : 5;
                    for (int i = 0; i < clumps; i++)
                    {
                        // Spread over the crown's shell (golden-angle spiral, jittered), lower ones wider and lower.
                        float f = (i + 0.5f) / clumps;
                        float y = Mathf.Lerp(0.85f, -0.55f, f) + ((float)rng.NextDouble() - 0.5f) * 0.25f;
                        float ring = Mathf.Sqrt(Mathf.Max(0f, 1f - y * y));
                        float a = i * 2.39996f + (float)rng.NextDouble() * 0.6f;
                        var dir = new Vector3(Mathf.Cos(a) * ring, y, Mathf.Sin(a) * ring);
                        var pos = crown + Vector3.Scale(dir, radii) * (0.72f + 0.2f * (float)rng.NextDouble());
                        float size = Mathf.Lerp(1.5f, 2.3f, (float)rng.NextDouble()) * (near ? 1f : 1.35f);
                        // M6m round 8: near, the clump is a slightly shrunk solid core inside a shell of leaf cards.
                        var clump = new Vector3(size, size * 0.85f, size);
                        b.Blob(pos, near ? clump * 0.82f : clump, near ? 1 : 0, crown, near ? Core(Leaf) : Far(Leaf), rng, 0.22f);
                        if (near) b.Cards(pos, clump, 8, 1.7f, crown, Leaf, rng);
                        // Limbs reaching out to the lower clumps.
                        if (near && y < 0.1f && i % 2 == 0)
                            b.Limb(new Vector3(0f, 5.2f + y, 0f), pos - dir * size * 0.4f, 0.17f, 0.07f, 5, Bark);
                    }
                    break;
                }
                case FoliageKind.Pine:
                {
                    b.Trunk(Vector3.zero, 6f, 0.4f, 0.2f, near ? 7 : 5, BarkPine);
                    int tiers = near ? 4 : 2;
                    var centre = new Vector3(0f, 10f, 0f);
                    for (int k = 0; k < tiers; k++)
                    {
                        float f = k / (float)tiers;
                        float y0 = Mathf.Lerp(3f, 11.5f, f);
                        float y1 = near ? y0 + 6.5f + 2.8f * f : (k == 0 ? 12f : 18f);
                        float r = near ? Mathf.Lerp(4.2f, 1.9f, f) : (k == 0 ? 4.3f : 2.8f);
                        if (!near && k == 1) y0 = 9f;
                        b.Cone(new Vector3(0f, y0, 0f), y1 - y0, r, near ? 11 : 7, centre, Needle, f);
                    }
                    break;
                }
                case FoliageKind.Poplar:
                {
                    b.Trunk(Vector3.zero, 5f, 0.34f, 0.2f, near ? 7 : 5, Bark);
                    var crown = new Vector3(0f, 11f, 0f);
                    var poplar = new Vector3(2.4f, 8.5f, 2.4f);
                    b.Blob(new Vector3(0f, 11.5f, 0f), near ? Vector3.Scale(poplar, new Vector3(0.85f, 0.95f, 0.85f)) : poplar, near ? 2 : 1, crown, near ? Core(PoplarLeaf) : Far(PoplarLeaf), rng, 0.06f);
                    if (near) b.Cards(new Vector3(0f, 11.5f, 0f), poplar, 24, 1.9f, crown, PoplarLeaf, rng);
                    break;
                }
                default: // bush
                {
                    var centre = new Vector3(0f, 0.6f, 0f);
                    if (near)
                    {
                        b.Blob(new Vector3(0f, 1.2f, 0f), new Vector3(1.45f, 1.2f, 1.45f), 1, centre, Core(BushLeaf), rng);
                        b.Blob(new Vector3(1.1f, 0.8f, 0.4f), new Vector3(1.0f, 0.85f, 1.0f), 1, centre, Core(BushLeaf), rng);
                        b.Blob(new Vector3(-0.8f, 0.75f, -0.7f), new Vector3(0.95f, 0.8f, 0.95f), 1, centre, Core(BushLeaf), rng);
                        b.Cards(new Vector3(0f, 1.1f, 0f), new Vector3(1.9f, 1.3f, 1.9f), 12, 1.2f, centre, BushLeaf, rng);
                    }
                    else b.Blob(new Vector3(0f, 1f, 0f), new Vector3(2f, 1.5f, 2f), 0, centre, Far(BushLeaf), rng);
                    break;
                }
            }
            var mesh = b.ToMesh($"Foliage_{kind}_LOD{lod}");
            return mesh;
        }

        static Texture2D _leafTex;

        /// <summary>
        /// M6m round 8: the leaf cards' texture, drawn once: a cluster of ~300 small pointed leaves filling a disc,
        /// pointing roughly outwards. rgb = shade (each leaf lighter or darker, a darker midrib, darker
        /// towards the cluster's core), a = coverage, cut at 0.5 by the shader. Each mip is rescaled so the same
        /// fraction of it passes the cut, so cards keep their fill in the distance instead of thinning to nothing.
        /// </summary>
        public static Texture2D LeafTexture()
        {
            if (_leafTex) return _leafTex;
            const int N = 256;
            var shade = new float[N * N];
            var alpha = new float[N * N];
            var rng = new System.Random(4242);
            float R() => (float)rng.NextDouble();
            for (int k = 0; k < 300; k++)
            {
                // Leaves centred on a disc (uniform, so the middle fills too), pointing roughly outwards.
                float r = Mathf.Sqrt(R()) * 0.36f, a = R() * Mathf.PI * 2f;
                float dir = a + (R() - 0.5f) * 2.2f;
                var d = new Vector2(Mathf.Cos(dir), Mathf.Sin(dir));
                var side = new Vector2(-d.y, d.x);
                float len = Mathf.Lerp(0.06f, 0.1f, R());
                float wid = len * Mathf.Lerp(0.42f, 0.55f, R());
                var b = new Vector2(0.5f + Mathf.Cos(a) * r, 0.5f + Mathf.Sin(a) * r) - d * len * 0.5f;
                float tone = Mathf.Lerp(0.72f, 1.18f, R()) * Mathf.Lerp(0.85f, 1.05f, r / 0.36f);
                int x0 = Mathf.Max(0, (int)((Mathf.Min(b.x, b.x + d.x * len) - wid) * N) - 1), x1 = Mathf.Min(N - 1, (int)((Mathf.Max(b.x, b.x + d.x * len) + wid) * N) + 1);
                int y0 = Mathf.Max(0, (int)((Mathf.Min(b.y, b.y + d.y * len) - wid) * N) - 1), y1 = Mathf.Min(N - 1, (int)((Mathf.Max(b.y, b.y + d.y * len) + wid) * N) + 1);
                for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    var p = new Vector2((x + 0.5f) / N, (y + 0.5f) / N) - b;
                    float along = Vector2.Dot(p, d) / len, across = Vector2.Dot(p, side);
                    if (along < 0f || along > 1f) continue;
                    // A pointed oval: widest a third of the way along.
                    float half = wid * 0.5f * Mathf.Sin(Mathf.PI * Mathf.Pow(along, 0.75f));
                    float edge = half - Mathf.Abs(across);
                    float cov = Mathf.Clamp01(edge * N + 0.5f);
                    if (cov <= 0f) continue;
                    int i = y * N + x;
                    float rib = 1f - 0.18f * Mathf.Clamp01(1f - Mathf.Abs(across) / (0.12f * wid + 1e-4f));
                    float s = tone * rib * Mathf.Lerp(0.9f, 1.05f, along);
                    // Later leaves lie on top.
                    shade[i] = Mathf.Lerp(shade[i], s, cov);
                    alpha[i] = Mathf.Max(alpha[i], cov);
                }
            }
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, true, true)
            {
                name = "LeafCards", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 2,
            };
            float coverage = 0f;
            foreach (var a0 in alpha) if (a0 >= 0.5f) coverage++;
            coverage /= alpha.Length;
            int size = N;
            float[] sh = shade, al = alpha;
            for (int mip = 0; mip < tex.mipmapCount; mip++)
            {
                if (mip > 0)
                {
                    // Box-filter down; shade averaged over covered texels only (no dark fringe).
                    int s2 = size / 2;
                    var nsh = new float[s2 * s2]; var nal = new float[s2 * s2];
                    for (int y = 0; y < s2; y++)
                    for (int x = 0; x < s2; x++)
                    {
                        float aSum = 0f, sSum = 0f;
                        for (int k = 0; k < 4; k++)
                        {
                            int i = (2 * y + (k >> 1)) * size + 2 * x + (k & 1);
                            aSum += al[i]; sSum += sh[i] * al[i];
                        }
                        nal[y * s2 + x] = aSum * 0.25f;
                        nsh[y * s2 + x] = aSum > 0f ? sSum / aSum : 1f;
                    }
                    size = s2; sh = nsh; al = nal;
                }
                // Scale this mip's alpha so the same fraction passes the 0.5 cut as at full size.
                float scale = 1f;
                if (mip > 0)
                {
                    float lo = 0.5f, hi = 8f;
                    for (int it = 0; it < 16; it++)
                    {
                        float m = (lo + hi) * 0.5f, c = 0f;
                        foreach (var v in al) if (v * m >= 0.5f) c++;
                        if (c / al.Length < coverage) lo = m; else hi = m;
                    }
                    scale = (lo + hi) * 0.5f;
                }
                var px = new Color32[size * size];
                for (int i = 0; i < px.Length; i++)
                {
                    byte g = (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp(sh[i] * 0.8f, 0f, 1f) * 255f), 0, 255);
                    px[i] = new Color32(g, g, g, (byte)Mathf.RoundToInt(Mathf.Clamp01(al[i] * scale) * 255f));
                }
                tex.SetPixels32(px, mip);
            }
            tex.Apply(false, true);
            _leafTex = tex;
            return tex;
        }

        /// <summary>Accumulates triangles with normals and vertex colours.</summary>
        class Builder
        {
            readonly List<Vector3> _v = new List<Vector3>(), _n = new List<Vector3>();
            readonly List<Color> _c = new List<Color>();
            /// <summary>uv.xy = leaf-card texture coordinates, uv.z = 1 on cards (0 on the solid parts).</summary>
            readonly List<Vector3> _uv = new List<Vector3>();
            void PadUv() { while (_uv.Count < _v.Count) _uv.Add(Vector3.zero); }

            /// <summary>
            /// M6m round 8: alpha-tested leaf cards scattered over an ellipsoid's shell, mostly sticking out (they make the outline), each at a
            /// random tilt off the surface (cards flat on the shell read as a sphere again). Normals point away from
            /// the crown like the blobs', so the cards shade as one crown; both windings, as cards are seen from
            /// either side. The shader cuts them to the leaf-cluster texture (<see cref="LeafTexture"/>).
            /// </summary>
            public void Cards(Vector3 centre, Vector3 radii, int count, float size, Vector3 crown, Color color, System.Random rng)
            {
                PadUv();
                float R() => (float)rng.NextDouble();
                float crownTop = crown.y + radii.y * 1.3f, crownBottom = crown.y - radii.y * 1.6f;
                for (int k = 0; k < count; k++)
                {
                    // An even-ish spread over the shell (golden-angle spiral, jittered), a little more on top.
                    float f = (k + 0.5f) / count;
                    float y = Mathf.Lerp(0.95f, -0.75f, f) + (R() - 0.5f) * 0.2f;
                    float ring = Mathf.Sqrt(Mathf.Max(0f, 1f - y * y));
                    float a = k * 2.39996f + R() * 0.8f;
                    var u = new Vector3(Mathf.Cos(a) * ring, y, Mathf.Sin(a) * ring);
                    var mid = centre + Vector3.Scale(u, radii) * Mathf.Lerp(0.92f, 1.12f, R());
                    var facing = (u + new Vector3(R() - 0.5f, R() - 0.5f, R() - 0.5f) * 1.8f).normalized;
                    var t1 = Vector3.Cross(facing, Mathf.Abs(facing.y) > 0.95f ? Vector3.right : Vector3.up).normalized;
                    var t2 = Vector3.Cross(facing, t1);
                    float roll = R() * Mathf.PI * 2f, s = size * Mathf.Lerp(0.8f, 1.2f, R()) * 0.5f;
                    var ax = (t1 * Mathf.Cos(roll) + t2 * Mathf.Sin(roll)) * s;
                    var ay = (t2 * Mathf.Cos(roll) - t1 * Mathf.Sin(roll)) * s;
                    int start = _v.Count;
                    for (int c = 0; c < 4; c++)
                    {
                        float cx = (c == 1 || c == 2) ? 1f : -1f, cy = c >= 2 ? 1f : -1f;
                        var p = mid + ax * cx + ay * cy;
                        _v.Add(p);
                        var own = u;
                        var fromCrown = (p - crown).normalized;
                        _n.Add(Vector3.Slerp(own, fromCrown, 0.55f).normalized);
                        float h = Mathf.InverseLerp(crownBottom, crownTop, p.y);
                        float ao = Mathf.Lerp(0.55f, 1.02f, h);
                        _c.Add(new Color(color.r * ao, color.g * ao, color.b * ao, Mathf.Clamp01(0.35f + 0.65f * h)));
                        _uv.Add(new Vector3(cx * 0.5f + 0.5f, cy * 0.5f + 0.5f, 1f));
                    }
                    _t.Add(start); _t.Add(start + 2); _t.Add(start + 1); _t.Add(start); _t.Add(start + 3); _t.Add(start + 2);
                    _t.Add(start); _t.Add(start + 1); _t.Add(start + 2); _t.Add(start); _t.Add(start + 2); _t.Add(start + 3);
                }
            }
            readonly List<int> _t = new List<int>();

            /// <summary>A tapered cylinder from <see cref="Sink"/> below the base up to <paramref name="height"/>, closed at the top.</summary>
            public void Trunk(Vector3 basePos, float height, float r0, float r1, int sides, Color color)
            {
                int start = _v.Count;
                float y0 = basePos.y - Sink;
                for (int ring = 0; ring < 2; ring++)
                {
                    float y = ring == 0 ? y0 : basePos.y + height;
                    float r = ring == 0 ? r0 * 1.1f : r1;
                    for (int i = 0; i <= sides; i++)
                    {
                        float a = i * Mathf.PI * 2f / sides;
                        var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                        _v.Add(basePos + dir * r + Vector3.up * (y - basePos.y));
                        _n.Add(dir);
                        // Darker at the foot and up inside the crown.
                        float ao = ring == 0 ? 0.75f : 0.55f;
                        _c.Add(new Color(color.r * ao, color.g * ao, color.b * ao, ring == 0 ? 0f : 0.25f));
                    }
                }
                for (int i = 0; i < sides; i++)
                {
                    int a = start + i, b = a + 1, c = a + sides + 1, d = c + 1;
                    _t.Add(a); _t.Add(c); _t.Add(b);
                    _t.Add(b); _t.Add(c); _t.Add(d);
                }
            }

            /// <summary>A thin tapered limb (a cylinder from <paramref name="from"/> to <paramref name="to"/>).</summary>
            public void Limb(Vector3 from, Vector3 to, float r0, float r1, int sides, Color color)
            {
                int start = _v.Count;
                var axis = (to - from).normalized;
                var side = Vector3.Cross(axis, Mathf.Abs(axis.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
                var side2 = Vector3.Cross(axis, side);
                for (int ring = 0; ring < 2; ring++)
                {
                    var c = ring == 0 ? from : to;
                    float r = ring == 0 ? r0 : r1;
                    for (int i = 0; i <= sides; i++)
                    {
                        float a = i * Mathf.PI * 2f / sides;
                        var dir = side * Mathf.Cos(a) + side2 * Mathf.Sin(a);
                        _v.Add(c + dir * r);
                        _n.Add(dir);
                        float ao = ring == 0 ? 0.6f : 0.5f;
                        _c.Add(new Color(color.r * ao, color.g * ao, color.b * ao, 0.3f + ring * 0.3f));
                    }
                }
                for (int i = 0; i < sides; i++)
                {
                    int a = start + i, b = a + 1, c = a + sides + 1, d = c + 1;
                    // Both windings: the limb's orientation varies, and the far side stays hidden behind the near one.
                    _t.Add(a); _t.Add(b); _t.Add(c); _t.Add(b); _t.Add(d); _t.Add(c);
                    _t.Add(a); _t.Add(c); _t.Add(b); _t.Add(b); _t.Add(c); _t.Add(d);
                }
            }

            /// <summary>
            /// A soft, slightly lumpy ellipsoid (an icosphere subdivided <paramref name="subdiv"/> times). Normals are
            /// bent towards the direction from <paramref name="crown"/>, so a clump of blobs shades as one crown.
            /// </summary>
            public void Blob(Vector3 centre, Vector3 radii, int subdiv, Vector3 crown, Color color, System.Random rng, float lumps = 0.1f)
            {
                Icosphere(subdiv, out var verts, out var tris);
                int start = _v.Count;
                float phase = (float)rng.NextDouble() * 10f;
                float crownTop = crown.y + radii.y * 1.3f, crownBottom = crown.y - radii.y * 1.6f;
                foreach (var u in verts)
                {
                    float lump = 1f + lumps * (Mathf.Sin(u.x * 5.1f + phase) * Mathf.Sin(u.y * 4.3f + phase * 0.7f) * Mathf.Sin(u.z * 4.7f + phase * 1.3f)
                        + 0.5f * Mathf.Sin(u.x * 9.7f + u.z * 7.3f + phase * 2.1f) * Mathf.Sin(u.y * 8.9f - phase));
                    var p = centre + Vector3.Scale(u, radii) * lump;
                    _v.Add(p);
                    var own = new Vector3(u.x / radii.x, u.y / radii.y, u.z / radii.z).normalized;
                    var fromCrown = (p - crown).normalized;
                    _n.Add(Vector3.Slerp(own, fromCrown, 0.55f).normalized);
                    // Ambient occlusion: darker underneath and towards the crown's core.
                    float h = Mathf.InverseLerp(crownBottom, crownTop, p.y);
                    float core = Mathf.Clamp01(Vector3.Dot(own, fromCrown) * 0.5f + 0.5f);
                    float ao = Mathf.Lerp(0.5f, 0.98f, h) * Mathf.Lerp(0.78f, 1f, core);
                    _c.Add(new Color(color.r * ao, color.g * ao, color.b * ao, Mathf.Clamp01(0.35f + 0.65f * h)));
                }
                foreach (var i in tris) _t.Add(start + i);
            }

            /// <summary>An open cone (a pine tier) with a drooping, slightly wavy rim and a flat underside.</summary>
            public void Cone(Vector3 basePos, float height, float radius, int sides, Vector3 crown, Color color, float tier)
            {
                int start = _v.Count;
                var apex = basePos + Vector3.up * height;
                // Rim ring, apex ring (duplicated per side for clean normals), underside centre.
                for (int i = 0; i <= sides; i++)
                {
                    float a = i * Mathf.PI * 2f / sides + tier * 1.3f;
                    var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    float wave = 1f + 0.08f * Mathf.Sin(i * 2.5f);
                    var rim = basePos + dir * radius * wave + Vector3.down * 0.45f;
                    var slant = (rim - apex).normalized;
                    var normal = Vector3.Cross(Vector3.Cross(Vector3.up, dir), slant).normalized;
                    if (normal.y < 0f) normal = -normal;
                    normal = Vector3.Slerp(normal, (rim - crown).normalized, 0.3f);
                    float ao = Mathf.Lerp(0.62f, 1f, tier);
                    _v.Add(rim); _n.Add(normal); _c.Add(new Color(color.r * ao, color.g * ao, color.b * ao, 0.5f + 0.5f * tier));
                    float aoTop = Mathf.Lerp(0.85f, 1.12f, tier);
                    _v.Add(apex); _n.Add(Vector3.Slerp(normal, Vector3.up, 0.5f).normalized); _c.Add(new Color(color.r * aoTop, color.g * aoTop, color.b * aoTop, 0.6f + 0.4f * tier));
                }
                for (int i = 0; i < sides; i++)
                {
                    int r0 = start + i * 2, a0 = r0 + 1, r1 = r0 + 2;
                    _t.Add(r0); _t.Add(a0); _t.Add(r1);
                }
                // Underside: a flat dark disc so the tier never shows as a hollow shell from below.
                int under = _v.Count;
                _v.Add(basePos + Vector3.down * 0.1f); _n.Add(Vector3.down); _c.Add(new Color(color.r * 0.4f, color.g * 0.4f, color.b * 0.4f, 0.5f));
                for (int i = 0; i <= sides; i++)
                {
                    _v.Add(_v[start + i * 2]); _n.Add(Vector3.down); _c.Add(new Color(color.r * 0.45f, color.g * 0.45f, color.b * 0.45f, 0.5f));
                }
                for (int i = 0; i < sides; i++) { _t.Add(under); _t.Add(under + 1 + i); _t.Add(under + 2 + i); }
            }

            public Mesh ToMesh(string name)
            {
                var m = new Mesh { name = name };
                m.SetVertices(_v);
                m.SetNormals(_n);
                m.SetColors(_c);
                PadUv();
                m.SetUVs(0, _uv);
                m.SetTriangles(_t, 0);
                m.RecalculateBounds();
                m.UploadMeshData(true);
                return m;
            }
        }

        static readonly Dictionary<int, (Vector3[] v, int[] t)> _ico = new Dictionary<int, (Vector3[], int[])>();

        /// <summary>Unit icosphere: 20 × 4^subdiv triangles.</summary>
        static void Icosphere(int subdiv, out Vector3[] verts, out int[] tris)
        {
            if (_ico.TryGetValue(subdiv, out var cached)) { verts = cached.v; tris = cached.t; return; }
            float p = (1f + Mathf.Sqrt(5f)) * 0.5f;
            var v = new List<Vector3>
            {
                new Vector3(-1, p, 0), new Vector3(1, p, 0), new Vector3(-1, -p, 0), new Vector3(1, -p, 0),
                new Vector3(0, -1, p), new Vector3(0, 1, p), new Vector3(0, -1, -p), new Vector3(0, 1, -p),
                new Vector3(p, 0, -1), new Vector3(p, 0, 1), new Vector3(-p, 0, -1), new Vector3(-p, 0, 1),
            };
            for (int i = 0; i < v.Count; i++) v[i] = v[i].normalized;
            var t = new List<int>
            {
                0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
            };
            for (int s = 0; s < subdiv; s++)
            {
                var mid = new Dictionary<long, int>();
                int Mid(int a, int b)
                {
                    long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                    if (mid.TryGetValue(key, out int idx)) return idx;
                    v.Add(((v[a] + v[b]) * 0.5f).normalized);
                    mid[key] = v.Count - 1;
                    return v.Count - 1;
                }
                var nt = new List<int>(t.Count * 4);
                for (int i = 0; i < t.Count; i += 3)
                {
                    int a = t[i], b = t[i + 1], c = t[i + 2];
                    int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                    nt.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
                }
                t = nt;
            }
            // Unity is clockwise-front: the list above is counter-clockwise seen from outside, so flip.
            for (int i = 0; i < t.Count; i += 3) { int x = t[i + 1]; t[i + 1] = t[i + 2]; t[i + 2] = x; }
            verts = v.ToArray();
            tris = t.ToArray();
            _ico[subdiv] = (verts, tris);
        }
    }
}
