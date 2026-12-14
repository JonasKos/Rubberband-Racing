using System.Collections.Generic;
using UnityEngine;

namespace RubberbandRacing.Track
{
    /// <summary>
    /// Where the trackside dressing goes (plan M6i), decided from the track data alone, so every client builds the
    /// same stadium. Pure.
    /// <list type="bullet">
    /// <item><b>Barriers</b> along both sides, a few metres past the road edge (past the gravel at fast corners, where
    /// they become foam blocks), pulled in on the inside of tight bends, left out on and next to bridges and wherever
    /// another part of the track comes close.</item>
    /// <item><b>Banners</b> of made-up brands on the barriers along straights.</item>
    /// <item><b>Corner signs</b>: chevron boards on the outside of corners, coloured and counted by severity.</item>
    /// <item><b>Grandstands</b> along the longest straights and at the slowest corners, behind the barrier, on ground
    /// that is clear of every other part of the track; light towers beside them.</item>
    /// </list>
    /// The start/finish and sector arches depend on the start the winner picks, so <see cref="Arch"/> places them later.
    /// </summary>
    public class StadiumPlan
    {
        public enum BarrierKind : byte { None, Concrete, Foam }

        /// <summary>Concrete wall: height and thickness (m); foam blocks are taller and deeper.</summary>
        public const float WallHeight = 1.0f, WallThickness = 0.5f, FoamHeight = 1.1f, FoamThickness = 0.9f;
        /// <summary>Least gap (m) from the road edge to a barrier, and the gap kept past the end of the gravel.</summary>
        public const float MinGap = 5f, PastGravel = 3f;
        /// <summary>A barrier never comes closer than this (m) to another part of the road's edge.</summary>
        public const float OtherRoadClearance = 3.5f;
        public const float BannerLength = 6f, BannerHeight = 0.525f;

        public struct Banner { public int side, first, panels, brand; }

        public struct Sign
        {
            /// <summary>Centre of the board's foot (on the ground).</summary>
            public Vector3 position;
            /// <summary>Horizontal direction the board faces (towards approaching cars).</summary>
            public Vector3 facing;
            public float width;
            /// <summary>0 fast (yellow), 1 medium (orange), 2 slow (red).</summary>
            public int severity;
            /// <summary>Which way the corner turns, seen by the driver: +1 right, -1 left.</summary>
            public int turn;
        }

        public struct Stand
        {
            /// <summary>Front-left corner on the floor level (front = the side towards the road).</summary>
            public Vector3 origin;
            /// <summary>Horizontal unit axes: along the front, and away from the road.</summary>
            public Vector3 along, outward;
            public float length;
            /// <summary>Lowest ground under the footprint (walls reach down to it).</summary>
            public float foot;
            public int brand;
            public Vector3 Point(float u, float v, float y) => origin + along * u + outward * v + Vector3.up * y;
        }

        public struct Tower { public Vector3 position, facing; }

        public const float StandDepth = 0.6f + StandRows * RowDepth, RowDepth = 0.85f, RowRise = 0.42f, Podium = 2.2f;
        public const int StandRows = 14;

        public TrackDressing Dressing { get; private set; }
        public TrackSamples Samples => Dressing.Samples;
        public BarrierKind[][] Barrier { get; } = new BarrierKind[2][];
        /// <summary>Lateral distance (m) from the centreline to the barrier's road-side face, per side and sample.</summary>
        public float[][] BarrierOffset { get; } = new float[2][];
        /// <summary>Ground height at the barrier, per side and sample.</summary>
        public float[][] BarrierGround { get; } = new float[2][];
        public List<Banner> Banners { get; } = new List<Banner>();
        /// <summary>A catch fence on top of the barrier (in front of the stands), per side and sample.</summary>
        public bool[][] Fence { get; } = new bool[2][];
        public List<Sign> Signs { get; } = new List<Sign>();
        public List<Stand> Stands { get; } = new List<Stand>();
        public List<Tower> Towers { get; } = new List<Tower>();
        public struct WheelSite
        {
            public Vector3 hub, axis;
        }
        public WheelSite? Wheel { get; private set; }

        GroundSurface _ground;
        SectionGrid _grid;
        uint _seed;

        public static StadiumPlan Plan(TrackDressing d, GroundSurface ground, bool[] deck)
        {
            var p = new StadiumPlan { Dressing = d, _ground = ground };
            var t = d.Samples;
            p._grid = new SectionGrid(t);
            p._seed = (uint)(d.AccentIndex * 7919 + t.Count * 31 + 17);
            p.PlanBarriers(deck ?? new bool[t.Count]);
            p.PlanBanners();
            p.PlanSigns();
            p.PlanStands();
            p.PlanWheel();
            return p;
        }

        int N => Samples.Count;
        float Half => Dressing.Width * 0.5f;
        int Wrap(int i) => ((i % N) + N) % N;
        int Steps(float metres) => Mathf.Max(1, Mathf.RoundToInt(metres / Samples.spacing));
        static float Side(int side) => side == 0 ? -1f : 1f;
        float GroundAt(Vector3 p) => _ground != null ? _ground.HeightAt(p.x, p.z) : Samples.positions[0].y - GroundSurface.UnderRoad;

        float Rand()
        {
            unchecked
            {
                _seed = _seed * 1664525u + 1013904223u;
                return (_seed >> 8) / 16777216f;
            }
        }

        /// <summary>Point on the ground plane (y from the samples) at a lateral offset from sample i.</summary>
        public Vector3 Lateral(int i, int side, float offset)
            => Samples.positions[i] + Samples.rights[i] * (Side(side) * offset);

        // ── barriers ────────────────────────────────────────────────────────────────────────
        void PlanBarriers(bool[] deck)
        {
            var t = Samples;
            int n = N;
            int nearSteps = Steps(60f), deckPad = Steps(14f);
            // Samples on or next to a bridge deck (their own parapets / ramps; and the road passing under them).
            var nearDeck = new bool[n];
            for (int i = 0; i < n; i++)
                if (deck[i]) for (int k = -deckPad; k <= deckPad; k++) nearDeck[Wrap(i + k)] = true;
            var deckGrid = new SectionGrid(t, deck);

            for (int side = 0; side < 2; side++)
            {
                var runoff = Dressing.Runoff[side];
                var want = new float[n];
                for (int i = 0; i < n; i++) want[i] = Half + Mathf.Max(MinGap, runoff[i] > 0f ? runoff[i] + PastGravel : 0f);
                want = Average(MaxFilter(want, Steps(20f)), Steps(20f));

                var kind = new BarrierKind[n];
                var foam = MaxFilter(runoff, Steps(12f));
                int curveSpan = Steps(10f);
                for (int i = 0; i < n; i++)
                {
                    // On the inside of a bend the barrier rail shrinks; keep it well outside the bend's centre.
                    float k = 0f;
                    for (int m = -curveSpan; m <= curveSpan; m++)
                    {
                        float c = t.curvature[Wrap(i + m)];
                        if ((c > 0f ? 1 : 0) == side) k = Mathf.Max(k, Mathf.Abs(c));
                    }
                    bool ok = true;
                    if (k > 1e-5f)
                    {
                        float lim = 0.7f / k;
                        if (want[i] > lim) want[i] = Mathf.Max(Half + 2.5f, lim);
                        if (want[i] > lim) ok = false;
                    }
                    kind[i] = ok ? (foam[i] > 0f ? BarrierKind.Foam : BarrierKind.Concrete) : BarrierKind.None;
                }
                want = Average(want, Steps(6f));
                // Smoothing must never pull it into the gravel.
                for (int i = 0; i < n; i++) if (runoff[i] > 0f) want[i] = Mathf.Max(want[i], Half + runoff[i] + 1f);

                var ground = new float[n];
                for (int i = 0; i < n; i++)
                {
                    Vector3 q = Lateral(i, side, want[i]);
                    ground[i] = GroundAt(q);
                    if (kind[i] == BarrierKind.None) continue;
                    if (nearDeck[i]) { kind[i] = BarrierKind.None; continue; }
                    float thick = kind[i] == BarrierKind.Foam ? FoamThickness : WallThickness;
                    Vector3 back = Lateral(i, side, want[i] + thick);
                    // Another part of the road (its edge plus a margin), or a bridge deck overhead, too close.
                    float reach = Half + OtherRoadClearance;
                    if (_grid.Nearest(q, i, nearSteps, reach) < reach || _grid.Nearest(back, i, nearSteps, reach) < reach
                        || deckGrid.Nearest(q, i, nearSteps, Half + 6f) < Half + 6f)
                        kind[i] = BarrierKind.None;
                }
                DropShortRuns(kind, Steps(20f));
                Barrier[side] = kind;
                BarrierOffset[side] = want;
                BarrierGround[side] = ground;
            }
        }

        void DropShortRuns(BarrierKind[] kind, int minLen)
        {
            int n = kind.Length;
            int start = System.Array.IndexOf(kind, BarrierKind.None);
            if (start < 0) return;
            for (int k = 1; k <= n;)
            {
                int i = Wrap(start + k);
                if (kind[i] == BarrierKind.None) { k++; continue; }
                int len = 0;
                while (k + len <= n && kind[Wrap(start + k + len)] != BarrierKind.None) len++;
                if (len < minLen) for (int m = 0; m < len; m++) kind[Wrap(start + k + m)] = BarrierKind.None;
                k += Mathf.Max(1, len);
            }
        }

        float[] MaxFilter(float[] a, int rad)
        {
            int n = a.Length;
            var o = new float[n];
            for (int i = 0; i < n; i++)
            {
                float m = float.MinValue;
                for (int k = -rad; k <= rad; k++) m = Mathf.Max(m, a[Wrap(i + k)]);
                o[i] = m;
            }
            return o;
        }

        float[] Average(float[] a, int rad)
        {
            int n = a.Length;
            var o = new float[n];
            for (int i = 0; i < n; i++)
            {
                float s = 0f;
                for (int k = -rad; k <= rad; k++) s += a[Wrap(i + k)];
                o[i] = s / (2 * rad + 1);
            }
            return o;
        }

        /// <summary>A segment i→i+1 has a barrier when both ends have the same kind.</summary>
        public BarrierKind SegmentKind(int side, int i)
        {
            var k = Barrier[side];
            var a = k[i];
            return a == k[Wrap(i + 1)] ? a : BarrierKind.None;
        }

        // ── banners ─────────────────────────────────────────────────────────────────────────
        bool Straight(int i, float limit) => Mathf.Abs(Samples.curvature[Wrap(i)]) < limit;

        void PlanBanners()
        {
            int per = Steps(BannerLength);
            for (int side = 0; side < 2; side++)
            {
                int i = 0;
                while (i < N)
                {
                    // A run of panels on a concrete wall along a straight.
                    int panels = 0;
                    while (panels < 12)
                    {
                        int a = i + panels * per;
                        bool ok = a + per < N;
                        for (int m = 0; ok && m <= per; m++)
                            ok = Barrier[side][Wrap(a + m)] == BarrierKind.Concrete && Straight(a + m, 1f / 300f);
                        if (!ok) break;
                        panels++;
                    }
                    if (panels >= 3 && Rand() < 0.55f)
                    {
                        int use = Mathf.Min(panels, 4 + Mathf.FloorToInt(Rand() * 7f));
                        Banners.Add(new Banner { side = side, first = i, panels = use, brand = Mathf.FloorToInt(Rand() * StadiumAtlas.BrandCount) });
                        i += use * per + Steps(40f);
                    }
                    else i += Mathf.Max(1, panels) * per;
                }
            }
        }

        // ── corner signs ────────────────────────────────────────────────────────────────────
        void PlanSigns()
        {
            var d = Dressing;
            var t = Samples;
            int dir = d.Reversed ? -1 : 1;
            foreach (var c in d.Corners)
            {
                float drop = c.entrySpeed - c.apexSpeed;
                if (drop < 8f && c.apexRadius > 90f) continue;
                int severity = c.apexSpeed < 20f ? 2 : c.apexSpeed < 32f ? 1 : 0;
                int boards = severity + 1;
                float width = severity == 2 ? 4.4f : severity == 1 ? 3.8f : 3.2f;
                int outside = c.sign > 0 ? 0 : 1;
                int turn = c.sign * dir;
                // From just before the turn-in to the apex, along the outside.
                int from = -Steps(12f), to = Mathf.Abs(RaceSteps(c.first, c.apex));
                for (int b = 0; b < boards; b++)
                {
                    float f = boards == 1 ? 0.35f : (float)b / (boards - 1);
                    int i = Wrap(c.first + Mathf.RoundToInt(Mathf.Lerp(from, to, f)) * dir);
                    float off = Barrier[outside][i] != BarrierKind.None ? BarrierOffset[outside][i] + FoamThickness + 1.4f : Half + MinGap + 1f;
                    Vector3 p = Lateral(i, outside, off);
                    if (_grid.Nearest(p, i, Steps(60f), Half + 5f) < Half + 5f) continue;
                    // Face the car coming in: a point on the road well before the board.
                    t.Evaluate(i * t.spacing - 70f * dir, out var from3, out _, out _);
                    Vector3 face = from3 - p;
                    face.y = 0f;
                    if (face.sqrMagnitude < 1f) continue;
                    p.y = GroundAt(p);
                    Signs.Add(new Sign { position = p, facing = face.normalized, width = width, severity = severity, turn = turn });
                }
            }
        }

        int RaceSteps(int a, int b)
        {
            int s = Wrap((b - a) * (Dressing.Reversed ? -1 : 1));
            return s > N / 2 ? s - N : s;
        }

        // ── grandstands ─────────────────────────────────────────────────────────────────────
        const int MaxStands = 5;

        void PlanStands()
        {
            var t = Samples;
            // Straights, longest first.
            var runs = new List<(int mid, int len)>();
            {
                float lim = 1f / 700f;
                int start = -1;
                for (int i = 0; i < N; i++) if (!Straight(i, lim)) { start = i; break; }
                if (start >= 0)
                    for (int k = 1; k <= N;)
                    {
                        int i = Wrap(start + k);
                        if (!Straight(i, lim)) { k++; continue; }
                        int len = 0;
                        while (k + len <= N && Straight(start + k + len, lim)) len++;
                        if (len * t.spacing >= 140f) runs.Add((Wrap(start + k + len / 2), len));
                        k += Mathf.Max(1, len);
                    }
            }
            runs.Sort((a, b) => b.len.CompareTo(a.len));
            int straights = 0;
            foreach (var r in runs)
            {
                if (Stands.Count >= MaxStands || straights >= 3) break;
                float length = Mathf.Clamp(r.len * t.spacing - 60f, 60f, 180f);
                // Prefer the side with more room.
                Stand best = default;
                float bestRoom = -1f;
                for (int side = 0; side < 2; side++)
                    if (TryStand(r.mid, side, length, out var s, out float room) && room > bestRoom) { best = s; bestRoom = room; }
                if (bestRoom >= 0f) { Stands.Add(best); straights++; }
            }
            // The slowest corners, on the outside, facing the apex.
            var corners = new List<TrackDressing.Corner>(Dressing.Corners);
            corners.Sort((a, b) => a.apexSpeed.CompareTo(b.apexSpeed));
            int cs = 0;
            foreach (var c in corners)
            {
                if (Stands.Count >= MaxStands || cs >= 2) break;
                if (c.apexRadius > 120f) continue;
                int outside = c.sign > 0 ? 0 : 1;
                if (TryStand(c.apex, outside, 90f, out var s, out _)) { Stands.Add(s); cs++; }
            }
            PlanFences();
            foreach (var s in Stands)
            {
                // Light towers behind both ends, facing the track.
                Vector3 face = -s.outward;
                foreach (float u in new[] { -6f, s.length + 6f })
                {
                    Vector3 p = s.Point(u, StandDepth + 5f, 0f);
                    p.y = GroundAt(p);
                    Towers.Add(new Tower { position = p, facing = face });
                }
            }
        }

        /// <summary>Catch fences along the barrier wherever it runs in front of a stand (plus a little either side).</summary>
        void PlanFences()
        {
            for (int side = 0; side < 2; side++)
            {
                Fence[side] = new bool[N];
                for (int i = 0; i < N; i++)
                {
                    if (Barrier[side][i] == BarrierKind.None) continue;
                    Vector3 q = Lateral(i, side, BarrierOffset[side][i]);
                    foreach (var st in Stands)
                    {
                        Vector3 d = q - st.origin;
                        float u = Vector3.Dot(d, st.along), v = Vector3.Dot(d, st.outward);
                        if (u > -12f && u < st.length + 12f && v > -25f && v < 0.5f) { Fence[side][i] = true; break; }
                    }
                }
            }
        }

        bool TryStand(int i, int side, float length, out Stand stand, out float room)
        {
            stand = default;
            room = -1f;
            var t = Samples;
            Vector3 along = new Vector3(t.tangents[i].x, 0f, t.tangents[i].z).normalized;
            Vector3 outward = new Vector3(t.rights[i].x, 0f, t.rights[i].z).normalized * Side(side);
            // Keep the front's corner order consistent: "along" runs so that outward = right of along.
            if (Vector3.Dot(Vector3.Cross(Vector3.up, along), outward) < 0f) along = -along;
            float barrier = Barrier[side][i] != BarrierKind.None ? BarrierOffset[side][i] + FoamThickness : Half + MinGap;
            float front = barrier + 5f;
            Vector3 centre = Lateral(i, side, 0f);
            centre.y = 0f;
            Vector3 origin = centre + outward * front - along * (length * 0.5f);

            // Push the front out until no part of the road is closer than `front` (the road may bend towards it).
            float minD = float.MaxValue;
            for (float u = 0f; u <= length + 0.1f; u += 6f)
                minD = Mathf.Min(minD, _grid.Nearest(origin + along * u, -1, 0, front + 30f));
            if (minD < front) origin += outward * (front - minD);

            // The whole footprint (plus room for the towers behind) clear of the road, on fairly level ground.
            float lo = float.MaxValue, hi = float.MinValue, clearance = float.MaxValue;
            for (float u = -8f; u <= length + 8.1f; u += 6f)
                for (float v = 0f; v <= StandDepth + 6f; v += 3f)
                {
                    Vector3 q = origin + along * u + outward * v;
                    float dd = _grid.Nearest(q, -1, 0, front + 40f);
                    if (dd < front - 1.5f) return false;
                    clearance = Mathf.Min(clearance, dd - v);
                    if (v > StandDepth) continue;
                    float g = GroundAt(q);
                    lo = Mathf.Min(lo, g);
                    hi = Mathf.Max(hi, g);
                }
            if (hi - lo > 8f) return false;
            // Not on top of another stand.
            foreach (var s in Stands)
                if (Overlaps(s, origin, along, outward, length)) return false;

            Vector3 frontMid = origin + along * (length * 0.5f);
            float floor = GroundAt(frontMid);
            origin.y = floor;
            stand = new Stand
            {
                origin = origin, along = along, outward = outward, length = length, foot = lo - 1f,
                brand = Mathf.FloorToInt(Rand() * StadiumAtlas.BrandCount),
            };
            room = clearance;
            return true;
        }

        static bool Overlaps(Stand s, Vector3 origin, Vector3 along, Vector3 outward, float length)
        {
            for (float u = 0f; u <= length + 0.1f; u += 8f)
                for (float v = 0f; v <= StandDepth + 0.1f; v += 4f)
                    if (InStand(s, origin + along * u + outward * v, 15f)) return true;
            return false;
        }

        static bool InStand(Stand s, Vector3 p, float margin)
        {
            Vector3 d = p - s.origin;
            float u = Vector3.Dot(d, s.along), v = Vector3.Dot(d, s.outward);
            return u > -margin && u < s.length + margin && v > -margin && v < StandDepth + margin;
        }

        // Try the ends of each grandstand in priority order. Aim the wheel diagonally
        // down the straight so drivers can see its face before they reach the stands.
        void PlanWheel()
        {
            if (_ground == null) return;
            foreach (var s in Stands)
            for (int row = 0; row < 4; row++)
            for (int side = -1; side <= 1; side += 2)
            {
                float past = row < 2 ? 84 : 26;
                Vector3 p = s.Point(side > 0 ? s.length + past : -past, 86 + 40 * (row % 2), 0);
                if (_grid.Nearest(p, -1, 0, 85) < 85) continue;
                bool occupied = false;
                foreach (var other in Stands)
                    if (InStand(other, p, 59)) { occupied = true; break; }
                if (occupied || (_ground.Lakes != null && _ground.Lakes.ShoreGap(p.x, p.z) < 40)) continue;
                float low = GroundAt(p), high = low;
                for (int i = 0; i < 12; i++)
                {
                    float a = Mathf.PI * i / 6;
                    float y = GroundAt(p + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 44);
                    low = Mathf.Min(low, y);
                    high = Mathf.Max(high, y);
                }
                if (high - low > 15) continue;
                p.y = high + FestivalWheel.HubHeight;
                Wheel = new WheelSite { hub = p, axis = (s.outward + s.along * side * 1.8f).normalized };
                return;
            }
        }

        /// <summary>Areas the dressing occupies, which the foliage keeps clear of.</summary>
        public bool Blocked(float x, float z)
        {
            var p = new Vector3(x, 0f, z);
            if (Wheel is WheelSite wheel)
            {
                var d = p - wheel.hub;
                d.y = 0;
                if (d.sqrMagnitude < 54 * 54 && Mathf.Abs(Vector3.Dot(d, wheel.axis)) < 21) return true;
            }
            foreach (var s in Stands)
            {
                var o = s.origin;
                o.y = 0f;
                var q = s;
                q.origin = o;
                if (InStand(q, p, 20f)) return true;
            }
            foreach (var tw in Towers)
            {
                float dx = tw.position.x - x, dz = tw.position.z - z;
                if (dx * dx + dz * dz < 100f) return true;
            }
            return false;
        }

        // ── arches (after the start is picked) ──────────────────────────────────────────────
        public struct ArchPose
        {
            /// <summary>Centre of the arch on the road (centreline, road height).</summary>
            public Vector3 centre;
            /// <summary>Race direction (horizontal) and the right of it.</summary>
            public Vector3 forward, right;
            /// <summary>Lateral offsets (m, along <see cref="right"/>) of the left and right legs' centres.</summary>
            public float left, rightLeg;
            /// <summary>Ground height under each leg.</summary>
            public float groundLeft, groundRight;
        }

        /// <summary>Where an arch spanning the road at a race distance stands: its legs just behind the barriers.</summary>
        public ArchPose Arch(float distance, bool reversed)
        {
            var t = Samples;
            t.Evaluate(distance, out var p, out var tan, out var right);
            int i = Wrap(Mathf.RoundToInt(t.Wrap(distance) / t.spacing));
            float dir = reversed ? -1f : 1f;
            Vector3 fwd = new Vector3(tan.x, 0f, tan.z).normalized * dir;
            Vector3 r = Vector3.Cross(Vector3.up, fwd).normalized;
            // Native left/right → race left/right.
            int raceRight = reversed ? 0 : 1, raceLeft = 1 - raceRight;
            float Leg(int side) => (Barrier[side][i] != BarrierKind.None ? BarrierOffset[side][i] + FoamThickness : Half + MinGap) + 1.2f;
            float l = Leg(raceLeft), rr = Leg(raceRight);
            Vector3 lp = p - r * l, rp = p + r * rr;
            return new ArchPose
            {
                centre = p, forward = fwd, right = r, left = l, rightLeg = rr,
                groundLeft = GroundAt(lp), groundRight = GroundAt(rp),
            };
        }

        // ── a spatial index of the centreline samples ───────────────────────────────────────
        /// <summary>Centreline samples bucketed in 40 m cells, for "how close is another part of the road".</summary>
        public class SectionGrid
        {
            const float Cell = 40f;
            readonly Dictionary<long, List<int>> _cells = new Dictionary<long, List<int>>();
            readonly Vector2[] _p;
            readonly int _n;

            public SectionGrid(TrackSamples t, bool[] only = null)
            {
                _n = t.Count;
                _p = new Vector2[_n];
                for (int i = 0; i < _n; i++)
                {
                    _p[i] = new Vector2(t.positions[i].x, t.positions[i].z);
                    if (only != null && !only[i]) continue;
                    long key = Key(Mathf.FloorToInt(_p[i].x / Cell), Mathf.FloorToInt(_p[i].y / Cell));
                    if (!_cells.TryGetValue(key, out var list)) _cells[key] = list = new List<int>();
                    list.Add(i);
                }
            }

            static long Key(int cx, int cz) => ((long)cx << 32) ^ (uint)cz;

            /// <summary>
            /// Horizontal distance from q to the nearest sample within <paramref name="reach"/>, skipping samples within
            /// <paramref name="nearSteps"/> of <paramref name="self"/> along the loop (self &lt; 0: none skipped).
            /// float.MaxValue when none is that close.
            /// </summary>
            public float Nearest(Vector3 q, int self, int nearSteps, float reach)
            {
                float best = float.MaxValue, rr = reach * reach;
                int x0 = Mathf.FloorToInt((q.x - reach) / Cell), x1 = Mathf.FloorToInt((q.x + reach) / Cell);
                int z0 = Mathf.FloorToInt((q.z - reach) / Cell), z1 = Mathf.FloorToInt((q.z + reach) / Cell);
                for (int cx = x0; cx <= x1; cx++)
                    for (int cz = z0; cz <= z1; cz++)
                    {
                        if (!_cells.TryGetValue(Key(cx, cz), out var list)) continue;
                        foreach (int j in list)
                        {
                            if (self >= 0)
                            {
                                int gap = Mathf.Abs(j - self);
                                if (Mathf.Min(gap, _n - gap) <= nearSteps) continue;
                            }
                            float d2 = (_p[j].x - q.x) * (_p[j].x - q.x) + (_p[j].y - q.z) * (_p[j].y - q.z);
                            if (d2 < rr && d2 < best) best = d2;
                        }
                    }
                return best < float.MaxValue ? Mathf.Sqrt(best) : float.MaxValue;
            }
        }
    }
}
