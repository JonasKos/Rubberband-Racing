using System;
using UnityEngine;

namespace RubberbandRacing.Band
{
    /// <summary>Everything that defines one throw. Deterministic given the same values and seed.</summary>
    [Serializable]
    public struct BandLaunchParams
    {
        public Vector3 origin;
        public Vector3 velocity;
        [Tooltip("Spin about the world up axis (rad/s), from the flick.")]
        public float spin;
        [Tooltip("How stretched the band is at release (0..1), from the pull.")]
        public float stretch;
        public int seed;
    }

    /// <summary>
    /// Position-based (Verlet) closed rubber band: a ring of point masses with stretch, bend,
    /// floor contact with Coulomb-like friction, bounce and self-collision.
    /// Pure C# (no MonoBehaviour) so it can be stepped in EditMode tests and on any client.
    /// </summary>
    public class BandSimulation
    {
        public readonly BandSimSettings Settings;
        public readonly int NodeCount;

        readonly Vector3[] _pos;
        readonly Vector3[] _prev;
        readonly bool[] _contact;
        readonly float[] _impactVy;
        readonly float _restLen;
        readonly float _minChord2;
        readonly float _minChord4;
        readonly float _restChord2;
        float _accumulator;
        float _overTension;

        // Seeded in-flight air chaos (set by Launch, cleared by ResetRuntimeState/PlaceRelaxedLoop).
        struct AirMode { public int k; public float amp, phase, omega; public Vector3 dir, dirSpin; }
        struct AirGust { public float centre, width, start, duration; public Vector3 accel; }
        AirMode[] _airModes = Array.Empty<AirMode>();
        AirGust[] _airGusts = Array.Empty<AirGust>();

        public BandSimulation(BandSimSettings settings)
        {
            Settings = settings ?? new BandSimSettings();
            NodeCount = Mathf.Max(8, Settings.nodeCount);
            _pos = new Vector3[NodeCount];
            _prev = new Vector3[NodeCount];
            _contact = new bool[NodeCount];
            _impactVy = new float[NodeCount];
            _restLen = Settings.restCircumference / NodeCount;

            float phi = Settings.maxBendAngle * Mathf.Deg2Rad;
            // Chord spanning k segments of a constant-curvature arc with turning angle phi per node.
            _minChord2 = ChordForTurn(_restLen, phi, 2);
            _minChord4 = ChordForTurn(_restLen, phi, 4);
            _restChord2 = ChordForTurn(_restLen, 2f * Mathf.PI / NodeCount, 2);
            PinchedNode = -1;
        }

        static float ChordForTurn(float segLen, float turn, int k)
        {
            float s = Mathf.Sin(turn * 0.5f);
            if (s < 1e-5f) return segLen * k;
            return segLen * Mathf.Abs(Mathf.Sin(k * turn * 0.5f)) / s;
        }

        // ── State ──────────────────────────────────────────────────────────────────────────
        public Vector3[] Positions => _pos;
        public float RestSegmentLength => _restLen;
        public float SimTime { get; private set; }
        /// <summary>Fastest node speed during the last step (m/s).</summary>
        public float MaxSpeed { get; private set; }
        /// <summary>Continuous time (s) with every node slower than <see cref="BandSimSettings.restSpeed"/>.</summary>
        public float RestTime { get; private set; }
        public bool Sleeping { get; private set; }
        /// <summary>When true, sliding on the floor is heavily damped (set once the band has landed) so tugs stay local.</summary>
        public bool GripMode { get; set; }

        public int PinchedNode { get; private set; }
        public bool IsPinched => PinchedNode >= 0;
        public Vector3 PinchTarget { get; private set; }
        /// <summary>Raised from Step when the pinch slipped out under too much tension.</summary>
        public event Action Slipped;

        public Vector3 Centroid
        {
            get
            {
                Vector3 c = Vector3.zero;
                for (int i = 0; i < NodeCount; i++) c += _pos[i];
                return c / NodeCount;
            }
        }

        public float SegmentStrain(int i)
        {
            int j = (i + 1) % NodeCount;
            return Vector3.Distance(_pos[i], _pos[j]) / _restLen - 1f;
        }

        /// <summary>Strain in the floor plane only, so lifting the pinched point doesn't count as pulling.</summary>
        public float HorizontalSegmentStrain(int i)
        {
            Vector3 d = _pos[(i + 1) % NodeCount] - _pos[i];
            d.y = 0f;
            return d.magnitude / _restLen - 1f;
        }

        public float CurrentLength
        {
            get
            {
                float l = 0f;
                for (int i = 0; i < NodeCount; i++) l += Vector3.Distance(_pos[i], _pos[(i + 1) % NodeCount]);
                return l;
            }
        }

        /// <summary>Average horizontal strain around the pinch, normalised so 1 = slip point.</summary>
        public float PinchTension
        {
            get
            {
                if (!IsPinched) return 0f;
                int span = Settings.tensionSpan;
                float sum = 0f;
                for (int k = -span; k < span; k++)
                    sum += Mathf.Max(0f, HorizontalSegmentStrain(Wrap(PinchedNode + k)));
                return sum / (2 * span) / Settings.slipStrain;
            }
        }

        public int Wrap(int i) => ((i % NodeCount) + NodeCount) % NodeCount;

        // ── Setup ──────────────────────────────────────────────────────────────────────────
        /// <summary>Places the band as a relaxed flat loop at rest (useful for tests and loading shapes).</summary>
        public void PlaceRelaxedLoop(Vector3 center)
        {
            float r = Settings.restCircumference / (2f * Mathf.PI);
            for (int i = 0; i < NodeCount; i++)
            {
                float a = i * 2f * Mathf.PI / NodeCount;
                _pos[i] = center + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
                _pos[i].y = Mathf.Max(_pos[i].y, Settings.tubeRadius);
                _prev[i] = _pos[i];
            }
            ResetRuntimeState();
        }

        /// <summary>Sets node positions directly (e.g. network snapshot or a loaded shape). Velocities are zeroed.</summary>
        public void SetPositions(Vector3[] positions)
        {
            if (positions.Length != NodeCount) throw new ArgumentException("Node count mismatch");
            Array.Copy(positions, _pos, NodeCount);
            Array.Copy(positions, _prev, NodeCount);
            ResetRuntimeState();
        }

        void ResetRuntimeState()
        {
            _airModes = Array.Empty<AirMode>();
            _airGusts = Array.Empty<AirGust>();
            SimTime = 0f;
            RestTime = 0f;
            MaxSpeed = 0f;
            Sleeping = false;
            _accumulator = 0f;
            PinchedNode = -1;
            GripMode = false;
        }

        /// <summary>Builds the in-flight starting shape and velocities for a throw.</summary>
        public void Launch(BandLaunchParams p)
        {
            var rng = new System.Random(MixSeed(p.seed));
            float Rand(float a, float b) => a + (float)rng.NextDouble() * (b - a);

            // 1. Stretched, wobbly ellipse in local XY (X = long axis, along the shot).
            float stretch = Mathf.Clamp01(p.stretch);
            float perimeter = Settings.restCircumference * (1f + 0.35f * stretch);
            float aspect = 1f + Settings.launchElongation * stretch + Rand(0f, Settings.launchAspectJitter);
            float h = Mathf.PI * (3f * (aspect + 1f) - Mathf.Sqrt((3f * aspect + 1f) * (aspect + 3f)));
            float b = perimeter / h;
            float a = aspect * b;

            const int dense = 512;
            var densePts = new Vector3[dense];
            float w = Settings.launchWobble;
            float[] amp = { Rand(0f, w), Rand(0f, w * 0.75f), Rand(0f, w * 0.55f) };
            float[] phase = { Rand(0f, 6.283f), Rand(0f, 6.283f), Rand(0f, 6.283f) };
            for (int i = 0; i < dense; i++)
            {
                float t = i * 2f * Mathf.PI / dense;
                float wobble = 1f;
                for (int k = 0; k < 3; k++) wobble += amp[k] * Mathf.Sin((k + 2) * t + phase[k]);
                densePts[i] = new Vector3(Mathf.Cos(t) * a, Mathf.Sin(t) * b, 0f) * wobble;
            }
            var local = ResampleClosed(densePts, NodeCount);

            // 2. Twist about the long axis — a half twist lands as a figure-8.
            float twist;
            double roll = rng.NextDouble();
            if (roll < 0.2) twist = Mathf.PI + Rand(-0.35f, 0.35f);
            else if (roll < 0.24) twist = 2f * Mathf.PI + Rand(-0.4f, 0.4f);
            else twist = Rand(-0.6f, 0.6f);
            float minX = float.MaxValue, maxX = float.MinValue;
            foreach (var v in local) { minX = Mathf.Min(minX, v.x); maxX = Mathf.Max(maxX, v.x); }
            for (int i = 0; i < NodeCount; i++)
            {
                float u = Mathf.InverseLerp(minX, maxX, local[i].x);
                float ang = twist * Mathf.SmoothStep(0f, 1f, u);
                float y = local[i].y, z = local[i].z;
                local[i] = new Vector3(local[i].x, y * Mathf.Cos(ang) - z * Mathf.Sin(ang), y * Mathf.Sin(ang) + z * Mathf.Cos(ang));
            }

            // 3. Orient: band plane roughly horizontal, long axis along the shot, random tilt.
            Vector3 flatDir = new Vector3(p.velocity.x, 0f, p.velocity.z);
            if (flatDir.sqrMagnitude < 1e-6f) flatDir = Vector3.forward;
            Quaternion yaw = Quaternion.LookRotation(flatDir.normalized, Vector3.up) * Quaternion.Euler(0f, Rand(-35f, 35f) - 90f, 0f);
            // local X → shot direction, local Y → horizontal side, local Z → up
            Quaternion layFlat = Quaternion.Euler(90f, 0f, 0f);
            float tiltMax = Settings.launchTilt;
            Quaternion tilt = Quaternion.Euler(Rand(-tiltMax, tiltMax), 0f, Rand(-tiltMax, tiltMax) * 0.75f);
            Quaternion rot = yaw * tilt * layFlat;

            // 4. Velocities: launch + spin (flick about up, plus random tumble) + small noise.
            float tumble = Settings.launchTumble;
            Vector3 omega = new Vector3(Rand(-tumble, tumble), p.spin + Rand(-3f, 3f), Rand(-tumble, tumble));
            float dt = Settings.stepDt;
            for (int i = 0; i < NodeCount; i++)
            {
                Vector3 offset = rot * local[i];
                Vector3 v = p.velocity + Vector3.Cross(omega, offset)
                            + new Vector3(Rand(-0.06f, 0.06f), Rand(-0.06f, 0.06f), Rand(-0.06f, 0.06f));
                _pos[i] = p.origin + offset;
                _prev[i] = _pos[i] - v * dt;
            }
            ResetRuntimeState();
            SetupAirChaos(rng);
        }

        /// <summary>
        /// Seeded turbulence for the flight: a few travelling bend waves along the band plus sudden local
        /// gusts. They bend the loop while it is airborne, so it doesn't just land as the oval it left as.
        /// How chaotic a throw is varies a lot (some stay calm, some get thrashed).
        /// </summary>
        void SetupAirChaos(System.Random rng)
        {
            float Rand(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            Vector3 RandDir(float up)
            {
                Vector3 d = new Vector3(Rand(-1f, 1f), Rand(-1f, 1f) * up, Rand(-1f, 1f));
                return d.sqrMagnitude > 1e-4f ? d.normalized : Vector3.right;
            }
            // Throw-wide intensity, skewed so calm throws still happen but wild ones are common.
            float intensity = Mathf.Lerp(0.6f, 1.6f, Mathf.Pow((float)rng.NextDouble(), 0.7f));

            int modes = 2 + rng.Next(3);
            _airModes = new AirMode[modes];
            for (int m = 0; m < modes; m++)
            {
                _airModes[m] = new AirMode
                {
                    k = 2 + rng.Next(3),                          // 2..4 big lobes along the band
                    amp = Settings.airChaos * intensity * Rand(0.4f, 1f),
                    phase = Rand(0f, 2f * Mathf.PI),
                    omega = Rand(-12f, 12f),                      // the wave travels round the band
                    dir = RandDir(0.6f),
                    dirSpin = RandDir(1f) * Rand(2f, 8f),          // and its direction swirls
                };
            }

            int gusts = rng.Next(4);
            _airGusts = new AirGust[gusts];
            for (int g = 0; g < gusts; g++)
            {
                _airGusts[g] = new AirGust
                {
                    centre = Rand(0f, NodeCount),
                    width = Rand(0.05f, 0.18f) * NodeCount,
                    start = Rand(0.03f, 0.45f),
                    duration = Rand(0.05f, 0.15f),
                    accel = RandDir(0.5f) * Settings.airGust * intensity * Rand(0.5f, 1f),
                };
            }
        }

        /// <summary>Air-chaos acceleration (m/s²) on node <paramref name="i"/> at sim time <paramref name="t"/>.</summary>
        Vector3 AirChaosAccel(int i, float t)
        {
            Vector3 acc = Vector3.zero;
            float u = i * 2f * Mathf.PI / NodeCount;
            foreach (var m in _airModes)
            {
                Vector3 dir = Quaternion.AngleAxis(m.dirSpin.magnitude * t * Mathf.Rad2Deg, m.dirSpin) * m.dir;
                acc += dir * (m.amp * Mathf.Sin(m.k * u + m.phase + m.omega * t));
            }
            foreach (var g in _airGusts)
            {
                float local = t - g.start;
                if (local < 0f || local > g.duration) continue;
                float di = Mathf.Abs(i - g.centre);
                di = Mathf.Min(di, NodeCount - di);
                float fall = Mathf.Exp(-0.5f * (di / g.width) * (di / g.width));
                acc += g.accel * (fall * Mathf.Sin(Mathf.PI * local / g.duration));
            }
            return acc;
        }

        /// <summary>Scrambles a seed: System.Random's first values from nearby seeds are strongly correlated.</summary>
        static int MixSeed(int seed)
        {
            unchecked
            {
                uint x = (uint)seed;
                x ^= x >> 16; x *= 0x7feb352d;
                x ^= x >> 15; x *= 0x846ca68b;
                x ^= x >> 16;
                return (int)(x & 0x7fffffff);
            }
        }

        /// <summary>Resamples a closed polyline to <paramref name="count"/> points evenly spaced by arc length.</summary>
        public static Vector3[] ResampleClosed(Vector3[] pts, int count)
        {
            int n = pts.Length;
            var cum = new float[n + 1];
            for (int i = 0; i < n; i++) cum[i + 1] = cum[i] + Vector3.Distance(pts[i], pts[(i + 1) % n]);
            float total = cum[n];
            var result = new Vector3[count];
            int seg = 0;
            for (int k = 0; k < count; k++)
            {
                float d = total * k / count;
                while (seg < n - 1 && cum[seg + 1] < d) seg++;
                float len = cum[seg + 1] - cum[seg];
                float t = len > 1e-9f ? (d - cum[seg]) / len : 0f;
                result[k] = Vector3.Lerp(pts[seg], pts[(seg + 1) % n], t);
            }
            return result;
        }

        // ── Pinch (tug) ────────────────────────────────────────────────────────────────────
        /// <summary>Nearest node to <paramref name="point"/> in the XZ plane, or -1 if none within maxDistance.</summary>
        public int FindNearestNode(Vector3 point, float maxDistance)
        {
            int best = -1;
            float bestSq = maxDistance * maxDistance;
            for (int i = 0; i < NodeCount; i++)
            {
                float dx = _pos[i].x - point.x, dz = _pos[i].z - point.z;
                float sq = dx * dx + dz * dz;
                if (sq < bestSq) { bestSq = sq; best = i; }
            }
            return best;
        }

        public void BeginPinch(int node, Vector3 floorTarget)
        {
            if (node < 0 || node >= NodeCount) return;
            PinchedNode = node;
            _overTension = 0f;
            UpdatePinchTarget(floorTarget);
            Sleeping = false;
            RestTime = 0f;
        }

        public void UpdatePinchTarget(Vector3 floorTarget)
        {
            PinchTarget = new Vector3(floorTarget.x, Settings.tubeRadius + Settings.pinchLift, floorTarget.z);
        }

        public void EndPinch()
        {
            if (!IsPinched) return;
            // Drop the node where it is (no velocity) so it springs back from rest.
            _prev[PinchedNode] = _pos[PinchedNode];
            PinchedNode = -1;
            RestTime = 0f;
        }

        /// <summary>Stops all motion and marks the band settled (also used as a safety timeout).</summary>
        public void ForceSleep()
        {
            if (IsPinched) EndPinch();
            Sleeping = true;
            Array.Copy(_pos, _prev, NodeCount);
        }

        public void WakeUp()
        {
            Sleeping = false;
            RestTime = 0f;
        }

        // ── Stepping ───────────────────────────────────────────────────────────────────────
        /// <summary>Advances by real time using fixed steps. Returns the number of steps taken.</summary>
        public int Advance(float deltaTime)
        {
            if (Sleeping) return 0;
            _accumulator += deltaTime;
            int steps = 0;
            while (_accumulator >= Settings.stepDt && steps < Settings.maxStepsPerFrame)
            {
                Step();
                _accumulator -= Settings.stepDt;
                steps++;
                if (Sleeping) { _accumulator = 0f; break; }
            }
            if (steps == Settings.maxStepsPerFrame) _accumulator = 0f;
            return steps;
        }

        /// <summary>One fixed simulation step.</summary>
        public void Step()
        {
            var s = Settings;
            float dt = s.stepDt;
            float drag = Mathf.Clamp01(1f - s.airDrag * dt);
            Vector3 gravity = new Vector3(0f, -s.gravity * dt * dt, 0f);
            float r = s.tubeRadius;

            // Air chaos only acts while the whole band is still in flight (cleared at first floor contact).
            bool chaos = !GripMode && (_airModes.Length > 0 || _airGusts.Length > 0);

            // Integrate
            for (int i = 0; i < NodeCount; i++)
            {
                Vector3 v = (_pos[i] - _prev[i]) * drag;
                _prev[i] = _pos[i];
                _pos[i] += v + gravity;
                if (chaos) _pos[i] += AirChaosAccel(i, SimTime) * (dt * dt);
                _impactVy[i] = v.y / dt;
                _contact[i] = false;
            }

            // Pinched node is kinematic: follows the hand with lag.
            int pin = PinchedNode;
            if (pin >= 0)
            {
                // Kinematic: no inertia, moves from where it was by at most pinchMaxSpeed·dt.
                Vector3 from = _prev[pin];
                _pos[pin] = from + Vector3.ClampMagnitude((PinchTarget - from) * s.pinchFollow, s.pinchMaxSpeed * dt);
            }

            // Constraints
            for (int it = 0; it < s.iterations; it++)
            {
                SolveDistances(pin);
                SolveBending(pin);
                SolveFloor(r);
            }
            SolveSelfCollision(pin);
            SolveFloor(r);

            // Bounce + friction
            float staticD = s.staticFriction * dt * dt;
            float kineticD = s.kineticFriction * dt * dt;
            float grip = GripMode ? s.tugGrip : 0f;
            float maxSpeedSq = 0f;
            for (int i = 0; i < NodeCount; i++)
            {
                if (i == pin) continue;
                if (_contact[i])
                {
                    float vyIn = _impactVy[i];
                    if (_pos[i].y <= r + 1e-5f && vyIn < -s.bounceThreshold)
                        _prev[i].y = _pos[i].y + vyIn * s.restitution * dt; // next v.y = -vyIn·e

                    float dx = _pos[i].x - _prev[i].x, dz = _pos[i].z - _prev[i].z;
                    float d = Mathf.Sqrt(dx * dx + dz * dz);
                    if (d <= staticD)
                    {
                        _pos[i].x = _prev[i].x;
                        _pos[i].z = _prev[i].z;
                    }
                    else
                    {
                        float k = Mathf.Min(1f, kineticD / d + grip);
                        _pos[i].x -= dx * k;
                        _pos[i].z -= dz * k;
                    }
                }
                float sq = (_pos[i] - _prev[i]).sqrMagnitude;
                if (sq > maxSpeedSq) maxSpeedSq = sq;
            }

            // Once any part touches the floor the air chaos is over for good: pushing the rest would
            // drag the landed part along and the band would crawl over the floor.
            if (chaos)
                for (int i = 0; i < NodeCount; i++)
                    if (_contact[i]) { _airModes = Array.Empty<AirMode>(); _airGusts = Array.Empty<AirGust>(); break; }

            MaxSpeed = Mathf.Sqrt(maxSpeedSq) / dt;
            SimTime += dt;
            if (MaxSpeed < s.restSpeed && pin < 0) RestTime += dt; else RestTime = 0f;

            // Sleep after a long rest — nothing moves until woken by a pinch.
            if (pin < 0 && RestTime >= s.settleTime) ForceSleep();

            if (pin >= 0)
            {
                float tension = PinchTension;
                _overTension = tension >= 1f ? _overTension + dt : 0f;
                if (_overTension >= s.slipDelay || tension >= s.instantSlipTension)
                {
                    EndPinch();
                    Slipped?.Invoke();
                }
            }
        }

        void SolveDistances(int pin)
        {
            float kStretch = Settings.stretchStiffness, kCompress = Settings.compressStiffness;
            for (int i = 0; i < NodeCount; i++)
            {
                int j = i + 1 == NodeCount ? 0 : i + 1;
                Vector3 delta = _pos[j] - _pos[i];
                float len = delta.magnitude;
                if (len < 1e-9f) continue;
                float diff = len - _restLen;
                float k = diff > 0f ? kStretch : kCompress;
                Vector3 corr = delta * (diff / len * k);
                Apply(i, j, corr, pin);
            }
        }

        void SolveBending(int pin)
        {
            float kStraight = Settings.straightenStiffness;
            for (int i = 0; i < NodeCount; i++)
            {
                // Hard limit on the turning angle (no micro-kinks), over 2 and 4 segments.
                LimitChord(Wrap(i - 1), Wrap(i + 1), _minChord2, 1f, pin);
                LimitChord(Wrap(i - 2), Wrap(i + 2), _minChord4, 0.5f, pin);
                // Gentle springiness toward a smooth loop.
                if (kStraight > 0f) SoftChord(Wrap(i - 1), Wrap(i + 1), _restChord2, kStraight, pin);
            }
        }

        void LimitChord(int a, int b, float minChord, float stiffness, int pin)
        {
            Vector3 delta = _pos[b] - _pos[a];
            float len = delta.magnitude;
            if (len >= minChord || len < 1e-9f) return;
            Apply(a, b, delta * ((len - minChord) / len * stiffness), pin);
        }

        void SoftChord(int a, int b, float target, float stiffness, int pin)
        {
            Vector3 delta = _pos[b] - _pos[a];
            float len = delta.magnitude;
            if (len >= target || len < 1e-9f) return;
            Apply(a, b, delta * ((len - target) / len * stiffness), pin);
        }

        /// <summary>Moves a toward b by corr (split by inverse mass; the pinched node is immovable).</summary>
        void Apply(int a, int b, Vector3 corr, int pin)
        {
            bool aFixed = a == pin, bFixed = b == pin;
            if (aFixed && bFixed) return;
            if (aFixed) { _pos[b] -= corr; return; }
            if (bFixed) { _pos[a] += corr; return; }
            corr *= 0.5f;
            _pos[a] += corr;
            _pos[b] -= corr;
        }

        void SolveFloor(float r)
        {
            for (int i = 0; i < NodeCount; i++)
            {
                if (_pos[i].y < r)
                {
                    _pos[i].y = r;
                    _contact[i] = true;
                }
            }
        }

        void SolveSelfCollision(int pin)
        {
            float cr2 = Settings.collisionRadius * 2f;
            float cr2Sq = cr2 * cr2;
            // Neighbours within this many indices are allowed to be close.
            int skip = Mathf.Max(2, Mathf.CeilToInt(cr2 / _restLen) + 1);
            for (int i = 0; i < NodeCount; i++)
            {
                Vector3 pi = _pos[i];
                for (int j = i + skip + 1; j < NodeCount; j++)
                {
                    if (NodeCount - (j - i) <= skip) break;
                    Vector3 d = _pos[j] - pi;
                    float sq = d.sqrMagnitude;
                    if (sq >= cr2Sq || sq < 1e-12f) continue;
                    float len = Mathf.Sqrt(sq);
                    Vector3 corr = d * ((len - cr2) / len);
                    Apply(i, j, corr, pin);
                    pi = _pos[i];
                    // Resting on another strand counts as contact for friction.
                    if (d.y < 0f) _contact[i] = true; else _contact[j] = true;
                }
            }
        }

        // ── Output ─────────────────────────────────────────────────────────────────────────
        /// <summary>Settled shape as a closed XZ polyline (the input to the track generator).</summary>
        public Vector2[] GetFlatShape()
        {
            var pts = new Vector2[NodeCount];
            for (int i = 0; i < NodeCount; i++) pts[i] = new Vector2(_pos[i].x, _pos[i].z);
            return pts;
        }
    }
}
