using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace RubberbandRacing.Track
{
    /// <summary>
    /// Meshes for the track's surface details (plan M6f): painted borders, raised kerbs, the racing line, painted
    /// arrows, gravel run-off, the start/finish and grid markings, and bridge decks with parapets and pillars.
    /// Placement comes from <see cref="TrackDressing"/>. No MonoBehaviour.
    /// </summary>
    public static class TrackDetailBuilder
    {
        /// <summary>Heights above the road surface of the things painted on it (the road itself sits at RoadLift).</summary>
        public const float PaintLift = 0.012f, LineLift = 0.006f, MarkLift = 0.016f;
        public const float KerbHeight = 0.07f, KerbStripe = 3f;
        /// <summary>Accent strip at the road edge, then a white line inside it.</summary>
        public const float EdgeStrip = 1.08f, EdgeGap = 0.05f, EdgeLine = 0.14f;
        /// <summary>A section of road this far above the ground under it is a bridge deck.</summary>
        public const float DeckHeight = 2.5f, DeckDepth = 1.2f, ParapetHeight = 0.9f, ParapetWidth = 0.45f;

        // ── a small mesh accumulator ────────────────────────────────────────────────────────
        public class Buf
        {
            public readonly List<Vector3> v = new List<Vector3>();
            public readonly List<Vector2> uv = new List<Vector2>();
            public readonly List<Color> col = new List<Color>();
            public readonly List<int>[] subs;
            public Buf(int submeshes) { subs = new List<int>[submeshes]; for (int i = 0; i < submeshes; i++) subs[i] = new List<int>(); }

            public int Add(Vector3 p, Vector2 uv0, Color c) { v.Add(p); uv.Add(uv0); col.Add(c); return v.Count - 1; }

            /// <summary>Two triangles; corners in order a0, a1 (forward along a), b0, b1. Faces along Cross(a1 - a0, b0 - a0).</summary>
            public void Quad(int sub, int a0, int a1, int b0, int b1)
            {
                subs[sub].Add(a0); subs[sub].Add(a1); subs[sub].Add(b0);
                subs[sub].Add(b0); subs[sub].Add(a1); subs[sub].Add(b1);
            }

            public void Quad(int sub, Vector3 a0, Vector3 a1, Vector3 b0, Vector3 b1, Color c)
            {
                int i = Add(a0, new Vector2(0f, 0f), c);
                Add(a1, new Vector2(0f, 1f), c); Add(b0, new Vector2(1f, 0f), c); Add(b1, new Vector2(1f, 1f), c);
                Quad(sub, i, i + 1, i + 2, i + 3);
            }

            public void Tri(int sub, Vector3 a, Vector3 b, Vector3 c, Color col0)
            {
                int i = Add(a, Vector2.zero, col0); Add(b, Vector2.zero, col0); Add(c, Vector2.zero, col0);
                subs[sub].Add(i); subs[sub].Add(i + 1); subs[sub].Add(i + 2);
            }

            /// <summary>
            /// A ribbon between two rails of points (one per sample, closed loop), segments i→i+1 drawn where
            /// <paramref name="sub"/> returns ≥ 0 (its submesh). The face points along Cross(forward, b - a).
            /// Each ribbon has its own vertices, so it is smooth along its length and sharp against other ribbons.
            /// </summary>
            public void Ribbon(Vector3[] a, Vector3[] b, System.Func<int, int> sub, float vScale = 0.1f, Color? colour = null,
                Color[] colours = null, float uA = 0f, float uB = 1f)
            {
                int n = a.Length;
                int[] idx = new int[n];
                var c = colour ?? Color.white;
                // Only emit vertices that a drawn segment uses.
                for (int i = 0; i < n; i++) idx[i] = -1;
                float along = 0f;
                for (int i = 0; i < n; i++)
                {
                    int j = (i + 1) % n;
                    int s = sub(i);
                    if (i > 0) along += Vector3.Distance(a[i], a[i - 1]);
                    if (s < 0) continue;
                    if (idx[i] < 0) idx[i] = AddPair(a[i], b[i], along * vScale, colours != null ? colours[i] : c, uA, uB);
                    float alongJ = along + Vector3.Distance(a[j], a[i]);
                    // The seam (j = 0) gets its own pair so the UVs don't run back.
                    int jj = j == 0 ? AddPair(a[j], b[j], alongJ * vScale, colours != null ? colours[j] : c, uA, uB)
                        : (idx[j] >= 0 ? idx[j] : (idx[j] = AddPair(a[j], b[j], alongJ * vScale, colours != null ? colours[j] : c, uA, uB)));
                    Quad(s, idx[i], jj, idx[i] + 1, jj + 1);
                }
            }

            int AddPair(Vector3 a, Vector3 b, float vv, Color c, float uA, float uB)
            {
                int i = Add(a, new Vector2(uA, vv), c);
                Add(b, new Vector2(uB, vv), c);
                return i;
            }

            public Mesh ToMesh(string name)
            {
                var m = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
                m.SetVertices(v);
                m.SetUVs(0, uv);
                m.SetColors(col);
                m.subMeshCount = subs.Length;
                for (int i = 0; i < subs.Length; i++) m.SetTriangles(subs[i], i, false);
                m.RecalculateNormals();
                m.RecalculateBounds();
                return m;
            }
        }

        static Vector3[] Rail(TrackSamples t, float lateral, float lift)
        {
            var r = new Vector3[t.Count];
            for (int i = 0; i < t.Count; i++) r[i] = t.positions[i] + t.rights[i] * lateral + Vector3.up * lift;
            return r;
        }

        static Vector3[] Rail(TrackSamples t, float[] lateral, float add, float lift)
        {
            var r = new Vector3[t.Count];
            for (int i = 0; i < t.Count; i++) r[i] = t.positions[i] + t.rights[i] * (lateral[i] + add) + Vector3.up * lift;
            return r;
        }

        // ── decks ───────────────────────────────────────────────────────────────────────────
        /// <summary>Samples on a bridge deck: the road stands at least <see cref="DeckHeight"/> above the ground under it.</summary>
        public static bool[] DeckSamples(TrackSamples t, GroundSurface ground)
        {
            int n = t.Count;
            var deck = new bool[n];
            if (ground == null) return deck;
            for (int i = 0; i < n; i++)
            {
                Vector3 p = t.positions[i];
                deck[i] = p.y - ground.HeightAt(p.x, p.z) >= DeckHeight;
            }
            // Fill single-sample gaps so parapets don't flicker on and off.
            var src = (bool[])deck.Clone();
            for (int i = 0; i < n; i++) if (!src[i] && src[(i + n - 1) % n] && src[(i + 1) % n]) deck[i] = true;
            return deck;
        }

        // ── paint ───────────────────────────────────────────────────────────────────────────
        /// <summary>Road-edge paint: submesh 0 white lines, 1 the accent strip.</summary>
        public static Mesh BuildPaint(TrackSamples t, float width)
        {
            var b = new Buf(2);
            float h = width * 0.5f, lift = TrackMeshBuilder.RoadLift + PaintLift;
            for (int side = -1; side <= 1; side += 2)
            {
                float s = side;
                // a = left rail, b = right rail (face up).
                float stripIn = h - EdgeStrip, lineOut = stripIn - EdgeGap, lineIn = lineOut - EdgeLine;
                float outer = s * (h - 0.05f);
                b.Ribbon(Rail(t, outer - 0.05f, lift), Rail(t, outer + 0.05f, lift), _ => 0);
                if (side < 0)
                {
                    b.Ribbon(Rail(t, -h + 0.1f, lift), Rail(t, -stripIn, lift), _ => 1);
                    b.Ribbon(Rail(t, -lineOut, lift), Rail(t, -lineIn, lift), _ => 0);
                }
                else
                {
                    b.Ribbon(Rail(t, stripIn, lift), Rail(t, h - 0.1f, lift), _ => 1);
                    b.Ribbon(Rail(t, lineIn, lift), Rail(t, lineOut, lift), _ => 0);
                }
            }
            return b.ToMesh("TrackPaint");
        }

        // ── kerbs ───────────────────────────────────────────────────────────────────────────
        /// <summary>Raised kerbs beside the road edge (sloped lip, flat top, outer face to the ground): submesh 0 red, 1 white.</summary>
        public static Mesh BuildKerbs(TrackDressing d, bool[] deck = null)
        {
            var t = d.Samples;
            int n = t.Count;
            var b = new Buf(2);
            float h = d.Width * 0.5f, w = TrackDressing.KerbWidth, lift = TrackMeshBuilder.RoadLift;
            for (int side = 0; side < 2; side++)
            {
                var kerb = d.Kerb[side];
                int Sub(int i)
                {
                    int j = (i + 1) % n;
                    if (!kerb[i] || !kerb[j]) return -1;
                    if (deck != null && (deck[i] || deck[j])) return -1;
                    return Mathf.FloorToInt(i * t.spacing / KerbStripe) % 2 == 0 ? 0 : 1;
                }
                float s = side == 0 ? -1f : 1f;
                // Cross-section from the road edge outward: lip, top, outer bevel, outer face down below the ground.
                var edge = Rail(t, s * h, lift - 0.01f);
                var lipTop = Rail(t, s * (h + 0.3f), lift + KerbHeight);
                var outerTop = Rail(t, s * (h + w - 0.12f), lift + KerbHeight);
                var outer = Rail(t, s * (h + w), lift + KerbHeight * 0.4f);
                var foot = Rail(t, s * (h + w), lift - 0.25f);
                if (side == 1)
                {
                    b.Ribbon(edge, lipTop, Sub);
                    b.Ribbon(lipTop, outerTop, Sub);
                    b.Ribbon(outerTop, outer, Sub);
                    b.Ribbon(outer, foot, Sub);
                }
                else
                {
                    b.Ribbon(lipTop, edge, Sub);
                    b.Ribbon(outerTop, lipTop, Sub);
                    b.Ribbon(outer, outerTop, Sub);
                    b.Ribbon(foot, outer, Sub);
                }
            }
            return b.ToMesh("TrackKerbs");
        }

        // ── racing line ─────────────────────────────────────────────────────────────────────
        /// <summary>A soft dark band along the racing line in vertex colours (white = no change), for a multiply material.</summary>
        public static Mesh BuildRacingLine(TrackDressing d, float bandWidth = 3.2f)
        {
            var t = d.Samples;
            int n = t.Count;
            var b = new Buf(1);
            var line = d.RacingLine;
            float lift = TrackMeshBuilder.RoadLift + LineLift;
            // Darker where the line is loaded (corners and braking zones), lighter on straights, and patchy along the lap.
            // M6m: two tyre tracks (the car's wheels, ~1.7 m apart) with a lighter strip between, like real laid rubber.
            var track = new Color[n];
            var between = new Color[n];
            for (int i = 0; i < n; i++)
            {
                float load = Mathf.Clamp01(Mathf.Abs(t.curvature[i]) * 120f);
                float patch = Mathf.PerlinNoise(i * t.spacing * 0.021f, 3.7f) * 0.7f + Mathf.PerlinNoise(i * t.spacing * 0.09f, 8.1f) * 0.3f;
                float dark = (0.26f + 0.22f * load) * Mathf.Lerp(0.6f, 1.3f, patch);
                track[i] = new Color(1f - dark, 1f - dark * 0.97f, 1f - dark * 0.92f, 1f);
                float mid = dark * 0.45f;
                between[i] = new Color(1f - mid, 1f - mid * 0.97f, 1f - mid * 0.92f, 1f);
            }
            var edge = new Color[n];
            for (int i = 0; i < n; i++) edge[i] = Color.white;
            float hw = bandWidth * 0.5f, tw = 0.85f;
            var rails = new[] { Rail(t, line, -hw, lift), Rail(t, line, -tw, lift), Rail(t, line, 0f, lift), Rail(t, line, tw, lift), Rail(t, line, hw, lift) };
            var colours = new[] { edge, track, between, track, edge };
            for (int k = 0; k < 4; k++) BlendRibbon(b, rails[k], rails[k + 1], colours[k], colours[k + 1]);
            return b.ToMesh("TrackRacingLine");
        }

        static void BlendRibbon(Buf b, Vector3[] a, Vector3[] c, Color[] ca, Color[] cc)
        {
            int n = a.Length;
            for (int i = 0; i <= n; i++)
            {
                int k = i % n;
                b.Add(a[k], Vector2.zero, ca[k]);
                b.Add(c[k], Vector2.zero, cc[k]);
            }
            int baseI = b.v.Count - (n + 1) * 2;
            for (int i = 0; i < n; i++)
            {
                int p = baseI + i * 2, q = p + 2;
                b.Quad(0, p, q, p + 1, q + 1);
            }
        }

        // ── painted arrows ──────────────────────────────────────────────────────────────────
        /// <summary>Big bent arrows on the road before hard braking zones, pointing the way the corner turns (white paint).</summary>
        public static Mesh BuildArrows(TrackDressing d)
        {
            var t = d.Samples;
            var b = new Buf(1);
            float lift = TrackMeshBuilder.RoadLift + MarkLift;
            float dir = d.Reversed ? -1f : 1f;
            foreach (var a in d.Arrows)
            {
                // Paint is stretched along the road (≈ 3:1) so it reads at a grazing angle.
                t.Evaluate(a.distance, out var p0, out var tan, out var right);
                Vector3 fwd = tan * dir, r = right * dir;
                // Arrow in the lane the corner turns away from (the outside, where the car is on entry).
                Vector3 origin = p0 + r * (-a.turn * d.Width * 0.22f) + Vector3.up * lift;
                Vector3 P(float x, float z) => origin + r * x + fwd * z;
                float tw = 0.55f, shaft = 7f, bend = a.turn * 1.6f, headLen = 4f, headW = 1.9f;
                // Shaft: straight, then bending toward the turn.
                b.Quad(0, P(-tw, 0f), P(-tw, shaft), P(tw, 0f), P(tw, shaft), Color.white);
                b.Quad(0, P(-tw, shaft), P(-tw + bend, shaft + 3f), P(tw, shaft), P(tw + bend, shaft + 3f), Color.white);
                // Head.
                float hx = bend * 1.6f, hz = shaft + 3f;
                b.Tri(0, P(-headW + bend, hz), P(hx, hz + headLen), P(headW + bend, hz), Color.white);
            }
            return b.ToMesh("TrackArrows");
        }

        // ── gravel run-off ──────────────────────────────────────────────────────────────────
        /// <summary>Gravel traps on the outside of fast corners, lying on the ground (also its collider).</summary>
        public static Mesh BuildRunoff(TrackDressing d, GroundSurface ground, bool[] deck) => RunoffBuf(d, ground, deck).ToMesh("TrackRunoff");

        /// <summary>The gravel's buffer (thread-safe: no Unity objects; M6l).</summary>
        public static Buf RunoffBuf(TrackDressing d, GroundSurface ground, bool[] deck)
        {
            var t = d.Samples;
            int n = t.Count;
            var b = new Buf(1);
            float h = d.Width * 0.5f;
            const int Across = 6;
            for (int side = 0; side < 2; side++)
            {
                var w = d.Runoff[side];
                float s = side == 0 ? -1f : 1f;
                var rails = new Vector3[Across + 1][];
                for (int k = 0; k <= Across; k++) rails[k] = new Vector3[n];
                for (int i = 0; i < n; i++)
                {
                    float wi = deck != null && deck[i] ? 0f : w[i];
                    for (int k = 0; k <= Across; k++)
                    {
                        float lat = h + TrackDressing.RunoffGap + wi * k / Across;
                        Vector3 p = t.positions[i] + t.rights[i] * (s * lat);
                        float y = ground != null ? ground.HeightAt(p.x, p.z) : p.y - GroundSurface.UnderRoad;
                        // The inner edge tucks under the kerb / road edge.
                        // 0.2 m over the ground: its 5 m grid bulges between samples on curved ground near the road.
                        if (k == 0) y = Mathf.Min(y + 0.2f, t.positions[i].y - 0.02f);
                        else y += 0.2f;
                        rails[k][i] = new Vector3(p.x, y, p.z);
                    }
                }
                int Sub(int i)
                {
                    int j = (i + 1) % n;
                    bool on = w[i] > 0f || w[j] > 0f;
                    if (deck != null && (deck[i] || deck[j])) on = false;
                    return on ? 0 : -1;
                }
                // Supply distance from the road in metres for the raked lines.
                // Keep the aggregate UVs planar even where the trap tapers.
                var widths = new Color[n];
                for (int i = 0; i < n; i++) widths[i] = new Color(w[i], 0, 0);
                for (int k = 0; k < Across; k++)
                {
                    int a = side == 1 ? k : k+1, z = side == 1 ? k+1 : k;
                    b.Ribbon(rails[a], rails[z], Sub, colours: widths, uA: a / (float)Across, uB: z / (float)Across);
                }
            }
            // Planar UVs (4 m per tile): the width varies, so ribbon UVs would stretch.
            for (int i = 0; i < b.v.Count; i++)
            {
                b.col[i] = new Color(b.col[i].r * b.uv[i].x, b.col[i].r * (1-b.uv[i].x), 0);
                b.uv[i] = new Vector2(b.v[i].x, b.v[i].z) * 0.25f;
            }
            return b;
        }

        // ── start / grid / sector markings ──────────────────────────────────────────────────
        /// <summary>Checkered start/finish line, grid boxes and sector lines: submesh 0 white, 1 black, 2 accent.</summary>
        public static Mesh BuildStartMarkings(StartGrid grid, TrackSamples t, float width, float startDistance, bool reversed, int slots = StartGrid.DefaultSlots)
        {
            var b = new Buf(3);
            float lift = TrackMeshBuilder.RoadLift + MarkLift, dir = reversed ? -1f : 1f;
            float h = width * 0.5f;

            void Frame(float distance, out Vector3 p, out Vector3 fwd, out Vector3 r)
            {
                t.Evaluate(distance, out p, out var tan, out var right);
                fwd = tan * dir;
                r = right * dir;
                p += Vector3.up * lift;
            }
            void Rect(int sub, Vector3 o, Vector3 fwd, Vector3 r, float x0, float x1, float z0, float z1)
                => b.Quad(sub, o + r * x0 + fwd * z0, o + r * x0 + fwd * z1, o + r * x1 + fwd * z0, o + r * x1 + fwd * z1, Color.white);

            // Start/finish: two rows of squares across the road.
            {
                Frame(startDistance, out var o, out var fwd, out var r);
                int cols = Mathf.Max(4, Mathf.RoundToInt(width / 0.8f));
                float cw = width / cols, rh = 0.8f;
                for (int row = 0; row < 2; row++)
                    for (int c = 0; c < cols; c++)
                        Rect((row + c) % 2, o, fwd, r, -h + c * cw, -h + (c + 1) * cw, -rh + row * rh, row * rh);
            }
            // A pair of broken, forward-swept chevrons just beyond the line.
            for (int k = 0; k < 2; k++)
            {
                Frame(startDistance + dir * (4f + k * 1.62f), out var o, out var f, out var r);
                Vector3 At(float x) => o + r * x + f * (0.83f - Mathf.Abs(x) * 0.52f);
                var step = f * (k == 0 ? 0.48f : 0.95f);
                float span = k == 0 ? 2.65f : 3.65f;
                for (int side = -1; side <= 1; side += 2)
                {
                    var l = At(side < 0 ? -span : 0.14f); var right = At(side < 0 ? -0.14f : span);
                    b.Quad(k == 0 ? 1 : 2, l, l + step, right, right + step, Color.white);
                }
            }
            // Grid boxes: a front bar and two short side bars around each slot.
            foreach (var slot in grid.Slots(startDistance, reversed, slots))
            {
                Vector3 fwd = slot.rotation * Vector3.forward, r = slot.rotation * Vector3.right;
                Vector3 o = slot.position + Vector3.up * lift;
                float front = 2.9f, bw = 1.4f, bar = 0.14f, sideLen = 1.6f;
                Rect(0, o, fwd, r, -bw, bw, front - bar, front);
                Rect(0, o, fwd, r, -bw, -bw + bar, front - sideLen, front - bar);
                Rect(0, o, fwd, r, bw - bar, bw, front - sideLen, front - bar);
                for (int side = -1; side <= 1; side += 2)
                {
                    float x = side * (bw - bar * 0.5f);
                    Rect(0, o, fwd, r, x - bar * 0.5f, x + bar * 0.5f, -2.2f, 0.98f);
                    Rect(2, o, fwd, r, x - bar, x + bar, -2.78f, -2.32f);
                }
            }
            // Sector lines at a third and two thirds of the lap (race distance, as LapTracker splits it).
            for (int k = 1; k < 3; k++)
            {
                Frame(startDistance + dir * t.length * k / 3f, out var o, out var fwd, out var r);
                Rect(2, o, fwd, r, -h + EdgeStrip, h - EdgeStrip, -0.3f, 0.3f);
            }
            return b.ToMesh("TrackStartMarkings");
        }

        // ── bridges ─────────────────────────────────────────────────────────────────────────
        public struct BridgeMeshes
        {
            /// <summary>Submesh 0 concrete, 1 accent trim, 2 dark rail and fascia.</summary>
            public Mesh visual;
            /// <summary>Parapet walls for collisions (inner faces and tops).</summary>
            public Mesh collider;
        }

        /// <summary>Bridge structures on deck samples: parapets on both sides, a deck slab under the road and pillars to the ground.</summary>
        public static BridgeMeshes BuildBridges(TrackSamples t, float width, GroundSurface ground, bool[] deck)
        {
            int n = t.Count;
            var b = new Buf(3);
            var c = new Buf(1);
            float h = width * 0.5f, lift = TrackMeshBuilder.RoadLift;
            int Sub0(int i) => deck[i] && deck[(i + 1) % n] ? 0 : -1;
            int Sub1(int i) => deck[i] && deck[(i + 1) % n] ? 1 : -1;
            int Sub2(int i) => deck[i] && deck[(i + 1) % n] ? 2 : -1;
            for (int side = 0; side < 2; side++)
            {
                float s = side == 0 ? -1f : 1f;
                var roadEdge = Rail(t, s * h, lift);
                var innerTop = Rail(t, s * h, lift + ParapetHeight);
                var outerTop = Rail(t, s * (h + ParapetWidth), lift + ParapetHeight);
                var outerBottom = Rail(t, s * (h + ParapetWidth), lift - DeckDepth);
                var toe = Rail(t, s * h, lift + 0.11f);
                var cap = Rail(t, s * h, lift + ParapetHeight - 0.15f);
                var belt = Rail(t, s * (h + ParapetWidth), lift - 0.12f);
                var sill = Rail(t, s * (h + ParapetWidth), lift - 0.3f);
                void Face(Vector3[] a, Vector3[] b0, System.Func<int, int> sub)
                {
                    if (side == 1) b.Ribbon(a, b0, sub);
                    else b.Ribbon(b0, a, sub);
                }
                Face(roadEdge, toe, Sub1);
                Face(toe, cap, Sub2);
                Face(cap, innerTop, Sub0);
                Face(innerTop, outerTop, Sub0);
                Face(outerTop, belt, Sub2);
                Face(belt, sill, Sub1);
                Face(sill, outerBottom, Sub0);
                if (side == 1)
                {
                    c.Ribbon(roadEdge, innerTop, Sub0Collider(deck));
                    c.Ribbon(innerTop, outerTop, Sub0Collider(deck));
                }
                else
                {
                    c.Ribbon(innerTop, roadEdge, Sub0Collider(deck));
                    c.Ribbon(outerTop, innerTop, Sub0Collider(deck));
                }
            }
            // Underside (faces down): from the right outer bottom to the left.
            b.Ribbon(Rail(t, h + ParapetWidth, lift - DeckDepth), Rail(t, -h - ParapetWidth, lift - DeckDepth), Sub0);

            // Pillars every ~28 m along each deck, never standing on a lower road.
            float lastPillar = -1e9f;
            for (int i = 0; i < n; i++)
            {
                if (!deck[i]) { lastPillar = -1e9f; continue; }
                float along = i * t.spacing;
                if (along - lastPillar < 28f) continue;
                Vector3 p = t.positions[i];
                float foot = ground != null ? ground.HeightAt(p.x, p.z) : p.y - 10f;
                if (p.y - foot < DeckHeight + 1f) continue;
                if (NearLowerRoad(t, p, h + 4f)) continue;
                lastPillar = along;
                float top = p.y + lift - DeckDepth, bottom = foot - 1f;
                Vector3 fwd = new Vector3(t.tangents[i].x, 0f, t.tangents[i].z).normalized, r = t.rights[i];
                var centre = new Vector3(p.x, 0f, p.z);
                Box(b, 0, centre, r * (h * 0.55f), fwd * 0.8f, bottom, top - 0.65f);
                Box(b, 2, centre, r * (h * 0.59f), fwd * 0.84f, top - 0.65f, top - 0.48f);
                Box(b, 0, centre, r * (h * 0.79f), fwd * 0.9f, top - 0.48f, top);
            }
            return new BridgeMeshes { visual = b.ToMesh("TrackBridges"), collider = c.ToMesh("TrackParapetCollider") };
        }

        static System.Func<int, int> Sub0Collider(bool[] deck) => i => deck[i] && deck[(i + 1) % deck.Length] ? 0 : -1;

        static bool NearLowerRoad(TrackSamples t, Vector3 p, float reach)
        {
            float rr = reach * reach;
            foreach (var q in t.positions)
            {
                if (q.y > p.y - 3f) continue;
                float dx = p.x - q.x, dz = p.z - q.z;
                if (dx * dx + dz * dz < rr) return true;
            }
            return false;
        }

        /// <summary>A vertical box: centre (XZ), half extents along two horizontal axes, from y0 to y1. Four sides and the underside of the overhang.</summary>
        static void Box(Buf b, int sub, Vector3 c, Vector3 ex, Vector3 ez, float y0, float y1)
        {
            Vector3 Y(Vector3 v, float y) => new Vector3(v.x, y, v.z);
            Vector3[] corners = { c - ex - ez, c + ex - ez, c + ex + ez, c - ex + ez };
            b.Quad(sub, Y(corners[0], y0), Y(corners[1], y0), Y(corners[3], y0), Y(corners[2], y0), Color.white);
            for (int k = 0; k < 4; k++)
            {
                Vector3 a = corners[k], d = corners[(k + 1) % 4];
                // Outward faces: going around −ez → +ex → +ez → −ex, the face of a→d points away from the centre.
                b.Quad(sub, Y(a, y0), Y(a, y1), Y(d, y0), Y(d, y1), Color.white);
            }
        }
    }
}
